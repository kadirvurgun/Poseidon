using Poseidon.Domain;
using Xunit;
namespace Poseidon.Domain.Tests;

// NP-01: the emergency category of the departure gate and the company list of required certificates. FICTIONAL facts only.
[Trait("Requirement", "NP-01")]
public sealed class EmergencyReadinessPolicyTests
{
    private static readonly DateOnly Today = new(2026, 12, 15), To = new(2026, 12, 20);
    private static readonly Guid Rule = Guid.NewGuid(); private static readonly Guid[] People = [.. Enumerable.Range(0, 8).Select(_ => Guid.NewGuid())];
    private static EmergencyScenarioFact Scenario(string s) => new(s, Guid.NewGuid(), 4, "APPROVED", Today.AddDays(-60), 30, Guid.NewGuid(), 5, Today.AddDays(-5), true, "MET", ["PASS"], [], [Duty(true), Duty(false)], []);
    private static EmergencyDutyFact Duty(bool critical, int? from = -30, int? to = 30, bool found = true, bool person = true) => new("D", critical, person ? Guid.NewGuid() : null, found, from is { } f ? Today.AddDays(f) : null, to is { } t ? Today.AddDays(t) : null);
    private static PlannedDrillFact Plan(int day, bool listed = true) => new(Guid.NewGuid(), 1, Today.AddDays(day), listed);
    private static EmergencyFacts Complete(Func<EmergencyScenarioFact, EmergencyScenarioFact>? fire = null) => new([.. SafetyRecordPolicy.Scenarios.Select(s => s == "FIRE" && fire != null ? fire(Scenario(s)) : Scenario(s))], Rule, 2,
        new(People, null, new Dictionary<string, Guid[]> { ["FIRE"] = People, ["ABANDON_SHIP"] = People }));
    private static readonly DepartureCheck[] Certificates = CertificateInventoryPolicy.Checks(Rule, 1, [new("FIC_SAFETY", null, Guid.NewGuid(), 1)]);
    // The real policies of this package, and a pass of the owning modules that it does not touch.
    private static DepartureOutcome Outcome(EmergencyFacts facts, DepartureCheck[]? certificates = null, DateOnly? to = null) => DepartureReadinessEngine.Evaluate([.. EmergencyReadinessPolicy.Checks(facts, Today, to ?? To, Today), .. certificates ?? Certificates,
        .. new[] { "crew", "technical", "safety" }.Select(c => new DepartureCheck(c, DepartureReadinessEngine.Pass, "FICTIONAL_PASS"))], Today, to ?? To, DepartureReadinessEngine.Current);
    private static string? Release(DepartureOutcome o) => DepartureDecisionPolicy.Refusal("RELEASE", o.State, o.Mode, "FICTIONAL reason of the Master");

    [Fact]
    public void Complete_facts_are_ready_and_the_Master_can_release()
    {
        var o = Outcome(Complete()); Assert.Equal(DepartureReadinessEngine.Ready, o.State); Assert.Empty(o.Why); Assert.Null(Release(o));
        // The engine itself still decides nothing.
        Assert.Equal(DepartureReadinessEngine.DecisionAuthority, o.Decision);
    }

    public static TheoryData<string, string, string> Gaps() => new()
    {
        { "list", "UNKNOWN", "MUSTER_LIST_NOT_APPROVED:FIRE" }, { "review", "UNKNOWN", "MUSTER_LIST_IN_REVIEW:FIRE" }, { "future", "UNKNOWN", "MUSTER_LIST_NOT_IN_EFFECT:FIRE" }, { "interval", "UNKNOWN", "DRILL_INTERVAL_MISSING:FIRE" },
        { "never", "FAIL", "DRILL_NEVER_HELD:FIRE" }, { "overdue", "FAIL", "DRILL_OVERDUE:FIRE" }, { "window", "CONDITIONAL", "DRILL_DUE_DURING_VOYAGE:FIRE" }, { "oldlist", "UNKNOWN", "DRILL_NOT_ON_APPROVED_LIST:FIRE" },
        { "noequipment", "UNKNOWN", "DRILL_EQUIPMENT_NOT_RECORDED:FIRE" }, { "left", "FAIL", "MUSTER_CRITICAL_PERSON_NOT_ON_BOARD:FIRE" }, { "notyet", "FAIL", "MUSTER_CRITICAL_PERSON_NOT_ON_BOARD:FIRE" }, { "leaves", "CONDITIONAL", "MUSTER_PERSON_LEAVES_DURING_VOYAGE:FIRE" },
        { "otherleft", "UNKNOWN", "MUSTER_PERSON_NOT_ON_BOARD:FIRE" }, { "notfound", "UNKNOWN", "MUSTER_PERSON_PERIOD_UNKNOWN:FIRE" }, { "nodates", "UNKNOWN", "MUSTER_PERSON_PERIOD_UNKNOWN:FIRE" }, { "open", "UNKNOWN", "MUSTER_CRITICAL_DUTY_OPEN:FIRE" },
        { "noduty", "UNKNOWN", "MUSTER_DUTY_NOT_RECORDED:FIRE" }, { "dutyunread", "UNKNOWN", "MUSTER_DUTY_SOURCE_UNAVAILABLE:FIRE" }, { "partial", "CONDITIONAL", "DRILL_OBJECTIVES_NOT_MET:FIRE" }, { "equipment", "CONDITIONAL", "DRILL_EQUIPMENT_NOT_PASSED:FIRE" }, { "critical", "FAIL", "DRILL_CRITICAL_FINDING_OPEN:FIRE" },
        { "undetermined", "UNKNOWN", "DRILL_FINDING_CRITICALITY_UNDETERMINED:FIRE" }, { "missing", "UNKNOWN", "EMERGENCY_SCENARIO_NOT_READ:FIRE" }, { "truncated", "UNKNOWN", "DRILL_RECORD_LIMIT_EXCEEDED" },
        { "crewunread", "UNKNOWN", "CREW_DRILL_ACCESS_REQUIRED" }, { "nocrew", "UNKNOWN", "CREW_ON_BOARD_NOT_RECORDED" }, { "quarter", "CONDITIONAL", "CREW_DRILL_REQUIRED_WITHIN_24_HOURS_OF_SAILING" }
    };

    [Theory, MemberData(nameof(Gaps))]
    public void Every_single_missing_fact_refuses_the_release_and_names_itself(string gap, string result, string reason)
    {
        var facts = gap switch
        {
            "list" => Complete(s => s with { ListId = null, ListRevision = null, ListState = null, ListEffectiveFrom = null }), "review" => Complete(s => s with { ListState = "IN_REVIEW" }), "future" => Complete(s => s with { ListEffectiveFrom = Today.AddDays(1) }),
            "interval" => Complete(s => s with { IntervalDays = null }), "never" => Complete(s => s with { DrillId = null, DrillRevision = null, DrilledOn = null, DrillResult = null }), "overdue" => Complete(s => s with { DrilledOn = Today.AddDays(-31) }),
            "window" => Complete(s => s with { DrilledOn = Today.AddDays(-28) }), "oldlist" => Complete(s => s with { OnApprovedList = false }), "partial" => Complete(s => s with { DrillResult = "PARTLY_MET" }), "equipment" => Complete(s => s with { EquipmentResults = ["PASS", "FAIL"] }), "noequipment" => Complete(s => s with { EquipmentResults = [] }),
            "left" => Complete(s => s with { Duties = [Duty(false), Duty(true, to: 0)] }), "notyet" => Complete(s => s with { Duties = [Duty(true, from: 1)] }), "leaves" => Complete(s => s with { Duties = [Duty(true, to: 5)] }), "otherleft" => Complete(s => s with { Duties = [Duty(true), Duty(false, to: -1)] }),
            "notfound" => Complete(s => s with { Duties = [Duty(true, found: false)] }), "nodates" => Complete(s => s with { Duties = [Duty(true, from: null)] }), "open" => Complete(s => s with { Duties = [Duty(true, person: false)] }),
            "noduty" => Complete(s => s with { Duties = [] }), "dutyunread" => Complete(s => s with { Duties = null }),
            "critical" => Complete(s => s with { Findings = [new(Guid.NewGuid(), 1, "CRITICAL", false)] }), "undetermined" => Complete(s => s with { Findings = [new(Guid.NewGuid(), 1, "UNDETERMINED", false)] }),
            "missing" => Complete() with { Scenarios = [.. Complete().Scenarios.Where(s => s.Scenario != "FIRE")] }, "truncated" => Complete() with { Truncated = true },
            "crewunread" => Complete() with { Crew = new(null, "CREW_DRILL_ACCESS_REQUIRED", new Dictionary<string, Guid[]>()) }, "nocrew" => Complete() with { Crew = new([], null, new Dictionary<string, Guid[]>()) },
            _ => Complete() with { Crew = new(People, null, new Dictionary<string, Guid[]> { ["FIRE"] = People, ["ABANDON_SHIP"] = [.. People.Take(5)] }) }
        };
        var o = Outcome(facts); Assert.Equal("departure_release_not_permitted", Release(o));
        var why = Assert.Single(o.Why, w => w.Reason == reason); Assert.Equal((result, "emergency"), (why.Result, why.Category)); Assert.NotNull(why.SourceKind);
        // Only this fact is missing: nothing else is reported.
        Assert.Single(o.Why);
    }

    [Fact]
    public void A_quarter_of_the_crew_is_the_limit_and_one_more_person_needs_a_drill()
    {
        // SOLAS III/19.3.2 says "more than 25%": two of eight is allowed, three is not.
        Assert.False(EmergencyReadinessPolicy.AboveQuarter(2, 8)); Assert.True(EmergencyReadinessPolicy.AboveQuarter(3, 8)); Assert.False(EmergencyReadinessPolicy.AboveQuarter(0, 1)); Assert.True(EmergencyReadinessPolicy.AboveQuarter(1, 3));
        var six = Complete() with { Crew = new(People, null, new Dictionary<string, Guid[]> { ["FIRE"] = People, ["ABANDON_SHIP"] = [.. People.Take(6)] }) }; Assert.Null(Release(Outcome(six)));
    }

    [Fact]
    public void A_drill_due_on_the_last_day_is_still_current_and_a_closed_or_minor_finding_does_not_block()
    {
        Assert.Null(Release(Outcome(Complete(s => s with { DrilledOn = To.AddDays(-30) }))));
        Assert.Null(Release(Outcome(Complete(s => s with { Findings = [new(Guid.NewGuid(), 1, "CRITICAL", true), new(Guid.NewGuid(), 1, "NONCRITICAL", false)] }))));
        // A due day before a later departure is named as such.
        Assert.Contains(EmergencyReadinessPolicy.Checks(Complete(s => s with { DrilledOn = Today.AddDays(-28) }), Today.AddDays(4), To.AddDays(4), Today), c => c.Reason == "DRILL_DUE_BEFORE_DEPARTURE:FIRE");
    }

    // QA finding 7: a voyage that is longer than the interval of a drill.
    [Fact]
    public void A_long_voyage_can_be_released_when_every_drill_due_on_the_way_is_planned_before_its_last_day()
    {
        // Last drill five days ago, every 30 days: due on day 25, and the voyage takes 70 days.
        var to = Today.AddDays(70); EmergencyScenarioFact Long(EmergencyScenarioFact s, params PlannedDrillFact[] plans) => s with { Planned = plans, Duties = [Duty(true, to: 90)] };
        string? Result(params PlannedDrillFact[] fire) { var facts = new EmergencyFacts([.. SafetyRecordPolicy.Scenarios.Select(s => Long(Scenario(s), s == "FIRE" ? fire : [Plan(20), Plan(45)]))], Rule, 2, Complete().Crew); return Release(Outcome(facts, to: to)); }
        Assert.Null(Result(Plan(20), Plan(45))); Assert.Null(Result(Plan(24), Plan(53)));
        foreach (var plans in new[] { new PlannedDrillFact[] { }, [Plan(20)], [Plan(25), Plan(45)], [Plan(20), Plan(50)], [Plan(-1), Plan(45)], [Plan(20, false), Plan(45)], [Plan(20), Plan(39)] }) Assert.Equal("departure_release_not_permitted", Result(plans));
        // A plan never makes a drill current that is already overdue at departure.
        Assert.Contains(EmergencyReadinessPolicy.Checks(Complete(s => s with { DrilledOn = Today.AddDays(-28), Planned = [Plan(1)] }), Today.AddDays(4), To, Today), c => c.Reason == "DRILL_DUE_BEFORE_DEPARTURE:FIRE");
    }

    // QA finding 9: the question is asked today, whatever day the request names.
    [Fact]
    public void A_departure_day_in_the_past_is_judged_with_the_facts_of_today()
    {
        Assert.Equal(Today, EmergencyReadinessPolicy.Departure(Today.AddDays(-9), Today)); Assert.Equal(Today.AddDays(9), EmergencyReadinessPolicy.Departure(Today.AddDays(9), Today));
        var facts = Complete(s => s with { Duties = [Duty(true, to: -2)] });
        Assert.Contains(EmergencyReadinessPolicy.Checks(facts, Today.AddDays(-9), To, Today), c => c.Reason == "MUSTER_CRITICAL_PERSON_NOT_ON_BOARD:FIRE");
    }

    // Second safety QA, B1: what one person takes out of a held drill stays a question, and only an independent review answers it.
    [Fact]
    public void A_finding_that_one_person_removed_or_weakened_is_still_a_question()
    {
        static DrillFinding F(string text, string criticality) => new(text, criticality, null, null); static bool Open(DrillFinding f) => false;
        static DrillContent D(params DrillFinding[] findings) => new("FIRE", null, null, null, null, null, null, null, [], [], null, null, null, null, findings, true, null, [], null);
        var pump = F("FICTIONAL pump", "CRITICAL"); var before = D(pump, F("FICTIONAL paint", "NONCRITICAL"));
        Assert.Empty(EmergencyReadinessPolicy.Removed([before], before, Open)); Assert.Empty(EmergencyReadinessPolicy.Removed([before], null, f => f.Text == pump.Text));
        Assert.Equal([pump], EmergencyReadinessPolicy.Removed([before], D(), Open)); Assert.Equal([pump], EmergencyReadinessPolicy.Removed([before, D()], null, Open));
        Assert.Equal([pump], EmergencyReadinessPolicy.Removed([before], D(F("FICTIONAL pump", "NONCRITICAL")), Open)); Assert.Equal([pump], EmergencyReadinessPolicy.Removed([before], D(F("FICTIONAL pump", "UNDETERMINED")), Open));
        Assert.Empty(EmergencyReadinessPolicy.Removed([D(F("FICTIONAL pump", "UNDETERMINED"))], before, Open));
        var o = Outcome(Complete(s => s with { Findings = [new(Guid.NewGuid(), 1, "CRITICAL", false, true)] })); Assert.Equal("departure_release_not_permitted", Release(o));
        var why = Assert.Single(o.Why); Assert.Equal(("UNKNOWN", "DRILL_FINDING_REMOVED_UNCONFIRMED:FIRE"), (why.Result, why.Reason));
    }

    [Fact]
    public void An_unreadable_source_is_one_unknown_check()
    { var c = Assert.Single(EmergencyReadinessPolicy.Unreadable("EMERGENCY_ACCESS_REQUIRED")); Assert.Equal(("emergency", "UNKNOWN"), (c.Category, c.Result)); }

    [Fact]
    public void The_certificate_list_counts_only_when_approved_and_completely_covered()
    {
        string? Refused(DepartureCheck[] c) => Release(Outcome(Complete(), c)); string One(DepartureCheck[] c) => Assert.Single(c).Reason;
        var none = CertificateInventoryPolicy.Checks(null, null, null); Assert.Equal(CertificateInventoryPolicy.Unestablished, One(none)); Assert.Equal("departure_release_not_permitted", Refused(none));
        var empty = CertificateInventoryPolicy.Checks(Rule, 1, []); Assert.Equal("REQUIRED_CERTIFICATES_NOT_DEFINED_FOR_VESSEL", One(empty)); Assert.Equal("departure_release_not_permitted", Refused(empty));
        foreach (var (state, reason) in new[] { (RequirementCoverage.NotRecorded, "REQUIRED_CERTIFICATE_NOT_RECORDED:FIC_LOADLINE"), (RequirementCoverage.Withheld, "REQUIRED_CERTIFICATE_WITHHELD:FIC_LOADLINE"), ("EXPIRED", "REQUIRED_CERTIFICATE_NOT_USABLE:FIC_LOADLINE") })
        { var open = CertificateInventoryPolicy.Checks(Rule, 1, [new("FIC_SAFETY", null, null, null), new("FIC_LOADLINE", state, null, null)]); Assert.Equal(reason, One(open)); Assert.Equal("departure_release_not_permitted", Refused(open)); }
    }
}
