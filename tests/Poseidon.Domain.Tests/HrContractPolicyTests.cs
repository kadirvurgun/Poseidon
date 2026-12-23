using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// SCREENS-HR-CONTRACT / 52.01 Rev6 HR06-HR08 (paragraph:282-319, 971-979, 1041-1052, 1279-1328, 1360-1375).
[Trait("Requirement", "PLAN-1511-5201")]
public sealed class HrContractPolicyTests
{
    private static readonly DateTimeOffset T0 = new(2027, 1, 4, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly D0 = new(2027, 1, 4);
    private static HrContractPolicy.Days D(int from, int? to) => new(D0.AddDays(from), to is { } d ? D0.AddDays(d) : null);
    private static HrPeriod P(int from, int? to) => new(T0.AddDays(from), to is { } d ? T0.AddDays(d) : null);

    [Fact]
    public void Every_author_of_any_version_stays_excluded()
    {
        var authors = HrIndependence.With(HrIndependence.With(["b"], "a"), "b");
        Assert.Equal(["a", "b"], authors);
        Assert.False(HrIndependence.May("b", authors)); Assert.False(HrIndependence.May("a", authors));
        Assert.True(HrIndependence.May("c", authors));
    }

    [Fact]
    public void A_draft_may_miss_its_document_but_not_its_days()
    {
        Assert.Empty(HrContractPolicy.Validate("CT-1", "Primary", D0, D0, null, null)); // one day is a period
        Assert.Equal(["code", "rank", "validFrom"], HrContractPolicy.Validate("two words", "Main", null, null, null, null).Keys);
        Assert.Contains("lastDay", HrContractPolicy.Validate("CT-1", "Primary", D0, D0.AddDays(-1), null, null).Keys);
        Assert.Contains("sourceRef", HrContractPolicy.Validate("CT-1", "Primary", D0, null, "Document", null).Keys);
        Assert.Contains("sourceKind", HrContractPolicy.Validate("CT-1", "Primary", D0, null, "Payroll", "REG-1").Keys);
        Assert.Empty(HrContractPolicy.ValidateType("CT", "FICTIONAL type", null)); // no notice period is assumed
        Assert.Contains("noticeDays", HrContractPolicy.ValidateType("CT", "FICTIONAL type", 0).Keys);
    }

    [Fact]
    public void Days_are_inclusive_and_read_in_the_company_zone()
    {
        Assert.True(D(0, 5).Overlaps(D(5, 9))); Assert.False(D(0, 5).Overlaps(D(6, 9))); Assert.True(D(0, null).Overlaps(D(900, null)));
        Assert.False(D(0, -1).Overlaps(D(-5, 5))); // completely replaced: no day is left
        Assert.True(D(0, null).Covers(D(1, null))); Assert.False(D(0, 9).Covers(D(1, null))); Assert.True(D(0, 9).Covers(D(0, 9)));
        // Midnight in Istanbul is 21:00 UTC of the day before; an end at midnight does not include the new day.
        var midnight = new DateTimeOffset(2027, 1, 3, 21, 0, 0, TimeSpan.Zero);
        Assert.Equal(D0, HrContractPolicy.Day(midnight, "Europe/Istanbul"));
        Assert.Equal(new(D0, D0), HrContractPolicy.EmploymentDays(new(midnight, midnight.AddDays(1)), "Europe/Istanbul"));
    }

    [Theory]
    [InlineData("Active", "Active", "Verified", 10, 20, null)]
    [InlineData("Draft", "Active", "Verified", 10, 20, "hr_employment_not_active")]
    [InlineData("Active", "Retired", "Verified", 10, 20, "hr_contract_type_inactive")]
    [InlineData("Active", "Active", "NotProvided", 10, 20, "hr_contract_evidence_missing")]
    [InlineData("Active", "Active", "PendingVerification", 10, 20, "hr_contract_evidence_not_verified")]
    [InlineData("Active", "Active", "Rejected", 10, 20, "hr_contract_evidence_not_verified")]
    [InlineData("Active", "Active", "Verified", 90, 120, "hr_period_outside_employment")]
    [InlineData("Active", "Active", "Verified", 5, 20, "hr_contract_overlap")]
    public void Approval_needs_an_active_employment_a_checked_document_and_free_days(string employment, string type, string evidence, int from, int to, string? expected)
    {
        Assert.Equal(expected, HrContractPolicy.ActivationRejection(employment, type, D(0, 100), D(from, to), evidence, "Primary", [D(0, 5)]));
        if (expected == "hr_contract_overlap") Assert.Null(HrContractPolicy.ActivationRejection(employment, type, D(0, 100), D(from, to), evidence, "Secondary", [D(0, 5)]));
    }

    [Fact]
    public void A_new_version_replaces_only_an_approved_one_and_shortens_it()
    {
        Assert.Equal("hr_contract_previous_not_active", HrContractPolicy.SuccessorRejection("Renewal", "Draft", D0, D0.AddDays(1)));
        Assert.Equal("hr_contract_previous_not_active", HrContractPolicy.SuccessorRejection("Correction", "Superseded", D0, D0));
        Assert.Equal("hr_contract_renewal_start", HrContractPolicy.SuccessorRejection("Renewal", "Active", D0, D0));
        Assert.Null(HrContractPolicy.SuccessorRejection("Correction", "Active", D0, D0));
        Assert.Equal(D0.AddDays(9), HrContractPolicy.ReplacedLastDay(null, D0.AddDays(10)));
        Assert.Equal(D0.AddDays(5), HrContractPolicy.ReplacedLastDay(D0.AddDays(5), D0.AddDays(10))); // never extended
        Assert.True(new HrContractPolicy.Days(D0, HrContractPolicy.ReplacedLastDay(null, D0)).IsEmpty);
    }

    [Fact]
    public void A_missing_notice_setting_is_shown_as_not_configured_and_never_defaulted()
    {
        Assert.Null(HrContractPolicy.Attention("Active", D(0, null), null, D0));
        Assert.Equal("NoticeNotConfigured", HrContractPolicy.Attention("Active", D(0, 40), null, D0.AddDays(39)));
        Assert.Null(HrContractPolicy.Attention("Active", D(0, 40), 10, D0.AddDays(29)));
        Assert.Equal("EndingSoon", HrContractPolicy.Attention("Active", D(0, 40), 10, D0.AddDays(30)));
        Assert.Equal("Expired", HrContractPolicy.Attention("Active", D(0, 40), null, D0.AddDays(41)));
        Assert.Null(HrContractPolicy.Attention("Terminated", D(0, 40), 10, D0.AddDays(41)));
        Assert.Null(HrContractPolicy.Phase("InReview", D(0, 40), D0));
        Assert.Equal("Upcoming", HrContractPolicy.Phase("Active", D(1, 40), D0)); Assert.Equal("Running", HrContractPolicy.Phase("Active", D(0, 0), D0));
        Assert.Equal("Past", HrContractPolicy.Phase("Superseded", D(0, 4), D0.AddDays(5)));
    }

    [Fact]
    public void An_exit_is_applied_only_after_its_end_with_the_list_that_was_approved()
    {
        Assert.Null(HrMovementPolicy.ExitRejection("Active", P(0, null), T0.AddDays(5), false));
        Assert.Equal("hr_employment_not_active", HrMovementPolicy.ExitRejection("Ended", P(0, null), T0.AddDays(5), false));
        Assert.Equal("hr_transfer_reserved", HrMovementPolicy.ExitRejection("Active", P(0, null), T0.AddDays(5), true));
        Assert.Equal("hr_period_outside_employment", HrMovementPolicy.ExitRejection("Active", P(0, 4), T0.AddDays(5), false));
        Assert.Equal("hr_impact_changed", HrMovementPolicy.ApplyRejection("a", "b", false, T0, T0));
        Assert.Equal("hr_active_assignment_at_exit", HrMovementPolicy.ApplyRejection("a", "a", true, T0, T0));
        Assert.Equal("hr_effective_in_future", HrMovementPolicy.ApplyRejection("a", "a", false, T0.AddMinutes(1), T0));
        Assert.Null(HrMovementPolicy.ApplyRejection("a", "a", false, T0, T0));
        Assert.Equal("hr_exit_end_reached", HrMovementPolicy.ExitCancellationRejection(T0, T0, false));
        Assert.Null(HrMovementPolicy.ExitCancellationRejection(T0, T0, true)); Assert.Null(HrMovementPolicy.ExitCancellationRejection(T0.AddDays(1), T0, false));
    }

    [Fact]
    public void The_decided_list_is_independent_of_order_but_not_of_content()
    {
        HrMovementPolicy.Dependant leave = new("LeaveRequest", Guid.NewGuid(), "Approved", T0, T0.AddDays(2), false), plan = new("Assignment", Guid.NewGuid(), "Planned", T0, T0.AddDays(9), false);
        string Text(params HrMovementPolicy.Dependant[] items) => HrMovementPolicy.Canonical(T0, ["e|1|Active"], items);
        Assert.Equal(Text(leave, plan), Text(plan, leave));
        Assert.NotEqual(Text(leave, plan), Text(leave));
        Assert.NotEqual(Text(leave), Text(leave with { State = "Cancelled" }));
        Assert.NotEqual(Text(leave), HrMovementPolicy.Canonical(T0, ["e|2|Active"], [leave]));
    }

    [Fact]
    public void A_transfer_joins_two_companies_of_one_person_at_one_instant()
    {
        Guid person = Guid.NewGuid(), a = Guid.NewGuid(), b = Guid.NewGuid();
        string? Check(string source = "Active", string target = "Draft", Guid? other = null, Guid? company = null, int from = 10, int? end = null) =>
            HrMovementPolicy.TransferRejection(source, P(0, end), person, a, target, P(from, null), other ?? person, company ?? b);
        Assert.Null(Check()); Assert.Null(Check(end: 10));
        Assert.Equal("hr_transfer_other_person", Check(other: Guid.NewGuid()));
        Assert.Equal("hr_transfer_same_company", Check(company: a));
        Assert.Equal("hr_employment_not_active", Check(source: "Draft"));
        Assert.Equal("hr_transfer_target_not_draft", Check(target: "Active"));
        Assert.Equal("hr_period_outside_employment", Check(from: 0)); Assert.Equal("hr_period_outside_employment", Check(end: 9));
        Assert.Equal(["reasonCode", "checklistRef"], HrMovementPolicy.Validate("Dismissal", "two words", "checklistRef", false).Keys);
    }
}
