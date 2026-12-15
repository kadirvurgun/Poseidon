using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// NP-03: when a record that falls due is told, how often, and what is never told as being in order.
[Trait("Category", "Unit")]
[Trait("Requirement", "NP-03")]
public sealed class DueNoticePolicyTests
{
    private static readonly DateOnly Today = new(2026, 12, 15);
    private static readonly DueNoticeRuleContent Complete = new("FICTIONAL rule", DueNoticePolicy.VesselCertificate, [90, 60, 30], true, "dpa-hseq", null, null, [DueNoticePolicy.InApp, DueNoticePolicy.Email], false, true);
    private static string? Step(int? days, bool overdue = true) => DueNoticePolicy.Step(days is { } d ? Today.AddDays(d) : null, Today, [90, 60, 30], overdue);

    [Fact]
    public void Only_the_threshold_reached_now_is_told_and_an_unknown_date_always_needs_review()
    {
        Assert.Null(Step(91));
        Assert.Equal("D90", Step(90)); Assert.Equal("D90", Step(61)); Assert.Equal("D60", Step(60)); Assert.Equal("D30", Step(20));
        // The due date itself is not overdue yet.
        Assert.Equal("D30", Step(0)); Assert.Equal(DueNoticePolicy.OverdueStep, Step(-1)); Assert.Null(Step(-1, overdue: false));
        Assert.Equal(DueNoticePolicy.ReviewStep, Step(null)); Assert.Equal(DueNoticePolicy.ReviewStep, Step(null, overdue: false));
        Assert.Equal([DueNoticePolicy.DueSoon, DueNoticePolicy.Overdue, DueNoticePolicy.Review, DueNoticePolicy.Escalated],
            new[] { DueNoticePolicy.TopicOf("D30", DueNoticePolicy.Primary), DueNoticePolicy.TopicOf("OVERDUE", DueNoticePolicy.Primary), DueNoticePolicy.TopicOf("REVIEW", DueNoticePolicy.Primary), DueNoticePolicy.TopicOf("D30", DueNoticePolicy.Escalation) });
        Assert.True(DueNoticePolicy.IsStep("D0")); Assert.False(DueNoticePolicy.IsStep("D")); Assert.False(DueNoticePolicy.IsStep("D9999")); Assert.False(DueNoticePolicy.IsStep("READY"));
    }

    [Fact]
    public void A_renewal_changes_the_key_and_everything_else_keeps_it()
    {
        Guid rule = Guid.NewGuid(), record = Guid.NewGuid();
        string Key(DateOnly? due, string step = "D30", string? detail = null, string level = DueNoticePolicy.Primary, string role = "dpa-hseq", bool mandatory = false) => DueNoticePolicy.OccurrenceKey(rule, DueNoticePolicy.Drill, record, detail, due, step, level, role, mandatory);
        Assert.Equal(Key(Today), Key(Today));
        Assert.Equal(6, new[] { Key(Today), Key(Today.AddYears(1)), Key(Today, "D60"), Key(Today, detail: "FIRE"), Key(Today, level: DueNoticePolicy.Escalation), Key(null) }.Distinct().Count());
        // Another role, or a rule that became mandatory, tells the current point again; a record is passed on once per date, whatever point it reached.
        Assert.Equal(3, new[] { Key(Today), Key(Today, role: "shore-ops"), Key(Today, mandatory: true) }.Distinct().Count());
        Assert.Equal(Key(Today, "D60", level: DueNoticePolicy.Escalation), Key(Today, "OVERDUE", level: DueNoticePolicy.Escalation)); Assert.NotEqual(Key(Today, level: DueNoticePolicy.Escalation), Key(Today.AddDays(1), level: DueNoticePolicy.Escalation));
        // The longest possible key still fits.
        Assert.All(DueNoticePolicy.Roles, r => Assert.True(DueNoticePolicy.OccurrenceKey(rule, DueNoticePolicy.TrainingItem, record, DueNoticePolicy.IntervalNotSet, Today, "OVERDUE", DueNoticePolicy.Escalation, r, true).Length <= DueNoticePolicy.MaxKey));
        Assert.True(DueNoticePolicy.DeliveryKey(DueNoticePolicy.TrainingItem, record, DueNoticePolicy.IntervalNotSet, Today, "OVERDUE", DueNoticePolicy.Escalation, Guid.NewGuid(), DueNoticePolicy.InApp).Length <= DueNoticePolicy.MaxKey);
    }

    [Fact]
    public void A_crew_certificate_is_due_with_the_earlier_of_itself_and_a_required_endorsement()
    {
        var later = Today.AddYears(1);
        void Same(DateOnly? due, string? detail, (DateOnly? Due, string? Detail) actual) { Assert.Equal(due, actual.Due); Assert.Equal(detail, actual.Detail); }
        Same(later, null, DueNoticePolicy.CrewDue(later, false, Today)); Same(later, null, DueNoticePolicy.CrewDue(later, null, null));
        Same(Today, DueNoticePolicy.Endorsement, DueNoticePolicy.CrewDue(later, true, Today)); Same(later, null, DueNoticePolicy.CrewDue(later, true, later));
        // Required but without a date: unknown, never the date of the certificate.
        Same(null, DueNoticePolicy.Endorsement, DueNoticePolicy.CrewDue(later, true, null)); Same(null, null, DueNoticePolicy.CrewDue(null, true, Today));
    }

    [Fact]
    public void A_draft_may_be_incomplete_and_an_approval_names_what_is_missing()
    {
        var empty = new DueNoticeRuleContent(null, null, [], null, null, null, null, [], null, null);
        Assert.True(DueNoticePolicy.ValidDraft(empty));
        Assert.Equal(["name", "source", "notify_overdue", "thresholds", "recipient_role", "channels", "mandatory", "active"], DueNoticePolicy.Missing(empty));
        Assert.Empty(DueNoticePolicy.Missing(Complete)); Assert.True(DueNoticePolicy.ValidDraft(Complete));
        Assert.Empty(DueNoticePolicy.Missing(Complete with { ThresholdDays = [] }));
        Assert.Equal(["thresholds"], DueNoticePolicy.Missing(Complete with { ThresholdDays = [], NotifyOverdue = false }));
        Assert.Equal(["escalation"], DueNoticePolicy.Missing(Complete with { EscalationRole = "shore-ops" }));
        Assert.Equal(["escalation"], DueNoticePolicy.Missing(Complete with { EscalateAfterDays = 3 }));
        // The delay could never end: it is longer than the earliest reminder and passed dates are not told.
        var quiet = Complete with { EscalationRole = "shore-ops", NotifyOverdue = false }; Assert.Equal(["escalation_late"], DueNoticePolicy.Missing(quiet with { EscalateAfterDays = 90, ThresholdDays = [60, 30] }));
        Assert.Empty(DueNoticePolicy.Missing(quiet with { EscalateAfterDays = 90 })); Assert.Empty(DueNoticePolicy.Missing(quiet with { EscalateAfterDays = 90, ThresholdDays = [30], NotifyOverdue = true }));
        Assert.Equal(["in_app_channel"], DueNoticePolicy.Missing(Complete with { Mandatory = true, Channels = [DueNoticePolicy.Email] }));
        DueNoticeRuleContent[] refused = [Complete with { Source = "PLAN" }, Complete with { ThresholdDays = [30, 30] }, Complete with { ThresholdDays = [-1] }, Complete with { RecipientRole = "captain" },
            Complete with { EscalateAfterDays = 0 }, Complete with { Channels = ["PUSH"] }, Complete with { Name = " x" }, Complete with { ThresholdDays = null! }, Complete with { Channels = null! }];
        Assert.All(refused, x => Assert.False(DueNoticePolicy.ValidDraft(x)));
    }

    [Fact]
    public void A_mandatory_reminder_stays_in_the_app_and_escalation_waits_for_the_delay()
    {
        string[] all = DueNoticePolicy.Sources;
        Assert.False(DueNoticePolicy.Muted(DueNoticePolicy.InApp, true, DueNoticePolicy.Drill, all, all)); Assert.True(DueNoticePolicy.Muted(DueNoticePolicy.InApp, false, DueNoticePolicy.Drill, all, []));
        Assert.True(DueNoticePolicy.Muted(DueNoticePolicy.Email, true, DueNoticePolicy.Drill, [], all)); Assert.False(DueNoticePolicy.Muted(DueNoticePolicy.Email, false, DueNoticePolicy.Drill, all, []));
        var raised = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        Assert.False(DueNoticePolicy.EscalationDue(raised, 7, raised.AddDays(6), "OVERDUE", false)); Assert.True(DueNoticePolicy.EscalationDue(raised, 7, raised.AddDays(7), "D30", false));
        // Opening a reminder is enough before the date; it renews nothing that is overdue or undated.
        Assert.False(DueNoticePolicy.EscalationDue(raised, 7, raised.AddDays(7), "D30", true));
        Assert.True(DueNoticePolicy.EscalationDue(raised, 7, raised.AddDays(7), "OVERDUE", true)); Assert.True(DueNoticePolicy.EscalationDue(raised, 7, raised.AddDays(7), "REVIEW", true));
        Assert.False(DueNoticePolicy.EscalationDue(raised, null, raised.AddYears(1), "OVERDUE", false));
        // The clock runs from the raising; the first person told starts it once more, unless it was passed on already.
        Assert.Equal(raised, DueNoticePolicy.ClockStart(raised, null, false)); Assert.Equal(raised.AddDays(5), DueNoticePolicy.ClockStart(raised, raised.AddDays(5), false)); Assert.Equal(raised, DueNoticePolicy.ClockStart(raised, raised.AddDays(5), true));
        Assert.Equal(("D30", "OVERDUE", "REVIEW"), (DueNoticePolicy.StepNow(Today, Today, "D30"), DueNoticePolicy.StepNow(Today, Today.AddDays(1), "D30"), DueNoticePolicy.StepNow(null, Today, "REVIEW")));
    }

    [Fact]
    public void Every_source_has_an_in_app_kind_and_every_code_fits_its_column()
    {
        Assert.All(DueNoticePolicy.Sources, s => { Assert.Contains(DueNoticePolicy.KindOf(s), WorkflowNoticePolicy.Kinds); Assert.Equal(s, DueNoticePolicy.SourceOf(DueNoticePolicy.KindOf(s))); Assert.True(s.Length <= 32); });
        Assert.Null(DueNoticePolicy.SourceOf(WorkflowNoticePolicy.WorkPermit));
        Assert.All(DueNoticePolicy.Topics, t => { Assert.Contains(t, WorkflowNoticePolicy.Topics); Assert.True(t.Length <= 24); });
        Assert.All(DueNoticePolicy.Roles, r => Assert.True(r.Length <= 40)); Assert.All(DueNoticePolicy.Details, d => Assert.True(d.Length <= WorkflowNoticePolicy.MaxState)); Assert.All(NoticeDeliveryPolicy.ErrorCodes, c => Assert.True(c.Length <= 32));
    }
}
