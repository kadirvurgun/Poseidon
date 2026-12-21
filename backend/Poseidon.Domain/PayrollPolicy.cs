using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace Poseidon.Domain;

// NP-14 payroll and crew expenses (user decision 15.12.2026, docs/analysis/nozzle-parity-plan-20261215.md). MLC 2006 Regulation 2.2 and
// Standard A2.2: wages paid at no greater than monthly intervals (A2.2.1), a monthly account of the payments due and the amounts paid, including
// wages, additional payments and the rate of exchange used where payment was made in a currency or at a rate different from the one agreed
// (A2.2.2), and the means to transmit all or part of the earnings to the families, as the seafarer chooses (allotments, A2.2.3-4).
// This is NO legal payroll ledger: no tax, social security or statutory deduction is calculated. A deduction the company enters is applied
// exactly as entered. A figure the product cannot know (no approved scale, no contract, no days on board, no recorded rate) is UNKNOWN with a
// reason, never zero.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WageScaleLineInput([property: JsonRequired] string Rank, [property: JsonRequired] string Component, [property: JsonRequired] string MonthlyAmount)
{ public override string ToString() => nameof(WageScaleLineInput); }
// ProRataBasis: how a part month is paid (a company decision approved with the scale; no product default). Null: not decided, so no part month is paid.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WageScaleContent([property: JsonRequired] string Title, [property: JsonRequired] string Currency, string? ProRataBasis, string? Notes, [property: JsonRequired] WageScaleLineInput[] Lines)
{ public override string ToString() => nameof(WageScaleContent); }
// One line the preparer enters: overtime, allowance, bonus, advance or deduction, in any currency (converted with a recorded rate).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PayrollLineInput([property: JsonRequired] string Kind, [property: JsonRequired] string Description, [property: JsonRequired] string Amount, [property: JsonRequired] string Currency)
{ public override string ToString() => nameof(PayrollLineInput); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PayrollStatementContent([property: JsonRequired] Guid PersonId, [property: JsonRequired] int Year, [property: JsonRequired] int Month, string? Notes,
    [property: JsonRequired] PayrollLineInput[] Lines, [property: JsonRequired] Guid[] ExpenseClaimIds)
{ public override string ToString() => nameof(PayrollStatementContent); }
// ReceiptFileIds: files of the same vessel uploaded through the secure file upload (POST /api/v1/vessels/{vessel}/files).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ExpenseClaimContent([property: JsonRequired] Guid PersonId, [property: JsonRequired] DateOnly SpentOn, [property: JsonRequired] string Category, [property: JsonRequired] string Description,
    [property: JsonRequired] string Amount, [property: JsonRequired] string Currency, [property: JsonRequired] Guid[] ReceiptFileIds)
{ public override string ToString() => nameof(ExpenseClaimContent); }
// The seafarer's own instruction. PayeeReference is what the payroll office recognises the payee by (no full account number is asked for).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AllotmentContent([property: JsonRequired] string Beneficiary, [property: JsonRequired] string Relationship, [property: JsonRequired] string PayeeReference,
    [property: JsonRequired] string Amount, [property: JsonRequired] string Currency, [property: JsonRequired] DateOnly ValidFrom, DateOnly? ValidTo)
{ public override string ToString() => nameof(AllotmentContent); }

public static class PayrollPolicy
{
    // Wage data is behind its own rights: finance.read or hr.person.read alone never show it.
    public const string ReadPermission = "payroll.read", ScalePermission = "payroll.scale.write", ScaleApprovePermission = "payroll.scale.approve", StatementPermission = "payroll.statement.write",
        StatementApprovePermission = "payroll.statement.approve", ExpensePermission = "payroll.expense.write", ExpenseApprovePermission = "payroll.expense.approve", AllotmentPermission = "payroll.allotment.manage";
    public static readonly string[] Permissions = [ReadPermission, ScalePermission, ScaleApprovePermission, StatementPermission, StatementApprovePermission, ExpensePermission, ExpenseApprovePermission, AllotmentPermission];
    public const int MaxLines = 200, MaxReceipts = 10, MinYear = 2000, MaxYear = 2100;

    public const string Draft = "DRAFT", Submitted = "SUBMITTED", Approved = "APPROVED", Rejected = "REJECTED", Superseded = "SUPERSEDED", Withdrawn = "WITHDRAWN", Settled = "SETTLED";
    public static readonly string[] ScaleStates = [Draft, Submitted, Approved, Rejected, Superseded, Withdrawn];
    public static readonly string[] StatementStates = [Draft, Submitted, Approved, Rejected, Withdrawn];
    public static readonly string[] ExpenseStates = [Draft, Submitted, Approved, Rejected, Withdrawn, Settled];
    public static readonly string[] Actions = ["SUBMIT", "RETURN", "APPROVE", "REJECT", "WITHDRAW"];
    public const string Requested = "REQUESTED", Active = "ACTIVE", Declined = "DECLINED", Ended = "ENDED";
    public static readonly string[] AllotmentStates = [Requested, Active, Declined, Ended];

    public const string CalendarDays = "CALENDAR_DAYS", ThirtyDays = "THIRTY_DAYS";
    public static readonly string[] ProRataBases = [CalendarDays, ThirtyDays];
    // Monthly amounts of a wage scale; BASIC is the basic pay of MLC Guideline B2.2.1.
    public static readonly string[] Components = ["BASIC", "FIXED_OVERTIME", "LEAVE_PAY", "SUBSISTENCE", "OTHER_FIXED"];
    public static readonly string[] EarningKinds = ["OVERTIME", "ALLOWANCE", "BONUS", "OTHER_EARNING"];
    public static readonly string[] DeductionKinds = ["ADVANCE", "DEDUCTION"];
    public static readonly string[] ManualKinds = [.. EarningKinds, .. DeductionKinds];
    public const string Allotment = "ALLOTMENT", Expense = "EXPENSE";
    public static readonly string[] LineKinds = [.. Components, .. ManualKinds, Allotment, Expense];
    public const string FromScale = "SCALE", Manual = "MANUAL", FromAllotment = "ALLOTMENT", FromExpense = "EXPENSE";
    public static readonly string[] LineSources = [FromScale, Manual, FromAllotment, FromExpense];
    public static readonly string[] ExpenseCategories = ["TRAVEL", "MEDICAL", "ACCOMMODATION", "MEALS", "COMMUNICATION", "TRAINING", "OTHER"];

    // Reasons a figure is UNKNOWN. Each blocks the submission of a statement.
    public const string NoScale = "scale_not_approved", NoBasis = "pro_rata_basis_not_set", NoContract = "no_contract_in_period", NoPolicy = "assignment_policy_not_configured",
        NoDays = "no_days_on_board", RankMissing = "rank_not_on_scale", NoRate = "exchange_rate_missing", PeriodOpen = "period_not_started";

    public static bool DecidesOnly(string action, string state) => action is "RETURN" or "APPROVE" or "REJECT" || action == "WITHDRAW" && state == Approved;
    private static bool Code(string? value, int max = 60) => value is { Length: >= 1 } && value.Length <= max && value.Trim() == value && !value.Any(char.IsControl);
    private static bool Note(string? value) => value == null || value.Length <= 2000 && RiskPolicy.TextLong(value);

    // A money amount: at most fifteen whole digits and four places, never negative, and no finer than the minor unit of its currency.
    public static bool Amount(string? text, string currency, out decimal value) =>
        FinancePolicy.Amount(text, out value) && IsoCurrency.IsCode(currency) && FinancePolicy.FitsCurrency(value, currency);
    private static void Money(Dictionary<string, string[]> errors, string path, string? text, string? currency)
    {
        if (!FinancePolicy.Amount(text, out var value)) errors[path] = ["invalid_amount"];
        else if (currency != null && IsoCurrency.IsCode(currency) && !FinancePolicy.FitsCurrency(value, currency)) errors[path] = [FinancePolicy.PrecisionCode];
    }

    // ---- Wage scales ------------------------------------------------------------------------------------------
    public static Dictionary<string, string[]> Validate(WageScaleContent c)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (!RiskPolicy.TextShort(c.Title)) errors["title"] = ["required"];
        if (!IsoCurrency.IsCode(c.Currency)) errors["currency"] = ["invalid_currency"];
        if (c.ProRataBasis != null && !ProRataBases.Contains(c.ProRataBasis)) errors["proRataBasis"] = ["invalid"];
        if (!Note(c.Notes)) errors["notes"] = ["invalid"];
        if (c.Lines is not { Length: <= MaxLines }) { errors["lines"] = ["invalid"]; return errors; }
        for (var i = 0; i < c.Lines.Length; i++)
        {
            if (c.Lines[i] is not { } l) { errors[$"lines[{i}]"] = ["invalid"]; continue; }
            if (!Code(l.Rank)) errors[$"lines[{i}].rank"] = ["required"];
            if (!Components.Contains(l.Component)) errors[$"lines[{i}].component"] = ["invalid"];
            Money(errors, $"lines[{i}].monthlyAmount", l.MonthlyAmount, c.Currency);
        }
        if (errors.Count == 0 && c.Lines.Select(l => (l.Rank, l.Component)).Distinct().Count() != c.Lines.Length) errors["lines"] = ["duplicate"];
        return errors;
    }
    // What a scale still needs before it is submitted (a draft may stay incomplete, POL-DEFAULT-01).
    public static string[] Missing(WageScaleContent c)
    {
        var missing = new List<string>();
        if (c.ProRataBasis == null) missing.Add("pro_rata_basis");
        if (c.Lines.Length == 0) missing.Add("lines");
        else if (c.Lines.GroupBy(l => l.Rank).Any(g => g.All(l => l.Component != "BASIC"))) missing.Add("basic_per_rank");
        return [.. missing];
    }
    public sealed record Step(string? To, string? Refusal) { public static Step No(string code) => new(null, code); }
    // personRefusal: the FinanceSecondPerson check for APPROVE (null: passed). synthetic: the FICTIONAL demo scale is never submitted or approved unchanged.
    public static Step Scale(string state, string action, string? reason, Guid actor, IReadOnlyCollection<Guid> authors, string[] missing, string? personRefusal = null, bool synthetic = false) =>
        !Actions.Contains(action) ? Step.No("invalid_request") : reason != null && !RiskPolicy.Reason(reason) ? Step.No("invalid_reason") : action switch
        {
            "SUBMIT" => state != Draft ? Step.No("invalid_state") : synthetic ? Step.No("scale_synthetic") : missing.Length > 0 ? Step.No("required_fields_missing") : new(Submitted, null),
            "RETURN" => state != Submitted ? Step.No("invalid_state") : reason == null ? Step.No("reason_required") : new(Draft, null),
            "APPROVE" => state != Submitted ? Step.No("invalid_state") : actor == Guid.Empty || authors.Contains(actor) ? Step.No("separation_of_duties") : synthetic ? Step.No("scale_synthetic") : personRefusal != null ? Step.No(personRefusal) : new(Approved, null),
            "REJECT" => state != Submitted ? Step.No("invalid_state") : reason == null ? Step.No("reason_required") : new(Rejected, null),
            _ => state is not (Draft or Submitted or Approved) ? Step.No("invalid_state") : reason == null ? Step.No("reason_required") : new(Withdrawn, null)
        };

    // ---- Monthly gross ------------------------------------------------------------------------------------------
    public sealed record ScaleRate(string Rank, string Component, decimal Monthly);
    // A contract in force (hr."Contracts" in an approved state) with its effective days (To null: open-ended). HR contracts carry no seafarer rank.
    public sealed record ContractSpan(Guid ContractId, DateOnly From, DateOnly? To);
    // A recorded service period aboard the vessel of the statement (To null: still aboard) and the rank of its crew position (null: not recorded).
    public sealed record ServiceSpan(DateOnly From, DateOnly? To, string? Rank);
    public sealed record Earning(string Component, string Rank, Guid ContractId, int Days, decimal Monthly, decimal Amount);
    public sealed record Gross(decimal? Amount, Earning[] Lines, int DaysOnBoard, int DaysInMonth, string[] Unknown);
    public static DateOnly First(int year, int month) => new(year, month, 1);
    public static DateOnly Last(int year, int month) => new(year, month, DateTime.DaysInMonth(year, month));
    /// <summary>
    /// The scale earnings of one person on one vessel for one month: every day aboard (service periods of the month) that a contract covers is paid
    /// at the scale of the rank of that day's crew position, pro rata by the approved basis of the scale. A part of the input that is not known makes
    /// the gross UNKNOWN with the reasons; no paid day with known records is UNKNOWN too (no service was recorded), never a zero wage.
    /// </summary>
    public static Gross Compute(int year, int month, DateOnly today, string? currency, string? basis, IReadOnlyCollection<ScaleRate>? rates, IReadOnlyCollection<ContractSpan> contracts,
        IReadOnlyCollection<ServiceSpan> service, bool serviceKnown)
    {
        var first = First(year, month); var last = Last(year, month); var inMonth = last.Day; var unknown = new List<string>();
        void Unknown(string reason) { if (!unknown.Contains(reason)) unknown.Add(reason); }
        if (first > today) Unknown(PeriodOpen);
        var priced = rates != null && currency != null;
        if (!priced) Unknown(NoScale);
        else if (basis is not (CalendarDays or ThirtyDays)) Unknown(NoBasis);
        if (!serviceKnown) Unknown(NoPolicy);
        var spans = contracts.Where(k => k.From <= last && (k.To == null || k.To >= first)).OrderBy(k => k.From).ToArray();
        if (spans.Length == 0) Unknown(NoContract);
        // Each day aboard once, with the rank of the first service period that covers it, and the first contract that covers it.
        var days = new SortedDictionary<DateOnly, (string? Rank, Guid Contract)>();
        foreach (var s in service.OrderBy(s => s.From))
            for (var d = s.From < first ? first : s.From; d <= last && (s.To == null || d <= s.To); d = d.AddDays(1))
                if (!days.ContainsKey(d) && spans.FirstOrDefault(k => k.From <= d && (k.To == null || d <= k.To)) is { } k) days[d] = (s.Rank, k.ContractId);
        if (days.Values.Any(v => v.Rank == null)) Unknown(RankMissing);
        var lines = new List<Earning>();
        if (priced && basis is CalendarDays or ThirtyDays)
            foreach (var g in days.Values.Where(v => v.Rank != null).GroupBy(v => (v.Contract, Rank: v.Rank!)))
            {
                var mine = rates!.Where(r => r.Rank == g.Key.Rank).ToArray();
                if (mine.All(r => r.Component != "BASIC")) { Unknown(RankMissing); continue; }
                foreach (var r in mine.OrderBy(r => Array.IndexOf(Components, r.Component)))
                    lines.Add(new(r.Component, g.Key.Rank, g.Key.Contract, g.Count(), r.Monthly, ProRata(r.Monthly, g.Count(), inMonth, basis!, currency!)));
            }
        if (serviceKnown && spans.Length > 0 && days.Count == 0) Unknown(NoDays);
        return new(unknown.Count == 0 ? lines.Sum(l => l.Amount) : null, [.. lines], days.Count, inMonth, [.. unknown]);
    }
    // CALENDAR_DAYS: monthly x days / days of the month. THIRTY_DAYS: monthly x days / 30, a full month is 30 days and no month pays more than 30.
    public static decimal ProRata(decimal monthly, int days, int inMonth, string basis, string currency)
    {
        if (days >= inMonth) return new Money(monthly, currency).Rounded().Amount;
        var value = basis == ThirtyDays ? monthly * Math.Min(days, 30) / 30m : monthly * days / inMonth;
        return new Money(value, currency).Rounded().Amount;
    }

    // ---- Statements ---------------------------------------------------------------------------------------------
    public static Dictionary<string, string[]> Validate(PayrollStatementContent c)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (c.PersonId == Guid.Empty) errors["personId"] = ["required"];
        if (c.Year is < MinYear or > MaxYear) errors["year"] = ["out_of_range"];
        if (c.Month is < 1 or > 12) errors["month"] = ["out_of_range"];
        if (!Note(c.Notes)) errors["notes"] = ["invalid"];
        if (c.ExpenseClaimIds is not { Length: <= MaxLines } || c.ExpenseClaimIds.Distinct().Count() != c.ExpenseClaimIds.Length || c.ExpenseClaimIds.Contains(Guid.Empty)) errors["expenseClaimIds"] = ["invalid"];
        if (c.Lines is not { Length: <= MaxLines }) { errors["lines"] = ["invalid"]; return errors; }
        for (var i = 0; i < c.Lines.Length; i++)
        {
            if (c.Lines[i] is not { } l) { errors[$"lines[{i}]"] = ["invalid"]; continue; }
            if (!ManualKinds.Contains(l.Kind)) errors[$"lines[{i}].kind"] = ["invalid"];
            if (!RiskPolicy.TextShort(l.Description)) errors[$"lines[{i}].description"] = ["required"];
            if (!IsoCurrency.IsCode(l.Currency)) errors[$"lines[{i}].currency"] = ["invalid_currency"];
            Money(errors, $"lines[{i}].amount", l.Amount, l.Currency);
        }
        return errors;
    }

    // One line of the monthly account in the statement currency. A line entered in another currency keeps what was entered and the recorded rate
    // used (MLC Std A2.2.2: the rate of exchange used); without a rate its converted amount is null and the statement is UNKNOWN.
    public sealed record AccountLine(string Kind, string Source, string Description, decimal? Amount, decimal Original, string OriginalCurrency, PurchasePolicy.RecordedRate? Rate, Guid? ReferenceId);
    public static AccountLine Convert(string kind, string source, string description, decimal original, string originalCurrency, string currency, IReadOnlyCollection<PurchasePolicy.RecordedRate> rates, DateOnly on, Guid? reference)
    {
        if (originalCurrency == currency) return new(kind, source, description, original, original, originalCurrency, null, reference);
        var rate = PurchasePolicy.RateFor(originalCurrency, currency, rates, on);
        return new(kind, source, description, rate == null ? null : new Money(original * rate.Rate, currency).Rounded().Amount, original, originalCurrency, rate, reference);
    }
    public static bool Deducts(string kind) => DeductionKinds.Contains(kind) || kind == Allotment;
    public static bool Earns(string kind) => Components.Contains(kind) || EarningKinds.Contains(kind);
    public sealed record Account(decimal? Earnings, decimal? Deductions, decimal? Reimbursed, decimal? Net, string[] Unknown);
    // Gross earnings (scale + entered earnings), deductions (advances, entered deductions and allotments, exactly as entered) and expenses
    // reimbursed. Anything unknown makes every total that depends on it null.
    public static Account Totals(Gross gross, IReadOnlyCollection<AccountLine> lines)
    {
        var unknown = gross.Unknown.ToList();
        if (lines.Any(l => l.Amount == null)) unknown.Add(NoRate);
        decimal? Sum(Func<AccountLine, bool> which) => lines.Where(which).Any(l => l.Amount == null) ? null : lines.Where(which).Sum(l => l.Amount!.Value);
        var entered = Sum(l => EarningKinds.Contains(l.Kind));
        var earnings = gross.Amount is { } g && entered is { } e ? g + e : (decimal?)null;
        var deductions = Sum(l => Deducts(l.Kind)); var reimbursed = Sum(l => l.Kind == Expense);
        var net = earnings is { } a && deductions is { } d && reimbursed is { } r ? a - d + r : (decimal?)null;
        return new(earnings, deductions, reimbursed, net, [.. unknown.Distinct()]);
    }
    // The fingerprint of what the account was computed from; a submission or an approval on a changed basis is refused (statement_stale).
    public static string Fingerprint(Gross gross, IEnumerable<AccountLine> lines)
    {
        var text = new StringBuilder();
        text.Append(string.Join('|', gross.Unknown)).Append('#').Append(gross.DaysOnBoard).Append('#');
        foreach (var l in gross.Lines) text.Append(l.Component).Append(';').Append(l.Rank).Append(';').Append(l.ContractId).Append(';').Append(l.Days).Append(';').Append(SupplyAmounts.Text(l.Amount)).Append('|');
        foreach (var l in lines) text.Append(l.Kind).Append(';').Append(l.Source).Append(';').Append(l.ReferenceId).Append(';').Append(SupplyAmounts.Text(l.Original)).Append(l.OriginalCurrency).Append(';').Append(l.Rate?.Id).Append('|');
        return System.Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString()))).ToLowerInvariant();
    }
    // stale: what the statement shows is no longer what its sources give. own: the decider's person is the seafarer of the statement.
    public static Step Statement(string state, string action, string? reason, Guid actor, IReadOnlyCollection<Guid> authors, Account account, bool stale, bool own, string? personRefusal = null) =>
        !Actions.Contains(action) ? Step.No("invalid_request") : reason != null && !RiskPolicy.Reason(reason) ? Step.No("invalid_reason") : action switch
        {
            "SUBMIT" => state != Draft ? Step.No("invalid_state") : stale ? Step.No("statement_stale") : account.Unknown.Length > 0 ? Step.No("statement_unknown") : account.Net < 0 ? Step.No("net_negative") : new(Submitted, null),
            "RETURN" => state != Submitted ? Step.No("invalid_state") : reason == null ? Step.No("reason_required") : new(Draft, null),
            "APPROVE" => state != Submitted ? Step.No("invalid_state") : actor == Guid.Empty || authors.Contains(actor) || own ? Step.No("separation_of_duties") : personRefusal != null ? Step.No(personRefusal) :
                stale ? Step.No("statement_stale") : account.Unknown.Length > 0 ? Step.No("statement_unknown") : new(Approved, null),
            "REJECT" => state != Submitted ? Step.No("invalid_state") : reason == null ? Step.No("reason_required") : new(Rejected, null),
            _ => state is not (Draft or Submitted or Approved) ? Step.No("invalid_state") : reason == null ? Step.No("reason_required") : new(Withdrawn, null)
        };

    // ---- Expense claims -------------------------------------------------------------------------------------------
    public static Dictionary<string, string[]> Validate(ExpenseClaimContent c, DateOnly today)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (c.PersonId == Guid.Empty) errors["personId"] = ["required"];
        if (c.SpentOn > today || c.SpentOn.Year < MinYear) errors["spentOn"] = ["out_of_range"];
        if (!ExpenseCategories.Contains(c.Category)) errors["category"] = ["invalid"];
        if (!RiskPolicy.TextShort(c.Description)) errors["description"] = ["required"];
        if (!IsoCurrency.IsCode(c.Currency)) errors["currency"] = ["invalid_currency"];
        Money(errors, "amount", c.Amount, c.Currency);
        if (errors.Count == 0 && (!FinancePolicy.Amount(c.Amount, out var a) || a <= 0)) errors["amount"] = ["invalid_amount"];
        if (c.ReceiptFileIds is not { Length: <= MaxReceipts } || c.ReceiptFileIds.Distinct().Count() != c.ReceiptFileIds.Length || c.ReceiptFileIds.Contains(Guid.Empty)) errors["receiptFileIds"] = ["invalid"];
        return errors;
    }
    // own: the decider's person is the claimant. receipts: how many receipt files the claim names (a claim is submitted with at least one receipt).
    public static Step Claim(string state, string action, string? reason, Guid actor, IReadOnlyCollection<Guid> authors, int receipts, bool own, string? personRefusal = null) =>
        !Actions.Contains(action) ? Step.No("invalid_request") : reason != null && !RiskPolicy.Reason(reason) ? Step.No("invalid_reason") : action switch
        {
            "SUBMIT" => state != Draft ? Step.No("invalid_state") : receipts == 0 ? Step.No("receipt_required") : new(Submitted, null),
            "RETURN" => state != Submitted ? Step.No("invalid_state") : reason == null ? Step.No("reason_required") : new(Draft, null),
            "APPROVE" => state != Submitted ? Step.No("invalid_state") : actor == Guid.Empty || authors.Contains(actor) || own ? Step.No("separation_of_duties") : personRefusal != null ? Step.No(personRefusal) : new(Approved, null),
            "REJECT" => state != Submitted ? Step.No("invalid_state") : reason == null ? Step.No("reason_required") : new(Rejected, null),
            _ => state is not (Draft or Submitted or Approved) ? Step.No("invalid_state") : reason == null ? Step.No("reason_required") : new(Withdrawn, null)
        };

    // ---- Allotments --------------------------------------------------------------------------------------------------
    public static Dictionary<string, string[]> Validate(AllotmentContent c)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (!RiskPolicy.TextShort(c.Beneficiary)) errors["beneficiary"] = ["required"];
        if (!Code(c.Relationship, 60)) errors["relationship"] = ["required"];
        if (!Code(c.PayeeReference, 60)) errors["payeeReference"] = ["required"];
        if (!IsoCurrency.IsCode(c.Currency)) errors["currency"] = ["invalid_currency"];
        Money(errors, "amount", c.Amount, c.Currency);
        if (!errors.ContainsKey("amount") && (!FinancePolicy.Amount(c.Amount, out var a) || a <= 0)) errors["amount"] = ["invalid_amount"];
        if (c.ValidTo is { } to && to < c.ValidFrom) errors["validTo"] = ["before_start"];
        return errors;
    }
    // In force for a month when it is active and its validity touches the month.
    public static bool InForce(string state, DateOnly from, DateOnly? to, int year, int month) => state == Active && from <= Last(year, month) && (to == null || to >= First(year, month));
    public static string? AllotmentDecision(string state, string decision, string? reason) =>
        decision is not ("CONFIRM" or "DECLINE") || reason != null && !RiskPolicy.Reason(reason) ? "invalid_request" : state != Requested ? "invalid_state" : decision == "DECLINE" && reason == null ? "reason_required" : null;
    // The seafarer ends a requested or active instruction of his own; a declined or ended one stays as it is.
    public static string? AllotmentEnd(string state) => state is Requested or Active ? null : "invalid_state";
}
