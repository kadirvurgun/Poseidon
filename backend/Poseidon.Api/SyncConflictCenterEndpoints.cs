using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// DEV-035 / T-S4-003 (18.01 Backlog row 36, screen offline-conflict-center, /api/v1/sync/conflicts).
// Read-only material-conflict index across the existing offline sources. It lists only the CURRENT
// actor's own recorded MaterialConflict outcomes for one explicitly selected vessel in the actor's
// tenant/vessel scope, and only for sources whose ordinary read right the actor holds now. It never
// exposes captured/server field values (those stay behind each source's protected conflict detail,
// which re-checks current ownership), never resolves anything and never infers a device backlog.
// Resolution remains a new, reasoned, expected-version command through the owning source replay.
public sealed record SyncConflictItemDto(string Source, Guid ResourceId, string? ResourceKind, Guid EnrollmentId, Guid CommandId,
    uint BaseVersion, uint ServerVersionAtConflict, DateTimeOffset? CapturedAt, DateTimeOffset ReceivedAt, string State,
    Guid? ResolutionCommandId, string? ResolutionResult);
public sealed record SyncConflictSourceDto(string Source, string State);
public sealed record SyncConflictPageDto(Guid VesselId, DateTimeOffset ReadAt, SyncConflictSourceDto[] Sources,
    SyncConflictItemDto[] Items, int Offset, bool HasMore);
// OFF-08 (RAD-002-AC2): value-free reviewer row. Who captured it (account id and the person label under the crew identity
// policy), which record, when, and the state. No captured/server value, version, enrollment or resolution payload.
public sealed record SyncConflictReviewItemDto(string Source, Guid ResourceId, string? ResourceKind, Guid CommandId, Guid ActorId,
    string? ActorName, string ActorNameState, DateTimeOffset? CapturedAt, DateTimeOffset ReceivedAt, string State);
public sealed record SyncConflictReviewPageDto(Guid VesselId, DateTimeOffset ReadAt, string State, SyncConflictSourceDto[] Sources,
    SyncConflictReviewItemDto[] Items, int Offset, bool HasMore);
// OFF-08 QA (badge/list scope): the vessel-independent landing shape of the conflict center. CanReview is the caller's server
// capability for the reviewer list; Basis says whose open conflicts are counted ("Own" captures, or "AllActors" for a reviewer),
// the same rule as the shell badge. Vessels are the caller's scoped vessels with at least one open conflict (count capped at
// CountCap, ordered by count then id); nothing else (no record, actor or value) is disclosed.
public sealed record SyncConflictVesselOpenDto(Guid VesselId, int OpenCount);
public sealed record SyncConflictScopeDto(DateTimeOffset ReadAt, bool CanReview, string Basis, SyncConflictVesselOpenDto[] Vessels, bool HasMore);

internal sealed record SyncConflictRow(string Source, Guid ResourceId, string? ResourceKind, Guid EnrollmentId, Guid CommandId,
    uint BaseVersion, uint ServerVersion, DateTimeOffset? CapturedAt, DateTimeOffset ReceivedAt);
internal sealed record SyncConflictSuccessor(Guid EnrollmentId, Guid ParentCommandId, Guid CommandId, string Result);
// OFF-08: common projection of one source's offline outcome table (member-init so EF Core composes filters over it).
// Key is the chain key of the source (enrollment, or the tug operations snapshot).
internal sealed class SyncConflictOutcomeRow
{
    public Guid ActorId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Key { get; set; }
    public Guid CommandId { get; set; }
    public Guid? ParentCommandId { get; set; }
    public string Result { get; set; } = "";
    public Guid ResourceId { get; set; }
    public string? Kind { get; set; }
    public DateTimeOffset? CapturedAt { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
}

public static class SyncConflictCenterEndpoints
{
    internal const int PageSize = 25;
    internal const int MaxOffset = 1000;
    internal const string CrewSource = "crewAssignment", TugSource = "tugPlan", DailySource = "dailyRecord", WorkOrderSource = "workOrderEvidence";
    internal const string TugOperationsSource = "tugOperations"; // S10 WP-B DEV-092
    internal const string CertificateRenewalSource = "certificateRenewal";
    internal const string PermitToWorkSource = "permitToWork"; // OFF-05 RAD-001-AC2
    internal const string RiskAssessmentSource = "riskAssessment"; // OFF-06 RAD-001-AC3
    // OFF-08 RAD-002-AC2: offline safety event capture (DEV-060) only CREATES a new named draft with a client-generated id;
    // it never edits an existing server record, so no material conflict can arise. The source is listed as CreateOnly (never
    // "Included" with a silent zero); a refused capture stays retained in the safety event offline panel on the device.
    internal const string SafetyEventSource = "safetyEvent";
    internal const string CreateOnly = "CreateOnly";
    // OFF-08 RAD-002-AC2: shore/office reviewer right. Lists every actor's conflicts of the selected vessel, value-free, for the
    // sources whose ordinary read right the reviewer also holds. It is not a resolution right: a resolution is a signed successor
    // of the captured command from the capture owner's device enrollment (device key), so a reviewer can never resolve,
    // overwrite or discard another person's capture. Assigned individually by a tenant administrator (membership permissions
    // or a tenant role at the Settings "Approve" level); never part of a fixed role bundle.
    public const string ReviewPermission = "sync.conflict.review";
    internal static readonly string[] ReviewStates = ["Open", "Superseded", "Resolved"];

    public static void MapSyncConflictCenter(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/sync/conflicts", List)
            .RequireAuthorization("DirectoryRead").WithName("SyncConflictList").Produces<SyncConflictPageDto>()
            .Produces(400).Produces(401).Produces(403).Produces(404);
        app.MapGet("/api/v1/sync/conflicts/review", Review)
            .RequireAuthorization("DirectoryRead").WithName("SyncConflictReviewList").Produces<SyncConflictReviewPageDto>()
            .WithSummary("Value-free list of every actor's offline material conflicts on one vessel in the caller's scope (sync.conflict.review plus the source read right). Read-only; resolution stays with the capture owner.")
            .Produces(400).Produces(401).Produces(403).Produces(404);
        app.MapGet("/api/v1/sync/conflicts/scope", Scope)
            .RequireAuthorization("DirectoryRead").WithName("SyncConflictScope").Produces<SyncConflictScopeDto>()
            .WithSummary("Reviewer capability and the scoped vessels with open offline material conflicts (own captures, or every actor's for a sync.conflict.review reviewer). Counts only.")
            .Produces(400).Produces(401).Produces(403);
    }

    internal static bool Reviewer(TrustedActor a) => a.CanRead && a.Permissions.Contains(ReviewPermission);
    internal static bool SafetyEventReadable(TrustedActor a) => SafetyEventAccess.Any(a);

    internal static bool CrewReadable(TrustedActor a) => a.CanRead && a.Permissions.Contains("crew.read");
    internal static bool TugReadable(TrustedActor a) => a.CanReadTug;
    internal static bool DailyReadable(TrustedActor a, string kind) => DailyOperationsEndpoints.CanRead(a, kind);
    internal static bool WorkOrderReadable(TrustedActor a) => WorkOrderEndpoints.CanRead(a);
    // S10 WP-C DEV-066: own certificate renewal offline draft conflicts require the ordinary certificate read right.
    internal static bool CertificateRenewalReadable(TrustedActor a) => CertificateReader.Read(a);
    // OFF-05: own offline permit-to-work draft conflicts require the ordinary PTW read right.
    internal static bool PermitToWorkReadable(TrustedActor a) => PermitToWorkEndpoints.CanRead(a);
    // OFF-06: own offline risk assessment draft conflicts require the ordinary risk read right.
    internal static bool RiskAssessmentReadable(TrustedActor a) => RiskAssessmentEndpoints.CanRead(a);
    // Navigation (DEV-022 pattern): the destination is projected only when the list endpoint can return
    // at least one source for this actor, i.e. the same CanRead gate plus one currently readable source.
    internal static bool CanOpen(TrustedActor a) => a.CanRead &&
        (CrewReadable(a) || TugReadable(a) || DailyOperationsPolicy.Kinds.Any(k => DailyReadable(a, k)) || WorkOrderReadable(a) || CertificateRenewalReadable(a) || PermitToWorkReadable(a) || RiskAssessmentReadable(a));

    // Closed query: exactly one vesselId (canonical "D" GUID) and an optional bounded offset. Any other
    // member (for example a forged actorId/tenantId) is rejected instead of ignored.
    internal static bool TryQuery(IQueryCollection query, out Guid vessel, out int offset)
    {
        vessel = Guid.Empty; offset = 0;
        if (query.Any(q => q.Key is not ("vesselId" or "offset") || q.Value.Count != 1)) return false;
        if (!Guid.TryParseExact(query["vesselId"], "D", out vessel) || vessel == Guid.Empty) return false;
        if (query.ContainsKey("offset") && (!int.TryParse(query["offset"], NumberStyles.None, CultureInfo.InvariantCulture, out offset) ||
            offset > MaxOffset || offset % PageSize != 0)) return false;
        return true;
    }

    // Pure, deterministic projection: open conflicts first, then newest receipt, then a stable id order.
    // A MaterialConflict successor means the earlier conflict was superseded by a new conflict, which is
    // itself listed as Open; only a non-conflict successor (Committed / ServerRetained) is Resolved.
    internal static (SyncConflictItemDto[] Items, bool HasMore) Project(IEnumerable<SyncConflictRow> rows,
        IEnumerable<SyncConflictSuccessor> successors, int offset)
    {
        var next = successors.GroupBy(s => (s.EnrollmentId, s.ParentCommandId)).ToDictionary(g => g.Key, g => g.OrderBy(s => s.CommandId).First());
        var items = rows.Select(r => {
            next.TryGetValue((r.EnrollmentId, r.CommandId), out var s);
            var state = s == null ? "Open" : s.Result == "MaterialConflict" ? "Superseded" : "Resolved";
            return new SyncConflictItemDto(r.Source, r.ResourceId, r.ResourceKind, r.EnrollmentId, r.CommandId, r.BaseVersion, r.ServerVersion,
                r.CapturedAt, r.ReceivedAt, state, s?.CommandId, s?.Result);
        }).OrderBy(i => i.State == "Open" ? 0 : 1).ThenByDescending(i => i.ReceivedAt).ThenBy(i => i.CommandId).ToArray();
        return (items.Skip(offset).Take(PageSize).ToArray(), items.Length > offset + PageSize);
    }

    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db, ActorResolver actors, SecurityAudit audit, TimeProvider time)
    {
        async Task<IResult> Fail(int status, string result) {
            await audit.WriteAsync(h, "SyncConflictList", result); return Results.StatusCode(status);
        }
        var actor = actors.Resolve(h.User);
        if (actor == null || !actor.CanRead) return await Fail(403, "Denied");
        if (!TryQuery(h.Request.Query, out var vessel, out var offset)) return await Fail(400, "Invalid");
        if (!await actor.Scope(db.Vessels).AnyAsync(v => v.Id == vessel, h.RequestAborted)) return await Fail(404, "NotFound");
        var ct = h.RequestAborted; var bound = offset + PageSize + 1;
        var rows = new List<SyncConflictRow>(); var successors = new List<SyncConflictSuccessor>();
        var crew = CrewReadable(actor); var tug = TugReadable(actor);
        var dailyKinds = DailyOperationsPolicy.Kinds.Where(k => DailyReadable(actor, k)).ToArray();
        // Each source is bounded independently BEFORE the merge; the bound covers every row a page can show.
        if (crew) {
            var own = db.OfflineOutcomes.AsNoTracking().Where(o => o.ActorId == actor.Id && o.VesselId == vessel);
            rows.AddRange(await own.Where(o => o.Result == "MaterialConflict")
                .OrderBy(o => own.Any(s => s.EnrollmentId == o.EnrollmentId && s.ParentCommandId == o.CommandId) ? 1 : 0)
                .ThenByDescending(o => o.ReceivedAt).ThenBy(o => o.CommandId).Take(bound)
                .Select(o => new SyncConflictRow(CrewSource, o.AssignmentId, null, o.EnrollmentId, o.CommandId, o.BaseVersion, o.ServerVersion, o.CapturedAt, o.ReceivedAt))
                .ToArrayAsync(ct));
            var parents = rows.Where(r => r.Source == CrewSource).Select(r => r.CommandId).ToArray();
            successors.AddRange(await own.Where(o => o.ParentCommandId != null && parents.Contains(o.ParentCommandId.Value))
                .Select(o => new SyncConflictSuccessor(o.EnrollmentId, o.ParentCommandId!.Value, o.CommandId, o.Result)).ToArrayAsync(ct));
        }
        if (tug) {
            var own = db.TugOfflineOutcomes.AsNoTracking().Where(o => o.ActorId == actor.Id && o.VesselId == vessel);
            rows.AddRange(await own.Where(o => o.Result == "MaterialConflict")
                .OrderBy(o => own.Any(s => s.EnrollmentId == o.EnrollmentId && s.ParentCommandId == o.CommandId) ? 1 : 0)
                .ThenByDescending(o => o.ReceivedAt).ThenBy(o => o.CommandId).Take(bound)
                .Select(o => new SyncConflictRow(TugSource, o.JobId, null, o.EnrollmentId, o.CommandId, o.BaseVersion, o.ServerVersion, o.CapturedAt, o.ReceivedAt))
                .ToArrayAsync(ct));
            var parents = rows.Where(r => r.Source == TugSource).Select(r => r.CommandId).ToArray();
            successors.AddRange(await own.Where(o => o.ParentCommandId != null && parents.Contains(o.ParentCommandId.Value))
                .Select(o => new SyncConflictSuccessor(o.EnrollmentId, o.ParentCommandId!.Value, o.CommandId, o.Result)).ToArrayAsync(ct));
        }
        if (dailyKinds.Length > 0) {
            var own = db.DailyOfflineOutcomes.AsNoTracking().Where(o => o.ActorId == actor.Id && o.VesselId == vessel && dailyKinds.Contains(o.Kind));
            // Daily captures do not persist a client capture time on the outcome; it stays null (unknown), never invented.
            rows.AddRange(await own.Where(o => o.Result == "MaterialConflict")
                .OrderBy(o => own.Any(s => s.EnrollmentId == o.EnrollmentId && s.ParentCommandId == o.CommandId) ? 1 : 0)
                .ThenByDescending(o => o.ReceivedAt).ThenBy(o => o.CommandId).Take(bound)
                .Select(o => new SyncConflictRow(DailySource, o.RecordId, o.Kind, o.EnrollmentId, o.CommandId, o.BaseVersion, o.ServerVersion, (DateTimeOffset?)null, o.ReceivedAt))
                .ToArrayAsync(ct));
            var parents = rows.Where(r => r.Source == DailySource).Select(r => r.CommandId).ToArray();
            successors.AddRange(await own.Where(o => o.ParentCommandId != null && parents.Contains(o.ParentCommandId.Value))
                .Select(o => new SyncConflictSuccessor(o.EnrollmentId, o.ParentCommandId!.Value, o.CommandId, o.Result)).ToArrayAsync(ct));
        }
        var workOrders = WorkOrderReadable(actor);
        if (workOrders) {
            // DEV-057: material field conflicts of offline work order evidence (own captures only). OFF-07 QA: the closed operation
            // code (evidence capture or completion request) is the row kind, so the two conflict types stay distinguishable.
            var own = db.WorkOrderOfflineOutcomes.AsNoTracking().Where(o => o.ActorId == actor.Id && o.VesselId == vessel);
            rows.AddRange(await own.Where(o => o.Result == "MaterialConflict")
                .OrderBy(o => own.Any(s => s.EnrollmentId == o.EnrollmentId && s.ParentCommandId == o.CommandId) ? 1 : 0)
                .ThenByDescending(o => o.ReceivedAt).ThenBy(o => o.CommandId).Take(bound)
                .Select(o => new SyncConflictRow(WorkOrderSource, o.WorkOrderId, o.Operation, o.EnrollmentId, o.CommandId, o.BaseVersion, o.ServerVersion, (DateTimeOffset?)o.CapturedAt, o.ReceivedAt))
                .ToArrayAsync(ct));
            var parents = rows.Where(r => r.Source == WorkOrderSource).Select(r => r.CommandId).ToArray();
            successors.AddRange(await own.Where(o => o.ParentCommandId != null && parents.Contains(o.ParentCommandId.Value))
                .Select(o => new SyncConflictSuccessor(o.EnrollmentId, o.ParentCommandId!.Value, o.CommandId, o.Result)).ToArrayAsync(ct));
        }
        if (tug) {
            // DEV-092: briefing acknowledgement / execution observation / daily entry captures (own captures only).
            var own = db.TugOperationOfflineOutcomes.AsNoTracking().Where(o => o.ActorId == actor.Id && o.VesselId == vessel);
            rows.AddRange(await own.Where(o => o.Result == "MaterialConflict")
                .OrderBy(o => own.Any(s => s.SnapshotId == o.SnapshotId && s.ParentCommandId == o.CommandId) ? 1 : 0)
                .ThenByDescending(o => o.ReceivedAt).ThenBy(o => o.CommandId).Take(bound)
                .Select(o => new SyncConflictRow(TugOperationsSource, o.ResourceId, o.Operation, o.SnapshotId, o.CommandId, o.BaseVersion, o.ServerVersion, (DateTimeOffset?)o.CapturedAt, o.ReceivedAt))
                .ToArrayAsync(ct));
            var parents = rows.Where(r => r.Source == TugOperationsSource).Select(r => r.CommandId).ToArray();
            successors.AddRange(await own.Where(o => o.ParentCommandId != null && parents.Contains(o.ParentCommandId.Value))
                .Select(o => new SyncConflictSuccessor(o.SnapshotId, o.ParentCommandId!.Value, o.CommandId, o.Result)).ToArrayAsync(ct));
        }
        var renewals = CertificateRenewalReadable(actor);
        if (renewals) {
            // S10 WP-C DEV-066: material conflicts of offline certificate renewal drafts (own captures only).
            var own = db.CertificateRenewalOfflineOutcomes.AsNoTracking().Where(o => o.ActorId == actor.Id && o.VesselId == vessel);
            rows.AddRange(await own.Where(o => o.Result == "MaterialConflict")
                .OrderBy(o => own.Any(s => s.EnrollmentId == o.EnrollmentId && s.ParentCommandId == o.CommandId) ? 1 : 0)
                .ThenByDescending(o => o.ReceivedAt).ThenBy(o => o.CommandId).Take(bound)
                .Select(o => new SyncConflictRow(CertificateRenewalSource, o.RenewalId, null, o.EnrollmentId, o.CommandId, o.BaseVersion, o.ServerVersion, (DateTimeOffset?)o.CapturedAt, o.ReceivedAt))
                .ToArrayAsync(ct));
            var parents = rows.Where(r => r.Source == CertificateRenewalSource).Select(r => r.CommandId).ToArray();
            successors.AddRange(await own.Where(o => o.ParentCommandId != null && parents.Contains(o.ParentCommandId.Value))
                .Select(o => new SyncConflictSuccessor(o.EnrollmentId, o.ParentCommandId!.Value, o.CommandId, o.Result)).ToArrayAsync(ct));
        }
        var permits = PermitToWorkReadable(actor);
        if (permits) {
            // OFF-05 RAD-001-AC2: material conflicts of offline permit-to-work draft captures (own captures only).
            var own = db.PermitToWorkOfflineOutcomes.AsNoTracking().Where(o => o.ActorId == actor.Id && o.VesselId == vessel);
            rows.AddRange(await own.Where(o => o.Result == "MaterialConflict")
                .OrderBy(o => own.Any(s => s.EnrollmentId == o.EnrollmentId && s.ParentCommandId == o.CommandId) ? 1 : 0)
                .ThenByDescending(o => o.ReceivedAt).ThenBy(o => o.CommandId).Take(bound)
                .Select(o => new SyncConflictRow(PermitToWorkSource, o.PermitId, o.Operation, o.EnrollmentId, o.CommandId, o.BaseVersion, o.ServerVersion, (DateTimeOffset?)o.CapturedAt, o.ReceivedAt))
                .ToArrayAsync(ct));
            var parents = rows.Where(r => r.Source == PermitToWorkSource).Select(r => r.CommandId).ToArray();
            successors.AddRange(await own.Where(o => o.ParentCommandId != null && parents.Contains(o.ParentCommandId.Value))
                .Select(o => new SyncConflictSuccessor(o.EnrollmentId, o.ParentCommandId!.Value, o.CommandId, o.Result)).ToArrayAsync(ct));
        }
        var assessments = RiskAssessmentReadable(actor);
        if (assessments) {
            // OFF-06 RAD-001-AC3: material conflicts of offline risk assessment draft captures (own captures only).
            var own = db.RiskAssessmentOfflineOutcomes.AsNoTracking().Where(o => o.ActorId == actor.Id && o.VesselId == vessel);
            rows.AddRange(await own.Where(o => o.Result == "MaterialConflict")
                .OrderBy(o => own.Any(s => s.EnrollmentId == o.EnrollmentId && s.ParentCommandId == o.CommandId) ? 1 : 0)
                .ThenByDescending(o => o.ReceivedAt).ThenBy(o => o.CommandId).Take(bound)
                .Select(o => new SyncConflictRow(RiskAssessmentSource, o.AssessmentId, o.Operation, o.EnrollmentId, o.CommandId, o.BaseVersion, o.ServerVersion, (DateTimeOffset?)o.CapturedAt, o.ReceivedAt))
                .ToArrayAsync(ct));
            var parents = rows.Where(r => r.Source == RiskAssessmentSource).Select(r => r.CommandId).ToArray();
            successors.AddRange(await own.Where(o => o.ParentCommandId != null && parents.Contains(o.ParentCommandId.Value))
                .Select(o => new SyncConflictSuccessor(o.EnrollmentId, o.ParentCommandId!.Value, o.CommandId, o.Result)).ToArrayAsync(ct));
        }
        var (items, more) = Project(rows, successors, offset);
        SyncConflictSourceDto[] sources = [
            new(CrewSource, crew ? "Included" : "NotPermitted"),
            new(TugSource, tug ? "Included" : "NotPermitted"),
            new(DailySource, dailyKinds.Length == DailyOperationsPolicy.Kinds.Length ? "Included" : dailyKinds.Length > 0 ? "Partial" : "NotPermitted"),
            new(WorkOrderSource, workOrders ? "Included" : "NotPermitted"),
            new(TugOperationsSource, tug ? "Included" : "NotPermitted"),
            new(CertificateRenewalSource, renewals ? "Included" : "NotPermitted"),
            new(PermitToWorkSource, permits ? "Included" : "NotPermitted"),
            new(RiskAssessmentSource, assessments ? "Included" : "NotPermitted"),
            new(SafetyEventSource, SafetyEventReadable(actor) ? CreateOnly : "NotPermitted")];
        await audit.WriteAsync(h, "SyncConflictList", "Success", resourceId: vessel);
        return Results.Ok(new SyncConflictPageDto(vessel, time.GetUtcNow(), sources, items, offset, more));
    }

    // ---- OFF-08 reviewer list -------------------------------------------------------------------------------------------

    // Closed query: vesselId (canonical "D"), a required state filter and an optional bounded offset. Anything else
    // (an actor, tenant or source selector) is rejected instead of ignored.
    internal static bool TryReviewQuery(IQueryCollection query, out Guid vessel, out string state, out int offset)
    {
        vessel = Guid.Empty; state = ""; offset = 0;
        if (query.Any(q => q.Key is not ("vesselId" or "state" or "offset") || q.Value.Count != 1)) return false;
        if (!Guid.TryParseExact(query["vesselId"], "D", out vessel) || vessel == Guid.Empty) return false;
        var requested = query["state"].ToString();
        if (!ReviewStates.Contains(requested, StringComparer.Ordinal)) return false;
        state = requested;
        if (query.ContainsKey("offset") && (!int.TryParse(query["offset"], NumberStyles.None, CultureInfo.InvariantCulture, out offset) ||
            offset > MaxOffset || offset % PageSize != 0)) return false;
        return true;
    }

    // Every offline outcome table the reviewer may read, projected to one shape. A source without the ordinary read right is absent.
    internal static IEnumerable<(string Source, IQueryable<SyncConflictOutcomeRow> Rows)> ReviewSources(PoseidonDbContext db, TrustedActor a)
    {
        if (CrewReadable(a)) yield return (CrewSource, db.OfflineOutcomes.AsNoTracking().Select(o => new SyncConflictOutcomeRow { ActorId = o.ActorId, VesselId = o.VesselId,
            Key = o.EnrollmentId, CommandId = o.CommandId, ParentCommandId = o.ParentCommandId, Result = o.Result, ResourceId = o.AssignmentId, Kind = null,
            CapturedAt = o.CapturedAt, ReceivedAt = o.ReceivedAt }));
        if (TugReadable(a)) yield return (TugSource, db.TugOfflineOutcomes.AsNoTracking().Select(o => new SyncConflictOutcomeRow { ActorId = o.ActorId, VesselId = o.VesselId,
            Key = o.EnrollmentId, CommandId = o.CommandId, ParentCommandId = o.ParentCommandId, Result = o.Result, ResourceId = o.JobId, Kind = null,
            CapturedAt = o.CapturedAt, ReceivedAt = o.ReceivedAt }));
        var kinds = DailyOperationsPolicy.Kinds.Where(k => DailyReadable(a, k)).ToArray();
        // Daily captures do not persist a client capture time on the outcome; it stays null (unknown), never invented.
        if (kinds.Length > 0) yield return (DailySource, db.DailyOfflineOutcomes.AsNoTracking().Where(o => kinds.Contains(o.Kind)).Select(o => new SyncConflictOutcomeRow {
            ActorId = o.ActorId, VesselId = o.VesselId, Key = o.EnrollmentId, CommandId = o.CommandId, ParentCommandId = o.ParentCommandId, Result = o.Result,
            ResourceId = o.RecordId, Kind = o.Kind, CapturedAt = null, ReceivedAt = o.ReceivedAt }));
        if (WorkOrderReadable(a)) yield return (WorkOrderSource, db.WorkOrderOfflineOutcomes.AsNoTracking().Select(o => new SyncConflictOutcomeRow { ActorId = o.ActorId,
            VesselId = o.VesselId, Key = o.EnrollmentId, CommandId = o.CommandId, ParentCommandId = o.ParentCommandId, Result = o.Result, ResourceId = o.WorkOrderId,
            Kind = o.Operation, CapturedAt = o.CapturedAt, ReceivedAt = o.ReceivedAt }));
        if (TugReadable(a)) yield return (TugOperationsSource, db.TugOperationOfflineOutcomes.AsNoTracking().Select(o => new SyncConflictOutcomeRow { ActorId = o.ActorId,
            VesselId = o.VesselId, Key = o.SnapshotId, CommandId = o.CommandId, ParentCommandId = o.ParentCommandId, Result = o.Result, ResourceId = o.ResourceId,
            Kind = o.Operation, CapturedAt = o.CapturedAt, ReceivedAt = o.ReceivedAt }));
        if (CertificateRenewalReadable(a)) yield return (CertificateRenewalSource, db.CertificateRenewalOfflineOutcomes.AsNoTracking().Select(o => new SyncConflictOutcomeRow {
            ActorId = o.ActorId, VesselId = o.VesselId, Key = o.EnrollmentId, CommandId = o.CommandId, ParentCommandId = o.ParentCommandId, Result = o.Result,
            ResourceId = o.RenewalId, Kind = null, CapturedAt = o.CapturedAt, ReceivedAt = o.ReceivedAt }));
        if (PermitToWorkReadable(a)) yield return (PermitToWorkSource, db.PermitToWorkOfflineOutcomes.AsNoTracking().Select(o => new SyncConflictOutcomeRow {
            ActorId = o.ActorId, VesselId = o.VesselId, Key = o.EnrollmentId, CommandId = o.CommandId, ParentCommandId = o.ParentCommandId, Result = o.Result,
            ResourceId = o.PermitId, Kind = o.Operation, CapturedAt = o.CapturedAt, ReceivedAt = o.ReceivedAt }));
        if (RiskAssessmentReadable(a)) yield return (RiskAssessmentSource, db.RiskAssessmentOfflineOutcomes.AsNoTracking().Select(o => new SyncConflictOutcomeRow {
            ActorId = o.ActorId, VesselId = o.VesselId, Key = o.EnrollmentId, CommandId = o.CommandId, ParentCommandId = o.ParentCommandId, Result = o.Result,
            ResourceId = o.AssessmentId, Kind = o.Operation, CapturedAt = o.CapturedAt, ReceivedAt = o.ReceivedAt }));
    }

    internal const string Conflict = "MaterialConflict";

    // Open conflicts among already scoped rows (vessel/actor filters applied by the caller): a MaterialConflict outcome with no
    // successor in the same chain (key) of the same capture owner. Shared by the shell badge and the landing scope.
    internal static IQueryable<SyncConflictOutcomeRow> OpenConflictsOf(IQueryable<SyncConflictOutcomeRow> scoped) =>
        scoped.Where(o => o.Result == Conflict && !scoped.Any(s => s.Key == o.Key && s.ActorId == o.ActorId && s.ParentCommandId == o.CommandId));

    // The same state rule as Project: Open has no successor; Superseded has a MaterialConflict successor; Resolved has a
    // successor and none of them is a new conflict. actor == null lists every actor (reviewer), otherwise only that actor.
    internal static IQueryable<SyncConflictOutcomeRow> InState(IQueryable<SyncConflictOutcomeRow> rows, Guid vessel, Guid? actor, string state)
    {
        var scoped = actor is { } only ? rows.Where(o => o.VesselId == vessel && o.ActorId == only) : rows.Where(o => o.VesselId == vessel);
        var conflicts = scoped.Where(o => o.Result == Conflict);
        return state switch
        {
            "Open" => conflicts.Where(o => !scoped.Any(s => s.Key == o.Key && s.ActorId == o.ActorId && s.ParentCommandId == o.CommandId)),
            "Superseded" => conflicts.Where(o => scoped.Any(s => s.Key == o.Key && s.ActorId == o.ActorId && s.ParentCommandId == o.CommandId && s.Result == Conflict)),
            _ => conflicts.Where(o => scoped.Any(s => s.Key == o.Key && s.ActorId == o.ActorId && s.ParentCommandId == o.CommandId) &&
                !scoped.Any(s => s.Key == o.Key && s.ActorId == o.ActorId && s.ParentCommandId == o.CommandId && s.Result == Conflict)),
        };
    }

    internal static SyncConflictSourceDto[] ReviewSourceStates(TrustedActor a)
    {
        var daily = DailyOperationsPolicy.Kinds.Count(k => DailyReadable(a, k));
        return [
            new(CrewSource, CrewReadable(a) ? "Included" : "NotPermitted"),
            new(TugSource, TugReadable(a) ? "Included" : "NotPermitted"),
            new(DailySource, daily == DailyOperationsPolicy.Kinds.Length ? "Included" : daily > 0 ? "Partial" : "NotPermitted"),
            new(WorkOrderSource, WorkOrderReadable(a) ? "Included" : "NotPermitted"),
            new(TugOperationsSource, TugReadable(a) ? "Included" : "NotPermitted"),
            new(CertificateRenewalSource, CertificateRenewalReadable(a) ? "Included" : "NotPermitted"),
            new(PermitToWorkSource, PermitToWorkReadable(a) ? "Included" : "NotPermitted"),
            new(RiskAssessmentSource, RiskAssessmentReadable(a) ? "Included" : "NotPermitted"),
            new(SafetyEventSource, SafetyEventReadable(a) ? CreateOnly : "NotPermitted")];
    }

    internal sealed record ReviewRow(string Source, SyncConflictOutcomeRow Row);

    // Pure, deterministic merge of the per-source bounded reads: newest receipt first, then command id, then source (two sources
    // may in theory reuse a command id). The page is the window [offset, offset + PageSize); HasMore only when a later row exists.
    internal static (ReviewRow[] Page, bool HasMore) ReviewPage(IEnumerable<ReviewRow> rows, int offset)
    {
        var ordered = rows.OrderByDescending(r => r.Row.ReceivedAt).ThenBy(r => r.Row.CommandId).ThenBy(r => r.Source, StringComparer.Ordinal).ToArray();
        return (ordered.Skip(offset).Take(PageSize).ToArray(), ordered.Length > offset + PageSize);
    }

    // Per-vessel open counts of the caller's scope; the pure merge caps each vessel and the list (deterministic order).
    internal const int ScopeVesselCap = 50;
    internal static (SyncConflictVesselOpenDto[] Vessels, bool HasMore) ScopeVessels(IEnumerable<(Guid VesselId, int Count)> counts)
    {
        var merged = counts.GroupBy(c => c.VesselId).Select(g => new SyncConflictVesselOpenDto(g.Key, Math.Min(g.Sum(c => c.Count), WorkspaceBadgeEndpoints.CountCap)))
            .Where(v => v.OpenCount > 0).OrderByDescending(v => v.OpenCount).ThenBy(v => v.VesselId).ToArray();
        return (merged.Take(ScopeVesselCap).ToArray(), merged.Length > ScopeVesselCap);
    }

    private static async Task<IResult> Scope(HttpContext h, PoseidonDbContext db, ActorResolver actors, SecurityAudit audit, TimeProvider time)
    {
        h.Response.Headers.CacheControl = "no-store";
        // Closed query: no vessel, actor or tenant selector is accepted from the client.
        if (h.Request.Query.Count != 0) { await audit.WriteAsync(h, "SyncConflictScope", "Invalid"); return Results.StatusCode(400); }
        var actor = actors.Resolve(h.User);
        if (actor == null || !actor.CanRead || db.TenantId != actor.TenantId) { await audit.WriteAsync(h, "SyncConflictScope", "Denied"); return Results.StatusCode(403); }
        var ct = h.RequestAborted; var reviewer = Reviewer(actor); var vessels = actor.Scope(db.Vessels).Select(v => v.Id);
        var counts = new List<(Guid, int)>();
        foreach (var (_, rows) in ReviewSources(db, actor))
        {
            var scoped = reviewer ? rows.Where(o => vessels.Contains(o.VesselId)) : rows.Where(o => o.ActorId == actor.Id && vessels.Contains(o.VesselId));
            var grouped = await OpenConflictsOf(scoped).Select(o => o.VesselId).GroupBy(v => v).Select(g => new { g.Key, Count = g.Count() }).ToArrayAsync(ct);
            counts.AddRange(grouped.Select(g => (g.Key, g.Count)));
        }
        var (listed, more) = ScopeVessels(counts);
        await audit.WriteAsync(h, "SyncConflictScope", "Success");
        return Results.Ok(new SyncConflictScopeDto(time.GetUtcNow(), reviewer, reviewer ? "AllActors" : "Own", listed, more));
    }

    private static async Task<IResult> Review(HttpContext h, PoseidonDbContext db, ActorResolver actors, SecurityAudit audit, TimeProvider time)
    {
        h.Response.Headers.CacheControl = "no-store";
        async Task<IResult> Fail(int status, string result) {
            await audit.WriteAsync(h, "SyncConflictReview", result); return Results.StatusCode(status);
        }
        var actor = actors.Resolve(h.User);
        if (actor == null || !Reviewer(actor) || db.TenantId != actor.TenantId) return await Fail(403, "Denied");
        if (!TryReviewQuery(h.Request.Query, out var vessel, out var state, out var offset)) return await Fail(400, "Invalid");
        // Vessel scope of the reviewer in the active tenant (tenant query filter plus the actor's vessel grants).
        if (!await actor.Scope(db.Vessels).AnyAsync(v => v.Id == vessel, h.RequestAborted)) return await Fail(404, "NotFound");
        var ct = h.RequestAborted; var bound = offset + PageSize + 1; var rows = new List<ReviewRow>();
        // Each source is bounded independently BEFORE the merge; the bound covers every row a page can show.
        foreach (var (source, query) in ReviewSources(db, actor))
            rows.AddRange((await InState(query, vessel, null, state).OrderByDescending(o => o.ReceivedAt).ThenBy(o => o.CommandId).Take(bound).ToArrayAsync(ct))
                .Select(r => new ReviewRow(source, r)));
        var (page, hasMore) = ReviewPage(rows, offset);
        var labels = await AccountPersonLabels.ResolveAsync(h, db, actor, page.Select(r => r.Row.ActorId), ct);
        var items = page.Select(r => {
            var label = labels.TryGetValue(r.Row.ActorId, out var l) ? l : new AccountPersonLabelDto(r.Row.ActorId, null, AccountPersonLabels.Unavailable);
            return new SyncConflictReviewItemDto(r.Source, r.Row.ResourceId, r.Row.Kind, r.Row.CommandId, r.Row.ActorId, label.DisplayName, label.NameState,
                r.Row.CapturedAt, r.Row.ReceivedAt, state);
        }).ToArray();
        await audit.WriteAsync(h, "SyncConflictReview", "Success", resourceId: vessel);
        return Results.Ok(new SyncConflictReviewPageDto(vessel, time.GetUtcNow(), state, ReviewSourceStates(actor), items, offset, hasMore));
    }
}
