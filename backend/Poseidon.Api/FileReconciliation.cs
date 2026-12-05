using Microsoft.EntityFrameworkCore;
using Poseidon.Persistence;

namespace Poseidon.Api;

// Called only by an explicit trusted operator job with an audited system context, never request binding.
// Caller supplies policy cutoff and bounded batch, under an operator-owned tenant lease.
public static class FileReconciliation
{
    public static async Task<int> AbandonAsync(PoseidonDbContext db, LocalFileObjects objects, DateTimeOffset cutoff, int batch, CancellationToken ct)
        => await AbandonCoreAsync(db, (tenant, id, _) => { objects.Remove(tenant, id); return Task.CompletedTask; }, cutoff, batch, ct, reference => reference == null);

    public static Task<int> AbandonAsync(PoseidonDbContext db, FileObjects objects, DateTimeOffset cutoff, int batch, CancellationToken ct)
        => AbandonCoreAsync(db, objects.RemoveAsync, cutoff, batch, ct, objects.Owns);

    private static async Task<int> AbandonCoreAsync(PoseidonDbContext db, Func<Guid, Guid, CancellationToken, Task> remove, DateTimeOffset cutoff, int batch, CancellationToken ct, Func<string?, bool> owns)
    {
        if (batch is < 1 or > 100 || cutoff >= db.Clock.GetUtcNow() || db.IsAdministrativeImport)
            throw new ArgumentException("Explicit tenant, bounded batch and elapsed policy cutoff required.");
        var stages = await db.FileStages.Where(x => (x.State == "Pending" || x.State == "Receiving" || x.State == "Abandoned") && x.CreatedAt < cutoff)
            .OrderBy(x => x.CreatedAt).Take(batch).ToArrayAsync(ct);
        int removed = 0;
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
        // The same fence for the company-scoped contract files.
        var files = await db.HrContractFiles.Where(x => (x.State == "Pending" || x.State == "Receiving" || x.State == "Abandoned") && x.CreatedAt < cutoff)
            .OrderBy(x => x.CreatedAt).Take(batch).ToArrayAsync(ct);
        foreach (var file in files.Where(x => owns(x.StorageReference)))
        {
            if (file.State != "Abandoned") {
                file.State = "Abandoned";
                try { await db.SaveChangesAsync(ct); }
                catch (DbUpdateConcurrencyException) { db.Entry(file).State = EntityState.Detached; continue; }
            }
            try { await remove(file.TenantId, file.Id, ct); removed++; }
            catch (IOException) { }
        }
        // And for the evidence files of safety events. A withdrawn file keeps its bytes until retention; only unaccepted attempts are removed.
        var evidence = await db.SafetyEventFiles.Where(x => (x.State == "Pending" || x.State == "Receiving" || x.State == "Abandoned") && x.CreatedAt < cutoff)
            .OrderBy(x => x.CreatedAt).Take(batch).ToArrayAsync(ct);
        foreach (var file in evidence.Where(x => owns(x.StorageReference)))
        {
            if (file.State != "Abandoned") {
                file.State = "Abandoned";
                try { await db.SaveChangesAsync(ct); }
                catch (DbUpdateConcurrencyException) { db.Entry(file).State = EntityState.Detached; continue; }
            }
            try { await remove(file.TenantId, file.Id, ct); removed++; }
            catch (IOException) { }
        }
        return removed;
    }
}
