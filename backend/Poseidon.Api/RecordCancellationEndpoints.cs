using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;
using static Poseidon.Api.CrewComplianceEndpoints;

namespace Poseidon.Api;

[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record RecordCancellationCommand([property: System.Text.Json.Serialization.JsonRequired] uint ExpectedVersion, [property: System.Text.Json.Serialization.JsonRequired] string Reason);
public sealed record RecordCancellationDto(long RecordRevision, string Reason, Guid ActorId, bool ByCurrentActor, DateTimeOffset CancelledAt);
// CanCancel: this reader may cancel the record in its present state. Refusal: why the state of the record does not allow it (closed code).
public sealed record RecordCancellationView(Guid RecordId, Guid VesselId, string Module, uint Version, bool CanCancel, string? Refusal, RecordCancellationDto? Cancellation);

// UX-OPS-REMOVE (product owner 15.12.2026): "delete" of an operational record is an audited cancellation with a reason. One command for
// the record families that have no such step of their own; the rules of each family are in RecordCancellationPolicy. The record row is not
// changed: the cancellation is its own immutable row, and the audited SaveChanges path refuses every later step on the record.
public static class RecordCancellationEndpoints
{
    private const string ReadAction = "RecordCancellationRead", WriteAction = "RecordCancellationCommand";
    private const string Route = "/api/v1/vessels/{vessel:guid}/record-cancellations/{module}/{id:guid}";

    public static void MapRecordCancellations(this IEndpointRouteBuilder app)
    {
        app.MapGet(Route, (Guid vessel, string module, Guid id, HttpContext h, PoseidonDbContext db) => Detail(vessel, module, id, h, db)).RequireAuthorization("DirectoryRead")
            .WithName("RecordCancellationRead").Produces<RecordCancellationView>();
        app.MapPost(Route, (Guid vessel, string module, Guid id, HttpContext h, PoseidonDbContext db) => Cancel(vessel, module, id, h, db)).RequireAuthorization("DirectoryRead")
            .WithName("RecordCancellationCreate").Accepts<RecordCancellationCommand>("application/json").Produces<CrewCommandOutcome>();
    }

    // The read and the write right are those of the module that owns the record; there is no separate right to cancel.
    internal static bool Reads(TrustedActor? a, string? module) => module switch {
        RecordCancellationPolicy.WorkOrder => WorkOrderEndpoints.CanRead(a), RecordCancellationPolicy.Defect => DefectEndpoints.CanRead(a),
        RecordCancellationPolicy.Noon or RecordCancellationPolicy.Deck or RecordCancellationPolicy.Engine => DailyOperationsEndpoints.CanRead(a, module),
        RecordCancellationPolicy.Port or RecordCancellationPolicy.Fuel => ShipOperationsEndpoints.CanRead(a, module),
        RecordCancellationPolicy.Downtime => OperationalDowntimeEndpoints.CanRead(a), RecordCancellationPolicy.WatchHandover => WatchHandoverEndpoints.Reads(a), _ => false };
    private static bool Writes(TrustedActor? a, string? module, Guid vessel) => module switch {
        RecordCancellationPolicy.WorkOrder => WorkOrderEndpoints.CanWrite(a, vessel), RecordCancellationPolicy.Defect => DefectEndpoints.CanWrite(a, vessel),
        RecordCancellationPolicy.Noon or RecordCancellationPolicy.Deck or RecordCancellationPolicy.Engine => DailyOperationsEndpoints.CanWrite(a, module, vessel),
        RecordCancellationPolicy.Port or RecordCancellationPolicy.Fuel => ShipOperationsEndpoints.CanWrite(a, module, vessel),
        RecordCancellationPolicy.Downtime => OperationalDowntimeEndpoints.CanWrite(a, vessel), RecordCancellationPolicy.WatchHandover => WatchHandoverEndpoints.Prepares(a, vessel), _ => false };
    // A person cancels. An integration or an assistant may write a draft, but it never takes a record out of use.
    internal static bool Cancels(HttpContext h, TrustedActor? a, string? module, Guid vessel) => Writes(a, module, vessel) && CertificateRenewalEndpoints.Human(h, a!);

    // Daily logs of a tug are read with the tug logs of the cross-fleet mode only, as in their own module.
    private static Task<bool> Visible(PoseidonDbContext db, TrustedActor a, string module, Guid vessel, CancellationToken ct) =>
        module is RecordCancellationPolicy.Noon or RecordCancellationPolicy.Deck or RecordCancellationPolicy.Engine ? DailyOperationsEndpoints.ModuleVessels(db, a).AnyAsync(v => v.Id == vessel, ct) : InScope(db, a, vessel, ct);
    private sealed record Head(Guid Id, long Revision, uint Version);
    private static Task<Head?> Find(PoseidonDbContext db, string module, Guid vessel, Guid id, CancellationToken ct) => (module switch {
        RecordCancellationPolicy.WorkOrder => db.WorkOrders.Where(r => r.VesselId == vessel && r.Id == id).Select(r => new Head(r.Id, r.Revision, r.Version)),
        RecordCancellationPolicy.Defect => db.Defects.Where(r => r.VesselId == vessel && r.Id == id).Select(r => new Head(r.Id, r.Revision, r.Version)),
        RecordCancellationPolicy.WatchHandover => db.WatchHandovers.Where(r => r.VesselId == vessel && r.Id == id).Select(r => new Head(r.Id, r.Revision, r.Version)),
        RecordCancellationPolicy.Port or RecordCancellationPolicy.Fuel => db.ShipOperations.Where(r => r.VesselId == vessel && r.Id == id && r.Kind == module).Select(r => new Head(r.Id, r.Revision, r.Version)),
        RecordCancellationPolicy.Downtime => db.Downtimes.Where(r => r.VesselId == vessel && r.Id == id).Select(r => new Head(r.Id, r.Revision, r.Version)),
        _ => db.DailyOperations.Where(r => r.VesselId == vessel && r.Id == id && r.Kind == module).Select(r => new Head(r.Id, r.Revision, r.Version))
    }).SingleOrDefaultAsync(ct);

    private static Task<Guid[]> Vessels(PoseidonDbContext db, string module, Guid[] ids, CancellationToken ct) => (module switch {
        RecordCancellationPolicy.WorkOrder => db.WorkOrders.Where(r => ids.Contains(r.Id)).Select(r => r.VesselId),
        RecordCancellationPolicy.Defect => db.Defects.Where(r => ids.Contains(r.Id)).Select(r => r.VesselId),
        RecordCancellationPolicy.WatchHandover => db.WatchHandovers.Where(r => ids.Contains(r.Id)).Select(r => r.VesselId),
        RecordCancellationPolicy.Port or RecordCancellationPolicy.Fuel => db.ShipOperations.Where(r => ids.Contains(r.Id)).Select(r => r.VesselId),
        RecordCancellationPolicy.Downtime => db.Downtimes.Where(r => ids.Contains(r.Id)).Select(r => r.VesselId),
        _ => db.DailyOperations.Where(r => ids.Contains(r.Id)).Select(r => r.VesselId)
    }).Distinct().ToArrayAsync(ct);

    // Why each record is not cancelled in its present state; null: it can be. A list reads it once for its page and the command reads it again.
    internal static async Task<Dictionary<Guid, string?>> Refusals(PoseidonDbContext db, string module, Guid[] ids, CancellationToken ct)
    {
        var result = new Dictionary<Guid, string?>(); if (ids.Length == 0) return result;
        var linked = await RecordCancellationLinks.Live(db, module, ids, await Vessels(db, module, ids, ct), ct);
        switch (module) {
            case RecordCancellationPolicy.WorkOrder: {
                var released = (await db.WorkOrderExecutions.AsNoTracking().Where(x => ids.Contains(x.WorkOrderId)).Select(x => x.WorkOrderId).ToArrayAsync(ct)).ToHashSet();
                var revisions = (await db.WorkOrderRevisions.AsNoTracking().Where(r => ids.Contains(r.WorkOrderId)).Select(r => new { r.WorkOrderId, r.FieldsJson }).ToArrayAsync(ct)).ToLookup(r => r.WorkOrderId, r => r.FieldsJson);
                foreach (var id in ids) result[id] = Try(() => RecordCancellationPolicy.WorkOrderRefusal(released.Contains(id), linked.Contains(id), revisions[id].Select(WorkOrderPolicy.ReadFields).ToArray()));
                break; }
            case RecordCancellationPolicy.Defect: {
                var started = (await db.DefectLifecycles.AsNoTracking().Where(x => ids.Contains(x.DefectId)).Select(x => x.DefectId).ToArrayAsync(ct)).ToHashSet();
                var revisions = (await db.DefectRevisions.AsNoTracking().Where(r => ids.Contains(r.DefectId)).OrderBy(r => r.Revision).Select(r => new { r.DefectId, r.FieldsJson }).ToArrayAsync(ct)).ToLookup(r => r.DefectId, r => r.FieldsJson);
                foreach (var id in ids) result[id] = Try(() => { var all = revisions[id].Select(DefectPolicy.ReadFields).ToArray();
                    return all.Length == 0 ? RecordCancellationPolicy.Holds : RecordCancellationPolicy.DefectRefusal(started.Contains(id), linked.Contains(id), all[^1], all); });
                break; }
            case RecordCancellationPolicy.WatchHandover: {
                var returned = (await db.WatchHandoverRevisions.AsNoTracking().Where(r => ids.Contains(r.HandoverId) && r.Action == WatchHandoverPolicy.Return).Select(r => r.HandoverId).Distinct().ToArrayAsync(ct)).ToHashSet();
                foreach (var w in await db.WatchHandovers.AsNoTracking().Where(w => ids.Contains(w.Id)).Select(w => new { w.Id, w.State, w.AcceptedRevision }).ToArrayAsync(ct))
                    result[w.Id] = RecordCancellationPolicy.HandoverRefusal(w.State, w.AcceptedRevision, returned.Contains(w.Id));
                break; }
            case RecordCancellationPolicy.Port:
                foreach (var p in await db.ShipOperations.AsNoTracking().Where(p => ids.Contains(p.Id)).Select(p => new { p.Id, p.SofState, p.FinalRevision }).ToArrayAsync(ct))
                    result[p.Id] = RecordCancellationPolicy.PortRefusal(p.SofState, p.FinalRevision);
                break;
            // A fuel entry is a declared draft without a sign-off, and no other record can name it; its figures leave the ledger with it.
            case RecordCancellationPolicy.Fuel: foreach (var id in ids) result[id] = null; break;
            case RecordCancellationPolicy.Downtime: {
                var verified = (await db.ShipOpsLifecycleEvents.AsNoTracking().Where(e => e.Module == "Downtime" && e.Action == ShipOperationsLifecycle.Verify && ids.Contains(e.RecordId)).Select(e => e.RecordId).ToArrayAsync(ct)).ToHashSet();
                foreach (var d in await db.Downtimes.AsNoTracking().Where(d => ids.Contains(d.Id)).Select(d => new { d.Id, d.ClosureState, d.ClaimEvidenceJson }).ToArrayAsync(ct))
                    result[d.Id] = RecordCancellationPolicy.DowntimeRefusal(d.ClosureState, verified.Contains(d.Id), d.ClaimEvidenceJson != null);
                break; }
            default: {
                var reviewed = (await db.DailyReviewEvents.AsNoTracking().Where(e => e.Kind == module && ids.Contains(e.RecordId)).Select(e => e.RecordId).Distinct().ToArrayAsync(ct)).ToHashSet();
                // A started approval run is a submission of the log: the run is ended first.
                var subject = module == RecordCancellationPolicy.Deck ? "DECK_LOG" : module == RecordCancellationPolicy.Engine ? "ENGINE_LOG" : null;
                var running = subject == null ? [] : (await db.WorkflowInstances.AsNoTracking().Where(i => i.SubjectType == subject && i.EndedAt == null && ids.Contains(i.SubjectId)).Select(i => i.SubjectId).ToArrayAsync(ct)).ToHashSet();
                foreach (var id in ids) result[id] = RecordCancellationPolicy.DailyRefusal(reviewed.Contains(id), running.Contains(id));
                break; }
        }
        // The same rule for every family: while another record in use names it, it stays.
        foreach (var id in linked) if (result.TryGetValue(id, out var why) && why == null) result[id] = RecordCancellationPolicy.Linked;
        foreach (var id in await db.CancelledIds(module).Where(id => ids.Contains(id)).ToArrayAsync(ct)) result[id] = RecordCancellationPolicy.Already;
        return result;
        // A record whose text cannot be read is not judged, so it stays.
        static string? Try(Func<string?> read) { try { return read(); } catch (InvalidDataException) { return RecordCancellationPolicy.Linked; } }
    }

    // What a list says of its rows: cancelled already, and whether this reader may cancel.
    internal static async Task<Func<Guid, Guid, (bool Cancelled, bool CanCancel)>> Rows(HttpContext h, PoseidonDbContext db, TrustedActor actor, string module, Guid[] ids, CancellationToken ct)
    {
        var refusals = await Refusals(db, module, ids, ct); var may = new Dictionary<Guid, bool>();
        return (id, vessel) => {
            if (!may.TryGetValue(vessel, out var can)) may[vessel] = can = Cancels(h, actor, module, vessel);
            return refusals.TryGetValue(id, out var refusal) ? (refusal == RecordCancellationPolicy.Already, can && refusal == null) : (false, false);
        };
    }

    private static string? Module(string route) => RecordCancellationPolicy.Routes.GetValueOrDefault(route);

    private static async Task<IResult> Detail(Guid vessel, string route, Guid id, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted; var actor = Actor(h); var module = Module(route);
        if (!Reads(actor, module)) return await Fail(h, ReadAction, 403, "permission_denied");
        if (h.Request.Query.Count != 0) return await Fail(h, ReadAction, 400, "invalid_query");
        if (!await Visible(db, actor!, module!, vessel, ct) || await Find(db, module!, vessel, id, ct) is not { } head) return await Fail(h, ReadAction, 404, "resource_not_found");
        var refusal = (await Refusals(db, module!, [id], ct)).GetValueOrDefault(id);
        var row = await db.RecordCancellations.AsNoTracking().SingleOrDefaultAsync(c => c.Module == module && c.RecordId == id && c.VesselId == vessel, ct);
        await Audit(h, ReadAction, "Success", id);
        if (!Reads(Actor(h), module)) return await Fail(h, ReadAction, 403, "permission_denied");
        return Results.Ok(new RecordCancellationView(id, vessel, module!, head.Version, refusal == null && Cancels(h, actor, module, vessel), refusal,
            row == null ? null : new(row.RecordRevision, row.Reason, row.ActorId, row.ActorId == actor!.Id, row.CancelledAt)));
    }

    private static Task<IResult> Cancel(Guid vessel, string route, Guid id, HttpContext h, PoseidonDbContext db)
    {
        var module = Module(route);
        return Command<RecordCancellationCommand>(h, db, WriteAction, "RecordCancellation", vessel, a => Cancels(h, a, module, vessel), new { module, id },
            c => c.ExpectedVersion > 0 && VoyageAccess.Reason(c.Reason, true),
            async (actor, command) => {
                var ct = h.RequestAborted;
                if (!await Visible(db, actor, module!, vessel, ct) || await Find(db, module!, vessel, id, ct) is not { } head) return new(await Fail(h, WriteAction, 404, "resource_not_found"));
                var refusal = (await Refusals(db, module!, [id], ct)).GetValueOrDefault(id);
                if (refusal == RecordCancellationPolicy.Already) return new(await Fail(h, WriteAction, 409, refusal));
                if (head.Version != command.ExpectedVersion) return new(await Fail(h, WriteAction, 409, "version_conflict"));
                if (refusal != null) return new(await Fail(h, WriteAction, 409, refusal));
                db.RecordCancellations.Add(new() { TenantId = actor.TenantId, VesselId = vessel, Module = module!, RecordId = id, RecordRevision = head.Revision, RecordVersion = head.Version,
                    Reason = command.Reason, ActorId = actor.Id, CancelledAt = Now(h) });
                await db.SaveChangesAsync(ct);
                return new(null, id, head.Revision, head.Version);
            });
    }
}
