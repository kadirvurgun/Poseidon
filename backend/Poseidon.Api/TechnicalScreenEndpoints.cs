using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

public sealed record MaintenanceHistoryPart(Guid? SpareId, string Quantity, string? Description);
public sealed record MaintenanceHistoryEntry(Guid WorkOrderId, long WorkOrderRevision, string State, string? WorkOrderNo, Guid? AssetId, string? AssetCode, string? AssetName,
    Guid? JobId, string? JobCode, string? JobTitle, string? ActualFinish, string? MeterAfter, int ExecutorCount, string? WorkDone, string? Findings,
    MaintenanceHistoryPart[] PartsUsed, int EvidenceFiles, int ReadingCount, DateTimeOffset? VerifiedAt, DateTimeOffset? ClosedAt, string RepeatDefect,
    Guid VesselId, string VesselCode, string VesselName,
    // Roles of the person who verified the work: accounts hold no name.
    string[]? VerifiedBy = null);
// OP-02: VesselId is the filter: null when the history of every vessel in scope is read. State is then UNKNOWN as a whole when the history of any
// one vessel is (never a silently partial list). Vessels names the reader's vessels; CanWrite is false on each, because history is a projection of
// verified work orders and nothing is created on it. Coverage says when the vessels were cut.
public sealed record MaintenanceHistoryView(Guid? VesselId, string State, string? Reason, DateTimeOffset AsOf, MaintenanceHistoryEntry[] Items, OperationVesselDto[] Vessels, string[] Coverage);

public sealed record AssetOpenDefect(Guid DefectId, string? DefectNo, string? FailureConsequence);
public sealed record AssetNextDue(string State, string Reason, string? Date, string? Meter, Guid PlanId);
// The newest return-to-service decision on a defect of this equipment. It belongs to that defect and releases nothing else.
public sealed record AssetReturnToService(Guid DefectId, DateTimeOffset RecordedAt, string[] DecidedBy);
public sealed record AssetReliabilityEntry(Guid AssetId, string? Code, string? Name, string? SystemFamily, string? Maker, string? Model, string? SerialNumber,
    string Criticality, string Status, Guid? ResponsibleRoleId, string? LastMaintenance, AssetNextDue? NextDue, AssetOpenDefect[]? OpenDefects,
    long Revision, DateTimeOffset? SavedAt, AssetDetails? Details, string? Notes, string[] Requirements, string? Condition, string[]? VerifiedBy, AssetReturnToService? ReturnToService, bool Waiting = false);
// Criticality and Condition are what the readiness checks count: a lower criticality or a better reading that one person wrote waits for a second person (ReadinessEasing), and Waiting says so.
public sealed record AssetReliabilityView(Guid VesselId, string State, string? Reason, string MaintenanceState, string HistoryState, string DefectState,
    DateTimeOffset AsOf, AssetReliabilityEntry[] Items, string ConditionState);

public sealed record ReliabilityAnalyticsRow(string? AssetCode, string? AssetName, ReliabilityRow Result);
public sealed record ReliabilityAnalyticsView(Guid VesselId, string State, string? Reason, DateTimeOffset PeriodFrom, DateTimeOffset PeriodTo, string Algorithm, string SourceVersion,
    DateTimeOffset AsOf, ReliabilityAnalyticsRow[] Items, int DowntimesWithoutDefect, int DefectsWithoutEquipment);

// 13.05 module "Teknik ve PMS": maintenance-history, asset-reliability and reliability-analytics (59.04 Rev2 routes under /api/v1/pms).
// Read-only projections of existing records. They write nothing, never turn a missing source into zero, and a source the caller
// may not read is ACCESS_REQUIRED. A list over the bound is UNKNOWN as a whole, never a silently cut list.
public static partial class TechnicalScreenEndpoints
{
    private const string HistoryAction = "MaintenanceHistoryRead", AssetAction = "AssetReliabilityRead", AnalyticsAction = "ReliabilityAnalyticsRead";
    private const string Available = "AVAILABLE", Unknown = "UNKNOWN", AccessRequired = "ACCESS_REQUIRED";
    private const int Limit = 500, MaxPeriodDays = 3660;

    internal static bool CanReadHistory(TrustedActor? a) => WorkOrderEndpoints.CanRead(a);
    internal static bool CanReadAssets(TrustedActor? a) => a?.CanRead == true && a.Permissions.Contains("equipment.read");
    internal static bool CanReadAnalytics(TrustedActor? a) => DefectEndpoints.CanRead(a) && OperationalDowntimeEndpoints.CanRead(a);

    public static void MapTechnicalScreens(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/pms").RequireAuthorization("DirectoryRead");
        g.MapGet("/maintenance-history", (HttpContext h, PoseidonDbContext db) => History(h, db)).WithName("MaintenanceHistoryRead").Produces<MaintenanceHistoryView>();
        g.MapGet("/asset-reliability", (HttpContext h, PoseidonDbContext db) => Assets(h, db)).WithName("AssetReliabilityRead").Produces<AssetReliabilityView>();
        g.MapGet("/reliability", (HttpContext h, PoseidonDbContext db) => Analytics(h, db)).WithName("ReliabilityAnalyticsRead").Produces<ReliabilityAnalyticsView>();
    }

    private static string? Value(IReadOnlyDictionary<string, WorkOrderFact> f, string key) => f.TryGetValue(key, out var x) && x.State == "Known" ? x.Value : null;
    private static string? Value(IReadOnlyDictionary<string, DefectFact> f, string key) => f.TryGetValue(key, out var x) && x.State == "Known" ? x.Value : null;
    private static string? Value(IReadOnlyDictionary<string, DowntimeFact> f, string key) => f.TryGetValue(key, out var x) && x.State == "Known" ? x.Value : null;

    private static Guid? Linked(IReadOnlyDictionary<string, WorkOrderFact> f, string key) => DailyReferencePin.TryParse(Value(f, key), out var pin) ? pin.Id : null;
    // Independently verified or closed executions only: a submitted work order is not maintenance history yet.
    // null = more than the bound, or a stored record that cannot be read.
    private static async Task<MaintenanceHistoryEntry[]?> HistoryRows(HttpContext h, PoseidonDbContext db, Guid vessel, CancellationToken ct)
    {
        var current = WorkOrderExecutionEndpoints.Current(db, vessel);
        var executions = await current.Where(r => r.State == "VERIFIED" || r.State == "CLOSED")
            .OrderBy(r => r.WorkOrderId).Take(Limit + 1).ToArrayAsync(ct);
        if (executions.Length > Limit) return null;
        var ids = executions.Select(e => e.WorkOrderId).ToArray();
        var revisions = (await db.WorkOrderRevisions.AsNoTracking().Where(r => r.VesselId == vessel && ids.Contains(r.WorkOrderId) &&
                current.Any(e => e.WorkOrderId == r.WorkOrderId && e.WorkOrderRevision == r.Revision))
            .Select(r => new { r.WorkOrderId, r.Revision, r.FieldsJson, r.PlanId, r.PlanRevision }).ToArrayAsync(ct)).ToDictionary(r => (r.WorkOrderId, r.Revision));
        var planIds = revisions.Values.Where(r => r.PlanId != null).Select(r => r.PlanId!.Value).Distinct().ToArray();
        var plans = (await db.MaintenancePlanRevisions.AsNoTracking().Where(p => p.VesselId == vessel && planIds.Contains(p.PlanId))
            .Select(p => new { p.PlanId, p.Revision, p.AssetId, p.JobId }).ToArrayAsync(ct)).ToDictionary(p => (p.PlanId, p.Revision));
        var assets = (await db.Assets.AsNoTracking().Where(a => a.VesselId == vessel).Select(a => new { a.Id, a.Code, a.Name }).ToArrayAsync(ct)).ToDictionary(a => a.Id);
        var jobs = (await db.MaintenanceJobs.AsNoTracking().Where(j => j.VesselId == vessel).Select(j => new { j.Id, j.Code, j.Title }).ToArrayAsync(ct)).ToDictionary(j => j.Id);
        var named = executions.Length == 0 ? null : await db.Vessels.AsNoTracking().Where(v => v.Id == vessel).Select(v => new { v.Code, v.Name }).SingleAsync(ct);
        var result = new List<MaintenanceHistoryEntry>();
        try
        {
            foreach (var e in executions)
            {
                if (!revisions.TryGetValue((e.WorkOrderId, e.WorkOrderRevision), out var order)) return null;
                var content = WorkOrderExecutionEndpoints.Content(e); var fields = WorkOrderPolicy.ReadFields(order.FieldsJson);
                var plan = order.PlanId is { } p && order.PlanRevision is { } r ? plans.GetValueOrDefault((p, r)) : null;
                // Without a plan the equipment and the job are the ones chosen in the work order itself.
                var asset = (plan?.AssetId ?? Linked(fields, "equipment_id")) is { } a ? assets.GetValueOrDefault(a) : null;
                var job = (plan?.JobId ?? Linked(fields, "job_id")) is { } j ? jobs.GetValueOrDefault(j) : null;
                result.Add(new(e.WorkOrderId, e.WorkOrderRevision, e.State, Value(fields, "work_order_no"), asset?.Id, asset?.Code, asset?.Name, job?.Id, job?.Code, job?.Title,
                    Value(fields, "actual_finish"), Value(fields, "meter_after"), content.Executors.Length, content.Evidence.WorkDone ?? Value(fields, "work_done"),
                    content.Evidence.Findings ?? Value(fields, "findings"), content.Evidence.Spares.Select(s => new MaintenanceHistoryPart(s.SpareId, s.Quantity, s.Description)).ToArray(),
                    content.Evidence.Files.Length, content.Evidence.Readings.Length, content.Verification?.RecordedAt, content.Closure?.RecordedAt, Unknown, vessel, named!.Code, named.Name,
                    content.Verification == null ? null : WorkOrderExecutionEndpoints.Roles(h, db.TenantId, content.Verification.ActorId)));
            }
        }
        catch (InvalidDataException) { return null; }
        return Newest(result);
    }
    // Newest recorded finish first. A missing finish date is not replaced by the verification time.
    private static MaintenanceHistoryEntry[] Newest(IEnumerable<MaintenanceHistoryEntry> rows) =>
        [.. rows.OrderByDescending(x => x.ActualFinish, StringComparer.Ordinal).ThenByDescending(x => x.VerifiedAt).ThenBy(x => x.WorkOrderId)];

    // OP-02: vesselId is optional. Given, the history of that vessel as before (400, 403, 404 in that order). Absent, the history of every
    // vessel in the reader's scope, each read exactly as the history of that vessel alone (the same bound per vessel), merged newest first.
    private static async Task<IResult> History(HttpContext h, PoseidonDbContext db)
    {
        var (_, reach, failure) = await TechnicalRecordCommands.ListGate(h, db, HistoryAction, CanReadHistory); if (failure != null) return failure;
        var all = new List<MaintenanceHistoryEntry>(); MaintenanceHistoryEntry[]? rows = [];
        foreach (var vessel in reach!.Ids)
        {
            var one = await HistoryRows(h, db, vessel, h.RequestAborted);
            if (one == null) { rows = null; break; }
            all.AddRange(one);
        }
        if (rows != null) rows = Newest(all);
        await TechnicalRecordCommands.Audit(h, HistoryAction, "Success", reach.Filter);
        return Results.Json(new MaintenanceHistoryView(reach.Filter, rows == null ? Unknown : Available, rows == null ? "HISTORY_PROJECTION_UNAVAILABLE" : null,
            TechnicalRecordCommands.Now(h), rows ?? [], OperationVesselList.Describe(reach.Scoped, _ => false), reach.Coverage), TechnicalRecordCommands.Json);
    }

    private static async Task<IResult> Assets(HttpContext h, PoseidonDbContext db)
    {
        var (actor, vessel, failure) = await TechnicalRecordCommands.ReadGate(h, db, AssetAction, CanReadAssets); if (failure != null) return failure;
        var view = await AssetView(h, db, actor!, vessel, TechnicalRecordCommands.Now(h));
        await TechnicalRecordCommands.Audit(h, AssetAction, "Success", vessel);
        return Results.Json(view, TechnicalRecordCommands.Json);
    }
    // The caller has passed the read permission and the vessel scope.
    private static async Task<AssetReliabilityView> AssetView(HttpContext h, PoseidonDbContext db, TrustedActor actor, Guid vessel, DateTimeOffset now)
    {
        var ct = h.RequestAborted;
        var assets = await db.Assets.AsNoTracking().Where(a => a.VesselId == vessel).OrderBy(a => a.Code).ThenBy(a => a.Id).Take(Limit + 1).ToArrayAsync(ct);
        if (assets.Length > Limit) return new(vessel, Unknown, "EQUIPMENT_PROJECTION_LIMIT_EXCEEDED", Unknown, Unknown, Unknown, now, [], Unknown);

        var plans = MaintenanceCurrentReader.Permitted(actor!) ? await MaintenanceCurrentReader.Read(vessel, h, db, actor!, now) : null;
        var maintenanceState = !MaintenanceCurrentReader.Permitted(actor!) ? AccessRequired : plans == null ? Unknown : Available;
        // One plan per equipment: a due plan first, then one that could not be calculated, then the earliest due date.
        var due = (plans ?? []).GroupBy(p => p.Row.AssetId).ToDictionary(g => g.Key, g => g.OrderBy(p => p.Row.Due.State == "Due" ? 0 : p.Row.Due.State == "NotDue" ? 2 : 1)
            .ThenBy(p => p.Row.Due.NextDueDate ?? DateOnly.MaxValue).ThenBy(p => p.Row.Id).Select(p => new AssetNextDue(p.Row.Due.State, p.Row.Due.Reason,
                p.Row.Due.NextDueDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), p.Row.Due.NextDueMeter, p.Row.Id)).First());

        var history = CanReadHistory(actor) ? await HistoryRows(h, db, vessel, ct) : null;
        var historyState = !CanReadHistory(actor) ? AccessRequired : history == null ? Unknown : Available;
        var last = (history ?? []).Where(x => x.AssetId != null && x.ActualFinish != null).GroupBy(x => x.AssetId!.Value).ToDictionary(g => g.Key, g => g.Select(x => x.ActualFinish).Max(StringComparer.Ordinal));

        var defects = DefectEndpoints.CanRead(actor) ? await OpenDefects(db, vessel, ct) : null;
        var defectState = !DefectEndpoints.CanRead(actor) ? AccessRequired : defects == null ? Unknown : Available;
        var serviced = (history ?? []).Where(x => x.AssetId != null && x.VerifiedAt != null).GroupBy(x => x.AssetId!.Value).ToDictionary(g => g.Key, g => g.MaxBy(x => x.VerifiedAt)!.VerifiedBy);
        var saved = (await db.AssetRevisions.AsNoTracking().Where(r => r.VesselId == vessel && db.Assets.Any(a => a.VesselId == vessel && a.Id == r.AssetId && a.Revision == r.Revision))
            .Select(r => new { r.AssetId, r.SavedAt }).ToArrayAsync(ct)).ToDictionary(r => r.AssetId, r => r.SavedAt);
        var requirements = (plans ?? []).Where(p => p.Row.Inputs.ApplicableRequirement != null).GroupBy(p => p.Row.AssetId).ToDictionary(g => g.Key, g => g.Select(p => p.Row.Inputs.ApplicableRequirement!).Distinct().Order(StringComparer.Ordinal).ToArray());
        var conditionRead = MeasurementPointEndpoints.CanRead(actor); var condition = conditionRead ? await Condition(h, db, vessel, now, ct) : null;
        var releases = DefectEndpoints.CanRead(actor) ? await Releases(h, db, vessel, ct) : [];
        var counted = await ReadinessEasing.Equipment(db, vessel, ct);
        return new(vessel, Available, null, maintenanceState, historyState, defectState, now, assets.Select(a => new AssetReliabilityEntry(a.Id, a.Code, a.Name, a.SystemFamily,
            a.Maker, a.Model, a.SerialNumber, counted.TryGetValue(a.Id, out var held) ? held.Criticality : EquipmentCriticality.Of(a.Criticality), a.Status, a.ResponsibleRoleId, last.GetValueOrDefault(a.Id), due.GetValueOrDefault(a.Id),
            defects == null ? null : defects.GetValueOrDefault(a.Id) ?? [], a.Revision, saved.TryGetValue(a.Id, out var at) ? at : null, a.Details, a.Notes, requirements.GetValueOrDefault(a.Id) ?? [],
            condition?.GetValueOrDefault(a.Id).Band, serviced.GetValueOrDefault(a.Id), releases.GetValueOrDefault(a.Id), held.Waiting || condition?.GetValueOrDefault(a.Id).Waiting == true)).ToArray(), !conditionRead ? AccessRequired : condition == null ? Unknown : Available);
    }

    // Condition is the worst current band of the measurement points of the equipment. One point without a current band makes the whole unknown, unless another one warns.
    // Null: there are more points than are read at once. No condition is shown then, because a warning could be among the rest.
    private static async Task<Dictionary<Guid, (string Band, bool Waiting)>?> Condition(HttpContext h, PoseidonDbContext db, Guid vessel, DateTimeOffset now, CancellationToken ct)
    {
        var settings = h.RequestServices.GetRequiredService<MaintenanceObservationSettings>();
        var points = await db.MeasurementPoints.AsNoTracking().Where(p => p.VesselId == vessel && p.Kind != PmsMeasurementPolicy.RunningHours).OrderBy(p => p.Id).Take(Limit * 4 + 1).ToArrayAsync(ct); if (points.Length > Limit * 4) return null; var ids = points.Select(p => p.Id).ToArray();
        var latest = (await db.MeasurementReadings.AsNoTracking().Where(r => r.VesselId == vessel && ids.Contains(r.PointId)).GroupBy(r => r.PointId)
            .Select(g => g.OrderByDescending(r => r.MeasuredAt).ThenByDescending(r => r.RecordedAt).ThenByDescending(r => r.Id).First()).ToArrayAsync(ct)).ToDictionary(r => r.PointId);
        // A better reading or wider limits that one person wrote after a warning or an alarm: the worse band counts until a second person confirms.
        var pending = await ReadinessEasing.Pending(db, vessel, ReadinessEasingPolicy.Measurement, ct);
        return points.GroupBy(p => p.AssetId).ToDictionary(g => g.Key, g => {
            var held = g.SelectMany(p => ReadinessEasing.Measurements(p, latest.GetValueOrDefault(p.Id), pending[p.Id], settings).Select(b => ReadinessEasing.Band(settings, p, b.Code, b.Value))).OfType<string>().ToArray();
            var bands = g.Select(p => MeasurementPointEndpoints.Project(p, latest.GetValueOrDefault(p.Id), settings, now).Band).Concat(held).ToArray();
            return (new[] { PmsMeasurementPolicy.Alarm, PmsMeasurementPolicy.Warning }.FirstOrDefault(bands.Contains) ?? (bands.Any(b => b is not (PmsMeasurementPolicy.Normal or PmsMeasurementPolicy.Caution)) ? Unknown : bands.Contains(PmsMeasurementPolicy.Caution) ? PmsMeasurementPolicy.Caution : PmsMeasurementPolicy.Normal), held.Length > 0);
        });
    }
    // Only a decision that still holds: a defect that was opened again or changed after it has no return to service. The newest one of each equipment is read.
    private static async Task<Dictionary<Guid, AssetReturnToService>> Releases(HttpContext h, PoseidonDbContext db, Guid vessel, CancellationToken ct)
    {
        var released = Released(db, vessel);
        var rows = await (from r in db.DefectLifecycleRecords.AsNoTracking() join d in db.Defects.AsNoTracking() on new { r.VesselId, Id = r.DefectId } equals new { d.VesselId, d.Id }
                          where r.VesselId == vessel && r.Kind == "CLOSE" && d.AssetId != null && r.DefectRevision == d.Revision && released.Contains(d.Id) orderby r.RecordedAt descending, r.Id select new { AssetId = d.AssetId!.Value, r.DefectId, r.RecordedAt, r.ActorId }).ToArrayAsync(ct);
        return rows.GroupBy(r => r.AssetId).ToDictionary(g => g.Key, g => new AssetReturnToService(g.First().DefectId, g.First().RecordedAt, WorkOrderExecutionEndpoints.Roles(h, db.TenantId, g.First().ActorId)));
    }

    // Closed = the recorded return-to-service decision covers the current declaration revision.
    internal static IQueryable<Guid> Released(PoseidonDbContext db, Guid vessel) => db.Defects.AsNoTracking().Where(d => d.VesselId == vessel &&
        db.DefectLifecycles.Any(l => l.VesselId == vessel && l.DefectId == d.Id && l.Stage == DefectLifecyclePolicy.Closed) &&
        db.DefectLifecycleRecords.Any(r => r.VesselId == vessel && r.DefectId == d.Id && r.Kind == "CLOSE" && r.DefectRevision == d.Revision)).Select(d => d.Id);

    private static async Task<Dictionary<Guid, AssetOpenDefect[]>?> OpenDefects(PoseidonDbContext db, Guid vessel, CancellationToken ct)
    {
        var released = Released(db, vessel);
        var rows = await db.Defects.AsNoTracking().Kept(db).Where(d => d.VesselId == vessel && d.AssetId != null && !released.Contains(d.Id)).OrderBy(d => d.Id).Take(Limit + 1)
            .Select(d => new { d.Id, AssetId = d.AssetId!.Value, d.FieldsJson }).ToArrayAsync(ct);
        if (rows.Length > Limit) return null;
        try
        {
            return rows.Select(d => { var f = DefectPolicy.ReadFields(d.FieldsJson); return (d.AssetId, Item: new AssetOpenDefect(d.Id, Value(f, "defect_no"), Value(f, "failure_consequence"))); })
                .GroupBy(x => x.AssetId).ToDictionary(g => g.Key, g => g.Select(x => x.Item).ToArray());
        }
        catch (InvalidDataException) { return null; }
    }

    private static async Task<IResult> Analytics(HttpContext h, PoseidonDbContext db)
    {
        var (_, vessel, failure) = await TechnicalRecordCommands.ReadGate(h, db, AnalyticsAction, CanReadAnalytics, "periodFrom", "periodTo"); if (failure != null) return failure;
        var now = TechnicalRecordCommands.Now(h); var ct = h.RequestAborted;
        // The caller names the period: there is no approved default window.
        if (!DowntimePolicy.TryInstant(h.Request.Query["periodFrom"], out var from) || !DowntimePolicy.TryInstant(h.Request.Query["periodTo"], out var to) ||
            from >= to || to > now || (to - from).TotalDays > MaxPeriodDays) return await TechnicalRecordCommands.Fail(h, AnalyticsAction, 400, "invalid_query");
        async Task<IResult> Done(string? reason, ReliabilityAnalyticsRow[] items, int withoutDefect = 0, int withoutEquipment = 0)
        {
            await TechnicalRecordCommands.Audit(h, AnalyticsAction, "Success", vessel);
            return Results.Json(new ReliabilityAnalyticsView(vessel, reason == null ? Available : Unknown, reason, from, to, ReliabilityPolicy.Algorithm, ReliabilityPolicy.SourceVersion,
                now, items, withoutDefect, withoutEquipment), TechnicalRecordCommands.Json);
        }
        var downtimes = await db.Downtimes.AsNoTracking().Kept(db).Where(d => d.VesselId == vessel).OrderBy(d => d.Id).Take(Limit + 1)
            .Select(d => new { d.Id, d.FieldsJson, d.OriginJson, d.ClosureState }).ToArrayAsync(ct);
        if (downtimes.Length > Limit) return await Done("DOWNTIME_PROJECTION_LIMIT_EXCEEDED", []);
        var byDefect = new Dictionary<Guid, List<ReliabilityDowntime>>(); var withoutDefect = 0;
        try
        {
            foreach (var d in downtimes)
            {
                var f = DowntimePolicy.ReadFields(vessel, d.FieldsJson); var technical = Value(f, "downtime_type") == ReliabilityPolicy.FailureDowntimeType;
                DateTimeOffset? start = DowntimePolicy.TryInstant(Value(f, "start_at"), out var s) ? s : null, end = DowntimePolicy.TryInstant(Value(f, "end_at"), out var x) ? x : null;
                var origin = OperationalDowntimeEndpoints.Origin(d.OriginJson);
                if (origin?.Kind != "Defect") { if (technical && (start == null || start < to && (end == null || end > from))) withoutDefect++; continue; }
                if (!byDefect.TryGetValue(origin.Id, out var list)) byDefect[origin.Id] = list = [];
                list.Add(new(d.Id, start, end, d.ClosureState is "VERIFIED" or "CLOSED", technical));
            }
        }
        catch (InvalidDataException) { return await Done("DOWNTIME_SOURCE_UNAVAILABLE", []); }
        var ids = byDefect.Keys.ToArray();
        var defects = await db.Defects.AsNoTracking().Where(d => d.VesselId == vessel && ids.Contains(d.Id)).Select(d => new { d.Id, d.AssetId }).ToArrayAsync(ct);
        var assessed = (await db.DefectLifecycleRecords.AsNoTracking().Where(r => r.VesselId == vessel && ids.Contains(r.DefectId) && r.Kind == "ASSESS").Select(r => r.DefectId).Distinct().ToArrayAsync(ct)).ToHashSet();
        var released = (await Released(db, vessel).Where(id => ids.Contains(id)).ToArrayAsync(ct)).ToHashSet();
        var rows = ReliabilityPolicy.Evaluate(defects.Where(d => d.AssetId != null).Select(d =>
            new ReliabilityDefect(d.Id, d.AssetId!.Value, assessed.Contains(d.Id), released.Contains(d.Id), [.. byDefect[d.Id]])), from, to);
        var assetIds = rows.Select(r => r.AssetId).ToArray();
        var names = (await db.Assets.AsNoTracking().Where(a => a.VesselId == vessel && assetIds.Contains(a.Id)).Select(a => new { a.Id, a.Code, a.Name }).ToArrayAsync(ct)).ToDictionary(a => a.Id);
        return await Done(null, rows.Select(r => new ReliabilityAnalyticsRow(names.GetValueOrDefault(r.AssetId)?.Code, names.GetValueOrDefault(r.AssetId)?.Name, r)).ToArray(),
            withoutDefect, defects.Count(d => d.AssetId == null));
    }
}
