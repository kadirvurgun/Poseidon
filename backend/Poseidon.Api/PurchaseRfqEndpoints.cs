using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// After sending only the comparison currency, the due date and the notes can still change.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RfqSaveCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] Guid RequisitionId, [property: JsonRequired] int[] Lines, [property: JsonRequired] Guid[] Suppliers,
    DateOnly? DueOn, string? ComparisonCurrency, string? Notes)
{ public override string ToString() => nameof(RfqSaveCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record QuotationLineInput([property: JsonRequired] int LineNo, [property: JsonRequired] string UnitPrice, int? LeadTimeDays, string? Remarks)
{ public override string ToString() => nameof(QuotationLineInput); }
// What a supplier answered, as the buyer records it. A line that was not offered is left out; it never counts as a price of zero.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record QuotationCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] Guid SupplierId, [property: JsonRequired] string Reference, [property: JsonRequired] string Currency,
    [property: JsonRequired] DateOnly ValidUntil, string? Remarks, [property: JsonRequired] QuotationLineInput[] Lines)
{ public override string ToString() => nameof(QuotationCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AwardInput([property: JsonRequired] int LineNo, [property: JsonRequired] Guid QuotationId, string? Reason)
{ public override string ToString() => nameof(AwardInput); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AwardCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] AwardInput[] Awards)
{ public override string ToString() => nameof(AwardCommand); }
// ReplacesId with a reason corrects a wrong rate: the old one stays in the history and is not used any more.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ExchangeRateCommand([property: JsonRequired] Guid Id, [property: JsonRequired] string FromCurrency, [property: JsonRequired] string ToCurrency, [property: JsonRequired] string Rate, [property: JsonRequired] DateOnly RateOn, [property: JsonRequired] string Source, Guid? ReplacesId = null, string? Reason = null)
{ public override string ToString() => nameof(ExchangeRateCommand); }

public sealed record ExchangeRateDto(Guid Id, string FromCurrency, string ToCurrency, string Rate, DateOnly RateOn, string Source, Guid ActorId, DateTimeOffset RecordedAt, Guid? ReplacesId, string? Reason, Guid? ReplacedById);
public sealed record ExchangeRatesDto(string SchemaVersion, ExchangeRateDto[] Items, int Total, int Page, int PageSize, string[] Currencies, bool CanWrite);
public sealed record SupplierRefDto(Guid Id, string Code, string Name, string Status, string? Currency);
public sealed record QuotationDto(Guid Id, Guid SupplierId, int Sequence, bool Current, string Reference, string Currency, DateOnly ValidUntil, string? Remarks, Guid ActorId, DateTimeOffset RecordedAt);
// Price and Currency are what the supplier wrote. ComparedPrice exists only when State is COMPARABLE; RateId names the recorded rate it was converted with.
public sealed record OfferDto(Guid QuotationId, Guid SupplierId, string Price, string Currency, int? LeadTimeDays, string? Remarks, string State, string? ComparedPrice, Guid? RateId, bool Lowest);
public sealed record AwardDto(Guid QuotationId, Guid SupplierId, string Basis, string? Reason, string? ComparedPrice, string? ComparisonCurrency, Guid ActorId, DateTimeOffset AwardedAt);
public sealed record RfqLineDto(int LineNo, Guid? ItemId, string Description, string Quantity, string Unit, DateOnly? NeededBy, string? ComparisonCurrency, bool Complete, OfferDto[] Offers, AwardDto? Award);
// PricesWithheld: the reader has no right to see prices and quotations, so Offers and Quotations are empty and Award is null although there may be some.
public sealed record RfqDto(Guid Id, Guid VesselId, string VesselCode, string VesselName, string Number, Guid RequisitionId, string RequisitionNumber, string State, DateOnly? DueOn, string? ComparisonCurrency, string? Notes,
    SupplierRefDto[] Suppliers, RfqLineDto[] Lines, bool PricesWithheld, QuotationDto[] Quotations, long Revision, uint Version, Guid CreatedBy, DateTimeOffset SavedAt, bool CanEdit, bool CanQuote, bool CanAward, bool CanOrder, SupplyStepDto[] Steps, PurchaseEventDto[] History);
public sealed record RfqsDto(string SchemaVersion, RfqDto[] Items, int Total, int Page, int PageSize, string[] Currencies, OperationVesselDto[] Vessels, string[] Coverage);

// The buyer asks suppliers, records what they answer and chooses line by line. The product sends nothing to a supplier and chooses nothing.
public static class PurchaseRfqEndpoints
{
    public static void MapPurchaseRfqs(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/purchasing/rfqs").RequireAuthorization("DirectoryRead");
        g.MapGet("", List).WithName("PurchaseRfqList").Produces<RfqsDto>();
        g.MapGet("/{id:guid}", Detail).WithName("PurchaseRfqRead").Produces<RfqDto>();
        void Map<T>(string method, string path, string name, Func<RiskContext<T>, Task<RiskOutcome>> apply) where T : class =>
            g.MapMethods(path, [method], (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<T>(h, db, name, Purchasing.Command, true, id, null, (a, v) => Purchasing.Buys(h, a, v), _ => id, apply,
                async (d, a, v, key, ct) => (await Describe(h, d, a, [.. await d.PurchaseRfqs.AsNoTracking().Where(r => r.Id == key && r.VesselId == v).ToArrayAsync(ct)], true, ct)).SingleOrDefault()))
                .WithName(name).Accepts<T>("application/json").Produces<RfqDto>().Produces<RiskFailure>(422);
        Map<RfqSaveCommand>("PUT", "/{id:guid}", "PurchaseRfqSave", Save);
        Map<PurchaseStepCommand>("POST", "/{id:guid}/steps", "PurchaseRfqStep", Step);
        Map<QuotationCommand>("POST", "/{id:guid}/quotations", "PurchaseQuotationRecord", Quote);
        Map<AwardCommand>("POST", "/{id:guid}/awards", "PurchaseAwardRecord", Award);
        var r = app.MapGroup("/api/v1/purchasing/exchange-rates").RequireAuthorization("DirectoryRead");
        r.MapGet("", Rates).WithName("ExchangeRateList").Produces<ExchangeRatesDto>();
        r.MapPost("", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<ExchangeRateCommand>(h, db, "ExchangeRateRecord", Purchasing.Command, false, null, null, (a, _) => RatesWrite(h, a), c => c.Id, Record,
            async (d, _, _, key, ct) => await d.ExchangeRates.AsNoTracking().SingleOrDefaultAsync(x => x.Id == key, ct) is { } row ? (await Described(d, [row], ct))[0] : null)).WithName("ExchangeRateRecord").Accepts<ExchangeRateCommand>("application/json").Produces<ExchangeRateDto>();
    }
    private static bool RatesWrite(HttpContext h, TrustedActor a) => SupplyAccess.SeesPrices(a) && SupplyAccess.Has(a, PurchasePolicy.BuyPermission) && SupplyAccess.Human(h, a);
    private static DateOnly Today(DateTimeOffset now) => DateOnly.FromDateTime(now.UtcDateTime);

    // ---- Exchange rates ------------------------------------------------------------------
    private static async Task<ExchangeRateDto[]> Described(PoseidonDbContext db, ExchangeRate[] rows, CancellationToken ct)
    {
        var ids = rows.Select(r => r.Id).ToArray(); var replaced = await db.ExchangeRates.AsNoTracking().Where(r => r.ReplacesId != null && ids.Contains(r.ReplacesId.Value)).ToDictionaryAsync(r => r.ReplacesId!.Value, r => r.Id, ct);
        return [.. rows.Select(r => new ExchangeRateDto(r.Id, r.FromCurrency, r.ToCurrency, SupplyAmounts.Text(r.Rate), r.RateOn, r.Source, r.ActorId, r.RecordedAt, r.ReplacesId, r.Reason, replaced.TryGetValue(r.Id, out var by) ? by : null))];
    }
    // A comparison reads every rate of the currencies it is about, however many were recorded for others. A corrected rate is not used any more.
    internal static async Task<PurchasePolicy.RecordedRate[]> RatesOf(PoseidonDbContext db, IEnumerable<string> currencies, CancellationToken ct)
    {
        var codes = currencies.Distinct().ToArray();
        return await db.ExchangeRates.AsNoTracking().Where(r => codes.Contains(r.FromCurrency) && codes.Contains(r.ToCurrency) && !db.ExchangeRates.Any(n => n.ReplacesId == r.Id)).Select(r => new PurchasePolicy.RecordedRate(r.Id, r.FromCurrency, r.ToCurrency, r.Rate, r.RateOn, r.RecordedAt, r.ActorId)).ToArrayAsync(ct);
    }
    private static async Task<IResult> Rates(HttpContext h, PoseidonDbContext db)
    {
        // currencies=EUR,USD: only the rates between these, so that a comparison finds its own however many there are.
        h.Response.Headers.CacheControl = "no-store"; if (!RiskCommands.Query(h, false, out _, [.. SupplyPage.Keys, "currencies"]) || SupplyPage.Read(h.Request.Query) is not { } page) return await RiskCommands.Fail(h, Purchasing.Read, 400, "invalid_query");
        var codes = h.Request.Query.TryGetValue("currencies", out var asked) ? asked[0]!.Split(',') : null; if (codes != null && (codes.Length > 25 || !codes.All(IsoCurrency.IsCode))) return await RiskCommands.Fail(h, Purchasing.Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h); if (!SupplyAccess.ReadsPurchases(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Purchasing.Read, 403, "permission_denied");
        var ct = h.RequestAborted; var found = db.ExchangeRates.AsNoTracking().Where(r => (codes == null || codes.Contains(r.FromCurrency) && codes.Contains(r.ToCurrency)) && (page.Q == "" || r.FromCurrency == page.Q || r.ToCurrency == page.Q || r.Source.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q)));
        var rows = await page.Slice(found.OrderByDescending(r => r.RateOn).ThenByDescending(r => r.RecordedAt).ThenBy(r => r.Id)).ToArrayAsync(ct);
        return await SupplyAccess.Ok(h, Purchasing.Read, new ExchangeRatesDto("exchange-rates.v1", await Described(db, rows, ct), await found.CountAsync(ct), page.Page, page.Size, IsoCurrency.Codes, RatesWrite(h, a)));
    }
    private static async Task<RiskOutcome> Record(RiskContext<ExchangeRateCommand> c)
    {
        var cmd = c.Command; var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (!IsoCurrency.IsCode(cmd.FromCurrency)) errors["fromCurrency"] = ["invalid_currency"];
        if (!IsoCurrency.IsCode(cmd.ToCurrency) || cmd.ToCurrency == cmd.FromCurrency) errors["toCurrency"] = ["invalid_currency"];
        if (!SupplyAmounts.Rate(cmd.Rate, out var rate)) errors["rate"] = ["invalid_amount"];
        if (cmd.RateOn > Today(c.Now)) errors["rateOn"] = ["in_future"];
        if (!RiskPolicy.TextShort(cmd.Source)) errors["source"] = ["required"];
        if (cmd.ReplacesId == null ? cmd.Reason != null : !RiskPolicy.Reason(cmd.Reason)) errors["reason"] = [cmd.ReplacesId == null ? "invalid" : "invalid_reason"];
        if (errors.Count > 0) return RiskOutcome.Invalid(errors);
        if (await c.Db.ExchangeRates.AnyAsync(r => r.Id == cmd.Id, c.Ct)) return RiskOutcome.Fail(409, "rate_exists");
        if (cmd.ReplacesId is { } old)
        {
            if (await c.Db.ExchangeRates.AsNoTracking().SingleOrDefaultAsync(r => r.Id == old, c.Ct) is not { } wrong) return RiskOutcome.Fail(422, "linked_resource_unavailable");
            // Another pair is another rate, not a correction of this one.
            if (wrong.FromCurrency != cmd.FromCurrency || wrong.ToCurrency != cmd.ToCurrency) return RiskOutcome.Fail(422, "rate_pair_changed");
            if (await c.Db.ExchangeRates.AnyAsync(r => r.ReplacesId == old, c.Ct)) return RiskOutcome.Fail(409, "rate_replaced");
        }
        c.Db.ExchangeRates.Add(new() { TenantId = c.Actor.TenantId, Id = cmd.Id, FromCurrency = cmd.FromCurrency, ToCurrency = cmd.ToCurrency, Rate = rate, RateOn = cmd.RateOn, Source = cmd.Source, ReplacesId = cmd.ReplacesId, Reason = cmd.Reason, ActorId = c.Actor.Id, RecordedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(cmd.Id, 1);
    }

    // ---- Reads ------------------------------------------------------------------------------
    private static SupplierRefDto Ref(Supplier s) => new(s.Id, s.Code, s.Name, s.Status, s.Currency);
    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        var (a, reach, page, error) = await SupplyAccess.BeginPage(h, db, Purchasing.Read, SupplyAccess.ReadsPurchases); if (error != null) return error; var ct = h.RequestAborted; var ids = reach!.Ids; long? number = page!.Number("rfq"), asked = page.Number("pr");
        var found = db.PurchaseRfqs.AsNoTracking().Where(r => ids.Contains(r.VesselId) && (page.State == null || r.State == page.State) && (page.Q == "" || r.Number == number || db.PurchaseRequisitions.Any(q => q.Id == r.RequisitionId && (q.Number == asked || q.Title.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q))) ||
            db.PurchaseRfqSuppliers.Any(l => l.RfqId == r.Id && db.Suppliers.Any(s => s.Id == l.SupplierId && (s.Code.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q) || s.Name.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q))))));
        var rows = await page.Slice(page.Order(found, new() { ["number"] = r => r.Number, ["requisition"] = r => db.PurchaseRequisitions.Where(q => q.Id == r.RequisitionId).Select(q => q.Number).First(), ["vessel"] = r => db.Vessels.Where(v => v.Id == r.VesselId).Select(v => v.Code).First(),
            ["dueOn"] = r => r.DueOn, ["savedAt"] = r => r.SavedAt }, "number", true).ThenBy(r => r.Id)).ToArrayAsync(ct);
        return await SupplyAccess.Ok(h, Purchasing.Read, new RfqsDto("purchase-rfqs.v1", await Describe(h, db, a!, rows, false, ct), await found.CountAsync(ct), page.Page, page.Size, IsoCurrency.Codes, OperationVesselList.Describe(reach.Scoped, v => Purchasing.Buys(h, a!, v)), reach.Coverage));
    }
    private static async Task<IResult> Detail(Guid id, HttpContext h, PoseidonDbContext db)
    {
        var (a, reach, error) = await SupplyAccess.Begin(h, db, Purchasing.Read, SupplyAccess.ReadsPurchases); if (error != null) return error; var ids = reach!.Ids;
        var row = await db.PurchaseRfqs.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id && ids.Contains(r.VesselId), h.RequestAborted); if (row == null) return await RiskCommands.Fail(h, Purchasing.Read, 404, "resource_not_found");
        return await SupplyAccess.Ok(h, Purchasing.Read, (await Describe(h, db, a!, [row], true, h.RequestAborted))[0], id);
    }
    // Only the newest answer of a supplier is compared; the earlier ones stay readable.
    private static SupplierQuotation[] Current(IEnumerable<SupplierQuotation> all) => [.. all.GroupBy(q => q.SupplierId).Select(g => g.MaxBy(q => q.Sequence)!)];
    private static PurchasePolicy.Comparison Compared(PurchaseRfq r, int line, SupplierQuotation[] current, ILookup<Guid, SupplierQuotationLine> prices, PurchasePolicy.RecordedRate[] rates, DateOnly today) =>
        PurchasePolicy.Compare(r.ComparisonCurrency, [.. current.SelectMany(q => prices[q.Id].Where(p => p.LineNo == line).Select(p => new PurchasePolicy.Offer(q.Id, p.UnitPrice, q.Currency, q.ValidUntil)))], rates, today);

    private static async Task<RfqDto[]> Describe(HttpContext h, PoseidonDbContext db, TrustedActor a, PurchaseRfq[] rows, bool history, CancellationToken ct)
    {
        var ids = rows.Select(r => r.Id).ToArray(); var vesselIds = rows.Select(r => r.VesselId).Distinct().ToArray(); var requisitions = rows.Select(r => r.RequisitionId).Distinct().ToArray(); var today = Today(RiskCommands.Now(h));
        var vessels = await db.Vessels.AsNoTracking().Where(v => vesselIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, ct);
        var heads = await db.PurchaseRequisitions.AsNoTracking().Where(r => requisitions.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Number, ct);
        var lines = (await (from l in db.PurchaseRfqLines.AsNoTracking() join q in db.PurchaseRequisitionLines.AsNoTracking() on new { l.RequisitionId, l.LineNo } equals new { q.RequisitionId, q.LineNo } where ids.Contains(l.RfqId) orderby l.LineNo select new { l.RfqId, Line = q }).ToArrayAsync(ct)).ToLookup(x => x.RfqId, x => x.Line);
        var asked = (await (from l in db.PurchaseRfqSuppliers.AsNoTracking() join s in db.Suppliers.AsNoTracking() on l.SupplierId equals s.Id where ids.Contains(l.RfqId) orderby s.Code select new { l.RfqId, Supplier = s }).ToArrayAsync(ct)).ToLookup(x => x.RfqId, x => x.Supplier);
        var quotations = (await db.SupplierQuotations.AsNoTracking().Where(q => ids.Contains(q.RfqId)).OrderByDescending(q => q.RecordedAt).ToArrayAsync(ct)).ToLookup(q => q.RfqId);
        var prices = (await db.SupplierQuotationLines.AsNoTracking().Where(l => ids.Contains(l.RfqId)).ToArrayAsync(ct)).ToLookup(l => l.QuotationId);
        var awards = (await db.PurchaseAwards.AsNoTracking().Where(x => ids.Contains(x.RfqId)).ToArrayAsync(ct)).ToDictionary(x => (x.RfqId, x.LineNo));
        var rates = await RatesOf(db, rows.Select(r => r.ComparisonCurrency).OfType<string>().Concat(quotations.SelectMany(g => g).Select(q => q.Currency)), ct);
        var seen = SupplyAccess.SeesPrices(a); var ordered = (await db.PurchaseOrders.AsNoTracking().Where(o => ids.Contains(o.RfqId) && o.State != PurchasePolicy.Cancelled).Select(o => o.RfqId).Distinct().ToArrayAsync(ct)).ToHashSet();
        var events = history ? (await db.PurchaseEvents.AsNoTracking().Where(e => e.RfqId != null && ids.Contains(e.RfqId.Value)).OrderByDescending(e => e.Revision).Take(200).ToArrayAsync(ct)).ToLookup(e => e.RfqId!.Value) : null;
        return [.. rows.Select(r =>
        {
            var current = Current(quotations[r.Id]); var of = quotations[r.Id].ToDictionary(q => q.Id); var buys = Purchasing.Buys(h, a, r.VesselId); var v = vessels[r.VesselId]; var own = lines[r.Id].ToArray();
            var described = own.Select(l =>
            {
                var c = Compared(r, l.LineNo, current, prices, rates, today); var award = awards.GetValueOrDefault((r.Id, l.LineNo));
                return new RfqLineDto(l.LineNo, l.ItemId, l.Description!, SupplyAmounts.Text(l.Quantity!.Value), l.Unit!, l.NeededBy, seen ? c.Currency : r.ComparisonCurrency, seen && c.Complete, !seen ? [] : [.. c.Offers.Select(o =>
                {
                    var q = of[o.QuotationId]; var p = prices[q.Id].Single(x => x.LineNo == l.LineNo);
                    return new OfferDto(q.Id, q.SupplierId, SupplyAmounts.Text(p.UnitPrice), q.Currency, p.LeadTimeDays, p.Remarks, o.State, SupplyAmounts.Text(o.Amount), o.RateId, c.Lowest.Contains(q.Id));
                })], award == null || !seen ? null : new(award.QuotationId, of[award.QuotationId].SupplierId, award.Basis, award.Reason, SupplyAmounts.Text(award.ComparedPrice), award.ComparisonCurrency, award.ActorId, award.AwardedAt));
            }).ToArray();
            var live = r.State is PurchasePolicy.Sent or PurchasePolicy.Awarded;
            return new RfqDto(r.Id, r.VesselId, v.Code, v.Name, Purchasing.Number("RFQ", r.Number), r.RequisitionId, Purchasing.Number("PR", heads[r.RequisitionId]), r.State, r.DueOn, r.ComparisonCurrency, r.Notes, [.. asked[r.Id].Select(Ref)], described, !seen,
                !seen ? [] : [.. quotations[r.Id].Select(q => new QuotationDto(q.Id, q.SupplierId, q.Sequence, current.Contains(q), q.Reference, q.Currency, q.ValidUntil, q.Remarks, q.ActorId, q.RecordedAt))], r.Revision, r.Version, r.CreatedBy, r.SavedAt,
                buys && r.State is PurchasePolicy.Draft or PurchasePolicy.Sent && buys, buys && r.State == PurchasePolicy.Sent, buys && live && described.Any(l => l.Award == null && l.Offers.Any(o => o.State != PurchasePolicy.Expired)), buys && r.State == PurchasePolicy.Awarded,
                [.. PurchasePolicy.RfqActions.Select(x => { var refusal = PurchasePolicy.Rfq(r.State, x, PurchaseRequisitionEndpoints.Why, asked[r.Id].Count(), own.Length, ordered.Contains(r.Id)).Refusal;
                    return new SupplyStepDto(x, refusal == "invalid_state" ? refusal : !buys ? "permission_denied" : refusal); })], events == null ? [] : [.. events[r.Id].Select(Purchasing.Dto)]);
        })];
    }

    // ---- Commands ----------------------------------------------------------------------------
    private static async Task<RiskOutcome> Save(RiskContext<RfqSaveCommand> c)
    {
        var cmd = c.Command; var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (cmd.Lines is not { Length: > 0 and <= PurchasePolicy.MaxLines } || cmd.Lines.Distinct().Count() != cmd.Lines.Length) errors["lines"] = ["required"];
        if (cmd.Suppliers is not { Length: <= PurchasePolicy.MaxSuppliers } || cmd.Suppliers.Distinct().Count() != cmd.Suppliers.Length) errors["suppliers"] = ["invalid"];
        if (cmd.ComparisonCurrency != null && !IsoCurrency.IsCode(cmd.ComparisonCurrency)) errors["comparisonCurrency"] = ["invalid_currency"];
        if (cmd.Notes != null && (cmd.Notes.Length > 2000 || !RiskPolicy.TextLong(cmd.Notes))) errors["notes"] = ["invalid"];
        if (errors.Count > 0) return RiskOutcome.Invalid(errors);
        var id = c.RouteId!.Value; var vessel = c.Vessel!.Value; PurchaseRfq row; PurchaseRfqLine[] lines = []; PurchaseRfqSupplier[] suppliers = [];
        if (cmd.ExpectedVersion != 0)
        {
            var (found, failure) = await Purchasing.Tracked<PurchaseRfq, RfqSaveCommand>(c, cmd.ExpectedVersion); if (failure != null) return failure; row = found!;
            if (row.RequisitionId != cmd.RequisitionId) return RiskOutcome.Fail(400, "invalid_request");
            lines = await c.Db.PurchaseRfqLines.Where(l => l.RfqId == id).ToArrayAsync(c.Ct); suppliers = await c.Db.PurchaseRfqSuppliers.Where(l => l.RfqId == id).ToArrayAsync(c.Ct);
            if (row.State != PurchasePolicy.Draft && (row.State != PurchasePolicy.Sent || !lines.Select(l => l.LineNo).ToHashSet().SetEquals(cmd.Lines) || !suppliers.Select(l => l.SupplierId).ToHashSet().SetEquals(cmd.Suppliers))) return SupplyAccess.Refuse("invalid_state");
            row.Revision++;
        }
        else
        {
            if (await c.Db.PurchaseRfqs.AnyAsync(r => r.Id == id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
            row = new() { TenantId = c.Actor.TenantId, Id = id, VesselId = vessel, RequisitionId = cmd.RequisitionId, Number = (await c.Db.PurchaseRfqs.MaxAsync(r => (long?)r.Number, c.Ct) ?? 0) + 1, CreatedBy = c.Actor.Id }; c.Db.PurchaseRfqs.Add(row);
        }
        if (row.State == PurchasePolicy.Draft)
        {
            if (!await c.Db.PurchaseRequisitions.AnyAsync(r => r.Id == cmd.RequisitionId && r.VesselId == vessel && r.State == PurchasePolicy.Approved, c.Ct)) return RiskOutcome.Fail(422, "requisition_not_approved");
            if (await c.Db.PurchaseRequisitionLines.CountAsync(l => l.RequisitionId == cmd.RequisitionId && cmd.Lines.Contains(l.LineNo), c.Ct) != cmd.Lines.Length) return RiskOutcome.Invalid(new() { ["lines"] = ["linked_resource_unavailable"] }, 422, "linked_resource_unavailable");
            var kept = suppliers.Select(s => s.SupplierId).ToArray(); var usable = await c.Db.Suppliers.AsNoTracking().Where(s => cmd.Suppliers.Contains(s.Id) && (s.Status == SupplierPolicy.Active || kept.Contains(s.Id))).CountAsync(c.Ct);
            if (usable != cmd.Suppliers.Length) return RiskOutcome.Invalid(new() { ["suppliers"] = ["supplier_inactive"] }, 422, "supplier_inactive");
            Purchasing.Replace(c.Db, lines, [.. cmd.Lines.Select(n => new PurchaseRfqLine { TenantId = row.TenantId, RfqId = id, RequisitionId = row.RequisitionId, LineNo = n })], l => l.LineNo);
            Purchasing.Replace(c.Db, suppliers, [.. cmd.Suppliers.Select(s => new PurchaseRfqSupplier { TenantId = row.TenantId, RfqId = id, SupplierId = s })], l => l.SupplierId);
        }
        (row.DueOn, row.ComparisonCurrency, row.Notes, row.SavedAt) = (cmd.DueOn, cmd.ComparisonCurrency, cmd.Notes, c.Now);
        return await Purchasing.Commit(c, row, cmd.ExpectedVersion == 0 ? "CREATE" : "EDIT", null, new { cmd.Lines, cmd.Suppliers, cmd.DueOn, cmd.ComparisonCurrency, cmd.Notes });
    }
    private static async Task<RiskOutcome> Step(RiskContext<PurchaseStepCommand> c)
    {
        var cmd = c.Command; var (row, failure) = await Purchasing.Tracked<PurchaseRfq, PurchaseStepCommand>(c, cmd.ExpectedVersion); if (failure != null) return failure;
        var suppliers = await c.Db.PurchaseRfqSuppliers.CountAsync(l => l.RfqId == row!.Id, c.Ct); var lines = await c.Db.PurchaseRfqLines.CountAsync(l => l.RfqId == row!.Id, c.Ct);
        var step = PurchasePolicy.Rfq(row!.State, cmd.Action, cmd.Reason, suppliers, lines, await c.Db.PurchaseOrders.AnyAsync(o => o.RfqId == row.Id && o.State != PurchasePolicy.Cancelled, c.Ct));
        if (step.To == null) return SupplyAccess.Refuse(step.Refusal!, step.Refusal == "required_fields_missing" ? ["suppliers"] : null);
        if (cmd.Action == "SEND" && !await c.Db.PurchaseRequisitions.AnyAsync(r => r.Id == row.RequisitionId && r.State == PurchasePolicy.Approved, c.Ct)) return RiskOutcome.Fail(422, "requisition_not_approved");
        row.State = step.To; row.Revision++; row.SavedAt = c.Now; return await Purchasing.Commit(c, row, cmd.Action, cmd.Reason, new { suppliers, lines });
    }
    private static async Task<RiskOutcome> Quote(RiskContext<QuotationCommand> c)
    {
        var cmd = c.Command; var errors = new Dictionary<string, string[]>(StringComparer.Ordinal); var prices = new List<SupplierQuotationLine>();
        if (!RiskPolicy.TextShort(cmd.Reference) || cmd.Reference.Length > 100) errors["reference"] = ["required"];
        if (!IsoCurrency.IsCode(cmd.Currency)) errors["currency"] = ["invalid_currency"];
        if (cmd.Remarks != null && (cmd.Remarks.Length > 1000 || !RiskPolicy.TextLong(cmd.Remarks))) errors["remarks"] = ["invalid"];
        if (cmd.Lines is not { Length: > 0 and <= PurchasePolicy.MaxLines } || cmd.Lines.Any(l => l == null) || cmd.Lines.Select(l => l.LineNo).Distinct().Count() != cmd.Lines.Length) errors["lines"] = ["required"];
        else for (var i = 0; i < cmd.Lines.Length; i++)
        {
            var l = cmd.Lines[i]; if (!SupplyAmounts.Price(l.UnitPrice, out var price)) errors[$"lines[{i}].unitPrice"] = ["invalid_amount"];
            if (l.LeadTimeDays is < 0 or > 3650) errors[$"lines[{i}].leadTimeDays"] = ["out_of_range"];
            if (l.Remarks != null && (l.Remarks.Length > 500 || !RiskPolicy.TextLong(l.Remarks))) errors[$"lines[{i}].remarks"] = ["invalid"];
            prices.Add(new() { TenantId = c.Actor.TenantId, RfqId = c.RouteId!.Value, LineNo = l.LineNo, UnitPrice = price, LeadTimeDays = l.LeadTimeDays, Remarks = l.Remarks });
        }
        if (errors.Count > 0) return RiskOutcome.Invalid(errors);
        var (row, failure) = await Purchasing.Tracked<PurchaseRfq, QuotationCommand>(c, cmd.ExpectedVersion); if (failure != null) return failure;
        if (row!.State != PurchasePolicy.Sent) return SupplyAccess.Refuse("invalid_state");
        if (!await c.Db.PurchaseRfqSuppliers.AnyAsync(s => s.RfqId == row.Id && s.SupplierId == cmd.SupplierId, c.Ct)) return RiskOutcome.Invalid(new() { ["supplierId"] = ["linked_resource_unavailable"] }, 422, "linked_resource_unavailable");
        var known = await c.Db.PurchaseRfqLines.Where(l => l.RfqId == row.Id).Select(l => l.LineNo).ToArrayAsync(c.Ct); if (cmd.Lines.Any(l => !known.Contains(l.LineNo))) return RiskOutcome.Invalid(new() { ["lines"] = ["linked_resource_unavailable"] }, 422, "linked_resource_unavailable");
        var quotation = new SupplierQuotation { TenantId = row.TenantId, Id = Guid.NewGuid(), VesselId = row.VesselId, RfqId = row.Id, SupplierId = cmd.SupplierId, Reference = cmd.Reference, Currency = cmd.Currency, ValidUntil = cmd.ValidUntil, Remarks = cmd.Remarks,
            ActorId = c.Actor.Id, RecordedAt = c.Now, Sequence = (await c.Db.SupplierQuotations.Where(q => q.RfqId == row.Id && q.SupplierId == cmd.SupplierId).MaxAsync(q => (int?)q.Sequence, c.Ct) ?? 0) + 1 };
        c.Db.SupplierQuotations.Add(quotation); foreach (var p in prices) { p.QuotationId = quotation.Id; c.Db.SupplierQuotationLines.Add(p); }
        row.Revision++; row.SavedAt = c.Now; return await Purchasing.Commit(c, row, "QUOTE", null, new { quotation.Id, quotation.SupplierId, quotation.Sequence });
    }
    private static async Task<RiskOutcome> Award(RiskContext<AwardCommand> c)
    {
        var cmd = c.Command; if (cmd.Awards is not { Length: > 0 and <= PurchasePolicy.MaxLines } || cmd.Awards.Any(x => x == null) || cmd.Awards.Select(x => x.LineNo).Distinct().Count() != cmd.Awards.Length) return RiskOutcome.Fail(400, "invalid_request");
        var (row, failure) = await Purchasing.Tracked<PurchaseRfq, AwardCommand>(c, cmd.ExpectedVersion); if (failure != null) return failure;
        if (row!.State is not (PurchasePolicy.Sent or PurchasePolicy.Awarded)) return SupplyAccess.Refuse("invalid_state");
        var lines = await c.Db.PurchaseRfqLines.Where(l => l.RfqId == row.Id).Select(l => l.LineNo).ToArrayAsync(c.Ct); var done = await c.Db.PurchaseAwards.Where(x => x.RfqId == row.Id).Select(x => x.LineNo).ToArrayAsync(c.Ct);
        var quotations = Current(await c.Db.SupplierQuotations.AsNoTracking().Where(q => q.RfqId == row.Id).ToArrayAsync(c.Ct)); var prices = (await c.Db.SupplierQuotationLines.AsNoTracking().Where(l => l.RfqId == row.Id).ToArrayAsync(c.Ct)).ToLookup(l => l.QuotationId);
        var rates = await RatesOf(c.Db, quotations.Select(q => q.Currency).Concat(row.ComparisonCurrency is { } own ? [own] : []), c.Ct); var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        for (var i = 0; i < cmd.Awards.Length; i++)
        {
            var x = cmd.Awards[i]; if (!lines.Contains(x.LineNo)) { errors[$"awards[{i}].lineNo"] = ["linked_resource_unavailable"]; continue; }
            if (done.Contains(x.LineNo)) { errors[$"awards[{i}].lineNo"] = ["already_awarded"]; continue; }
            var comparison = Compared(row, x.LineNo, quotations, prices, rates, Today(c.Now)); var (basis, refusal) = PurchasePolicy.Award(comparison, x.QuotationId, x.Reason);
            if (basis == null) { errors[$"awards[{i}]." + (refusal is "award_reason_required" or "invalid_reason" ? "reason" : "quotationId")] = [refusal!]; continue; }
            var offer = comparison.Offers.Single(o => o.QuotationId == x.QuotationId);
            // Every offer of the line and every rate it was compared with led to this choice.
            var recorders = comparison.Offers.Select(o => quotations.Single(q => q.Id == o.QuotationId).ActorId).Concat(rates.Where(r => comparison.Offers.Any(o => o.RateId == r.Id)).Select(r => r.ActorId)).Aggregate("[]", RiskCommands.WithAuthor);
            c.Db.PurchaseAwards.Add(new() { TenantId = row.TenantId, RfqId = row.Id, LineNo = x.LineNo, VesselId = row.VesselId, QuotationId = x.QuotationId, Basis = basis, Reason = x.Reason, ComparisonCurrency = comparison.Currency, ComparedPrice = offer.Amount, RateId = offer.RateId, RecordersJson = recorders,
                ActorId = c.Actor.Id, AwardedAt = c.Now });
        }
        if (errors.Count > 0) return RiskOutcome.Invalid(errors, 422, errors.Values.First()[0]);
        row.State = PurchasePolicy.Awarded; row.Revision++; row.SavedAt = c.Now; return await Purchasing.Commit(c, row, "AWARD", null, new { cmd.Awards });
    }
}
