using Microsoft.EntityFrameworkCore;
using Poseidon.Persistence;

namespace Poseidon.Api;

// SEC-HARDEN-FILES (F07-01): the scheduled, attributed system job that FileReconciliation was written for. Upload attempts that
// stayed Pending/Receiving for SecureFiles:AbandonAfterHours are fenced to Abandoned (xmin, audited SaveChanges under the
// system actor below) and their spool and unaccepted provider bytes removed. Without it every rejected, interrupted or
// never-completed upload kept its bytes on the API volume forever. One tenant-scoped context per tenant; a bounded number of
// tenants and rows per run. Several API instances may run it at once: the xmin fence lets only one transition win.
internal sealed class FileReconciliationWorker(IConfiguration configuration, IHostEnvironment environment, SecureFileSettings settings, FileObjects objects,
    TimeProvider time, ILogger<FileReconciliationWorker> logger) : BackgroundService
{
    public const string ActorId = "system:file-reconciliation";
    internal const int TenantsPerRun = 64, BatchPerOwner = 100;
    // Removal of an already abandoned attempt is retried for this long, then left to the operator.
    internal static readonly TimeSpan RetryWindow = TimeSpan.FromDays(7);

    private PoseidonDbContext? Open(Guid tenant)
    {
        var connection = OperatorSecretReferences.Database(configuration, environment);
        return string.IsNullOrWhiteSpace(connection) ? null : new PoseidonDbContext(new DbContextOptionsBuilder<PoseidonDbContext>().UseNpgsql(connection).Options, tenant,
            new ActorContext(ActorId, "System", Guid.NewGuid().ToString("N"), Source: "FileReconciliation"), timeProvider: time);
    }

    internal static (DateTimeOffset Cutoff, DateTimeOffset RetrySince) Window(DateTimeOffset now, int abandonAfterHours)
    {
        var cutoff = now - TimeSpan.FromHours(abandonAfterHours);
        return (cutoff, cutoff - RetryWindow);
    }

    internal async Task<int> RunOnceAsync(CancellationToken ct)
    {
        if (!settings.Ready(environment)) return 0;
        var (cutoff, since) = Window(time.GetUtcNow(), settings.AbandonAfterHours);
        Guid[] tenants;
        await using (var scan = Open(Guid.Empty))
        {
            if (scan == null) return 0;
            // Tenant discovery only (ids); every change below goes through a context of that one tenant.
            tenants = await scan.FileStages.IgnoreQueryFilters().Where(x => (x.State == "Pending" || x.State == "Receiving" || x.State == "Abandoned" && x.CreatedAt >= since) && x.CreatedAt < cutoff).Select(x => x.TenantId)
                .Union(scan.HrContractFiles.IgnoreQueryFilters().Where(x => (x.State == "Pending" || x.State == "Receiving" || x.State == "Abandoned" && x.CreatedAt >= since) && x.CreatedAt < cutoff).Select(x => x.TenantId))
                .Union(scan.SafetyEventFiles.IgnoreQueryFilters().Where(x => (x.State == "Pending" || x.State == "Receiving" || x.State == "Abandoned" && x.CreatedAt >= since) && x.CreatedAt < cutoff).Select(x => x.TenantId))
                .Union(scan.RecordFiles.IgnoreQueryFilters().Where(x => (x.State == "Pending" || x.State == "Receiving" || x.State == "Abandoned" && x.CreatedAt >= since) && x.CreatedAt < cutoff).Select(x => x.TenantId))
                .Union(scan.PersonCredentialFiles.IgnoreQueryFilters().Where(x => (x.State == "Pending" || x.State == "Receiving" || x.State == "Abandoned" && x.CreatedAt >= since) && x.CreatedAt < cutoff).Select(x => x.TenantId))
                .Union(scan.CrewCredentialDraftFiles.IgnoreQueryFilters().Where(x => (x.State == "Pending" || x.State == "Receiving" || x.State == "Abandoned" && x.CreatedAt >= since) && x.CreatedAt < cutoff).Select(x => x.TenantId))
                .OrderBy(x => x).Take(TenantsPerRun).ToArrayAsync(ct);
        }
        var removed = 0;
        foreach (var tenant in tenants)
        {
            try
            {
                await using var db = Open(tenant); if (db == null) break;
                removed += await FileReconciliation.AbandonAsync(db, objects, cutoff, BatchPerOwner, ct, since);
            }
            catch (Exception e) when (!(e is OperationCanceledException && ct.IsCancellationRequested))
            { logger.LogWarning("File reconciliation of one tenant failed ({ExceptionType}).", e.GetType().Name); }
        }
        return removed;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // 0 = reconciliation runs elsewhere; the setting is re-read each round.
                var minutes = settings.ReconcileMinutes is > 0 and <= 1440 ? settings.ReconcileMinutes : 15;
                await Task.Delay(TimeSpan.FromMinutes(minutes), time, stoppingToken);
                if (settings.ReconcileMinutes > 0) await RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception e) { logger.LogWarning("File reconciliation is unavailable ({ExceptionType}).", e.GetType().Name); }
        }
    }
}
