using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// Owning readers for the reference fields of the operation records (11.01 rows 2128-2239). Each one reads its module with the caller's own
// read right and the vessel scope of the request. A pin is a link to one revision: it never verifies, approves or copies the linked record.
internal static class ReferenceText
{
    internal const int Window = 300;
    internal static string Join(params string?[] parts) => string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
    internal static string? Short(string? text) => text?.Length > 80 ? text[..80] : text;
    internal static string? Day(DateTimeOffset? at) => at?.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    internal static DailyReferenceCheck Check(long? head, long revision, string qualification) => head == null || revision > head ? new("NotFound", null, "OWNING_RECORD_NOT_FOUND") :
        revision == head ? new("Current", head, qualification) : new("Superseded", head, "OWNING_REVISION_SUPERSEDED");
    internal static DailyReferenceOptionDto Option(string source, Guid id, long revision, string label, string qualification) => new(new DailyReferencePin(source, id, revision).Token, source, id, revision, label, qualification);
    internal static bool Matches(string label, string? search) => search == null || label.Contains(search, StringComparison.OrdinalIgnoreCase);
    // The other field of the same record. Null: the record does not name one yet.
    internal static DailyReferencePin? Pin(DailyReferenceContext c, string field) => c.Fields?.GetValueOrDefault(field) is { State: "Known", Value: { } text } && DailyReferencePin.TryParse(text, out var pin) ? pin : null;
    // Work orders, defects and events carry their number in the stored declaration: the newest records are read, then searched.
    internal static DailyReferenceOptionDto[] Pick<T>(IEnumerable<T> rows, Func<T, DailyReferenceOptionDto> option, string? search, int take) => [.. rows.Select(option).Where(o => Matches(o.Label, search)).Take(take)];
}

internal sealed class VoyageReferenceReader : IDailyReferenceReader
{
    private const string Qualification = "MANUAL_VOYAGE_RECORD_NO_LIVE_POSITION";
    public string Source => "voyage";
    public bool Supports(string kind, string field) => field == "voyage_id" && kind is "Noon" or "Fuel" or "Port" or "Downtime";
    public bool Available(TrustedActor actor) => VoyageEndpoints.Reads(actor);
    private static string Text(Voyage v) => ReferenceText.Join(v.Code, v.FromPort == null && v.ToPort == null ? null : (v.FromPort ?? "?") + " - " + (v.ToPort ?? "?"), ReferenceText.Day(v.ActualDepartureAt ?? v.PlannedDepartureAt));
    public async Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct)
    {
        var head = await c.Db.Voyages.AsNoTracking().Where(v => v.VesselId == c.VesselId && v.Id == pin.Id).Select(v => new { v.Revision, v.State }).SingleOrDefaultAsync(ct);
        var check = ReferenceText.Check(head?.Revision, pin.Revision, Qualification);
        return check.State == "Current" && head!.State == VoyagePolicy.Cancelled ? new("ReviewRequired", head.Revision, "VOYAGE_CANCELLED") : check;
    }
    public async Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct)
    {
        var rows = await c.Db.Voyages.AsNoTracking().Where(v => v.VesselId == c.VesselId && v.State != VoyagePolicy.Cancelled).OrderByDescending(v => v.SavedAt).ThenBy(v => v.Id).Take(ReferenceText.Window).ToArrayAsync(ct);
        return ReferenceText.Pick(rows, v => ReferenceText.Option(Source, v.Id, v.Revision, Text(v), Qualification), c.Search, take);
    }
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
    private static async Task<string> Text(DailyReferenceContext c, VoyagePortCall p, CancellationToken ct)
    {
        var voyage = await c.Db.Voyages.AsNoTracking().Where(v => v.Id == p.VoyageId).Select(v => v.Code).SingleAsync(ct); var list = await CompanyRuleEndpoints.Pinned(c.Db, p.PortListId, ct);
        return ReferenceText.Join(voyage, "#" + p.Sequence.ToString(CultureInfo.InvariantCulture), CompanyRuleEndpoints.Content(list!).Items.Single(i => i.Key == p.PortCode).Text, p.Terminal, ReferenceText.Day(p.PlannedArrivalAt));
    }
    public async Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct)
    {
        var call = await c.Db.VoyagePortCalls.AsNoTracking().SingleOrDefaultAsync(p => p.VesselId == c.VesselId && p.Id == pin.Id, ct);
        var check = ReferenceText.Check(call?.Revision, pin.Revision, Qualification);
        return check.State != "Current" ? check : call!.Withdrawn ? new("ReviewRequired", call.Revision, "PORT_CALL_WITHDRAWN") : Fits(c, call) ? check : new("ReviewRequired", call.Revision, "PORT_CALL_OF_ANOTHER_VOYAGE_OR_PORT");
    }
    public async Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct)
    {
        var voyage = ReferenceText.Pin(c, "voyage_id")?.Id;
        var rows = await c.Db.VoyagePortCalls.AsNoTracking().Where(p => p.VesselId == c.VesselId && !p.Withdrawn && (voyage == null || p.VoyageId == voyage))
            .OrderByDescending(p => p.SavedAt).ThenBy(p => p.Id).Take(100).ToArrayAsync(ct);
        var options = new List<DailyReferenceOptionDto>();
        foreach (var p in rows.Where(p => Fits(c, p)).OrderBy(p => p.VoyageId).ThenBy(p => p.Sequence)) options.Add(ReferenceText.Option(Source, p.Id, p.Revision, await Text(c, p, ct), Qualification));
        return [.. options.Where(o => ReferenceText.Matches(o.Label, c.Search)).Take(take)];
    }
    public async Task<string?> Label(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) =>
        await c.Db.VoyagePortCalls.AsNoTracking().SingleOrDefaultAsync(p => p.VesselId == c.VesselId && p.Id == pin.Id, ct) is { } row ? await Text(c, row, ct) : null;
}

// One entry of an approved company list. The pin keeps the version of the list; it stays current as long as the valid list still has this code with this name.
internal abstract class CompanyListReferenceReader(string list, string source) : IDailyReferenceReader
{
    private const string Qualification = "DEFINED_BY_THE_COMPANY";
    public string Source => source;
    public string? CompanyList => list;
    public abstract bool Supports(string kind, string field);
    public bool Available(TrustedActor actor) => actor.CanRead;
    private RuleItem? Item(CompanyRule? rule, Guid id) => rule == null ? null : CompanyRuleEndpoints.Content(rule).Items.SingleOrDefault(i => RecordReferences.ListItemId(list, i.Key) == id);
    private Task<CompanyRule?> Version(DailyReferenceContext c, long revision, CancellationToken ct) => c.Db.CompanyRules.AsNoTracking().SingleOrDefaultAsync(r => r.Kind == list && r.Revision == revision && r.ApprovedAt != null, ct);
    private static string Text(RuleItem i) => i.Text + " (" + i.Key + ")";
    public async Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct)
    {
        if (Item(await Version(c, pin.Revision, ct), pin.Id) is not { } pinned) return new("NotFound", null, "OWNING_RECORD_NOT_FOUND");
        var valid = await CompanyRuleEndpoints.Current(c.Db, list, ct);
        return Item(valid, pin.Id)?.Text == pinned.Text ? new("Current", valid!.Revision, Qualification) : new("Superseded", valid?.Revision, "NOT_IN_THE_VALID_LIST");
    }
    public async Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct) => await CompanyRuleEndpoints.Current(c.Db, list, ct) is not { } valid ? [] :
        ReferenceText.Pick(CompanyRuleEndpoints.Content(valid).Items.OrderBy(i => i.Text, StringComparer.OrdinalIgnoreCase), i => ReferenceText.Option(source, RecordReferences.ListItemId(list, i.Key), valid.Revision, Text(i), Qualification), c.Search, take);
    public async Task<string?> Label(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) => Item(await Version(c, pin.Revision, ct), pin.Id) is { } item ? Text(item) : null;
}
internal sealed class PortListReferenceReader() : CompanyListReferenceReader(CompanyRulePolicy.Ports, "port-list")
{
    public override bool Supports(string kind, string field) => (kind, field) is ("Port", "port") or ("Fuel", "delivery_port");
}
internal sealed class SupplierListReferenceReader() : CompanyListReferenceReader(CompanyRulePolicy.Suppliers, "supplier-list")
{
    public override bool Supports(string kind, string field) => (kind, field) is ("Fuel", "supplier");
}

// 60.01 paragraph:1555: a tank is an asset of the equipment list of this vessel, not a list of its own.
internal sealed class EquipmentReferenceReader : IDailyReferenceReader
{
    private const string Qualification = "DECLARED_EQUIPMENT_UNVERIFIED";
    public string Source => "equipment";
    public bool Supports(string kind, string field) => (kind, field) is ("Fuel", "tank_id");
    public bool Available(TrustedActor actor) => actor.CanRead && actor.Permissions.Contains("equipment.read");
    private static string Text(Asset a) => ReferenceText.Join(a.Code, a.Name, a.Location);
    public async Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) => ReferenceText.Check(
        await c.Db.Assets.AsNoTracking().Where(a => a.VesselId == c.VesselId && a.Id == pin.Id).Select(a => (long?)a.Revision).SingleOrDefaultAsync(ct), pin.Revision, Qualification);
    public async Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct)
    {
        var rows = c.Db.Assets.AsNoTracking().Where(a => a.VesselId == c.VesselId);
        if (c.Search is { } text) { var word = text.ToUpper(CultureInfo.InvariantCulture); rows = rows.Where(a => a.Code != null && a.Code.ToUpper().Contains(word) || a.Name != null && a.Name.ToUpper().Contains(word)); }
        return [.. (await rows.OrderBy(a => a.Code).ThenBy(a => a.Id).Take(take).ToArrayAsync(ct)).Select(a => ReferenceText.Option(Source, a.Id, a.Revision, Text(a), Qualification))];
    }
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
    public async Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct) => ReferenceText.Pick(
        await c.Db.WorkOrders.AsNoTracking().Where(w => w.VesselId == c.VesselId && w.SourceVersion == WorkOrderPolicy.SourceVersion).OrderByDescending(w => w.SavedAt).ThenBy(w => w.Id).Take(ReferenceText.Window).ToArrayAsync(ct),
        w => ReferenceText.Option(Source, w.Id, w.Revision, Text(w.FieldsJson, w.SavedAt), Qualification), c.Search, take);
    public async Task<string?> Label(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) =>
        await c.Db.WorkOrders.AsNoTracking().SingleOrDefaultAsync(w => w.VesselId == c.VesselId && w.Id == pin.Id, ct) is { } row ? Text(row.FieldsJson, row.SavedAt) : null;
}

internal sealed class DefectReferenceReader : IDailyReferenceReader
{
    private const string Qualification = "DECLARED_DEFECT_UNVERIFIED";
    public string Source => "defect";
    public bool Supports(string kind, string field) => (kind, field) is ("Downtime", "linked_defect");
    public bool Available(TrustedActor actor) => DefectEndpoints.CanRead(actor);
    private static string Text(string json, DateTimeOffset saved)
    {
        var f = DefectPolicy.ReadFields(json);
        return ReferenceText.Join(f.GetValueOrDefault("defect_no")?.Value ?? "?", ReferenceText.Short(f.GetValueOrDefault("failure_consequence")?.Value), ReferenceText.Day(saved));
    }
    public async Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) => ReferenceText.Check(
        await c.Db.Defects.AsNoTracking().Where(d => d.VesselId == c.VesselId && d.Id == pin.Id).Select(d => (long?)d.Revision).SingleOrDefaultAsync(ct), pin.Revision, Qualification);
    public async Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct) => ReferenceText.Pick(
        await c.Db.Defects.AsNoTracking().Where(d => d.VesselId == c.VesselId && d.SourceVersion == DefectPolicy.SourceVersion).OrderByDescending(d => d.SavedAt).ThenBy(d => d.Id).Take(ReferenceText.Window).ToArrayAsync(ct),
        d => ReferenceText.Option(Source, d.Id, d.Revision, Text(d.FieldsJson, d.SavedAt), Qualification), c.Search, take);
    public async Task<string?> Label(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) =>
        await c.Db.Defects.AsNoTracking().SingleOrDefaultAsync(d => d.VesselId == c.VesselId && d.Id == pin.Id, ct) is { } row ? Text(row.FieldsJson, row.SavedAt) : null;
}

// 60.01 paragraph:1676. A confidential report is never offered, linked or named here, not even to its readers: the record is shared more widely than the report.
internal sealed class SafetyEventReferenceReader : IDailyReferenceReader
{
    private const string Qualification = "DECLARED_EVENT_UNVERIFIED";
    public string Source => "safety-event";
    public bool Supports(string kind, string field) => (kind, field) is ("Downtime", "linked_event");
    public bool Available(TrustedActor actor) => SafetyEventAccess.Reader(actor);
    private static IQueryable<SafetyEvent> Open(DailyReferenceContext c) => c.Db.SafetyEvents.AsNoTracking().Where(e => e.VesselId == c.VesselId && e.ReportingMode == SafetyEventPolicy.Named &&
        e.State != SafetyEventPolicy.Draft && e.State != SafetyEventPolicy.Withdrawn);
    private static string Text(SafetyEvent e) => ReferenceText.Join(e.EventNo, e.Category, ReferenceText.Day(e.SubmittedAt));
    public async Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) =>
        ReferenceText.Check(await Open(c).Where(e => e.Id == pin.Id).Select(e => (long?)e.Revision).SingleOrDefaultAsync(ct), pin.Revision, Qualification);
    public async Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct) => ReferenceText.Pick(
        await Open(c).OrderByDescending(e => e.SubmittedAt).ThenBy(e => e.Id).Take(ReferenceText.Window).ToArrayAsync(ct), e => ReferenceText.Option(Source, e.Id, e.Revision, Text(e), Qualification), c.Search, take);
    public async Task<string?> Label(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) => await Open(c).SingleOrDefaultAsync(e => e.Id == pin.Id, ct) is { } row ? Text(row) : null;
}
