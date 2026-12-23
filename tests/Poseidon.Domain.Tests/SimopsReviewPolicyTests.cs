using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// UAT4-SIMOPS-01: SIMOPS review record (50.01 Rev3 paragraphs 175-177, 831-838, N29 paragraph 463, SIM-01 paragraph 639). Synthetic FICTIONAL data only.
public sealed class SimopsReviewPolicyTests
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid();
    private static SimopsReviewContent Complete() => new("FICTIONAL chief officer", "FICTIONAL UHF channel 3 between both teams", "FICTIONAL no hot work while tank is open",
        [new(A, "FICTIONAL stop welding on gas alarm"), new(B, "FICTIONAL barrier tape between sites")]);

    [Fact]
    [Trait("Requirement", "UAT4-SIMOPS-01")]
    public void Each_command_has_its_own_right_and_every_decision_right_is_a_decision_authority()
    {
        Assert.Equal(["hse.simops.create", "hse.simops.update", "hse.simops.submit", "hse.simops.review.approve", "hse.simops.review.return", "hse.simops.review.reject",
            "hse.simops.revise", "hse.simops.withdraw"], SimopsReviewPolicy.Permissions);
        Assert.Equal(SimopsReviewPolicy.ApprovePermission, SimopsReviewPolicy.PermissionFor("APPROVE"));
        Assert.Equal(SimopsReviewPolicy.ReturnPermission, SimopsReviewPolicy.PermissionFor("RETURN"));
        Assert.Equal(SimopsReviewPolicy.RejectPermission, SimopsReviewPolicy.PermissionFor("REJECT"));
        Assert.Equal("", SimopsReviewPolicy.PermissionFor("ACCEPT"));
        // A decision right is never part of a role bundle; the preparation rights are.
        Assert.All(SimopsReviewPolicy.DecisionPermissions, p => Assert.True(MembershipRoleBundles.IsDecisionAuthority(p), p));
        Assert.All(SimopsReviewPolicy.Permissions.Except(SimopsReviewPolicy.DecisionPermissions), p => Assert.False(MembershipRoleBundles.IsDecisionAuthority(p), p));
        Assert.All(MembershipRoleBundles.All, b => Assert.Empty(b.Permissions.Intersect(SimopsReviewPolicy.DecisionPermissions)));
        Assert.Contains(SimopsReviewPolicy.CreatePermission, MembershipRoleBundles.Find("dpa-hseq")!.Permissions);
    }

    [Fact]
    [Trait("Requirement", "UAT4-SIMOPS-01")]
    public void The_lifecycle_follows_paragraphs_176_and_177()
    {
        Assert.Equal("IN_REVIEW", SimopsReviewPolicy.Next("DRAFT", "SUBMIT").ToState);
        Assert.Equal("IN_REVIEW", SimopsReviewPolicy.Next("RETURNED", "SUBMIT").ToState);
        Assert.Equal("RETURNED", SimopsReviewPolicy.Next("RETURNED", "EDIT").ToState);
        Assert.Equal("APPROVED", SimopsReviewPolicy.Next("IN_REVIEW", "APPROVE").ToState);
        Assert.Equal("RETURNED", SimopsReviewPolicy.Next("IN_REVIEW", "RETURN").ToState);
        Assert.Equal("REJECTED", SimopsReviewPolicy.Next("IN_REVIEW", "REJECT").ToState);
        // A revision is a new DRAFT; it never keeps the approval.
        Assert.Equal("DRAFT", SimopsReviewPolicy.Next("APPROVED", "REVISE").ToState);
        Assert.Equal("DRAFT", SimopsReviewPolicy.Next("REJECTED", "REVISE").ToState);
        Assert.All(new[] { "DRAFT", "IN_REVIEW", "RETURNED", "APPROVED", "REJECTED" }, s => Assert.Equal("WITHDRAWN", SimopsReviewPolicy.Next(s, "WITHDRAW").ToState));
        foreach (var (state, action) in new[] { ("IN_REVIEW", "EDIT"), ("APPROVED", "EDIT"), ("APPROVED", "SUBMIT"), ("DRAFT", "APPROVE"), ("RETURNED", "REJECT"), ("APPROVED", "APPROVE"),
                     ("DRAFT", "REVISE"), ("IN_REVIEW", "REVISE"), ("WITHDRAWN", "WITHDRAW"), ("WITHDRAWN", "REVISE"), ("WITHDRAWN", "EDIT") })
            Assert.Equal("invalid_state", SimopsReviewPolicy.Next(state, action).Failure);
        Assert.Equal("invalid_request", SimopsReviewPolicy.Next("DRAFT", "ACTIVATE").Failure);
        Assert.All(SimopsReviewPolicy.ReasonActions, a => Assert.Contains(a, SimopsReviewPolicy.Actions));
        Assert.DoesNotContain("EDIT", SimopsReviewPolicy.ReasonActions);
    }

    [Fact]
    [Trait("Requirement", "UAT4-SIMOPS-01")]
    public void A_draft_may_be_incomplete_but_a_submission_needs_coordinator_communication_controls_and_a_measure_per_overlap()
    {
        Assert.True(SimopsReviewPolicy.ValidDraft(SimopsReviewContent.Empty));
        Assert.Equal(["simops_coordinator", "simops_communication", "simops_controls", "simops_measures"], SimopsReviewPolicy.SubmitMissing(SimopsReviewContent.Empty, [A]));
        Assert.Empty(SimopsReviewPolicy.SubmitMissing(Complete(), [A, B]));
        Assert.Equal(["simops_measures"], SimopsReviewPolicy.SubmitMissing(Complete(), [A, B, Guid.NewGuid()]));
        Assert.False(SimopsReviewPolicy.ValidDraft(Complete() with { Measures = [new(A, "FICTIONAL one"), new(A, "FICTIONAL two")] }));
        Assert.False(SimopsReviewPolicy.ValidDraft(Complete() with { Measures = [new(Guid.Empty, "FICTIONAL one")] }));
        Assert.False(SimopsReviewPolicy.ValidDraft(Complete() with { Coordinator = " " }));
        Assert.False(SimopsReviewPolicy.ValidDraft(Complete() with { Coordinator = new string('x', 201) }));
        Assert.False(SimopsReviewPolicy.ValidDraft(Complete() with { Measures = null! }));
    }

    [Fact]
    [Trait("Requirement", "UAT4-SIMOPS-01")]
    public void The_coordinator_is_independent_of_the_review_and_of_the_reviewed_work()
    {
        var author = Guid.NewGuid(); var worker = Guid.NewGuid(); var coordinator = Guid.NewGuid();
        Assert.Equal(["decider_is_author"], SimopsReviewPolicy.IndependenceCheck(author, [author], [worker]).Reasons);
        Assert.Equal(["decider_in_work"], SimopsReviewPolicy.IndependenceCheck(worker, [author], [worker]).Reasons);
        Assert.Equal("OK", SimopsReviewPolicy.IndependenceCheck(coordinator, [author], [worker]).State);
    }

    [Fact]
    [Trait("Requirement", "UAT4-SIMOPS-01")]
    public void Only_an_approved_review_of_the_current_set_gives_credit()
    {
        var hash = new string('a', 64); var other = new string('b', 64);
        Assert.Equal(hash, SimopsReviewPolicy.Credit("APPROVED", hash));
        Assert.All(new[] { "DRAFT", "IN_REVIEW", "RETURNED", "REJECTED", "WITHDRAWN" }, s => Assert.Null(SimopsReviewPolicy.Credit(s, hash)));
        Assert.Equal("CURRENT", SimopsReviewPolicy.Use("APPROVED", hash, hash));
        Assert.Equal("REVIEW_REQUIRED", SimopsReviewPolicy.Use("APPROVED", hash, other));
        Assert.Equal("NOT_APPROVED", SimopsReviewPolicy.Use("IN_REVIEW", hash, hash));
        Assert.Equal("WITHDRAWN", SimopsReviewPolicy.Use("WITHDRAWN", hash, hash));
        // Gate: the approved membership hash is the reviewed hash; a stale one keeps the row UNKNOWN.
        var c = new PermitContent("HOT_WORK", "FICTIONAL job", "FICTIONAL engine room", null, "FICTIONAL scope", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(2), null, [], "NO", "NO", []);
        var conflict = new PermitSimopsConflict(A, "FICTIONAL-PTW-A", null, "ACTIVE", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(1), "FICTIONAL engine room", ["SAME_LOCATION"]);
        var live = PermitToWorkPolicy.SimopsHash(c, [conflict]);
        Assert.Equal("OK", PermitToWorkPolicy.SimopsCheck(c, new([conflict], live, SimopsReviewPolicy.Credit("APPROVED", live))).State);
        Assert.Equal(["simops_review_required"], PermitToWorkPolicy.SimopsCheck(c, new([conflict], live, SimopsReviewPolicy.Credit("IN_REVIEW", live))).Reasons);
        Assert.Equal(["simops_review_stale"], PermitToWorkPolicy.SimopsCheck(c, new([conflict], live, SimopsReviewPolicy.Credit("APPROVED", other))).Reasons);
    }
}
