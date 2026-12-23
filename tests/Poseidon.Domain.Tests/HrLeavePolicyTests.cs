using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// SCREENS-HR-LEAVE / 52.01 Rev6 HR09 (paragraph:345-401, 980-982, 1403-1422, 1454-1545).
[Trait("Requirement", "PLAN-1511-5201")]
public sealed class HrLeavePolicyTests
{
    private static readonly DateTimeOffset T0 = new(2027, 1, 4, 0, 0, 0, TimeSpan.Zero);
    private static HrPeriod P(int from, int? to) => new(T0.AddDays(from), to is { } d ? T0.AddDays(d) : null);
    private static readonly HrLeavePolicy.Balance Unconfigured = new(null, 0, 0, 0);
    private static string? Plan(string employment = "Active", string type = "Active", string mode = "None", int? minutes = null, HrLeavePolicy.Balance? balance = null, params HrPeriod[] other) =>
        HrLeavePolicy.PlanRejection(employment, P(-100, 100), P(10, 15), type, mode, minutes, balance ?? Unconfigured, other);

    [Fact]
    public void Leave_dates_are_whole_minutes_and_working_time_is_declared_inside_the_period()
    {
        Assert.Empty(HrLeavePolicy.ValidatePlan(T0, T0.AddDays(5), "Europe/Istanbul", 2400, false));
        Assert.Empty(HrLeavePolicy.ValidatePlan(T0, T0.AddDays(5), "UTC", null, true)); // a draft may be incomplete
        Assert.Equal(["fromAt", "toAt", "zoneId", "personInformed"], HrLeavePolicy.ValidatePlan(null, null, "Mars/Base", null, null).Keys);
        Assert.Contains("fromAt", HrLeavePolicy.ValidatePlan(T0.AddSeconds(1), T0.AddDays(1), "UTC", null, true).Keys);
        Assert.Contains("toAt", HrLeavePolicy.ValidatePlan(T0, T0, "UTC", null, true).Keys);
        Assert.Contains("declaredMinutes", HrLeavePolicy.ValidatePlan(T0, T0.AddHours(1), "UTC", 61, true).Keys);
        Assert.Contains("declaredMinutes", HrLeavePolicy.ValidatePlan(T0, T0.AddHours(1), "UTC", 0, true).Keys);
    }

    [Fact]
    public void Plan_is_checked_against_employment_type_and_other_leave()
    {
        Assert.Null(Plan());
        Assert.Equal("hr_employment_not_active", Plan(employment: "Ended"));
        Assert.Equal("hr_period_outside_employment", HrLeavePolicy.PlanRejection("Active", P(12, null), P(10, 15), "Active", "None", null, Unconfigured, []));
        Assert.Equal("hr_leave_type_inactive", Plan(type: "Retired"));
        Assert.Equal("hr_leave_overlap", Plan(other: P(14, 20)));
        Assert.Null(Plan(other: P(15, 20))); // half-open periods may touch
    }

    [Fact]
    public void An_unconfigured_balance_is_neither_zero_nor_unlimited()
    {
        Assert.False(Unconfigured.Configured);
        Assert.Equal("hr_leave_minutes_required", Plan(mode: "CompanyLedger"));
        Assert.Equal("hr_leave_balance_not_configured", Plan(mode: "CompanyLedger", minutes: 60));
        HrLeavePolicy.Balance Held(long credited, long reserved, long used) => new(T0, credited, reserved, used);
        Assert.Null(Plan(mode: "CompanyLedger", minutes: 60, balance: Held(100, 20, 20)));
        Assert.Equal("hr_leave_balance_insufficient", Plan(mode: "CompanyLedger", minutes: 61, balance: Held(100, 20, 20)));
        Assert.Equal("hr_leave_balance_insufficient", Plan(mode: "CompanyLedger", minutes: 1, balance: Held(0, 0, 0)));
        Assert.Equal("hr_leave_before_opening", Plan(mode: "CompanyLedger", minutes: 1, balance: new(T0.AddDays(11), 100, 0, 0)));
    }

    [Fact]
    public void Decisions_are_independent_and_started_leave_is_not_cancelled()
    {
        Assert.False(HrLeavePolicy.Independent("a", "b", null, "a"));
        Assert.True(HrLeavePolicy.Independent("a", "b", null));
        Assert.Null(HrLeavePolicy.CancellationRejection(T0, T0.AddMinutes(-1)));
        Assert.Equal("hr_leave_started", HrLeavePolicy.CancellationRejection(T0, T0));
        Assert.Equal("separation_of_duties", HrLeavePolicy.TypeActivationRejection("Active", "a", "a"));
        Assert.Equal("hr_legal_entity_inactive", HrLeavePolicy.TypeActivationRejection("Draft", "a", "b"));
        Assert.Null(HrLeavePolicy.TypeActivationRejection("Active", "a", "b"));
        Assert.False(HrLeavePolicy.CanTransitionType("Retired", "Active"));
    }

    [Theory]
    [InlineData("Approved", -1, "Upcoming")]
    [InlineData("CancelRequested", 0, "Running")]
    [InlineData("Approved", 5, "Past")]
    [InlineData("Submitted", 0, null)]
    public void Phase_is_only_the_calendar_position_of_an_approved_plan(string state, int day, string? expected) =>
        Assert.Equal(expected, HrLeavePolicy.Phase(state, P(0, 5), T0.AddDays(day)));

    [Fact]
    public void Balance_entries_need_a_kind_a_past_date_and_one_approved_opening()
    {
        Dictionary<string, string[]> Entry(string? kind, int? minutes, string? reference = "REG-1") => HrLeaveBalancePolicy.Validate(kind, minutes, T0, "Document", reference, T0);
        Assert.Empty(Entry("Opening", 0)); // zero is a recorded answer
        Assert.Empty(Entry("Adjustment", -60));
        Assert.Contains("minutes", Entry("Opening", -1).Keys);
        Assert.Contains("minutes", Entry("Adjustment", 0).Keys);
        Assert.Contains("minutes", Entry("Adjustment", int.MinValue).Keys);
        Assert.Contains("kind", Entry("Accrual", 1).Keys);
        Assert.Contains("asOf", HrLeaveBalancePolicy.Validate("Opening", 1, T0.AddMinutes(1), "Document", "REG-1", T0).Keys);
        Assert.Equal("hr_leave_opening_exists", HrLeaveBalancePolicy.ApprovalRejection("Opening", true));
        Assert.Equal("hr_leave_balance_not_configured", HrLeaveBalancePolicy.ApprovalRejection("Adjustment", false));
        Assert.Null(HrLeaveBalancePolicy.ApprovalRejection("Adjustment", true));
    }

    [Theory]
    [InlineData("HR/2027-14", true)]
    [InlineData("has flu since monday", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void A_reference_is_a_code_and_never_a_description(string? value, bool valid) => Assert.Equal(valid, HrLeavePolicy.ValidReference(value));

    [Fact]
    public void Absence_is_a_past_fact_with_a_non_medical_category()
    {
        Dictionary<string, string[]> Fact(Guid? leave, DateTimeOffset from, DateTimeOffset? to, string category) => HrAbsencePolicy.Validate(leave, from, to, "UTC", category, "UserDeclared", "REG-2", T0);
        Assert.Empty(Fact(null, T0.AddDays(-1), null, "NotProvided"));
        Assert.Empty(Fact(Guid.NewGuid(), T0.AddDays(-2), T0.AddDays(-1), "ApprovedLeave"));
        Assert.Contains("leaveRequestId", Fact(null, T0.AddDays(-1), null, "ApprovedLeave").Keys);
        Assert.Contains("leaveRequestId", Fact(Guid.NewGuid(), T0.AddDays(-1), null, "Personal").Keys);
        Assert.Contains("actualFrom", Fact(null, T0.AddMinutes(1), null, "Other").Keys);
        Assert.Contains("actualTo", Fact(null, T0.AddDays(-1), T0.AddMinutes(1), "Other").Keys);
        Assert.Contains("reasonCategory", Fact(null, T0.AddDays(-1), null, "Sickness").Keys);
    }

    [Fact]
    public void Verified_absences_of_one_person_never_overlap_and_an_open_one_has_no_end()
    {
        Assert.Null(HrAbsencePolicy.VerificationRejection(P(5, 6), [P(0, 5)]));
        Assert.Equal("hr_absence_overlap", HrAbsencePolicy.VerificationRejection(P(5, 6), [P(0, null)]));
        Assert.Equal("hr_absence_overlap", HrAbsencePolicy.VerificationRejection(P(5, null), [P(50, 51)]));
    }
}
