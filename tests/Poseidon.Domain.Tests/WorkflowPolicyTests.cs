using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// 54.03 Rev4 §2-§5 and §11. Invented people and values only.
[Trait("Requirement", "SCREENS-WORKFLOW")]
public sealed class WorkflowPolicyTests
{
    private static readonly WorkflowSubject Risk = WorkflowCatalog.Find("RISK_ASSESSMENT")!, Change = WorkflowCatalog.Find("MANAGEMENT_OF_CHANGE")!, Postponement = WorkflowCatalog.Find("MAINTENANCE_POSTPONEMENT")!;
    private static WorkflowNode Node(string id, string kind, string? step = null, int? people = null, string? mode = null, int? quorum = null, string? result = null, int named = 0) =>
        new(id, kind, null, step, people, [.. Enumerable.Range(0, named).Select(_ => Guid.NewGuid())], mode, quorum, result);
    private static WorkflowNode Extra(string id, int people = 1, string mode = "ALL", int? quorum = null, int? named = null) => Node(id, "APPROVAL", null, people, mode, quorum, null, named ?? people);
    private static WorkflowEdge Edge(string from, string to, string outcome) => new(from, to, outcome, null, null);
    private static WorkflowEdge If(string from, string to, int priority, params WorkflowTest[] tests) => new(from, to, "IF", priority, new("ALL", tests));
    private static WorkflowContent With(WorkflowContent c, WorkflowNode[]? add = null, WorkflowEdge[]? edges = null, Func<WorkflowEdge, bool>? drop = null, string[]? without = null) =>
        c with { Nodes = [.. c.Nodes.Where(n => without?.Contains(n.Id) != true), .. add ?? []], Edges = [.. c.Edges.Where(e => drop?.Invoke(e) != true && without?.Contains(e.From) != true && without?.Contains(e.To) != true), .. edges ?? []] };
    // check -PASS-> ROUTE: "big" goes through an extra decision, the rest goes straight to the module's decision.
    private static WorkflowContent Routed() => With(WorkflowPolicy.Template(Postponement), [Node("route", "ROUTE"), Extra("extra", 2)],
        [Edge("check", "route", "PASS"), If("route", "extra", 1, new WorkflowTest("extension_days", "AT_LEAST", ["30"])), Edge("route", "step_decision", "ELSE"), Edge("extra", "step_decision", "APPROVE"), Edge("extra", "rejected", "REJECT")],
        e => e.From == "check" && e.Outcome == "PASS");
    private static WorkflowSample Sample(WorkflowSampleValue[] values, params (string Node, int Person, string Vote)[] votes) => new(values, [new("check", true)], [.. votes.Select(v => new WorkflowSampleVote(v.Node, v.Person, v.Vote))]);
    private static WorkflowSampleValue Days(string state, string? value = null) => new("extension_days", state, value);

    [Fact]
    public void Every_definable_type_starts_from_a_text_that_holds_the_modules_own_steps()
    {
        Assert.Equal(21, WorkflowCatalog.DefinableCodes.Length);
        foreach (var subject in WorkflowCatalog.Subjects)
        {
            var draft = WorkflowPolicy.Template(subject);
            Assert.Null(WorkflowPolicy.Check(draft, subject)); Assert.Empty(WorkflowPolicy.Issues(draft, subject)); Assert.Equal(["name", "risk", "owner"], WorkflowPolicy.Missing(draft, subject));
        }
        Assert.Null(WorkflowCatalog.Definable(WorkflowCatalog.Definition)); Assert.Null(WorkflowCatalog.Definable("SAFETY_INVESTIGATION")); Assert.DoesNotContain(WorkflowCatalog.Subjects, s => s.Code.Contains("SAFETY", StringComparison.Ordinal));
    }

    [Fact]
    public void The_catalogue_agrees_with_the_modules_it_describes()
    {
        Assert.Equal(WorkflowCatalog.Subjects.Length, WorkflowCatalog.Subjects.Select(s => s.Code).Distinct().Count());
        string[] Outcomes(string code) => WorkflowCatalog.Find(code)!.Steps[^1].Outcomes;
        Assert.Equal(RiskPolicy.AssessmentDecisions, Outcomes("RISK_ASSESSMENT")); Assert.Equal(MocPolicy.ReviewDecisions, Outcomes("MANAGEMENT_OF_CHANGE")); Assert.Equal(TowagePlanPolicy.Decisions, Outcomes("TOWAGE_PLAN"));
        Assert.Equal(MaintenancePostponementPolicy.Decisions, Outcomes("MAINTENANCE_POSTPONEMENT")); Assert.Equal(CyberControlPolicy.Decisions, Outcomes("CYBER_CONTROL")); Assert.Equal(IntegrationPolicy.Decisions, Outcomes("CONNECTOR_DEFINITION"));
        foreach (var two in new[] { RiskPolicy.TemplateDecisions, ServiceReportPolicy.Decisions, TugDailyLogPolicy.Decisions }) Assert.Equal("RETURN", two[1]);
        Assert.Equal([.. MocPolicy.ReviewTypes, "DECISION"], Change.Steps.Select(s => s.Code)); Assert.Equal(MocPolicy.ReviewTypes, Change.Steps[^1].After);
        foreach (var (states, code) in new[] { (RiskPolicy.AssessmentStates, "RISK_ASSESSMENT"), (RiskPolicy.TemplateStates, "RISK_TEMPLATE"), (MocPolicy.States, "MANAGEMENT_OF_CHANGE"), (MaintenancePostponementPolicy.States, "MAINTENANCE_POSTPONEMENT"),
            (ServiceReportPolicy.States, "SERVICE_REPORT"), (CertificateRenewalWorkflow.States, "CERTIFICATE_RENEWAL"), (CyberControlPolicy.States, "CYBER_CONTROL"), (HrLeavePolicy.RequestStates, "LEAVE_REQUEST"), (HrLeavePolicy.RequestStates, "LEAVE_CANCELLATION"),
            (HrContractPolicy.States, "EMPLOYMENT_CONTRACT"), (HrShiftPolicy.RosterStates, "SHIFT_ROSTER"), (IntegrationPolicy.States, "CONNECTOR_DEFINITION") }) Assert.Subset(states.ToHashSet(), WorkflowCatalog.Find(code)!.Waiting.ToHashSet());
        Assert.All(WorkflowCatalog.Subjects.Where(s => s.Section != null), s => Assert.True(CommandDashboards.Section(s.Section!).Configured));
        // An unknown value is not an answer, so no condition can name it.
        Assert.DoesNotContain(WorkflowCatalog.Subjects.SelectMany(s => s.Fields).SelectMany(f => f.Values), v => v == "UNKNOWN");
        Assert.All(WorkflowCatalog.Subjects.SelectMany(s => s.Steps), s => { Assert.NotEmpty(s.Excluded); Assert.True(s.Permission != null || s.Appointment); });
    }

    [Fact]
    public void A_module_control_cannot_be_left_out_passed_by_or_reordered()
    {
        var plain = WorkflowPolicy.Template(Risk);
        // No decision at all.
        Assert.Equal(["no_human_approval", "step_missing:DECISION"], WorkflowPolicy.Issues(With(plain, null, [Edge("check", "approved", "PASS")], null, ["step_decision"]), Risk));
        // Another decision cannot stand in for the module's one.
        Assert.Contains("step_missing:DECISION", WorkflowPolicy.Issues(With(plain, [Extra("other"), Node("rejected", "END", result: "REJECTED")], [Edge("check", "other", "PASS"), Edge("other", "approved", "APPROVE"), Edge("other", "rejected", "REJECT")], null, ["step_decision"]), Risk));
        // A condition that goes around it.
        var around = With(plain, [Node("route", "ROUTE")], [Edge("check", "route", "PASS"), If("route", "approved", 1, new WorkflowTest("stop_work_required", "IS_FALSE", [])), Edge("route", "step_decision", "ELSE")], e => e.From == "check" && e.Outcome == "PASS");
        Assert.Equal(["no_human_approval", "step_bypassed:DECISION"], WorkflowPolicy.Issues(around, Risk));
        // The final decision of a change comes after its three reviews, not beside them.
        var change = WorkflowPolicy.Template(Change); var final = change.Nodes.Single(n => n.Step == "DECISION").Id; var join = change.Nodes.Single(n => n.Kind == "JOIN").Id; var fork = change.Nodes.Single(n => n.Kind == "FORK").Id;
        var beside = With(change, null, [Edge(fork, final, "BRANCH"), Edge(final, join, "APPROVE"), Edge(join, "approved", "NEXT")], e => e.From == join || e.From == final && e.Outcome == "APPROVE");
        Assert.Equal(["step_order:DECISION"], WorkflowPolicy.Issues(beside, Change));
        Assert.Contains("step_missing:SAFETY", WorkflowPolicy.Issues(With(change, null, null, null, ["step_safety"]), Change));
        // The module takes each decision once.
        var twice = With(plain, [Node("again", "APPROVAL", "DECISION")], [Edge("step_decision", "again", "APPROVE"), Edge("again", "approved", "APPROVE"), Edge("again", "back", "RETURN")], e => e.From == "step_decision" && e.Outcome == "APPROVE");
        Assert.Equal(["step_repeated:DECISION"], WorkflowPolicy.Issues(twice, Risk));
    }

    [Fact]
    public void An_extra_decision_comes_before_the_modules_last_one_and_names_enough_people()
    {
        Assert.Empty(WorkflowPolicy.Issues(Routed(), Postponement)); var plain = WorkflowPolicy.Template(Postponement);
        WorkflowContent Before(WorkflowNode extra, string? risk = null) => With(plain, [extra], [Edge("check", extra.Id, "PASS"), Edge(extra.Id, "step_decision", "APPROVE"), Edge(extra.Id, "rejected", "REJECT")], e => e.From == "check" && e.Outcome == "PASS") with { Risk = risk };
        Assert.Equal(["named_people:extra"], WorkflowPolicy.Issues(Before(Extra("extra", 2, named: 1)), Postponement));
        Assert.Equal(["votes:extra"], WorkflowPolicy.Issues(Before(Extra("extra", 2, "QUORUM", 3)), Postponement)); Assert.Empty(WorkflowPolicy.Issues(Before(Extra("extra", 3, "QUORUM", 2), "STANDARD"), Postponement));
        foreach (var risk in new[] { "HIGH", "CRITICAL" }) Assert.Equal(["votes_all:extra"], WorkflowPolicy.Issues(Before(Extra("extra", 3, "QUORUM", 2), risk), Postponement));
        var late = With(plain, [Extra("extra")], [Edge("step_decision", "extra", "APPROVE"), Edge("extra", "approved", "APPROVE"), Edge("extra", "rejected", "REJECT")], e => e.From == "step_decision" && e.Outcome == "APPROVE");
        Assert.Equal(["step_late:extra"], WorkflowPolicy.Issues(late, Postponement));
    }

    [Fact]
    public void Every_step_is_reachable_and_leads_to_an_end()
    {
        var plain = WorkflowPolicy.Template(Risk); string[] Issues(WorkflowContent c) => WorkflowPolicy.Issues(c, Risk);
        Assert.Equal(["start_count"], Issues(With(plain, [Node("second", "START")]))); Assert.Equal(["start_count"], Issues(plain with { Nodes = [], Edges = [] }));
        Assert.Contains("unreachable:lost", Issues(With(plain, [Node("lost", "RETURN")])));
        Assert.Equal(["outcomes:step_decision"], Issues(With(plain, null, null, e => e.From == "step_decision" && e.Outcome == "RETURN")));
        Assert.Contains("outcomes:step_decision", Issues(With(plain, [Node("rejected", "END", result: "REJECTED")], [Edge("step_decision", "rejected", "REJECT")])));
        Assert.Contains("cycle:check", Issues(With(plain, null, [Edge("step_decision", "check", "APPROVE")], e => e.From == "step_decision" && e.Outcome == "APPROVE")));
        Assert.Contains("start_incoming:start", Issues(With(plain, null, [Edge("check", "start", "FAIL")], e => e.Outcome == "FAIL")));
        // A refusal never ends as approved, and an approval never ends as a refusal.
        Assert.Contains("edge_target:check", Issues(With(plain, null, [Edge("check", "approved", "FAIL")], e => e.Outcome == "FAIL")));
        Assert.Contains("edge_target:step_decision", Issues(With(plain, null, [Edge("step_decision", "back", "APPROVE")], e => e.From == "step_decision" && e.Outcome == "APPROVE")));
        Assert.Contains("end_result:approved", Issues(plain with { Nodes = [.. plain.Nodes.Select(n => n.Id == "approved" ? n with { Result = null } : n)] }));
        var route = Routed(); Assert.Contains("route:route", WorkflowPolicy.Issues(route with { Edges = [.. route.Edges.Select(e => e.Outcome == "IF" ? e with { Condition = null } : e)] }, Postponement));
        Assert.Contains("outcomes:route", WorkflowPolicy.Issues(With(route, null, null, e => e.Outcome == "ELSE"), Postponement));
    }

    [Fact]
    public void Parallel_branches_meet_in_one_join()
    {
        var change = WorkflowPolicy.Template(Change); var fork = change.Nodes.Single(n => n.Kind == "FORK").Id; var join = change.Nodes.Single(n => n.Kind == "JOIN").Id;
        Assert.Contains("fork:" + fork, WorkflowPolicy.Issues(With(change, null, [Edge(fork, join, "BRANCH")]), Change));
        // A path from outside into the JOIN would pass the reviews by.
        var side = With(change, [Node("route", "ROUTE")], [Edge("check", "route", "PASS"), If("route", join, 1, new WorkflowTest("temporary", "IS_TRUE", [])), Edge("route", fork, "ELSE")], e => e.From == "check" && e.Outcome == "PASS");
        Assert.Contains("fork:" + fork, WorkflowPolicy.Issues(side, Change));
        // A condition inside one branch that skips its review is found as well.
        var skip = With(change, [Node("route", "ROUTE")], [Edge(fork, "route", "BRANCH"), If("route", join, 1, new WorkflowTest("temporary", "IS_TRUE", [])), Edge("route", "step_safety", "ELSE")], e => e.From == fork && e.To == "step_safety");
        Assert.Equal(["step_bypassed:SAFETY", "step_order:DECISION"], WorkflowPolicy.Issues(skip, Change));
    }

    [Fact]
    public void A_draft_holds_only_closed_values()
    {
        var plain = WorkflowPolicy.Template(Postponement); string? Check(WorkflowContent c) => WorkflowPolicy.Check(c, Postponement);
        foreach (var kind in WorkflowPolicy.UnsupportedKinds) Assert.Equal("workflow_node_unsupported", Check(With(plain, [Node("x", kind)])));
        foreach (var wrong in new[] { Node("X", "JOIN"), Node("start", "JOIN"), Node("x", "SCRIPT"), Node("x", "APPROVAL", "TECHNICAL"), Node("x", "JOIN", "DECISION"), Node("x", "APPROVAL", "DECISION", 2), Node("x", "APPROVAL", "DECISION", named: 1),
            Node("x", "JOIN", named: 1), Extra("x", 17, named: 1), Extra("x", 0), Extra("x", 2, "ANY"), Extra("x", 2, "ALL", 1), Node("x", "RETURN", result: "APPROVED"), Node("x", "END", result: "PUBLISHED") }) Assert.Equal("invalid_request", Check(With(plain, [wrong])));
        Assert.Equal("invalid_request", Check(With(plain, null, [Edge("check", "nowhere", "PASS")]))); Assert.Equal("invalid_request", Check(With(plain, null, [Edge("start", "check", "NEXT")]))); Assert.Equal("invalid_request", Check(With(plain, null, [Edge("start", "check", "SKIP")])));
        Assert.Equal("invalid_request", Check(plain with { Risk = "LOW" })); Assert.Equal("invalid_request", Check(plain with { OwnerId = Guid.Empty })); Assert.Equal("invalid_request", WorkflowPolicy.Check(null, Postponement));
        Assert.Equal("invalid_request", Check(plain with { Nodes = [.. Enumerable.Range(0, 101).Select(i => Node("n" + i, "RETURN"))], Edges = [] }));
        foreach (var test in new[] { new WorkflowTest("original_text", "IN", ["x"]), new("criticality", "IN", ["UNKNOWN"]), new("criticality", "IN", []), new("criticality", "AT_LEAST", ["1"]), new("extension_days", "AT_LEAST", ["1.5"]), new("extension_days", "AT_LEAST", ["01"]) })
            Assert.Equal("workflow_condition_invalid", Check(With(plain, [Node("route", "ROUTE")], [If("route", "approved", 1, test)])));
        Assert.True(WorkflowPolicy.Code("CHANGE_V2")); Assert.False(WorkflowPolicy.Code("change")); Assert.False(WorkflowPolicy.Code("AB"));
    }

    [Fact]
    public void A_simulation_never_counts_an_unknown_value_as_no()
    {
        var c = Routed(); WorkflowRun Run(WorkflowSampleValue[] values, params (string, int, string)[] votes) { var s = Sample(values, votes); Assert.True(WorkflowPolicy.ValidSample(c, Postponement, s)); return WorkflowPolicy.Simulate(c, s); }
        foreach (var values in new WorkflowSampleValue[][] { [], [Days("NULL")], [Days("UNREADABLE")] }) { var blocked = Run(values, ("step_decision", 1, "APPROVE")); Assert.Equal(("BLOCKED", "CONDITION_UNRESOLVED"), (blocked.Outcome, blocked.Code)); }
        Assert.Equal("APPROVED", Run([Days("VALUE", "10")], ("step_decision", 1, "APPROVE")).Outcome); Assert.Equal("WAITING", Run([Days("VALUE", "30")], ("step_decision", 1, "APPROVE")).Outcome);
        var full = Run([Days("VALUE", "30")], ("extra", 1, "APPROVE"), ("extra", 2, "APPROVE"), ("step_decision", 3, "APPROVE"));
        Assert.Equal("APPROVED", full.Outcome); Assert.Equal(["start", "check", "route", "extra", "step_decision", "approved"], full.Trace.Select(t => t.NodeId));
        Assert.Equal("WAITING", Run([Days("VALUE", "30")], ("extra", 1, "APPROVE")).Outcome); Assert.Equal("REJECTED", Run([Days("VALUE", "30")], ("extra", 1, "APPROVE"), ("extra", 2, "REJECT")).Outcome);
        Assert.Equal("RETURNED", WorkflowPolicy.Simulate(c, new([], [new("check", false)], [])).Outcome); Assert.Equal("WAITING", WorkflowPolicy.Simulate(c, new([], [], [])).Outcome);
    }

    [Fact]
    public void A_simulation_stops_when_one_person_decides_twice_or_on_the_own_submission()
    {
        var c = Routed(); WorkflowRun Run(params (string, int, string)[] votes) => WorkflowPolicy.Simulate(c, Sample([Days("VALUE", "30")], votes));
        foreach (var run in new[] { Run(("extra", 0, "APPROVE")), Run(("extra", 1, "APPROVE"), ("extra", 1, "APPROVE")), Run(("extra", 1, "APPROVE"), ("extra", 2, "APPROVE"), ("step_decision", 1, "APPROVE")) })
            Assert.Equal(("BLOCKED", "SEPARATION_OF_DUTIES"), (run.Outcome, run.Code));
        var change = WorkflowPolicy.Template(Change); WorkflowRun Review(params (string, int, string)[] votes) => WorkflowPolicy.Simulate(change, Sample([], votes));
        Assert.Equal("WAITING", Review(("step_technical", 1, "APPROVE"), ("step_safety", 2, "APPROVE")).Outcome); Assert.Equal("REJECTED", Review(("step_technical", 1, "APPROVE"), ("step_safety", 2, "REJECT")).Outcome);
        Assert.Equal("APPROVED", Review(("step_technical", 1, "APPROVE"), ("step_safety", 2, "APPROVE"), ("step_operations", 3, "APPROVE"), ("step_decision", 4, "APPROVE")).Outcome);
        Assert.Equal("BLOCKED", Review(("step_technical", 1, "APPROVE"), ("step_safety", 1, "APPROVE")).Outcome);
    }

    [Fact]
    public void A_sample_holds_typed_values_of_this_text_only()
    {
        var c = Routed(); bool Valid(WorkflowSample? s) => WorkflowPolicy.ValidSample(c, Postponement, s);
        Assert.False(Valid(null)); Assert.False(Valid(Sample([Days("VALUE", "ten")]))); Assert.False(Valid(Sample([Days("NULL", "1")]))); Assert.False(Valid(Sample([new("work_type", "VALUE", "CARGO")]))); Assert.False(Valid(Sample([Days("NULL"), Days("NULL")])));
        Assert.False(Valid(Sample([], ("check", 1, "APPROVE")))); Assert.False(Valid(Sample([], ("step_decision", 1, "RETURN")))); Assert.False(Valid(Sample([], ("step_decision", -1, "APPROVE"))));
        Assert.False(Valid(Sample([], ("step_decision", 1, "APPROVE"), ("step_decision", 2, "APPROVE")))); Assert.False(Valid(new([], [new("route", true)], [])));
    }

    // The largest text a person can store is still answered at once.
    [Fact]
    public void The_largest_text_is_checked_quickly()
    {
        var nodes = new List<WorkflowNode> { Node("start", "START") }; var edges = new List<WorkflowEdge>(); var tail = ("start", "NEXT");
        for (var i = 0; i < 23; i++)
        {
            nodes.AddRange([Node("f" + i, "FORK"), Extra("a" + i), Extra("b" + i), Node("j" + i, "JOIN")]);
            edges.AddRange([Edge(tail.Item1, "f" + i, tail.Item2), Edge("f" + i, "a" + i, "BRANCH"), Edge("f" + i, "b" + i, "BRANCH"), Edge("a" + i, "j" + i, "APPROVE"), Edge("b" + i, "j" + i, "APPROVE"), Edge("a" + i, "no", "REJECT"), Edge("b" + i, "no", "REJECT")]); tail = ("j" + i, "NEXT");
        }
        nodes.AddRange([Node("last", "APPROVAL", "DECISION"), Node("yes", "END", result: "APPROVED"), Node("no", "END", result: "REJECTED")]); edges.AddRange([Edge(tail.Item1, "last", tail.Item2), Edge("last", "yes", "APPROVE"), Edge("last", "no", "REJECT")]);
        var clock = System.Diagnostics.Stopwatch.StartNew(); Assert.Empty(WorkflowPolicy.Issues(new(null, null, null, null, [.. nodes], [.. edges]), Postponement)); Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5));
    }

    // HARDEN-03-F2: the walk of a run is bounded by the size of the text. A cyclic text that reached the walk (Issues not asked first) is refused
    // at once with an exception: it never loops, and it never ends in an approval.
    [Fact]
    public async Task A_cyclic_text_is_refused_by_the_walk_instead_of_looping()
    {
        var plain = WorkflowPolicy.Template(Risk);
        var cyclic = With(plain, null, [Edge("check", "check", "PASS")], e => e.From == "check" && e.Outcome == "PASS");
        Assert.Contains("cycle:check", WorkflowPolicy.Issues(cyclic, Risk));
        var walk = Task.Run(() => Assert.Throws<InvalidOperationException>(() => WorkflowPolicy.Simulate(cyclic, new([], [new("check", true)], []))));
        // WaitAsync throws TimeoutException when the walk does not end.
        var thrown = await walk.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal("workflow_cycle", thrown.Message);
        // A text without Issues is walked as before.
        Assert.Equal("WAITING", WorkflowPolicy.Simulate(plain, new([], [new("check", true)], [])).Outcome);
    }
}
