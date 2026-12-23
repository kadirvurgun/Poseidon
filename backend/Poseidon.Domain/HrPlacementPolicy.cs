using System.Text.Json;
using System.Text.Json.Serialization;

namespace Poseidon.Domain;

// OPEN-HR / 52.01 Rev6 (paragraph:130-132, 206-211, 315-317). Where a person works inside the own company from a stated day: department, position
// title, department role and manager. Nothing is derived: without an approved row the place, the manager and the head are unknown.
public static class HrPlacementPolicy
{
    public static readonly string[] States = ["Draft", "InReview", "Approved", "Cancelled"];
    public static readonly string[] Roles = ["Member", "Head"];

    public static Dictionary<string, string[]> Validate(Guid? department, string? position, string? role, Guid? manager, DateOnly? from, string? sourceRef)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (department is null || department == Guid.Empty) errors["departmentId"] = ["required"];
        if (!HrSourcePolicy.ValidText(position, 120)) errors["positionTitle"] = ["text_1_120"];
        if (!Roles.Contains(role, StringComparer.Ordinal)) errors["departmentRole"] = ["closed_role_required"];
        if (manager == Guid.Empty) errors["managerEmploymentId"] = ["invalid"];
        if (from is null) errors["effectiveFrom"] = ["date_required"];
        if (sourceRef is not null && !HrLeavePolicy.ValidReference(sourceRef)) errors["sourceRef"] = ["reference_code_required"];
        return errors;
    }

    public sealed record Row(Guid Id, Guid EmploymentId, Guid DepartmentId, string Role, Guid? ManagerEmploymentId, DateOnly From, DateOnly? To)
    {
        public bool Covers(DateOnly day) => From <= day && (To is not { } last || day <= last);
    }

    // A later start follows the earlier place. The same start replaces it completely, so its own period becomes empty.
    public static string? StartRejection(DateOnly? previousFrom, DateOnly from) => previousFrom is { } before && from < before ? "hr_placement_start_earlier" : null;

    // True when the stated manager already reports to this employment, directly or through others, on that day.
    public static bool Circular(IEnumerable<Row> approved, Guid employment, Guid manager, DateOnly day)
    {
        var managers = approved.Where(x => x.Covers(day) && x.EmploymentId != employment).GroupBy(x => x.EmploymentId).ToDictionary(x => x.Key, x => x.First().ManagerEmploymentId);
        var seen = new HashSet<Guid>();
        for (Guid? next = manager; next is { } id && seen.Add(id); next = managers.GetValueOrDefault(id)) if (id == employment) return true;
        return false;
    }

    // Another head whose approved place and employment both reach into the new period. `lastDays` holds known last days of employment.
    public static bool HeadTaken(IEnumerable<Row> approved, IReadOnlyDictionary<Guid, DateOnly> lastDays, Guid department, Guid employment, DateOnly from) =>
        approved.Any(x => x.Role == "Head" && x.DepartmentId == department && x.EmploymentId != employment && (x.To is not { } to || to >= from && to >= x.From) &&
            (!lastDays.TryGetValue(x.EmploymentId, out var left) || left >= from));

    public static string? Phase(string state, DateOnly from, DateOnly? to, DateOnly? lastEmployed, DateOnly today)
    {
        if (state != "Approved") return null;
        if (to < from) return "Replaced";
        if (today < from) return "Upcoming";
        return to < today || lastEmployed < today ? "Past" : "Current";
    }
}

// What the company wants to have settled when somebody leaves, changes the company or changes the place. The text is the company's own.
public sealed record HrChecklistItem(string? Title, string? Category, bool? Required);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrChecklistContent(string? Process, HrChecklistItem[]? Items);
// One step of a started checklist. It is copied from the setting, so a later version never changes a list that is already in use.
public sealed record HrChecklistStep(string Title, string Category, bool Required, string State, string? Reference, DateTimeOffset? At, string? By);

public static class HrChecklistPolicy
{
    public static readonly string[] Processes = ["Exit", "Transfer", "Placement"];
    public static readonly string[] Categories = ["Handover", "Access", "DepartmentRole", "Equipment", "Document", "Other"];
    public static readonly string[] StepStates = ["Open", "Done", "NotApplicable"];
    public const int MaxItems = 20, MaxTitle = 120;

    public static Dictionary<string, string[]> Validate(HrChecklistContent? x)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (x is null) { errors["checklist"] = ["required_for_kind"]; return errors; }
        if (!Processes.Contains(x.Process, StringComparer.Ordinal)) errors["process"] = ["closed_process_required"];
        if (x.Items is not { Length: > 0 and <= MaxItems } items || items.Any(i => i is null || !HrSourcePolicy.ValidText(i.Title, MaxTitle) || !Categories.Contains(i.Category, StringComparer.Ordinal) || i.Required is null) ||
            items.Select(i => i.Title!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != items.Length) errors["items"] = ["unique_steps_1_20"];
        else if (HrRulePolicy.Write(x).Length > HrRulePolicy.MaxContent) errors["items"] = ["text_too_long"];
        return errors;
    }

    public static HrChecklistStep[] Start(HrChecklistContent rule) => rule.Items!.Select(x => new HrChecklistStep(x.Title!.Trim(), x.Category!, x.Required!.Value, "Open", null, null, null)).ToArray();

    // A required step is done or it stays open; only an optional one can be marked as not applicable.
    public static (HrChecklistStep? Step, string? Rejection) Move(HrChecklistStep step, string action, string? reference, string actor, DateTimeOffset now) => (action, step.State) switch
    {
        ("Complete", "Open") => (step with { State = "Done", Reference = reference, At = now, By = actor }, null),
        ("NotApplicable", "Open") when step.Required => (null, "hr_checklist_step_required"),
        ("NotApplicable", "Open") => (step with { State = "NotApplicable", At = now, By = actor }, null),
        ("Reopen", "Done" or "NotApplicable") => (step with { State = "Open", Reference = null, At = null, By = null }, null),
        _ => (null, "invalid_transition")
    };

    public static bool Settled(IEnumerable<HrChecklistStep> steps) => steps.All(x => !x.Required || x.State == "Done");
}
