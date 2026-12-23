using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// UAT4-NOTIFY (58.01 Rev3 PL-033/PL-034/PL-037): which state change tells the preparers what, and who is never told.
[Trait("Category", "Unit")]
[Trait("Requirement", "UAT4-NOTIFY")]
public sealed class WorkflowNoticePolicyTests
{
    private static string? Outcome(string kind, string? before, string? after, bool actorPrepared = false) =>
        WorkflowNoticePolicy.Outcome(WorkflowNoticePolicy.Rules[kind], before, after, actorPrepared);

    [Fact]
    public void A_decision_on_a_waiting_record_tells_its_preparers_returned_approved_or_rejected()
    {
        Assert.Equal(WorkflowNoticePolicy.Returned, Outcome(WorkflowNoticePolicy.WorkPermit, "SUBMITTED", "RETURNED"));
        Assert.Equal(WorkflowNoticePolicy.Approved, Outcome(WorkflowNoticePolicy.WorkPermit, "SUBMITTED", "ISSUED"));
        Assert.Equal(WorkflowNoticePolicy.Rejected, Outcome(WorkflowNoticePolicy.WorkPermit, "SUBMITTED", "REJECTED"));
        Assert.Equal(WorkflowNoticePolicy.Returned, Outcome(WorkflowNoticePolicy.RewardDefinition, "IN_REVIEW", "DRAFT"));
        Assert.Equal(WorkflowNoticePolicy.Approved, Outcome(WorkflowNoticePolicy.RiskTemplate, "IN_REVIEW", "PUBLISHED"));
        Assert.Equal(WorkflowNoticePolicy.Approved, Outcome(WorkflowNoticePolicy.TenantDefinition, "DRAFT", "PUBLISHED"));
        Assert.Equal(WorkflowNoticePolicy.Rejected, Outcome(WorkflowNoticePolicy.TenantDefinition, "DRAFT", "WITHDRAWN"));
        Assert.Equal(WorkflowNoticePolicy.Approved, Outcome(WorkflowNoticePolicy.RiskMethod, "DRAFT", "PUBLISHED"));
        // HR returns put the record back to Draft and rejections cancel it.
        Assert.Equal(WorkflowNoticePolicy.Returned, Outcome(WorkflowNoticePolicy.HrContract, "InReview", "Draft"));
        Assert.Equal(WorkflowNoticePolicy.Approved, Outcome(WorkflowNoticePolicy.HrContract, "InReview", "Active"));
        Assert.Equal(WorkflowNoticePolicy.Rejected, Outcome(WorkflowNoticePolicy.HrPlacement, "InReview", "Cancelled"));
        Assert.Equal(WorkflowNoticePolicy.Approved, Outcome(WorkflowNoticePolicy.HrShiftRoster, "InReview", "Published"));
        Assert.Equal(WorkflowNoticePolicy.Approved, Outcome(WorkflowNoticePolicy.HrLeaveRequest, "Submitted", "Approved"));
        Assert.Equal(WorkflowNoticePolicy.Rejected, Outcome(WorkflowNoticePolicy.HrLeaveRequest, "Submitted", "Rejected"));
    }

    [Fact]
    public void A_preparer_moving_their_own_record_or_a_change_outside_a_waiting_state_tells_nobody()
    {
        // Withdrawal by its own author is no decision.
        Assert.Null(Outcome(WorkflowNoticePolicy.HrShiftRoster, "InReview", "Draft", actorPrepared: true));
        Assert.Null(Outcome(WorkflowNoticePolicy.WorkPermit, "DRAFT", "SUBMITTED"));
        Assert.Null(Outcome(WorkflowNoticePolicy.WorkPermit, "ISSUED", "ACTIVE"));
        Assert.Null(Outcome(WorkflowNoticePolicy.WorkPermit, "SUBMITTED", "SUBMITTED"));
        Assert.Null(Outcome(WorkflowNoticePolicy.WorkPermit, null, "SUBMITTED"));
        // Only the final decision of a two-sided transfer is told; the first side alone is not.
        Assert.Null(Outcome(WorkflowNoticePolicy.HrTransfer, "InReview", "PartlyApproved"));
        Assert.Equal(WorkflowNoticePolicy.Approved, Outcome(WorkflowNoticePolicy.HrTransfer, "PartlyApproved", "Approved"));
        // A withdrawn leave request or a cancellation decision is not a decision on the request.
        Assert.Null(Outcome(WorkflowNoticePolicy.HrLeaveRequest, "Submitted", "Cancelled"));
        Assert.Null(Outcome(WorkflowNoticePolicy.HrLeaveRequest, "CancelRequested", "Approved"));
        // Triage is no approval of a safety report; only a return is told.
        Assert.Null(Outcome(WorkflowNoticePolicy.SafetyEvent, "SUBMITTED", "TRIAGED"));
        Assert.Equal(WorkflowNoticePolicy.Returned, Outcome(WorkflowNoticePolicy.SafetyEvent, "SUBMITTED", "RETURNED"));
    }

    [Fact]
    public void The_acting_person_and_empty_ids_are_never_recipients_and_each_person_is_told_once()
    {
        var actor = Guid.NewGuid(); var a = Guid.NewGuid(); var b = Guid.NewGuid();
        Assert.Equal(new[] { a, b }.Order().ToArray(), WorkflowNoticePolicy.Recipients([a, actor, b, a, Guid.Empty], actor));
        Assert.Empty(WorkflowNoticePolicy.Recipients([actor], actor));
    }

    [Fact]
    public void The_dedupe_key_is_stable_for_the_same_change_and_different_for_another_occurrence()
    {
        var record = Guid.NewGuid(); var person = Guid.NewGuid();
        var first = WorkflowNoticePolicy.DedupeKey(WorkflowNoticePolicy.Returned, WorkflowNoticePolicy.WorkPermit, record, "3.100.RETURNED", person);
        Assert.Equal(first, WorkflowNoticePolicy.DedupeKey(WorkflowNoticePolicy.Returned, WorkflowNoticePolicy.WorkPermit, record, "3.100.RETURNED", person));
        Assert.NotEqual(first, WorkflowNoticePolicy.DedupeKey(WorkflowNoticePolicy.Returned, WorkflowNoticePolicy.WorkPermit, record, "5.180.RETURNED", person));
        Assert.True(first.Length <= WorkflowNoticePolicy.MaxKey);
        Assert.Throws<ArgumentOutOfRangeException>(() => WorkflowNoticePolicy.DedupeKey("T", "K", record, new string('x', 300), person));
    }

    [Theory]
    [InlineData("/app/ptw-center?vessel=1&permit=2", true)]
    [InlineData("/app/workflow-engine?run=x", true)]
    [InlineData("https://evil.example/app/", false)]
    [InlineData("//evil.example/app/x", false)]
    [InlineData("/app/../x\\y", false)]
    [InlineData("/api/v1/me/notices", false)]
    [InlineData("/app/x y", false)]
    public void Only_in_app_links_are_kept(string route, bool safe) => Assert.Equal(safe, WorkflowNoticePolicy.SafeRoute(route));

    [Fact]
    public void Every_rule_is_a_registered_kind_and_names_only_registered_topics()
    {
        foreach (var (kind, rule) in WorkflowNoticePolicy.Rules)
        {
            Assert.Equal(kind, rule.Kind); Assert.Contains(kind, WorkflowNoticePolicy.Kinds); Assert.NotEmpty(rule.WaitingStates);
            Assert.All(rule.Outcomes.Values, topic => Assert.Contains(topic, WorkflowNoticePolicy.Topics));
            Assert.DoesNotContain(WorkflowNoticePolicy.Assigned, rule.Outcomes.Values);
        }
        Assert.All(WorkflowNoticePolicy.Kinds, k => Assert.True(k.Length <= 32));
    }
}
