using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// RAD-008-S2: a LINK_LOST under a delayed rule waits by the source's clock and is ended only by a restore of the same moment or later; an
// unclaimed intervention is passed on by an in-force company escalation rule of its family once its wait since the opening has passed. Nothing
// here claims, closes or classifies a situation.
[Trait("Category", "Unit")]
[Trait("Requirement", "RAD-008")]
public sealed class RemoteOperationMonitorPolicyTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 30, 8, 0, 0, TimeSpan.Zero);
    private static EscalationRuleSnapshot Rule(string kind, int wait, bool available = true, string severity = NotificationEscalationRulePolicy.Critical, string name = "FICTIONAL rule") =>
        new(Guid.NewGuid(), name, kind, severity, wait, true, available);

    [Fact]
    public void The_delay_belongs_to_the_link_rule_and_stays_inside_one_day()
    {
        Assert.Empty(RemoteOperationPolicy.ValidateProfile("FICTIONAL-RC", null, null, null, ["LINK_LOST"], null, 15, 10));
        Assert.Empty(RemoteOperationPolicy.ValidateProfile("FICTIONAL-RC", null, null, null, ["ALARM_RAISED"], null, 15, 0));
        Assert.Equal(["requires_link_rule"], RemoteOperationPolicy.ValidateProfile("FICTIONAL-RC", null, null, null, ["ALARM_RAISED"], null, 15, 5)["openDelayMinutes"]);
        Assert.Equal(["out_of_range"], RemoteOperationPolicy.ValidateProfile("FICTIONAL-RC", null, null, null, ["LINK_LOST"], null, 15, -1)["openDelayMinutes"]);
        Assert.Equal(["out_of_range"], RemoteOperationPolicy.ValidateProfile("FICTIONAL-RC", null, null, null, ["LINK_LOST"], null, 15, 1441)["openDelayMinutes"]);
    }

    [Fact]
    public void Only_a_link_loss_waits_and_only_a_restore_at_or_after_the_loss_ends_the_wait()
    {
        Assert.True(RemoteOperationPolicy.OpensLater(10, RemoteOperationPolicy.LinkLost));
        Assert.False(RemoteOperationPolicy.OpensLater(0, RemoteOperationPolicy.LinkLost));
        Assert.False(RemoteOperationPolicy.OpensLater(10, RemoteOperationPolicy.AlarmRaised));
        Assert.Equal(At.AddMinutes(10), RemoteOperationPolicy.OpensAt(At, 10));
        Assert.False(RemoteOperationPolicy.Restored(At, []));
        Assert.False(RemoteOperationPolicy.Restored(At, [At.AddSeconds(-1)]));
        Assert.True(RemoteOperationPolicy.Restored(At, [At]));
        Assert.True(RemoteOperationPolicy.Restored(At, [At.AddSeconds(-5), At.AddMinutes(3)]));
    }

    [Fact]
    public void An_intervention_of_the_same_source_covers_a_loss_while_live_or_when_it_was_opened_or_closed_after_it()
    {
        Assert.True(RemoteOperationPolicy.Covered(At, RemoteOperationPolicy.Open, At.AddHours(-2), null));
        Assert.True(RemoteOperationPolicy.Covered(At, RemoteOperationPolicy.Claimed, At.AddHours(-2), null));
        Assert.True(RemoteOperationPolicy.Covered(At, RemoteOperationPolicy.Resolved, At.AddMinutes(1), At.AddMinutes(5)));
        Assert.True(RemoteOperationPolicy.Covered(At, RemoteOperationPolicy.Resolved, At.AddHours(-2), At.AddMinutes(1)));
        // Dealt with before this loss arrived: the new loss is a new situation.
        Assert.False(RemoteOperationPolicy.Covered(At, RemoteOperationPolicy.Resolved, At.AddHours(-2), At.AddMinutes(-1)));
        Assert.False(RemoteOperationPolicy.Covered(At, RemoteOperationPolicy.HandedOver, At.AddHours(-2), At.AddHours(-1)));
    }

    [Fact]
    public void An_unclaimed_intervention_escalates_by_the_shortest_due_rule_of_its_family()
    {
        var any = Rule(NotificationEscalationRulePolicy.AnyKind, 30); var own = Rule(RemoteOperationPolicy.InterventionKind, 10);
        var other = Rule(DueNoticePolicy.VesselCertificate, 5);
        Assert.Equal(new EscalationDecision(NotificationEscalationRulePolicy.OutcomeNone, null),
            NotificationEscalationRulePolicy.DecideIntervention([any, own, other], RemoteOperationPolicy.Open, At, At.AddMinutes(9)));
        Assert.Equal(new EscalationDecision(NotificationEscalationRulePolicy.OutcomeEscalate, own.Id),
            NotificationEscalationRulePolicy.DecideIntervention([any, own, other], RemoteOperationPolicy.Open, At, At.AddMinutes(10)));
        Assert.Equal(new EscalationDecision(NotificationEscalationRulePolicy.OutcomeEscalate, any.Id),
            NotificationEscalationRulePolicy.DecideIntervention([any, other], RemoteOperationPolicy.Open, At, At.AddMinutes(31)));
        // A claim is the acknowledgement; a closed intervention needs nobody.
        foreach (var state in new[] { RemoteOperationPolicy.Claimed, RemoteOperationPolicy.Resolved, RemoteOperationPolicy.HandedOver })
            Assert.Equal(NotificationEscalationRulePolicy.OutcomeNone, NotificationEscalationRulePolicy.DecideIntervention([any, own], state, At, At.AddDays(1)).Outcome);
    }

    [Fact]
    public void Every_rule_severity_covers_an_intervention_and_an_unavailable_target_is_named_not_skipped_silently()
    {
        foreach (var severity in NotificationEscalationRulePolicy.Severities)
            Assert.Equal(NotificationEscalationRulePolicy.OutcomeEscalate, NotificationEscalationRulePolicy.DecideIntervention(
                [Rule(RemoteOperationPolicy.InterventionKind, 5, severity: severity)], RemoteOperationPolicy.Open, At, At.AddMinutes(5)).Outcome);
        var vacant = Rule(RemoteOperationPolicy.InterventionKind, 5, available: false, name: "A"); var later = Rule(RemoteOperationPolicy.InterventionKind, 20, name: "B");
        Assert.Equal(new EscalationDecision(NotificationEscalationRulePolicy.OutcomeTargetUnavailable, vacant.Id),
            NotificationEscalationRulePolicy.DecideIntervention([vacant, later], RemoteOperationPolicy.Open, At, At.AddMinutes(6)));
        Assert.Equal(new EscalationDecision(NotificationEscalationRulePolicy.OutcomeEscalate, later.Id),
            NotificationEscalationRulePolicy.DecideIntervention([vacant, later], RemoteOperationPolicy.Open, At, At.AddMinutes(20)));
    }

    // RAD-008-S3: the chain - every due rule of the family is a step of its own, an unavailable target is still a step, a claim ends it.
    [Fact]
    public void Every_due_rule_of_the_family_is_a_step_of_the_chain_in_wait_order()
    {
        var first = Rule(RemoteOperationPolicy.InterventionKind, 10, name: "B"); var tie = Rule(NotificationEscalationRulePolicy.AnyKind, 10, name: "A");
        var vacant = Rule(RemoteOperationPolicy.InterventionKind, 30, available: false); var late = Rule(RemoteOperationPolicy.InterventionKind, 120);
        var other = Rule(DueNoticePolicy.VesselCertificate, 1); var off = Rule(RemoteOperationPolicy.InterventionKind, 5) with { Active = false };
        EscalationRuleSnapshot[] rules = [late, vacant, first, tie, other, off];
        Assert.Empty(NotificationEscalationRulePolicy.DueInterventionSteps(rules, RemoteOperationPolicy.Open, At, At.AddMinutes(9)));
        Assert.Equal([tie.Id, first.Id], NotificationEscalationRulePolicy.DueInterventionSteps(rules, RemoteOperationPolicy.Open, At, At.AddMinutes(10)));
        Assert.Equal([tie.Id, first.Id, vacant.Id], NotificationEscalationRulePolicy.DueInterventionSteps(rules, RemoteOperationPolicy.Open, At, At.AddMinutes(31)));
        Assert.Equal([tie.Id, first.Id, vacant.Id, late.Id], NotificationEscalationRulePolicy.DueInterventionSteps(rules, RemoteOperationPolicy.Open, At, At.AddHours(2)));
        Assert.DoesNotContain(other.Id, NotificationEscalationRulePolicy.DueInterventionSteps(rules, RemoteOperationPolicy.Open, At, At.AddDays(1)));
        Assert.DoesNotContain(off.Id, NotificationEscalationRulePolicy.DueInterventionSteps(rules, RemoteOperationPolicy.Open, At, At.AddDays(1)));
        foreach (var state in new[] { RemoteOperationPolicy.Claimed, RemoteOperationPolicy.Resolved, RemoteOperationPolicy.HandedOver })
            Assert.Empty(NotificationEscalationRulePolicy.DueInterventionSteps(rules, state, At, At.AddDays(1)));
    }

    [Fact]
    public void The_overdue_target_is_the_acting_people_or_a_named_role()
    {
        Assert.Null(RemoteOperationPolicy.OverdueTargetKind(null));
        Assert.Equal(NotificationEscalationRulePolicy.RoleTarget, RemoteOperationPolicy.OverdueTargetKind(Guid.NewGuid()));
        Assert.Equal(["invalid"], RemoteOperationPolicy.ValidateProfile("ROC_ASSISTED", null, null, null, [], [], 30, 0, Guid.Empty)["overdueTargetRoleId"]);
        Assert.Empty(RemoteOperationPolicy.ValidateProfile("ROC_ASSISTED", null, null, null, [], [], 30, 0, Guid.NewGuid()));
        Assert.Empty(RemoteOperationPolicy.ValidateProfile("ROC_ASSISTED", null, null, null, [], [], 30, 0, null));
    }

    [Fact]
    public void Intervention_notices_are_closed_codes_of_the_inbox_and_of_the_escalation_rules()
    {
        Assert.Contains(RemoteOperationPolicy.InterventionKind, NotificationEscalationRulePolicy.SourceKinds);
        Assert.Contains(RemoteOperationPolicy.InterventionKind, NotificationEscalationRulePolicy.EngineSourceKinds);
        Assert.DoesNotContain(RemoteOperationPolicy.InterventionKind, NotificationEscalationRulePolicy.DueSourceKinds);
        Assert.DoesNotContain(RemoteOperationPolicy.InterventionKind, DueNoticePolicy.Sources);
        Assert.Contains(RemoteOperationPolicy.InterventionKind, WorkflowNoticePolicy.Kinds);
        Assert.All(RemoteOperationPolicy.Topics, t => { Assert.Contains(t, WorkflowNoticePolicy.Topics); Assert.True(t.Length <= 24); });
        Assert.Equal(RemoteOperationPolicy.OverdueTopic, RemoteOperationPolicy.TopicOf(RemoteOperationPolicy.OverdueNotice));
        Assert.Equal(RemoteOperationPolicy.EscalatedTopic, RemoteOperationPolicy.TopicOf(RemoteOperationPolicy.EscalationNotice));
        var route = RemoteOperationPolicy.InterventionRoute(Guid.NewGuid(), Guid.NewGuid());
        Assert.True(WorkflowNoticePolicy.SafeRoute(route)); Assert.StartsWith("/app/remote-operations/", route, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("NO_RECIPIENT", "RAISED", true)]
    [InlineData("NO_RECIPIENT", "NO_RECIPIENT", true)]
    [InlineData("RAISED", "NO_RECIPIENT", false)]
    [InlineData("RAISED", "RAISED", false)]
    public void A_notice_is_raised_again_only_while_nobody_could_be_told(string from, string to, bool allowed) =>
        Assert.Equal(allowed, RemoteOperationPolicy.NoticeStep(from, to));

    [Fact]
    public void Overdue_needs_a_live_intervention_past_its_response_time()
    {
        Assert.True(RemoteOperationPolicy.NeedsOverdueNotice(RemoteOperationPolicy.Open, At, At.AddSeconds(1)));
        Assert.True(RemoteOperationPolicy.NeedsOverdueNotice(RemoteOperationPolicy.Claimed, At, At.AddSeconds(1)));
        Assert.False(RemoteOperationPolicy.NeedsOverdueNotice(RemoteOperationPolicy.Open, At, At));
        Assert.False(RemoteOperationPolicy.NeedsOverdueNotice(RemoteOperationPolicy.Resolved, At, At.AddDays(1)));
    }
}
