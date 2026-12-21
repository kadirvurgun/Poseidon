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

// MD-03 "Tanımlamalar › Ekipman tipleri": the tenant's typed equipment type catalog (grid + New/View/Edit/Delete, deactivate/reactivate).
// Modelled on the MD-03 training type catalog: tenant-wide directory manager writes, CSRF, Idempotency-Key receipts, expectedVersion,
// audited SaveChanges only. The code is fixed once created (an update carries no code member). A type that an equipment record
// references is deactivated, never deleted (409 resource_in_use; the RESTRICT foreign key refuses it as well).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EquipmentTypeCreateCommand(string? Code, string? Name, string? Category, string? Description, string? NameEn = null, string? DescriptionEn = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EquipmentTypeUpdateCommand(string? Name, string? Category, string? Description, uint? ExpectedVersion, string? NameEn = null, string? DescriptionEn = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EquipmentTypeStatusCommand(string? Status, string? Reason, uint? ExpectedVersion);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EquipmentTypeDeleteCommand(uint? ExpectedVersion);

public sealed record EquipmentTypeDto(Guid Id, string Code, string Name, string? Category, string? Description, string Status,
    DateTimeOffset? StatusChangedAt, string? StatusReason, long Revision, uint Version, bool CanManage, bool CanDelete, string? NameEn, string? DescriptionEn = null);
public sealed record EquipmentTypePageDto(EquipmentTypeDto[] Items, int Offset, int Limit, int Total);

public static class EquipmentTypeEndpoints
{
    private enum Operation { Create, Update, Status, Delete }
    private const string ReadAction = "EquipmentTypeRead";
    private const string CommandDescription = "Tenant-wide directory manager only; antiforgery and a 16–80 character Idempotency-Key required; " +
        "updates, status changes and deletes require expectedVersion (stale ⇒ 409 version_conflict). Replay returns the fresh representation.";

    public static void MapEquipmentTypes(this IEndpointRouteBuilder app)
    {
        var types = app.MapGroup("/api/v1/equipment-types").RequireAuthorization("DirectoryRead");
        types.MapGet("", List).WithName("ListEquipmentTypes")
            .WithDescription("Tenant equipment type grid: q searches code, name and category; status Active|Inactive|all; sort code|name|category|status; dir asc|desc; offset/limit paging with total. Any other query key ⇒ 400 invalid_query.")
            .Produces<EquipmentTypePageDto>().Produces(400).Produces(401).Produces(403).Produces(503);
        types.MapGet("/{id:guid}", Get).WithName("GetEquipmentType")
            .Produces<EquipmentTypeDto>().Produces(401).Produces(403).Produces(404).Produces(503);
        Command(app.MapPost("/api/v1/equipment-types", (HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, Operation.Create, null)),
            "CreateEquipmentType", "Create an equipment type (code unique per tenant and fixed once created ⇒ 409 duplicate_code; category and description optional).")
            .Accepts<EquipmentTypeCreateCommand>("application/json").Produces<EquipmentTypeDto>();
        Command(app.MapPut("/api/v1/equipment-types/{id:guid}", (Guid id, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, Operation.Update, id)),
            "UpdateEquipmentType", "Edit the name, category and description of an equipment type; the code cannot change (a code member ⇒ 400 invalid_request).")
            .Accepts<EquipmentTypeUpdateCommand>("application/json").Produces<EquipmentTypeDto>();
        Command(app.MapPost("/api/v1/equipment-types/{id:guid}/status", (Guid id, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, Operation.Status, id)),
            "ChangeEquipmentTypeStatus", "Deactivate (reason of 3–500 characters) or reactivate an equipment type; same status ⇒ 409 status_unchanged. A deactivated type stays on the equipment that carries it.")
            .Accepts<EquipmentTypeStatusCommand>("application/json").Produces<EquipmentTypeDto>();
        Command(app.MapDelete("/api/v1/equipment-types/{id:guid}", (Guid id, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, Operation.Delete, id)),
            "DeleteEquipmentType", "Delete an unused equipment type; a type that an equipment record or a catalog part references ⇒ 409 resource_in_use (deactivate it instead).")
            .Accepts<EquipmentTypeDeleteCommand>("application/json").Produces(204);
    }

    private static RouteHandlerBuilder Command(RouteHandlerBuilder route, string name, string description) =>
        route.RequireAuthorization("DirectoryRead").WithName(name).WithSummary(name).WithDescription(description + " " + CommandDescription)
            .ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).Produces(401).Produces(503);

    private static TrustedActor Actor(HttpContext http) => http.RequestServices.GetRequiredService<ActorResolver>().Resolve(http.User)!;
    private static string CommandAction(Operation operation) => "EquipmentType" + operation switch
    {
        Operation.Create => "Create", Operation.Update => "Update", Operation.Status => "StatusChange", _ => "Delete"
    };

    // A type is "in use" when an equipment record (any vessel, any lifecycle state) or a part catalog item of the tenant references it: by its id (RESTRICT
    // foreign key, so the database refuses the delete as well), or - for a record written before the catalog existed and still
    // unlinked - by a free text exactly equal to the type's code or name (the backfill rule), which the DbMigrator backfill may still link.
    // The pre-write check gives the 409 answer; a reference saved in between is caught by the foreign key (delete) and answered the same.
    private static async Task<HashSet<Guid>> ReferencedIds(PoseidonDbContext db, EquipmentType[] types, CancellationToken ct)
    {
        if (types.Length == 0) return [];
        var ids = types.Select(t => t.Id).ToArray();
        var linked = await db.Assets.Where(x => x.EquipmentTypeId != null && ids.Contains(x.EquipmentTypeId!.Value))
            .Select(x => x.EquipmentTypeId!.Value).Distinct().ToListAsync(ct);
        // MD-04: a part catalog item references a type the same way (RESTRICT foreign key, backfill of unlinked texts).
        linked.AddRange(await db.PartCatalogItems.Where(x => x.EquipmentTypeId != null && ids.Contains(x.EquipmentTypeId!.Value))
            .Select(x => x.EquipmentTypeId!.Value).Distinct().ToListAsync(ct));
        // QA minor 4: the same exact (ordinal, untransformed) code-or-name rule as EquipmentTypePolicy.BackfillMatch, so a type the
        // backfill could still link is in use and a text the backfill never links does not pin a type forever.
        var keys = types.Select(t => t.Code).Concat(types.Select(t => t.Name)).Distinct(StringComparer.Ordinal).ToArray();
        var texts = (await db.Assets.Where(x => x.EquipmentTypeId == null && x.EquipmentType != null && keys.Contains(x.EquipmentType))
            .Select(x => x.EquipmentType!).Distinct().ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);
        texts.UnionWith(await db.PartCatalogItems.Where(x => x.EquipmentTypeId == null && x.EquipmentType != null && keys.Contains(x.EquipmentType))
            .Select(x => x.EquipmentType!).Distinct().ToListAsync(ct));
        return [.. linked, .. types.Where(t => texts.Contains(t.Code) || texts.Contains(t.Name)).Select(t => t.Id)];
    }

    // MD-03/MD-04: a selection must be the caller tenant's type and Active, unless the record already carries it (an existing record keeps
    // a deactivated type). The link of a record that names an equipment type (equipment save, part catalog create/update), decided by
    // EquipmentTypePolicy.ResolveLink from the chosen and present types as read under the caller's tenant (the query filter hides any other).
    internal static async Task<EquipmentTypeLinkResolution> ResolveLink(PoseidonDbContext db, Guid? chosenId, string? text, Guid? currentId,
        string? storedText, CancellationToken ct)
    {
        var ids = new[] { chosenId, currentId }.Where(x => x != null).Select(x => x!.Value).Distinct().ToArray();
        var rows = ids.Length == 0 ? [] : await db.EquipmentTypes.AsNoTracking().Where(t => ids.Contains(t.Id))
            .Select(t => new EquipmentTypeReference(t.Id, t.Code, t.Name, t.Status)).ToArrayAsync(ct);
        return EquipmentTypePolicy.ResolveLink(chosenId, rows.SingleOrDefault(t => t.Id == chosenId), text, currentId,
            rows.SingleOrDefault(t => t.Id == currentId), storedText);
    }

    private static EquipmentTypeDto Dto(TrustedActor actor, EquipmentType t, bool referenced) => new(t.Id, t.Code, t.Name, t.Category, t.Description,
        t.Status, t.StatusChangedAt, t.StatusReason, t.Revision, t.Version, actor.CanManage, actor.CanManage && EquipmentTypePolicy.CanDelete(referenced), t.NameEn, t.DescriptionEn);

    private static async Task<EquipmentTypeDto?> ReadOne(TrustedActor actor, PoseidonDbContext db, Guid id, CancellationToken ct)
    {
        var row = await db.EquipmentTypes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        return row == null ? null : Dto(actor, row, actor.CanManage && (await ReferencedIds(db, [row], ct)).Contains(row.Id));
    }

    private static async Task<IResult> Get(Guid id, HttpContext http, PoseidonDbContext db, SecurityAudit audit)
    {
        var row = await ReadOne(Actor(http), db, id, http.RequestAborted);
        await audit.WriteAsync(http, ReadAction, row == null ? "NotFound" : "Success", resourceId: id);
        return row == null ? Results.NotFound(new { code = "resource_not_found" }) : Results.Ok(row);
    }

    private static async Task<IResult> List(HttpContext http, PoseidonDbContext db, SecurityAudit audit, int? offset, int? limit, string? q,
        string? status, string? sort, string? dir)
    {
        async Task<IResult> Invalid(string code) { await audit.WriteAsync(http, ReadAction, "Invalid"); return Results.BadRequest(new { code }); }
        // A closed query vocabulary: an unknown or repeated key is refused, never silently ignored.
        if (http.Request.Query.Any(p => !EquipmentTypePolicy.QueryKeys.Contains(p.Key) || p.Value.Count != 1)) return await Invalid("invalid_query");
        if (!VesselRegistryPolicy.IsSearch(q)) return await Invalid("invalid_search");
        if (offset is < 0 or > 100000 || limit is < 1 or > 100) return await Invalid("invalid_pagination");
        if ((status != null && status != "all" && !EquipmentTypePolicy.IsStatus(status)) ||
            (sort != null && !EquipmentTypePolicy.SortKeys.Contains(sort)) || (dir != null && dir is not ("asc" or "desc")))
            return await Invalid("invalid_filter");
        var (skip, take) = (offset ?? 0, limit ?? 25);
        var actor = Actor(http);
        var query = db.EquipmentTypes.AsNoTracking();
        var search = q?.Trim() ?? "";
        if (search != "")
        {
            // Codes are stored upper-case; names and categories match case-insensitively in SQL (EF escapes the LIKE pattern).
            var upper = search.ToUpperInvariant();
            query = query.Where(x => x.Code.Contains(upper) || x.Name.ToUpper().Contains(upper) || (x.Category != null && x.Category.ToUpper().Contains(upper)));
        }
        if (status is EquipmentTypePolicy.Active or EquipmentTypePolicy.Inactive) query = query.Where(x => x.Status == status);
        var descending = dir == "desc";
        var ordered = (sort ?? "code") switch
        {
            "name" => descending ? query.OrderByDescending(x => x.Name) : query.OrderBy(x => x.Name),
            "category" => descending ? query.OrderByDescending(x => x.Category) : query.OrderBy(x => x.Category),
            "status" => descending ? query.OrderByDescending(x => x.Status) : query.OrderBy(x => x.Status),
            _ => descending ? query.OrderByDescending(x => x.Code) : query.OrderBy(x => x.Code)
        };
        var total = await query.CountAsync(http.RequestAborted);
        var page = await ordered.ThenBy(x => x.Code).ThenBy(x => x.Id).Skip(skip).Take(take).ToArrayAsync(http.RequestAborted);
        var used = actor.CanManage ? await ReferencedIds(db, page, http.RequestAborted) : [];
        var items = page.Select(row => Dto(actor, row, actor.CanManage && used.Contains(row.Id))).ToArray();
        await audit.WriteAsync(http, ReadAction, "Success");
        return Results.Ok(new EquipmentTypePageDto(items, skip, take, total));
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
            if (code is "duplicate_code" && fields == null) fields = new() { ["code"] = [code] };
            return Problem(http, status, code, fields);
        }
        // Metadata audit persists before parsing or changing business data. Never labelled Success.
        await audit.WriteAsync(http, action, "Attempted", resourceId: id);
        if (!actor.CanManage) return await Fail(403, "permission_denied");
        try { await http.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(http); }
        catch (AntiforgeryValidationException) { return await Fail(403, "csrf_invalid"); }
        if (!http.Request.HasJsonContentType() || http.Request.ContentLength is > 8192) return await Fail(400, "invalid_request");
        string? code = null, name = null, nameEn = null, category = null, description = null, descriptionEn = null, status = null, reason = null; uint? version = null;
        Dictionary<string, string[]> errors;
        try
        {
            switch (operation)
            {
                case Operation.Create:
                    var create = await Body<EquipmentTypeCreateCommand>(http); if (create == null) return await Fail(400, "invalid_request");
                    (code, name, nameEn, category, description, descriptionEn) = (create.Code, create.Name, create.NameEn, create.Category, create.Description, create.DescriptionEn);
                    errors = EquipmentTypePolicy.Validate(code, name, category, description); break;
                case Operation.Update:
                    var update = await Body<EquipmentTypeUpdateCommand>(http); if (update == null) return await Fail(400, "invalid_request");
                    (name, nameEn, category, description, descriptionEn, version) = (update.Name, update.NameEn, update.Category, update.Description, update.DescriptionEn, update.ExpectedVersion);
                    errors = EquipmentTypePolicy.ValidateUpdate(name, category, description, version); break;
                case Operation.Status:
                    var change = await Body<EquipmentTypeStatusCommand>(http); if (change == null) return await Fail(400, "invalid_request");
                    (status, reason, version) = (change.Status, change.Reason, change.ExpectedVersion);
                    errors = EquipmentTypePolicy.ValidateStatusChange(status, reason, version); break;
                default:
                    var remove = await Body<EquipmentTypeDeleteCommand>(http); if (remove == null) return await Fail(400, "invalid_request");
                    version = remove.ExpectedVersion;
                    errors = EquipmentTypePolicy.ValidateVersion(version); break;
            }
        }
        catch (JsonException) { return await Fail(400, "invalid_request"); }
        BilingualText.Validate(errors, "nameEn", nameEn, 200); BilingualText.Validate(errors, "descriptionEn", descriptionEn, 1000);
        if (errors.Count > 0) return await Fail(400, "validation_failed", errors);
        code = code == null ? null : EquipmentTypePolicy.NormalizeCode(code); name = name?.Trim(); nameEn = BilingualText.Normalize(nameEn); descriptionEn = BilingualText.Normalize(descriptionEn);
        category = EquipmentTypePolicy.NormalizeText(category); description = EquipmentTypePolicy.NormalizeText(description);
        reason = EquipmentTypePolicy.NormalizeText(reason);
        var key = Key(http);
        if (key == null) return await Fail(400, "invalid_idempotency_key");
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new { action, id, code, name, nameEn, category, description, descriptionEn, status, reason, version }))));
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

        EquipmentType? target = null;
        if (operation != Operation.Create)
        {
            target = await db.EquipmentTypes.SingleOrDefaultAsync(x => x.Id == id!.Value, http.RequestAborted);
            // A lost reply to a committed delete finds no row: its own receipt answers, anything else is 404.
            if (target == null) return (operation == Operation.Delete ? await Replay() : null) ?? await Fail(404, "resource_not_found");
        }
        var replay = await Replay(); if (replay != null) return replay;
        if (target != null && target.Version != version) return await Fail(409, "version_conflict");
        if (operation == Operation.Status && target!.Status == status) return await Fail(409, "status_unchanged");
        if (operation == Operation.Delete && !EquipmentTypePolicy.CanDelete((await ReferencedIds(db, [target!], http.RequestAborted)).Contains(target!.Id)))
            return await Fail(409, "resource_in_use");
        var resource = id ?? Guid.NewGuid();
        await using var transaction = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync(http.RequestAborted) : null;
        try
        {
            switch (operation)
            {
                case Operation.Create:
                    db.EquipmentTypes.Add(new EquipmentType { TenantId = actor.TenantId, Id = resource, Code = code!, Name = name!, NameEn = nameEn, Category = category, Description = description, DescriptionEn = descriptionEn });
                    break;
                case Operation.Update:
                    target!.Name = name!; target.NameEn = nameEn; target.Category = category; target.Description = description; target.DescriptionEn = descriptionEn;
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
            // An equipment record or catalog part linked the type after the pre-write check: the RESTRICT foreign key refused the delete.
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
