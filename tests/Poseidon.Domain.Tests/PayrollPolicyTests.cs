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

    private static PayrollPolicy.Gross October(string basis, PayrollPolicy.ServiceSpan[] service, PayrollPolicy.ContractSpan[]? contracts = null, PayrollPolicy.ScaleRate[]? rates = null) =>
        PayrollPolicy.Compute(2026, 10, Today, "USD", basis, rates ?? Rates, contracts ?? [Open(new(2026, 1, 1))], service, true);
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
        // 7 days of a 31-day month (1-7 October): 1200 x 7 / 31 = 270.967... -> 270.97; on a thirty-day basis 1200 x 7 / 30 = 280.
        Assert.Equal(270.97m, October(PayrollPolicy.CalendarDays, [new(new(2026, 10, 1), new(2026, 10, 7), "AB")]).Amount);
        Assert.Equal(280m, October(PayrollPolicy.ThirtyDays, [new(new(2026, 10, 1), new(2026, 10, 7), "AB")]).Amount);
        // A full month on the thirty-day basis never pays more than the monthly figure, and a currency without minor units rounds to whole units.
        Assert.Equal(1200m, October(PayrollPolicy.ThirtyDays, [new(new(2026, 9, 1), null, "AB")]).Amount);
        Assert.Equal(272m, November(PayrollPolicy.ThirtyDays, [Open(new(2026, 1, 1))], [new(new(2026, 11, 24), null, "AB")], rates: [new("AB", "BASIC", 1167)], currency: "JPY").Amount);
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
        var scale = Guid.NewGuid();
        Assert.Equal(PayrollPolicy.Fingerprint(gross, [], scale), PayrollPolicy.Fingerprint(gross, [], scale));
        Assert.NotEqual(PayrollPolicy.Fingerprint(gross, [], scale), PayrollPolicy.Fingerprint(other, [], scale));
        // QA NP-14: a new approved scale version with the very same figures is another basis.
        Assert.NotEqual(PayrollPolicy.Fingerprint(gross, [], scale), PayrollPolicy.Fingerprint(gross, [], Guid.NewGuid()));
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
        // QA NP-14: the seafarer takes no step at all on his own account, whatever right he holds; a step the state does not allow stays invalid_state.
        Assert.Equal("separation_of_duties", PayrollPolicy.Statement(PayrollPolicy.Draft, "SUBMIT", null, Approver, [Preparer], account, false, own: true).Refusal);
        Assert.Equal("separation_of_duties", PayrollPolicy.Statement(PayrollPolicy.Submitted, "RETURN", Why, Approver, [Preparer], account, false, own: true).Refusal);
        Assert.Equal("separation_of_duties", PayrollPolicy.Statement(PayrollPolicy.Submitted, "REJECT", Why, Approver, [Preparer], account, false, own: true).Refusal);
        Assert.Equal("separation_of_duties", PayrollPolicy.Statement(PayrollPolicy.Approved, "WITHDRAW", Why, Approver, [Preparer], account, false, own: true).Refusal);
        Assert.Equal("separation_of_duties", PayrollPolicy.Statement(PayrollPolicy.Draft, "WITHDRAW", Why, Approver, [Preparer], account, false, own: true).Refusal);
        Assert.Equal("invalid_state", PayrollPolicy.Statement(PayrollPolicy.Rejected, "WITHDRAW", Why, Approver, [Preparer], account, false, own: true).Refusal);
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
        // QA NP-14: the claimant may submit his own claim but takes no deciding step on it.
        Assert.Equal(PayrollPolicy.Submitted, PayrollPolicy.Claim(PayrollPolicy.Draft, "SUBMIT", null, Approver, [Approver], 1, own: true).To);
        Assert.Equal("separation_of_duties", PayrollPolicy.Claim(PayrollPolicy.Submitted, "RETURN", Why, Approver, [Preparer], 1, own: true).Refusal);
        Assert.Equal("separation_of_duties", PayrollPolicy.Claim(PayrollPolicy.Submitted, "REJECT", Why, Approver, [Preparer], 1, own: true).Refusal);
        Assert.Equal("separation_of_duties", PayrollPolicy.Claim(PayrollPolicy.Approved, "WITHDRAW", Why, Approver, [Preparer], 1, own: true).Refusal);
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

    // ---- QA NP-14: the thirty-day rule on split months ----------------------------------------------------------------------------------
    private static readonly PayrollPolicy.ScaleRate[] Flat = [new("AB", "BASIC", 3000), new("MASTER", "BASIC", 3000)];
    private static PayrollPolicy.Gross Split(int year, int month, string basis, DateOnly cut, PayrollPolicy.ScaleRate[]? rates = null, DateOnly? today = null) =>
        PayrollPolicy.Compute(year, month, today ?? Today, "USD", basis, rates ?? Flat, [new(ContractA, new(year, 1, 1), cut.AddDays(-1)), new(ContractB, cut, null)], [new(new(year, 1, 1), null, "AB")], true);

    [Fact]
    public void A_whole_month_on_the_thirty_day_basis_pays_the_monthly_amount_however_it_is_split()
    {
        // October (31 days), a contract change on 16 October: 15 + 15 units, never 15 + 16.
        var october = Split(2026, 10, PayrollPolicy.ThirtyDays, new(2026, 10, 16));
        Assert.Equal(3000m, october.Amount); Assert.Equal([1500m, 1500m], october.Lines.Select(l => l.Amount)); Assert.Equal([15, 16], october.Lines.Select(l => l.Days));
        // February 2026 (28 days) split 14 + 14: the last day earns the units that remain to 30, so 14 + 16, never 14 + 14.
        var february = Split(2026, 2, PayrollPolicy.ThirtyDays, new(2026, 2, 15));
        Assert.Equal(3000m, february.Amount); Assert.Equal([1400m, 1600m], february.Lines.Select(l => l.Amount));
        // Leap February 2028 (29 days): the same in every split.
        foreach (var day in new[] { 2, 10, 15, 29 })
            Assert.Equal(3000m, Split(2028, 2, PayrollPolicy.ThirtyDays, new(2028, 2, day), today: new(2028, 3, 5)).Amount);
        // A 31-day month split on every day still pays exactly one month, on both bases.
        for (var day = 2; day <= 31; day++)
        {
            Assert.Equal(3000m, Split(2026, 10, PayrollPolicy.ThirtyDays, new(2026, 10, day)).Amount);
            Assert.Equal(3000m, Split(2026, 10, PayrollPolicy.CalendarDays, new(2026, 10, day)).Amount);
        }
        // The units: day 31 earns none, day 30 of a 31-day month one, 28 February three, 29 February of a leap year two.
        Assert.Equal(0, PayrollPolicy.Units(new(2026, 10, 31), PayrollPolicy.ThirtyDays)); Assert.Equal(1, PayrollPolicy.Units(new(2026, 10, 30), PayrollPolicy.ThirtyDays));
        Assert.Equal(3, PayrollPolicy.Units(new(2026, 2, 28), PayrollPolicy.ThirtyDays)); Assert.Equal(2, PayrollPolicy.Units(new(2028, 2, 29), PayrollPolicy.ThirtyDays));
        Assert.Equal(1, PayrollPolicy.Units(new(2026, 2, 28), PayrollPolicy.CalendarDays));
    }

    [Fact]
    public void A_three_way_split_rounds_so_the_parts_sum_to_the_monthly_amount()
    {
        // November, 1000 a month, three contracts of 10 days each: 333.33 + 333.34 + 333.33, never 999.99.
        PayrollPolicy.ScaleRate[] rates = [new("AB", "BASIC", 1000)]; var third = Guid.NewGuid();
        PayrollPolicy.ContractSpan[] contracts = [new(ContractA, new(2026, 1, 1), new(2026, 11, 10)), new(ContractB, new(2026, 11, 11), new(2026, 11, 20)), new(third, new(2026, 11, 21), null)];
        foreach (var basis in new[] { PayrollPolicy.CalendarDays, PayrollPolicy.ThirtyDays })
        {
            var gross = November(basis, contracts, [new(new(2026, 1, 1), null, "AB")], rates: rates);
            Assert.Equal(1000m, gross.Amount); Assert.Equal([333.33m, 333.34m, 333.33m], gross.Lines.Select(l => l.Amount));
        }
        // October on the calendar basis, 10 / 10 / 11 days of 1000: the parts still sum to 1000.
        var october = October(PayrollPolicy.CalendarDays, [new(new(2026, 1, 1), null, "AB")], [new(ContractA, new(2026, 1, 1), new(2026, 10, 10)), new(ContractB, new(2026, 10, 11), new(2026, 10, 20)), new(third, new(2026, 10, 21), null)], rates);
        Assert.Equal(1000m, october.Amount); Assert.Equal(1000m, october.Lines.Sum(l => l.Amount));
    }

    [Fact]
    public void A_promotion_mid_month_and_a_same_day_sign_on_and_off_are_paid_by_their_days()
    {
        // Promoted on 16 October (31 days) on the thirty-day basis: 15 units as AB (1200) and 15 as MASTER (3000 + 900).
        var promoted = October(PayrollPolicy.ThirtyDays, [new(new(2026, 1, 1), new(2026, 10, 15), "AB"), new(new(2026, 10, 16), null, "MASTER")]);
        Assert.Equal(600m + 1500m + 450m, promoted.Amount);
        // Signed on and off the same day: one day of the month; on 28 February under the thirty-day basis the remaining three units.
        Assert.Equal(40m, November(PayrollPolicy.CalendarDays, [Open(new(2026, 1, 1))], [new(new(2026, 11, 5), new(2026, 11, 5), "AB")]).Amount);
        var lastDay = PayrollPolicy.Compute(2026, 2, Today, "USD", PayrollPolicy.ThirtyDays, Rates, [Open(new(2026, 1, 1))], [new(new(2026, 2, 28), new(2026, 2, 28), "AB")], true);
        Assert.Equal(1, lastDay.DaysOnBoard); Assert.Equal(120m, lastDay.Amount);
        // The 31st alone earns nothing on the thirty-day basis: a known zero day, not an unknown one.
        var thirtyFirst = October(PayrollPolicy.ThirtyDays, [new(new(2026, 10, 31), new(2026, 10, 31), "AB")]);
        Assert.Empty(thirtyFirst.Unknown); Assert.Equal(0m, thirtyFirst.Amount);
    }

    [Fact]
    public void The_current_month_is_not_paid_in_advance_and_its_days_are_unknown_until_it_or_the_service_ends()
    {
        // Today is 20 December 2026: still aboard, the days after today have not happened.
        var aboard = PayrollPolicy.Compute(2026, 12, Today, "USD", PayrollPolicy.CalendarDays, Rates, [Open(new(2026, 1, 1))], [new(new(2026, 1, 1), null, "AB")], true);
        Assert.Null(aboard.Amount); Assert.Null(aboard.DaysOnBoard); Assert.Contains(PayrollPolicy.PeriodNotEnded, aboard.Unknown);
        // A service period that ends after today is the same.
        var leaving = PayrollPolicy.Compute(2026, 12, Today, "USD", PayrollPolicy.CalendarDays, Rates, [Open(new(2026, 1, 1))], [new(new(2026, 1, 1), new(2026, 12, 24), "AB")], true);
        Assert.Contains(PayrollPolicy.PeriodNotEnded, leaving.Unknown);
        // Signed off before today: the service period has ended and the days are known.
        var signedOff = PayrollPolicy.Compute(2026, 12, Today, "USD", PayrollPolicy.CalendarDays, Rates, [Open(new(2026, 1, 1))], [new(new(2026, 12, 1), new(2026, 12, 10), "AB")], true);
        Assert.Empty(signedOff.Unknown); Assert.Equal(10, signedOff.DaysOnBoard); Assert.Equal(387.10m, signedOff.Amount);
        // Without the assignment statuses the days are unknown, never 0.
        Assert.Null(November(PayrollPolicy.CalendarDays, [Open(new(2026, 1, 1))], [], known: false).DaysOnBoard);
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
