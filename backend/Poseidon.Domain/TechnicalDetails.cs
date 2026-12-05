using System.Text.Json.Serialization;

namespace Poseidon.Domain;

// Optional facts of the equipment card and the maintenance job (11.01 and 59.04 Rev2). Every value is a declaration of a person: an empty one
// stays unknown, and none of them releases equipment, gives a permit or starts work. Links are exact pins (source:id@revision).
public static class TechnicalCodes
{
    public static readonly string[] Strategies = ["PREVENTIVE", "CONDITION", "RUN_TO_FAILURE", "COMBINED"];
    public static readonly string[] AssetStates = ["DRAFT", "ACTIVE", "IN_TRANSIT", "RETIRED"];
    public static readonly string[] Consequences = ["SAFETY", "ENVIRONMENT", "OPERABILITY", "QUALITY", "COST"];
    // FULL redundancy never removes a blocker.
    public static readonly string[] Redundancy = ["NONE", "PARTIAL", "FULL"];
    public static readonly string[] JobTypes = ["INSPECTION", "SERVICE", "TEST", "CALIBRATION", "REPAIR"];
    public static readonly string[] Triggers = ["CALENDAR", "METER", "HYBRID", "CONDITION"];
    public static readonly string[] CalendarUnits = ["DAY", "WEEK", "MONTH", "YEAR"];
    public static readonly string[] MeterUnits = ["HOUR", "CYCLE", "KM"];
    public static readonly string[] WorkOrderTypes = ["PLANNED", "CONDITION", "CORRECTIVE", "INSPECTION", "TEST", "DRYDOCK"];
    public static readonly string[] Priorities = ["P1", "P2", "P3", "P4"];

    internal static bool Code(string? value, string[] codes) => value == null || codes.Contains(value, StringComparer.Ordinal);
    internal static bool Text(string? value, int max) => value == null || value.Length <= max && !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl);
    internal static bool Pin(string? value) => value == null || DailyReferencePin.TryParse(value, out _);
    internal static bool Pins(string[]? values, int max) => values == null || values.Length <= max && values.All(v => v != null && Pin(v)) && values.Distinct(StringComparer.Ordinal).Count() == values.Length;
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AssetDetails(string? Status = null, string? PartNumber = null, string[]? FailureConsequences = null, string? Redundancy = null, string? MaintenanceStrategy = null,
    DateOnly? WarrantyExpiry = null, string? SparePartGroup = null, string? DrawingRef = null, string? ManualRef = null)
{
    public const string Retired = "RETIRED";
    public static bool Valid(AssetDetails? d) => d == null || TechnicalCodes.Code(d.Status, TechnicalCodes.AssetStates) && TechnicalCodes.Text(d.PartNumber, 120) && TechnicalCodes.Text(d.SparePartGroup, 120) &&
        TechnicalCodes.Code(d.Redundancy, TechnicalCodes.Redundancy) && TechnicalCodes.Code(d.MaintenanceStrategy, TechnicalCodes.Strategies) && TechnicalCodes.Pin(d.DrawingRef) && TechnicalCodes.Pin(d.ManualRef) &&
        (d.FailureConsequences == null || d.FailureConsequences.Length is > 0 and <= 5 && d.FailureConsequences.All(TechnicalCodes.Consequences.Contains) && d.FailureConsequences.Distinct().Count() == d.FailureConsequences.Length);
    public Dictionary<string, DailyValue> References() => new() { ["drawing_ref"] = MaintenanceJobDetails.Value(DrawingRef), ["manual_ref"] = MaintenanceJobDetails.Value(ManualRef) };
}

// 59.04 job template. A template is published by a person who did not write it; a change never touches an existing work order.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MaintenanceJobDetails(string? JobType = null, string? MaintenanceStrategy = null, string? TriggerType = null, int? CalendarInterval = null, string? CalendarUnit = null,
    string? MeterInterval = null, string? MeterUnit = null, int? EstimatedMinutes = null, bool? PermitRequired = null, bool? RiskAssessmentRequired = null, bool? CriticalJob = null, string? Instructions = null,
    string? ChecklistRef = null, string[]? EquipmentScope = null, string[]? RequiredRanks = null, string[]? RequiredCompetences = null, string[]? RequiredSpares = null, string[]? RequiredTools = null)
{
    public const string Draft = "DRAFT", Published = "PUBLISHED", Superseded = "SUPERSEDED", Retired = "RETIRED", ApprovePermission = "maintenance.job.approve";
    public static readonly string[] States = [Draft, Published, Retired];
    public static readonly string[] Actions = ["SAVE", "PUBLISH", "RETIRE"];
    private const int MaxLinks = 100;

    private static bool Meter(string? text) => text == null || InvariantDecimal.TryNormalize(text, out var canonical) && canonical == text && text != "0" && text.Length <= 18;
    public static bool Valid(MaintenanceJobDetails? d) => d != null && TechnicalCodes.Code(d.JobType, TechnicalCodes.JobTypes) && TechnicalCodes.Code(d.MaintenanceStrategy, TechnicalCodes.Strategies) &&
        TechnicalCodes.Code(d.TriggerType, TechnicalCodes.Triggers) && d.CalendarInterval is null or >= 1 and <= 1200 && TechnicalCodes.Code(d.CalendarUnit, TechnicalCodes.CalendarUnits) &&
        Meter(d.MeterInterval) && TechnicalCodes.Code(d.MeterUnit, TechnicalCodes.MeterUnits) && d.EstimatedMinutes is null or > 0 and <= 525600 &&
        (d.Instructions == null || d.Instructions.Length <= 4000 && !string.IsNullOrWhiteSpace(d.Instructions) && !d.Instructions.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t'))) &&
        TechnicalCodes.Pin(d.ChecklistRef) && TechnicalCodes.Pins(d.EquipmentScope, MaxLinks) && TechnicalCodes.Pins(d.RequiredRanks, 20) && TechnicalCodes.Pins(d.RequiredCompetences, 20) && TechnicalCodes.Pins(d.RequiredSpares, MaxLinks) &&
        (d.RequiredTools == null || d.RequiredTools.Length <= 50 && d.RequiredTools.All(t => t != null && TechnicalCodes.Text(t, 120)) && d.RequiredTools.Distinct(StringComparer.Ordinal).Count() == d.RequiredTools.Length);

    // What a person must know before this job can be published. An unanswered yes/no question is missing, never a no.
    public static string[] Missing(MaintenanceJobDetails d) => [.. new[] {
        d.JobType == null ? "job_type" : null, d.MaintenanceStrategy == null ? "maintenance_strategy" : null, d.TriggerType == null ? "trigger_type" : null,
        d.TriggerType is "CALENDAR" or "HYBRID" && (d.CalendarInterval == null || d.CalendarUnit == null) ? "calendar_interval" : null,
        d.TriggerType is "METER" or "HYBRID" && (d.MeterInterval == null || d.MeterUnit == null) ? "meter_interval" : null,
        d.EstimatedMinutes == null ? "estimated_duration" : null, d.PermitRequired == null ? "permit_required" : null, d.RiskAssessmentRequired == null ? "risk_assessment_required" : null,
        d.CriticalJob == null ? "critical_job" : null }.OfType<string>()];

    internal static DailyValue Value(string? pin) => pin == null ? new("Missing", null) : new("Known", pin);
    // Each link with the field it belongs to; a list has one entry per link.
    public IEnumerable<(string Field, string Pin)> Links() => new (string, string[]?)[] { ("checklist_ref", ChecklistRef == null ? null : [ChecklistRef]), ("equipment_scope", EquipmentScope),
        ("required_rank", RequiredRanks), ("required_competence", RequiredCompetences), ("required_spares", RequiredSpares) }.SelectMany(x => (x.Item2 ?? []).Select(p => (x.Item1, p)));
}
