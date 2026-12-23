using System.Text.RegularExpressions;

namespace Poseidon.Domain;

// HR-PARTIAL-SCREENS-20261207 (PO UAT 241-route coverage, U-01): the tenant position catalog, the training plan of a person,
// the recorded human qualification review and the HR manager dashboard.
// Sources: 53.01 Rev6 paragraph:102 (training.plan / training.record / training.verify), paragraph:849 ("Tamamlandı", "Doğrulandı" and
// "Göreve yeterli" are separate labels), 54.03 Rev4 paragraph:272 (an approved training plan proves neither attendance nor success),
// 52.01 Rev6 (one person master; positions are references, never a legal qualification catalog).

// A position of the company catalog: code, title, department, rank/level and the certificate and competence references the
// company expects. It is a company declaration, never a legal manning or STCW catalog, and it decides nobody's eligibility.
public static partial class HrPositionCatalogPolicy
{
    public const string Active = "Active", Retired = "Retired";
    public static readonly string[] States = [Active, Retired];
    public static readonly string[] Actions = ["Retire", "Reactivate"];
    public const int CodeMax = 32, TitleMax = 200, DepartmentMax = 100, RankMax = 100, MaxReferences = 32, ReferenceMax = 64, ReasonMax = 500;

    [GeneratedRegex("^[A-Z0-9][A-Z0-9_.-]{0,31}$")]
    private static partial Regex CodePattern();

    public static string NormalizeCode(string code) => code.Trim().ToUpperInvariant();
    public static bool ValidCode(string? code) => code != null && CodePattern().IsMatch(NormalizeCode(code));

    // Free text of one line: no control characters, trimmed length 1..max.
    public static bool ValidText(string? value, int max, bool required) => value == null ? !required :
        value.Trim().Length is > 0 and var n && n <= max && !value.Any(char.IsControl);

    // References keep their written form; duplicates (ignoring case) and empty items are refused, never silently dropped.
    public static bool ValidReferences(string[]? values) => values == null || values.Length <= MaxReferences &&
        values.All(x => ValidText(x, ReferenceMax, true)) && values.Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() == values.Length;
    public static string[] References(string[]? values) => values == null ? [] : [.. values.Select(x => x.Trim())];

    public static Dictionary<string, string[]> Validate(string? code, bool newDefinition, string? title, string? department, string? rankLevel, string[]? certificates, string[]? competences)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (newDefinition ? !ValidCode(code) : code != null) errors["code"] = [newDefinition ? "code_pattern" : "code_immutable"];
        if (!ValidText(title, TitleMax, true)) errors["title"] = ["text_1_200"];
        if (!ValidText(department, DepartmentMax, false)) errors["department"] = ["text_1_100"];
        if (!ValidText(rankLevel, RankMax, false)) errors["rankLevel"] = ["text_1_100"];
        if (!ValidReferences(certificates)) errors["requiredCertificates"] = ["references_1_32_distinct"];
        if (!ValidReferences(competences)) errors["requiredCompetences"] = ["references_1_32_distinct"];
        return errors;
    }

    // Retire and reactivate need a reason; an unchanged state is no transition.
    public static (string? Failure, string? ToState) Move(string state, string? action, string? reason) => action switch
    {
        _ when !ValidText(reason, ReasonMax, true) => ("reason_required", null),
        "Retire" when state == Active => (null, Retired),
        "Reactivate" when state == Retired => (null, Active),
        "Retire" or "Reactivate" => ("invalid_transition", null),
        _ => ("invalid_action", null)
    };
}

// One planned training item of one person. Completed, verified and fit for duty are three different statements:
// a completion is recorded by a person, a second person verifies the record, and fitness for duty is never decided here.
public static class HrTrainingPlanPolicy
{
    public const string Planned = "Planned", Scheduled = "Scheduled", Completed = "Completed", Cancelled = "Cancelled";
    public static readonly string[] States = [Planned, Scheduled, Completed, Cancelled];
    public static readonly string[] OpenStates = [Planned, Scheduled];
    public const string MatrixGap = "MatrixGap", Manual = "Manual";
    public static readonly string[] Sources = [MatrixGap, Manual];
    public const string NotVerified = "NotVerified", Verified = "Verified";
    public static readonly string[] VerificationStates = [NotVerified, Verified];
    // 53.01 paragraph:849: "Göreve yeterli" is a separate label that this record never sets.
    public const string FitnessForDuty = "NotDecidedHere";
    public static readonly string[] Timeliness = ["NoDueDate", "OnTrack", "DueSoon", "Overdue", "Closed"];
    public const int TitleMax = 200, RequirementMax = 200, ProviderMax = 200, ReasonMax = 500, DueSoonDays = 30;

    public static Dictionary<string, string[]> Validate(string? title, string? requirementCode, DateOnly? dueDate, DateOnly? plannedDate, string? provider)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (!HrPositionCatalogPolicy.ValidText(title, TitleMax, true)) errors["title"] = ["text_1_200"];
        if (!HrPositionCatalogPolicy.ValidText(requirementCode, RequirementMax, false)) errors["requirementCode"] = ["text_1_200"];
        if (!HrPositionCatalogPolicy.ValidText(provider, ProviderMax, false)) errors["provider"] = ["text_1_200"];
        if (dueDate is { } due && plannedDate is { } planned && planned > due.AddYears(5)) errors["plannedDate"] = ["date_out_of_range"];
        return errors;
    }

    // Schedule and cancel belong to the planner (training.plan); complete to the recorder (training.record).
    public static (string? Failure, string? ToState) Move(string state, string? action, DateOnly? plannedDate, string? provider, DateOnly? completedOn, DateOnly today, string? reason) => action switch
    {
        _ when !OpenStates.Contains(state, StringComparer.Ordinal) => ("invalid_transition", null),
        "Schedule" when state != Planned => ("invalid_transition", null),
        "Schedule" when plannedDate == null || !HrPositionCatalogPolicy.ValidText(provider, ProviderMax, true) => ("training_schedule_incomplete", null),
        "Schedule" => (null, Scheduled),
        "Complete" when completedOn is not { } done || done > today => ("training_completion_date_invalid", null),
        "Complete" => (null, Completed),
        "Cancel" when !HrPositionCatalogPolicy.ValidText(reason, ReasonMax, true) => ("reason_required", null),
        "Cancel" => (null, Cancelled),
        _ => ("invalid_action", null)
    };

    // A second person verifies the completion record; the verifier is never the person who recorded it and nothing is verified twice.
    public static string? VerifyRejection(string state, string verification, string? completedBy, string verifier) =>
        state != Completed || verification != NotVerified ? "invalid_transition" : completedBy == null || completedBy == verifier ? "separation_of_duties" : null;

    public static bool Overdue(string state, DateOnly? due, DateOnly today) => OpenStates.Contains(state, StringComparer.Ordinal) && due is { } d && d < today;

    public static string TimelinessOf(string state, DateOnly? due, DateOnly today) =>
        !OpenStates.Contains(state, StringComparer.Ordinal) ? "Closed" : due is not { } d ? "NoDueDate" : d < today ? "Overdue" : d <= today.AddDays(DueSoonDays) ? "DueSoon" : "OnTrack";

    // A mandatory matrix requirement without a current completion record and without an open plan item is a gap.
    // A record without dates is not current: an unknown completion never closes a gap.
    public static bool IsGap(bool mandatory, DateOnly? completedOn, DateOnly? validUntil, DateOnly today, bool openPlanItem) =>
        mandatory && !openPlanItem && !(completedOn is { } done && done <= today && (validUntil == null || validUntil >= today));
}

// A recorded human review of one person's qualification for a position or a duty. The software prepares nothing and decides nothing:
// a person opens the review, another person records Accepted, Rejected or NeedsInfo with a reason and evidence references.
// Decisions are appended; an earlier decision is never edited.
public static class HrQualificationReviewPolicy
{
    public const string Open = "Open", NeedsInfo = "NeedsInfo", Accepted = "Accepted", Rejected = "Rejected";
    public static readonly string[] States = [Open, NeedsInfo, Accepted, Rejected];
    public static readonly string[] OpenStates = [Open, NeedsInfo];
    public static readonly string[] Decisions = [Accepted, Rejected, NeedsInfo];
    public const int SubjectMax = 200, ReasonMax = 1000, EvidenceMax = 16, EvidenceRefMax = 200;

    public static Dictionary<string, string[]> ValidateOpen(string? subject)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (!HrPositionCatalogPolicy.ValidText(subject, SubjectMax, true)) errors["subject"] = ["text_1_200"];
        return errors;
    }

    public static Dictionary<string, string[]> ValidateDecision(string? decision, string? reason, string[]? evidence)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (decision == null || !Decisions.Contains(decision, StringComparer.Ordinal)) errors["decision"] = ["closed_decision_required"];
        if (!HrPositionCatalogPolicy.ValidText(reason, ReasonMax, true)) errors["reason"] = ["text_1_1000"];
        if (evidence != null && (evidence.Length > EvidenceMax || evidence.Any(x => !HrPositionCatalogPolicy.ValidText(x, EvidenceRefMax, true)) ||
            evidence.Select(x => x.Trim()).Distinct(StringComparer.Ordinal).Count() != evidence.Length)) errors["evidenceRefs"] = ["references_1_16_distinct"];
        // An acceptance names what the reviewer looked at.
        else if (decision == Accepted && (evidence == null || evidence.Length == 0)) errors["evidenceRefs"] = ["evidence_required"];
        return errors;
    }

    public static string? Rejection(string state, string openedBy, string reviewer, bool human) =>
        !human ? "human_actor_required" : !OpenStates.Contains(state, StringComparer.Ordinal) ? "invalid_transition" : openedBy == reviewer ? "separation_of_duties" : null;
}

// The HR manager dashboard counts records; it never turns a missing source or a missing right into zero.
public static class HrDashboardPolicy
{
    public const int ExpiryWindowDays = 60;
    // Value: counted from records. NotPermitted: the reader lacks the source read right. NotConfigured: the source has no rule to count with.
    public const string Value = "Value", NotPermitted = "NotPermitted", NotConfigured = "NotConfigured";
    public static readonly string[] MetricStates = [Value, NotPermitted, NotConfigured];
    public static bool ExpiresWithin(DateOnly? day, DateOnly today, int window = ExpiryWindowDays) => day is { } d && d >= today && d <= today.AddDays(window);
}
