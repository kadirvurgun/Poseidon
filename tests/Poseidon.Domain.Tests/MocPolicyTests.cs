using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// 13.05 management-of-change; 50.01 Rev3 §14-15.
[Trait("Requirement", "SCREENS-SAFETY")]
public sealed class MocPolicyTests
{
    private static readonly Guid Vessel = Guid.NewGuid(), Author = Guid.NewGuid(), Submitter = Guid.NewGuid();
    private static readonly DateTimeOffset Start = new(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);
    private const string Reason = "FICTIONAL recorded reason";
    private static readonly MocContent Empty = new(null, null, null, null, null, [Vessel], [], [], null, null, null, null, [], [], null, null, [], null, []);
    private static readonly MocContent Complete = new("EQUIPMENT", "FICTIONAL pump change", "FICTIONAL description", "FICTIONAL justification", "Chief Engineer", [Vessel], [], ["FICTIONAL-SRC-1"],
        Start, Start.AddDays(2), false, null, ["FICTIONAL-BASE-1"], ["FICTIONAL-TARGET-1"], Guid.NewGuid(), "FICTIONAL rollback", ["FICTIONAL flow test"], "FICTIONAL toolbox talk", []);
    private static MocReview Given(string type, Guid actor) => new(type, "APPROVE", actor, "hash");
    private static MocReview[] AllReviews() => [Given("TECHNICAL", Guid.NewGuid()), Given("SAFETY", Guid.NewGuid()), Given("OPERATIONS", Guid.NewGuid())];

    [Fact]
    public void An_empty_draft_is_storable_and_submission_names_every_open_answer()
    {
        Assert.True(MocPolicy.ValidDraft(Empty, Vessel));
        var missing = MocPolicy.SubmitMissing(Empty, false, MocImpact.Complete);
        Assert.Equal(["type", "title", "description", "justification", "owner_role", "change_sources", "proposed_window", "temporary", "baseline_refs", "target_refs", "risk_assessment", "rollback_plan",
            "verification_criteria", "communication_plan"], missing);
        var blocked = MocPolicy.Submit("DRAFT", missing);
        Assert.Equal(((string?)null, "moc_incomplete"), (blocked.ToState, blocked.Failure)); Assert.Equal(missing, blocked.Missing);
        Assert.Empty(MocPolicy.SubmitMissing(Complete, true, MocImpact.Complete)); Assert.Equal("IN_REVIEW", MocPolicy.Submit("RETURNED", []).ToState);
    }

    [Fact]
    public void A_risk_link_counts_only_while_its_assessment_is_approved_and_a_temporary_change_needs_an_expiry()
    {
        Assert.Equal(["risk_assessment_not_approved"], MocPolicy.SubmitMissing(Complete, false, MocImpact.Complete));
        Assert.Equal(["expiry_at"], MocPolicy.SubmitMissing(Complete with { Temporary = true }, true, MocImpact.Complete));
        Assert.Equal(["temporary"], MocPolicy.SubmitMissing(Complete with { Temporary = null }, true, MocImpact.Complete)); // unanswered is never "permanent"
    }

    [Fact]
    public void Contradictory_content_is_refused_even_in_a_draft()
    {
        Assert.False(MocPolicy.ValidDraft(null, Vessel));
        Assert.False(MocPolicy.ValidDraft(Empty, Guid.NewGuid())); // the lead vessel must be one of the affected vessels
        Assert.False(MocPolicy.ValidDraft(Empty with { VesselIds = [Vessel, Vessel] }, Vessel));
        Assert.False(MocPolicy.ValidDraft(Empty with { Type = "INVENTED" }, Vessel));
        Assert.False(MocPolicy.ValidDraft(Complete with { WindowTo = Start }, Vessel));
        Assert.False(MocPolicy.ValidDraft(Complete with { ExpiryAt = Start.AddDays(1) }, Vessel)); // a permanent change has no expiry
        Assert.False(MocPolicy.ValidDraft(Complete with { Temporary = true, ExpiryAt = Start }, Vessel));
        Assert.True(MocPolicy.ValidDraft(Complete with { Temporary = true, ExpiryAt = Start.AddDays(1) }, Vessel));
        Assert.False(MocPolicy.ValidDraft(Complete with { BaselineRefs = ["A", "A"] }, Vessel));
    }

    [Fact]
    public void Three_review_types_need_three_people_who_neither_prepared_nor_submitted_the_change()
    {
        MocTransition Review(Guid actor, string type = "SAFETY", string decision = "APPROVE", string state = "IN_REVIEW", params MocReview[] current) =>
            MocPolicy.Review(state, type, decision, Reason, actor, [Author], Submitter, current);
        Assert.Equal("separation_of_duties", Review(Author).Failure); Assert.Equal("separation_of_duties", Review(Submitter).Failure); Assert.Equal("separation_of_duties", Review(Guid.Empty).Failure);
        var technical = Guid.NewGuid();
        Assert.Equal("separation_of_duties", Review(technical, current: Given("TECHNICAL", technical)).Failure);
        Assert.Equal("review_exists", Review(Guid.NewGuid(), "TECHNICAL", current: Given("TECHNICAL", technical)).Failure);
        Assert.Equal("invalid_request", Review(Guid.NewGuid(), "APPROVAL").Failure);
        Assert.Equal("invalid_state", Review(Guid.NewGuid(), state: "DRAFT").Failure);
        Assert.Equal("IN_REVIEW", Review(Guid.NewGuid()).ToState); // a single review never approves
        Assert.Equal("RETURNED", Review(Guid.NewGuid(), decision: "RETURN").ToState); Assert.Equal("REJECTED", Review(Guid.NewGuid(), decision: "REJECT").ToState);
        Assert.Equal("invalid_request", MocPolicy.Review("IN_REVIEW", "SAFETY", "APPROVE", "short", Guid.NewGuid(), [Author], Submitter, []).Failure);
    }

    [Fact]
    public void Approval_needs_every_review_and_another_person_than_the_preparer_and_submitter()
    {
        var reviews = AllReviews();
        var early = MocPolicy.Approve("IN_REVIEW", Reason, Guid.NewGuid(), [Author], Submitter, reviews[..2], MocImpact.Complete);
        Assert.Equal("moc_reviews_incomplete", early.Failure); Assert.Equal(["OPERATIONS"], early.Missing);
        Assert.Equal("separation_of_duties", MocPolicy.Approve("IN_REVIEW", Reason, Author, [Author], Submitter, reviews, MocImpact.Complete).Failure);
        Assert.Equal("separation_of_duties", MocPolicy.Approve("IN_REVIEW", Reason, Submitter, [Author], Submitter, reviews, MocImpact.Complete).Failure);
        Assert.All(reviews, r => Assert.Equal("separation_of_duties", MocPolicy.Approve("IN_REVIEW", Reason, r.ActorId, [Author], Submitter, reviews, MocImpact.Complete).Failure));
        Assert.Equal("invalid_state", MocPolicy.Approve("APPROVED", Reason, Guid.NewGuid(), [Author], Submitter, reviews, MocImpact.Complete).Failure);
        Assert.Equal("APPROVED", MocPolicy.Approve("IN_REVIEW", Reason, Guid.NewGuid(), [Author], Submitter, reviews, MocImpact.Complete).ToState);
    }

    [Fact]
    public void An_unknown_impact_closes_submission_and_approval_and_is_nobodys_step()
    {
        Assert.Equal(MocImpact.Unknown, default);
        var missing = MocPolicy.SubmitMissing(Complete, true, MocImpact.Unknown); Assert.Equal(["impact_snapshot"], missing);
        Assert.Equal("moc_incomplete", MocPolicy.Submit("DRAFT", missing).Failure); Assert.Equal("moc_incomplete", MocPolicy.Submit("RETURNED", missing).Failure);
        var approval = MocPolicy.Approve("IN_REVIEW", Reason, Guid.NewGuid(), [Author], Submitter, AllReviews(), MocImpact.Unknown);
        Assert.Equal(((string?)null, "moc_incomplete"), (approval.ToState, approval.Failure)); Assert.Equal(["impact_snapshot"], approval.Missing);
        Assert.Equal("AWAIT_IMPACT", MocPolicy.NextStep("DRAFT", missing, true, MocImpact.Unknown)); Assert.Equal("AWAIT_IMPACT", MocPolicy.NextStep("IN_REVIEW", [], false, MocImpact.Unknown));
        Assert.Equal("PREPARE_CHANGE", MocPolicy.NextStep("DRAFT", ["title", .. missing], true, MocImpact.Unknown)); Assert.Equal("PREPARE_CHANGE", MocPolicy.NextStep("DRAFT", [], true, MocImpact.Complete));
        Assert.Equal("REVIEW_CHANGE", MocPolicy.NextStep("IN_REVIEW", [], true, MocImpact.Unknown)); Assert.Equal("APPROVE_CHANGE", MocPolicy.NextStep("IN_REVIEW", [], false, MocImpact.Complete));
        // Drafting work stays possible: a draft can always be cancelled and a draft with open answers stored.
        Assert.Equal("CANCELLED", MocPolicy.Cancel("DRAFT", Reason).ToState); Assert.True(MocPolicy.ValidDraft(Empty, Vessel));
    }

    [Fact]
    public void An_approval_is_never_shown_as_applied_and_expires_into_a_new_review()
    {
        var temporary = Complete with { Temporary = true, ExpiryAt = Start.AddDays(1) };
        Assert.Equal("NOT_APPROVED", MocPolicy.CurrentUse("IN_REVIEW", Complete, true, Start));
        Assert.Equal("APPROVED_NOT_APPLIED", MocPolicy.CurrentUse("APPROVED", Complete, true, Start.AddYears(5)));
        Assert.Equal("REVIEW_REQUIRED", MocPolicy.CurrentUse("APPROVED", Complete, false, Start));
        Assert.Equal("APPROVED_NOT_APPLIED", MocPolicy.CurrentUse("APPROVED", temporary, true, Start));
        Assert.Equal("REVIEW_REQUIRED", MocPolicy.CurrentUse("APPROVED", temporary, true, Start.AddDays(1)));
        Assert.Equal("DRAFT", MocPolicy.Revise("APPROVED", Reason).ToState); Assert.Equal("invalid_state", MocPolicy.Revise("DRAFT", Reason).Failure);
        Assert.Equal("CANCELLED", MocPolicy.Cancel("APPROVED", Reason).ToState); Assert.Equal("invalid_state", MocPolicy.Cancel("REJECTED", Reason).Failure);
        Assert.DoesNotContain("APPLIED", MocPolicy.States); Assert.DoesNotContain("CLOSED", MocPolicy.States);
    }
}
