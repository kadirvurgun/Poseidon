using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// Price, currency and text of a line come from the awarded quotation; the order decides the quantity and the documents asked for with it.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OrderLineInput([property: JsonRequired] int LineNo, [property: JsonRequired] string Quantity, [property: JsonRequired] bool RequiresMaterialDeclaration, [property: JsonRequired] bool RequiresConformityDeclaration)
{ public override string ToString() => nameof(OrderLineInput); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OrderSaveCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] Guid RfqId, [property: JsonRequired] Guid SupplierId, string? DeliveryPlace, DateOnly? DeliveryOn, string? Terms,
    [property: JsonRequired] OrderLineInput[] Lines)
{ public override string ToString() => nameof(OrderSaveCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReceiptLineInput([property: JsonRequired] int LineNo, [property: JsonRequired] string Received, string? Damaged, string? ReasonCode, string? Note)
{ public override string ToString() => nameof(ReceiptLineInput); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReceiptCommand([property: JsonRequired] uint ExpectedVersion, Guid? LocationId, string? DeliveryNote, [property: JsonRequired] DateTimeOffset ReceivedAt, [property: JsonRequired] ReceiptLineInput[] Lines)
{ public override string ToString() => nameof(ReceiptCommand); }

// Takes over goods that were recorded above the order and that its approved revision now asks for. LocationId: where the catalog goods are.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TakeOverCommand([property: JsonRequired] uint ExpectedVersion, Guid? LocationId)
{ public override string ToString() => nameof(TakeOverCommand); }

// Excess: what came in above the order and its tolerance. It is recorded, not accepted.
public sealed record OrderLineDto(int LineNo, Guid? ItemId, string Description, string Unit, string Quantity, string? UnitPrice, string? Total, string Accepted, string Damaged, string Excess, string TakeOver, string Outstanding, string? AcceptedValue,
    bool RequiresMaterialDeclaration, bool RequiresConformityDeclaration, Guid? QuotationId, string? QuotationReference);
public sealed record ReceiptLineDto(int LineNo, string Received, string Damaged, string Accepted, string Excess, string? ReasonCode, string? Note, bool Stocked);
// Everything ordered for the same requisition that was not cancelled, this order first, in the currency of the limit it is measured with.
// Amount is null when an order is in a currency without a recorded rate to that one.
public sealed record OrderShareDto(Guid Id, string Number, string State, string Currency, string Total, string? Converted);
public sealed record OrderSumDto(string Currency, string? Amount, OrderShareDto[] Orders);
// Other requisitions of the vessel that buy the same item or from the same supplier: every open order, and the finished ones of the last Days. Information for the
// approver; it decides nothing. Total: how many there are; the newest are sent.
public sealed record RelatedOrderDto(Guid Id, string Number, string State, string Supplier, bool SameSupplier, string[] SameItems, string Currency, string Total, DateTimeOffset SavedAt);
public sealed record RelatedOrdersDto(int Days, int Total, RelatedOrderDto[] Items);
public sealed record ReceiptDto(Guid Id, int Sequence, int OrderRevision, Guid? LocationId, string? Location, string? DeliveryNote, DateTimeOffset ReceivedAt, Guid ActorId, DateTimeOffset RecordedAt, ReceiptLineDto[] Lines);
// Total, with Currency, is the sum of the lines; an order has one currency. LimitSetId: the approved limits the approval was given under.
// PricesWithheld: the reader has no right to see prices, so every price, value and quotation of the order is null.
public sealed record OrderDto(Guid Id, Guid VesselId, string VesselCode, string VesselName, string Number, int OrderRevision, string State, Guid RfqId, string RfqNumber, Guid RequisitionId, string RequisitionNumber, SupplierRefDto Supplier,
    string Currency, string? Total, bool PricesWithheld, OrderSumDto? Sum, RelatedOrdersDto? Related, string? DeliveryPlace, DateOnly? DeliveryOn, string? Terms, OrderLineDto[] Lines, ReceiptDto[] Receipts, long Revision, uint Version, Guid CreatedBy, Guid? ApprovedBy, DateTimeOffset? ApprovedAt, Guid? LimitSetId,
    DateTimeOffset? IssuedAt, DateTimeOffset SavedAt, bool CanEdit, string? ReceiveRefusal, SupplyStepDto[] Steps, PurchaseEventDto[] History);
public sealed record OrdersDto(string SchemaVersion, OrderDto[] Items, int Total, int Page, int PageSize, string[] DiscrepancyReasons, bool LimitsApproved, string ReceiptTolerancePercent, OperationVesselDto[] Vessels, string[] Coverage);

public static class PurchaseOrderEndpoints
{
    public static void MapPurchaseOrders(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/purchasing/orders").RequireAuthorization("DirectoryRead");
        g.MapGet("", List).WithName("PurchaseOrderList").Produces<OrdersDto>();
        g.MapGet("/{id:guid}", Detail).WithName("PurchaseOrderRead").Produces<OrderDto>();
        void Map<T>(string method, string path, string name, Func<HttpContext, TrustedActor, Guid?, bool> allowed, Func<HttpContext, RiskContext<T>, Task<RiskOutcome>> apply) where T : class =>
            g.MapMethods(path, [method], (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<T>(h, db, name, Purchasing.Command, true, id, null, (a, v) => allowed(h, a, v), _ => id, c => apply(h, c),
                async (d, a, v, key, ct) => (await Describe(h, d, a, [.. await d.PurchaseOrders.AsNoTracking().Where(r => r.Id == key && r.VesselId == v).ToArrayAsync(ct)], true, ct)).SingleOrDefault()))
                .WithName(name).Accepts<T>("application/json").Produces<OrderDto>().Produces<RiskFailure>(422);
        Map<OrderSaveCommand>("PUT", "/{id:guid}", "PurchaseOrderSave", Purchasing.Buys, (_, c) => Save(c));
        Map<PurchaseStepCommand>("POST", "/{id:guid}/steps", "PurchaseOrderStep", (h, a, v) => Purchasing.Buys(h, a, v) || Approves(h, a, v), Step);
        Map<ReceiptCommand>("POST", "/{id:guid}/receipts", "PurchaseOrderReceive", Receives, Receive);
        Map<TakeOverCommand>("POST", "/{id:guid}/excess", "PurchaseOrderTakeOver", Receives, TakeOver);
    }
    private static bool Approves(HttpContext h, TrustedActor a, Guid? vessel) => SupplyAccess.SeesPrices(a) && vessel != null && SupplyAccess.On(h, a, vessel, PurchasePolicy.OrderApprovePermission);
    private static bool Receives(HttpContext h, TrustedActor a, Guid? vessel) => SupplyAccess.ReadsPurchases(a) && vessel != null && SupplyAccess.On(h, a, vessel, StockPolicy.WritePermission);
    private static bool May(HttpContext h, TrustedActor a, Guid vessel, string action) => PurchasePolicy.OrderDecision(action) ? Approves(h, a, vessel) : Purchasing.Buys(h, a, vessel);
    // ---- Approval ------------------------------------------------------------------------
    // What every decision on these orders is measured with: the approved limits, the other orders of the same requisitions and the recorded rates.
    private sealed record Basis(PurchaseLimitSet? Set, PurchaseLimitContent? Limits, ILookup<Guid, PurchaseOrder> Orders, PurchasePolicy.RecordedRate[] Rates, DateOnly Today);
    private static async Task<Basis> BasisOf(PoseidonDbContext db, Guid[] requisitions, DateTimeOffset now, CancellationToken ct)
    {
        var set = await PurchaseLimitEndpoints.Current(db, ct); var limits = set == null ? null : SupplyAccess.Of<PurchaseLimitContent>(set.ContentJson);
        var orders = await db.PurchaseOrders.AsNoTracking().Where(o => requisitions.Contains(o.RequisitionId) && o.State != PurchasePolicy.Cancelled).OrderBy(o => o.Number).ToArrayAsync(ct);
        return new(set, limits, orders.ToLookup(o => o.RequisitionId), await PurchaseRfqEndpoints.RatesOf(db, orders.Select(o => o.Currency).Concat(limits?.Limits.Select(l => l.Currency) ?? []), ct), DateOnly.FromDateTime(now.UtcDateTime));
    }
    // given: judge an approval that was already given; orders approved after it do not count against it.
    private static (PurchaseLimitPolicy.Assessment Sum, PurchaseOrder[] Orders) Assess(HttpContext h, Basis x, PurchaseOrder o, Guid who, bool given)
    {
        PurchaseOrder[] orders = [o, .. x.Orders[o.RequisitionId].Where(r => r.Id != o.Id && (!given || r.ApprovedAt != null && r.ApprovedAt <= o.ApprovedAt))];
        return (PurchaseLimitPolicy.Assess(x.Limits, WorkOrderExecutionEndpoints.Roles(h, o.TenantId, who), o.VesselId, [.. orders.Select(r => new Money(r.Total, r.Currency))], x.Rates, x.Today), orders);
    }
    private static string? ApprovalRefusal(HttpContext h, Basis x, PurchaseOrder o, Guid who, bool expired, bool given = false)
    {
        var (sum, _) = Assess(h, x, o, who, given);
        // Who recorded a rate that the total is converted with does not approve that total.
        return expired ? "quotation_expired" : sum.Refusal ?? (x.Rates.Any(r => sum.Rates.Contains(r.Id) && r.ActorId == who) ? "separation_of_duties" : null);
    }
    private static bool StillApproves(HttpContext h, PurchaseOrder o) => h.RequestServices.GetRequiredService<FederationSettings>().People(o.TenantId).Any(m => m.ActorId == o.ApprovedBy && m.ActorKind == "Human" &&
        (m.SystemAdministrator || (m.Permissions ?? []).Contains(PurchasePolicy.OrderApprovePermission)) && (m.SystemAdministrator || m.TenantWideManage || m.VesselGrants?.Any(v => v.VesselId == o.VesselId && v.CanEdit) == true));
    // An order goes to the supplier only while the approval still holds: the price is still offered, the supplier is still used, the approver may still
    // approve and the limits that are in force now still cover it.
    private static string? IssueRefusal(HttpContext h, Basis x, PurchaseOrder o, bool expired, bool supplierActive) => expired ? "quotation_expired" : !supplierActive ? "supplier_inactive" :
        o.ApprovedBy is { } who && StillApproves(h, o) && ApprovalRefusal(h, x, o, who, false, true) == null ? null : "approval_no_longer_valid";
    private static decimal Excess(int line, IEnumerable<GoodsReceiptLine> received) => received.Where(r => r.LineNo == line).Sum(r => r.Excess);
    // More came in than the order asks for; only a further revision can take it over.
    private static bool OpenExcess(PurchaseOrder o, IEnumerable<PurchaseOrderLine> lines, IReadOnlyCollection<GoodsReceiptLine> received) => lines.Any(l => Excess(l.LineNo, received) > Match(o, l, received).Outstanding);
    private static decimal TakesOver(PurchaseOrder o, PurchaseOrderLine l, IReadOnlyCollection<GoodsReceiptLine> received) => PurchasePolicy.Receivable(o.State) ? PurchasePolicy.TakeOver(Excess(l.LineNo, received), Match(o, l, received).Outstanding) : 0;

    private const int RelatedDays = 90, RelatedShown = 20;
    private static async Task<RelatedOrdersDto> Related(PoseidonDbContext db, PurchaseOrder o, Guid[] items, DateTimeOffset now, CancellationToken ct)
    {
        var since = now.AddDays(-RelatedDays); string[] done = [PurchasePolicy.Received, PurchasePolicy.Closed];
        var found = db.PurchaseOrders.AsNoTracking().Where(r => r.VesselId == o.VesselId && r.RequisitionId != o.RequisitionId && r.State != PurchasePolicy.Cancelled && (!done.Contains(r.State) || r.SavedAt >= since) &&
            (r.SupplierId == o.SupplierId || db.PurchaseOrderLines.Any(l => l.OrderId == r.Id && l.ItemId != null && items.Contains(l.ItemId.Value))));
        var rows = await found.OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).Take(RelatedShown).ToArrayAsync(ct); var ids = rows.Select(r => r.Id).ToArray(); var supplierIds = rows.Select(r => r.SupplierId).ToArray();
        var names = await db.Suppliers.AsNoTracking().Where(s => supplierIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var same = (await db.PurchaseOrderLines.AsNoTracking().Where(l => ids.Contains(l.OrderId) && l.ItemId != null && items.Contains(l.ItemId.Value)).OrderBy(l => l.LineNo).Select(l => new { l.OrderId, l.Description }).ToArrayAsync(ct)).ToLookup(l => l.OrderId, l => l.Description);
        return new(RelatedDays, await found.CountAsync(ct), [.. rows.Select(r => new RelatedOrderDto(r.Id, Purchasing.Number("PO", r.Number), r.State, names[r.SupplierId], r.SupplierId == o.SupplierId, [.. same[r.Id].Distinct()], r.Currency, SupplyAmounts.Text(r.Total), r.SavedAt))]);
    }

    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        var (a, reach, page, error) = await SupplyAccess.BeginPage(h, db, Purchasing.Read, SupplyAccess.ReadsPurchases); if (error != null) return error; var ct = h.RequestAborted; var ids = reach!.Ids; var number = page!.Number("po");
        var found = db.PurchaseOrders.AsNoTracking().Where(r => ids.Contains(r.VesselId) && (page.State == null || r.State == page.State) && (page.Q == "" || r.Number == number || db.Suppliers.Any(s => s.Id == r.SupplierId && (s.Code.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q) || s.Name.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q)))));
        var rows = await page.Slice(page.Order(found, new() { ["number"] = r => r.Number, ["vessel"] = r => db.Vessels.Where(v => v.Id == r.VesselId).Select(v => v.Code).First(), ["supplier"] = r => db.Suppliers.Where(s => s.Id == r.SupplierId).Select(s => s.Name).First(),
            ["deliveryOn"] = r => r.DeliveryOn, ["savedAt"] = r => r.SavedAt }, "number", true).ThenBy(r => r.Id)).ToArrayAsync(ct);
        var limits = await PurchaseLimitEndpoints.Current(db, ct);
        return await SupplyAccess.Ok(h, Purchasing.Read, new OrdersDto("purchase-orders.v1", await Describe(h, db, a!, rows, false, ct), await found.CountAsync(ct), page.Page, page.Size, PurchasePolicy.DiscrepancyReasons, limits != null,
            SupplyAmounts.Text(PurchaseLimitPolicy.Tolerance(limits == null ? null : SupplyAccess.Of<PurchaseLimitContent>(limits.ContentJson))), OperationVesselList.Describe(reach.Scoped, v => Purchasing.Buys(h, a!, v)), reach.Coverage));
    }
    private static async Task<IResult> Detail(Guid id, HttpContext h, PoseidonDbContext db)
    {
        var (a, reach, error) = await SupplyAccess.Begin(h, db, Purchasing.Read, SupplyAccess.ReadsPurchases); if (error != null) return error; var ids = reach!.Ids;
        var row = await db.PurchaseOrders.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id && ids.Contains(r.VesselId), h.RequestAborted); if (row == null) return await RiskCommands.Fail(h, Purchasing.Read, 404, "resource_not_found");
        return await SupplyAccess.Ok(h, Purchasing.Read, (await Describe(h, db, a!, [row], true, h.RequestAborted))[0], id);
    }
    private static async Task<OrderDto[]> Describe(HttpContext h, PoseidonDbContext db, TrustedActor a, PurchaseOrder[] rows, bool history, CancellationToken ct)
    {
        var ids = rows.Select(r => r.Id).ToArray(); var vesselIds = rows.Select(r => r.VesselId).Distinct().ToArray(); var requisitions = rows.Select(r => r.RequisitionId).Distinct().ToArray(); var rfqs = rows.Select(r => r.RfqId).Distinct().ToArray(); var supplierIds = rows.Select(r => r.SupplierId).Distinct().ToArray();
        var vessels = await db.Vessels.AsNoTracking().Where(v => vesselIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, ct); var prices = SupplyAccess.SeesPrices(a);
        var requisitionNumbers = await db.PurchaseRequisitions.AsNoTracking().Where(r => requisitions.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Number, ct); var rfqNumbers = await db.PurchaseRfqs.AsNoTracking().Where(r => rfqs.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Number, ct);
        var suppliers = await db.Suppliers.AsNoTracking().Where(s => supplierIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct);
        var lines = (await (from l in db.PurchaseOrderLines.AsNoTracking() join q in db.SupplierQuotations.AsNoTracking() on l.QuotationId equals q.Id where ids.Contains(l.OrderId) orderby l.LineNo select new { Line = l, q.Reference, q.ValidUntil }).ToArrayAsync(ct)).ToLookup(x => x.Line.OrderId);
        var receipts = (await db.GoodsReceipts.AsNoTracking().Where(r => ids.Contains(r.OrderId)).OrderByDescending(r => r.Sequence).ToArrayAsync(ct)).ToLookup(r => r.OrderId);
        var received = (await db.GoodsReceiptLines.AsNoTracking().Where(r => ids.Contains(r.OrderId)).OrderBy(r => r.LineNo).ToArrayAsync(ct)).ToLookup(r => r.OrderId);
        var places = receipts.SelectMany(g => g).Select(r => r.LocationId).OfType<Guid>().Distinct().ToArray(); var named = await db.StockLocations.AsNoTracking().Where(l => places.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.Code + " · " + l.Name, ct);
        var events = history ? (await db.PurchaseEvents.AsNoTracking().Where(e => e.OrderId != null && ids.Contains(e.OrderId.Value)).OrderByDescending(e => e.Revision).Take(200).ToArrayAsync(ct)).ToLookup(e => e.OrderId!.Value) : null;
        var basis = await BasisOf(db, requisitions, RiskCommands.Now(h), ct); var related = new Dictionary<Guid, RelatedOrdersDto>();
        // Only the record itself shows them, while it is still to be decided.
        if (history && prices) foreach (var o in rows.Where(o => o.State is PurchasePolicy.Draft or PurchasePolicy.Submitted)) related[o.Id] = await Related(db, o, [.. lines[o.Id].Select(l => l.Line.ItemId).OfType<Guid>().Distinct()], RiskCommands.Now(h), ct);
        return [.. rows.Select(o =>
        {
            var got = received[o.Id].ToArray(); var v = vessels[o.VesselId]; var authors = RiskCommands.AuthorIds(o.AuthorsJson); var own = lines[o.Id].ToArray(); var stocked = own.Where(l => l.Line.ItemId != null).Select(l => l.Line.LineNo).ToHashSet(); var supplier = suppliers[o.SupplierId];
            string? Price(decimal value) => prices ? SupplyAmounts.Text(value) : null; var expired = got.Length == 0 && own.Any(l => l.ValidUntil < basis.Today); var excess = OpenExcess(o, own.Select(l => l.Line), got);
            OrderSumDto? Sum()
            {
                if (!prices || o.State is not (PurchasePolicy.Draft or PurchasePolicy.Submitted)) return null; var (sum, orders) = Assess(h, basis, o, a.Id, false);
                return new(sum.Currency, SupplyAmounts.Text(sum.Sum), [.. orders.Select((r, n) => new OrderShareDto(r.Id, Purchasing.Number("PO", r.Number), r.State, r.Currency, SupplyAmounts.Text(r.Total), SupplyAmounts.Text(sum.Parts[n])))]);
            }
            string? Holds(string action) => action == "APPROVE" && o.State == PurchasePolicy.Submitted ? ApprovalRefusal(h, basis, o, a.Id, expired) :
                action == "ISSUE" && o.State == PurchasePolicy.Approved ? IssueRefusal(h, basis, o, expired, got.Length > 0 || supplier.Status == SupplierPolicy.Active) : null;
            return new OrderDto(o.Id, o.VesselId, v.Code, v.Name, Purchasing.Number("PO", o.Number), o.OrderRevision, o.State, o.RfqId, Purchasing.Number("RFQ", rfqNumbers[o.RfqId]), o.RequisitionId, Purchasing.Number("PR", requisitionNumbers[o.RequisitionId]),
                new(o.SupplierId, supplier.Code, supplier.Name, supplier.Status, supplier.Currency), o.Currency, Price(o.Total), !prices, Sum(), related.GetValueOrDefault(o.Id), o.DeliveryPlace, o.DeliveryOn, o.Terms,
                [.. own.Select(x => { var l = x.Line; var m = Match(o, l, got); return new OrderLineDto(l.LineNo, l.ItemId, l.Description, l.Unit, SupplyAmounts.Text(l.Quantity), Price(l.UnitPrice), Price(m.OrderedValue.Amount), SupplyAmounts.Text(m.Accepted),
                    SupplyAmounts.Text(got.Where(r => r.LineNo == l.LineNo).Sum(r => r.Damaged)), SupplyAmounts.Text(Excess(l.LineNo, got)), SupplyAmounts.Text(TakesOver(o, l, got)), SupplyAmounts.Text(m.Outstanding), Price(m.AcceptedValue.Amount), l.RequiresMaterialDeclaration, l.RequiresConformityDeclaration,
                    prices ? l.QuotationId : null, prices ? x.Reference : null); })],
                [.. receipts[o.Id].Select(r => new ReceiptDto(r.Id, r.Sequence, r.OrderRevision, r.LocationId, r.LocationId is { } at ? named.GetValueOrDefault(at) : null, r.DeliveryNote, r.ReceivedAt, r.ActorId, r.RecordedAt,
                    [.. got.Where(l => l.ReceiptId == r.Id).Select(l => new ReceiptLineDto(l.LineNo, SupplyAmounts.Text(l.Received), SupplyAmounts.Text(l.Damaged), SupplyAmounts.Text(l.Accepted), SupplyAmounts.Text(l.Excess), l.ReasonCode, l.Note, stocked.Contains(l.LineNo) && l.Accepted > 0))]))],
                o.Revision, o.Version, o.CreatedBy, o.ApprovedBy, o.ApprovedAt, o.LimitSetId, o.IssuedAt, o.SavedAt, o.State == PurchasePolicy.Draft && Purchasing.Buys(h, a, o.VesselId),
                !PurchasePolicy.Receivable(o.State) ? "order_not_issued" : !Receives(h, a, o.VesselId) ? "permission_denied" : PurchasePolicy.ReceiptRefusal(o.State, a.Id, RiskCommands.AuthorIds(o.WritersJson)),
                [.. PurchasePolicy.OrderActions.Select(x => { var refusal = PurchasePolicy.Order(o.State, x, PurchaseRequisitionEndpoints.Why, a.Id, authors, Holds(x), got.Length > 0, excess).Refusal;
                    return new SupplyStepDto(x, refusal is "invalid_state" or "order_has_receipts" ? refusal : !May(h, a, o.VesselId, x) ? "permission_denied" : refusal); })], events == null ? [] : [.. events[o.Id].Select(Purchasing.Dto)]);
        })];
    }
    // The seam for a later invoice match: ordered, accepted and price per line, with its currency.
    private static PurchasePolicy.LineMatch Match(PurchaseOrder o, PurchaseOrderLine l, IEnumerable<GoodsReceiptLine> received) => new(l.LineNo, l.Quantity, received.Where(r => r.LineNo == l.LineNo).Sum(r => r.Accepted), new(l.UnitPrice, o.Currency));

    private static object Snapshot(PurchaseOrder o, IEnumerable<PurchaseOrderLine> lines) => new { o.OrderRevision, o.SupplierId, o.Currency, Total = SupplyAmounts.Text(o.Total), o.DeliveryPlace, o.DeliveryOn, o.Terms,
        Lines = lines.OrderBy(l => l.LineNo).Select(l => new { l.LineNo, l.ItemId, l.Description, l.Unit, Quantity = SupplyAmounts.Text(l.Quantity), UnitPrice = SupplyAmounts.Text(l.UnitPrice), l.QuotationId, l.RequiresMaterialDeclaration, l.RequiresConformityDeclaration }).ToArray() };

    private static async Task<RiskOutcome> Save(RiskContext<OrderSaveCommand> c)
    {
        var cmd = c.Command; var errors = new Dictionary<string, string[]>(StringComparer.Ordinal); var quantities = new Dictionary<int, decimal>();
        if (cmd.DeliveryPlace != null && !RiskPolicy.TextShort(cmd.DeliveryPlace)) errors["deliveryPlace"] = ["invalid"];
        if (cmd.Terms != null && (cmd.Terms.Length > 2000 || !RiskPolicy.TextLong(cmd.Terms))) errors["terms"] = ["invalid"];
        if (cmd.Lines is not { Length: > 0 and <= PurchasePolicy.MaxLines } || cmd.Lines.Any(l => l == null) || cmd.Lines.Select(l => l.LineNo).Distinct().Count() != cmd.Lines.Length) errors["lines"] = ["required"];
        else for (var i = 0; i < cmd.Lines.Length; i++) if (SupplyAmounts.Positive(cmd.Lines[i].Quantity, out var q)) quantities[cmd.Lines[i].LineNo] = q; else errors[$"lines[{i}].quantity"] = ["invalid_quantity"];
        if (errors.Count > 0) return RiskOutcome.Invalid(errors);
        var id = c.RouteId!.Value; var vessel = c.Vessel!.Value; PurchaseOrder row; PurchaseOrderLine[] before = []; GoodsReceiptLine[] got = [];
        var rfq = await c.Db.PurchaseRfqs.AsNoTracking().SingleOrDefaultAsync(r => r.Id == cmd.RfqId && r.VesselId == vessel, c.Ct); if (rfq == null) return RiskOutcome.Fail(422, "linked_resource_unavailable");
        if (rfq.State != PurchasePolicy.Awarded) return RiskOutcome.Fail(422, "rfq_not_awarded");
        var requisition = await c.Db.PurchaseRequisitions.AsNoTracking().SingleAsync(r => r.Id == rfq.RequisitionId, c.Ct); if (requisition.State != PurchasePolicy.Approved) return RiskOutcome.Fail(422, "requisition_not_approved");
        var awards = await (from w in c.Db.PurchaseAwards.AsNoTracking() join q in c.Db.SupplierQuotations.AsNoTracking() on w.QuotationId equals q.Id join p in c.Db.SupplierQuotationLines.AsNoTracking() on new { w.QuotationId, w.LineNo } equals new { p.QuotationId, p.LineNo }
            join l in c.Db.PurchaseRequisitionLines.AsNoTracking() on new { rfq.RequisitionId, w.LineNo } equals new { l.RequisitionId, l.LineNo } where w.RfqId == rfq.Id && q.SupplierId == cmd.SupplierId select new { Award = w, Quotation = q, Price = p, Line = l }).ToDictionaryAsync(x => x.Award.LineNo, c.Ct);
        if (cmd.ExpectedVersion != 0)
        {
            var (found, failure) = await Purchasing.Tracked<PurchaseOrder, OrderSaveCommand>(c, cmd.ExpectedVersion); if (failure != null) return failure; row = found!;
            if (row.RfqId != cmd.RfqId || row.SupplierId != cmd.SupplierId) return RiskOutcome.Fail(400, "invalid_request");
            if (row.State != PurchasePolicy.Draft) return SupplyAccess.Refuse("invalid_state");
            before = await c.Db.PurchaseOrderLines.Where(l => l.OrderId == id).ToArrayAsync(c.Ct); row.Revision++;
            got = await c.Db.GoodsReceiptLines.AsNoTracking().Where(l => l.OrderId == id).ToArrayAsync(c.Ct);
            // Goods that came in stay on the order they came in for.
            if (got.Any(l => !quantities.ContainsKey(l.LineNo))) return RiskOutcome.Invalid(new() { ["lines"] = ["quantity_below_received"] }, 422, "quantity_below_received");
        }
        else
        {
            if (await c.Db.PurchaseOrders.AnyAsync(r => r.Id == id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
            if (!await c.Db.Suppliers.AnyAsync(s => s.Id == cmd.SupplierId && s.Status == SupplierPolicy.Active, c.Ct)) return RiskOutcome.Fail(422, "supplier_inactive");
            row = new() { TenantId = c.Actor.TenantId, Id = id, VesselId = vessel, RfqId = rfq.Id, RequisitionId = rfq.RequisitionId, SupplierId = cmd.SupplierId, Number = (await c.Db.PurchaseOrders.MaxAsync(r => (long?)r.Number, c.Ct) ?? 0) + 1, CreatedBy = c.Actor.Id }; c.Db.PurchaseOrders.Add(row);
        }
        var committed = await Committed(c.Db, [rfq.RequisitionId], id, c.Ct); var today = DateOnly.FromDateTime(c.Now.UtcDateTime); var next = new List<PurchaseOrderLine>();
        for (var i = 0; i < cmd.Lines.Length; i++)
        {
            var l = cmd.Lines[i]; if (!awards.TryGetValue(l.LineNo, out var x)) { errors[$"lines[{i}].lineNo"] = ["quotation_unavailable"]; continue; }
            // A supplier that already delivered delivered at this price; before that an offer ends on its day, also for an order that is changed.
            if (got.Length == 0 && x.Quotation.ValidUntil < today) { errors[$"lines[{i}].lineNo"] = ["quotation_expired"]; continue; }
            // A revised order may take over goods that came in above the order. Anything else stays within what was asked for.
            var accepted = got.Where(r => r.LineNo == l.LineNo).Sum(r => r.Accepted); var excess = Excess(l.LineNo, got);
            var most = Math.Max(x.Line.Quantity!.Value - committed.GetValueOrDefault((rfq.RequisitionId, l.LineNo)), excess > 0 ? accepted + excess : 0);
            if (quantities[l.LineNo] > most) { errors[$"lines[{i}].quantity"] = ["quantity_above_requisition"]; continue; }
            if (quantities[l.LineNo] < Math.Min(accepted, before.SingleOrDefault(b => b.LineNo == l.LineNo)?.Quantity ?? 0)) { errors[$"lines[{i}].quantity"] = ["quantity_below_received"]; continue; }
            next.Add(new() { TenantId = row.TenantId, OrderId = id, RequisitionId = rfq.RequisitionId, LineNo = l.LineNo, QuotationId = x.Quotation.Id, ItemId = x.Line.ItemId, Description = x.Line.Description!, Unit = x.Line.Unit!, Quantity = quantities[l.LineNo], UnitPrice = x.Price.UnitPrice,
                RequiresMaterialDeclaration = l.RequiresMaterialDeclaration, RequiresConformityDeclaration = l.RequiresConformityDeclaration });
        }
        // A supplier that answered twice in different currencies gets an order per currency.
        if (errors.Count == 0 && cmd.Lines.Select(l => awards[l.LineNo].Quotation.Currency).Distinct().Count() > 1) errors["lines"] = ["currency_mismatch"];
        if (errors.Count > 0) return RiskOutcome.Invalid(errors, 422, errors.Values.First()[0]);
        row.Currency = awards[cmd.Lines[0].LineNo].Quotation.Currency; row.Total = next.Select(l => new Money(l.Quantity * l.UnitPrice, row.Currency).Rounded()).Aggregate((x, y) => x + y).Amount;
        (row.DeliveryPlace, row.DeliveryOn, row.Terms, row.SavedAt) = (cmd.DeliveryPlace, cmd.DeliveryOn, cmd.Terms, c.Now);
        // Whoever asked for the goods, recorded an offer or a rate, chose the supplier or wrote the order does not approve it; whoever wrote it does not receive it.
        foreach (var who in RiskCommands.AuthorIds(requisition.AuthorsJson).Concat(cmd.Lines.SelectMany(l => RiskCommands.AuthorIds(awards[l.LineNo].Award.RecordersJson).Append(awards[l.LineNo].Award.ActorId))).Append(c.Actor.Id)) row.AuthorsJson = RiskCommands.WithAuthor(row.AuthorsJson, who);
        row.WritersJson = RiskCommands.WithAuthor(row.WritersJson, c.Actor.Id);
        Purchasing.Replace(c.Db, before, [.. next], l => l.LineNo);
        return await Purchasing.Commit(c, row, cmd.ExpectedVersion == 0 ? "CREATE" : "EDIT", null, Snapshot(row, next));
    }
    // What is already ordered of each requisition line. A cancelled order frees everything, a closed one what never came.
    internal static async Task<Dictionary<(Guid Requisition, int Line), decimal>> Committed(PoseidonDbContext db, Guid[] requisitions, Guid? except, CancellationToken ct)
    {
        var rows = await (from l in db.PurchaseOrderLines.AsNoTracking() join o in db.PurchaseOrders.AsNoTracking() on l.OrderId equals o.Id where requisitions.Contains(o.RequisitionId) && o.State != PurchasePolicy.Cancelled && (except == null || o.Id != except)
            select new { l.RequisitionId, l.LineNo, Quantity = o.State == PurchasePolicy.Closed ? db.GoodsReceiptLines.Where(r => r.OrderId == l.OrderId && r.LineNo == l.LineNo).Sum(r => (decimal?)r.Accepted) ?? 0 : l.Quantity }).ToArrayAsync(ct);
        return rows.GroupBy(x => (x.RequisitionId, x.LineNo)).ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));
    }
    private static async Task<RiskOutcome> Step(HttpContext h, RiskContext<PurchaseStepCommand> c)
    {
        var cmd = c.Command; var (row, failure) = await Purchasing.Tracked<PurchaseOrder, PurchaseStepCommand>(c, cmd.ExpectedVersion); if (failure != null) return failure;
        if (!PurchasePolicy.OrderActions.Contains(cmd.Action)) return RiskOutcome.Fail(400, "invalid_request");
        if (!May(h, c.Actor, row!.VesselId, cmd.Action)) return RiskOutcome.Fail(403, "permission_denied");
        var lines = await c.Db.PurchaseOrderLines.AsNoTracking().Where(l => l.OrderId == row.Id).ToArrayAsync(c.Ct); var got = await c.Db.GoodsReceiptLines.AsNoTracking().Where(l => l.OrderId == row.Id).ToArrayAsync(c.Ct);
        Basis? basis = null; string? refusal = null;
        if (cmd.Action == "APPROVE" && row.State == PurchasePolicy.Submitted || cmd.Action == "ISSUE" && row.State == PurchasePolicy.Approved)
        {
            basis = await BasisOf(c.Db, [row.RequisitionId], c.Now, c.Ct); var quotations = lines.Select(l => l.QuotationId).ToArray(); var expired = got.Length == 0 && await c.Db.SupplierQuotations.AnyAsync(q => quotations.Contains(q.Id) && q.ValidUntil < basis.Today, c.Ct);
            refusal = cmd.Action == "APPROVE" ? ApprovalRefusal(h, basis, row, c.Actor.Id, expired) :
                IssueRefusal(h, basis, row, expired, got.Length > 0 || await c.Db.Suppliers.AnyAsync(s => s.Id == row.SupplierId && s.Status == SupplierPolicy.Active, c.Ct));
        }
        var authors = RiskCommands.AuthorIds(row.AuthorsJson); if (PurchasePolicy.OrderDecision(cmd.Action)) authors = await Purchasing.AuthorsWithPerson(c.Db, c.Actor.Id, authors, c.Ct);
        var step = PurchasePolicy.Order(row.State, cmd.Action, cmd.Reason, c.Actor.Id, authors, refusal, got.Length > 0, OpenExcess(row, lines, got)); if (step.To == null) return SupplyAccess.Refuse(step.Refusal!);
        row.State = step.To; row.Revision++; row.SavedAt = c.Now;
        if (cmd.Action == "SUBMIT") row.AuthorsJson = RiskCommands.WithAuthor(row.AuthorsJson, c.Actor.Id);
        if (cmd.Action == "APPROVE") (row.ApprovedBy, row.ApprovedAt, row.LimitSetId) = (c.Actor.Id, c.Now, basis!.Set!.Id);
        // A revision that is issued after goods came in goes on with those goods.
        if (cmd.Action == "ISSUE") { row.IssuedAt ??= c.Now; if (got.Length > 0) row.State = PurchasePolicy.ReceivedState(lines.Select(l => Match(row, l, got))); }
        // The earlier approval stays in the history; the new revision starts without one.
        if (cmd.Action == "REVISE") { (row.ApprovedBy, row.ApprovedAt, row.LimitSetId) = (null, null, null); row.OrderRevision++; row.AuthorsJson = RiskCommands.WithAuthor(row.AuthorsJson, c.Actor.Id); row.WritersJson = RiskCommands.WithAuthor(row.WritersJson, c.Actor.Id); }
        return await Purchasing.Commit(c, row, cmd.Action, cmd.Reason, Snapshot(row, lines));
    }
    private static async Task<RiskOutcome> Receive(HttpContext h, RiskContext<ReceiptCommand> c)
    {
        var cmd = c.Command; var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (cmd.DeliveryNote != null && (cmd.DeliveryNote.Length > 100 || !RiskPolicy.TextShort(cmd.DeliveryNote))) errors["deliveryNote"] = ["invalid"];
        if (cmd.Lines is not { Length: > 0 and <= PurchasePolicy.MaxLines } || cmd.Lines.Any(l => l == null) || cmd.Lines.Select(l => l.LineNo).Distinct().Count() != cmd.Lines.Length) errors["lines"] = ["required"];
        if (errors.Count > 0) return RiskOutcome.Invalid(errors);
        var (order, failure) = await Purchasing.Tracked<PurchaseOrder, ReceiptCommand>(c, cmd.ExpectedVersion); if (failure != null) return failure;
        if (PurchasePolicy.ReceiptRefusal(order!.State, c.Actor.Id, await Purchasing.AuthorsWithPerson(c.Db, c.Actor.Id, RiskCommands.AuthorIds(order.WritersJson), c.Ct)) is { } refused) return SupplyAccess.Refuse(refused);
        if (PurchasePolicy.ReceivedAtRefusal(cmd.ReceivedAt, order.IssuedAt, c.Now) is { } wrong) return RiskOutcome.Invalid(new() { ["receivedAt"] = [wrong] }, 422, wrong);
        var limits = await PurchaseLimitEndpoints.Current(c.Db, c.Ct); var tolerance = PurchaseLimitPolicy.Tolerance(limits == null ? null : SupplyAccess.Of<PurchaseLimitContent>(limits.ContentJson));
        var lines = await c.Db.PurchaseOrderLines.AsNoTracking().Where(l => l.OrderId == order.Id).ToDictionaryAsync(l => l.LineNo, c.Ct); var before = await c.Db.GoodsReceiptLines.AsNoTracking().Where(l => l.OrderId == order.Id).ToListAsync(c.Ct);
        // Goods that are already here are taken over first; recording them as a new delivery would count them twice.
        if (cmd.Lines.Any(l => lines.TryGetValue(l.LineNo, out var line) && TakesOver(order, line, before) > 0)) return SupplyAccess.Refuse("excess_to_take_over");
        var receipt = await NewReceipt(c, order, cmd.LocationId, cmd.DeliveryNote, cmd.ReceivedAt);
        var next = new List<GoodsReceiptLine>();
        for (var i = 0; i < cmd.Lines.Length; i++)
        {
            var l = cmd.Lines[i]; if (!lines.TryGetValue(l.LineNo, out var line)) { errors[$"lines[{i}].lineNo"] = ["linked_resource_unavailable"]; continue; }
            var check = PurchasePolicy.ReceiptLine(line.Quantity, before.Where(b => b.LineNo == l.LineNo).Sum(b => b.Accepted), l.Received, l.Damaged, l.ReasonCode, l.Note, tolerance);
            if (check.Refusal is { } code) { errors[$"lines[{i}]." + (code == "invalid_quantity" ? "received" : code == "reason_required" ? "note" : "reasonCode")] = [code]; continue; }
            next.Add(new() { TenantId = order.TenantId, ReceiptId = receipt.Id, OrderId = order.Id, LineNo = l.LineNo, Received = check.Received, Damaged = check.Damaged, Accepted = check.Accepted, Excess = check.Excess, ReasonCode = l.ReasonCode, Note = l.Note });
        }
        if (errors.Count > 0) return RiskOutcome.Invalid(errors, 422, errors.Values.First()[0]);
        return await Post(h, c, order, receipt, next, lines, before, "RECEIVE");
    }
    // The excess that the approved revision asks for becomes accepted: out of the excess, into the stock and the value, in one entry and without a second delivery.
    private static async Task<RiskOutcome> TakeOver(HttpContext h, RiskContext<TakeOverCommand> c)
    {
        var (order, failure) = await Purchasing.Tracked<PurchaseOrder, TakeOverCommand>(c, c.Command.ExpectedVersion); if (failure != null) return failure;
        if (PurchasePolicy.ReceiptRefusal(order!.State, c.Actor.Id, await Purchasing.AuthorsWithPerson(c.Db, c.Actor.Id, RiskCommands.AuthorIds(order.WritersJson), c.Ct)) is { } refused) return SupplyAccess.Refuse(refused);
        var lines = await c.Db.PurchaseOrderLines.AsNoTracking().Where(l => l.OrderId == order.Id).ToDictionaryAsync(l => l.LineNo, c.Ct); var before = await c.Db.GoodsReceiptLines.AsNoTracking().Where(l => l.OrderId == order.Id).ToListAsync(c.Ct);
        var receipt = await NewReceipt(c, order, c.Command.LocationId, null, c.Now);
        var next = lines.Values.OrderBy(l => l.LineNo).Select(l => (l.LineNo, Quantity: TakesOver(order, l, before))).Where(x => x.Quantity > 0)
            .Select(x => new GoodsReceiptLine { TenantId = order.TenantId, ReceiptId = receipt.Id, OrderId = order.Id, LineNo = x.LineNo, Accepted = x.Quantity, Excess = -x.Quantity }).ToList();
        return next.Count == 0 ? SupplyAccess.Refuse("invalid_state") : await Post(h, c, order, receipt, next, lines, before, "TAKE_OVER");
    }
    private static async Task<GoodsReceipt> NewReceipt<T>(RiskContext<T> c, PurchaseOrder order, Guid? location, string? note, DateTimeOffset at) where T : class => new()
    {
        TenantId = order.TenantId, Id = Guid.NewGuid(), VesselId = order.VesselId, OrderId = order.Id, OrderRevision = order.OrderRevision, LocationId = location, DeliveryNote = note, ReceivedAt = at, ActorId = c.Actor.Id, RecordedAt = c.Now,
        Sequence = (await c.Db.GoodsReceipts.Where(r => r.OrderId == order.Id).MaxAsync(r => (int?)r.Sequence, c.Ct) ?? 0) + 1
    };
    // Accepted goods of a catalog part go into stock at the chosen location. Free-text lines are only recorded as received.
    private static async Task<RiskOutcome> Post<T>(HttpContext h, RiskContext<T> c, PurchaseOrder order, GoodsReceipt receipt, List<GoodsReceiptLine> next, Dictionary<int, PurchaseOrderLine> lines, List<GoodsReceiptLine> before, string action) where T : class
    {
        var stocked = next.Where(l => l.Accepted > 0 && lines[l.LineNo].ItemId != null).ToArray(); StockLocation? location = null;
        if (receipt.LocationId is { } chosen)
        {
            location = await c.Db.StockLocations.AsNoTracking().SingleOrDefaultAsync(l => l.Id == chosen && (l.VesselId == order.VesselId || l.VesselId == null), c.Ct);
            if (location == null || !SupplyAccess.On(h, c.Actor, location.VesselId, StockPolicy.WritePermission)) return RiskOutcome.Invalid(new() { ["locationId"] = ["linked_resource_unavailable"] }, 422, "linked_resource_unavailable");
            if (location.Status != SupplierPolicy.Active) return RiskOutcome.Invalid(new() { ["locationId"] = ["location_inactive"] }, 409, "location_inactive");
        }
        else if (stocked.Length > 0) return RiskOutcome.Invalid(new() { ["locationId"] = ["location_required"] }, 422, "location_required");
        c.Db.GoodsReceipts.Add(receipt); c.Db.GoodsReceiptLines.AddRange(next);
        var held = new Dictionary<Guid, (decimal? Balance, long Sequence)>();
        foreach (var l in stocked)
        {
            var item = await c.Db.PartCatalogItems.AsNoTracking().SingleAsync(p => p.Id == lines[l.LineNo].ItemId, c.Ct); if (!held.TryGetValue(item.Id, out var now)) now = await StockEndpoints.Held(c.Db, location!.Id, item.Id, c.Ct);
            var entry = StockEndpoints.Entry(c.Actor, location!, item, Guid.NewGuid(), StockPolicy.Receipt, l.Accepted, now, receipt.ReceivedAt, c.Now); (entry.ReceiptId, entry.ReceiptLineNo) = (receipt.Id, l.LineNo);
            c.Db.StockMovements.Add(entry); held[item.Id] = (entry.BalanceAfter, entry.Sequence);
        }
        order.State = PurchasePolicy.ReceivedState(lines.Values.Select(l => Match(order, l, before.Concat(next)))); order.Revision++; order.SavedAt = c.Now;
        return await Purchasing.Commit(c, order, action, null, new { receipt.Id, receipt.Sequence });
    }
}

// ---- Approval limits --------------------------------------------------------------------------
// One open draft and one approved version. The person who wrote a version cannot approve it.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PurchaseLimitSaveCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] PurchaseLimitContent Content)
{ public override string ToString() => nameof(PurchaseLimitSaveCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PurchaseLimitDecisionCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Decision, [property: JsonRequired] string Reason)
{ public override string ToString() => nameof(PurchaseLimitDecisionCommand); }
public sealed record PurchaseLimitSetDto(Guid Id, long Revision, string State, PurchaseLimitContent Content, string Provenance, Guid ActorId, DateTimeOffset SavedAt, Guid? ApprovedBy, DateTimeOffset? ApprovedAt, string? ApprovalReason,
    Guid? EndedBy, DateTimeOffset? EndedAt, string? EndReason, uint Version, bool CanEdit, string? ApproveRefusal, string? WithdrawRefusal);
public sealed record PurchaseLimitsDto(string SchemaVersion, PurchaseLimitSetDto[] Items, string[] Roles, string[] Currencies, IdeaVesselDto[] Vessels, bool CanDraft, bool CanApprove);

public static class PurchaseLimitEndpoints
{
    private const string Read = "PurchaseLimitRead", Command = "PurchaseLimitCommand";
    public static void MapPurchaseLimits(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/purchasing/approval-limits").RequireAuthorization("DirectoryRead");
        g.MapGet("", List).WithName("PurchaseLimitList").Produces<PurchaseLimitsDto>();
        void Map<T>(string method, string path, string name, Func<HttpContext, TrustedActor, bool> allowed, Func<RiskContext<T>, Task<RiskOutcome>> apply) where T : class =>
            g.MapMethods(path, [method], (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<T>(h, db, name, Command, false, id, null, (a, _) => allowed(h, a), _ => id, apply,
                async (d, a, _, key, ct) => await d.PurchaseLimitSets.AsNoTracking().SingleOrDefaultAsync(r => r.Id == key, ct) is { } row ? Dto(h, a, row) : null)).WithName(name).Accepts<T>("application/json").Produces<PurchaseLimitSetDto>();
        Map<PurchaseLimitSaveCommand>("PUT", "/{id:guid}", "PurchaseLimitSave", Drafts, Save);
        Map<PurchaseLimitDecisionCommand>("POST", "/{id:guid}/decision", "PurchaseLimitDecide", Approves, Decide);
    }
    private static bool Drafts(HttpContext h, TrustedActor a) => a.CanManage && SupplyAccess.Has(a, CompanyRulePolicy.DraftPermission) && SupplyAccess.Human(h, a);
    private static bool Approves(HttpContext h, TrustedActor a) => a.CanManage && SupplyAccess.Has(a, CompanyRulePolicy.ApprovePermission) && SupplyAccess.Human(h, a);
    internal static Task<PurchaseLimitSet?> Current(PoseidonDbContext db, CancellationToken ct) => db.PurchaseLimitSets.AsNoTracking().SingleOrDefaultAsync(r => r.State == CompanyRulePolicy.Approved, ct);
    private static PurchaseLimitSetDto Dto(HttpContext h, TrustedActor a, PurchaseLimitSet r)
    {
        string? Refusal(string decision) => PurchaseLimitPolicy.DecisionRefusal(r.State, decision, PurchaseRequisitionEndpoints.Why, a.Id, RiskCommands.AuthorIds(r.AuthorsJson), r.Provenance == "SyntheticUnverified") is { } code && code == "invalid_state" ? code : !Approves(h, a) ? "permission_denied" :
            PurchaseLimitPolicy.DecisionRefusal(r.State, decision, PurchaseRequisitionEndpoints.Why, a.Id, RiskCommands.AuthorIds(r.AuthorsJson), r.Provenance == "SyntheticUnverified");
        return new(r.Id, r.Revision, r.State, SupplyAccess.Of<PurchaseLimitContent>(r.ContentJson), r.Provenance, r.ActorId, r.SavedAt, r.ApprovedBy, r.ApprovedAt, r.ApprovalReason, r.EndedBy, r.EndedAt, r.EndReason, r.Version,
            r.State == CompanyRulePolicy.Draft && Drafts(h, a), Refusal("APPROVE"), Refusal("WITHDRAW"));
    }
    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted; if (!RiskCommands.Query(h, false, out _)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h); if (!SupplyAccess.ReadsPurchases(a) && !SupplyAccess.Has(a, CompanyRulePolicy.ReadPermission) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        var rows = await db.PurchaseLimitSets.AsNoTracking().OrderByDescending(r => r.Revision).Take(100).ToArrayAsync(ct);
        var vessels = await a.Scope(db.Vessels.AsNoTracking()).OrderBy(v => v.Code).Select(v => new IdeaVesselDto(v.Id, v.CompanyId, v.Code, v.Name)).ToArrayAsync(ct);
        return await SupplyAccess.Ok(h, Read, new PurchaseLimitsDto("purchase-approval-limits.v1", [.. rows.Select(r => Dto(h, a, r))], [.. MembershipRoleBundles.All.Select(b => b.Code)], IsoCurrency.Codes, vessels, Drafts(h, a), Approves(h, a)));
    }
    private static async Task<RiskOutcome> Save(RiskContext<PurchaseLimitSaveCommand> c)
    {
        var cmd = c.Command; if (PurchaseLimitPolicy.Validate(cmd.Content) is { Count: > 0 } errors) return RiskOutcome.Invalid(errors);
        var named = cmd.Content.Limits.Select(l => l.VesselId).OfType<Guid>().Distinct().ToArray(); if (await c.Actor.Scope(c.Db.Vessels).CountAsync(v => named.Contains(v.Id), c.Ct) != named.Length) return RiskOutcome.Fail(422, "linked_resource_unavailable");
        var row = await c.Db.PurchaseLimitSets.SingleOrDefaultAsync(r => r.Id == c.RouteId, c.Ct); if ((row?.Version ?? 0) != cmd.ExpectedVersion) return row == null ? RiskOutcome.Fail(404, "resource_not_found") : RiskOutcome.Fail(409, "version_conflict");
        if (row != null && row.State != CompanyRulePolicy.Draft) return SupplyAccess.Refuse("invalid_state");
        if (row == null)
        {
            if (await c.Db.PurchaseLimitSets.AnyAsync(r => r.State == CompanyRulePolicy.Draft, c.Ct)) return RiskOutcome.Fail(409, "limits_draft_exists");
            c.Db.PurchaseLimitSets.Add(row = new() { TenantId = c.Actor.TenantId, Id = c.RouteId!.Value, Revision = (await c.Db.PurchaseLimitSets.MaxAsync(r => (long?)r.Revision, c.Ct) ?? 0) + 1 });
        }
        (row.ContentJson, row.AuthorsJson, row.ActorId, row.SavedAt, row.Provenance) = (SupplyAccess.Json(cmd.Content), RiskCommands.WithAuthor(row.AuthorsJson, c.Actor.Id), c.Actor.Id, c.Now, "UserDeclaredUnverified");
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(row.Id, row.Revision);
    }
    private static async Task<RiskOutcome> Decide(RiskContext<PurchaseLimitDecisionCommand> c)
    {
        var cmd = c.Command; var row = await c.Db.PurchaseLimitSets.SingleOrDefaultAsync(r => r.Id == c.RouteId, c.Ct); if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (row.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        var authors = cmd.Decision == "APPROVE" ? await Purchasing.AuthorsWithPerson(c.Db, c.Actor.Id, RiskCommands.AuthorIds(row.AuthorsJson), c.Ct) : RiskCommands.AuthorIds(row.AuthorsJson);
        if (PurchaseLimitPolicy.DecisionRefusal(row.State, cmd.Decision, cmd.Reason, c.Actor.Id, authors, row.Provenance == "SyntheticUnverified") is { } code) return SupplyAccess.Refuse(code);
        if (cmd.Decision == "WITHDRAW") (row.State, row.EndedBy, row.EndedAt, row.EndReason) = (CompanyRulePolicy.Withdrawn, c.Actor.Id, c.Now, cmd.Reason);
        else
        {
            // The index allows one approved version, so the old one leaves first.
            if (await c.Db.PurchaseLimitSets.SingleOrDefaultAsync(r => r.State == CompanyRulePolicy.Approved, c.Ct) is { } old) { (old.State, old.EndedBy, old.EndedAt, old.EndReason) = (CompanyRulePolicy.Superseded, c.Actor.Id, c.Now, cmd.Reason); await c.Db.SaveChangesAsync(c.Ct); }
            (row.State, row.ApprovedBy, row.ApprovedAt, row.ApprovalReason) = (CompanyRulePolicy.Approved, c.Actor.Id, c.Now, cmd.Reason);
        }
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(row.Id, row.Revision);
    }
}
