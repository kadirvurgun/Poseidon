using System.Globalization;
using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// DEV-097/098 owning lookup readers. A daily reference field is Known only as
// an exact pin (source:id@revision) to an existing tenant/vessel-scoped owning
// revision that the current actor may read. A reader never copies the owning
// content, never upgrades it to verified/qualified, and never manufactures a
// lookup that has no owning module: without a registered reader the field
// remains lookup_source_unavailable (Missing/Unknown stay editable). Other
// packages add a reader by registering another IDailyReferenceReader; the
// domain policy is not edited (e.g. Engine work_orders/defect readers).
// Fields: the record's normalized declaration being written/read (e.g. Deck log_date).
public sealed record DailyReferenceContext(PoseidonDbContext Db, TrustedActor Actor, Guid VesselId, string Kind, DateTimeOffset Now,
    IReadOnlyDictionary<string, DailyValue>? Fields = null, string? Search = null);
public sealed record DailyReferenceCheck(string State, long? CurrentRevision, string Qualification);
public sealed record DailyReferenceDto(string Field, string State, string? Source, Guid? Id, long? Revision, long? CurrentRevision, string Qualification);
public sealed record DailyReferencesDto(Guid RecordId, Guid VesselId, string Kind, long Revision, uint Version, DailyReferenceDto[] Items);
public sealed record DailyReferenceOptionDto(string Token, string Source, Guid Id, long Revision, string Label, string Qualification);
public sealed record DailyReferenceOptionsDto(Guid VesselId, string Kind, string Field, bool Available, DailyReferenceOptionDto[] Items, bool HasMore);

public interface IDailyReferenceReader
{
    // Pin source prefix owned by this reader (lowercase, e.g. "crew-assignment").
    string Source { get; }
    bool Supports(string kind, string field);
    // The actor may read the owning source at all (checked before any lookup).
    bool Available(TrustedActor actor);
    // State: Current | Superseded | ReviewRequired | NotFound.
    Task<DailyReferenceCheck> Resolve(DailyReferenceContext context, DailyReferencePin pin, CancellationToken ct);
    Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext context, string field, int take, CancellationToken ct);
    // Record fields whose value the resolution depends on (e.g. Deck log_date). When one of them changes,
    // an otherwise unchanged pin is re-verified against the new value.
    IReadOnlyCollection<string> DependsOn => [];
    // The words a person knows the pinned record by. Null: not found or not visible; the caller checked Available.
    Task<string?> Label(DailyReferenceContext context, DailyReferencePin pin, CancellationToken ct) => Task.FromResult<string?>(null);
    // Can a decision still rest on this link? A newer revision is no obstacle. The rights of the person who decides do not matter here: it is a check of the record.
    async Task<bool> Usable(DailyReferenceContext context, DailyReferencePin pin, CancellationToken ct) => (await Resolve(context, pin, ct)).State is "Current" or "Superseded";
    // The company list this source is read from. Without an approved version there is nothing to choose.
    string? CompanyList => null;
}

public sealed class DailyReferenceRegistry(IEnumerable<IDailyReferenceReader> readers)
{
    private readonly IDailyReferenceReader[] all = readers.ToArray();
    // Exactly one owning reader per field; an ambiguous registration fails closed.
    public IDailyReferenceReader? For(string kind, string field) {
        var matches = all.Where(r => r.Supports(kind, field)).Take(2).ToArray();
        return matches.Length == 1 && RecordReferences.Fields(kind).Contains(field) ? matches[0] : null;
    }
    public bool Resolvable(string kind, string field) => For(kind, field) != null;
    public DailyFieldDefinition[] Schema(string kind) => DailyOperationsPolicy.Schema(kind)
        .Select(f => f.ReferenceUnavailable && Resolvable(kind, f.Key) ? f with { ReferenceUnavailable = false } : f).ToArray();

    public async Task<DailyReferenceDto> Describe(DailyReferenceContext context, string field, DailyValue? value, CancellationToken ct) {
        if (value == null || value.State != "Known") return new(field, value?.State ?? "Missing", null, null, null, null, "NO_OWNING_REFERENCE_DECLARED");
        var reader = For(context.Kind, field);
        if (reader == null) return new(field, "SourceUnavailable", null, null, null, null, "OWNING_LOOKUP_UNAVAILABLE");
        if (!DailyReferencePin.TryParse(value.Value, out var pin) || pin.Source != reader.Source) return new(field, "Invalid", null, null, null, null, "PIN_NOT_RESOLVABLE");
        if (!reader.Available(context.Actor)) return new(field, "NotVisible", pin.Source, null, null, null, "OWNING_SOURCE_ACCESS_REQUIRED");
        var check = await reader.Resolve(context, pin, ct);
        return new(field, check.State, pin.Source, pin.Id, pin.Revision, check.CurrentRevision, check.Qualification);
    }

    // Only references whose Known value changed in this command are resolved, plus unchanged pins whose
    // reader depends on a field that changed (DEV-098: a new log_date re-checks officer_of_watch). Any other
    // unchanged earlier pin stays the immutable fact it was when saved; its current state is shown by the
    // read projection (Superseded etc.).
    // Returns the first field that cannot be linked; null when all of them can.
    public async Task<string?> RefusedLink(DailyReferenceContext context, IReadOnlyDictionary<string, DailyValue> fields,
        IReadOnlyDictionary<string, DailyValue> previous, CancellationToken ct) {
        foreach (var field in RecordReferences.Fields(context.Kind)) {
            if (!fields.TryGetValue(field, out var value) || value.State != "Known") continue;
            var dependencyChanged = For(context.Kind, field)?.DependsOn.Any(key => fields.GetValueOrDefault(key) != previous.GetValueOrDefault(key)) == true;
            if (previous.TryGetValue(field, out var before) && before == value && !dependencyChanged) continue;
            var described = await Describe(context, field, value, ct);
            if (described.State != "Current") return field;
        }
        return null;
    }

    // Before a record is made final: the first field whose target is missing, withdrawn, cancelled or retired by now.
    public async Task<string?> BrokenLink(DailyReferenceContext context, IEnumerable<(string Field, string Pin)> links, CancellationToken ct) {
        foreach (var (field, text) in links)
            if (For(context.Kind, field) is not { } reader || !DailyReferencePin.TryParse(text, out var pin) || pin.Source != reader.Source || !await reader.Usable(context, pin, ct)) return field;
        return null;
    }
    public Task<string?> BrokenLink(DailyReferenceContext context, CancellationToken ct) => BrokenLink(context,
        RecordReferences.Fields(context.Kind).Where(f => context.Fields?.GetValueOrDefault(f) is { State: "Known", Value: not null }).Select(f => (f, context.Fields![f].Value!)), ct);
}

public static class DailyReferenceRegistration
{
    public static IServiceCollection AddDailyReferenceReaders(this IServiceCollection services) {
        services.AddScoped<IDailyReferenceReader, DailyCrewAssignmentReferenceReader>();
        services.AddScoped<IDailyReferenceReader, DailyPortCallReferenceReader>();
        services.AddScoped<IDailyReferenceReader, DailyEvidenceReferenceReader>();
        services.AddScoped<IDailyReferenceReader, VoyageReferenceReader>();
        services.AddScoped<IDailyReferenceReader, VoyagePortCallReferenceReader>();
        services.AddScoped<IDailyReferenceReader, PortListReferenceReader>();
        services.AddScoped<IDailyReferenceReader, SupplierListReferenceReader>();
        services.AddScoped<IDailyReferenceReader, EquipmentReferenceReader>();
        services.AddScoped<IDailyReferenceReader, WorkOrderReferenceReader>();
        services.AddScoped<IDailyReferenceReader, DefectReferenceReader>();
        services.AddScoped<IDailyReferenceReader, SafetyEventReferenceReader>();
        services.AddScoped<IDailyReferenceReader, MaintenanceJobReferenceReader>();
        services.AddScoped<IDailyReferenceReader, SpareReferenceReader>();
        services.AddScoped<IDailyReferenceReader, CrewPositionReferenceReader>();
        services.AddScoped<IDailyReferenceReader, CompetenceReferenceReader>();
        services.AddScoped<IDailyReferenceReader, MusterListReferenceReader>();
        services.AddScoped<IDailyReferenceReader, TugJobReferenceReader>();
        services.AddScoped<IDailyReferenceReader, DowntimeReferenceReader>();
        services.AddScoped<IDailyReferenceReader, RiskAssessmentReferenceReader>();
        services.AddScoped<IDailyReferenceReader, WeatherLogReferenceReader>();
        services.AddScoped<IDailyReferenceReader, RecordCodeReferenceReader>();
        services.AddScoped<IDailyReferenceReader, LoadLineMethodReferenceReader>();
        services.AddScoped<IDailyReferenceReader, ControlledDocumentReferenceReader>();
        services.AddScoped<IDailyReferenceReader, RequirementReferenceReader>();
        services.AddScoped<DailyReferenceRegistry>();
        return services;
    }
}

// Deck officer_of_watch and Engine watch_engineer -> crew roster assignment (DEV-047 owning module).
// Current only while the assignment head is exactly the pinned revision AND
// the configured assignment/position policy declares it effective on the
// deck log's own log_date (not the save date): a back-dated log may pin an
// assignment that has since ended; an assignment that started after, or
// ended before, the log date is rejected. A log_date that is missing,
// malformed or later than today's policy date fails closed. Assignment
// periods are date-granular, so watch_period is not inferred. The label
// carries the operator-managed position and, for readers of crew names, the name.
internal sealed class DailyCrewAssignmentReferenceReader(CrewAssignmentPolicy assignments, CrewPositionPolicy positions, FederationSettings settings, IServiceProvider? services = null) : IDailyReferenceReader
{
    public string Source => "crew-assignment";
    public bool Supports(string kind, string field) => (kind, field) is ("Deck", "officer_of_watch") or ("Engine", "watch_engineer") or ("WorkOrder", "assigned_to") or (RecordReferences.SafetyRecord, "crew_member") ||
        ShipRecordPolicy.Kinds.Contains(kind) && field is "officer" or "oow" or "lookout" or "master_called_person" or "pic" or "sso" or "mlc_seafarer";
    // Effectiveness is checked on the log's own log_date.
    public IReadOnlyCollection<string> DependsOn => ["log_date"];
    public bool Available(TrustedActor actor) => actor.Permissions.Contains("crew.read");
    private async Task<bool> EffectiveOn(DailyReferenceContext c, CrewAssignment a, CrewPosition p, DateOnly date, CancellationToken ct) {
        if (!assignments.Configured || assignments.ReferenceDate(c.Now) is not { } today || date > today) return false;
        var catalog = await CrewCatalogEndpoints.Resolve(c.Db, settings, positions, a.VesselId, c.Now, ct);
        return catalog.Allows(p, date) && a.AssignmentPolicyVersion == assignments.Version && a.AssignmentPolicyFingerprint == assignments.Fingerprint() &&
            a.PositionPolicyVersion == catalog.Version && a.PositionPolicyFingerprint == catalog.Fingerprint() &&
            assignments.EffectiveStatuses.Contains(a.Status, StringComparer.Ordinal) && assignments.Provenances.Contains(a.Provenance, StringComparer.Ordinal) &&
            a.SourceObservedAt != null && a.SourceObservedAt <= c.Now && DailyOfficerAssignment.Covers(a.From, a.To, date);
    }
    public async Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) {
        var head = await c.Db.CrewAssignments.AsNoTracking().SingleOrDefaultAsync(a => a.VesselId == c.VesselId && a.Id == pin.Id, ct);
        if (head == null) return new("NotFound", null, "OWNING_RECORD_NOT_FOUND");
        if (head.Revision != pin.Revision) {
            var existed = await c.Db.CrewAssignmentRevisions.AsNoTracking().AnyAsync(r => r.VesselId == c.VesselId && r.AssignmentId == pin.Id && r.Revision == pin.Revision, ct);
            return existed && pin.Revision < head.Revision ? new("Superseded", head.Revision, "OWNING_REVISION_SUPERSEDED") : new("NotFound", null, "OWNING_REVISION_NOT_FOUND");
        }
        return await Effective(c, head, ct);
    }
    private async Task<DailyReferenceCheck> Effective(DailyReferenceContext c, CrewAssignment head, CancellationToken ct) {
        // A work order has no log date: the person must be on board today.
        DateOnly logDate;
        if (c.Kind == "WorkOrder") { if (assignments.ReferenceDate(c.Now) is not { } today) return new("ReviewRequired", head.Revision, "ASSIGNMENT_POLICY_NOT_CONFIGURED"); logDate = today; }
        else if (!DailyOfficerAssignment.TryLogDate(c.Fields, out logDate)) return new("ReviewRequired", head.Revision, "LOG_DATE_REQUIRED_FOR_ASSIGNMENT_CHECK");
        // A welfare record can be about somebody who has left: pay and the way home are settled afterwards.
        if (c.Kind == ShipRecordPolicy.Welfare) return head.Status != "Draft" && head.From <= logDate ? new("Current", head.Revision, "DECLARED_ASSIGNMENT_BEFORE_THE_RECORD") : new("ReviewRequired", head.Revision, "ASSIGNMENT_NOT_EFFECTIVE_ON_LOG_DATE");
        var position = head.PositionId == null ? null : await c.Db.CrewPositions.AsNoTracking().SingleOrDefaultAsync(p => p.VesselId == c.VesselId && p.Id == head.PositionId, ct);
        return position != null && await EffectiveOn(c, head, position, logDate, ct)
            ? new("Current", head.Revision, "DECLARED_ASSIGNMENT_ON_LOG_DATE_NO_QUALIFICATION_DECISION")
            : new("ReviewRequired", head.Revision, "ASSIGNMENT_NOT_EFFECTIVE_ON_LOG_DATE");
    }
    // A decision rests on the person, not on the revision that was chosen: every change of an assignment (also signing off) raises its revision,
    // so the current head of a pinned assignment that really existed has to be in effect on the day of the record (QA FIELDS-SAFETY H1).
    public async Task<bool> Usable(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) {
        var head = await c.Db.CrewAssignments.AsNoTracking().SingleOrDefaultAsync(a => a.VesselId == c.VesselId && a.Id == pin.Id, ct);
        if (head == null || pin.Revision > head.Revision) return false;
        if (pin.Revision < head.Revision && !await c.Db.CrewAssignmentRevisions.AsNoTracking().AnyAsync(r => r.VesselId == c.VesselId && r.AssignmentId == pin.Id && r.Revision == pin.Revision, ct)) return false;
        return (await Effective(c, head, ct)).State == "Current";
    }
    // Candidates for the log date the author supplies (default: today's policy date).
    public async Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct) {
        DateOnly date;
        if (c.Fields != null) { if (!DailyOfficerAssignment.TryLogDate(c.Fields, out date)) return []; }
        else if (assignments.ReferenceDate(c.Now) is { } today) date = today; else return [];
        var left = c.Kind == ShipRecordPolicy.Welfare;
        var rows = from a in c.Db.CrewAssignments.AsNoTracking().Where(a => a.VesselId == c.VesselId && a.PositionId != null && a.Status != "Draft" &&
                              a.From != null && a.From <= date && (left || a.To == null || a.To > date))
                          join p in c.Db.CrewPositions.AsNoTracking() on new { a.TenantId, Id = a.PositionId, a.VesselId } equals new { p.TenantId, Id = (Guid?)p.Id, p.VesselId }
                          orderby p.Code, a.From, a.Id
                          select new { Assignment = a, Position = p };
        return await ReferenceText.Pick((skip, size) => rows.Skip(skip).Take(size).ToArrayAsync(ct), async row => !left && !await EffectiveOn(c, row.Assignment, row.Position, date, ct) ? null :
            ReferenceText.Option(Source, row.Assignment.Id, row.Assignment.Revision, await Text(c, row.Assignment, row.Position, ct), "DECLARED_ASSIGNMENT_ON_LOG_DATE_NO_QUALIFICATION_DECISION"), c.Search, take);
    }
    private async Task<string> Text(DailyReferenceContext c, CrewAssignment a, CrewPosition? p, CancellationToken ct) {
        var person = services == null ? null : await c.Db.Persons.AsNoTracking().SingleOrDefaultAsync(x => x.Id == a.PersonId, ct);
        return string.Join(" · ", new[] { person == null ? null : HrEndpoints.Label(services!, c.Actor, person).DisplayName, p?.Code, p?.Rank, a.From?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }
            .Where(s => !string.IsNullOrWhiteSpace(s)));
    }
    public async Task<string?> Label(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) {
        var head = await c.Db.CrewAssignments.AsNoTracking().SingleOrDefaultAsync(a => a.VesselId == c.VesselId && a.Id == pin.Id, ct);
        return head == null ? null : await Text(c, head, head.PositionId == null ? null : await c.Db.CrewPositions.AsNoTracking().SingleOrDefaultAsync(p => p.VesselId == c.VesselId && p.Id == head.PositionId, ct), ct);
    }
}

// Noon from_port/to_port -> Ship Operations port-activity/SOF record (DEV-101
// owning ledger). The pinned record is itself a draft declaration whose own
// port identity reference stays unresolved; the pin links the port call, it
// does not resolve a port master or UN/LOCODE (no such owning module exists).
internal sealed class DailyPortCallReferenceReader : IDailyReferenceReader
{
    public string Source => "port-call";
    public bool Supports(string kind, string field) => kind == "Noon" && field is "from_port" or "to_port";
    public bool Available(TrustedActor actor) => ShipOperationsEndpoints.CanRead(actor, "Port");
    public async Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) {
        var revision = await c.Db.ShipOperationRevisions.AsNoTracking().AnyAsync(r => r.VesselId == c.VesselId && r.Kind == "Port" && r.RecordId == pin.Id &&
            r.Revision == pin.Revision && r.SourceVersion == ShipOperationsPolicy.SourceVersion, ct);
        var head = await c.Db.ShipOperations.AsNoTracking().Where(r => r.VesselId == c.VesselId && r.Kind == "Port" && r.Id == pin.Id).Select(r => (long?)r.Revision).SingleOrDefaultAsync(ct);
        if (!revision || head == null) return new("NotFound", null, "OWNING_RECORD_NOT_FOUND");
        if (await ReferenceText.Cancelled(c, RecordCancellationPolicy.Port, pin.Id, ct) is { } cancelled) return new("ReviewRequired", head, cancelled);
        return head == pin.Revision ? new("Current", head, "PORT_CALL_DRAFT_UNVERIFIED_PORT_IDENTITY_UNRESOLVED")
            : new("Superseded", head, "OWNING_REVISION_SUPERSEDED");
    }
    public Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct) {
        var rows = c.Db.ShipOperations.AsNoTracking().Kept(c.Db).Where(r => r.VesselId == c.VesselId && r.Kind == "Port" && r.SourceVersion == ShipOperationsPolicy.SourceVersion)
            .OrderByDescending(r => r.OccurredAt).ThenBy(r => r.Id);
        return ReferenceText.Pick(rows, r => ReferenceText.Option(Source, r.Id, r.Revision, Text(r), "PORT_CALL_DRAFT_UNVERIFIED_PORT_IDENTITY_UNRESOLVED"), c.Search, take, ct);
    }
    private static string Text(ShipOperation r) {
        var label = "";
        try {
            var fields = ShipOperationsPolicy.ReadFields("Port", r.VesselId, r.FieldsJson);
            label = string.Join(" · ", new[] { "activity_type", "event_start", "terminal" }
                .Select(k => fields.GetValueOrDefault(k) is { State: "Known", Value: { } v } ? v : null).Where(v => v != null));
        } catch (InvalidDataException) { }
        return label.Length == 0 ? "r" + r.Revision.ToString(CultureInfo.InvariantCulture) : label;
    }
    public async Task<string?> Label(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) =>
        await c.Db.ShipOperations.AsNoTracking().SingleOrDefaultAsync(r => r.VesselId == c.VesselId && r.Kind == "Port" && r.Id == pin.Id, ct) is { } row ? Text(row) : null;
}

// Evidence fields of the daily and operation records -> Control & Evidence library Evidence revision.
// Visibility reuses the evidence owning predicate. A link is not verification.
internal sealed class DailyEvidenceReferenceReader : IDailyReferenceReader
{
    public string Source => "evidence";
    public bool Supports(string kind, string field) => RecordReferences.Evidence.Contains(field);
    public bool Available(TrustedActor actor) => ControlEvidenceEndpoints.Read(actor);
    public Task<bool> Usable(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) =>
        c.Db.ControlEvidenceHeads.AnyAsync(h => h.VesselId == c.VesselId && h.Kind == "Evidence" && h.Id == pin.Id && h.Revision >= pin.Revision && h.WithdrawnAt == null, ct);
    public async Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) {
        var visible = await ControlEvidenceEndpoints.Visible(c.Db, c.VesselId, c.Actor)
            .AnyAsync(r => r.Kind == "Evidence" && r.Id == pin.Id && r.Revision == pin.Revision, ct);
        var head = await c.Db.ControlEvidenceHeads.AsNoTracking().Where(h => h.VesselId == c.VesselId && h.Kind == "Evidence" && h.Id == pin.Id)
            .Select(h => new { h.Revision, Withdrawn = h.WithdrawnAt != null }).SingleOrDefaultAsync(ct);
        if (!visible || head == null) return new("NotFound", null, "OWNING_RECORD_NOT_FOUND");
        return head.Revision == pin.Revision && !head.Withdrawn ? new("Current", head.Revision, "EVIDENCE_LINK_IS_NOT_VERIFICATION") : new("Superseded", head.Revision, "OWNING_REVISION_SUPERSEDED");
    }
    public Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct) {
        var rows = ControlEvidenceEndpoints.Visible(c.Db, c.VesselId, c.Actor)
            .Where(r => r.Kind == "Evidence" &&
                c.Db.ControlEvidenceHeads.Any(h => h.VesselId == r.VesselId && h.Kind == r.Kind && h.Id == r.Id && h.Revision == r.Revision && h.WithdrawnAt == null))
            .OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).Select(r => new { r.Id, r.Revision, r.ContentJson, r.SavedAt });
        return ReferenceText.Pick(rows, r => ReferenceText.Option(Source, r.Id, r.Revision, Text(r.ContentJson, r.Revision, r.SavedAt), "EVIDENCE_LINK_IS_NOT_VERIFICATION"), c.Search, take, ct);
    }
    private static string Text(string content, long revision, DateTimeOffset saved) =>
        string.Join(" · ", new[] { JsonSerializer.Deserialize<ControlEvidenceContent>(content, JsonSerializerOptions.Web)?.Title, "r" + revision.ToString(CultureInfo.InvariantCulture), saved.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }
            .Where(s => !string.IsNullOrWhiteSpace(s)));
    public async Task<string?> Label(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) =>
        await ControlEvidenceEndpoints.Visible(c.Db, c.VesselId, c.Actor).Where(r => r.Kind == "Evidence" && r.Id == pin.Id && r.Revision == pin.Revision)
            .Select(r => new { r.ContentJson, r.Revision, r.SavedAt }).SingleOrDefaultAsync(ct) is { } row ? Text(row.ContentJson, row.Revision, row.SavedAt) : null;
}
