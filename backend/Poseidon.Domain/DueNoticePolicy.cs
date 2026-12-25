using System.Globalization;
using System.Text.Json.Serialization;

namespace Poseidon.Domain;

// NP-03: reminders that something falls due. The company writes the rules (what, how many days before, which role, which channels); one person
// enters a rule and another one approves it. A rule may be incomplete as a draft (POL-DEFAULT-01); nothing here has a default threshold.
// A reminder states a date. It approves, renews, verifies or completes nothing, and it never says that a record without a date is in order.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DueNoticeRuleContent(string? Name, string? Source, [property: JsonRequired] int[] ThresholdDays, bool? NotifyOverdue, string? RecipientRole,
    string? EscalationRole, int? EscalateAfterDays, [property: JsonRequired] string[] Channels, bool? Mandatory, bool? Active)
{ public override string ToString() => nameof(DueNoticeRuleContent); }


public static class DueNoticePolicy
{
    public const string VesselCertificate = "VESSEL_CERTIFICATE", CrewCertificate = "CREW_CERTIFICATE", Drill = "DRILL", TrainingItem = "TRAINING_PLAN_ITEM", TemporaryMoc = "TEMPORARY_MOC";
    public static readonly string[] Sources = [VesselCertificate, CrewCertificate, Drill, TrainingItem, TemporaryMoc];
    public const string DueSoon = "DUE_SOON", Overdue = "DUE_OVERDUE", Review = "DUE_REVIEW", Escalated = "DUE_ESCALATED";
    public static readonly string[] Topics = [DueSoon, Overdue, Review, Escalated];
    public const string OverdueStep = "OVERDUE", ReviewStep = "REVIEW";
    public const string Primary = "PRIMARY", Escalation = "ESCALATION";
    public static readonly string[] Levels = [Primary, Escalation];
    // REST-BACKEND-20261224: escalation by a company notification escalation rule (NotificationEscalationRulePolicy.DecideDue) for a reminder whose
    // reminder rule has no escalation role. Its Role is the rule's target kind (ROLE / PERSON), never a name or id.
    public const string RuleEscalation = "RULE";
    public static readonly string[] AllLevels = [Primary, Escalation, RuleEscalation];
    public static bool IsEscalation(string level) => level is Escalation or RuleEscalation;
    public const string Raised = "RAISED", NoRecipient = "NO_RECIPIENT";
    public static readonly string[] EmissionStates = [Raised, NoRecipient];
    // The part of a record the date belongs to. A drill names its scenario (SafetyRecordPolicy.Scenarios).
    // UNREADABLE: the stored text of the record (or of the rule its date comes from) cannot be read, so its date is unknown and it needs review.
    public const string Endorsement = "ENDORSEMENT", IntervalNotSet = "INTERVAL_NOT_SET", Unreadable = "UNREADABLE";
    public static readonly string[] Details = [Endorsement, IntervalNotSet, Unreadable, .. SafetyRecordPolicy.Scenarios];

    public const string InApp = "IN_APP", Email = "EMAIL", Push = "PUSH";
    // Closed channel codes. NP-07 added web push (WebPushPolicy) with its INoticeChannel; rules and outbox kept their shape.
    public static readonly string[] Channels = [InApp, Email, Push];
    // Everybody who may read the record, whatever their role.
    public const string PermissionHolder = CompanyRulePolicy.PermissionHolder;
    public static string[] Roles => [PermissionHolder, .. MembershipRoleBundles.Codes];
    // Offered by the screen as a suggestion only; a rule keeps what the company enters.
    public static readonly int[] SuggestedThresholds = [90, 60, 30];
    public const int MaxThresholds = 12, MaxThresholdDays = 1095, MaxEscalationDays = 90, MaxName = 200, MaxKey = 256;

    public static string KindOf(string source) => source == TemporaryMoc ? WorkflowNoticePolicy.Moc : source;
    // The record kind of an in-app notice and back; null for a kind that has no due date.
    public static string? SourceOf(string kind) => kind == WorkflowNoticePolicy.Moc ? TemporaryMoc : Sources.Contains(kind, StringComparer.Ordinal) ? kind : null;

    public static bool ValidDraft(DueNoticeRuleContent? c) => c is { ThresholdDays: not null, Channels: not null } &&
        (c.Name == null || c.Name is { Length: > 0 and <= MaxName } && c.Name.Trim() == c.Name && !c.Name.Any(char.IsControl)) &&
        (c.Source == null || Sources.Contains(c.Source, StringComparer.Ordinal)) &&
        c.ThresholdDays.Length <= MaxThresholds && c.ThresholdDays.All(d => d is >= 0 and <= MaxThresholdDays) && c.ThresholdDays.Distinct().Count() == c.ThresholdDays.Length &&
        (c.RecipientRole == null || Roles.Contains(c.RecipientRole, StringComparer.Ordinal)) && (c.EscalationRole == null || Roles.Contains(c.EscalationRole, StringComparer.Ordinal)) &&
        c.EscalateAfterDays is null or >= 1 and <= MaxEscalationDays &&
        c.Channels.Length <= Channels.Length && c.Channels.All(x => Channels.Contains(x, StringComparer.Ordinal)) && c.Channels.Distinct(StringComparer.Ordinal).Count() == c.Channels.Length;

    // What an approval still needs. An unanswered question stays unanswered.
    public static string[] Missing(DueNoticeRuleContent c)
    {
        var missing = new List<string>();
        if (c.Name == null) missing.Add("name");
        if (c.Source == null) missing.Add("source");
        if (c.NotifyOverdue == null) missing.Add("notify_overdue");
        if (c.ThresholdDays.Length == 0 && c.NotifyOverdue != true) missing.Add("thresholds");
        if (c.RecipientRole == null) missing.Add("recipient_role");
        // The two belong together: a role without a delay, or a delay without a role, escalates nothing.
        if (c.EscalationRole == null != (c.EscalateAfterDays == null)) missing.Add("escalation");
        // The delay starts with the first reminder: longer than the earliest one, and silent after the date, it could never end in time.
        else if (c.EscalateAfterDays is { } delay && c.NotifyOverdue == false && c.ThresholdDays.Length > 0 && delay > c.ThresholdDays.Max()) missing.Add("escalation_late");
        if (c.Channels.Length == 0) missing.Add("channels");
        if (c.Mandatory == null) missing.Add("mandatory");
        // A mandatory reminder always reaches the inbox of the person; e-mail alone can be lost.
        else if (c.Mandatory == true && !c.Channels.Contains(InApp, StringComparer.Ordinal)) missing.Add("in_app_channel");
        if (c.Active == null) missing.Add("active");
        return [.. missing];
    }

    // Only the point the record has reached now: a record first seen 20 days before its date gives the 30-day reminder, not 90 and 60 as well.
    // D<days>, OVERDUE or, without a date, REVIEW - always. Null: nothing to tell yet.
    public static string? Step(DateOnly? due, DateOnly today, IEnumerable<int> thresholds, bool notifyOverdue)
    {
        if (due is not { } date) return ReviewStep;
        var left = date.DayNumber - today.DayNumber;
        if (left < 0) return notifyOverdue ? OverdueStep : null;
        var reached = thresholds.Where(t => left <= t).ToArray();
        return reached.Length == 0 ? null : "D" + reached.Min().ToString(CultureInfo.InvariantCulture);
    }
    public static string TopicOf(string step, string level) => IsEscalation(level) ? Escalated : step switch { OverdueStep => Overdue, ReviewStep => Review, _ => DueSoon };
    // A crew certificate serves only as long as its required endorsement does; a required endorsement without a date is an unknown date.
    public static (DateOnly? Due, string? Detail) CrewDue(DateOnly? expiry, bool? endorsementRequired, DateOnly? endorsementExpiry) =>
        endorsementRequired != true || expiry == null ? (expiry, null) : endorsementExpiry == null || endorsementExpiry < expiry ? (endorsementExpiry, Endorsement) : (expiry, null);
    public static bool IsStep(string? value) => value is OverdueStep or ReviewStep ||
        value is { Length: >= 2 and <= 5 } && value[0] == 'D' && value.Skip(1).All(char.IsAsciiDigit) && int.Parse(value.AsSpan(1), CultureInfo.InvariantCulture) <= MaxThresholdDays;

    // One reminder per rule, record, date, point, level and role. A renewal changes the date and so arms every point again. A new version of the rule
    // that tells another role, or that became mandatory, tells the current point again; whoever was told already is left out (DeliveryKey).
    public static string OccurrenceKey(Guid ruleKey, string source, Guid record, string? detail, DateOnly? due, string step, string level, string role, bool mandatory) =>
        Bounded($"{ruleKey:N}:{Subject(source, record, detail, due, Point(step, level))}:{level}:{role}{(mandatory ? ":M" : "")}");
    // One message per person and channel, also when two rules of the company tell the same thing.
    public static string DeliveryKey(string source, Guid record, string? detail, DateOnly? due, string step, string level, Guid recipient, string channel) =>
        Bounded($"DUE:{Subject(source, record, detail, due, Point(step, level))}:{level}:{recipient:N}:{channel}");
    // REST-BACKEND-20261224: one company-rule escalation per record and due date, whichever reminder rule raised it and whichever escalation rule
    // fires (the first available one). A NO_RECIPIENT row (target unavailable) becomes RAISED under this same key once a target can be told.
    public static string RuleOccurrenceKey(string source, Guid record, string? detail, DateOnly? due) =>
        Bounded($"ESC:{Subject(source, record, detail, due, "-")}:{RuleEscalation}");
    // A record is passed on once per date, whichever point it has reached by then.
    private static string Point(string step, string level) => IsEscalation(level) ? "-" : step;
    private static string Subject(string source, Guid record, string? detail, DateOnly? due, string step) =>
        $"{source}:{record:N}:{detail ?? "-"}:{due?.ToString("yyyyMMdd", CultureInfo.InvariantCulture) ?? "-"}:{step}";
    private static string Bounded(string key) => key.Length <= MaxKey ? key : throw new ArgumentOutOfRangeException(nameof(key));

    // One clock per record, due date and first role. It starts when the reminder is raised for that role, also when nobody could be told: a vacant role or
    // a personal opt-out never keeps the company from passing it on. The first message that really reaches a person starts it once more, as long as it
    // has not been passed on (fired); later points never do. A renewal changes the date and ends it. Opening one of the reminders ends it as well,
    // except for an overdue or undated record: reading renews nothing.
    public static DateTimeOffset ClockStart(DateTimeOffset raisedAt, DateTimeOffset? firstToldAt, bool fired) => fired ? raisedAt : firstToldAt ?? raisedAt;
    // The point to name in a message that leaves now: a message can wait, and its date can pass meanwhile.
    public static string StepNow(DateOnly? due, DateOnly today, string raisedStep) => due is not { } date ? ReviewStep : date < today ? OverdueStep : raisedStep;
    public static bool EscalationDue(DateTimeOffset? startedAt, int? afterDays, DateTimeOffset now, string step, bool anyRead) =>
        afterDays is { } days && startedAt is { } start && now >= start.AddDays(days) && (!anyRead || step is OverdueStep or ReviewStep);

    // A person may switch a channel off per source. A mandatory reminder is always shown in the app.
    public static bool Muted(string channel, bool mandatory, string source, IReadOnlyCollection<string> mutedInApp, IReadOnlyCollection<string> mutedEmail, IReadOnlyCollection<string>? mutedPush = null) => channel switch
    {
        InApp => !mandatory && mutedInApp.Contains(source),
        // NP-07: a mandatory reminder is guaranteed in the app only; push is an extra way the person may switch off.
        Push => (mutedPush ?? []).Contains(source),
        _ => mutedEmail.Contains(source)
    };
    public static bool ValidMutes(string[]? sources) => sources != null && sources.Length <= Sources.Length && sources.All(s => Sources.Contains(s, StringComparer.Ordinal)) &&
        sources.Distinct(StringComparer.Ordinal).Count() == sources.Length;
}

// The outbox of reminders. Same life cycle, attempts and backoff as invitation mail (InvitationDeliveryPolicy); only the reasons differ.
public static class NoticeDeliveryPolicy
{
    public const string Queued = "QUEUED", Sent = "SENT", Failed = "FAILED", NotConfigured = "NOT_CONFIGURED", Cancelled = "CANCELLED";
    public static string[] States => InvitationDeliveryPolicy.States;
    public const string MutedByPerson = "muted_by_person", AddressUnavailable = "address_unavailable", NoAccess = "recipient_no_access", SourceChanged = "source_changed", RuleEnded = "rule_ended", AlreadyTold = "already_told";
    public static readonly string[] ErrorCodes = [InvitationDeliveryPolicy.ErrorTransient, InvitationDeliveryPolicy.ErrorRejected, InvitationDeliveryPolicy.ErrorExhausted,
        InvitationDeliveryPolicy.ErrorNotConfigured, InvitationDeliveryPolicy.ErrorPayloadUnavailable, MutedByPerson, AddressUnavailable, NoAccess, SourceChanged, RuleEnded, AlreadyTold];
}
