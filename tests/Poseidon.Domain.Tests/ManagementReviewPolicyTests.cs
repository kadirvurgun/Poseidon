using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// 63.04 §6-14: what may be stored, what an approval would still need, and the order of meeting facts. Synthetic content only.
[Trait("Category", "Unit")]
[Trait("Requirement", "SCREENS-MGMT-REVIEW")]
public sealed class ManagementReviewPolicyTests
{
    private const string Why = "FICTIONAL recorded reason";
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Session = Guid.NewGuid();
    private static ReviewFact Fact(string kind, double? hoursAgo = 1, string? disposition = null, Guid? person = null, Guid? replaces = null, Guid? session = null) =>
        new(Guid.NewGuid(), session ?? Session, kind, hoursAgo is { } h ? Now.AddHours(-h) : null, person, disposition, replaces);
    private static ReviewFact Start(double? hoursAgo = 3) => Fact(ManagementReviewPolicy.SessionStart, hoursAgo);
    private static ReviewFact Finish(double? hoursAgo = 1) => Fact(ManagementReviewPolicy.SessionFinish, hoursAgo, "COMPLETED_REPORTED");
    private static ReviewFact Present(double? hoursAgo = 2) => Fact(ManagementReviewPolicy.Attendance, hoursAgo, "PRESENT_REPORTED", Guid.NewGuid());
    private static ReviewStep Record(string state, ReviewFact fact, string? text, string? correction, params ReviewFact[] facts) => ManagementReviewPolicy.RecordFact(state, fact, text, correction, facts, fact.PersonId != null, Now);
    private static ReviewPlanContent Plan() => new(Now, Now.AddHours(2), Guid.NewGuid(), [Guid.NewGuid()], [new("A-1", "FICTIONAL item", Guid.NewGuid(), "FICTIONAL output", [])]);
    private static ReviewCommitmentSpec Commitment() => new("C-1", "RESOURCE_REVIEW", "FICTIONAL deliverable", Guid.NewGuid(), new(2027, 1, 31), "FICTIONAL criterion", Guid.NewGuid(), new(2027, 2, 1), new(2027, 4, 30));

    [Fact]
    public void An_empty_draft_can_be_kept_and_names_every_open_point()
    {
        var plan = new ReviewPlanContent(null, null, null, [], []);
        Assert.True(ManagementReviewPolicy.ValidPlan(plan));
        Assert.Equal(["meeting_window", "chair", "participants", "agenda", "governance_policy"], ManagementReviewPolicy.PlanMissing(plan));
        var decision = new ReviewDecisionContent(null, null, null, []);
        Assert.True(ManagementReviewPolicy.ValidDecision(decision));
        Assert.Equal(["decision_kind", "agenda_key", "statement", "governance_policy"], ManagementReviewPolicy.DecisionMissing(decision));
    }

    [Fact]
    public void The_missing_governance_policy_stays_open_whatever_is_filled_in()
    {
        Assert.Equal([ManagementReviewPolicy.PolicyMissing], ManagementReviewPolicy.PlanMissing(Plan()));
        Assert.Equal([ManagementReviewPolicy.PolicyMissing], ManagementReviewPolicy.DecisionMissing(new("GOVERNANCE_DIRECTIVE", "A-1", "FICTIONAL decision", [Commitment()])));
        Assert.Equal([ManagementReviewPolicy.PolicyMissing], ManagementReviewPolicy.MinutesMissing(new("GAPS_IDENTIFIED", "FICTIONAL summary", null, null), [Start(), Present(), Finish()], true, true));
        // No state of the record stands for an approved or a closed review.
        Assert.Equal(["DRAFT", "IN_PROGRESS", "CANCELLED"], ManagementReviewPolicy.States);
    }

    [Fact]
    public void Safety_reports_investigations_and_their_actions_are_no_agenda_input()
    {
        Assert.Equal(["DOCUMENT", "INSPECTION", "FINDING", "RISK", "CHANGE"], ManagementReviewPolicy.InputKinds);
        foreach (var kind in new[] { "SAFETY_EVENT", "SAFETY_ACTION", "INVESTIGATION", "" }) Assert.False(ManagementReviewPolicy.ValidInputs([new(kind, Guid.NewGuid())]));
        var link = new ReviewInputRef("RISK", Guid.NewGuid()); Assert.True(ManagementReviewPolicy.ValidInputs([link])); Assert.False(ManagementReviewPolicy.ValidInputs([link, link]));
    }

    [Fact]
    public void Commitments_need_an_owner_a_due_date_and_an_evaluator_other_than_the_owner()
    {
        var c = Commitment(); ReviewDecisionContent With(ReviewCommitmentSpec s) => new("GOVERNANCE_DIRECTIVE", "A-1", "FICTIONAL decision", [s]);
        foreach (var open in new[] { c with { OwnerId = null }, c with { DueDate = null }, c with { Criterion = null }, c with { EvaluatorId = null }, c with { EvaluatorId = c.OwnerId } })
        { Assert.True(ManagementReviewPolicy.ValidDecision(With(open))); Assert.Contains("commitment_incomplete", ManagementReviewPolicy.DecisionMissing(With(open))); }
        Assert.Contains("commitments", ManagementReviewPolicy.DecisionMissing(new("GOVERNANCE_DIRECTIVE", "A-1", "FICTIONAL decision", [])));
        // A referral or "no action" carries no governance commitment.
        foreach (var kind in new[] { "CAPA_REFERRAL", "SOURCE_CHANGE_REQUEST", "NO_ACTION" }) Assert.False(ManagementReviewPolicy.ValidDecision(new(kind, null, null, [c])));
    }

    [Fact]
    public void A_meeting_starts_once_and_ends_before_its_minutes()
    {
        var start = Start(); var finish = Finish();
        Assert.Equal("IN_PROGRESS", Record("DRAFT", start, Why, null).ToState);
        // A real meeting after a cancelled plan is still a fact.
        Assert.Equal("IN_PROGRESS", Record("CANCELLED", Start(), Why, null).ToState);
        Assert.Equal("invalid_state", Record("IN_PROGRESS", Fact(ManagementReviewPolicy.SessionStart, session: Guid.NewGuid()), Why, null, start).Failure);
        Assert.Equal("invalid_state", Record("DRAFT", Present(), null, null).Failure);
        Assert.Equal("invalid_state", Record("IN_PROGRESS", finish, Why, null, start, Finish()).Failure);
        var early = ManagementReviewPolicy.SaveDraft("IN_PROGRESS", ManagementReviewPolicy.Minutes, [start]);
        Assert.Equal("management_review_incomplete", early.Failure); Assert.Equal(["finished_session"], early.Missing);
        Assert.Equal("IN_PROGRESS", ManagementReviewPolicy.SaveDraft("IN_PROGRESS", ManagementReviewPolicy.Minutes, [start, finish]).ToState);
        Assert.Equal("invalid_state", ManagementReviewPolicy.SaveDraft("DRAFT", ManagementReviewPolicy.Minutes, []).Failure);
    }

    [Fact]
    public void Fact_times_are_never_invented_never_in_the_future_and_stay_in_order()
    {
        var start = Start();
        Assert.Equal("invalid_request", Record("IN_PROGRESS", Present(-1), null, null, start).Failure);
        Assert.Equal("fact_clock_invalid", Record("IN_PROGRESS", Present(5), null, null, start).Failure);
        Assert.Equal("fact_clock_invalid", Record("IN_PROGRESS", Finish(5), Why, null, start).Failure);
        // An unknown time needs an explanation and stays an open point.
        Assert.Equal("invalid_request", Record("IN_PROGRESS", Present(null), null, null, start).Failure);
        var unknown = Present(null); Assert.Equal("IN_PROGRESS", Record("IN_PROGRESS", unknown, Why, null, start).ToState);
        Assert.Contains("clock_unresolved", ManagementReviewPolicy.MinutesMissing(new("INCOMPLETE", "FICTIONAL", null, null), [start, unknown, Finish()], true, true));
    }

    [Fact]
    public void A_correction_points_to_the_current_fact_of_the_same_kind_and_keeps_the_original()
    {
        var start = Start(); var wrong = Present(); var right = Fact(ManagementReviewPolicy.Attendance, 2, "ABSENT_REPORTED", wrong.PersonId, wrong.Id);
        Assert.Equal("invalid_request", Record("IN_PROGRESS", right, null, null, start, wrong).Failure);
        Assert.Equal("invalid_request", Record("IN_PROGRESS", Present(), null, Why, start).Failure);
        Assert.Equal("IN_PROGRESS", Record("IN_PROGRESS", right, null, Why, start, wrong).ToState);
        Assert.Equal([start, right], ManagementReviewPolicy.Effective([start, wrong, right]));
        // The replaced fact cannot be corrected a second time, and a fact cannot become another kind.
        Assert.Equal("linked_resource_unavailable", Record("IN_PROGRESS", right with { Id = Guid.NewGuid() }, null, Why, start, wrong, right).Failure);
        Assert.Equal("linked_resource_unavailable", Record("IN_PROGRESS", Fact("GENERAL", 2, replaces: wrong.Id), Why, Why, start, wrong).Failure);
        Assert.Contains("attendance", ManagementReviewPolicy.MinutesMissing(new("INCOMPLETE", "FICTIONAL", null, null), [start, wrong, right, Finish()], true, true));
    }

    [Fact]
    public void Only_a_draft_without_a_meeting_can_be_cancelled_and_only_with_a_reason()
    {
        Assert.Equal("CANCELLED", ManagementReviewPolicy.Cancel("DRAFT", Why, false).ToState);
        Assert.Equal("invalid_request", ManagementReviewPolicy.Cancel("DRAFT", "short", false).Failure);
        Assert.Equal("invalid_state", ManagementReviewPolicy.Cancel("DRAFT", Why, true).Failure); Assert.Equal("invalid_state", ManagementReviewPolicy.Cancel("IN_PROGRESS", Why, false).Failure);
        Assert.Equal("invalid_state", ManagementReviewPolicy.SaveDraft("CANCELLED", ManagementReviewPolicy.Decision, []).Failure);
        Assert.Equal("CANCELLED", ManagementReviewPolicy.SaveDraft("CANCELLED", ManagementReviewPolicy.Plan, []).ToState);
    }
}
