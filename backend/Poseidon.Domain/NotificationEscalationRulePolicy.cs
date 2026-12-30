namespace Poseidon.Domain;

// UXF-10 "Bildirim yükseltme kuralları" (UXF-07 rank 8; 13.05 #16 "Bildirim ve Eskalasyon Motoru"; 58.01 PL-035/PL-036). A tenant DEFINITION:
// for which kind of notice, from which severity upwards, after how many minutes without an acknowledgement, to which role or person the
// notice should be escalated, and whether the rule is in force. FINAL-CLEANUP-20261223: the notification engine (NotificationEngine, run by
// the refresh command and the NotificationScheduler) reads the in-force rules for the maintenance notice families (EngineSourceKinds) and
// escalates an unacknowledged Open notice that has NO operator escalation route (Notifications:Rules EscalateAfterSeconds/EscalationRoleId
// still take precedence). A rule whose target is no longer available never escalates silently and never drops the notice silently: the
// notice keeps its Open state and records EscalationIssue=TargetUnavailable. Nothing here sends an external message, appoints a person to a
// safety role or proves that anyone saw a notice; mandatory/critical routing of the engine is unchanged. REST-BACKEND-20261224: DueNoticeEvaluator
// reads the in-force rules of the due-notice families (DueSourceKinds) with the same guarantees (DecideDue).
public sealed record EscalationRuleInput(string? Name, string? SourceKind, string? MinSeverity, int? WaitMinutes, string? TargetKind, Guid? TargetRoleId,
    Guid? TargetMembershipId, bool? Active, string? Notes);

public static class NotificationEscalationRulePolicy
{
    // Notice families of the product: maintenance notices of the notification engine (Due / ReviewRequired trigger states) and the due-notice
    // sources (DueNoticePolicy kinds). ANY applies to every family.
    public const string MaintenanceDue = "MAINTENANCE_DUE", MaintenanceReview = "MAINTENANCE_REVIEW_REQUIRED", AnyKind = "ANY";
    public static readonly string[] SourceKinds = [MaintenanceDue, MaintenanceReview, DueNoticePolicy.VesselCertificate, DueNoticePolicy.CrewCertificate,
        DueNoticePolicy.Drill, DueNoticePolicy.TrainingItem, DueNoticePolicy.TemporaryMoc, RemoteOperationPolicy.InterventionKind, AnyKind];
    public const string Info = "INFO", Warning = "WARNING", Critical = "CRITICAL";
    public static readonly string[] Severities = [Info, Warning, Critical];
    public const string RoleTarget = "ROLE", PersonTarget = "PERSON";
    public static readonly string[] TargetKinds = [RoleTarget, PersonTarget];
    // Same window as the engine's operator rules (EscalateAfterSeconds 1..2592000): at least 5 minutes, at most 30 days.
    public const int MinimumWaitMinutes = 5, MaximumWaitMinutes = 43200;
    public const int NameMin = 2, NameMax = 120, NotesMax = 1000;
    public const int MaximumRulesPerTenant = 500;
    public static readonly string[] SortKeys = ["name", "sourceKind", "minSeverity", "waitMinutes", "active", "updatedAt"];

    // Closed refusal codes (SecurityEventCodes).
    public const string DuplicateName = "duplicate_name", TargetUnavailable = "escalation_target_unavailable", RuleLimit = "record_limit_reached";
    public static readonly string[] AuditCodes = [DuplicateName, TargetUnavailable];

    // Notice families the maintenance notification engine evaluates (FINAL-CLEANUP-20261223).
    public static readonly string[] MaintenanceSourceKinds = [MaintenanceDue, MaintenanceReview, AnyKind];
    // REST-BACKEND-20261224: the due-notice families (vessel and crew certificates, drills, training plan items, temporary MoC) are evaluated by
    // DueNoticeEvaluator for reminders whose company reminder rule has no escalation role of its own (that route takes precedence).
    public static readonly string[] DueSourceKinds = [DueNoticePolicy.VesselCertificate, DueNoticePolicy.CrewCertificate, DueNoticePolicy.Drill,
        DueNoticePolicy.TrainingItem, DueNoticePolicy.TemporaryMoc, AnyKind];
    // RAD-008-S2: an unclaimed intervention of the remote operation queue (RemoteOperationMonitor).
    public static readonly string[] InterventionSourceKinds = [RemoteOperationPolicy.InterventionKind, AnyKind];
    // Every family is read by an engine now: no rule kind is a definition only.
    public static readonly string[] EngineSourceKinds = SourceKinds;
    public const string TargetUnavailableIssue = "TargetUnavailable";
    public static readonly string[] EscalationIssues = [TargetUnavailableIssue];
    public const string OutcomeNone = "None", OutcomeEscalate = "Escalate", OutcomeTargetUnavailable = "TargetUnavailable";

    public static bool IsSourceKind(string? v) => v != null && SourceKinds.Contains(v);
    public static bool IsSeverity(string? v) => v != null && Severities.Contains(v);
    public static bool IsTargetKind(string? v) => v != null && TargetKinds.Contains(v);

    private static bool Text(string? value, int min, int max) => value is { } v && v.Trim().Length >= min && v.Trim().Length <= max && !v.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'));

    /// <summary>Field errors (closed codes). An empty result means the input is complete and in range. A draft state does not exist:
    /// every saved rule is complete, and Active=false keeps it out of force.</summary>
    public static Dictionary<string, string[]> Validate(EscalationRuleInput input, uint? expectedVersion, bool update)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (input.Name == null || input.Name.Trim().Length == 0) errors["name"] = ["required"];
        else if (!Text(input.Name, NameMin, NameMax)) errors["name"] = ["invalid"];
        if (input.SourceKind == null) errors["sourceKind"] = ["required"]; else if (!IsSourceKind(input.SourceKind)) errors["sourceKind"] = ["invalid"];
        if (input.MinSeverity == null) errors["minSeverity"] = ["required"]; else if (!IsSeverity(input.MinSeverity)) errors["minSeverity"] = ["invalid"];
        if (input.WaitMinutes == null) errors["waitMinutes"] = ["required"];
        else if (input.WaitMinutes is < MinimumWaitMinutes or > MaximumWaitMinutes) errors["waitMinutes"] = ["out_of_range"];
        if (input.TargetKind == null) errors["targetKind"] = ["required"];
        else if (!IsTargetKind(input.TargetKind)) errors["targetKind"] = ["invalid"];
        else if (input.TargetKind == RoleTarget)
        {
            if (input.TargetRoleId is not { } role || role == Guid.Empty) errors["targetRoleId"] = ["required"];
            if (input.TargetMembershipId != null) errors["targetMembershipId"] = ["not_allowed"];
        }
        else
        {
            if (input.TargetMembershipId is not { } person || person == Guid.Empty) errors["targetMembershipId"] = ["required"];
            if (input.TargetRoleId != null) errors["targetRoleId"] = ["not_allowed"];
        }
        if (input.Active == null) errors["active"] = ["required"];
        if (input.Notes != null && input.Notes.Trim().Length > 0 && !Text(input.Notes, 1, NotesMax)) errors["notes"] = ["invalid"];
        if (update && expectedVersion is null or 0) errors["expectedVersion"] = ["required"];
        return errors;
    }

    /// <summary>The ordered severity rank (INFO &lt; WARNING &lt; CRITICAL).</summary>
    public static int Rank(string severity) => Array.IndexOf(Severities, severity);

    /// <summary>Whether an in-force rule covers a notice of this kind and severity (used by the engine through Decide).</summary>
    public static bool Covers(string sourceKind, string minSeverity, bool active, string noticeKind, string noticeSeverity) =>
        active && IsSourceKind(sourceKind) && IsSeverity(minSeverity) && IsSeverity(noticeSeverity) &&
        (sourceKind == AnyKind || sourceKind == noticeKind) && Rank(noticeSeverity) >= Rank(minSeverity);

    /// <summary>The rule family of an engine notice: maintenance Due / ReviewRequired; null for anything else (never guessed).</summary>
    public static string? NoticeKind(string sourceState) => sourceState switch { "Due" => MaintenanceDue, "ReviewRequired" => MaintenanceReview, _ => null };

    /// <summary>The rule severity of an engine notice severity; null for Unknown (an unknown severity matches no rule).</summary>
    public static string? NoticeSeverity(string severity) => severity switch { "Info" => Info, "Warning" => Warning, "Critical" => Critical, _ => null };

    /// <summary>Which in-force rule escalates an unacknowledged Open notice now. Only notices without an operator escalation route are
    /// considered. Among the covering rules whose wait has elapsed (createdAt + waitMinutes &lt;= now) the shortest wait wins (then name, then id);
    /// a rule whose target is unavailable is skipped for the next available one, and when every due rule's target is unavailable the outcome is
    /// TargetUnavailable naming the first due rule, so the notice shows it instead of silently staying quiet.</summary>
    public static EscalationDecision Decide(IEnumerable<EscalationRuleSnapshot> rules, string state, string sourceState, string severity,
        bool operatorRoute, DateTimeOffset createdAt, DateTimeOffset now)
    {
        if (state != "Open" || operatorRoute || NoticeKind(sourceState) is not { } kind || NoticeSeverity(severity) is not { } rank) return new(OutcomeNone, null);
        return Pick(rules, MaintenanceSourceKinds, kind, rank, createdAt, now);
    }

    // Among the covering in-force rules whose wait has elapsed since start: the shortest wait (then name, then id) with an available target;
    // TargetUnavailable naming the first due rule when none has one; None when no rule is due.
    private static EscalationDecision Pick(IEnumerable<EscalationRuleSnapshot> rules, string[] family, string kind, string rank, DateTimeOffset start, DateTimeOffset now)
    {
        var due = rules.Where(r => family.Contains(r.SourceKind) && Covers(r.SourceKind, r.MinSeverity, r.Active, kind, rank) &&
                r.WaitMinutes is >= MinimumWaitMinutes and <= MaximumWaitMinutes && start.AddMinutes(r.WaitMinutes) <= now)
            .OrderBy(r => r.WaitMinutes).ThenBy(r => r.Name, StringComparer.Ordinal).ThenBy(r => r.Id).ToArray();
        if (due.Length == 0) return new(OutcomeNone, null);
        var available = due.FirstOrDefault(r => r.TargetAvailable);
        return available != null ? new(OutcomeEscalate, available.Id) : new(OutcomeTargetUnavailable, due[0].Id);
    }

    /// <summary>REST-BACKEND-20261224: the rule severity of a due reminder. A mandatory reminder or an overdue record is CRITICAL; a reminder
    /// before the date or a record without a date (REVIEW) is WARNING. INFO is never produced, so an INFO rule covers every reminder.</summary>
    public static string DueSeverity(string step, bool mandatory) => mandatory || step == DueNoticePolicy.OverdueStep ? Critical : Warning;

    /// <summary>REST-BACKEND-20261224: which in-force rule escalates a raised due reminder now. Only a reminder whose company reminder rule has no
    /// escalation role of its own (ownRoute) is considered, once per record and due date. The wait runs from the escalation clock of the
    /// reminder (DueNoticePolicy.ClockStart). A reminder somebody opened counts as acknowledged, except an overdue or undated record (reading
    /// renews nothing), the same reading as the reminder rule's own escalation (DueNoticePolicy.EscalationDue).</summary>
    public static EscalationDecision DecideDue(IEnumerable<EscalationRuleSnapshot> rules, string source, string step, bool mandatory, bool ownRoute,
        DateTimeOffset clockStart, bool anyRead, DateTimeOffset now)
    {
        if (ownRoute || !DueNoticePolicy.Sources.Contains(source) || !DueNoticePolicy.IsStep(step)) return new(OutcomeNone, null);
        if (anyRead && step is not (DueNoticePolicy.OverdueStep or DueNoticePolicy.ReviewStep)) return new(OutcomeNone, null);
        return Pick(rules, DueSourceKinds, source, DueSeverity(step, mandatory), clockStart, now);
    }

    /// <summary>RAD-008-S2: which in-force rule passes an intervention of the remote operation queue on now. Only an OPEN intervention is
    /// considered: a claim is the acknowledgement, and a closed one needs nobody. The wait runs from the opening. An intervention carries no
    /// severity of its own; it is a situation that needs a person, so it is treated as CRITICAL and every rule of its family covers it (a lower
    /// rank could silently skip a rule). This routes a notice only; it never claims, closes or classifies the situation.</summary>
    public static EscalationDecision DecideIntervention(IEnumerable<EscalationRuleSnapshot> rules, string state, DateTimeOffset openedAt, DateTimeOffset now) =>
        state != RemoteOperationPolicy.Open ? new(OutcomeNone, null) : Pick(rules, InterventionSourceKinds, RemoteOperationPolicy.InterventionKind, Critical, openedAt, now);

    /// <summary>RAD-008-S3: the escalation chain of an OPEN intervention. Every covering in-force rule whose wait has elapsed since the opening is
    /// one step of its own (shortest wait first, then name, then id), whatever its target: each step passes the intervention on to its own target
    /// once, and a step whose target is unavailable stays visible as NO_RECIPIENT instead of being skipped. A claim (or a close) ends the chain.</summary>
    public static Guid[] DueInterventionSteps(IEnumerable<EscalationRuleSnapshot> rules, string state, DateTimeOffset openedAt, DateTimeOffset now) =>
        state != RemoteOperationPolicy.Open ? [] : [.. rules.Where(r => InterventionSourceKinds.Contains(r.SourceKind) &&
                Covers(r.SourceKind, r.MinSeverity, r.Active, RemoteOperationPolicy.InterventionKind, Critical) &&
                r.WaitMinutes is >= MinimumWaitMinutes and <= MaximumWaitMinutes && openedAt.AddMinutes(r.WaitMinutes) <= now)
            .OrderBy(r => r.WaitMinutes).ThenBy(r => r.Name, StringComparer.Ordinal).ThenBy(r => r.Id).Select(r => r.Id)];
}

/// <summary>What the engine knows about one tenant rule at evaluation time. TargetAvailable: the ROLE target is a fixed system bundle or a
/// published, not retired operator tenant role, or the PERSON target is an active membership of the tenant, and somebody it names may read the
/// notice or record (for due reminders: the record itself, in its vessel scope and module rights).</summary>
public sealed record EscalationRuleSnapshot(Guid Id, string Name, string SourceKind, string MinSeverity, int WaitMinutes, bool Active, bool TargetAvailable);

/// <summary>Outcome None | Escalate | TargetUnavailable and the rule it names.</summary>
public sealed record EscalationDecision(string Outcome, Guid? RuleId);
