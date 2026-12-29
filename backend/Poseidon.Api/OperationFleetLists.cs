using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// UX-OPS-GRID: the operation pages open on the records of every vessel the reader may see. One list per module, read only, with the read
// permission of the one-vessel read. A row holds list columns and what this reader may do with the record in its present state;
// the server decides every command again. Fleet names the reader's vessels with the create predicate of the module per vessel.
public sealed record OperationFleetPage<T>(T[] Items, bool Truncated, bool CanWrite, OperationVesselDto[] Fleet, string[] Coverage);

public sealed record VoyageFleetRow(Guid Id, Guid VesselId, string VesselCode, string VesselName, string Code, string State, string Phase, uint Version, string? FromPort, string? ToPort,
    DateTimeOffset? PlannedDepartureAt, DateTimeOffset? PlannedArrivalAt, DateTimeOffset? ActualDepartureAt, DateTimeOffset? ActualArrivalAt, int MissingCount, bool CanEdit, bool CanCancel, DateTimeOffset SavedAt);
public sealed record WatchHandoverFleetRow(Guid Id, Guid VesselId, string VesselCode, string VesselName, string State, uint Version, string Department, DateTimeOffset? WatchStart, DateTimeOffset? WatchEnd,
    string? NavigationState, int MissingCount, bool CanEdit, DateTimeOffset SavedAt, bool Cancelled, bool CanCancel);
// CanWithdraw and CanRetract: the step is open for this reader in this state; both keep the record and its history.
public sealed record ShipRecordFleetRow(Guid Id, Guid VesselId, string VesselCode, string VesselName, string Kind, string State, uint Version, string? Category, DateTimeOffset? OccurredAt, int MissingCount,
    bool CanEdit, bool CanWithdraw, bool CanRetract, DateTimeOffset SavedAt);
// Result and the gaps are those of the one-vessel list: UNKNOWN stays UNKNOWN.
public sealed record CargoCaseFleetRow(Guid Id, Guid VesselId, string VesselCode, string VesselName, string Code, string CargoName, string Form, string State, uint Version, string Result, int MissingCount,
    bool CanEdit, bool CanRetract, DateTimeOffset SavedAt);
// One voyage with its latest assessment and the latest record of the Master. Current false: the voyage changed, a newer assessment exists or the release ended.
public sealed record ArrivalFleetRow(Guid Id, Guid VesselId, string VesselCode, string VesselName, string Code, string State, string Phase, string? ToPort, DateTimeOffset? PlannedArrivalAt,
    string? AssessmentState, bool AssessmentCurrent, DateTimeOffset? AssessedAt, string? Decision, bool DecisionCurrent, DateTimeOffset? DecidedAt, bool CanAssess);
// A recorded decision of the Master. Latest: no later decision of this ship exists. Whether it still fits is told only by a new assessment.
public sealed record DepartureDecisionFleetRow(Guid Id, Guid VesselId, string VesselCode, string VesselName, long Sequence, string Decision, string AssessedState, DateOnly WindowFrom, DateOnly WindowTo,
    string Reason, string Duty, bool Latest, DateTimeOffset RecordedAt);
public sealed record DowntimeFleetRow(Guid Id, Guid VesselId, string VesselCode, string VesselName, uint Version, DowntimeFact Type, DowntimeFact StartAt, DowntimeFact EndAt, DowntimeFact Cause, string ClosureState,
    bool CanEdit, DateTimeOffset SavedAt, bool Cancelled, bool CanCancel);
// State: DRAFT until the work is released, then the state of its execution. A fact stays Missing or Unknown as it was declared.
public sealed record WorkOrderFleetRow(Guid Id, Guid VesselId, string VesselCode, string VesselName, uint Version, WorkOrderFact Number, WorkOrderFact Description, WorkOrderFact Type, WorkOrderFact Priority,
    WorkOrderFact DueDate, string State, bool Cancelled, bool CanEdit, bool CanCancel, DateTimeOffset SavedAt);
// Stage: the stage of the lifecycle, null while none was started. Criticality is the declared one; AssessedCriticality the recorded assessment.
// TemporaryMeasure: the state of the declared temporary measure now (an expired one is told, not corrected).
public sealed record DefectFleetRow(Guid Id, Guid VesselId, string VesselCode, string VesselName, uint Version, DefectFact Number, DefectFact Consequence, DefectFact Criticality, DefectFact RecordedAt,
    string? AssessedCriticality, string? Stage, string TemporaryMeasure, bool Cancelled, bool CanEdit, bool CanCancel, DateTimeOffset SavedAt, bool LinkedSourceWithheld = false);

internal static class OperationFleet
{
    internal const int Page = 200;

    internal sealed record Gate(IResult? Refusal, TrustedActor Actor, OperationVesselReach Reach);

    // 403, then 400, then one generic 404 for an unknown, a foreign and (shipsOnly) a tug vessel. Closed query keys: vesselId alone.
    internal static async Task<Gate> Open(HttpContext h, PoseidonDbContext db, string action, Func<TrustedActor?, bool> reads, bool shipsOnly = true)
    {
        h.Response.Headers.CacheControl = "no-store";
        var actor = RiskCommands.Actor(h); Gate Refuse(IResult refusal) => new(refusal, null!, null!);
        if (!reads(actor)) return Refuse(await RiskCommands.Fail(h, action, 403, "permission_denied"));
        if (!OperationVesselList.KnownKeys(h.Request.Query) || !OperationVesselList.OptionalVessel(h.Request.Query, out var filter)) return Refuse(await RiskCommands.Fail(h, action, 400, "invalid_query"));
        var reach = await OperationVesselList.Reach(db, actor!, filter, h.RequestAborted);
        if (reach != null && shipsOnly) reach = reach with { Read = [.. reach.Read.Where(Ship)], Scoped = [.. reach.Scoped.Where(Ship)] };
        if (reach == null || filter != null && reach.Read.Length == 0) return Refuse(await RiskCommands.Fail(h, action, 404, "resource_not_found"));
        return new(null, actor!, reach);
        static bool Ship(Vessel v) => v.Kind == VesselKind.Ship;
    }

    // The read is audited, then the right and the vessel scope the rows were read under are checked once more.
    internal static async Task<IResult> Answer<T>(HttpContext h, PoseidonDbContext db, string action, Gate g, Func<TrustedActor?, bool> reads, T[] items, bool truncated, Func<Guid, bool> creates, params string[] coverage)
    {
        var fleet = OperationVesselList.Describe(g.Reach.Scoped, creates);
        await RiskCommands.Audit(h, action, "Success", g.Reach.Filter);
        return await Moved(h, db, action, g, reads) ?? Results.Ok(new OperationFleetPage<T>(items, truncated, g.Reach.Filter is { } one ? creates(one) : fleet.Any(v => v.CanWrite), fleet, [.. g.Reach.Coverage, .. coverage]));
    }

    // A refusal when the reader, the right or a vessel of this read is no longer what it was when the rows were read.
    internal static async Task<IResult?> Moved(HttpContext h, PoseidonDbContext db, string action, Gate g, Func<TrustedActor?, bool> reads)
    {
        var now = RiskCommands.Actor(h); var ids = g.Reach.Ids;
        return !reads(now) || now!.Id != g.Actor.Id || now.TenantId != g.Actor.TenantId || await now.Scope(db.Vessels.AsNoTracking()).CountAsync(v => ids.Contains(v.Id), h.RequestAborted) != ids.Length
            ? await RiskCommands.Fail(h, action, 403, "permission_denied") : null;
    }
}

public static partial class VoyageEndpoints
{
    private static async Task<IResult> Fleet(HttpContext h, PoseidonDbContext db)
    {
        var g = await OperationFleet.Open(h, db, ReadAction, Reads); if (g.Refusal != null) return g.Refusal;
        var ids = g.Reach.Ids;
        var rows = await db.Voyages.AsNoTracking().Where(v => ids.Contains(v.VesselId)).OrderByDescending(v => v.SavedAt).ThenBy(v => v.Id).Take(OperationFleet.Page + 1).ToArrayAsync(h.RequestAborted);
        var items = rows.Take(OperationFleet.Page).Select(v => {
            var vessel = g.Reach.Named(v.VesselId); var writes = Writes(g.Actor, v.VesselId);
            return new VoyageFleetRow(v.Id, v.VesselId, vessel.Code, vessel.Name, v.Code, v.State, Phase(v), v.Version, v.FromPort, v.ToPort, v.PlannedDepartureAt, v.PlannedArrivalAt, v.ActualDepartureAt, v.ActualArrivalAt,
                VoyagePolicy.Missing(v.FromPort, v.ToPort, v.PlannedDepartureAt, v.PlannedArrivalAt).Length, writes && v.State == VoyagePolicy.Draft,
                writes && VoyagePolicy.Next(v.State, VoyagePolicy.Cancel) != null && (v.ActualDepartureAt ?? v.ActualArrivalAt) == null, v.SavedAt);
        }).ToArray();
        return await OperationFleet.Answer(h, db, ReadAction, g, Reads, items, rows.Length > OperationFleet.Page, v => Writes(g.Actor, v));
    }
}

public static partial class WatchHandoverEndpoints
{
    private static async Task<IResult> Fleet(HttpContext h, PoseidonDbContext db)
    {
        var g = await OperationFleet.Open(h, db, ReadAction, Reads); if (g.Refusal != null) return g.Refusal;
        var ids = g.Reach.Ids;
        var rows = await (from w in db.WatchHandovers.AsNoTracking().Where(x => ids.Contains(x.VesselId))
                          join r in db.WatchHandoverRevisions.AsNoTracking() on new { w.TenantId, HandoverId = w.Id, w.Revision } equals new { r.TenantId, r.HandoverId, r.Revision }
                          orderby w.SavedAt descending, w.Id
                          select new { Head = w, Current = r }).Take(OperationFleet.Page + 1).ToArrayAsync(h.RequestAborted);
        var steps = await RecordCancellationEndpoints.Rows(h, db, g.Actor, RecordCancellationPolicy.WatchHandover, [.. rows.Take(OperationFleet.Page).Select(x => x.Head.Id)], h.RequestAborted);
        var items = rows.Take(OperationFleet.Page).Select(x => {
            var vessel = g.Reach.Named(x.Head.VesselId); var step = steps(x.Head.Id, vessel.Id);
            return new WatchHandoverFleetRow(x.Head.Id, vessel.Id, vessel.Code, vessel.Name, x.Head.State, x.Head.Version, x.Current.Department, x.Current.WatchStart, x.Current.WatchEnd, x.Current.NavigationState,
                Missing(x.Current).Length, !step.Cancelled && Prepares(g.Actor, vessel.Id) && WatchHandoverPolicy.Editable(x.Head.State), x.Head.SavedAt, step.Cancelled, step.CanCancel);
        }).ToArray();
        return await OperationFleet.Answer(h, db, ReadAction, g, Reads, items, rows.Length > OperationFleet.Page, v => Prepares(g.Actor, v));
    }
}

public static partial class ShipRecordEndpoints
{
    private static async Task<IResult> Fleet(string kind, HttpContext h, PoseidonDbContext db)
    {
        bool Permitted(TrustedActor? a) => ShipRecordPolicy.Kinds.Contains(kind) && Reads(a, kind);
        var g = await OperationFleet.Open(h, db, ReadAction, Permitted, shipsOnly: false); if (g.Refusal != null) return g.Refusal;
        var ids = g.Reach.Ids;
        var rows = await db.ShipRecords.AsNoTracking().Where(r => ids.Contains(r.VesselId) && r.Kind == kind).OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).Take(OperationFleet.Page + 1).ToArrayAsync(h.RequestAborted);
        // The rows of each vessel are those of the one-vessel list, so a step is open here exactly when it is open there.
        var read = new Dictionary<Guid, ShipRecordDto>();
        foreach (var group in rows.Take(OperationFleet.Page).GroupBy(r => r.VesselId))
            foreach (var row in await Rows(h, db, g.Actor, group.Key, kind, [.. group], h.RequestAborted)) read[row.Id] = row;
        var items = rows.Take(OperationFleet.Page).Select(r => {
            var vessel = g.Reach.Named(r.VesselId); var row = read[r.Id];
            return new ShipRecordFleetRow(r.Id, vessel.Id, vessel.Code, vessel.Name, kind, r.State, r.Version, r.Category, r.OccurredAt, row.Missing.Length, row.CanEdit,
                row.Actions.Contains(ShipRecordPolicy.Withdraw), row.Actions.Contains(ShipRecordPolicy.Retract), r.SavedAt);
        }).ToArray();
        return await OperationFleet.Answer(h, db, ReadAction, g, Permitted, items, rows.Length > OperationFleet.Page, v => Authors(h, g.Actor, kind, v));
    }
}

public static partial class CargoCaseEndpoints
{
    private static async Task<IResult> Fleet(HttpContext h, PoseidonDbContext db)
    {
        var g = await OperationFleet.Open(h, db, ReadAction, Reads); if (g.Refusal != null) return g.Refusal;
        var ct = h.RequestAborted; var ids = g.Reach.Ids;
        var heads = await db.CargoCases.AsNoTracking().Where(x => ids.Contains(x.VesselId)).OrderBy(x => x.State == CargoCasePolicy.Closed || x.State == CargoCasePolicy.Retracted)
            .ThenByDescending(x => x.SavedAt).ThenBy(x => x.Id).Take(OperationFleet.Page + 1).ToArrayAsync(ct);
        var rule = Rule(await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.Cargo, ct)); var read = new Dictionary<Guid, CargoCaseDto>();
        foreach (var group in heads.Take(OperationFleet.Page).GroupBy(x => x.VesselId))
            foreach (var row in await Rows(db, g.Actor, group.Key, [.. group], rule, Now(h), ct)) read[row.Id] = row;
        var items = heads.Take(OperationFleet.Page).Select(x => {
            var vessel = g.Reach.Named(x.VesselId); var row = read[x.Id];
            return new CargoCaseFleetRow(x.Id, vessel.Id, vessel.Code, vessel.Name, row.Content.Code, row.Content.CargoName, row.Content.Form, x.State, x.Version, row.Result, row.MissingFields.Length, row.CanEdit,
                Submits(h, g.Actor, vessel.Id) && CargoCasePolicy.Next(x.State, CargoCasePolicy.RequestRetraction, x.PriorState) != null, x.SavedAt);
        }).ToArray();
        return await OperationFleet.Answer(h, db, ReadAction, g, Reads, items, heads.Length > OperationFleet.Page, v => Writes(g.Actor, v));
    }
    private static DateTimeOffset Now(HttpContext h) => RiskCommands.Now(h);
}

public static partial class ArrivalAssessmentEndpoints
{
    private static async Task<IResult> Fleet(HttpContext h, PoseidonDbContext db)
    {
        var g = await OperationFleet.Open(h, db, ReadAction, Reads); if (g.Refusal != null) return g.Refusal;
        var ct = h.RequestAborted; var ids = g.Reach.Ids; var now = RiskCommands.Now(h);
        // The order of the one-vessel view: voyages that can still arrive first, then the latest others.
        var rows = await db.Voyages.AsNoTracking().Where(v => ids.Contains(v.VesselId) && v.State != VoyagePolicy.Cancelled)
            .OrderByDescending(v => v.State == VoyagePolicy.Planned && v.ActualArrivalAt == null).ThenByDescending(v => v.SavedAt).ThenBy(v => v.Id).Take(OperationFleet.Page + 1).ToArrayAsync(ct);
        var voyages = rows.Take(OperationFleet.Page).Select(v => v.Id).ToArray();
        var assessments = await db.ArrivalAssessments.AsNoTracking().Where(a => voyages.Contains(a.VoyageId) && !db.ArrivalAssessments.Any(n => n.VoyageId == a.VoyageId && n.Sequence > a.Sequence))
            .ToDictionaryAsync(a => a.VoyageId, ct);
        var decisions = await db.ArrivalDecisions.AsNoTracking().Where(d => voyages.Contains(d.VoyageId) && !db.ArrivalDecisions.Any(n => n.VoyageId == d.VoyageId && n.Sequence > d.Sequence))
            .ToDictionaryAsync(d => d.VoyageId, ct);
        var items = rows.Take(OperationFleet.Page).Select(v => {
            var vessel = g.Reach.Named(v.VesselId); var phase = VoyageEndpoints.Phase(v); var assessment = assessments.GetValueOrDefault(v.Id); var decision = decisions.GetValueOrDefault(v.Id);
            var current = assessment != null && assessment.VoyageRevision == v.Revision;
            return new ArrivalFleetRow(v.Id, vessel.Id, vessel.Code, vessel.Name, v.Code, v.State, phase, v.ToPort, v.PlannedArrivalAt, assessment?.State, current, assessment?.RecordedAt, decision?.Decision,
                current && decision?.AssessmentId == assessment!.Id && (decision.Decision != ArrivalAssessmentPolicy.Release || assessment.ValidUntil > now), decision?.RecordedAt,
                Assesses(g.Actor, vessel.Id) && ArrivalAssessmentPolicy.Refusal(v.State, phase) == null);
        }).ToArray();
        return await OperationFleet.Answer(h, db, ReadAction, g, Reads, items, rows.Length > OperationFleet.Page, v => Assesses(g.Actor, v));
    }
}

public static partial class DepartureReadinessEndpoints
{
    // Recorded decisions only. They are never changed: a new decision is a new record after a new assessment.
    private static async Task<IResult> Fleet(HttpContext h, PoseidonDbContext db)
    {
        var g = await OperationFleet.Open(h, db, ReadAction, DepartureAuthorities.CanRead); if (g.Refusal != null) return g.Refusal;
        var ids = g.Reach.Ids; var ct = h.RequestAborted;
        var rows = await db.DepartureDecisions.AsNoTracking().Where(d => ids.Contains(d.VesselId)).OrderByDescending(d => d.RecordedAt).ThenByDescending(d => d.Sequence).ThenBy(d => d.Id).Take(OperationFleet.Page + 1).ToArrayAsync(ct);
        var latest = await db.DepartureDecisions.AsNoTracking().Where(d => ids.Contains(d.VesselId)).GroupBy(d => d.VesselId).Select(x => new { x.Key, Last = x.Max(d => d.Sequence) }).ToDictionaryAsync(x => x.Key, x => x.Last, ct);
        var items = rows.Take(OperationFleet.Page).Select(d => {
            var vessel = g.Reach.Named(d.VesselId);
            return new DepartureDecisionFleetRow(d.Id, vessel.Id, vessel.Code, vessel.Name, d.Sequence, d.Decision, d.AssessedState, d.WindowFrom, d.WindowTo, d.Reason, d.Duty, latest[d.VesselId] == d.Sequence, d.RecordedAt);
        }).ToArray();
        var settings = h.RequestServices.GetRequiredService<FederationSettings>(); var now = TugReadinessHttp.Now(h);
        return await OperationFleet.Answer(h, db, ReadAction, g, DepartureAuthorities.CanRead, items, rows.Length > OperationFleet.Page, v => DepartureAuthorities.Resolve(settings, g.Actor, v, now).Length > 0);
    }
}

public static partial class OperationalDowntimeEndpoints
{
    internal const string RowsWithheld = "DowntimeWithheld";
    private static async Task<IResult> Fleet(HttpContext h, PoseidonDbContext db)
    {
        const string action = "DowntimeRead";
        var g = await OperationFleet.Open(h, db, action, CanRead); if (g.Refusal != null) return g.Refusal;
        var ids = g.Reach.Ids; var rights = Rights(g.Actor);
        var rows = await db.Downtimes.AsNoTracking().Where(r => ids.Contains(r.VesselId)).OrderByDescending(r => r.StartedAt ?? r.SavedAt).ThenBy(r => r.Id).Take(OperationFleet.Page + 1).ToArrayAsync(h.RequestAborted);
        var records = rows.Take(OperationFleet.Page).Select(r => Dto(r, true, CanWrite(g.Actor, r.VesselId), Now(h))).ToArray();
        // The rows of each ship pass the same fence as its own list. A ship whose rows that list would refuse is left out and named in the coverage.
        var kept = new HashSet<Guid>();
        foreach (var group in records.GroupBy(r => r.VesselId)) if (await Current(h, group.Key, rights, [.. group])) kept.Add(group.Key);
        var steps = await RecordCancellationEndpoints.Rows(h, db, g.Actor, RecordCancellationPolicy.Downtime, [.. records.Select(r => r.Id)], h.RequestAborted);
        var items = records.Where(r => kept.Contains(r.VesselId)).Select(r => {
            var vessel = g.Reach.Named(r.VesselId); var step = steps(r.Id, vessel.Id); DowntimeFact fact(string key) => r.Fields.GetValueOrDefault(key) ?? new("Missing", null);
            return new DowntimeFleetRow(r.Id, vessel.Id, vessel.Code, vessel.Name, r.Version, fact("downtime_type"), fact("start_at"), fact("end_at"), fact("cause"), r.Lifecycle!.State, r.CanEdit && !step.Cancelled, r.SavedAt, step.Cancelled, step.CanCancel);
        }).ToArray();
        return await OperationFleet.Answer(h, db, action, g, CanRead, items, rows.Length > OperationFleet.Page, v => CanWrite(g.Actor, v), records.Any(r => !kept.Contains(r.VesselId)) ? [RowsWithheld] : []);
    }
}

public static partial class WorkOrderEndpoints
{
    internal const string RowsWithheld = "WorkOrdersWithheld";
    // The rows of each vessel pass the fence of its own list: the linked plan has to be visible to the reader.
    private static async Task<IResult> Fleet(HttpContext h, PoseidonDbContext db)
    {
        const string action = "WorkOrderRead";
        var g = await OperationFleet.Open(h, db, action, CanRead, shipsOnly: false); if (g.Refusal != null) return g.Refusal;
        var ct = h.RequestAborted; var ids = g.Reach.Ids; var rights = Rights(g.Actor);
        var rows = await db.WorkOrders.AsNoTracking().Where(r => ids.Contains(r.VesselId)).OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).Take(OperationFleet.Page + 1).ToArrayAsync(ct);
        var records = rows.Take(OperationFleet.Page).Select(r => Dto(r, true, CanWrite(g.Actor, r.VesselId), Now(h))).ToArray(); var shown = records.Select(r => r.Id).ToArray();
        var kept = new HashSet<Guid>();
        foreach (var group in records.GroupBy(r => r.VesselId)) if (await Current(h, group.Key, rights, [.. group])) kept.Add(group.Key);
        var states = await db.WorkOrderExecutions.AsNoTracking().Where(x => shown.Contains(x.WorkOrderId)).ToDictionaryAsync(x => x.WorkOrderId, x => x.State, ct);
        var steps = await RecordCancellationEndpoints.Rows(h, db, g.Actor, RecordCancellationPolicy.WorkOrder, shown, ct);
        var items = records.Where(r => kept.Contains(r.VesselId)).Select(r => {
            var vessel = g.Reach.Named(r.VesselId); var step = steps(r.Id, vessel.Id);
            WorkOrderFact fact(string key) => r.Fields.GetValueOrDefault(key) ?? new("Missing", null);
            return new WorkOrderFleetRow(r.Id, vessel.Id, vessel.Code, vessel.Name, r.Version, fact("work_order_no"), fact("description"), fact("work_order_type"), fact("priority"), fact("due_date"),
                states.GetValueOrDefault(r.Id) ?? "DRAFT", step.Cancelled, r.CanEdit && !step.Cancelled, step.CanCancel, r.SavedAt);
        }).ToArray();
        return await OperationFleet.Answer(h, db, action, g, CanRead, items, rows.Length > OperationFleet.Page, v => CanWrite(g.Actor, v), records.Any(r => !kept.Contains(r.VesselId)) ? [RowsWithheld] : []);
    }
}

public static partial class DefectEndpoints
{
    internal const string RowsWithheld = "DefectsWithheld";
    private static async Task<IResult> Fleet(HttpContext h, PoseidonDbContext db)
    {
        const string action = "DefectRead";
        var g = await OperationFleet.Open(h, db, action, CanRead, shipsOnly: false); if (g.Refusal != null) return g.Refusal;
        var ct = h.RequestAborted; var ids = g.Reach.Ids; var rights = Rights(g.Actor);
        var rows = await db.Defects.AsNoTracking().Where(r => ids.Contains(r.VesselId)).OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).Take(OperationFleet.Page + 1).ToArrayAsync(ct);
        var records = rows.Take(OperationFleet.Page).Select(r => Dto(r, true, CanWrite(g.Actor, r.VesselId), Now(h))).ToArray(); var shown = records.Select(r => r.Id).ToArray();
        // UAT QA-001: one record whose pinned linked source is no longer readable (an equipment edited or closed to this reader since the
        // pin) used to withhold every record of its vessel, the one just saved included. Review fix: the reader, the right and the vessel
        // scope are checked per vessel first; when they fail the whole vessel stays withheld as before. A vessel whose rows do not hold
        // together is then read record by record: a record that holds is listed as it is; one whose own revision/hash/head holds but whose
        // linked source does not is listed marked (never editable or cancellable, no linked data); one whose own revision/hash/head does
        // not hold is withheld. Any marked or withheld row names DefectsWithheld in the coverage.
        var marked = new HashSet<Guid>(); var withheld = new HashSet<Guid>();
        foreach (var group in records.GroupBy(r => r.VesselId)) {
            if (!await Current(h, group.Key, rights, [])) { withheld.UnionWith(group.Select(r => r.Id)); continue; }
            if (await Current(h, group.Key, rights, [.. group])) continue;
            foreach (var one in group) {
                if (await Current(h, group.Key, rights, [one])) continue;
                if (await Current(h, group.Key, rights, [one], linked: false)) marked.Add(one.Id); else withheld.Add(one.Id);
            }
        }
        var stages = await db.DefectLifecycles.AsNoTracking().Where(l => shown.Contains(l.DefectId)).Select(l => new { l.DefectId, l.Stage, l.AssessedCriticality }).ToDictionaryAsync(l => l.DefectId, ct);
        var steps = await RecordCancellationEndpoints.Rows(h, db, g.Actor, RecordCancellationPolicy.Defect, shown, ct);
        var items = records.Where(r => !withheld.Contains(r.Id)).Select(r => {
            var vessel = g.Reach.Named(r.VesselId); var step = steps(r.Id, vessel.Id); var linkedWithheld = marked.Contains(r.Id);
            DefectFact fact(string key) => r.Fields.GetValueOrDefault(key) ?? new("Missing", null); var stage = stages.GetValueOrDefault(r.Id);
            return new DefectFleetRow(r.Id, vessel.Id, vessel.Code, vessel.Name, r.Version, fact("defect_no"), fact("failure_consequence"), fact("criticality"), fact("record_datetime"),
                stage?.AssessedCriticality, stage?.Stage, r.Temporal.TemporaryMeasureState, step.Cancelled, r.CanEdit && !step.Cancelled && !linkedWithheld, step.CanCancel && !linkedWithheld, r.SavedAt, linkedWithheld);
        }).ToArray();
        return await OperationFleet.Answer(h, db, action, g, CanRead, items, rows.Length > OperationFleet.Page, v => CanWrite(g.Actor, v), marked.Count + withheld.Count > 0 ? [RowsWithheld] : []);
    }
}
