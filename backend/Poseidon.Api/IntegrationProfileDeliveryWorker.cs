using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// UXF-05: event delivery of enabled outbound webhook profiles. There is no general domain event outbox in POSEIDON yet, so this is the minimal
// audited delivery for one event type end to end: INTEGRATION_RUN_FINISHED (a 63.02 connector run ended; ids, states and counts, no source value).
// Each round: (1) for every enabled WEBHOOK_OUT / OUTBOUND / ON_EVENT profile that carries the event, runs of the same company that ended after the
// profile's cursor become PENDING deliveries (one per run and profile, unique index); (2) due deliveries are sent as a signed POST with the same id
// on every attempt; a failure waits 1 m, 5 m, 30 m, 2 h and becomes FAILED after five attempts. Every write goes through the audited SaveChanges
// path under the system actor below. The other catalogue events are listed as "not sent yet" until their owning module emits them.
internal sealed class IntegrationProfileDeliveryWorker : BackgroundService
{
    public const string ActorId = "system:integration-profile-delivery";
    private const int TenantsPerRound = 64, PerProfile = 20, DuePerTenant = 25;
    private readonly IConfiguration configuration; private readonly IHostEnvironment environment; private readonly IntegrationProfileSettings settings; private readonly IntegrationSecrets secrets;
    private readonly IIntegrationProfileTransport transport; private readonly IntegrationEndpointPolicies endpoints; private readonly TimeProvider time; private readonly ILogger<IntegrationProfileDeliveryWorker> logger;
    public IntegrationProfileDeliveryWorker(IConfiguration configuration, IHostEnvironment environment, IntegrationProfileSettings settings, IntegrationSecrets secrets,
        IIntegrationProfileTransport transport, IntegrationEndpointPolicies endpoints, TimeProvider time, ILogger<IntegrationProfileDeliveryWorker> logger)
    { this.configuration = configuration; this.environment = environment; this.settings = settings; this.secrets = secrets; this.transport = transport; this.endpoints = endpoints; this.time = time; this.logger = logger; }

    internal static byte[] Envelope(Guid id, string type, DateTimeOffset occurredAt, object data) =>
        JsonSerializer.SerializeToUtf8Bytes(new { id, type, occurredAt, source = "POSEIDON", data }, new JsonSerializerOptions(JsonSerializerDefaults.Web));

    private PoseidonDbContext? Open(Guid tenant)
    {
        var connection = OperatorSecretReferences.Database(configuration, environment);
        return string.IsNullOrWhiteSpace(connection) ? null : new PoseidonDbContext(new DbContextOptionsBuilder<PoseidonDbContext>().UseNpgsql(connection).Options, tenant,
            new ActorContext(ActorId, "System", Guid.NewGuid().ToString("N"), Source: "IntegrationProfileDelivery"), timeProvider: time);
    }

    internal static IQueryable<IntegrationProfile> Subscribed(IQueryable<IntegrationProfile> rows) => rows.Where(p => p.Status == IntegrationProfilePolicy.Enabled &&
        p.ConnectorType == IntegrationProfilePolicy.Webhook && p.Direction == IntegrationProfilePolicy.Outbound && p.Schedule == IntegrationProfilePolicy.OnEvent &&
        p.EventsJson.Contains(IntegrationProfilePolicy.RunFinished));

    internal async Task<int> RunOnceAsync(CancellationToken ct)
    {
        Guid[] tenants; var now = time.GetUtcNow();
        await using (var scan = Open(Guid.Empty))
        {
            if (scan == null) return 0;
            tenants = await Subscribed(scan.IntegrationProfiles.IgnoreQueryFilters().AsNoTracking()).Select(p => p.TenantId)
                .Union(scan.IntegrationProfileDeliveries.IgnoreQueryFilters().AsNoTracking().Where(d => d.State == IntegrationProfilePolicy.Pending && d.NextAttemptAt <= now).Select(d => d.TenantId))
                .Distinct().OrderBy(t => t).Take(TenantsPerRound).ToArrayAsync(ct);
        }
        var sent = 0;
        foreach (var tenant in tenants)
        {
            try
            {
                await using var db = Open(tenant); if (db == null) return sent;
                await EnqueueAsync(db, ct);
                sent += await DeliverAsync(db, ct);
            }
            catch (Exception e) when (!(e is OperationCanceledException && ct.IsCancellationRequested)) { logger.LogWarning("Integration profile deliveries of one tenant could not be handled ({ExceptionType}).", e.GetType().Name); }
        }
        return sent;
    }

    internal async Task EnqueueAsync(PoseidonDbContext db, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        foreach (var profile in await Subscribed(db.IntegrationProfiles).ToListAsync(ct))
        {
            if (!JsonSerializer.Deserialize<string[]>(profile.EventsJson)!.Contains(IntegrationProfilePolicy.RunFinished)) continue;
            var from = profile.DeliveryCursor ?? profile.StatusChangedAt ?? now;
            var runs = await db.IntegrationRuns.AsNoTracking().Where(r => r.CompanyId == profile.CompanyId && r.EndedAt != null && r.EndedAt > from)
                .OrderBy(r => r.EndedAt).ThenBy(r => r.Id).Take(PerProfile).Select(r => new { r.Id, EndedAt = r.EndedAt!.Value }).ToListAsync(ct);
            if (runs.Count == 0) continue;
            var ids = runs.Select(r => r.Id).ToArray();
            var known = await db.IntegrationProfileDeliveries.Where(d => d.ProfileId == profile.Id && d.EventType == IntegrationProfilePolicy.RunFinished && ids.Contains(d.SourceId)).Select(d => d.SourceId).ToListAsync(ct);
            foreach (var run in runs.Where(r => !known.Contains(r.Id)))
                db.IntegrationProfileDeliveries.Add(new IntegrationProfileDelivery { TenantId = profile.TenantId, Id = Guid.NewGuid(), ProfileId = profile.Id, EventType = IntegrationProfilePolicy.RunFinished,
                    SourceId = run.Id, OccurredAt = run.EndedAt, State = IntegrationProfilePolicy.Pending, NextAttemptAt = now, CreatedAt = now });
            profile.DeliveryCursor = runs[^1].EndedAt;
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException) { db.ChangeTracker.Clear(); }
        }
    }

    internal async Task<int> DeliverAsync(PoseidonDbContext db, CancellationToken ct)
    {
        var now = time.GetUtcNow(); var sent = 0;
        var due = await db.IntegrationProfileDeliveries.Where(d => d.State == IntegrationProfilePolicy.Pending && d.NextAttemptAt <= now).OrderBy(d => d.NextAttemptAt).ThenBy(d => d.Id).Take(DuePerTenant).ToListAsync(ct);
        foreach (var delivery in due)
        {
            var profile = await db.IntegrationProfiles.AsNoTracking().SingleOrDefaultAsync(p => p.Id == delivery.ProfileId, ct);
            // A profile switched off keeps its pending deliveries; they go out when it is switched on again.
            if (profile == null || profile.Status != IntegrationProfilePolicy.Enabled) continue;
            var run = await db.IntegrationRuns.AsNoTracking().SingleOrDefaultAsync(r => r.Id == delivery.SourceId, ct);
            ProfileCallResult result;
            if (run == null || profile.EndpointUrl == null) result = ProfileCallResult.Fail("NOT_CONFIGURED");
            // 63.02 §5: every delivery goes only to an operator allow-list address of the company; an entry removed after switching on stops it.
            else if (!endpoints.Lists(profile.TenantId, profile.CompanyId, profile.EndpointUrl)) result = ProfileCallResult.Fail(IntegrationProfilePolicy.EndpointNotListed);
            else
            {
                string? secret = null;
                if (profile.AuthType != IntegrationProfilePolicy.NoAuth && profile.SecretId != null) secret = secrets.Value(profile.TenantId, profile.CompanyId, new SecretReference(profile.SecretId, profile.SecretVersion!));
                var at = time.GetUtcNow();
                var body = Envelope(delivery.Id, delivery.EventType, delivery.OccurredAt, new
                {
                    runId = run.Id, run.State, run.Trigger, run.DryRun, run.TotalRows, run.MappedRows, run.ErrorCode, run.HttpStatus, endedAt = run.EndedAt, run.VesselId
                });
                result = profile.AuthType != IntegrationProfilePolicy.NoAuth && secret == null ? ProfileCallResult.Fail("SECRET_UNAVAILABLE")
                    : await transport.SendAsync(new ProfileCall(profile.EndpointUrl, profile.AuthType, secret, body, delivery.EventType, delivery.Id, at), ct);
            }
            var done = time.GetUtcNow();
            delivery.Attempts++; delivery.LastAttemptAt = done; delivery.StatusCode = result.StatusCode; delivery.DurationMs = result.DurationMs; delivery.ErrorCode = result.ErrorCode;
            if (result.Ok) { delivery.State = IntegrationProfilePolicy.Delivered; delivery.NextAttemptAt = null; sent++; }
            else if (delivery.Attempts >= IntegrationProfilePolicy.MaxAttempts) { delivery.State = IntegrationProfilePolicy.Failed; delivery.NextAttemptAt = null; }
            else delivery.NextAttemptAt = done + IntegrationProfilePolicy.Backoff(delivery.Attempts);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); }
        }
        return sent;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!settings.DeliveryOn) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(settings.DeliveryPollSeconds), time, stoppingToken); await RunOnceAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception e) { logger.LogWarning("The integration profile delivery check is unavailable ({ExceptionType}).", e.GetType().Name); }
        }
    }
}
