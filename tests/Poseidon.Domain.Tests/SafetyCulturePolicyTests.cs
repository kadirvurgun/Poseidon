using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// 61.01 §14 and §43-44; OPEN-KNOWLEDGE. Synthetic numbers and FICTIONAL text.
[Trait("Requirement", "OPEN-KNOWLEDGE")]
public sealed class SafetyCulturePolicyTests
{
    [Theory]
    [InlineData(12, 20, 2, 4, 3, 10, true)]
    [InlineData(9, 200, 2, 4, 3, 10, false)] // a small group
    [InlineData(9, 200, 2, 4, 3, 1, false)] // a company cannot ask for fewer than ten
    [InlineData(12, 20, 2, 4, 3, 13, false)]
    [InlineData(12, 20, 0, 0, 0, 10, false)] // nothing was due: no value, never 100 percent
    public void Three_values_exist_together_or_not_at_all(int reporters, int submissions, int published, int due, int verified, int minimum, bool available)
    {
        var v = SafetyCulturePolicy.Compute(new(reporters, submissions, published, due, verified), minimum); Assert.Equal(available, v != null);
        if (v != null) Assert.Equal((submissions, published, 75m), (v.Submissions, v.Published, v.FollowUpPercent));
    }

    [Theory]
    [InlineData(1, "2026-12-04", "2026-11-01", "2026-12-01")]
    [InlineData(3, "2026-12-04", "2026-07-01", "2026-10-01")]
    [InlineData(6, "2026-01-01", "2025-07-01", "2026-01-01")]
    [InlineData(12, "2026-12-31", "2025-01-01", "2026-01-01")]
    public void Only_the_last_finished_calendar_period_is_used(int months, string today, string start, string end) =>
        Assert.Equal((DateOnly.Parse(start, null), DateOnly.Parse(end, null)), SafetyCulturePolicy.LastPeriod(months, DateOnly.Parse(today, null)));

    private static readonly Guid Author = Guid.NewGuid(), First = Guid.NewGuid(), Second = Guid.NewGuid(), Publisher = Guid.NewGuid(); private static readonly DateOnly Today = new(2026, 12, 4);
    private static string? Try(LearningCardPolicy.Standing s, string action, Guid actor) => LearningCardPolicy.Refusal(s, action, actor, Today);

    [Fact]
    public void Two_other_people_look_at_a_card_and_an_author_never_decides_also_after_a_return()
    {
        LearningCardPolicy.Standing s = new("SUBMITTED", [Author], null, null, null, null, null, null);
        foreach (var step in new[] { "APPROVE_CONTENT", "APPROVE_PRIVACY", "RETURN" }) { Assert.Equal("separation_of_duties", Try(s, step, Author)); Assert.Null(Try(s, step, First)); }
        Assert.Equal("SUBMITTED", LearningCardPolicy.Next(s, "APPROVE_CONTENT")); s = s with { ContentReviewer = First };
        Assert.Equal("separation_of_duties", Try(s, "APPROVE_PRIVACY", First)); Assert.Equal("invalid_state", Try(s, "APPROVE_CONTENT", Second)); Assert.Equal("APPROVED", LearningCardPolicy.Next(s, "APPROVE_PRIVACY"));
        s = s with { State = "APPROVED", PrivacyReviewer = Second }; Assert.Equal("separation_of_duties", Try(s, "PUBLISH", Author)); Assert.Null(Try(s, "PUBLISH", Publisher)); Assert.Equal("invalid_state", Try(s, "SAVE", Author));
        // A returned card keeps its authors, also when somebody else writes the next version.
        Assert.Equal("separation_of_duties", Try(s with { State = "SUBMITTED", Authors = [Author, Second], ContentReviewer = null, PrivacyReviewer = null }, "APPROVE_CONTENT", Author));
    }

    [Fact]
    public void An_effect_is_verified_on_time_by_somebody_who_did_not_write_publish_or_plan()
    {
        LearningCardPolicy.Standing s = new("PUBLISHED", [Author], First, Second, Publisher, null, null, null); Assert.Equal("invalid_state", Try(s, "VERIFY_FOLLOW_UP", First)); Assert.Null(Try(s, "PLAN_FOLLOW_UP", Author));
        s = s with { Planner = Author, FollowUpDue = Today.AddDays(1) }; Assert.Equal("invalid_state", Try(s, "VERIFY_FOLLOW_UP", First)); s = s with { FollowUpDue = Today };
        Assert.Null(Try(s, "VERIFY_FOLLOW_UP", First)); Assert.Equal("separation_of_duties", Try(s, "VERIFY_FOLLOW_UP", Publisher)); Assert.Equal("separation_of_duties", Try(s, "VERIFY_FOLLOW_UP", Author)); Assert.Equal("separation_of_duties", Try(s with { Planner = First }, "VERIFY_FOLLOW_UP", First));
        Assert.Null(Try(s with { FollowUpResult = "INCONCLUSIVE" }, "PLAN_FOLLOW_UP", Author)); Assert.Equal("invalid_state", Try(s with { FollowUpResult = "EFFECTIVE" }, "PLAN_FOLLOW_UP", Author)); Assert.Equal("invalid_state", Try(s with { State = "WITHDRAWN" }, "VERIFY_FOLLOW_UP", First));
    }

    [Fact]
    public void An_overdue_check_stays_in_the_ratio_after_a_new_plan_or_a_late_withdrawal()
    {
        DateOnly start = new(2026, 11, 1), end = new(2026, 12, 1), due = new(2026, 11, 10); var id = Guid.NewGuid();
        (int Due, int Verified) count(params (string Action, DateOnly? Due, string? Result, int Day)[] steps) => LearningCardPolicy.Checks(steps.Select((s, i) => new LearningCardPolicy.CheckStep(id, i + 1, s.Action, s.Due, s.Result, new(2026, 11, s.Day))), start, end);
        Assert.Equal((1, 0), count(("PLAN_FOLLOW_UP", due, null, 1))); Assert.Equal((1, 1), count(("PLAN_FOLLOW_UP", due, null, 1), ("VERIFY_FOLLOW_UP", null, "NOT_EFFECTIVE", 12))); Assert.Equal((1, 0), count(("PLAN_FOLLOW_UP", due, null, 1), ("VERIFY_FOLLOW_UP", null, "INCONCLUSIVE", 12)));
        // A new plan for a later period does not remove the open one, and the result of the new plan does not count for the old one.
        Assert.Equal((1, 0), count(("PLAN_FOLLOW_UP", due, null, 1), ("VERIFY_FOLLOW_UP", null, "INCONCLUSIVE", 12), ("PLAN_FOLLOW_UP", new(2027, 1, 5), null, 12)));
        Assert.Equal((2, 1), count(("PLAN_FOLLOW_UP", due, null, 1), ("VERIFY_FOLLOW_UP", null, "INCONCLUSIVE", 12), ("PLAN_FOLLOW_UP", new(2026, 11, 20), null, 12), ("VERIFY_FOLLOW_UP", null, "EFFECTIVE", 21)));
        Assert.Equal((1, 0), count(("PLAN_FOLLOW_UP", due, null, 1), ("WITHDRAW", null, null, 10))); Assert.Equal((0, 0), count(("PLAN_FOLLOW_UP", due, null, 1), ("WITHDRAW", null, null, 9)));
        Assert.Equal((0, 0), count(("PLAN_FOLLOW_UP", end, null, 1))); Assert.Equal((0, 0), count(("PLAN_FOLLOW_UP", start.AddDays(-1), null, 1)));
    }

    [Fact]
    public void Each_step_has_its_own_right_and_contact_data_is_refused()
    {
        Assert.Equal(["incident.learning.update", "incident.learning.approve", "incident.learning.approve", "incident.learning.approve", "incident.learning.publish", "incident.learning.publish", "incident.learning.update", "incident.learning.verify"], LearningCardPolicy.Steps.Select(LearningCardPolicy.Permission));
        foreach (var p in new[] { LearningCardPolicy.ApprovePermission, LearningCardPolicy.PublishPermission, LearningCardPolicy.VerifyPermission }) Assert.True(MembershipRoleBundles.IsDecisionAuthority(p));
        Assert.True(LearningCardPolicy.Personal(new("FICTIONAL", "Write to someone" + "@example.test", null))); Assert.False(LearningCardPolicy.Personal(new("FICTIONAL title", "Check the line before use", null)));
    }
}
