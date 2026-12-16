using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// Total is null unless the source was read. ReadVessels: vessels with at least one record in the owning module, so a
// total over a partly recorded fleet is never read as a complete one. Partial: some records could not be shown or read.
public sealed record CommandSectionDto(string Key, string Group, string Kind, string State, string? Reason, int ReadVessels, int ExpectedVessels,
    int? Total, bool Partial, CommandRow[] Rows)
{
    // Only for a list the company approved: how many of its entries have a usable record in the vessels of this screen.
    public CommandCoverageDto? Coverage { get; init; }
}
public sealed record CommandCoverageDto(int Covered, int Required, CompanyRuleRefDto Rule);

// SCREENS-COMMAND: every section reuses the owning module's read predicate, states and route. The caller has applied
// tenant and vessel scope and runs the reader inside one read-only snapshot.
internal sealed partial class CommandDashboardReader(HttpContext http, PoseidonDbContext db, TrustedActor actor, MetricVessel[] vessels, Guid? selected, DateTimeOffset now, CancellationToken ct)
{
    private const int MaxOwnDocuments = 500, MaxLogs = 200, MaxFactLength = 500;
    private sealed record TechnicalSource(PmsSection[] Sections, Dictionary<Guid, DateOnly?> Due, Dictionary<Guid, (string? Reference, string? Title)> Names);

    private readonly DateOnly today = DateOnly.FromDateTime(now.UtcDateTime);
    private readonly Guid[] all = vessels.Select(v => v.Id).ToArray();
    private readonly Guid[] tugs = vessels.Where(v => v.Kind == VesselKind.Tug).Select(v => v.Id).ToArray();
    // The vessel that owns a job may differ from the assigned tug. The selected vessel filters the tug; the job vessel only has to be visible.
    private readonly IQueryable<Guid> jobVessels = actor.Scope(db.Vessels.AsNoTracking()).Where(v => v.Kind == VesselKind.Tug).Select(v => v.Id);
    private readonly OperationalMetricReader metrics = new(db, actor, now, ct);
    private TechnicalSource? technical;
    private bool technicalFailed;
    // Rows that compete for the merged work queue; in-memory sections contribute all rows, not only the displayed ones.
    internal List<CommandRow> Candidates { get; } = [];

    internal static bool CanRead(TrustedActor a, string section) => a.CanRead && section switch
    {
        "documents_effective" or "documents_unpublished" => ControlledDocumentEndpoints.CanReadDocuments(a),
        "controls_without_evidence" or "evidence_to_review" or "evidence_verified" or "evidence_set" => DataTrustSignalSource.CanRead(a),
        "connector_records" => IntegrationDefinitionEndpoints.CanRead(a, IntegrationPolicy.Connector),
        "connector_events" or "connector_reviews" => IntegrationRunEndpoints.CanRead(a),
        "mapping_records" => IntegrationDefinitionEndpoints.CanRead(a, IntegrationPolicy.Mapping),
        "import_batches" => ImportEndpoints.CanRead(a),
        "reconciliations_open" or "reconciliations" => ImportReconciliationEndpoints.CanRead(a),
        "assurance_imports_pending" or "assurance_imports" or "assurance_mappings" or "assurance_inspections" => AssuranceAccess.Reader(a),
        "cyber_events" or "cyber_actions" => SafetyEventAccess.Reader(a),
        "cyber_assets" => CyberAccess.ReadsAssets(a),
        "cyber_company_assets" => CyberAssetEndpoints.ReadsCompany(a),
        "cyber_controls" or "cyber_controls_review" or "cyber_requirements" => CyberAccess.ReadsControls(a),
        "cyber_case" => CyberAccess.ReadsIncidents(a),
        "cyber_readiness" => CyberAccess.ReadsReadiness(a),
        "risk_decisions" => RiskAssessmentEndpoints.CanRead(a),
        "towage_decisions" => a.CanReadTug,
        "manning_decisions" => CrewComplianceEndpoints.ManningRead(a),
        "crew_terms" => a.Permissions.Contains("crew.read"),
        "rest_records" => CrewPlanningEndpoints.Has(a, "crew.work_rest.read"),
        "postponement_decisions" => MaintenancePostponementEndpoints.CanRead(a),
        "pilot_programs" or "pilot_issues_open" or "pilot_week_closes" or "pilot_decisions" or "pilot_measurements" => PilotProgramAccess.Read(a),
        "uat_findings_open" or "uat_runs_submitted" => PilotAccess.UatRead(a),
        "support_items_open" or "pilot_gate_decisions" => PilotAccess.GateRead(a),
        "offline_permissions" or "offline_conflicts" or "offline_receipts" => SyncConflictCenterEndpoints.CanOpen(a),
        "departure_decisions" => DepartureAuthorities.CanRead(a),
        "voyage" => VoyageEndpoints.Reads(a),
        "cargo_cases" or "cargo_packaged" or "cargo_bulk" => CargoCaseEndpoints.Reads(a),
        "cargo_response" => CargoCaseEndpoints.ReadsResponse(a),
        "handover" => WatchHandoverEndpoints.Reads(a),
        "arrival_assessment" => ArrivalAssessmentEndpoints.Reads(a),
        "tug_decisions" or "tug_assignments_pending" or "towage_plans_in_review" or "tug_jobs_open" => a.CanReadTug,
        "deck_log_reviews" or "deck_navigation" or "deck_handover_notes" or "environment_deck" => a.CanSeeShip && DailyOperationsEndpoints.CanRead(a, "Deck"),
        "engine_log_reviews" or "engine_handover_notes" or "environment_engine" => a.CanSeeShip && DailyOperationsEndpoints.CanRead(a, "Engine"),
        "noon_reports" => a.CanSeeShip && DailyOperationsEndpoints.CanRead(a, "Noon"),
        "port_sof_open" or "port_events" or "draught_records" => ShipOperationsEndpoints.CanRead(a, "Port"),
        "fuel_records" => ShipOperationsEndpoints.CanRead(a, "Fuel"),
        "downtime_open" => OperationalDowntimeEndpoints.CanRead(a),
        // The same rule as the vessel register and its regulatory profile: every reader of the vessel.
        "vessel_types" or "vessel_types_other" or "vessel_types_missing" => true,
        "critical_overdue_jobs" or "overdue_jobs" => MaintenanceCurrentReader.Permitted(a),
        "open_work_orders" => WorkOrderEndpoints.CanRead(a),
        "condition_alerts" => DefectEndpoints.CanRead(a),
        "critical_spare_gaps" => PmsCommandCenterEndpoints.CanRead(a) && CriticalSpareEndpoints.CanRead(a),
        "service_reports_submitted" => ServiceReportEndpoints.CanRead(a),
        "postponements_requested" => MaintenancePostponementEndpoints.CanRead(a),
        "risk_reviews" => RiskAssessmentEndpoints.CanRead(a),
        "required_certificates" or "certificates" or "certificate_register" or "survey_certificates" or "certificate_renewals_open" or "pre_survey_checklists" => CertificateReader.Read(a),
        _ when CertificateFamilies.Known(section) => CertificateReader.Read(a),
        "audit_packs" => AuditReadyEndpoints.CanRead(a),
        // Work of the safety team (triage, investigation, review); other readers see the open event list instead.
        "safety_events_triage" or "safety_investigations_review" => SafetyEventAccess.Team(a),
        "safety_events_open" or "safety_actions" or "own_actions" or "environmental_events" or "environmental_history" or
            "audit_findings_open" or "audit_findings_closed" or "audit_actions" => SafetyEventAccess.Reader(a),
        "own_reports" => SafetyEventAccess.Any(a),
        "own_documents" => ControlledDocumentEndpoints.CanReadDocuments(a) && a.HasWriteAttribution && a.Permissions.Contains(ControlledDocumentSecurityPolicy.AcknowledgePermission),
        "assurance_findings" => AssuranceAccess.Reader(a),
        "regulatory_reviews" => RegulatoryReviewAccess.CanRead(a),
        "approved_lessons" => SafetyCultureEndpoints.ReadsCards(a),
        "invitations_pending" or "invitation_deliveries_failed" or "invitation_deliveries" => MembershipEndpoints.ShowsUserAdministration(a),
        "parameter_decisions_pending" => ParameterEndpoints.Can(a, "config.read"),
        "notification_dispatch" => SystemHealthEndpoints.Permitted(a),
        "workflow_tasks" or "own_workflow_tasks" => WorkflowEndpoints.CanReadTasks(a),
        _ when ShipRecordKinds(section) != null => CanReadShipRecords(a, section),
        _ => false
    };

    // null: the caller may not read the section, or it does not exist for the selected vessel type. It is omitted.
    internal async Task<CommandSectionDto?> Read(string key)
    {
        var d = CommandDashboards.Section(key);
        if (!d.Configured) return Empty(d, CommandDashboards.NotConfigured, "SOURCE_NOT_CONFIGURED");
        if (!CanRead(actor, key)) return null;
        if (d.TugOnly && tugs.Length == 0) return null;
        if (key is "voyage" or "handover" or "arrival_assessment" or "cargo_cases" or "cargo_packaged" or "cargo_bulk" or "cargo_response" && Ships.Length == 0) return null;
        if (d.VesselBound) return selected is { } vessel ? await Technical(d, vessel) : Empty(d, CommandDashboards.NeedsVessel, "VESSEL_REQUIRED");
        return await (key switch
        {
            "departure_decisions" => Departures(d),
            "voyage" => VoyageRecords(d),
            "cargo_cases" or "cargo_packaged" or "cargo_bulk" or "cargo_response" => CargoCases(d),
            "handover" => Handovers(d),
            "arrival_assessment" => ArrivalAssessments(d),
            "tug_decisions" => TugDecisions(d),
            "tug_assignments_pending" => TugAssignments(d),
            "towage_plans_in_review" => TowagePlans(d),
            "tug_jobs_open" => TugJobs(d),
            "deck_log_reviews" => DailyReviews(d, "Deck", "deck-daily-log"),
            "engine_log_reviews" => DailyReviews(d, "Engine", "engine-daily-log"),
            "port_sof_open" => PortActivities(d),
            "noon_reports" => DailyLogs(d, "Noon", "noon-report", ["position_lat", "position_lon", "activity", "eta", "distance_to_go_nm", "avg_speed_kn", "weather_summary"]),
            "deck_navigation" => DailyLogs(d, "Deck", "deck-daily-log", ["position", "heading", "speed", "weather", "visibility", "nav_status"]),
            "deck_handover_notes" => DailyLogs(d, "Deck", "deck-daily-log", ["handover_note"]),
            "engine_handover_notes" => DailyLogs(d, "Engine", "engine-daily-log", ["handover_note"]),
            "environment_engine" => DailyLogs(d, "Engine", "engine-daily-log", ["environmental_control", "bilge_sludge_status", "bunkering_activity"]),
            "environment_deck" => DailyLogs(d, "Deck", "deck-daily-log", ["ballast_activity"]),
            "port_events" => ShipRecords(d, "Port", "port-activity-sof", ["activity_type", "terminal", "event_start", "event_end", "cargo_operation", "delay_reason"]),
            "fuel_records" => ShipRecords(d, "Fuel", "fuel-bunker-log", ["record_type", "fuel_type", "bdn_no", "quantity_received_mt", "quantity_consumed_mt", "rob_after_mt"]),
            "downtime_open" => Downtimes(d),
            "environmental_events" => SafetyEvents(d, metrics.VisibleEvents(all).Where(e => e.State != SafetyEventPolicy.Closed && e.Category == "ENVIRONMENTAL")),
            "documents_effective" => Documents(d, effective: true),
            "documents_unpublished" => Documents(d, effective: false),
            "controls_without_evidence" or "evidence_to_review" or "evidence_verified" => Evidence(d),
            "reconciliations_open" => Reconciliations(d),
            "reconciliations" => ReconciliationHistory(d),
            "assurance_imports_pending" => AssuranceImports(d),
            "assurance_imports" => AssuranceImportHistory(d),
            "connector_records" => Definitions(d, IntegrationPolicy.Connector, "/app/connector-catalog"),
            "connector_events" or "connector_reviews" => ConnectorRuns(d, key == "connector_reviews"),
            "mapping_records" => Definitions(d, IntegrationPolicy.Mapping, "/app/integration-mapping"),
            "import_batches" => ImportBatches(d),
            "offline_receipts" => OfflineReceipts(d),
            "invitation_deliveries" => DeliveryHistory(d),
            "assurance_mappings" => AssuranceMappings(d),
            "assurance_inspections" => Inspections(d),
            "cyber_events" => CyberEvents(d),
            "cyber_actions" => CyberActions(d),
            "cyber_assets" => CyberAssets(d, company: false),
            "cyber_company_assets" => CyberAssets(d, company: true),
            "cyber_controls" => CyberControls(d, review: false),
            "cyber_controls_review" => CyberControls(d, review: true),
            "cyber_case" => CyberCases(d),
            "cyber_readiness" => CyberReadiness(d),
            "cyber_requirements" => CyberRequirements(d),
            "required_certificates" => RequiredCertificates(d),
            "evidence_set" => RequiredEvidence(d),
            "risk_decisions" => RiskDecisions(d),
            "towage_decisions" => TowageDecisions(d),
            "manning_decisions" => ManningDecisions(d),
            "crew_terms" => CrewTerms(d),
            _ when ShipRecordKinds(key) != null => ShipRecords(d),
            "rest_records" => RestRecords(d),
            "postponement_decisions" => PostponementDecisions(d),
            "pilot_programs" => PilotPrograms(d),
            "pilot_issues_open" => PilotIssues(d),
            "pilot_week_closes" => PilotWeekCloses(d),
            "pilot_decisions" => PilotDecisions(d),
            "pilot_measurements" => PilotMeasurements(d),
            "uat_findings_open" => UatFindings(d),
            "uat_runs_submitted" => UatRuns(d),
            "support_items_open" => SupportItems(d),
            "pilot_gate_decisions" => PilotGateDecisions(d),
            "offline_permissions" => OfflinePermissions(d),
            "offline_conflicts" => OfflineConflicts(d),
            "service_reports_submitted" => ServiceReports(d),
            "postponements_requested" => Postponements(d),
            "risk_reviews" => RiskReviews(d),
            "certificates" => Certificates(d),
            "certificate_register" => CertificateList(d, _ => true),
            "survey_certificates" => CertificateList(d, c => c.SurveyWindowStart != null || c.SurveyWindowEnd != null),
            _ when CertificateFamilies.Known(key) => CertificateList(d, c => CertificateFamilies.Matches(key, c.DocumentName, c.RegulatoryBasis, c.Metadata.Declaration.CertificateTypeReference)),
            "certificate_renewals_open" => Renewals(d),
            "pre_survey_checklists" => Checklists(d),
            "audit_packs" => AuditPacks(d),
            "audit_findings_open" => SafetyEvents(d, metrics.VisibleEvents(all).Where(e => e.State != SafetyEventPolicy.Closed && e.Category == "AUDIT_FINDING")),
            "audit_findings_closed" => SafetyEvents(d, metrics.VisibleEvents(all).Where(e => e.State == SafetyEventPolicy.Closed && e.Category == "AUDIT_FINDING"), latestFirst: true),
            "audit_actions" => Actions(d, null, "AUDIT_FINDING"),
            "environmental_history" => SafetyEvents(d, metrics.VisibleEvents(all).Where(e => e.Category == "ENVIRONMENTAL"), latestFirst: true),
            "draught_records" => ShipRecords(d, "Port", "port-activity-sof", ["draught_fwd", "draught_aft", "terminal", "activity_type", "event_start"]),
            "safety_events_triage" => SafetyEvents(d, metrics.VisibleEvents(all).Where(e => e.State == SafetyEventPolicy.Submitted)),
            "safety_events_open" => SafetyEvents(d, metrics.VisibleEvents(all).Where(e => e.State != SafetyEventPolicy.Closed)),
            "safety_investigations_review" => Investigations(d),
            "safety_actions" => Actions(d, null),
            "own_actions" => Actions(d, actor.Id),
            "own_reports" => OwnReports(d),
            "own_documents" => OwnDocuments(d),
            "approved_lessons" => Lessons(d),
            "assurance_findings" => Findings(d),
            "regulatory_reviews" => RegulatoryReviews(d),
            "invitations_pending" => Invitations(d),
            "invitation_deliveries_failed" => Deliveries(d),
            "parameter_decisions_pending" => Parameters(d),
            "notification_dispatch" => Dispatch(d),
            "workflow_tasks" or "own_workflow_tasks" => WorkflowTasks(d, key == "own_workflow_tasks"),
            _ => throw new ArgumentOutOfRangeException(nameof(key))
        });
    }

    // The approved list of the company and what it is compared with. Only entries without a usable record are rows.
    private CommandSectionDto Covered(CommandSectionDefinition d, CompanyRule rule, int read, CommandRow?[] entries, bool partial) =>
        InMemory(d, read, all.Length, [.. entries.OfType<CommandRow>()], partial) with { Coverage = entries.Length == 0 ? null : new(entries.Count(e => e == null), entries.Length, CompanyRuleEndpoints.Ref(rule)!) };
    internal static CommandSectionDto Empty(CommandSectionDefinition d, string state, string reason, int expected = 0) =>
        new(d.Key, d.Group, d.Kind, state, reason, 0, expected, null, false, []);
    private static string Short(Guid id) => id.ToString("N")[..8];
    private static string SafetyHref(Guid vessel, Guid id) => $"/app/safety-events?vessel={vessel}&event={id}";

    // recorded: one value per owning record (its vessel, or its id for tenant records). No record at all is NOT_COLLECTED,
    // never zero. matching is ordered like the merged queue, so its first page holds the section's queue candidates.
    private async Task<CommandSectionDto> Rows<T>(CommandSectionDefinition d, Guid[] expected, IQueryable<Guid> recorded, IQueryable<T> matching, Func<T, CommandRow> map)
    {
        var read = await recorded.Distinct().CountAsync(ct);
        if (read == 0) return Empty(d, CommandDashboards.NotCollected, "SOURCE_NOT_COLLECTED", expected.Length);
        var total = await matching.CountAsync(ct);
        var rows = (await matching.Take(CommandDashboards.MaxRows).ToArrayAsync(ct)).Select(map).ToArray();
        Candidates.AddRange(rows);
        return new(d.Key, d.Group, d.Kind, CommandDashboards.Available, null, expected.Length == 0 ? 0 : read, expected.Length, total, false, rows);
    }
    private CommandSectionDto InMemory(CommandSectionDefinition d, int read, int expected, CommandRow[] rows, bool partial)
    {
        Candidates.AddRange(rows);
        return new(d.Key, d.Group, d.Kind, CommandDashboards.Available, null, read, expected, rows.Length, partial, rows.Take(CommandDashboards.MaxRows).ToArray());
    }

    // One vessel: its latest records. Several vessels: only the latest record of each, so one vessel cannot hide another.
    private Task<CommandSectionDto> Departures(CommandSectionDefinition d)
    {
        var rows = db.DepartureDecisions.AsNoTracking().Where(x => all.Contains(x.VesselId));
        var shown = selected != null ? rows : rows.Where(x => !db.DepartureDecisions.Any(n => n.VesselId == x.VesselId && n.RecordedAt > x.RecordedAt));
        return Rows(d, all, rows.Select(x => x.VesselId), shown.OrderByDescending(x => x.RecordedAt).ThenBy(x => x.Id)
                .Select(x => new { x.Id, x.VesselId, x.Decision, x.WindowFrom, x.WindowTo, x.RecordedAt }),
            x => {
                string from = StandardReports.Date(x.WindowFrom), to = StandardReports.Date(x.WindowTo);
                return new(d.Key, "DepartureDecision", x.Id, x.VesselId, $"{from} - {to}", null, x.Decision, null, null, x.RecordedAt,
                    [CommandDashboards.DecisionReason(x.WindowTo, today)], $"/app/departure-signoff/{x.VesselId}?from={from}&to={to}");
            });
    }

    private Guid[] Ships => vessels.Where(v => v.Kind == VesselKind.Ship).Select(v => v.Id).ToArray();
    private static CommandRowFact[] Times(params (string Key, DateTimeOffset? At)[] times) =>
        times.Where(t => t.At != null).Select(t => new CommandRowFact(t.Key, t.At!.Value.UtcDateTime.ToString("yyyy-MM-dd HH:mm'Z'", System.Globalization.CultureInfo.InvariantCulture))).ToArray();

    // The declared plan and the declared times of a voyage. The phase is never a live position.
    private Task<CommandSectionDto> VoyageRecords(CommandSectionDefinition d)
    {
        var ships = Ships; var rows = db.Voyages.AsNoTracking().Where(v => ships.Contains(v.VesselId));
        return Rows(d, ships, rows.Select(v => v.VesselId), rows.OrderByDescending(v => v.SavedAt).ThenBy(v => v.Id), v => new(d.Key, "Voyage", v.Id, v.VesselId, v.Code,
            v.FromPort == null && v.ToPort == null ? null : $"{v.FromPort ?? "?"} - {v.ToPort ?? "?"}", v.State, null, null, v.SavedAt, ["PHASE_" + VoyageEndpoints.Phase(v)], $"/app/voyage-live?vessel={v.VesselId}") {
                Facts = Times(("planned_departure", v.PlannedDepartureAt), ("planned_arrival", v.PlannedArrivalAt), ("actual_departure", v.ActualDepartureAt), ("actual_arrival", v.ActualArrivalAt)) });
    }
    // Files as recorded. The editorial state is shown, never a result: that one is read with the file itself.
    private Task<CommandSectionDto> CargoCases(CommandSectionDefinition d)
    {
        var ships = Ships; var rows = db.CargoCases.AsNoTracking().Where(c => ships.Contains(c.VesselId));
        var shown = d.Key switch {
            "cargo_packaged" => rows.Where(c => c.Form == CargoCasePolicy.Packaged || c.Form == CargoCasePolicy.Unknown),
            "cargo_bulk" => rows.Where(c => c.Form == CargoCasePolicy.SolidBulk || c.Form == CargoCasePolicy.Unknown),
            "cargo_response" => rows.Where(c => c.State != CargoCasePolicy.Closed && c.State != CargoCasePolicy.Retracted),
            _ => rows
        };
        return Rows(d, ships, rows.Select(c => c.VesselId), shown.OrderByDescending(c => c.SavedAt).ThenBy(c => c.Id).Select(c => new { c.Id, c.VesselId, c.Code, c.Name, c.State, c.SavedAt }),
            c => new(d.Key, "CargoCase", c.Id, c.VesselId, c.Code, c.Name, c.State, null, null, c.SavedAt, [], $"/app/{d.ListKey}?vessel={c.VesselId}"));
    }
    private Task<CommandSectionDto> Handovers(CommandSectionDefinition d)
    {
        var ships = Ships; var rows = db.WatchHandovers.AsNoTracking().Kept(db).Where(w => ships.Contains(w.VesselId));
        return Rows(d, ships, rows.Select(w => w.VesselId), rows.OrderByDescending(w => w.SavedAt).ThenBy(w => w.Id), w => new(d.Key, "WatchHandover", w.Id, w.VesselId, null, w.Department, w.State, null, null, w.SavedAt, [],
            $"/app/watch-handover?vessel={w.VesselId}") { Facts = Times(("watch_start", w.WatchStart), ("watch_end", w.WatchEnd)) });
    }
    // Only the latest assessment of each voyage; a later change of the voyage makes it outdated. Departure decisions are not part of it.
    private Task<CommandSectionDto> ArrivalAssessments(CommandSectionDefinition d)
    {
        var ships = Ships; var rows = db.ArrivalAssessments.AsNoTracking().Where(a => ships.Contains(a.VesselId));
        var latest = from a in rows.Where(a => !db.ArrivalAssessments.Any(n => n.VoyageId == a.VoyageId && n.Sequence > a.Sequence))
                     join v in db.Voyages.AsNoTracking() on new { a.TenantId, Id = a.VoyageId } equals new { v.TenantId, v.Id }
                     orderby a.RecordedAt descending, a.Id
                     select new { a.Id, a.VesselId, v.Code, a.State, a.Mode, a.RecordedAt, Outdated = v.Revision != a.VoyageRevision };
        return Rows(d, ships, rows.Select(a => a.VesselId), latest, a => new(d.Key, "ArrivalAssessment", a.Id, a.VesselId, a.Code, null, a.State, null, null, a.RecordedAt,
            a.Outdated ? ["MODE_" + a.Mode, CommandDashboards.AssessmentOutdated] : ["MODE_" + a.Mode], $"/app/arrival-readiness?vessel={a.VesselId}"));
    }

    private Task<CommandSectionDto> TugDecisions(CommandSectionDefinition d)
    {
        var rows = db.TugReadinessDecisions.AsNoTracking().Where(x => jobVessels.Contains(x.VesselId) && tugs.Contains(x.TugId));
        return Rows(d, tugs, rows.Select(x => x.TugId), rows.OrderByDescending(x => x.RecordedAt).ThenBy(x => x.Id)
                .Select(x => new { x.Id, x.VesselId, x.TugId, x.AssignmentId, x.Decision, x.RecordedAt }),
            x => new(d.Key, "TugReadinessDecision", x.Id, x.TugId, null, null, x.Decision, null, null, x.RecordedAt, [CommandDashboards.CurrentUseNotChecked],
                $"/app/tug-readiness?vessel={x.VesselId}&assignment={x.AssignmentId}"));
    }

    private Task<CommandSectionDto> TugAssignments(CommandSectionDefinition d)
    {
        var rows = db.TugAssignmentProposals.AsNoTracking().Where(p => jobVessels.Contains(p.VesselId) && tugs.Contains(p.TugId));
        return Rows(d, tugs, rows.Select(p => p.TugId), rows.Where(p => p.State == TugAssignmentWorkflow.Proposed && p.MasterAck == TugAssignmentWorkflow.Pending)
                .Join(db.TugJobs.AsNoTracking(), p => new { p.VesselId, Id = p.JobId }, j => new { j.VesselId, j.Id }, (p, j) => new { p.Id, p.VesselId, p.TugId, p.JobId, p.PlannedStart, j.JobNumber })
                .OrderBy(x => x.PlannedStart).ThenBy(x => x.Id),
            x => new(d.Key, "TugAssignment", x.Id, x.TugId, x.JobNumber, null, "PENDING", null, null, x.PlannedStart, [], $"/app/tug-assignment?vessel={x.VesselId}&job={x.JobId}"));
    }

    private Task<CommandSectionDto> TowagePlans(CommandSectionDefinition d)
    {
        var rows = db.TowagePlans.AsNoTracking().Where(p => tugs.Contains(p.VesselId));
        return Rows(d, tugs, rows.Select(p => p.VesselId), rows.Where(p => p.State == TowagePlanPolicy.InReview)
                .Join(db.TugJobs.AsNoTracking(), p => new { p.VesselId, Id = p.JobId }, j => new { j.VesselId, j.Id }, (p, j) => new { p.Id, p.VesselId, p.JobId, p.State, p.SavedAt, j.JobNumber })
                .OrderBy(x => x.SavedAt).ThenBy(x => x.Id),
            x => new(d.Key, "TowagePlan", x.Id, x.VesselId, x.JobNumber, null, x.State, null, null, x.SavedAt, [], $"/app/towage-plan?vessel={x.VesselId}&job={x.JobId}"));
    }

    private Task<CommandSectionDto> TugJobs(CommandSectionDefinition d) =>
        Rows(d, tugs, db.TugJobs.AsNoTracking().Where(j => tugs.Contains(j.VesselId)).Select(j => j.VesselId),
            metrics.OpenTugJobs(tugs).OrderBy(j => j.RequestedStart).ThenBy(j => j.Id).Select(j => new { j.Id, j.VesselId, j.JobNumber, j.RequestedStart }),
            j => new(d.Key, "TugJob", j.Id, j.VesselId, j.JobNumber, null, "OPEN", null, null, j.RequestedStart,
                j.RequestedStart == null ? [CommandDashboards.DateNotRecorded] : [], $"/app/tug-job-detail/{j.Id}?vessel={j.VesselId}"));

    // The current revision has no review event. Whether the caller may review it is decided on the owning screen.
    private Task<CommandSectionDto> DailyReviews(CommandSectionDefinition d, string kind, string route)
    {
        var logs = db.DailyOperations.AsNoTracking().Kept(db).Where(o => all.Contains(o.VesselId) && o.Kind == kind);
        return Rows(d, all, logs.Select(o => o.VesselId),
            logs.Where(o => !db.DailyReviewEvents.Any(e => e.VesselId == o.VesselId && e.Kind == o.Kind && e.RecordId == o.Id && e.RecordRevision == o.Revision))
                .OrderBy(o => o.SavedAt).ThenBy(o => o.Id).Select(o => new { o.Id, o.VesselId, o.SavedAt }),
            o => new(d.Key, kind + "DailyLog", o.Id, o.VesselId, null, null, "REVIEW_NOT_RECORDED", null, null, o.SavedAt, [], $"/app/{route}/{o.VesselId}?id={o.Id}"));
    }

    private Task<CommandSectionDto> PortActivities(CommandSectionDefinition d)
    {
        var rows = db.ShipOperations.AsNoTracking().Kept(db).Where(o => all.Contains(o.VesselId) && o.Kind == "Port");
        return Rows(d, all, rows.Select(o => o.VesselId), rows.Where(o => o.SofState == null || o.SofState != ShipOperationsLifecycle.SofFinal)
                .OrderBy(o => o.SavedAt).ThenBy(o => o.Id).Select(o => new { o.Id, o.VesselId, o.SofState, o.SavedAt }),
            o => new(d.Key, "PortActivity", o.Id, o.VesselId, null, null, o.SofState ?? ShipOperationsLifecycle.SofDraft, null, null, o.SavedAt, [], $"/app/port-activity-sof/{o.VesselId}?id={o.Id}"));
    }

    // Declared log values, latest save first. One vessel: logs that hold at least one of the fields. Several vessels: only
    // the latest log of each, so a vessel without the fields in its latest log has no row. Nothing here is a live value.
    private async Task<CommandSectionDto> DailyLogs(CommandSectionDefinition d, string kind, string route, string[] keys)
    {
        var logs = db.DailyOperations.AsNoTracking().Kept(db).Where(o => all.Contains(o.VesselId) && o.Kind == kind);
        var read = await logs.Select(o => o.VesselId).Distinct().CountAsync(ct);
        if (read == 0) return Empty(d, CommandDashboards.NotCollected, "SOURCE_NOT_COLLECTED", all.Length);
        var latest = selected != null ? logs : logs.Where(o => !logs.Any(n => n.VesselId == o.VesselId && n.Kind == o.Kind && n.SavedAt > o.SavedAt));
        var source = await latest.OrderByDescending(o => o.SavedAt).ThenBy(o => o.Id).Take(MaxLogs + 1).Select(o => new { o.Id, o.VesselId, o.FieldsJson, o.SavedAt }).ToArrayAsync(ct);
        var rows = new List<CommandRow>();
        foreach (var o in source.Take(MaxLogs))
        {
            SortedDictionary<string, DailyValue>? fields = null;
            try { fields = DailyOperationsPolicy.ReadFields(kind, o.VesselId, o.FieldsJson); }
            catch (JsonException) { }
            string? Value(string key) => fields?.GetValueOrDefault(key) is { State: "Known" } value ? value.Value : null;
            var (facts, reasons) = Facts(fields != null, Value, keys);
            if (fields != null && facts.Length == 0) continue;
            var reference = string.Join(" ", new[] { Value(kind == "Noon" ? "report_date" : "log_date"), Value(kind == "Noon" ? "report_time_utc" : "watch_period") }.Where(x => !string.IsNullOrWhiteSpace(x)));
            rows.Add(new(d.Key, kind + "DailyLog", o.Id, o.VesselId, reference.Length == 0 ? null : reference, null, CommandDashboards.Declared, null, null, o.SavedAt, reasons,
                $"/app/{route}/{o.VesselId}?id={o.Id}") { Facts = facts });
        }
        return InMemory(d, read, all.Length, [.. rows], partial: source.Length > MaxLogs);
    }

    // A value is shown as recorded. A long text is cut and says so; the complete text stays on the owning record.
    private static (CommandRowFact[] Facts, string[] Reasons) Facts(bool readable, Func<string, string?> value, string[] keys)
    {
        if (!readable) return ([], [CommandDashboards.FieldsUnreadable]);
        var known = keys.Select(k => (Key: k, Value: value(k)?.Trim())).Where(x => !string.IsNullOrEmpty(x.Value)).ToArray();
        string[] reasons = known.Any(x => x.Value!.Length > MaxFactLength) ? [CommandDashboards.TextShortened] : [];
        return (known.Select(x => new CommandRowFact(x.Key, x.Value!.Length > MaxFactLength ? x.Value[..MaxFactLength] : x.Value)).ToArray(),
            reasons);
    }

    private Task<CommandSectionDto> ShipRecords(CommandSectionDefinition d, string kind, string route, string[] keys)
    {
        var rows = db.ShipOperations.AsNoTracking().Kept(db).Where(o => all.Contains(o.VesselId) && o.Kind == kind);
        var shown = selected != null ? rows : rows.Where(o => !rows.Any(n => n.VesselId == o.VesselId && n.Kind == o.Kind && (n.OccurredAt ?? n.SavedAt) > (o.OccurredAt ?? o.SavedAt)));
        return Rows(d, all, rows.Select(o => o.VesselId), shown.OrderByDescending(o => o.OccurredAt ?? o.SavedAt).ThenBy(o => o.Id)
                .Select(o => new { o.Id, o.VesselId, o.SofState, o.FieldsJson, At = o.OccurredAt ?? o.SavedAt }),
            o => {
                SortedDictionary<string, ShipOpsFact>? fields = null;
                try { fields = ShipOperationsPolicy.ReadFields(kind, o.VesselId, o.FieldsJson, o.SofState); }
                catch (InvalidDataException) { }
                var (facts, reasons) = Facts(fields != null, key => fields?.GetValueOrDefault(key) is { State: "Known" } value ? value.Value : null, keys);
                return new(d.Key, kind == "Port" ? "PortActivity" : "FuelRecord", o.Id, o.VesselId, null, null, kind == "Port" ? o.SofState ?? ShipOperationsLifecycle.SofDraft : CommandDashboards.Declared,
                    null, null, o.At, reasons, $"/app/{route}/{o.VesselId}?id={o.Id}") { Facts = facts };
            });
    }

    private Task<CommandSectionDto> Downtimes(CommandSectionDefinition d)
    {
        var rows = db.Downtimes.AsNoTracking().Kept(db).Where(x => all.Contains(x.VesselId));
        return Rows(d, all, rows.Select(x => x.VesselId), rows.Where(x => x.ClosureState == null || x.ClosureState != ShipOperationsLifecycle.Closed)
                .OrderBy(x => x.StartedAt ?? x.SavedAt).ThenBy(x => x.Id).Select(x => new { x.Id, x.VesselId, x.ClosureState, x.FieldsJson, At = x.StartedAt ?? x.SavedAt }),
            x => {
                SortedDictionary<string, DowntimeFact>? fields = null;
                try { fields = DowntimePolicy.ReadFields(x.VesselId, x.FieldsJson); }
                catch (InvalidDataException) { }
                var (facts, reasons) = Facts(fields != null, key => fields?.GetValueOrDefault(key) is { State: "Known" } value ? value.Value : null, ["downtime_type", "start_at", "end_at", "cause", "operational_impact"]);
                return new(d.Key, "Downtime", x.Id, x.VesselId, null, null, ShipOperationsLifecycle.State(x.ClosureState), null, null, x.At, reasons, $"/app/operational-downtime/{x.VesselId}?id={x.Id}") { Facts = facts };
            });
    }

    private Task<CommandSectionDto> ServiceReports(CommandSectionDefinition d)
    {
        var rows = db.ServiceReports.AsNoTracking().Where(r => all.Contains(r.VesselId));
        return Rows(d, all, rows.Select(r => r.VesselId), rows.Where(r => r.State == ServiceReportPolicy.Submitted).OrderBy(r => r.SavedAt).ThenBy(r => r.Id)
                .Select(r => new { r.Id, r.VesselId, r.ReportNo, r.State, r.SavedAt }),
            r => new(d.Key, "ServiceReport", r.Id, r.VesselId, r.ReportNo, null, r.State, null, null, r.SavedAt, [], $"/app/service-engineer-report/{r.VesselId}?id={r.Id}"));
    }

    private Task<CommandSectionDto> Postponements(CommandSectionDefinition d) =>
        Rows(d, all, db.MaintenancePlans.AsNoTracking().Where(p => all.Contains(p.VesselId)).Select(p => p.VesselId),
            db.MaintenancePostponements.AsNoTracking().Where(p => all.Contains(p.VesselId) && p.State == MaintenancePostponementPolicy.Requested)
                .Join(db.Assets.AsNoTracking(), p => new { p.VesselId, Id = p.AssetId }, a => new { a.VesselId, a.Id },
                    (p, a) => new { p.Id, p.VesselId, p.PlanId, p.State, p.OriginalDue, p.RequestedAt, a.Code, a.Name })
                .OrderBy(p => p.OriginalDue).ThenBy(p => p.RequestedAt).ThenBy(p => p.Id),
            p => new(d.Key, "MaintenancePostponement", p.Id, p.VesselId, p.Code, p.Name, p.State, null, p.OriginalDue, p.RequestedAt,
                CommandDashboards.DueReasons(p.OriginalDue, today), $"/app/maintenance-plan/{p.VesselId}?id={p.PlanId}"));

    private Task<CommandSectionDto> RiskReviews(CommandSectionDefinition d)
    {
        var rows = db.RiskAssessments.AsNoTracking().Where(r => all.Contains(r.VesselId));
        return Rows(d, all, rows.Select(r => r.VesselId), rows.Where(r => r.State == RiskPolicy.InReview).OrderBy(r => r.SavedAt).ThenBy(r => r.Id)
                .Select(r => new { r.Id, r.VesselId, r.AssessmentNo, r.State, r.SavedAt, r.ContentJson }),
            r => new(d.Key, "RiskAssessment", r.Id, r.VesselId, r.AssessmentNo, RiskTitle(r.ContentJson), r.State, null, null, r.SavedAt, [], $"/app/risk-assessment/{r.VesselId}?id={r.Id}"));
    }
    private static string? RiskTitle(string json)
    {
        try { return JsonSerializer.Deserialize<RiskAssessmentContent>(json, RiskCommands.Json)?.Title; }
        catch (JsonException) { return null; }
    }

    private Task<CommandSectionDto> SafetyEvents(CommandSectionDefinition d, IQueryable<SafetyEvent> matching, bool latestFirst = false) =>
        Rows(d, all, metrics.VisibleEvents(all).Select(e => e.VesselId), (latestFirst ? matching.OrderByDescending(e => e.SubmittedAt) : matching.OrderBy(e => e.SubmittedAt)).ThenBy(e => e.Id)
                .Select(e => new { e.Id, e.VesselId, e.EventNo, e.Category, e.State, e.Severity, e.SubmittedAt }),
            e => new(d.Key, "SafetyEvent", e.Id, e.VesselId, e.EventNo, e.Category, e.State, e.Severity, null, e.SubmittedAt, [], SafetyHref(e.VesselId, e.Id)));

    private Task<CommandSectionDto> Investigations(CommandSectionDefinition d)
    {
        var events = metrics.VisibleEvents(all);
        return Rows(d, all, events.Select(e => e.VesselId), db.SafetyInvestigations.AsNoTracking().Where(i => i.State == "SUBMITTED")
                .Join(events, i => new { i.VesselId, Id = i.EventId }, e => new { e.VesselId, e.Id }, (i, e) => new { e.Id, e.VesselId, e.EventNo, e.Severity, i.State, i.SavedAt })
                .OrderBy(x => x.SavedAt).ThenBy(x => x.Id),
            x => new(d.Key, "SafetyInvestigation", x.Id, x.VesselId, x.EventNo, null, x.State, x.Severity, null, x.SavedAt, [], SafetyHref(x.VesselId, x.Id)));
    }

    private Task<CommandSectionDto> Actions(CommandSectionDefinition d, Guid? owner, string? category = null)
    {
        var events = metrics.VisibleEvents(all);
        return Rows(d, all, events.Select(e => e.VesselId), db.SafetyActions.AsNoTracking().Where(a => a.State == "OPEN" && (owner == null || a.OwnerId == owner))
                .Join(category == null ? events : events.Where(e => e.Category == category), a => new { a.VesselId, Id = a.EventId }, e => new { e.VesselId, e.Id }, (a, e) => new { a.Id, a.VesselId, a.EventId, e.EventNo, a.Title, a.State, a.DueDate, a.CreatedAt })
                .OrderBy(x => x.DueDate).ThenBy(x => x.CreatedAt).ThenBy(x => x.Id),
            x => new(d.Key, "SafetyAction", x.Id, x.VesselId, x.EventNo, x.Title, x.State, null, x.DueDate, x.CreatedAt, CommandDashboards.DueReasons(x.DueDate, today), SafetyHref(x.VesselId, x.EventId)));
    }

    // NAMED reports of the caller only. The confidential reporter binding is never used to build a list.
    private Task<CommandSectionDto> OwnReports(CommandSectionDefinition d)
    {
        var rows = db.SafetyEvents.AsNoTracking().Where(e => all.Contains(e.VesselId) && e.ReportedBy == actor.Id);
        return Rows(d, all, rows.Select(e => e.VesselId), rows.Where(e => e.State == SafetyEventPolicy.Draft || e.State == SafetyEventPolicy.Returned)
                .OrderBy(e => e.SavedAt).ThenBy(e => e.Id).Select(e => new { e.Id, e.VesselId, e.EventNo, e.Category, e.State, e.SavedAt }),
            e => new(d.Key, "SafetyEvent", e.Id, e.VesselId, e.EventNo, e.Category, e.State, null, null, e.SavedAt, [], SafetyHref(e.VesselId, e.Id)));
    }

    private Task<CommandSectionDto> Findings(CommandSectionDefinition d)
    {
        var inspections = db.AssuranceInspections.AsNoTracking().Where(i => all.Contains(i.VesselId));
        return Rows(d, all, inspections.Select(i => i.VesselId), db.AssuranceFindings.AsNoTracking().Where(f => f.State == "OPEN")
                .Join(inspections, f => new { f.VesselId, Id = f.InspectionId }, i => new { i.VesselId, i.Id }, (f, i) => new { f.Id, f.VesselId, f.InspectionId, f.QuestionRef, f.State, f.CreatedAt, i.ReferenceNo })
                .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id),
            x => new(d.Key, "AssuranceFinding", x.Id, x.VesselId, x.ReferenceNo, x.QuestionRef, x.State, null, null, x.CreatedAt, [], $"/app/industry-assurance?vessel={x.VesselId}&inspection={x.InspectionId}"));
    }

    private Task<CommandSectionDto> RegulatoryReviews(CommandSectionDefinition d)
    {
        var rows = db.RegulatoryReviewCampaigns.AsNoTracking().Where(c => all.Contains(c.VesselId));
        return Rows(d, all, rows.Select(c => c.VesselId), rows.Where(c => c.State == RegulatoryReviewPolicy.Open || c.State == RegulatoryReviewPolicy.InReview)
                .OrderBy(c => c.CreatedAt).ThenBy(c => c.Id).Select(c => new { c.Id, c.VesselId, c.Scope, c.State, c.CreatedAt }),
            c => new(d.Key, "RegulatoryReview", c.Id, c.VesselId, c.Scope, null, c.State, null, null, c.CreatedAt, [], $"/app/regulatory-review/{c.VesselId}?scope={c.Scope}"));
    }

    // Certificates that are not plainly VALID by their declared dates. An undated certificate stays visible.
    private async Task<CommandSectionDto> Certificates(CommandSectionDefinition d)
    {
        var source = await metrics.CertificateRows(all);
        if (source.Count == 0) return Empty(d, CommandDashboards.NotCollected, "SOURCE_NOT_COLLECTED", all.Length);
        var readable = source.Values.OfType<VesselCertificateRows>().ToArray();
        if (readable.Length == 0) return Empty(d, CommandDashboards.Unavailable, "SOURCE_UNREADABLE", all.Length);
        if (readable.All(r => r.Hidden && r.Rows.Length == 0)) return Empty(d, CommandDashboards.Unavailable, "SOURCE_WITHHELD", all.Length);
        var rows = readable.SelectMany(r => r.Rows).Where(r => r.Calendar.State != "VALID").Select(r => {
                var content = CertificateReader.Content(r.Revision);
                var expiry = content.Metadata.Declaration.ExpiryDate;
                return new CommandRow(d.Key, "Certificate", r.Revision.CertificateId, r.Revision.VesselId, null, content.DocumentName ?? content.Metadata.Declaration.CertificateTypeReference,
                    r.Calendar.State, null, expiry, r.Revision.SavedAt, expiry == null ? [CommandDashboards.DateNotRecorded] : CommandDashboards.DueReasons(expiry, today),
                    $"/app/certificate-command-center/{r.Revision.VesselId}?id={r.Revision.CertificateId}");
            }).OrderBy(r => r.DueDate ?? DateOnly.MaxValue).ThenBy(r => r.At).ThenBy(r => r.SourceId).ToArray();
        return InMemory(d, readable.Length, all.Length, rows, readable.Length < source.Count || readable.Any(r => r.Hidden));
    }

    // EFFECTIVE documents the caller may open and has not acknowledged for the current revision. The product holds no
    // distribution list, so this is not a claim that the caller is obliged to acknowledge them.
    // Published learning cards of the company. They name no vessel and no person.
    private async Task<CommandSectionDto> Lessons(CommandSectionDefinition d)
    {
        var cards = db.LearningCards.AsNoTracking().Where(c => c.State == LearningCardPolicy.Published); var total = await cards.CountAsync(ct);
        var rows = await cards.OrderByDescending(c => c.PublishedAt).ThenBy(c => c.Id).Take(CommandDashboards.MaxRows).Select(c => new { c.Id, c.Title, c.State, c.PublishedAt }).ToArrayAsync(ct);
        return new(d.Key, d.Group, d.Kind, CommandDashboards.Available, null, 0, 0, total, false, [.. rows.Select(c => new CommandRow(d.Key, "LearningCard", c.Id, null, null, c.Title, c.State, null, null, c.PublishedAt, [], "/app/safety-culture-pulse"))]);
    }
    private async Task<CommandSectionDto> OwnDocuments(CommandSectionDefinition d)
    {
        bool isps = ControlledDocumentEndpoints.Isps(actor), restricted = ControlledDocumentEndpoints.RestrictedContent(actor);
        var documents = db.ControlledDocuments.AsNoTracking().Where(x => all.Contains(x.VesselId) && (!x.IspsRestricted || isps));
        var read = await documents.Select(x => x.VesselId).Distinct().CountAsync(ct);
        if (read == 0) return Empty(d, CommandDashboards.NotCollected, "SOURCE_NOT_COLLECTED", all.Length);
        var open = await documents.Join(db.ControlledDocumentRevisions.AsNoTracking(), x => new { DocumentId = x.Id, Revision = x.CurrentRevision }, r => new { r.DocumentId, Revision = (long?)r.Revision },
                (x, r) => new { x.Id, x.VesselId, x.Code, x.Title, x.Classification, x.DisposalState, r.Revision, r.PublicationState, r.IntakeState, r.PublishedAt })
            .Where(x => x.PublicationState == "EFFECTIVE" && !db.ControlledDocumentAcknowledgements.Any(k => k.DocumentId == x.Id && k.Revision == x.Revision && k.ActorId == actor.Id))
            .OrderBy(x => x.PublishedAt).ThenBy(x => x.Id).Take(MaxOwnDocuments + 1).ToArrayAsync(ct);
        if (open.Length > MaxOwnDocuments) return Empty(d, CommandDashboards.Unavailable, "QUERY_LIMIT_EXCEEDED", all.Length);
        return InMemory(d, read, all.Length, open.Where(x => ControlledDocumentSecurityPolicy.ContentBlocker(x.Classification, restricted, x.IntakeState, x.DisposalState) == null)
            .Select(x => new CommandRow(d.Key, "ControlledDocument", x.Id, x.VesselId, $"{x.Code} r{x.Revision}", x.Title, "ACKNOWLEDGEMENT_NOT_RECORDED", null, null, x.PublishedAt, [],
                $"/app/document-compare/{x.VesselId}?document={x.Id}")).ToArray(), partial: false);
    }

    // Administration rows carry record identifiers and closed codes only: no name, e-mail, subject or token.
    private Task<CommandSectionDto> Invitations(CommandSectionDefinition d) =>
        Rows(d, [], db.MembershipInvitations.AsNoTracking().Select(i => i.Id), db.MembershipInvitations.AsNoTracking().Where(i => i.Status == "Pending")
                .OrderBy(i => i.ExpiresAt).ThenBy(i => i.Id).Select(i => new { i.Id, i.MembershipId, i.ExpiresAt, i.CreatedAt }),
            i => new(d.Key, "MembershipInvitation", i.Id, null, Short(i.MembershipId), null, i.ExpiresAt <= now ? "EXPIRED" : "PENDING", null,
                DateOnly.FromDateTime(i.ExpiresAt.UtcDateTime), i.CreatedAt, [], $"/app/user-admin/{i.MembershipId}"));

    private Task<CommandSectionDto> Deliveries(CommandSectionDefinition d) =>
        Rows(d, [], db.InvitationDeliveries.AsNoTracking().Select(x => x.Id),
            db.InvitationDeliveries.AsNoTracking().Where(x => (x.State == "FAILED" || x.State == "NOT_CONFIGURED") && db.MembershipInvitations.Any(i => i.Id == x.InvitationId && i.Status == "Pending"))
                .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).Select(x => new { x.Id, x.MembershipId, x.State, x.LastErrorCode, x.CreatedAt }),
            x => new(d.Key, "InvitationDelivery", x.Id, null, Short(x.MembershipId), null, x.State, null, null, x.CreatedAt,
                x.LastErrorCode == null ? [] : [x.LastErrorCode.ToUpperInvariant()], $"/app/user-admin/{x.MembershipId}"));

    // A task is shown to its person; the number of the record only to a reader of the owning module.
    private Task<CommandSectionDto> WorkflowTasks(CommandSectionDefinition d, bool own)
    {
        var readable = WorkflowEndpoints.VisibleRuns(db, actor); var tasks = own ? WorkflowEndpoints.OwnTasks(db, actor.Id, now) : db.WorkflowTasks.Where(t => t.State == WorkflowRuntime.Open && readable.Any(r => r.Id == t.InstanceId));
        var recorded = own ? db.WorkflowTasks.Where(t => t.AssigneeId == actor.Id || t.EscalationId == actor.Id) : db.WorkflowTasks.Where(t => readable.Any(r => r.Id == t.InstanceId));
        return Rows(d, [], recorded.Select(t => t.Id),
            tasks.Join(db.WorkflowInstances.Where(i => selected == null || i.VesselId == selected), t => t.InstanceId, i => i.Id, (t, i) => new { Task = t, i.SubjectType, i.VesselId, i.Reference, Readable = readable.Any(r => r.Id == i.Id) })
                .OrderBy(x => x.Task.DueAt).ThenBy(x => x.Task.Id).AsNoTracking(),
            x => new(d.Key, "WorkflowTask", x.Task.Id, x.Readable ? x.VesselId : null, x.Readable ? x.Reference : null, null, WorkflowEndpoints.Phase(x.Task, now), null, DateOnly.FromDateTime(x.Task.DueAt.UtcDateTime), x.Task.OpenedAt,
                ["WORKFLOW_" + x.SubjectType], x.Readable ? $"/app/workflow-engine?run={x.Task.InstanceId}" : "/app/workflow-engine?tab=tasks"));
    }

    private Task<CommandSectionDto> Parameters(CommandSectionDefinition d) =>
        Rows(d, [], db.ParameterRoots.AsNoTracking().Select(r => r.Id), db.ParameterRoots.AsNoTracking().Where(r => r.PendingRevisionId != null)
                .Join(db.ParameterRevisions.AsNoTracking(), r => r.PendingRevisionId, v => (Guid?)v.Id, (r, v) => new { r.Id, r.Key, v.AuthoredAt })
                .OrderBy(x => x.AuthoredAt).ThenBy(x => x.Id),
            x => new(d.Key, "ParameterRevision", x.Id, null, x.Key, null, "PENDING", null, null, x.AuthoredAt, [], "/app/tenant-configuration"));

    // Vessels whose configured notification scheduler did not complete on time. An unscheduled vessel is not a failure.
    private async Task<CommandSectionDto> Dispatch(CommandSectionDefinition d)
    {
        var settings = http.RequestServices.GetRequiredService<NotificationSchedulerSettings>();
        var scheduled = settings.Snapshot()?.Where(s => s.TenantId == actor.TenantId && all.Contains(s.VesselId)).Select(s => s.VesselId).ToArray();
        if (scheduled is not { Length: > 0 }) return Empty(d, CommandDashboards.NotConfigured, "SOURCE_NOT_CONFIGURED");
        var states = await db.NotificationDispatchStates.AsNoTracking().Where(s => scheduled.Contains(s.VesselId)).ToDictionaryAsync(s => s.VesselId, ct);
        var rows = new List<CommandRow>();
        foreach (var vessel in scheduled)
        {
            var dispatch = states.GetValueOrDefault(vessel);
            string? state = SystemHealthEndpoints.DispatchState(dispatch, settings, now) switch { "NotObserved" => "NOT_OBSERVED", "LeaseExpired" => "LEASE_EXPIRED", "Overdue" => "OVERDUE", _ => null };
            if (state != null) rows.Add(new(d.Key, "NotificationDispatch", vessel, vessel, null, null, state, null, null, dispatch?.LastCompletedAt, [], "/app/system-health"));
        }
        return InMemory(d, scheduled.Length, all.Length, rows.OrderBy(r => r.At ?? DateTimeOffset.MaxValue).ThenBy(r => r.SourceId).ToArray(), partial: false);
    }

    // The PMS command center composition for the selected vessel: same sections, counts and reasons as its own screen.
    private async Task<CommandSectionDto> Technical(CommandSectionDefinition d, Guid vessel)
    {
        if (technical == null && !technicalFailed)
        {
            try { technical = await LoadTechnical(vessel); }
            catch (Exception e) when (e is JsonException or InvalidDataException) { technicalFailed = true; }
        }
        if (technical == null) return Empty(d, CommandDashboards.Unavailable, "SOURCE_UNREADABLE", 1);
        var section = technical.Sections.Single(s => s.Key == d.Key);
        if (section.Count == null) return Empty(d, CommandDashboards.Unavailable, section.Reason ?? "SOURCE_UNREADABLE", 1);
        // Neither an exception nor a quiet record: the owning module holds nothing for this list.
        if (section.Count == 0 && section.QuietCount == 0) return Empty(d, CommandDashboards.NotCollected, "SOURCE_NOT_COLLECTED", 1);
        var rows = section.Items.Select(i => {
            var name = technical.Names.GetValueOrDefault(i.SourceId);
            var state = i.Kind == "WorkOrder" ? i.Why.FirstOrDefault()?.Detail ?? "OPEN" : "OPEN";
            string[] stale = i.Freshness == PmsCommandCenterPolicy.Current ? [] : ["SOURCE_FRESHNESS_" + i.Freshness];
            return new CommandRow(d.Key, i.Kind, i.SourceId, vessel, name.Reference, name.Title, state, i.Severity, technical.Due.GetValueOrDefault(i.SourceId), i.ObservedAt,
                [.. i.Why.Select(w => w.Code).Distinct(), .. stale], i.Kind switch {
                    "MaintenancePlan" => $"/app/maintenance-plan/{vessel}?id={i.SourceId}", "Defect" => $"/app/defects/{vessel}?id={i.SourceId}",
                    "WorkOrder" => $"/app/work-order-center/{vessel}", "CriticalSpare" => $"/app/critical-spares/{vessel}", _ => null });
        }).ToArray();
        return InMemory(d, 1, 1, rows, partial: false);
    }

    private async Task<TechnicalSource> LoadTechnical(Guid vessel)
    {
        var (sections, plans) = await PmsCommandCenterEndpoints.Compose(http, db, actor, vessel, now, ct);
        var names = new Dictionary<Guid, (string? Reference, string? Title)>();
        Guid[] Ids(string kind) => sections.SelectMany(s => s.Items).Where(i => i.Kind == kind).Select(i => i.SourceId).Distinct().ToArray();
        var assetIds = (plans ?? []).Select(p => p.Row.AssetId).Distinct().ToArray();
        var assets = await db.Assets.AsNoTracking().Where(a => a.VesselId == vessel && assetIds.Contains(a.Id)).Select(a => new { a.Id, a.Code, a.Name }).ToDictionaryAsync(a => a.Id, ct);
        foreach (var plan in plans ?? [])
            if (assets.TryGetValue(plan.Row.AssetId, out var asset)) names[plan.Row.Id] = (asset.Code, asset.Name);
        var orders = Ids("WorkOrder");
        foreach (var w in await db.WorkOrders.AsNoTracking().Where(w => w.VesselId == vessel && orders.Contains(w.Id)).Select(w => new { w.Id, w.FieldsJson }).ToArrayAsync(ct))
            names[w.Id] = (Known(() => WorkOrderPolicy.ReadFields(w.FieldsJson).TryGetValue("work_order_no", out var f) && f.State == "Known" ? f.Value : null), null);
        var defects = Ids("Defect");
        foreach (var x in await db.Defects.AsNoTracking().Where(x => x.VesselId == vessel && defects.Contains(x.Id)).Select(x => new { x.Id, x.FieldsJson }).ToArrayAsync(ct))
            names[x.Id] = (Known(() => DefectPolicy.ReadFields(x.FieldsJson).TryGetValue("defect_no", out var f) && f.State == "Known" ? f.Value : null), null);
        var spares = Ids("CriticalSpare");
        if (spares.Length > 0)
            foreach (var r in await CriticalSpareEndpoints.CurrentRevisions(db, vessel).Where(r => spares.Contains(r.SpareId)).ToArrayAsync(ct))
            {
                var definition = CriticalSpareEndpoints.Content(r).Definition;
                names[r.SpareId] = (definition.PartNumber, definition.Name);
            }
        return new(sections, (plans ?? []).ToDictionary(p => p.Row.Id, p => p.Row.Due.NextDueDate), names);
    }
    // A record whose fields cannot be decoded is still listed by its owner; here it only has no number.
    private static string? Known(Func<string?> read)
    {
        try { return read(); }
        catch (Exception e) when (e is InvalidDataException or JsonException) { return null; }
    }
}
