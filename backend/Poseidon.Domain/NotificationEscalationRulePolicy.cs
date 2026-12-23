namespace Poseidon.Domain;

// UXF-10 "Bildirim yükseltme kuralları" (UXF-07 rank 8; 13.05 #16 "Bildirim ve Eskalasyon Motoru"; 58.01 PL-035/PL-036). A tenant DEFINITION:
// for which kind of notice, from which severity upwards, after how many minutes without an acknowledgement, to which role or person the
// notice should be escalated, and whether the rule is in force. It is a company setting only: the running notification engine
// (NotificationEngine / NotificationScheduler) still escalates from the operator-configured notification rules (Notifications:Rules,
// EscalateAfterSeconds / EscalationRoleId) and does NOT read these rows. Nothing here sends a message, appoints a person to a safety role or
// proves that anyone saw a notice; mandatory/critical routing of the engine is unchanged.
public sealed record EscalationRuleInput(string? Name, string? SourceKind, string? MinSeverity, int? WaitMinutes, string? TargetKind, Guid? TargetRoleId,
    Guid? TargetMembershipId, bool? Active, string? Notes);

public static class NotificationEscalationRulePolicy
{
    // Notice families of the product: maintenance notices of the notification engine (Due / ReviewRequired trigger states) and the due-notice
    // sources (DueNoticePolicy kinds). ANY applies to every family.
    public const string MaintenanceDue = "MAINTENANCE_DUE", MaintenanceReview = "MAINTENANCE_REVIEW_REQUIRED", AnyKind = "ANY";
    public static readonly string[] SourceKinds = [MaintenanceDue, MaintenanceReview, DueNoticePolicy.VesselCertificate, DueNoticePolicy.CrewCertificate,
        DueNoticePolicy.Drill, DueNoticePolicy.TrainingItem, DueNoticePolicy.TemporaryMoc, AnyKind];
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

    /// <summary>Whether an in-force rule covers a notice of this kind and severity. Display/definition aid only: the engine does not call it.</summary>
    public static bool Covers(string sourceKind, string minSeverity, bool active, string noticeKind, string noticeSeverity) =>
        active && IsSourceKind(sourceKind) && IsSeverity(minSeverity) && IsSeverity(noticeSeverity) &&
        (sourceKind == AnyKind || sourceKind == noticeKind) && Rank(noticeSeverity) >= Rank(minSeverity);
}
