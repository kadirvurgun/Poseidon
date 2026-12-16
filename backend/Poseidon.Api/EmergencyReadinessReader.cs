using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// NP-01. What the emergency records of one ship say about a departure window. It belongs to the module of the muster lists and drills and opens only through
// that module's read right; the departure gate gets checks, never the content of a list or a drill. EmergencyReadinessPolicy makes the judgement.
internal static class EmergencyReadinessReader
{
    private const int Limit = 500;

    internal static async Task<DepartureCheck[]> Read(PoseidonDbContext db, TrustedActor a, Guid vessel, DateOnly from, DateOnly to, DateTimeOffset now, CancellationToken ct)
    {
        if (!SafetyRecordEndpoints.Reads(a, SafetyRecordPolicy.Muster) || !SafetyRecordEndpoints.Reads(a, SafetyRecordPolicy.Drill)) return EmergencyReadinessPolicy.Unreadable("EMERGENCY_ACCESS_REQUIRED");
        try
        {
            var today = DateOnly.FromDateTime(now.UtcDateTime); string[] drilled = ["PLANNED", "EXECUTED", "IN_REVIEW", "REVIEWED"], open = ["APPROVED", "IN_REVIEW", "DRAFT"];
            var lists = await db.SafetyRecords.AsNoTracking().Where(r => r.VesselId == vessel && r.Kind == SafetyRecordPolicy.Muster && open.Contains(r.State)).OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).Take(Limit + 1).ToArrayAsync(ct);
            var rows = await db.SafetyRecords.AsNoTracking().Where(r => r.VesselId == vessel && r.Kind == SafetyRecordPolicy.Drill && drilled.Contains(r.State)).OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).Take(Limit + 1).ToArrayAsync(ct);
            var drills = rows.Select(r => (Row: r, Content: SafetyRecordEndpoints.Content(r).Drill)).ToArray();
            // What one person took out of a held drill, or a held drill that one person withdrew, stays a question until another person has reviewed the drill or a later one of the same emergency.
            var asked = await db.SafetyRecords.AsNoTracking().Where(r => r.VesselId == vessel && r.Kind == SafetyRecordPolicy.Drill && (r.State == "EXECUTED" || r.State == "IN_REVIEW" || r.State == "WITHDRAWN")).OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).Take(Limit + 1).ToArrayAsync(ct);
            var askedIds = asked.Select(r => r.Id).ToArray(); var written = (await db.SafetyRecordRevisions.AsNoTracking().Where(v => askedIds.Contains(v.RecordId)).OrderBy(v => v.Revision).Select(v => new { v.RecordId, v.Revision, v.Action, v.State, v.ContentJson }).ToArrayAsync(ct)).ToLookup(v => v.RecordId);
            var before = asked.Select(r => (Row: r, Versions: written[r.Id].Where(v => v.Revision >= (written[r.Id].LastOrDefault(x => x.Action == "ACCEPT")?.Revision ?? 0) && v.State is not ("PLANNED" or "WITHDRAWN")).Select(v => SafetyRecordEndpoints.Drill(v.ContentJson)).ToArray(),
                Now: r.State == "WITHDRAWN" ? null : SafetyRecordEndpoints.Content(r).Drill)).ToArray();
            // A critical finding is closed only by its own safety event.
            var events = drills.Select(d => d.Content).Concat(before.SelectMany(b => b.Versions)).SelectMany(d => d?.Findings ?? []).Select(f => DailyReferencePin.TryParse(f.SafetyEvent, out var pin) ? pin.Id : (Guid?)null).Where(i => i != null).Select(i => i!.Value).Distinct().ToArray();
            var closed = events.Length == 0 ? [] : (await db.SafetyEvents.AsNoTracking().Where(e => e.VesselId == vessel && events.Contains(e.Id) && e.State == SafetyEventPolicy.Closed).Select(e => e.Id).ToArrayAsync(ct)).ToHashSet();
            var pins = lists.Where(l => l.State == "APPROVED").SelectMany(l => SafetyRecordEndpoints.Content(l).Muster?.Duties ?? []).Select(d => DailyReferencePin.TryParse(d.Person, out var pin) ? pin.Id : (Guid?)null).Where(i => i != null).Select(i => i!.Value).Distinct().ToArray();
            // Who is on the list is a fact of the crew module and opens only through its gate.
            var people = CrewEligibilityEvaluator.CanEvaluate(a) ? pins.Length == 0 ? [] : await db.CrewAssignments.AsNoTracking().Where(c => c.VesselId == vessel && pins.Contains(c.Id)).Select(c => new { c.Id, c.From, c.To }).ToDictionaryAsync(c => c.Id, c => (c.From, c.To), ct) : null;
            var rule = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.Drills, ct); var items = rule == null ? [] : CompanyRuleEndpoints.Content(rule).Items;
            bool Closed(DrillFinding f) => DailyReferencePin.TryParse(f.SafetyEvent, out var e) && closed.Contains(e.Id);
            var facts = SafetyRecordPolicy.Scenarios.Select(scenario =>
            {
                var list = open.Select(s => lists.FirstOrDefault(l => l.Scenario == scenario && l.State == s)).FirstOrDefault(l => l != null);
                var own = drills.Where(d => d.Row.Scenario == scenario).ToArray();
                // Only a drill that another person reviewed and that counts has a drill date.
                var last = own.Where(d => d.Row.DrilledOn != null).OrderByDescending(d => d.Row.DrilledOn).ThenByDescending(d => d.Row.SavedAt).FirstOrDefault();
                EmergencyDutyFact Duty(MusterDuty d)
                {
                    var person = DailyReferencePin.TryParse(d.Person, out var pin) ? pin.Id : (Guid?)null; var found = person is { } p && people!.TryGetValue(p, out var period) ? period : ((DateOnly?, DateOnly?)?)null;
                    return new(d.Code, d.Critical != false, person ?? (d.Person == null ? null : Guid.Empty), found != null, found?.Item1, found?.Item2);
                }
                bool Listed(string? used) => list?.State == "APPROVED" && DailyReferencePin.TryParse(used, out var pin) && pin.Id == list.Id;
                return new EmergencyScenarioFact(scenario, list?.Id, list?.Revision, list?.State, list == null ? null : SafetyRecordEndpoints.Content(list).Muster?.EffectiveFrom, items.FirstOrDefault(i => i.Area == scenario)?.IntervalDays,
                    last.Row?.Id, last.Row?.Revision, last.Row?.DrilledOn, Listed(last.Content?.MusterList),
                    last.Content?.Result, [.. (last.Content?.Equipment ?? []).Select(e => e.Result)],
                    [.. own.SelectMany(d => (d.Content?.Findings ?? []).Select(f => new EmergencyFinding(d.Row.Id, d.Row.Revision, f.Criticality, Closed(f)))),
                     .. before.Where(b => b.Row.Scenario == scenario && !(b.Row.State == "WITHDRAWN" && own.Any(d => d.Row.State == "REVIEWED" && d.Row.SavedAt > b.Row.SavedAt && d.Row.DrilledOn >= Held(b.Versions))))
                        .SelectMany(b => EmergencyReadinessPolicy.Removed(b.Versions, b.Now, Closed).Select(f => new EmergencyFinding(b.Row.Id, b.Row.Revision, f.Criticality, false, true)))],
                    people == null ? null : [.. (list == null ? null : SafetyRecordEndpoints.Content(list).Muster)?.Duties.Select(Duty) ?? []],
                    [.. own.Where(d => d.Row.State == "PLANNED" && d.Content is { PlannedFrom: not null, PlannedTo: not null }).Select(d => new PlannedDrillFact(d.Row.Id, d.Row.Revision, DateOnly.FromDateTime(d.Content!.PlannedTo!.Value.UtcDateTime), Listed(d.Content.MusterList)))]);
            }).ToArray();
            return EmergencyReadinessPolicy.Checks(new(facts, rule?.Id, rule?.Revision, await Crew(db, a, vessel, drills, EmergencyReadinessPolicy.Departure(from, today), today, ct), lists.Length > Limit || rows.Length > Limit || asked.Length > Limit), from, to, today);
        }
        catch (Exception e) when (e is InvalidDataException or JsonException) { return EmergencyReadinessPolicy.Unreadable("EMERGENCY_SOURCE_UNAVAILABLE"); }
    }

    private static DateOnly Held(DrillContent?[] versions) => versions.Select(v => v?.EndedAt).Where(t => t != null).Select(t => DateOnly.FromDateTime(t!.Value.UtcDateTime)).DefaultIfEmpty(DateOnly.MinValue).Max();

    // The people on board on the day of sailing (a person is gone on the day "To", as in CrewEligibilityEvaluator), through the gate of the crew module, and their presence at reviewed drills of this ship in the month before that day.
    private static async Task<EmergencyCrewFact> Crew(PoseidonDbContext db, TrustedActor a, Guid vessel, (SafetyRecord Row, DrillContent? Content)[] drills, DateOnly day, DateOnly today, CancellationToken ct)
    {
        if (!CrewEligibilityEvaluator.CanEvaluate(a)) return new(null, "CREW_DRILL_ACCESS_REQUIRED", new Dictionary<string, Guid[]>());
        var crew = await db.CrewAssignments.AsNoTracking().Where(c => c.VesselId == vessel && (c.From == null || c.From <= day) && (c.To == null || c.To > day)).OrderBy(c => c.Id).Take(Limit + 1).Select(c => c.PersonId).ToArrayAsync(ct);
        if (crew.Length > Limit) return new(null, "CREW_DRILL_RECORD_LIMIT_EXCEEDED", new Dictionary<string, Guid[]>());
        var start = day.AddMonths(-1); var recent = drills.Where(d => d.Row.State == "REVIEWED" && d.Row.DrilledOn >= start && d.Row.DrilledOn <= today && EmergencyReadinessPolicy.CrewDrills.Contains(d.Row.Scenario)).ToArray();
        static Guid? Pin(DrillPerson p) => p.Attendance == "PRESENT" && DailyReferencePin.TryParse(p.Person, out var pin) ? pin.Id : null;
        var pins = recent.SelectMany(d => d.Content?.People ?? []).Select(Pin).Where(i => i != null).Select(i => i!.Value).Distinct().ToArray();
        var people = pins.Length == 0 ? [] : await db.CrewAssignments.AsNoTracking().Where(c => c.VesselId == vessel && pins.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.PersonId, ct);
        return new(crew, null, EmergencyReadinessPolicy.CrewDrills.ToDictionary(s => s, s => recent.Where(d => d.Row.Scenario == s).SelectMany(d => d.Content?.People ?? []).Select(Pin)
            .Where(i => i != null && people.ContainsKey(i.Value)).Select(i => people[i!.Value]).Distinct().ToArray()));
    }
}
