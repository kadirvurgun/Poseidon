using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// UXF-05 "Entegrasyon profilleri" (/app/integration-hub): grid + New / View / Edit / Delete, Pasifleştir / Etkinleştir and a real connection test.
// Modelled on MD-03 TrainingTypeEndpoints: CSRF, Idempotency-Key receipts, expectedVersion, attributed SecurityAudit before any change and the
// audited SaveChanges path only. Reading needs the 63.02 connector read right, every change the connector write right of a human membership
// (integration administrator). Secrets: only the name of an operator secret store entry (Integration:Secrets) is accepted and returned; its value
// is read for one outbound call and never stored, logged or answered.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IntegrationProfileCommand(string? Name, Guid? CompanyId, string? ConnectorType, string? Direction, string? EndpointUrl, string? AuthType,
    string? SecretId, string? SecretVersion, string[]? Events, string? Schedule, Guid? CatalogConnectorId, string? Notes, uint? ExpectedVersion, string? ErpSystem = null)
{ public override string ToString() => nameof(IntegrationProfileCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IntegrationProfileStatusCommand(string? Status, uint? ExpectedVersion);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IntegrationProfileVersionCommand(uint? ExpectedVersion);

public sealed record IntegrationProfileTestDto(DateTimeOffset At, string Outcome, int? StatusCode, int? DurationMs, string? ErrorCode, bool Current);
// SecretId/SecretVersion are the NAME of a store entry; SecretAvailable says whether the operator configured it. No field carries a secret value.
public sealed record IntegrationProfileDto(Guid Id, Guid CompanyId, string CompanyName, string Name, string ConnectorType, string Direction, string? EndpointUrl,
    string AuthType, string? SecretId, string? SecretVersion, bool SecretAvailable, string[] Events, string? Schedule, Guid? CatalogConnectorId, string? CatalogConnectorCode,
    string? Notes, string Status, DateTimeOffset? StatusChangedAt, long Revision, uint Version, IntegrationProfileTestDto? LastTest, string[] Missing, int Deliveries,
    bool CanManage, bool CanEdit, bool CanDelete, bool CanTest, string Provenance, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool EndpointListed, string? ErpSystem);
public sealed record IntegrationProfilePageDto(IntegrationProfileDto[] Items, int Offset, int Limit, int Total, bool CanManage);
public sealed record IntegrationProfileCompanyDto(Guid Id, string Code, string Name);
public sealed record IntegrationProfileConnectorDto(Guid Id, Guid CompanyId, string Code, string State);
public sealed record IntegrationProfileEventDto(string Code, bool Delivered);
public sealed record IntegrationProfileOptionsDto(IntegrationProfileCompanyDto[] Companies, IntegrationProfileConnectorDto[] Connectors, IntegrationProfileEventDto[] Events, bool AllowPrivateAddresses);
public sealed record IntegrationProfileDeliveryDto(Guid Id, string EventType, Guid SourceId, DateTimeOffset OccurredAt, string State, int Attempts, DateTimeOffset? LastAttemptAt,
    DateTimeOffset? NextAttemptAt, int? StatusCode, int? DurationMs, string? ErrorCode);
public sealed record IntegrationProfileDeliveryPageDto(IntegrationProfileDeliveryDto[] Items, int Offset, int Limit, int Total);

public static class IntegrationProfileEndpoints
{
    private enum Operation { Create, Update, Status, Delete }
    private const string ReadAction = "IntegrationProfileRead", TestAction = "IntegrationProfileTest";
    private static readonly TimeSpan TestSpacing = TimeSpan.FromSeconds(5);
    private const string CommandDescription = "Integration administrator (connector write right, human membership) only; antiforgery and a 16–80 character Idempotency-Key required; " +
        "updates, status changes and deletes require expectedVersion (stale ⇒ 409 version_conflict). Secret values are never accepted: only the name of an operator secret store entry.";

    public static void MapIntegrationProfiles(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/integration/profiles").RequireAuthorization("DirectoryRead");
        g.MapGet("", List).WithName("ListIntegrationProfiles")
            .WithDescription("Profile grid: q searches name and address; status DRAFT|ENABLED|DISABLED|all; connectorType; direction; sort name|connectorType|direction|status|lastTestAt|updatedAt.")
            .Produces<IntegrationProfilePageDto>().Produces(400).Produces(401).Produces(403).Produces(503);
        g.MapGet("/options", Options).WithName("IntegrationProfileOptions").Produces<IntegrationProfileOptionsDto>().Produces(401).Produces(403);
        g.MapGet("/{id:guid}", Get).WithName("GetIntegrationProfile").Produces<IntegrationProfileDto>().Produces(401).Produces(403).Produces(404);
        g.MapGet("/{id:guid}/deliveries", Deliveries).WithName("ListIntegrationProfileDeliveries").Produces<IntegrationProfileDeliveryPageDto>().Produces(400).Produces(401).Produces(403).Produces(404);
        Command(app.MapPost("/api/v1/integration/profiles", (HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, Operation.Create, null)),
            "CreateIntegrationProfile", "Create a profile as a draft (name unique per company ⇒ 409 duplicate_name). A draft may be incomplete.")
            .Accepts<IntegrationProfileCommand>("application/json").Produces<IntegrationProfileDto>();
        Command(app.MapPut("/api/v1/integration/profiles/{id:guid}", (Guid id, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, Operation.Update, id)),
            "UpdateIntegrationProfile", "Edit a draft or switched-off profile; an enabled profile ⇒ 409 profile_enabled (switch it off first). The company does not change.")
            .Accepts<IntegrationProfileCommand>("application/json").Produces<IntegrationProfileDto>();
        Command(app.MapPost("/api/v1/integration/profiles/{id:guid}/status", (Guid id, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, Operation.Status, id)),
            "ChangeIntegrationProfileStatus", "ENABLED needs a complete profile (409 profile_incomplete, errors.missing) and a successful connection test of the current revision (409 profile_test_required); an HTTP profile's address must be an operator allow-list entry of its company (422 endpoint_not_allowed); DISABLED switches it off.")
            .Accepts<IntegrationProfileStatusCommand>("application/json").Produces<IntegrationProfileDto>();
        Command(app.MapDelete("/api/v1/integration/profiles/{id:guid}", (Guid id, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, Operation.Delete, id)),
            "DeleteIntegrationProfile", "Delete a draft or switched-off profile with its delivery history; an enabled profile ⇒ 409 profile_enabled (Pasifleştir first).")
            .Accepts<IntegrationProfileVersionCommand>("application/json").Produces(204);
        app.MapPost("/api/v1/integration/profiles/{id:guid}/test", (Guid id, HttpContext http, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Test(http, id))
            .RequireAuthorization("DirectoryRead").WithName("TestIntegrationProfile").WithSummary("TestIntegrationProfile")
            .WithDescription("Real outbound connection test from the server: HTTPS GET (REST API, ERP) or a signed PROFILE_TEST webhook POST (Webhook). SSRF guarded (public addresses only unless the operator allowed a company network; no redirect; 10 s). " +
                "A profile that signs in (auth other than NONE) is tested only when its address is an operator allow-list entry of its company (Integration:EndpointPolicies) ⇒ otherwise 422 endpoint_not_allowed, nothing is called. " +
                "The result (status code, duration, closed error code) is recorded on the profile and audited. At most one test per profile every 5 s ⇒ 429 test_too_frequent. File and e-mail profiles ⇒ 409 test_not_supported.")
            .Produces<IntegrationProfileDto>().ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).ProducesProblem(422).ProducesProblem(429).Produces(401);
    }

    private static RouteHandlerBuilder Command(RouteHandlerBuilder route, string name, string description) =>
        route.RequireAuthorization("DirectoryRead").WithName(name).WithSummary(name).WithDescription(description + " " + CommandDescription)
            .ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).ProducesProblem(422).Produces(401).Produces(503);

    private static TrustedActor? Actor(HttpContext http) => http.RequestServices.GetRequiredService<ActorResolver>().Resolve(http.User);
    internal static bool CanRead(TrustedActor? a) => IntegrationDefinitionEndpoints.CanRead(a, IntegrationPolicy.Connector);
    internal static bool CanManage(HttpContext h, TrustedActor? a) => a != null && IntegrationDefinitionEndpoints.CanWrite(a, IntegrationPolicy.Connector) && CertificateRenewalEndpoints.Human(h, a);
    private static string CommandAction(Operation operation) => "IntegrationProfile" + operation switch
    {
        Operation.Create => "Create", Operation.Update => "Update", Operation.Status => "StatusChange", _ => "Delete"
    };
    private static string[] EventsOf(string json) => JsonSerializer.Deserialize<string[]>(json) ?? [];

    // QA PR #82: with an active company in the session only that company's profiles exist for the caller (as IntegrationDefinitionEndpoints.Visible).
    internal static IQueryable<IntegrationProfile> Visible(PoseidonDbContext db, TrustedActor? a) =>
        a?.ActiveCompanyId is { } company ? db.IntegrationProfiles.Where(p => p.CompanyId == company) : db.IntegrationProfiles;
    private static IntegrationEndpointPolicies Endpoints(IServiceProvider services) => services.GetRequiredService<IntegrationEndpointPolicies>();

    private static IntegrationProfileDto Dto(IntegrationProfile p, string company, string? connector, bool manage, int deliveries, IntegrationSecrets secrets, IntegrationEndpointPolicies endpoints)
    {
        var events = EventsOf(p.EventsJson);
        var missing = IntegrationProfilePolicy.Missing(p.ConnectorType, p.Direction, p.EndpointUrl, p.AuthType, p.SecretId, events, p.Schedule, p.ErpSystem);
        var test = p.LastTestAt is { } at && p.LastTestOutcome is { } outcome ? new IntegrationProfileTestDto(at, outcome, p.LastTestStatusCode, p.LastTestDurationMs, p.LastTestErrorCode, p.LastTestRevision == p.Revision) : null;
        var available = p.SecretId != null && secrets.Available(p.TenantId, p.CompanyId, new SecretReference(p.SecretId, p.SecretVersion!));
        return new(p.Id, p.CompanyId, company, p.Name, p.ConnectorType, p.Direction, p.EndpointUrl, p.AuthType, p.SecretId, p.SecretVersion, available, events, p.Schedule,
            p.CatalogConnectorId, connector, p.Notes, p.Status, p.StatusChangedAt, p.Revision, p.Version, test, missing, deliveries,
            manage, manage && IntegrationProfilePolicy.CanEdit(p.Status), manage && IntegrationProfilePolicy.CanDelete(p.Status), manage && IntegrationProfilePolicy.Testable(p.ConnectorType),
            p.Provenance, p.CreatedAt, p.UpdatedAt, endpoints.Lists(p.TenantId, p.CompanyId, p.EndpointUrl), p.ErpSystem);
    }

    private static async Task<IntegrationProfileDto[]> Dtos(PoseidonDbContext db, IntegrationProfile[] rows, bool manage, IntegrationSecrets secrets, IntegrationEndpointPolicies endpoints, CancellationToken ct)
    {
        var companyIds = rows.Select(r => r.CompanyId).Distinct().ToArray();
        var companies = await db.Companies.AsNoTracking().Where(c => companyIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var connectorIds = rows.Where(r => r.CatalogConnectorId != null).Select(r => r.CatalogConnectorId!.Value).Distinct().ToArray();
        var connectors = connectorIds.Length == 0 ? new Dictionary<Guid, string>() : await db.IntegrationDefinitions.AsNoTracking().Where(d => connectorIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id, d => d.Code, ct);
        var ids = rows.Select(r => r.Id).ToArray();
        var counts = ids.Length == 0 ? new Dictionary<Guid, int>() : await db.IntegrationProfileDeliveries.AsNoTracking().Where(d => ids.Contains(d.ProfileId)).GroupBy(d => d.ProfileId)
            .Select(x => new { x.Key, Count = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        return [.. rows.Select(r => Dto(r, companies.GetValueOrDefault(r.CompanyId, ""), r.CatalogConnectorId is { } c ? connectors.GetValueOrDefault(c) : null, manage, counts.GetValueOrDefault(r.Id), secrets, endpoints))];
    }

    private static async Task<IntegrationProfileDto?> ReadOne(HttpContext http, PoseidonDbContext db, Guid id, CancellationToken ct)
    {
        var actor = Actor(http);
        var row = await Visible(db, actor).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        return row == null ? null : (await Dtos(db, [row], CanManage(http, actor), http.RequestServices.GetRequiredService<IntegrationSecrets>(), Endpoints(http.RequestServices), ct))[0];
    }

    private static async Task<IResult> Get(Guid id, HttpContext http, PoseidonDbContext db, SecurityAudit audit)
    {
        if (!CanRead(Actor(http))) { await audit.WriteAsync(http, ReadAction, "Denied", resourceId: id); return Results.Json(new { code = "permission_denied" }, statusCode: 403); }
        var row = await ReadOne(http, db, id, http.RequestAborted);
        await audit.WriteAsync(http, ReadAction, row == null ? "NotFound" : "Success", resourceId: id);
        return row == null ? Results.NotFound(new { code = "resource_not_found" }) : Results.Ok(row);
    }

    private static async Task<IResult> Options(HttpContext http, PoseidonDbContext db, SecurityAudit audit, IntegrationProfileSettings settings)
    {
        var actor = Actor(http);
        if (!CanRead(actor)) { await audit.WriteAsync(http, ReadAction, "Denied"); return Results.Json(new { code = "permission_denied" }, statusCode: 403); }
        var ct = http.RequestAborted;
        var active = actor!.ActiveCompanyId;
        var companies = await db.Companies.AsNoTracking().Where(c => active == null || c.Id == active).OrderBy(c => c.Name).ThenBy(c => c.Id).Take(200).Select(c => new IntegrationProfileCompanyDto(c.Id, c.Code, c.Name)).ToArrayAsync(ct);
        var connectors = await db.IntegrationDefinitions.AsNoTracking().Where(d => d.Kind == IntegrationPolicy.Connector && d.State != IntegrationPolicy.Retired && (active == null || d.CompanyId == active))
            .OrderBy(d => d.Code).Take(500).Select(d => new IntegrationProfileConnectorDto(d.Id, d.CompanyId, d.Code, d.State)).ToArrayAsync(ct);
        await audit.WriteAsync(http, ReadAction, "Success");
        return Results.Ok(new IntegrationProfileOptionsDto(companies, connectors, [.. IntegrationProfilePolicy.Events.Select(e => new IntegrationProfileEventDto(e.Code, e.Delivered))], settings.AllowPrivateAddresses));
    }

    private static async Task<IResult> List(HttpContext http, PoseidonDbContext db, SecurityAudit audit, IntegrationSecrets secrets, int? offset, int? limit, string? q,
        string? status, string? connectorType, string? direction, string? sort, string? dir)
    {
        async Task<IResult> Invalid(string code) { await audit.WriteAsync(http, ReadAction, "Invalid"); return Results.BadRequest(new { code }); }
        var actor = Actor(http);
        if (!CanRead(actor)) { await audit.WriteAsync(http, ReadAction, "Denied"); return Results.Json(new { code = "permission_denied" }, statusCode: 403); }
        if (!VesselRegistryPolicy.IsSearch(q)) return await Invalid("invalid_search");
        if (offset is < 0 or > 100000 || limit is < 1 or > 100) return await Invalid("invalid_pagination");
        if (status != null && status != "all" && !IntegrationProfilePolicy.IsStatus(status) || connectorType != null && connectorType != "all" && !IntegrationProfilePolicy.IsConnectorType(connectorType) ||
            direction != null && direction != "all" && !IntegrationProfilePolicy.IsDirection(direction) || sort != null && !IntegrationProfilePolicy.SortKeys.Contains(sort) || dir != null && dir is not ("asc" or "desc"))
            return await Invalid("invalid_filter");
        var (skip, take) = (offset ?? 0, limit ?? 25);
        var query = Visible(db, actor).AsNoTracking();
        var search = q?.Trim() ?? "";
        if (search != "") { var upper = search.ToUpperInvariant(); query = query.Where(x => x.Name.ToUpper().Contains(upper) || x.EndpointUrl != null && x.EndpointUrl.ToUpper().Contains(upper)); }
        if (IntegrationProfilePolicy.IsStatus(status)) query = query.Where(x => x.Status == status);
        if (IntegrationProfilePolicy.IsConnectorType(connectorType)) query = query.Where(x => x.ConnectorType == connectorType);
        if (IntegrationProfilePolicy.IsDirection(direction)) query = query.Where(x => x.Direction == direction);
        var descending = dir == "desc";
        var ordered = (sort ?? "name") switch
        {
            "connectorType" => descending ? query.OrderByDescending(x => x.ConnectorType) : query.OrderBy(x => x.ConnectorType),
            "direction" => descending ? query.OrderByDescending(x => x.Direction) : query.OrderBy(x => x.Direction),
            "status" => descending ? query.OrderByDescending(x => x.Status) : query.OrderBy(x => x.Status),
            "lastTestAt" => descending ? query.OrderByDescending(x => x.LastTestAt) : query.OrderBy(x => x.LastTestAt),
            "updatedAt" => descending ? query.OrderByDescending(x => x.UpdatedAt) : query.OrderBy(x => x.UpdatedAt),
            _ => descending ? query.OrderByDescending(x => x.Name) : query.OrderBy(x => x.Name)
        };
        var total = await query.CountAsync(http.RequestAborted);
        var page = await ordered.ThenBy(x => x.Name).ThenBy(x => x.Id).Skip(skip).Take(take).ToArrayAsync(http.RequestAborted);
        var manage = CanManage(http, actor);
        var items = await Dtos(db, page, manage, secrets, Endpoints(http.RequestServices), http.RequestAborted);
        await audit.WriteAsync(http, ReadAction, "Success");
        return Results.Ok(new IntegrationProfilePageDto(items, skip, take, total, manage));
    }

    private static async Task<IResult> Deliveries(Guid id, HttpContext http, PoseidonDbContext db, SecurityAudit audit, int? offset, int? limit)
    {
        var actor = Actor(http);
        if (!CanRead(actor)) { await audit.WriteAsync(http, ReadAction, "Denied", resourceId: id); return Results.Json(new { code = "permission_denied" }, statusCode: 403); }
        if (offset is < 0 or > 100000 || limit is < 1 or > 100) { await audit.WriteAsync(http, ReadAction, "Invalid", resourceId: id); return Results.BadRequest(new { code = "invalid_pagination" }); }
        if (!await Visible(db, actor).AnyAsync(p => p.Id == id, http.RequestAborted)) { await audit.WriteAsync(http, ReadAction, "NotFound", resourceId: id); return Results.NotFound(new { code = "resource_not_found" }); }
        var (skip, take) = (offset ?? 0, limit ?? 25);
        var query = db.IntegrationProfileDeliveries.AsNoTracking().Where(d => d.ProfileId == id);
        var total = await query.CountAsync(http.RequestAborted);
        var items = await query.OrderByDescending(d => d.OccurredAt).ThenBy(d => d.Id).Skip(skip).Take(take)
            .Select(d => new IntegrationProfileDeliveryDto(d.Id, d.EventType, d.SourceId, d.OccurredAt, d.State, d.Attempts, d.LastAttemptAt, d.NextAttemptAt, d.StatusCode, d.DurationMs, d.ErrorCode))
            .ToArrayAsync(http.RequestAborted);
        await audit.WriteAsync(http, ReadAction, "Success", resourceId: id);
        return Results.Ok(new IntegrationProfileDeliveryPageDto(items, skip, take, total));
    }

    private static IResult Problem(HttpContext http, int status, string code, Dictionary<string, string[]>? errors = null) =>
        Results.Problem(statusCode: status, title: code, extensions: new Dictionary<string, object?>
        { ["code"] = code, ["errors"] = errors ?? [], ["correlationId"] = http.TraceIdentifier });

    private static async Task<T?> Body<T>(HttpContext http) where T : class
    {
        using var buffer = new MemoryStream();
        var bytes = new byte[1024]; int read;
        while ((read = await http.Request.Body.ReadAsync(bytes, http.RequestAborted)) > 0)
        {
            if (buffer.Length + read > 16384) return null;
            buffer.Write(bytes, 0, read);
        }
        return JsonSerializer.Deserialize<T>(buffer.ToArray(), new JsonSerializerOptions(JsonSerializerDefaults.Web) { MaxDepth = 4 }) ?? throw new JsonException();
    }

    private static string? Key(HttpContext http)
    {
        var keys = http.Request.Headers["Idempotency-Key"];
        var key = keys.Count == 1 ? keys[0] : null;
        return key is null || key.Length is < 16 or > 80 || key.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-') ? null : key;
    }

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static async Task<IResult> Execute(HttpContext http, Operation operation, Guid? id)
    {
        var actor = Actor(http);
        var audit = http.RequestServices.GetRequiredService<SecurityAudit>();
        var action = CommandAction(operation);
        async Task<IResult> Fail(int status, string code, Dictionary<string, string[]>? fields = null)
        {
            await audit.WriteAsync(http, action, code, resourceId: id);
            if (code == "duplicate_name" && fields == null) fields = new() { ["name"] = [code] };
            return Problem(http, status, code, fields);
        }
        // Metadata audit persists before parsing or changing business data. Never labelled Success.
        await audit.WriteAsync(http, action, "Attempted", resourceId: id);
        if (actor == null || !CanManage(http, actor)) return await Fail(403, "permission_denied");
        try { await http.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(http); }
        catch (AntiforgeryValidationException) { return await Fail(403, "csrf_invalid"); }
        if (!http.Request.HasJsonContentType() || http.Request.ContentLength is > 16384) return await Fail(400, "invalid_request");
        IntegrationProfileCommand? content = null; string? status = null; uint? version = null;
        Dictionary<string, string[]> errors;
        try
        {
            switch (operation)
            {
                case Operation.Create or Operation.Update:
                    content = await Body<IntegrationProfileCommand>(http); if (content == null) return await Fail(400, "invalid_request");
                    version = content.ExpectedVersion;
                    errors = IntegrationProfilePolicy.Validate(Input(content), version, operation == Operation.Update); break;
                case Operation.Status:
                    var change = await Body<IntegrationProfileStatusCommand>(http); if (change == null) return await Fail(400, "invalid_request");
                    (status, version) = (change.Status, change.ExpectedVersion);
                    errors = IntegrationProfilePolicy.ValidateStatus(status, version); break;
                default:
                    var remove = await Body<IntegrationProfileVersionCommand>(http); if (remove == null) return await Fail(400, "invalid_request");
                    version = remove.ExpectedVersion;
                    errors = version is null or 0 ? new() { ["expectedVersion"] = ["required"] } : []; break;
            }
        }
        catch (JsonException) { return await Fail(400, "invalid_request"); }
        // A refused secret-looking text is never echoed back: only the field and the closed code.
        if (errors.Values.Any(v => v.Contains("secret_material_not_allowed"))) return await Fail(422, "secret_material_not_allowed", errors);
        if (errors.Count > 0) return await Fail(400, "validation_failed", errors);
        var key = Key(http);
        if (key == null) return await Fail(400, "invalid_idempotency_key");
        var events = content?.Events is { } ev ? ev.Order(StringComparer.Ordinal).ToArray() : [];
        var endpoint = content == null ? null : Trimmed(content.EndpointUrl) is { } url ? IntegrationProfilePolicy.Endpoint(content.ConnectorType, url) : null;
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            action, id, name = content?.Name?.Trim(), content?.CompanyId, content?.ConnectorType, content?.Direction, endpoint, content?.AuthType, secretId = Trimmed(content?.SecretId),
            secretVersion = Trimmed(content?.SecretVersion), events, content?.Schedule, content?.CatalogConnectorId, notes = Trimmed(content?.Notes), status, version
        }))));
        var db = http.RequestServices.GetRequiredService<PoseidonDbContext>();
        var ct = http.RequestAborted;

        async Task<IResult?> Replay()
        {
            var receipt = await db.CommandReceipts.AsNoTracking().SingleOrDefaultAsync(x => x.ActorId == actor.Id && x.Key == key, ct);
            if (receipt == null) return null;
            if (receipt.Action != action || receipt.Fingerprint != fingerprint) return await Fail(409, "idempotency_key_reused");
            http.Response.Headers["Idempotency-Replayed"] = "true";
            if (operation == Operation.Delete) return Results.NoContent();
            var fresh = await ReadOne(http, db, receipt.ResourceId, ct);
            return fresh == null ? await Fail(404, "resource_not_found") : Results.Ok(fresh);
        }

        IntegrationProfile? target = null;
        if (operation != Operation.Create)
        {
            target = await Visible(db, actor).SingleOrDefaultAsync(x => x.Id == id!.Value, ct);
            if (target == null) return (operation == Operation.Delete ? await Replay() : null) ?? await Fail(404, "resource_not_found");
        }
        var replay = await Replay(); if (replay != null) return replay;
        if (target != null && target.Version != version) return await Fail(409, "version_conflict");
        if (content != null)
        {
            if (operation == Operation.Update && content.CompanyId != target!.CompanyId) return await Fail(400, "validation_failed", new() { ["companyId"] = ["immutable"] });
            if (actor.ActiveCompanyId is { } active && content.CompanyId != active || !await db.Companies.AnyAsync(c => c.Id == content.CompanyId, ct)) return await Fail(400, "company_unavailable", new() { ["companyId"] = ["company_unavailable"] });
            if (content.CatalogConnectorId is { } connector && !await db.IntegrationDefinitions.AnyAsync(d => d.Id == connector && d.Kind == IntegrationPolicy.Connector && d.CompanyId == content.CompanyId, ct))
                return await Fail(400, "connector_unavailable", new() { ["catalogConnectorId"] = ["connector_unavailable"] });
        }
        if (operation is Operation.Update or Operation.Delete && !IntegrationProfilePolicy.CanEdit(target!.Status)) return await Fail(409, "profile_enabled");
        var now = http.UtcNow();
        if (operation == Operation.Status)
        {
            if (target!.Status == status) return await Fail(409, "status_unchanged");
            if (status == IntegrationProfilePolicy.Enabled)
            {
                var missing = IntegrationProfilePolicy.Missing(target.ConnectorType, target.Direction, target.EndpointUrl, target.AuthType, target.SecretId, EventsOf(target.EventsJson), target.Schedule, target.ErpSystem);
                if (target.Provenance == "SyntheticUnverified") missing = [.. missing, "review"];
                var refusal = IntegrationProfilePolicy.EnableRefusal(missing, target.LastTestOutcome, target.LastTestRevision, target.Revision);
                if (refusal == "profile_incomplete") return await Fail(409, refusal, new() { ["missing"] = missing });
                // 63.02 §5: a switched-on profile is called by the server for every event; its address must be on the operator's allow-list.
                if (IntegrationProfilePolicy.EnableAddressRefusal(target.ConnectorType, Endpoints(http.RequestServices).Lists(target.TenantId, target.CompanyId, target.EndpointUrl)) is { } address)
                    return await Fail(422, address, new() { ["endpointUrl"] = [address] });
                if (refusal != null) return await Fail(409, refusal);
            }
        }
        var resource = id ?? Guid.NewGuid();
        await using var transaction = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync(ct) : null;
        try
        {
            switch (operation)
            {
                case Operation.Create:
                    var created = new IntegrationProfile { TenantId = actor.TenantId, Id = resource, CompanyId = content!.CompanyId!.Value, Name = content.Name!.Trim(), ConnectorType = content.ConnectorType!,
                        Direction = content.Direction!, CreatedAt = now, UpdatedAt = now };
                    Apply(created, content, endpoint, events);
                    db.IntegrationProfiles.Add(created);
                    break;
                case Operation.Update:
                    target!.Name = content!.Name!.Trim(); target.ConnectorType = content.ConnectorType!; target.Direction = content.Direction!;
                    Apply(target, content, endpoint, events);
                    // A person's edit makes a synthetic example their own declaration.
                    target.Provenance = "UserDeclaredUnverified"; target.UpdatedAt = now; target.Revision = checked(target.Revision + 1);
                    break;
                case Operation.Status:
                    target!.Status = status!; target.StatusChangedAt = now; target.UpdatedAt = now; target.Revision = checked(target.Revision + 1);
                    // The connection test belongs to the revision that was tested; a status change keeps it valid.
                    if (target.LastTestRevision == target.Revision - 1) target.LastTestRevision = target.Revision;
                    // Only events that end after the profile was switched on are delivered; nothing of the past is replayed.
                    if (status == IntegrationProfilePolicy.Enabled) target.DeliveryCursor = now;
                    break;
                default:
                    var history = await db.IntegrationProfileDeliveries.Where(d => d.ProfileId == target!.Id).ToListAsync(ct);
                    db.IntegrationProfileDeliveries.RemoveRange(history);
                    db.Remove(target!);
                    break;
            }
            if (target != null) db.Entry(target).Property(x => x.Version).OriginalValue = version!.Value;
            await db.SaveChangesAsync(ct);
            db.CommandReceipts.Add(new CommandReceipt { TenantId = actor.TenantId, ActorId = actor.Id, Key = key, Action = action, Fingerprint = fingerprint, ResourceId = resource, CommittedAt = now });
            await db.SaveChangesAsync(ct);
            if (transaction != null) await transaction.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            if (transaction != null) await transaction.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear();
            return await Replay() ?? await Fail(409, "version_conflict");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            if (transaction != null) await transaction.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear();
            return await Replay() ?? await Fail(409, "duplicate_name");
        }
        catch (Exception ex) when (PostgresFailure.IsDatabase(ex))
        {
            if (transaction != null) await transaction.RollbackAsync(CancellationToken.None);
            return await Fail(503, "service_unavailable");
        }
        if (operation == Operation.Delete) return Results.NoContent();
        db.ChangeTracker.Clear();
        var row = await ReadOne(http, db, resource, ct);
        return row == null ? Problem(http, 404, "resource_not_found") : Results.Ok(row);
    }

    internal static IntegrationProfileInput Input(IntegrationProfileCommand c) =>
        new(c.Name, c.CompanyId, c.ConnectorType, c.Direction, c.EndpointUrl, c.AuthType, c.SecretId, c.SecretVersion, c.Events, c.Schedule, c.CatalogConnectorId, c.Notes, c.ErpSystem);

    private static void Apply(IntegrationProfile p, IntegrationProfileCommand c, string? endpoint, string[] events)
    {
        p.EndpointUrl = endpoint; p.AuthType = c.AuthType!;
        var noSecret = c.AuthType == IntegrationProfilePolicy.NoAuth;
        p.SecretId = noSecret ? null : Trimmed(c.SecretId); p.SecretVersion = p.SecretId == null ? null : Trimmed(c.SecretVersion);
        p.EventsJson = JsonSerializer.Serialize(events); p.Schedule = c.Schedule; p.CatalogConnectorId = c.CatalogConnectorId; p.Notes = Trimmed(c.Notes);
        p.ErpSystem = c.ConnectorType == IntegrationProfilePolicy.Erp ? c.ErpSystem : null;
    }

    // A connection test (S1 SecurityObservation): one real outbound call from the server, recorded on the profile with the revision it tested.
    // It changes no content and no revision; a profile edited meanwhile keeps the result, marked as belonging to the older revision.
    private static async Task<IResult> Test(HttpContext http, Guid id)
    {
        var actor = Actor(http);
        var audit = http.RequestServices.GetRequiredService<SecurityAudit>();
        async Task<IResult> Fail(int status, string code) { await audit.WriteAsync(http, TestAction, code, resourceId: id); return Problem(http, status, code); }
        await audit.WriteAsync(http, TestAction, "Attempted", resourceId: id);
        if (actor == null || !CanManage(http, actor)) return await Fail(403, "permission_denied");
        try { await http.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(http); }
        catch (AntiforgeryValidationException) { return await Fail(403, "csrf_invalid"); }
        if (http.Request.ContentLength is > 0 || http.Request.Query.Count != 0) return await Fail(400, "invalid_request");
        var db = http.RequestServices.GetRequiredService<PoseidonDbContext>(); var ct = http.RequestAborted;
        var profile = await Visible(db, actor).AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct);
        if (profile == null) return await Fail(404, "resource_not_found");
        if (!IntegrationProfilePolicy.Testable(profile.ConnectorType)) return await Fail(409, "test_not_supported");
        // 63.02 §5: a test that signs in carries the stored secret, so it goes only to an allow-listed address (nothing is called or recorded).
        if (profile.EndpointUrl != null && IntegrationProfilePolicy.CallRefusal(profile.AuthType, Endpoints(http.RequestServices).Lists(profile.TenantId, profile.CompanyId, profile.EndpointUrl)) is { } refused)
            return await Fail(422, refused);
        var now = http.UtcNow();
        if (profile.LastTestAt is { } last && now - last < TestSpacing) return await Fail(429, "test_too_frequent");
        var result = await Call(http.RequestServices, profile, now, ct);
        for (var attempt = 0; ; attempt++)
        {
            var row = await db.IntegrationProfiles.SingleOrDefaultAsync(p => p.Id == id, ct);
            if (row == null) return await Fail(404, "resource_not_found");
            row.LastTestAt = now; row.LastTestOutcome = result.Ok ? IntegrationProfilePolicy.TestOk : IntegrationProfilePolicy.TestFailed; row.LastTestStatusCode = result.StatusCode;
            row.LastTestDurationMs = result.DurationMs; row.LastTestErrorCode = result.ErrorCode; row.LastTestRevision = profile.Revision;
            try { await db.SaveChangesAsync(ct); break; }
            catch (DbUpdateConcurrencyException) when (attempt == 0) { db.ChangeTracker.Clear(); }
            catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return await Fail(409, "version_conflict"); }
            catch (Exception ex) when (PostgresFailure.IsDatabase(ex)) { return await Fail(503, "service_unavailable"); }
        }
        await audit.WriteAsync(http, TestAction, result.Ok ? "Success" : result.ErrorCode!, resourceId: id);
        db.ChangeTracker.Clear();
        var fresh = await ReadOne(http, db, id, ct);
        return fresh == null ? Problem(http, 404, "resource_not_found") : Results.Ok(fresh);
    }

    // The outbound call of a test: webhook profiles get a signed PROFILE_TEST POST, the others an HTTPS GET of their address.
    internal static async Task<ProfileCallResult> Call(IServiceProvider services, IntegrationProfile profile, DateTimeOffset now, CancellationToken ct)
    {
        if (profile.EndpointUrl == null || EndpointAddress.Canonical(profile.EndpointUrl) != profile.EndpointUrl) return ProfileCallResult.Fail("ENDPOINT_INVALID");
        string? secret = null;
        if (profile.AuthType != IntegrationProfilePolicy.NoAuth)
        {
            if (profile.SecretId == null) return ProfileCallResult.Fail("SECRET_UNAVAILABLE");
            // Checked again here so that no caller of Call reads a secret for an address that is not allow-listed.
            if (!Endpoints(services).Lists(profile.TenantId, profile.CompanyId, profile.EndpointUrl)) return ProfileCallResult.Fail(IntegrationProfilePolicy.EndpointNotListed);
            secret =services.GetRequiredService<IntegrationSecrets>().Value(profile.TenantId, profile.CompanyId, new SecretReference(profile.SecretId, profile.SecretVersion!));
            if (secret == null) return ProfileCallResult.Fail("SECRET_UNAVAILABLE");
        }
        var message = Guid.NewGuid();
        var body = profile.ConnectorType == IntegrationProfilePolicy.Webhook ? IntegrationProfileDeliveryWorker.Envelope(message, IntegrationProfilePolicy.ProfileTest, now,
            new { profileId = profile.Id, note = "POSEIDON connection test; no business data." }) : null;
        return await services.GetRequiredService<IIntegrationProfileTransport>().SendAsync(
            new ProfileCall(profile.EndpointUrl, profile.AuthType, secret, body, IntegrationProfilePolicy.ProfileTest, message, now), ct);
    }
}
