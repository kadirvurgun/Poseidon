using System.Collections.Frozen;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// B1 (MD-01, docs/analysis/product-ux-gap-20261211.md §2.2): a retired vessel keeps its records readable, but no NEW operational
// record is opened on it. The audited SaveChanges path is the one place every create passes (web command, offline replay, import),
// so the refusal lives here instead of in each endpoint. Only the ROOT row of an operational record is checked, and only when it
// is Added: revisions, events, decisions, closures and every Modified row of an existing record stay allowed, so open work can be
// closed out after a sale. The API maps the exception to 409 vessel_retired (Startup).
public sealed class VesselRetiredException(Guid vesselId) : Exception(VesselRegistryPolicy.RetiredRefusal)
{
    public Guid VesselId { get; } = vesselId;
}

public static class RetiredVesselGuard
{
    // The operational record roots that carry a VesselId and are created by a user command. Child rows are not listed on purpose.
    // Incident reporting is deliberately NOT guarded (coordinator decision 13.12.2026): a safety event or cyber incident that
    // happened while the vessel was operated may be reported after the sale, and ISM Code 9 reporting must never be blocked by
    // an administrative vessel status. SafetyEvent and CyberIncident therefore stay open on a retired vessel.
    public static IReadOnlySet<Type> GuardedRoots { get; } = new[]
    {
        typeof(WorkPermit), typeof(RiskAssessment), typeof(Defect), typeof(WorkOrder),
        typeof(MaintenanceJob), typeof(MaintenancePlan), typeof(CrewAssignment), typeof(DailyOperation), typeof(TugDailyLog),
        typeof(TugJob), typeof(Downtime), typeof(Voyage), typeof(WatchHandover), typeof(CargoCase),
        // RAD-005: a vessel's digital inventory entry (a company entry has no vessel and is never refused here).
        typeof(CyberAsset),
        // NP-12: nothing new is asked for and no new location is opened for a retired vessel (a shore location has no vessel).
        typeof(PurchaseRequisition), typeof(StockLocation),
    }.ToFrozenSet();

    // The vessels on which this unit of work opens a new guarded record.
    public static Guid[] NewRecordVessels(IEnumerable<EntityEntry> changes) =>
        [.. changes.Where(e => e.State == EntityState.Added && GuardedRoots.Contains(e.Entity.GetType()))
            .Select(e => e.Property("VesselId").CurrentValue).OfType<Guid>().Distinct()];

    // The first vessel that refuses new records, given each vessel's status (null: unknown here, so not refused by this guard;
    // an unknown or foreign vessel is answered by the endpoint's own scope check and the foreign key).
    public static Guid? FirstRefused(IEnumerable<Guid> vessels, IReadOnlyDictionary<Guid, string> statuses) =>
        vessels.Where(v => statuses.TryGetValue(v, out var status) && !VesselRegistryPolicy.AcceptsNewRecords(status))
            .Select(v => (Guid?)v).FirstOrDefault();

    internal static async ValueTask Guard(PoseidonDbContext db, IReadOnlyList<EntityEntry> changes, bool asynchronous, CancellationToken ct)
    {
        var vessels = NewRecordVessels(changes);
        if (vessels.Length == 0) return;
        // A vessel tracked in this unit of work is authoritative (its status may change in the same save); others are read.
        var statuses = db.ChangeTracker.Entries<Vessel>().Where(e => vessels.Contains(e.Entity.Id))
            .ToDictionary(e => e.Entity.Id, e => e.Entity.Status);
        var unread = vessels.Where(v => !statuses.ContainsKey(v)).ToArray();
        if (unread.Length > 0)
        {
            var query = db.Vessels.AsNoTracking().Where(v => unread.Contains(v.Id)).Select(v => new { v.Id, v.Status });
            foreach (var row in asynchronous ? await query.ToArrayAsync(ct) : query.ToArray()) statuses[row.Id] = row.Status;
        }
        if (FirstRefused(vessels, statuses) is { } refused) throw new VesselRetiredException(refused);
    }

    /// <summary>The seed with only the vessels that may take new records (missing from the database counts as new, so Active).</summary>
    public static async Task<Seeding.SeedData> WithoutRetiredVesselsAsync(PoseidonDbContext db, Seeding.SeedData seed, CancellationToken ct)
    {
        var ids = seed.Vessels.Select(v => v.Id).ToArray();
        var retired = await db.Vessels.AsNoTracking().Where(v => ids.Contains(v.Id) && v.Status != VesselRegistryPolicy.Active).Select(v => v.Id).ToArrayAsync(ct);
        return retired.Length == 0 ? seed : seed with { Vessels = [.. seed.Vessels.Where(v => !retired.Contains(v.Id))] };
    }
}
