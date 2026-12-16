using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// UX-OPS-REMOVE: which record of another module still relies on an operational record. Such a record is not cancelled, because a risk assessment, a
// docking package, a departure record or a log that names it would then rest on something that never counted. The person first takes the link out of the
// other record. A link does not hold when the record that carries it is out of use itself: cancelled, withdrawn, retracted or rejected.
//
// Every place that can name one of the nine families is listed here, so that the decision is taken once:
//   nothing in the product can name a fuel entry or a watch handover by its id, so these two have no family;
//   a departure decision keeps a copy of its reasons; only a released work order and an assessed, critical or unknown defect are in it, and these are never cancelled;
//   an inbox notice, a receipt and an audit row only report what happened.
internal static partial class RecordCancellationLinks
{
    // Read returns texts that contain the ids in use. Vessels: the ships of the records. Key: the id of the one record that is being cancelled or shown.
    // ByRecord: the link is inside the text of logs that grow every watch. It is looked up for one record (its page and the command), not for a list.
    internal sealed record Family(string Name, string Module, Func<PoseidonDbContext, Guid[], string, IQueryable<string>> Read, bool ByRecord = false);

    private const string WorkOrder = RecordCancellationPolicy.WorkOrder, Defect = RecordCancellationPolicy.Defect, Noon = RecordCancellationPolicy.Noon, Deck = RecordCancellationPolicy.Deck,
        Engine = RecordCancellationPolicy.Engine, Port = RecordCancellationPolicy.Port, Downtime = RecordCancellationPolicy.Downtime;
    private static readonly string[] OutOfUse = [ShipRecordPolicy.Withdrawn, ShipRecordPolicy.Retracted];

    internal static readonly Family[] Families = [
        // NP-12: material taken from stock for a work order, and a purchase that was asked for because of it. A movement is never undone, only corrected by another one.
        new("stock-movement", WorkOrder, (db, v, _) => db.StockMovements.Where(m => m.VesselId != null && v.Contains(m.VesselId.Value) && m.WorkOrderId != null).Select(m => m.WorkOrderId!.Value.ToString())),
        new("purchase-requisition", WorkOrder, (db, v, _) => db.PurchaseRequisitions.Where(r => v.Contains(r.VesselId) && r.WorkOrderId != null && r.State != PurchasePolicy.Rejected && r.State != PurchasePolicy.Cancelled).Select(r => r.WorkOrderId!.Value.ToString())),
        new("postponement", WorkOrder, (db, v, _) => db.MaintenancePostponements.Where(p => v.Contains(p.VesselId) && p.WorkOrderId != null && p.State != MaintenancePostponementPolicy.Rejected).Select(p => p.WorkOrderId!.Value.ToString())),
        new("postponement", Defect, (db, v, _) => db.MaintenancePostponements.Where(p => v.Contains(p.VesselId) && p.DefectIdsJson != "[]" && p.State != MaintenancePostponementPolicy.Rejected).Select(p => p.DefectIdsJson)),
        new("service-report", WorkOrder, (db, v, _) => db.ServiceReports.Where(s => v.Contains(s.VesselId) && s.WorkOrderId != null).Select(s => s.WorkOrderId!.Value.ToString())),
        new("service-report", Defect, (db, v, _) => db.ServiceReports.Where(s => v.Contains(s.VesselId) && s.DefectLinksJson != "[]").Select(s => s.DefectLinksJson)),
        new("risk-assessment", WorkOrder, (db, v, _) => Risks(db, v, "\"WorkOrder\"")),
        new("risk-assessment", Defect, (db, v, _) => Risks(db, v, "\"Defect\"")),
        new("risk-assessment", Downtime, (db, v, _) => Risks(db, v, "\"OperationalEvent\"")),
        new("drydock", WorkOrder, (db, v, _) => Drydock(db, v, "\"WORK_ORDER\"")),
        new("drydock", Defect, (db, v, _) => Drydock(db, v, "\"DEFECT\"")),
        // A downtime names its origin (a defect, a work order or an engine log) and may name a defect and a work order as fields.
        new("downtime-origin", WorkOrder, (db, v, _) => Origins(db, v)),
        new("downtime-origin", Defect, (db, v, _) => Origins(db, v)),
        new("downtime-origin", Engine, (db, v, _) => Origins(db, v)),
        new("downtime-field", WorkOrder, (db, v, _) => Downtimes(db, v, "work-order:")),
        new("downtime-field", Defect, (db, v, _) => Downtimes(db, v, "defect:")),
        // The last event of a target decides whether an engine log still names it.
        new("engine-log-reference", WorkOrder, (db, v, _) => References(db, v, WorkOrder).Select(e => e.WorkOrderId!.Value.ToString())),
        new("engine-log-reference", Defect, (db, v, _) => References(db, v, Defect).Select(e => e.DefectId!.Value.ToString())),
        new("engine-log-field", WorkOrder, (db, v, key) => db.DailyOperations.Kept(db).Where(d => v.Contains(d.VesselId) && d.Kind == Engine && d.FieldsJson.Contains("work-order:" + key)).Select(d => d.FieldsJson), ByRecord: true),
        new("load-line-record", Defect, (db, v, _) => db.ShipRecords.Where(r => v.Contains(r.VesselId) && r.Kind == ShipRecordPolicy.LoadLine && !OutOfUse.Contains(r.State) && r.ContentJson.Contains("defect:")).Select(r => r.ContentJson)),
        // While a correction is prepared the last verified version stays in force.
        new("load-line-record-in-force", Defect, (db, v, _) => db.ShipRecordRevisions.Where(r => v.Contains(r.VesselId) && r.ContentJson.Contains("defect:") &&
            db.ShipRecords.Any(h => h.Id == r.RecordId && h.Kind == ShipRecordPolicy.LoadLine && h.AcceptedRevision == r.Revision && !OutOfUse.Contains(h.State))).Select(r => r.ContentJson)),
        new("tug-daily-log", Defect, (db, v, key) => db.TugDailyLogs.Where(l => v.Contains(l.VesselId) && l.ContentJson.Contains(key)).Select(l => l.ContentJson), ByRecord: true),
        new("pilot-evidence", WorkOrder, (db, v, _) => Pilot(db, v, PilotProgramCatalog.WorkOrder)),
        new("pilot-evidence", Defect, (db, v, _) => Pilot(db, v, PilotProgramCatalog.Defect)),
        // A fuel entry or a port activity that was started from a daily log takes its figures from there.
        new("fuel-or-port-origin", Noon, (db, v, _) => Started(db, v)),
        new("fuel-or-port-origin", Engine, (db, v, _) => Started(db, v)),
        new("departure-weather", Noon, (db, v, _) => Weather(db, v)),
        new("departure-weather", Deck, (db, v, _) => Weather(db, v)),
        new("noon-port", Port, (db, v, key) => db.DailyOperations.Kept(db).Where(d => v.Contains(d.VesselId) && d.Kind == Noon && d.FieldsJson.Contains("port-call:" + key)).Select(d => d.FieldsJson), ByRecord: true),
        new("pre-survey-plan", Port, (db, v, _) => db.PreSurveyChecklistRevisions.Where(r => v.Contains(r.VesselId) && r.PortCallId != null && db.PreSurveyChecklists.Any(h => h.Id == r.ChecklistId && h.Revision == r.Revision)).Select(r => r.PortCallId!.Value.ToString())),
    ];

    // A link of these kinds needs no look at the text of every log; an empty list has nothing to look up.
    internal static async Task<HashSet<Guid>> Live(PoseidonDbContext db, string module, Guid[] ids, Guid[] vessels, CancellationToken ct)
    {
        var named = new HashSet<Guid>(); var one = ids.Length == 1 ? ids[0] : (Guid?)null;
        foreach (var family in Families.Where(f => f.Module == module && (!f.ByRecord || one != null)))
            foreach (var text in await family.Read(db, vessels, one?.ToString("D") ?? "").ToArrayAsync(ct)) named.UnionWith(Ids(text));
        named.IntersectWith(ids);
        return named;
    }
    internal static IEnumerable<Guid> Ids(string text) => Id().Matches(text).Select(m => Guid.Parse(m.Value));
    [GeneratedRegex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")] private static partial Regex Id();

    private static IQueryable<string> Risks(PoseidonDbContext db, Guid[] vessels, string kind) => db.RiskAssessments.Where(r => vessels.Contains(r.VesselId) && r.LinksJson.Contains(kind)).Select(r => r.LinksJson);
    private static IQueryable<string> Drydock(PoseidonDbContext db, Guid[] vessels, string kind) => db.DrydockPackages.Where(p => vessels.Contains(p.VesselId) && p.State != DrydockPolicy.Cancelled && p.ContentJson.Contains(kind)).Select(p => p.ContentJson);
    private static IQueryable<string> Origins(PoseidonDbContext db, Guid[] vessels) => db.Downtimes.Kept(db).Where(d => vessels.Contains(d.VesselId) && d.OriginJson != null).Select(d => d.OriginJson!);
    private static IQueryable<string> Downtimes(PoseidonDbContext db, Guid[] vessels, string source) => db.Downtimes.Kept(db).Where(d => vessels.Contains(d.VesselId) && d.FieldsJson.Contains(source)).Select(d => d.FieldsJson);
    private static IQueryable<string> Started(PoseidonDbContext db, Guid[] vessels) => db.ShipOperations.Kept(db).Where(o => vessels.Contains(o.VesselId) && o.OriginJson != null).Select(o => o.OriginJson!);
    private static IQueryable<string> Pilot(PoseidonDbContext db, Guid[] vessels, string type) => db.PilotChecklistLinks.Where(l => l.RecordType == type && l.WithdrawnAt == null && l.RecordVesselId != null && vessels.Contains(l.RecordVesselId.Value)).Select(l => l.RecordId.ToString());
    private static IQueryable<string> Weather(PoseidonDbContext db, Guid[] vessels) => db.SafetyRecords.Where(r => vessels.Contains(r.VesselId) && r.State != "WITHDRAWN" && r.State != "CANCELLED" && r.ContentJson.Contains("weather-log:")).Select(r => r.ContentJson);
    private static IQueryable<DailyEngineReferenceEvent> References(PoseidonDbContext db, Guid[] vessels, string kind) => db.DailyEngineReferenceEvents.Where(e => vessels.Contains(e.VesselId) && e.TargetKind == kind && e.Operation == "LINK" &&
        db.DailyOperations.Kept(db).Any(d => d.Id == e.RecordId && d.Kind == Engine) &&
        !db.DailyEngineReferenceEvents.Any(later => later.RecordId == e.RecordId && later.TargetKind == kind && later.WorkOrderId == e.WorkOrderId && later.DefectId == e.DefectId && later.Sequence > e.Sequence));
}
