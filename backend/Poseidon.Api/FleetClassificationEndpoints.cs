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

// MD-02 "Tanımlamalar › Filo grupları / Gemi tipleri": the tenant's own classification catalogs (grid + New/View/Edit/Delete,
// retire/reactivate) and the vessel's assignment to them. A used definition is retired, never deleted (409 resource_in_use).
// The catalog vessel type is a company classification for lists and filters; the regulatory profile's ShipType particular
// stays the regulatory source and is neither written nor read here (see FleetClassificationPolicy).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FleetGroupCreateCommand(string? Code, string? Name, string? Description, string? NameEn = null, string? DescriptionEn = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FleetGroupUpdateCommand(string? Code, string? Name, string? Description, uint? ExpectedVersion, string? NameEn = null, string? DescriptionEn = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VesselTypeCreateCommand(string? Code, string? Name, string? Kind, string? NameEn = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VesselTypeUpdateCommand(string? Code, string? Name, uint? ExpectedVersion, string? NameEn = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ClassificationStatusCommand(string? Status, string? Reason, uint? ExpectedVersion);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ClassificationDeleteCommand(uint? ExpectedVersion);
// Sets the vessel's whole classification: null clears an assignment, so send the current id to keep it.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VesselClassificationCommand(Guid? FleetGroupId, Guid? VesselTypeId, uint? ExpectedVersion);

// VesselCount counts the vessels the actor can see; InUse (tenant-wide, managers only) decides Delete versus Retire.
public sealed record FleetGroupDto(Guid Id, string Code, string Name, string? Description, string Status, DateTimeOffset? StatusChangedAt,
    string? StatusReason, uint Version, int VesselCount, bool CanManage, bool CanDelete, string? NameEn, string? DescriptionEn = null);
public sealed record FleetGroupPageDto(FleetGroupDto[] Items, int Offset, int Limit, int Total);
public sealed record VesselTypeDto(Guid Id, string Code, string Name, string Kind, string Status, DateTimeOffset? StatusChangedAt,
    string? StatusReason, uint Version, int VesselCount, bool CanManage, bool CanDelete, string? NameEn);
public sealed record VesselTypePageDto(VesselTypeDto[] Items, int Offset, int Limit, int Total);

public static class FleetClassificationEndpoints
{
    private enum Operation { Create, Update, Status, Delete }
    private const string ClassifyAction = "VesselClassificationChange";
    private const string CommandDescription = "Tenant-wide directory manager only; antiforgery and a 16–80 character Idempotency-Key required; " +
        "updates, status changes and deletes require expectedVersion (stale ⇒ 409 version_conflict). Replay returns the fresh representation.";

    public static void MapFleetClassification(this IEndpointRouteBuilder app)
    {
        var groups = app.MapGroup("/api/v1/fleet-groups").RequireAuthorization("DirectoryRead");
        groups.MapGet("", ListGroups).WithName("ListFleetGroups")
            .WithDescription("Fleet group grid of the tenant: q searches code and name; status Active|Retired|all; sort code|name|status|vessels.")
            .Produces<FleetGroupPageDto>().Produces(400).Produces(401).Produces(403).Produces(503);
        groups.MapGet("/{id:guid}", GetGroup).WithName("GetFleetGroup")
            .Produces<FleetGroupDto>().Produces(401).Produces(403).Produces(404).Produces(503);
        Command(app.MapPost("/api/v1/fleet-groups", (HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, false, Operation.Create, null)),
            "CreateFleetGroup", "Create a fleet group (code unique per tenant ⇒ 409 duplicate_code).").Accepts<FleetGroupCreateCommand>("application/json").Produces<FleetGroupDto>();
        Command(app.MapPut("/api/v1/fleet-groups/{id:guid}", (Guid id, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, false, Operation.Update, id)),
            "UpdateFleetGroup", "Edit a fleet group's code, name and description.").Accepts<FleetGroupUpdateCommand>("application/json").Produces<FleetGroupDto>();
        Command(app.MapPost("/api/v1/fleet-groups/{id:guid}/status", (Guid id, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, false, Operation.Status, id)),
            "ChangeFleetGroupStatus", "Retire (reason required) or reactivate a fleet group; same status ⇒ 409 status_unchanged.").Accepts<ClassificationStatusCommand>("application/json").Produces<FleetGroupDto>();
        Command(app.MapDelete("/api/v1/fleet-groups/{id:guid}", (Guid id, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, false, Operation.Delete, id)),
            "DeleteFleetGroup", "Delete an unused fleet group; a group any vessel uses ⇒ 409 resource_in_use (retire it instead).").Accepts<ClassificationDeleteCommand>("application/json").Produces(204);

        var types = app.MapGroup("/api/v1/vessel-types").RequireAuthorization("DirectoryRead");
        types.MapGet("", ListTypes).WithName("ListVesselTypes")
            .WithDescription("Vessel type catalog of the tenant: q searches code and name; kind Ship|Tug; status Active|Retired|all; sort code|name|kind|status|vessels.")
            .Produces<VesselTypePageDto>().Produces(400).Produces(401).Produces(403).Produces(503);
        types.MapGet("/{id:guid}", GetVesselType).WithName("GetVesselType")
            .Produces<VesselTypeDto>().Produces(401).Produces(403).Produces(404).Produces(503);
        Command(app.MapPost("/api/v1/vessel-types", (HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, true, Operation.Create, null)),
            "CreateVesselType", "Create a vessel type for ships or tugs (kind fixed at creation; code unique per tenant ⇒ 409 duplicate_code).").Accepts<VesselTypeCreateCommand>("application/json").Produces<VesselTypeDto>();
        Command(app.MapPut("/api/v1/vessel-types/{id:guid}", (Guid id, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, true, Operation.Update, id)),
            "UpdateVesselType", "Edit a vessel type's code and name (the kind is fixed).").Accepts<VesselTypeUpdateCommand>("application/json").Produces<VesselTypeDto>();
        Command(app.MapPost("/api/v1/vessel-types/{id:guid}/status", (Guid id, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, true, Operation.Status, id)),
            "ChangeVesselTypeStatus", "Retire (reason required) or reactivate a vessel type; same status ⇒ 409 status_unchanged.").Accepts<ClassificationStatusCommand>("application/json").Produces<VesselTypeDto>();
        Command(app.MapDelete("/api/v1/vessel-types/{id:guid}", (Guid id, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, true, Operation.Delete, id)),
            "DeleteVesselType", "Delete an unused vessel type; a type any vessel uses ⇒ 409 resource_in_use (retire it instead).").Accepts<ClassificationDeleteCommand>("application/json").Produces(204);

        // A dedicated sub-resource command (like MD-01 /status) instead of widening PUT /api/v1/vessels/{id}: that contract
        // (VesselUpdateCommand) is shared with the import apply path and must keep its exact fields.
        Command(app.MapPost("/api/v1/vessels/{id:guid}/classification", (Guid id, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Classify(http, id)),
            "ChangeVesselClassification", "Set the vessel's fleet group and catalog vessel type (null clears). A newly chosen definition must be Active " +
            "and a type's kind must equal the vessel kind (400 validation_failed: unknown_reference, retired, kind_mismatch).")
            .Accepts<VesselClassificationCommand>("application/json").Produces<VesselRegistryRowDto>();
    }

    private static RouteHandlerBuilder Command(RouteHandlerBuilder route, string name, string description) =>
        route.RequireAuthorization("DirectoryRead").WithName(name).WithSummary(name).WithDescription(description + " " + CommandDescription)
            .ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).Produces(401).Produces(503);

    private static TrustedActor Actor(HttpContext http) => http.RequestServices.GetRequiredService<ActorResolver>().Resolve(http.User)!;
    private static string Noun(bool typed) => typed ? "VesselType" : "FleetGroup";
    private static string ReadAction(bool typed) => Noun(typed) + "Read";
    private static string CommandAction(bool typed, Operation operation) => Noun(typed) + operation switch
    {
        Operation.Create => "Create", Operation.Update => "Update", Operation.Status => "StatusChange", _ => "Delete"
    };

    // ---- Reads -------------------------------------------------------------------------------------------------------

    private sealed class Row
    {
        public Guid Id { get; init; }
        public string Code { get; init; } = "";
        public string Name { get; init; } = "";
        public string? NameEn { get; init; }
        public string? Description { get; init; }
        public string? DescriptionEn { get; init; }
        public VesselKind Kind { get; init; }
        public string Status { get; init; } = "";
        public DateTimeOffset? StatusChangedAt { get; init; }
        public string? StatusReason { get; init; }
        public uint Version { get; init; }
        public int VesselCount { get; init; }
        public bool InUse { get; init; }
    }

    // VesselCount follows the actor's vessel scope; InUse is tenant-wide and read only for a manager (the delete decision).
    private static IQueryable<Row> Groups(TrustedActor actor, PoseidonDbContext db)
    {
        var visible = actor.Scope(db.Vessels.AsNoTracking());
        var manage = actor.CanManage;
        return db.FleetGroups.AsNoTracking().Select(g => new Row {
            Id = g.Id, Code = g.Code, Name = g.Name, NameEn = g.NameEn, Description = g.Description, DescriptionEn = g.DescriptionEn, Status = g.Status, StatusChangedAt = g.StatusChangedAt,
            StatusReason = g.StatusReason, Version = g.Version, VesselCount = visible.Count(v => v.FleetGroupId == g.Id),
            InUse = manage && db.Vessels.Any(v => v.FleetGroupId == g.Id) });
    }

    private static IQueryable<Row> Types(TrustedActor actor, PoseidonDbContext db)
    {
        var visible = actor.Scope(db.Vessels.AsNoTracking());
        var manage = actor.CanManage;
        return db.VesselTypes.AsNoTracking().Select(t => new Row {
            Id = t.Id, Code = t.Code, Name = t.Name, NameEn = t.NameEn, Kind = t.Kind, Status = t.Status, StatusChangedAt = t.StatusChangedAt,
            StatusReason = t.StatusReason, Version = t.Version, VesselCount = visible.Count(v => v.VesselTypeId == t.Id),
            InUse = manage && db.Vessels.Any(v => v.VesselTypeId == t.Id) });
    }

    private static FleetGroupDto GroupDto(TrustedActor actor, Row r) => new(r.Id, r.Code, r.Name, r.Description, r.Status, r.StatusChangedAt,
        r.StatusReason, r.Version, r.VesselCount, actor.CanManage, actor.CanManage && FleetClassificationPolicy.CanDelete(r.InUse), r.NameEn, r.DescriptionEn);
    private static VesselTypeDto TypeDto(TrustedActor actor, Row r) => new(r.Id, r.Code, r.Name, r.Kind.ToString(), r.Status, r.StatusChangedAt,
        r.StatusReason, r.Version, r.VesselCount, actor.CanManage, actor.CanManage && FleetClassificationPolicy.CanDelete(r.InUse), r.NameEn);

    private static async Task<object?> ReadOne(TrustedActor actor, PoseidonDbContext db, bool typed, Guid id, CancellationToken ct)
    {
        var row = await (typed ? Types(actor, db) : Groups(actor, db)).SingleOrDefaultAsync(x => x.Id == id, ct);
        return row == null ? null : typed ? TypeDto(actor, row) : GroupDto(actor, row);
    }

    private static Task<IResult> GetGroup(Guid id, HttpContext http, PoseidonDbContext db, SecurityAudit audit) => Get(http, db, audit, false, id);
    private static Task<IResult> GetVesselType(Guid id, HttpContext http, PoseidonDbContext db, SecurityAudit audit) => Get(http, db, audit, true, id);

    private static async Task<IResult> Get(HttpContext http, PoseidonDbContext db, SecurityAudit audit, bool typed, Guid id)
    {
        var row = await ReadOne(Actor(http), db, typed, id, http.RequestAborted);
        await audit.WriteAsync(http, ReadAction(typed), row == null ? "NotFound" : "Success", resourceId: id);
        return row == null ? Results.NotFound(new { code = "resource_not_found" }) : Results.Ok(row);
    }

    private static Task<IResult> ListGroups(HttpContext http, PoseidonDbContext db, SecurityAudit audit, int? offset, int? limit, string? q,
        string? status, string? sort, string? dir) => List(http, db, audit, false, offset, limit, q, null, status, sort, dir);
    private static Task<IResult> ListTypes(HttpContext http, PoseidonDbContext db, SecurityAudit audit, int? offset, int? limit, string? q,
        string? kind, string? status, string? sort, string? dir) => List(http, db, audit, true, offset, limit, q, kind, status, sort, dir);

    private static async Task<IResult> List(HttpContext http, PoseidonDbContext db, SecurityAudit audit, bool typed, int? offset, int? limit,
        string? q, string? kind, string? status, string? sort, string? dir)
    {
        async Task<IResult> Invalid(string code) { await audit.WriteAsync(http, ReadAction(typed), "Invalid"); return Results.BadRequest(new { code }); }
        if (!VesselRegistryPolicy.IsSearch(q)) return await Invalid("invalid_search");
        if (offset is < 0 or > 100000 || limit is < 1 or > 100) return await Invalid("invalid_pagination");
        var sorts = typed ? FleetClassificationPolicy.TypeSortKeys : FleetClassificationPolicy.GroupSortKeys;
        if ((kind != null && !FleetClassificationPolicy.IsKind(kind)) || (status != null && status != "all" && !VesselRegistryPolicy.IsStatus(status)) ||
            (sort != null && !sorts.Contains(sort)) || (dir != null && dir is not ("asc" or "desc")))
            return await Invalid("invalid_filter");
        var (skip, take) = (offset ?? 0, limit ?? 25);
        var actor = Actor(http);
        var query = typed ? Types(actor, db) : Groups(actor, db);
        // Codes are stored upper-case; the name match is case-insensitive in SQL (EF escapes the LIKE pattern).
        var search = q?.Trim() ?? "";
        if (search != "")
        {
            var upper = VesselRegistryPolicy.SearchFold(search);
            query = query.Where(x => x.Code.Contains(upper) || x.Name.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(upper));
        }
        if (kind != null) query = query.Where(x => x.Kind == (kind == "Ship" ? VesselKind.Ship : VesselKind.Tug));
        if (status is VesselRegistryPolicy.Active or VesselRegistryPolicy.Retired) query = query.Where(x => x.Status == status);
        var descending = dir == "desc";
        var ordered = (sort ?? "code") switch
        {
            "name" => descending ? query.OrderByDescending(x => x.Name) : query.OrderBy(x => x.Name),
            "kind" => descending ? query.OrderByDescending(x => x.Kind) : query.OrderBy(x => x.Kind),
            "status" => descending ? query.OrderByDescending(x => x.Status) : query.OrderBy(x => x.Status),
            "vessels" => descending ? query.OrderByDescending(x => x.VesselCount) : query.OrderBy(x => x.VesselCount),
            _ => descending ? query.OrderByDescending(x => x.Code) : query.OrderBy(x => x.Code)
        };
        var total = await query.CountAsync(http.RequestAborted);
        var page = await ordered.ThenBy(x => x.Code).ThenBy(x => x.Id).Skip(skip).Take(take).ToArrayAsync(http.RequestAborted);
        await audit.WriteAsync(http, ReadAction(typed), "Success");
        return typed ? Results.Ok(new VesselTypePageDto(page.Select(r => TypeDto(actor, r)).ToArray(), skip, take, total))
            : Results.Ok(new FleetGroupPageDto(page.Select(r => GroupDto(actor, r)).ToArray(), skip, take, total));
    }

    // ---- Commands ----------------------------------------------------------------------------------------------------

    private static IResult Problem(HttpContext http, int status, string code, Dictionary<string, string[]>? errors = null) =>
        Results.Problem(statusCode: status, title: code, extensions: new Dictionary<string, object?>
        { ["code"] = code, ["errors"] = errors ?? [], ["correlationId"] = http.TraceIdentifier });

    // Bound even chunked requests; JSON has no mass assignment path to persistence entities.
    private static async Task<T?> Body<T>(HttpContext http) where T : class
    {
        using var buffer = new MemoryStream();
        var bytes = new byte[1024]; int read;
        while ((read = await http.Request.Body.ReadAsync(bytes, http.RequestAborted)) > 0)
        {
            if (buffer.Length + read > 4096) return null;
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

    private static async Task<IFleetClassification?> Load(PoseidonDbContext db, bool typed, Guid id, CancellationToken ct) => typed
        ? await db.VesselTypes.SingleOrDefaultAsync(x => x.Id == id, ct)
        : await db.FleetGroups.SingleOrDefaultAsync(x => x.Id == id, ct);

    // Tenant-wide reference check (the context's tenant filter; not limited to the actor's vessel scope).
    private static Task<bool> Referenced(PoseidonDbContext db, bool typed, Guid id, CancellationToken ct) => typed
        ? db.Vessels.AnyAsync(v => v.VesselTypeId == id, ct)
        : db.Vessels.AnyAsync(v => v.FleetGroupId == id, ct);

    private static async Task<IResult> Execute(HttpContext http, bool typed, Operation operation, Guid? id)
    {
        var actor = Actor(http);
        var audit = http.RequestServices.GetRequiredService<SecurityAudit>();
        var action = CommandAction(typed, operation);
        async Task<IResult> Fail(int status, string code, Dictionary<string, string[]>? fields = null)
        {
            await audit.WriteAsync(http, action, code, resourceId: id);
            if (code == "duplicate_code" && fields == null) fields = new() { ["code"] = ["duplicate_code"] };
            return Problem(http, status, code, fields);
        }
        // Metadata audit persists before parsing or changing business data. Never labelled Success.
        await audit.WriteAsync(http, action, "Attempted", resourceId: id);
        if (!actor.CanManage) return await Fail(403, "permission_denied");
        try { await http.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(http); }
        catch (AntiforgeryValidationException) { return await Fail(403, "csrf_invalid"); }
        if (!http.Request.HasJsonContentType() || http.Request.ContentLength is > 4096) return await Fail(400, "invalid_request");
        string? code = null, name = null, nameEn = null, description = null, descriptionEn = null, kind = null, status = null, reason = null; uint? version = null;
        Dictionary<string, string[]> errors;
        try
        {
            switch (operation, typed)
            {
                case (Operation.Create, false):
                    var createGroup = await Body<FleetGroupCreateCommand>(http); if (createGroup == null) return await Fail(400, "invalid_request");
                    (code, name, nameEn, description, descriptionEn) = (createGroup.Code, createGroup.Name, createGroup.NameEn, createGroup.Description, createGroup.DescriptionEn);
                    errors = FleetClassificationPolicy.ValidateGroup(code, name, description, null, false); break;
                case (Operation.Update, false):
                    var updateGroup = await Body<FleetGroupUpdateCommand>(http); if (updateGroup == null) return await Fail(400, "invalid_request");
                    (code, name, nameEn, description, descriptionEn, version) = (updateGroup.Code, updateGroup.Name, updateGroup.NameEn, updateGroup.Description, updateGroup.DescriptionEn, updateGroup.ExpectedVersion);
                    errors = FleetClassificationPolicy.ValidateGroup(code, name, description, version, true); break;
                case (Operation.Create, true):
                    var createType = await Body<VesselTypeCreateCommand>(http); if (createType == null) return await Fail(400, "invalid_request");
                    (code, name, nameEn, kind) = (createType.Code, createType.Name, createType.NameEn, createType.Kind);
                    errors = FleetClassificationPolicy.ValidateType(code, name, kind, null, false); break;
                case (Operation.Update, true):
                    var updateType = await Body<VesselTypeUpdateCommand>(http); if (updateType == null) return await Fail(400, "invalid_request");
                    (code, name, nameEn, version) = (updateType.Code, updateType.Name, updateType.NameEn, updateType.ExpectedVersion);
                    errors = FleetClassificationPolicy.ValidateType(code, name, null, version, true); break;
                case (Operation.Status, _):
                    var change = await Body<ClassificationStatusCommand>(http); if (change == null) return await Fail(400, "invalid_request");
                    (status, reason, version) = (change.Status, change.Reason, change.ExpectedVersion);
                    errors = VesselRegistryPolicy.ValidateStatusChange(status, reason, version); break;
                default:
                    var remove = await Body<ClassificationDeleteCommand>(http); if (remove == null) return await Fail(400, "invalid_request");
                    version = remove.ExpectedVersion;
                    errors = FleetClassificationPolicy.ValidateVersion(version); break;
            }
        }
        catch (JsonException) { return await Fail(400, "invalid_request"); }
        BilingualText.Validate(errors, "nameEn", nameEn, 120); BilingualText.Validate(errors, "descriptionEn", descriptionEn, 500);
        if (errors.Count > 0) return await Fail(400, "validation_failed", errors);
        code = code == null ? null : FleetClassificationPolicy.NormalizeCode(code); name = name?.Trim(); nameEn = BilingualText.Normalize(nameEn); descriptionEn = BilingualText.Normalize(descriptionEn);
        description = FleetClassificationPolicy.NormalizeText(description); reason = VesselRegistryPolicy.NormalizeReason(reason);
        var key = Key(http);
        if (key == null) return await Fail(400, "invalid_idempotency_key");
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new { action, id, code, name, nameEn, description, descriptionEn, kind, status, reason, version }))));
        var db = http.RequestServices.GetRequiredService<PoseidonDbContext>();

        async Task<IResult?> Replay()
        {
            var receipt = await db.CommandReceipts.AsNoTracking().SingleOrDefaultAsync(x => x.ActorId == actor.Id && x.Key == key, http.RequestAborted);
            if (receipt == null) return null;
            if (receipt.Action != action || receipt.Fingerprint != fingerprint) return await Fail(409, "idempotency_key_reused");
            http.Response.Headers["Idempotency-Replayed"] = "true";
            if (operation == Operation.Delete) return Results.NoContent();
            // The fresh authorized representation; receipts hold no business body or snapshot.
            var fresh = await ReadOne(actor, db, typed, receipt.ResourceId, http.RequestAborted);
            return fresh == null ? await Fail(404, "resource_not_found") : Results.Ok(fresh);
        }

        IFleetClassification? target = null;
        if (operation != Operation.Create)
        {
            target = await Load(db, typed, id!.Value, http.RequestAborted);
            // A lost reply to a committed delete finds no row: its own receipt answers, anything else is 404.
            if (target == null) return (operation == Operation.Delete ? await Replay() : null) ?? await Fail(404, "resource_not_found");
        }
        var replay = await Replay(); if (replay != null) return replay;
        if (target != null && target.Version != version) return await Fail(409, "version_conflict");
        if (operation == Operation.Status && target!.Status == status) return await Fail(409, "status_unchanged");
        if (operation == Operation.Delete && !FleetClassificationPolicy.CanDelete(await Referenced(db, typed, id!.Value, http.RequestAborted)))
            return await Fail(409, "resource_in_use");
        var resource = id ?? Guid.NewGuid();
        await using var transaction = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync(http.RequestAborted) : null;
        try
        {
            switch (operation)
            {
                case Operation.Create when typed:
                    db.VesselTypes.Add(new VesselType { TenantId = actor.TenantId, Id = resource, Code = code!, Name = name!, NameEn = nameEn,
                        Kind = kind == "Ship" ? VesselKind.Ship : VesselKind.Tug });
                    break;
                case Operation.Create:
                    db.FleetGroups.Add(new FleetGroup { TenantId = actor.TenantId, Id = resource, Code = code!, Name = name!, NameEn = nameEn, Description = description, DescriptionEn = descriptionEn });
                    break;
                case Operation.Update:
                    // Another code changes which requirements apply to the vessels of this type.
                    if (target is VesselType && target.Code != code) foreach (var vessel in await db.Vessels.AsNoTracking().Where(v => v.VesselTypeId == resource).Select(v => v.Id).ToArrayAsync(http.RequestAborted))
                        await ReadinessEasing.Note(db, ReadinessEasingPolicy.VesselType, vessel, vessel, new VesselTypeBefore(target.Code, resource), actor.Id, http.UtcNow(), http.RequestAborted);
                    target!.Code = code!; target.Name = name!;
                    if (target is FleetGroup group) { group.Description = description; group.NameEn = nameEn; group.DescriptionEn = descriptionEn; }
                    if (target is VesselType vesselType) vesselType.NameEn = nameEn;
                    // An accepted unchanged update is an audited touch with an xmin check.
                    db.Entry(target).Property(nameof(IFleetClassification.Name)).IsModified = true;
                    break;
                case Operation.Status:
                    target!.Status = status!; target.StatusChangedAt = http.UtcNow(); target.StatusReason = reason;
                    break;
                default:
                    db.Remove(target!);
                    break;
            }
            if (target != null) db.Entry(target).Property(nameof(IFleetClassification.Version)).OriginalValue = version!.Value;
            await db.SaveChangesAsync(http.RequestAborted);
            db.CommandReceipts.Add(new CommandReceipt { TenantId = actor.TenantId, ActorId = actor.Id, Key = key, Action = action,
                Fingerprint = fingerprint, ResourceId = resource, CommittedAt = http.UtcNow() });
            await db.SaveChangesAsync(http.RequestAborted);
            if (transaction != null) await transaction.CommitAsync(http.RequestAborted);
        }
        catch (DbUpdateConcurrencyException)
        {
            if (transaction != null) await transaction.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear();
            return await Replay() ?? await Fail(409, "version_conflict");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            if (transaction != null) await transaction.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear();
            return await Replay() ?? await Fail(409, "duplicate_code");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        {
            // A vessel took this definition between the reference check and the delete: the FK keeps it.
            if (transaction != null) await transaction.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear();
            return await Fail(409, "resource_in_use");
        }
        catch (Exception ex) when (PostgresFailure.IsDatabase(ex))
        {
            if (transaction != null) await transaction.RollbackAsync(CancellationToken.None);
            return await Fail(503, "service_unavailable");
        }
        // No independent HTTP Success before commit and no fallible audit write after it.
        if (operation == Operation.Delete) return Results.NoContent();
        db.ChangeTracker.Clear();
        var row = await ReadOne(actor, db, typed, resource, http.RequestAborted);
        return row == null ? Problem(http, 404, "resource_not_found") : Results.Ok(row);
    }

    private static async Task<IResult> Classify(HttpContext http, Guid id)
    {
        var actor = Actor(http);
        var audit = http.RequestServices.GetRequiredService<SecurityAudit>();
        async Task<IResult> Fail(int status, string code, Dictionary<string, string[]>? fields = null)
        {
            await audit.WriteAsync(http, ClassifyAction, code, resourceId: id);
            return Problem(http, status, code, fields);
        }
        await audit.WriteAsync(http, ClassifyAction, "Attempted", resourceId: id);
        // Classification is fleet master data: tenant-wide directory manager, like create and retire.
        if (!actor.CanManage) return await Fail(403, "permission_denied");
        try { await http.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(http); }
        catch (AntiforgeryValidationException) { return await Fail(403, "csrf_invalid"); }
        if (!http.Request.HasJsonContentType() || http.Request.ContentLength is > 4096) return await Fail(400, "invalid_request");
        VesselClassificationCommand? body;
        try { body = await Body<VesselClassificationCommand>(http); }
        catch (JsonException) { return await Fail(400, "invalid_request"); }
        if (body == null) return await Fail(400, "invalid_request");
        var versionErrors = FleetClassificationPolicy.ValidateVersion(body.ExpectedVersion);
        if (versionErrors.Count > 0) return await Fail(400, "validation_failed", versionErrors);
        var (groupId, typeId, version) = (body.FleetGroupId, body.VesselTypeId, body.ExpectedVersion!.Value);
        var key = Key(http);
        if (key == null) return await Fail(400, "invalid_idempotency_key");
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new { action = ClassifyAction, id, groupId, typeId, version }))));
        var db = http.RequestServices.GetRequiredService<PoseidonDbContext>();
        // Fresh object authorization precedes receipt reads, including retries after revocation.
        var target = await actor.Scope(db.Vessels).SingleOrDefaultAsync(x => x.Id == id, http.RequestAborted);
        if (target == null) return await Fail(404, "resource_not_found");
        var access = new ExactAccessRequest(ExactActionCatalog.VesselDirectoryUpdate, ExactActionCatalog.PurposeDirectoryMaintenance, target.TenantId, id);
        var decision = ExactActionAccess.Evaluate(actor, access);
        if (!decision.Allowed) return await Fail(403, "permission_denied");

        async Task<IResult?> Replay()
        {
            var receipt = await db.CommandReceipts.AsNoTracking().SingleOrDefaultAsync(x => x.ActorId == actor.Id && x.Key == key, http.RequestAborted);
            if (receipt == null) return null;
            if (receipt.Action != ClassifyAction || receipt.Fingerprint != fingerprint) return await Fail(409, "idempotency_key_reused");
            http.Response.Headers["Idempotency-Replayed"] = "true";
            var fresh = await VesselRegistryEndpoints.ReadRow(actor, db, receipt.ResourceId, http.RequestAborted);
            return fresh == null ? await Fail(404, "resource_not_found") : Results.Ok(fresh);
        }
        var replay = await Replay(); if (replay != null) return replay;
        if (target.Version != version) return await Fail(409, "version_conflict");

        ClassificationChoice? group = null, type = null;
        if (groupId is { } chosenGroup)
        {
            var found = await db.FleetGroups.AsNoTracking().Where(g => g.Id == chosenGroup).Select(g => g.Status).SingleOrDefaultAsync(http.RequestAborted);
            group = new(found != null, found, null, target.FleetGroupId == chosenGroup);
        }
        if (typeId is { } chosenType)
        {
            var found = await db.VesselTypes.AsNoTracking().Where(t => t.Id == chosenType).Select(t => new { t.Status, t.Kind }).SingleOrDefaultAsync(http.RequestAborted);
            type = new(found != null, found?.Status, found?.Kind.ToString(), target.VesselTypeId == chosenType);
        }
        var errors = FleetClassificationPolicy.ValidateClassification(target.Kind.ToString(), group, type, version);
        if (errors.Count > 0) return await Fail(400, "validation_failed", errors);

        await using var transaction = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync(http.RequestAborted) : null;
        try
        {
            // Requirements that name a vessel type stop or start to count with it: the earlier type counts until a second person confirms.
            if (target.VesselTypeId != typeId) await ReadinessEasing.Note(db, ReadinessEasingPolicy.VesselType, id, id,
                new VesselTypeBefore(await db.VesselTypes.AsNoTracking().Where(t => t.Id == target.VesselTypeId).Select(t => t.Code).SingleOrDefaultAsync(http.RequestAborted), target.VesselTypeId), actor.Id, http.UtcNow(), http.RequestAborted);
            target.FleetGroupId = groupId; target.VesselTypeId = typeId;
            db.Entry(target).Property(x => x.Version).OriginalValue = version;
            // An unchanged assignment is an audited touch with an xmin check.
            db.Entry(target).Property(x => x.FleetGroupId).IsModified = true;
            await db.SaveChangesAsync(http.RequestAborted);
            db.CommandReceipts.Add(new CommandReceipt { TenantId = actor.TenantId, ActorId = actor.Id, Key = key, Action = ClassifyAction,
                Fingerprint = fingerprint, ResourceId = id, CommittedAt = http.UtcNow() });
            await db.SaveChangesAsync(http.RequestAborted);
            // Commit-time revalidation of the exact action and the live vessel scope (as the directory vessel update).
            if (!await ExactActionAccess.VesselWriteHoldsBeforeCommit(http, db, decision, access, actor))
            {
                if (transaction != null) { await transaction.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear(); }
                return await Fail(403, "permission_denied");
            }
            if (transaction != null) await transaction.CommitAsync(http.RequestAborted);
        }
        catch (DbUpdateConcurrencyException)
        {
            if (transaction != null) await transaction.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear();
            return await Replay() ?? await Fail(409, "version_conflict");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        {
            // The chosen definition was deleted meanwhile (or its kind no longer matches): re-read and choose again.
            if (transaction != null) await transaction.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear();
            return await Fail(409, "version_conflict");
        }
        catch (Exception ex) when (PostgresFailure.IsDatabase(ex))
        {
            if (transaction != null) await transaction.RollbackAsync(CancellationToken.None);
            return await Fail(503, "service_unavailable");
        }
        db.ChangeTracker.Clear();
        var row = await VesselRegistryEndpoints.ReadRow(actor, db, id, http.RequestAborted);
        return row == null ? Problem(http, 404, "resource_not_found") : Results.Ok(row);
    }
}
