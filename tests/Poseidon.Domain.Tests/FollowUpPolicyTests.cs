using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// 17.01 s34 recommendation follow-up and 57.01 recognition. Synthetic text only.
public sealed class FollowUpPolicyTests
{
    private const string Why = "FICTIONAL recorded reason";
    private static readonly DateOnly Today = new(2026, 12, 4);
    private static RecommendationMove Move(string state, string step, string? reason = null, string? disposition = null, DateOnly? resume = null) => RecommendationPolicy.Move(state, step, reason, disposition, resume, Today);

    [Theory]
    [InlineData("OPEN", "BEGIN", "IN_REVIEW")]
    [InlineData("DEFERRED", "RESUME", "IN_REVIEW")]
    [InlineData("IN_REVIEW", "CLOSE", "CLOSED")]
    [InlineData("IN_REVIEW", "DEFER", "DEFERRED")]
    [InlineData("OPEN", "CANCEL", "CANCELLED")]
    [InlineData("DEFERRED", "CANCEL", "CANCELLED")]
    [InlineData("CLOSED", "REOPEN", "OPEN")]
    [InlineData("OPEN", "CLOSE", null)]
    [InlineData("DEFERRED", "CLOSE", null)]
    [InlineData("CANCELLED", "REOPEN", "OPEN")]
    [InlineData("CLOSED", "CANCEL", null)]
    [InlineData("CLOSED", "BEGIN", null)]
    public void A_recommendation_moves_only_along_the_source_steps(string from, string step, string? to)
    {
        var move = Move(from, step, RecommendationPolicy.NeedsReason(step) ? Why : null, step == "CLOSE" ? "ACKNOWLEDGED" : null, step == "DEFER" ? Today.AddDays(1) : null);
        Assert.Equal((to, to == null ? "invalid_state" : null), (move.ToState, move.Failure));
    }

    [Fact]
    public void A_step_carries_exactly_its_own_fields()
    {
        Assert.Equal("invalid_request", Move("IN_REVIEW", "CLOSE", Why).Failure); Assert.Equal("invalid_request", Move("IN_REVIEW", "CLOSE", null, "DISMISSED").Failure); Assert.Equal("invalid_request", Move("IN_REVIEW", "CLOSE", "short", "DISMISSED").Failure);
        Assert.Equal("invalid_request", Move("IN_REVIEW", "CLOSE", Why, "TRANSFERRED_TO_DRAFT").Failure); Assert.Equal("invalid_request", Move("OPEN", "BEGIN", Why).Failure); Assert.Equal("invalid_request", Move("OPEN", "APPROVE", Why).Failure);
        foreach (var day in new[] { Today, Today.AddDays(-1), Today.AddDays(366) }) Assert.Equal("invalid_due_date", Move("IN_REVIEW", "DEFER", Why, null, day).Failure);
        Assert.Equal("DEFERRED", Move("IN_REVIEW", "DEFER", Why, null, Today.AddDays(365)).ToState);
    }

    [Fact]
    public void A_new_owner_starts_again_and_a_date_is_overdue_only_after_its_day()
    {
        Assert.Equal("OPEN", RecommendationPolicy.Plan("IN_REVIEW", true).ToState); Assert.Equal("IN_REVIEW", RecommendationPolicy.Plan("IN_REVIEW", false).ToState); Assert.Equal("invalid_state", RecommendationPolicy.Plan("CLOSED", true).Failure);
        Assert.False(RecommendationPolicy.Overdue("OPEN", Today, Today)); Assert.True(RecommendationPolicy.Overdue("OPEN", Today.AddDays(-1), Today));
        Assert.False(RecommendationPolicy.Overdue("CLOSED", Today.AddDays(-1), Today)); Assert.False(RecommendationPolicy.Overdue("OPEN", null, Today));
    }

    private static readonly Guid Writer = Guid.NewGuid(), Nominee = Guid.NewGuid(), Reviewer = Guid.NewGuid();
    private static RecognitionStep Decide(Guid actor, string decision = "APPROVE", string[]? assessment = null, bool noConflict = true, string kind = "NOMINATION", string state = "IN_REVIEW") =>
        RecognitionPolicy.Decide(kind, state, decision, Why, actor, [Writer], kind == "NOMINATION" ? Nominee : null, 2, assessment, noConflict);

    [Fact]
    public void Neither_the_writer_nor_the_nominee_decides_and_every_criterion_is_answered_by_the_reviewer()
    {
        string[] answered = ["MET", "NOT_MET"];
        foreach (var decision in RecognitionPolicy.Decisions) foreach (var person in new[] { Writer, Nominee }) Assert.Equal("separation_of_duties", Decide(person, decision, answered).Failure);
        Assert.Equal("APPROVED", Decide(Reviewer, "APPROVE", answered).ToState); Assert.Equal("REJECTED", Decide(Reviewer, "REJECT", answered).ToState); Assert.Equal("RETURNED", Decide(Reviewer, "RETURN").ToState);
        Assert.Equal("recognition_conflict_declared", Decide(Reviewer, "APPROVE", answered, false).Failure);
        foreach (var partial in new string[]?[] { null, [], ["MET"], ["MET", "MET", "MET"], ["MET", "UNKNOWN"] }) Assert.Equal("recognition_incomplete", Decide(Reviewer, "APPROVE", partial).Failure);
        Assert.Equal("invalid_state", Decide(Reviewer, "APPROVE", answered, state: "APPROVED").Failure);
        Assert.Equal("PUBLISHED", Decide(Reviewer, kind: "PROGRAM").ToState); Assert.Equal("RETURNED", Decide(Reviewer, "REJECT", kind: "PROGRAM").ToState); Assert.Equal("separation_of_duties", Decide(Writer, kind: "PROGRAM").Failure);
    }

    [Theory]
    [InlineData("DRAFT", false)]
    [InlineData("IN_REVIEW", false)]
    [InlineData("RETURNED", false)]
    [InlineData("REJECTED", false)]
    [InlineData("WITHDRAWN", false)]
    [InlineData("APPROVED", true)]
    public void A_nominee_learns_only_of_an_approval_even_with_the_review_right(string state, bool nominee)
    {
        Assert.Equal(nominee, RecognitionPolicy.MayRead(true, Nominee, Writer, Nominee, state)); Assert.Equal(nominee, RecognitionPolicy.MayRead(false, Nominee, Writer, Nominee, state));
        Assert.True(RecognitionPolicy.MayRead(false, Writer, Writer, Nominee, state)); Assert.True(RecognitionPolicy.MayRead(true, Reviewer, Writer, Nominee, state)); Assert.False(RecognitionPolicy.MayRead(false, Reviewer, Writer, Nominee, state));
    }

    [Fact]
    public void A_nomination_is_complete_only_with_a_reference_a_date_in_the_period_and_an_open_program()
    {
        var program = new RecognitionProgramContent("FICTIONAL", new(2026, 1, 1), new(2026, 12, 31), ["FICTIONAL criterion", "Second"]); Assert.Empty(RecognitionPolicy.Missing(program));
        Assert.Equal(["name", "period", "criteria"], RecognitionPolicy.Missing(new(null, null, null, [])));
        var full = new RecognitionNominationContent("MENTORING", "MENTOR", "FICTIONAL", "FICTIONAL description", Today, "FICTIONAL-DOC-1"); Assert.Empty(RecognitionPolicy.Missing(full, program, "PUBLISHED", Today));
        Assert.Equal(["program_open"], RecognitionPolicy.Missing(full, program, "CLOSED", Today)); Assert.Equal(["evidence_reference"], RecognitionPolicy.Missing(full with { EvidenceReference = null }, program, "PUBLISHED", Today));
        foreach (var day in new DateOnly?[] { null, Today.AddDays(1), new(2025, 12, 31) }) Assert.Equal(["occurred_on"], RecognitionPolicy.Missing(full with { OccurredOn = day }, program, "PUBLISHED", Today));
        Assert.False(RecognitionPolicy.Valid(full with { ContributionType = "INCIDENT_COUNT" })); Assert.False(RecognitionPolicy.Valid(program with { Criteria = ["Same", "Same"] })); Assert.False(RecognitionPolicy.Valid(program with { PeriodEnd = new(2025, 1, 1) }));
    }
}
