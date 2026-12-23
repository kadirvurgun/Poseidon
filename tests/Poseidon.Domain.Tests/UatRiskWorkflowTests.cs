using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// UAT-RISK-02 / UAT-RISK-03 (50.01 Rev3 §5 paragraphs 38, 71, 73, 431; §7 paragraphs 101-102, 117), UAT-WF-02 (54.03 Rev4 §4 paragraphs 134-148,
// §8 paragraphs 194 and 311, §11 paragraph 387) and AUD-11 (13.06 "Süreç Master" rows 2-25, "Modül - Ekran - Veri" column L). Synthetic values only.
[Trait("Requirement", "UAT-RISK-02")]
[Trait("Requirement", "UAT-WF-02")]
[Trait("Requirement", "AUD-11")]
public sealed class UatRiskWorkflowTests
{
    private static readonly Guid Evidence = Guid.Parse("00000000-0000-4000-8000-0000000000e1");
    private static RiskMethodContent Method() => new("TENANT-RM", "Tenant-configured method", [new("L1", "Rare"), new("L2", "Likely")],
        [new("S1", "Minor"), new("S2", "Major")], [new("L1", "S1", "R-A", 0), new("L1", "S2", "R-B", 1), new("L2", "S1", "R-B", 1), new("L2", "S2", "R-C", 2)],
        ["SMS-REF-1"], "Configured by the tenant HSEQ owner for test.");
    private static RiskControl Control(string? type = null, string? effect = null, params Guid[] evidence) =>
        new(Guid.NewGuid(), "Harness", "EXISTING", "Bosun", true, ["BAR-1"], type, effect, evidence.Length == 0 ? null : evidence);
    private static RiskHazard Hazard(RiskRating? residual = null, params RiskControl[] controls) => new(Guid.NewGuid(), "Step 1", "Fall from height", ["Injury"],
        new("L2", "S2", "Initial rationale"), controls.Length == 0 ? [Control()] : controls, ["BAR-1"], residual ?? new("L1", "S2", "Residual rationale"));
    private static RiskAssessmentContent Content(params RiskHazard[] hazards) => new("Mast work", "Port maintenance", "MAINTENANCE", "Scope", Guid.NewGuid(),
        hazards, true, [new(Guid.NewGuid(), "Wind above limit")], [new(Guid.NewGuid(), "PREPARER")]);

    [Fact]
    public void A_control_keeps_barrier_type_effectiveness_and_evidence_in_closed_vocabularies()
    {
        Assert.True(RiskPolicy.ValidDraft(Content(Hazard(null, Control("PREVENTIVE", "PASS", Evidence), Control("MITIGATIVE", "FAIL"), Control(null, "UNKNOWN"), Control()))));
        Assert.False(RiskPolicy.ValidDraft(Content(Hazard(null, Control("BLOCKING")))));
        // "EFFECTIVE" is not on the source scale; a blank value is UNKNOWN and never an effective control.
        Assert.False(RiskPolicy.ValidDraft(Content(Hazard(null, Control(null, "EFFECTIVE")))));
        Assert.Equal("UNKNOWN", RiskPolicy.EffectivenessOf(Control()));
        Assert.False(RiskPolicy.ValidDraft(Content(Hazard(null, Control(null, null, Guid.Empty)))));
        Assert.False(RiskPolicy.ValidDraft(Content(Hazard(null, Control(null, null, Evidence, Evidence)))));
        // An older stored control without the new fields stays readable and valid.
        Assert.True(RiskPolicy.ValidDraft(Content(Hazard(null, new RiskControl(Guid.NewGuid(), "Harness", "EXISTING", null, false, [])))));
    }

    [Fact]
    public void Evidence_must_be_an_evidence_link_of_the_same_assessment()
    {
        var content = Content(Hazard(null, Control("PREVENTIVE", "PASS", Evidence)));
        Assert.True(RiskPolicy.EvidenceLinked(content, [Evidence]));
        Assert.False(RiskPolicy.EvidenceLinked(content, []));
        Assert.True(RiskPolicy.EvidenceLinked(Content(Hazard()), []));
    }

    [Fact]
    public void A_residual_is_computed_only_from_the_published_method_and_stays_review_required_until_controls_are_evidenced()
    {
        var none = RiskPolicy.Residual(null, Hazard(null, Control("PREVENTIVE", "PASS", Evidence)));
        Assert.Equal(("METHOD_UNCONFIGURED", "METHOD_UNCONFIGURED", true), (none.Result.State, none.Basis, none.ReviewRequired)); Assert.Null(none.Result.Result);
        Assert.Equal("NOT_ASSESSED", RiskPolicy.Residual(Method(), Hazard(new(null, "S2", null), Control("PREVENTIVE", "PASS", Evidence))).Basis);
        var unknown = RiskPolicy.Residual(Method(), Hazard(null, Control("PREVENTIVE")));
        Assert.Equal(("ASSESSED", "R-B", 1, "CONTROL_EFFECTIVENESS_UNKNOWN", true), (unknown.Result.State, unknown.Result.Result, unknown.Result.Rank, unknown.Basis, unknown.ReviewRequired));
        Assert.Equal("CONTROL_NOT_EFFECTIVE", RiskPolicy.Residual(Method(), Hazard(null, Control("PREVENTIVE", "PASS", Evidence), Control("MITIGATIVE", "FAIL"))).Basis);
        Assert.Equal("CONTROL_EVIDENCE_MISSING", RiskPolicy.Residual(Method(), Hazard(null, Control("PREVENTIVE", "PASS"))).Basis);
        Assert.Equal("NO_CONTROLS", RiskPolicy.Residual(Method(), Hazard() with { Controls = [] }).Basis);
        var evidenced = RiskPolicy.Residual(Method(), Hazard(null, Control("PREVENTIVE", "PASS", Evidence)));
        Assert.Equal(("CONTROLS_EVIDENCED", false, "R-B"), (evidenced.Basis, evidenced.ReviewRequired, evidenced.Result.Result));
        Assert.All(new[] { none, unknown, evidenced }, v => Assert.Contains(v.Basis, RiskPolicy.ResidualBases));
    }

    [Fact]
    public void A_stated_pass_without_evidence_blocks_submission_but_unknown_does_not()
    {
        Assert.Contains("control_effectiveness_evidence_missing", RiskPolicy.SubmitBlockers(Content(Hazard(null, Control("PREVENTIVE", "PASS"))), Method(), 1));
        Assert.DoesNotContain("control_effectiveness_evidence_missing", RiskPolicy.SubmitBlockers(Content(Hazard(null, Control("PREVENTIVE", "UNKNOWN"))), Method(), 1));
        Assert.DoesNotContain("control_effectiveness_evidence_missing", RiskPolicy.SubmitBlockers(Content(Hazard(null, Control("PREVENTIVE", "PASS", Evidence))), Method(), 1));
    }

    [Fact]
    public void The_residual_rank_for_routing_is_the_highest_lookup_and_unknown_when_anything_is_unrated()
    {
        Assert.Equal(2, RiskPolicy.ResidualRank(Method(), Content(Hazard(new("L1", "S1", null)), Hazard(new("L2", "S2", null)))));
        Assert.Null(RiskPolicy.ResidualRank(null, Content(Hazard())));
        Assert.Null(RiskPolicy.ResidualRank(Method(), Content(Hazard(new("L1", "S1", null)), Hazard(new(null, "S2", null)))));
        Assert.Null(RiskPolicy.ResidualRank(Method(), Content()));
    }

    // Template + ROUTE: residual rank >= 2 goes through an additional approver before the module's decision; an unknown rank stops the run.
    [Fact]
    public void A_risk_route_adds_an_approver_for_a_high_residual_and_blocks_on_an_unknown_one()
    {
        var subject = WorkflowCatalog.Find("RISK_ASSESSMENT")!; Assert.Contains(subject.Fields, f => f is { Key: WorkflowCatalog.ResidualRiskRank, Type: WorkflowCatalog.Integer });
        Assert.Contains(WorkflowCatalog.Find("MANAGEMENT_OF_CHANGE")!.Fields, f => f.Key == WorkflowCatalog.ResidualRiskRank);
        var plain = WorkflowPolicy.Template(subject);
        var routed = plain with
        {
            Risk = "HIGH", Nodes = [.. plain.Nodes, new("route", "ROUTE", null, null, null, [], null, null, null), new("dpa", "APPROVAL", "DPA", null, 1, [Guid.NewGuid()], "ALL", null, null), new("rejected", "END", null, null, null, [], null, null, "REJECTED")],
            Edges = [.. plain.Edges.Where(e => !(e.From == "check" && e.Outcome == "PASS")), new("check", "route", "PASS", null, null),
                new("route", "dpa", "IF", 1, new("ALL", [new(WorkflowCatalog.ResidualRiskRank, "AT_LEAST", ["2"])])), new("route", "step_decision", "ELSE", null, null),
                new("dpa", "step_decision", "APPROVE", null, null), new("dpa", "rejected", "REJECT", null, null), new("dpa", "back", "RETURN", null, null)],
        };
        Assert.Null(WorkflowPolicy.Check(routed, subject)); Assert.Empty(WorkflowPolicy.Issues(routed, subject));
        WorkflowRun Run(string state, string? value) => WorkflowPolicy.Simulate(routed, new([new(WorkflowCatalog.ResidualRiskRank, state, value)], [new("check", true)], []));
        Assert.Equal(["route:IF", "dpa:WAITING"], Run("VALUE", "2").Trace.Where(t => t.NodeId is "route" or "dpa").Select(t => t.NodeId + ":" + t.Result));
        Assert.DoesNotContain(Run("VALUE", "1").Trace, t => t.NodeId == "dpa");
        var unknown = Run("NULL", null); Assert.Equal(("BLOCKED", "CONDITION_UNRESOLVED"), (unknown.Outcome, unknown.Code));
    }

    [Fact]
    public void A_deputy_rule_is_bounded_never_self_or_chained_and_never_decides_on_an_own_record()
    {
        var subject = WorkflowCatalog.Find("RISK_ASSESSMENT")!; Guid principal = Guid.NewGuid(), deputy = Guid.NewGuid(), other = Guid.NewGuid(); var from = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        WorkflowApproversContent With(params WorkflowDeputy[] rules) => new("FICTIONAL approvers", [new("DECISION", [principal], 60)], 60, null, null, null, null, rules);
        Assert.Null(WorkflowSettingPolicy.Check(With(new WorkflowDeputy(principal, deputy, from, from.AddDays(14))), subject));
        Assert.Null(WorkflowSettingPolicy.Check(With(), subject)); Assert.Null(WorkflowSettingPolicy.Check(With() with { Deputies = null }, subject));
        Assert.Equal("invalid_request", WorkflowSettingPolicy.Check(With(new WorkflowDeputy(principal, principal, from, from.AddDays(1))), subject));
        Assert.Equal("invalid_request", WorkflowSettingPolicy.Check(With(new WorkflowDeputy(principal, deputy, from, from)), subject));
        Assert.Equal("invalid_request", WorkflowSettingPolicy.Check(With(new WorkflowDeputy(principal, deputy, from, from.AddDays(91))), subject));
        // No deputy of a deputy.
        Assert.Equal("invalid_request", WorkflowSettingPolicy.Check(With(new WorkflowDeputy(principal, deputy, from, from.AddDays(1)), new WorkflowDeputy(deputy, other, from, from.AddDays(1))), subject));
        Assert.Contains(deputy, WorkflowSettingPolicy.PeopleIn(With(new WorkflowDeputy(principal, deputy, from, from.AddDays(1)))));

        var mapping = With(new WorkflowDeputy(principal, deputy, from, from.AddDays(14)));
        Assert.Null(WorkflowSettingPolicy.DeputyFailure(mapping, principal, deputy, [other], false, from.AddDays(1)));
        Assert.Equal("deputy_not_effective", WorkflowSettingPolicy.DeputyFailure(mapping, principal, deputy, [other], false, from.AddDays(14)));
        Assert.Equal("deputy_not_effective", WorkflowSettingPolicy.DeputyFailure(mapping, principal, deputy, [other], false, from.AddMinutes(-1)));
        Assert.Equal("deputy_not_effective", WorkflowSettingPolicy.DeputyFailure(mapping, other, deputy, [], false, from.AddDays(1)));
        Assert.Equal("deputy_self", WorkflowSettingPolicy.DeputyFailure(mapping, principal, principal, [], false, from.AddDays(1)));
        Assert.Equal("separation_of_duties", WorkflowSettingPolicy.DeputyFailure(mapping, principal, deputy, [deputy], false, from.AddDays(1)));
        Assert.Equal("separation_of_duties", WorkflowSettingPolicy.DeputyFailure(mapping, principal, deputy, [principal], false, from.AddDays(1)));
        Assert.Equal("separation_of_duties", WorkflowSettingPolicy.DeputyFailure(mapping, principal, deputy, [], true, from.AddDays(1)));
    }

    [Fact]
    public void Every_record_type_links_to_source_processes_that_stay_review_required()
    {
        var ids = WorkflowProcessMap.Processes.Select(p => p.Id).ToArray();
        Assert.Equal([.. Enumerable.Range(1, 24).Select(n => $"P-{n:00}")], ids);
        Assert.Equal(WorkflowCatalog.Subjects.Select(s => s.Code).Order(StringComparer.Ordinal), WorkflowProcessMap.MappedTypes);
        foreach (var s in WorkflowCatalog.Subjects)
        {
            var links = WorkflowProcessMap.For(s.Code); Assert.NotEmpty(links);
            Assert.All(links, l => { Assert.Equal("REVIEW_REQUIRED", l.State); Assert.Contains(l.ProcessId, ids); Assert.StartsWith("13.06 ", l.SourceRef, StringComparison.Ordinal); Assert.Contains(l.SourceStatus, new[] { "SOURCE", "PROPOSED" }); });
        }
        Assert.Equal(["P-14", "P-09"], WorkflowProcessMap.For("RISK_ASSESSMENT").Select(l => l.ProcessId));
        Assert.Equal("PROPOSED", Assert.Single(WorkflowProcessMap.For("TOWAGE_PLAN")).SourceStatus);
        Assert.Empty(WorkflowProcessMap.For("UNKNOWN_TYPE")); Assert.Empty(WorkflowProcessMap.For(null));
        Assert.DoesNotContain(typeof(WorkflowProcessMap).GetFields(), f => f.Name.Contains("Approved", StringComparison.OrdinalIgnoreCase));
    }
}
