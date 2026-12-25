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

// MD-04 "Tanımlamalar › Parça kataloğu": the tenant's part master data (grid + New/View/Edit/Delete, deactivate/reactivate).
// Modelled on MD-02 (FleetClassificationEndpoints): tenant-wide directory manager writes, CSRF, Idempotency-Key receipts,
// expectedVersion, audited SaveChanges only. A used part is deactivated, never deleted (409 resource_in_use).
// MD-03/MD-04: the equipment type is chosen from the tenant catalog (EquipmentTypeId, EquipmentTypePolicy.ResolveLink, the equipment
// record's rule): an Active type for a new choice (deactivated ⇒ 409 equipment_type_inactive), a record keeps its deactivated type, and
// an older client that sends no id keeps the link while its text still names the type. Unlinked free text is review required.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PartCatalogCreateCommand(string? Code, string? Name, string? Maker, string? MakerPartNumber, string? Unit, string? EquipmentType, string? Notes,
    Guid? EquipmentTypeId = null, string? NameEn = null, string? NotesEn = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PartCatalogUpdateCommand(string? Code, string? Name, string? Maker, string? MakerPartNumber, string? Unit, string? EquipmentType, string? Notes,
    uint? ExpectedVersion, Guid? EquipmentTypeId = null, string? NameEn = null, string? NotesEn = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PartCatalogStatusCommand(string? Status, string? Reason, uint? ExpectedVersion);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PartCatalogDeleteCommand(uint? ExpectedVersion);

// EquipmentTypeLinkState: Linked | ReviewRequired (free text, no catalog type) | None (no type recorded; unknown, never "not applicable").
public sealed record PartCatalogItemDto(Guid Id, string Code, string Name, string? Maker, string? MakerPartNumber, string Unit, string? EquipmentType,
    string? Notes, string Status, DateTimeOffset? StatusChangedAt, string? StatusReason, long Revision, uint Version, bool CanManage, bool CanDelete,
    Guid? EquipmentTypeId, string EquipmentTypeLinkState, string? NameEn = null, string? NotesEn = null);
public sealed record PartCatalogPageDto(PartCatalogItemDto[] Items, int Offset, int Limit, int Total);

public static class PartCatalogEndpoints
{
    private enum Operation { Create, Update, Status, Delete }
    private const string ReadAction = "PartCatalogRead";
    private const string CommandDescription = "Tenant-wide directory manager only; antiforgery and a 16–80 character Idempotency-Key required; " +
        "updates, status changes and deletes require expectedVersion (stale ⇒ 409 version_conflict). Replay returns the fresh representation.";

    private const string TypeDescription = "equipmentTypeId chooses a type of the tenant's equipment type catalog: an unknown id ⇒ 400 " +
        "linked_resource_unavailable, a deactivated type not already on the part ⇒ 409 equipment_type_inactive, an equipmentType text naming another type ⇒ " +
        "400 validation_failed; without equipmentTypeId the part keeps its link only while the text still names that type.";

    public static void MapPartCatalog(this IEndpointRouteBuilder app)
    {
        var parts = app.MapGroup("/api/v1/part-catalog").RequireAuthorization("DirectoryRead");
        parts.MapGet("", List).WithName("ListPartCatalog")
            .WithDescription("Tenant part catalog grid: q searches code, name, maker and maker part number; status Active|Inactive|all; sort code|name|maker|makerPartNumber|unit|status.")
            .Produces<PartCatalogPageDto>().Produces(400).Produces(401).Produces(403).Produces(503);
        parts.MapGet("/{id:guid}", Get).WithName("GetPartCatalogItem")
            .Produces<PartCatalogItemDto>().Produces(401).Produces(403).Produces(404).Produces(503);
        Command(app.MapPost("/api/v1/part-catalog", (HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, Operation.Create, null)),
            "CreatePartCatalogItem", "Create a catalog part (code unique per tenant ⇒ 409 duplicate_code). " + TypeDescription).Accepts<PartCatalogCreateCommand>("application/json").Produces<PartCatalogItemDto>();
        Command(app.MapPut("/api/v1/part-catalog/{id:guid}", (Guid id, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, Operation.Update, id)),
            "UpdatePartCatalogItem", "Edit a catalog part. " + TypeDescription).Accepts<PartCatalogUpdateCommand>("application/json").Produces<PartCatalogItemDto>();
        Command(app.MapPost("/api/v1/part-catalog/{id:guid}/status", (Guid id, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, Operation.Status, id)),
            "ChangePartCatalogItemStatus", "Deactivate (reason of 3–500 characters) or reactivate a catalog part; same status ⇒ 409 status_unchanged.")
            .Accepts<PartCatalogStatusCommand>("application/json").Produces<PartCatalogItemDto>();
        Command(app.MapDelete("/api/v1/part-catalog/{id:guid}", (Guid id, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, Operation.Delete, id)),
            "DeletePartCatalogItem", "Delete an unused catalog part; a part that anything references ⇒ 409 resource_in_use (deactivate it instead).")
            .Accepts<PartCatalogDeleteCommand>("application/json").Produces(204);
    }

    private static RouteHandlerBuilder Command(RouteHandlerBuilder route, string name, string description) =>
        route.RequireAuthorization("DirectoryRead").WithName(name).WithSummary(name).WithDescription(description + " " + CommandDescription)
            .ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).Produces(401).Produces(503);

    private static TrustedActor Actor(HttpContext http) => http.RequestServices.GetRequiredService<ActorResolver>().Resolve(http.User)!;
    private static string CommandAction(Operation operation) => "PartCatalog" + operation switch
    {
        Operation.Create => "Create", Operation.Update => "Update", Operation.Status => "StatusChange", _ => "Delete"
    };

    // What names a catalog part is checked here (tenant-wide) and backed by a RESTRICT foreign key.
    private static async Task<bool> Referenced(PoseidonDbContext db, Guid id, CancellationToken ct) => (await ReferencedOf(db, [id], ct)).Contains(id);
    // NP-12: purchasing and stock name a part; every one of these foreign keys refuses the delete as well.
    private static async Task<HashSet<Guid>> ReferencedOf(PoseidonDbContext db, Guid[] ids, CancellationToken ct) => [.. await db.PartCatalogItems.Where(p => ids.Contains(p.Id) && (
        db.StockMovements.Any(m => m.ItemId == p.Id) || db.StockLevels.Any(l => l.ItemId == p.Id) || db.CriticalSpareStockLinks.Any(l => l.ItemId == p.Id) ||
        db.PurchaseRequisitionLines.Any(l => l.ItemId == p.Id) || db.PurchaseOrderLines.Any(l => l.ItemId == p.Id))).Select(p => p.Id).ToArrayAsync(ct)];

    private static PartCatalogItemDto Dto(TrustedActor actor, PartCatalogItem p, bool referenced) => new(p.Id, p.Code, p.Name, p.Maker, p.MakerPartNumber,
        p.Unit, p.EquipmentType, p.Notes, p.Status, p.StatusChangedAt, p.StatusReason, p.Revision, p.Version, actor.CanManage,
        actor.CanManage && PartCatalogPolicy.CanDelete(referenced), p.EquipmentTypeId, EquipmentTypePolicy.LinkState(p.EquipmentTypeId, p.EquipmentType), p.NameEn, p.NotesEn);

    private static async Task<PartCatalogItemDto?> ReadOne(TrustedActor actor, PoseidonDbContext db, Guid id, CancellationToken ct)
    {
        var row = await db.PartCatalogItems.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        return row == null ? null : Dto(actor, row, actor.CanManage && await Referenced(db, id, ct));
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
        if (!VesselRegistryPolicy.IsSearch(q)) return await Invalid("invalid_search");
        if (offset is < 0 or > 100000 || limit is < 1 or > 100) return await Invalid("invalid_pagination");
        if ((status != null && status != "all" && !PartCatalogPolicy.IsStatus(status)) || (sort != null && !PartCatalogPolicy.SortKeys.Contains(sort)) ||
            (dir != null && dir is not ("asc" or "desc")))
            return await Invalid("invalid_filter");
        var (skip, take) = (offset ?? 0, limit ?? 25);
        var actor = Actor(http);
        var query = db.PartCatalogItems.AsNoTracking();
        var search = q?.Trim() ?? "";
        if (search != "")
        {
            // Codes are stored upper-case; the other texts match case-insensitively in SQL (EF escapes the LIKE pattern).
            var upper = VesselRegistryPolicy.SearchFold(search);
            query = query.Where(x => x.Code.Contains(upper) || x.Name.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(upper) || (x.NameEn != null && x.NameEn.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(upper)) ||
                (x.Maker != null && x.Maker.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(upper)) || (x.MakerPartNumber != null && x.MakerPartNumber.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(upper)));
        }
        if (status is PartCatalogPolicy.Active or PartCatalogPolicy.Inactive) query = query.Where(x => x.Status == status);
        var descending = dir == "desc";
        var ordered = (sort ?? "code") switch
        {
            "name" => descending ? query.OrderByDescending(x => x.Name) : query.OrderBy(x => x.Name),
            "maker" => descending ? query.OrderByDescending(x => x.Maker) : query.OrderBy(x => x.Maker),
            "makerPartNumber" => descending ? query.OrderByDescending(x => x.MakerPartNumber) : query.OrderBy(x => x.MakerPartNumber),
            "unit" => descending ? query.OrderByDescending(x => x.Unit) : query.OrderBy(x => x.Unit),
            "status" => descending ? query.OrderByDescending(x => x.Status) : query.OrderBy(x => x.Status),
            _ => descending ? query.OrderByDescending(x => x.Code) : query.OrderBy(x => x.Code)
        };
        var total = await query.CountAsync(http.RequestAborted);
        var page = await ordered.ThenBy(x => x.Code).ThenBy(x => x.Id).Skip(skip).Take(take).ToArrayAsync(http.RequestAborted);
        var items = new List<PartCatalogItemDto>(page.Length);
        var used = actor.CanManage ? await ReferencedOf(db, [.. page.Select(x => x.Id)], http.RequestAborted) : [];
        foreach (var row in page) items.Add(Dto(actor, row, used.Contains(row.Id)));
        await audit.WriteAsync(http, ReadAction, "Success");
        return Results.Ok(new PartCatalogPageDto([.. items], skip, take, total));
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
            if (code == "duplicate_code" && fields == null) fields = new() { ["code"] = ["duplicate_code"] };
            return Problem(http, status, code, fields);
        }
        // Metadata audit persists before parsing or changing business data. Never labelled Success.
        await audit.WriteAsync(http, action, "Attempted", resourceId: id);
        if (!actor.CanManage) return await Fail(403, "permission_denied");
        try { await http.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(http); }
        catch (AntiforgeryValidationException) { return await Fail(403, "csrf_invalid"); }
        if (!http.Request.HasJsonContentType() || http.Request.ContentLength is > 8192) return await Fail(400, "invalid_request");
        string? code = null, name = null, maker = null, number = null, unit = null, type = null, notes = null, nameEn = null, notesEn = null, status = null, reason = null; uint? version = null;
        Guid? typeId = null;
        Dictionary<string, string[]> errors;
        try
        {
            switch (operation)
            {
                case Operation.Create:
                    var create = await Body<PartCatalogCreateCommand>(http); if (create == null) return await Fail(400, "invalid_request");
                    (code, name, maker, number, unit, type, notes, typeId, nameEn, notesEn) = (create.Code, create.Name, create.Maker, create.MakerPartNumber, create.Unit, create.EquipmentType, create.Notes, create.EquipmentTypeId, create.NameEn, create.NotesEn);
                    errors = PartCatalogPolicy.Validate(code, name, maker, number, unit, type, notes, null, false); break;
                case Operation.Update:
                    var update = await Body<PartCatalogUpdateCommand>(http); if (update == null) return await Fail(400, "invalid_request");
                    (code, name, maker, number, unit, type, notes, version, typeId, nameEn, notesEn) = (update.Code, update.Name, update.Maker, update.MakerPartNumber, update.Unit, update.EquipmentType, update.Notes, update.ExpectedVersion, update.EquipmentTypeId, update.NameEn, update.NotesEn);
                    errors = PartCatalogPolicy.Validate(code, name, maker, number, unit, type, notes, version, true); break;
                case Operation.Status:
                    var change = await Body<PartCatalogStatusCommand>(http); if (change == null) return await Fail(400, "invalid_request");
                    (status, reason, version) = (change.Status, change.Reason, change.ExpectedVersion);
                    errors = PartCatalogPolicy.ValidateStatusChange(status, reason, version); break;
                default:
                    var remove = await Body<PartCatalogDeleteCommand>(http); if (remove == null) return await Fail(400, "invalid_request");
                    version = remove.ExpectedVersion;
                    errors = PartCatalogPolicy.ValidateVersion(version); break;
            }
        }
        catch (JsonException) { return await Fail(400, "invalid_request"); }
        if (typeId == Guid.Empty) errors["equipmentTypeId"] = ["invalid_reference"];
        // UXF-08: optional English wording of the name and the notes.
        BilingualText.Validate(errors, "nameEn", nameEn, 200); BilingualText.Validate(errors, "notesEn", notesEn, 1000);
        if (errors.Count > 0) return await Fail(400, "validation_failed", errors);
        code = code == null ? null : PartCatalogPolicy.NormalizeCode(code); name = name?.Trim(); unit = unit?.Trim();
        maker = PartCatalogPolicy.NormalizeText(maker); number = PartCatalogPolicy.NormalizeText(number); type = PartCatalogPolicy.NormalizeText(type);
        notes = PartCatalogPolicy.NormalizeText(notes); nameEn = BilingualText.Normalize(nameEn); notesEn = BilingualText.Normalize(notesEn); reason = PartCatalogPolicy.NormalizeText(reason);
        var key = Key(http);
        if (key == null) return await Fail(400, "invalid_idempotency_key");
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new { action, id, code, name, nameEn, maker, number, unit, type, typeId, notes, notesEn, status, reason, version }))));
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

        PartCatalogItem? target = null;
        if (operation != Operation.Create)
        {
            target = await db.PartCatalogItems.SingleOrDefaultAsync(x => x.Id == id!.Value, http.RequestAborted);
            // A lost reply to a committed delete finds no row: its own receipt answers, anything else is 404.
            if (target == null) return (operation == Operation.Delete ? await Replay() : null) ?? await Fail(404, "resource_not_found");
        }
        var replay = await Replay(); if (replay != null) return replay;
        if (target != null && target.Version != version) return await Fail(409, "version_conflict");
        if (operation == Operation.Status && target!.Status == status) return await Fail(409, "status_unchanged");
        if (operation == Operation.Delete && !PartCatalogPolicy.CanDelete(await Referenced(db, id!.Value, http.RequestAborted)))
            return await Fail(409, "resource_in_use");
        // A quantity in stock, asked for or ordered was written in this unit: it would mean something else in another one.
        if (operation == Operation.Update && target!.Unit != unit && await Referenced(db, id!.Value, http.RequestAborted))
        {
            errors["unit"] = ["part_unit_in_use"];
            return await Fail(409, "part_unit_in_use", errors);
        }
        EquipmentTypeLinkResolution? link = null;
        if (operation is Operation.Create or Operation.Update)
        {
            link = await EquipmentTypeEndpoints.ResolveLink(db, typeId, type, target?.EquipmentTypeId, target?.EquipmentType, http.RequestAborted);
            if (link.Rejection == EquipmentTypePolicy.InactiveSelection) return await Fail(409, "equipment_type_inactive", new() { ["equipmentTypeId"] = ["equipment_type_inactive"] });
            if (link.Rejection == EquipmentTypePolicy.UnknownReference) return await Fail(400, "linked_resource_unavailable", new() { ["equipmentTypeId"] = ["unknown_reference"] });
            if (link.Rejection != null) return await Fail(400, "validation_failed", new() { ["equipmentType"] = ["equipment_type_text_mismatch"] });
        }
        var resource = id ?? Guid.NewGuid();
        await using var transaction = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync(http.RequestAborted) : null;
        try
        {
            switch (operation)
            {
                case Operation.Create:
                    db.PartCatalogItems.Add(new PartCatalogItem { TenantId = actor.TenantId, Id = resource, Code = code!, Name = name!, Maker = maker,
                        MakerPartNumber = number, Unit = unit!, EquipmentType = link!.Text, EquipmentTypeId = link.Id, Notes = notes, NameEn = nameEn, NotesEn = notesEn });
                    break;
                case Operation.Update:
                    target!.Code = code!; target.Name = name!; target.Maker = maker; target.MakerPartNumber = number; target.Unit = unit!;
                    target.EquipmentType = link!.Text; target.EquipmentTypeId = link.Id; target.Notes = notes; target.NameEn = nameEn; target.NotesEn = notesEn; target.Revision = checked(target.Revision + 1);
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
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        {
            // Delete: a later reference took this part between the check and the delete; the FK keeps it. Create/update: the chosen
            // equipment type was deleted after it was read; the FK refused the link.
            if (transaction != null) await transaction.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear();
            return operation == Operation.Delete ? await Fail(409, "resource_in_use")
                : await Fail(400, "linked_resource_unavailable", new() { ["equipmentTypeId"] = ["unknown_reference"] });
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
