using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// Owning readers for the reference fields of the operation records (11.01 rows 2128-2239). Each one reads its module with the caller's own
// read right and the vessel scope of the request. A pin is a link to one revision: it never verifies, approves or copies the linked record.
internal static class ReferenceText
{
    private const int MaxLabel = 300;
    internal static string Join(params string?[] parts) => string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
    private static string Cut(string text, int max) => text.Length <= max ? text : text[..(char.IsHighSurrogate(text[max - 1]) ? max - 1 : max)].TrimEnd();
    internal static string? Short(string? text) => text == null ? null : Cut(text, 80);
    // A draft may have no code and no name yet, and a text may be very long: a person still sees one line for the record.
    internal static string Name(string? text, long revision) => string.IsNullOrWhiteSpace(text) ? "r" + revision.ToString(CultureInfo.InvariantCulture) : text.Trim() is { Length: > MaxLabel } full ? Cut(full, MaxLabel) + "…" : text.Trim();
    internal static string? Day(DateTimeOffset? at) => at?.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    // "Unusable" says why the linked record must not be used any more, whichever of its revisions is linked.
    internal static DailyReferenceCheck Check(long? head, long revision, string qualification, string? unusable = null) => head == null || revision > head ? new("NotFound", null, "OWNING_RECORD_NOT_FOUND") :
        unusable != null ? new("ReviewRequired", head, unusable) : revision == head ? new("Current", head, qualification) : new("Superseded", head, "OWNING_REVISION_SUPERSEDED");
    internal static DailyReferenceOptionDto Option(string source, Guid id, long revision, string label, string qualification) => new(new DailyReferencePin(source, id, revision).Token, source, id, revision, Name(label, revision), qualification);
    // A refusal names the field it is about, so the form can say which link has to be chosen again.
    internal static object Refusal(string code, string? field) => field == null ? new { code } : new { code, errors = new Dictionary<string, string[]> { [field] = [code] } };
    internal static bool Matches(string label, string? search) => search == null || label.Contains(search, StringComparison.OrdinalIgnoreCase);
    // The other field of the same record. Null: the record does not name one yet.
    internal static DailyReferencePin? Pin(DailyReferenceContext c, string field) => c.Fields?.GetValueOrDefault(field) is { State: "Known", Value: { } text } && DailyReferencePin.TryParse(text, out var pin) ? pin : null;
    internal const int Batch = 200;
    // Most names come from a stored declaration that the database cannot search. The rows are read page by page in their order until enough of them match,
    // so no record is out of reach of the search and an opened list reads one page. A row that cannot be read or may not be chosen (null) is left out.
    internal static async Task<DailyReferenceOptionDto[]> Pick<T>(Func<int, int, Task<T[]>> page, Func<T, Task<DailyReferenceOptionDto?>> option, string? search, int take)
    {
        var items = new List<DailyReferenceOptionDto>(); var seen = new HashSet<string>();
        for (var skip = 0; ;)
        {
            var size = skip == 0 && search == null ? take : Batch; var rows = await page(skip, size);
            foreach (var row in rows)
            {
                DailyReferenceOptionDto? item; try { item = await option(row); } catch (Exception ex) when (ex is InvalidDataException or JsonException) { continue; }
                // A record saved between two pages can move to the next one.
                if (item != null && Matches(item.Label, search) && seen.Add(item.Token)) items.Add(item);
                if (items.Count >= take) return [.. items];
            }
            if (rows.Length < size) return [.. items];
            skip += rows.Length;
        }
    }
    // The query needs an unambiguous order.
    internal static Task<DailyReferenceOptionDto[]> Pick<T>(IQueryable<T> rows, Func<T, DailyReferenceOptionDto?> option, string? search, int take, CancellationToken ct) =>
        Pick((skip, size) => rows.Skip(skip).Take(size).ToArrayAsync(ct), r => Task.FromResult(option(r)), search, take);
}

internal sealed class VoyageReferenceReader : IDailyReferenceReader
{
    private const string Qualification = "MANUAL_VOYAGE_RECORD_NO_LIVE_POSITION";
    public string Source => "voyage";
    public bool Supports(string kind, string field) => field == "voyage_id" && (kind is "Noon" or "Fuel" or "Port" or "Downtime" || ShipRecordPolicy.Kinds.Contains(kind));
    public bool Available(TrustedActor actor) => VoyageEndpoints.Reads(actor);
    private static string Text(Voyage v) => ReferenceText.Join(v.Code, v.FromPort == null && v.ToPort == null ? null : (v.FromPort ?? "?") + " - " + (v.ToPort ?? "?"), ReferenceText.Day(v.ActualDepartureAt ?? v.PlannedDepartureAt));
    public async Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct)
    {
        var head = await c.Db.Voyages.AsNoTracking().Where(v => v.VesselId == c.VesselId && v.Id == pin.Id).Select(v => new { v.Revision, v.State }).SingleOrDefaultAsync(ct);
        return ReferenceText.Check(head?.Revision, pin.Revision, Qualification, head?.State == VoyagePolicy.Cancelled ? "VOYAGE_CANCELLED" : null);
    }
    public Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct) => ReferenceText.Pick(
        c.Db.Voyages.AsNoTracking().Where(v => v.VesselId == c.VesselId && v.State != VoyagePolicy.Cancelled).OrderByDescending(v => v.SavedAt).ThenBy(v => v.Id),
        v => ReferenceText.Option(Source, v.Id, v.Revision, Text(v), Qualification), c.Search, take, ct);
    public async Task<string?> Label(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) =>
        await c.Db.Voyages.AsNoTracking().SingleOrDefaultAsync(v => v.VesselId == c.VesselId && v.Id == pin.Id, ct) is { } row ? Text(row) : null;
}

// 60.01 paragraph:384, 1593, 1596: the port call belongs to the voyage and the port that the same record names.
internal sealed class VoyagePortCallReferenceReader : IDailyReferenceReader
{
    private const string Qualification = "PLANNED_PORT_CALL_NO_PORT_APPROVAL";
    public string Source => "voyage-port-call";
    public bool Supports(string kind, string field) => kind == "Port" && field == "port_call_id";
    public bool Available(TrustedActor actor) => VoyageEndpoints.Reads(actor);
    public IReadOnlyCollection<string> DependsOn => ["voyage_id", "port"];
    private static bool Fits(DailyReferenceContext c, VoyagePortCall p) => (ReferenceText.Pin(c, "voyage_id")?.Id ?? p.VoyageId) == p.VoyageId &&
        (ReferenceText.Pin(c, "port")?.Id ?? RecordReferences.ListItemId(CompanyRulePolicy.Ports, p.PortCode)) == RecordReferences.ListItemId(CompanyRulePolicy.Ports, p.PortCode);
    private static string Text(string voyage, VoyagePortCall p, CompanyRule list) => ReferenceText.Join(voyage, "#" + p.Sequence.ToString(CultureInfo.InvariantCulture),
        CompanyRuleEndpoints.Content(list).Items.Single(i => i.Key == p.PortCode).Text, p.Terminal, ReferenceText.Day(p.PlannedArrivalAt));
    public async Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct)
    {
        var call = await c.Db.VoyagePortCalls.AsNoTracking().SingleOrDefaultAsync(p => p.VesselId == c.VesselId && p.Id == pin.Id, ct);
        var cancelled = call != null && await c.Db.Voyages.AnyAsync(v => v.VesselId == c.VesselId && v.Id == call.VoyageId && v.State == VoyagePolicy.Cancelled, ct);
        return ReferenceText.Check(call?.Revision, pin.Revision, Qualification, call == null ? null : call.Withdrawn ? "PORT_CALL_WITHDRAWN" : cancelled ? "VOYAGE_CANCELLED" : Fits(c, call) ? null : "PORT_CALL_OF_ANOTHER_VOYAGE_OR_PORT");
    }
    public async Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct)
    {
        var voyage = ReferenceText.Pin(c, "voyage_id")?.Id;
        var rows = from p in c.Db.VoyagePortCalls.AsNoTracking().Where(p => p.VesselId == c.VesselId && !p.Withdrawn && (voyage == null || p.VoyageId == voyage))
                          join v in c.Db.Voyages.AsNoTracking().Where(v => v.State != VoyagePolicy.Cancelled) on p.VoyageId equals v.Id
                          orderby v.SavedAt descending, v.Id, p.Sequence, p.Id select new { Call = p, v.Code };
        var lists = new Dictionary<Guid, CompanyRule>();
        return await ReferenceText.Pick((skip, size) => rows.Skip(skip).Take(size).ToArrayAsync(ct), async row =>
        {
            if (!Fits(c, row.Call)) return null;
            if (!lists.TryGetValue(row.Call.PortListId, out var list)) lists[row.Call.PortListId] = list = (await CompanyRuleEndpoints.Pinned(c.Db, row.Call.PortListId, ct))!;
            return ReferenceText.Option(Source, row.Call.Id, row.Call.Revision, Text(row.Code, row.Call, list), Qualification);
        }, c.Search, take);
    }
    public async Task<string?> Label(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) =>
        await c.Db.VoyagePortCalls.AsNoTracking().SingleOrDefaultAsync(p => p.VesselId == c.VesselId && p.Id == pin.Id, ct) is { } row ?
            Text(await c.Db.Voyages.AsNoTracking().Where(v => v.Id == row.VoyageId).Select(v => v.Code).SingleAsync(ct), row, (await CompanyRuleEndpoints.Pinned(c.Db, row.PortListId, ct))!) : null;
}

// One entry of an approved company list. The pin keeps the version of the list; it stays current as long as the valid list still has this code with this name.
internal abstract class CompanyListReferenceReader(string list, string source) : IDailyReferenceReader
{
    private const string Qualification = "DEFINED_BY_THE_COMPANY";
    public string Source => source;
    public string? CompanyList => list;
    public abstract bool Supports(string kind, string field);
    // Some lists have entries for one kind of record only.
    protected virtual bool Fits(string kind, RuleItem item) => true;
    public bool Available(TrustedActor actor) => actor.CanRead;
    private RuleItem? Item(CompanyRule? rule, Guid id) => rule == null ? null : CompanyRuleEndpoints.Content(rule).Items.SingleOrDefault(i => RecordReferences.ListItemId(list, i.Key) == id);
    private Task<CompanyRule?> Version(DailyReferenceContext c, long revision, CancellationToken ct) => c.Db.CompanyRules.AsNoTracking().SingleOrDefaultAsync(r => r.Kind == list && r.Revision == revision && r.ApprovedAt != null, ct);
    private static string Text(RuleItem i) => i.Text + " (" + i.Key + ")";
    public async Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct)
    {
        if (Item(await Version(c, pin.Revision, ct), pin.Id) is not { } pinned || !Fits(c.Kind, pinned)) return new("NotFound", null, "OWNING_RECORD_NOT_FOUND");
        var valid = await CompanyRuleEndpoints.Current(c.Db, list, ct);
        return Item(valid, pin.Id)?.Text == pinned.Text ? new("Current", valid!.Revision, Qualification) : new("Superseded", valid?.Revision, "NOT_IN_THE_VALID_LIST");
    }
    public async Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct) => await CompanyRuleEndpoints.Current(c.Db, list, ct) is not { } valid ? [] :
        [.. CompanyRuleEndpoints.Content(valid).Items.Where(i => Fits(c.Kind, i)).OrderBy(i => i.Text, StringComparer.OrdinalIgnoreCase).Select(i => ReferenceText.Option(source, RecordReferences.ListItemId(list, i.Key), valid.Revision, Text(i), Qualification)).Where(o => ReferenceText.Matches(o.Label, c.Search)).Take(take)];
    public async Task<string?> Label(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) => Item(await Version(c, pin.Revision, ct), pin.Id) is { } item ? Text(item) : null;
}
internal sealed class PortListReferenceReader() : CompanyListReferenceReader(CompanyRulePolicy.Ports, "port-list")
{
    public override bool Supports(string kind, string field) => (kind, field) is ("Port", "port") or ("Fuel", "delivery_port");
}
internal sealed class SupplierListReferenceReader() : CompanyListReferenceReader(CompanyRulePolicy.Suppliers, "supplier-list")
{
    public override bool Supports(string kind, string field) => (kind, field) is ("Fuel", "supplier") or ("Spare", "preferred_supplier");
}

// 62.02 paragraph:286-306: the codes of a record book are written by the company, each for one book.
internal sealed class RecordCodeReferenceReader() : CompanyListReferenceReader(CompanyRulePolicy.RecordCodes, "record-code")
{
    public override bool Supports(string kind, string field) => ShipRecordPolicy.IsBook(kind) && field == "record_code";
    protected override bool Fits(string kind, RuleItem item) => item.Area == kind;
}

// 62.01 paragraph:340 and 2461-2467: the comparison method of a load line check is one the company approved; the product names none.
internal sealed class LoadLineMethodReferenceReader() : CompanyListReferenceReader(CompanyRulePolicy.LoadLineMethods, ShipRecordEndpoints.MethodSource)
{
    public override bool Supports(string kind, string field) => kind == ShipRecordPolicy.LoadLine && field == ShipRecordPolicy.ComparisonMethod;
}

// 60.01 paragraph:1555: a tank is an asset of the equipment list of this vessel, not a list of its own.
internal sealed class EquipmentReferenceReader : IDailyReferenceReader
{
    private const string Qualification = "DECLARED_EQUIPMENT_UNVERIFIED";
    public string Source => "equipment";
    public bool Supports(string kind, string field) => (kind, field) is ("Fuel", "tank_id") or ("WorkOrder", "equipment_id") or ("Job", "equipment_scope") || ShipRecordPolicy.Kinds.Contains(kind) && field is ShipRecordPolicy.TankField or "bwms_equipment";
    public bool Available(TrustedActor actor) => actor.CanRead && actor.Permissions.Contains("equipment.read");
    private static string Text(Asset a) => ReferenceText.Join(a.Code, a.Name, a.Location);
    private static bool Retired(Asset a) => a.Details?.Status == AssetDetails.Retired;
    public async Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct)
    {
        var asset = await c.Db.Assets.AsNoTracking().SingleOrDefaultAsync(a => a.VesselId == c.VesselId && a.Id == pin.Id, ct);
        return ReferenceText.Check(asset?.Revision, pin.Revision, Qualification, asset != null && Retired(asset) ? "EQUIPMENT_RETIRED" : null);
    }
    public Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct) => ReferenceText.Pick(
        c.Db.Assets.AsNoTracking().Where(a => a.VesselId == c.VesselId).OrderBy(a => a.Code).ThenBy(a => a.Id), a => Retired(a) ? null : ReferenceText.Option(Source, a.Id, a.Revision, Text(a), Qualification), c.Search, take, ct);
    public async Task<string?> Label(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) =>
        await c.Db.Assets.AsNoTracking().SingleOrDefaultAsync(a => a.VesselId == c.VesselId && a.Id == pin.Id, ct) is { } row ? Text(row) : null;
}

internal sealed class WorkOrderReferenceReader : IDailyReferenceReader
{
    private const string Qualification = "DECLARED_WORK_ORDER_NO_RELEASE";
    public string Source => "work-order";
    public bool Supports(string kind, string field) => (kind, field) is ("Engine", "work_orders") or ("Downtime", "linked_work_order");
    public bool Available(TrustedActor actor) => WorkOrderEndpoints.CanRead(actor);
    private static string Text(string json, DateTimeOffset saved)
    {
        var f = WorkOrderPolicy.ReadFields(json);
        return ReferenceText.Join(f["work_order_no"].Value ?? "?", ReferenceText.Short(f["description"].Value), ReferenceText.Day(saved));
    }
    public async Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) => ReferenceText.Check(
        await c.Db.WorkOrders.AsNoTracking().Where(w => w.VesselId == c.VesselId && w.Id == pin.Id).Select(w => (long?)w.Revision).SingleOrDefaultAsync(ct), pin.Revision, Qualification);
    public Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct) => ReferenceText.Pick(
        c.Db.WorkOrders.AsNoTracking().Where(w => w.VesselId == c.VesselId && w.SourceVersion == WorkOrderPolicy.SourceVersion).OrderByDescending(w => w.SavedAt).ThenBy(w => w.Id),
        w => ReferenceText.Option(Source, w.Id, w.Revision, Text(w.FieldsJson, w.SavedAt), Qualification), c.Search, take, ct);
    public async Task<string?> Label(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) =>
        await c.Db.WorkOrders.AsNoTracking().SingleOrDefaultAsync(w => w.VesselId == c.VesselId && w.Id == pin.Id, ct) is { } row ? Text(row.FieldsJson, row.SavedAt) : null;
}

internal sealed class DefectReferenceReader : IDailyReferenceReader
{
    private const string Qualification = "DECLARED_DEFECT_UNVERIFIED";
    public string Source => "defect";
    public bool Supports(string kind, string field) => (kind, field) is ("Downtime", "linked_defect") or (ShipRecordPolicy.LoadLine, "defect_ref");
    public bool Available(TrustedActor actor) => DefectEndpoints.CanRead(actor);
    private static string Text(string json, DateTimeOffset saved)
    {
        var f = DefectPolicy.ReadFields(json);
        return ReferenceText.Join(f.GetValueOrDefault("defect_no")?.Value ?? "?", ReferenceText.Short(f.GetValueOrDefault("failure_consequence")?.Value), ReferenceText.Day(saved));
    }
    public async Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) => ReferenceText.Check(
        await c.Db.Defects.AsNoTracking().Where(d => d.VesselId == c.VesselId && d.Id == pin.Id).Select(d => (long?)d.Revision).SingleOrDefaultAsync(ct), pin.Revision, Qualification);
    public Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct) => ReferenceText.Pick(
        c.Db.Defects.AsNoTracking().Where(d => d.VesselId == c.VesselId && d.SourceVersion == DefectPolicy.SourceVersion).OrderByDescending(d => d.SavedAt).ThenBy(d => d.Id),
        d => ReferenceText.Option(Source, d.Id, d.Revision, Text(d.FieldsJson, d.SavedAt), Qualification), c.Search, take, ct);
    public async Task<string?> Label(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) =>
        await c.Db.Defects.AsNoTracking().SingleOrDefaultAsync(d => d.VesselId == c.VesselId && d.Id == pin.Id, ct) is { } row ? Text(row.FieldsJson, row.SavedAt) : null;
}

// 60.01 paragraph:1676. A confidential report is never offered, linked or named here, not even to its readers: the record is shared more widely than the report.
internal sealed class SafetyEventReferenceReader : IDailyReferenceReader
{
    private const string Qualification = "DECLARED_EVENT_UNVERIFIED";
    public string Source => "safety-event";
    public bool Supports(string kind, string field) => (kind, field) is ("Downtime", "linked_event") or (ShipRecordPolicy.Security, "incident_ref");
    public bool Available(TrustedActor actor) => SafetyEventAccess.Reader(actor);
    private static IQueryable<SafetyEvent> Open(DailyReferenceContext c) => c.Db.SafetyEvents.AsNoTracking().Where(e => e.VesselId == c.VesselId && e.ReportingMode == SafetyEventPolicy.Named &&
        e.State != SafetyEventPolicy.Draft && e.State != SafetyEventPolicy.Withdrawn);
    private static string Text(SafetyEvent e) => ReferenceText.Join(e.EventNo, e.Category, ReferenceText.Day(e.SubmittedAt));
    public async Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) =>
        ReferenceText.Check(await Open(c).Where(e => e.Id == pin.Id).Select(e => (long?)e.Revision).SingleOrDefaultAsync(ct), pin.Revision, Qualification);
    public Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct) => ReferenceText.Pick(
        Open(c).OrderByDescending(e => e.SubmittedAt).ThenBy(e => e.Id), e => ReferenceText.Option(Source, e.Id, e.Revision, Text(e), Qualification), c.Search, take, ct);
    public async Task<string?> Label(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) => await Open(c).SingleOrDefaultAsync(e => e.Id == pin.Id, ct) is { } row ? Text(row) : null;
}

// The declared jobs of this vessel (59.04). A draft can be chosen: the name says so, and a job never releases work.
internal sealed class MaintenanceJobReferenceReader : IDailyReferenceReader
{
    private const string Qualification = "DECLARED_JOB_NO_RELEASE";
    public string Source => "maintenance-job";
    public bool Supports(string kind, string field) => (kind, field) is ("WorkOrder", "job_id");
    public bool Available(TrustedActor actor) => MaintenanceJobEndpoints.CanRead(actor);
    // A published job stays in force while somebody changes a draft of it: the published revision is offered until another person publishes the new one.
    private static (long Revision, string State) Offered(MaintenanceJobCard j) => j.InForce is { } p ? (p.Revision, MaintenanceJobDetails.Published) : (j.Revision, j.State);
    private static string Text(MaintenanceJobCard j) => ReferenceText.Join(j.Code, j.Title, Offered(j).State);
    private static async Task<MaintenanceJobCard?> Find(DailyReferenceContext c, Guid id, CancellationToken ct) => (await MaintenanceJobEndpoints.Cards(c.Db, c.VesselId, id, ct)).SingleOrDefault();
    public async Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct)
    {
        var job = await Find(c, pin.Id, ct);
        return ReferenceText.Check(job == null ? null : Offered(job).Revision, pin.Revision, Qualification, job?.State == MaintenanceJobDetails.Retired ? "JOB_RETIRED" : null);
    }
    public Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct) => ReferenceText.Pick((skip, size) => MaintenanceJobEndpoints.Cards(c.Db, c.VesselId, null, ct, size, skip),
        j => Task.FromResult(j.State == MaintenanceJobDetails.Retired ? null : ReferenceText.Option(Source, j.Id, Offered(j).Revision, Text(j), Qualification)), c.Search, take);
    public async Task<string?> Label(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) => await Find(c, pin.Id, ct) is { } job ? Text(job) : null;
}

internal sealed class SpareReferenceReader : IDailyReferenceReader
{
    private const string Qualification = "DECLARED_SPARE_NO_RESERVATION";
    public string Source => "critical-spare";
    public bool Supports(string kind, string field) => (kind, field) is ("Job", "required_spares");
    public bool Available(TrustedActor actor) => CriticalSpareEndpoints.CanRead(actor);
    private static string Text(CriticalSpareRevision r) { var d = CriticalSpareEndpoints.Content(r).Definition; return ReferenceText.Join(d.PartNumber, d.Name); }
    private static bool Retired(CriticalSpareRevision r) => CriticalSpareEndpoints.Content(r).Definition.Status == AssetDetails.Retired;
    public async Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct)
    {
        var spare = await CriticalSpareEndpoints.CurrentRevisions(c.Db, c.VesselId).SingleOrDefaultAsync(r => r.SpareId == pin.Id, ct);
        return ReferenceText.Check(spare?.Revision, pin.Revision, Qualification, spare != null && Retired(spare) ? "SPARE_RETIRED" : null);
    }
    public Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct) => ReferenceText.Pick(CriticalSpareEndpoints.CurrentRevisions(c.Db, c.VesselId).OrderByDescending(r => r.SavedAt).ThenBy(r => r.SpareId),
        r => Retired(r) ? null : ReferenceText.Option(Source, r.SpareId, r.Revision, Text(r), Qualification), c.Search, take, ct);
    public async Task<string?> Label(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) =>
        await c.Db.CriticalSpareRevisions.AsNoTracking().SingleOrDefaultAsync(r => r.VesselId == c.VesselId && r.SpareId == pin.Id && r.Revision == pin.Revision, ct) is { } row ? Text(row) : null;
}

// A position of the crew catalogue of this vessel. Positions are never changed, so there is one revision.
internal sealed class CrewPositionReferenceReader : IDailyReferenceReader
{
    private const string Qualification = "DECLARED_POSITION_NO_QUALIFICATION_DECISION";
    public string Source => "crew-position";
    public bool Supports(string kind, string field) => (kind, field) is ("Job", "required_rank") || ShipRecordPolicy.Kinds.Contains(kind) && field == "responsible_role";
    public bool Available(TrustedActor actor) => actor.CanRead && actor.Permissions.Contains("crew.read");
    private static string Text(CrewPosition p) => ReferenceText.Join(p.Rank, p.Code, p.Department);
    private static Task<CrewPosition?> Find(DailyReferenceContext c, Guid id, CancellationToken ct) => c.Db.CrewPositions.AsNoTracking().SingleOrDefaultAsync(p => p.VesselId == c.VesselId && p.Id == id, ct);
    public async Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) => ReferenceText.Check(await Find(c, pin.Id, ct) == null ? null : 1, pin.Revision, Qualification);
    public Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct) => ReferenceText.Pick(
        c.Db.CrewPositions.AsNoTracking().Where(p => p.VesselId == c.VesselId).OrderBy(p => p.Code).ThenBy(p => p.Id), p => ReferenceText.Option(Source, p.Id, 1, Text(p), Qualification), c.Search, take, ct);
    public async Task<string?> Label(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) => await Find(c, pin.Id, ct) is { } row ? Text(row) : null;
}

// Only published competence definitions; the pin keeps the published revision.
internal sealed class CompetenceReferenceReader : IDailyReferenceReader
{
    private const string Qualification = "DEFINITION_IS_NOT_A_COMPETENT_PERSON";
    public string Source => "competence-definition";
    public bool Supports(string kind, string field) => (kind, field) is ("Job", "required_competence");
    public bool Available(TrustedActor actor) => CrewComplianceEndpoints.CompetenceRead(actor);
    public async Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) => ReferenceText.Check(
        await c.Db.CompetenceDefinitions.AsNoTracking().Where(d => d.Id == pin.Id).Select(d => d.PublishedRevision).SingleOrDefaultAsync(ct), pin.Revision, Qualification);
    private static IQueryable<DailyReferenceRow> Rows(DailyReferenceContext c) => from d in c.Db.CompetenceDefinitions.AsNoTracking()
        join r in c.Db.CompetenceDefinitionRevisions.AsNoTracking() on d.Id equals r.DefinitionId
        select new DailyReferenceRow { Id = d.Id, Code = d.Code, Title = r.Title, Revision = r.Revision, Current = d.PublishedRevision == r.Revision };
    private sealed class DailyReferenceRow { public Guid Id { get; init; } public string Code { get; init; } = ""; public string Title { get; init; } = ""; public long Revision { get; init; } public bool Current { get; init; } }
    public Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct) => ReferenceText.Pick(
        Rows(c).Where(r => r.Current).OrderBy(r => r.Code).ThenBy(r => r.Id), r => ReferenceText.Option(Source, r.Id, r.Revision, ReferenceText.Join(r.Code, r.Title), Qualification), c.Search, take, ct);
    public async Task<string?> Label(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) =>
        await Rows(c).SingleOrDefaultAsync(r => r.Id == pin.Id && r.Revision == pin.Revision, ct) is { } row ? ReferenceText.Join(row.Code, row.Title) : null;
}

// The controlled document a ship record rests on. Security documents can be named in security records only, and only there by the people who may read them.
internal sealed class ControlledDocumentReferenceReader : IDailyReferenceReader
{
    private const string Qualification = "DOCUMENT_LINK_IS_NOT_AN_APPROVAL";
    public string Source => "controlled-document";
    public bool Supports(string kind, string field) => (kind, field) is (ShipRecordPolicy.BallastPlan, "bwm_plan" or "type_approval") or (ShipRecordPolicy.Acceptance, "acceptance_document") or (ShipRecordPolicy.Security, "ssp_document" or "dos_ref") or
        (ShipRecordPolicy.LoadLine, "assignment_document") or (ShipRecordPolicy.Dmlc, "dmlc_ref");
    public bool Available(TrustedActor actor) => ControlledDocumentEndpoints.CanReadDocuments(actor);
    private static IQueryable<ControlledDocument> Documents(DailyReferenceContext c) { var security = c.Kind == ShipRecordPolicy.Security; return c.Db.ControlledDocuments.AsNoTracking().Where(d => d.VesselId == c.VesselId && (security || !d.IspsRestricted)); }
    private static IQueryable<ControlledDocument> Visible(DailyReferenceContext c) { var isps = ControlledDocumentEndpoints.Isps(c.Actor); return Documents(c).Where(d => isps || !d.IspsRestricted); }
    private static IQueryable<ControlledDocument> InForce(DailyReferenceContext c, IQueryable<ControlledDocument> rows) => rows.Where(d => d.DisposalState != "APPROVED" &&
        c.Db.ControlledDocumentRevisions.Any(r => r.DocumentId == d.Id && r.Revision == d.CurrentRevision && r.PublicationState == "EFFECTIVE"));
    private static async Task<DailyReferenceCheck> Check(DailyReferenceContext c, IQueryable<ControlledDocument> rows, DailyReferencePin pin, CancellationToken ct)
    {
        var latest = await rows.Where(d => d.Id == pin.Id).Select(d => (long?)d.LatestRevision).SingleOrDefaultAsync(ct); if (latest == null) return new("NotFound", null, "OWNING_RECORD_NOT_FOUND");
        var current = await InForce(c, rows).Where(d => d.Id == pin.Id).Select(d => d.CurrentRevision).SingleOrDefaultAsync(ct);
        return current == null ? ReferenceText.Check(latest, pin.Revision, Qualification, "DOCUMENT_NOT_IN_FORCE") : ReferenceText.Check(current, pin.Revision, Qualification);
    }
    public Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) => Check(c, Visible(c), pin, ct);
    public async Task<bool> Usable(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) => (await Check(c, Documents(c), pin, ct)).State is "Current" or "Superseded";
    public Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct) => ReferenceText.Pick(InForce(c, Visible(c)).OrderBy(d => d.Code).ThenBy(d => d.Id),
        d => ReferenceText.Option(Source, d.Id, d.CurrentRevision!.Value, ReferenceText.Join(d.Code, d.Title), Qualification), c.Search, take, ct);
    public async Task<string?> Label(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) =>
        await Visible(c).Where(d => d.Id == pin.Id).Select(d => new { d.Code, d.Title }).SingleOrDefaultAsync(ct) is { } row ? ReferenceText.Join(row.Code, row.Title) : null;
}

// A requirement of the company register: a declared reading of a source, no legal text of the product.
internal sealed class RequirementReferenceReader : IDailyReferenceReader
{
    private const string Qualification = "DECLARED_REQUIREMENT_UNVERIFIED";
    public string Source => "requirement";
    public bool Supports(string kind, string field) => ShipRecordPolicy.Kinds.Contains(kind) && field is "requirement_ref" or "rule_ref";
    public bool Available(TrustedActor actor) => actor.CanReadRegulatory;
    private static string Text(string json) { var r = RegisterStorage.Deserialize(json); return ReferenceText.Join(ReferenceText.Short(r.Title.Value), ReferenceText.Short(r.Locator.Value)); }
    private static IQueryable<RegisterDraft> Rows(DailyReferenceContext c) => c.Db.RegisterDrafts.AsNoTracking().Where(r => r.Kind == "Requirement");
    public async Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) =>
        ReferenceText.Check(await Rows(c).Where(r => r.Id == pin.Id).Select(r => (long?)r.Revision).SingleOrDefaultAsync(ct), pin.Revision, Qualification);
    public Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct) => ReferenceText.Pick(Rows(c).OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id),
        r => ReferenceText.Option(Source, r.Id, r.Revision, Text(r.ContentJson), Qualification), c.Search, take, ct);
    public async Task<string?> Label(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) => await c.Db.RegisterRevisions.AsNoTracking().Where(r => r.Kind == "Requirement" && r.Id == pin.Id && r.Revision == pin.Revision)
        .Select(r => r.ContentJson).SingleOrDefaultAsync(ct) is { } json ? Text(json) : null;
}

// The name says the state of the assessment: a plan may name one that is still being written, and it is no permit.
internal sealed class RiskAssessmentReferenceReader : IDailyReferenceReader
{
    private const string Qualification = "RISK_ASSESSMENT_IS_NO_PERMIT";
    public string Source => "risk-assessment";
    public bool Supports(string kind, string field) => (kind, field) is (ShipRecordPolicy.Operation, "risk_assessment_id");
    public bool Available(TrustedActor actor) => RiskAssessmentEndpoints.CanRead(actor);
    private static string Text(RiskAssessment r) => ReferenceText.Join(r.AssessmentNo, ReferenceText.Short(System.Text.Json.JsonSerializer.Deserialize<RiskAssessmentContent>(r.ContentJson, RiskCommands.Json)?.Title), r.State, ReferenceText.Day(r.SavedAt));
    public async Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) => ReferenceText.Check(
        await c.Db.RiskAssessments.AsNoTracking().Where(r => r.VesselId == c.VesselId && r.Id == pin.Id).Select(r => (long?)r.Revision).SingleOrDefaultAsync(ct), pin.Revision, Qualification);
    public Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct) => ReferenceText.Pick(
        c.Db.RiskAssessments.AsNoTracking().Where(r => r.VesselId == c.VesselId).OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id), r => ReferenceText.Option(Source, r.Id, r.Revision, Text(r), Qualification), c.Search, take, ct);
    public async Task<string?> Label(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) =>
        await c.Db.RiskAssessments.AsNoTracking().SingleOrDefaultAsync(r => r.VesselId == c.VesselId && r.Id == pin.Id, ct) is { } row ? Text(row) : null;
}
