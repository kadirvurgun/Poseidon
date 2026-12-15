namespace Poseidon.Domain;

// One emergency as the departure gate sees it, read by the owning module. Days are calendar days (UTC). Ids are the records a person opens to resolve a reason.
public sealed record EmergencyFinding(Guid DrillId, long DrillRevision, string Criticality, bool Closed);
public sealed record EmergencyScenarioFact(string Scenario, Guid? ListId, long? ListRevision, string? ListState, DateOnly? ListEffectiveFrom, int? IntervalDays,
    Guid? DrillId, long? DrillRevision, DateOnly? DrilledOn, bool OnApprovedList, string? DrillResult, bool EquipmentPassed, EmergencyFinding[] Findings);
// The people on board on the day of sailing, and who of them was present at a reviewed drill of this ship in the month before. Null Crew = could not be read.
public sealed record EmergencyCrewFact(Guid[]? Crew, string? Reason, IReadOnlyDictionary<string, Guid[]> Present);
public sealed record EmergencyFacts(EmergencyScenarioFact[] Scenarios, Guid? RuleId, long? RuleRevision, EmergencyCrewFact Crew, bool Truncated = false);

// NP-01. 61.02 Rev3 §10 and §25 and SOLAS III/19: what the muster lists, the drills and the interval of the company say about one voyage window.
// Missing or unreadable is UNKNOWN, a known shortcoming is FAIL, something that has to be done first is CONDITIONAL. Only the Master decides.
public static class EmergencyReadinessPolicy
{
    private const string P = DepartureReadinessEngine.Pass, F = DepartureReadinessEngine.Fail, U = DepartureReadinessEngine.Unknown, C = DepartureReadinessEngine.Condition;
    public const string Category = "emergency";
    // Kinds of records a reason points to. A reason without a record names the kind, so that the screen can open the place where it is made.
    public const string MusterKind = "MusterList", DrillKind = "Drill", RuleKind = "DrillIntervalRule", CrewKind = "CrewAssignment";
    // SOLAS III/19.3.2: the two drills every member of the crew takes part in.
    public static readonly string[] CrewDrills = ["FIRE", "ABANDON_SHIP"];

    public static DepartureCheck[] Unreadable(string reason) => [new(Category, U, reason, MusterKind)];

    // SOLAS III/19.3.2: more than 25 % of the crew without a drill on this ship in the previous month.
    public static bool AboveQuarter(int missing, int crew) => missing * 4 > crew;

    public static DepartureCheck[] Checks(EmergencyFacts facts, DateOnly from, DateOnly to, DateOnly today)
    {
        var checks = new List<DepartureCheck>();
        if (facts.Truncated) checks.Add(new(Category, U, "DRILL_RECORD_LIMIT_EXCEEDED", DrillKind));
        foreach (var scenario in SafetyRecordPolicy.Scenarios)
        {
            var s = facts.Scenarios.SingleOrDefault(x => x.Scenario == scenario);
            if (s == null) { checks.Add(new(Category, U, "EMERGENCY_SCENARIO_NOT_READ:" + scenario, MusterKind)); continue; }
            var before = checks.Count;
            void Add(string result, string reason, string kind, Guid? id, long? revision) => checks.Add(new(Category, result, reason + ":" + scenario, kind, id, revision));
            if (s.ListState != "APPROVED") Add(U, s.ListState == "IN_REVIEW" ? "MUSTER_LIST_IN_REVIEW" : "MUSTER_LIST_NOT_APPROVED", MusterKind, s.ListId, s.ListRevision);
            else if (s.ListEffectiveFrom is not { } effective || effective > from) Add(U, "MUSTER_LIST_NOT_IN_EFFECT", MusterKind, s.ListId, s.ListRevision);
            // The day that counts is today, or the first day of a voyage that still lies ahead.
            var due = SafetyRecordPolicy.Due(s.DrilledOn, s.IntervalDays, today);
            if (due.State == "NO_INTERVAL") Add(U, "DRILL_INTERVAL_MISSING", RuleKind, facts.RuleId, facts.RuleRevision);
            else if (due.State == "NEVER_DRILLED") Add(F, "DRILL_NEVER_HELD", DrillKind, null, null);
            else if (due.State == "OVERDUE") Add(F, "DRILL_OVERDUE", DrillKind, s.DrillId, s.DrillRevision);
            // Not overdue yet, but it will be before the ship is back: hold the drill before sailing, or plan the voyage in shorter parts.
            else if (due.Date < to) Add(C, due.Date < from ? "DRILL_DUE_BEFORE_DEPARTURE" : "DRILL_DUE_DURING_VOYAGE", DrillKind, s.DrillId, s.DrillRevision);
            if (s.DrillId != null)
            {
                // A drill on an older list, or without a list, does not show the approved list as drilled.
                if (s.ListState == "APPROVED" && !s.OnApprovedList) Add(U, "DRILL_NOT_ON_APPROVED_LIST", DrillKind, s.DrillId, s.DrillRevision);
                if (s.DrillResult != "MET") Add(C, "DRILL_OBJECTIVES_NOT_MET", DrillKind, s.DrillId, s.DrillRevision);
                if (!s.EquipmentPassed) Add(C, "DRILL_EQUIPMENT_NOT_PASSED", DrillKind, s.DrillId, s.DrillRevision);
            }
            // A finding stays open until its safety event is closed, also when a later drill went well.
            foreach (var f in s.Findings.Where(f => !f.Closed && f.Criticality != "NONCRITICAL"))
                Add(f.Criticality == "CRITICAL" ? F : U, f.Criticality == "CRITICAL" ? "DRILL_CRITICAL_FINDING_OPEN" : "DRILL_FINDING_CRITICALITY_UNDETERMINED", DrillKind, f.DrillId, f.DrillRevision);
            if (checks.Count == before) Add(P, "EMERGENCY_PREPAREDNESS_CURRENT", DrillKind, s.DrillId, s.DrillRevision);
        }
        checks.Add(Crew(facts.Crew));
        return [.. checks];
    }

    private static DepartureCheck Crew(EmergencyCrewFact c)
    {
        if (c.Crew == null) return new(Category, U, c.Reason ?? "CREW_DRILL_SOURCE_UNAVAILABLE", CrewKind);
        var crew = c.Crew.Distinct().ToArray();
        // Without people on board the share of 25 % cannot be calculated.
        if (crew.Length == 0) return new(Category, U, "CREW_ON_BOARD_NOT_RECORDED", CrewKind);
        var missing = crew.Count(p => CrewDrills.Any(d => !c.Present.TryGetValue(d, out var there) || !there.Contains(p)));
        // The drill is held within 24 hours of sailing. Until it is recorded and reviewed, the departure has an open condition.
        return AboveQuarter(missing, crew.Length) ? new(Category, C, "CREW_DRILL_REQUIRED_WITHIN_24_HOURS_OF_SAILING", DrillKind) : new(Category, P, "CREW_DRILLED_WITHIN_PREVIOUS_MONTH", DrillKind);
    }
}

// One entry of the approved list of required certificates that applies to the vessel. State null: covered by a usable, verified certificate.
public sealed record RequiredCertificateFact(string Key, string? State, Guid? CertificateId, long? CertificateRevision);

// The list of certificates a vessel needs is the company's (REQUIRED_CERTIFICATES, approved by a second person). Without it nobody can say that the register is complete.
public static class CertificateInventoryPolicy
{
    private const string Category = "statutory";
    public const string ListKind = "RequiredCertificateList", CertificateKind = "VesselCertificate", Unestablished = "CERTIFICATE_INVENTORY_COMPLETENESS_UNESTABLISHED";
    public static DepartureCheck[] Checks(Guid? rule, long? revision, IReadOnlyCollection<RequiredCertificateFact>? entries)
    {
        if (rule == null || entries == null) return [new(Category, DepartureReadinessEngine.Unknown, Unestablished, ListKind)];
        // An approved list that names nothing for this kind of vessel does not say that the vessel needs nothing.
        if (entries.Count == 0) return [new(Category, DepartureReadinessEngine.Unknown, "REQUIRED_CERTIFICATES_NOT_DEFINED_FOR_VESSEL", ListKind, rule, revision)];
        var open = entries.Where(e => e.State != null).Select(e => new DepartureCheck(Category, DepartureReadinessEngine.Unknown,
            (e.State == RequirementCoverage.NotRecorded ? "REQUIRED_CERTIFICATE_NOT_RECORDED:" : e.State == RequirementCoverage.Withheld ? "REQUIRED_CERTIFICATE_WITHHELD:" : "REQUIRED_CERTIFICATE_NOT_USABLE:") + DepartureReadinessEngine.Code(e.Key),
            CertificateKind, e.CertificateId, e.CertificateRevision)).ToArray();
        return open.Length > 0 ? open : [new(Category, DepartureReadinessEngine.Pass, "REQUIRED_CERTIFICATES_COVERED", ListKind, rule, revision)];
    }
}
