using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// OFF-06 (RAD-001-AC3): offline risk assessment capture never moves an assessment through its review workflow, never
// approves it and never states a new control effectiveness PASS (the residual-risk acceptance basis stays online).
// Synthetic FICTIONAL values only.
public sealed class RiskAssessmentOfflineRulesTests
{
    public static TheoryData<string, string?> Cases()
    {
        var data = new TheoryData<string, string?>();
        foreach (var op in RiskAssessmentOfflineRules.Operations)
        {
            data.Add(op, null);
            foreach (var state in RiskPolicy.AssessmentStates) data.Add(op, state);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    [Trait("Requirement", "RAD-001-AC3")]
    public void A_replay_never_changes_the_assessment_state_and_never_reaches_review_or_approval(string operation, string? state)
    {
        var after = RiskAssessmentOfflineRules.StateAfter(operation, state);
        if (after == null) { Assert.False(RiskAssessmentOfflineRules.StateAllows(operation, state)); return; }
        Assert.Equal(RiskPolicy.Draft, after);
        Assert.Equal(operation == RiskAssessmentOfflineRules.Create ? null : RiskPolicy.Draft, state);
        Assert.NotEqual(RiskPolicy.Approved, after); Assert.NotEqual(RiskPolicy.InReview, after);
    }

    [Fact]
    public void Only_draft_create_and_edit_exist_and_no_review_step_is_an_offline_operation()
    {
        Assert.Equal(["risk-assessment.draft.create.v1", "risk-assessment.draft.edit.v1"], RiskAssessmentOfflineRules.Operations);
        foreach (var decision in RiskPolicy.AssessmentDecisions.Concat(RiskPolicy.AckChoices).Concat(["SUBMIT", "AMEND", "APPROVE"]))
            Assert.False(RiskAssessmentOfflineRules.IsOfflineOperation(decision));
        Assert.False(RiskAssessmentOfflineRules.IsOfflineOperation(null));
        Assert.False(RiskAssessmentOfflineRules.IsOfflineOperation("risk-assessment.approve.v1"));
    }

    [Fact]
    public void Edits_are_limited_to_a_draft_and_create_requires_a_new_assessment()
    {
        Assert.True(RiskAssessmentOfflineRules.StateAllows(RiskAssessmentOfflineRules.Create, null));
        Assert.False(RiskAssessmentOfflineRules.StateAllows(RiskAssessmentOfflineRules.Create, RiskPolicy.Draft));
        Assert.True(RiskAssessmentOfflineRules.StateAllows(RiskAssessmentOfflineRules.Edit, RiskPolicy.Draft));
        // A returned assessment would move back to DRAFT by an edit: that status change stays online.
        foreach (var state in new[] { RiskPolicy.Returned, RiskPolicy.InReview, RiskPolicy.Approved })
            Assert.False(RiskAssessmentOfflineRules.StateAllows(RiskAssessmentOfflineRules.Edit, state));
        Assert.False(RiskAssessmentOfflineRules.StateAllows(RiskAssessmentOfflineRules.Edit, null));
        Assert.False(RiskAssessmentOfflineRules.StateAllows("unknown", RiskPolicy.Draft));
    }

    [Fact]
    public void A_moved_assessment_is_a_material_conflict_and_only_an_explicit_reasoned_choice_resolves_it()
    {
        Assert.Equal(RiskAssessmentOfflineRules.Committed, RiskAssessmentOfflineRules.Result(false, null, 3, 3));
        Assert.Equal(RiskAssessmentOfflineRules.MaterialConflict, RiskAssessmentOfflineRules.Result(false, null, 3, 4));
        Assert.Equal(RiskAssessmentOfflineRules.ServerRetained, RiskAssessmentOfflineRules.Result(true, RiskAssessmentOfflineRules.KeepServer, 4, 4));
        Assert.Equal(RiskAssessmentOfflineRules.Committed, RiskAssessmentOfflineRules.Result(true, RiskAssessmentOfflineRules.UseCaptured, 4, 4));
        Assert.True(RiskAssessmentOfflineRules.ValidChoice(RiskAssessmentOfflineRules.KeepServer, RiskAssessmentOfflineRules.KeepServerReason));
        Assert.True(RiskAssessmentOfflineRules.ValidChoice(RiskAssessmentOfflineRules.UseCaptured, RiskAssessmentOfflineRules.UseCapturedReason));
        Assert.False(RiskAssessmentOfflineRules.ValidChoice(RiskAssessmentOfflineRules.UseCaptured, RiskAssessmentOfflineRules.KeepServerReason));
        Assert.False(RiskAssessmentOfflineRules.ValidChoice("lastWriteWins", RiskAssessmentOfflineRules.UseCapturedReason));
        Assert.False(RiskAssessmentOfflineRules.ValidChoice(null, null));
    }

    private static readonly Guid FallHazard = Guid.NewGuid();
    private static RiskControl Control(Guid id, string? effectiveness) => new(id, "FICTIONAL guard rail", "PROPOSED", null, true, [], null, effectiveness, []);
    private static RiskAssessmentContent Content(params RiskControl[] controls) => ContentIn(FallHazard, controls);
    private static RiskAssessmentContent ContentIn(Guid hazard, params RiskControl[] controls) => new("FICTIONAL", null, null, null, null,
        [new RiskHazard(hazard, null, "FICTIONAL fall", [], new(null, null, null), controls, [], new(null, null, null))], null, [], []);

    [Fact]
    [Trait("Requirement", "RAD-001-AC3")]
    public void A_new_control_effectiveness_pass_is_never_an_offline_statement_and_unknown_is_never_upgraded()
    {
        Guid kept = Guid.NewGuid(), added = Guid.NewGuid();
        var server = Content(Control(kept, RiskPolicy.Pass));
        // Keeping a PASS already stated online is allowed; FAIL / UNKNOWN / not stated are allowed.
        Assert.Empty(RiskAssessmentOfflineRules.NewEffectivenessClaims(server, Content(Control(kept, RiskPolicy.Pass), Control(added, null))));
        Assert.Empty(RiskAssessmentOfflineRules.NewEffectivenessClaims(server, Content(Control(kept, RiskPolicy.Fail), Control(added, RiskPolicy.Unknown))));
        // Stating PASS for a new control, or upgrading UNKNOWN to PASS, is refused.
        Assert.Equal([added], RiskAssessmentOfflineRules.NewEffectivenessClaims(server, Content(Control(kept, RiskPolicy.Pass), Control(added, RiskPolicy.Pass))));
        Assert.Equal([kept], RiskAssessmentOfflineRules.NewEffectivenessClaims(Content(Control(kept, RiskPolicy.Unknown)), Content(Control(kept, RiskPolicy.Pass))));
        // A created assessment has no base: any PASS is a new claim.
        Assert.Equal([kept], RiskAssessmentOfflineRules.NewEffectivenessClaims(null, Content(Control(kept, RiskPolicy.Pass))));
        Assert.Empty(RiskAssessmentOfflineRules.NewEffectivenessClaims(null, null));
    }

    [Fact]
    [Trait("Requirement", "RAD-001-AC3")]
    public void A_kept_pass_must_be_the_same_statement_reusing_a_control_id_for_changed_content_is_a_new_claim()
    {
        var id = Guid.NewGuid(); var evidence = Guid.NewGuid();
        var stated = Control(id, RiskPolicy.Pass) with { BarrierRefs = ["FICTIONAL-B1"], BarrierType = "PREVENTIVE", EvidenceRefs = [evidence] };
        var server = Content(stated);
        // Unchanged statement (an owner change is not part of it): kept.
        Assert.Empty(RiskAssessmentOfflineRules.NewEffectivenessClaims(server, Content(stated with { Owner = "FICTIONAL bosun" })));
        // The same id with changed content is a new PASS statement: refused offline.
        foreach (var changed in new[] { stated with { Description = "FICTIONAL other barrier" }, stated with { Kind = "EXISTING" }, stated with { Required = false },
            stated with { BarrierRefs = ["FICTIONAL-B2"] }, stated with { BarrierType = "MITIGATIVE" }, stated with { EvidenceRefs = [] } })
            Assert.Equal([id], RiskAssessmentOfflineRules.NewEffectivenessClaims(server, Content(changed)));
        // Moved under another hazard: a new statement about another hazard.
        Assert.Equal([id], RiskAssessmentOfflineRules.NewEffectivenessClaims(server, ContentIn(Guid.NewGuid(), stated)));
        // Downgrading is always allowed.
        Assert.Empty(RiskAssessmentOfflineRules.NewEffectivenessClaims(server, Content(stated with { Description = "FICTIONAL changed", Effectiveness = RiskPolicy.Unknown })));
    }

    [Fact]
    [Trait("Requirement", "RAD-001-AC3")]
    public void A_chained_capture_stands_on_its_predecessor_only_with_the_matching_digest_and_a_newer_predecessor()
    {
        var digest = new string('A', 64); var other = new string('B', 64);
        // Edited from the queued predecessor content (digest declared and equal): the predecessor's outcome is the base.
        Assert.Equal(OfflineChainBase.PredecessorCommitted, OfflineChainRules.Base(true, 4, digest, digest, 3));
        Assert.Equal(OfflineChainBase.PredecessorUnapplied, OfflineChainRules.Base(false, 4, digest, digest, 3));
        // Edited from the server copy (no digest) or another content (other digest): own read, so a moved head conflicts.
        Assert.Equal(OfflineChainBase.OwnRead, OfflineChainRules.Base(true, 4, digest, null, 3));
        Assert.Equal(OfflineChainBase.OwnRead, OfflineChainRules.Base(true, 4, digest, other, 3));
        Assert.Equal(OfflineChainBase.OwnRead, OfflineChainRules.Base(true, 4, digest, digest.ToLowerInvariant(), 3));
        // QA OFF-06 #2: a predecessor already part of the read (a create committed long ago) is ignored.
        Assert.Equal(OfflineChainBase.OwnRead, OfflineChainRules.Base(true, 1, digest, digest, 7));
        Assert.Equal(OfflineChainBase.OwnRead, OfflineChainRules.Base(true, 7, digest, digest, 7));
        Assert.Equal(RiskAssessmentOfflineRules.MaterialConflict, RiskAssessmentOfflineRules.Result(false, null, 3, 4));
        Assert.True(OfflineChainRules.ValidDigest(digest)); Assert.False(OfflineChainRules.ValidDigest("abc")); Assert.False(OfflineChainRules.ValidDigest(null));
    }

    [Fact]
    [Trait("Requirement", "RAD-001-AC3")]
    public void Use_captured_never_restores_a_pass_the_current_server_copy_withdrew()
    {
        var id = Guid.NewGuid();
        var stated = Content(Control(id, RiskPolicy.Pass)); var withdrawn = Content(Control(id, RiskPolicy.Unknown));
        // Base stated PASS, the captured copy keeps it, the server withdrew it since: applying the captured copy is refused.
        Assert.Equal([id], RiskAssessmentOfflineRules.ResolutionClaims(stated, stated, withdrawn));
        // Base did not state it, the server states it now: still a new offline statement relative to the base.
        Assert.Equal([id], RiskAssessmentOfflineRules.ResolutionClaims(withdrawn, stated, stated));
        Assert.Empty(RiskAssessmentOfflineRules.ResolutionClaims(stated, stated, stated));
        Assert.Empty(RiskAssessmentOfflineRules.ResolutionClaims(stated, withdrawn, withdrawn));
    }
}
