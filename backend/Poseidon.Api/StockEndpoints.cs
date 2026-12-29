using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// ExpectedVersion 0 creates the location; ?vesselId= names its vessel, without it the location is ashore. Neither changes later.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record StockLocationSaveCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Code, [property: JsonRequired] string Name, Guid? ParentId)
{ public override string ToString() => nameof(StockLocationSaveCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record StockLevelSaveCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] Guid ItemId, string? Minimum, string? Maximum);
// ExpectedSequence: the last movement the person saw of this item here (0: none). Somebody else's movement in between is a conflict, never a silent sum.
// Stocktake: Quantity is what was counted. Adjustment: what is added or (with a minus) taken away.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record StockMovementCommand([property: JsonRequired] Guid Id, [property: JsonRequired] string Kind, [property: JsonRequired] Guid LocationId, [property: JsonRequired] Guid ItemId,
    [property: JsonRequired] string Quantity, [property: JsonRequired] long ExpectedSequence, [property: JsonRequired] DateTimeOffset OccurredAt, Guid? ToLocationId, string? Reason, Guid? WorkOrderId)
{ public override string ToString() => nameof(StockMovementCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SpareStockLinkCommand([property: JsonRequired] Guid ItemId);

public sealed record SupplyItemDto(Guid Id, string Code, string Name, string Unit, bool Active);
public sealed record StockLocationDto(Guid Id, Guid? VesselId, string? VesselCode, string? VesselName, Guid? ParentId, string? Parent, string Code, string Name, string Status, long Revision, uint Version, bool CanWrite, string? DeactivateRefusal);
public sealed record StockLocationsDto(string SchemaVersion, StockLocationDto[] Items, int Total, int Page, int PageSize, OperationVesselDto[] Vessels, bool CanWriteShore, bool ShowsShore, string[] Coverage);
// Balance null: nothing was ever recorded, which is not the same as none in stock.
public sealed record StockBalanceDto(Guid LocationId, string LocationCode, string LocationName, bool LocationActive, Guid? VesselId, string? VesselCode, string? VesselName, Guid ItemId, SupplyItemDto Item, string? Balance, long Sequence, string? Minimum, string? Maximum, uint LevelVersion, string State, bool CanWrite);
public sealed record StockBalancesDto(string SchemaVersion, StockBalanceDto[] Items, int Total, int Page, int PageSize, OperationVesselDto[] Vessels, bool CanWriteShore, bool ShowsShore, string[] Coverage);
public sealed record StockMovementDto(Guid Id, Guid? VesselId, Guid LocationId, Guid ItemId, long Sequence, string Kind, string Quantity, string BalanceAfter, string Unit, string? Reason, Guid GroupId,
    Guid? WorkOrderId, Guid? ReceiptId, DateTimeOffset OccurredAt, DateTimeOffset RecordedAt, Guid ActorId);
public sealed record StockMovementsDto(string SchemaVersion, StockMovementDto[] Items, int Total, int Page, int PageSize);
// LinkedItemId null: the spare still shows the stock a person declared on it.
public sealed record SpareStockLinkDto(Guid SpareId, Guid VesselId, string PartNumber, string Name, string Unit, Guid? LinkedItemId, DateTimeOffset? LinkedAt, string? Balance, bool CanLink);
public sealed record SpareStockLinksDto(string SchemaVersion, SpareStockLinkDto[] Items, int Total, int Page, int PageSize);

public static class StockEndpoints
{
    private const string Read = "StockRead", Command = "StockCommand";
    public static void MapStock(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/stock").RequireAuthorization("DirectoryRead");
        g.MapGet("/locations", Locations).WithName("StockLocationList").Produces<StockLocationsDto>();
        g.MapGet("/locations/{id:guid}", Location).WithName("StockLocationRead").Produces<StockLocationDto>();
        g.MapGet("/balances", Balances).WithName("StockBalanceList").Produces<StockBalancesDto>();
        // One item at one location, also when nothing was ever recorded there: the answer says so instead of a missing row.
        g.MapGet("/balances/{id:guid}/{itemId:guid}", Balance).WithName("StockBalanceRead").Produces<StockBalanceDto>();
        g.MapGet("/movements", Movements).WithName("StockMovementList").Produces<StockMovementsDto>();
        g.MapGet("/spare-links", SpareLinks).WithName("SpareStockLinkList").Produces<SpareStockLinksDto>();
        g.MapPut("/locations/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<StockLocationSaveCommand>(h, db, "StockLocationSave", Command, Aboard(h), id, null, (a, v) => Writes(h, a, v), _ => id, SaveLocation,
            (d, a, _, key, ct) => One(h, d, a, key, ct))).WithName("StockLocationSave").Accepts<StockLocationSaveCommand>("application/json").Produces<StockLocationDto>();
        g.MapPost("/locations/{id:guid}/status", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<SupplyStatusCommand>(h, db, "StockLocationStatus", Command, Aboard(h), id, null, (a, v) => Writes(h, a, v), _ => id, LocationStatus,
            (d, a, _, key, ct) => One(h, d, a, key, ct))).WithName("StockLocationStatus").Accepts<SupplyStatusCommand>("application/json").Produces<StockLocationDto>();
        g.MapPut("/locations/{id:guid}/levels", (Guid id, HttpContext h, PoseidonDbContext db) =>
        {
            var item = Guid.Empty;
            return RiskCommands.Run<StockLevelSaveCommand>(h, db, "StockLevelSave", Command, Aboard(h), id, null, (a, v) => Writes(h, a, v), c => { item = c.ItemId; return id; }, SaveLevel,
                async (d, a, v, key, ct) => await d.StockLocations.AsNoTracking().SingleOrDefaultAsync(l => l.Id == key, ct) is { } l && await d.PartCatalogItems.AsNoTracking().SingleOrDefaultAsync(p => p.Id == item, ct) is { } part ? (await Rows(h, d, a, [(l, part)], ct))[0] : null);
        }).WithName("StockLevelSave").Accepts<StockLevelSaveCommand>("application/json").Produces<StockBalanceDto>();
        g.MapPost("/movements", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<StockMovementCommand>(h, db, "StockMovementPost", Command, Aboard(h), null, null, (a, v) => Writes(h, a, v), c => c.Id, c => Post(h, c),
            async (d, _, _, key, ct) => await d.StockMovements.AsNoTracking().SingleOrDefaultAsync(m => m.Id == key, ct) is { } m ? Dto(m) : null)).WithName("StockMovementPost").Accepts<StockMovementCommand>("application/json").Produces<StockMovementDto>();
        g.MapPost("/spare-links/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<SpareStockLinkCommand>(h, db, "SpareStockLink", Command, true, id, null, (a, v) => Writes(h, a, v), _ => id, Link,
            async (d, a, v, key, ct) => (await Links(h, d, a, await CriticalSpareEndpoints.CurrentRevisions(d, v!.Value).Where(r => r.SpareId == key).ToArrayAsync(ct), ct)).SingleOrDefault())).WithName("SpareStockLink").Accepts<SpareStockLinkCommand>("application/json").Produces<SpareStockLinkDto>();
    }
    private static bool Aboard(HttpContext h) => h.Request.Query.ContainsKey("vesselId");
    private static bool Writes(HttpContext h, TrustedActor a, Guid? vessel) => SupplyAccess.On(h, a, vessel, StockPolicy.WritePermission);

    // ---- Reads ---------------------------------------------------------------------------
    // shore=true: only the records ashore.
    private static bool OnlyShore(HttpContext h) => h.Request.Query["shore"] == "true";
    private static IQueryable<StockLocation> Seen(HttpContext h, PoseidonDbContext db, TrustedActor a, OperationVesselReach reach)
    {
        var ids = OnlyShore(h) ? [] : reach.Ids; var shore = reach.Filter == null && SupplyAccess.Shore(a);
        return db.StockLocations.AsNoTracking().Where(l => l.VesselId != null && ids.Contains(l.VesselId.Value) || shore && l.VesselId == null);
    }
    private static async Task<StockLocationDto[]> Describe(HttpContext h, PoseidonDbContext db, TrustedActor a, StockLocation[] rows, CancellationToken ct)
    {
        var ids = rows.Select(l => l.Id).ToArray(); var vessels = rows.Select(l => l.VesselId).OfType<Guid>().Distinct().ToArray();
        var named = await db.Vessels.AsNoTracking().Where(v => vessels.Contains(v.Id)).ToDictionaryAsync(v => v.Id, ct);
        var parents = (await db.StockLocations.AsNoTracking().Where(l => l.ParentId != null && ids.Contains(l.ParentId.Value) && l.Status == SupplierPolicy.Active).Select(l => l.ParentId!.Value).Distinct().ToArrayAsync(ct)).ToHashSet();
        var filled = (await db.StockMovements.AsNoTracking().Where(m => ids.Contains(m.LocationId)).GroupBy(m => new { m.LocationId, m.ItemId }).Where(x => x.Sum(m => m.Quantity) != 0).Select(x => x.Key.LocationId).Distinct().ToArrayAsync(ct)).ToHashSet();
        var above = rows.Select(l => l.ParentId).OfType<Guid>().Distinct().ToArray(); var up = await db.StockLocations.AsNoTracking().Where(l => above.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.Code + " · " + l.Name, ct);
        return [.. rows.Select(l => new StockLocationDto(l.Id, l.VesselId, l.VesselId is { } v ? named[v].Code : null, l.VesselId is { } n ? named[n].Name : null, l.ParentId, l.ParentId is { } p ? up[p] : null, l.Code, l.Name, l.Status, l.Revision, l.Version,
            Writes(h, a, l.VesselId), parents.Contains(l.Id) ? "location_has_children" : filled.Contains(l.Id) ? "location_not_empty" : null))];
    }
    private static async Task<object?> One(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid id, CancellationToken ct) =>
        await db.StockLocations.AsNoTracking().SingleOrDefaultAsync(l => l.Id == id, ct) is { } row ? (await Describe(h, db, a, [row], ct))[0] : null;
    private static async Task<IResult> Locations(HttpContext h, PoseidonDbContext db)
    {
        var (a, reach, page, error) = await SupplyAccess.BeginPage(h, db, Read, SupplyAccess.ReadsStock, "shore"); if (error != null) return error; var ct = h.RequestAborted;
        var found = Seen(h, db, a!, reach!).Where(l => (page!.State == null || l.Status == page.State) && (page.Q == "" || l.Code.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q) || l.Name.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q) ||
            db.Vessels.Any(v => v.Id == l.VesselId && (v.Code.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q) || v.Name.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q)))));
        var rows = await page!.Slice(page.Order(found, new() { ["code"] = l => l.Code, ["name"] = l => l.Name, ["vessel"] = l => db.Vessels.Where(v => v.Id == l.VesselId).Select(v => v.Code).FirstOrDefault() }, "code").ThenBy(l => l.Id)).ToArrayAsync(ct);
        return await SupplyAccess.Ok(h, Read, new StockLocationsDto("stock-locations.v1", await Describe(h, db, a!, rows, ct), await found.CountAsync(ct), page.Page, page.Size, OperationVesselList.Describe(reach!.Scoped, v => Writes(h, a!, v)), Writes(h, a!, null), SupplyAccess.Shore(a!), reach.Coverage));
    }
    private static async Task<IResult> Location(Guid id, HttpContext h, PoseidonDbContext db)
    {
        var (a, reach, error) = await SupplyAccess.Begin(h, db, Read, SupplyAccess.ReadsStock); if (error != null) return error;
        var row = await Seen(h, db, a!, reach!).SingleOrDefaultAsync(l => l.Id == id, h.RequestAborted); if (row == null) return await RiskCommands.Fail(h, Read, 404, "resource_not_found");
        return await SupplyAccess.Ok(h, Read, (await Describe(h, db, a!, [row], h.RequestAborted))[0], id);
    }
    private static async Task<StockBalanceDto[]> Rows(HttpContext h, PoseidonDbContext db, TrustedActor a, (StockLocation Location, PartCatalogItem Item)[] pairs, CancellationToken ct)
    {
        var ids = pairs.Select(p => p.Location.Id).Distinct().ToArray(); var items = pairs.Select(p => p.Item.Id).Distinct().ToArray(); var ships = pairs.Select(p => p.Location.VesselId).OfType<Guid>().Distinct().ToArray();
        var named = await db.Vessels.AsNoTracking().Where(v => ships.Contains(v.Id)).ToDictionaryAsync(v => v.Id, ct);
        var held = (await db.StockMovements.AsNoTracking().Where(m => ids.Contains(m.LocationId) && items.Contains(m.ItemId)).GroupBy(m => new { m.LocationId, m.ItemId })
            .Select(g => new { g.Key.LocationId, g.Key.ItemId, Sum = g.Sum(m => m.Quantity), Last = g.Max(m => m.Sequence) }).ToArrayAsync(ct)).ToDictionary(x => (x.LocationId, x.ItemId));
        var levels = (await db.StockLevels.AsNoTracking().Where(l => ids.Contains(l.LocationId) && items.Contains(l.ItemId)).ToArrayAsync(ct)).ToDictionary(x => (x.LocationId, x.ItemId));
        return [.. pairs.Select(x =>
        {
            var (at, p) = x; var b = held.GetValueOrDefault((at.Id, p.Id)); var l = levels.GetValueOrDefault((at.Id, p.Id)); var ship = at.VesselId is { } v ? named[v] : null;
            return new StockBalanceDto(at.Id, at.Code, at.Name, at.Status == SupplierPolicy.Active, at.VesselId, ship?.Code, ship?.Name, p.Id, Item(p), SupplyAmounts.Text(b?.Sum), b?.Last ?? 0, SupplyAmounts.Text(l?.Minimum), SupplyAmounts.Text(l?.Maximum), l?.Version ?? 0,
                StockPolicy.State(b?.Sum, l?.Minimum, l?.Maximum), Writes(h, a, at.VesselId));
        })];
    }
    private static SupplyItemDto Item(PartCatalogItem p) => new(p.Id, p.Code, p.Name, p.Unit, p.Status == SupplierPolicy.Active);
    // Every item that was ever recorded or given a minimum or maximum at a location. Search, state, order and page are decided in the database.
    private static async Task<IResult> Balances(HttpContext h, PoseidonDbContext db)
    {
        var (a, reach, page, error) = await SupplyAccess.BeginPage(h, db, Read, SupplyAccess.ReadsStock, "shore", "locationId", "itemId"); if (error != null) return error; var ct = h.RequestAborted;
        if (!OperationVesselList.OptionalVessel(h.Request.Query, out var location, "locationId") || !OperationVesselList.OptionalVessel(h.Request.Query, out var item, "itemId")) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var keys = db.StockMovements.AsNoTracking().Select(m => new { m.LocationId, m.ItemId }).Union(db.StockLevels.AsNoTracking().Select(l => new { l.LocationId, l.ItemId }));
        var found = from k in keys join l in Seen(h, db, a!, reach!) on k.LocationId equals l.Id join p in db.PartCatalogItems.AsNoTracking() on k.ItemId equals p.Id
            where (location == null || l.Id == location) && (item == null || p.Id == item) && (page!.Q == "" || l.Code.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q) || l.Name.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q) || p.Code.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q) || p.Name.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q) ||
                db.Vessels.Any(v => v.Id == l.VesselId && (v.Code.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q) || v.Name.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q))))
            select new { Location = l, Item = p };
        if (page!.State is { } state)
        {
            var stated = from x in found
                let any = db.StockMovements.Any(m => m.LocationId == x.Location.Id && m.ItemId == x.Item.Id)
                let sum = db.StockMovements.Where(m => m.LocationId == x.Location.Id && m.ItemId == x.Item.Id).Sum(m => m.Quantity)
                let low = db.StockLevels.Where(l => l.LocationId == x.Location.Id && l.ItemId == x.Item.Id).Select(l => l.Minimum).FirstOrDefault()
                let high = db.StockLevels.Where(l => l.LocationId == x.Location.Id && l.ItemId == x.Item.Id).Select(l => l.Maximum).FirstOrDefault()
                where state == StockPolicy.NoMovement && !any || any && (state == StockPolicy.NotConfigured && low == null && high == null || state == StockPolicy.BelowMinimum && low != null && sum < low ||
                    state == StockPolicy.AboveMaximum && high != null && sum > high && !(low != null && sum < low) || state == StockPolicy.Within && (low != null || high != null) && (low == null || sum >= low) && (high == null || sum <= high))
                select x;
            found = stated;
        }
        var ordered = (page.Sort, page.Desc) switch
        {
            ("item", false) => found.OrderBy(x => x.Item.Code), ("item", true) => found.OrderByDescending(x => x.Item.Code), ("location", true) => found.OrderByDescending(x => x.Location.Code),
            ("vessel", false) => found.OrderBy(x => db.Vessels.Where(v => v.Id == x.Location.VesselId).Select(v => v.Code).FirstOrDefault()), ("vessel", true) => found.OrderByDescending(x => db.Vessels.Where(v => v.Id == x.Location.VesselId).Select(v => v.Code).FirstOrDefault()),
            _ => found.OrderBy(x => x.Location.Code)
        };
        var rows = await page.Slice(ordered.ThenBy(x => x.Location.Code).ThenBy(x => x.Item.Code).ThenBy(x => x.Location.Id).ThenBy(x => x.Item.Id)).ToArrayAsync(ct);
        return await SupplyAccess.Ok(h, Read, new StockBalancesDto("stock-balances.v1", await Rows(h, db, a!, [.. rows.Select(x => (x.Location, x.Item))], ct), await found.CountAsync(ct), page.Page, page.Size,
            OperationVesselList.Describe(reach!.Scoped, v => Writes(h, a!, v)), Writes(h, a!, null), SupplyAccess.Shore(a!), reach.Coverage));
    }
    private static async Task<IResult> Balance(Guid id, Guid itemId, HttpContext h, PoseidonDbContext db)
    {
        var (a, reach, error) = await SupplyAccess.Begin(h, db, Read, SupplyAccess.ReadsStock); if (error != null) return error; var ct = h.RequestAborted;
        var location = await Seen(h, db, a!, reach!).SingleOrDefaultAsync(l => l.Id == id, ct); var item = await db.PartCatalogItems.AsNoTracking().SingleOrDefaultAsync(p => p.Id == itemId, ct);
        if (location == null || item == null) return await RiskCommands.Fail(h, Read, 404, "resource_not_found");
        return await SupplyAccess.Ok(h, Read, (await Rows(h, db, a!, [(location, item)], ct))[0], id);
    }
    private static StockMovementDto Dto(StockMovement m) => new(m.Id, m.VesselId, m.LocationId, m.ItemId, m.Sequence, m.Kind, SupplyAmounts.Text(m.Quantity), SupplyAmounts.Text(m.BalanceAfter), m.Unit, m.Reason, m.GroupId,
        m.WorkOrderId, m.ReceiptId, m.OccurredAt, m.RecordedAt, m.ActorId);
    private static async Task<IResult> Movements(HttpContext h, PoseidonDbContext db)
    {
        var (a, reach, page, error) = await SupplyAccess.BeginPage(h, db, Read, SupplyAccess.ReadsStock, "shore", "locationId", "itemId"); if (error != null) return error; var ct = h.RequestAborted;
        if (!OperationVesselList.OptionalVessel(h.Request.Query, out var location, "locationId") || !OperationVesselList.OptionalVessel(h.Request.Query, out var item, "itemId")) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var seen = Seen(h, db, a!, reach!).Select(l => l.Id);
        var found = db.StockMovements.AsNoTracking().Where(m => seen.Contains(m.LocationId) && (location == null || m.LocationId == location) && (item == null || m.ItemId == item) && (page!.State == null || m.Kind == page.State));
        var rows = await page!.Slice(found.OrderByDescending(m => m.RecordedAt).ThenByDescending(m => m.Sequence).ThenBy(m => m.Id)).ToArrayAsync(ct);
        return await SupplyAccess.Ok(h, Read, new StockMovementsDto("stock-movements.v1", [.. rows.Select(Dto)], await found.CountAsync(ct), page.Page, page.Size));
    }

    // ---- Commands ------------------------------------------------------------------------
    private static async Task<RiskOutcome> SaveLocation(RiskContext<StockLocationSaveCommand> c)
    {
        var cmd = c.Command; var id = c.RouteId!.Value; var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (!SupplierPolicy.IsCode(cmd.Code)) errors["code"] = ["invalid_code"];
        if (!RiskPolicy.TextShort(cmd.Name)) errors["name"] = ["required"];
        if (errors.Count > 0) return RiskOutcome.Invalid(errors);
        var row = await c.Db.StockLocations.SingleOrDefaultAsync(l => l.Id == id, c.Ct);
        if (row != null && row.VesselId != c.Vessel || row == null && cmd.ExpectedVersion != 0) return RiskOutcome.Fail(404, "resource_not_found");
        if ((row?.Version ?? 0) != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        var all = await c.Db.StockLocations.AsNoTracking().Where(l => l.VesselId == c.Vessel).Select(l => new StockPolicy.LocationNode(l.Id, l.ParentId, l.VesselId, l.Status == SupplierPolicy.Active)).ToDictionaryAsync(l => l.Id, c.Ct);
        // A location that stays where it is keeps its parent, also when that was deactivated later.
        if ((row == null || row.ParentId != cmd.ParentId) && StockPolicy.LocationRefusal(id, c.Vessel, cmd.ParentId, all) is { } code) return RiskOutcome.Invalid(new() { ["parentId"] = [code] }, 422, code);
        if (await c.Db.StockLocations.AnyAsync(l => l.VesselId == c.Vessel && l.Code == cmd.Code && l.Id != id, c.Ct)) return RiskOutcome.Invalid(new() { ["code"] = ["duplicate_code"] }, 409, "duplicate_code");
        if (row == null) c.Db.StockLocations.Add(row = new() { TenantId = c.Actor.TenantId, Id = id, VesselId = c.Vessel }); else row.Revision++;
        (row.Code, row.Name, row.ParentId) = (cmd.Code, cmd.Name, cmd.ParentId);
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(id, row.Revision);
    }
    private static async Task<RiskOutcome> LocationStatus(RiskContext<SupplyStatusCommand> c)
    {
        var row = await c.Db.StockLocations.SingleOrDefaultAsync(l => l.Id == c.RouteId && l.VesselId == c.Vessel, c.Ct); if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (row.Version != c.Command.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (SupplierPolicy.StatusRefusal(row.Status, c.Command.Status, c.Command.Reason) is { } code) return SupplyAccess.Refuse(code);
        if (c.Command.Status == SupplierPolicy.Inactive)
        {
            if (await c.Db.StockLocations.AnyAsync(l => l.ParentId == row.Id && l.Status == SupplierPolicy.Active, c.Ct)) return RiskOutcome.Fail(409, "location_has_children");
            if (await c.Db.StockMovements.Where(m => m.LocationId == row.Id).GroupBy(m => m.ItemId).AnyAsync(g => g.Sum(m => m.Quantity) != 0, c.Ct)) return RiskOutcome.Fail(409, "location_not_empty");
        }
        else if (row.ParentId is { } parent && !await c.Db.StockLocations.AnyAsync(l => l.Id == parent && l.Status == SupplierPolicy.Active, c.Ct)) return RiskOutcome.Fail(409, "location_inactive");
        row.Status = c.Command.Status; row.Revision++; await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(row.Id, row.Revision);
    }
    private static async Task<RiskOutcome> SaveLevel(RiskContext<StockLevelSaveCommand> c)
    {
        var cmd = c.Command; var errors = StockPolicy.Levels(cmd.Minimum, cmd.Maximum, out var low, out var high); if (errors.Count > 0) return RiskOutcome.Invalid(errors);
        var location = await c.Db.StockLocations.AsNoTracking().SingleOrDefaultAsync(l => l.Id == c.RouteId && l.VesselId == c.Vessel, c.Ct); if (location == null) return RiskOutcome.Fail(404, "resource_not_found");
        var row = await c.Db.StockLevels.SingleOrDefaultAsync(l => l.LocationId == location.Id && l.ItemId == cmd.ItemId, c.Ct); if ((row?.Version ?? 0) != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (row == null)
        {
            if (location.Status != SupplierPolicy.Active) return RiskOutcome.Fail(409, "location_inactive");
            if (!await c.Db.PartCatalogItems.AnyAsync(p => p.Id == cmd.ItemId && p.Status == SupplierPolicy.Active, c.Ct)) return RiskOutcome.Invalid(new() { ["itemId"] = ["linked_resource_unavailable"] }, 422, "linked_resource_unavailable");
            c.Db.StockLevels.Add(row = new() { TenantId = c.Actor.TenantId, LocationId = location.Id, ItemId = cmd.ItemId, VesselId = location.VesselId });
        }
        else row.Revision++;
        (row.Minimum, row.Maximum) = (low, high); await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(location.Id, row.Revision);
    }

    // The balance is always the sum of the ledger. Null: no movement yet.
    internal static async Task<(decimal? Balance, long Sequence)> Held(PoseidonDbContext db, Guid location, Guid item, CancellationToken ct)
    {
        var x = await db.StockMovements.AsNoTracking().Where(m => m.LocationId == location && m.ItemId == item).GroupBy(m => m.ItemId).Select(g => new { Sum = g.Sum(m => m.Quantity), Last = g.Max(m => m.Sequence) }).SingleOrDefaultAsync(ct);
        return (x?.Sum, x?.Last ?? 0);
    }
    internal static StockMovement Entry(TrustedActor a, StockLocation location, PartCatalogItem item, Guid id, string kind, decimal quantity, (decimal? Balance, long Sequence) held, DateTimeOffset occurred, DateTimeOffset now) => new()
    {
        TenantId = a.TenantId, Id = id, GroupId = id, VesselId = location.VesselId, LocationId = location.Id, ItemId = item.Id, Sequence = held.Sequence + 1, Kind = kind, Quantity = quantity,
        BalanceAfter = (held.Balance ?? 0) + quantity, Unit = item.Unit, OccurredAt = occurred, ActorId = a.Id, RecordedAt = now
    };
    private static async Task<RiskOutcome> Post(HttpContext h, RiskContext<StockMovementCommand> c)
    {
        var cmd = c.Command; if (cmd.Id == Guid.Empty || !StockPolicy.PostedKinds.Contains(cmd.Kind) || (cmd.Kind == StockPolicy.Transfer) != (cmd.ToLocationId != null) || cmd.ToLocationId == cmd.LocationId || cmd.WorkOrderId != null && cmd.Kind != StockPolicy.Issue)
            return RiskOutcome.Fail(400, "invalid_movement");
        if (cmd.OccurredAt.Offset != TimeSpan.Zero || cmd.OccurredAt > c.Now) return RiskOutcome.Invalid(new() { ["occurredAt"] = ["occurrence_time_invalid"] });
        if (await c.Db.StockMovements.AnyAsync(m => m.Id == cmd.Id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        var from = await c.Db.StockLocations.AsNoTracking().SingleOrDefaultAsync(l => l.Id == cmd.LocationId && l.VesselId == c.Vessel, c.Ct); if (from == null) return RiskOutcome.Fail(404, "resource_not_found");
        var item = await c.Db.PartCatalogItems.AsNoTracking().SingleOrDefaultAsync(p => p.Id == cmd.ItemId, c.Ct); if (item == null) return RiskOutcome.Invalid(new() { ["itemId"] = ["linked_resource_unavailable"] }, 422, "linked_resource_unavailable");
        if (from.Status != SupplierPolicy.Active) return RiskOutcome.Fail(409, "location_inactive");
        if (cmd.WorkOrderId is { } order && (c.Vessel == null || !WorkOrderEndpoints.CanRead(c.Actor) || !await c.Db.WorkOrders.Kept(c.Db).AnyAsync(w => w.Id == order && w.VesselId == c.Vessel, c.Ct)))
            return RiskOutcome.Invalid(new() { ["workOrderId"] = ["linked_resource_unavailable"] }, 422, "linked_resource_unavailable");
        StockLocation? to = null;
        if (cmd.ToLocationId is { } target)
        {
            to = await c.Db.StockLocations.AsNoTracking().SingleOrDefaultAsync(l => l.Id == target, c.Ct);
            // Material goes only to a vessel (or the shore) the person may also write to.
            if (to == null || !Writes(h, c.Actor, to.VesselId) || to.VesselId is { } other && !await RiskCommands.Vessels(c.Db, c.Actor, other).AnyAsync(c.Ct)) return RiskOutcome.Invalid(new() { ["toLocationId"] = ["linked_resource_unavailable"] }, 422, "linked_resource_unavailable");
            if (to.Status != SupplierPolicy.Active) return RiskOutcome.Fail(409, "location_inactive");
        }
        var held = await Held(c.Db, from.Id, item.Id, c.Ct); if (held.Sequence != cmd.ExpectedSequence) return RiskOutcome.Fail(409, "version_conflict");
        var posting = StockPolicy.Post(cmd.Kind, cmd.Quantity, held.Balance, cmd.Reason);
        if (posting.Refusal is { } code) return RiskOutcome.Invalid(new() { [code is "reason_required" or "invalid_reason" ? "reason" : "quantity"] = [code] }, SupplyAccess.Status(code), code);
        var row = Entry(c.Actor, from, item, cmd.Id, cmd.Kind == StockPolicy.Transfer ? StockPolicy.TransferOut : cmd.Kind, posting.Delta, held, cmd.OccurredAt, c.Now); (row.Reason, row.WorkOrderId) = (cmd.Reason, cmd.WorkOrderId);
        c.Db.StockMovements.Add(row); var added = new Dictionary<Guid, decimal>();
        if (posting.Delta > 0 && from.VesselId is { } here) added[here] = posting.Delta;
        if (to != null)
        {
            var into = Entry(c.Actor, to, item, Guid.NewGuid(), StockPolicy.TransferIn, -posting.Delta, await Held(c.Db, to.Id, item.Id, c.Ct), cmd.OccurredAt, c.Now);
            (into.Reason, into.GroupId) = (cmd.Reason, row.Id); c.Db.StockMovements.Add(into);
            if (to.VesselId is { } there && there != from.VesselId) added[there] = into.Quantity;
        }
        // More stock of a linked critical spare that no receipt of an order shows waits for a second person.
        foreach (var (vessel, quantity) in added) foreach (var spare in await c.Db.CriticalSpareStockLinks.AsNoTracking().Where(l => l.VesselId == vessel && l.ItemId == item.Id).Select(l => l.SpareId).ToArrayAsync(c.Ct))
            await ReadinessEasing.Note(c.Db, ReadinessEasingPolicy.Spare, vessel, spare, new SpareBefore(null, quantity, false), c.Actor.Id, c.Now, c.Ct);
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(row.Id, row.Sequence);
    }

    // ---- Critical spares ---------------------------------------------------------------------
    private static async Task<SpareStockLinkDto[]> Links(HttpContext h, PoseidonDbContext db, TrustedActor a, CriticalSpareRevision[] rows, CancellationToken ct)
    {
        var ids = rows.Select(r => r.SpareId).ToArray(); var links = await db.CriticalSpareStockLinks.AsNoTracking().Where(l => ids.Contains(l.SpareId)).ToDictionaryAsync(l => l.SpareId, ct); var result = new Dictionary<Guid, SpareStockLinkDto>();
        foreach (var g in rows.GroupBy(r => r.VesselId))
        {
            var ledger = await SpareLedger.Read(db, g.Key, ct); var can = Writes(h, a, g.Key);
            foreach (var r in g)
            {
                var d = CriticalSpareEndpoints.Content(r).Definition; var l = links.GetValueOrDefault(r.SpareId);
                result[r.SpareId] = new(r.SpareId, r.VesselId, d.PartNumber, d.Name, d.Unit, l?.ItemId, l?.LinkedAt, SupplyAmounts.Text(ledger.GetValueOrDefault(r.SpareId)?.Balance), can && l == null);
            }
        }
        return [.. rows.Select(r => result[r.SpareId])];
    }
    private static async Task<IResult> SpareLinks(HttpContext h, PoseidonDbContext db)
    {
        var (a, reach, page, error) = await SupplyAccess.BeginPage(h, db, Read, x => SupplyAccess.ReadsStock(x) && CriticalSpareEndpoints.CanRead(x), "itemId"); if (error != null) return error; var ct = h.RequestAborted; var ids = reach!.Ids;
        if (!OperationVesselList.OptionalVessel(h.Request.Query, out var item, "itemId")) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var found = db.CriticalSpareRevisions.AsNoTracking().Where(r => ids.Contains(r.VesselId) && db.CriticalSpares.Any(s => s.VesselId == r.VesselId && s.Id == r.SpareId && s.Revision == r.Revision) && (item == null || db.CriticalSpareStockLinks.Any(l => l.SpareId == r.SpareId && l.ItemId == item)));
        var rows = await page!.Slice(found.OrderBy(r => r.SpareId)).ToArrayAsync(ct);
        return await SupplyAccess.Ok(h, Read, new SpareStockLinksDto("spare-stock-links.v1", await Links(h, db, a!, rows, ct), await found.CountAsync(ct), page.Page, page.Size));
    }
    // A person decides once which catalog part a critical spare is. Its declared stock is not copied: somebody counts and posts the opening stocktake.
    private static async Task<RiskOutcome> Link(RiskContext<SpareStockLinkCommand> c)
    {
        var vessel = c.Vessel!.Value; if (!CriticalSpareEndpoints.CanRead(c.Actor)) return RiskOutcome.Fail(403, "permission_denied");
        var spare = await CriticalSpareEndpoints.CurrentRevisions(c.Db, vessel).SingleOrDefaultAsync(r => r.SpareId == c.RouteId, c.Ct); if (spare == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (await c.Db.CriticalSpareStockLinks.AnyAsync(l => l.SpareId == spare.SpareId || l.VesselId == vessel && l.ItemId == c.Command.ItemId, c.Ct)) return RiskOutcome.Fail(409, "spare_already_linked");
        var item = await c.Db.PartCatalogItems.AsNoTracking().SingleOrDefaultAsync(p => p.Id == c.Command.ItemId && p.Status == SupplierPolicy.Active, c.Ct);
        if (item == null) return RiskOutcome.Invalid(new() { ["itemId"] = ["linked_resource_unavailable"] }, 422, "linked_resource_unavailable");
        if (!string.Equals(item.Unit, CriticalSpareEndpoints.Content(spare).Definition.Unit, StringComparison.OrdinalIgnoreCase)) return RiskOutcome.Invalid(new() { ["itemId"] = ["unit_mismatch"] }, 422, "unit_mismatch");
        c.Db.CriticalSpareStockLinks.Add(new() { TenantId = c.Actor.TenantId, VesselId = vessel, SpareId = spare.SpareId, ItemId = item.Id, LinkedBy = c.Actor.Id, LinkedAt = c.Now });
        // From now on the ledger says the stock: the declared count still counts where it is lower, until a second person confirms.
        await ReadinessEasing.Note(c.Db, ReadinessEasingPolicy.Spare, vessel, spare.SpareId, new SpareBefore(CriticalSpareEndpoints.Content(spare), null, true), c.Actor.Id, c.Now, c.Ct);
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(spare.SpareId, 1);
    }
}

// The ledger stock of the linked critical spares of one vessel, over all its locations. Spares without a link are not in the result.
internal sealed record SpareLedger(CriticalSparePolicy.LedgerStock Stock)
{
    internal decimal? Balance => Stock.Balance;
    internal static async Task<Dictionary<Guid, SpareLedger>> Read(PoseidonDbContext db, Guid vessel, CancellationToken ct)
    {
        var links = await db.CriticalSpareStockLinks.AsNoTracking().Where(l => l.VesselId == vessel).ToArrayAsync(ct); if (links.Length == 0) return [];
        var items = links.Select(l => l.ItemId).ToArray();
        var moves = (await db.StockMovements.AsNoTracking().Where(m => m.VesselId == vessel && items.Contains(m.ItemId)).OrderBy(m => m.RecordedAt).ThenBy(m => m.Sequence)
            .Select(m => new { m.ItemId, Entry = new CriticalSparePolicy.LedgerEntry(m.LocationId, m.Kind, m.Quantity, m.BalanceAfter, m.OccurredAt, m.GroupId, m.WorkOrderId) }).ToArrayAsync(ct)).ToLookup(m => m.ItemId, m => m.Entry);
        return links.ToDictionary(l => l.SpareId, l => new SpareLedger(CriticalSparePolicy.Ledger([.. moves[l.ItemId]])));
    }
    internal static SpareStockProjection Project(CriticalSpareContent c, IReadOnlyCollection<SpareConsumption>? use, SpareLedger? ledger)
    { var (content, consumption) = Apply(c, use, ledger); return CriticalSparePolicy.Project(content, consumption); }
    internal static (CriticalSpareContent Content, IReadOnlyCollection<SpareConsumption>? Consumption) Apply(CriticalSpareContent c, IReadOnlyCollection<SpareConsumption>? use, SpareLedger? ledger) =>
        ledger == null ? (c, use) : CriticalSparePolicy.WithLedger(c, use, ledger.Stock);
}
