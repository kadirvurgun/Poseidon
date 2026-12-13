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
// UAT5 (07.12.2026):
//   decision-center         – records waiting for an independent decision the caller may give: risk assessments and MOC in
//                             IN_REVIEW, work permits and safety investigations in SUBMITTED, risk template revisions in
//                             IN_REVIEW. Only on vessels of the caller's scope, only with the module's own decision right
//                             (the same predicates as the decision commands), never a record the caller prepared (author
//                             list), and for MOC not a cycle the caller already reviewed. HR decisions are not counted yet.
//   safety-events           – submitted safety events waiting for triage on vessels of the caller's scope, for a triager.
// Every badge read still writes one WorkspaceRead audit row: docs/security-baseline.md lists list/detail reads as audited
// actions, so a lighter (unaudited or sampled) badge read is not used.
// There is no per-user read/unread notification model (notifications are role routed and acknowledged per vessel), so no
// notification badge is produced. A badge never grants anything and never resolves anything.
public sealed record WorkspaceBadgeDto(string Key, string State, int? Count);
public sealed record WorkspaceBadgesDto(DateTimeOffset AsOf, WorkspaceBadgeDto[] Badges);

public static class WorkspaceBadgeEndpoints
{
    internal const string Known = "KNOWN", Unknown = "UNKNOWN";
    internal const string ConflictKey = "offline-conflict-center", TaskKey = "workflow-engine", ApprovalKey = "decision-center", SafetyKey = "safety-events";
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
        var granted = WorkspaceEndpoints.Destinations(actor).Select(d => d.Key).ToHashSet(StringComparer.Ordinal);
        if (granted.Contains(ApprovalKey) && Decides(actor)) keys.Add(ApprovalKey);
        if (granted.Contains(SafetyKey) && SafetyEventAccess.Triager(actor)) keys.Add(SafetyKey);
        return [.. keys];
    }

    // Any decision right of the counted families (the human-membership check of risk approval and template publishing is
    // applied in the count itself, where the request is known).
    private static bool Decides(TrustedActor a) => a.HasWriteAttribution && (RiskAssessmentEndpoints.CanRead(a) && a.Permissions.Contains("hse.risk.approve") ||
        PermitToWorkEndpoints.CanApprove(a) || MocEndpoints.CanReview(a) || MocEndpoints.CanApprove(a) || SafetyEventAccess.Reviewer(a) ||
        RiskTemplateEndpoints.CanRead(a) && a.Permissions.Contains("hse.risk_template.publish") && (a.TenantWideRead || a.TenantWideManage));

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
            badges.Add(await Badge(key, () => key switch
            {
                ConflictKey => OpenConflicts(db, actor, ct),
                ApprovalKey => WaitingDecisions(h, db, actor, ct),
                SafetyKey => UntriagedEvents(db, actor, ct),
                _ => OwnTasks(db, actor, now, ct),
            }, ct));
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
        if (SyncConflictCenterEndpoints.PermitToWorkReadable(actor)) {
            var own = db.PermitToWorkOfflineOutcomes.AsNoTracking().Where(o => o.ActorId == me && vessels.Contains(o.VesselId));
            await Add(own.Where(o => o.Result == conflict && !own.Any(s => s.EnrollmentId == o.EnrollmentId && s.ParentCommandId == o.CommandId)).Select(o => o.CommandId));
        }
        if (SyncConflictCenterEndpoints.RiskAssessmentReadable(actor)) {
            var own = db.RiskAssessmentOfflineOutcomes.AsNoTracking().Where(o => o.ActorId == me && vessels.Contains(o.VesselId));
            await Add(own.Where(o => o.Result == conflict && !own.Any(s => s.EnrollmentId == o.EnrollmentId && s.ParentCommandId == o.CommandId)).Select(o => o.CommandId));
        }
        return total;
    }

    // Records waiting for a decision of the caller. Author lists are JSON arrays of account ids: the caller's id text in the
    // list marks a preparer (four-eyes), the same rule the decision commands apply.
    private static async Task<int> WaitingDecisions(HttpContext h, PoseidonDbContext db, TrustedActor actor, CancellationToken ct)
    {
        var me = actor.Id.ToString("D"); var id = actor.Id; var vessels = actor.Scope(db.Vessels).Select(v => v.Id); var total = 0;
        async Task Add(IQueryable<Guid> waiting) { if (total < CountCap) total += await waiting.Take(CountCap - total).CountAsync(ct); }
        if (RiskAssessmentEndpoints.CanApprove(h, actor))
            await Add(db.RiskAssessments.AsNoTracking().Where(r => r.State == "IN_REVIEW" && vessels.Contains(r.VesselId) && !r.AuthorsJson.Contains(me)).Select(r => r.Id));
        if (PermitToWorkEndpoints.CanApprove(actor))
            await Add(db.WorkPermits.AsNoTracking().Where(p => p.State == PermitToWorkPolicy.Submitted && vessels.Contains(p.VesselId) && !p.AuthorsJson.Contains(me)).Select(p => p.Id));
        if (MocEndpoints.CanReview(actor) || MocEndpoints.CanApprove(actor))
            await Add(db.MocRecords.AsNoTracking().Where(m => m.State == MocPolicy.InReview && vessels.Contains(m.VesselId) && !m.AuthorsJson.Contains(me) &&
                !db.MocDecisions.Any(d => d.MocId == m.Id && d.SubmittedRevision == m.SubmittedRevision && d.ActorId == id)).Select(m => m.Id));
        if (SafetyEventAccess.Reviewer(actor))
            await Add(db.SafetyInvestigations.AsNoTracking().Where(v => v.State == SafetyEventPolicy.Submitted && vessels.Contains(v.VesselId) && !v.AuthorsJson.Contains(me)).Select(v => v.EventId));
        if (RiskTemplateEndpoints.CanPublish(h, actor))
            await Add(db.RiskTemplateRevisions.AsNoTracking().Where(r => r.Status == "IN_REVIEW" && !r.AuthorsJson.Contains(me)).Select(r => r.TemplateId));
        return total;
    }

    // Submitted safety events not yet triaged, on vessels of the caller's scope (the same scope as the safety-event list).
    private static Task<int> UntriagedEvents(PoseidonDbContext db, TrustedActor actor, CancellationToken ct)
    {
        var vessels = actor.Scope(db.Vessels).Select(v => v.Id);
        return db.SafetyEvents.AsNoTracking().Where(e => e.State == SafetyEventPolicy.Submitted && vessels.Contains(e.VesselId)).Select(e => e.Id).Take(CountCap).CountAsync(ct);
    }

    private static Task<int> OwnTasks(PoseidonDbContext db, TrustedActor actor, DateTimeOffset now, CancellationToken ct) =>
        WorkflowEndpoints.OwnTasks(db, actor.Id, now).AsNoTracking().Take(CountCap).CountAsync(ct);
}
