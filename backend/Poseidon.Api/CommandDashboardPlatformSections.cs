using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// SCREENS-READONLY-B: document, evidence, data exchange, decision, pilot and offline lists. Each list keeps the read
// predicate and the route of its owning module. Rows hold closed codes and record names: no person, device, key or payload.
internal sealed partial class CommandDashboardReader
{
    private const int MaxOwnOffline = 500;
    private sealed record OfflineRow(string Source, Guid Id, Guid VesselId, DateTimeOffset At, DateTimeOffset? ExpiresAt, bool HasKey);
    // Own rows of every readable offline source. Vessels: every vessel with a record, open or not.
    private sealed class OfflineRows(CancellationToken ct)
    {
        internal HashSet<Guid> Vessels { get; } = [];
        internal List<OfflineRow> Rows { get; } = [];
        internal bool Limited { get; private set; }
        internal async Task Add(IQueryable<Guid> recorded, IQueryable<OfflineRow> open)
        {
            Vessels.UnionWith(await recorded.Distinct().ToArrayAsync(ct));
            var page = await open.Take(MaxOwnOffline + 1).ToArrayAsync(ct);
            Limited |= page.Length > MaxOwnOffline; Rows.AddRange(page.Take(MaxOwnOffline));
        }
    }
    private DataTrustSnapshot? trust;

    // The list rule of the document register: a security plan row needs its own permission.
    private Task<CommandSectionDto> Documents(CommandSectionDefinition d, bool effective)
    {
        var isps = ControlledDocumentEndpoints.Isps(actor);
        var documents = db.ControlledDocuments.AsNoTracking().Where(x => all.Contains(x.VesselId) && (!x.IspsRestricted || isps));
        // An approved disposal leaves the publication state unchanged; the document is neither in force nor open work.
        var rows = documents.Where(x => x.DisposalState != "APPROVED").SelectMany(x => db.ControlledDocumentRevisions.AsNoTracking().Where(r => r.DocumentId == x.Id &&
                (effective ? r.Revision == x.CurrentRevision && r.PublicationState == "EFFECTIVE" : r.Revision == x.LatestRevision && r.PublicationState == "UNPUBLISHED")),
            (x, r) => new { x.Id, x.VesselId, x.Code, x.Title, r.Revision, r.PublicationState, r.IntakeState, At = effective ? r.PublishedAt : r.RegisteredAt });
        return Rows(d, all, documents.Select(x => x.VesselId), (effective ? rows.OrderByDescending(x => x.At) : rows.OrderBy(x => x.At)).ThenBy(x => x.Id),
            x => new(d.Key, "ControlledDocument", x.Id, x.VesselId, $"{x.Code} r{x.Revision}", x.Title, !effective && x.IntakeState == "QUARANTINED" ? x.IntakeState : x.PublicationState,
                null, null, x.At, [], $"/app/document-compare/{x.VesselId}?document={x.Id}"));
    }

    // The data trust snapshot of the selected vessel, read once. Evidence the caller may not open is counted, never shown.
    private async Task<CommandSectionDto> Evidence(CommandSectionDefinition d)
    {
        if (selected is not { } vessel) return Empty(d, CommandDashboards.NeedsVessel, "VESSEL_REQUIRED");
        trust ??= await http.RequestServices.GetRequiredService<IDataTrustSignalSource>().ForVessel(db, actor, vessel, now, ct);
        if (trust.State != "AVAILABLE") return Empty(d, CommandDashboards.Unavailable, "SOURCE_UNREADABLE", all.Length);
        var kind = d.Key == "controls_without_evidence" ? "Control" : "Evidence";
        var items = trust.Items.Where(i => i.SubjectKind == kind && i.SubjectId != null).ToArray();
        if (items.Length == 0) return trust.Withheld > 0 ? Empty(d, CommandDashboards.Unavailable, "SOURCE_WITHHELD", all.Length) : Empty(d, CommandDashboards.NotCollected, "SOURCE_NOT_COLLECTED", all.Length);
        var href = $"/app/data-trust-center?vessel={vessel}";
        CommandRow[] rows;
        if (kind == "Control")
        {
            // Only a link of the current evidence revision counts; a retired control needs none.
            var linked = await db.ControlEvidenceEdges.AsNoTracking().Where(e => e.VesselId == vessel && e.Kind == "Evidence" && e.TargetKind == "Control" &&
                    db.ControlEvidenceHeads.Any(h => h.VesselId == vessel && h.Kind == e.Kind && h.Id == e.Id && h.Revision == e.Revision)).Select(e => e.TargetId).Distinct().ToArrayAsync(ct);
            var retired = await db.ControlEvidenceHeads.AsNoTracking().Where(h => h.VesselId == vessel && h.Kind == "Control" && h.ControlState == "RETIRED").Select(h => h.Id).ToArrayAsync(ct);
            rows = items.Where(i => !linked.Contains(i.SubjectId!.Value) && !retired.Contains(i.SubjectId.Value))
                .Select(i => new CommandRow(d.Key, "EvidenceControl", i.SubjectId!.Value, vessel, $"r{i.Revision}", i.Title, CommandDashboards.EvidenceNotLinked, null, null, i.SavedAt, [], href)).ToArray();
        }
        else rows = items.Where(i => NeedsReview(i) == (d.Key == "evidence_to_review"))
            .Select(i => new CommandRow(d.Key, "ControlEvidence", i.SubjectId!.Value, vessel, $"r{i.Revision}", i.Title, i.Verification, null, null, i.SavedAt,
                i.Freshness == "CURRENT" ? [] : ["EVIDENCE_" + i.Freshness], href)).ToArray();
        return InMemory(d, all.Length, all.Length, rows.OrderBy(r => r.At ?? DateTimeOffset.MaxValue).ThenBy(r => r.SourceId).ToArray(), trust.Withheld > 0 || trust.Truncated);
    }
    // The approved list names a control and the evidence it needs. The titles on board have to be the same; the link of the current revision
    // between both counts, and only evidence that a person verified and that is still current covers an entry.
    private async Task<CommandSectionDto> RequiredEvidence(CommandSectionDefinition d)
    {
        var rule = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.Evidence, ct);
        if (rule == null) return Empty(d, CommandDashboards.NotConfigured, RequirementCoverage.ListNotApproved);
        if (selected is not { } vessel) return Empty(d, CommandDashboards.NeedsVessel, "VESSEL_REQUIRED");
        trust ??= await http.RequestServices.GetRequiredService<IDataTrustSignalSource>().ForVessel(db, actor, vessel, now, ct);
        if (trust.State != "AVAILABLE") return Empty(d, CommandDashboards.Unavailable, "SOURCE_UNREADABLE", all.Length);
        var retired = await db.ControlEvidenceHeads.AsNoTracking().Where(h => h.VesselId == vessel && h.Kind == "Control" && h.ControlState == "RETIRED").Select(h => h.Id).ToArrayAsync(ct);
        var links = (await db.ControlEvidenceEdges.AsNoTracking().Where(e => e.VesselId == vessel && e.Kind == "Evidence" && e.TargetKind == "Control" &&
            db.ControlEvidenceHeads.Any(h => h.VesselId == vessel && h.Kind == e.Kind && h.Id == e.Id && h.Revision == e.Revision)).Select(e => new { e.Id, e.TargetId }).ToArrayAsync(ct)).Select(e => (e.Id, e.TargetId)).ToHashSet();
        var controls = trust.Items.Where(i => i.SubjectKind == "Control" && i.SubjectId is { } id && !retired.Contains(id)).ToArray(); var evidence = trust.Items.Where(i => i.SubjectKind == "Evidence" && i.SubjectId != null).ToArray();
        var hidden = trust.Withheld > 0 || trust.Truncated; var href = $"/app/data-trust-center?vessel={vessel}";
        var entries = CompanyRuleEndpoints.Content(rule).Items.Select(i => {
            var owners = controls.Where(c => RequirementCoverage.Same(c.Title, i.Control)).Select(c => c.SubjectId!.Value).ToArray();
            var own = evidence.Where(e => RequirementCoverage.Same(e.Title, i.Text) && owners.Any(c => links.Contains((e.SubjectId!.Value, c)))).ToArray();
            var state = RequirementCoverage.State(own.Select(e => RequirementCoverage.Evidence(e.Verification, e.Freshness)), hidden);
            return state == null ? null : new CommandRow(d.Key, "RequiredEvidence", vessel, vessel, i.Key, i.Control + ": " + i.Text, state, null, null, own.FirstOrDefault()?.SavedAt, owners.Length == 0 && !hidden ? ["CONTROL_NOT_RECORDED"] : [], href);
        }).ToArray();
        return Covered(d, rule, all.Length, entries, hidden);
    }
    // A missing freshness policy is shown as a reason, but it does not undo a human verification that is still valid.
    private static bool NeedsReview(DataTrustItemDto item) => item.Verification != "VERIFIED" || item.Freshness is "STALE" or "FUTURE" or "UNKNOWN";

    private Task<CommandSectionDto> Reconciliations(CommandSectionDefinition d)
    {
        var rows = db.ReconciliationReports.AsNoTracking().Where(r => all.Contains(r.VesselId));
        return Rows(d, all, rows.Select(r => r.VesselId), rows.Where(r => r.State == ImportReconciliationPolicy.AwaitingSignOff).OrderBy(r => r.CreatedAt).ThenBy(r => r.Id)
                .Select(r => new { r.Id, r.VesselId, r.State, r.CreatedAt }),
            r => new(d.Key, "ReconciliationReport", r.Id, r.VesselId, Short(r.Id), null, r.State, null, null, r.CreatedAt, [], $"/app/data-reconciliation/{r.VesselId}?report={r.Id}"));
    }

    private Task<CommandSectionDto> AssuranceImports(CommandSectionDefinition d)
    {
        var rows = db.AssuranceImports.AsNoTracking().Where(i => all.Contains(i.VesselId));
        return Rows(d, all, rows.Select(i => i.VesselId), rows.Where(i => i.State == "PENDING_REVIEW")
                .Join(db.AssuranceInspections.AsNoTracking(), i => new { i.VesselId, Id = i.InspectionId }, x => new { x.VesselId, x.Id }, (i, x) => new { i.Id, i.VesselId, i.InspectionId, i.State, i.ImportedAt, x.ReferenceNo })
                .OrderBy(x => x.ImportedAt).ThenBy(x => x.Id),
            x => new(d.Key, "AssuranceImport", x.Id, x.VesselId, x.ReferenceNo, null, x.State, null, null, x.ImportedAt, [], $"/app/industry-assurance?vessel={x.VesselId}&inspection={x.InspectionId}"));
    }

    private Task<CommandSectionDto> AssuranceMappings(CommandSectionDefinition d)
    {
        var rows = db.AssuranceImportMappings.AsNoTracking();
        return Rows(d, [], rows.Select(m => m.Id), rows.Where(m => !db.AssuranceImportMappings.Any(n => n.Key == m.Key && n.Version > m.Version))
                .OrderByDescending(m => m.CreatedAt).ThenBy(m => m.Id).Select(m => new { m.Id, m.Key, m.Version, m.SourceVersion, m.CreatedAt }),
            m => new(d.Key, "ImportMapping", m.Id, null, $"{m.Key} v{m.Version}", m.SourceVersion, CommandDashboards.Declared, null, null, m.CreatedAt, [], "/app/industry-assurance"));
    }

    private Task<CommandSectionDto> Inspections(CommandSectionDefinition d)
    {
        var rows = db.AssuranceInspections.AsNoTracking().Where(i => all.Contains(i.VesselId));
        return Rows(d, all, rows.Select(i => i.VesselId), rows.OrderByDescending(i => i.InspectionDate).ThenBy(i => i.Id)
                .Select(i => new { i.Id, i.VesselId, i.ReferenceNo, i.Programme, i.InspectionDate, i.State, i.SavedAt }),
            i => new(d.Key, "AssuranceInspection", i.Id, i.VesselId, $"{StandardReports.Date(i.InspectionDate)} {i.ReferenceNo}", i.Programme, i.State, null, null, i.SavedAt, [],
                $"/app/industry-assurance?vessel={i.VesselId}&inspection={i.Id}"));
    }

    // Recorded decisions follow the departure list: one vessel shows its latest records, several vessels the latest of each.
    private Task<CommandSectionDto> RiskDecisions(CommandSectionDefinition d)
    {
        var rows = db.RiskAssessmentDecisions.AsNoTracking().Where(x => all.Contains(x.VesselId));
        var shown = selected != null ? rows : rows.Where(x => !db.RiskAssessmentDecisions.Any(n => n.VesselId == x.VesselId && n.DecidedAt > x.DecidedAt));
        return Rows(d, all, rows.Select(x => x.VesselId), shown.Join(db.RiskAssessments.AsNoTracking(), x => new { x.VesselId, Id = x.AssessmentId }, a => new { a.VesselId, a.Id },
                    (x, a) => new { x.Id, x.VesselId, x.AssessmentId, x.Revision, x.Decision, x.DecidedAt, a.AssessmentNo }).OrderByDescending(x => x.DecidedAt).ThenBy(x => x.Id),
            x => new(d.Key, "RiskDecision", x.Id, x.VesselId, $"{x.AssessmentNo} r{x.Revision}", null, x.Decision, null, null, x.DecidedAt, [CommandDashboards.CurrentUseNotChecked],
                $"/app/risk-assessment/{x.VesselId}?id={x.AssessmentId}"));
    }

    private Task<CommandSectionDto> TowageDecisions(CommandSectionDefinition d)
    {
        var rows = db.TowagePlanDecisions.AsNoTracking().Where(x => tugs.Contains(x.VesselId));
        var shown = selected != null ? rows : rows.Where(x => !db.TowagePlanDecisions.Any(n => n.VesselId == x.VesselId && n.DecidedAt > x.DecidedAt));
        return Rows(d, tugs, rows.Select(x => x.VesselId), shown
                .Join(db.TowagePlans.AsNoTracking(), x => new { x.VesselId, Id = x.PlanId }, p => new { p.VesselId, p.Id }, (x, p) => new { x.Id, x.VesselId, p.JobId, x.Revision, x.Decision, x.DecidedAt })
                .Join(db.TugJobs.AsNoTracking(), x => new { x.VesselId, Id = x.JobId }, j => new { j.VesselId, j.Id }, (x, j) => new { x.Id, x.VesselId, x.JobId, x.Revision, x.Decision, x.DecidedAt, j.JobNumber })
                .OrderByDescending(x => x.DecidedAt).ThenBy(x => x.Id),
            x => new(d.Key, "TowageDecision", x.Id, x.VesselId, $"{x.JobNumber} r{x.Revision}", null, x.Decision, null, null, x.DecidedAt, [CommandDashboards.CurrentUseNotChecked],
                $"/app/towage-plan?vessel={x.VesselId}&job={x.JobId}"));
    }

    private Task<CommandSectionDto> ManningDecisions(CommandSectionDefinition d)
    {
        var rows = db.CrewSafeManningDecisions.AsNoTracking().Where(x => all.Contains(x.VesselId));
        var shown = selected != null ? rows : rows.Where(x => !db.CrewSafeManningDecisions.Any(n => n.VesselId == x.VesselId && n.Sequence > x.Sequence));
        return Rows(d, all, rows.Select(x => x.VesselId), shown.OrderByDescending(x => x.SavedAt).ThenBy(x => x.Id).Select(x => new { x.Id, x.VesselId, x.Decision, x.WindowFrom, x.WindowTo, x.SavedAt }),
            x => new(d.Key, "ManningDecision", x.Id, x.VesselId, $"{StandardReports.Date(x.WindowFrom)} - {StandardReports.Date(x.WindowTo)}", null, x.Decision, null, null, x.SavedAt,
                [CommandDashboards.DecisionReason(x.WindowTo, today)], $"/app/safe-manning/{x.VesselId}"));
    }

    private Task<CommandSectionDto> PostponementDecisions(CommandSectionDefinition d)
    {
        var rows = db.MaintenancePostponements.AsNoTracking().Where(x => all.Contains(x.VesselId) && x.DecidedAt != null);
        var shown = selected != null ? rows : rows.Where(x => !db.MaintenancePostponements.Any(n => n.VesselId == x.VesselId && n.DecidedAt > x.DecidedAt));
        return Rows(d, all, rows.Select(x => x.VesselId), shown.Join(db.Assets.AsNoTracking(), x => new { x.VesselId, Id = x.AssetId }, a => new { a.VesselId, a.Id },
                    (x, a) => new { x.Id, x.VesselId, x.PlanId, x.State, x.RequestedDeadline, x.DecidedAt, a.Code, a.Name }).OrderByDescending(x => x.DecidedAt).ThenBy(x => x.Id),
            x => new(d.Key, "MaintenancePostponement", x.Id, x.VesselId, x.Code, x.Name, x.State, null, null, x.DecidedAt, [CommandDashboards.DecisionReason(x.RequestedDeadline, today)],
                $"/app/maintenance-plan/{x.VesselId}?id={x.PlanId}"));
    }

    private static string ProgramHref(Guid program) => $"/app/pilot-program/{program}";

    private Task<CommandSectionDto> PilotPrograms(CommandSectionDefinition d)
    {
        var rows = db.PilotPrograms.AsNoTracking();
        return Rows(d, [], rows.Select(p => p.Id), rows.OrderByDescending(p => p.StartDate).ThenBy(p => p.Id).Select(p => new { p.Id, p.Name, p.StartDate, p.CreatedAt }),
            p => new(d.Key, "PilotProgram", p.Id, null, StandardReports.Date(p.StartDate), p.Name, CommandDashboards.Declared, null, null, p.CreatedAt, [], ProgramHref(p.Id)));
    }

    // No program: the state is unknown. A program without an open issue has zero open issues.
    private Task<CommandSectionDto> PilotIssues(CommandSectionDefinition d) =>
        Rows(d, [], db.PilotPrograms.AsNoTracking().Select(p => p.Id), db.PilotIssues.AsNoTracking().Where(i => i.State != "RESOLVED").OrderBy(i => i.ReportedAt).ThenBy(i => i.Id)
                .Select(i => new { i.Id, i.ProgramId, i.Week, i.Title, i.State, i.Severity, i.ReportedAt }),
            i => new(d.Key, "PilotIssue", i.Id, null, i.Week, i.Title, i.State, i.Severity, null, i.ReportedAt, [], ProgramHref(i.ProgramId)));

    private Task<CommandSectionDto> PilotWeekCloses(CommandSectionDefinition d)
    {
        var rows = db.PilotWeekCloses.AsNoTracking();
        return Rows(d, [], rows.Select(x => x.Id), rows.Where(x => !db.PilotWeekCloses.Any(n => n.PreviousCloseId == x.Id))
                .Join(db.PilotPrograms.AsNoTracking(), x => x.ProgramId, p => p.Id, (x, p) => new { x.Id, x.ProgramId, p.Name, x.Week, x.Outcome, x.RecordedAt }).OrderByDescending(x => x.RecordedAt).ThenBy(x => x.Id),
            x => new(d.Key, "PilotWeekClose", x.Id, null, x.Week, x.Name, x.Outcome, null, null, x.RecordedAt, [], ProgramHref(x.ProgramId)));
    }

    private Task<CommandSectionDto> PilotDecisions(CommandSectionDefinition d)
    {
        var rows = db.PilotProgramDecisions.AsNoTracking();
        return Rows(d, [], rows.Select(x => x.Id), rows.Join(db.PilotPrograms.AsNoTracking(), x => x.ProgramId, p => p.Id, (x, p) => new { x.Id, x.ProgramId, p.Name, x.Sequence, x.Decision, x.RecordedAt })
                .OrderByDescending(x => x.RecordedAt).ThenBy(x => x.Id),
            x => new(d.Key, "PilotDecision", x.Id, null, "#" + x.Sequence.ToString(CultureInfo.InvariantCulture), x.Name, x.Decision, null, null, x.RecordedAt, [], ProgramHref(x.ProgramId)));
    }

    // Latest recorded value of each metric and phase, with its sample size. No success result or gain is calculated here.
    private Task<CommandSectionDto> PilotMeasurements(CommandSectionDefinition d)
    {
        var rows = db.PilotMeasurements.AsNoTracking();
        return Rows(d, [], rows.Select(x => x.Id), rows.Where(x => !db.PilotMeasurements.Any(n => n.PreviousMeasurementId == x.Id)).OrderByDescending(x => x.RecordedAt).ThenBy(x => x.Id)
                .Select(x => new { x.Id, x.ProgramId, x.MetricId, x.Phase, x.Value, x.Unit, x.SampleSize, x.RecordedAt }),
            x => new(d.Key, "PilotMeasurement", x.Id, null, x.MetricId, string.Create(CultureInfo.InvariantCulture, $"{x.Value:0.######} {x.Unit} (n={x.SampleSize})"), x.Phase, null, null, x.RecordedAt, [],
                ProgramHref(x.ProgramId)));
    }

    private Task<CommandSectionDto> UatFindings(CommandSectionDefinition d) =>
        Rows(d, [], db.UatRuns.AsNoTracking().Select(r => r.Id), db.UatFindings.AsNoTracking().Where(f => f.State == "OPEN").OrderBy(f => f.ReportedAt).ThenBy(f => f.Id)
                .Select(f => new { f.Id, f.RunId, f.Scope, f.ScenarioId, f.Title, f.State, f.Severity, f.ReportedAt }),
            f => new(d.Key, "UatFinding", f.Id, null, f.ScenarioId, f.Title, f.State, f.Severity, null, f.ReportedAt, [], $"/app/role-uat?scope={f.Scope}&run={f.RunId}"));

    private Task<CommandSectionDto> UatRuns(CommandSectionDefinition d)
    {
        var rows = db.UatRuns.AsNoTracking();
        return Rows(d, [], rows.Select(r => r.Id), rows.Where(r => r.State == UatPolicy.RunSubmitted).OrderBy(r => r.SubmittedAt).ThenBy(r => r.Id).Select(r => new { r.Id, r.Scope, r.Role, r.State, r.SubmittedAt }),
            r => new(d.Key, "UatRun", r.Id, null, Short(r.Id), r.Role, r.State, null, null, r.SubmittedAt, [], $"/app/role-uat?scope={r.Scope}&run={r.Id}"));
    }

    // Latest mark of each support item that is not READY. While an item has no mark at all, the count is a lower bound.
    private async Task<CommandSectionDto> SupportItems(CommandSectionDefinition d)
    {
        var latest = await db.PilotSupportChecks.AsNoTracking().Where(x => !db.PilotSupportChecks.Any(n => n.PreviousCheckId == x.Id)).OrderBy(x => x.RecordedAt).ThenBy(x => x.Id)
            .Select(x => new { x.Id, x.Item, x.State, x.RecordedAt }).ToArrayAsync(ct);
        if (latest.Length == 0) return Empty(d, CommandDashboards.NotCollected, "SOURCE_NOT_COLLECTED");
        return InMemory(d, 0, 0, latest.Where(x => x.State != PilotGatePolicy.SupportReady)
            .Select(x => new CommandRow(d.Key, "SupportCheck", x.Id, null, x.Item, null, x.State, null, null, x.RecordedAt, [], "/app/pilot-gate")).ToArray(),
            partial: PilotGatePolicy.SupportItems.Any(i => latest.All(x => x.Item != i)));
    }

    private Task<CommandSectionDto> PilotGateDecisions(CommandSectionDefinition d)
    {
        var rows = db.PilotGateDecisions.AsNoTracking();
        return Rows(d, [], rows.Select(x => x.Id), rows.OrderByDescending(x => x.Sequence).Select(x => new { x.Id, x.Sequence, x.Decision, x.RecordedAt }),
            x => new(d.Key, "PilotGateDecision", x.Id, null, "#" + x.Sequence.ToString(CultureInfo.InvariantCulture), null, x.Decision, null, null, x.RecordedAt, [CommandDashboards.CurrentUseNotChecked], "/app/pilot-gate"));
    }

    // Offline permissions the server issued to the caller and that are neither revoked nor expired. The server cannot see
    // whether a device still holds the data. Each source needs its ordinary read right, as on the conflict screen.
    private async Task<CommandSectionDto> OfflinePermissions(CommandSectionDefinition d)
    {
        var me = actor.Id; var found = new OfflineRows(ct);
        if (SyncConflictCenterEndpoints.CrewReadable(actor))
        {
            var own = db.OfflineEnrollments.AsNoTracking().Where(x => x.ActorId == me && all.Contains(x.VesselId));
            await found.Add(own.Select(x => x.VesselId), own.Where(x => x.RevokedAt == null && x.ExpiresAt > now).OrderBy(x => x.ExpiresAt).ThenBy(x => x.Id)
                .Select(x => new OfflineRow(SyncConflictCenterEndpoints.CrewSource, x.Id, x.VesselId, x.CreatedAt, x.ExpiresAt, x.PublicSigningKey != null)));
        }
        if (SyncConflictCenterEndpoints.TugReadable(actor))
        {
            var plans = db.TugOfflineEnrollments.AsNoTracking().Where(x => x.ActorId == me && all.Contains(x.VesselId));
            await found.Add(plans.Select(x => x.VesselId), plans.Where(x => x.RevokedAt == null && x.ExpiresAt > now).OrderBy(x => x.ExpiresAt).ThenBy(x => x.Id)
                .Select(x => new OfflineRow(SyncConflictCenterEndpoints.TugSource, x.Id, x.VesselId, x.CreatedAt, x.ExpiresAt, x.PublicKey != null)));
            var operations = db.TugOperationOfflineSnapshots.AsNoTracking().Where(x => x.ActorId == me && all.Contains(x.VesselId));
            await found.Add(operations.Select(x => x.VesselId), operations.Where(x => x.ExpiresAt > now).OrderBy(x => x.ExpiresAt).ThenBy(x => x.Id)
                .Select(x => new OfflineRow(SyncConflictCenterEndpoints.TugOperationsSource, x.Id, x.VesselId, x.IssuedAt, x.ExpiresAt, true)));
        }
        var kinds = DailyOperationsPolicy.Kinds.Where(k => SyncConflictCenterEndpoints.DailyReadable(actor, k)).ToArray();
        if (kinds.Length > 0)
        {
            var own = db.DailyOfflineEnrollments.AsNoTracking().Where(x => x.ActorId == me && all.Contains(x.VesselId) && kinds.Contains(x.Kind));
            await found.Add(own.Select(x => x.VesselId), own.Where(x => x.RevokedAt == null && x.ExpiresAt > now).OrderBy(x => x.ExpiresAt).ThenBy(x => x.Id)
                .Select(x => new OfflineRow(SyncConflictCenterEndpoints.DailySource, x.Id, x.VesselId, x.CreatedAt, x.ExpiresAt, x.PublicKey != null)));
        }
        if (SyncConflictCenterEndpoints.WorkOrderReadable(actor))
        {
            var own = db.WorkOrderOfflineEnrollments.AsNoTracking().Where(x => x.ActorId == me && all.Contains(x.VesselId));
            await found.Add(own.Select(x => x.VesselId), own.Where(x => x.RevokedAt == null && x.ExpiresAt > now).OrderBy(x => x.ExpiresAt).ThenBy(x => x.Id)
                .Select(x => new OfflineRow(SyncConflictCenterEndpoints.WorkOrderSource, x.Id, x.VesselId, x.CreatedAt, x.ExpiresAt, x.PublicKey != null)));
        }
        if (SyncConflictCenterEndpoints.CertificateRenewalReadable(actor))
        {
            var own = db.CertificateRenewalOfflineEnrollments.AsNoTracking().Where(x => x.ActorId == me && all.Contains(x.VesselId));
            await found.Add(own.Select(x => x.VesselId), own.Where(x => x.RevokedAt == null && x.ExpiresAt > now).OrderBy(x => x.ExpiresAt).ThenBy(x => x.Id)
                .Select(x => new OfflineRow(SyncConflictCenterEndpoints.CertificateRenewalSource, x.Id, x.VesselId, x.CreatedAt, x.ExpiresAt, x.PublicKey != null)));
        }
        if (SafetyEventAccess.Any(actor))
        {
            var own = db.SafetyEventOfflineEnrollments.AsNoTracking().Where(x => x.ActorId == me && all.Contains(x.VesselId));
            await found.Add(own.Select(x => x.VesselId), own.Where(x => x.RevokedAt == null && x.ExpiresAt > now).OrderBy(x => x.ExpiresAt).ThenBy(x => x.Id)
                .Select(x => new OfflineRow("safetyEvent", x.Id, x.VesselId, x.CreatedAt, x.ExpiresAt, x.PublicKey != null)));
        }
        if (found.Vessels.Count == 0) return Empty(d, CommandDashboards.NotCollected, "SOURCE_NOT_COLLECTED", all.Length);
        // Own records of few vessels are the normal case, so vessels without one are not reported as a gap.
        return InMemory(d, found.Vessels.Count, found.Vessels.Count, found.Rows.OrderBy(x => x.ExpiresAt).ThenBy(x => x.Id).Select(x => new CommandRow(d.Key, "OfflinePermission", x.Id, x.VesselId, null, x.Source,
            x.HasKey ? CommandDashboards.NotExpired : "PENDING", null, DateOnly.FromDateTime(x.ExpiresAt!.Value.UtcDateTime), x.At, [], null)).ToArray(), found.Limited);
    }

    // The open state of the conflict screen: a recorded material conflict of the caller without a later answer to it.
    private async Task<CommandSectionDto> OfflineConflicts(CommandSectionDefinition d)
    {
        const string conflict = "MaterialConflict";
        var me = actor.Id; var found = new OfflineRows(ct);
        if (SyncConflictCenterEndpoints.CrewReadable(actor))
        {
            var own = db.OfflineOutcomes.AsNoTracking().Where(x => x.ActorId == me && all.Contains(x.VesselId));
            await found.Add(own.Select(x => x.VesselId), own.Where(x => x.Result == conflict && !own.Any(n => n.EnrollmentId == x.EnrollmentId && n.ParentCommandId == x.CommandId)).OrderBy(x => x.ReceivedAt).ThenBy(x => x.CommandId)
                .Select(x => new OfflineRow(SyncConflictCenterEndpoints.CrewSource, x.CommandId, x.VesselId, x.ReceivedAt, null, true)));
        }
        if (SyncConflictCenterEndpoints.TugReadable(actor))
        {
            var plans = db.TugOfflineOutcomes.AsNoTracking().Where(x => x.ActorId == me && all.Contains(x.VesselId));
            await found.Add(plans.Select(x => x.VesselId), plans.Where(x => x.Result == conflict && !plans.Any(n => n.EnrollmentId == x.EnrollmentId && n.ParentCommandId == x.CommandId)).OrderBy(x => x.ReceivedAt).ThenBy(x => x.CommandId)
                .Select(x => new OfflineRow(SyncConflictCenterEndpoints.TugSource, x.CommandId, x.VesselId, x.ReceivedAt, null, true)));
            var operations = db.TugOperationOfflineOutcomes.AsNoTracking().Where(x => x.ActorId == me && all.Contains(x.VesselId));
            await found.Add(operations.Select(x => x.VesselId), operations.Where(x => x.Result == conflict && !operations.Any(n => n.SnapshotId == x.SnapshotId && n.ParentCommandId == x.CommandId)).OrderBy(x => x.ReceivedAt).ThenBy(x => x.CommandId)
                .Select(x => new OfflineRow(SyncConflictCenterEndpoints.TugOperationsSource, x.CommandId, x.VesselId, x.ReceivedAt, null, true)));
        }
        var kinds = DailyOperationsPolicy.Kinds.Where(k => SyncConflictCenterEndpoints.DailyReadable(actor, k)).ToArray();
        if (kinds.Length > 0)
        {
            var own = db.DailyOfflineOutcomes.AsNoTracking().Where(x => x.ActorId == me && all.Contains(x.VesselId) && kinds.Contains(x.Kind));
            await found.Add(own.Select(x => x.VesselId), own.Where(x => x.Result == conflict && !own.Any(n => n.EnrollmentId == x.EnrollmentId && n.ParentCommandId == x.CommandId)).OrderBy(x => x.ReceivedAt).ThenBy(x => x.CommandId)
                .Select(x => new OfflineRow(SyncConflictCenterEndpoints.DailySource, x.CommandId, x.VesselId, x.ReceivedAt, null, true)));
        }
        if (SyncConflictCenterEndpoints.WorkOrderReadable(actor))
        {
            var own = db.WorkOrderOfflineOutcomes.AsNoTracking().Where(x => x.ActorId == me && all.Contains(x.VesselId));
            await found.Add(own.Select(x => x.VesselId), own.Where(x => x.Result == conflict && !own.Any(n => n.EnrollmentId == x.EnrollmentId && n.ParentCommandId == x.CommandId)).OrderBy(x => x.ReceivedAt).ThenBy(x => x.CommandId)
                .Select(x => new OfflineRow(SyncConflictCenterEndpoints.WorkOrderSource, x.CommandId, x.VesselId, x.ReceivedAt, null, true)));
        }
        if (SyncConflictCenterEndpoints.CertificateRenewalReadable(actor))
        {
            var own = db.CertificateRenewalOfflineOutcomes.AsNoTracking().Where(x => x.ActorId == me && all.Contains(x.VesselId));
            await found.Add(own.Select(x => x.VesselId), own.Where(x => x.Result == conflict && !own.Any(n => n.EnrollmentId == x.EnrollmentId && n.ParentCommandId == x.CommandId)).OrderBy(x => x.ReceivedAt).ThenBy(x => x.CommandId)
                .Select(x => new OfflineRow(SyncConflictCenterEndpoints.CertificateRenewalSource, x.CommandId, x.VesselId, x.ReceivedAt, null, true)));
        }
        if (found.Vessels.Count == 0) return Empty(d, CommandDashboards.NotCollected, "SOURCE_NOT_COLLECTED", all.Length);
        return InMemory(d, found.Vessels.Count, found.Vessels.Count, found.Rows.OrderBy(x => x.At).ThenBy(x => x.Id).Select(x => new CommandRow(d.Key, "OfflineConflict", x.Id, x.VesselId, null, x.Source, "OPEN",
            null, null, x.At, [], $"/app/offline-conflict-center?vessel={x.VesselId}")).ToArray(), found.Limited);
    }
}
