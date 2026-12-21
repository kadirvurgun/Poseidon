using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// UX-OPS-GRID: the equipment, plan, meter and reliability pages open on every vessel the reader may see. Read only, with the read permission of
// the one-vessel read, one bound for the whole list and the shared vessel gate (OperationFleet); what a row says is computed as on its vessel.
public sealed record EquipmentFleetRow(Guid Id, Guid VesselId, string VesselCode, string VesselName, uint Version, string? Code, string? Name, string Level, string? SystemFamily, string? EquipmentType,
    string Criticality, string? Maker, string? Model, string? SerialNumber, string Status, bool CanEdit,
    // NP-01 QA4: Criticality is the one in force; Waiting: a lower one that one person wrote waits for a second person.
    bool Waiting = false);
// Due: planned, not a safety result. Postponement: the effective state of an open or active postponement, null without one.
public sealed record MaintenancePlanFleetRow(Guid Id, Guid VesselId, string VesselCode, string VesselName, uint Version, Guid AssetId, string? AssetCode, string? AssetName, string? JobCode, string? JobTitle,
    string? PlanType, string? TriggerType, string DueState, string DueReason, string? NextDueDate, string? NextDueMeter, string? Postponement, string AssetCriticality, bool CanEdit, DateTimeOffset SavedAt,
    // NP-01 QA5: like the equipment list, the due and criticality are the ones in force; Waiting: a less strict change one person made waits for a second person.
    bool Waiting = false);
public sealed record MeasurementPointFleetRow(Guid Id, Guid VesselId, string VesselCode, string VesselName, string? AssetCode, string? AssetName, string? ParentCode, MeasurementPointDto Point);
// The four states tell which part of Entry may be read: AVAILABLE, UNKNOWN or ACCESS_REQUIRED, as on the page of the vessel.
public sealed record AssetReliabilityFleetRow(Guid Id, Guid VesselId, string VesselCode, string VesselName, string MaintenanceState, string HistoryState, string DefectState, string ConditionState, AssetReliabilityEntry Entry);

// How many plans one opening of the fleet list calculates: all of them, and of these the ones with a meter or observation source, which cost one or two queries each. Measured 16.12.2026: 2000 plans with 300 of them take about 1 s.
internal sealed record DuePlanScan(int Plans, int Sourced)
{
    internal static readonly DuePlanScan Default = new(2000, 300);
}

public static class TechnicalFleetLists
{
    public static void MapTechnicalFleetLists(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/pms").RequireAuthorization("DirectoryRead");
        g.MapGet("/equipment/fleet", Equipment).WithName("EquipmentFleetList").Produces<OperationFleetPage<EquipmentFleetRow>>();
        g.MapGet("/maintenance-plans/fleet", Plans).WithName("MaintenancePlanFleetList").Produces<OperationFleetPage<MaintenancePlanFleetRow>>();
        g.MapGet("/running-hours/fleet", (HttpContext h, PoseidonDbContext db, MaintenanceObservationSettings s) => Points(h, db, s, counters: true)).WithName("RunningHoursFleetList").Produces<OperationFleetPage<MeasurementPointFleetRow>>();
        g.MapGet("/condition-points/fleet", (HttpContext h, PoseidonDbContext db, MaintenanceObservationSettings s) => Points(h, db, s, counters: false)).WithName("ConditionPointFleetList").Produces<OperationFleetPage<MeasurementPointFleetRow>>();
        g.MapGet("/asset-reliability/fleet", TechnicalScreenEndpoints.AssetFleet).WithName("AssetReliabilityFleetList").Produces<OperationFleetPage<AssetReliabilityFleetRow>>();
    }

    private static bool ReadsEquipment(TrustedActor? a) => a != null && TechnicalEndpoints.Read(a, "equipment");
    private static bool ReadsPlans(TrustedActor? a) => a != null && MaintenanceCurrentReader.Permitted(a);

    private static async Task<IResult> Equipment(HttpContext h, PoseidonDbContext db)
    {
        const string action = "EquipmentRead";
        var g = await OperationFleet.Open(h, db, action, ReadsEquipment, shipsOnly: false); if (g.Refusal != null) return g.Refusal;
        var ids = g.Reach.Ids; bool writes(Guid v) => TechnicalEndpoints.Write(g.Actor, v, "equipment");
        var rows = await db.Assets.AsNoTracking().Where(a => ids.Contains(a.VesselId)).OrderBy(a => a.Code).ThenBy(a => a.Id).Take(OperationFleet.Page + 1).ToArrayAsync(h.RequestAborted);
        var held = new Dictionary<Guid, Dictionary<Guid, (string Criticality, bool Waiting)>>();
        foreach (var vessel in rows.Take(OperationFleet.Page).Select(a => a.VesselId).Distinct()) held[vessel] = await ReadinessEasing.Equipment(db, vessel, h.RequestAborted);
        var items = rows.Take(OperationFleet.Page).Select(a => { var v = g.Reach.Named(a.VesselId); (string Criticality, bool Waiting) force = held[a.VesselId].GetValueOrDefault(a.Id, (EquipmentCriticality.Of(a.Criticality), false));
            return new EquipmentFleetRow(a.Id, v.Id, v.Code, v.Name, a.Version, a.Code, a.Name, a.Level, a.SystemFamily, a.EquipmentType, force.Criticality, a.Maker, a.Model, a.SerialNumber, a.Status, writes(v.Id), force.Waiting); }).ToArray();
        return await OperationFleet.Answer(h, db, action, g, ReadsEquipment, items, rows.Length > OperationFleet.Page, writes);
    }

    // Whether a plan is due is calculated, so the database cannot choose the due ones. Every plan in scope is calculated up to this bound and
    // the due ones are chosen for the page; when a plan in scope was not calculated the answer says that a due plan may be missing.
    internal const string DueSelectionLimited = "DueSelectionLimited";
    // A due plan first, then one that could not be calculated, then the earliest due date.
    internal static T[] DueFirst<T>(IEnumerable<T> plans, Func<T, (string State, DateOnly? Date, string Vessel, Guid Id)> key) =>
        [.. plans.Select(p => (Plan: p, Key: key(p))).OrderBy(x => x.Key.State == "Due" ? 0 : x.Key.State == "NotDue" ? 2 : 1).ThenBy(x => x.Key.Date ?? DateOnly.MaxValue)
            .ThenBy(x => x.Key.Vessel, StringComparer.Ordinal).ThenBy(x => x.Key.Id).Select(x => x.Plan)];

    // A plan that reads a meter or an observation; its due cannot be calculated without a query of its own.
    private static bool Sourced(string content) => JsonSerializer.Deserialize<MaintenanceInputs>(content) is { } inputs && (inputs.ObservationId ?? inputs.MeasurementPointId) != null;

    private static async Task<IResult> Plans(HttpContext h, PoseidonDbContext db)
    {
        const string action = "MaintenanceRead";
        var g = await OperationFleet.Open(h, db, action, ReadsPlans, shipsOnly: false); if (g.Refusal != null) return g.Refusal;
        var ct = h.RequestAborted; var ids = g.Reach.Ids; var now = RiskCommands.Now(h); bool writes(Guid v) => TechnicalEndpoints.Write(g.Actor, v, "maintenance");
        var scan = h.RequestServices.GetService<DuePlanScan>() ?? DuePlanScan.Default;
        var picked = await db.MaintenancePlans.AsNoTracking().Where(p => ids.Contains(p.VesselId)).OrderBy(p => p.VesselId).ThenBy(p => p.Id).Select(p => new { p.Id, p.VesselId, p.ContentJson }).Take(scan.Plans + 1).ToArrayAsync(ct);
        var sourced = 0; var chosen = picked.Take(scan.Plans).Where(p => !Sourced(p.ContentJson) || sourced++ < scan.Sourced).ToArray(); var limited = chosen.Length < picked.Length;
        var settings = h.RequestServices.GetRequiredService<MaintenanceObservationSettings>(); var calculated = new List<(Vessel Vessel, MaintenanceCurrentProjection Plan)>();
        foreach (var group in chosen.GroupBy(p => p.VesselId))
            calculated.AddRange((await MaintenanceCurrentReader.ReadOwned(group.Key, db, TechnicalEndpoints.EligibleOwners(h, group.Key), settings, now, ct, planIds: [.. group.Select(p => p.Id)], withPostponements: false))
                .Select(p => (g.Reach.Named(group.Key), p)));
        var shown = DueFirst(calculated, x => (x.Plan.Row.Due.State, x.Plan.Row.Due.NextDueDate, x.Vessel.Code, x.Plan.Row.Id)).Take(OperationFleet.Page).ToArray(); var items = new Dictionary<Guid, MaintenancePlanFleetRow>();
        foreach (var group in shown.GroupBy(x => x.Vessel.Id))
        {
            var v = g.Reach.Named(group.Key); var plans = group.Select(x => x.Plan).ToArray();
            var postponed = await MaintenancePostponementEndpoints.Summaries(db, v.Id, [.. plans.Select(p => p.Row.Id)], plans.GroupBy(p => p.Row.AssetId).ToDictionary(p => p.Key, p => p.First().Row.AssetCriticality), now, ct);
            var assetIds = plans.Select(p => p.Row.AssetId).Distinct().ToArray(); var jobIds = plans.Where(p => p.Row.JobId != null).Select(p => p.Row.JobId!.Value).Distinct().ToArray();
            var assets = await db.Assets.AsNoTracking().Where(a => a.VesselId == v.Id && assetIds.Contains(a.Id)).Select(a => new { a.Id, a.Code, a.Name }).ToDictionaryAsync(a => a.Id, ct);
            var jobs = await db.MaintenanceJobs.AsNoTracking().Where(j => j.VesselId == v.Id && jobIds.Contains(j.Id)).Select(j => new { j.Id, j.Code, j.Title }).ToDictionaryAsync(j => j.Id, ct);
            foreach (var p in plans) { var r = p.Row; var asset = assets.GetValueOrDefault(r.AssetId); var job = r.JobId is { } j ? jobs.GetValueOrDefault(j) : null;
                items[r.Id] = new(r.Id, v.Id, v.Code, v.Name, r.Version, r.AssetId, asset?.Code, asset?.Name, job?.Code, job?.Title, r.Inputs.PlanType, r.Inputs.TriggerType, r.Due.State, r.Due.Reason,
                    r.Due.NextDueDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), r.Due.NextDueMeter, postponed.GetValueOrDefault(r.Id)?.EffectiveState, r.AssetCriticality, writes(v.Id), r.SavedAt, r.Waiting is { Length: > 0 }); }
        }
        return await OperationFleet.Answer(h, db, action, g, ReadsPlans, [.. shown.Select(x => items[x.Plan.Row.Id])], limited || picked.Length > OperationFleet.Page, writes, limited ? [DueSelectionLimited] : []);
    }

    private static async Task<IResult> Points(HttpContext h, PoseidonDbContext db, MaintenanceObservationSettings settings, bool counters)
    {
        const string action = "MeasurementRead";
        var g = await OperationFleet.Open(h, db, action, MeasurementPointEndpoints.CanRead, shipsOnly: false); if (g.Refusal != null) return g.Refusal;
        var ct = h.RequestAborted; var ids = g.Reach.Ids; var now = RiskCommands.Now(h);
        var rows = await db.MeasurementPoints.AsNoTracking().Where(p => ids.Contains(p.VesselId) && (p.Kind == PmsMeasurementPolicy.RunningHours) == counters)
            .OrderBy(p => p.Code).ThenBy(p => p.Id).Take(OperationFleet.Page + 1).ToArrayAsync(ct);
        var shown = rows.Take(OperationFleet.Page).ToArray(); var points = shown.Select(p => p.Id).ToArray(); var assetIds = shown.Select(p => p.AssetId).Distinct().ToArray();
        var parents = shown.Where(p => p.ParentPointId != null).Select(p => p.ParentPointId!.Value).Distinct().ToArray();
        var latest = (await db.MeasurementReadings.AsNoTracking().Where(r => ids.Contains(r.VesselId) && points.Contains(r.PointId)).GroupBy(r => r.PointId)
            .Select(x => x.OrderByDescending(r => r.MeasuredAt).ThenByDescending(r => r.RecordedAt).ThenByDescending(r => r.Id).First()).ToArrayAsync(ct)).ToDictionary(r => r.PointId);
        var assets = await db.Assets.AsNoTracking().Where(a => ids.Contains(a.VesselId) && assetIds.Contains(a.Id)).Select(a => new { a.Id, a.Code, a.Name }).ToDictionaryAsync(a => a.Id, ct);
        var codes = await db.MeasurementPoints.AsNoTracking().Where(p => ids.Contains(p.VesselId) && parents.Contains(p.Id)).Select(p => new { p.Id, p.Code }).ToDictionaryAsync(p => p.Id, p => p.Code, ct);
        var pending = new Dictionary<Guid, ILookup<Guid, PendingChange>>();
        foreach (var vessel in shown.Select(p => p.VesselId).Distinct()) pending[vessel] = await ReadinessEasing.Pending(db, vessel, ReadinessEasingPolicy.Measurement, ct);
        var items = shown.Select(p => { var v = g.Reach.Named(p.VesselId); var asset = assets.GetValueOrDefault(p.AssetId);
            return new MeasurementPointFleetRow(p.Id, v.Id, v.Code, v.Name, asset?.Code, asset?.Name, p.ParentPointId is { } parent ? codes.GetValueOrDefault(parent) : null,
                MeasurementPointEndpoints.InForce(p, latest.GetValueOrDefault(p.Id), pending[p.VesselId][p.Id], settings, now)); }).ToArray();
        return await OperationFleet.Answer(h, db, action, g, MeasurementPointEndpoints.CanRead, items, rows.Length > OperationFleet.Page, v => MeasurementPointEndpoints.CanWrite(g.Actor, v));
    }
}

public static partial class TechnicalScreenEndpoints
{
    internal const string EquipmentWithheld = "EquipmentWithheld";
    // Vessel by vessel, each computed as on its own page, until the bound of the list is reached. A vessel whose equipment passes the bound
    // of its own page is left out and named in the coverage; it is never shown as a vessel without equipment.
    internal static async Task<IResult> AssetFleet(HttpContext h, PoseidonDbContext db)
    {
        var g = await OperationFleet.Open(h, db, AssetAction, CanReadAssets, shipsOnly: false); if (g.Refusal != null) return g.Refusal;
        var items = new List<AssetReliabilityFleetRow>(); var withheld = false;
        foreach (var v in g.Reach.Read)
        {
            if (items.Count > OperationFleet.Page) break;
            var view = await AssetView(h, db, g.Actor, v.Id, RiskCommands.Now(h)); withheld |= view.State != Available;
            items.AddRange(view.Items.Select(a => new AssetReliabilityFleetRow(a.AssetId, v.Id, v.Code, v.Name, view.MaintenanceState, view.HistoryState, view.DefectState, view.ConditionState, a)));
        }
        return await OperationFleet.Answer(h, db, AssetAction, g, CanReadAssets, [.. items.Take(OperationFleet.Page)], items.Count > OperationFleet.Page, _ => false, withheld ? [EquipmentWithheld] : []);
    }
}
