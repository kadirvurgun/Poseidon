using Microsoft.EntityFrameworkCore;
using Poseidon.Persistence;

namespace Poseidon.Api;

// Called only by an explicit trusted operator job with an audited system context, never request binding
// (FileReconciliationWorker, SEC-HARDEN-FILES F07-01). Caller supplies policy cutoff and bounded batch, under an operator-owned tenant lease.
// retryAbandonedSince: an Abandoned attempt (its removal failed earlier) is retried only when created at or after this time, so
// old abandoned rows cannot fill every batch; open attempts are always handled first. Null retries every abandoned row (tests, tools).
public static class FileReconciliation
{
    public static async Task<int> AbandonAsync(PoseidonDbContext db, LocalFileObjects objects, DateTimeOffset cutoff, int batch, CancellationToken ct, DateTimeOffset? retryAbandonedSince = null)
        => await AbandonCoreAsync(db, (tenant, id, _) => { objects.Remove(tenant, id); return Task.CompletedTask; }, cutoff, batch, ct, reference => reference == null, retryAbandonedSince);

    public static Task<int> AbandonAsync(PoseidonDbContext db, FileObjects objects, DateTimeOffset cutoff, int batch, CancellationToken ct, DateTimeOffset? retryAbandonedSince = null)
        => AbandonCoreAsync(db, objects.RemoveAsync, cutoff, batch, ct, objects.Owns, retryAbandonedSince);

    private static async Task<int> AbandonCoreAsync(PoseidonDbContext db, Func<Guid, Guid, CancellationToken, Task> remove, DateTimeOffset cutoff, int batch, CancellationToken ct, Func<string?, bool> owns, DateTimeOffset? retryFrom)
    {
        if (batch is < 1 or > 100 || cutoff >= db.Clock.GetUtcNow() || db.IsAdministrativeImport || retryFrom > cutoff)
            throw new ArgumentException("Explicit tenant, bounded batch and elapsed policy cutoff required.");
        var since = retryFrom ?? DateTimeOffset.MinValue;
        int removed = 0;
        var stages = await db.FileStages.Where(x => (x.State == "Pending" || x.State == "Receiving" || x.State == "Abandoned" && x.CreatedAt >= since) && x.CreatedAt < cutoff)
            .OrderBy(x => x.State == "Abandoned" ? 1 : 0).ThenBy(x => x.CreatedAt).Take(batch).ToArrayAsync(ct);
        foreach (var stage in stages)
        {
            if (!owns(stage.StorageReference)) continue; // Historical provider context needs explicit operator recovery.
            if (await db.StoredFiles.AnyAsync(x => x.Id == stage.Id, ct)) continue;
            if (stage.State != "Abandoned") {
                stage.State = "Abandoned";
                try { await db.SaveChangesAsync(ct); }
                catch (DbUpdateConcurrencyException) { db.Entry(stage).State = EntityState.Detached; continue; }
            }
            // xmin transition fences a live finalizer before deletion. Accepted rows can never be Abandoned.
            // Busy handles/deletion failure leave an honest abandoned row and are retried by a later job.
            try { await remove(stage.TenantId, stage.Id, ct); removed++; }
            catch (IOException) { }
        }
        // The same fence for the company-scoped contract files, the evidence files of safety events (a withdrawn file keeps its
        // bytes until retention; only unaccepted attempts are removed), the scanned documents of HR person credentials and the
        // documents of crew self-service credential drafts.
        removed += await Owner(db, db.HrContractFiles, x => (x.State == "Pending" || x.State == "Receiving" || x.State == "Abandoned" && x.CreatedAt >= since) && x.CreatedAt < cutoff,
            x => x.State == "Abandoned" ? 1 : 0, x => x.CreatedAt, x => x.State, (x, s) => x.State = s, x => x.StorageReference, x => (x.TenantId, x.Id), remove, owns, batch, ct);
        removed += await Owner(db, db.SafetyEventFiles, x => (x.State == "Pending" || x.State == "Receiving" || x.State == "Abandoned" && x.CreatedAt >= since) && x.CreatedAt < cutoff,
            x => x.State == "Abandoned" ? 1 : 0, x => x.CreatedAt, x => x.State, (x, s) => x.State = s, x => x.StorageReference, x => (x.TenantId, x.Id), remove, owns, batch, ct);
        removed += await Owner(db, db.RecordFiles, x => (x.State == "Pending" || x.State == "Receiving" || x.State == "Abandoned" && x.CreatedAt >= since) && x.CreatedAt < cutoff,
            x => x.State == "Abandoned" ? 1 : 0, x => x.CreatedAt, x => x.State, (x, s) => x.State = s, x => x.StorageReference, x => (x.TenantId, x.Id), remove, owns, batch, ct);
        removed += await Owner(db, db.PersonCredentialFiles, x => (x.State == "Pending" || x.State == "Receiving" || x.State == "Abandoned" && x.CreatedAt >= since) && x.CreatedAt < cutoff,
            x => x.State == "Abandoned" ? 1 : 0, x => x.CreatedAt, x => x.State, (x, s) => x.State = s, x => x.StorageReference, x => (x.TenantId, x.Id), remove, owns, batch, ct);
        removed += await Owner(db, db.CrewCredentialDraftFiles, x => (x.State == "Pending" || x.State == "Receiving" || x.State == "Abandoned" && x.CreatedAt >= since) && x.CreatedAt < cutoff,
            x => x.State == "Abandoned" ? 1 : 0, x => x.CreatedAt, x => x.State, (x, s) => x.State = s, x => x.StorageReference, x => (x.TenantId, x.Id), remove, owns, batch, ct);
        return removed;
    }

    private static async Task<int> Owner<T>(PoseidonDbContext db, IQueryable<T> rows, System.Linq.Expressions.Expression<Func<T, bool>> stale,
        System.Linq.Expressions.Expression<Func<T, int>> abandonedLast, System.Linq.Expressions.Expression<Func<T, DateTimeOffset>> created,
        Func<T, string> state, Action<T, string> setState, Func<T, string?> reference, Func<T, (Guid Tenant, Guid Id)> key,
        Func<Guid, Guid, CancellationToken, Task> remove, Func<string?, bool> owns, int batch, CancellationToken ct) where T : class
    {
        var removed = 0;
        foreach (var file in (await rows.Where(stale).OrderBy(abandonedLast).ThenBy(created).Take(batch).ToArrayAsync(ct)).Where(x => owns(reference(x))))
        {
            if (state(file) != "Abandoned") {
                setState(file, "Abandoned");
                try { await db.SaveChangesAsync(ct); }
                catch (DbUpdateConcurrencyException) { db.Entry(file).State = EntityState.Detached; continue; }
            }
            var (tenant, id) = key(file);
            try { await remove(tenant, id, ct); removed++; }
            catch (IOException) { }
        }
        return removed;
    }
}
