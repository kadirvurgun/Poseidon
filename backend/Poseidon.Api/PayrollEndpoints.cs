using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// NP-14 payroll and crew expenses (user decision 15.12.2026). MLC 2006 Std A2.2: a monthly account of the payments due and the amounts paid, with
// the exchange rate used, and allotments the seafarer chooses. No tax or social security is calculated: deductions are applied as entered. Wage data
// needs payroll.read; finance.read or hr.person.read alone never show it. Amounts are plain decimal text beside their ISO currency; a figure that
// is not known is null with the reasons, never zero. Not a legal payroll ledger.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PayrollStepCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Action, string? Reason)
{ public override string ToString() => nameof(PayrollStepCommand); }
// RevisesId with ExpectedVersion 0: a new version of an approved scale.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WageScaleSaveCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] WageScaleContent Content, Guid? RevisesId = null)
{ public override string ToString() => nameof(WageScaleSaveCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PayrollStatementSaveCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] PayrollStatementContent Content)
{ public override string ToString() => nameof(PayrollStatementSaveCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ExpenseClaimSaveCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] ExpenseClaimContent Content)
{ public override string ToString() => nameof(ExpenseClaimSaveCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AllotmentRequestCommand([property: JsonRequired] Guid Id, [property: JsonRequired] AllotmentContent Content)
{ public override string ToString() => nameof(AllotmentRequestCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AllotmentEndCommand([property: JsonRequired] uint ExpectedVersion)
{ public override string ToString() => nameof(AllotmentEndCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AllotmentDecisionCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Decision, string? Reason)
{ public override string ToString() => nameof(AllotmentDecisionCommand); }

public sealed record PayrollEventDto(long Revision, string Action, string State, string? Reason, Guid ActorId, DateTimeOffset SavedAt);
public sealed record WageScaleLineDto(int LineNo, string Rank, string Component, string MonthlyAmount);
public sealed record WageScaleDto(Guid Id, Guid SeriesId, int VersionNo, Guid? VesselId, string? VesselCode, string? VesselName, string Title, string Currency, string? ProRataBasis, string? Notes, string State, string Provenance,
    WageScaleLineDto[] Lines, string[] Missing, long Revision, uint Version, Guid CreatedBy, Guid? ApprovedBy, DateTimeOffset? ApprovedAt, DateTimeOffset SavedAt, bool CanEdit, bool CanRevise, SupplyStepDto[] Steps, PayrollEventDto[] History);
public sealed record WageScalesDto(string SchemaVersion, WageScaleDto[] Items, int Total, int Page, int PageSize, string[] Currencies, string[] Components, string[] Bases, string[] Ranks,
    OperationVesselDto[] Vessels, bool CanWriteShore, bool ShowsShore, string[] Coverage);
// Amount: in the statement currency (null: no recorded rate). Original / OriginalCurrency: what was entered; Rate*: the recorded exchange rate used.
public sealed record PayrollLineDto(int LineNo, string Kind, string Source, string Description, string? Amount, string Original, string OriginalCurrency, Guid? RateId, string? Rate, DateOnly? RateOn, string? RateSource,
    Guid? ContractId, int? Days, Guid? ExpenseClaimId, Guid? AllotmentId);
public sealed record PayrollStatementDto(Guid Id, Guid VesselId, string VesselCode, string VesselName, Guid PersonId, HrPersonLabelDto Person, int Year, int Month, string? Currency, Guid? ScaleId, int? DaysOnBoard, int DaysInMonth,
    string? Gross, string? Earnings, string? Deductions, string? Reimbursed, string? Net, string[] Unknown, string? Notes, string State, PayrollLineDto[] Lines, long Revision, uint Version, Guid CreatedBy, Guid? ApprovedBy,
    DateTimeOffset? ApprovedAt, DateTimeOffset SavedAt, bool CanEdit, SupplyStepDto[] Steps, PayrollEventDto[] History);
public sealed record PayrollStatementsDto(string SchemaVersion, PayrollStatementDto[] Items, int Total, int Page, int PageSize, string[] Kinds, string[] Currencies, OperationVesselDto[] Vessels, string[] Coverage);
public sealed record ExpenseClaimDto(Guid Id, Guid VesselId, string VesselCode, string VesselName, Guid PersonId, HrPersonLabelDto Person, DateOnly SpentOn, string Category, string Description, string Amount, string Currency,
    Guid[] ReceiptFileIds, string State, Guid? SettledStatementId, long Revision, uint Version, Guid CreatedBy, Guid? ApprovedBy, DateTimeOffset? ApprovedAt, DateTimeOffset SavedAt, bool CanEdit, SupplyStepDto[] Steps, PayrollEventDto[] History);
public sealed record ExpenseClaimsDto(string SchemaVersion, ExpenseClaimDto[] Items, int Total, int Page, int PageSize, string[] Categories, string[] Currencies, OperationVesselDto[] Vessels, string[] Coverage);
public sealed record AllotmentDto(Guid Id, Guid PersonId, HrPersonLabelDto Person, string Beneficiary, string Relationship, string PayeeReference, string Amount, string Currency, DateOnly ValidFrom, DateOnly? ValidTo,
    string State, DateTimeOffset RequestedAt, Guid? DecidedBy, DateTimeOffset? DecidedAt, string? DecisionReason, DateTimeOffset? EndedAt, long Revision, uint Version, string? ConfirmRefusal, string? DeclineRefusal, bool CanEnd);
public sealed record AllotmentsDto(string SchemaVersion, AllotmentDto[] Items, int Total, int Page, int PageSize);
public sealed record PayrollChoiceDto(Guid PersonId, HrPersonLabelDto Person, string? Rank);
public sealed record PayrollChoicesDto(string SchemaVersion, PayrollChoiceDto[] Items);
// The seafarer's own monthly accounts (approved ones only), allotment instructions and expense claims.
public sealed record SelfPayrollDto(string SchemaVersion, string LinkState, PayrollStatementDto[] Statements, AllotmentDto[] Allotments, ExpenseClaimDto[] Expenses, string[] Currencies);

internal static class Payroll
{
    internal const string Read = "PayrollRead", Command = "PayrollCommand", SelfRead = "PayrollSelfRead", SelfCommand = "PayrollSelfCommand";
    internal static bool Reads(TrustedActor? a) => SupplyAccess.Has(a, PayrollPolicy.ReadPermission);
    internal static bool On(HttpContext h, TrustedActor a, Guid? vessel, string permission) => Reads(a) && SupplyAccess.On(h, a, vessel, permission);
    internal static bool Aboard(HttpContext h) => h.Request.Query.ContainsKey("vesselId");
    internal static string Money(decimal value) => SupplyAmounts.Text(value);
    internal static DateOnly Today(PoseidonDbContext db) => DateOnly.FromDateTime(db.Clock.GetUtcNow().UtcDateTime);
    internal static PayrollEvent Event(Guid tenant, Guid? vessel, long revision, string state, string action, string? reason, object content, Guid actor, DateTimeOffset now, Guid? scale = null, Guid? statement = null, Guid? claim = null, Guid? allotment = null) => new()
    {
        TenantId = tenant, Id = Guid.NewGuid(), VesselId = vessel, Revision = revision, Action = action, State = state, Reason = reason, ContentJson = SupplyAccess.Json(content), ActorId = actor, SavedAt = now,
        ScaleId = scale, StatementId = statement, ExpenseClaimId = claim, AllotmentId = allotment
    };
    internal static PayrollEventDto Dto(PayrollEvent e) => new(e.Revision, e.Action, e.State, e.Reason, e.ActorId, e.SavedAt);
    // The persons of the account's approved links (ended ones too): a person never prepares or decides about his own pay.
    internal static async Task<Guid[]> PersonsOf(PoseidonDbContext db, Guid account, CancellationToken ct) =>
        await db.HrPersonAccounts.AsNoTracking().Where(l => l.AccountId == account && l.ApprovedBy != null).Select(l => l.PersonId).Distinct().ToArrayAsync(ct);
    internal static async Task<Dictionary<Guid, Vessel>> Vessels(PoseidonDbContext db, IEnumerable<Guid?> ids, CancellationToken ct)
    {
        var list = ids.OfType<Guid>().Distinct().ToArray();
        return await db.Vessels.AsNoTracking().Where(v => list.Contains(v.Id)).ToDictionaryAsync(v => v.Id, ct);
    }
    internal static IQueryable<T> Seen<T>(IQueryable<T> rows, OperationVesselReach reach) where T : class, IPayrollHead
    {
        var ids = reach.Ids; return rows.Where(x => ids.Contains(EF.Property<Guid>(x, "VesselId")));
    }
    internal static async Task<bool> OnVessel(PoseidonDbContext db, Guid person, Guid vessel, CancellationToken ct) => await db.CrewAssignments.AsNoTracking().AnyAsync(a => a.PersonId == person && a.VesselId == vessel, ct);
}

// QA NP-14: crew expense receipts (possibly medical) are private files of their claim, uploaded through
// /api/v1/vessels/{vessel}/payroll-expenses/{claim}/receipts (SecureFileEndpoints). The readers of payroll data open them; file.read alone opens
// none, and an ordinary vessel file can never be attached to a claim. The claimant has no own receipt route (claims are prepared by the office).
internal static class ExpenseReceipts
{
    internal const string Kind = PayrollPolicy.ReceiptKind;
    internal static bool Reads(TrustedActor a) => a.CanRead && Payroll.Reads(a);
    internal static bool Writes(HttpContext h, TrustedActor a, Guid vessel) => Reads(a) && Payroll.On(h, a, vessel, PayrollPolicy.ExpensePermission);
}

// ---- Wage scales: per vessel or for the company; one open and one approved version; another person approves. ---------------------------------
public static class WageScaleEndpoints
{
    public static void MapWageScales(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/payroll/scales").RequireAuthorization("DirectoryRead");
        g.MapGet("", List).WithName("WageScaleList").Produces<WageScalesDto>();
        g.MapGet("/{id:guid}", Detail).WithName("WageScaleRead").Produces<WageScaleDto>();
        void Map<T>(string method, string path, string name, Func<HttpContext, TrustedActor, Guid?, bool> allowed, Func<HttpContext, RiskContext<T>, Task<RiskOutcome>> apply) where T : class =>
            g.MapMethods(path, [method], (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<T>(h, db, name, Payroll.Command, Payroll.Aboard(h), id, null, (a, v) => allowed(h, a, v), _ => id, c => apply(h, c),
                async (d, a, v, key, ct) => (await Describe(h, d, a, [.. await d.WageScales.AsNoTracking().Where(r => r.Id == key && r.VesselId == v).ToArrayAsync(ct)], true, ct)).SingleOrDefault()))
                .WithName(name).Accepts<T>("application/json").Produces<WageScaleDto>().Produces<RiskFailure>(422);
        Map<WageScaleSaveCommand>("PUT", "/{id:guid}", "WageScaleSave", Writes, (_, c) => Save(c));
        Map<PayrollStepCommand>("POST", "/{id:guid}/steps", "WageScaleStep", (h, a, v) => Writes(h, a, v) || Approves(h, a, v), Step);
    }
    private static bool Writes(HttpContext h, TrustedActor a, Guid? vessel) => Payroll.On(h, a, vessel, PayrollPolicy.ScalePermission);
    private static bool Approves(HttpContext h, TrustedActor a, Guid? vessel) => Payroll.On(h, a, vessel, PayrollPolicy.ScaleApprovePermission);
    private static bool May(HttpContext h, TrustedActor a, Guid? vessel, string action, string state) => PayrollPolicy.DecidesOnly(action, state) ? Approves(h, a, vessel) : Writes(h, a, vessel);
    private static IQueryable<WageScale> Seen(HttpContext h, IQueryable<WageScale> rows, TrustedActor a, OperationVesselReach reach)
    {
        var ids = h.Request.Query["shore"] == "true" ? [] : reach.Ids; var shore = reach.Filter == null && SupplyAccess.Shore(a);
        return rows.Where(x => x.VesselId != null && ids.Contains(x.VesselId.Value) || shore && x.VesselId == null);
    }
    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        var (a, reach, page, error) = await SupplyAccess.BeginPage(h, db, Payroll.Read, Payroll.Reads, "shore"); if (error != null) return error; var ct = h.RequestAborted;
        var found = Seen(h, db.WageScales.AsNoTracking(), a!, reach!).Where(s => (page!.State == null || s.State == page.State) && (page.Q == "" || s.Title.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q) ||
            db.Vessels.Any(v => v.Id == s.VesselId && (v.Code.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q) || v.Name.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q)))));
        var rows = await page!.Slice(page.Order(found, new() { ["title"] = s => s.Title, ["savedAt"] = s => s.SavedAt, ["currency"] = s => s.Currency }, "savedAt", true).ThenBy(s => s.Id)).ToArrayAsync(ct);
        return await SupplyAccess.Ok(h, Payroll.Read, new WageScalesDto("payroll-scales.v1", await Describe(h, db, a!, rows, false, ct), await found.CountAsync(ct), page.Page, page.Size, IsoCurrency.Codes,
            PayrollPolicy.Components, PayrollPolicy.ProRataBases, await Ranks(db, ct), OperationVesselList.Describe(reach!.Scoped, v => Writes(h, a!, v)), Writes(h, a!, null), SupplyAccess.Shore(a!), reach.Coverage));
    }
    // The ranks the crew positions of the company use; a scale line names one of them (a free code is accepted too).
    private static async Task<string[]> Ranks(PoseidonDbContext db, CancellationToken ct) =>
        await db.CrewPositions.AsNoTracking().Where(p => p.Rank != null && p.Rank != "").Select(p => p.Rank!).Distinct().OrderBy(r => r).Take(200).ToArrayAsync(ct);
    private static async Task<IResult> Detail(Guid id, HttpContext h, PoseidonDbContext db)
    {
        var (a, reach, error) = await SupplyAccess.Begin(h, db, Payroll.Read, Payroll.Reads); if (error != null) return error;
        var row = await Seen(h, db.WageScales.AsNoTracking(), a!, reach!).SingleOrDefaultAsync(s => s.Id == id, h.RequestAborted); if (row == null) return await RiskCommands.Fail(h, Payroll.Read, 404, "resource_not_found");
        return await SupplyAccess.Ok(h, Payroll.Read, (await Describe(h, db, a!, [row], true, h.RequestAborted))[0], id);
    }
    internal static WageScaleContent Content(WageScale s, IEnumerable<WageScaleLine> lines) =>
        new(s.Title, s.Currency, s.ProRataBasis, s.Notes, [.. lines.OrderBy(l => l.LineNo).Select(l => new WageScaleLineInput(l.Rank, l.Component, Payroll.Money(l.MonthlyAmount)))]);
    private static async Task<WageScaleDto[]> Describe(HttpContext h, PoseidonDbContext db, TrustedActor a, WageScale[] rows, bool history, CancellationToken ct)
    {
        var ids = rows.Select(r => r.Id).ToArray(); var vessels = await Payroll.Vessels(db, rows.Select(r => r.VesselId), ct);
        var lines = (await db.WageScaleLines.AsNoTracking().Where(l => ids.Contains(l.ScaleId)).ToArrayAsync(ct)).ToLookup(l => l.ScaleId);
        var series = rows.Select(r => r.SeriesId).Distinct().ToArray();
        var open = (await db.WageScales.AsNoTracking().Where(s => series.Contains(s.SeriesId) && (s.State == PayrollPolicy.Draft || s.State == PayrollPolicy.Submitted)).Select(s => s.SeriesId).ToArrayAsync(ct)).ToHashSet();
        var events = history ? (await db.PayrollEvents.AsNoTracking().Where(e => e.ScaleId != null && ids.Contains(e.ScaleId.Value)).OrderByDescending(e => e.Revision).Take(200).ToArrayAsync(ct)).ToLookup(e => e.ScaleId!.Value) : null;
        var result = new List<WageScaleDto>();
        foreach (var s in rows)
        {
            var mine = lines[s.Id].OrderBy(l => l.LineNo).ToArray(); var authors = RiskCommands.AuthorIds(s.AuthorsJson); var missing = PayrollPolicy.Missing(Content(s, mine));
            var person = s.State == PayrollPolicy.Submitted ? await Finance.SecondPerson(db, a.Id, authors, ct) : null;
            string? Open(string action) { var refusal = PayrollPolicy.Scale(s.State, action, PurchaseRequisitionEndpoints.Why, a.Id, authors, missing, person, s.Provenance == "SyntheticUnverified").Refusal; return refusal == "invalid_state" ? refusal : !May(h, a, s.VesselId, action, s.State) ? "permission_denied" : refusal; }
            Vessel? v = s.VesselId is { } vid ? vessels.GetValueOrDefault(vid) : null;
            result.Add(new(s.Id, s.SeriesId, s.VersionNo, s.VesselId, v?.Code, v?.Name, s.Title, s.Currency, s.ProRataBasis, s.Notes, s.State, s.Provenance,
                [.. mine.Select(l => new WageScaleLineDto(l.LineNo, l.Rank, l.Component, Payroll.Money(l.MonthlyAmount)))], missing, s.Revision, s.Version, s.CreatedBy, s.ApprovedBy, s.ApprovedAt, s.SavedAt,
                s.State == PayrollPolicy.Draft && Writes(h, a, s.VesselId), s.State == PayrollPolicy.Approved && !open.Contains(s.SeriesId) && Writes(h, a, s.VesselId),
                [.. PayrollPolicy.Actions.Select(x => new SupplyStepDto(x, Open(x)))], events == null ? [] : [.. events[s.Id].Select(Payroll.Dto)]));
        }
        return [.. result];
    }
    private static async Task<RiskOutcome> Commit<T>(RiskContext<T> c, WageScale s, string action, string? reason, object content)
    {
        c.Db.PayrollEvents.Add(Payroll.Event(s.TenantId, s.VesselId, s.Revision, s.State, action, reason, content, c.Actor.Id, c.Now, scale: s.Id)); await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(s.Id, s.Revision);
    }
    private static async Task<RiskOutcome> Save(RiskContext<WageScaleSaveCommand> c)
    {
        var cmd = c.Command; if (PayrollPolicy.Validate(cmd.Content) is { Count: > 0 } errors) return FinancePolicy.HasPrecisionError(errors) ? RiskOutcome.Invalid(errors, 422, FinancePolicy.PrecisionCode) : RiskOutcome.Invalid(errors);
        var id = c.RouteId!.Value; WageScale row; WageScaleLine[] before = [];
        if (cmd.ExpectedVersion != 0)
        {
            row = (await c.Db.WageScales.SingleOrDefaultAsync(s => s.Id == id && s.VesselId == c.Vessel, c.Ct))!;
            if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
            if (row.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
            if (cmd.RevisesId != null) return RiskOutcome.Fail(400, "invalid_request");
            if (row.State != PayrollPolicy.Draft) return SupplyAccess.Refuse("invalid_state");
            before = await c.Db.WageScaleLines.Where(l => l.ScaleId == id).ToArrayAsync(c.Ct); row.Revision++;
        }
        else
        {
            if (await c.Db.WageScales.AnyAsync(s => s.Id == id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
            if (await c.Db.WageScales.AnyAsync(s => s.VesselId == c.Vessel && (s.State == PayrollPolicy.Draft || s.State == PayrollPolicy.Submitted), c.Ct)) return SupplyAccess.Refuse("scale_version_open");
            row = new() { TenantId = c.Actor.TenantId, Id = id, SeriesId = id, VesselId = c.Vessel, CreatedBy = c.Actor.Id };
            if (cmd.RevisesId is { } revises)
            {
                var old = await c.Db.WageScales.AsNoTracking().SingleOrDefaultAsync(s => s.Id == revises && s.VesselId == c.Vessel, c.Ct);
                if (old == null) return RiskOutcome.Fail(422, "linked_resource_unavailable");
                if (old.State != PayrollPolicy.Approved) return SupplyAccess.Refuse("invalid_state");
                row.SeriesId = old.SeriesId; row.VersionNo = await c.Db.WageScales.Where(s => s.SeriesId == old.SeriesId).MaxAsync(s => s.VersionNo, c.Ct) + 1;
            }
            // A vessel (or the company) with an approved scale changes it only as its next version.
            else if (await c.Db.WageScales.AnyAsync(s => s.VesselId == c.Vessel && s.State == PayrollPolicy.Approved, c.Ct)) return SupplyAccess.Refuse("scale_version_open");
            c.Db.WageScales.Add(row);
        }
        var next = cmd.Content.Lines.Select((l, i) => new WageScaleLine { TenantId = row.TenantId, ScaleId = id, LineNo = i + 1, Rank = l.Rank, Component = l.Component,
            MonthlyAmount = FinancePolicy.Amount(l.MonthlyAmount, out var v) ? new Money(v, cmd.Content.Currency).Rounded().Amount : 0 }).ToArray();
        (row.Title, row.Currency, row.ProRataBasis, row.Notes, row.SavedAt, row.Provenance, row.AuthorsJson) = (cmd.Content.Title, cmd.Content.Currency, cmd.Content.ProRataBasis, cmd.Content.Notes, c.Now, "UserDeclaredUnverified", RiskCommands.WithAuthor(row.AuthorsJson, c.Actor.Id));
        Purchasing.Replace(c.Db, before, next, l => l.LineNo);
        return await Commit(c, row, cmd.ExpectedVersion == 0 ? "CREATE" : "EDIT", null, Content(row, next));
    }
    private static async Task<RiskOutcome> Step(HttpContext h, RiskContext<PayrollStepCommand> c)
    {
        var cmd = c.Command; var row = await c.Db.WageScales.SingleOrDefaultAsync(s => s.Id == c.RouteId && s.VesselId == c.Vessel, c.Ct);
        if (row == null) return RiskOutcome.Fail(404, "resource_not_found"); if (row.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (!PayrollPolicy.Actions.Contains(cmd.Action)) return RiskOutcome.Fail(400, "invalid_request");
        if (!May(h, c.Actor, row.VesselId, cmd.Action, row.State)) return RiskOutcome.Fail(403, "permission_denied");
        var lines = await c.Db.WageScaleLines.AsNoTracking().Where(l => l.ScaleId == row.Id).OrderBy(l => l.LineNo).ToArrayAsync(c.Ct); var authors = RiskCommands.AuthorIds(row.AuthorsJson);
        var person = cmd.Action == "APPROVE" && row.State == PayrollPolicy.Submitted ? await Finance.SecondPerson(c.Db, c.Actor.Id, authors, c.Ct) : null;
        var step = PayrollPolicy.Scale(row.State, cmd.Action, cmd.Reason, c.Actor.Id, authors, PayrollPolicy.Missing(Content(row, lines)), person, row.Provenance == "SyntheticUnverified");
        if (step.To == null) return SupplyAccess.Refuse(step.Refusal!);
        if (cmd.Action == "APPROVE" && await c.Db.WageScales.SingleOrDefaultAsync(s => s.Id != row.Id && s.VesselId == row.VesselId && s.State == PayrollPolicy.Approved, c.Ct) is { } old)
        {
            // One approved version: the one this replaces leaves first. Statements keep the version they were computed from.
            old.State = PayrollPolicy.Superseded; old.Revision++; old.SavedAt = c.Now;
            c.Db.PayrollEvents.Add(Payroll.Event(old.TenantId, old.VesselId, old.Revision, old.State, "APPROVE", cmd.Reason, new { SupersededBy = row.Id }, c.Actor.Id, c.Now, scale: old.Id)); await c.Db.SaveChangesAsync(c.Ct);
        }
        row.State = step.To; row.Revision++; row.SavedAt = c.Now;
        if (cmd.Action == "SUBMIT") row.AuthorsJson = RiskCommands.WithAuthor(row.AuthorsJson, c.Actor.Id);
        if (cmd.Action == "APPROVE") (row.ApprovedBy, row.ApprovedAt) = (c.Actor.Id, c.Now);
        return await Commit(c, row, cmd.Action, cmd.Reason, Content(row, lines));
    }
}

// ---- Monthly accounts (MLC Std A2.2.2) ----------------------------------------------------------------------------------------------------
public static class PayrollStatementEndpoints
{
    public static void MapPayrollStatements(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/payroll/statements").RequireAuthorization("DirectoryRead");
        g.MapGet("", List).WithName("PayrollStatementList").Produces<PayrollStatementsDto>();
        g.MapGet("/{id:guid}", Detail).WithName("PayrollStatementRead").Produces<PayrollStatementDto>();
        app.MapGet("/api/v1/payroll/persons", Persons).RequireAuthorization("DirectoryRead").WithName("PayrollPersonChoices").Produces<PayrollChoicesDto>();
        void Map<T>(string method, string path, string name, Func<HttpContext, TrustedActor, Guid?, bool> allowed, Func<HttpContext, RiskContext<T>, Task<RiskOutcome>> apply) where T : class =>
            g.MapMethods(path, [method], (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<T>(h, db, name, Payroll.Command, true, id, null, (a, v) => allowed(h, a, v), _ => id, c => apply(h, c),
                async (d, a, v, key, ct) => (await Describe(h, d, a, [.. await d.PayrollStatements.AsNoTracking().Where(r => r.Id == key && r.VesselId == v).ToArrayAsync(ct)], true, false, ct)).SingleOrDefault()))
                .WithName(name).Accepts<T>("application/json").Produces<PayrollStatementDto>().Produces<RiskFailure>(422);
        Map<PayrollStatementSaveCommand>("PUT", "/{id:guid}", "PayrollStatementSave", Writes, Save);
        Map<PayrollStepCommand>("POST", "/{id:guid}/steps", "PayrollStatementStep", (h, a, v) => Writes(h, a, v) || Approves(h, a, v), Step);
    }
    private static bool Writes(HttpContext h, TrustedActor a, Guid? vessel) => vessel != null && Payroll.On(h, a, vessel, PayrollPolicy.StatementPermission);
    private static bool Approves(HttpContext h, TrustedActor a, Guid? vessel) => vessel != null && Payroll.On(h, a, vessel, PayrollPolicy.StatementApprovePermission);
    private static bool May(HttpContext h, TrustedActor a, Guid? vessel, string action, string state) => PayrollPolicy.DecidesOnly(action, state) ? Approves(h, a, vessel) : Writes(h, a, vessel);

    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        var (a, reach, page, error) = await SupplyAccess.BeginPage(h, db, Payroll.Read, Payroll.Reads, "year", "month"); if (error != null) return error; var ct = h.RequestAborted;
        int? Number(string key, int min, int max) => int.TryParse(h.Request.Query[key], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) && n >= min && n <= max ? n : null;
        var (year, month) = (Number("year", PayrollPolicy.MinYear, PayrollPolicy.MaxYear), Number("month", 1, 12));
        if (h.Request.Query.ContainsKey("year") && year == null || h.Request.Query.ContainsKey("month") && month == null || page!.Q != "") return await RiskCommands.Fail(h, Payroll.Read, 400, "invalid_query");
        var found = Payroll.Seen(db.PayrollStatements.AsNoTracking(), reach!).Where(s => (page.State == null || s.State == page.State) && (year == null || s.Year == year) && (month == null || s.Month == month));
        var rows = await page.Slice(page.Order(found, new() { ["period"] = s => s.Year * 100 + s.Month, ["savedAt"] = s => s.SavedAt, ["state"] = s => s.State }, "period", true).ThenBy(s => s.Id)).ToArrayAsync(ct);
        return await SupplyAccess.Ok(h, Payroll.Read, new PayrollStatementsDto("payroll-statements.v1", await Describe(h, db, a!, rows, false, false, ct), await found.CountAsync(ct), page.Page, page.Size,
            PayrollPolicy.ManualKinds, IsoCurrency.Codes, OperationVesselList.Describe(reach!.Scoped, v => Writes(h, a!, v)), reach.Coverage));
    }
    private static async Task<IResult> Detail(Guid id, HttpContext h, PoseidonDbContext db)
    {
        var (a, reach, error) = await SupplyAccess.Begin(h, db, Payroll.Read, Payroll.Reads); if (error != null) return error;
        var row = await Payroll.Seen(db.PayrollStatements.AsNoTracking(), reach!).SingleOrDefaultAsync(s => s.Id == id, h.RequestAborted); if (row == null) return await RiskCommands.Fail(h, Payroll.Read, 404, "resource_not_found");
        return await SupplyAccess.Ok(h, Payroll.Read, (await Describe(h, db, a!, [row], true, false, h.RequestAborted))[0], id);
    }
    // The people with a crew assignment on the vessel: the ones a monthly account can be prepared for.
    private static async Task<IResult> Persons(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (!RiskCommands.Query(h, true, out var vessel)) return await RiskCommands.Fail(h, Payroll.Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h); if (!Payroll.Reads(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Payroll.Read, 403, "permission_denied");
        if (!await RiskCommands.Vessels(db, a, vessel).AnyAsync(ct)) return await RiskCommands.Fail(h, Payroll.Read, 404, "resource_not_found");
        var rows = await (from x in db.CrewAssignments.AsNoTracking() join p in db.CrewPositions.AsNoTracking() on x.PositionId equals p.Id into ps from p in ps.DefaultIfEmpty()
                          where x.VesselId == vessel orderby x.From descending select new { x.PersonId, Rank = p == null ? null : p.Rank }).Take(500).ToArrayAsync(ct);
        var people = rows.GroupBy(r => r.PersonId).Select(g => g.First()).Take(200).ToArray(); var names = await CrewPlanningEndpoints.Names(h, db, a, people.Select(p => p.PersonId), ct);
        return await SupplyAccess.Ok(h, Payroll.Read, new PayrollChoicesDto("payroll-persons.v1", [.. people.Where(p => names.ContainsKey(p.PersonId)).Select(p => new PayrollChoiceDto(p.PersonId, names[p.PersonId], p.Rank))]));
    }

    internal static PayrollLineDto Dto(PayrollStatementLine l) => new(l.LineNo, l.Kind, l.Source, l.Description, SupplyAmounts.Text(l.Amount), Payroll.Money(l.Original), l.OriginalCurrency, l.RateId, SupplyAmounts.Text(l.Rate), l.RateOn, l.RateSource,
        l.ContractId, l.Days, l.ExpenseClaimId, l.AllotmentId);
    private static string[] Unknown(PayrollStatement s) => SupplyAccess.Of<string[]>(s.UnknownJson);
    private static PayrollPolicy.Account Stored(PayrollStatement s) => new(s.Earnings, s.Deductions, s.Reimbursed, s.Net, Unknown(s));
    internal static async Task<PayrollStatementDto[]> Describe(HttpContext h, PoseidonDbContext db, TrustedActor a, PayrollStatement[] rows, bool history, bool own, CancellationToken ct)
    {
        var ids = rows.Select(r => r.Id).ToArray(); var vessels = await Payroll.Vessels(db, rows.Select(r => (Guid?)r.VesselId), ct);
        var lines = (await db.PayrollStatementLines.AsNoTracking().Where(l => ids.Contains(l.StatementId)).ToArrayAsync(ct)).ToLookup(l => l.StatementId);
        var names = await CrewPlanningEndpoints.Names(h, db, a, rows.Select(r => r.PersonId), ct);
        var events = history ? (await db.PayrollEvents.AsNoTracking().Where(e => e.StatementId != null && ids.Contains(e.StatementId.Value)).OrderByDescending(e => e.Revision).Take(200).ToArrayAsync(ct)).ToLookup(e => e.StatementId!.Value) : null;
        var mine = own ? [] : await Payroll.PersonsOf(db, a.Id, ct); var result = new List<PayrollStatementDto>();
        foreach (var s in rows)
        {
            var authors = RiskCommands.AuthorIds(s.AuthorsJson); var v = vessels[s.VesselId];
            var person = !own && s.State == PayrollPolicy.Submitted ? await Finance.SecondPerson(db, a.Id, authors, ct) : null;
            string? Open(string action) { var refusal = PayrollPolicy.Statement(s.State, action, PurchaseRequisitionEndpoints.Why, a.Id, authors, Stored(s), false, mine.Contains(s.PersonId), person).Refusal; return refusal == "invalid_state" ? refusal : !May(h, a, s.VesselId, action, s.State) ? "permission_denied" : refusal; }
            result.Add(new(s.Id, s.VesselId, v.Code, v.Name, s.PersonId, names.GetValueOrDefault(s.PersonId) ?? new(s.PersonId, null, "Unavailable"), s.Year, s.Month, s.Currency, s.ScaleId, s.DaysOnBoard, s.DaysInMonth,
                SupplyAmounts.Text(s.Gross), SupplyAmounts.Text(s.Earnings), SupplyAmounts.Text(s.Deductions), SupplyAmounts.Text(s.Reimbursed), SupplyAmounts.Text(s.Net), Unknown(s), s.Notes, s.State,
                [.. lines[s.Id].OrderBy(l => l.LineNo).Select(Dto)], s.Revision, s.Version, s.CreatedBy, s.ApprovedBy, s.ApprovedAt, s.SavedAt, !own && s.State == PayrollPolicy.Draft && Writes(h, a, s.VesselId),
                own ? [] : [.. PayrollPolicy.Actions.Select(x => new SupplyStepDto(x, Open(x)))], events == null ? [] : [.. events[s.Id].Select(Payroll.Dto)]));
        }
        return [.. result];
    }

    // What a monthly account is computed from, read again at every save, submission and approval.
    private sealed record Basis(PayrollPolicy.Gross Gross, PayrollPolicy.AccountLine[] Lines, PayrollPolicy.Account Account, string Fingerprint, Guid? ScaleId, string? Currency);
    private static async Task<(Basis? Basis, RiskOutcome? Failure)> Compute(HttpContext h, PoseidonDbContext db, Guid vessel, PayrollStatementContent c, Guid statement, CancellationToken ct)
    {
        var today = Payroll.Today(db); var first = PayrollPolicy.First(c.Year, c.Month); var last = PayrollPolicy.Last(c.Year, c.Month);
        // The approved scale of the vessel, otherwise the company's.
        var scale = await db.WageScales.AsNoTracking().Where(s => s.State == PayrollPolicy.Approved && (s.VesselId == vessel || s.VesselId == null)).OrderBy(s => s.VesselId == null).FirstOrDefaultAsync(ct);
        var rates = scale == null ? null : await db.WageScaleLines.AsNoTracking().Where(l => l.ScaleId == scale.Id).Select(l => new PayrollPolicy.ScaleRate(l.Rank, l.Component, l.MonthlyAmount)).ToArrayAsync(ct);
        var approvedStates = HrContractPolicy.ApprovedStates;
        var contracts = await db.HrContracts.AsNoTracking().Where(k => k.PersonId == c.PersonId && approvedStates.Contains(k.State) && k.ValidFrom <= last && ((k.EffectiveLastDay ?? k.LastDay) == null || (k.EffectiveLastDay ?? k.LastDay) >= first))
            .Select(k => new PayrollPolicy.ContractSpan(k.Id, k.ValidFrom, k.EffectiveLastDay ?? k.LastDay)).ToArrayAsync(ct);
        var policy = h.RequestServices.GetRequiredService<CrewAssignmentPolicy>(); var effective = policy.EffectiveStatuses;
        var service = await (from x in db.CrewAssignments.AsNoTracking() join p in db.CrewPositions.AsNoTracking() on x.PositionId equals p.Id into ps from p in ps.DefaultIfEmpty()
                             where x.PersonId == c.PersonId && x.VesselId == vessel && x.From != null && x.From <= last && (x.To == null || x.To >= first) && effective.Contains(x.Status)
                             select new PayrollPolicy.ServiceSpan(x.From!.Value, x.To, p == null ? null : p.Rank)).ToArrayAsync(ct);
        var gross = PayrollPolicy.Compute(c.Year, c.Month, today, scale?.Currency, scale?.ProRataBasis, rates, contracts, service, policy.Configured);
        var currency = scale?.Currency;
        var claims = await db.ExpenseClaims.AsNoTracking().Where(x => c.ExpenseClaimIds.Contains(x.Id)).ToArrayAsync(ct);
        if (claims.Length != c.ExpenseClaimIds.Length || claims.Any(x => x.PersonId != c.PersonId || x.VesselId != vessel)) return (null, RiskOutcome.Fail(422, "linked_resource_unavailable"));
        if (claims.Any(x => x.State == PayrollPolicy.Settled && x.SettledStatementId != statement)) return (null, SupplyAccess.Refuse("expense_already_settled"));
        if (claims.Any(x => x.State != PayrollPolicy.Approved && x.SettledStatementId != statement)) return (null, SupplyAccess.Refuse("expense_not_approved"));
        // QA NP-14: an allotment is the person's instruction, deducted once a month whatever number of vessels he served on. The account of the month
        // (any vessel) that already carries it while open or approved keeps it; this one leaves it out. When that account is withdrawn or rejected,
        // this one's basis changes (statement_stale) and saving it again takes the allotment over.
        var elsewhere = await (from l in db.PayrollStatementLines.AsNoTracking() join s in db.PayrollStatements.AsNoTracking() on l.StatementId equals s.Id
                               where l.AllotmentId != null && s.Id != statement && s.PersonId == c.PersonId && s.Year == c.Year && s.Month == c.Month &&
                                     (s.State == PayrollPolicy.Draft || s.State == PayrollPolicy.Submitted || s.State == PayrollPolicy.Approved)
                               select l.AllotmentId!.Value).Distinct().ToArrayAsync(ct);
        var allotments = (await db.Allotments.AsNoTracking().Where(x => x.PersonId == c.PersonId && x.State == PayrollPolicy.Active).ToArrayAsync(ct))
            .Where(x => PayrollPolicy.InForce(x.State, x.ValidFrom, x.ValidTo, c.Year, c.Month) && !elsewhere.Contains(x.Id)).OrderBy(x => x.ValidFrom).ThenBy(x => x.Id).ToArray();
        var on = last < today ? last : today; var target = currency ?? "";
        var recorded = await PurchaseRfqEndpoints.RatesOf(db, c.Lines.Select(l => l.Currency).Concat(claims.Select(x => x.Currency)).Concat(allotments.Select(x => x.Currency)).Append(target).Where(IsoCurrency.IsCode), ct);
        var lines = new List<PayrollPolicy.AccountLine>();
        foreach (var l in c.Lines) lines.Add(PayrollPolicy.Convert(l.Kind, PayrollPolicy.Manual, l.Description, FinancePolicy.Amount(l.Amount, out var a) ? a : 0, l.Currency, target, recorded, on, null));
        foreach (var x in allotments) lines.Add(PayrollPolicy.Convert(PayrollPolicy.Allotment, PayrollPolicy.FromAllotment, x.Beneficiary, x.Amount, x.Currency, target, recorded, on, x.Id));
        foreach (var x in claims.OrderBy(x => x.SpentOn).ThenBy(x => x.Id)) lines.Add(PayrollPolicy.Convert(PayrollPolicy.Expense, PayrollPolicy.FromExpense, x.Description, x.Amount, x.Currency, target, recorded, x.SpentOn, x.Id));
        // Without a scale there is no statement currency: every entered line is unknown in it, which the gross already says.
        if (currency == null) lines = [.. lines.Select(l => l with { Amount = null, Rate = null })];
        var account = PayrollPolicy.Totals(gross, lines);
        if (currency == null) account = account with { Unknown = [.. account.Unknown.Where(u => u != PayrollPolicy.NoRate)] };
        return (new(gross, [.. lines], account, PayrollPolicy.Fingerprint(gross, lines, scale?.Id), scale?.Id, currency), null);
    }
    private static PayrollStatementLine[] Rows(Guid tenant, Guid statement, Basis b, Dictionary<Guid, string> rateSources)
    {
        var rows = new List<PayrollStatementLine>();
        foreach (var e in b.Gross.Lines) rows.Add(new() { TenantId = tenant, StatementId = statement, LineNo = rows.Count + 1, Kind = e.Component, Source = PayrollPolicy.FromScale, Description = e.Rank, Amount = e.Amount, Original = e.Monthly,
            OriginalCurrency = b.Currency!, ContractId = e.ContractId, Days = e.Days });
        foreach (var l in b.Lines) rows.Add(new() { TenantId = tenant, StatementId = statement, LineNo = rows.Count + 1, Kind = l.Kind, Source = l.Source, Description = l.Description, Amount = l.Amount, Original = l.Original, OriginalCurrency = l.OriginalCurrency,
            RateId = l.Rate?.Id, Rate = l.Rate?.Rate, RateOn = l.Rate?.RateOn, RateSource = l.Rate == null ? null : rateSources.GetValueOrDefault(l.Rate.Id, "-"),
            ExpenseClaimId = l.Source == PayrollPolicy.FromExpense ? l.ReferenceId : null, AllotmentId = l.Source == PayrollPolicy.FromAllotment ? l.ReferenceId : null });
        return [.. rows];
    }
    private static async Task<RiskOutcome> Save(HttpContext h, RiskContext<PayrollStatementSaveCommand> c)
    {
        var cmd = c.Command; if (PayrollPolicy.Validate(cmd.Content) is { Count: > 0 } errors) return FinancePolicy.HasPrecisionError(errors) ? RiskOutcome.Invalid(errors, 422, FinancePolicy.PrecisionCode) : RiskOutcome.Invalid(errors);
        var id = c.RouteId!.Value; var vessel = c.Vessel!.Value; var content = cmd.Content;
        // A person never prepares his own pay.
        if ((await Payroll.PersonsOf(c.Db, c.Actor.Id, c.Ct)).Contains(content.PersonId)) return RiskOutcome.Fail(403, "separation_of_duties");
        if (!await Payroll.OnVessel(c.Db, content.PersonId, vessel, c.Ct)) return RiskOutcome.Fail(422, "linked_resource_unavailable");
        PayrollStatement row; PayrollStatementLine[] before = [];
        if (cmd.ExpectedVersion != 0)
        {
            var found = await c.Db.PayrollStatements.SingleOrDefaultAsync(s => s.Id == id && s.VesselId == vessel, c.Ct);
            if (found == null) return RiskOutcome.Fail(404, "resource_not_found"); if (found.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
            if (found.State != PayrollPolicy.Draft) return SupplyAccess.Refuse("invalid_state");
            if (found.PersonId != content.PersonId) return RiskOutcome.Invalid(new() { ["personId"] = ["fixed_by_record"] }, 422, "invalid_request");
            row = found; before = await c.Db.PayrollStatementLines.Where(l => l.StatementId == id).ToArrayAsync(c.Ct); row.Revision++;
        }
        else
        {
            if (await c.Db.PayrollStatements.AnyAsync(s => s.Id == id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
            if (await c.Db.PayrollStatements.AnyAsync(s => s.PersonId == content.PersonId && s.VesselId == vessel && s.Year == content.Year && s.Month == content.Month && (s.State == PayrollPolicy.Draft || s.State == PayrollPolicy.Submitted || s.State == PayrollPolicy.Approved), c.Ct))
                return SupplyAccess.Refuse("statement_exists");
            row = new() { TenantId = c.Actor.TenantId, Id = id, VesselId = vessel, PersonId = content.PersonId, CreatedBy = c.Actor.Id }; c.Db.PayrollStatements.Add(row);
        }
        if (row.Year != content.Year || row.Month != content.Month)
        {
            if (cmd.ExpectedVersion != 0 && await c.Db.PayrollStatements.AnyAsync(s => s.Id != id && s.PersonId == content.PersonId && s.VesselId == vessel && s.Year == content.Year && s.Month == content.Month && (s.State == PayrollPolicy.Draft || s.State == PayrollPolicy.Submitted || s.State == PayrollPolicy.Approved), c.Ct))
                return SupplyAccess.Refuse("statement_exists");
        }
        var (basis, failure) = await Compute(h, c.Db, vessel, content, id, c.Ct); if (failure != null) return failure;
        var b = basis!; var sources = await RateSources(c.Db, b, c.Ct);
        (row.Year, row.Month, row.Notes, row.Currency, row.ScaleId, row.DaysOnBoard, row.DaysInMonth, row.Gross, row.Earnings, row.Deductions, row.Reimbursed, row.Net, row.UnknownJson, row.Fingerprint, row.SavedAt, row.AuthorsJson) =
            (content.Year, content.Month, content.Notes, b.Currency, b.ScaleId, b.Gross.DaysOnBoard, b.Gross.DaysInMonth, b.Gross.Amount, b.Account.Earnings, b.Account.Deductions, b.Account.Reimbursed, b.Account.Net,
             SupplyAccess.Json(b.Account.Unknown), b.Fingerprint, c.Now, RiskCommands.WithAuthor(row.AuthorsJson, c.Actor.Id));
        Purchasing.Replace(c.Db, before, Rows(row.TenantId, id, b, sources), l => l.LineNo);
        c.Db.PayrollEvents.Add(Payroll.Event(row.TenantId, row.VesselId, row.Revision, row.State, cmd.ExpectedVersion == 0 ? "CREATE" : "EDIT", null, content, c.Actor.Id, c.Now, statement: row.Id));
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(row.Id, row.Revision);
    }
    private static async Task<Dictionary<Guid, string>> RateSources(PoseidonDbContext db, Basis b, CancellationToken ct)
    {
        var ids = b.Lines.Where(l => l.Rate != null).Select(l => l.Rate!.Id).Distinct().ToArray();
        return await db.ExchangeRates.AsNoTracking().Where(r => ids.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Source, ct);
    }
    private static async Task<RiskOutcome> Step(HttpContext h, RiskContext<PayrollStepCommand> c)
    {
        var cmd = c.Command; var row = await c.Db.PayrollStatements.SingleOrDefaultAsync(s => s.Id == c.RouteId && s.VesselId == c.Vessel, c.Ct);
        if (row == null) return RiskOutcome.Fail(404, "resource_not_found"); if (row.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (!PayrollPolicy.Actions.Contains(cmd.Action)) return RiskOutcome.Fail(400, "invalid_request");
        if (!May(h, c.Actor, row.VesselId, cmd.Action, row.State)) return RiskOutcome.Fail(403, "permission_denied");
        var lines = await c.Db.PayrollStatementLines.AsNoTracking().Where(l => l.StatementId == row.Id).OrderBy(l => l.LineNo).ToArrayAsync(c.Ct); var authors = RiskCommands.AuthorIds(row.AuthorsJson);
        var claims = lines.Where(l => l.ExpenseClaimId != null).Select(l => l.ExpenseClaimId!.Value).ToArray();
        var content = new PayrollStatementContent(row.PersonId, row.Year, row.Month, row.Notes, [.. lines.Where(l => l.Source == PayrollPolicy.Manual).Select(l => new PayrollLineInput(l.Kind, l.Description, Payroll.Money(l.Original), l.OriginalCurrency))], claims);
        // The account is read again from its sources: what is submitted or approved is what they give now.
        var stale = false; var account = Stored(row);
        if (cmd.Action is "SUBMIT" or "APPROVE" && row.State is PayrollPolicy.Draft or PayrollPolicy.Submitted)
        {
            var (basis, failure) = await Compute(h, c.Db, row.VesselId, content, row.Id, c.Ct);
            if (failure != null) return failure;
            stale = basis!.Fingerprint != row.Fingerprint; account = basis.Account;
        }
        var own = (await Payroll.PersonsOf(c.Db, c.Actor.Id, c.Ct)).Contains(row.PersonId);
        var person = cmd.Action == "APPROVE" && row.State == PayrollPolicy.Submitted ? await Finance.SecondPerson(c.Db, c.Actor.Id, authors, c.Ct) : null;
        var step = PayrollPolicy.Statement(row.State, cmd.Action, cmd.Reason, c.Actor.Id, authors, account, stale, own, person);
        if (step.To == null) return SupplyAccess.Refuse(step.Refusal!);
        if (cmd.Action == "WITHDRAW" && row.State == PayrollPolicy.Approved)
        {
            // QA NP-14: a withdrawn account pays nothing back; the claims it settled are released (audited) so that a later account settles them.
            foreach (var claim in await c.Db.ExpenseClaims.Where(x => x.SettledStatementId == row.Id && x.State == PayrollPolicy.Settled).ToArrayAsync(c.Ct))
            {
                (claim.State, claim.SettledStatementId, claim.SavedAt) = (PayrollPolicy.Approved, null, c.Now); claim.Revision++;
                c.Db.PayrollEvents.Add(Payroll.Event(claim.TenantId, claim.VesselId, claim.Revision, claim.State, "RELEASE", cmd.Reason, new { Statement = row.Id }, c.Actor.Id, c.Now, claim: claim.Id));
            }
        }
        if (cmd.Action == "APPROVE")
        {
            // Every expense claim it pays back is settled with it, once.
            foreach (var claim in await c.Db.ExpenseClaims.Where(x => claims.Contains(x.Id)).ToArrayAsync(c.Ct))
            {
                if (claim.State != PayrollPolicy.Approved) return SupplyAccess.Refuse("expense_already_settled");
                (claim.State, claim.SettledStatementId, claim.SavedAt) = (PayrollPolicy.Settled, row.Id, c.Now); claim.Revision++;
                c.Db.PayrollEvents.Add(Payroll.Event(claim.TenantId, claim.VesselId, claim.Revision, claim.State, "SETTLE", null, new { Statement = row.Id }, c.Actor.Id, c.Now, claim: claim.Id));
            }
        }
        row.State = step.To; row.Revision++; row.SavedAt = c.Now;
        if (cmd.Action == "SUBMIT") row.AuthorsJson = RiskCommands.WithAuthor(row.AuthorsJson, c.Actor.Id);
        if (cmd.Action == "APPROVE") (row.ApprovedBy, row.ApprovedAt) = (c.Actor.Id, c.Now);
        c.Db.PayrollEvents.Add(Payroll.Event(row.TenantId, row.VesselId, row.Revision, row.State, cmd.Action, cmd.Reason, content, c.Actor.Id, c.Now, statement: row.Id));
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(row.Id, row.Revision);
    }
}

// ---- Crew expense claims ------------------------------------------------------------------------------------------------------------------
public static class ExpenseClaimEndpoints
{
    public static void MapExpenseClaims(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/payroll/expenses").RequireAuthorization("DirectoryRead");
        g.MapGet("", List).WithName("ExpenseClaimList").Produces<ExpenseClaimsDto>();
        g.MapGet("/{id:guid}", Detail).WithName("ExpenseClaimRead").Produces<ExpenseClaimDto>();
        void Map<T>(string method, string path, string name, Func<HttpContext, TrustedActor, Guid?, bool> allowed, Func<HttpContext, RiskContext<T>, Task<RiskOutcome>> apply) where T : class =>
            g.MapMethods(path, [method], (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<T>(h, db, name, Payroll.Command, true, id, null, (a, v) => allowed(h, a, v), _ => id, c => apply(h, c),
                async (d, a, v, key, ct) => (await Describe(h, d, a, [.. await d.ExpenseClaims.AsNoTracking().Where(r => r.Id == key && r.VesselId == v).ToArrayAsync(ct)], true, false, ct)).SingleOrDefault()))
                .WithName(name).Accepts<T>("application/json").Produces<ExpenseClaimDto>().Produces<RiskFailure>(422);
        Map<ExpenseClaimSaveCommand>("PUT", "/{id:guid}", "ExpenseClaimSave", Writes, (_, c) => Save(c));
        Map<PayrollStepCommand>("POST", "/{id:guid}/steps", "ExpenseClaimStep", (h, a, v) => Writes(h, a, v) || Approves(h, a, v), Step);
    }
    private static bool Writes(HttpContext h, TrustedActor a, Guid? vessel) => vessel != null && Payroll.On(h, a, vessel, PayrollPolicy.ExpensePermission);
    private static bool Approves(HttpContext h, TrustedActor a, Guid? vessel) => vessel != null && Payroll.On(h, a, vessel, PayrollPolicy.ExpenseApprovePermission);
    private static bool May(HttpContext h, TrustedActor a, Guid? vessel, string action, string state) => PayrollPolicy.DecidesOnly(action, state) ? Approves(h, a, vessel) : Writes(h, a, vessel);
    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        var (a, reach, page, error) = await SupplyAccess.BeginPage(h, db, Payroll.Read, Payroll.Reads); if (error != null) return error; var ct = h.RequestAborted;
        var found = Payroll.Seen(db.ExpenseClaims.AsNoTracking(), reach!).Where(x => (page!.State == null || x.State == page.State) && (page.Q == "" || x.Description.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q)));
        var rows = await page!.Slice(page.Order(found, new() { ["spentOn"] = x => x.SpentOn, ["savedAt"] = x => x.SavedAt, ["category"] = x => x.Category, ["amount"] = x => x.Amount }, "savedAt", true).ThenBy(x => x.Id)).ToArrayAsync(ct);
        return await SupplyAccess.Ok(h, Payroll.Read, new ExpenseClaimsDto("payroll-expenses.v1", await Describe(h, db, a!, rows, false, false, ct), await found.CountAsync(ct), page.Page, page.Size,
            PayrollPolicy.ExpenseCategories, IsoCurrency.Codes, OperationVesselList.Describe(reach!.Scoped, v => Writes(h, a!, v)), reach.Coverage));
    }
    private static async Task<IResult> Detail(Guid id, HttpContext h, PoseidonDbContext db)
    {
        var (a, reach, error) = await SupplyAccess.Begin(h, db, Payroll.Read, Payroll.Reads); if (error != null) return error;
        var row = await Payroll.Seen(db.ExpenseClaims.AsNoTracking(), reach!).SingleOrDefaultAsync(x => x.Id == id, h.RequestAborted); if (row == null) return await RiskCommands.Fail(h, Payroll.Read, 404, "resource_not_found");
        return await SupplyAccess.Ok(h, Payroll.Read, (await Describe(h, db, a!, [row], true, false, h.RequestAborted))[0], id);
    }
    internal static async Task<ExpenseClaimDto[]> Describe(HttpContext h, PoseidonDbContext db, TrustedActor a, ExpenseClaim[] rows, bool history, bool own, CancellationToken ct)
    {
        var ids = rows.Select(r => r.Id).ToArray(); var vessels = await Payroll.Vessels(db, rows.Select(r => (Guid?)r.VesselId), ct); var names = await CrewPlanningEndpoints.Names(h, db, a, rows.Select(r => r.PersonId), ct);
        var events = history ? (await db.PayrollEvents.AsNoTracking().Where(e => e.ExpenseClaimId != null && ids.Contains(e.ExpenseClaimId.Value)).OrderByDescending(e => e.Revision).Take(200).ToArrayAsync(ct)).ToLookup(e => e.ExpenseClaimId!.Value) : null;
        var mine = own ? [] : await Payroll.PersonsOf(db, a.Id, ct); var result = new List<ExpenseClaimDto>();
        foreach (var x in rows)
        {
            var authors = RiskCommands.AuthorIds(x.AuthorsJson); var receipts = SupplyAccess.Of<Guid[]>(x.ReceiptFileIdsJson); var v = vessels[x.VesselId];
            var person = !own && x.State == PayrollPolicy.Submitted ? await Finance.SecondPerson(db, a.Id, authors, ct) : null;
            string? Open(string action) { var refusal = PayrollPolicy.Claim(x.State, action, PurchaseRequisitionEndpoints.Why, a.Id, authors, receipts.Length, mine.Contains(x.PersonId), person).Refusal; return refusal == "invalid_state" ? refusal : !May(h, a, x.VesselId, action, x.State) ? "permission_denied" : refusal; }
            result.Add(new(x.Id, x.VesselId, v.Code, v.Name, x.PersonId, names.GetValueOrDefault(x.PersonId) ?? new(x.PersonId, null, "Unavailable"), x.SpentOn, x.Category, x.Description, Payroll.Money(x.Amount), x.Currency, receipts, x.State, x.SettledStatementId,
                x.Revision, x.Version, x.CreatedBy, x.ApprovedBy, x.ApprovedAt, x.SavedAt, !own && x.State == PayrollPolicy.Draft && Writes(h, a, x.VesselId),
                own ? [] : [.. PayrollPolicy.Actions.Select(s => new SupplyStepDto(s, Open(s)))], events == null ? [] : [.. events[x.Id].Select(Payroll.Dto)]));
        }
        return [.. result];
    }
    // QA NP-14: a receipt is a private file uploaded for THIS claim through its own receipt upload (ExpenseReceipts), accepted by the scan (clean
    // transport). No ordinary vessel file, document or other claim's receipt can be attached, and nobody with only file.read can open one.
    private static async Task<bool> Receipts(PoseidonDbContext db, Guid vessel, Guid claim, Guid[] ids, CancellationToken ct) =>
        ids.Length == 0 || await db.StoredFiles.AsNoTracking().CountAsync(f => ids.Contains(f.Id) && f.VesselId == vessel &&
            db.FileStages.Any(s => s.Id == f.Id && s.VesselId == vessel && s.ExpenseClaimId == claim && s.PersonalKind == ExpenseReceipts.Kind && s.State == "CleanTransport"), ct) == ids.Length;
    private static async Task<RiskOutcome> Save(RiskContext<ExpenseClaimSaveCommand> c)
    {
        var cmd = c.Command; var content = cmd.Content; var vessel = c.Vessel!.Value; var id = c.RouteId!.Value;
        if (PayrollPolicy.Validate(content, Payroll.Today(c.Db)) is { Count: > 0 } errors) return FinancePolicy.HasPrecisionError(errors) ? RiskOutcome.Invalid(errors, 422, FinancePolicy.PrecisionCode) : RiskOutcome.Invalid(errors);
        if (!await Payroll.OnVessel(c.Db, content.PersonId, vessel, c.Ct)) return RiskOutcome.Fail(422, "linked_resource_unavailable");
        if (!await Receipts(c.Db, vessel, id, content.ReceiptFileIds, c.Ct)) return SupplyAccess.Refuse("receipt_unavailable");
        ExpenseClaim row;
        if (cmd.ExpectedVersion != 0)
        {
            var found = await c.Db.ExpenseClaims.SingleOrDefaultAsync(x => x.Id == id && x.VesselId == vessel, c.Ct);
            if (found == null) return RiskOutcome.Fail(404, "resource_not_found"); if (found.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
            if (found.State != PayrollPolicy.Draft) return SupplyAccess.Refuse("invalid_state");
            if (found.PersonId != content.PersonId) return RiskOutcome.Invalid(new() { ["personId"] = ["fixed_by_record"] }, 422, "invalid_request");
            row = found; row.Revision++;
        }
        else
        {
            if (await c.Db.ExpenseClaims.AnyAsync(x => x.Id == id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
            row = new() { TenantId = c.Actor.TenantId, Id = id, VesselId = vessel, PersonId = content.PersonId, CreatedBy = c.Actor.Id }; c.Db.ExpenseClaims.Add(row);
        }
        FinancePolicy.Amount(content.Amount, out var amount);
        (row.SpentOn, row.Category, row.Description, row.Amount, row.Currency, row.ReceiptFileIdsJson, row.SavedAt, row.AuthorsJson) =
            (content.SpentOn, content.Category, content.Description, amount, content.Currency, SupplyAccess.Json(content.ReceiptFileIds), c.Now, RiskCommands.WithAuthor(row.AuthorsJson, c.Actor.Id));
        c.Db.PayrollEvents.Add(Payroll.Event(row.TenantId, row.VesselId, row.Revision, row.State, cmd.ExpectedVersion == 0 ? "CREATE" : "EDIT", null, content, c.Actor.Id, c.Now, claim: row.Id));
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(row.Id, row.Revision);
    }
    private static async Task<RiskOutcome> Step(HttpContext h, RiskContext<PayrollStepCommand> c)
    {
        var cmd = c.Command; var row = await c.Db.ExpenseClaims.SingleOrDefaultAsync(x => x.Id == c.RouteId && x.VesselId == c.Vessel, c.Ct);
        if (row == null) return RiskOutcome.Fail(404, "resource_not_found"); if (row.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (!PayrollPolicy.Actions.Contains(cmd.Action)) return RiskOutcome.Fail(400, "invalid_request");
        if (!May(h, c.Actor, row.VesselId, cmd.Action, row.State)) return RiskOutcome.Fail(403, "permission_denied");
        var authors = RiskCommands.AuthorIds(row.AuthorsJson); var receipts = SupplyAccess.Of<Guid[]>(row.ReceiptFileIdsJson);
        if (cmd.Action == "SUBMIT" && !await Receipts(c.Db, row.VesselId, row.Id, receipts, c.Ct)) return SupplyAccess.Refuse("receipt_unavailable");
        var own = (await Payroll.PersonsOf(c.Db, c.Actor.Id, c.Ct)).Contains(row.PersonId);
        var person = cmd.Action == "APPROVE" && row.State == PayrollPolicy.Submitted ? await Finance.SecondPerson(c.Db, c.Actor.Id, authors, c.Ct) : null;
        var step = PayrollPolicy.Claim(row.State, cmd.Action, cmd.Reason, c.Actor.Id, authors, receipts.Length, own, person);
        if (step.To == null) return SupplyAccess.Refuse(step.Refusal!);
        row.State = step.To; row.Revision++; row.SavedAt = c.Now;
        if (cmd.Action == "SUBMIT") row.AuthorsJson = RiskCommands.WithAuthor(row.AuthorsJson, c.Actor.Id);
        if (cmd.Action == "APPROVE") (row.ApprovedBy, row.ApprovedAt) = (c.Actor.Id, c.Now);
        c.Db.PayrollEvents.Add(Payroll.Event(row.TenantId, row.VesselId, row.Revision, row.State, cmd.Action, cmd.Reason, new { row.Category, row.Currency }, c.Actor.Id, c.Now, claim: row.Id));
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(row.Id, row.Revision);
    }
}

// ---- Allotments (MLC Std A2.2.3-4) and the seafarer's own pay page ------------------------------------------------------------------------
public static class PayrollSelfServiceEndpoints
{
    public static void MapPayrollSelfService(this IEndpointRouteBuilder app)
    {
        var me = app.MapGroup("/api/v1/me").RequireAuthorization();
        me.MapGet("/payroll", Own).WithName("PayrollSelf").Produces<SelfPayrollDto>();
        me.MapPost("/allotments", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<AllotmentRequestCommand>(h, db, "AllotmentRequest", Payroll.SelfCommand, false, null, null,
                (a, _) => HumanMembership.Is(h, a), c => c.Id, Request, OwnAllotment(h))).WithName("AllotmentRequest").Accepts<AllotmentRequestCommand>("application/json").Produces<AllotmentDto>().Produces<RiskFailure>(422);
        me.MapPost("/allotments/{id:guid}/end", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<AllotmentEndCommand>(h, db, "AllotmentEnd", Payroll.SelfCommand, false, id, null,
                (a, _) => HumanMembership.Is(h, a), _ => id, End, OwnAllotment(h))).WithName("AllotmentEnd").Accepts<AllotmentEndCommand>("application/json").Produces<AllotmentDto>();
        var g = app.MapGroup("/api/v1/payroll/allotments").RequireAuthorization("DirectoryRead");
        g.MapGet("", List).WithName("AllotmentList").Produces<AllotmentsDto>();
        g.MapPost("/{id:guid}/decision", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<AllotmentDecisionCommand>(h, db, "AllotmentDecide", Payroll.Command, false, id, null,
                (a, _) => Manages(h, a), _ => id, Decide, async (d, a, _, key, ct) => (await Describe(h, d, a, [.. await d.Allotments.AsNoTracking().Where(x => x.Id == key).ToArrayAsync(ct)], false, ct)).SingleOrDefault()))
            .WithName("AllotmentDecide").Accepts<AllotmentDecisionCommand>("application/json").Produces<AllotmentDto>().Produces<RiskFailure>(422);
    }
    // The payroll office of the company: allotments are no vessel record.
    private static bool Reads(TrustedActor? a) => Payroll.Reads(a) && SupplyAccess.Shore(a!);
    private static bool Manages(HttpContext h, TrustedActor a) => Reads(a) && SupplyAccess.On(h, a, null, PayrollPolicy.AllotmentPermission);

    private static AllotmentContent Content(Allotment x) => new(x.Beneficiary, x.Relationship, x.PayeeReference, Payroll.Money(x.Amount), x.Currency, x.ValidFrom, x.ValidTo);
    private static async Task<AllotmentDto[]> Describe(HttpContext h, PoseidonDbContext db, TrustedActor a, Allotment[] rows, bool own, CancellationToken ct)
    {
        var names = await CrewPlanningEndpoints.Names(h, db, a, rows.Select(r => r.PersonId), ct); var mine = await Payroll.PersonsOf(db, a.Id, ct);
        var persons = new Dictionary<Guid, string?>();
        if (!own) foreach (var x in rows.Where(x => x.State == PayrollPolicy.Requested)) persons[x.Id] = await Finance.SecondPerson(db, a.Id, [x.AccountId], ct);
        string? Refusal(Allotment x, string decision)
        {
            var code = PayrollPolicy.AllotmentDecision(x.State, decision, PurchaseRequisitionEndpoints.Why);
            return code == "invalid_state" ? code : own || !Manages(h, a) ? "permission_denied" : mine.Contains(x.PersonId) || x.AccountId == a.Id ? "separation_of_duties" : persons.GetValueOrDefault(x.Id) ?? code;
        }
        return [.. rows.Select(x => new AllotmentDto(x.Id, x.PersonId, names.GetValueOrDefault(x.PersonId) ?? new(x.PersonId, null, "Unavailable"), x.Beneficiary, x.Relationship, x.PayeeReference, Payroll.Money(x.Amount), x.Currency,
            x.ValidFrom, x.ValidTo, x.State, x.RequestedAt, x.DecidedBy, x.DecidedAt, x.DecisionReason, x.EndedAt, x.Revision, x.Version, Refusal(x, "CONFIRM"), Refusal(x, "DECLINE"),
            own && PayrollPolicy.AllotmentEnd(x.State) == null))];
    }
    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> OwnAllotment(HttpContext h) => async (db, a, _, id, ct) =>
    {
        var links = await CrewSelfServiceEndpoints.LinksOf(db, a.Id, ct);
        if (links.Own is not { } person) return null;
        return (await Describe(h, db, a, [.. await db.Allotments.AsNoTracking().Where(x => x.Id == id && x.PersonId == person).ToArrayAsync(ct)], true, ct)).SingleOrDefault();
    };
    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (!RiskCommands.Query(h, false, out _, SupplyPage.Keys) || SupplyPage.Read(h.Request.Query) is not { } page || page.Q != "") return await RiskCommands.Fail(h, Payroll.Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h); if (!Reads(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Payroll.Read, 403, "permission_denied");
        var found = db.Allotments.AsNoTracking().Where(x => page.State == null || x.State == page.State);
        var rows = await page.Slice(page.Order(found, new() { ["requestedAt"] = x => x.RequestedAt, ["validFrom"] = x => x.ValidFrom, ["state"] = x => x.State }, "requestedAt", true).ThenBy(x => x.Id)).ToArrayAsync(ct);
        return await SupplyAccess.Ok(h, Payroll.Read, new AllotmentsDto("payroll-allotments.v1", await Describe(h, db, a, rows, false, ct), await found.CountAsync(ct), page.Page, page.Size));
    }
    private static async Task<RiskOutcome> Decide(RiskContext<AllotmentDecisionCommand> c)
    {
        var cmd = c.Command; var row = await c.Db.Allotments.SingleOrDefaultAsync(x => x.Id == c.RouteId, c.Ct);
        if (row == null) return RiskOutcome.Fail(404, "resource_not_found"); if (row.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (PayrollPolicy.AllotmentDecision(row.State, cmd.Decision, cmd.Reason) is { } code) return SupplyAccess.Refuse(code);
        // Nobody confirms an allotment of his own pay.
        if (row.AccountId == c.Actor.Id || (await Payroll.PersonsOf(c.Db, c.Actor.Id, c.Ct)).Contains(row.PersonId)) return RiskOutcome.Fail(403, "separation_of_duties");
        // QA NP-14: the decider is a PERSON (FinanceSecondPerson): an unlinked account, for instance the seafarer's own second account, decides nothing.
        if (await Finance.SecondPerson(c.Db, c.Actor.Id, [row.AccountId], c.Ct) is { } person) return SupplyAccess.Refuse(person);
        (row.State, row.DecidedBy, row.DecidedAt, row.DecisionReason) = (cmd.Decision == "CONFIRM" ? PayrollPolicy.Active : PayrollPolicy.Declined, c.Actor.Id, c.Now, cmd.Reason); row.Revision++;
        c.Db.PayrollEvents.Add(Payroll.Event(row.TenantId, null, row.Revision, row.State, cmd.Decision, cmd.Reason, Content(row), c.Actor.Id, c.Now, allotment: row.Id));
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(row.Id, row.Revision);
    }
    private static async Task<RiskOutcome> Request(RiskContext<AllotmentRequestCommand> c)
    {
        var cmd = c.Command; var links = await CrewSelfServiceEndpoints.LinksOf(c.Db, c.Actor.Id, c.Ct);
        if (links.Own is not { } person) return RiskOutcome.Fail(403, "permission_denied");
        if (cmd.Id == Guid.Empty) return RiskOutcome.Fail(400, "invalid_request");
        if (PayrollPolicy.Validate(cmd.Content) is { Count: > 0 } errors) return FinancePolicy.HasPrecisionError(errors) ? RiskOutcome.Invalid(errors, 422, FinancePolicy.PrecisionCode) : RiskOutcome.Invalid(errors);
        if (await c.Db.Allotments.AnyAsync(x => x.Id == cmd.Id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        FinancePolicy.Amount(cmd.Content.Amount, out var amount); var x = cmd.Content;
        c.Db.Allotments.Add(new() { TenantId = c.Actor.TenantId, Id = cmd.Id, PersonId = person, AccountId = c.Actor.Id, Beneficiary = x.Beneficiary, Relationship = x.Relationship, PayeeReference = x.PayeeReference,
            Amount = amount, Currency = x.Currency, ValidFrom = x.ValidFrom, ValidTo = x.ValidTo, RequestedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct);
        c.Db.PayrollEvents.Add(Payroll.Event(c.Actor.TenantId, null, 1, PayrollPolicy.Requested, "REQUEST", null, new { x.Currency }, c.Actor.Id, c.Now, allotment: cmd.Id));
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(cmd.Id, 1);
    }
    private static async Task<RiskOutcome> End(RiskContext<AllotmentEndCommand> c)
    {
        var links = await CrewSelfServiceEndpoints.LinksOf(c.Db, c.Actor.Id, c.Ct);
        // Another person's instruction is not found: nothing is said about it.
        var row = links.Own is { } person ? await c.Db.Allotments.SingleOrDefaultAsync(x => x.Id == c.RouteId && x.PersonId == person, c.Ct) : null;
        if (row == null) return RiskOutcome.Fail(404, "resource_not_found"); if (row.Version != c.Command.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (PayrollPolicy.AllotmentEnd(row.State) is { } code) return SupplyAccess.Refuse(code);
        (row.State, row.EndedAt) = (PayrollPolicy.Ended, c.Now); row.Revision++;
        c.Db.PayrollEvents.Add(Payroll.Event(row.TenantId, null, row.Revision, row.State, "END", null, new { row.Currency }, c.Actor.Id, c.Now, allotment: row.Id));
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(row.Id, row.Revision);
    }
    // The own pay page: approved monthly accounts, allotment instructions and submitted claims of the person behind the account (approved active link).
    private static async Task<IResult> Own(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (h.Request.Query.Count != 0) return await RiskCommands.Fail(h, Payroll.SelfRead, 400, "invalid_query");
        var a = RiskCommands.Actor(h); if (a == null || db.TenantId != a.TenantId) return await RiskCommands.Fail(h, Payroll.SelfRead, 403, "permission_denied");
        var links = await CrewSelfServiceEndpoints.LinksOf(db, a.Id, ct); var state = CrewSelfServicePolicy.LinkState(links.Active);
        if (links.Own is not { } person) { await RiskCommands.Audit(h, Payroll.SelfRead, "Success"); return Results.Json(new SelfPayrollDto("my-payroll.v1", state, [], [], [], IsoCurrency.Codes), RiskCommands.Json); }
        var statements = await db.PayrollStatements.AsNoTracking().Where(s => s.PersonId == person && s.State == PayrollPolicy.Approved).OrderByDescending(s => s.Year).ThenByDescending(s => s.Month).Take(36).ToArrayAsync(ct);
        var allotments = await db.Allotments.AsNoTracking().Where(x => x.PersonId == person).OrderByDescending(x => x.RequestedAt).Take(50).ToArrayAsync(ct);
        var claims = await db.ExpenseClaims.AsNoTracking().Where(x => x.PersonId == person && x.State != PayrollPolicy.Draft).OrderByDescending(x => x.SpentOn).Take(100).ToArrayAsync(ct);
        var dto = new SelfPayrollDto("my-payroll.v1", state, await PayrollStatementEndpoints.Describe(h, db, a, statements, false, true, ct), await Describe(h, db, a, allotments, true, ct),
            await ExpenseClaimEndpoints.Describe(h, db, a, claims, false, true, ct), IsoCurrency.Codes);
        await RiskCommands.Audit(h, Payroll.SelfRead, "Success", person);
        return Results.Json(dto, RiskCommands.Json);
    }
}
