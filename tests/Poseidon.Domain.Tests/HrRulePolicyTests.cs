using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// OPEN-HR: company-defined settings. Every amount below is a fictional company value, not a legal one.
[Trait("Category", "Unit")]
[Trait("Requirement", "PLAN-1511-5201")]
public sealed class HrRulePolicyTests
{
    private static readonly Guid Type = Guid.NewGuid();
    private static HrLeaveRuleContent Leave(string basis = "CalendarYear", string grant = "PeriodStart", bool prorate = false, string carry = "All", int? limit = null, params (int From, int Minutes)[] tiers) =>
        new(Type, null, null, null, basis, grant, prorate, carry, limit, tiers.Length == 0 ? [new(0, 4800)] : tiers.Select(x => new HrLeaveTier(x.From, x.Minutes)).ToArray());
    private static DateOnly D(int year, int month, int day) => new(year, month, day);
    private static HrRulePolicy.Version<HrLeaveRuleContent> V(HrLeaveRuleContent content, DateOnly from, Guid? series = null, int revision = 1, DateOnly? to = null) =>
        new(Guid.NewGuid(), series ?? Guid.NewGuid(), revision, from, to, content);

    [Fact]
    public void Every_value_of_a_leave_setting_is_stated_by_the_company()
    {
        Assert.Empty(HrLeaveRulePolicy.Validate(Leave()));
        Assert.Empty(HrLeaveRulePolicy.Validate(Leave(carry: "Limited", limit: 60)));
        Assert.Contains("leave", HrLeaveRulePolicy.Validate(null).Keys);
        Assert.Contains("carryOverMinutes", HrLeaveRulePolicy.Validate(Leave(carry: "Limited")).Keys);
        Assert.Contains("carryOverMinutes", HrLeaveRulePolicy.Validate(Leave(limit: 60)).Keys);
        Assert.Contains("tiers", HrLeaveRulePolicy.Validate(Leave(tiers: (1, 4800))).Keys); // the first year is stated, even as zero
        Assert.Contains("tiers", HrLeaveRulePolicy.Validate(Leave(tiers: [(0, 1), (5, 2), (5, 3)])).Keys);
        Assert.Contains("prorate", HrLeaveRulePolicy.Validate(Leave() with { Prorate = null }).Keys);
        Assert.Contains("countryCode", HrLeaveRulePolicy.Validate(Leave() with { CountryCode = "tur" }).Keys);
        Assert.Equal(Leave(carry: "Limited", limit: 60).Tiers, HrRulePolicy.Read<HrLeaveRuleContent>(HrRulePolicy.Write(Leave(carry: "Limited", limit: 60))).Tiers);
    }

    [Fact]
    public void Each_day_is_governed_by_one_version_and_the_most_specific_setting()
    {
        var series = Guid.NewGuid();
        var first = V(Leave(), D(2026, 1, 1), series); var second = V(Leave(), D(2027, 1, 1), series, 2, D(2027, 6, 30));
        Assert.Equal(first, Assert.Single(HrRulePolicy.InForce([first, second], D(2026, 12, 31))));
        Assert.Equal(second, Assert.Single(HrRulePolicy.InForce([first, second], D(2027, 6, 30))));
        Assert.Empty(HrRulePolicy.InForce([first, second], D(2027, 7, 1))); // a retired series does not fall back to its older version
        Assert.Empty(HrRulePolicy.InForce([first], D(2025, 12, 31)));
        Assert.Equal("hr_rule_start_not_later", HrRulePolicy.SuccessorRejection(D(2026, 1, 1), D(2026, 1, 1)));

        var contract = Guid.NewGuid();
        var country = V(Leave() with { CountryCode = "TR" }, D(2026, 1, 1)); var narrow = V(Leave() with { CountryCode = "TR", ContractTypeId = contract }, D(2026, 1, 1));
        Assert.Equal(narrow, HrLeaveRulePolicy.Select([first, country, narrow], Type, "TR", contract, "Employee").Rule);
        Assert.Equal(country, HrLeaveRulePolicy.Select([first, country, narrow], Type, "TR", null, "Employee").Rule);
        Assert.Equal((null, "hr_leave_rule_missing"), HrLeaveRulePolicy.Select([country], Type, null, null, "Employee"));
        Assert.Equal((null, "hr_leave_rule_missing"), HrLeaveRulePolicy.Select([first], Guid.NewGuid(), null, null, "Employee"));
        Assert.Equal((null, "hr_leave_rule_ambiguous"), HrLeaveRulePolicy.Select([first, V(Leave(), D(2026, 1, 1))], Type, null, null, "Employee"));
    }

    [Fact]
    public void A_retirement_ends_the_whole_setting_and_two_settings_never_govern_the_same_day()
    {
        Guid old = Guid.NewGuid(), next = Guid.NewGuid(); var today = D(2026, 12, 4);
        // The second version was retired before it started; the first one ends with it.
        var first = V(Leave(), D(2026, 1, 1), old); var future = V(Leave(), D(2027, 1, 1), old, 2, today); var later = V(Leave(), D(2026, 12, 5), next);
        Assert.Equal(first, Assert.Single(HrRulePolicy.InForce([first, future], today))); Assert.Empty(HrRulePolicy.InForce([first, future], D(2026, 12, 5))); Assert.Empty(HrRulePolicy.InForce([first, future], D(2027, 1, 1)));
        Assert.Equal(later, Assert.Single(HrRulePolicy.InForce([first, future, later], D(2027, 1, 1))));
        Assert.True(HrRulePolicy.Overlaps([first, future], next, today)); Assert.False(HrRulePolicy.Overlaps([first, future], next, D(2026, 12, 5))); Assert.False(HrRulePolicy.Overlaps([first, future], old, today)); // versions of one setting follow each other
        Assert.True(HrRulePolicy.Overlaps([first], next, D(2030, 1, 1))); Assert.False(HrRulePolicy.Overlaps([V(Leave(), D(2027, 1, 1), old, 1, today)], next, D(2026, 6, 1))); // retired before its first day: it governs nothing
        Assert.Equal((null, "AMBIGUOUS"), HrRulePolicy.Single([first, later], "AMBIGUOUS")); Assert.Equal((first, null), HrRulePolicy.Single([first], "AMBIGUOUS")); Assert.Equal((null, null), HrRulePolicy.Single(Array.Empty<HrRulePolicy.Version<HrLeaveRuleContent>>(), "AMBIGUOUS"));
    }

    [Fact]
    public void A_yearly_grant_is_credited_on_one_day_with_the_seniority_of_that_day()
    {
        var employed = D(2020, 7, 1); var rule = Leave(tiers: [(0, 0), (1, 4800), (5, 6000)]);
        Assert.Equal(0, HrLeaveRulePolicy.Credit(rule, employed, employed, D(2020, 12, 31))); // a written zero
        Assert.Equal(0, HrLeaveRulePolicy.Credit(rule, employed, D(2021, 1, 1), D(2021, 12, 31))); // not one full year on 1 January
        Assert.Equal(4800, HrLeaveRulePolicy.Credit(rule, employed, D(2022, 1, 1), D(2022, 1, 1)));
        Assert.Equal(6000, HrLeaveRulePolicy.Credit(rule, employed, D(2026, 1, 1), D(2026, 12, 31)));
        Assert.Equal(0, HrLeaveRulePolicy.Credit(rule, employed, D(2026, 1, 2), D(2026, 12, 31)));
        Assert.Equal(4800, HrLeaveRulePolicy.Credit(rule with { Basis = "EmploymentYear" }, employed, D(2021, 7, 1), D(2021, 7, 1)));
        // 184 of 366 days of the first calendar year.
        Assert.Equal(4800 * 184 / 366, HrLeaveRulePolicy.Credit(Leave(prorate: true), employed, employed, employed));
        Assert.Equal(4800, HrLeaveRulePolicy.Credit(Leave(), employed, employed, employed));
    }

    [Fact]
    public void Monthly_credits_follow_finished_months_and_add_up_to_the_year()
    {
        var employed = D(2025, 1, 1); var rule = Leave(grant: "Monthly", tiers: (0, 1000));
        Assert.Equal(0, HrLeaveRulePolicy.Credit(rule, employed, D(2026, 1, 1), D(2026, 1, 30)));
        Assert.Equal(83, HrLeaveRulePolicy.Credit(rule, employed, D(2026, 1, 1), D(2026, 1, 31)));
        Assert.Equal(1000, HrLeaveRulePolicy.Credit(rule, employed, D(2026, 1, 1), D(2026, 12, 31)));
        Assert.Equal(1000, HrLeaveRulePolicy.Credit(rule, employed, D(2026, 1, 1), D(2026, 5, 10)) + HrLeaveRulePolicy.Credit(rule, employed, D(2026, 5, 11), D(2026, 12, 31)));
        // A started month counts only by days and only when the company says so.
        Assert.Equal(0, HrLeaveRulePolicy.Credit(Leave(grant: "Monthly", tiers: (0, 1200)), D(2026, 4, 16), D(2026, 4, 16), D(2026, 4, 30)));
        Assert.Equal(50, HrLeaveRulePolicy.Credit(Leave(grant: "Monthly", prorate: true, tiers: (0, 1200)), D(2026, 4, 16), D(2026, 4, 16), D(2026, 4, 30)));
        // An employment year that starts on the last day of a month keeps twelve months.
        Assert.Equal(1000, HrLeaveRulePolicy.Credit(Leave("EmploymentYear", "Monthly", tiers: (0, 1000)), D(2024, 2, 29), D(2025, 2, 28), D(2026, 2, 27)));
    }

    [Theory]
    [InlineData("All", null, 5000, 0)]
    [InlineData("None", null, 5000, 5000)]
    [InlineData("Limited", 2000, 5000, 3000)]
    [InlineData("Limited", 2000, 1500, 0)]
    [InlineData("None", null, -300, 0)]
    public void Only_a_new_leave_year_lets_the_rest_lapse(string carry, int? limit, int unused, int lapsed)
    {
        var rule = Leave(carry: carry, limit: limit);
        Assert.Equal(lapsed, HrLeaveRulePolicy.Lapse(rule, D(2025, 3, 1), D(2026, 1, 1), unused));
        Assert.Equal(0, HrLeaveRulePolicy.Lapse(rule, D(2025, 3, 1), D(2026, 1, 2), unused));
        Assert.Equal(0, HrLeaveRulePolicy.Lapse(rule, D(2026, 1, 1), D(2026, 1, 1), unused)); // the first year has nothing before it
    }

    [Fact]
    public void One_calculation_stops_at_the_year_the_setting_and_the_contract()
    {
        var employed = D(2025, 3, 1); var rule = Leave();
        Assert.Equal(D(2025, 12, 31), HrLeaveRulePolicy.StepEnd(rule, employed, employed, D(2027, 1, 1), null, []));
        Assert.Equal(D(2026, 2, 28), HrLeaveRulePolicy.StepEnd(rule with { Basis = "EmploymentYear" }, employed, employed, D(2027, 1, 1), null, []));
        Assert.Equal(D(2025, 5, 31), HrLeaveRulePolicy.StepEnd(rule, employed, employed, D(2027, 1, 1), null, [D(2025, 6, 1), employed]));
        Assert.Equal(D(2025, 4, 1), HrLeaveRulePolicy.StepEnd(rule, employed, employed, D(2027, 1, 1), D(2025, 4, 1), []));
        Assert.Equal(D(2025, 3, 9), HrLeaveRulePolicy.StepEnd(rule, employed, employed, D(2025, 3, 9), null, []));
    }

    [Fact]
    public void An_opening_cannot_follow_a_calculated_credit()
    {
        Assert.Equal("hr_leave_opening_after_accrual", HrLeaveBalancePolicy.ApprovalRejection("Opening", false, true));
        Assert.Null(HrLeaveBalancePolicy.ApprovalRejection("Adjustment", false, true));
        Assert.Null(HrLeaveBalancePolicy.ApprovalRejection("Accrual", false));
    }
}
