using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

public sealed record BarrierAssessmentRef(Guid Id, string AssessmentNo, string? Title, string State);
public sealed record BarrierControlRef(string Description, string Kind, string? Owner, bool Required);
public sealed record BarrierObservation(Guid EventId, string EventNo, string Name, string Function, string Performance, DateTimeOffset ApprovedAt);
// Condition is always UNKNOWN: no barrier instance, performance standard or assurance record exists in this product.
public sealed record BarrierRow(string Reference, string Condition, BarrierAssessmentRef[] Assessments, BarrierControlRef[] Controls, BarrierObservation[] Observations);
public sealed record EffectivenessRow(string Owner, Guid Key, Guid Id, string? Reference, string? Title, string State, string Effectiveness, DateTimeOffset? ReviewedAt, bool FollowedUp);
public sealed record SafetyControlsView(Guid VesselId, DateTimeOffset AsOf, string RiskState, string EventState, string DefectState, BarrierRow[] Barriers,
    BarrierObservation[] Unlinked, EffectivenessRow[] Effectiveness, string[] NotRecorded);

public sealed record FleetCause(string Statement, string Verification);
public sealed record FleetBarrier(string Name, string Performance, string? Reference);
public sealed record FleetAction(Guid Id, string Title, string Kind, string State, string Effectiveness, DateOnly DueDate, bool Overdue,
    string[] OwnerRoles, string[] VerifierRoles, DateTimeOffset? VerifiedAt, DateTimeOffset? ReviewedAt, string? Review);
// People are shown by their account role only. Requirement, FleetChange and Notes come from the approved investigation.
public sealed record FleetEvent(Guid VesselId, string VesselCode, string VesselName, Guid EventId, string EventNo, string? Category, string? Summary, string? OperationContext, string State,
    string? Severity, DateTimeOffset SubmittedAt, DateTimeOffset? ClosedAt, bool InvestigationApproved, FleetCause[] Causes, string[] Uncertainties, FleetBarrier[] Barriers, FleetAction[] Actions,
    DateTimeOffset? OccurredAt, DateOnly? OccurredOn, string? ImmediateAction, bool HasEvidence, string? Requirement, string? FleetChange, string? Notes);
public sealed record FleetSafetyView(string State, string? Reason, DateTimeOffset PeriodFrom, DateTimeOffset PeriodTo, DateTimeOffset AsOf, FleetEvent[] Items, string MetricState, string[] NotRecorded);

public sealed record ControlRequirementLabel(string? Instrument, string? Clause, string? Edition, string? EffectiveDate, string? Authority, string? SourceTitle);
public sealed record ControlStatusRow(Guid VesselId, string VesselCode, string VesselName, Guid ControlId, long Revision, string? Title, string DefinitionState, bool? Critical, bool OwnerAssigned,
    string? Frequency, string? EvidencePolicy, string? VerificationPolicy, string VerificationState, string TimeState, string Effectiveness, ControlRequirementLabel[] Requirements, string[] Missing,
    DateTimeOffset RecordedAt, string[] OwnerRoles, string[] VerifierRoles, DateTimeOffset? LastVerifiedAt);
public sealed record ControlStatusView(Guid? VesselId, DateTimeOffset AsOf, ControlStatusRow[] Items, int Offset, int Limit, bool HasMore, string[] NotRecorded);

public sealed record SafetyContribution(string Kind, Guid VesselId, string VesselCode, Guid Id, string Reference, string? Title, string State, DateTimeOffset RecordedAt);
public sealed record SafetyImpactView(DateTimeOffset PeriodFrom, DateTimeOffset PeriodTo, DateTimeOffset AsOf, string EventState, string RiskState, SafetyContribution[] Items, string[] NotRecorded);

// 13.05 safety-barrier-health, control-effectiveness (50.01 Rev3), safety-performance, fleet-risk-clusters, fleet-learning,
// fleet-control-tower (64.01 Rev3), safety-intelligence (60.03) and my-safety-impact (61.01 Rev3 §42).
// Read-only projections of human records. There is no score, ranking, trend, rate or count: 64.01 allows metric disclosure only with a
// published privacy policy, and this product has none. Confidential reports are excluded through SafetyWorkEndpoints.SharedEvents.
public static partial class SafetyInsightEndpoints
{
    private const string ControlsRead = "SafetyControlsRead", FleetRead = "FleetSafetyRead", StatusRead = "ControlStatusRead", ImpactRead = "SafetyImpactRead";
    private const string Available = "AVAILABLE", Unknown = "UNKNOWN", AccessRequired = "ACCESS_REQUIRED";
    private static readonly string[] ControlsNotRecorded = ["BARRIER_INSTANCE", "PERFORMANCE_STANDARD", "BARRIER_TEST", "BARRIER_IMPAIRMENT"];
    private const int Limit = 500, FleetLimit = 2000, Page = 25, MaxPeriodDays = 366;

    internal static bool CanReadControls(TrustedActor? a) => RiskAssessmentEndpoints.CanRead(a) || SafetyEventAccess.Reader(a) || DefectEndpoints.CanRead(a);
    internal static bool CanReadFleet(TrustedActor? a) => SafetyEventAccess.Reader(a);
    internal static bool CanReadStatus(TrustedActor? a) => a != null && ControlEvidenceEndpoints.Read(a);
    internal static bool CanReadImpact(TrustedActor? a) => SafetyEventAccess.Any(a) || RiskAssessmentEndpoints.CanRead(a);

    public static void MapSafetyInsight(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/hse").RequireAuthorization("DirectoryRead");
        g.MapGet("/safety-controls", (HttpContext h, PoseidonDbContext db) => Controls(h, db)).WithName("SafetyControlsRead").Produces<SafetyControlsView>();
        g.MapGet("/safety-controls/fleet", ControlsFleet).WithName("SafetyControlsFleetRead").Produces<SafetyControlsFleetView>();
        g.MapGet("/fleet-safety", (HttpContext h, PoseidonDbContext db) => Fleet(h, db)).WithName("FleetSafetyRead").Produces<FleetSafetyView>();
        g.MapGet("/control-status", (HttpContext h, PoseidonDbContext db) => Status(h, db)).WithName("ControlStatusRead").Produces<ControlStatusView>();
        g.MapGet("/my-safety-impact", (HttpContext h, PoseidonDbContext db) => Impact(h, db)).WithName("SafetyImpactRead").Produces<SafetyImpactView>();
    }

    // Fleet and self reads carry no vessel: the vessel scope comes only from the server-side grants.
    private static async Task<(TrustedActor? Actor, IResult? Failure)> Gate(HttpContext h, PoseidonDbContext db, string action, Func<TrustedActor?, bool> canRead, params string[] allowed)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (h.Request.Query.Any(q => q.Value.Count != 1 || !allowed.Contains(q.Key))) return (null, await TechnicalRecordCommands.Fail(h, action, 400, "invalid_query"));
        var actor = TechnicalRecordCommands.Actor(h);
        return !canRead(actor) || db.TenantId != actor!.TenantId ? (null, await TechnicalRecordCommands.Fail(h, action, 403, "permission_denied")) : (actor, null);
    }
    // The reader chooses the period; there is no approved default window.
    private static bool Period(HttpContext h, DateTimeOffset now, out DateTimeOffset from, out DateTimeOffset to)
    {
        to = default;
        return DowntimePolicy.TryInstant(h.Request.Query["periodFrom"], out from) && DowntimePolicy.TryInstant(h.Request.Query["periodTo"], out to) &&
            from < to && to <= now.AddDays(1) && (to - from).TotalDays <= MaxPeriodDays;
    }
    private static RiskAssessmentContent Risk(string json) => JsonSerializer.Deserialize<RiskAssessmentContent>(json, RiskCommands.Json) ?? throw new InvalidDataException("risk_content_unavailable");

    // One unreadable stored record makes its whole source unknown: a list without that record would look complete.
    internal static T[]? Readable<T>(Func<IEnumerable<T>> read)
    {
        try { return [.. read()]; } catch (Exception ex) when (ex is InvalidDataException or JsonException) { return null; }
    }
    // A corrective action recorded after the last review, or a declaration saved after it, makes that review history:
    // the current declaration and its latest action are not reviewed yet.
    internal static (string Effectiveness, DateTimeOffset? ReviewedAt) DefectReview(string kind, string? outcome, long reviewedRevision, long currentRevision, DateTimeOffset recordedAt) =>
        kind == "EFFECTIVENESS" && reviewedRevision == currentRevision ? (outcome ?? Unknown, recordedAt) : ("PENDING", null);

    private static async Task<IResult> Controls(HttpContext h, PoseidonDbContext db)
    {
        var (found, vessel, failure) = await TechnicalRecordCommands.ReadGate(h, db, ControlsRead, CanReadControls); if (failure != null) return failure;
        var c = await Collect(db, found!, [vessel], h.RequestAborted);
        await TechnicalRecordCommands.Audit(h, ControlsRead, "Success", vessel);
        return Results.Json(new SafetyControlsView(vessel, TechnicalRecordCommands.Now(h), c.RiskState, c.EventState, c.DefectState, [.. c.Barriers.Select(b => b.Row)], [.. c.Unlinked.Select(b => b.Row)],
            [.. c.Effectiveness.Select(b => b.Row)], ControlsNotRecorded), TechnicalRecordCommands.Json);
    }

    private sealed record ControlFacts(string RiskState, string EventState, string DefectState, (Guid Vessel, BarrierRow Row)[] Barriers, (Guid Vessel, BarrierObservation Row)[] Unlinked, (Guid Vessel, EffectivenessRow Row)[] Effectiveness);

    // The barrier references and the effectiveness records of the given vessels, all of them in the reader's scope. One reference on two vessels is two rows.
    private static async Task<ControlFacts> Collect(PoseidonDbContext db, TrustedActor a, Guid[] vessels, CancellationToken ct)
    {
        var limit = vessels.Length == 1 ? Limit : FleetLimit;
        var barriers = new Dictionary<(Guid Vessel, string Reference), (List<BarrierAssessmentRef> Assessments, List<BarrierControlRef> Controls, List<BarrierObservation> Observations)>();
        (List<BarrierAssessmentRef> Assessments, List<BarrierControlRef> Controls, List<BarrierObservation> Observations) Barrier(Guid vessel, string reference)
        {
            if (!barriers.TryGetValue((vessel, reference), out var row)) barriers[(vessel, reference)] = row = ([], [], []);
            return row;
        }
        var riskState = RiskAssessmentEndpoints.CanRead(a) ? Available : AccessRequired;
        if (riskState == Available)
        {
            var risks = await db.RiskAssessments.AsNoTracking().Where(r => vessels.Contains(r.VesselId)).OrderBy(r => r.AssessmentNo).Take(limit + 1).Select(r => new { r.Id, r.VesselId, r.AssessmentNo, r.State, r.ContentJson }).ToArrayAsync(ct);
            if (risks.Length > limit || Readable(() => risks.Select(r => (Row: r, Content: Risk(r.ContentJson)))) is not { } contents) riskState = Unknown;
            else foreach (var (r, content) in contents)
            {
                var label = new BarrierAssessmentRef(r.Id, r.AssessmentNo, content.Title, r.State);
                foreach (var reference in content.Hazards.SelectMany(x => x.BarrierRefs.Concat(x.Controls.SelectMany(c => c.BarrierRefs))).Distinct(StringComparer.Ordinal)) Barrier(r.VesselId, reference).Assessments.Add(label);
                foreach (var control in content.Hazards.SelectMany(x => x.Controls)) foreach (var reference in control.BarrierRefs.Distinct(StringComparer.Ordinal))
                    Barrier(r.VesselId, reference).Controls.Add(new(control.Description, control.Kind, control.Owner, control.Required));
            }
        }
        var eventState = SafetyEventAccess.Reader(a) ? Available : AccessRequired; var unlinked = new List<(Guid, BarrierObservation)>(); var effectiveness = new List<(Guid, EffectivenessRow)>();
        if (eventState == Available)
        {
            var events = SafetyWorkEndpoints.SharedEvents(db).Where(e => vessels.Contains(e.VesselId));
            var investigations = await (from v in db.SafetyInvestigations.AsNoTracking() join e in events on v.EventId equals e.Id where vessels.Contains(v.VesselId) && v.State == "APPROVED"
                orderby v.SavedAt descending, v.EventId select new { e.Id, e.VesselId, e.EventNo, v.ContentJson, v.SavedAt }).Take(limit + 1).ToArrayAsync(ct);
            var actions = await (from x in db.SafetyActions.AsNoTracking() join e in events on x.EventId equals e.Id where vessels.Contains(x.VesselId)
                orderby x.DueDate, x.Id select new { Action = x, e.EventNo }).Take(limit + 1).ToArrayAsync(ct);
            if (investigations.Length > limit || actions.Length > limit || Readable(() => investigations.Select(v => (Row: v, Content: SafetyEventReader.Investigation(v.ContentJson)))) is not { } approved) eventState = Unknown;
            else
            {
                foreach (var (v, content) in approved) foreach (var b in content.Barriers)
                {
                    var observation = new BarrierObservation(v.Id, v.EventNo, b.Name, b.Function, b.Performance, v.SavedAt);
                    if (string.IsNullOrWhiteSpace(b.RiskBarrierRef)) unlinked.Add((v.VesselId, observation)); else Barrier(v.VesselId, b.RiskBarrierRef).Observations.Add(observation);
                }
                var ids = actions.Select(x => x.Action.Id).ToArray();
                var reviews = (await db.SafetyActionSteps.AsNoTracking().Where(s => vessels.Contains(s.VesselId) && s.Kind == "EFFECTIVENESS" && ids.Contains(s.ActionId))
                    .Select(s => new { s.ActionId, s.RecordedAt }).ToArrayAsync(ct)).GroupBy(s => s.ActionId).ToDictionary(g => g.Key, g => g.Max(s => s.RecordedAt));
                var followed = actions.Where(x => x.Action.FollowUpOf != null).Select(x => x.Action.FollowUpOf!.Value).ToHashSet();
                effectiveness.AddRange(actions.Select(x => (x.Action.VesselId, new EffectivenessRow("SAFETY_ACTION", x.Action.Id, x.Action.EventId, x.EventNo, x.Action.Title, x.Action.State, x.Action.Effectiveness,
                    reviews.TryGetValue(x.Action.Id, out var at) ? at : null, followed.Contains(x.Action.Id)))));
            }
        }
        var defectState = DefectEndpoints.CanRead(a) ? Available : AccessRequired;
        if (defectState == Available)
        {
            var defects = await (from d in db.Defects.AsNoTracking() join l in db.DefectLifecycles.AsNoTracking() on new { d.VesselId, d.Id } equals new { l.VesselId, Id = l.DefectId } where vessels.Contains(d.VesselId)
                orderby d.SavedAt, d.Id select new { d.Id, d.VesselId, d.Revision, d.FieldsJson, l.Stage }).Take(limit + 1).ToArrayAsync(ct);
            if (defects.Length > limit || Readable(() => defects.Select(d => (Row: d, Fields: DefectPolicy.ReadFields(d.FieldsJson)))) is not { } declarations) defectState = Unknown;
            else
            {
                var ids = defects.Select(d => d.Id).ToArray();
                var records = (await db.DefectLifecycleRecords.AsNoTracking().Where(r => vessels.Contains(r.VesselId) && ids.Contains(r.DefectId) && (r.Kind == "EFFECTIVENESS" || r.Kind == "ACTION"))
                    .Select(r => new { r.DefectId, r.DefectRevision, r.Kind, r.Sequence, r.Outcome, r.RecordedAt }).ToArrayAsync(ct)).ToLookup(r => r.DefectId);
                foreach (var (d, f) in declarations)
                {
                    var last = records[d.Id].OrderBy(r => r.Sequence).LastOrDefault(); if (last == null) continue;
                    string? Value(string key) => f.TryGetValue(key, out var x) && x.State == "Known" ? x.Value : null;
                    var (result, reviewedAt) = DefectReview(last.Kind, last.Outcome, last.DefectRevision, d.Revision, last.RecordedAt);
                    effectiveness.Add((d.VesselId, new("DEFECT", d.Id, d.Id, Value("defect_no"), Value("failure_consequence"), d.Stage, result, reviewedAt, false)));
                }
            }
        }
        return new(riskState, eventState, defectState, [.. barriers.OrderBy(b => b.Key.Reference, StringComparer.Ordinal).ThenBy(b => b.Key.Vessel)
            .Select(b => (b.Key.Vessel, new BarrierRow(b.Key.Reference, Unknown, [.. b.Value.Assessments], [.. b.Value.Controls], [.. b.Value.Observations])))], [.. unlinked], [.. effectiveness]);
    }

    private static async Task<IResult> Fleet(HttpContext h, PoseidonDbContext db)
    {
        var (found, failure) = await Gate(h, db, FleetRead, CanReadFleet, "periodFrom", "periodTo"); if (failure != null) return failure;
        var a = found!; var ct = h.RequestAborted; var now = TechnicalRecordCommands.Now(h); var today = DateOnly.FromDateTime(now.UtcDateTime);
        if (!Period(h, now, out var from, out var to)) return await TechnicalRecordCommands.Fail(h, FleetRead, 400, "invalid_query");
        async Task<IResult> Done(string? reason, FleetEvent[] items)
        {
            await TechnicalRecordCommands.Audit(h, FleetRead, "Success");
            return Results.Json(new FleetSafetyView(reason == null ? Available : Unknown, reason, from, to, now, items, "PRIVACY_POLICY_UNCONFIGURED", ["EXPOSURE_HOURS", "PRIVACY_POLICY", "METRIC_DEFINITION", "HUMAN_INSIGHT"]),
                TechnicalRecordCommands.Json);
        }
        var scope = a.Scope(db.Vessels.AsNoTracking());
        var rows = await (from e in SafetyWorkEndpoints.SharedEvents(db) join v in scope on e.VesselId equals v.Id where e.SubmittedAt >= @from && e.SubmittedAt < to
            orderby v.Code, e.SubmittedAt, e.Id select new { Event = e, v.Code, v.Name }).Take(Limit + 1).ToArrayAsync(ct);
        if (rows.Length > Limit) return await Done("PERIOD_PROJECTION_LIMIT_EXCEEDED", []);
        var ids = rows.Select(r => r.Event.Id).ToArray();
        var investigations = (await db.SafetyInvestigations.AsNoTracking().Where(v => ids.Contains(v.EventId) && v.State == "APPROVED").Select(v => new { v.EventId, v.ContentJson }).ToArrayAsync(ct)).ToDictionary(v => v.EventId);
        var actions = (await db.SafetyActions.AsNoTracking().Where(x => ids.Contains(x.EventId)).OrderBy(x => x.DueDate).ThenBy(x => x.Id).ToArrayAsync(ct)).ToLookup(x => x.EventId);
        var steps = (await db.SafetyActionSteps.AsNoTracking().Where(s => ids.Contains(s.EventId) && (s.Kind == "VERIFY" || s.Kind == "EFFECTIVENESS")).Select(s => new { s.ActionId, s.Kind, s.Text, s.RecordedAt }).ToArrayAsync(ct)).ToLookup(s => (s.ActionId, s.Kind));
        var files = (await db.SafetyEventFiles.AsNoTracking().Where(f => ids.Contains(f.EventId) && f.State == "CleanTransport").Select(f => f.EventId).Distinct().ToArrayAsync(ct)).ToHashSet();
        string[] Roles(Guid? person) => person is { } id ? WorkOrderExecutionEndpoints.Roles(h, a.TenantId, id) : [];
        var items = Readable(() => rows.Select(r =>
        {
            var e = r.Event; var fields = SafetyEventReader.Fields(e.ContentJson);
            // Only an independently approved investigation is shared as learning; drafts stay on the events screen.
            var approved = investigations.TryGetValue(e.Id, out var v) ? SafetyEventReader.Investigation(v.ContentJson) : null;
            return new FleetEvent(e.VesselId, r.Code, r.Name, e.Id, e.EventNo, e.Category, fields.Summary, fields.OperationContext, e.State, e.Severity, e.SubmittedAt!.Value, e.ClosedAt, approved != null,
                approved?.RootCauses.Select(c => new FleetCause(c.Statement, c.Verification)).ToArray() ?? [], approved?.Uncertainties ?? [],
                approved?.Barriers.Select(b => new FleetBarrier(b.Name, b.Performance, b.RiskBarrierRef)).ToArray() ?? [],
                actions[e.Id].Select(x => new FleetAction(x.Id, x.Title, x.Kind, x.State, x.Effectiveness, x.DueDate, x.State == "OPEN" && x.DueDate < today, Roles(x.OwnerId), Roles(x.VerifiedBy),
                    x.VerifiedBy == null ? null : steps[(x.Id, "VERIFY")].Select(s => (DateTimeOffset?)s.RecordedAt).Max(), x.EffectivenessBy == null ? null : steps[(x.Id, "EFFECTIVENESS")].Select(s => (DateTimeOffset?)s.RecordedAt).Max(),
                    x.EffectivenessBy == null ? null : steps[(x.Id, "EFFECTIVENESS")].OrderBy(s => s.RecordedAt).LastOrDefault()?.Text)).ToArray(),
                fields.OccurredAt, fields.OccurrenceDate, fields.ImmediateActionText, files.Contains(e.Id), approved?.RequirementReference, approved?.FleetChange, approved?.Notes);
        }));
        return items == null ? await Done("PROJECTION_UNAVAILABLE", []) : await Done(null, items);
    }

    private static string? Known(TextInput value) => value.State == "Known" ? value.Value : null;

    private static async Task<IResult> Status(HttpContext h, PoseidonDbContext db)
    {
        var (found, failure) = await Gate(h, db, StatusRead, CanReadStatus, "vesselId", "offset"); if (failure != null) return failure;
        var a = found!; var ct = h.RequestAborted; var now = TechnicalRecordCommands.Now(h); Guid? only = null; var offset = 0;
        if (h.Request.Query.ContainsKey("vesselId"))
        {
            if (!Guid.TryParseExact(h.Request.Query["vesselId"], "D", out var parsed) || parsed == Guid.Empty) return await TechnicalRecordCommands.Fail(h, StatusRead, 400, "invalid_query");
            only = parsed;
        }
        if (h.Request.Query.ContainsKey("offset") && (!int.TryParse(h.Request.Query["offset"], NumberStyles.None, CultureInfo.InvariantCulture, out offset) || offset > 100000))
            return await TechnicalRecordCommands.Fail(h, StatusRead, 400, "invalid_query");
        var vessels = await a.Scope(db.Vessels.AsNoTracking()).Where(v => only == null || v.Id == only).OrderBy(v => v.Code).ThenBy(v => v.Id).Select(v => new { v.Id, v.Code, v.Name }).ToArrayAsync(ct);
        if (only != null && vessels.Length == 0) return await TechnicalRecordCommands.Fail(h, StatusRead, 404, "resource_not_found", only);
        // The control module's own visibility decides every row. Vessels are walked in code order until the page is full.
        var rows = new List<(int Vessel, ControlEvidenceRevision Control)>(); var skip = offset;
        for (var i = 0; i < vessels.Length && rows.Count <= Page; i++)
        {
            var query = ControlEvidenceEndpoints.EffectiveVisible(db, vessels[i].Id, a).Where(r => r.Kind == "Control");
            if (skip > 0) { var count = await query.CountAsync(ct); if (count <= skip) { skip -= count; continue; } }
            foreach (var r in await query.OrderBy(r => r.Id).Skip(skip).Take(Page + 1 - rows.Count).ToArrayAsync(ct)) rows.Add((i, r));
            skip = 0;
        }
        var settings = h.RequestServices.GetRequiredService<FederationSettings>(); var items = new List<ControlStatusRow>();
        foreach (var (index, r) in rows.Take(Page))
        {
            var head = await db.ControlEvidenceHeads.AsNoTracking().SingleAsync(x => x.VesselId == r.VesselId && x.Kind == r.Kind && x.Id == r.Id, ct);
            var current = await ControlEvidenceEndpoints.ProjectCurrent(db, r, head.Version, now, ct, a, settings); var v = vessels[index]; var labels = new List<ControlRequirementLabel>();
            foreach (var p in current.Requirements)
            {
                var requirement = await Register(db, "Requirement", p.RequirementId, p.RequirementRevision, ct); var source = await Register(db, "Source", p.SourceId, p.SourceRevision, ct);
                labels.Add(new(requirement == null ? null : Known(requirement.Instrument), source == null ? null : Known(source.Locator), requirement == null ? null : Known(requirement.Amendment),
                    requirement == null ? null : Known(requirement.EffectiveDate), source == null ? null : Known(source.Authority), source == null ? null : Known(source.Title)));
            }
            var verified = await ControlEvidenceEndpoints.LastVerification(db, a, r, now, ct) is { State: "VERIFIED" } last ? last : null;
            items.Add(new(v.Id, v.Code, v.Name, r.Id, r.Revision, current.Content.Title, ControlLifecyclePolicy.State(head.ControlState), current.Content.Critical, current.Content.OwnerId != null, current.Content.Frequency,
                current.Content.EvidencePolicy, current.Content.VerificationPolicy, current.Verification, current.TimeState, Unknown, [.. labels], current.Blockers, r.SavedAt,
                current.Content.OwnerId is { } owner ? WorkOrderExecutionEndpoints.Roles(h, a.TenantId, owner) : [], verified == null ? [] : WorkOrderExecutionEndpoints.Roles(h, a.TenantId, verified.ActorId), verified?.SavedAt));
        }
        await TechnicalRecordCommands.Audit(h, StatusRead, "Success", only);
        return Results.Json(new ControlStatusView(only, now, [.. items], offset, Page, rows.Count > Page,
            ["VESSEL_IMO", "APPLICABILITY", "BASIS", "PORT_EXPOSURE", "EFFECTIVENESS"]), TechnicalRecordCommands.Json);
    }
    private static async Task<RegisterContent?> Register(PoseidonDbContext db, string kind, Guid id, long revision, CancellationToken ct)
    {
        var json = await db.Set<RegisterRevision>().AsNoTracking().Where(r => r.Kind == kind && r.Id == id && r.Revision == revision).Select(r => r.ContentJson).SingleOrDefaultAsync(ct);
        return json == null ? null : RegisterStorage.Deserialize(json);
    }

    // Self view only. There is no person parameter, comparison, point or reward, and a protected report stays out even for its own reporter.
    private static async Task<IResult> Impact(HttpContext h, PoseidonDbContext db)
    {
        var (found, failure) = await Gate(h, db, ImpactRead, CanReadImpact, "periodFrom", "periodTo"); if (failure != null) return failure;
        var a = found!; var ct = h.RequestAborted; var now = TechnicalRecordCommands.Now(h);
        if (!Period(h, now, out var from, out var to)) return await TechnicalRecordCommands.Fail(h, ImpactRead, 400, "invalid_query");
        var scope = a.Scope(db.Vessels.AsNoTracking()); var items = new List<SafetyContribution>();
        var eventState = SafetyEventAccess.Any(a) ? Available : AccessRequired; var riskState = RiskAssessmentEndpoints.CanRead(a) ? Available : AccessRequired;
        if (eventState == Available)
        {
            var reports = await (from e in SafetyWorkEndpoints.SharedEvents(db) join v in scope on e.VesselId equals v.Id where e.ReportedBy == a.Id && e.SubmittedAt >= @from && e.SubmittedAt < to
                orderby e.SubmittedAt select new { e.Id, e.VesselId, v.Code, e.EventNo, e.ContentJson, e.State, At = e.SubmittedAt!.Value }).Take(Limit + 1).ToArrayAsync(ct);
            var steps = await (from s in db.SafetyActionSteps.AsNoTracking() join x in db.SafetyActions.AsNoTracking() on s.ActionId equals x.Id join e in SafetyWorkEndpoints.SharedEvents(db) on s.EventId equals e.Id
                join v in scope on s.VesselId equals v.Id where s.ActorId == a.Id && s.Kind == "COMPLETE" && s.RecordedAt >= @from && s.RecordedAt < to
                orderby s.RecordedAt select new { e.Id, s.VesselId, v.Code, e.EventNo, x.Title, x.State, s.RecordedAt }).Take(Limit + 1).ToArrayAsync(ct);
            if (reports.Length > Limit || steps.Length > Limit ||
                Readable(() => reports.Select(r => new SafetyContribution("REPORT", r.VesselId, r.Code, r.Id, r.EventNo, SafetyEventReader.Fields(r.ContentJson).Summary, r.State, r.At))) is not { } reported) eventState = Unknown;
            else
            {
                items.AddRange(reported);
                items.AddRange(steps.Select(s => new SafetyContribution("ACTION_COMPLETED", s.VesselId, s.Code, s.Id, s.EventNo, s.Title, s.State, s.RecordedAt)));
            }
        }
        if (riskState == Available)
        {
            var acks = await (from k in db.RiskAssessmentAcknowledgements.AsNoTracking() join r in db.RiskAssessments.AsNoTracking() on k.AssessmentId equals r.Id join v in scope on k.VesselId equals v.Id
                where k.ActorId == a.Id && k.Choice == "ACK" && k.RecordedAt >= @from && k.RecordedAt < to orderby k.RecordedAt
                select new { r.Id, r.VesselId, v.Code, r.AssessmentNo, r.ContentJson, r.State, k.RecordedAt }).Take(Limit + 1).ToArrayAsync(ct);
            if (acks.Length > Limit ||
                Readable(() => acks.Select(k => new SafetyContribution("RISK_ACKNOWLEDGED", k.VesselId, k.Code, k.Id, k.AssessmentNo, Risk(k.ContentJson).Title, k.State, k.RecordedAt))) is not { } acknowledged) riskState = Unknown;
            else items.AddRange(acknowledged);
        }
        await TechnicalRecordCommands.Audit(h, ImpactRead, "Success");
        return Results.Json(new SafetyImpactView(from, to, now, eventState, riskState, [.. items.OrderByDescending(i => i.RecordedAt).ThenBy(i => i.Id)], ["RECOGNITION", "TRAINING_CONTRIBUTION"]),
            TechnicalRecordCommands.Json);
    }
}
