using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// UX-OPS-REMOVE: one immutable row per cancelled operational record. The record itself and its revisions are not changed; this row says
// who cancelled which revision of it, when and why. It is final: a record is cancelled once and is never reopened.
public sealed class RecordCancellation : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public string Module { get; set; } = "";
    public Guid RecordId { get; set; }
    public long RecordRevision { get; set; }
    public long RecordVersion { get; set; }
    public string Reason { get; set; } = "";
    public Guid ActorId { get; set; }
    public DateTimeOffset CancelledAt { get; set; }
}

public sealed class RecordCancelledException(string module, Guid recordId) : Exception(RecordCancellationPolicy.Already)
{
    public string Module { get; } = module;
    public Guid RecordId { get; } = recordId;
}

public static class RecordCancellationStorage
{
    internal static void Configure(ModelBuilder model) => model.Entity<RecordCancellation>(b => {
        b.ToTable("RecordCancellations", "operations", t => t.HasCheckConstraint("CK_RecordCancellation_Values",
            "\"Module\" IN (" + string.Join(',', RecordCancellationPolicy.Modules.Select(m => "'" + m + "'")) + ") AND \"RecordRevision\">0 AND \"RecordVersion\">0 AND length(btrim(\"Reason\"))>=3"));
        b.HasKey(x => new { x.TenantId, x.Module, x.RecordId });
        b.HasIndex(x => new { x.TenantId, x.VesselId, x.Module });
        b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Module).HasMaxLength(16); b.Property(x => x.Reason).HasMaxLength(RecordCancellationPolicy.MaxReason);
    });

    // Every step on a record writes one of these rows, whichever way it came (form, offline replay, review, lifecycle, release).
    private static (string Module, Guid Record)? Step(object entity) => entity switch {
        WorkOrderRevision r => (RecordCancellationPolicy.WorkOrder, r.WorkOrderId), WorkOrderExecution r => (RecordCancellationPolicy.WorkOrder, r.WorkOrderId),
        DefectRevision r => (RecordCancellationPolicy.Defect, r.DefectId), DefectLifecycle r => (RecordCancellationPolicy.Defect, r.DefectId),
        DailyOperationRevision r => (r.Kind, r.RecordId), DailyReviewEvent r => (r.Kind, r.RecordId), DailyEngineReferenceEvent r => (r.Kind, r.RecordId),
        WatchHandoverRevision r => (RecordCancellationPolicy.WatchHandover, r.HandoverId), ShipOperationRevision r => (r.Kind, r.RecordId),
        DowntimeRevision r => (RecordCancellationPolicy.Downtime, r.DowntimeId), _ => null };

    internal static async ValueTask Guard(PoseidonDbContext db, IReadOnlyList<EntityEntry> changes, bool asynchronous, CancellationToken ct)
    {
        if (changes.Any(e => e.Entity is RecordCancellation && e.State != EntityState.Added)) throw new InvalidOperationException("A record cancellation is immutable.");
        var steps = changes.Where(e => e.State == EntityState.Added).Select(e => Step(e.Entity)).OfType<(string Module, Guid Record)>().Distinct().ToArray();
        if (steps.Length == 0 || db.IsAdministrativeImport) return;
        var ids = steps.Select(s => s.Record).Distinct().ToArray();
        var query = db.RecordCancellations.AsNoTracking().Where(c => ids.Contains(c.RecordId)).Select(c => new { c.Module, c.RecordId });
        foreach (var c in asynchronous ? await query.ToArrayAsync(ct) : query.ToArray())
            if (steps.Contains((c.Module, c.RecordId))) throw new RecordCancelledException(c.Module, c.RecordId);
    }

    // The records that count: a cancelled one is out of open work, dashboards, ledgers and the choice of a new link. Its own page and the list of its module still show it.
    public static IQueryable<WorkOrder> Kept(this IQueryable<WorkOrder> rows, PoseidonDbContext db) => rows.Where(r => !db.RecordCancellations.Any(c => c.Module == RecordCancellationPolicy.WorkOrder && c.RecordId == r.Id));
    public static IQueryable<Defect> Kept(this IQueryable<Defect> rows, PoseidonDbContext db) => rows.Where(r => !db.RecordCancellations.Any(c => c.Module == RecordCancellationPolicy.Defect && c.RecordId == r.Id));
    public static IQueryable<DailyOperation> Kept(this IQueryable<DailyOperation> rows, PoseidonDbContext db) => rows.Where(r => !db.RecordCancellations.Any(c => c.Module == r.Kind && c.RecordId == r.Id));
    public static IQueryable<WatchHandover> Kept(this IQueryable<WatchHandover> rows, PoseidonDbContext db) => rows.Where(r => !db.RecordCancellations.Any(c => c.Module == RecordCancellationPolicy.WatchHandover && c.RecordId == r.Id));
    public static IQueryable<ShipOperation> Kept(this IQueryable<ShipOperation> rows, PoseidonDbContext db) => rows.Where(r => !db.RecordCancellations.Any(c => c.Module == r.Kind && c.RecordId == r.Id));
    public static IQueryable<Downtime> Kept(this IQueryable<Downtime> rows, PoseidonDbContext db) => rows.Where(r => !db.RecordCancellations.Any(c => c.Module == RecordCancellationPolicy.Downtime && c.RecordId == r.Id));

    /// <summary>The cancelled records of one module, for a filter on its list.</summary>
    public static IQueryable<Guid> CancelledIds(this PoseidonDbContext db, string module) => db.RecordCancellations.AsNoTracking().Where(c => c.Module == module).Select(c => c.RecordId);
}
