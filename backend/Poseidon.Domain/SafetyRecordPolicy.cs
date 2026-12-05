using System.Text.Json.Serialization;

namespace Poseidon.Domain;

// FIELDS-SAFETY. 61.02 Rev3 §6-13 and §25 (muster list, drill, readiness fields), 61.03 §9 and §37 (shore support, DPA acknowledgement) and the
// safety context of a departure (60.01, 11.01). Declarations of people with an independent review. Nothing here says that a ship or a person is ready.
// A link is an exact pin (source:id@revision) to a record of the same vessel.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MusterPoint([property: JsonRequired] string Code, string? Label, int? Capacity) { public override string ToString() => nameof(MusterPoint); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MusterDuty([property: JsonRequired] string Code, string? Duty, string? Person, [property: JsonRequired] string[] Substitutes, string? Point, bool? Critical, string? VacancyReason)
{ public override string ToString() => nameof(MusterDuty); }
// A function and the way to reach it: no name and no private number of a person.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MusterContact([property: JsonRequired] string Function, string? Channel) { public override string ToString() => nameof(MusterContact); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MusterEquipment([property: JsonRequired] string Equipment, string? Location) { public override string ToString() => nameof(MusterEquipment); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MusterContent(string? Scenario, DateOnly? EffectiveFrom, string? RequirementReference, [property: JsonRequired] MusterPoint[] Points, [property: JsonRequired] MusterDuty[] Duties,
    [property: JsonRequired] MusterContact[] Contacts, [property: JsonRequired] MusterEquipment[] Equipment, string? Communication, [property: JsonRequired] string[] Evidence, string? Notes)
{ public override string ToString() => nameof(MusterContent); }

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DrillPerson([property: JsonRequired] string Person, string? Duty, [property: JsonRequired] string Attendance, [property: JsonRequired] string Performance, string? Note) { public override string ToString() => nameof(DrillPerson); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DrillEquipment([property: JsonRequired] string Equipment, string? Result, string? Note) { public override string ToString() => nameof(DrillEquipment); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DrillFinding([property: JsonRequired] string Text, [property: JsonRequired] string Criticality, string? Disposition, string? SafetyEvent) { public override string ToString() => nameof(DrillFinding); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DrillContent(string? Scenario, DateTimeOffset? PlannedFrom, DateTimeOffset? PlannedTo, string? RequirementReference, string? MusterList, string? NoMusterReason, string? Leader, string? Objectives,
    [property: JsonRequired] DrillPerson[] People, [property: JsonRequired] DrillEquipment[] Equipment, DateTimeOffset? StartedAt, DateTimeOffset? EndedAt, string? Outcome, string? Result,
    [property: JsonRequired] DrillFinding[] Findings, bool? FindingsComplete, string? Learning, [property: JsonRequired] string[] Evidence, string? Notes)
{ public override string ToString() => nameof(DrillContent); }

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SupportContent(string? Subject, string? RequestedOutcome, DateTimeOffset? NeededBy, string? OperationalImpact, string? Position, string? SafetyEvent, [property: JsonRequired] string[] Evidence, string? Notes)
{ public override string ToString() => nameof(SupportContent); }

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DepartureContextContent(DateOnly? WindowFrom, DateOnly? WindowTo, string? OperationType, string? Location, string? Voyage, string? PersonInCharge, string? RequirementReference, string? RiskAssessment, string? PermitReference,
    DateTimeOffset? ToolboxAt, string? ToolboxLeader, [property: JsonRequired] string[] ToolboxPeople, string? ToolboxTopics, string? WeatherLog, string? WeatherNote, [property: JsonRequired] string[] Evidence, string? Notes)
{ public override string ToString() => nameof(DepartureContextContent); }

// Exactly the part of the record's own kind; an acknowledgement has no part.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SafetyRecordContent(MusterContent? Muster = null, DrillContent? Drill = null, SupportContent? Support = null, DepartureContextContent? Departure = null)
{ public override string ToString() => nameof(SafetyRecordContent); }
public sealed record SafetyRecordStep(string Kind, string From, string Action, string To, string Right, bool Reason = false);
public sealed record DrillDue(string State, DateOnly? Date);

public static class SafetyRecordPolicy
{
    public const string Muster = "MUSTER", Drill = "DRILL", Support = "SUPPORT", Acknowledgement = "DPA_ACK", Departure = "DEPARTURE_CONTEXT";
    public static readonly string[] Kinds = [Muster, Drill, Support, Acknowledgement, Departure], EmergencyKinds = [Muster, Drill, Support, Acknowledgement];
    public const string ReadPermission = "hse.emergency.read", WritePermission = "hse.emergency.write", ApprovePermission = "hse.emergency.approve", SupportPermission = "hse.emergency.support",
        AcknowledgePermission = "hse.emergency.dpa.acknowledge", DepartureWritePermission = "departure.context.write", DepartureVerifyPermission = "departure.context.verify";
    // Who may do a step: the writer of the record, the independent reviewer, the shore office, or the account the request was given to.
    public const string Writer = "WRITE", Reviewer = "REVIEW", Shore = "SHORE", Assignee = "ASSIGNEE";

    public static readonly string[] Scenarios = ["FIRE", "COLLISION", "GROUNDING", "FLOODING", "POLLUTION", "MOB", "BLACKOUT", "STEERING_FAILURE", "ABANDON_SHIP", "MEDICAL", "SECURITY"];
    public static readonly string[] Attendances = ["UNKNOWN", "PRESENT", "ABSENT", "EXCUSED"], Performances = ["NOT_OBSERVED", "SATISFACTORY", "NEEDS_PRACTICE", "UNSATISFACTORY"],
        EquipmentResults = ["PASS", "FAIL", "INCONCLUSIVE", "NOT_TESTED"], Criticalities = ["CRITICAL", "NONCRITICAL", "UNDETERMINED"], Outcomes = ["COMPLETED", "ABORTED", "INTERRUPTED"],
        Results = ["MET", "PARTLY_MET", "NOT_MET", "NOT_ASSESSED"], OperationTypes = ["DEPARTURE", "SHIFTING", "BUNKERING", "CARGO", "TOWAGE", "OTHER"];
    public static readonly string[] States = ["DRAFT", "IN_REVIEW", "APPROVED", "SUPERSEDED", "WITHDRAWN", "PLANNED", "EXECUTED", "REVIEWED", "CANCELLED", "REQUESTED", "ASSIGNED", "IN_PROGRESS", "COMPLETION_REPORTED", "COMPLETED",
        "ACKNOWLEDGED", "CONFIRMED"];
    public static readonly string[] Actions = ["CREATE", "SAVE", "SUBMIT", "RECALL", "APPROVE", "RETURN", "WITHDRAW", "SUPERSEDE", "EXECUTE", "ACCEPT", "REOPEN", "CANCEL", "ASSIGN", "START", "REPORT", "REVISE"];
    // Who did one of these on any revision never decides about the record. For a support request it is the person who reported the work as done.
    public static readonly string[] AuthorActions = ["CREATE", "SAVE", "SUBMIT", "EXECUTE", "REVISE"], DecisionActions = ["APPROVE", "RETURN", "ACCEPT"];
    public const int MaxRows = 200, MaxLinks = 20;

    public static readonly SafetyRecordStep[] Steps = [
        new(Muster, "DRAFT", "SUBMIT", "IN_REVIEW", Writer), new(Muster, "IN_REVIEW", "RECALL", "DRAFT", Writer), new(Muster, "IN_REVIEW", "APPROVE", "APPROVED", Reviewer, true),
        new(Muster, "IN_REVIEW", "RETURN", "DRAFT", Reviewer, true), new(Muster, "DRAFT", "WITHDRAW", "WITHDRAWN", Writer, true), new(Muster, "APPROVED", "WITHDRAW", "WITHDRAWN", Reviewer, true),
        new(Drill, "PLANNED", "EXECUTE", "EXECUTED", Writer), new(Drill, "PLANNED", "CANCEL", "CANCELLED", Writer, true), new(Drill, "EXECUTED", "SUBMIT", "IN_REVIEW", Writer),
        new(Drill, "IN_REVIEW", "RECALL", "EXECUTED", Writer), new(Drill, "IN_REVIEW", "ACCEPT", "REVIEWED", Reviewer, true), new(Drill, "IN_REVIEW", "RETURN", "EXECUTED", Reviewer, true),
        new(Drill, "REVIEWED", "REOPEN", "EXECUTED", Reviewer, true), new(Drill, "EXECUTED", "WITHDRAW", "WITHDRAWN", Writer, true),
        new(Support, "REQUESTED", "ASSIGN", "ASSIGNED", Shore), new(Support, "ASSIGNED", "ASSIGN", "ASSIGNED", Shore), new(Support, "IN_PROGRESS", "ASSIGN", "ASSIGNED", Shore), new(Support, "ASSIGNED", "START", "IN_PROGRESS", Assignee),
        new(Support, "IN_PROGRESS", "REPORT", "COMPLETION_REPORTED", Assignee, true), new(Support, "COMPLETION_REPORTED", "ACCEPT", "COMPLETED", Writer, true), new(Support, "COMPLETION_REPORTED", "RETURN", "ASSIGNED", Writer, true),
        new(Support, "REQUESTED", "CANCEL", "CANCELLED", Writer, true), new(Support, "ASSIGNED", "CANCEL", "CANCELLED", Writer, true), new(Support, "IN_PROGRESS", "CANCEL", "CANCELLED", Writer, true),
        new(Departure, "DRAFT", "SUBMIT", "IN_REVIEW", Writer), new(Departure, "IN_REVIEW", "RECALL", "DRAFT", Writer), new(Departure, "IN_REVIEW", "APPROVE", "CONFIRMED", Reviewer, true),
        new(Departure, "IN_REVIEW", "RETURN", "DRAFT", Reviewer, true), new(Departure, "CONFIRMED", "REVISE", "DRAFT", Writer, true),
        // A record made by mistake leaves the open list with a reason; it stays in the history (QA FIELDS-SAFETY M4).
        new(Departure, "DRAFT", "WITHDRAW", "WITHDRAWN", Writer, true)];

    public static string Start(string kind) => kind switch { Drill => "PLANNED", Support => "REQUESTED", Acknowledgement => "ACKNOWLEDGED", _ => "DRAFT" };
    // The states in which the content is open. A support request is not changed after it was sent: it is cancelled and asked again.
    public static bool Editable(string kind, string state) => (kind, state) is (Muster or Departure, "DRAFT") or (Drill, "PLANNED" or "EXECUTED");
    public static SafetyRecordStep? Step(string kind, string state, string action) => Steps.SingleOrDefault(s => s.Kind == kind && s.From == state && s.Action == action);

    private static bool Short(string? text, int max = 200) => text == null || SafetyEventPolicy.Text(text, 1, max);
    private static bool Long(string? text) => text == null || SafetyEventPolicy.Text(text, 1, SafetyEventPolicy.MaxText);
    private static bool In(string? value, string[] values) => value == null || values.Contains(value);
    private static bool Code(string? code) => code != null && SafetyEventPolicy.Text(code, 1, 40);
    private static bool Pin(string? pin) => pin == null || DailyReferencePin.TryParse(pin, out _);
    private static bool Pins(string[]? pins, int max = MaxLinks) => pins != null && pins.Length <= max && pins.All(p => p != null && Pin(p)) && pins.Distinct().Count() == pins.Length;
    private static bool Rows<T>(T[]? rows, Func<T, string?> key) where T : class => rows != null && rows.Length <= MaxRows && rows.All(r => r != null) && rows.Select(key).Where(k => k != null).Distinct().Count() == rows.Count(r => key(r) != null);

    // Shape only: a draft may be incomplete, but every value that is there has to be one of the allowed ones.
    public static bool Valid(string kind, SafetyRecordContent? c) => c != null && (c.Muster != null) == (kind == Muster) && (c.Drill != null) == (kind == Drill) && (c.Support != null) == (kind == Support) && (c.Departure != null) == (kind == Departure) && kind switch
    {
        Muster => c.Muster is { } m && In(m.Scenario, Scenarios) && Short(m.RequirementReference, 500) && Long(m.Communication) && Long(m.Notes) && Pins(m.Evidence) &&
            Rows(m.Points, p => p.Code) && m.Points.All(p => Code(p.Code) && Short(p.Label) && p.Capacity is null or > 0 and <= 10000) &&
            Rows(m.Duties, d => d.Code) && m.Duties.All(d => Code(d.Code) && Short(d.Duty, 500) && Pin(d.Person) && Pins(d.Substitutes) && Short(d.VacancyReason, 500) && (d.Point == null || m.Points.Any(p => p.Code == d.Point))) &&
            Rows(m.Contacts, x => x.Function) && m.Contacts.All(x => Code(x.Function) && Short(x.Channel)) && Rows(m.Equipment, e => e.Equipment) && m.Equipment.All(e => e.Equipment != null && Pin(e.Equipment) && Short(e.Location)),
        Drill => c.Drill is { } d && In(d.Scenario, Scenarios) && Short(d.RequirementReference, 500) && Pin(d.MusterList) && Short(d.NoMusterReason, 500) && Pin(d.Leader) && Long(d.Objectives) && Long(d.Learning) && Long(d.Notes) && Pins(d.Evidence) &&
            (d.PlannedFrom == null || d.PlannedTo == null || d.PlannedTo > d.PlannedFrom) && (d.StartedAt == null || d.EndedAt == null || d.EndedAt > d.StartedAt) && In(d.Outcome, Outcomes) && In(d.Result, Results) &&
            Rows(d.People, p => p.Person) && d.People.All(p => p.Person != null && Pin(p.Person) && Short(p.Duty) && Attendances.Contains(p.Attendance) && Performances.Contains(p.Performance) && Short(p.Note, 1000) &&
                // Nobody who was not seen has a performance.
                (p.Performance == "NOT_OBSERVED" || p.Attendance == "PRESENT")) &&
            Rows(d.Equipment, e => e.Equipment) && d.Equipment.All(e => e.Equipment != null && Pin(e.Equipment) && In(e.Result, EquipmentResults) && Short(e.Note, 1000)) &&
            d.Findings is { Length: <= MaxRows } && d.Findings.All(f => f != null && SafetyEventPolicy.Text(f.Text, 1, SafetyEventPolicy.MaxText) && Criticalities.Contains(f.Criticality) && Short(f.Disposition, 1000) && Pin(f.SafetyEvent)),
        Support => c.Support is { } s && Short(s.Subject) && Long(s.RequestedOutcome) && Long(s.OperationalImpact) && Short(s.Position, 500) && Pin(s.SafetyEvent) && Pins(s.Evidence) && Long(s.Notes),
        Departure => c.Departure is { } x && (x.WindowFrom == null || x.WindowTo == null || x.WindowTo >= x.WindowFrom) && In(x.OperationType, OperationTypes) && Short(x.Location, 500) && Pin(x.Voyage) && Pin(x.PersonInCharge) && Short(x.RequirementReference, 500) && Pin(x.RiskAssessment) && Short(x.PermitReference) &&
            Pin(x.ToolboxLeader) && Pins(x.ToolboxPeople, MaxRows) && Long(x.ToolboxTopics) && Pin(x.WeatherLog) && Long(x.WeatherNote) && Pins(x.Evidence) && Long(x.Notes),
        Acknowledgement => true,
        _ => false
    };

    // The links of a record by the field a person knows them by.
    public static (string Field, string Pin)[] Links(SafetyRecordContent c)
    {
        var links = new List<(string, string?)>();
        if (c.Muster is { } m) { links.AddRange(m.Duties.SelectMany(d => d.Substitutes.Append(d.Person)).Select(p => ("crew_member", p))); links.AddRange(m.Equipment.Select(e => ("equipment", (string?)e.Equipment))); links.AddRange(m.Evidence.Select(e => ("evidence_ref", (string?)e))); }
        if (c.Drill is { } d)
        {
            links.Add(("muster_list", d.MusterList)); links.AddRange(d.People.Select(p => (string?)p.Person).Append(d.Leader).Select(p => ("crew_member", p))); links.AddRange(d.Equipment.Select(e => ("equipment", (string?)e.Equipment)));
            links.AddRange(d.Findings.Select(f => ("safety_event", f.SafetyEvent))); links.AddRange(d.Evidence.Select(e => ("evidence_ref", (string?)e)));
        }
        if (c.Support is { } s) { links.Add(("safety_event", s.SafetyEvent)); links.AddRange(s.Evidence.Select(e => ("evidence_ref", (string?)e))); }
        if (c.Departure is { } x)
        {
            links.Add(("voyage_id", x.Voyage)); links.AddRange(x.ToolboxPeople.Append(x.PersonInCharge).Append(x.ToolboxLeader).Select(p => ("crew_member", p))); links.Add(("risk_assessment", x.RiskAssessment));
            links.Add(("weather_log", x.WeatherLog)); links.AddRange(x.Evidence.Select(e => ("evidence_ref", (string?)e)));
        }
        return [.. links.Where(l => l.Item2 != null).Select(l => (l.Item1, l.Item2!)).Distinct()];
    }

    // What the next step still needs. POL-DEFAULT-01: a draft may wait, a step may not.
    public static string[] Missing(string kind, string action, SafetyRecordContent c, DateTimeOffset now)
    {
        var missing = new List<string>(); void Need(bool there, string field) { if (!there) missing.Add(field); }
        if (c.Muster is { } m && action is "SUBMIT" or "APPROVE")
        {
            Need(m.Scenario != null, "scenario"); Need(m.EffectiveFrom != null, "effective_from"); Need(m.RequirementReference != null, "requirement_ref"); Need(m.Communication != null, "communication");
            Need(m.Points.Length > 0 && m.Points.All(p => p.Label != null), "points"); Need(m.Duties.Length > 0 && m.Duties.All(d => d.Duty != null && d.Point != null && d.Critical != null), "duties"); Need(m.Contacts.Length > 0 && m.Contacts.All(x => x.Channel != null), "contacts");
            Need(m.Duties.All(d => d.Person != null || d.Critical != true), "critical_duty_open"); Need(m.Duties.All(d => d.Person != null || d.Critical == true || d.VacancyReason != null), "vacancy_reason");
            var critical = m.Duties.Where(d => d.Critical == true && d.Person != null).Select(d => Target(d.Person!)).ToArray(); Need(critical.Distinct().Count() == critical.Length, "duty_conflict");
        }
        if (c.Drill is { } d)
        {
            Need(d.Scenario != null, "scenario");
            // A planned drill follows the approved list; a reason is needed when there is none.
            if (action is "EXECUTE" or "SUBMIT" or "ACCEPT") Need(d.MusterList != null || d.NoMusterReason != null, "muster_list");
            if (action is "SUBMIT" or "ACCEPT")
            {
                Need(d.RequirementReference != null, "requirement_ref"); Need(d.Leader != null, "leader"); Need(d.Objectives != null, "objectives"); Need(d.StartedAt != null && d.StartedAt <= now, "started_at"); Need(d.EndedAt != null && d.EndedAt <= now, "ended_at");
                Need(d.Outcome != null, "outcome"); Need(d.Result != null, "result"); Need(d.People.Length > 0 && d.People.All(p => p.Attendance != "UNKNOWN"), "attendance"); Need(d.Equipment.All(e => e.Result != null), "equipment_result");
                // An empty list of findings counts only when somebody says that it is complete.
                Need(d.FindingsComplete == true, "findings_complete"); Need(d.Findings.All(f => f.Criticality == "NONCRITICAL" || f.Disposition != null), "finding_disposition");
            }
        }
        if (c.Support is { } s && action == "CREATE") { Need(s.Subject != null, "subject"); Need(s.RequestedOutcome != null, "requested_outcome"); Need(s.NeededBy != null && s.NeededBy > now, "needed_by"); }
        if (c.Departure is { } x && action is "SUBMIT" or "APPROVE")
        {
            Need(x.WindowFrom != null && x.WindowTo != null, "window"); Need(x.OperationType != null, "operation_type"); Need(x.Location != null, "operation_location"); Need(x.PersonInCharge != null, "person_in_charge"); Need(x.RequirementReference != null, "requirement_ref"); Need(x.RiskAssessment != null, "risk_assessment");
        }
        return [.. missing];
    }
    private static string Target(string pin) => DailyReferencePin.TryParse(pin, out var p) ? p.Source + ":" + p.Id : pin;

    // Refusal of a step; null when it may be taken. The right itself was checked by the caller.
    public static string? Take(SafetyRecordStep? step, string? reason, Guid actor, IReadOnlyCollection<Guid> authors, Guid? reporter, Guid? assignee) => step == null ? "invalid_state" : step.Reason && !RiskPolicy.Reason(reason) ? "invalid_reason" :
        actor == Guid.Empty || step.Right == Reviewer && authors.Contains(actor) || step.Kind == Support && DecisionActions.Contains(step.Action) && (reporter == actor || assignee == actor) ? "separation_of_duties" :
        step.Right == Assignee && assignee != actor ? "permission_denied" : null;

    // 61.02 §10: the due date exists only when the company set an interval and a reviewed, completed drill exists. Postponing or cancelling changes nothing.
    public static DrillDue Due(DateOnly? last, int? intervalDays, DateOnly today) => intervalDays == null ? new("NO_INTERVAL", null) : last == null ? new("NEVER_DRILLED", null) :
        last.Value.AddDays(intervalDays.Value) is var due && due < today ? new("OVERDUE", due) : new("NOT_DUE", due);
    // 61.02 §25: the status is read from the records and never entered. It does not say that the ship is ready.
    // A drill that was held on an older list, or without a list, does not show the approved list as drilled.
    public static string Status(bool approved, bool inReview, string due, bool openFinding, bool onCurrentList = true) => !approved ? inReview ? "IN_REVIEW" : "OPEN" :
        due is "OVERDUE" or "NEVER_DRILLED" || openFinding ? "ATTENTION" : !onCurrentList ? "OLDER_LIST" : due == "NO_INTERVAL" ? "UNKNOWN" : "EFFECTIVE";
    // Only a completed drill with somebody present and an assessed result is the last drill; it alone starts the next interval.
    public static bool Counts(DrillContent? d) => d is { Outcome: "COMPLETED", EndedAt: not null, Result: not (null or "NOT_ASSESSED") } && d.People.Any(p => p.Attendance == "PRESENT");
}
