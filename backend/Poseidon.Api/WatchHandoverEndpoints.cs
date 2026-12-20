using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;
using static Poseidon.Api.CrewComplianceEndpoints;

namespace Poseidon.Api;

// Rights and parts shared by the three voyage record families. Ships only: a tug answers like a vessel that does not exist.
internal static class VoyageAccess
{
    internal const int Limit = 50, PortCallLimit = 50;
    // 100 answers with notes, as RiskCommands allows for the other company rules.
    internal const int AnswerBytes = 524288;
    internal static bool Has(TrustedActor? a, string permission) => a != null && a.CanRead && a.CanSeeShip && a.Permissions.Contains(permission);
    // The write permission is never enough: the vessel itself has to be in the caller's edit scope.
    internal static bool Writes(TrustedActor? a, string read, string write, Guid vessel) => Has(a, read) && a!.HasWriteAttribution && a.Permissions.Contains(write) && a.CanEditVessel(vessel);
    internal static Task<bool> Ship(PoseidonDbContext db, TrustedActor a, Guid vessel, CancellationToken ct) =>
        a.Scope(db.Vessels.AsNoTracking()).AnyAsync(v => v.Id == vessel && v.Kind == VesselKind.Ship, ct);
    // key: the one query key this read knows; without it every query key is refused.
    internal static async Task<IResult?> Denied(HttpContext h, PoseidonDbContext db, string action, Guid vessel, bool permitted, string? key = null)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (!permitted) return await Fail(h, action, 403, "permission_denied");
        if (!await Ship(db, Actor(h)!, vessel, h.RequestAborted)) return await Fail(h, action, 404, "resource_not_found");
        return h.Request.Query.Any(q => key == null || q.Key != key) ? await Fail(h, action, 400, "invalid_query") : null;
    }
    internal static bool Utc(params DateTimeOffset?[] times) => times.All(t => t == null || t.Value.Offset == TimeSpan.Zero && t.Value.Year is >= 1900 and <= 2200);
    internal static bool Reason(string? reason, bool required) => Text(reason, 1000, required) && (reason == null || reason.Trim() == reason && reason.Length >= 3);
}

// 13.05 screen 130 watch-handover, 60.01 paragraph:310-337. The outgoing officer prepares and offers; a different account accepts or
// returns. An accepted revision is never edited: a correction is a new revision that needs both signatures again.
public static partial class WatchHandoverEndpoints
{
    private const string ReadAction = "WatchHandoverRead", WriteAction = "WatchHandoverCommand";

    public static void MapWatchHandovers(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/watch-handovers", (HttpContext h, PoseidonDbContext db) => Fleet(h, db)).RequireAuthorization("DirectoryRead").WithName("WatchHandoverFleetList").Produces<OperationFleetPage<WatchHandoverFleetRow>>();
        var g = app.MapGroup("/api/v1/vessels/{vessel:guid}/watch-handovers").RequireAuthorization("DirectoryRead");
        g.MapGet("", (Guid vessel, HttpContext h, PoseidonDbContext db) => Overview(vessel, h, db)).WithName("WatchHandoverOverview").Produces<WatchHandoverList>();
        g.MapPost("", (Guid vessel, HttpContext h, PoseidonDbContext db) => Save(vessel, h, db))
            .WithName("WatchHandoverSave").Accepts<WatchHandoverCommand>("application/json").Produces<CrewCommandOutcome>();
        g.MapGet("/{id:guid}", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => Detail(vessel, id, h, db)).WithName("WatchHandoverDetail").Produces<WatchHandoverView>();
        g.MapPost("/{id:guid}/state", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => State(vessel, id, h, db))
            .WithName("WatchHandoverState").Accepts<WatchHandoverStateCommand>("application/json").Produces<CrewCommandOutcome>();
    }

    internal static bool Reads(TrustedActor? a) => VoyageAccess.Has(a, WatchHandoverPolicy.ReadPermission);
    internal static bool Prepares(TrustedActor? a, Guid vessel) => VoyageAccess.Writes(a, WatchHandoverPolicy.ReadPermission, WatchHandoverPolicy.PreparePermission, vessel);
    // A signature needs exactly one human membership; an AI or a service may keep a draft but never offer, accept, return or correct.
    internal static bool Signs(HttpContext h, TrustedActor? a) => a != null && CertificateRenewalEndpoints.Human(h, a);
    private static bool Accepts(TrustedActor? a, Guid vessel) => VoyageAccess.Writes(a, WatchHandoverPolicy.ReadPermission, WatchHandoverPolicy.AcceptPermission, vessel);

    private static WatchHandoverContent Content(WatchHandoverRevision r) => new(r.Department, r.WatchStart, r.WatchEnd, r.OutgoingAssignmentId, r.IncomingAssignmentId, r.NavigationState,
        r.Traffic, r.Visibility, r.Machinery, r.OpenOperations, r.StandingOrders, r.Notes);
    private static string[] Missing(WatchHandoverRevision r) => WatchHandoverPolicy.Missing(r.WatchStart, r.WatchEnd, r.NavigationState, r.Machinery, r.OpenOperations, r.StandingOrders);
    private static WatchHandoverDto Dto(WatchHandover w, WatchHandoverRevision r, bool prepared, bool cancelled) => new(w.Id, w.State, w.Revision, w.AcceptedRevision, w.Version, Content(r), Missing(r), prepared, w.SavedAt, cancelled);

    // Handovers whose text this account ever wrote, offered or corrected, also before an earlier acceptance.
    private static async Task<HashSet<Guid>> Prepared(PoseidonDbContext db, Guid[] ids, Guid actor, CancellationToken ct) =>
        (await db.WatchHandoverRevisions.AsNoTracking().Where(r => ids.Contains(r.HandoverId) && r.ActorId == actor).Select(r => new { r.HandoverId, r.Action }).Distinct().ToArrayAsync(ct))
            .GroupBy(r => r.HandoverId).Where(g => !WatchHandoverPolicy.Independent(g.Select(r => (actor, r.Action)), actor)).Select(g => g.Key).ToHashSet();

    private static async Task<HashSet<Guid>> Cancelled(PoseidonDbContext db, Guid[] ids, CancellationToken ct) =>
        (await db.CancelledIds(RecordCancellationPolicy.WatchHandover).Where(id => ids.Contains(id)).ToArrayAsync(ct)).ToHashSet();

    private static async Task<IResult> Overview(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        var ct = h.RequestAborted; var actor = Actor(h);
        if (await VoyageAccess.Denied(h, db, ReadAction, vessel, Reads(actor)) is { } denied) return denied;
        var rows = await (from w in db.WatchHandovers.AsNoTracking().Where(x => x.VesselId == vessel)
                          join r in db.WatchHandoverRevisions.AsNoTracking() on new { w.TenantId, HandoverId = w.Id, w.Revision } equals new { r.TenantId, r.HandoverId, r.Revision }
                          orderby w.SavedAt descending, w.Id
                          select new { Head = w, Current = r }).Take(VoyageAccess.Limit + 1).ToArrayAsync(ct);
        var shown = rows.Take(VoyageAccess.Limit).ToArray();
        var prepared = await Prepared(db, shown.Select(x => x.Head.Id).ToArray(), actor!.Id, ct);
        var cancelled = await Cancelled(db, shown.Select(x => x.Head.Id).ToArray(), ct);
        // Names belong to the crew module. Without its read right the officers stay unnamed and the two signatures still count.
        var today = DateOnly.FromDateTime(Now(h).UtcDateTime); var crew = CrewRead(actor);
        var members = crew ? (await CrewPlanningEndpoints.Members(h, db, actor, vessel, new(today.AddDays(-30), today.AddDays(1)), ct)).Members : [];
        await Audit(h, ReadAction, "Success", vessel);
        return Results.Ok(new WatchHandoverList(vessel, shown.Select(x => Dto(x.Head, x.Current, prepared.Contains(x.Head.Id), cancelled.Contains(x.Head.Id))).ToArray(), rows.Length > shown.Length, crew ? "AVAILABLE" : "WITHHELD", members,
            Prepares(actor, vessel), Prepares(actor, vessel) && Signs(h, actor), Accepts(actor, vessel) && Signs(h, actor), WatchHandoverPolicy.Departments, WatchHandoverPolicy.NavigationStates, WatchHandoverPolicy.UnprovenSources));
    }

    private static async Task<IResult> Detail(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db)
    {
        var ct = h.RequestAborted; var actor = Actor(h);
        if (await VoyageAccess.Denied(h, db, ReadAction, vessel, Reads(actor)) is { } denied) return denied;
        var head = await db.WatchHandovers.AsNoTracking().SingleOrDefaultAsync(w => w.VesselId == vessel && w.Id == id, ct);
        if (head == null) return await Fail(h, ReadAction, 404, "resource_not_found");
        var history = await db.WatchHandoverRevisions.AsNoTracking().Where(r => r.HandoverId == id && r.Revision <= head.Revision).OrderByDescending(r => r.Revision).Take(VoyageAccess.Limit + 1).ToArrayAsync(ct);
        var prepared = await Prepared(db, [id], actor!.Id, ct); var cancelled = (await Cancelled(db, [id], ct)).Count > 0;
        await Audit(h, ReadAction, "Success", id);
        return Results.Ok(new WatchHandoverView(Dto(head, history[0], prepared.Contains(id), cancelled), history.Take(VoyageAccess.Limit).Select(r => new WatchHandoverRevisionDto(r.Revision, r.State, r.Action, r.Reason,
            r.StandingOrdersAcknowledged, r.TakenOverAt, r.ActorId, r.ActorId == actor.Id, r.SavedAt, Content(r))).ToArray(), history.Length > VoyageAccess.Limit,
            !cancelled && Prepares(actor, vessel), !cancelled && Prepares(actor, vessel) && Signs(h, actor), !cancelled && Accepts(actor, vessel) && Signs(h, actor)));
    }

    private static bool Valid(WatchHandoverContent c) => WatchHandoverPolicy.Departments.Contains(c.Department) && VoyageAccess.Utc(c.WatchStart, c.WatchEnd) && WatchHandoverPolicy.Window(c.WatchStart, c.WatchEnd) &&
        (c.NavigationState == null || WatchHandoverPolicy.NavigationStates.Contains(c.NavigationState)) && c.OutgoingAssignmentId != Guid.Empty && c.IncomingAssignmentId != Guid.Empty &&
        new[] { c.Traffic, c.Visibility, c.Machinery, c.OpenOperations, c.StandingOrders, c.Notes }.All(x => x == null || Text(x, 2000, true));

    private static WatchHandoverRevision Snapshot(WatchHandover w, string action, WatchHandoverContent c, string? reason, Guid actor) => new() {
        TenantId = w.TenantId, HandoverId = w.Id, VesselId = w.VesselId, Revision = w.Revision, State = w.State, Action = action, Department = c.Department, WatchStart = c.WatchStart, WatchEnd = c.WatchEnd,
        OutgoingAssignmentId = c.OutgoingAssignmentId, IncomingAssignmentId = c.IncomingAssignmentId, NavigationState = c.NavigationState, Traffic = c.Traffic, Visibility = c.Visibility, Machinery = c.Machinery,
        OpenOperations = c.OpenOperations, StandingOrders = c.StandingOrders, Notes = c.Notes, Reason = reason, ActorId = actor, SavedAt = w.SavedAt };

    private static Task<IResult> Save(Guid vessel, HttpContext h, PoseidonDbContext db) =>
        Command<WatchHandoverCommand>(h, db, WriteAction, "WatchHandoverSave", vessel, a => Prepares(a, vessel), new { }, c => c.Id != Guid.Empty && c.Content != null && Valid(c.Content),
            async (actor, command) => {
                var ct = h.RequestAborted; var c = command.Content;
                if (!await VoyageAccess.Ship(db, actor, vessel, ct)) return new(await Fail(h, WriteAction, 404, "resource_not_found"));
                var head = await db.WatchHandovers.SingleOrDefaultAsync(w => w.Id == command.Id, ct);
                if (head == null && command.ExpectedVersion != null || head != null && (head.VesselId != vessel || head.Version != command.ExpectedVersion))
                    return new(await Fail(h, WriteAction, 409, "version_conflict"));
                if (head != null && !WatchHandoverPolicy.Editable(head.State)) return new(await Fail(h, WriteAction, 409, "invalid_transition"));
                var assignments = new[] { c.OutgoingAssignmentId, c.IncomingAssignmentId }.OfType<Guid>().ToArray();
                // Crew records may only be named by someone who may read them. Officers already named in this record stay as they are.
                var kept = head == null ? null : await db.WatchHandoverRevisions.AsNoTracking().Where(r => r.HandoverId == head.Id && r.Revision == head.Revision).Select(r => new { r.OutgoingAssignmentId, r.IncomingAssignmentId }).SingleAsync(ct);
                if (assignments.Length > 0 && (kept == null || kept.OutgoingAssignmentId != c.OutgoingAssignmentId || kept.IncomingAssignmentId != c.IncomingAssignmentId)) {
                    var people = CrewRead(actor) ? await db.CrewAssignments.AsNoTracking().Where(a => a.VesselId == vessel && assignments.Contains(a.Id)).Select(a => new { a.Id, a.PersonId }).ToArrayAsync(ct) : [];
                    if (assignments.Any(id => people.All(p => p.Id != id))) return new(await Fail(h, WriteAction, 400, "linked_resource_unavailable"));
                    if (assignments.Length == 2 && people.Select(p => p.PersonId).Distinct().Count() != 2) return new(await Fail(h, WriteAction, 400, "same_person_handover"));
                }
                if (head == null) {
                    head = new() { TenantId = actor.TenantId, Id = command.Id, VesselId = vessel };
                    db.WatchHandovers.Add(head);
                } else head.Revision = checked(head.Revision + 1);
                head.State = WatchHandoverPolicy.Draft; head.Department = c.Department; head.WatchStart = c.WatchStart; head.WatchEnd = c.WatchEnd; head.SavedAt = Now(h);
                db.WatchHandoverRevisions.Add(Snapshot(head, WatchHandoverPolicy.Save, c, null, actor.Id));
                await db.SaveChangesAsync(ct);
                return new(null, head.Id, head.Revision, head.Version);
            });

    private static Task<IResult> State(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) =>
        Command<WatchHandoverStateCommand>(h, db, WriteAction, "WatchHandoverState", vessel, a => Prepares(a, vessel) || Accepts(a, vessel), new { id },
            c => WatchHandoverPolicy.Actions.Contains(c.Action) && VoyageAccess.Reason(c.Reason, WatchHandoverPolicy.NeedsReason(c.Action)) && VoyageAccess.Utc(c.TakenOverAt) &&
                (c.Action == WatchHandoverPolicy.Accept || c.TakenOverAt == null && !c.StandingOrdersAcknowledged),
            async (actor, command) => {
                var ct = h.RequestAborted; var relieving = WatchHandoverPolicy.Relieving(command.Action); var now = Now(h);
                if (!(relieving ? Accepts(actor, vessel) : Prepares(actor, vessel))) return new(await Fail(h, WriteAction, 403, "permission_denied"));
                if (!Signs(h, actor)) return new(await Fail(h, WriteAction, 403, "human_actor_required"));
                var head = await db.WatchHandovers.SingleOrDefaultAsync(w => w.VesselId == vessel && w.Id == id, ct);
                if (head == null || !await VoyageAccess.Ship(db, actor, vessel, ct)) return new(await Fail(h, WriteAction, 404, "resource_not_found"));
                if (head.Version != command.ExpectedVersion) return new(await Fail(h, WriteAction, 409, "version_conflict"));
                if (WatchHandoverPolicy.Next(head.State, command.Action) is not { } next) return new(await Fail(h, WriteAction, 409, "invalid_transition"));
                var current = await db.WatchHandoverRevisions.AsNoTracking().SingleAsync(r => r.HandoverId == id && r.Revision == head.Revision, ct);
                if (relieving && (await Prepared(db, [id], actor.Id, ct)).Count > 0) return new(await Fail(h, WriteAction, 403, "separation_of_duties"));
                if (command.Action == WatchHandoverPolicy.Offer) {
                    if (Missing(current).Length > 0) return new(await Fail(h, WriteAction, 400, "required_fields_missing"));
                    // A watch that has not started cannot be handed over; no future signature is stored.
                    if (current.WatchStart > now) return new(await Fail(h, WriteAction, 409, "watch_not_started"));
                }
                if (command.Action == WatchHandoverPolicy.Accept) {
                    if (!command.StandingOrdersAcknowledged) return new(await Fail(h, WriteAction, 400, "standing_orders_not_acknowledged"));
                    if (!WatchHandoverPolicy.TakenOver(command.TakenOverAt, current.WatchStart!.Value, now)) return new(await Fail(h, WriteAction, 400, "occurrence_time_invalid"));
                }
                head.Revision = checked(head.Revision + 1); head.State = next; head.SavedAt = now;
                if (command.Action == WatchHandoverPolicy.Accept) head.AcceptedRevision = head.Revision;
                var revision = Snapshot(head, command.Action, Content(current), command.Reason, actor.Id);
                revision.StandingOrdersAcknowledged = command.StandingOrdersAcknowledged; revision.TakenOverAt = command.TakenOverAt;
                db.WatchHandoverRevisions.Add(revision);
                await db.SaveChangesAsync(ct);
                return new(null, head.Id, head.Revision, head.Version);
            });
}
