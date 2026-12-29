using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// NP-13 finance. No legal ledger: no account, journal, tax computation or bank transfer. Amounts are numeric strings beside their ISO currency;
// a figure that needs a rate nobody recorded is null (unknown), never zero.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FinanceSettingSaveCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] FinanceSettingContent Content)
{ public override string ToString() => nameof(FinanceSettingSaveCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FinanceSettingDecisionCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Decision, [property: JsonRequired] string Reason)
{ public override string ToString() => nameof(FinanceSettingDecisionCommand); }
public sealed record FinanceSettingSetDto(Guid Id, long Revision, string State, FinanceSettingContent Content, string Provenance, Guid ActorId, DateTimeOffset SavedAt, Guid? ApprovedBy, DateTimeOffset? ApprovedAt, string? ApprovalReason,
    Guid? EndedBy, DateTimeOffset? EndedAt, string? EndReason, uint Version, bool CanEdit, string? ApproveRefusal, string? WithdrawRefusal);
public sealed record FinanceSettingsDto(string SchemaVersion, FinanceSettingSetDto[] Items, string[] Currencies, int MaxPortalDays, bool CanDraft, bool CanApprove);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FinanceStepCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Action, string? Reason)
{ public override string ToString() => nameof(FinanceStepCommand); }
// RevisesId with ExpectedVersion 0: a new version of an approved budget.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BudgetSaveCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] BudgetContent Content, Guid? RevisesId = null)
{ public override string ToString() => nameof(BudgetSaveCommand); }
public sealed record FinanceEventDto(long Revision, string Action, string State, string? Reason, Guid ActorId, DateTimeOffset SavedAt);
public sealed record BudgetLineDto(int LineNo, int Period, string Category, string Amount);
// Actual is null when an invoice of the month could not be converted with a recorded rate.
public sealed record BudgetPeriodDto(int Period, string Planned, string? Actual);
// CommittedHidden: the committed part comes from order prices, which this reader may not see (purchase.price.read); Committed, Remaining and Percent are then withheld, not zero.
public sealed record BudgetUseDto(string Planned, string? Committed, string? Actual, string? Remaining, string? Percent, int Unconverted, bool CommittedHidden);
public sealed record BudgetDto(Guid Id, Guid SeriesId, int VersionNo, Guid? VesselId, string? VesselCode, string? VesselName, int Year, string CostCentre, string Currency, string Title, string? Notes, string Total, string State,
    BudgetLineDto[] Lines, BudgetPeriodDto[] Periods, BudgetUseDto Use, long Revision, uint Version, Guid CreatedBy, Guid? ApprovedBy, DateTimeOffset? ApprovedAt, DateTimeOffset SavedAt, bool CanEdit, bool CanRevise, SupplyStepDto[] Steps, FinanceEventDto[] History);
public sealed record BudgetsDto(string SchemaVersion, BudgetDto[] Items, int Total, int Page, int PageSize, string[] Currencies, OperationVesselDto[] Vessels, bool CanWriteShore, bool ShowsShore, string[] Coverage);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record InvoiceSaveCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Kind, [property: JsonRequired] InvoiceContent Content)
{ public override string ToString() => nameof(InvoiceSaveCommand); }
// A reversal names the payment it reverses, the negative of its amount and a reason.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PaymentCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Amount, [property: JsonRequired] string Currency, [property: JsonRequired] DateOnly PaidOn,
    [property: JsonRequired] string Method, string? Reference, Guid? ReversesId = null, string? Reason = null)
{ public override string ToString() => nameof(PaymentCommand); }
public sealed record InvoiceLineDto(int LineNo, string Description, string Quantity, string UnitPrice, string TaxAmount, string Amount, int? OrderLineNo);
public sealed record MatchLineDto(int LineNo, int? OrderLineNo, string State, string[] Findings, string? OrderedPrice, string? Accepted, string? Invoiced);
// PricesHidden: the ordered prices come from the order, which this reader may not see (purchase.price.read); OrderedPrice is then withheld, not zero.
public sealed record MatchDto(string State, MatchLineDto[] Lines, string? PriceTolerancePercent, string? QuantityTolerancePercent, bool PricesHidden);
public sealed record PaymentDto(Guid Id, int Sequence, string Amount, string Currency, DateOnly PaidOn, string Method, string? Reference, Guid? ReversesId, string? Reason, Guid? ReversedById, Guid ActorId, DateTimeOffset RecordedAt);
// BaseState: NOT_CONFIGURED (no base currency approved), PENDING (not recorded yet), SAME, CONVERTED (with the recorded rate below) or NO_RATE.
public sealed record BaseRateDto(Guid Id, string Rate, DateOnly RateOn, string Source);
public sealed record InvoiceDto(Guid Id, string Kind, string Number, Guid? VesselId, string? VesselCode, string? VesselName, Guid? SupplierId, string? SupplierName, Guid? OrderId, string? OrderNumber, string? Counterparty, string? ExternalNumber,
    DateOnly? IssuedOn, DateOnly? DueOn, string Currency, string Total, string TaxTotal, string? CostCentre, string? Category, string? Notes, string State, string Origin, Guid? SubmissionId, string BaseState, string? BaseCurrency, string? BaseTotal, BaseRateDto? BaseRate,
    InvoiceLineDto[] Lines, string[] Missing, MatchDto Match, string Paid, string Outstanding, string PaymentState, bool Overdue, PaymentDto[] Payments, Guid? ApprovedBy, DateTimeOffset? ApprovedAt, string? ApprovedMatch, string? OverrideReason,
    long Revision, uint Version, Guid CreatedBy, DateTimeOffset SavedAt, bool CanEdit, bool CanPay, SupplyStepDto[] Steps, FinanceEventDto[] History);
public sealed record InvoicesDto(string SchemaVersion, InvoiceDto[] Items, int Total, int Page, int PageSize, string Kind, string[] Methods, string[] Currencies, bool ToleranceApproved, OperationVesselDto[] Vessels, bool CanWriteShore, bool ShowsShore, string[] Coverage);
public sealed record FinanceChoiceDto(Guid Id, string Label, string? Detail, Guid? VesselId, string? Currency);
public sealed record FinanceChoicesDto(string SchemaVersion, FinanceChoiceDto[] Items, int Total);

// Shared by budgets and invoices.
internal static class Finance
{
    internal const string Read = "FinanceRead", Command = "FinanceCommand";
    internal static bool Reads(TrustedActor? a) => SupplyAccess.Has(a, FinancePolicy.ReadPermission);
    internal static bool On(HttpContext h, TrustedActor a, Guid? vessel, string permission) => Reads(a) && SupplyAccess.On(h, a, vessel, permission);
    internal static bool Aboard(HttpContext h) => h.Request.Query.ContainsKey("vesselId");
    internal static bool OnlyShore(HttpContext h) => h.Request.Query["shore"] == "true";
    internal static string Money(decimal value) => SupplyAmounts.Text(value);
    internal static FinanceEvent Event(IFinanceHead head, string action, string? reason, object content, Guid actor, DateTimeOffset now) => new()
    {
        TenantId = head.TenantId, Id = Guid.NewGuid(), VesselId = head.VesselId, Revision = head.Revision, Action = action, State = head.State, Reason = reason, ContentJson = SupplyAccess.Json(content), ActorId = actor, SavedAt = now,
        BudgetId = head is Budget ? head.Id : null, InvoiceId = head is Invoice ? head.Id : null
    };
    internal static FinanceEventDto Dto(FinanceEvent e) => new(e.Revision, e.Action, e.State, e.Reason, e.ActorId, e.SavedAt);
    internal static async Task<(T? Row, RiskOutcome? Failure)> Tracked<T, TCommand>(RiskContext<TCommand> c, uint version) where T : class, IFinanceHead
    {
        var row = await c.Db.Set<T>().SingleOrDefaultAsync(x => x.Id == c.RouteId && x.VesselId == c.Vessel, c.Ct);
        return row == null ? (null, RiskOutcome.Fail(404, "resource_not_found")) : c.Db.Entry(row).Property<uint>("Version").CurrentValue != version ? (null, RiskOutcome.Fail(409, "version_conflict")) : (row, null);
    }
    internal static async Task<RiskOutcome> Commit<T>(RiskContext<T> c, IFinanceHead head, string action, string? reason, object content)
    {
        c.Db.FinanceEvents.Add(Event(head, action, reason, content, c.Actor.Id, c.Now)); await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(head.Id, head.Revision);
    }
    // QA NP-13: the second person is a PERSON (FinanceSecondPerson): the decider needs an active approved account-person link, every writer an approved
    // link (ended links count), and no writer may share a person with the decider. Fails closed for unlinked accounts.
    internal static async Task<string?> SecondPerson(PoseidonDbContext db, Guid decider, IEnumerable<Guid> writers, CancellationToken ct)
    {
        var authors = writers.Distinct().ToArray(); var ids = authors.Append(decider).Distinct().ToArray();
        var links = await db.HrPersonAccounts.AsNoTracking().Where(l => ids.Contains(l.AccountId) && l.ApprovedBy != null).Select(l => new { l.AccountId, l.PersonId, l.State }).ToArrayAsync(ct);
        var persons = links.ToLookup(l => l.AccountId, l => l.PersonId);
        return FinanceSecondPerson.Check(decider, links.Any(l => l.AccountId == decider && l.State == "Active"), [.. persons[decider].Distinct()], authors.ToDictionary(w => w, w => persons[w].Distinct().ToArray()));
    }
    // The rows a reader sees: vessel rows of the reach, office rows for a reader of the whole company.
    internal static IQueryable<T> Seen<T>(HttpContext h, IQueryable<T> rows, TrustedActor a, OperationVesselReach reach) where T : class, IFinanceHead
    {
        var ids = OnlyShore(h) ? [] : reach.Ids; var shore = reach.Filter == null && SupplyAccess.Shore(a);
        return rows.Where(x => x.VesselId != null && ids.Contains(x.VesselId.Value) || shore && x.VesselId == null);
    }
    internal static Task<FinanceSettingSet?> Settings(PoseidonDbContext db, CancellationToken ct) => db.FinanceSettingSets.AsNoTracking().SingleOrDefaultAsync(r => r.State == CompanyRulePolicy.Approved, ct);
    internal static FinanceSettingContent? Content(FinanceSettingSet? set) => set == null ? null : SupplyAccess.Of<FinanceSettingContent>(set.ContentJson);
}

// ---- Settings: one open draft and one approved version; the person who wrote a version does not approve it. ----------------------------
public static class FinanceSettingEndpoints
{
    private const string Read = "FinanceSettingRead", Command = "FinanceSettingCommand";
    public static void MapFinanceSettings(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/finance/settings").RequireAuthorization("DirectoryRead");
        g.MapGet("", List).WithName("FinanceSettingList").Produces<FinanceSettingsDto>();
        void Map<T>(string method, string path, string name, Func<HttpContext, TrustedActor, bool> allowed, Func<RiskContext<T>, Task<RiskOutcome>> apply) where T : class =>
            g.MapMethods(path, [method], (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<T>(h, db, name, Command, false, id, null, (a, _) => allowed(h, a), _ => id, apply,
                async (d, a, _, key, ct) => await d.FinanceSettingSets.AsNoTracking().SingleOrDefaultAsync(r => r.Id == key, ct) is { } row ? await Described(h, d, a, row, ct) : null)).WithName(name).Accepts<T>("application/json").Produces<FinanceSettingSetDto>();
        Map<FinanceSettingSaveCommand>("PUT", "/{id:guid}", "FinanceSettingSave", Drafts, Save);
        Map<FinanceSettingDecisionCommand>("POST", "/{id:guid}/decision", "FinanceSettingDecide", Approves, Decide);
    }
    private static bool Drafts(HttpContext h, TrustedActor a) => a.CanManage && SupplyAccess.Has(a, CompanyRulePolicy.DraftPermission) && SupplyAccess.Human(h, a);
    private static bool Approves(HttpContext h, TrustedActor a) => a.CanManage && SupplyAccess.Has(a, CompanyRulePolicy.ApprovePermission) && SupplyAccess.Human(h, a);
    private static async Task<FinanceSettingSetDto> Described(HttpContext h, PoseidonDbContext db, TrustedActor a, FinanceSettingSet r, CancellationToken ct) =>
        Dto(h, a, r, r.State == CompanyRulePolicy.Draft ? await Finance.SecondPerson(db, a.Id, RiskCommands.AuthorIds(r.AuthorsJson), ct) : null);
    private static FinanceSettingSetDto Dto(HttpContext h, TrustedActor a, FinanceSettingSet r, string? person)
    {
        string? Refusal(string decision)
        {
            var code = FinancePolicy.SettingDecisionRefusal(r.State, decision, PurchaseRequisitionEndpoints.Why, a.Id, RiskCommands.AuthorIds(r.AuthorsJson), r.Provenance == "SyntheticUnverified");
            return code == "invalid_state" ? code : !Approves(h, a) ? "permission_denied" : code ?? (decision == "APPROVE" ? person : null);
        }
        return new(r.Id, r.Revision, r.State, SupplyAccess.Of<FinanceSettingContent>(r.ContentJson), r.Provenance, r.ActorId, r.SavedAt, r.ApprovedBy, r.ApprovedAt, r.ApprovalReason, r.EndedBy, r.EndedAt, r.EndReason, r.Version,
            r.State == CompanyRulePolicy.Draft && Drafts(h, a), Refusal("APPROVE"), Refusal("WITHDRAW"));
    }
    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted; if (!RiskCommands.Query(h, false, out _)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h); if (!Finance.Reads(a) && !SupplyAccess.Has(a, CompanyRulePolicy.ReadPermission) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        var rows = await db.FinanceSettingSets.AsNoTracking().OrderByDescending(r => r.Revision).Take(100).ToArrayAsync(ct);
        async Task<FinanceSettingSetDto[]> RowsOf() { var list = new List<FinanceSettingSetDto>(); foreach (var r in rows) list.Add(await Described(h, db, a, r, ct)); return [.. list]; }
        return await SupplyAccess.Ok(h, Read, new FinanceSettingsDto("finance-settings.v1", await RowsOf(), IsoCurrency.Codes, FinancePolicy.MaxPortalDays, Drafts(h, a), Approves(h, a)));
    }
    private static async Task<RiskOutcome> Save(RiskContext<FinanceSettingSaveCommand> c)
    {
        var cmd = c.Command; if (FinancePolicy.Validate(cmd.Content) is { Count: > 0 } errors) return RiskOutcome.Invalid(errors);
        var row = await c.Db.FinanceSettingSets.SingleOrDefaultAsync(r => r.Id == c.RouteId, c.Ct); if ((row?.Version ?? 0) != cmd.ExpectedVersion) return row == null ? RiskOutcome.Fail(404, "resource_not_found") : RiskOutcome.Fail(409, "version_conflict");
        if (row != null && row.State != CompanyRulePolicy.Draft) return SupplyAccess.Refuse("invalid_state");
        if (row == null)
        {
            if (await c.Db.FinanceSettingSets.AnyAsync(r => r.State == CompanyRulePolicy.Draft, c.Ct)) return RiskOutcome.Fail(409, "settings_draft_exists");
            c.Db.FinanceSettingSets.Add(row = new() { TenantId = c.Actor.TenantId, Id = c.RouteId!.Value, Revision = (await c.Db.FinanceSettingSets.MaxAsync(r => (long?)r.Revision, c.Ct) ?? 0) + 1 });
        }
        (row.ContentJson, row.AuthorsJson, row.ActorId, row.SavedAt, row.Provenance) = (SupplyAccess.Json(cmd.Content), RiskCommands.WithAuthor(row.AuthorsJson, c.Actor.Id), c.Actor.Id, c.Now, "UserDeclaredUnverified");
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(row.Id, row.Revision);
    }
    private static async Task<RiskOutcome> Decide(RiskContext<FinanceSettingDecisionCommand> c)
    {
        var cmd = c.Command; var row = await c.Db.FinanceSettingSets.SingleOrDefaultAsync(r => r.Id == c.RouteId, c.Ct); if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (row.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        var authors = RiskCommands.AuthorIds(row.AuthorsJson);
        if (FinancePolicy.SettingDecisionRefusal(row.State, cmd.Decision, cmd.Reason, c.Actor.Id, authors, row.Provenance == "SyntheticUnverified") is { } code) return SupplyAccess.Refuse(code);
        if (cmd.Decision == "APPROVE" && await Finance.SecondPerson(c.Db, c.Actor.Id, authors, c.Ct) is { } person) return SupplyAccess.Refuse(person);
        if (cmd.Decision == "WITHDRAW") (row.State, row.EndedBy, row.EndedAt, row.EndReason) = (CompanyRulePolicy.Withdrawn, c.Actor.Id, c.Now, cmd.Reason);
        else
        {
            if (await c.Db.FinanceSettingSets.SingleOrDefaultAsync(r => r.State == CompanyRulePolicy.Approved, c.Ct) is { } old) { (old.State, old.EndedBy, old.EndedAt, old.EndReason) = (CompanyRulePolicy.Superseded, c.Actor.Id, c.Now, cmd.Reason); await c.Db.SaveChangesAsync(c.Ct); }
            (row.State, row.ApprovedBy, row.ApprovedAt, row.ApprovalReason) = (CompanyRulePolicy.Approved, c.Actor.Id, c.Now, cmd.Reason);
        }
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(row.Id, row.Revision);
    }
}

// ---- Budgets ----------------------------------------------------------------------------------------------------------------------
public static class BudgetEndpoints
{
    private static readonly string[] Committing = [PurchasePolicy.Approved, PurchasePolicy.Issued, PurchasePolicy.PartlyReceived, PurchasePolicy.Received];
    public static void MapBudgets(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/finance/budgets").RequireAuthorization("DirectoryRead");
        g.MapGet("", List).WithName("BudgetList").Produces<BudgetsDto>();
        g.MapGet("/{id:guid}", Detail).WithName("BudgetRead").Produces<BudgetDto>();
        void Map<T>(string method, string path, string name, Func<HttpContext, TrustedActor, Guid?, bool> allowed, Func<HttpContext, RiskContext<T>, Task<RiskOutcome>> apply) where T : class =>
            g.MapMethods(path, [method], (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<T>(h, db, name, Finance.Command, Finance.Aboard(h), id, null, (a, v) => allowed(h, a, v), _ => id, c => apply(h, c),
                async (d, a, v, key, ct) => (await Describe(h, d, a, [.. await d.Budgets.AsNoTracking().Where(r => r.Id == key && r.VesselId == v).ToArrayAsync(ct)], true, ct)).SingleOrDefault()))
                .WithName(name).Accepts<T>("application/json").Produces<BudgetDto>().Produces<RiskFailure>(422);
        Map<BudgetSaveCommand>("PUT", "/{id:guid}", "BudgetSave", Writes, (_, c) => Save(c));
        Map<FinanceStepCommand>("POST", "/{id:guid}/steps", "BudgetStep", (h, a, v) => Writes(h, a, v) || Approves(h, a, v), Step);
    }
    private static bool Writes(HttpContext h, TrustedActor a, Guid? vessel) => Finance.On(h, a, vessel, FinancePolicy.BudgetPermission);
    private static bool Approves(HttpContext h, TrustedActor a, Guid? vessel) => Finance.On(h, a, vessel, FinancePolicy.BudgetApprovePermission);
    private static bool May(HttpContext h, TrustedActor a, Guid? vessel, string action, string state) => FinancePolicy.BudgetDecision(action, state) ? Approves(h, a, vessel) : Writes(h, a, vessel);

    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        var (a, reach, page, error) = await SupplyAccess.BeginPage(h, db, Finance.Read, Finance.Reads, "shore", "year"); if (error != null) return error; var ct = h.RequestAborted;
        int? year = int.TryParse(h.Request.Query["year"], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var y) ? y : null;
        if (h.Request.Query.ContainsKey("year") && year == null) return await RiskCommands.Fail(h, Finance.Read, 400, "invalid_query");
        var found = Finance.Seen(h, db.Budgets.AsNoTracking(), a!, reach!).Where(b => (page!.State == null || b.State == page.State) && (year == null || b.Year == year) &&
            (page.Q == "" || b.CostCentre.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q) || b.Title.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q) ||
                // QA-025: the search also finds the vessel code and name the list shows.
                db.Vessels.Any(v => v.Id == b.VesselId && (v.Code.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q) || v.Name.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q)))));
        var rows = await page!.Slice(page.Order(found, new() { ["year"] = b => b.Year, ["costCentre"] = b => b.CostCentre, ["title"] = b => b.Title, ["savedAt"] = b => b.SavedAt, ["total"] = b => b.Total }, "year", true).ThenBy(b => b.CostCentre).ThenBy(b => b.Id)).ToArrayAsync(ct);
        return await SupplyAccess.Ok(h, Finance.Read, new BudgetsDto("finance-budgets.v1", await Describe(h, db, a!, rows, false, ct), await found.CountAsync(ct), page.Page, page.Size, IsoCurrency.Codes,
            OperationVesselList.Describe(reach!.Scoped, v => Writes(h, a!, v)), Writes(h, a!, null), SupplyAccess.Shore(a!), reach.Coverage));
    }
    private static async Task<IResult> Detail(Guid id, HttpContext h, PoseidonDbContext db)
    {
        var (a, reach, error) = await SupplyAccess.Begin(h, db, Finance.Read, Finance.Reads); if (error != null) return error;
        var row = await Finance.Seen(h, db.Budgets.AsNoTracking(), a!, reach!).SingleOrDefaultAsync(b => b.Id == id, h.RequestAborted); if (row == null) return await RiskCommands.Fail(h, Finance.Read, 404, "resource_not_found");
        return await SupplyAccess.Ok(h, Finance.Read, (await Describe(h, db, a!, [row], true, h.RequestAborted))[0], id);
    }

    private static BudgetContent Content(Budget b, IEnumerable<BudgetLine> lines) => new(b.Title, b.Year, b.CostCentre, b.Currency, b.Notes, [.. lines.OrderBy(l => l.LineNo).Select(l => new BudgetLineInput(l.Period, l.Category, Finance.Money(l.Amount)))]);
    // What an approved budget was used for: approved purchase invoices of its cost centre, vessel and year, and approved orders whose requisition
    // line names the cost centre, less what was invoiced against them.
    private static async Task<(FinancePolicy.Utilisation Use, decimal?[] Months)> Use(PoseidonDbContext db, Budget b, decimal planned, CancellationToken ct)
    {
        var invoices = await db.Invoices.AsNoTracking().Where(i => i.Kind == FinancePolicy.Purchase && i.State == FinancePolicy.Approved && i.CostCentre == b.CostCentre && i.VesselId == b.VesselId && i.IssuedOn != null && i.IssuedOn.Value.Year == b.Year)
            .Select(i => new { i.Total, i.TaxTotal, i.Currency, IssuedOn = i.IssuedOn!.Value }).ToArrayAsync(ct);
        var committed = new List<Money>();
        if (b.VesselId != null)
        {
            var lines = await (from l in db.PurchaseOrderLines.AsNoTracking() join o in db.PurchaseOrders on l.OrderId equals o.Id join r in db.PurchaseRequisitionLines on new { l.RequisitionId, l.LineNo } equals new { r.RequisitionId, r.LineNo }
                where o.VesselId == b.VesselId && Committing.Contains(o.State) && o.ApprovedAt != null && o.ApprovedAt.Value.Year == b.Year && r.CostCentre == b.CostCentre
                select new { l.OrderId, l.LineNo, l.Quantity, l.UnitPrice, o.Currency }).ToArrayAsync(ct);
            var orders = lines.Select(l => l.OrderId).Distinct().ToArray();
            var invoiced = (await (from il in db.InvoiceLines.AsNoTracking() join i in db.Invoices on il.InvoiceId equals i.Id
                where i.OrderId != null && orders.Contains(i.OrderId.Value) && i.State == FinancePolicy.Approved && il.OrderLineNo != null && i.Currency == db.PurchaseOrders.Where(o => o.Id == i.OrderId).Select(o => o.Currency).First()
                group il by new { Order = i.OrderId!.Value, Line = il.OrderLineNo!.Value } into g select new { g.Key, Sum = g.Sum(x => x.Amount) }).ToArrayAsync(ct)).ToDictionary(x => (x.Key.Order, x.Key.Line), x => x.Sum);
            foreach (var l in lines) committed.Add(new(Math.Max(0, new Money(l.Quantity * l.UnitPrice, l.Currency).Rounded().Amount - invoiced.GetValueOrDefault((l.OrderId, l.LineNo))), l.Currency));
        }
        var rates = await PurchaseRfqEndpoints.RatesOf(db, invoices.Select(i => i.Currency).Concat(committed.Select(m => m.Currency)).Append(b.Currency), ct);
        var today = DateOnly.FromDateTime(db.Clock.GetUtcNow().UtcDateTime);
        var use = FinancePolicy.Use(planned, committed, [.. invoices.Select(i => (new Money(i.Total - i.TaxTotal, i.Currency), i.IssuedOn))], b.Currency, rates, today);
        var months = Enumerable.Range(1, 12).Select(m => FinancePolicy.Use(0, [], [.. invoices.Where(i => i.IssuedOn.Month == m).Select(i => (new Money(i.Total - i.TaxTotal, i.Currency), i.IssuedOn))], b.Currency, rates, today).Actual).ToArray();
        return (use, months);
    }
    private static async Task<BudgetDto[]> Describe(HttpContext h, PoseidonDbContext db, TrustedActor a, Budget[] rows, bool history, CancellationToken ct)
    {
        var ids = rows.Select(r => r.Id).ToArray(); var vesselIds = rows.Select(r => r.VesselId).OfType<Guid>().Distinct().ToArray();
        var vessels = await db.Vessels.AsNoTracking().Where(v => vesselIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, ct);
        var lines = (await db.BudgetLines.AsNoTracking().Where(l => ids.Contains(l.BudgetId)).OrderBy(l => l.LineNo).ToArrayAsync(ct)).ToLookup(l => l.BudgetId);
        var series = rows.Select(r => r.SeriesId).Distinct().ToArray();
        var open = (await db.Budgets.AsNoTracking().Where(b => series.Contains(b.SeriesId) && (b.State == FinancePolicy.Draft || b.State == FinancePolicy.Submitted)).Select(b => b.SeriesId).ToArrayAsync(ct)).ToHashSet();
        var events = history ? (await db.FinanceEvents.AsNoTracking().Where(e => e.BudgetId != null && ids.Contains(e.BudgetId.Value)).OrderByDescending(e => e.Revision).Take(200).ToArrayAsync(ct)).ToLookup(e => e.BudgetId!.Value) : null;
        var result = new List<BudgetDto>(); var prices = SupplyAccess.SeesPrices(a);
        foreach (var b in rows)
        {
            var mine = lines[b.Id].ToArray(); var authors = RiskCommands.AuthorIds(b.AuthorsJson);
            var (use, months) = b.State == FinancePolicy.Approved ? await Use(db, b, b.Total, ct) : (new FinancePolicy.Utilisation(b.Total, null, null, null, null, 0), new decimal?[12]);
            var person = b.State == FinancePolicy.Submitted ? await Finance.SecondPerson(db, a.Id, authors, ct) : null;
            string? Open(string action) { var refusal = FinancePolicy.Budget(b.State, action, PurchaseRequisitionEndpoints.Why, a.Id, authors, mine.Length > 0, person, b.Provenance == "SyntheticUnverified").Refusal; return refusal == "invalid_state" ? refusal : !May(h, a, b.VesselId, action, b.State) ? "permission_denied" : refusal; }
            Vessel? v = b.VesselId is { } vid ? vessels[vid] : null;
            result.Add(new(b.Id, b.SeriesId, b.VersionNo, b.VesselId, v?.Code, v?.Name, b.Year, b.CostCentre, b.Currency, b.Title, b.Notes, Finance.Money(b.Total), b.State,
                [.. mine.Select(l => new BudgetLineDto(l.LineNo, l.Period, l.Category, Finance.Money(l.Amount)))],
                [.. Enumerable.Range(1, 12).Select(m => new BudgetPeriodDto(m, Finance.Money(mine.Where(l => l.Period == m).Sum(l => l.Amount)), b.State == FinancePolicy.Approved ? SupplyAmounts.Text(months[m - 1]) : null))],
                prices ? new(Finance.Money(use.Planned), SupplyAmounts.Text(use.Committed), SupplyAmounts.Text(use.Actual), SupplyAmounts.Text(use.Remaining), SupplyAmounts.Text(use.Percent), use.Unconverted, false)
                    : new(Finance.Money(use.Planned), null, SupplyAmounts.Text(use.Actual), null, null, use.Unconverted, b.State == FinancePolicy.Approved),
                b.Revision, b.Version, b.CreatedBy, b.ApprovedBy, b.ApprovedAt, b.SavedAt, b.State == FinancePolicy.Draft && Writes(h, a, b.VesselId), b.State == FinancePolicy.Approved && !open.Contains(b.SeriesId) && Writes(h, a, b.VesselId),
                [.. FinancePolicy.BudgetActions.Select(x => new SupplyStepDto(x, Open(x)))], events == null ? [] : [.. events[b.Id].Select(Finance.Dto)]));
        }
        return [.. result];
    }
    private static async Task<RiskOutcome> Save(RiskContext<BudgetSaveCommand> c)
    {
        var cmd = c.Command; if (FinancePolicy.Validate(cmd.Content) is { Count: > 0 } errors) return FinancePolicy.HasPrecisionError(errors) ? RiskOutcome.Invalid(errors, 422, FinancePolicy.PrecisionCode) : RiskOutcome.Invalid(errors);
        var id = c.RouteId!.Value; Budget row; BudgetLine[] before = [];
        if (cmd.ExpectedVersion != 0)
        {
            var (found, failure) = await Finance.Tracked<Budget, BudgetSaveCommand>(c, cmd.ExpectedVersion); if (failure != null) return failure; row = found!;
            if (cmd.RevisesId != null) return RiskOutcome.Fail(400, "invalid_request");
            if (row.State != FinancePolicy.Draft) return SupplyAccess.Refuse("invalid_state");
            // A new version keeps the year, cost centre and currency of the plan it revises.
            if (row.VersionNo > 1 && (row.Year != cmd.Content.Year || row.CostCentre != cmd.Content.CostCentre)) return RiskOutcome.Invalid(new() { ["year"] = ["fixed_by_version"] }, 422, "invalid_request");
            before = await c.Db.BudgetLines.Where(l => l.BudgetId == id).ToArrayAsync(c.Ct); row.Revision++;
        }
        else
        {
            if (await c.Db.Budgets.AnyAsync(b => b.Id == id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
            row = new() { TenantId = c.Actor.TenantId, Id = id, SeriesId = id, VesselId = c.Vessel, CreatedBy = c.Actor.Id };
            if (cmd.RevisesId is { } revises)
            {
                var old = await c.Db.Budgets.AsNoTracking().SingleOrDefaultAsync(b => b.Id == revises && b.VesselId == c.Vessel, c.Ct);
                if (old == null) return RiskOutcome.Fail(422, "linked_resource_unavailable");
                if (old.State != FinancePolicy.Approved) return SupplyAccess.Refuse("budget_not_approved");
                if (old.Year != cmd.Content.Year || old.CostCentre != cmd.Content.CostCentre) return RiskOutcome.Invalid(new() { ["year"] = ["fixed_by_version"] }, 422, "invalid_request");
                row.SeriesId = old.SeriesId; row.VersionNo = await c.Db.Budgets.Where(b => b.SeriesId == old.SeriesId).MaxAsync(b => b.VersionNo, c.Ct) + 1;
            }
            if (await c.Db.Budgets.AnyAsync(b => b.Year == cmd.Content.Year && b.CostCentre == cmd.Content.CostCentre && b.VesselId == c.Vessel && (b.State == FinancePolicy.Draft || b.State == FinancePolicy.Submitted), c.Ct)) return SupplyAccess.Refuse("budget_version_open");
            // A plan of a year, cost centre and vessel that already has an approved version is changed only as its next version.
            if (cmd.RevisesId == null && await c.Db.Budgets.AnyAsync(b => b.Year == cmd.Content.Year && b.CostCentre == cmd.Content.CostCentre && b.VesselId == c.Vessel && b.State == FinancePolicy.Approved, c.Ct)) return SupplyAccess.Refuse("budget_version_open");
            c.Db.Budgets.Add(row);
        }
        var next = cmd.Content.Lines.Select((l, i) => new BudgetLine { TenantId = row.TenantId, BudgetId = id, LineNo = i + 1, Period = l.Period, Category = l.Category, Amount = FinancePolicy.Amount(l.Amount, out var v) ? new Money(v, cmd.Content.Currency).Rounded().Amount : 0 }).ToArray();
        row.Provenance = "UserDeclaredUnverified";
        (row.Title, row.Year, row.CostCentre, row.Currency, row.Notes, row.Total, row.SavedAt, row.AuthorsJson) = (cmd.Content.Title, cmd.Content.Year, cmd.Content.CostCentre, cmd.Content.Currency, cmd.Content.Notes, next.Sum(l => l.Amount), c.Now, RiskCommands.WithAuthor(row.AuthorsJson, c.Actor.Id));
        Purchasing.Replace(c.Db, before, next, l => l.LineNo);
        return await Finance.Commit(c, row, cmd.ExpectedVersion == 0 ? "CREATE" : "EDIT", null, Content(row, next));
    }
    private static async Task<RiskOutcome> Step(HttpContext h, RiskContext<FinanceStepCommand> c)
    {
        var cmd = c.Command; var (row, failure) = await Finance.Tracked<Budget, FinanceStepCommand>(c, cmd.ExpectedVersion); if (failure != null) return failure;
        if (!FinancePolicy.BudgetActions.Contains(cmd.Action)) return RiskOutcome.Fail(400, "invalid_request");
        if (!May(h, c.Actor, row!.VesselId, cmd.Action, row.State)) return RiskOutcome.Fail(403, "permission_denied");
        var lines = await c.Db.BudgetLines.AsNoTracking().Where(l => l.BudgetId == row.Id).OrderBy(l => l.LineNo).ToArrayAsync(c.Ct); var authors = RiskCommands.AuthorIds(row.AuthorsJson);
        var person = cmd.Action == "APPROVE" && row.State == FinancePolicy.Submitted ? await Finance.SecondPerson(c.Db, c.Actor.Id, authors, c.Ct) : null;
        var step = FinancePolicy.Budget(row.State, cmd.Action, cmd.Reason, c.Actor.Id, authors, lines.Length > 0, person, row.Provenance == "SyntheticUnverified");
        if (step.To == null) return SupplyAccess.Refuse(step.Refusal!);
        if (cmd.Action == "APPROVE" && await c.Db.Budgets.SingleOrDefaultAsync(b => b.Id != row.Id && b.Year == row.Year && b.CostCentre == row.CostCentre && b.VesselId == row.VesselId && b.State == FinancePolicy.Approved, c.Ct) is { } old)
        {
            // One approved version: the one this replaces leaves first.
            old.State = FinancePolicy.Superseded; old.Revision++; old.SavedAt = c.Now; c.Db.FinanceEvents.Add(Finance.Event(old, "APPROVE", cmd.Reason, new { SupersededBy = row.Id }, c.Actor.Id, c.Now)); await c.Db.SaveChangesAsync(c.Ct);
        }
        row.State = step.To; row.Revision++; row.SavedAt = c.Now;
        if (cmd.Action == "SUBMIT") row.AuthorsJson = RiskCommands.WithAuthor(row.AuthorsJson, c.Actor.Id);
        if (cmd.Action == "APPROVE") (row.ApprovedBy, row.ApprovedAt) = (c.Actor.Id, c.Now);
        return await Finance.Commit(c, row, cmd.Action, cmd.Reason, Content(row, lines));
    }
}

// ---- Invoices and payments ---------------------------------------------------------------------------------------------------------
public static class InvoiceEndpoints
{
    private static readonly string[] Invoiceable = [PurchasePolicy.Issued, PurchasePolicy.PartlyReceived, PurchasePolicy.Received, PurchasePolicy.Closed];
    public static void MapInvoices(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/finance/invoices").RequireAuthorization("DirectoryRead");
        g.MapGet("", List).WithName("InvoiceList").Produces<InvoicesDto>();
        g.MapGet("/{id:guid}", Detail).WithName("InvoiceRead").Produces<InvoiceDto>();
        void Map<T>(string method, string path, string name, Func<HttpContext, TrustedActor, Guid?, bool> allowed, Func<HttpContext, RiskContext<T>, Task<RiskOutcome>> apply) where T : class =>
            g.MapMethods(path, [method], (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<T>(h, db, name, Finance.Command, Finance.Aboard(h), id, null, (a, v) => allowed(h, a, v), _ => id, c => apply(h, c),
                async (d, a, v, key, ct) => (await Describe(h, d, a, [.. await d.Invoices.AsNoTracking().Where(r => r.Id == key && r.VesselId == v).ToArrayAsync(ct)], true, ct)).SingleOrDefault()))
                .WithName(name).Accepts<T>("application/json").Produces<InvoiceDto>().Produces<RiskFailure>(422);
        Map<InvoiceSaveCommand>("PUT", "/{id:guid}", "InvoiceSave", Writes, (_, c) => Save(c));
        Map<FinanceStepCommand>("POST", "/{id:guid}/steps", "InvoiceStep", (h, a, v) => Writes(h, a, v) || Approves(h, a, v), Step);
        Map<PaymentCommand>("POST", "/{id:guid}/payments", "PaymentRecord", Pays, (_, c) => Pay(c));
        app.MapGet("/api/v1/finance/choices/{kind}", Choices).RequireAuthorization("DirectoryRead").WithName("FinanceChoiceList").Produces<FinanceChoicesDto>();
    }
    internal static bool Writes(HttpContext h, TrustedActor a, Guid? vessel) => Finance.On(h, a, vessel, FinancePolicy.InvoicePermission);
    private static bool Approves(HttpContext h, TrustedActor a, Guid? vessel) => Finance.On(h, a, vessel, FinancePolicy.InvoiceApprovePermission);
    private static bool Pays(HttpContext h, TrustedActor a, Guid? vessel) => Finance.On(h, a, vessel, FinancePolicy.PaymentPermission);
    private static bool May(HttpContext h, TrustedActor a, Guid? vessel, string action, string state) => FinancePolicy.InvoiceDecision(action, state) ? Approves(h, a, vessel) : Writes(h, a, vessel);
    internal static string Prefix(string kind) => kind == FinancePolicy.Sales ? "SI" : "PI";

    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        var (a, reach, page, error) = await SupplyAccess.BeginPage(h, db, Finance.Read, Finance.Reads, "shore", "kind", "overdue"); if (error != null) return error; var ct = h.RequestAborted;
        var kind = (string?)h.Request.Query["kind"] ?? FinancePolicy.Purchase; if (!FinancePolicy.InvoiceKinds.Contains(kind)) return await RiskCommands.Fail(h, Finance.Read, 400, "invalid_query");
        var overdue = h.Request.Query["overdue"] == "true"; var today = DateOnly.FromDateTime(db.Clock.GetUtcNow().UtcDateTime); var number = page!.Number(Prefix(kind));
        var found = Finance.Seen(h, db.Invoices.AsNoTracking(), a!, reach!).Where(i => i.Kind == kind && (page.State == null || i.State == page.State) &&
            (!overdue || i.State == FinancePolicy.Approved && i.DueOn != null && i.DueOn < today && db.Payments.Where(p => p.InvoiceId == i.Id).Sum(p => (decimal?)p.Amount) != i.Total) &&
            (page.Q == "" || i.Number == number || i.ExternalNumber != null && i.ExternalNumber.ToUpper().Contains(page.Q) || i.Counterparty != null && i.Counterparty.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q) ||
                db.Suppliers.Any(s => s.Id == i.SupplierId && s.Name.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q)) ||
                db.Vessels.Any(v => v.Id == i.VesselId && (v.Code.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q) || v.Name.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q)))));
        var rows = await page.Slice(page.Order(found, new() { ["number"] = i => i.Number, ["issuedOn"] = i => i.IssuedOn, ["dueOn"] = i => i.DueOn, ["total"] = i => i.Total, ["savedAt"] = i => i.SavedAt }, "number", true).ThenBy(i => i.Id)).ToArrayAsync(ct);
        var settings = Finance.Content(await Finance.Settings(db, ct));
        return await SupplyAccess.Ok(h, Finance.Read, new InvoicesDto("finance-invoices.v1", await Describe(h, db, a!, rows, false, ct), await found.CountAsync(ct), page.Page, page.Size, kind, FinancePolicy.PaymentMethods, IsoCurrency.Codes,
            settings?.PriceTolerancePercent != null && settings.QuantityTolerancePercent != null, OperationVesselList.Describe(reach!.Scoped, v => Writes(h, a!, v)), Writes(h, a!, null), SupplyAccess.Shore(a!), reach.Coverage));
    }
    private static async Task<IResult> Detail(Guid id, HttpContext h, PoseidonDbContext db)
    {
        var (a, reach, error) = await SupplyAccess.Begin(h, db, Finance.Read, Finance.Reads); if (error != null) return error;
        var row = await Finance.Seen(h, db.Invoices.AsNoTracking(), a!, reach!).SingleOrDefaultAsync(i => i.Id == id, h.RequestAborted); if (row == null) return await RiskCommands.Fail(h, Finance.Read, 404, "resource_not_found");
        return await SupplyAccess.Ok(h, Finance.Read, (await Describe(h, db, a!, [row], true, h.RequestAborted))[0], id);
    }
    private static async Task<IResult> Choices(string kind, HttpContext h, PoseidonDbContext db)
    {
        var (a, reach, error) = await SupplyAccess.Begin(h, db, Finance.Read, Finance.Reads, "q", "supplierId"); if (error != null) return error; var ct = h.RequestAborted;
        var q = VesselRegistryPolicy.SearchFold(((string?)h.Request.Query["q"] ?? "").Trim()); if (q.Length > 100) return await RiskCommands.Fail(h, Finance.Read, 400, "invalid_query");
        if (kind == "suppliers")
        {
            var found = db.Suppliers.AsNoTracking().Where(s => s.Status == SupplierPolicy.Active && (q == "" || s.Code.ToUpper().Contains(q) || s.Name.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(q)));
            var rows = await found.OrderBy(s => s.Code).Take(20).Select(s => new FinanceChoiceDto(s.Id, s.Code + " " + s.Name, null, null, s.Currency)).ToArrayAsync(ct);
            return await SupplyAccess.Ok(h, Finance.Read, new FinanceChoicesDto("finance-choices.v1", rows, await found.CountAsync(ct)));
        }
        if (kind == "orders")
        {
            Guid? supplier = Guid.TryParseExact(h.Request.Query["supplierId"], "D", out var s) ? s : null; var ids = reach!.Ids; var number = new SupplyPage(q, 1, 20, null, false, null).Number("PO");
            var found = db.PurchaseOrders.AsNoTracking().Where(o => ids.Contains(o.VesselId) && Invoiceable.Contains(o.State) && (supplier == null || o.SupplierId == supplier) && (q == "" || o.Number == number));
            var rows = (await found.OrderByDescending(o => o.Number).Take(20).Select(o => new { o.Id, o.Number, Supplier = db.Suppliers.Where(x => x.Id == o.SupplierId).Select(x => x.Name).First(), o.VesselId, o.Currency }).ToArrayAsync(ct))
                .Select(o => new FinanceChoiceDto(o.Id, Purchasing.Number("PO", o.Number), o.Supplier, o.VesselId, o.Currency)).ToArray();
            return await SupplyAccess.Ok(h, Finance.Read, new FinanceChoicesDto("finance-choices.v1", rows, await found.CountAsync(ct)));
        }
        return await RiskCommands.Fail(h, Finance.Read, 404, "resource_not_found");
    }

    private static InvoiceContent Content(Invoice i, IEnumerable<InvoiceLine> lines) => new(i.SupplierId, i.OrderId, i.Counterparty, i.ExternalNumber, i.IssuedOn, i.DueOn, i.Currency, i.CostCentre, i.Category, i.Notes,
        [.. lines.OrderBy(l => l.LineNo).Select(l => new InvoiceLineInput(l.Description, SupplyAmounts.Text(l.Quantity), SupplyAmounts.Text(l.UnitPrice), SupplyAmounts.Text(l.TaxAmount), l.OrderLineNo))]);

    // The three-way match: the order line, what was accepted from it and what was invoiced on it, against the approved tolerance.
    internal static async Task<FinancePolicy.MatchResult> MatchOf(PoseidonDbContext db, Invoice i, IReadOnlyCollection<InvoiceLine> lines, FinanceSettingContent? settings, CancellationToken ct)
    {
        var inputs = lines.OrderBy(l => l.LineNo).Select(l => new FinancePolicy.MatchInput(l.LineNo, l.OrderLineNo, l.UnitPrice, l.Quantity)).ToArray();
        if (i.OrderId is not { } orderId) return FinancePolicy.Match(i.Currency, null, inputs, new Dictionary<int, PurchasePolicy.LineMatch>(), new Dictionary<int, decimal>(), null, null);
        var order = await db.PurchaseOrders.AsNoTracking().SingleOrDefaultAsync(o => o.Id == orderId, ct);
        var orderLines = await db.PurchaseOrderLines.AsNoTracking().Where(l => l.OrderId == orderId).ToArrayAsync(ct);
        var accepted = (await db.GoodsReceiptLines.AsNoTracking().Where(r => r.OrderId == orderId).GroupBy(r => r.LineNo).Select(g => new { g.Key, Sum = g.Sum(r => r.Accepted) }).ToArrayAsync(ct)).ToDictionary(x => x.Key, x => x.Sum);
        var elsewhere = (await (from il in db.InvoiceLines.AsNoTracking() join x in db.Invoices on il.InvoiceId equals x.Id
            where x.OrderId == orderId && x.Id != i.Id && (x.State == FinancePolicy.Submitted || x.State == FinancePolicy.Approved) && il.OrderLineNo != null
            group il by il.OrderLineNo!.Value into g select new { g.Key, Sum = g.Sum(l => l.Quantity) }).ToArrayAsync(ct)).ToDictionary(x => x.Key, x => x.Sum);
        var facts = orderLines.ToDictionary(l => l.LineNo, l => new PurchasePolicy.LineMatch(l.LineNo, l.Quantity, accepted.GetValueOrDefault(l.LineNo), new Money(l.UnitPrice, order!.Currency)));
        return FinancePolicy.Match(i.Currency, order?.Currency, inputs, facts, elsewhere, FinancePolicy.Percent(settings?.PriceTolerancePercent), FinancePolicy.Percent(settings?.QuantityTolerancePercent));
    }
    private static async Task<InvoiceDto[]> Describe(HttpContext h, PoseidonDbContext db, TrustedActor a, Invoice[] rows, bool history, CancellationToken ct)
    {
        var ids = rows.Select(r => r.Id).ToArray(); var vesselIds = rows.Select(r => r.VesselId).OfType<Guid>().Distinct().ToArray();
        var vessels = await db.Vessels.AsNoTracking().Where(v => vesselIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, ct);
        var supplierIds = rows.Select(r => r.SupplierId).OfType<Guid>().Distinct().ToArray(); var suppliers = await db.Suppliers.AsNoTracking().Where(s => supplierIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var orderIds = rows.Select(r => r.OrderId).OfType<Guid>().Distinct().ToArray(); var orders = await db.PurchaseOrders.AsNoTracking().Where(o => orderIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.Number, ct);
        var lines = (await db.InvoiceLines.AsNoTracking().Where(l => ids.Contains(l.InvoiceId)).OrderBy(l => l.LineNo).ToArrayAsync(ct)).ToLookup(l => l.InvoiceId);
        var payments = (await db.Payments.AsNoTracking().Where(p => ids.Contains(p.InvoiceId)).OrderBy(p => p.Sequence).ToArrayAsync(ct)).ToLookup(p => p.InvoiceId);
        var rateIds = rows.Select(r => r.BaseRateId).OfType<Guid>().Distinct().ToArray(); var rates = await db.ExchangeRates.AsNoTracking().Where(r => rateIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, ct);
        var events = history ? (await db.FinanceEvents.AsNoTracking().Where(e => e.InvoiceId != null && ids.Contains(e.InvoiceId.Value)).OrderByDescending(e => e.Revision).Take(200).ToArrayAsync(ct)).ToLookup(e => e.InvoiceId!.Value) : null;
        var settings = Finance.Content(await Finance.Settings(db, ct)); var today = DateOnly.FromDateTime(db.Clock.GetUtcNow().UtcDateTime); var result = new List<InvoiceDto>(); var prices = SupplyAccess.SeesPrices(a);
        foreach (var i in rows)
        {
            var mine = lines[i.Id].ToArray(); var paid = payments[i.Id].ToArray(); var sum = paid.Sum(p => p.Amount); var content = Content(i, mine);
            var missing = i.State == FinancePolicy.Draft ? FinancePolicy.Missing(i.Kind, content) : [];
            var match = await MatchOf(db, i, mine, settings, ct); var authors = RiskCommands.AuthorIds(i.AuthorsJson);
            var person = i.State == FinancePolicy.Submitted ? await Finance.SecondPerson(db, a.Id, authors, ct) : null;
            string? Open(string action)
            {
                var refusal = FinancePolicy.Invoice(i.State, action, PurchaseRequisitionEndpoints.Why, a.Id, authors, person, missing, match.State, paid.Length > 0).Refusal;
                return refusal == "invalid_state" ? refusal : !May(h, a, i.VesselId, action, i.State) ? "permission_denied" : refusal;
            }
            var baseState = settings?.BaseCurrency == null && i.BaseCurrency == null ? "NOT_CONFIGURED" : i.State is FinancePolicy.Draft ? "PENDING" : i.BaseTotal == null ? "NO_RATE" : i.BaseRateId == null ? "SAME" : "CONVERTED";
            Vessel? v = i.VesselId is { } vid ? vessels[vid] : null; var reversed = paid.Where(p => p.ReversesId != null).ToDictionary(p => p.ReversesId!.Value, p => p.Id);
            result.Add(new(i.Id, i.Kind, Purchasing.Number(Prefix(i.Kind), i.Number), i.VesselId, v?.Code, v?.Name, i.SupplierId, i.SupplierId is { } sid ? suppliers.GetValueOrDefault(sid) : null, i.OrderId,
                i.OrderId is { } oid && orders.TryGetValue(oid, out var on) ? Purchasing.Number("PO", on) : null, i.Counterparty, i.ExternalNumber, i.IssuedOn, i.DueOn, i.Currency, Finance.Money(i.Total), Finance.Money(i.TaxTotal), i.CostCentre, i.Category, i.Notes,
                i.State, i.Origin, i.SubmissionId, baseState, i.BaseCurrency, SupplyAmounts.Text(i.BaseTotal), i.BaseRateId is { } rid && rates.TryGetValue(rid, out var rate) ? new BaseRateDto(rate.Id, SupplyAmounts.Text(rate.Rate), rate.RateOn, rate.Source) : null,
                [.. mine.Select(l => new InvoiceLineDto(l.LineNo, l.Description, SupplyAmounts.Text(l.Quantity), SupplyAmounts.Text(l.UnitPrice), Finance.Money(l.TaxAmount), Finance.Money(l.Amount), l.OrderLineNo))], missing,
                new(match.State, [.. match.Lines.Select(m => new MatchLineDto(m.LineNo, m.OrderLineNo, m.State, m.Findings, prices ? SupplyAmounts.Text(m.OrderedPrice) : null, SupplyAmounts.Text(m.Accepted), SupplyAmounts.Text(m.Invoiced)))], settings?.PriceTolerancePercent, settings?.QuantityTolerancePercent, !prices && i.OrderId != null),
                Finance.Money(sum), Finance.Money(i.Total - sum), FinancePolicy.PaymentState(i.Total, sum), i.State == FinancePolicy.Approved && i.DueOn is { } due && due < today && sum < i.Total,
                [.. paid.Select(p => new PaymentDto(p.Id, p.Sequence, Finance.Money(p.Amount), p.Currency, p.PaidOn, p.Method, p.Reference, p.ReversesId, p.Reason, reversed.TryGetValue(p.Id, out var by) ? by : null, p.ActorId, p.RecordedAt))],
                i.ApprovedBy, i.ApprovedAt, i.ApprovedMatch, i.OverrideReason, i.Revision, i.Version, i.CreatedBy, i.SavedAt, i.State == FinancePolicy.Draft && Writes(h, a, i.VesselId), i.State == FinancePolicy.Approved && sum < i.Total && Pays(h, a, i.VesselId),
                [.. FinancePolicy.InvoiceActions.Select(x => new SupplyStepDto(x, Open(x)))], events == null ? [] : [.. events[i.Id].Select(Finance.Dto)]));
        }
        return [.. result];
    }

    private static async Task<RiskOutcome> Save(RiskContext<InvoiceSaveCommand> c)
    {
        var cmd = c.Command; var content = cmd.Content; var errors = FinancePolicy.Validate(cmd.Kind, content, out var priced); if (errors.Count > 0) return FinancePolicy.HasPrecisionError(errors) ? RiskOutcome.Invalid(errors, 422, FinancePolicy.PrecisionCode) : RiskOutcome.Invalid(errors);
        var id = c.RouteId!.Value; Invoice row; InvoiceLine[] before = [];
        if (cmd.ExpectedVersion != 0)
        {
            var (found, failure) = await Finance.Tracked<Invoice, InvoiceSaveCommand>(c, cmd.ExpectedVersion); if (failure != null) return failure; row = found!;
            if (row.Kind != cmd.Kind) return RiskOutcome.Fail(400, "invalid_request");
            if (row.State != FinancePolicy.Draft) return SupplyAccess.Refuse("invalid_state");
            before = await c.Db.InvoiceLines.Where(l => l.InvoiceId == id).ToArrayAsync(c.Ct); row.Revision++;
        }
        else
        {
            if (await c.Db.Invoices.AnyAsync(i => i.Id == id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
            row = new() { TenantId = c.Actor.TenantId, Id = id, Kind = cmd.Kind, VesselId = c.Vessel, CreatedBy = c.Actor.Id, Number = (await c.Db.Invoices.Where(i => i.Kind == cmd.Kind).MaxAsync(i => (long?)i.Number, c.Ct) ?? 0) + 1 };
            c.Db.Invoices.Add(row);
        }
        var refusal = await Links(c.Db, row, content, c.Ct); if (refusal != null) return refusal;
        var next = content.Lines.Select((l, n) => new InvoiceLine { TenantId = row.TenantId, InvoiceId = id, LineNo = n + 1, Description = l.Description, Quantity = priced[n].Quantity, UnitPrice = priced[n].UnitPrice, TaxAmount = priced[n].Tax, Amount = priced[n].Amount, OrderLineNo = l.OrderLineNo }).ToArray();
        (row.SupplierId, row.OrderId, row.Counterparty, row.ExternalNumber, row.IssuedOn, row.DueOn, row.Currency, row.CostCentre, row.Category, row.Notes) =
            (content.SupplierId, content.OrderId, content.Counterparty, content.ExternalNumber, content.IssuedOn, content.DueOn, content.Currency, content.CostCentre, content.Category, content.Notes);
        (row.Total, row.TaxTotal, row.SavedAt, row.AuthorsJson) = (next.Sum(l => l.Amount + l.TaxAmount), next.Sum(l => l.TaxAmount), c.Now, RiskCommands.WithAuthor(row.AuthorsJson, c.Actor.Id));
        Purchasing.Replace(c.Db, before, next, l => l.LineNo);
        return await Finance.Commit(c, row, cmd.ExpectedVersion == 0 ? "CREATE" : "EDIT", null, Content(row, next));
    }
    // The supplier, the order and its lines, and a supplier invoice number that is recorded once.
    internal static async Task<RiskOutcome?> Links(PoseidonDbContext db, Invoice row, InvoiceContent content, CancellationToken ct)
    {
        if (content.SupplierId is { } supplier)
        {
            var s = await db.Suppliers.AsNoTracking().SingleOrDefaultAsync(x => x.Id == supplier, ct);
            if (s == null) return RiskOutcome.Invalid(new() { ["supplierId"] = ["linked_resource_unavailable"] }, 422, "linked_resource_unavailable");
            if (s.Status != SupplierPolicy.Active && row.SupplierId != supplier) return SupplyAccess.Refuse("supplier_inactive");
        }
        if (content.OrderId is { } orderId)
        {
            var order = await db.PurchaseOrders.AsNoTracking().SingleOrDefaultAsync(o => o.Id == orderId && o.VesselId == row.VesselId, ct);
            if (order == null || order.SupplierId != content.SupplierId) return RiskOutcome.Invalid(new() { ["orderId"] = ["linked_resource_unavailable"] }, 422, "linked_resource_unavailable");
            if (!Invoiceable.Contains(order.State)) return SupplyAccess.Refuse("order_not_invoiceable");
            var known = await db.PurchaseOrderLines.AsNoTracking().Where(l => l.OrderId == orderId).Select(l => l.LineNo).ToArrayAsync(ct);
            var unknown = content.Lines.Select((l, n) => (l, n)).Where(x => x.l.OrderLineNo is { } no && !known.Contains(no)).ToArray();
            if (unknown.Length > 0) return RiskOutcome.Invalid(unknown.ToDictionary(x => $"lines[{x.n}].orderLineNo", _ => new[] { "linked_resource_unavailable" }), 422, "linked_resource_unavailable");
        }
        if (row.Kind == FinancePolicy.Purchase && content.SupplierId != null && content.ExternalNumber != null &&
            await db.Invoices.AnyAsync(i => i.Id != row.Id && i.Kind == FinancePolicy.Purchase && i.SupplierId == content.SupplierId && i.ExternalNumber == content.ExternalNumber && i.State != FinancePolicy.Cancelled && i.State != FinancePolicy.Rejected, ct))
            return RiskOutcome.Invalid(new() { ["externalNumber"] = ["duplicate_invoice"] }, 409, "duplicate_invoice");
        return null;
    }
    private static async Task<RiskOutcome> Step(HttpContext h, RiskContext<FinanceStepCommand> c)
    {
        var cmd = c.Command; var (row, failure) = await Finance.Tracked<Invoice, FinanceStepCommand>(c, cmd.ExpectedVersion); if (failure != null) return failure;
        if (!FinancePolicy.InvoiceActions.Contains(cmd.Action)) return RiskOutcome.Fail(400, "invalid_request");
        if (!May(h, c.Actor, row!.VesselId, cmd.Action, row.State)) return RiskOutcome.Fail(403, "permission_denied");
        var lines = await c.Db.InvoiceLines.AsNoTracking().Where(l => l.InvoiceId == row.Id).OrderBy(l => l.LineNo).ToArrayAsync(c.Ct); var content = Content(row, lines);
        var settings = Finance.Content(await Finance.Settings(c.Db, c.Ct)); var authors = RiskCommands.AuthorIds(row.AuthorsJson);
        var match = cmd.Action == "APPROVE" ? await MatchOf(c.Db, row, lines, settings, c.Ct) : null;
        var person = cmd.Action == "APPROVE" && row.State == FinancePolicy.Submitted ? await Finance.SecondPerson(c.Db, c.Actor.Id, authors, c.Ct) : null;
        var paid = await c.Db.Payments.AnyAsync(p => p.InvoiceId == row.Id, c.Ct);
        var missing = FinancePolicy.Missing(row.Kind, content);
        var step = FinancePolicy.Invoice(row.State, cmd.Action, cmd.Reason, c.Actor.Id, authors, person, missing, match?.State ?? FinancePolicy.NotApplicable, paid);
        if (step.To == null) return SupplyAccess.Refuse(step.Refusal!, step.Refusal == "required_fields_missing" ? missing : null);
        if (cmd.Action == "SUBMIT")
        {
            // The recorder is a recorder; the base amount is pinned with the recorded rate of the issue date, or stays unknown.
            if (row.Kind == FinancePolicy.Purchase && await c.Db.Invoices.AnyAsync(i => i.Id != row.Id && i.Kind == FinancePolicy.Purchase && i.SupplierId == row.SupplierId && i.ExternalNumber == row.ExternalNumber && i.State != FinancePolicy.Cancelled && i.State != FinancePolicy.Rejected, c.Ct))
                return RiskOutcome.Fail(409, "duplicate_invoice");
            row.AuthorsJson = RiskCommands.WithAuthor(row.AuthorsJson, c.Actor.Id);
            (row.BaseCurrency, row.BaseRateId, row.BaseTotal) = (null, null, null);
            if (settings?.BaseCurrency is { } baseCurrency)
            {
                if (baseCurrency == row.Currency) (row.BaseCurrency, row.BaseTotal) = (baseCurrency, row.Total);
                else if (PurchasePolicy.RateFor(row.Currency, baseCurrency, await PurchaseRfqEndpoints.RatesOf(c.Db, [row.Currency, baseCurrency], c.Ct), row.IssuedOn!.Value) is { } rate)
                    (row.BaseCurrency, row.BaseRateId, row.BaseTotal) = (baseCurrency, rate.Id, new Money(row.Total * rate.Rate, baseCurrency).Rounded().Amount);
            }
        }
        if (cmd.Action == "RETURN") (row.BaseCurrency, row.BaseRateId, row.BaseTotal) = (null, null, null);
        if (cmd.Action == "APPROVE") (row.ApprovedBy, row.ApprovedAt, row.ApprovedMatch, row.OverrideReason) = (c.Actor.Id, c.Now, match!.State, match.State == FinancePolicy.Mismatch ? cmd.Reason : null);
        row.State = step.To; row.Revision++; row.SavedAt = c.Now;
        return await Finance.Commit(c, row, cmd.Action, cmd.Reason, match == null ? content : new { content, match = match.State });
    }
    private static async Task<RiskOutcome> Pay(RiskContext<PaymentCommand> c)
    {
        var cmd = c.Command; var (row, failure) = await Finance.Tracked<Invoice, PaymentCommand>(c, cmd.ExpectedVersion); if (failure != null) return failure;
        var paid = await c.Db.Payments.Where(p => p.InvoiceId == row!.Id).ToArrayAsync(c.Ct); var today = DateOnly.FromDateTime(c.Now.UtcDateTime);
        decimal amount;
        if (cmd.ReversesId is { } reverses)
        {
            var original = paid.SingleOrDefault(p => p.Id == reverses && p.ReversesId == null);
            if (original == null || !RiskPolicy.Reason(cmd.Reason) || cmd.Currency != original.Currency || !decimal.TryParse(cmd.Amount, System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out amount) || amount != -original.Amount)
                return RiskOutcome.Fail(400, "invalid_request");
            if (paid.Any(p => p.ReversesId == reverses)) return SupplyAccess.Refuse("payment_already_reversed");
            if (row!.State != FinancePolicy.Approved) return SupplyAccess.Refuse("invoice_not_approved");
            if (!FinancePolicy.PaymentMethods.Contains(cmd.Method) || cmd.PaidOn > today) return RiskOutcome.Fail(400, "invalid_request");
        }
        else
        {
            if (cmd.Reason != null) return RiskOutcome.Fail(400, "invalid_request");
            if (!FinancePolicy.Amount(cmd.Amount, out amount)) return RiskOutcome.Invalid(new() { ["amount"] = ["invalid_amount"] });
            if (FinancePolicy.PaymentRefusal(row!.State, row.Currency, row.Total - paid.Sum(p => p.Amount), cmd.Currency, amount, cmd.PaidOn, today, cmd.Method, cmd.Reference) is { } code)
                return code == "invalid_request" ? RiskOutcome.Fail(400, code) : SupplyAccess.Refuse(code);
        }
        var payment = new Payment { TenantId = row.TenantId, Id = Guid.NewGuid(), InvoiceId = row.Id, VesselId = row.VesselId, Sequence = paid.Length + 1, Amount = new Money(amount, row.Currency).Rounded().Amount, Currency = row.Currency,
            PaidOn = cmd.PaidOn, Method = cmd.Method, Reference = cmd.Reference, ReversesId = cmd.ReversesId, Reason = cmd.Reason, ActorId = c.Actor.Id, RecordedAt = c.Now };
        c.Db.Payments.Add(payment); row.Revision++; row.SavedAt = c.Now;
        return await Finance.Commit(c, row, "PAYMENT", cmd.Reason, new { payment.Id, payment.Sequence, payment.Method, Reversal = payment.ReversesId != null });
    }
}
