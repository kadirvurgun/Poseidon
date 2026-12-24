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

// UXF-10 "Bildirim yükseltme kuralları" (/app/notification-escalation, UXF-07 rank 8): grid + New / View / Edit / Delete of tenant escalation rule
// DEFINITIONS (NotificationEscalationRulePolicy). Modelled on UXF-05 IntegrationProfileEndpoints: CSRF, Idempotency-Key receipts, expectedVersion,
// attributed SecurityAudit before any change and the audited SaveChanges path only. Reading needs notification.read; every change notification.manage
// with tenant-wide manage scope of a human membership. FINAL-CLEANUP-20261223: the notification engine reads the in-force rules of the maintenance
// notice families for notices without an operator escalation route. REST-BACKEND-20261224: DueNoticeEvaluator reads the in-force rules of the
// due-notice families (certificates, drills, training, temporary MoC) for reminders whose reminder rule has no escalation role of its own.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NotificationEscalationRuleCommand(string? Name, string? SourceKind, string? MinSeverity, int? WaitMinutes, string? TargetKind, Guid? TargetRoleId,
    Guid? TargetMembershipId, bool? Active, string? Notes, uint? ExpectedVersion)
{ public override string ToString() => nameof(NotificationEscalationRuleCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NotificationEscalationRuleVersionCommand(uint? ExpectedVersion);

// TargetName is the tenant role name, the person's display name, or null (system bundles are named by the client from TargetCode).
public sealed record NotificationEscalationRuleDto(Guid Id, string Name, string SourceKind, string MinSeverity, int WaitMinutes, string TargetKind, Guid? TargetRoleId,
    Guid? TargetMembershipId, string? TargetCode, string? TargetName, bool TargetAvailable, bool Active, string? Notes, long Revision, uint Version, string Provenance,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool CanManage);
public sealed record NotificationEscalationRulePageDto(NotificationEscalationRuleDto[] Items, int Offset, int Limit, int Total, bool CanManage, bool EngineReadsRules);
public sealed record EscalationRoleOptionDto(Guid Id, string Code, string? Name, bool System);
public sealed record EscalationPersonOptionDto(Guid MembershipId, string? DisplayName);
public sealed record NotificationEscalationRuleOptionsDto(string[] SourceKinds, string[] Severities, string[] TargetKinds, int MinimumWaitMinutes, int MaximumWaitMinutes,
    EscalationRoleOptionDto[] Roles, EscalationPersonOptionDto[] People, bool CanManage, bool EngineReadsRules);

public static class NotificationEscalationRuleEndpoints
{
    private enum Operation { Create, Update, Delete }
    private const string ReadAction = "EscalationRuleRead";
    // Stated in every answer: the engines read the in-force rules of every notice family (EngineSourceKinds).
    private const bool EngineReadsRules = true;
    private const string CommandDescription = "Notification administrator (notification.manage, tenant-wide manage, human membership) only; antiforgery and a 16–80 character Idempotency-Key required; " +
        "updates and deletes require expectedVersion (stale ⇒ 409 version_conflict). The notification engine applies in-force rules of the MAINTENANCE_DUE, MAINTENANCE_REVIEW_REQUIRED and ANY kinds to notices without an operator escalation route; the due-notice check applies in-force rules of the certificate, drill, training and temporary MoC kinds (and ANY) to reminders whose reminder rule has no escalation role.";

    public static void MapNotificationEscalationRules(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/notification-escalation-rules").RequireAuthorization("DirectoryRead");
        g.MapGet("", List).WithName("ListNotificationEscalationRules")
            .WithDescription("Rule grid: q searches the name; active true|false|all; sourceKind; sort name|sourceKind|minSeverity|waitMinutes|active|updatedAt; dir asc|desc; offset/limit (1-100). engineReadsRules is true: in-force rules of every kind are applied (maintenance notices by the notification engine, certificate/drill/training/MoC reminders by the due-notice check).")
            .Produces<NotificationEscalationRulePageDto>().Produces(400).Produces(401).Produces(403).Produces(503);
        g.MapGet("/options", Options).WithName("NotificationEscalationRuleOptions")
            .WithDescription("Closed notice kinds, severities and target kinds, the wait window, the roles (fixed system bundles and published, not retired tenant roles) and the active people of the tenant.")
            .Produces<NotificationEscalationRuleOptionsDto>().Produces(401).Produces(403);
        g.MapGet("/{id:guid}", Get).WithName("GetNotificationEscalationRule").Produces<NotificationEscalationRuleDto>().Produces(401).Produces(403).Produces(404);
        Command(app.MapPost("/api/v1/notification-escalation-rules", (HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, Operation.Create, null)),
            "CreateNotificationEscalationRule", "Create a rule (name unique in the tenant ⇒ 409 duplicate_name). Every field but notes is required; waitMinutes 5-43200; a ROLE target names a system bundle or a published tenant role, a PERSON target an active membership (otherwise 422 escalation_target_unavailable).")
            .Accepts<NotificationEscalationRuleCommand>("application/json").Produces<NotificationEscalationRuleDto>();
        Command(app.MapPut("/api/v1/notification-escalation-rules/{id:guid}", (Guid id, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, Operation.Update, id)),
            "UpdateNotificationEscalationRule", "Edit a rule, including switching it in or out of force (active). A synthetic example becomes the editor's own declaration.")
            .Accepts<NotificationEscalationRuleCommand>("application/json").Produces<NotificationEscalationRuleDto>();
        Command(app.MapDelete("/api/v1/notification-escalation-rules/{id:guid}", (Guid id, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, Operation.Delete, id)),
            "DeleteNotificationEscalationRule", "Delete a rule. Notices it already escalated keep its id as history; an open TargetUnavailable issue it caused is withdrawn at the next engine run.")
            .Accepts<NotificationEscalationRuleVersionCommand>("application/json").Produces(204);
    }

    private static RouteHandlerBuilder Command(RouteHandlerBuilder route, string name, string description) =>
        route.RequireAuthorization("DirectoryRead").WithName(name).WithSummary(name).WithDescription(description + " " + CommandDescription)
            .ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).ProducesProblem(422).Produces(401).Produces(503);

    private static TrustedActor? Actor(HttpContext http) => http.RequestServices.GetRequiredService<ActorResolver>().Resolve(http.User);
    internal static bool CanRead(TrustedActor? a) => a != null && a.CanRead && a.HasWriteAttribution && a.Permissions.Contains("notification.read");
    internal static bool CanManage(HttpContext h, TrustedActor? a) => CanRead(a) && a!.TenantWideManage && a.Permissions.Contains("notification.manage") && HumanMembership.Is(h, a);
    private static string CommandAction(Operation operation) => "EscalationRule" + operation switch { Operation.Create => "Create", Operation.Update => "Update", _ => "Delete" };

    private sealed record Targets(Dictionary<Guid, (string Code, string? Name)> Roles, Dictionary<Guid, string?> People);

    // Option list size for the person picker of an administrator. Validation and display never depend on it: they look up the exact memberships by id.
    private const int PersonOptionLimit = 1000;

    // Role targets: the fixed system bundles and the published, not retired, operator tenant roles. Person targets: the active memberships among
    // personIds (looked up by id, so a valid person is never missed); with listPeople the first PersonOptionLimit active people by name instead.
    private static async Task<Targets> TargetsAsync(PoseidonDbContext db, IReadOnlyCollection<Guid> personIds, CancellationToken ct, bool listPeople = false)
    {
        var roles = MembershipRoleBundles.All.ToDictionary(b => b.RoleId, b => (b.Code, (string?)null));
        foreach (var r in await db.TenantRoles.AsNoTracking().Where(r => r.PublishedRevision != null && r.RetiredAt == null && r.Provenance == "Operator")
            .OrderBy(r => r.Code).Take(TenantRolePolicy.MaximumRolesPerTenant).Select(r => new { r.Id, r.Code, r.Name }).ToArrayAsync(ct))
            roles[r.Id] = (r.Code, r.Name);
        if (!listPeople && personIds.Count == 0) return new(roles, []);
        var ids = personIds.Distinct().ToArray();
        var active = db.AccountMemberships.AsNoTracking().Where(m => m.Status == "Active");
        if (!listPeople) active = active.Where(m => ids.Contains(m.Id));
        var named = active.GroupJoin(db.AccountProfiles.AsNoTracking(), m => m.AccountId, p => p.AccountId, (m, p) => new { m, p })
            .SelectMany(x => x.p.DefaultIfEmpty(), (x, p) => new { x.m.Id, Name = p == null ? null : p.DisplayName });
        var people = listPeople ? await named.OrderBy(x => x.Name).ThenBy(x => x.Id).Take(PersonOptionLimit).ToArrayAsync(ct) : await named.ToArrayAsync(ct);
        return new(roles, people.GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First().Name));
    }

    private static Guid[] PersonIds(IEnumerable<NotificationEscalationRule> rules) =>
        [.. rules.Where(r => r.TargetMembershipId != null).Select(r => r.TargetMembershipId!.Value).Distinct()];

    // A reader without manage sees only that a rule targets a person: no display name and no membership id (the people list is hidden from readers too).
    private static NotificationEscalationRuleDto Dto(NotificationEscalationRule r, Targets targets, bool manage)
    {
        string? code = null, name = null; var available = false;
        if (r.TargetRoleId is { } role && targets.Roles.TryGetValue(role, out var found)) { (code, name, available) = (found.Code, found.Name, true); }
        if (r.TargetMembershipId is { } person && targets.People.TryGetValue(person, out var display)) { (name, available) = (manage ? display : null, true); }
        return new(r.Id, r.Name, r.SourceKind, r.MinSeverity, r.WaitMinutes, r.TargetKind, r.TargetRoleId, manage ? r.TargetMembershipId : null, code, name, available, r.Active, r.Notes,
            r.Revision, r.Version, r.Provenance, r.CreatedAt, r.UpdatedAt, manage);
    }

    private static async Task<NotificationEscalationRuleDto?> ReadOne(HttpContext http, PoseidonDbContext db, Guid id, CancellationToken ct)
    {
        var row = await db.NotificationEscalationRules.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        return row == null ? null : Dto(row, await TargetsAsync(db, PersonIds([row]), ct), CanManage(http, Actor(http)));
    }

    private static async Task<IResult> Get(Guid id, HttpContext http, PoseidonDbContext db, SecurityAudit audit)
    {
        if (!CanRead(Actor(http))) { await audit.WriteAsync(http, ReadAction, "Denied", resourceId: id); return Results.Json(new { code = "permission_denied" }, statusCode: 403); }
        var row = await ReadOne(http, db, id, http.RequestAborted);
        await audit.WriteAsync(http, ReadAction, row == null ? "NotFound" : "Success", resourceId: id);
        return row == null ? Results.NotFound(new { code = "resource_not_found" }) : Results.Ok(row);
    }

    private static async Task<IResult> Options(HttpContext http, PoseidonDbContext db, SecurityAudit audit)
    {
        var actor = Actor(http);
        if (!CanRead(actor)) { await audit.WriteAsync(http, ReadAction, "Denied"); return Results.Json(new { code = "permission_denied" }, statusCode: 403); }
        var manage = CanManage(http, actor);
        var targets = await TargetsAsync(db, [], http.RequestAborted, listPeople: manage);
        await audit.WriteAsync(http, ReadAction, "Success");
        return Results.Ok(new NotificationEscalationRuleOptionsDto(NotificationEscalationRulePolicy.SourceKinds, NotificationEscalationRulePolicy.Severities,
            NotificationEscalationRulePolicy.TargetKinds, NotificationEscalationRulePolicy.MinimumWaitMinutes, NotificationEscalationRulePolicy.MaximumWaitMinutes,
            [.. targets.Roles.Select(r => new EscalationRoleOptionDto(r.Key, r.Value.Code, r.Value.Name, r.Value.Name == null)).OrderBy(r => !r.System).ThenBy(r => r.Code, StringComparer.Ordinal)],
            // People are listed to an administrator who can choose them; a reader sees the chosen person on the rule only.
            manage ? [.. targets.People.Select(p => new EscalationPersonOptionDto(p.Key, p.Value))] : [], manage, EngineReadsRules));
    }

    private static async Task<IResult> List(HttpContext http, PoseidonDbContext db, SecurityAudit audit, int? offset, int? limit, string? q, string? active, string? sourceKind,
        string? sort, string? dir)
    {
        async Task<IResult> Invalid(string code) { await audit.WriteAsync(http, ReadAction, "Invalid"); return Results.BadRequest(new { code }); }
        var actor = Actor(http);
        if (!CanRead(actor)) { await audit.WriteAsync(http, ReadAction, "Denied"); return Results.Json(new { code = "permission_denied" }, statusCode: 403); }
        if (!VesselRegistryPolicy.IsSearch(q)) return await Invalid("invalid_search");
        if (offset is < 0 or > 100000 || limit is < 1 or > 100) return await Invalid("invalid_pagination");
        if (active != null && active is not ("all" or "true" or "false") || sourceKind != null && sourceKind != "all" && !NotificationEscalationRulePolicy.IsSourceKind(sourceKind) ||
            sort != null && !NotificationEscalationRulePolicy.SortKeys.Contains(sort) || dir != null && dir is not ("asc" or "desc"))
            return await Invalid("invalid_filter");
        var (skip, take) = (offset ?? 0, limit ?? 25);
        var query = db.NotificationEscalationRules.AsNoTracking();
        var search = q?.Trim() ?? "";
        if (search != "") { var upper = search.ToUpperInvariant(); query = query.Where(x => x.Name.ToUpper().Contains(upper)); }
        if (active is "true" or "false") { var on = active == "true"; query = query.Where(x => x.Active == on); }
        if (NotificationEscalationRulePolicy.IsSourceKind(sourceKind)) query = query.Where(x => x.SourceKind == sourceKind);
        var descending = dir == "desc";
        var ordered = (sort ?? "name") switch
        {
            "sourceKind" => descending ? query.OrderByDescending(x => x.SourceKind) : query.OrderBy(x => x.SourceKind),
            // Severity order (NotificationEscalationRulePolicy.Rank: Info < Warning < Critical), not the text of the code.
            "minSeverity" => descending ? query.OrderByDescending(x => x.MinSeverity == NotificationEscalationRulePolicy.Critical ? 2 : x.MinSeverity == NotificationEscalationRulePolicy.Warning ? 1 : 0)
                : query.OrderBy(x => x.MinSeverity == NotificationEscalationRulePolicy.Critical ? 2 : x.MinSeverity == NotificationEscalationRulePolicy.Warning ? 1 : 0),
            "waitMinutes" => descending ? query.OrderByDescending(x => x.WaitMinutes) : query.OrderBy(x => x.WaitMinutes),
            "active" => descending ? query.OrderByDescending(x => x.Active) : query.OrderBy(x => x.Active),
            "updatedAt" => descending ? query.OrderByDescending(x => x.UpdatedAt) : query.OrderBy(x => x.UpdatedAt),
            _ => descending ? query.OrderByDescending(x => x.Name) : query.OrderBy(x => x.Name)
        };
        var total = await query.CountAsync(http.RequestAborted);
        var page = await ordered.ThenBy(x => x.Name).ThenBy(x => x.Id).Skip(skip).Take(take).ToArrayAsync(http.RequestAborted);
        var manage = CanManage(http, actor);
        var targets = await TargetsAsync(db, PersonIds(page), http.RequestAborted);
        await audit.WriteAsync(http, ReadAction, "Success");
        return Results.Ok(new NotificationEscalationRulePageDto([.. page.Select(r => Dto(r, targets, manage))], skip, take, total, manage, EngineReadsRules));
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

    internal static EscalationRuleInput Input(NotificationEscalationRuleCommand c) =>
        new(c.Name, c.SourceKind, c.MinSeverity, c.WaitMinutes, c.TargetKind, c.TargetRoleId, c.TargetMembershipId, c.Active, c.Notes);

    private static async Task<IResult> Execute(HttpContext http, Operation operation, Guid? id)
    {
        var actor = Actor(http);
        var audit = http.RequestServices.GetRequiredService<SecurityAudit>();
        var action = CommandAction(operation);
        async Task<IResult> Fail(int status, string code, Dictionary<string, string[]>? fields = null)
        {
            await audit.WriteAsync(http, action, code, resourceId: id);
            if (code == NotificationEscalationRulePolicy.DuplicateName && fields == null) fields = new() { ["name"] = [code] };
            return Problem(http, status, code, fields);
        }
        // Metadata audit persists before parsing or changing business data. Never labelled Success.
        await audit.WriteAsync(http, action, "Attempted", resourceId: id);
        if (actor == null || !CanManage(http, actor)) return await Fail(403, "permission_denied");
        try { await http.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(http); }
        catch (AntiforgeryValidationException) { return await Fail(403, "csrf_invalid"); }
        if (!http.Request.HasJsonContentType() || http.Request.ContentLength is > 16384) return await Fail(400, "invalid_request");
        NotificationEscalationRuleCommand? content = null; uint? version;
        Dictionary<string, string[]> errors;
        try
        {
            if (operation == Operation.Delete)
            {
                var remove = await Body<NotificationEscalationRuleVersionCommand>(http); if (remove == null) return await Fail(400, "invalid_request");
                version = remove.ExpectedVersion;
                errors = version is null or 0 ? new() { ["expectedVersion"] = ["required"] } : [];
            }
            else
            {
                content = await Body<NotificationEscalationRuleCommand>(http); if (content == null) return await Fail(400, "invalid_request");
                version = content.ExpectedVersion;
                errors = NotificationEscalationRulePolicy.Validate(Input(content), version, operation == Operation.Update);
            }
        }
        catch (JsonException) { return await Fail(400, "invalid_request"); }
        if (errors.Count > 0) return await Fail(400, "validation_failed", errors);
        var key = Key(http);
        if (key == null) return await Fail(400, "invalid_idempotency_key");
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            action, id, name = content?.Name?.Trim(), content?.SourceKind, content?.MinSeverity, content?.WaitMinutes, content?.TargetKind, content?.TargetRoleId,
            content?.TargetMembershipId, content?.Active, notes = Trimmed(content?.Notes), version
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

        NotificationEscalationRule? target = null;
        if (operation != Operation.Create)
        {
            target = await db.NotificationEscalationRules.SingleOrDefaultAsync(x => x.Id == id!.Value, ct);
            if (target == null) return (operation == Operation.Delete ? await Replay() : null) ?? await Fail(404, "resource_not_found");
        }
        var replay = await Replay(); if (replay != null) return replay;
        if (target != null && target.Version != version) return await Fail(409, "version_conflict");
        if (content != null)
        {
            // The target must exist in this tenant now: a published, not retired role (or a fixed system bundle), or an active membership.
            var targets = await TargetsAsync(db, content.TargetMembershipId is { } person ? [person] : [], ct);
            var exists = content.TargetKind == NotificationEscalationRulePolicy.RoleTarget ? targets.Roles.ContainsKey(content.TargetRoleId!.Value) : targets.People.ContainsKey(content.TargetMembershipId!.Value);
            if (!exists) return await Fail(422, NotificationEscalationRulePolicy.TargetUnavailable,
                new() { [content.TargetKind == NotificationEscalationRulePolicy.RoleTarget ? "targetRoleId" : "targetMembershipId"] = [NotificationEscalationRulePolicy.TargetUnavailable] });
            if (operation == Operation.Create && await db.NotificationEscalationRules.CountAsync(ct) >= NotificationEscalationRulePolicy.MaximumRulesPerTenant)
                return await Fail(409, NotificationEscalationRulePolicy.RuleLimit);
        }
        var now = http.UtcNow();
        var resource = id ?? Guid.NewGuid();
        await using var transaction = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync(ct) : null;
        try
        {
            switch (operation)
            {
                case Operation.Create:
                    var created = new NotificationEscalationRule { TenantId = actor.TenantId, Id = resource, Name = content!.Name!.Trim(), SourceKind = content.SourceKind!,
                        MinSeverity = content.MinSeverity!, TargetKind = content.TargetKind!, CreatedBy = actor.Id.ToString("D"), CreatedAt = now, UpdatedAt = now };
                    Apply(created, content);
                    db.NotificationEscalationRules.Add(created);
                    break;
                case Operation.Update:
                    target!.Name = content!.Name!.Trim(); target.SourceKind = content.SourceKind!; target.MinSeverity = content.MinSeverity!; target.TargetKind = content.TargetKind!;
                    Apply(target, content);
                    // A person's edit makes a synthetic example their own declaration.
                    target.Provenance = "UserDeclaredUnverified"; target.UpdatedBy = actor.Id.ToString("D"); target.UpdatedAt = now; target.Revision = checked(target.Revision + 1);
                    break;
                default:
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
            return await Replay() ?? await Fail(409, NotificationEscalationRulePolicy.DuplicateName);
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

    private static void Apply(NotificationEscalationRule r, NotificationEscalationRuleCommand c)
    {
        r.WaitMinutes = c.WaitMinutes!.Value; r.Active = c.Active!.Value; r.Notes = Trimmed(c.Notes);
        r.TargetRoleId = c.TargetKind == NotificationEscalationRulePolicy.RoleTarget ? c.TargetRoleId : null;
        r.TargetMembershipId = c.TargetKind == NotificationEscalationRulePolicy.PersonTarget ? c.TargetMembershipId : null;
    }
}
