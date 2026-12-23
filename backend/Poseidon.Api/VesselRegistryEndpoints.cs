using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// MD-01 "Tanımlamalar › Gemiler ve römorkörler": the fleet-wide registry grid and the retire/reactivate command.
// The existing /api/v1/vessels contracts are unchanged.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VesselStatusCommand(string? Status, string? Reason, uint? ExpectedVersion);
// Particulars come from the vessel's regulatory profile draft: null when not recorded as Known, and all null with
// particularsWithheld=true when that draft is tied to a construction file the actor may not read (ReadCurrent rule).
// Company code/name are null for an actor without tenant-wide directory read (the company list is not theirs to read).
public sealed record VesselRegistryRowDto(Guid Id, string Code, string Name, string Kind, Guid CompanyId, string? CompanyCode, string? CompanyName,
    string Status, DateTimeOffset? StatusChangedAt, string? StatusReason, uint Version, bool CanEdit, bool CanManage,
    string? Imo, string? Flag, string? ShipType, string? ClassSociety, decimal? GrossTonnage, bool ParticularsWithheld,
    FleetClassificationRefDto? FleetGroup, FleetClassificationRefDto? VesselType, VesselRegistryParticularsDto RegistryParticulars,
    // NP-02 QA4: another type that one person gave the vessel; the earlier type still counts until a second person confirms. VesselType is the type in force.
    bool TypeWaiting = false);
// MD-01 registry particulars recorded on the vessel definition itself (null = not recorded, never 0). Customer-declared master data,
// readable by every reader of the row; distinct from the regulatory profile particulars above (imo, flag, shipType, classSociety,
// grossTonnage), which stay the applicability source with their own provenance and withholding.
public sealed record VesselRegistryParticularsDto(string? ImoNumber, string? Mmsi, string? CallSign, decimal? GrossTonnage, decimal? NetTonnage,
    decimal? Deadweight, int? BuildYear, string? PortOfRegistry, decimal? BollardPullTonnes);
// MD-02: the tenant classification the vessel carries (null when none). Status tells a retired definition apart.
public sealed record FleetClassificationRefDto(Guid Id, string Code, string Name, string Status);
public sealed record VesselRegistryPageDto(VesselRegistryRowDto[] Items, int Offset, int Limit, int Total);

public static class VesselRegistryEndpoints
{
    private const string ReadAction = "VesselRegistryRead";
    private const string CommandAction = "VesselStatusChange";

    public static void MapVesselRegistry(this IEndpointRouteBuilder app)
    {
        var registry = app.MapGroup("/api/v1/vessel-registry").RequireAuthorization("DirectoryRead");
        registry.MapGet("", List).WithName("ListVesselRegistry")
            .WithDescription("Fleet registry grid: tenant/vessel-scoped ships and tugs with status, profile particulars, registry particulars (IMO number, MMSI, call sign, tonnages, build year, port of registry, bollard pull) and the tenant classification (fleet group, catalog vessel type). q searches code, name, the registry IMO number, MMSI and call sign and the readable profile IMO; fleetGroup/vesselType take a definition id or \"none\"; company takes a company id.")
            .Produces<VesselRegistryPageDto>().Produces(400).Produces(401).Produces(403).Produces(503);
        registry.MapGet("/{id:guid}", Get).WithName("GetVesselRegistryRow")
            .Produces<VesselRegistryRowDto>().Produces(401).Produces(403).Produces(404).Produces(503);
        app.MapPost("/api/v1/vessels/{id:guid}/status", (Guid id, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => ChangeStatus(http, id))
            .RequireAuthorization("DirectoryRead").WithName("ChangeVesselStatus").WithSummary("ChangeVesselStatus")
            .WithDescription("Retire or reactivate a vessel (a vessel with records is never deleted). Tenant-wide directory manager only; antiforgery, a 16–80 character Idempotency-Key and expectedVersion required; a retirement requires a reason. Stale changes return 409.")
            .Accepts<VesselStatusCommand>("application/json").Produces<VesselRegistryRowDto>()
            .ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).Produces(401).Produces(503);
        IdentityCommands.RouteCommand(app.MapDelete("/api/v1/vessels/{id:guid}", Delete).Accepts<DefinitionDeleteCommand>("application/json").Produces<DeletedRecordDto>(), "DeleteVessel",
            "Delete a vessel that no record names (entered by mistake). Tenant-wide directory manager with the vessel maintenance action; antiforgery, Idempotency-Key and expectedVersion required. " +
            "A vessel with any profile, crew, certificate, operation, grant or other record ⇒ 409 resource_in_use: retire it instead.");
        app.MapVesselRegistryParticulars();
        app.MapVesselIdentityHistory();
    }

    private static TrustedActor Actor(HttpContext http) => http.RequestServices.GetRequiredService<ActorResolver>().Resolve(http.User)!;

    // Member-init projection so EF can filter and order on it after the scoped Select.
    private sealed class Head
    {
        public Guid Id { get; init; }
        public string Code { get; init; } = "";
        public string Name { get; init; } = "";
        public VesselKind Kind { get; init; }
        public Guid CompanyId { get; init; }
        public string? CompanyCode { get; init; }
        public string? CompanyName { get; init; }
        public string Status { get; init; } = "";
        public DateTimeOffset? StatusChangedAt { get; init; }
        public string? StatusReason { get; init; }
        public uint Version { get; init; }
        public Guid? FleetGroupId { get; init; }
        public string? FleetGroupCode { get; init; }
        public string? FleetGroupName { get; init; }
        public string? FleetGroupStatus { get; init; }
        public Guid? VesselTypeId { get; init; }
        public string? VesselTypeCode { get; init; }
        public string? VesselTypeName { get; init; }
        public string? VesselTypeStatus { get; init; }
        public string? ImoNumber { get; init; }
        public string? Mmsi { get; init; }
        public string? CallSign { get; init; }
        public decimal? GrossTonnage { get; init; }
        public decimal? NetTonnage { get; init; }
        public decimal? Deadweight { get; init; }
        public int? BuildYear { get; init; }
        public string? PortOfRegistry { get; init; }
        public decimal? BollardPullTonnes { get; init; }
    }

    private static IQueryable<Head> Heads(TrustedActor actor, PoseidonDbContext db)
    {
        var companies = actor.TenantWideRead || actor.TenantWideManage;
        return actor.Scope(db.Vessels.AsNoTracking()).Select(v => new Head {
            Id = v.Id, Code = v.Code, Name = v.Name, Kind = v.Kind, CompanyId = v.CompanyId,
            CompanyCode = companies ? db.Companies.Where(c => c.Id == v.CompanyId).Select(c => c.Code).FirstOrDefault() : null,
            CompanyName = companies ? db.Companies.Where(c => c.Id == v.CompanyId).Select(c => c.Name).FirstOrDefault() : null,
            Status = v.Status, StatusChangedAt = v.StatusChangedAt, StatusReason = v.StatusReason, Version = v.Version,
            // MD-02 tenant catalogs: same tenant (query filter + composite FK), readable by every directory reader.
            FleetGroupId = v.FleetGroupId,
            FleetGroupCode = db.FleetGroups.Where(g => g.Id == v.FleetGroupId).Select(g => g.Code).FirstOrDefault(),
            FleetGroupName = db.FleetGroups.Where(g => g.Id == v.FleetGroupId).Select(g => g.Name).FirstOrDefault(),
            FleetGroupStatus = db.FleetGroups.Where(g => g.Id == v.FleetGroupId).Select(g => g.Status).FirstOrDefault(),
            VesselTypeId = v.VesselTypeId,
            VesselTypeCode = db.VesselTypes.Where(t => t.Id == v.VesselTypeId).Select(t => t.Code).FirstOrDefault(),
            VesselTypeName = db.VesselTypes.Where(t => t.Id == v.VesselTypeId).Select(t => t.Name).FirstOrDefault(),
            VesselTypeStatus = db.VesselTypes.Where(t => t.Id == v.VesselTypeId).Select(t => t.Status).FirstOrDefault(),
            ImoNumber = v.ImoNumber, Mmsi = v.Mmsi, CallSign = v.CallSign, GrossTonnage = v.GrossTonnage, NetTonnage = v.NetTonnage,
            Deadweight = v.Deadweight, BuildYear = v.BuildYear, PortOfRegistry = v.PortOfRegistry, BollardPullTonnes = v.BollardPullTonnes });
    }

    // Same withholding rule as RegulatoryDraftEndpoints.ReadCurrent: a draft tied to a construction file is readable only
    // with file.read, and restricted content is never loaded (SQL conditional projection), not redacted afterwards.
    private static async Task<Dictionary<Guid, (VesselParticulars Values, bool Withheld)>> Particulars(TrustedActor actor, PoseidonDbContext db,
        Guid[] ids, CancellationToken ct)
    {
        var files = actor.Permissions.Contains("file.read");
        var rows = await db.RegulatoryDrafts.AsNoTracking().Where(x => ids.Contains(x.VesselId)).Select(x => new {
            x.VesselId, Readable = files || x.ConstructionFileId == null, Content = files || x.ConstructionFileId == null ? x.ContentJson : null
        }).ToArrayAsync(ct);
        var result = new Dictionary<Guid, (VesselParticulars, bool)>();
        foreach (var row in rows)
        {
            if (!row.Readable || row.Content == null) { result[row.VesselId] = (VesselParticulars.None, !row.Readable); continue; }
            VesselParticulars values;
            try { values = VesselRegistryPolicy.Particulars(RegulatoryDraftStorage.Deserialize(row.Content)); }
            catch (JsonException) { values = VesselParticulars.None; } // An unreadable stored draft shows unknown, never invented values.
            result[row.VesselId] = (values, false);
        }
        return result;
    }

    private static VesselRegistryRowDto Row(TrustedActor actor, Head h, (VesselParticulars Values, bool Withheld) p) => new(h.Id, h.Code, h.Name,
        h.Kind.ToString(), h.CompanyId, h.CompanyCode, h.CompanyName, h.Status, h.StatusChangedAt, h.StatusReason, h.Version,
        actor.CanEditVessel(h.Id), actor.CanManage, p.Values.Imo, p.Values.Flag, p.Values.ShipType, p.Values.ClassSociety, p.Values.GrossTonnage, p.Withheld,
        h.FleetGroupId is { } group && h.FleetGroupCode != null ? new(group, h.FleetGroupCode, h.FleetGroupName!, h.FleetGroupStatus!) : null,
        h.VesselTypeId is { } type && h.VesselTypeCode != null ? new(type, h.VesselTypeCode, h.VesselTypeName!, h.VesselTypeStatus!) : null,
        new(h.ImoNumber, h.Mmsi, h.CallSign, h.GrossTonnage, h.NetTonnage, h.Deadweight, h.BuildYear, h.PortOfRegistry, h.BollardPullTonnes));

    private static (VesselParticulars, bool) Lookup(Dictionary<Guid, (VesselParticulars Values, bool Withheld)> map, Guid id) =>
        map.TryGetValue(id, out var value) ? value : (VesselParticulars.None, false);

    internal static async Task<VesselRegistryRowDto?> ReadRow(TrustedActor actor, PoseidonDbContext db, Guid id, CancellationToken ct)
    {
        var head = await Heads(actor, db).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (head == null) return null;
        return Row(actor, head, Lookup(await Particulars(actor, db, [id], ct), id));
    }

    private static async Task<IResult> Get(Guid id, HttpContext http, PoseidonDbContext db, SecurityAudit audit)
    {
        var row = await ReadRow(Actor(http), db, id, http.RequestAborted);
        await audit.WriteAsync(http, ReadAction, row == null ? "NotFound" : "Success", resourceId: id);
        return row == null ? Results.NotFound(new { code = "resource_not_found" }) : Results.Ok(row);
    }

    private static async Task<IResult> List(HttpContext http, PoseidonDbContext db, SecurityAudit audit, int? offset, int? limit, string? q,
        string? kind, string? status, Guid? companyId, string? sort, string? dir, string? fleetGroup, string? vesselType, string? company)
    {
        async Task<IResult> Invalid(string code) { await audit.WriteAsync(http, ReadAction, "Invalid"); return Results.BadRequest(new { code }); }
        if (!VesselRegistryPolicy.IsSearch(q)) return await Invalid("invalid_search");
        if (offset is < 0 or > 100000 || limit is < 1 or > 100) return await Invalid("invalid_pagination");
        if ((kind != null && kind is not ("Ship" or "Tug")) || (status != null && status != "all" && !VesselRegistryPolicy.IsStatus(status)) ||
            (sort != null && !VesselRegistryPolicy.SortKeys.Contains(sort)) || (dir != null && dir is not ("asc" or "desc")) ||
            !VesselRegistryPolicy.IsClassificationFilter(fleetGroup, out var fleetGroupId) || !VesselRegistryPolicy.IsClassificationFilter(vesselType, out var vesselTypeId) ||
            !CompanyRegistryPolicy.IsCompanyFilter(company, out var companyFilter))
            return await Invalid("invalid_filter");
        var (skip, take) = (offset ?? 0, limit ?? 25);
        var search = q?.Trim() ?? "";
        var key = sort ?? "code"; var descending = dir == "desc";
        var actor = Actor(http);
        var query = Heads(actor, db);
        if (kind != null) query = query.Where(x => x.Kind == (kind == "Ship" ? VesselKind.Ship : VesselKind.Tug));
        if (status is VesselRegistryPolicy.Active or VesselRegistryPolicy.Retired) query = query.Where(x => x.Status == status);
        if (companyId is { } owner) query = query.Where(x => x.CompanyId == owner);
        // MD-03: the company registry links here with company=<id> (validated like the classification filters).
        if (companyFilter is { } companyMatch) query = query.Where(x => x.CompanyId == companyMatch);
        if (fleetGroup == VesselRegistryPolicy.Unassigned) query = query.Where(x => x.FleetGroupId == null);
        else if (fleetGroupId is { } groupFilter) query = query.Where(x => x.FleetGroupId == groupFilter);
        if (vesselType == VesselRegistryPolicy.Unassigned) query = query.Where(x => x.VesselTypeId == null);
        else if (vesselTypeId is { } typeFilter) query = query.Where(x => x.VesselTypeId == typeFilter);

        VesselRegistryRowDto[] items; int total;
        if (search == "" && !VesselRegistryPolicy.IsParticularSort(key))
        {
            // Database path: order and page in SQL, read particulars for the page only.
            total = await query.CountAsync(http.RequestAborted);
            var ordered = key switch
            {
                "name" => descending ? query.OrderByDescending(x => x.Name) : query.OrderBy(x => x.Name),
                "kind" => descending ? query.OrderByDescending(x => x.Kind) : query.OrderBy(x => x.Kind),
                "company" => descending ? query.OrderByDescending(x => x.CompanyCode) : query.OrderBy(x => x.CompanyCode),
                "status" => descending ? query.OrderByDescending(x => x.Status) : query.OrderBy(x => x.Status),
                "fleetGroup" => descending ? query.OrderByDescending(x => x.FleetGroupCode) : query.OrderBy(x => x.FleetGroupCode),
                "vesselType" => descending ? query.OrderByDescending(x => x.VesselTypeCode) : query.OrderBy(x => x.VesselTypeCode),
                // Registry particulars: an unrecorded value sorts last in both directions (it is unknown, not empty or zero).
                "imoNumber" => descending ? query.OrderBy(x => x.ImoNumber == null).ThenByDescending(x => x.ImoNumber) : query.OrderBy(x => x.ImoNumber == null).ThenBy(x => x.ImoNumber),
                "mmsi" => descending ? query.OrderBy(x => x.Mmsi == null).ThenByDescending(x => x.Mmsi) : query.OrderBy(x => x.Mmsi == null).ThenBy(x => x.Mmsi),
                "callSign" => descending ? query.OrderBy(x => x.CallSign == null).ThenByDescending(x => x.CallSign) : query.OrderBy(x => x.CallSign == null).ThenBy(x => x.CallSign),
                _ => descending ? query.OrderByDescending(x => x.Code) : query.OrderBy(x => x.Code)
            };
            var page = await ordered.ThenBy(x => x.Code).ThenBy(x => x.Id).Skip(skip).Take(take).ToArrayAsync(http.RequestAborted);
            var particulars = await Particulars(actor, db, page.Select(x => x.Id).ToArray(), http.RequestAborted);
            items = page.Select(h => Row(actor, h, Lookup(particulars, h.Id))).ToArray();
        }
        else
        {
            // Search or sort on profile particulars: bounded in-memory path over the scoped rows (fleets are small).
            // Withheld drafts take no part in the IMO match, so a search is never an oracle on restricted content.
            // Registry particulars (IMO number, MMSI, call sign) are readable by every reader of the row and are matched too.
            var heads = await query.OrderBy(x => x.Code).ThenBy(x => x.Id).Take(VesselRegistryPolicy.InMemoryLimit + 1).ToArrayAsync(http.RequestAborted);
            if (heads.Length > VesselRegistryPolicy.InMemoryLimit) return await Invalid("result_too_large");
            var particulars = await Particulars(actor, db, heads.Select(x => x.Id).ToArray(), http.RequestAborted);
            var rows = heads.Select(h => Row(actor, h, Lookup(particulars, h.Id)));
            var needle = VesselRegistryPolicy.SearchFold(search);
            if (search != "")
                rows = rows.Where(r => VesselRegistryPolicy.SearchMatches(r.Code, needle) || VesselRegistryPolicy.SearchMatches(r.Name, needle) ||
                    (r.Imo?.Contains(search, StringComparison.Ordinal) ?? false) || VesselRegistryPolicy.SearchMatches(r.RegistryParticulars.ImoNumber, needle) ||
                    VesselRegistryPolicy.SearchMatches(r.RegistryParticulars.Mmsi, needle) || VesselRegistryPolicy.SearchMatches(r.RegistryParticulars.CallSign, needle));
            var all = rows.ToArray();
            IComparer<string?> text = StringComparer.OrdinalIgnoreCase;
            IOrderedEnumerable<VesselRegistryRowDto> Order<T>(Func<VesselRegistryRowDto, T> by, IComparer<T>? comparer = null) =>
                descending ? all.OrderByDescending(by, comparer) : all.OrderBy(by, comparer);
            // Unknown particulars sort last in both directions; they are not treated as empty or zero.
            IOrderedEnumerable<VesselRegistryRowDto> Known(Func<VesselRegistryRowDto, string?> by, IComparer<string?> comparer) =>
                descending ? all.OrderBy(r => by(r) == null).ThenByDescending(by, comparer) : all.OrderBy(r => by(r) == null).ThenBy(by, comparer);
            IOrderedEnumerable<VesselRegistryRowDto> Tonnage() => descending
                ? all.OrderBy(r => r.GrossTonnage == null).ThenByDescending(r => r.GrossTonnage)
                : all.OrderBy(r => r.GrossTonnage == null).ThenBy(r => r.GrossTonnage);
            var ordered = key switch
            {
                "name" => Order(r => r.Name, text),
                "kind" => Order(r => r.Kind, StringComparer.Ordinal),
                "company" => Order(r => r.CompanyCode, text),
                "status" => Order(r => r.Status, StringComparer.Ordinal),
                "fleetGroup" => Order(r => r.FleetGroup?.Code, StringComparer.Ordinal),
                "vesselType" => Order(r => r.VesselType?.Code, StringComparer.Ordinal),
                "imo" => Known(r => r.Imo, StringComparer.Ordinal),
                "flag" => Known(r => r.Flag, text),
                "shipType" => Known(r => r.ShipType, text),
                "gt" => Tonnage(),
                "imoNumber" => Known(r => r.RegistryParticulars.ImoNumber, StringComparer.Ordinal),
                "mmsi" => Known(r => r.RegistryParticulars.Mmsi, StringComparer.Ordinal),
                "callSign" => Known(r => r.RegistryParticulars.CallSign, StringComparer.Ordinal),
                _ => Order(r => r.Code, StringComparer.Ordinal)
            };
            total = all.Length;
            items = ordered.ThenBy(r => r.Code, StringComparer.Ordinal).ThenBy(r => r.Id).Skip(skip).Take(take).ToArray();
        }
        var waiting = await ReadinessEasing.VesselTypesWaiting(db, items.Select(r => r.Id).ToArray(), http.RequestAborted);
        items = [.. items.Select(r => r with { TypeWaiting = waiting.TryGetValue(r.Id, out var earlier) && earlier.Any(b => b.Code != r.VesselType?.Code || b.Id != r.VesselType?.Id) })];
        await audit.WriteAsync(http, ReadAction, "Success");
        return Results.Ok(new VesselRegistryPageDto(items, skip, take, total));
    }

    private static IResult Problem(HttpContext http, int status, string code, Dictionary<string, string[]>? errors = null) =>
        Results.Problem(statusCode: status, title: code, extensions: new Dictionary<string, object?>
        { ["code"] = code, ["errors"] = errors ?? [], ["correlationId"] = http.TraceIdentifier });

    // DEF-GRID-20261215: the same right and the same exact-action gate as the retire command, re-checked before commit.
    private static Task<IResult> Delete(Guid id, HttpContext http)
    {
        bool Allowed(TrustedActor a) => a.HasWriteAttribution && a.CanManage && ExactActionAccess.Evaluate(a,
            new ExactAccessRequest(ExactActionCatalog.VesselDirectoryUpdate, ExactActionCatalog.PurposeDirectoryMaintenance, a.TenantId, id)).Allowed;
        // A vessel outside the caller's tenant or scope is not found, whatever the caller may do with it.
        return IdentityCommands.RunAsync<DefinitionDeleteCommand>(http, "VesselDelete", "VesselDelete", a => a.CanManage, id, null, async (ctx, c) =>
        {
            if (c.ExpectedVersion == null) return IdentityCommands.Outcome.Invalid(new() { ["expectedVersion"] = ["required"] });
            var vessel = await ctx.Actor.Scope(ctx.Db.Vessels).SingleOrDefaultAsync(v => v.Id == id, ctx.Ct);
            if (vessel == null) return IdentityCommands.Outcome.Refuse(404, "resource_not_found");
            if (!Allowed(ctx.Actor)) return IdentityCommands.Outcome.Refuse(403, "permission_denied");
            if (!IdentityCommands.Expect(ctx.Db, vessel, c.ExpectedVersion)) return IdentityCommands.Outcome.Refuse(409, "version_conflict");
            if (await VesselReferences.AnyAsync(ctx.Db, id, ctx.Ct)) return IdentityCommands.Outcome.Refuse(409, "resource_in_use");
            // The right must still hold when the delete is written (the pipeline re-checks the directory right before commit).
            if (Actor(http) is not { } live || live.Id != ctx.Actor.Id || !Allowed(live)) return IdentityCommands.Outcome.Refuse(403, "permission_denied");
            ctx.Db.Vessels.Remove(vessel);
            return IdentityCommands.Outcome.Done(id);
        }, IdentityCommands.Deleted);
    }

    private static async Task<IResult> ChangeStatus(HttpContext http, Guid id)
    {
        var actor = Actor(http);
        var audit = http.RequestServices.GetRequiredService<SecurityAudit>();
        async Task<IResult> Fail(int status, string code, Dictionary<string, string[]>? fields = null)
        {
            await audit.WriteAsync(http, CommandAction, code, resourceId: id);
            return Problem(http, status, code, fields);
        }
        // Metadata audit persists before parsing or changing business data. Never labelled Success.
        await audit.WriteAsync(http, CommandAction, "Attempted", resourceId: id);
        if (!actor.CanManage) return await Fail(403, "permission_denied");
        try { await http.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(http); }
        catch (AntiforgeryValidationException) { return await Fail(403, "csrf_invalid"); }
        if (!http.Request.HasJsonContentType() || http.Request.ContentLength is > 4096) return await Fail(400, "invalid_request");
        VesselStatusCommand body;
        try
        {
            // Bound even chunked requests; JSON has no mass assignment path to persistence entities.
            using var buffer = new MemoryStream();
            var bytes = new byte[1024]; int read;
            while ((read = await http.Request.Body.ReadAsync(bytes, http.RequestAborted)) > 0)
            {
                if (buffer.Length + read > 4096) return await Fail(400, "invalid_request");
                buffer.Write(bytes, 0, read);
            }
            body = JsonSerializer.Deserialize<VesselStatusCommand>(buffer.ToArray(), new JsonSerializerOptions(JsonSerializerDefaults.Web) { MaxDepth = 4 })
                ?? throw new JsonException();
        }
        catch (JsonException) { return await Fail(400, "invalid_request"); }
        var errors = VesselRegistryPolicy.ValidateStatusChange(body.Status, body.Reason, body.ExpectedVersion);
        if (errors.Count > 0) return await Fail(400, "validation_failed", errors);
        var status = body.Status!; var reason = VesselRegistryPolicy.NormalizeReason(body.Reason); var version = body.ExpectedVersion!.Value;
        var keys = http.Request.Headers["Idempotency-Key"];
        var key = keys.Count == 1 ? keys[0] : null;
        if (key is null || key.Length is < 16 or > 80 || key.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-'))
            return await Fail(400, "invalid_idempotency_key");
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new { action = CommandAction, id, status, reason, version }))));
        var db = http.RequestServices.GetRequiredService<PoseidonDbContext>();
        // Fresh object authorization precedes receipt reads, including retries after revocation.
        var target = await actor.Scope(db.Vessels).SingleOrDefaultAsync(x => x.Id == id, http.RequestAborted);
        if (target == null) return await Fail(404, "resource_not_found");
        // QA B3 (13.12.2026): the same exact-action gate as PUT /vessels/{id} and the MD-02 classification command, re-checked before commit.
        var access = new ExactAccessRequest(ExactActionCatalog.VesselDirectoryUpdate, ExactActionCatalog.PurposeDirectoryMaintenance, target.TenantId, id);
        var decision = ExactActionAccess.Evaluate(actor, access);
        if (!decision.Allowed) return await Fail(403, "permission_denied");

        async Task<IResult?> Replay()
        {
            var receipt = await db.CommandReceipts.AsNoTracking().SingleOrDefaultAsync(x => x.ActorId == actor.Id && x.Key == key, http.RequestAborted);
            if (receipt == null) return null;
            if (receipt.Action != CommandAction || receipt.Fingerprint != fingerprint) return await Fail(409, "idempotency_key_reused");
            http.Response.Headers["Idempotency-Replayed"] = "true";
            // The fresh authorized representation; receipts hold no business body or snapshot.
            var fresh = await ReadRow(actor, db, receipt.ResourceId, http.RequestAborted);
            return fresh == null ? await Fail(404, "resource_not_found") : Results.Ok(fresh);
        }
        var replay = await Replay(); if (replay != null) return replay;
        if (target.Version != version) return await Fail(409, "version_conflict");
        if (target.Status == status) return await Fail(409, "status_unchanged");
        await using var transaction = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync(http.RequestAborted) : null;
        try
        {
            target.Status = status; target.StatusChangedAt = http.UtcNow(); target.StatusReason = reason;
            db.Entry(target).Property(x => x.Version).OriginalValue = version;
            await db.SaveChangesAsync(http.RequestAborted);
            db.CommandReceipts.Add(new CommandReceipt { TenantId = actor.TenantId, ActorId = actor.Id, Key = key, Action = CommandAction,
                Fingerprint = fingerprint, ResourceId = id, CommittedAt = http.UtcNow() });
            await db.SaveChangesAsync(http.RequestAborted);
            // Commit-time revalidation of the exact action and the live vessel scope: a right revoked mid-request changes nothing.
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
        catch (Exception ex) when (PostgresFailure.IsDatabase(ex))
        {
            if (transaction != null) await transaction.RollbackAsync(CancellationToken.None);
            return await Fail(503, "service_unavailable");
        }
        // No independent HTTP Success before commit and no fallible audit write after it; the row is re-read under current scope.
        db.ChangeTracker.Clear();
        var row = await ReadRow(actor, db, id, http.RequestAborted);
        return row == null ? Problem(http, 404, "resource_not_found") : Results.Ok(row);
    }
}
