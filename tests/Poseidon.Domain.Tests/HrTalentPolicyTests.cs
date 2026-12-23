using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// HR-PARTIAL-SCREENS-20261207: position catalog, training plan, qualification review and dashboard rules. Synthetic text only.
public sealed class HrTalentPolicyTests
{
    private static readonly DateOnly Today = new(2026, 12, 7);

    [Fact]
    [Trait("Requirement", "HR-PARTIAL-SCREENS-20261207")]
    public void A_catalog_position_needs_a_code_and_a_title_and_keeps_its_code()
    {
        Assert.Empty(HrPositionCatalogPolicy.Validate("fic-deck_1", true, "FICTIONAL deck rating", "Deck", "Rating", ["STCW II/4"], ["Mooring"]));
        Assert.Equal("FIC-DECK_1", HrPositionCatalogPolicy.NormalizeCode(" fic-deck_1 "));
        var missing = HrPositionCatalogPolicy.Validate(null, true, " ", null, null, null, null);
        Assert.Equal(["code", "title"], missing.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("code_pattern", Assert.Single(HrPositionCatalogPolicy.Validate("A B", true, "x", null, null, null, null)["code"]));
        // An edit never sends a new code.
        Assert.Equal("code_immutable", Assert.Single(HrPositionCatalogPolicy.Validate("FIC", false, "x", null, null, null, null)["code"]));
        Assert.False(HrPositionCatalogPolicy.ValidCode(new string('A', 33)));
    }

    [Fact]
    [Trait("Requirement", "HR-PARTIAL-SCREENS-20261207")]
    public void Certificate_and_competence_references_are_refused_when_empty_duplicated_or_too_many()
    {
        Assert.True(HrPositionCatalogPolicy.ValidReferences(null));
        Assert.True(HrPositionCatalogPolicy.ValidReferences(["A", "B"]));
        Assert.False(HrPositionCatalogPolicy.ValidReferences(["A", "a"]));
        Assert.False(HrPositionCatalogPolicy.ValidReferences([""]));
        Assert.False(HrPositionCatalogPolicy.ValidReferences(["line\nbreak"]));
        Assert.False(HrPositionCatalogPolicy.ValidReferences([.. Enumerable.Range(0, 33).Select(i => "R" + i)]));
        Assert.Equal(["A", "B"], HrPositionCatalogPolicy.References([" A", "B "]));
    }

    [Fact]
    [Trait("Requirement", "HR-PARTIAL-SCREENS-20261207")]
    public void Retiring_and_reactivating_a_position_needs_a_reason_and_a_real_change()
    {
        Assert.Equal(((string?)null, (string?)"Retired"), HrPositionCatalogPolicy.Move("Active", "Retire", "FICTIONAL no longer used"));
        Assert.Equal(((string?)null, (string?)"Active"), HrPositionCatalogPolicy.Move("Retired", "Reactivate", "FICTIONAL used again"));
        Assert.Equal("reason_required", HrPositionCatalogPolicy.Move("Active", "Retire", " ").Failure);
        Assert.Equal("invalid_transition", HrPositionCatalogPolicy.Move("Retired", "Retire", "FICTIONAL").Failure);
        Assert.Equal("invalid_action", HrPositionCatalogPolicy.Move("Active", "Delete", "FICTIONAL").Failure);
    }

    [Fact]
    [Trait("Requirement", "HR-PARTIAL-SCREENS-20261207")]
    public void A_plan_item_is_scheduled_with_a_date_and_provider_and_completed_only_in_the_past()
    {
        Assert.Equal("training_schedule_incomplete", HrTrainingPlanPolicy.Move("Planned", "Schedule", null, "FICTIONAL academy", null, Today, null).Failure);
        Assert.Equal("training_schedule_incomplete", HrTrainingPlanPolicy.Move("Planned", "Schedule", Today, null, null, Today, null).Failure);
        Assert.Equal("Scheduled", HrTrainingPlanPolicy.Move("Planned", "Schedule", Today, "FICTIONAL academy", null, Today, null).ToState);
        Assert.Equal("invalid_transition", HrTrainingPlanPolicy.Move("Scheduled", "Schedule", Today, "FICTIONAL academy", null, Today, null).Failure);
        Assert.Equal("training_completion_date_invalid", HrTrainingPlanPolicy.Move("Scheduled", "Complete", null, null, Today.AddDays(1), Today, null).Failure);
        Assert.Equal("training_completion_date_invalid", HrTrainingPlanPolicy.Move("Planned", "Complete", null, null, null, Today, null).Failure);
        Assert.Equal("Completed", HrTrainingPlanPolicy.Move("Planned", "Complete", null, null, Today, Today, null).ToState);
        Assert.Equal("reason_required", HrTrainingPlanPolicy.Move("Planned", "Cancel", null, null, null, Today, null).Failure);
        Assert.Equal("Cancelled", HrTrainingPlanPolicy.Move("Scheduled", "Cancel", null, null, null, Today, "FICTIONAL course cancelled").ToState);
        // A closed item does not move again.
        foreach (var closed in new[] { "Completed", "Cancelled" })
            Assert.Equal("invalid_transition", HrTrainingPlanPolicy.Move(closed, "Cancel", null, null, null, Today, "FICTIONAL").Failure);
    }

    [Fact]
    [Trait("Requirement", "HR-PARTIAL-SCREENS-20261207")]
    public void Completed_verified_and_fit_for_duty_are_three_different_statements()
    {
        Assert.Equal("NotDecidedHere", HrTrainingPlanPolicy.FitnessForDuty);
        Assert.Null(HrTrainingPlanPolicy.VerifyRejection("Completed", "NotVerified", "recorder", "checker"));
        Assert.Equal("separation_of_duties", HrTrainingPlanPolicy.VerifyRejection("Completed", "NotVerified", "recorder", "recorder"));
        Assert.Equal("separation_of_duties", HrTrainingPlanPolicy.VerifyRejection("Completed", "NotVerified", null, "checker"));
        Assert.Equal("invalid_transition", HrTrainingPlanPolicy.VerifyRejection("Scheduled", "NotVerified", "recorder", "checker"));
        Assert.Equal("invalid_transition", HrTrainingPlanPolicy.VerifyRejection("Completed", "Verified", "recorder", "checker"));
    }

    [Fact]
    [Trait("Requirement", "HR-PARTIAL-SCREENS-20261207")]
    public void Overdue_and_due_soon_apply_only_to_open_items_with_a_due_date()
    {
        Assert.True(HrTrainingPlanPolicy.Overdue("Planned", Today.AddDays(-1), Today));
        Assert.False(HrTrainingPlanPolicy.Overdue("Completed", Today.AddDays(-1), Today));
        Assert.False(HrTrainingPlanPolicy.Overdue("Planned", null, Today));
        Assert.Equal("NoDueDate", HrTrainingPlanPolicy.TimelinessOf("Planned", null, Today));
        Assert.Equal("Overdue", HrTrainingPlanPolicy.TimelinessOf("Scheduled", Today.AddDays(-1), Today));
        Assert.Equal("DueSoon", HrTrainingPlanPolicy.TimelinessOf("Planned", Today.AddDays(30), Today));
        Assert.Equal("OnTrack", HrTrainingPlanPolicy.TimelinessOf("Planned", Today.AddDays(31), Today));
        Assert.Equal("Closed", HrTrainingPlanPolicy.TimelinessOf("Cancelled", Today.AddDays(-9), Today));
    }

    [Fact]
    [Trait("Requirement", "HR-PARTIAL-SCREENS-20261207")]
    public void A_mandatory_requirement_without_a_current_record_or_open_plan_is_a_gap()
    {
        Assert.True(HrTrainingPlanPolicy.IsGap(true, null, null, Today, false));
        Assert.True(HrTrainingPlanPolicy.IsGap(true, Today.AddYears(-2), Today.AddDays(-1), Today, false)); // expired
        Assert.True(HrTrainingPlanPolicy.IsGap(true, Today.AddDays(1), null, Today, false)); // a future completion is not a record
        Assert.False(HrTrainingPlanPolicy.IsGap(true, Today.AddYears(-1), null, Today, false));
        Assert.False(HrTrainingPlanPolicy.IsGap(true, Today.AddYears(-1), Today, Today, false));
        Assert.False(HrTrainingPlanPolicy.IsGap(true, null, null, Today, true)); // already planned
        Assert.False(HrTrainingPlanPolicy.IsGap(false, null, null, Today, false));
    }

    [Fact]
    [Trait("Requirement", "HR-PARTIAL-SCREENS-20261207")]
    public void A_qualification_decision_is_a_named_humans_with_reason_and_evidence_for_acceptance()
    {
        Assert.Empty(HrQualificationReviewPolicy.ValidateDecision("Accepted", "FICTIONAL documents checked", ["FIC-DOC-1"]));
        Assert.Equal("evidence_required", Assert.Single(HrQualificationReviewPolicy.ValidateDecision("Accepted", "FICTIONAL", null)["evidenceRefs"]));
        Assert.Empty(HrQualificationReviewPolicy.ValidateDecision("NeedsInfo", "FICTIONAL ask for the sea service record", null));
        Assert.Empty(HrQualificationReviewPolicy.ValidateDecision("Rejected", "FICTIONAL", []));
        Assert.Equal(["decision", "reason"], HrQualificationReviewPolicy.ValidateDecision("Approve", " ", null).Keys.Order(StringComparer.Ordinal));
        Assert.Equal("references_1_16_distinct", Assert.Single(HrQualificationReviewPolicy.ValidateDecision("Rejected", "x", ["A", "A"])["evidenceRefs"]));
        Assert.Equal("human_actor_required", HrQualificationReviewPolicy.Rejection("Open", "opener", "reviewer", human: false));
        Assert.Equal("separation_of_duties", HrQualificationReviewPolicy.Rejection("Open", "same", "same", human: true));
        Assert.Null(HrQualificationReviewPolicy.Rejection("NeedsInfo", "opener", "reviewer", human: true));
        Assert.Equal("invalid_transition", HrQualificationReviewPolicy.Rejection("Accepted", "opener", "reviewer", human: true));
        Assert.Equal("text_1_200", Assert.Single(HrQualificationReviewPolicy.ValidateOpen(null)["subject"]));
    }

    [Fact]
    [Trait("Requirement", "HR-PARTIAL-SCREENS-20261207")]
    public void The_dashboard_expiry_window_counts_today_to_sixty_days_and_never_a_missing_date()
    {
        Assert.True(HrDashboardPolicy.ExpiresWithin(Today, Today));
        Assert.True(HrDashboardPolicy.ExpiresWithin(Today.AddDays(60), Today));
        Assert.False(HrDashboardPolicy.ExpiresWithin(Today.AddDays(61), Today));
        Assert.False(HrDashboardPolicy.ExpiresWithin(Today.AddDays(-1), Today));
        Assert.False(HrDashboardPolicy.ExpiresWithin(null, Today));
        Assert.Equal(["Value", "NotPermitted", "NotConfigured"], HrDashboardPolicy.MetricStates);
    }
}
