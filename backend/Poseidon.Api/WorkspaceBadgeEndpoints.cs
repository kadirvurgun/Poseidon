using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// UAT4 (menu v2, PO sheet 07.12.2026 "Sayı rozetleri": "Şerit ikonlarında bekleyen iş sayısı"; "Senkron çakışmaları ... yalnız
// çakışma olduğunda rozetle görünür"). Read-only counts for the shell badges of the caller. A badge exists only for a
// destination the caller's own menu projection already grants (the same predicate as /api/v1/workspace). Every source is read
// on its own; a source that fails is UNKNOWN with no count, never 0. The counts are the caller's own items in the active tenant:
//   offline-conflict-center – the caller's own open material offline conflicts (no successor) in vessels of the caller's scope,
//                             only for the offline sources whose ordinary read right the caller holds (same as the center);
//   workflow-engine         – open workflow tasks assigned to the caller, or escalated to the caller (same as "My tasks").
// There is no per-user read/unread notification model (notifications are role routed and acknowledged per vessel), so no
// notification badge is produced. A badge never grants anything and never resolves anything.
public sealed record WorkspaceBadgeDto(string Key, string State, int? Count);
public sealed record WorkspaceBadgesDto(DateTimeOffset AsOf, WorkspaceBadgeDto[] Badges);

public static class WorkspaceBadgeEndpoints
{
    internal const string Known = "KNOWN", Unknown = "UNKNOWN";
    internal const string ConflictKey = "offline-conflict-center", TaskKey = "workflow-engine";
    // A badge shows "99+" above this; counting stops here so a large backlog never costs a full scan.
    internal const int CountCap = 100;

    public static void MapWorkspaceBadges(this IEndpointRouteBuilder app) => app.MapGet("/api/v1/workspace/badges", Read)
        .RequireAuthorization("DirectoryRead").WithName("WorkspaceBadges").Produces<WorkspaceBadgesDto>()
        .Produces(400).Produces(401).Produces(403).Produces(503);

    /// <summary>Badge keys the caller may see: only destinations the caller's menu projection grants.</summary>
    internal static string[] Keys(TrustedActor actor)
    {
        if (!actor.CanRead) return [];
        var keys = new List<string>();
        if (SyncConflictCenterEndpoints.CanOpen(actor)) keys.Add(ConflictKey);
        if (WorkflowEndpoints.CanReadTasks(actor)) keys.Add(TaskKey);
        return [.. keys];
    }

    /// <summary>One source: a count, or UNKNOWN when it cannot be read. Cancellation of the request is not a source failure.</summary>
    internal static async Task<WorkspaceBadgeDto> Badge(string key, Func<Task<int>> count, CancellationToken ct)
    {
        try { return new(key, Known, Math.Min(await count(), CountCap)); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception) { return new(key, Unknown, null); }
    }

    private static async Task<IResult> Read(HttpContext h, ActorResolver actors, PoseidonDbContext db, SecurityAudit audit, TimeProvider time)
    {
        h.Response.Headers.CacheControl = "no-store"; h.Response.Headers.Pragma = "no-cache";
        // Closed query: no tenant, actor, role or vessel selector is accepted from the client.
        if (h.Request.Query.Count != 0) {
            await audit.WriteAsync(h, "WorkspaceRead", "Invalid");
            return Results.BadRequest(new { code = "invalid_request" });
        }
        var actor = actors.Resolve(h.User);
        if (actor == null || !actor.CanRead || db.TenantId != actor.TenantId) {
            await audit.WriteAsync(h, "WorkspaceRead", "Denied");
            return Results.Json(new { code = "permission_denied" }, statusCode: 403);
        }
        var ct = h.RequestAborted; var now = time.GetUtcNow(); var badges = new List<WorkspaceBadgeDto>();
        foreach (var key in Keys(actor))
            badges.Add(await Badge(key, () => key == ConflictKey ? OpenConflicts(db, actor, ct) : OwnTasks(db, actor, now, ct), ct));
        await audit.WriteAsync(h, "WorkspaceRead", "Success");
        return Results.Ok(new WorkspaceBadgesDto(now, [.. badges]));
    }

    // Same "open" rule as SyncConflictCenterEndpoints.Project: a MaterialConflict outcome without any successor command.
    private static async Task<int> OpenConflicts(PoseidonDbContext db, TrustedActor actor, CancellationToken ct)
    {
        const string conflict = "MaterialConflict";
        var me = actor.Id; var vessels = actor.Scope(db.Vessels).Select(v => v.Id); var total = 0;
        async Task Add(IQueryable<Guid> open) { if (total < CountCap) total += await open.Take(CountCap - total).CountAsync(ct); }
        if (SyncConflictCenterEndpoints.CrewReadable(actor)) {
            var own = db.OfflineOutcomes.AsNoTracking().Where(o => o.ActorId == me && vessels.Contains(o.VesselId));
            await Add(own.Where(o => o.Result == conflict && !own.Any(s => s.EnrollmentId == o.EnrollmentId && s.ParentCommandId == o.CommandId)).Select(o => o.CommandId));
        }
        if (SyncConflictCenterEndpoints.TugReadable(actor)) {
            var plans = db.TugOfflineOutcomes.AsNoTracking().Where(o => o.ActorId == me && vessels.Contains(o.VesselId));
            await Add(plans.Where(o => o.Result == conflict && !plans.Any(s => s.EnrollmentId == o.EnrollmentId && s.ParentCommandId == o.CommandId)).Select(o => o.CommandId));
            var operations = db.TugOperationOfflineOutcomes.AsNoTracking().Where(o => o.ActorId == me && vessels.Contains(o.VesselId));
            await Add(operations.Where(o => o.Result == conflict && !operations.Any(s => s.SnapshotId == o.SnapshotId && s.ParentCommandId == o.CommandId)).Select(o => o.CommandId));
        }
        var kinds = DailyOperationsPolicy.Kinds.Where(k => SyncConflictCenterEndpoints.DailyReadable(actor, k)).ToArray();
        if (kinds.Length > 0) {
            var own = db.DailyOfflineOutcomes.AsNoTracking().Where(o => o.ActorId == me && vessels.Contains(o.VesselId) && kinds.Contains(o.Kind));
            await Add(own.Where(o => o.Result == conflict && !own.Any(s => s.EnrollmentId == o.EnrollmentId && s.ParentCommandId == o.CommandId)).Select(o => o.CommandId));
        }
        if (SyncConflictCenterEndpoints.WorkOrderReadable(actor)) {
            var own = db.WorkOrderOfflineOutcomes.AsNoTracking().Where(o => o.ActorId == me && vessels.Contains(o.VesselId));
            await Add(own.Where(o => o.Result == conflict && !own.Any(s => s.EnrollmentId == o.EnrollmentId && s.ParentCommandId == o.CommandId)).Select(o => o.CommandId));
        }
        if (SyncConflictCenterEndpoints.CertificateRenewalReadable(actor)) {
            var own = db.CertificateRenewalOfflineOutcomes.AsNoTracking().Where(o => o.ActorId == me && vessels.Contains(o.VesselId));
            await Add(own.Where(o => o.Result == conflict && !own.Any(s => s.EnrollmentId == o.EnrollmentId && s.ParentCommandId == o.CommandId)).Select(o => o.CommandId));
        }
        return total;
    }

    private static Task<int> OwnTasks(PoseidonDbContext db, TrustedActor actor, DateTimeOffset now, CancellationToken ct) =>
        WorkflowEndpoints.OwnTasks(db, actor.Id, now).AsNoTracking().Take(CountCap).CountAsync(ct);
}
