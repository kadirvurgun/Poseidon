using System.Text.Json;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// FIELDS-SAFETY. 61.02 Rev3 §6-13 and §25, 61.03 §37. FICTIONAL content only.
[Trait("Requirement", "FIELDS-SAFETY")]
public sealed class SafetyRecordPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
    private static string Crew(int n, int revision = 1) => $"crew-assignment:{Id(n):D}@{revision}";
    private static Guid Id(int n) => new(n, 0, 0, new byte[8]);
    private static readonly string Pump = $"equipment:{Id(90):D}@2";
    private static SafetyRecordContent List(params MusterDuty[] duties) => new(Muster: new("FIRE", new(2026, 12, 1), "FICTIONAL SMS 4", [new("A", "FICTIONAL aft deck", 20)],
        duties.Length > 0 ? duties : [new("D1", "FICTIONAL hose", Crew(1), [Crew(2)], "A", true, null)], [new("DPA", "FICTIONAL channel 1")], [new(Pump, "FICTIONAL forecastle")], "FICTIONAL channel 16", [], null));
    private static SafetyRecordContent Drill(Func<DrillContent, DrillContent>? change = null)
    {
        var d = new DrillContent("FIRE", Now.AddDays(-1), Now.AddDays(-1).AddHours(1), "FICTIONAL SMS 4", $"muster-list:{Id(50):D}@3", null, Crew(1), "FICTIONAL find and fight", [new(Crew(1), "FICTIONAL hose", "PRESENT", "SATISFACTORY", null)],
            [new(Pump, "PASS", null)], Now.AddDays(-1), Now.AddDays(-1).AddHours(1), "COMPLETED", "MET", [], true, "FICTIONAL close the door first", [], null);
        return new(Drill: change == null ? d : change(d));
    }

    [Fact]
    public void A_draft_may_be_incomplete_but_never_holds_a_value_that_does_not_exist()
    {
        Assert.True(SafetyRecordPolicy.Valid(SafetyRecordPolicy.Muster, new(Muster: new(null, null, null, [], [], [], [], null, [], null))));
        Assert.False(SafetyRecordPolicy.Valid(SafetyRecordPolicy.Muster, Drill())); // the part of another kind
        Assert.False(SafetyRecordPolicy.Valid(SafetyRecordPolicy.Muster, new(Muster: List().Muster! with { Scenario = "PARTY" })));
        Assert.False(SafetyRecordPolicy.Valid(SafetyRecordPolicy.Muster, List(new MusterDuty("D1", null, "FICTIONAL name", [], null, null, null)))); // a typed name is no link
        Assert.False(SafetyRecordPolicy.Valid(SafetyRecordPolicy.Muster, List(new MusterDuty("D1", null, null, [], "B", null, null)))); // an assembly point that the list does not have
        // Nobody who was not seen has a performance.
        Assert.False(SafetyRecordPolicy.Valid(SafetyRecordPolicy.Drill, Drill(d => d with { People = [new(Crew(1), null, "ABSENT", "SATISFACTORY", null)] })));
        Assert.True(SafetyRecordPolicy.Valid(SafetyRecordPolicy.Acknowledgement, new())); Assert.False(SafetyRecordPolicy.Valid(SafetyRecordPolicy.Support, new()));
        Assert.DoesNotContain("FICTIONAL", List().Muster!.ToString());
    }

    [Fact]
    public void A_list_is_not_sent_with_an_open_critical_duty_or_one_person_in_two()
    {
        Assert.Empty(SafetyRecordPolicy.Missing(SafetyRecordPolicy.Muster, "SUBMIT", List(), Now));
        Assert.Contains("critical_duty_open", SafetyRecordPolicy.Missing(SafetyRecordPolicy.Muster, "SUBMIT", List(new MusterDuty("D1", "FICTIONAL hose", null, [], "A", true, "FICTIONAL on leave")), Now));
        Assert.Contains("vacancy_reason", SafetyRecordPolicy.Missing(SafetyRecordPolicy.Muster, "APPROVE", List(new MusterDuty("D1", "FICTIONAL hose", null, [], "A", false, null)), Now));
        Assert.Contains("duty_conflict", SafetyRecordPolicy.Missing(SafetyRecordPolicy.Muster, "SUBMIT", List(new("D1", "FICTIONAL hose", Crew(1), [], "A", true, null), new("D2", "FICTIONAL boat", Crew(1, 2), [], "A", true, null)), Now));
        Assert.Equal(["scenario", "effective_from", "requirement_ref", "communication", "points", "duties", "contacts"], SafetyRecordPolicy.Missing(SafetyRecordPolicy.Muster, "SUBMIT", new(Muster: new(null, null, null, [], [], [], [], null, [], null)), Now));
    }

    [Fact]
    public void Unknown_attendance_untested_equipment_and_an_undeclared_list_of_findings_stop_a_drill()
    {
        Assert.Empty(SafetyRecordPolicy.Missing(SafetyRecordPolicy.Drill, "ACCEPT", Drill(), Now));
        string[] Open(Func<DrillContent, DrillContent> change) => SafetyRecordPolicy.Missing(SafetyRecordPolicy.Drill, "SUBMIT", Drill(change), Now);
        Assert.Equal(["attendance"], Open(d => d with { People = [new(Crew(1), null, "UNKNOWN", "NOT_OBSERVED", null)] })); Assert.Equal(["attendance"], Open(d => d with { People = [] }));
        Assert.Equal(["equipment_result"], Open(d => d with { Equipment = [new(Pump, null, null)] })); Assert.Equal(["findings_complete"], Open(d => d with { FindingsComplete = null }));
        Assert.Equal(["finding_disposition"], Open(d => d with { Findings = [new("FICTIONAL hose leaks", "UNDETERMINED", null, null)] }));
        Assert.Empty(Open(d => d with { Findings = [new("FICTIONAL paint", "NONCRITICAL", null, null)] }));
        Assert.Equal(["muster_list"], Open(d => d with { MusterList = null })); Assert.Empty(Open(d => d with { MusterList = null, NoMusterReason = "FICTIONAL no list yet" }));
        Assert.Contains("ended_at", Open(d => d with { EndedAt = Now.AddHours(1) })); // a drill that has not ended
    }

    [Fact]
    public void Nobody_who_wrote_or_sent_a_record_decides_and_every_state_has_a_way_out()
    {
        var author = Guid.NewGuid(); var other = Guid.NewGuid(); const string reason = "FICTIONAL checked on board";
        foreach (var kind in new[] { SafetyRecordPolicy.Muster, SafetyRecordPolicy.Drill, SafetyRecordPolicy.Departure })
        // Every step of the reviewer is a decision, also withdrawing an approved list and reopening a reviewed drill (QA L2).
        foreach (var step in SafetyRecordPolicy.Steps.Where(s => s.Kind == kind && s.Right == SafetyRecordPolicy.Reviewer))
        {
            Assert.Equal("separation_of_duties", SafetyRecordPolicy.Take(step, reason, author, [author], null, null));
            Assert.Null(SafetyRecordPolicy.Take(step, reason, other, [author], null, null)); Assert.Equal("invalid_reason", SafetyRecordPolicy.Take(step, "short", other, [author], null, null));
        }
        // The person who did the shore work does not accept it; only the assigned account works on it.
        var accept = SafetyRecordPolicy.Step(SafetyRecordPolicy.Support, "COMPLETION_REPORTED", "ACCEPT"); Assert.Equal("separation_of_duties", SafetyRecordPolicy.Take(accept, reason, other, [], other, author));
        Assert.Equal("separation_of_duties", SafetyRecordPolicy.Take(accept, reason, other, [], author, other)); Assert.Null(SafetyRecordPolicy.Take(accept, reason, author, [author], other, other));
        Assert.Equal("permission_denied", SafetyRecordPolicy.Take(SafetyRecordPolicy.Step(SafetyRecordPolicy.Support, "ASSIGNED", "START"), null, other, [], null, author));
        Assert.Equal("invalid_state", SafetyRecordPolicy.Take(SafetyRecordPolicy.Step(SafetyRecordPolicy.Muster, "SUPERSEDED", "APPROVE"), reason, other, [], null, null));
        // A broken link stops only forward steps: every open state has a step out that checks no link. Being editable alone is no way out:
        // a record made by mistake must leave the open list (QA M4).
        string[] ends = ["SUPERSEDED", "WITHDRAWN", "CANCELLED", "COMPLETED"], forward = ["SUBMIT", "APPROVE", "EXECUTE", "ACCEPT"];
        Assert.All(SafetyRecordPolicy.Steps.Select(s => (s.Kind, State: s.To)).Concat(SafetyRecordPolicy.Kinds.Where(k => k != SafetyRecordPolicy.Acknowledgement).Select(k => (Kind: k, State: SafetyRecordPolicy.Start(k))))
            .Distinct().Where(s => !ends.Contains(s.State)), s => Assert.True(SafetyRecordPolicy.Steps.Any(x => x.Kind == s.Kind && x.From == s.State && (s.Kind == SafetyRecordPolicy.Support || !forward.Contains(x.Action))), s.Kind + s.State));
        Assert.True(SafetyRecordPolicy.Step(SafetyRecordPolicy.Departure, "DRAFT", "WITHDRAW")!.Reason); Assert.True(SafetyRecordPolicy.Step(SafetyRecordPolicy.Drill, "EXECUTED", "WITHDRAW")!.Reason);
    }

    [Fact]
    public void A_due_date_needs_an_interval_of_the_company_and_a_reviewed_drill()
    {
        var today = DateOnly.FromDateTime(Now.UtcDateTime);
        Assert.Equal(new DrillDue("NO_INTERVAL", null), SafetyRecordPolicy.Due(today, null, today)); Assert.Equal(new DrillDue("NEVER_DRILLED", null), SafetyRecordPolicy.Due(null, 30, today));
        Assert.Equal(new DrillDue("NOT_DUE", today), SafetyRecordPolicy.Due(today.AddDays(-30), 30, today)); Assert.Equal(new DrillDue("OVERDUE", today.AddDays(-1)), SafetyRecordPolicy.Due(today.AddDays(-31), 30, today));
        Assert.Equal("OPEN", SafetyRecordPolicy.Status(false, false, "NOT_DUE", false)); Assert.Equal("UNKNOWN", SafetyRecordPolicy.Status(true, false, "NO_INTERVAL", false)); Assert.Equal("ATTENTION", SafetyRecordPolicy.Status(true, false, "NEVER_DRILLED", false));
        Assert.Equal("ATTENTION", SafetyRecordPolicy.Status(true, false, "NOT_DUE", true)); Assert.Equal("EFFECTIVE", SafetyRecordPolicy.Status(true, false, "NOT_DUE", false));
        // A drill on an older list or without one does not show the approved list as drilled (QA M5).
        Assert.Equal("OLDER_LIST", SafetyRecordPolicy.Status(true, false, "NOT_DUE", false, false)); Assert.Equal("OLDER_LIST", SafetyRecordPolicy.Status(true, false, "NO_INTERVAL", false, false));
        Assert.Equal("ATTENTION", SafetyRecordPolicy.Status(true, false, "OVERDUE", false, false));
        // Only a completed drill with somebody present and an assessed result starts the next interval.
        Assert.True(SafetyRecordPolicy.Counts(Drill().Drill)); Assert.False(SafetyRecordPolicy.Counts(Drill(d => d with { Result = "NOT_ASSESSED" }).Drill));
        Assert.False(SafetyRecordPolicy.Counts(Drill(d => d with { People = [new(Crew(1), null, "ABSENT", "NOT_OBSERVED", null)] }).Drill)); Assert.False(SafetyRecordPolicy.Counts(Drill(d => d with { Outcome = "ABORTED" }).Drill));
        Assert.False(SafetyRecordPolicy.Counts(null));
    }

    [Fact]
    public void The_interval_rule_has_one_interval_per_scenario_and_older_rules_keep_their_text()
    {
        var rule = CompanyRuleContent.Empty with { Title = "FICTIONAL", Basis = "FICTIONAL", Items = [new("FIRE", "FICTIONAL", "FIRE", null, null, IntervalDays: 30)] };
        Assert.True(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.Drills, rule)); Assert.Empty(CompanyRulePolicy.Missing(CompanyRulePolicy.Drills, rule));
        Assert.Contains("item_incomplete", CompanyRulePolicy.Missing(CompanyRulePolicy.Drills, rule with { Items = [rule.Items[0] with { IntervalDays = null }] }));
        Assert.Contains("scenarios", CompanyRulePolicy.Missing(CompanyRulePolicy.Drills, rule with { Items = [rule.Items[0], rule.Items[0] with { Key = "FIRE-2" }] }));
        Assert.False(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.Drills, rule with { Items = [rule.Items[0] with { IntervalDays = 0 }] }));
        Assert.False(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.Ports, rule with { Items = [new("FIC", "FICTIONAL", null, null, null, IntervalDays: 30)] }));
        Assert.DoesNotContain("ntervalDays", JsonSerializer.Serialize(new RuleItem("FIC", "FICTIONAL", null, null, null)));
    }

    [Fact]
    public void Every_link_is_named_by_its_field()
    {
        var c = new SafetyRecordContent(Departure: new(null, null, "TOWAGE", "FICTIONAL berth", $"voyage:{Id(3):D}@1", Crew(1), "FICTIONAL", $"risk-assessment:{Id(4):D}@2", null, null, null, [Crew(2)], null, $"weather-log:{Id(5):D}@1", null, [], null));
        Assert.Equal(["crew_member", "risk_assessment", "voyage_id", "weather_log"], SafetyRecordPolicy.Links(c).Select(l => l.Field).Distinct().Order());
        Assert.All(SafetyRecordPolicy.Links(c).Concat(SafetyRecordPolicy.Links(List())).Concat(SafetyRecordPolicy.Links(Drill())), l => Assert.Contains(l.Field, RecordReferences.Fields(RecordReferences.SafetyRecord)));
        Assert.Contains("window", SafetyRecordPolicy.Missing(SafetyRecordPolicy.Departure, "SUBMIT", c, Now));
    }
}
