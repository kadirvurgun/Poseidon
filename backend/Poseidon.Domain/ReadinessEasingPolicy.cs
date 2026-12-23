using System.Text.Json;

namespace Poseidon.Domain;

// What a record said before one person made it less strict. Each kind has its own facts; they are judged at the time of reading, not at the time of the edit.
public sealed record PlanBefore(long Revision, Guid AssetId, Guid? JobId, MaintenanceInputs Inputs);
public sealed record EquipmentBefore(string? Criticality);
// Value null: only the code of the point changed, and with it the limits that apply.
public sealed record MeasurementBefore(string Code, Guid? ReadingId, string? Value, DateTimeOffset? MeasuredAt);
// Content: the spare as it was. Increase: stock that a count, an adjustment or a transfer from elsewhere added. Unlinked: it was judged by its own count, not by the stock ledger.
public sealed record SpareBefore(CriticalSpareContent? Content, decimal? Increase, bool Unlinked);
public sealed record RequirementBefore(Guid PositionId, string RequirementType, string Reference, bool Mandatory, int? ValidityMonths, string? VesselTypeScope, string? CargoScope,
    Guid? CompetenceLinkId, Guid? FamiliarizationLinkId, string? RequiredLevel, string? RenewalRule, string Status, DateOnly? EffectiveFrom, DateOnly? EffectiveTo);
public sealed record SafetyEventBefore(string Severity);
// Id: the catalog type; null in changes recorded before NP-02 QA4 (a requirement that names a type by id is then unknown for that earlier type).
public sealed record VesselTypeBefore(string? Code, Guid? Id = null);
// NP-01 QA4: a profile fact that one person attested for a rule. Before it, the fact was unverified; an evaluation that it makes NOT_APPLICABLE is a loosening.
public sealed record RegulatoryFactBefore(Guid RuleId, string[] Fields);

// Safety decision of 16.12.2026. A change by one person that asks less of the readiness checks, or clears an adverse state without verified work, waits for a second person.
// Until then the stricter earlier state counts. One record of changes, one confirmation and one rule for every kind.
public static class ReadinessEasingPolicy
{
    public const string Plan = "MAINTENANCE_PLAN", Equipment = "EQUIPMENT", Measurement = "MEASUREMENT_POINT", Spare = "CRITICAL_SPARE", Requirement = "CREW_REQUIREMENT",
        SafetyEvent = "SAFETY_EVENT", VesselType = "VESSEL_TYPE", RegulatoryFact = "REGULATORY_FACT";
    public static readonly string[] Kinds = [Plan, Equipment, Measurement, Spare, Requirement, SafetyEvent, VesselType, RegulatoryFact];
    public const string Reason = "ChangeWaitsForSecondPerson", Why = "CHANGE_WAITS_FOR_SECOND_PERSON";
    public const int MinReason = 10, MaxReason = 2000;

    // involved: the person, with any of his accounts, wrote one of the waiting changes. A change without a known writer stops nobody, so it never has a dead end.
    public static string? Confirm(bool waiting, string? reason, bool involved) => !waiting ? "invalid_state" :
        reason?.Trim().Length is not (>= MinReason and <= MaxReason) ? "invalid_reason" : involved ? "separation_of_duties" : null;

    public static int DueRank(string state) => state switch { "NotDue" => 0, "Due" => 2, _ => 1 };
    public static int CriticalityRank(string? criticality) => EquipmentCriticality.Of(criticality) switch { EquipmentCriticality.Critical => 3, EquipmentCriticality.Unknown => 2, "IMPORTANT" => 1, _ => 0 };
    public static string StricterCriticality(string a, string b) => CriticalityRank(b) > CriticalityRank(a) ? b : a;
    public static int SpareCriticalityRank(string? criticality) => criticality switch { "CRITICAL_DECLARED" => 2, "NON_CRITICAL_DECLARED" => 0, _ => 1 };
    public static int StockRank(string state) => state switch { "ABOVE_MINIMUM" => 0, "LOW_STOCK" => 2, _ => 1 };
    public static int SeverityRank(string? severity) => severity switch { "CRITICAL" => 5, "HIGH" => 4, "UNASSESSED" or null => 3, "MEDIUM" => 2, "LOW" => 1, _ => 3 };

    // A plan asks less when it is less critical, belongs to other equipment, is no longer due or open, or falls due later. A change of the trigger cannot be compared and waits.
    public static bool PlanEases(PlanBefore earlier, bool beforeCritical, MaintenanceDue beforeDue, PlanBefore current, bool critical, MaintenanceDue due)
    {
        var (before, now) = (earlier.Inputs, current.Inputs);
        if (beforeCritical && !critical || earlier.AssetId != current.AssetId || earlier.JobId != null && earlier.JobId != current.JobId) return true;
        if (DueRank(beforeDue.State) is var b && DueRank(due.State) is var c && b != c) return b > c;
        if (b != 0 || Trigger(before) == Trigger(now)) return false;
        if (before.TriggerType != now.TriggerType) return true;
        if (beforeDue.NextDueDate is { } d && due.NextDueDate is { } e) return e > d;
        return before.IntervalUnit != now.IntervalUnit || before.MeterSource != now.MeterSource || before.MeasurementPointId != now.MeasurementPointId ||
            !(MaintenanceCalculation.Number(beforeDue.NextDueMeter, out var m) && MaintenanceCalculation.Number(due.NextDueMeter, out var n) && n <= m);
    }
    // Asked when the plan is saved: a shorter interval or an earlier last date asks for more, and notes ask for nothing. Anything else may ask for less, now or later.
    public static bool PlanMayEase(PlanBefore before, PlanBefore now)
    {
        var (b, n) = (before.Inputs, now.Inputs);
        if (before.AssetId != now.AssetId || before.JobId != now.JobId || b.Criticality != n.Criticality) return true;
        return Trigger(b) != Trigger(n) && !(b.TriggerType == "Calendar" && n.TriggerType == "Calendar" && b.IntervalUnit == n.IntervalUnit && b.TimeZone == n.TimeZone && n.LastDoneDate <= b.LastDoneDate &&
            MaintenanceCalculation.Number(b.IntervalValue, out var x) && MaintenanceCalculation.Number(n.IntervalValue, out var y) && y > 0 && y <= x);
    }
    public static bool SamePlan(PlanBefore a, PlanBefore b) => a.AssetId == b.AssetId && a.JobId == b.JobId && a.Inputs.Criticality == b.Inputs.Criticality && Trigger(a.Inputs) == Trigger(b.Inputs);
    // A person who put back exactly what the plan said before, with no other edit in between, changed nothing: those steps wait for nobody.
    public static PlanBefore[] InForce(IReadOnlyList<(PlanBefore Before, Guid? Actor)> pending, PlanBefore now)
    {
        for (var i = 0; i < pending.Count; i++)
            if (SamePlan(pending[i].Before, now) && now.Revision - pending[i].Before.Revision == pending.Count - i && pending[i].Actor != null && pending.Skip(i).All(p => p.Actor == pending[i].Actor)) return [.. pending.Take(i).Select(p => p.Before)];
        return [.. pending.Select(p => p.Before)];
    }
    // Of two states of one plan: due before unclear before not due, then the earlier date.
    public static bool Stricter(MaintenanceDue a, MaintenanceDue b) => DueRank(a.State) is var x && DueRank(b.State) is var y && x != y ? x > y : a.NextDueDate is { } d && b.NextDueDate is { } e && d < e;
    // What decides when the plan is due. Notes, provenance and criticality do not.
    private static string Trigger(MaintenanceInputs x) => JsonSerializer.Serialize(new { x.TriggerType, x.IntervalValue, x.IntervalUnit, x.LastDoneDate, x.LastDoneMeter, x.TimeZone, x.MeasurementPointId, x.TriggerOn, x.ObservationId, x.Condition, x.MeterSource });

    // The work of the earlier revision was done and independently verified: it is judged as done on that day, with its own interval and criticality.
    public static MaintenanceInputs Worked(MaintenanceInputs before, MaintenanceInputs now, DateTimeOffset verifiedAt)
    {
        var day = DateOnly.FromDateTime(verifiedAt.UtcDateTime);
        try { if (before.TimeZone != null) day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(verifiedAt, TimeZoneInfo.FindSystemTimeZoneById(before.TimeZone)).DateTime); }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException) { }
        return before.TriggerType == "Meter" ? before with { LastDoneMeter = now.LastDoneMeter, CurrentMeter = now.CurrentMeter, ObservedAt = now.ObservedAt, ObservationRevision = now.ObservationRevision }
            : before with { LastDoneDate = before.LastDoneDate > day ? before.LastDoneDate : day };
    }

    // now null: the requirement is gone.
    public static bool RequirementEases(RequirementBefore b, RequirementBefore? now) => b.Status == "ACTIVE" && !(now is { Status: "ACTIVE" } a && a.PositionId == b.PositionId && a.RequirementType == b.RequirementType &&
        a.Reference == b.Reference && (a.Mandatory || !b.Mandatory) && (b.ValidityMonths == null || a.ValidityMonths <= b.ValidityMonths) && (a.VesselTypeScope == null || a.VesselTypeScope == b.VesselTypeScope) &&
        (a.CargoScope == null || a.CargoScope == b.CargoScope) && (b.CompetenceLinkId == null || a.CompetenceLinkId == b.CompetenceLinkId) && (b.FamiliarizationLinkId == null || a.FamiliarizationLinkId == b.FamiliarizationLinkId) &&
        (b.RequiredLevel == null || a.RequiredLevel == b.RequiredLevel) && (b.RenewalRule == null || a.RenewalRule == b.RenewalRule) &&
        (a.EffectiveFrom == null || a.EffectiveFrom <= b.EffectiveFrom) && (a.EffectiveTo == null || a.EffectiveTo >= b.EffectiveTo));
}
