using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// NP-10 operator settings. On unless the operator stops it; PollSeconds is how often the server looks for due schedules and queued e-mails.
public sealed class ReportScheduleSettings
{
    public bool Enabled { get; set; } = true;
    public int PollSeconds { get; set; } = 300;
    internal ReportScheduleSettings Validated() => PollSeconds is >= 30 and <= 86400 ? this : throw new InvalidOperationException("ReportSchedules:PollSeconds is outside 30-86400.");
}

public sealed record ReportScheduleRunResult(int Produced, int Sent, int Failed, int Errored);

// NP-10 (55.01 scheduled reports, v6 scheduled-reports): produces the due runs of active schedules on the server's clock and sends the e-mail of
// e-mailed schedules. Each tenant is read and written in its own tenant-bound context of the named system actor (audited SaveChanges); the only
// cross-tenant read is the list of tenant ids with work. A run is evaluated with the owner's CURRENT rights (NoticePeople, as ActorResolver applies
// them): an owner without a current account gets a REFUSED run (owner_unavailable) and no data. The unique (schedule, due time) index and the xmin
// of the schedule make a restart, a second instance or the owner's own "produce due" request harmless. It decides nothing about a record.
public sealed class ReportScheduleWorker(IConfiguration configuration, IHostEnvironment environment, IServiceScopeFactory scopes, ReportScheduleSettings options, FederationSettings people,
    IIdentityMailTransport transport, InvitationDeliverySettings mail, TimeProvider time, ILogger<ReportScheduleWorker> logger) : BackgroundService
{
    public const string ActorId = "system:report-schedules";
    internal const int TenantsPerRun = 64, SchedulesPerTenant = 20, DeliveriesPerTenant = 20;
    internal static readonly TimeSpan Lease = TimeSpan.FromMinutes(2);
    private readonly SemaphoreSlim gate = new(1, 1);
    private Guid cursor = Guid.Empty;

    private PoseidonDbContext? Open(Guid tenant)
    {
        var connection = OperatorSecretReferences.Database(configuration, environment);
        return string.IsNullOrWhiteSpace(connection) ? null : new PoseidonDbContext(new DbContextOptionsBuilder<PoseidonDbContext>().UseNpgsql(connection).Options, tenant,
            new ActorContext(ActorId, "System", Guid.NewGuid().ToString("N"), Source: "ReportSchedules"), timeProvider: time);
    }
    private static bool Isolated(Exception e, CancellationToken ct) => !(e is OperationCanceledException && ct.IsCancellationRequested);

    public async Task<ReportScheduleRunResult> RunOnceAsync(CancellationToken ct)
    {
        if (!await gate.WaitAsync(0, ct)) return new(0, 0, 0, 0);
        try
        {
            var now = time.GetUtcNow(); Guid[] due;
            await using (var scan = Open(Guid.Empty))
            {
                if (scan == null) return new(0, 0, 0, 0);
                due = await scan.ReportSchedules.IgnoreQueryFilters().AsNoTracking().Where(s => s.Active && s.NextRunAt <= now && (s.RetryAt == null || s.RetryAt <= now)).Select(s => s.TenantId)
                    .Union(scan.ReportRunDeliveries.IgnoreQueryFilters().AsNoTracking().Where(d => d.State == ReportDesignPolicy.DeliveryPending && d.NextAttemptAt <= now).Select(d => d.TenantId))
                    .ToArrayAsync(ct);
            }
            // Round-robin from the tenant after the last one handled, so no tenant waits behind lower ids.
            var tenants = due.Order().Where(t => t.CompareTo(cursor) > 0).Concat(due.Order().Where(t => t.CompareTo(cursor) <= 0)).Take(TenantsPerRun).ToArray();
            if (tenants.Length > 0) cursor = tenants[^1];
            int produced = 0, sent = 0, failed = 0, errored = 0;
            foreach (var tenant in tenants)
            {
                try
                {
                    var p = await ProduceTenantAsync(tenant, ct); produced += p.Produced; errored += p.Errored;
                    var d = await DeliverTenantAsync(tenant, ct); sent += d.Sent; failed += d.Failed; errored += d.Errored;
                }
                catch (Exception e) when (Isolated(e, ct)) { errored++; logger.LogWarning("Scheduled reports of one tenant could not be processed ({ExceptionType}).", e.GetType().Name); }
            }
            if (produced + sent + failed > 0) logger.LogInformation("Scheduled reports: {Produced} produced, {Sent} e-mailed, {Failed} e-mails failed.", produced, sent, failed);
            return new(produced, sent, failed, errored);
        }
        finally { gate.Release(); }
    }

    internal async Task<ReportScheduleRunResult> ProduceTenantAsync(Guid tenant, CancellationToken ct)
    {
        await using var db = Open(tenant); if (db == null) return new(0, 0, 0, 0);
        var now = time.GetUtcNow();
        var ids = await db.ReportSchedules.AsNoTracking().Where(s => s.Active && s.NextRunAt <= now && (s.RetryAt == null || s.RetryAt <= now)).OrderBy(s => s.NextRunAt).ThenBy(s => s.Id).Select(s => s.Id).Take(SchedulesPerTenant).ToArrayAsync(ct);
        if (ids.Length == 0) return new(0, 0, 0, 0);
        // The owner as the server knows them now; a stored right is never used.
        var owners = (await NoticePeople.Load(people, db, ct)).ToDictionary(p => p.Actor.Id);
        using var scope = scopes.CreateScope();
        var h = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        var email = ReportDesignEndpoints.EmailConfigured(scope.ServiceProvider);
        int produced = 0, errored = 0;
        foreach (var id in ids)
        {
            ct.ThrowIfCancellationRequested();
            db.ChangeTracker.Clear();
            try
            {
                Guid owner;
                // One snapshot for the evaluation and its write; the schedule's xmin and the unique occurrence index refuse a second producer.
                await using (var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct))
                {
                    var s = await db.ReportSchedules.SingleOrDefaultAsync(x => x.Id == id, ct);
                    if (s == null || !s.Active || s.NextRunAt > now || s.RetryAt > now) continue;
                    owner = s.OwnerId;
                    var run = await ReportDesignEndpoints.ProduceOccurrence(h, db, owners.GetValueOrDefault(s.OwnerId)?.Actor, s, now, email, ct);
                    await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
                    if (run != null) produced++;
                }
                db.ChangeTracker.Clear();
                await ReportDesignEndpoints.Retain(db, owner, ct);
            }
            // Another instance or the owner produced the same occurrence first: the next check sees the moved schedule.
            catch (Exception e) when (PostgresFailure.IsWriteConflict(e)) { db.ChangeTracker.Clear(); }
            catch (Exception e) when (Isolated(e, ct))
            {
                db.ChangeTracker.Clear(); errored++; logger.LogWarning("Report schedule {ScheduleId} could not be produced ({ExceptionType}).", id, e.GetType().Name);
                await RecordFailureAsync(db, id, ct);
            }
        }
        return new(produced, 0, 0, errored);
    }

    // QA NP-10 (low finding 1): a schedule whose evaluation keeps failing is not retried on every poll. Each error waits longer (ReportDesignPolicy.Backoff)
    // and after N errors or refusals in a row (company rule, default 5) the schedule pauses as repeated_failures. Audited as the system actor.
    internal async Task RecordFailureAsync(PoseidonDbContext db, Guid id, CancellationToken ct)
    {
        try
        {
            db.ChangeTracker.Clear();
            var now = time.GetUtcNow();
            var s = await db.ReportSchedules.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (s == null || !s.Active) return;
            var (failures, retry, stop) = ReportDesignPolicy.AfterFailure(s.ConsecutiveFailures, await ReportDesignEndpoints.FailuresBeforePause(db, ct), now);
            s.ConsecutiveFailures = failures; s.RetryAt = retry; s.Revision++; s.SavedAt = now;
            if (stop) ReportDesignEndpoints.Pause(s, ReportDesignPolicy.PausedRepeatedFailures, now);
            await db.SaveChangesAsync(ct);
            if (stop) logger.LogInformation("Report schedule {ScheduleId} is paused ({Reason}).", id, ReportDesignPolicy.PausedRepeatedFailures);
        }
        // Another producer changed the schedule meanwhile: the next check sees it again.
        catch (Exception e) when (e is DbUpdateConcurrencyException || PostgresFailure.IsWriteConflict(e)) { db.ChangeTracker.Clear(); }
        catch (Exception e) when (Isolated(e, ct)) { db.ChangeTracker.Clear(); logger.LogWarning("The failure of report schedule {ScheduleId} could not be recorded ({ExceptionType}).", id, e.GetType().Name); }
    }

    internal async Task<ReportScheduleRunResult> DeliverTenantAsync(Guid tenant, CancellationToken ct)
    {
        await using var db = Open(tenant); if (db == null) return new(0, 0, 0, 0);
        var now = time.GetUtcNow();
        var ids = await db.ReportRunDeliveries.AsNoTracking().Where(d => d.State == ReportDesignPolicy.DeliveryPending && d.NextAttemptAt <= now).OrderBy(d => d.NextAttemptAt).ThenBy(d => d.Id)
            .Select(d => d.Id).Take(DeliveriesPerTenant).ToArrayAsync(ct);
        int sent = 0, failed = 0, errored = 0;
        foreach (var id in ids)
        {
            try
            {
                switch (await DeliverAsync(db, id, ct))
                {
                    case ReportDesignPolicy.DeliverySent: sent++; break;
                    case ReportDesignPolicy.DeliveryFailed: failed++; break;
                }
            }
            catch (Exception e) when (Isolated(e, ct)) { db.ChangeTracker.Clear(); errored++; logger.LogWarning("Report delivery {DeliveryId} could not be processed ({ExceptionType}).", id, e.GetType().Name); }
        }
        return new(0, sent, failed, errored);
    }

    private bool EmailConfigured => transport.Configured && Uri.TryCreate(mail.PublicBaseUrl, UriKind.Absolute, out _);

    // One delivery: claim (attempt + lease through xmin), send outside any transaction, record the closed outcome. Returns the new state or null.
    internal async Task<string?> DeliverAsync(PoseidonDbContext db, Guid id, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var now = time.GetUtcNow();
        var row = await db.ReportRunDeliveries.SingleOrDefaultAsync(d => d.Id == id, ct);
        if (row == null || row.State != ReportDesignPolicy.DeliveryPending || row.NextAttemptAt > now) return null;
        if (!EmailConfigured) return await Finish(db, row, ReportDesignPolicy.DeliveryNotConfigured, null, now, ct);
        if (row.Attempts >= ReportDesignPolicy.MaxDeliveryAttempts) return await Finish(db, row, ReportDesignPolicy.DeliveryFailed, ReportDesignPolicy.Exhausted, now, ct);
        // Only the owner's own verified address, read now: an address that was changed or unverified since the schedule was saved is not used.
        if (await ReportDesignEndpoints.OwnerAddress(db, row.OwnerId, ct) is not { } address) return await Finish(db, row, ReportDesignPolicy.DeliveryFailed, ReportDesignPolicy.AddressUnavailable, now, ct);
        var run = await db.ReportRuns.AsNoTracking().Where(r => r.Id == row.RunId).Select(r => new { r.DefinitionId, r.ProducedAt, r.State, r.FailureCode, r.RowCount }).SingleAsync(ct);
        var name = await db.ReportDefinitions.AsNoTracking().Where(d => d.Id == run.DefinitionId && d.OwnerId == row.OwnerId).Select(d => d.Name).SingleOrDefaultAsync(ct);
        var language = await db.AccountProfiles.AsNoTracking().Where(p => p.AccountId == row.OwnerId).Select(p => p.Language).SingleOrDefaultAsync(ct);
        row.Attempts++; row.NextAttemptAt = now + Lease; row.Revision++;
        try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return null; }
        IdentityMailOutcome outcome;
        try { outcome = await transport.SendAsync(ReportMail.Compose(address, language, name, run.ProducedAt, run.State, run.FailureCode, run.RowCount, mail.PublicBaseUrl!), ct); }
        catch (Exception e) when (!ct.IsCancellationRequested) { outcome = IdentityMailOutcome.TransientFailure; logger.LogWarning("Report e-mail transport fault ({ExceptionType}).", e.GetType().Name); }
        now = time.GetUtcNow();
        switch (outcome)
        {
            case IdentityMailOutcome.Accepted: return await Finish(db, row, ReportDesignPolicy.DeliverySent, null, now, ct);
            case IdentityMailOutcome.NotConfigured: return await Finish(db, row, ReportDesignPolicy.DeliveryNotConfigured, null, now, ct);
            case IdentityMailOutcome.PermanentFailure: return await Finish(db, row, ReportDesignPolicy.DeliveryFailed, ReportDesignPolicy.Rejected, now, ct);
        }
        if (row.Attempts >= ReportDesignPolicy.MaxDeliveryAttempts) return await Finish(db, row, ReportDesignPolicy.DeliveryFailed, ReportDesignPolicy.Exhausted, now, ct);
        row.NextAttemptAt = now + ReportDesignPolicy.RetryAfter(row.Attempts); row.FailureCode = "transient"; row.Revision++;
        try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return null; }
        return ReportDesignPolicy.DeliveryPending;
    }

    private async Task<string?> Finish(PoseidonDbContext db, ReportRunDelivery row, string state, string? code, DateTimeOffset now, CancellationToken ct)
    {
        row.State = state; row.FailureCode = code; row.CompletedAt = now; row.NextAttemptAt = null; row.Revision++;
        try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return null; }
        // Closed state and code only: no address, report name or row.
        logger.LogInformation("Report delivery {DeliveryId} is {State}{Code}.", row.Id, state, code is { } c ? " (" + c + ")" : "");
        return state;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(options.PollSeconds), time, stoppingToken); await RunOnceAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception e) { logger.LogWarning("The report schedule check is unavailable ({ExceptionType}).", e.GetType().Name); }
        }
    }
}

// The e-mail of a scheduled report: the report name, when it was produced, how many rows it has (or why it was not produced) and the link to the
// ready-reports box. No row, cell, vessel or person is put in a message. Turkish for a person who uses Turkish, English for everybody else.
public static class ReportMail
{
    public static IdentityMailMessage Compose(string address, string? language, string? reportName, DateTimeOffset producedAt, string state, string? failureCode, int rowCount, string publicBaseUrl)
    {
        var tr = NoticeMail.Turkish(language);
        // The name is company text: one line, bounded. A report the owner no longer owns is not named.
        var name = SmtpInvitationMailer.OneLine(reportName);
        if (name.Length == 0) name = tr ? "Kayıtlı rapor" : "Saved report";
        var at = producedAt.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);
        var result = state == ReportDesignPolicy.Ready
            ? (tr ? $"Satır sayısı: {rowCount.ToString(CultureInfo.InvariantCulture)}" : $"Rows: {rowCount.ToString(CultureInfo.InvariantCulture)}")
            : (tr ? $"Rapor üretilemedi ({failureCode}). Ayrıntı uygulamadadır." : $"The report was not produced ({failureCode}). The app shows why.");
        var lines = new List<string>
        {
            (tr ? "Rapor: " : "Report: ") + name, (tr ? "Üretim zamanı: " : "Produced at: ") + at, result, "",
            publicBaseUrl.TrimEnd('/') + "/app/scheduled-reports", "",
            tr ? "Raporu görmek için oturum açın. Rapor, açtığınız anda değil üretildiği anda sizin yetkinizle hesaplanmıştır; bu ileti hiçbir kaydı onaylamaz."
               : "Sign in to see the report. It was computed with your rights at the time it was produced; this message approves nothing."
        };
        return new(address, tr ? $"POSEIDON zamanlanmış rapor: {name}" : $"POSEIDON scheduled report: {name}", string.Join("\r\n", lines) + "\r\n\r\nPOSEIDON\r\n");
    }
}
