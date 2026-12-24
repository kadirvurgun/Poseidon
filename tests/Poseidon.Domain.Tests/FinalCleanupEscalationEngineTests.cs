using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// FINAL-CLEANUP-20261223 item 1: the notification engine applies the UXF-10 tenant escalation rules. Only an Open notice without an operator
// route escalates; the shortest due wait wins; inactive rules, other notice families, lower severities and an unknown severity never match;
// an unavailable target is skipped for the next available rule and, when none is available, is reported instead of silently ignored.
[Trait("Requirement", "FINAL-CLEANUP-20261223")]
public sealed class NotificationEscalationEngineDecisionTests
{
    private static readonly DateTimeOffset Created = new(2026, 12, 23, 8, 0, 0, TimeSpan.Zero);
    private static EscalationRuleSnapshot Rule(string name, int wait, string kind = NotificationEscalationRulePolicy.MaintenanceDue,
        string severity = NotificationEscalationRulePolicy.Info, bool active = true, bool available = true, Guid? id = null) =>
        new(id ?? Guid.NewGuid(), name, kind, severity, wait, active, available);
    private static EscalationDecision Decide(IEnumerable<EscalationRuleSnapshot> rules, int minutesLater, string state = "Open", string source = "Due",
        string severity = "Warning", bool operatorRoute = false) =>
        NotificationEscalationRulePolicy.Decide(rules, state, source, severity, operatorRoute, Created, Created.AddMinutes(minutesLater));

    [Fact]
    public void A_due_in_force_rule_escalates_an_open_notice_exactly_at_its_wait()
    {
        var rule = Rule("Shift lead", 30);
        Assert.Equal(NotificationEscalationRulePolicy.OutcomeNone, Decide([rule], 29).Outcome);
        var due = Decide([rule], 30);
        Assert.Equal((NotificationEscalationRulePolicy.OutcomeEscalate, rule.Id), (due.Outcome, due.RuleId));
    }

    [Theory]
    [InlineData("Escalated")]
    [InlineData("Acknowledged")]
    [InlineData("SourceChanged")]
    public void Only_an_unacknowledged_open_notice_escalates(string state) =>
        Assert.Equal(NotificationEscalationRulePolicy.OutcomeNone, Decide([Rule("Any", 5)], 600, state).Outcome);

    [Fact]
    public void An_operator_route_takes_precedence_over_tenant_rules() =>
        Assert.Equal(NotificationEscalationRulePolicy.OutcomeNone, Decide([Rule("Any", 5)], 600, operatorRoute: true).Outcome);

    [Fact]
    public void Inactive_rules_other_families_and_lower_severities_never_match()
    {
        EscalationRuleSnapshot[] rules = [Rule("Off", 5, active: false), Rule("Review only", 5, NotificationEscalationRulePolicy.MaintenanceReview),
            Rule("Critical only", 5, severity: NotificationEscalationRulePolicy.Critical), Rule("Certificates", 5, "VESSEL_CERTIFICATE")];
        Assert.Equal(NotificationEscalationRulePolicy.OutcomeNone, Decide(rules, 600).Outcome);
        Assert.Equal(NotificationEscalationRulePolicy.OutcomeEscalate, Decide(rules, 600, source: "ReviewRequired").Outcome);
    }

    [Fact]
    public void An_unknown_severity_or_source_state_matches_no_rule()
    {
        var any = Rule("Any", 5, NotificationEscalationRulePolicy.AnyKind);
        Assert.Equal(NotificationEscalationRulePolicy.OutcomeNone, Decide([any], 600, severity: "Unknown").Outcome);
        Assert.Equal(NotificationEscalationRulePolicy.OutcomeNone, Decide([any], 600, source: "NotDue").Outcome);
    }

    [Fact]
    public void The_shortest_due_wait_wins_then_name_then_id()
    {
        var slow = Rule("A slow", 60); var fast = Rule("Z fast", 10); var twin = Rule("Z fast", 10, id: Guid.Empty);
        Assert.Equal(twin.Id, Decide([slow, fast, twin], 120).RuleId);
        Assert.Equal(fast.Id, Decide([slow, fast], 30).RuleId);
    }

    [Fact]
    public void An_unavailable_target_falls_back_to_the_next_due_rule_and_is_reported_when_none_is_available()
    {
        var gone = Rule("Retired role", 10, available: false); var next = Rule("Deputy", 20);
        Assert.Equal((NotificationEscalationRulePolicy.OutcomeTargetUnavailable, gone.Id), (Decide([gone, next], 15).Outcome, Decide([gone, next], 15).RuleId));
        Assert.Equal((NotificationEscalationRulePolicy.OutcomeEscalate, next.Id), (Decide([gone, next], 20).Outcome, Decide([gone, next], 20).RuleId));
    }

    [Fact]
    public void Engine_families_and_issue_codes_are_closed()
    {
        Assert.All(NotificationEscalationRulePolicy.EngineSourceKinds, k => Assert.True(NotificationEscalationRulePolicy.IsSourceKind(k)));
        // REST-BACKEND-20261224: the maintenance engine reads only the maintenance families; the due-notice families are read by DueNoticeEvaluator.
        Assert.DoesNotContain("VESSEL_CERTIFICATE", NotificationEscalationRulePolicy.MaintenanceSourceKinds);
        Assert.Equal(NotificationEscalationRulePolicy.SourceKinds, NotificationEscalationRulePolicy.EngineSourceKinds);
        Assert.Equal([NotificationEscalationRulePolicy.TargetUnavailableIssue], NotificationEscalationRulePolicy.EscalationIssues);
        Assert.Equal(NotificationEscalationRulePolicy.MaintenanceDue, NotificationEscalationRulePolicy.NoticeKind("Due"));
        Assert.Null(NotificationEscalationRulePolicy.NoticeSeverity("Unknown"));
    }
}
