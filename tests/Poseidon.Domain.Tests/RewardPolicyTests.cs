using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// REWARD-INCENTIVE-20261207 (57.01 Rev3): rubric math, separation of duties, ledger reversal, budget and stock arithmetic, retired
// catalog, max points without clipping and the §2 hard rules. Synthetic text only.
public sealed class RewardPolicyTests
{
    private const string Why = "FICTIONAL reason text";
    private static readonly RewardCriterion[] Criteria =
    [
        new("SAFETY_CONTRIBUTION", "Safety contribution", "Improved a control", 0, 5, 0.4m, "RECORD"),
        new("TEAM_LEARNING", "Team learning", "Shared the lesson", 0, 5, 0.4m, "DOCUMENT"),
        new("INITIATIVE", "Initiative", "Went beyond routine", 0, 5, 0.2m, "OBSERVATION"),
    ];
    private static RewardScore[] Scores(decimal? a, decimal? b, decimal? c) =>
        [new("SAFETY_CONTRIBUTION", a, "REC-1"), new("TEAM_LEARNING", b, "DOC-1"), new("INITIATIVE", c, "OBS-1")];

    [Fact]
    [Trait("Requirement", "REWARD-INCENTIVE-20261207")]
    public void A_rubric_needs_weights_that_add_up_to_exactly_one()
    {
        Assert.Empty(RewardPolicy.ValidateRubric(new("FICTIONAL rubric", Criteria)));
        // RW-35: 0.9999 is refused, never rounded up.
        var short_ = Criteria.Select((c, i) => i == 2 ? c with { Weight = 0.1999m } : c).ToArray();
        Assert.Equal("weights_sum_1", Assert.Single(RewardPolicy.ValidateRubric(new("FICTIONAL rubric", short_))["criteria"]));
        var duplicate = Criteria.Select(c => c with { CriterionId = "SAME" }).ToArray();
        Assert.Equal("criterion_id_duplicate", Assert.Single(RewardPolicy.ValidateRubric(new("FICTIONAL rubric", duplicate))["criteria"]));
        var inverted = Criteria.Select((c, i) => i == 0 ? c with { MinScore = 5, MaxScore = 5 } : c).ToArray();
        Assert.Contains("criteria[0].score", RewardPolicy.ValidateRubric(new("FICTIONAL rubric", inverted)).Keys);
    }

    [Theory]
    [Trait("Requirement", "REWARD-INCENTIVE-20261207")]
    [InlineData("Zero accident bonus")]
    [InlineData("Sıfır kaza primi")]
    [InlineData("Fewest incident reports")]
    [InlineData("Lost time injury frequency")]
    [InlineData("Az rapor sayısı")]
    [InlineData("Sağlık durumu")]
    [InlineData("Promotion readiness")]
    public void A_rubric_never_rewards_silence_or_uses_health_or_employment_criteria(string label)
    {
        var bad = Criteria.Select((c, i) => i == 0 ? c with { Label = label } : c).ToArray();
        Assert.Equal("rw_forbidden_criterion", Assert.Single(RewardPolicy.ValidateRubric(new("FICTIONAL rubric", bad))["criteria[0].label"]));
    }

    [Theory]
    [Trait("Requirement", "REWARD-INCENTIVE-20261207")]
    [InlineData("Environmental contribution")]
    [InlineData("Multifunctional teamwork")]
    [InlineData("Quality of hazard reports")]
    public void An_ordinary_criterion_is_not_mistaken_for_a_forbidden_one(string label) => Assert.False(RewardPolicy.ForbiddenCriterion(label));

    [Fact]
    [Trait("Requirement", "REWARD-INCENTIVE-20261207")]
    public void The_total_is_weighted_normalized_and_rounded_half_up_and_unknown_is_never_zero()
    {
        Assert.Equal((100m, (string?)null), RewardPolicy.Score(Criteria, Scores(5, 5, 5)));
        // 0.4*0.6 + 0.4*0.8 + 0.2*0.2 = 0.60
        Assert.Equal(60m, RewardPolicy.Score(Criteria, Scores(3, 4, 1)).Total);
        Assert.Equal((null, null), RewardPolicy.Score(Criteria, Scores(3, null, 1)));
        Assert.Equal("rw_score_invalid", RewardPolicy.Score(Criteria, Scores(6, 4, 1)).Failure);
        Assert.Equal("rw_score_evidence_missing", RewardPolicy.Score(Criteria, [new("SAFETY_CONTRIBUTION", 3, null), new("TEAM_LEARNING", 3, "D"), new("INITIATIVE", 3, "O")]).Failure);
    }

    [Fact]
    [Trait("Requirement", "REWARD-INCENTIVE-20261207")]
    public void A_total_above_max_points_is_refused_and_never_clipped()
    {
        // RW-29: 100 points against a program limit of 50 is a 422, not 50 points.
        var (step, points) = RewardPolicy.DecideReview("OPEN", "ASSIGNED", true, true, "NONE", "APPROVE", "NONE", Why, Criteria, Scores(5, 5, 5), 50m);
        Assert.Equal((422, "rw_score_out_of_range"), (step.Status, step.Failure));
        Assert.Null(points);
        var ok = RewardPolicy.DecideReview("OPEN", "ASSIGNED", true, true, "NONE", "APPROVE", "NONE", Why, Criteria, Scores(5, 5, 5), 100m);
        Assert.Equal(("DECIDED", (decimal?)100m), (ok.Step.ToState, ok.Points));
    }

    [Fact]
    [Trait("Requirement", "REWARD-INCENTIVE-20261207")]
    public void Only_the_assigned_independent_reviewer_decides_with_verified_evidence()
    {
        Assert.Equal("rw_review_conflict", RewardPolicy.DecideReview("OPEN", "ASSIGNED", false, true, "NONE", "APPROVE", "NONE", Why, Criteria, Scores(1, 1, 1), 100).Step.Failure);
        // No independent reviewer: the task is BLOCKED and nothing is approved automatically.
        Assert.Equal("rw_review_conflict", RewardPolicy.DecideReview("OPEN", "BLOCKED", true, true, "NONE", "APPROVE", "NONE", Why, Criteria, Scores(1, 1, 1), 100).Step.Failure);
        Assert.Equal("rw_review_conflict", RewardPolicy.DecideReview("OPEN", "ASSIGNED", true, true, "NONE", "APPROVE", "DECLARED", Why, Criteria, Scores(1, 1, 1), 100).Step.Failure);
        Assert.Equal("rw_duplicate_review", RewardPolicy.DecideReview("OPEN", "ASSIGNED", true, true, "REVIEW_REQUIRED", "APPROVE", "NONE", Why, Criteria, Scores(1, 1, 1), 100).Step.Failure);
        Assert.Equal("rw_evidence_unverified", RewardPolicy.DecideReview("OPEN", "ASSIGNED", true, false, "NONE", "APPROVE", "NONE", Why, Criteria, Scores(1, 1, 1), 100).Step.Failure);
        Assert.Equal("rw_score_unknown", RewardPolicy.DecideReview("OPEN", "ASSIGNED", true, true, "NONE", "APPROVE", "NONE", Why, Criteria, Scores(1, null, 1), 100).Step.Failure);
        // A rejection writes no points and needs no verified evidence.
        Assert.Equal(("DECIDED", (decimal?)null), RewardPolicy.DecideReview("OPEN", "ASSIGNED", true, false, "NONE", "REJECT", "NONE", Why, Criteria, null, 100) is var r ? (r.Step.ToState, r.Points) : default);
        Assert.Equal(400, RewardPolicy.DecideReview("OPEN", "ASSIGNED", true, true, "NONE", "APPROVE", "NONE", "short", Criteria, Scores(1, 1, 1), 100).Step.Status);
    }

    [Fact]
    [Trait("Requirement", "REWARD-INCENTIVE-20261207")]
    public void A_second_account_of_the_same_person_is_the_same_person()
    {
        Guid person = Guid.NewGuid(), first = Guid.NewGuid(), second = Guid.NewGuid(), other = Guid.NewGuid();
        Assert.True(RewardPolicy.SamePerson([first, person], [second, person]));
        Assert.False(RewardPolicy.SamePerson([first], [other]));
        // RW-33: an author approving their own rubric is refused; another person may approve.
        Assert.Equal((403, "rw_review_conflict"), RewardPolicy.Definition("IN_REVIEW", "approve", true, Why) is var s ? (s.Status, s.Failure) : default);
        Assert.Equal("PUBLISHED", RewardPolicy.Definition("IN_REVIEW", "approve", false, Why).ToState);
    }

    [Fact]
    [Trait("Requirement", "REWARD-INCENTIVE-20261207")]
    public void A_definition_moves_draft_review_published_retired_and_revises_into_a_new_draft()
    {
        Assert.Equal("IN_REVIEW", RewardPolicy.Definition("DRAFT", "submit", false, null).ToState);
        Assert.Equal("DRAFT", RewardPolicy.Definition("IN_REVIEW", "return", false, Why).ToState);
        Assert.Equal("RETIRED", RewardPolicy.Definition("PUBLISHED", "retire", false, Why).ToState);
        Assert.Equal(400, RewardPolicy.Definition("PUBLISHED", "retire", false, null).Status);
        Assert.Equal("DRAFT", RewardPolicy.Definition("RETIRED", "revise", false, Why).ToState);
        Assert.Equal(409, RewardPolicy.Definition("RETIRED", "retire", false, Why).Status);
        Assert.Equal(404, RewardPolicy.Definition("DRAFT", "delete", false, Why).Status);
    }

    [Fact]
    [Trait("Requirement", "REWARD-INCENTIVE-20261207")]
    public void A_catalog_item_needs_closed_values_and_monetary_publication_stays_closed()
    {
        var item = new RewardCatalogContent("FICTIONAL certificate", "NON_MONETARY", 0, "EUR", "FINITE", 3, null);
        Assert.Empty(RewardPolicy.ValidateCatalog(item));
        Assert.Null(RewardPolicy.PublishBlock(item));
        Assert.Contains("stockQuantity", RewardPolicy.ValidateCatalog(item with { StockQuantity = null }).Keys);
        Assert.Contains("stockQuantity", RewardPolicy.ValidateCatalog(item with { StockMode = "UNLIMITED" }).Keys);
        Assert.Contains("currency", RewardPolicy.ValidateCatalog(item with { Currency = "eur" }).Keys);
        var money = item with { Kind = "MONETARY", UnitValue = 25, PolicyRef = "FIC-POLICY" };
        Assert.Empty(RewardPolicy.ValidateCatalog(money));
        Assert.Equal("rw_monetary_policy_unverified", RewardPolicy.PublishBlock(money));
        Assert.Contains("policyRef", RewardPolicy.ValidateCatalog(money with { PolicyRef = null }).Keys);
    }

    [Fact]
    [Trait("Requirement", "REWARD-INCENTIVE-20261207")]
    public void Program_settings_pin_a_rubric_and_only_a_controlled_award_program_has_a_budget()
    {
        var rubric = Guid.NewGuid();
        Assert.Empty(RewardPolicy.ValidateSettings(new("RECOGNITION_ONLY", null, null, null, null, null, null, null)));
        Assert.Contains("rubricRevisionId", RewardPolicy.ValidateSettings(new("POINTS", null, null, null, null, null, null, null)).Keys);
        Assert.Empty(RewardPolicy.ValidateSettings(new("POINTS", "PRIVATE", rubric, null, null, null, 50, 30)));
        Assert.Contains("budgetRef", RewardPolicy.ValidateSettings(new("POINTS", null, rubric, Guid.NewGuid(), 10, "EUR", null, null)).Keys);
        Assert.Empty(RewardPolicy.ValidateSettings(new("CONTROLLED_AWARD", null, rubric, Guid.NewGuid(), 1000, "EUR", null, null)));
        var bad = RewardPolicy.ValidateSettings(new("CONTROLLED_AWARD", "PUBLIC_RANKING", rubric, null, 0, "x", 101, 0));
        Assert.Equal(["appealDays", "budgetAmount", "budgetRef", "currency", "maxPointsPerDecision", "privacyMode"], bad.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    [Trait("Requirement", "REWARD-INCENTIVE-20261207")]
    public void A_reversal_is_linked_and_never_exceeds_what_is_left_of_the_credit()
    {
        Assert.Null(RewardPolicy.Reverse(60, 0, 60));
        Assert.Null(RewardPolicy.Reverse(60, 20, 40));
        Assert.Equal("rw_reversal_limit", RewardPolicy.Reverse(60, 20, 40.01m));
        Assert.Equal("invalid_request", RewardPolicy.Reverse(60, 0, 0));
        Assert.Equal("invalid_request", RewardPolicy.Reverse(60, 0, 1.005m));
        Assert.True(RewardPolicy.ReversesCredit("OVERTURNED"));
        Assert.False(RewardPolicy.ReversesCredit("UPHELD"));
    }

    [Fact]
    [Trait("Requirement", "REWARD-INCENTIVE-20261207")]
    public void Budget_and_stock_are_reserved_committed_and_never_released_by_a_return()
    {
        Assert.Null(RewardPolicy.Reserve(RewardPolicy.Available(100, 30, 20), 50, 1, 1));
        Assert.Equal("rw_budget_exceeded", RewardPolicy.Reserve(RewardPolicy.Available(100, 30, 20), 50.01m, 1, 1));
        // RW-28: the last unit is reserved once; the second request finds no stock.
        Assert.Equal("rw_stock_exhausted", RewardPolicy.Reserve(100, 10, 0, 1));
        Assert.Null(RewardPolicy.Reserve(100, 10, null, 5));
        Assert.Equal((1, 0), RewardPolicy.Moves("REQUESTED", "reserve"));
        // Approval moves reserved into committed: never counted twice.
        Assert.Equal((-1, 1), RewardPolicy.Moves("RESERVED", "approve"));
        Assert.Equal((-1, 0), RewardPolicy.Moves("RESERVED", "cancel"));
        // RW-32: a return without an external refund confirmation keeps the committed budget.
        Assert.Equal((0, 0), RewardPolicy.Moves("DELIVERED", "return"));
    }

    [Fact]
    [Trait("Requirement", "REWARD-INCENTIVE-20261207")]
    public void Award_steps_follow_the_state_machine_and_dispatch_is_not_registered()
    {
        Assert.Equal("RESERVED", RewardPolicy.Award("REQUESTED", "reserve").ToState);
        Assert.Equal("APPROVED", RewardPolicy.Award("RESERVED", "approve").ToState);
        Assert.Equal(409, RewardPolicy.Award("REQUESTED", "approve").Status);
        Assert.Equal("DELIVERED", RewardPolicy.Award("APPROVED", "confirm").ToState);
        Assert.Equal("RETURNED", RewardPolicy.Award("DELIVERED", "return").ToState);
        Assert.Equal(409, RewardPolicy.Award("DELIVERED", "cancel").Status);
        Assert.Equal((422, "rw_fulfillment_adapter_not_registered"), RewardPolicy.Award("APPROVED", "dispatch") is var d ? (d.Status, d.Failure) : default);
        Assert.Equal(RewardPolicy.AwardApprove, RewardPolicy.AwardPermission("approve"));
        Assert.Equal(RewardPolicy.FulfillmentRecord, RewardPolicy.AwardPermission("confirm"));
        Assert.Null(RewardPolicy.AwardPermission("pay"));
    }

    [Fact]
    [Trait("Requirement", "REWARD-INCENTIVE-20261207")]
    public void Appeals_are_decided_with_a_closed_outcome_and_late_appeals_are_marked()
    {
        Assert.Equal("IN_REVIEW", RewardPolicy.Appeal("OPEN", "assign", null, null).ToState);
        Assert.Equal("OVERTURNED", RewardPolicy.Appeal("IN_REVIEW", "resolve", "OVERTURNED", Why).ToState);
        Assert.Equal(400, RewardPolicy.Appeal("IN_REVIEW", "resolve", "GUILTY", Why).Status);
        Assert.Equal(409, RewardPolicy.Appeal("OPEN", "resolve", "UPHELD", Why).Status);
        Assert.Equal("WITHDRAWN", RewardPolicy.Appeal("IN_REVIEW", "withdraw", null, Why).ToState);
        var decided = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);
        Assert.False(RewardPolicy.Late(decided, 30, decided.AddDays(30)));
        Assert.True(RewardPolicy.Late(decided, 30, decided.AddDays(30).AddSeconds(1)));
    }

    [Fact]
    [Trait("Requirement", "REWARD-INCENTIVE-20261207")]
    public void The_same_event_gives_the_same_fingerprint_for_human_duplicate_review()
    {
        Guid program = Guid.NewGuid(), a = Guid.NewGuid(), b = Guid.NewGuid(); var day = new DateOnly(2026, 11, 3);
        var first = RewardPolicy.Fingerprints(program, a, "Fixed the gangway net", day, "REC-42");
        var sameEvidence = RewardPolicy.Fingerprints(program, b, "Another title", null, " rec-42 ");
        var sameTitle = RewardPolicy.Fingerprints(program, a, "FIXED THE GANGWAY NET", day, null);
        Assert.NotEmpty(first.Intersect(sameEvidence));
        Assert.NotEmpty(first.Intersect(sameTitle));
        Assert.Empty(first.Intersect(RewardPolicy.Fingerprints(Guid.NewGuid(), a, "Fixed the gangway net", day, "REC-42")));
    }
}
