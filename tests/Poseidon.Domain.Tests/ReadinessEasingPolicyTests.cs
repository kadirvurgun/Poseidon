using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// Safety decision of 16.12.2026: a change by one person that asks less of the readiness checks waits for a second person.
[Trait("Requirement", "NP-01")]
[Trait("Requirement", "NP-02")]
public sealed class ReadinessEasingPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 9, 0, 0, TimeSpan.Zero); private static readonly Guid Asset = Guid.NewGuid(), Job = Guid.NewGuid();
    private static MaintenanceInputs Calendar(int daysAgo, string interval = "30", string criticality = "NonCritical") => new("Calendar", interval, "day", LastDoneDate: new DateOnly(2026, 12, 16).AddDays(-daysAgo), TimeZone: "UTC", Provenance: "FICTIONAL", Criticality: criticality);
    private static readonly MaintenanceInputs Alarm = new("Condition", TimeZone: "UTC", Provenance: "FICTIONAL", Criticality: "NonCritical", MeasurementPointId: Asset, TriggerOn: "ALARM");
    private static PlanBefore Plan(MaintenanceInputs x, long revision = 1, Guid? asset = null, Guid? job = null) => new(revision, asset ?? Asset, job ?? Job, x);
    private static bool Eases(PlanBefore b, PlanBefore n, DateTimeOffset? at = null, bool critical = false, bool still = false) =>
        ReadinessEasingPolicy.PlanEases(b, critical, MaintenanceCalculation.Evaluate(b.Inputs, at ?? Now), n, still, MaintenanceCalculation.Evaluate(n.Inputs, at ?? Now));

    [Fact]
    public void A_plan_asks_less_when_its_work_moves_away_in_time_place_or_importance()
    {
        var plan = Plan(Calendar(29));
        foreach (var less in new[] { Plan(Calendar(2)), Plan(Calendar(29, "300")), Plan(Calendar(29), asset: Guid.NewGuid()), Plan(Calendar(29), job: Guid.NewGuid()) })
        { Assert.True(Eases(plan, less)); Assert.True(Eases(plan, less, Now.AddDays(5))); Assert.True(ReadinessEasingPolicy.PlanMayEase(plan, less)); }
        Assert.True(Eases(plan, plan, critical: true)); Assert.False(Eases(plan, plan, critical: true, still: true)); Assert.True(ReadinessEasingPolicy.PlanMayEase(plan, Plan(Calendar(29, criticality: "Unknown"))));
        // The alarm plan that becomes a calendar plan, also while the alarm is not known; the other way round it is unclear now, and less once the date is reached.
        Assert.True(Eases(Plan(Alarm), plan)); Assert.True(ReadinessEasingPolicy.PlanMayEase(plan, Plan(Alarm))); Assert.False(Eases(plan, Plan(Alarm))); Assert.True(Eases(plan, Plan(Alarm), Now.AddDays(5)));
        foreach (var more in new[] { plan, Plan(Calendar(40)), Plan(Calendar(29, "10")), Plan(Calendar(29) with { ApplicableRequirement = "FICTIONAL note" }) })
        { Assert.False(Eases(plan, more)); Assert.False(Eases(plan, more, Now.AddDays(90))); Assert.False(ReadinessEasingPolicy.PlanMayEase(plan, more)); }
        // Unclear before and not due now is less; due before and unclear now as well.
        Assert.True(Eases(Plan(new("Calendar", Provenance: "FICTIONAL", TimeZone: "UTC")), plan)); Assert.True(Eases(Plan(Calendar(90)), Plan(new("Calendar", Provenance: "FICTIONAL", TimeZone: "UTC"))));
    }

    [Fact]
    public void An_exact_return_by_the_same_person_waits_for_nobody_and_any_other_edit_in_between_does()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(); PlanBefore first = Plan(Calendar(29), 4), second = Plan(Calendar(2), 5), back = Plan(Calendar(29), 6);
        Assert.Empty(ReadinessEasingPolicy.InForce([(first, a), (second, a)], back)); Assert.Equal(2, ReadinessEasingPolicy.InForce([(first, a), (second, b)], back).Length); Assert.Equal(2, ReadinessEasingPolicy.InForce([(first, null), (second, null)], back).Length);
        // Somebody asked for more in between (a revision without a waiting change): that counts too.
        Assert.Equal(2, ReadinessEasingPolicy.InForce([(first, a), (second with { Revision = 6 }, a)], back with { Revision = 7 }).Length); Assert.Single(ReadinessEasingPolicy.InForce([(first, a)], second));
    }

    [Fact]
    public void Verified_work_answers_for_the_date_and_not_for_the_interval()
    {
        var done = ReadinessEasingPolicy.Worked(Calendar(90), Calendar(1), Now); Assert.Equal((new DateOnly(2026, 12, 16), "30"), (done.LastDoneDate, done.IntervalValue));
        Assert.False(Eases(Plan(done), Plan(Calendar(1)))); Assert.True(Eases(Plan(done), Plan(Calendar(1, "300"))));
        Assert.Equal("5000", ReadinessEasingPolicy.Worked(new("Meter", "250", LastDoneMeter: "1000"), new("Meter", "250", LastDoneMeter: "5000"), Now).LastDoneMeter);
    }

    [Fact]
    public void The_strictest_state_counts()
    {
        Assert.True(ReadinessEasingPolicy.Stricter(new("Due", ""), new("ReviewRequired", ""))); Assert.True(ReadinessEasingPolicy.Stricter(new("ReviewRequired", ""), new("NotDue", ""))); Assert.False(ReadinessEasingPolicy.Stricter(new("Due", ""), new("Due", "")));
        Assert.True(ReadinessEasingPolicy.Stricter(new("NotDue", "", new(2027, 1, 1)), new("NotDue", "", new(2027, 2, 1)))); Assert.False(ReadinessEasingPolicy.Stricter(new("NotDue", "", new(2027, 2, 1)), new("NotDue", "", new(2027, 1, 1))));
        Assert.Equal("CRITICAL", new[] { "STANDARD", "UNKNOWN", "CRITICAL", "IMPORTANT" }.Aggregate(ReadinessEasingPolicy.StricterCriticality)); Assert.Equal("UNKNOWN", ReadinessEasingPolicy.StricterCriticality("STANDARD", "UNKNOWN"));
        Assert.True(ReadinessEasingPolicy.SeverityRank("UNASSESSED") > ReadinessEasingPolicy.SeverityRank("LOW")); Assert.True(ReadinessEasingPolicy.SeverityRank("HIGH") > ReadinessEasingPolicy.SeverityRank("MEDIUM"));
        Assert.True(ReadinessEasingPolicy.StockRank("LOW_STOCK") > ReadinessEasingPolicy.StockRank("STOCK_UNKNOWN")); Assert.True(ReadinessEasingPolicy.StockRank("STOCK_UNKNOWN") > ReadinessEasingPolicy.StockRank("ABOVE_MINIMUM"));
    }

    [Fact]
    public void A_crew_requirement_asks_less_when_it_is_retired_weakened_narrowed_or_shorter()
    {
        var b = new RequirementBefore(Asset, "MEDICAL", "FICTIONAL", true, 24, null, null, Job, null, "L2", "FICTIONAL", "ACTIVE", new(2026, 1, 1), null);
        foreach (var less in new[] { b with { Status = "RETIRED" }, b with { Mandatory = false }, b with { ValidityMonths = null }, b with { ValidityMonths = 60 }, b with { VesselTypeScope = "TUG" }, b with { CargoScope = "OIL" }, b with { CompetenceLinkId = null },
            b with { RequiredLevel = "L1" }, b with { RenewalRule = null }, b with { Reference = "OTHER" }, b with { EffectiveFrom = new(2027, 1, 1) }, b with { EffectiveTo = new(2026, 12, 1) }, b with { PositionId = Job } }) Assert.True(ReadinessEasingPolicy.RequirementEases(b, less), less.ToString());
        Assert.True(ReadinessEasingPolicy.RequirementEases(b, null));
        foreach (var more in new[] { b, b with { ValidityMonths = 12 }, b with { EffectiveFrom = new(2025, 1, 1) }, b with { EffectiveFrom = null }, b with { FamiliarizationLinkId = Job } }) Assert.False(ReadinessEasingPolicy.RequirementEases(b, more), more.ToString());
        Assert.False(ReadinessEasingPolicy.RequirementEases(b with { Status = "RETIRED" }, b)); Assert.False(ReadinessEasingPolicy.RequirementEases(b with { Mandatory = false, VesselTypeScope = "TUG" }, b));
    }

    [Fact]
    public void A_spare_reports_more_only_with_a_lower_minimum_or_more_stock_than_expected()
    {
        static CriticalSpareContent Spare(string? min, string? count, string criticality = "CRITICAL_DECLARED", string unit = "pcs") => new(new("FICTIONAL", "FICTIONAL", unit, criticality, null, min), count == null ? null : new(count, Now.AddHours(-1)));
        var b = Spare("2", "5"); SpareConsumption[] used = [new(Guid.NewGuid(), "3", Now.AddMinutes(-30))];
        foreach (var less in new[] { Spare("1", "5"), Spare(null, "5"), Spare("2", "6"), Spare("2", "5", "NON_CRITICAL_DECLARED"), Spare("2", "5", "UNKNOWN"), Spare("2", "5", unit: "box") }) Assert.True(CriticalSparePolicy.MayEase(b, less, []));
        foreach (var same in new[] { b, Spare("3", "5"), Spare("2", "4"), Spare("2", null) }) Assert.False(CriticalSparePolicy.MayEase(b, same, []));
        // Three of the five were used: a new count of four is more than the two that were left. Without a count, or when the use is not known, a count is a statement of one person.
        CriticalSpareContent Counted(string n) => b with { Count = new(n, Now) }; Assert.True(CriticalSparePolicy.MayEase(b, Counted("4"), used)); Assert.False(CriticalSparePolicy.MayEase(b, Counted("2"), used)); Assert.True(CriticalSparePolicy.MayEase(Spare("2", null), b, [])); Assert.True(CriticalSparePolicy.MayEase(b, Counted("2"), null));
    }

    [Fact]
    public void A_person_who_took_no_part_confirms_with_a_reason()
    {
        const string why = "FICTIONAL looked at it"; Assert.Null(ReadinessEasingPolicy.Confirm(true, why, false)); Assert.Equal("separation_of_duties", ReadinessEasingPolicy.Confirm(true, why, true));
        Assert.Equal("invalid_state", ReadinessEasingPolicy.Confirm(false, why, false)); foreach (var bad in new[] { null, "", "   too short ".Trim()[..5], new string('x', 2001) }) Assert.Equal("invalid_reason", ReadinessEasingPolicy.Confirm(true, bad, false));
    }

    [Fact]
    public void Two_contexts_of_one_person_give_the_worse_state_and_all_reasons()
    {
        static CrewEligibilityResult R(string state, string reason) => new(Guid.Empty, null, state, [new(reason, "COMPETENCE", state)], [], []);
        var worse = CrewEligibilityPolicy.Stricter(R(CrewEligibilityStates.Eligible, "A"), R(CrewEligibilityStates.NotEligible, "B")); Assert.Equal((CrewEligibilityStates.NotEligible, 2), (worse.State, worse.Reasons.Length));
        Assert.Equal(CrewEligibilityStates.ReviewRequired, CrewEligibilityPolicy.Stricter(R(CrewEligibilityStates.ReviewRequired, "A"), R(CrewEligibilityStates.Eligible, "B")).State);
    }
}
