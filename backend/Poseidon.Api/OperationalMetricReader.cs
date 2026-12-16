using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

internal sealed record MetricVessel(Guid Id, string Code, string Name, VesselKind Kind);
// Count == null: this vessel's source could not be decoded, or (Withheld) current access hides it. A vessel that is missing from the fact map
// has no record in the owning module (SOURCE_NOT_COLLECTED). Neither is ever a zero.
internal sealed record VesselMetricFact(long? Count, int Unknown, DateTimeOffset? Watermark, bool Withheld = false);

internal sealed record CertificateRow(VesselCertificateRevision Revision, CertificateCalendarDto Calendar);
// Hidden: at least one current certificate is not visible to the actor (existence only, never a hidden count).
internal sealed record VesselCertificateRows(CertificateRow[] Rows, bool Hidden);

internal sealed record OpenSafetyAction(Guid VesselId, Guid Id, Guid EventId, string EventNo, string Title, string Kind, DateOnly DueDate);

// SCREENS-REPORTS: one request-scoped reader behind the metric scalar, the executive dashboard and the standard
// reports, so a number and its source list can never use two formulas. The caller has already applied tenant,
// vessel grant and the metric's read permissions and runs it inside one REPEATABLE READ snapshot.
internal sealed class OperationalMetricReader(PoseidonDbContext db, TrustedActor actor, DateTimeOffset now, CancellationToken ct)
{
    // Per-vessel bound of content rows; above it the vessel source is unreadable, never a truncated count.
    internal const int MaxRowsPerVessel = 500;
    private readonly DateOnly today = DateOnly.FromDateTime(now.UtcDateTime);
    private Dictionary<Guid, VesselCertificateRows?>? certificates;
    private sealed class Stamp { public Guid VesselId { get; init; } public DateTimeOffset SavedAt { get; init; } }

    internal static MetricVessel[] Applicable(string metricId, IEnumerable<MetricVessel> vessels) =>
        vessels.Where(v => metricId != MetricRegistry.TugJobsOpen || v.Kind == VesselKind.Tug).ToArray();

    internal Task<Dictionary<Guid, VesselMetricFact>> Facts(string metricId, Guid[] vessels) => metricId switch
    {
        MetricRegistry.DefectsOpen => Defects(vessels),
        MetricRegistry.WorkOrdersOpen => WorkOrders(vessels),
        MetricRegistry.SparesLowStock => Spares(vessels),
        MetricRegistry.CertificatesExpired => Certificates(vessels, expired: true),
        MetricRegistry.CertificatesDue30 => Certificates(vessels, expired: false),
        MetricRegistry.SafetyEventsOpen => SafetyEvents(vessels),
        MetricRegistry.SafetyActionsOverdue => SafetyActions(vessels),
        MetricRegistry.TugJobsOpen => TugJobs(vessels),
        _ => throw new ArgumentOutOfRangeException(nameof(metricId))
    };

    internal static (MetricObservation Observation, DateTimeOffset? Watermark) Observe(IReadOnlyCollection<Guid> vessels, IReadOnlyDictionary<Guid, VesselMetricFact> facts)
    {
        var known = vessels.Where(facts.ContainsKey).Select(v => facts[v]).ToArray();
        var read = known.Where(f => f.Count != null).ToArray();
        return (new(vessels.Count, read.Length, read.Length == 0 ? null : read.Sum(f => f.Count!.Value), read.Sum(f => f.Unknown),
            UnreadableSources: known.Count(f => f.Count == null && !f.Withheld), NotCollectedSources: vessels.Count - known.Length), read.Max(f => f.Watermark));
    }

    private static Task<Dictionary<Guid, DateTimeOffset>> Present(IQueryable<Stamp> rows, CancellationToken ct) =>
        rows.GroupBy(x => x.VesselId).Select(g => new { g.Key, At = g.Max(x => x.SavedAt) }).ToDictionaryAsync(x => x.Key, x => x.At, ct);
    private static Task<Dictionary<Guid, int>> Counts(IQueryable<Guid> vessels, CancellationToken ct) =>
        vessels.GroupBy(v => v).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
    private static Dictionary<Guid, VesselMetricFact> Merge(Dictionary<Guid, DateTimeOffset> present, Dictionary<Guid, int> counts) =>
        present.ToDictionary(p => p.Key, p => new VesselMetricFact(counts.GetValueOrDefault(p.Key), 0, p.Value));

    // Open = not closed by a recorded human closure of the CURRENT declared revision (same rule as the PMS command center).
    private async Task<Dictionary<Guid, VesselMetricFact>> Defects(Guid[] ids)
    {
        var all = db.Defects.AsNoTracking().Kept(db).Where(d => ids.Contains(d.VesselId));
        var open = all.Where(d => !(db.DefectLifecycles.Any(l => l.VesselId == d.VesselId && l.DefectId == d.Id && l.Stage == DefectLifecyclePolicy.Closed) &&
            db.DefectLifecycleRecords.Any(r => r.VesselId == d.VesselId && r.DefectId == d.Id && r.Kind == "CLOSE" && r.DefectRevision == d.Revision)));
        return Merge(await Present(all.Select(d => new Stamp { VesselId = d.VesselId, SavedAt = d.SavedAt }), ct), await Counts(open.Select(d => d.VesselId), ct));
    }

    // A never-released work order has no execution: it is a plan, not an open job.
    private async Task<Dictionary<Guid, VesselMetricFact>> WorkOrders(Guid[] ids) =>
        Merge(await Present(db.WorkOrders.AsNoTracking().Kept(db).Where(w => ids.Contains(w.VesselId)).Select(w => new Stamp { VesselId = w.VesselId, SavedAt = w.SavedAt }), ct),
            await Counts(db.WorkOrderExecutions.AsNoTracking().Where(x => ids.Contains(x.VesselId) && x.State != "CLOSED").Select(x => x.VesselId), ct));

    private async Task<Dictionary<Guid, VesselMetricFact>> Spares(Guid[] ids)
    {
        var result = new Dictionary<Guid, VesselMetricFact>();
        foreach (var vessel in await db.CriticalSpares.AsNoTracking().Where(s => ids.Contains(s.VesselId)).Select(s => s.VesselId).Distinct().ToArrayAsync(ct))
        {
            var rows = await CriticalSpareEndpoints.CurrentRevisions(db, vessel).OrderBy(r => r.SpareId).Take(MaxRowsPerVessel + 1).ToArrayAsync(ct);
            if (rows.Length > MaxRowsPerVessel) { result[vessel] = new(null, 0, null); continue; }
            try
            {
                var consumption = await CriticalSpareEndpoints.Consumption(db, vessel, ct);
                var ledger = await SpareLedger.Read(db, vessel, ct);
                var states = rows.Select(r => SpareLedger.Project(CriticalSpareEndpoints.Content(r),
                    consumption == null ? null : consumption.GetValueOrDefault(r.SpareId) ?? [], ledger.GetValueOrDefault(r.SpareId)).State).ToArray();
                result[vessel] = new(states.Count(s => s == "LOW_STOCK"), states.Count(s => s is not ("LOW_STOCK" or "ABOVE_MINIMUM")), rows.Max(r => (DateTimeOffset?)r.SavedAt));
            }
            catch (Exception e) when (e is InvalidDataException or JsonException) { result[vessel] = new(null, 0, null); }
        }
        return result;
    }

    // Current, not superseded vessel certificates through the owning visibility projection. null = unreadable source.
    internal async Task<Dictionary<Guid, VesselCertificateRows?>> CertificateRows(Guid[] ids)
    {
        if (certificates != null) return certificates;
        var result = new Dictionary<Guid, VesselCertificateRows?>();
        var heads = await Counts(db.VesselCertificates.AsNoTracking().Where(c => ids.Contains(c.VesselId)).Select(c => c.VesselId), ct);
        foreach (var (vessel, total) in heads)
        {
            if (total > MaxRowsPerVessel) { result[vessel] = null; continue; }
            var rows = await CertificateReader.Visible(db, actor, vessel).OrderBy(r => r.CertificateId).ToArrayAsync(ct);
            var superseded = (await db.CertificateSupersessions.AsNoTracking().Where(s => s.VesselId == vessel).Select(s => s.CertificateId).ToArrayAsync(ct)).ToHashSet();
            try
            {
                result[vessel] = new(rows.Where(r => !superseded.Contains(r.CertificateId)).Select(r => {
                    var content = CertificateReader.Content(r);
                    return new CertificateRow(r, VesselCertificatePolicy.Calendar(content.Metadata.Declaration, today, content.SurveyWindowStart, content.SurveyWindowEnd));
                }).ToArray(), rows.Length < total);
            }
            catch (Exception e) when (e is InvalidDataException or JsonException) { result[vessel] = null; }
        }
        return certificates = result;
    }

    private async Task<Dictionary<Guid, VesselMetricFact>> Certificates(Guid[] ids, bool expired) =>
        (await CertificateRows(ids)).ToDictionary(x => x.Key, x => x.Value is not { } source ? new VesselMetricFact(null, 0, null)
            : source.Rows.Length == 0 && source.Hidden ? new VesselMetricFact(null, 0, null, Withheld: true)
            : new VesselMetricFact(source.Rows.Count(r => r.Calendar.State != "REVIEW_REQUIRED" &&
                (expired ? r.Calendar.DaysToDeclaredExpiry < 0 : r.Calendar.DaysToDeclaredExpiry is >= 0 and < 30)),
                source.Rows.Count(r => r.Calendar.State == "REVIEW_REQUIRED") + (source.Hidden ? 1 : 0),
                source.Rows.Max(r => (DateTimeOffset?)r.Revision.SavedAt)));

    // Drafts and withdrawn drafts belong to their reporter only and are never counted.
    internal IQueryable<SafetyEvent> VisibleEvents(Guid[] ids) => db.SafetyEvents.AsNoTracking()
        .Where(e => ids.Contains(e.VesselId) && e.State != SafetyEventPolicy.Draft && e.State != SafetyEventPolicy.Withdrawn);
    private Task<Dictionary<Guid, DateTimeOffset>> EventStamps(Guid[] ids) =>
        Present(VisibleEvents(ids).Select(e => new Stamp { VesselId = e.VesselId, SavedAt = e.SavedAt }), ct);
    private async Task<Dictionary<Guid, VesselMetricFact>> SafetyEvents(Guid[] ids) =>
        Merge(await EventStamps(ids), await Counts(VisibleEvents(ids).Where(e => e.State != SafetyEventPolicy.Closed).Select(e => e.VesselId), ct));
    private IQueryable<SafetyAction> VisibleActions(Guid[] ids)
    {
        var events = VisibleEvents(ids);
        return db.SafetyActions.AsNoTracking().Where(a => ids.Contains(a.VesselId) && events.Any(e => e.VesselId == a.VesselId && e.Id == a.EventId));
    }
    // STD-05 rows: open (not yet completed) actions with their event number; no owner or reporter identity.
    internal Task<OpenSafetyAction[]> OpenActions(Guid[] ids, DateOnly? from, DateOnly? to, int take)
    {
        var events = VisibleEvents(ids);
        return VisibleActions(ids).Where(a => a.State == "OPEN" && (from == null || a.DueDate >= from) && (to == null || a.DueDate <= to))
            .Join(events, a => new { a.VesselId, Id = a.EventId }, e => new { e.VesselId, e.Id }, (a, e) => new { a, e.EventNo })
            .OrderBy(x => x.a.DueDate).ThenBy(x => x.a.Id).Take(take)
            .Select(x => new OpenSafetyAction(x.a.VesselId, x.a.Id, x.a.EventId, x.EventNo, x.a.Title, x.a.Kind, x.a.DueDate)).ToArrayAsync(ct);
    }
    private async Task<Dictionary<Guid, VesselMetricFact>> SafetyActions(Guid[] ids) =>
        Merge(await EventStamps(ids), await Counts(VisibleActions(ids).Where(a => a.State == "OPEN" && a.DueDate < today).Select(a => a.VesselId), ct));

    internal IQueryable<TugJob> OpenTugJobs(Guid[] ids) => db.TugJobs.AsNoTracking().Where(j => ids.Contains(j.VesselId) &&
        j.Status == TugJobLifecycle.Submitted && (!db.TowageExecutions.Any(x => x.VesselId == j.VesselId && x.JobId == j.Id) ||
        db.TowageExecutions.Any(x => x.VesselId == j.VesselId && x.JobId == j.Id && x.State != TowageExecutionPolicy.Completed && x.State != TowageExecutionPolicy.Aborted)));
    private async Task<Dictionary<Guid, VesselMetricFact>> TugJobs(Guid[] ids) =>
        Merge(await Present(db.TugJobs.AsNoTracking().Where(j => ids.Contains(j.VesselId)).Select(j => new Stamp { VesselId = j.VesselId, SavedAt = j.SavedAt }), ct),
            await Counts(OpenTugJobs(ids).Select(j => j.VesselId), ct));
}
