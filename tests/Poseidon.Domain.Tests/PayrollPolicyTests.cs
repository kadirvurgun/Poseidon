using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// NP-14: wage scales, the monthly gross pro rata, the MLC monthly account (Std A2.2.2), expense claims and allotments, without a database.
[Trait("Requirement", "NP-14")]
public sealed class PayrollPolicyTests
{
    private const string Why = "FICTIONAL recorded reason";
    private static readonly Guid Preparer = Guid.NewGuid(), Approver = Guid.NewGuid(), ContractA = Guid.NewGuid(), ContractB = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 12, 20);
    private static readonly PayrollPolicy.ScaleRate[] Rates = [new("MASTER", "BASIC", 3000), new("MASTER", "FIXED_OVERTIME", 900), new("AB", "BASIC", 1200)];
    private static PayrollPolicy.ContractSpan Open(DateOnly from) => new(ContractA, from, null);

    private static PayrollPolicy.Gross November(string? basis, PayrollPolicy.ContractSpan[] contracts, PayrollPolicy.ServiceSpan[] service, bool known = true, PayrollPolicy.ScaleRate[]? rates = null, string? currency = "USD") =>
        PayrollPolicy.Compute(2026, 11, Today, currency, basis, rates ?? Rates, contracts, service, known);

    [Fact]
    public void A_full_month_aboard_pays_the_monthly_scale_of_the_rank()
    {
        var gross = November(PayrollPolicy.CalendarDays, [Open(new(2026, 1, 1))], [new(new(2026, 10, 1), null, "MASTER")]);
        Assert.Empty(gross.Unknown); Assert.Equal(30, gross.DaysOnBoard); Assert.Equal(30, gross.DaysInMonth);
        Assert.Equal(3900m, gross.Amount); Assert.Equal(["BASIC", "FIXED_OVERTIME"], gross.Lines.Select(l => l.Component));
    }

    [Fact]
    public void Part_of_a_month_is_pro_rata_by_the_approved_basis_and_rounded_to_the_minor_unit()
    {
        // Signed on 21 November: 10 days of 30.
        var calendar = November(PayrollPolicy.CalendarDays, [Open(new(2026, 1, 1))], [new(new(2026, 11, 21), null, "AB")]);
        Assert.Equal(10, calendar.DaysOnBoard); Assert.Equal(400m, calendar.Amount);
        // 7 days of a 31-day month: 1200 x 7 / 31 = 270.967... -> 270.97; on a thirty-day basis 1200 x 7 / 30 = 280.
        Assert.Equal(270.97m, PayrollPolicy.ProRata(1200, 7, 31, PayrollPolicy.CalendarDays, "USD"));
        Assert.Equal(280m, PayrollPolicy.ProRata(1200, 7, 31, PayrollPolicy.ThirtyDays, "USD"));
        // A full month on the thirty-day basis never pays more than the monthly figure, and a currency without minor units rounds to whole units.
        Assert.Equal(1200m, PayrollPolicy.ProRata(1200, 31, 31, PayrollPolicy.ThirtyDays, "USD"));
        Assert.Equal(272m, PayrollPolicy.ProRata(1166.6m, 7, 30, PayrollPolicy.ThirtyDays, "JPY"));
    }

    [Fact]
    public void Only_days_a_contract_covers_are_paid_and_a_rank_change_splits_the_month()
    {
        // The contract starts on 11 November; service from 1 November: 20 paid days.
        var covered = November(PayrollPolicy.ThirtyDays, [Open(new(2026, 11, 11))], [new(new(2026, 11, 1), null, "AB")]);
        Assert.Equal(20, covered.DaysOnBoard); Assert.Equal(800m, covered.Amount);
        // Promoted on 16 November: 15 days as AB, 15 as MASTER, under two contracts.
        var split = November(PayrollPolicy.CalendarDays, [new(ContractA, new(2026, 1, 1), new(2026, 11, 15)), new(ContractB, new(2026, 11, 16), null)],
            [new(new(2026, 11, 1), new(2026, 11, 15), "AB"), new(new(2026, 11, 16), null, "MASTER")]);
        Assert.Empty(split.Unknown); Assert.Equal(30, split.DaysOnBoard);
        Assert.Equal(600m + 1500m + 450m, split.Amount);
        Assert.Contains(split.Lines, l => l.ContractId == ContractA && l.Rank == "AB" && l.Days == 15);
        Assert.Contains(split.Lines, l => l.ContractId == ContractB && l.Rank == "MASTER" && l.Days == 15);
    }

    [Fact]
    public void Missing_scale_basis_contract_policy_rank_or_days_is_unknown_with_reasons_never_zero()
    {
        var service = new PayrollPolicy.ServiceSpan[] { new(new(2026, 11, 1), null, "MASTER") };
        var noScale = November(PayrollPolicy.CalendarDays, [Open(new(2026, 1, 1))], service, rates: null, currency: null);
        Assert.Null(noScale.Amount); Assert.Contains(PayrollPolicy.NoScale, noScale.Unknown);
        var noBasis = November(null, [Open(new(2026, 1, 1))], service);
        Assert.Null(noBasis.Amount); Assert.Contains(PayrollPolicy.NoBasis, noBasis.Unknown);
        var noContract = November(PayrollPolicy.CalendarDays, [], service);
        Assert.Null(noContract.Amount); Assert.Contains(PayrollPolicy.NoContract, noContract.Unknown);
        var noPolicy = November(PayrollPolicy.CalendarDays, [Open(new(2026, 1, 1))], [], known: false);
        Assert.Null(noPolicy.Amount); Assert.Contains(PayrollPolicy.NoPolicy, noPolicy.Unknown); Assert.DoesNotContain(PayrollPolicy.NoDays, noPolicy.Unknown);
        var noDays = November(PayrollPolicy.CalendarDays, [Open(new(2026, 1, 1))], []);
        Assert.Null(noDays.Amount); Assert.Equal([PayrollPolicy.NoDays], noDays.Unknown);
        var noRank = November(PayrollPolicy.CalendarDays, [Open(new(2026, 1, 1))], [new(new(2026, 11, 1), null, null)]);
        Assert.Null(noRank.Amount); Assert.Contains(PayrollPolicy.RankMissing, noRank.Unknown);
        var offScale = November(PayrollPolicy.CalendarDays, [Open(new(2026, 1, 1))], [new(new(2026, 11, 1), null, "COOK")]);
        Assert.Null(offScale.Amount); Assert.Contains(PayrollPolicy.RankMissing, offScale.Unknown);
        var future = PayrollPolicy.Compute(2027, 1, Today, "USD", PayrollPolicy.CalendarDays, Rates, [Open(new(2026, 1, 1))], service, true);
        Assert.Null(future.Amount); Assert.Contains(PayrollPolicy.PeriodOpen, future.Unknown);
    }

    [Fact]
    public void The_account_applies_entered_deductions_and_allotments_as_entered_and_records_the_rate_used()
    {
        var gross = November(PayrollPolicy.CalendarDays, [Open(new(2026, 1, 1))], [new(new(2026, 11, 1), null, "AB")]);
        var rate = new PurchasePolicy.RecordedRate(Guid.NewGuid(), "EUR", "USD", 1.1m, new(2026, 11, 28), DateTimeOffset.UnixEpoch);
        var on = new DateOnly(2026, 11, 30);
        var lines = new[]
        {
            PayrollPolicy.Convert("OVERTIME", PayrollPolicy.Manual, "FICTIONAL overtime", 150, "USD", "USD", [rate], on, null),
            PayrollPolicy.Convert("ADVANCE", PayrollPolicy.Manual, "FICTIONAL cash advance", 100, "EUR", "USD", [rate], on, null),
            PayrollPolicy.Convert(PayrollPolicy.Allotment, PayrollPolicy.FromAllotment, "FICTIONAL beneficiary", 300, "USD", "USD", [rate], on, Guid.NewGuid()),
            PayrollPolicy.Convert(PayrollPolicy.Expense, PayrollPolicy.FromExpense, "FICTIONAL taxi", 20, "EUR", "USD", [rate], on, Guid.NewGuid()),
        };
        Assert.Equal(110m, lines[1].Amount); Assert.Equal(rate, lines[1].Rate); Assert.Equal(100m, lines[1].Original);
        var account = PayrollPolicy.Totals(gross, lines);
        Assert.Empty(account.Unknown);
        Assert.Equal(1350m, account.Earnings); Assert.Equal(410m, account.Deductions); Assert.Equal(22m, account.Reimbursed); Assert.Equal(962m, account.Net);
        // Without a recorded rate the line is unknown in the statement currency and so is every total that depends on it.
        var unpriced = PayrollPolicy.Convert("DEDUCTION", PayrollPolicy.Manual, "FICTIONAL deduction", 50, "GBP", "USD", [rate], on, null);
        Assert.Null(unpriced.Amount); Assert.Null(unpriced.Rate);
        var unknown = PayrollPolicy.Totals(gross, [.. lines, unpriced]);
        Assert.Contains(PayrollPolicy.NoRate, unknown.Unknown); Assert.Null(unknown.Deductions); Assert.Null(unknown.Net); Assert.Equal(1350m, unknown.Earnings);
        // A rate recorded after the date used is not used.
        Assert.Null(PayrollPolicy.Convert("ADVANCE", PayrollPolicy.Manual, "x", 1, "EUR", "USD", [rate], new(2026, 11, 27), null).Amount);
    }

    [Fact]
    public void The_fingerprint_changes_with_the_basis_and_a_stale_or_unknown_statement_is_not_submitted_or_approved()
    {
        var gross = November(PayrollPolicy.CalendarDays, [Open(new(2026, 1, 1))], [new(new(2026, 11, 1), null, "AB")]);
        var other = November(PayrollPolicy.CalendarDays, [Open(new(2026, 1, 1))], [new(new(2026, 11, 2), null, "AB")]);
        Assert.Equal(PayrollPolicy.Fingerprint(gross, []), PayrollPolicy.Fingerprint(gross, []));
        Assert.NotEqual(PayrollPolicy.Fingerprint(gross, []), PayrollPolicy.Fingerprint(other, []));
        var known = PayrollPolicy.Totals(gross, []); var unknown = new PayrollPolicy.Account(null, 0, 0, null, [PayrollPolicy.NoScale]);
        Assert.Equal(PayrollPolicy.Submitted, PayrollPolicy.Statement(PayrollPolicy.Draft, "SUBMIT", null, Preparer, [Preparer], known, false, false).To);
        Assert.Equal("statement_stale", PayrollPolicy.Statement(PayrollPolicy.Draft, "SUBMIT", null, Preparer, [Preparer], known, true, false).Refusal);
        Assert.Equal("statement_unknown", PayrollPolicy.Statement(PayrollPolicy.Draft, "SUBMIT", null, Preparer, [Preparer], unknown, false, false).Refusal);
        Assert.Equal("net_negative", PayrollPolicy.Statement(PayrollPolicy.Draft, "SUBMIT", null, Preparer, [Preparer], known with { Net = -1 }, false, false).Refusal);
        Assert.Equal("statement_stale", PayrollPolicy.Statement(PayrollPolicy.Submitted, "APPROVE", null, Approver, [Preparer], known, true, false).Refusal);
    }

    [Fact]
    public void The_preparer_the_seafarer_and_an_unlinked_person_never_approve_a_statement()
    {
        var account = new PayrollPolicy.Account(100, 0, 0, 100, []);
        Assert.Equal("separation_of_duties", PayrollPolicy.Statement(PayrollPolicy.Submitted, "APPROVE", null, Preparer, [Preparer], account, false, false).Refusal);
        Assert.Equal("separation_of_duties", PayrollPolicy.Statement(PayrollPolicy.Submitted, "APPROVE", null, Approver, [Preparer], account, false, own: true).Refusal);
        Assert.Equal("person_link_required_to_decide", PayrollPolicy.Statement(PayrollPolicy.Submitted, "APPROVE", null, Approver, [Preparer], account, false, false, "person_link_required_to_decide").Refusal);
        Assert.Equal(PayrollPolicy.Approved, PayrollPolicy.Statement(PayrollPolicy.Submitted, "APPROVE", null, Approver, [Preparer], account, false, false).To);
        Assert.Equal("reason_required", PayrollPolicy.Statement(PayrollPolicy.Submitted, "RETURN", null, Approver, [Preparer], account, false, false).Refusal);
        Assert.Equal(PayrollPolicy.Draft, PayrollPolicy.Statement(PayrollPolicy.Submitted, "RETURN", Why, Approver, [Preparer], account, false, false).To);
        Assert.True(PayrollPolicy.DecidesOnly("WITHDRAW", PayrollPolicy.Approved)); Assert.False(PayrollPolicy.DecidesOnly("WITHDRAW", PayrollPolicy.Draft));
    }

    [Fact]
    public void A_scale_needs_a_basis_and_a_basic_line_per_rank_and_a_second_person_and_the_synthetic_draft_never_passes()
    {
        var content = new WageScaleContent("FICTIONAL scale", "USD", null, null, [new("MASTER", "BASIC", "3000.50"), new("AB", "FIXED_OVERTIME", "100")]);
        Assert.Empty(PayrollPolicy.Validate(content));
        Assert.Equal(["pro_rata_basis", "basic_per_rank"], PayrollPolicy.Missing(content));
        Assert.Equal("required_fields_missing", PayrollPolicy.Scale(PayrollPolicy.Draft, "SUBMIT", null, Preparer, [Preparer], PayrollPolicy.Missing(content)).Refusal);
        Assert.Equal("scale_synthetic", PayrollPolicy.Scale(PayrollPolicy.Draft, "SUBMIT", null, Preparer, [Preparer], [], synthetic: true).Refusal);
        Assert.Equal(PayrollPolicy.Submitted, PayrollPolicy.Scale(PayrollPolicy.Draft, "SUBMIT", null, Preparer, [Preparer], []).To);
        Assert.Equal("separation_of_duties", PayrollPolicy.Scale(PayrollPolicy.Submitted, "APPROVE", null, Preparer, [Preparer], []).Refusal);
        Assert.Equal("writer_person_link_required", PayrollPolicy.Scale(PayrollPolicy.Submitted, "APPROVE", null, Approver, [Preparer], [], "writer_person_link_required").Refusal);
        Assert.Equal(PayrollPolicy.Approved, PayrollPolicy.Scale(PayrollPolicy.Submitted, "APPROVE", null, Approver, [Preparer], []).To);
        // Amounts: never negative, no finer than the minor unit of the currency, no duplicated rank/component.
        Assert.Equal(["amount_precision_exceeds_currency"], PayrollPolicy.Validate(content with { Currency = "JPY" })["lines[0].monthlyAmount"]);
        Assert.Equal(["invalid_amount"], PayrollPolicy.Validate(content with { Lines = [new("AB", "BASIC", "-1")] })["lines[0].monthlyAmount"]);
        Assert.Equal(["duplicate"], PayrollPolicy.Validate(content with { Lines = [new("AB", "BASIC", "1"), new("AB", "BASIC", "2")] })["lines"]);
        Assert.Equal(["invalid"], PayrollPolicy.Validate(content with { ProRataBasis = "WORKING_DAYS" })["proRataBasis"]);
    }

    [Fact]
    public void Statement_lines_accept_only_entered_earnings_and_deductions_with_known_currency()
    {
        var person = Guid.NewGuid();
        Assert.Empty(PayrollPolicy.Validate(new PayrollStatementContent(person, 2026, 11, null, [new("OVERTIME", "FICTIONAL", "10.50", "USD")], [])));
        var errors = PayrollPolicy.Validate(new PayrollStatementContent(Guid.Empty, 1999, 13, null, [new("BASIC", "", "1.234", "XXX1"), new("ADVANCE", "x", "1.001", "USD")], [Guid.Empty]));
        Assert.Equal(["required"], errors["personId"]); Assert.Equal(["out_of_range"], errors["year"]); Assert.Equal(["out_of_range"], errors["month"]);
        Assert.Equal(["invalid"], errors["lines[0].kind"]); Assert.Equal(["invalid_currency"], errors["lines[0].currency"]);
        Assert.Equal(["amount_precision_exceeds_currency"], errors["lines[1].amount"]); Assert.Equal(["invalid"], errors["expenseClaimIds"]);
        // The tax and social security kinds do not exist: nothing is computed, deductions are only what the company enters.
        Assert.DoesNotContain(PayrollPolicy.LineKinds, k => k.Contains("TAX") || k.Contains("SOCIAL"));
    }

    [Fact]
    public void An_expense_claim_needs_a_receipt_and_another_person_who_is_not_the_claimant()
    {
        var c = new ExpenseClaimContent(Guid.NewGuid(), new(2026, 12, 1), "TRAVEL", "FICTIONAL taxi", "25.00", "EUR", []);
        Assert.Empty(PayrollPolicy.Validate(c, Today));
        Assert.Equal(["out_of_range"], PayrollPolicy.Validate(c with { SpentOn = new(2026, 12, 21) }, Today)["spentOn"]);
        Assert.Equal(["invalid_amount"], PayrollPolicy.Validate(c with { Amount = "0" }, Today)["amount"]);
        Assert.Equal(["invalid"], PayrollPolicy.Validate(c with { Category = "TAX" }, Today)["category"]);
        Assert.Equal("receipt_required", PayrollPolicy.Claim(PayrollPolicy.Draft, "SUBMIT", null, Preparer, [Preparer], 0, false).Refusal);
        Assert.Equal(PayrollPolicy.Submitted, PayrollPolicy.Claim(PayrollPolicy.Draft, "SUBMIT", null, Preparer, [Preparer], 1, false).To);
        Assert.Equal("separation_of_duties", PayrollPolicy.Claim(PayrollPolicy.Submitted, "APPROVE", null, Approver, [Preparer], 1, own: true).Refusal);
        Assert.Equal("separation_of_duties", PayrollPolicy.Claim(PayrollPolicy.Submitted, "APPROVE", null, Preparer, [Preparer], 1, false).Refusal);
        Assert.Equal(PayrollPolicy.Approved, PayrollPolicy.Claim(PayrollPolicy.Submitted, "APPROVE", null, Approver, [Preparer], 1, false).To);
    }

    [Fact]
    public void An_allotment_is_the_seafarers_instruction_confirmed_or_declined_with_a_reason_and_in_force_by_month()
    {
        var a = new AllotmentContent("FICTIONAL beneficiary", "SPOUSE", "FICTIONAL-REF-1", "300", "USD", new(2026, 11, 15), null);
        Assert.Empty(PayrollPolicy.Validate(a));
        Assert.Equal(["before_start"], PayrollPolicy.Validate(a with { ValidTo = new(2026, 11, 1) })["validTo"]);
        Assert.Equal(["invalid_amount"], PayrollPolicy.Validate(a with { Amount = "0" })["amount"]);
        Assert.Null(PayrollPolicy.AllotmentDecision(PayrollPolicy.Requested, "CONFIRM", null));
        Assert.Equal("reason_required", PayrollPolicy.AllotmentDecision(PayrollPolicy.Requested, "DECLINE", null));
        Assert.Equal("invalid_state", PayrollPolicy.AllotmentDecision(PayrollPolicy.Active, "CONFIRM", null));
        Assert.Equal("invalid_request", PayrollPolicy.AllotmentDecision(PayrollPolicy.Requested, "APPROVE", null));
        Assert.True(PayrollPolicy.InForce(PayrollPolicy.Active, new(2026, 11, 15), null, 2026, 11));
        Assert.False(PayrollPolicy.InForce(PayrollPolicy.Active, new(2026, 12, 1), null, 2026, 11));
        Assert.False(PayrollPolicy.InForce(PayrollPolicy.Requested, new(2026, 11, 1), null, 2026, 11));
        Assert.Null(PayrollPolicy.AllotmentEnd(PayrollPolicy.Active)); Assert.Equal("invalid_state", PayrollPolicy.AllotmentEnd(PayrollPolicy.Ended));
    }

    [Fact]
    public void Payroll_permissions_are_their_own_and_approvals_are_decision_authorities()
    {
        Assert.All(PayrollPolicy.Permissions, p => Assert.StartsWith("payroll.", p, StringComparison.Ordinal));
        Assert.DoesNotContain(PayrollPolicy.Permissions, p => p.StartsWith("finance.", StringComparison.Ordinal) || p.StartsWith("hr.", StringComparison.Ordinal));
        Assert.True(MembershipRoleBundles.IsDecisionAuthority(PayrollPolicy.StatementApprovePermission));
        Assert.True(MembershipRoleBundles.IsDecisionAuthority(PayrollPolicy.ScaleApprovePermission));
        Assert.True(MembershipRoleBundles.IsDecisionAuthority(PayrollPolicy.ExpenseApprovePermission));
    }
}
