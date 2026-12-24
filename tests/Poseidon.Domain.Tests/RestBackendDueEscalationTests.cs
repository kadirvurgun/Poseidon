using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// REST-BACKEND-20261224 item 1: company escalation rules (UXF-10) for due reminders of NP-03 (vessel and crew certificates, drills, training plan
// items, temporary MoC). Only a reminder without an escalation role of its own is considered; the wait runs from the reminder clock; a reminder
// somebody opened is acknowledged unless the record is overdue or undated; mandatory/overdue reminders are CRITICAL, all others WARNING.
[Trait("Requirement", "REST-BACKEND-20261224")]
public sealed class DueReminderEscalationDecisionTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 24, 8, 0, 0, TimeSpan.Zero);
    private static EscalationRuleSnapshot Rule(string name, int wait, string kind = DueNoticePolicy.VesselCertificate, string severity = NotificationEscalationRulePolicy.Info,
        bool active = true, bool available = true) => new(Guid.NewGuid(), name, kind, severity, wait, active, available);
    private static EscalationDecision Decide(IEnumerable<EscalationRuleSnapshot> rules, int minutesLater, string source = DueNoticePolicy.VesselCertificate, string step = "D30",
        bool mandatory = false, bool ownRoute = false, bool read = false) =>
        NotificationEscalationRulePolicy.DecideDue(rules, source, step, mandatory, ownRoute, Start, read, Start.AddMinutes(minutesLater));

    [Theory]
    [InlineData(DueNoticePolicy.VesselCertificate)]
    [InlineData(DueNoticePolicy.CrewCertificate)]
    [InlineData(DueNoticePolicy.Drill)]
    [InlineData(DueNoticePolicy.TrainingItem)]
    [InlineData(DueNoticePolicy.TemporaryMoc)]
    public void Every_due_family_escalates_exactly_at_the_wait_of_its_own_or_an_any_rule(string source)
    {
        var own = Rule("Own family", 30, source); var any = Rule("Any family", 60, NotificationEscalationRulePolicy.AnyKind);
        Assert.Equal(NotificationEscalationRulePolicy.OutcomeNone, Decide([own, any], 29, source).Outcome);
        Assert.Equal((NotificationEscalationRulePolicy.OutcomeEscalate, own.Id), (Decide([own, any], 30, source).Outcome, Decide([own, any], 30, source).RuleId));
        Assert.Equal(any.Id, Decide([any], 60, source).RuleId);
        Assert.Contains(source, NotificationEscalationRulePolicy.DueSourceKinds);
    }

    [Fact]
    public void Other_families_inactive_rules_and_reminders_with_their_own_route_never_match()
    {
        var maintenance = Rule("Maintenance", 5, NotificationEscalationRulePolicy.MaintenanceDue); var drill = Rule("Drill", 5, DueNoticePolicy.Drill);
        var inactive = Rule("Inactive", 5, active: false);
        Assert.Equal(NotificationEscalationRulePolicy.OutcomeNone, Decide([maintenance, drill, inactive], 600).Outcome);
        Assert.Equal(NotificationEscalationRulePolicy.OutcomeNone, Decide([Rule("Own", 5)], 600, ownRoute: true).Outcome);
        Assert.Equal(NotificationEscalationRulePolicy.OutcomeNone, Decide([Rule("Own", 5)], 600, source: "MAINTENANCE_DUE").Outcome);
        Assert.Equal(NotificationEscalationRulePolicy.OutcomeNone, Decide([Rule("Own", 5)], 600, step: "SOON").Outcome);
    }

    [Fact]
    public void An_opened_reminder_is_acknowledged_before_the_date_but_not_when_overdue_or_undated()
    {
        var rule = Rule("Any", 5, NotificationEscalationRulePolicy.AnyKind);
        Assert.Equal(NotificationEscalationRulePolicy.OutcomeNone, Decide([rule], 10, read: true).Outcome);
        Assert.Equal(NotificationEscalationRulePolicy.OutcomeEscalate, Decide([rule], 10, step: DueNoticePolicy.OverdueStep, read: true).Outcome);
        Assert.Equal(NotificationEscalationRulePolicy.OutcomeEscalate, Decide([rule], 10, step: DueNoticePolicy.ReviewStep, read: true).Outcome);
    }

    [Fact]
    public void Mandatory_and_overdue_reminders_are_critical_and_others_warning()
    {
        Assert.Equal(NotificationEscalationRulePolicy.Critical, NotificationEscalationRulePolicy.DueSeverity(DueNoticePolicy.OverdueStep, false));
        Assert.Equal(NotificationEscalationRulePolicy.Critical, NotificationEscalationRulePolicy.DueSeverity("D30", true));
        Assert.Equal(NotificationEscalationRulePolicy.Warning, NotificationEscalationRulePolicy.DueSeverity("D30", false));
        Assert.Equal(NotificationEscalationRulePolicy.Warning, NotificationEscalationRulePolicy.DueSeverity(DueNoticePolicy.ReviewStep, false));
        var critical = Rule("Critical only", 5, severity: NotificationEscalationRulePolicy.Critical);
        Assert.Equal(NotificationEscalationRulePolicy.OutcomeNone, Decide([critical], 10).Outcome);
        Assert.Equal(NotificationEscalationRulePolicy.OutcomeEscalate, Decide([critical], 10, mandatory: true).Outcome);
        Assert.Equal(NotificationEscalationRulePolicy.OutcomeEscalate, Decide([critical], 10, step: DueNoticePolicy.OverdueStep).Outcome);
    }

    [Fact]
    public void An_unavailable_target_falls_back_to_the_next_due_rule_and_is_reported_when_none_is_available()
    {
        var gone = Rule("Gone", 10, available: false); var next = Rule("Next", 20);
        Assert.Equal((NotificationEscalationRulePolicy.OutcomeTargetUnavailable, gone.Id), (Decide([gone, next], 15).Outcome, Decide([gone, next], 15).RuleId));
        Assert.Equal((NotificationEscalationRulePolicy.OutcomeEscalate, next.Id), (Decide([gone, next], 20).Outcome, Decide([gone, next], 20).RuleId));
    }

    [Fact]
    public void One_rule_escalation_per_record_and_date_with_its_own_key_level_and_topic()
    {
        var record = Guid.NewGuid(); var date = new DateOnly(2027, 1, 31);
        var key = DueNoticePolicy.RuleOccurrenceKey(DueNoticePolicy.Drill, record, "FIRE", date);
        Assert.Equal(key, DueNoticePolicy.RuleOccurrenceKey(DueNoticePolicy.Drill, record, "FIRE", date));
        Assert.NotEqual(key, DueNoticePolicy.RuleOccurrenceKey(DueNoticePolicy.Drill, record, "FIRE", date.AddDays(1)));
        Assert.NotEqual(key, DueNoticePolicy.OccurrenceKey(Guid.Empty, DueNoticePolicy.Drill, record, "FIRE", date, "D30", DueNoticePolicy.Escalation, "master", false));
        Assert.Equal(DueNoticePolicy.Escalated, DueNoticePolicy.TopicOf("D30", DueNoticePolicy.RuleEscalation));
        Assert.Equal([DueNoticePolicy.Primary, DueNoticePolicy.Escalation], DueNoticePolicy.Levels);
        Assert.Contains(DueNoticePolicy.RuleEscalation, DueNoticePolicy.AllLevels);
        Assert.Equal(NotificationEscalationRulePolicy.SourceKinds, NotificationEscalationRulePolicy.EngineSourceKinds);
    }
}
