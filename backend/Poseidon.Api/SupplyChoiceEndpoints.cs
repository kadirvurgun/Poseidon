using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// One record a form can refer to. Quantity, Unit and ItemId are what a low-stock proposal asks for; SupplierId is the chosen supplier of an award.
public sealed record SupplyChoiceDto(Guid Id, string Code, string Name, Guid? VesselId, string? VesselCode, string? Unit, string? Quantity, Guid? ItemId, Guid? SupplierId);
// Total: how many records fit the search. Only the first ones are sent, and a form says so.
public sealed record SupplyChoicesDto(string SchemaVersion, SupplyChoiceDto[] Items, int Total);

// NP-12: the records that purchasing and stock forms choose from, searched on the server, so that a form reaches every record however many there are.
// Each kind asks for the right that its own page asks for; the command that uses the choice checks the reference again.
public static class SupplyChoiceEndpoints
{
    private const string Action = "SupplyChoiceRead"; private const int Shown = 20;
    public static void MapSupplyChoices(this IEndpointRouteBuilder app) =>
        app.MapGroup("/api/v1/purchasing/choices").RequireAuthorization("DirectoryRead").MapGet("/{kind}", List).WithName("SupplyChoiceList").Produces<SupplyChoicesDto>();

    private static bool Reads(string kind, TrustedActor? a) => kind switch
    {
        "parts" => SupplyAccess.ReadsPurchases(a) || SupplyAccess.ReadsStock(a),
        "suppliers" => SupplyAccess.ReadsSuppliers(a),
        "requisitions" => SupplyAccess.ReadsPurchases(a),
        "awards" => SupplyAccess.SeesPrices(a),
        "locations" => SupplyAccess.Has(a, StockPolicy.WritePermission),
        "work-orders" => (SupplyAccess.ReadsPurchases(a) || SupplyAccess.ReadsStock(a)) && WorkOrderEndpoints.CanRead(a!),
        "spare-proposals" => SupplyAccess.ReadsPurchases(a) && CriticalSpareEndpoints.CanRead(a!),
        "spares" => SupplyAccess.ReadsStock(a) && CriticalSpareEndpoints.CanRead(a!),
        _ => false
    };
    // q searches; id finds one record of the kind, for a form that was opened with a link. itemId: only spares in the unit of that part. shore: with a vessel the
    // locations ashore too, without one only those.
    private static async Task<IResult> List(string kind, HttpContext h, PoseidonDbContext db)
    {
        var (a, reach, error) = await SupplyAccess.Begin(h, db, Action, x => Reads(kind, x), "q", "id", "itemId", "shore"); if (error != null) return error; var ct = h.RequestAborted; var query = h.Request.Query;
        var q = ((string?)query["q"] ?? "").Trim(); q = VesselRegistryPolicy.SearchFold(q);
        if (q.Length > 100 || q.Any(char.IsControl) || !OperationVesselList.OptionalVessel(query, out var id, "id") || !OperationVesselList.OptionalVessel(query, out var item, "itemId") || kind is "work-orders" or "spare-proposals" or "spares" && reach!.Filter == null)
            return await RiskCommands.Fail(h, Action, 400, "invalid_query");
        var (rows, total) = kind switch
        {
            "parts" => await Parts(db, q, id, ct), "suppliers" => await Suppliers(db, q, id, ct), "requisitions" => await Requisitions(h, db, a!, reach!, q, id, ct), "awards" => await Awards(h, db, a!, reach!, q, id, ct),
            "locations" => await Locations(h, db, a!, reach!, q, id, query["shore"] == "true", ct), "work-orders" => await WorkOrders(db, reach!.Filter!.Value, q, id, ct), "spare-proposals" => await Proposals(db, reach!.Filter!.Value, q, id, ct),
            _ => await Spares(db, reach!.Filter!.Value, q, id, item, ct)
        };
        return await SupplyAccess.Ok(h, Action, new SupplyChoicesDto("supply-choices.v1", rows, total));
    }
    private static long? Number(string q, string prefix) => new SupplyPage(q, 1, Shown, null, false, null).Number(prefix);

    private static async Task<(SupplyChoiceDto[], int)> Parts(PoseidonDbContext db, string q, Guid? id, CancellationToken ct)
    {
        var found = db.PartCatalogItems.AsNoTracking().Where(p => id == null ? p.Status == SupplierPolicy.Active && (q == "" || p.Code.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(q) || p.Name.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(q)) : p.Id == id);
        return (await found.OrderBy(p => p.Code).ThenBy(p => p.Id).Take(Shown).Select(p => new SupplyChoiceDto(p.Id, p.Code, p.Name, null, null, p.Unit, null, null, null)).ToArrayAsync(ct), await found.CountAsync(ct));
    }
    private static async Task<(SupplyChoiceDto[], int)> Suppliers(PoseidonDbContext db, string q, Guid? id, CancellationToken ct)
    {
        var found = db.Suppliers.AsNoTracking().Where(s => id == null ? s.Status == SupplierPolicy.Active && (q == "" || s.Code.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(q) || s.Name.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(q)) : s.Id == id);
        return (await found.OrderBy(s => s.Code).ThenBy(s => s.Id).Take(Shown).Select(s => new SupplyChoiceDto(s.Id, s.Code, s.Name, null, null, null, null, null, null)).ToArrayAsync(ct), await found.CountAsync(ct));
    }
    private static async Task<(SupplyChoiceDto[], int)> Requisitions(HttpContext h, PoseidonDbContext db, TrustedActor a, OperationVesselReach reach, string q, Guid? id, CancellationToken ct)
    {
        var ids = reach.Read.Where(v => Purchasing.Buys(h, a, v.Id)).Select(v => v.Id).ToArray(); var number = Number(q, "pr");
        var found = db.PurchaseRequisitions.AsNoTracking().Where(r => ids.Contains(r.VesselId) && r.State == PurchasePolicy.Approved && (id == null || r.Id == id) && (q == "" || r.Number == number || r.Title.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(q)));
        var rows = await found.OrderByDescending(r => r.Number).Take(Shown).ToArrayAsync(ct);
        return ([.. rows.Select(r => new SupplyChoiceDto(r.Id, Purchasing.Number("PR", r.Number), r.Title, r.VesselId, reach.Named(r.VesselId).Code, null, null, null, null))], await found.CountAsync(ct));
    }
    // An order is made from what one supplier was chosen for.
    private static async Task<(SupplyChoiceDto[], int)> Awards(HttpContext h, PoseidonDbContext db, TrustedActor a, OperationVesselReach reach, string q, Guid? id, CancellationToken ct)
    {
        var ids = reach.Read.Where(v => Purchasing.Buys(h, a, v.Id)).Select(v => v.Id).ToArray(); long? number = Number(q, "rfq"), asked = Number(q, "pr");
        var found = from r in db.PurchaseRfqs.AsNoTracking() join l in db.PurchaseRfqSuppliers.AsNoTracking() on r.Id equals l.RfqId join s in db.Suppliers.AsNoTracking() on l.SupplierId equals s.Id join p in db.PurchaseRequisitions.AsNoTracking() on r.RequisitionId equals p.Id
            where ids.Contains(r.VesselId) && r.State == PurchasePolicy.Awarded && (id == null || r.Id == id) && db.PurchaseAwards.Any(w => w.RfqId == r.Id && db.SupplierQuotations.Any(x => x.Id == w.QuotationId && x.SupplierId == s.Id)) &&
                (q == "" || r.Number == number || p.Number == asked || p.Title.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(q) || s.Code.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(q) || s.Name.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(q))
            select new { r.Id, r.Number, r.VesselId, SupplierId = s.Id, s.Name };
        var rows = await found.OrderByDescending(x => x.Number).ThenBy(x => x.Name).ThenBy(x => x.SupplierId).Take(Shown).ToArrayAsync(ct);
        return ([.. rows.Select(x => new SupplyChoiceDto(x.Id, Purchasing.Number("RFQ", x.Number), x.Name, x.VesselId, reach.Named(x.VesselId).Code, null, null, null, x.SupplierId))], await found.CountAsync(ct));
    }
    // Active locations the person may write to.
    private static async Task<(SupplyChoiceDto[], int)> Locations(HttpContext h, PoseidonDbContext db, TrustedActor a, OperationVesselReach reach, string q, Guid? id, bool shore, CancellationToken ct)
    {
        var ids = shore && reach.Filter == null ? [] : reach.Read.Where(v => SupplyAccess.On(h, a, v.Id, StockPolicy.WritePermission)).Select(v => v.Id).ToArray(); var ashore = (shore || reach.Filter == null) && SupplyAccess.On(h, a, null, StockPolicy.WritePermission);
        var found = db.StockLocations.AsNoTracking().Where(l => l.Status == SupplierPolicy.Active && (l.VesselId != null && ids.Contains(l.VesselId.Value) || ashore && l.VesselId == null) && (id == null || l.Id == id) && (q == "" || l.Code.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(q) || l.Name.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(q)));
        var rows = await found.OrderBy(l => l.Code).ThenBy(l => l.Id).Take(Shown).ToArrayAsync(ct);
        return ([.. rows.Select(l => new SupplyChoiceDto(l.Id, l.Code, l.Name, l.VesselId, l.VesselId is { } v ? reach.Named(v).Code : null, null, null, null, null))], await found.CountAsync(ct));
    }
    // A work order keeps its number and text inside one document, so the search looks through that document; newest first.
    private static async Task<(SupplyChoiceDto[], int)> WorkOrders(PoseidonDbContext db, Guid vessel, string q, Guid? id, CancellationToken ct)
    {
        // The document holds letters outside ASCII as escapes, so the escapes of the Turkish letters are folded too.
        var text = JsonSerializer.Serialize(q)[1..^1].ToUpperInvariant();
        var found = db.WorkOrders.AsNoTracking().Kept(db).Where(w => w.VesselId == vessel && (id == null || w.Id == id) && (q == "" || w.FieldsJson.ToUpper().Replace("\\U0130", "I").Replace("\\U0131", "I").Replace("\\U011F", "\\U011E").Replace("\\U015F", "\\U015E").Replace("\\U00FC", "\\U00DC").Replace("\\U00F6", "\\U00D6").Replace("\\U00E7", "\\U00C7").Contains(text)));
        var rows = await found.OrderByDescending(w => w.SavedAt).ThenBy(w => w.Id).Take(Shown).Select(w => new { w.Id, w.FieldsJson }).ToArrayAsync(ct);
        return ([.. rows.Select(w => { var f = WorkOrderPolicy.ReadFields(w.FieldsJson); return new SupplyChoiceDto(w.Id, f.GetValueOrDefault("work_order_no")?.Value ?? w.Id.ToString("D")[..8], f.GetValueOrDefault("description")?.Value ?? "", vessel, null, null, null, null, null); })], await found.CountAsync(ct));
    }
    private static bool Matches(CriticalSpareDefinition d, string q) => q == "" || VesselRegistryPolicy.SearchMatches(d.PartNumber, q) || VesselRegistryPolicy.SearchMatches(d.Name, q);
    // Low-stock proposals that nobody asked for yet. A proposal of a spare that is linked to a catalog part brings that part with it.
    private static async Task<(SupplyChoiceDto[], int)> Proposals(PoseidonDbContext db, Guid vessel, string q, Guid? id, CancellationToken ct)
    {
        var open = await db.TechnicalRequisitions.AsNoTracking().Where(r => r.VesselId == vessel && r.State != "REJECTED" && (id == null || r.Id == id) &&
            !db.PurchaseRequisitions.Any(p => p.TechnicalRequisitionId == r.Id && p.State != PurchasePolicy.Rejected && p.State != PurchasePolicy.Cancelled)).ToArrayAsync(ct);
        var ids = open.Select(r => r.Id).ToArray(); var spareIds = open.Select(r => r.SpareId).ToArray();
        var revisions = await db.TechnicalRequisitionRevisions.AsNoTracking().Where(r => r.VesselId == vessel && ids.Contains(r.RequisitionId) && db.TechnicalRequisitions.Any(o => o.VesselId == vessel && o.Id == r.RequisitionId && o.Revision == r.Revision)).ToDictionaryAsync(r => r.RequisitionId, ct);
        var spares = await CriticalSpareEndpoints.CurrentRevisions(db, vessel).Where(r => spareIds.Contains(r.SpareId)).ToDictionaryAsync(r => r.SpareId, ct);
        var links = await db.CriticalSpareStockLinks.AsNoTracking().Where(l => l.VesselId == vessel && spareIds.Contains(l.SpareId)).ToDictionaryAsync(l => l.SpareId, l => l.ItemId, ct);
        var rows = open.Where(r => revisions.ContainsKey(r.Id) && spares.ContainsKey(r.SpareId)).Select(r => (Head: r, Proposal: CriticalSpareEndpoints.Content(revisions[r.Id]), Spare: CriticalSpareEndpoints.Content(spares[r.SpareId]).Definition))
            .Where(x => Matches(x.Spare, q)).OrderByDescending(x => x.Proposal.ProposedAt).ThenBy(x => x.Head.Id).ToArray();
        return ([.. rows.Take(Shown).Select(x => new SupplyChoiceDto(x.Head.Id, x.Spare.PartNumber, x.Spare.Name, vessel, null, x.Spare.Unit, x.Proposal.ApprovedQuantity ?? x.Proposal.ProposedQuantity, links.TryGetValue(x.Head.SpareId, out var item) ? item : null, null))], rows.Length);
    }
    // Critical spares that still show the stock a person declared, and whose unit is the unit of the part.
    private static async Task<(SupplyChoiceDto[], int)> Spares(PoseidonDbContext db, Guid vessel, string q, Guid? id, Guid? item, CancellationToken ct)
    {
        var unit = item == null ? null : await db.PartCatalogItems.AsNoTracking().Where(p => p.Id == item).Select(p => p.Unit).SingleOrDefaultAsync(ct);
        var all = await CriticalSpareEndpoints.CurrentRevisions(db, vessel).Where(r => (id == null || r.SpareId == id) && !db.CriticalSpareStockLinks.Any(l => l.SpareId == r.SpareId)).ToArrayAsync(ct);
        var rows = all.Select(r => (r.SpareId, CriticalSpareEndpoints.Content(r).Definition)).Where(x => Matches(x.Definition, q) && (item == null || string.Equals(x.Definition.Unit, unit, StringComparison.OrdinalIgnoreCase))).OrderBy(x => x.Definition.PartNumber, StringComparer.Ordinal).ThenBy(x => x.SpareId).ToArray();
        return ([.. rows.Take(Shown).Select(x => new SupplyChoiceDto(x.SpareId, x.Definition.PartNumber, x.Definition.Name, vessel, null, x.Definition.Unit, null, null, null))], rows.Length);
    }
}
