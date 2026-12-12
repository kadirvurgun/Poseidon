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
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PartCatalogCreateCommand(string? Code, string? Name, string? Maker, string? MakerPartNumber, string? Unit, string? EquipmentType, string? Notes);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PartCatalogUpdateCommand(string? Code, string? Name, string? Maker, string? MakerPartNumber, string? Unit, string? EquipmentType, string? Notes,
    uint? ExpectedVersion);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PartCatalogStatusCommand(string? Status, string? Reason, uint? ExpectedVersion);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PartCatalogDeleteCommand(uint? ExpectedVersion);

public sealed record PartCatalogItemDto(Guid Id, string Code, string Name, string? Maker, string? MakerPartNumber, string Unit, string? EquipmentType,
    string? Notes, string Status, DateTimeOffset? StatusChangedAt, string? StatusReason, long Revision, uint Version, bool CanManage, bool CanDelete);
public sealed record PartCatalogPageDto(PartCatalogItemDto[] Items, int Offset, int Limit, int Total);

public static class PartCatalogEndpoints
{
    private enum Operation { Create, Update, Status, Delete }
    private const string ReadAction = "PartCatalogRead";
    private const string CommandDescription = "Tenant-wide directory manager only; antiforgery and a 16–80 character Idempotency-Key required; " +
        "updates, status changes and deletes require expectedVersion (stale ⇒ 409 version_conflict). Replay returns the fresh representation.";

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
            "CreatePartCatalogItem", "Create a catalog part (code unique per tenant ⇒ 409 duplicate_code).").Accepts<PartCatalogCreateCommand>("application/json").Produces<PartCatalogItemDto>();
        Command(app.MapPut("/api/v1/part-catalog/{id:guid}", (Guid id, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Execute(http, Operation.Update, id)),
            "UpdatePartCatalogItem", "Edit a catalog part.").Accepts<PartCatalogUpdateCommand>("application/json").Produces<PartCatalogItemDto>();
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

    // Nothing references a catalog part yet (MD-04 introduces it). When a later package links spares, requisitions or plans
    // to a part, that reference must be checked here (tenant-wide) and backed by a RESTRICT foreign key.
    private static Task<bool> Referenced(PoseidonDbContext db, Guid id, CancellationToken ct) => Task.FromResult(false);

    private static PartCatalogItemDto Dto(TrustedActor actor, PartCatalogItem p, bool referenced) => new(p.Id, p.Code, p.Name, p.Maker, p.MakerPartNumber,
        p.Unit, p.EquipmentType, p.Notes, p.Status, p.StatusChangedAt, p.StatusReason, p.Revision, p.Version, actor.CanManage,
        actor.CanManage && PartCatalogPolicy.CanDelete(referenced));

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
            var upper = search.ToUpperInvariant();
            query = query.Where(x => x.Code.Contains(upper) || x.Name.ToUpper().Contains(upper) ||
                (x.Maker != null && x.Maker.ToUpper().Contains(upper)) || (x.MakerPartNumber != null && x.MakerPartNumber.ToUpper().Contains(upper)));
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
        foreach (var row in page) items.Add(Dto(actor, row, actor.CanManage && await Referenced(db, row.Id, http.RequestAborted)));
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
        string? code = null, name = null, maker = null, number = null, unit = null, type = null, notes = null, status = null, reason = null; uint? version = null;
        Dictionary<string, string[]> errors;
        try
        {
            switch (operation)
            {
                case Operation.Create:
                    var create = await Body<PartCatalogCreateCommand>(http); if (create == null) return await Fail(400, "invalid_request");
                    (code, name, maker, number, unit, type, notes) = (create.Code, create.Name, create.Maker, create.MakerPartNumber, create.Unit, create.EquipmentType, create.Notes);
                    errors = PartCatalogPolicy.Validate(code, name, maker, number, unit, type, notes, null, false); break;
                case Operation.Update:
                    var update = await Body<PartCatalogUpdateCommand>(http); if (update == null) return await Fail(400, "invalid_request");
                    (code, name, maker, number, unit, type, notes, version) = (update.Code, update.Name, update.Maker, update.MakerPartNumber, update.Unit, update.EquipmentType, update.Notes, update.ExpectedVersion);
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
        if (errors.Count > 0) return await Fail(400, "validation_failed", errors);
        code = code == null ? null : PartCatalogPolicy.NormalizeCode(code); name = name?.Trim(); unit = unit?.Trim();
        maker = PartCatalogPolicy.NormalizeText(maker); number = PartCatalogPolicy.NormalizeText(number); type = PartCatalogPolicy.NormalizeText(type);
        notes = PartCatalogPolicy.NormalizeText(notes); reason = PartCatalogPolicy.NormalizeText(reason);
        var key = Key(http);
        if (key == null) return await Fail(400, "invalid_idempotency_key");
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new { action, id, code, name, maker, number, unit, type, notes, status, reason, version }))));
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
        var resource = id ?? Guid.NewGuid();
        await using var transaction = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync(http.RequestAborted) : null;
        try
        {
            switch (operation)
            {
                case Operation.Create:
                    db.PartCatalogItems.Add(new PartCatalogItem { TenantId = actor.TenantId, Id = resource, Code = code!, Name = name!, Maker = maker,
                        MakerPartNumber = number, Unit = unit!, EquipmentType = type, Notes = notes });
                    break;
                case Operation.Update:
                    target!.Code = code!; target.Name = name!; target.Maker = maker; target.MakerPartNumber = number; target.Unit = unit!;
                    target.EquipmentType = type; target.Notes = notes; target.Revision = checked(target.Revision + 1);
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
            // A later reference took this part between the check and the delete: the FK keeps it.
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
