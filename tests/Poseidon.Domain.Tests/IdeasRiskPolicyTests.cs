using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// PO UAT 05.12.2026 U-01: employee ideas (v6 IDEA-01..07), periodic risk review (RISK-06/07), unsafe act categories and the two company rule kinds. Synthetic text only.
public sealed class IdeasRiskPolicyTests
{
    private const string Why = "FICTIONAL recorded reason";
    private static readonly Guid Writer = Guid.Parse("00000000-0000-0000-0000-00000000000a"), Evaluator = Guid.Parse("00000000-0000-0000-0000-00000000000b");
    private static readonly string[] Criteria = ["SAFETY", "EFFORT"];
    private static IdeaScore[] Scores(int a = 3, int b = 4) => [new("SAFETY", a), new("EFFORT", b)];
    private static IdeaContent Full(bool anonymous = false) => new("FICTIONAL title", "SAFETY", "FICTIONAL problem", "FICTIONAL proposal", null, anonymous);

    [Fact]
    public void A_draft_may_be_incomplete_but_is_sent_only_when_every_field_is_there()
    {
        var empty = new IdeaContent(null, null, null, null, null, false);
        Assert.True(IdeaPolicy.Valid(empty));
        Assert.Equal(["title", "area", "problem", "proposal"], IdeaPolicy.Missing(empty, false));
        var refused = IdeaPolicy.Submit(IdeaPolicy.Draft, IdeaPolicy.Missing(empty, false));
        Assert.Equal(("idea_incomplete", (string?)null), (refused.Failure, refused.ToState));
        Assert.Equal(IdeaPolicy.Submitted, IdeaPolicy.Submit(IdeaPolicy.Draft, IdeaPolicy.Missing(Full(), false)).ToState);
        Assert.Equal("invalid_state", IdeaPolicy.Submit(IdeaPolicy.Submitted, []).Failure);
    }

    [Fact]
    public void Anonymity_needs_the_company_rule_and_hides_the_name_from_everybody_else()
    {
        Assert.Contains("anonymous_not_allowed", IdeaPolicy.Missing(Full(anonymous: true), anonymityAllowed: false));
        Assert.Empty(IdeaPolicy.Missing(Full(anonymous: true), anonymityAllowed: true));
        Assert.True(IdeaPolicy.NameVisible(true, Writer, Writer));
        Assert.False(IdeaPolicy.NameVisible(true, Evaluator, Writer));
        Assert.True(IdeaPolicy.NameVisible(false, Evaluator, Writer));
    }

    [Theory]
    [InlineData("ACCEPT", "ACCEPTED")]
    [InlineData("REJECT", "REJECTED")]
    [InlineData("DEFER", "DEFERRED")]
    public void Another_person_decides_with_one_score_per_company_criterion(string decision, string state) =>
        Assert.Equal(state, IdeaPolicy.Evaluate(IdeaPolicy.Submitted, decision, Why, Evaluator, [Writer], Criteria, Scores()).ToState);

    [Fact]
    public void The_writer_never_evaluates_and_nothing_is_evaluated_without_an_approved_method()
    {
        Assert.Equal("separation_of_duties", IdeaPolicy.Evaluate(IdeaPolicy.Submitted, IdeaPolicy.Accept, Why, Writer, [Writer], Criteria, Scores()).Failure);
        Assert.Equal("idea_method_unconfigured", IdeaPolicy.Evaluate(IdeaPolicy.Submitted, IdeaPolicy.Accept, Why, Evaluator, [Writer], null, Scores()).Failure);
        Assert.Equal("idea_incomplete", IdeaPolicy.Evaluate(IdeaPolicy.Submitted, IdeaPolicy.Accept, Why, Evaluator, [Writer], Criteria, [new("SAFETY", 3)]).Failure);
        Assert.Equal("idea_incomplete", IdeaPolicy.Evaluate(IdeaPolicy.Submitted, IdeaPolicy.Accept, Why, Evaluator, [Writer], Criteria, Scores(a: 6)).Failure);
        Assert.Equal("invalid_request", IdeaPolicy.Evaluate(IdeaPolicy.Submitted, IdeaPolicy.Accept, "short", Evaluator, [Writer], Criteria, Scores()).Failure);
        Assert.Equal("invalid_state", IdeaPolicy.Evaluate(IdeaPolicy.Draft, IdeaPolicy.Accept, Why, Evaluator, [Writer], Criteria, Scores()).Failure);
        // A deferred idea comes back for a later decision.
        Assert.Equal(IdeaPolicy.Accepted, IdeaPolicy.Evaluate(IdeaPolicy.Deferred, IdeaPolicy.Accept, Why, Evaluator, [Writer], Criteria, Scores()).ToState);
    }

    [Fact]
    public void Benefit_keeps_unmeasured_apart_from_zero_and_only_accepted_ideas_get_a_measured_value()
    {
        var estimate = new IdeaBenefit("HOURS", 40, null, null, null);
        Assert.Equal(["unit", "estimated"], IdeaPolicy.BenefitMissing(IdeaBenefit.Empty));
        Assert.Empty(IdeaPolicy.BenefitMissing(estimate));
        Assert.False(IdeaPolicy.Valid(estimate with { Realised = 0 }));                     // a measured value needs its date
        Assert.True(IdeaPolicy.Valid(estimate with { Realised = 0, MeasuredOn = new(2026, 12, 1) }));
        Assert.Equal(IdeaPolicy.Draft, IdeaPolicy.Benefit(IdeaPolicy.Draft, true, false, IdeaBenefit.Empty, estimate).ToState);
        Assert.Equal("invalid_request", IdeaPolicy.Benefit(IdeaPolicy.Draft, true, false, IdeaBenefit.Empty, estimate with { Realised = 12, MeasuredOn = new(2026, 12, 1) }).Failure);
        Assert.Equal("permission_denied", IdeaPolicy.Benefit(IdeaPolicy.Accepted, true, false, estimate, estimate).Failure);
        var measured = estimate with { Realised = 12, MeasuredOn = new(2026, 12, 1) };
        Assert.Equal(IdeaPolicy.Accepted, IdeaPolicy.Benefit(IdeaPolicy.Accepted, false, true, estimate, measured).ToState);
        Assert.Equal("idea_unit_changed", IdeaPolicy.Benefit(IdeaPolicy.Implemented, false, true, measured, measured with { Unit = "MONEY" }).Failure);
        Assert.Equal("invalid_state", IdeaPolicy.Benefit(IdeaPolicy.Rejected, false, true, estimate, measured).Failure);
    }

    [Fact]
    public void Only_accepted_ideas_are_carried_out_and_proposed_for_recognition()
    {
        Assert.Equal(IdeaPolicy.Implemented, IdeaPolicy.Implement(IdeaPolicy.Accepted, Why, Evaluator, [Writer]).ToState);
        Assert.Equal("separation_of_duties", IdeaPolicy.Implement(IdeaPolicy.Accepted, Why, Writer, [Writer]).Failure);
        Assert.Equal("invalid_state", IdeaPolicy.Implement(IdeaPolicy.Submitted, Why, Evaluator, [Writer]).Failure);
        Assert.True(IdeaPolicy.Recognisable(IdeaPolicy.Accepted));
        Assert.True(IdeaPolicy.Recognisable(IdeaPolicy.Implemented));
        Assert.False(IdeaPolicy.Recognisable(IdeaPolicy.Deferred));
        Assert.Equal(IdeaPolicy.Withdrawn, IdeaPolicy.Withdraw(IdeaPolicy.Submitted, Why).ToState);
        Assert.Equal("invalid_state", IdeaPolicy.Withdraw(IdeaPolicy.Accepted, Why).Failure);
    }

    private static readonly DateOnly Today = new(2026, 12, 5);

    [Fact]
    public void A_review_date_exists_only_with_an_approval_and_a_company_interval()
    {
        Assert.Equal(RiskReviewPolicy.NotApproved, RiskReviewPolicy.Status(false, null, null, false, 180, Today).State);
        var unset = RiskReviewPolicy.Status(true, new(2026, 1, 1), null, false, null, Today);
        Assert.Equal((RiskReviewPolicy.IntervalUnset, (DateOnly?)null), (unset.State, unset.DueOn));
        Assert.Equal(RiskReviewPolicy.Overdue, RiskReviewPolicy.Status(true, new(2026, 1, 1), null, false, 180, Today).State);
        Assert.Equal(RiskReviewPolicy.DueSoon, RiskReviewPolicy.Status(true, new(2026, 6, 20), null, false, 180, Today).State);
        var current = RiskReviewPolicy.Status(true, new(2026, 1, 1), new(2026, 11, 1), false, 180, Today);
        Assert.Equal((RiskReviewPolicy.Current, (DateOnly?)new DateOnly(2027, 4, 30)), (current.State, current.DueOn));
        Assert.Equal(RiskReviewPolicy.RevisionRequired, RiskReviewPolicy.Status(true, new(2026, 1, 1), null, true, 180, Today).State);
    }

    [Fact]
    public void A_person_who_did_not_write_the_revision_confirms_or_asks_for_a_revision()
    {
        Assert.Null(RiskReviewPolicy.Decide("APPROVED", 3, 3, RiskReviewPolicy.Confirm, Why, Evaluator, [Writer], 180));
        Assert.Null(RiskReviewPolicy.Decide("APPROVED", 3, 3, RiskReviewPolicy.Revise, Why, Evaluator, [Writer], null));
        Assert.Equal("review_interval_unset", RiskReviewPolicy.Decide("APPROVED", 3, 3, RiskReviewPolicy.Confirm, Why, Evaluator, [Writer], null));
        Assert.Equal("separation_of_duties", RiskReviewPolicy.Decide("APPROVED", 3, 3, RiskReviewPolicy.Confirm, Why, Writer, [Writer], 180));
        Assert.Equal("invalid_state", RiskReviewPolicy.Decide("DRAFT", null, 3, RiskReviewPolicy.Confirm, Why, Evaluator, [Writer], 180));
        Assert.Equal("invalid_state", RiskReviewPolicy.Decide("APPROVED", 3, 2, RiskReviewPolicy.Confirm, Why, Evaluator, [Writer], 180));
        Assert.Equal("invalid_request", RiskReviewPolicy.Decide("APPROVED", 3, 3, "APPROVE", Why, Evaluator, [Writer], 180));
    }

    [Fact]
    public void Unsafe_acts_and_conditions_are_ordinary_report_categories_with_register_groups()
    {
        Assert.Contains("UNSAFE_ACT", SafetyEventPolicy.Categories);
        Assert.Contains("UNSAFE_CONDITION", SafetyEventPolicy.Categories);
        Assert.Equal(["INCIDENT", "ACCIDENT"], SafetyEventPolicy.CategoryGroups["INCIDENT"]);
        Assert.All(SafetyEventPolicy.CategoryGroups.Values.SelectMany(x => x), c => Assert.Contains(c, SafetyEventPolicy.Categories));
    }

    [Fact]
    public void The_two_company_rules_are_complete_only_with_their_criteria_and_intervals()
    {
        var idea = CompanyRuleContent.Empty with { Title = "FICTIONAL", Basis = "FICTIONAL basis", AcceptableAreas = [IdeaPolicy.Anonymous], Items = [new("SAFETY", "FICTIONAL safety", null, null, null)] };
        Assert.True(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.IdeaMethod, idea));
        Assert.Empty(CompanyRulePolicy.Missing(CompanyRulePolicy.IdeaMethod, idea));
        Assert.Contains("items", CompanyRulePolicy.Missing(CompanyRulePolicy.IdeaMethod, idea with { Items = [] }));
        var review = CompanyRuleContent.Empty with { Title = "FICTIONAL", Basis = "FICTIONAL basis", Items = [new("HOT", "FICTIONAL hot work", "HOT_WORK", null, null, IntervalDays: 180)] };
        Assert.True(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.RiskReview, review));
        Assert.Empty(CompanyRulePolicy.Missing(CompanyRulePolicy.RiskReview, review));
        Assert.Contains("item_incomplete", CompanyRulePolicy.Missing(CompanyRulePolicy.RiskReview, review with { Items = [new("HOT", "FICTIONAL hot work", "HOT_WORK", null, null)] }));
        Assert.Contains("work_types", CompanyRulePolicy.Missing(CompanyRulePolicy.RiskReview, review with { Items = [.. review.Items, new("HOT2", "FICTIONAL again", "HOT_WORK", null, null, IntervalDays: 90)] }));
        Assert.False(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.RiskReview, review with { Items = [new("X", "FICTIONAL", "NOT_A_WORK_TYPE", null, null, IntervalDays: 10)] }));
    }
}
