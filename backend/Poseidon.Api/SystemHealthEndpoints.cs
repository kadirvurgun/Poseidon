using Poseidon.Domain;
using Microsoft.EntityFrameworkCore;
using Poseidon.Persistence;

namespace Poseidon.Api;

public sealed record HealthApiDto(string State, string Scope, long? Requests, long? Errors, double? AverageLatencyMs);
public sealed record HealthAuditDto(string State, string Scope, long? Persisted, long? Unavailable, double? AverageLatencyMs);
public sealed record HealthFreshnessDto(string State, string Scope, long? Current, long? Stale, long? Future, long? Unknown, long? Unavailable);
public sealed record HealthSyncDto(string State, string Scope, long Committed, long UnresolvedConflicts, long? LocalBacklog,
    DateTimeOffset? LastCommittedAt = null);
// Process liveness only: this API process answered and reports its own OS start time.
public sealed record HealthServiceDto(string State, DateTimeOffset? StartedAt, long? UptimeSeconds);
// Durable selected-vessel notification job/queue state. Dispatch: NotObserved | Running |
// LeaseExpired | SchedulerDisabled | Overdue | Current. Never a delivery or safety claim.
public sealed record HealthNotificationsDto(string State, string Scope, long OpenUnacknowledged, long OverdueEscalations,
    string Dispatch, DateTimeOffset? LastCompletedAt, DateTimeOffset? NextRunAt);
public sealed record HealthFilesDto(string State, string Adapter, string ScanState);
// U-25: one tenant-wide check per service, queue and integration; no vessel is needed. State: UP | DEGRADED | DOWN | DISABLED |
// NOT_CONFIGURED | CONFIGURED_UNPROBED | NOT_OBSERVED. CONFIGURED_UNPROBED says only that the settings are complete: nothing was
// sent to the service. Count is what the key names (API: errors since start; queues: rows waiting), null when it is not known.
public sealed record HealthServiceCheckDto(string Key, string State, string[] Reasons, long? Count, DateTimeOffset? LastAt);
public sealed record SystemServicesDto(DateTimeOffset ReadAt, HealthServiceCheckDto[] Services);
public sealed record SystemHealthDto(Guid VesselId, DateTimeOffset ReadAt, HealthApiDto Api, HealthAuditDto Audit,
    HealthSyncDto Sync, HealthFilesDto Files, HealthFreshnessDto Freshness, HealthServiceDto Service, HealthNotificationsDto Notifications);

public static class SystemHealthEndpoints
{
    internal static bool Permitted(TrustedActor? actor) => actor != null && actor.CanReadAudit && (actor.TenantWideRead || actor.TenantWideManage) &&
        actor.Permissions.Contains("system.health.read");

    public static void MapSystemHealth(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/system-health", Read)
            .RequireAuthorization("DirectoryRead").WithName("SystemHealthRead").Produces<SystemHealthDto>()
            .Produces(400).Produces(401).Produces(403).Produces(404).Produces(503);
        app.MapGet("/api/v1/system-health/services", Services)
            .RequireAuthorization("DirectoryRead").WithName("SystemServicesRead").Produces<SystemServicesDto>()
            .Produces(400).Produces(401).Produces(403).Produces(503)
            .WithDescription("system.health.read. Tenant-wide state of the API, the database, the notification scheduler, invitation e-mail, integration runs, file storage and the malware scanner. No vessel selection; a service that is off or not set up says so.");
    }

    public const string Up = "UP", Degraded = "DEGRADED", Down = "DOWN", Disabled = "DISABLED", NotConfigured = "NOT_CONFIGURED", Unprobed = "CONFIGURED_UNPROBED", NotObserved = "NOT_OBSERVED";
    public static readonly string[] ServiceKeys = ["API", "DATABASE", "NOTIFICATION_SCHEDULER", "INVITATION_EMAIL", "INTEGRATION_RUNS", "FILE_STORAGE", "MALWARE_SCAN"];

    private static async Task<IResult> Services(HttpContext h, PoseidonDbContext db, ActorResolver actors, SecurityAudit audit, SecureFileSettings files, IWebHostEnvironment environment,
        TimeProvider time, NotificationSchedulerSettings scheduler, InvitationDeliverySettings invitations, IntegrationRuntimeSettings integration)
    {
        h.Response.Headers.CacheControl = "no-store";
        async Task<IResult> Fail(int status, string result) { await audit.WriteAsync(h, "SystemHealthRead", result); return Results.StatusCode(status); }
        var actor = actors.Resolve(h.User)!;
        if (!Permitted(actor)) return await Fail(403, "Denied");
        if (h.Request.Query.Count != 0) return await Fail(400, "Invalid");
        var ct = h.RequestAborted; var now = time.GetUtcNow();
        var checks = new List<HealthServiceCheckDto>();
        var observed = OperationalHealthObservations.Read(actor.TenantId);
        var service = Liveness(now);
        checks.Add(new("API", service.State == "Observed" ? Up : NotObserved, observed.Api.Errors is > 0 ? ["ERRORS_OBSERVED"] : [], observed.Api.Errors, service.StartedAt));
        bool database;
        try { database = await db.Database.CanConnectAsync(ct); } catch (Exception e) when (e is InvalidOperationException or System.Data.Common.DbException or TimeoutException) { database = false; }
        checks.Add(new("DATABASE", database ? Up : Down, [], null, null));
        if (!database) return await Respond(); // Nothing below can be read without the database.
        var visible = actor.Scope(db.Vessels.AsNoTracking()).Select(v => v.Id);
        var dispatch = await db.NotificationDispatchStates.AsNoTracking().Where(d => visible.Contains(d.VesselId)).ToArrayAsync(ct);
        checks.Add(Scheduler(dispatch, scheduler, now));
        checks.Add(await Invitations(db, invitations, ct));
        checks.Add(await Integrations(db, integration, ct));
        var ready = files.Ready(environment);
        checks.Add(new("FILE_STORAGE", ready ? Unprobed : NotConfigured, ready && files.Adapter is "S3" or "LocalDevelopment" ? ["ADAPTER_" + (files.Adapter == "S3" ? "S3" : "LOCAL_DEVELOPMENT")] : [], null, null));
        checks.Add(new("MALWARE_SCAN", ready ? Unprobed : NotConfigured, [], null, null));
        return await Respond();

        async Task<IResult> Respond()
        {
            bool Current() => actors.Resolve(h.User) is { } live && live.Id == actor.Id && live.TenantId == actor.TenantId && Permitted(live);
            if (!Current()) return await Fail(403, "Denied");
            await audit.WriteAsync(h, "SystemHealthRead", "Success");
            return Current() ? Results.Ok(new SystemServicesDto(time.GetUtcNow(), [.. checks])) : await Fail(403, "Denied");
        }
    }

    // Every visible vessel has its own dispatch row; one that missed its run makes the scheduler DEGRADED.
    internal static HealthServiceCheckDto Scheduler(NotificationDispatchState[] rows, NotificationSchedulerSettings scheduler, DateTimeOffset now)
    {
        var last = rows.Max(r => r.LastCompletedAt);
        if (!scheduler.Enabled || scheduler.Snapshot() == null) return new("NOTIFICATION_SCHEDULER", Disabled, [], null, last);
        if (rows.Length == 0) return new("NOTIFICATION_SCHEDULER", NotObserved, [], 0, null);
        var states = rows.Select(r => DispatchState(r, scheduler, now)).ToArray();
        var late = states.Count(s => s is "Overdue" or "LeaseExpired");
        return new("NOTIFICATION_SCHEDULER", late > 0 ? Degraded : Up, [.. states.Where(s => s is "Overdue" or "LeaseExpired").Distinct().Order().Select(s => s == "Overdue" ? "RUN_OVERDUE" : "LEASE_EXPIRED")], late, last);
    }

    private static async Task<HealthServiceCheckDto> Invitations(PoseidonDbContext db, InvitationDeliverySettings settings, CancellationToken ct)
    {
        var queued = await db.InvitationDeliveries.LongCountAsync(d => d.State == "QUEUED", ct);
        var failed = await db.InvitationDeliveries.LongCountAsync(d => d.State == "FAILED", ct);
        var last = await db.InvitationDeliveries.Where(d => d.State == "SENT").MaxAsync(d => d.CompletedAt, ct);
        string[] reasons = failed > 0 ? ["FAILED_DELIVERIES"] : [];
        // Mode=Disabled is a deliberate decision of the operator: links are shared by hand. Otherwise a missing transport is NOT_CONFIGURED.
        var state = settings.Valid() ? failed > 0 ? Degraded : Unprobed : settings.SweepsUnsent ? Disabled : NotConfigured;
        return new("INVITATION_EMAIL", state, reasons, queued, last);
    }

    private static async Task<HealthServiceCheckDto> Integrations(PoseidonDbContext db, IntegrationRuntimeSettings settings, CancellationToken ct)
    {
        var open = await db.IntegrationRuns.LongCountAsync(r => IntegrationRuntime.OpenStates.Contains(r.State), ct);
        var dead = await db.IntegrationRuns.LongCountAsync(r => r.State == IntegrationRuntime.DeadLetter, ct);
        var any = await db.IntegrationRuns.AnyAsync(ct);
        var last = await db.IntegrationRuns.MaxAsync(r => r.LastAttemptAt, ct);
        if (!settings.WorkerOn) return new("INTEGRATION_RUNS", Disabled, [], open, last);
        return new("INTEGRATION_RUNS", !any ? NotObserved : dead > 0 ? Degraded : Up, dead > 0 ? ["DEAD_LETTER"] : [], open, last);
    }

    private static async Task<IResult> Read(HttpContext h, PoseidonDbContext db, ActorResolver actors, SecurityAudit audit,
        SecureFileSettings files, IWebHostEnvironment environment, TimeProvider time, NotificationSchedulerSettings scheduler)
    {
        async Task<IResult> Fail(int status, string result) {
            await audit.WriteAsync(h, "SystemHealthRead", result); return Results.StatusCode(status);
        }
        var actor = actors.Resolve(h.User)!;
        if (!Permitted(actor)) return await Fail(403, "Denied");
        if (h.Request.Query.Count != 1 || h.Request.Query["vesselId"].Count != 1 ||
            !Guid.TryParseExact(h.Request.Query["vesselId"], "D", out var vessel) || vessel == Guid.Empty) return await Fail(400, "Invalid");
        if (!await actor.Scope(db.Vessels).AnyAsync(v => v.Id == vessel, h.RequestAborted)) return await Fail(404, "NotFound");
        var committed = await db.OfflineOutcomes.LongCountAsync(o => o.VesselId == vessel && o.Result == "Committed", h.RequestAborted) +
            await db.TugOfflineOutcomes.LongCountAsync(o => o.VesselId == vessel && o.Result == "Committed", h.RequestAborted) +
            await db.DailyOfflineOutcomes.LongCountAsync(o => o.VesselId == vessel && o.Result == "Committed", h.RequestAborted);
        var conflicts = await db.OfflineOutcomes.LongCountAsync(o => o.VesselId == vessel && o.Result == "MaterialConflict" &&
            !db.OfflineOutcomes.Any(resolved => resolved.ActorId == o.ActorId && resolved.EnrollmentId == o.EnrollmentId && resolved.ParentCommandId == o.CommandId && resolved.Result == "Committed"), h.RequestAborted) +
            await db.TugOfflineOutcomes.LongCountAsync(o => o.VesselId == vessel && o.Result == "MaterialConflict" &&
            !db.TugOfflineOutcomes.Any(resolved => resolved.ActorId == o.ActorId && resolved.EnrollmentId == o.EnrollmentId && resolved.ParentCommandId == o.CommandId && resolved.Result == "Committed"), h.RequestAborted) +
            await db.DailyOfflineOutcomes.LongCountAsync(o => o.VesselId == vessel && o.Result == "MaterialConflict" &&
            !db.DailyOfflineOutcomes.Any(resolved => resolved.ActorId == o.ActorId && resolved.EnrollmentId == o.EnrollmentId && resolved.ParentCommandId == o.CommandId &&
                (resolved.Result == "Committed" || resolved.Result == "ServerRetained")), h.RequestAborted);
        var lastCommitted = new[] {
            await db.OfflineOutcomes.Where(o => o.VesselId == vessel && o.Result == "Committed").MaxAsync(o => (DateTimeOffset?)o.ReceivedAt, h.RequestAborted),
            await db.TugOfflineOutcomes.Where(o => o.VesselId == vessel && o.Result == "Committed").MaxAsync(o => (DateTimeOffset?)o.ReceivedAt, h.RequestAborted),
            await db.DailyOfflineOutcomes.Where(o => o.VesselId == vessel && o.Result == "Committed").MaxAsync(o => (DateTimeOffset?)o.ReceivedAt, h.RequestAborted)
        }.Max();
        var now = time.GetUtcNow();
        var open = await db.Notifications.LongCountAsync(n => n.VesselId == vessel && (n.State == "Open" || n.State == "Escalated"), h.RequestAborted);
        var overdue = await db.Notifications.LongCountAsync(n => n.VesselId == vessel && n.State == "Open" && n.EscalateAt != null && n.EscalateAt <= now, h.RequestAborted);
        var dispatch = await db.NotificationDispatchStates.AsNoTracking().SingleOrDefaultAsync(d => d.VesselId == vessel, h.RequestAborted);
        var notifications = new HealthNotificationsDto("Observed", "SelectedVesselDurable", open, overdue,
            DispatchState(dispatch, scheduler, now), dispatch?.LastCompletedAt, dispatch?.NextRunAt);
        var observed = OperationalHealthObservations.Read(actor.TenantId);
        var configured = files.Ready(environment);
        var fileState = new HealthFilesDto(configured ? "ConfiguredUnprobed" : "Unavailable",
            configured && files.Adapter is "LocalDevelopment" or "S3" ? files.Adapter : "Unavailable",
            configured ? "ConfiguredUnprobed" : "Unavailable");
        bool Current() => actors.Resolve(h.User) is { } live && live.Id == actor.Id && live.TenantId == actor.TenantId &&
            Permitted(live) && live.AuditCapabilities == actor.AuditCapabilities && live.RoleContext == actor.RoleContext;
        if (!Current()) return await Fail(403, "Denied");
        await audit.WriteAsync(h, "SystemHealthRead", "Success", resourceId: vessel);
        if (!Current()) return await Fail(403, "Denied");
        return Results.Ok(new SystemHealthDto(vessel, time.GetUtcNow(), observed.Api, observed.Audit,
            new("Observed", "SelectedVesselServerOutcomes", committed, conflicts, null, lastCommitted), fileState, observed.Freshness,
            Liveness(time.GetUtcNow()), notifications));
    }
    internal static string DispatchState(NotificationDispatchState? dispatch, NotificationSchedulerSettings scheduler, DateTimeOffset now)
    {
        if (dispatch == null) return "NotObserved";
        if (dispatch.LeaseOwner != null) return dispatch.LeaseUntil > now ? "Running" : "LeaseExpired"; // abandoned/failed run
        if (!scheduler.Enabled || scheduler.Snapshot() == null) return "SchedulerDisabled";
        var grace = TimeSpan.FromSeconds(Math.Max(60, 2L * scheduler.IntervalSeconds + scheduler.LeaseSeconds));
        return dispatch.NextRunAt == null || dispatch.NextRunAt.Value + grace < now ? "Overdue" : "Current";
    }
    private static HealthServiceDto Liveness(DateTimeOffset now)
    {
        try {
            var started = new DateTimeOffset(System.Diagnostics.Process.GetCurrentProcess().StartTime.ToUniversalTime(), TimeSpan.Zero);
            return started <= now ? new("Observed", started, (long)(now - started).TotalSeconds) : new("Unavailable", null, null);
        } catch (Exception e) when (e is InvalidOperationException or NotSupportedException or System.ComponentModel.Win32Exception) {
            return new("Unavailable", null, null);
        }
    }
}
