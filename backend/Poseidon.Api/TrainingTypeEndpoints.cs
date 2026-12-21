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

// MD-03 "Tanımlamalar › Eğitim tipleri": the tenant's typed training type catalog (grid + New/View/Edit/Delete, deactivate/reactivate).
// Modelled on MD-04 PartCatalogEndpoints / MD-02 FleetClassificationEndpoints: tenant-wide directory manager writes, CSRF,
// Idempotency-Key receipts, expectedVersion, audited SaveChanges only. A used type is deactivated, never deleted (409 resource_in_use),
// and keeps its code (409 code_in_use). The catalog is the company's declaration, never an approved STCW catalog.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TrainingTypeCreateCommand(string? Code, string? Name, string? Category, int? ValidityMonths, string? Notes, string? NameEn = null, string? NotesEn = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TrainingTypeUpdateCommand(string? Code, string? Name, string? Category, int? ValidityMonths, string? Notes, uint? ExpectedVersion, string? NameEn = null, string? NotesEn = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TrainingTypeStatusCommand(string? Status, string? Reason, uint? ExpectedVersion);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TrainingTypeDeleteCommand(uint? ExpectedVersion);

public sealed record TrainingTypeDto(Guid Id, string Code, string Name, string Category, int? ValidityMonths, string? Notes, string Status,
    DateTimeOffset? StatusChangedAt, string? StatusReason, long Revision, uint Version, bool CanManage, bool CanDelete, string? NameEn, string? NotesEn = null);
public sealed record TrainingTypePageDto(TrainingTypeDto[] Items, int Offset, int Limit, int Total);
// MD-03 remainder: the catalog type a matrix requirement or HR plan item references, with its status so an inactive type is shown as such.
public sealed record TrainingTypeRefDto(Guid Id, string Code, string Name, string Status);

public static class TrainingTypeEndpoints
{
    private enum Operation { Create, Update, Status, Delete }
    private const string ReadAction = "TrainingTypeRead";
    private const string CommandDescription = "Tenant-wide directory manager only; antiforgery and a 16–80 character Idempotency-Key required; " +
        "updates, status changes and deletes require expectedVersion (stale ⇒ 409 version_conflict). Replay returns the fresh representation.";

    public static void MapTrainingTypes(this IEndpointRouteBuilder app)
    {
        var types = app.MapGroup("/api/v1/training-types").RequireAuthorization("DirectoryRead");
        types.MapGet("", List).WithName("ListTrainingTypes")
            .WithDescription("Tenant training type grid: q searches code and name; category Stcw|Company|Familiarization|Other; status Active|Inactive|all; sort code|name|category|validityMonths|status.")
            .Produces<TrainingTypePageDto>().Produces(400).Produces(401).Produces(403).Produces(503);
        types.MapGet("/{id:guid}", Get).WithName("GetTrainingType")
            .Produces<TrainingTypeDto>().Produces(401).Produces(403).Produces(404).Produces(503);
        Command(app.MapPost("/api/v1/training-types", (HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, Operation.Create, null)),
            "CreateTrainingType", "Create a training type (code unique per tenant ⇒ 409 duplicate_code; validityMonths optional, null = not recorded).")
            .Accepts<TrainingTypeCreateCommand>("application/json").Produces<TrainingTypeDto>();
        Command(app.MapPut("/api/v1/training-types/{id:guid}", (Guid id, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, Operation.Update, id)),
            "UpdateTrainingType", "Edit a training type; the code of a referenced type cannot change ⇒ 409 code_in_use.")
            .Accepts<TrainingTypeUpdateCommand>("application/json").Produces<TrainingTypeDto>();
        Command(app.MapPost("/api/v1/training-types/{id:guid}/status", (Guid id, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, Operation.Status, id)),
            "ChangeTrainingTypeStatus", "Deactivate (reason of 3–500 characters) or reactivate a training type; same status ⇒ 409 status_unchanged.")
            .Accepts<TrainingTypeStatusCommand>("application/json").Produces<TrainingTypeDto>();
        Command(app.MapDelete("/api/v1/training-types/{id:guid}", (Guid id, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, Operation.Delete, id)),
            "DeleteTrainingType", "Delete an unused training type; a type that a competence matrix requirement or a training plan item references ⇒ 409 resource_in_use (deactivate it instead).")
            .Accepts<TrainingTypeDeleteCommand>("application/json").Produces(204);
    }

    private static RouteHandlerBuilder Command(RouteHandlerBuilder route, string name, string description) =>
        route.RequireAuthorization("DirectoryRead").WithName(name).WithSummary(name).WithDescription(description + " " + CommandDescription)
            .ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).Produces(401).Produces(503);

    private static TrustedActor Actor(HttpContext http) => http.RequestServices.GetRequiredService<ActorResolver>().Resolve(http.User)!;
    private static string CommandAction(Operation operation) => "TrainingType" + operation switch
    {
        Operation.Create => "Create", Operation.Update => "Update", Operation.Status => "StatusChange", _ => "Delete"
    };

    // A type is "in use" when a crew competence matrix requirement or an HR training plan item references it: by its id (MD-03
    // remainder: RESTRICT foreign key, so the database refuses the delete as well), or - for a row written before the link existed
    // and still unlinked - by a code text (matrix TRAINING/FAMILIARIZATION Reference, plan item RequirementCode; trimmed,
    // case-insensitive, tenant-wide under the query filter, any vessel, any state).
    // QA 13.12.2026: a plan item created from a matrix gap carries the requirement TYPE ("TRAINING", "CERTIFICATE", ...) as its
    // RequirementCode; its real reference is the matrix row, already checked. Those type words never mark a catalog type as used.
    // The pre-write check gives the 409 answer; a reference saved in between is caught by the foreign key (delete) and answered the same.
    private static async Task<bool> Referenced(PoseidonDbContext db, TrainingType type, CancellationToken ct) =>
        (await ReferencedIds(db, [type], ct)).Contains(type.Id);

    // Two queries per source table for a whole page (linked ids, then legacy code texts); QA 13.12.2026: was two queries per row.
    private static async Task<HashSet<Guid>> ReferencedIds(PoseidonDbContext db, TrainingType[] types, CancellationToken ct)
    {
        if (types.Length == 0) return [];
        var ids = types.Select(t => t.Id).ToArray();
        var linked = await db.CrewCompetenceRequirements.Where(x => x.TrainingTypeId != null && ids.Contains(x.TrainingTypeId!.Value))
            .Select(x => x.TrainingTypeId!.Value).Distinct().ToListAsync(ct);
        linked.AddRange(await db.HrTrainingPlanItems.Where(x => x.TrainingTypeId != null && ids.Contains(x.TrainingTypeId!.Value))
            .Select(x => x.TrainingTypeId!.Value).Distinct().ToListAsync(ct));
        var codes = types.Select(t => t.Code).ToArray();
        var matrix = await db.CrewCompetenceRequirements.Where(x => x.TrainingTypeId == null)
            .Where(x => x.RequirementType == CrewRequirementTypes.Training || x.RequirementType == CrewRequirementTypes.Familiarization)
            .Select(x => x.Reference.Trim().ToUpper()).Where(r => codes.Contains(r)).Distinct().ToListAsync(ct);
        var planCodes = codes.Where(c => !CrewRequirementTypes.All.Contains(c)).ToArray();
        var plan = planCodes.Length == 0 ? [] : await db.HrTrainingPlanItems.Where(x => x.TrainingTypeId == null && x.RequirementCode != null)
            .Select(x => x.RequirementCode!.Trim().ToUpper()).Where(r => planCodes.Contains(r)).Distinct().ToListAsync(ct);
        var byCode = matrix.Concat(plan).ToHashSet(StringComparer.Ordinal);
        return [.. linked, .. types.Where(t => byCode.Contains(t.Code)).Select(t => t.Id)];
    }

    // The referenced types of a page of matrix requirements or plan items, read under the caller's tenant filter.
    internal static async Task<Dictionary<Guid, TrainingTypeRefDto>> Refs(PoseidonDbContext db, IEnumerable<Guid?> ids, CancellationToken ct)
    {
        var wanted = ids.Where(x => x != null).Select(x => x!.Value).Distinct().ToArray();
        if (wanted.Length == 0) return [];
        return await db.TrainingTypes.AsNoTracking().Where(t => wanted.Contains(t.Id))
            .ToDictionaryAsync(t => t.Id, t => new TrainingTypeRefDto(t.Id, t.Code, t.Name, t.Status), ct);
    }

    // A selection on a matrix requirement or a plan item: the type must be the caller tenant's (the query filter hides any other) and
    // Active, unless the record already carries it (an existing row keeps a deactivated type). Rejection is a TrainingTypePolicy code.
    internal static async Task<(TrainingTypeRefDto? Type, string? Rejection)> Choose(PoseidonDbContext db, Guid id, Guid? current, CancellationToken ct)
    {
        var found = await db.TrainingTypes.AsNoTracking().Where(t => t.Id == id)
            .Select(t => new TrainingTypeRefDto(t.Id, t.Code, t.Name, t.Status)).SingleOrDefaultAsync(ct);
        var rejection = TrainingTypePolicy.SelectionRejection(new TrainingTypeChoice(found != null, found?.Status, current == id));
        return (rejection == null ? found : null, rejection);
    }

    private static TrainingTypeDto Dto(TrustedActor actor, TrainingType t, bool referenced) => new(t.Id, t.Code, t.Name, t.Category, t.ValidityMonths,
        t.Notes, t.Status, t.StatusChangedAt, t.StatusReason, t.Revision, t.Version, actor.CanManage, actor.CanManage && TrainingTypePolicy.CanDelete(referenced), t.NameEn, t.NotesEn);

    private static async Task<TrainingTypeDto?> ReadOne(TrustedActor actor, PoseidonDbContext db, Guid id, CancellationToken ct)
    {
        var row = await db.TrainingTypes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        return row == null ? null : Dto(actor, row, actor.CanManage && await Referenced(db, row, ct));
    }

    private static async Task<IResult> Get(Guid id, HttpContext http, PoseidonDbContext db, SecurityAudit audit)
    {
        var row = await ReadOne(Actor(http), db, id, http.RequestAborted);
        await audit.WriteAsync(http, ReadAction, row == null ? "NotFound" : "Success", resourceId: id);
        return row == null ? Results.NotFound(new { code = "resource_not_found" }) : Results.Ok(row);
    }

    private static async Task<IResult> List(HttpContext http, PoseidonDbContext db, SecurityAudit audit, int? offset, int? limit, string? q,
        string? category, string? status, string? sort, string? dir)
    {
        async Task<IResult> Invalid(string code) { await audit.WriteAsync(http, ReadAction, "Invalid"); return Results.BadRequest(new { code }); }
        if (!VesselRegistryPolicy.IsSearch(q)) return await Invalid("invalid_search");
        if (offset is < 0 or > 100000 || limit is < 1 or > 100) return await Invalid("invalid_pagination");
        if ((status != null && status != "all" && !TrainingTypePolicy.IsStatus(status)) || (category != null && category != "all" && !TrainingTypePolicy.IsCategory(category)) ||
            (sort != null && !TrainingTypePolicy.SortKeys.Contains(sort)) || (dir != null && dir is not ("asc" or "desc")))
            return await Invalid("invalid_filter");
        var (skip, take) = (offset ?? 0, limit ?? 25);
        var actor = Actor(http);
        var query = db.TrainingTypes.AsNoTracking();
        var search = q?.Trim() ?? "";
        if (search != "")
        {
            // Codes are stored upper-case; names match case-insensitively in SQL (EF escapes the LIKE pattern).
            var upper = search.ToUpperInvariant();
            query = query.Where(x => x.Code.Contains(upper) || x.Name.ToUpper().Contains(upper));
        }
        if (TrainingTypePolicy.IsCategory(category)) query = query.Where(x => x.Category == category);
        if (status is TrainingTypePolicy.Active or TrainingTypePolicy.Inactive) query = query.Where(x => x.Status == status);
        var descending = dir == "desc";
        var ordered = (sort ?? "code") switch
        {
            "name" => descending ? query.OrderByDescending(x => x.Name) : query.OrderBy(x => x.Name),
            "category" => descending ? query.OrderByDescending(x => x.Category) : query.OrderBy(x => x.Category),
            "validityMonths" => descending ? query.OrderByDescending(x => x.ValidityMonths) : query.OrderBy(x => x.ValidityMonths),
            "status" => descending ? query.OrderByDescending(x => x.Status) : query.OrderBy(x => x.Status),
            _ => descending ? query.OrderByDescending(x => x.Code) : query.OrderBy(x => x.Code)
        };
        var total = await query.CountAsync(http.RequestAborted);
        var page = await ordered.ThenBy(x => x.Code).ThenBy(x => x.Id).Skip(skip).Take(take).ToArrayAsync(http.RequestAborted);
        var items = new List<TrainingTypeDto>(page.Length);
        var used = actor.CanManage ? await ReferencedIds(db, page, http.RequestAborted) : [];
        foreach (var row in page) items.Add(Dto(actor, row, actor.CanManage && used.Contains(row.Id)));
        await audit.WriteAsync(http, ReadAction, "Success");
        return Results.Ok(new TrainingTypePageDto([.. items], skip, take, total));
    }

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
            if (buffer.Length + read > 8192) return null;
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

    private static async Task<IResult> Execute(HttpContext http, Operation operation, Guid? id)
    {
        var actor = Actor(http);
        var audit = http.RequestServices.GetRequiredService<SecurityAudit>();
        var action = CommandAction(operation);
        async Task<IResult> Fail(int status, string code, Dictionary<string, string[]>? fields = null)
        {
            await audit.WriteAsync(http, action, code, resourceId: id);
            if (code is "duplicate_code" or "code_in_use" && fields == null) fields = new() { ["code"] = [code] };
            return Problem(http, status, code, fields);
        }
        // Metadata audit persists before parsing or changing business data. Never labelled Success.
        await audit.WriteAsync(http, action, "Attempted", resourceId: id);
        if (!actor.CanManage) return await Fail(403, "permission_denied");
        try { await http.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(http); }
        catch (AntiforgeryValidationException) { return await Fail(403, "csrf_invalid"); }
        if (!http.Request.HasJsonContentType() || http.Request.ContentLength is > 8192) return await Fail(400, "invalid_request");
        string? code = null, name = null, nameEn = null, category = null, notes = null, notesEn = null, status = null, reason = null; int? validity = null; uint? version = null;
        Dictionary<string, string[]> errors;
        try
        {
            switch (operation)
            {
                case Operation.Create:
                    var create = await Body<TrainingTypeCreateCommand>(http); if (create == null) return await Fail(400, "invalid_request");
                    (code, name, nameEn, category, validity, notes, notesEn) = (create.Code, create.Name, create.NameEn, create.Category, create.ValidityMonths, create.Notes, create.NotesEn);
                    errors = TrainingTypePolicy.Validate(code, name, category, validity, notes, null, false); break;
                case Operation.Update:
                    var update = await Body<TrainingTypeUpdateCommand>(http); if (update == null) return await Fail(400, "invalid_request");
                    (code, name, nameEn, category, validity, notes, notesEn, version) = (update.Code, update.Name, update.NameEn, update.Category, update.ValidityMonths, update.Notes, update.NotesEn, update.ExpectedVersion);
                    errors = TrainingTypePolicy.Validate(code, name, category, validity, notes, version, true); break;
                case Operation.Status:
                    var change = await Body<TrainingTypeStatusCommand>(http); if (change == null) return await Fail(400, "invalid_request");
                    (status, reason, version) = (change.Status, change.Reason, change.ExpectedVersion);
                    errors = TrainingTypePolicy.ValidateStatusChange(status, reason, version); break;
                default:
                    var remove = await Body<TrainingTypeDeleteCommand>(http); if (remove == null) return await Fail(400, "invalid_request");
                    version = remove.ExpectedVersion;
                    errors = TrainingTypePolicy.ValidateVersion(version); break;
            }
        }
        catch (JsonException) { return await Fail(400, "invalid_request"); }
        BilingualText.Validate(errors, "nameEn", nameEn, 200); BilingualText.Validate(errors, "notesEn", notesEn, 1000);
        if (errors.Count > 0) return await Fail(400, "validation_failed", errors);
        code = code == null ? null : TrainingTypePolicy.NormalizeCode(code); name = name?.Trim(); nameEn = BilingualText.Normalize(nameEn); notesEn = BilingualText.Normalize(notesEn);
        notes = TrainingTypePolicy.NormalizeText(notes); reason = TrainingTypePolicy.NormalizeText(reason);
        var key = Key(http);
        if (key == null) return await Fail(400, "invalid_idempotency_key");
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new { action, id, code, name, nameEn, category, validity, notes, notesEn, status, reason, version }))));
        var db = http.RequestServices.GetRequiredService<PoseidonDbContext>();

        async Task<IResult?> Replay()
        {
            var receipt = await db.CommandReceipts.AsNoTracking().SingleOrDefaultAsync(x => x.ActorId == actor.Id && x.Key == key, http.RequestAborted);
            if (receipt == null) return null;
            if (receipt.Action != action || receipt.Fingerprint != fingerprint) return await Fail(409, "idempotency_key_reused");
            http.Response.Headers["Idempotency-Replayed"] = "true";
            if (operation == Operation.Delete) return Results.NoContent();
            // The fresh authorized representation; receipts hold no business body or snapshot.
            var fresh = await ReadOne(actor, db, receipt.ResourceId, http.RequestAborted);
            return fresh == null ? await Fail(404, "resource_not_found") : Results.Ok(fresh);
        }

        TrainingType? target = null;
        if (operation != Operation.Create)
        {
            target = await db.TrainingTypes.SingleOrDefaultAsync(x => x.Id == id!.Value, http.RequestAborted);
            // A lost reply to a committed delete finds no row: its own receipt answers, anything else is 404.
            if (target == null) return (operation == Operation.Delete ? await Replay() : null) ?? await Fail(404, "resource_not_found");
        }
        var replay = await Replay(); if (replay != null) return replay;
        if (target != null && target.Version != version) return await Fail(409, "version_conflict");
        if (operation == Operation.Status && target!.Status == status) return await Fail(409, "status_unchanged");
        if (operation == Operation.Update && target!.Code != code &&
            !TrainingTypePolicy.CanChangeCode(await Referenced(db, target, http.RequestAborted), target.Code, code!))
            return await Fail(409, "code_in_use");
        if (operation == Operation.Delete && !TrainingTypePolicy.CanDelete(await Referenced(db, target!, http.RequestAborted)))
            return await Fail(409, "resource_in_use");
        var resource = id ?? Guid.NewGuid();
        await using var transaction = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync(http.RequestAborted) : null;
        try
        {
            switch (operation)
            {
                case Operation.Create:
                    db.TrainingTypes.Add(new TrainingType { TenantId = actor.TenantId, Id = resource, Code = code!, Name = name!, NameEn = nameEn, Category = category!,
                        ValidityMonths = validity, Notes = notes, NotesEn = notesEn });
                    break;
                case Operation.Update:
                    target!.Code = code!; target.Name = name!; target.NameEn = nameEn; target.Category = category!; target.ValidityMonths = validity; target.Notes = notes; target.NotesEn = notesEn;
                    target.Revision = checked(target.Revision + 1);
                    break;
                case Operation.Status:
                    target!.Status = status!; target.StatusChangedAt = http.UtcNow(); target.StatusReason = reason;
                    target.Revision = checked(target.Revision + 1);
                    break;
                default:
                    db.Remove(target!);
                    break;
            }
            if (target != null) db.Entry(target).Property(x => x.Version).OriginalValue = version!.Value;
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
        catch (DbUpdateException ex) when (operation == Operation.Delete && ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        {
            // A matrix requirement or plan item linked the type after the pre-write check: the RESTRICT foreign key refused the delete.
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
        var row = await ReadOne(actor, db, resource, http.RequestAborted);
        return row == null ? Problem(http, 404, "resource_not_found") : Results.Ok(row);
    }
}
