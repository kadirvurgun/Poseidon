namespace Poseidon.Domain;

// A record the caller may read, projected for a command screen. State/Severity/Reasons are the owning module's codes;
// DueDate is a UTC calendar date. Nothing here is a readiness, fitness or safety verdict.
public sealed record CommandRow(string Section, string Kind, Guid SourceId, Guid? VesselId, string? Reference, string? Title,
    string State, string? Severity, DateOnly? DueDate, DateTimeOffset? At, string[] Reasons, string? Href)
{
    // Recorded values of the owning record, by its own field keys. An unknown or missing value is left out, never filled in.
    public CommandRowFact[] Facts { get; init; } = [];
}
public sealed record CommandRowFact(string Key, string Value);

// Kind: RECORD (a recorded decision), TASK (awaits a human in the owning module), EXCEPTION (open or dated condition).
// ListKey: menu key of the owning list. VesselBound: the owning reader works for exactly one vessel.
public sealed record CommandSectionDefinition(string Key, string Group, string Kind, string? ListKey, bool TugOnly = false, bool VesselBound = false, bool Configured = true);
public sealed record CommandScreen(string Id, string Scope, string[] Sections, string[] Anchors, string[] Metrics, string[] Links, bool Queue = false)
{
    // SHIP or TUG: the screen covers only vessels of that kind. null: both.
    public string? Mode { get; init; }
    // Type workspace (VesselTypeWorkspaces code): the work lists hold only vessels whose recorded ship type matches.
    public string? VesselType { get; init; }
    // Declared profile fields shown for the selected vessel, next to the company.
    public string[] Facts { get; init; } = ["imo"];
}

// SCREENS-COMMAND (13.05 screens 5-14, 68, 126; 61.03 §14-27). One registry behind one permission-filtered read: every
// screen names the work lists its role needs. A screen grants no authority and an unreadable section is omitted.
public static class CommandDashboards
{
    public const string VesselRequired = "VESSEL_REQUIRED", VesselOptional = "VESSEL_OPTIONAL", Tenant = "TENANT", Self = "SELF";
    public const string Record = "RECORD", Task = "TASK", Exception = "EXCEPTION";
    public const string Available = "AVAILABLE", NotCollected = "NOT_COLLECTED", NotConfigured = "NOT_CONFIGURED", Unavailable = "UNAVAILABLE", NeedsVessel = "VESSEL_REQUIRED";
    public const string Overdue = "OVERDUE", WindowPassed = "WINDOW_PASSED", CurrentUseNotChecked = "CURRENT_USE_NOT_CHECKED", EvidenceNotLinked = "EVIDENCE_NOT_LINKED", NotExpired = "NOT_EXPIRED", DateNotRecorded = "DATE_NOT_RECORDED";
    public const string ShipMode = "SHIP", TugMode = "TUG";
    public const string Declared = "DECLARED", TypeNotMatched = "TYPE_NOT_MATCHED", TextShortened = "TEXT_SHORTENED", FieldsUnreadable = "FIELDS_UNREADABLE";
    public const int MaxRows = 25;

    public static readonly CommandSectionDefinition[] Sections = [
        new("departure_decisions", "OPERATIONS", Record, "departure-signoff"),
        new("tug_decisions", "OPERATIONS", Record, "tug-readiness", TugOnly: true),
        new("tug_assignments_pending", "OPERATIONS", Task, "tug-assignment", TugOnly: true),
        new("towage_plans_in_review", "OPERATIONS", Task, "towage-plan", TugOnly: true),
        new("tug_jobs_open", "OPERATIONS", Exception, "tug-job-board", TugOnly: true),
        new("deck_log_reviews", "OPERATIONS", Task, "deck-daily-log"),
        new("port_sof_open", "OPERATIONS", Task, "port-activity-sof"),
        new("engine_log_reviews", "TECHNICAL", Task, "engine-daily-log"),
        new("critical_overdue_jobs", "TECHNICAL", Exception, "pms-command-center", VesselBound: true),
        new("overdue_jobs", "TECHNICAL", Exception, "pms-command-center", VesselBound: true),
        new("open_work_orders", "TECHNICAL", Exception, "work-order-center", VesselBound: true),
        new("condition_alerts", "TECHNICAL", Exception, "defects", VesselBound: true),
        new("critical_spare_gaps", "TECHNICAL", Exception, "critical-spares", VesselBound: true),
        new("service_reports_submitted", "TECHNICAL", Task, "service-engineer-report"),
        new("postponements_requested", "TECHNICAL", Task, "maintenance"),
        new("risk_reviews", "ASSURANCE", Task, "risk-assessment"),
        new("certificates", "ASSURANCE", Exception, "certificate-command-center"),
        new("safety_events_triage", "ASSURANCE", Task, "safety-events"),
        new("safety_investigations_review", "ASSURANCE", Task, "safety-events"),
        new("safety_events_open", "ASSURANCE", Exception, "safety-events"),
        new("safety_actions", "ASSURANCE", Exception, "safety-events"),
        new("assurance_findings", "ASSURANCE", Exception, "industry-assurance"),
        new("regulatory_reviews", "ASSURANCE", Task, "regulatory-review"),
        // SCREENS-READONLY-A: declared records of the owning modules, latest first. RECORD sections are not work.
        new("vessel_types", "FLEET", Record, "fleet"),
        new("vessel_types_other", "FLEET", Record, "fleet"),
        new("vessel_types_missing", "FLEET", Exception, "fleet"),
        new("noon_reports", "OPERATIONS", Record, "noon-report"),
        new("deck_navigation", "OPERATIONS", Record, "deck-daily-log"),
        new("deck_handover_notes", "OPERATIONS", Record, "deck-daily-log"),
        new("engine_handover_notes", "OPERATIONS", Record, "engine-daily-log"),
        new("port_events", "OPERATIONS", Record, "port-activity-sof"),
        new("fuel_records", "OPERATIONS", Record, "fuel-bunker-log"),
        new("environment_engine", "OPERATIONS", Record, "engine-daily-log"),
        new("environment_deck", "OPERATIONS", Record, "deck-daily-log"),
        new("downtime_open", "OPERATIONS", Exception, "operational-downtime"),
        new("environmental_events", "ASSURANCE", Exception, "safety-events"),
        // SCREENS-READONLY-B: document, evidence, data exchange, decision, pilot and offline records of the owning modules.
        new("documents_effective", "ASSURANCE", Record, "document-compare"),
        new("documents_unpublished", "ASSURANCE", Task, "document-compare"),
        new("controls_without_evidence", "ASSURANCE", Exception, "data-trust-center"),
        new("evidence_to_review", "ASSURANCE", Exception, "data-trust-center"),
        new("evidence_verified", "ASSURANCE", Record, "data-trust-center"),
        new("reconciliations_open", "ASSURANCE", Task, "data-reconciliation"),
        new("assurance_imports_pending", "ASSURANCE", Task, "industry-assurance"),
        new("assurance_inspections", "ASSURANCE", Record, "industry-assurance"),
        new("cyber_events", "ASSURANCE", Exception, "safety-events"),
        new("cyber_actions", "ASSURANCE", Exception, "safety-events"),
        new("risk_decisions", "ASSURANCE", Record, "risk-assessment"),
        new("towage_decisions", "OPERATIONS", Record, "towage-plan", TugOnly: true),
        new("manning_decisions", "OPERATIONS", Record, "safe-manning"),
        new("postponement_decisions", "TECHNICAL", Record, "maintenance"),
        // Tenant records: no vessel belongs to the row.
        new("assurance_mappings", "ADMINISTRATION", Record, "industry-assurance"),
        new("pilot_programs", "ADMINISTRATION", Record, "pilot-program"),
        new("pilot_issues_open", "ADMINISTRATION", Exception, "pilot-program"),
        new("pilot_week_closes", "ADMINISTRATION", Record, "pilot-program"),
        new("pilot_decisions", "ADMINISTRATION", Record, "pilot-program"),
        new("pilot_measurements", "ADMINISTRATION", Record, "pilot-program"),
        new("uat_findings_open", "ADMINISTRATION", Exception, "role-uat"),
        new("uat_runs_submitted", "ADMINISTRATION", Task, "role-uat"),
        new("support_items_open", "ADMINISTRATION", Exception, "pilot-gate"),
        new("pilot_gate_decisions", "ADMINISTRATION", Record, "pilot-gate"),
        new("offline_permissions", "OWN", Record, null),
        new("offline_conflicts", "OWN", Exception, "offline-conflict-center"),
        new("own_documents", "OWN", Task, "document-compare"),
        new("own_actions", "OWN", Task, "safety-events"),
        new("own_reports", "OWN", Task, "safety-events"),
        new("invitations_pending", "ADMINISTRATION", Task, "user-admin"),
        new("invitation_deliveries_failed", "ADMINISTRATION", Exception, "user-admin"),
        new("parameter_decisions_pending", "ADMINISTRATION", Task, "tenant-configuration"),
        new("notification_dispatch", "ADMINISTRATION", Exception, "system-health"),
        // Asked for by 61.03 but without a record source in this product: shown as not configured, never as empty.
        new("voyage", "OPERATIONS", Record, null, Configured: false),
        new("handover", "OPERATIONS", Record, null, Configured: false),
        new("coordination_case", "OPERATIONS", Record, null, Configured: false),
        new("shore_support", "OPERATIONS", Task, null, Configured: false),
        new("vessel_position", "OPERATIONS", Record, null, Configured: false),
        new("type_profile", "FLEET", Record, null, Configured: false),
        new("code_profiles", "FLEET", Record, null, Configured: false),
        new("cargo_profile", "OPERATIONS", Record, null, Configured: false),
        new("cargo_conditions", "OPERATIONS", Record, null, Configured: false),
        new("operation_plan", "OPERATIONS", Record, null, Configured: false),
        new("arrival_assessment", "OPERATIONS", Record, null, Configured: false),
        new("navigation_observation", "OPERATIONS", Record, null, Configured: false),
        new("environmental_record_book", "OPERATIONS", Record, null, Configured: false),
        new("dpa_receipts", "ASSURANCE", Task, null, Configured: false),
        new("knowledge_review", "ASSURANCE", Task, null, Configured: false),
        new("evidence_set", "ASSURANCE", Record, null, Configured: false),
        new("cyber_case", "ASSURANCE", Record, null, Configured: false),
        new("management_meeting", "ASSURANCE", Record, null, Configured: false),
        new("connector_records", "ADMINISTRATION", Record, null, Configured: false),
        new("workflow_tasks", "ADMINISTRATION", Task, null, Configured: false),
        new("ai_suggestions", "ADMINISTRATION", Record, null, Configured: false),
        new("release_records", "ADMINISTRATION", Record, null, Configured: false),
        new("device_queue", "OWN", Record, null, Configured: false),
        new("equipment_labels", "OWN", Record, null, Configured: false),
        new("crew_duty", "OWN", Record, null, Configured: false),
        new("crew_training", "OWN", Task, null, Configured: false)
    ];

    private static readonly string[] SafetyMetrics = [MetricRegistry.SafetyEventsOpen, MetricRegistry.SafetyActionsOverdue];
    private static readonly string[] CertificateMetrics = [MetricRegistry.CertificatesExpired, MetricRegistry.CertificatesDue30];
    private static readonly string[] TechnicalMetrics = [MetricRegistry.DefectsOpen, MetricRegistry.WorkOrdersOpen, MetricRegistry.SparesLowStock];

    private static readonly string[] TypeFacts = ["imo", "shipType", "tradingArea", "cargoContext"];
    // One list of sections for every type workspace: the type only selects the vessels and the missing type-specific sources.
    private static CommandScreen TypeScreen(string id, string type, string[] extra) =>
        new(id, VesselOptional, ["vessel_types", "vessel_types_other", "vessel_types_missing", "departure_decisions", "noon_reports", "port_events", "certificates", "assurance_findings", "type_profile", .. extra],
            ["vessel_types"], [], ["vessel-type-hub", "special-ship-profile", "fleet", "certificate-command-center", "port-activity-sof"]) { Mode = ShipMode, VesselType = type, Facts = TypeFacts };

    public static readonly CommandScreen[] Screens = [
        new("command-center", VesselOptional,
            ["tug_assignments_pending", "towage_plans_in_review", "deck_log_reviews", "port_sof_open", "engine_log_reviews", "critical_overdue_jobs", "condition_alerts",
                "service_reports_submitted", "postponements_requested", "risk_reviews", "certificates", "safety_events_triage", "safety_investigations_review", "safety_actions"],
            ["tug_assignments_pending", "deck_log_reviews", "port_sof_open", "engine_log_reviews", "critical_overdue_jobs", "condition_alerts", "service_reports_submitted",
                "risk_reviews", "certificates", "safety_actions"],
            MetricRegistry.Operational, ["fleet-dashboard", "vessel-dashboard", "production-home", "command-bridge", "executive-dashboard", "today"], Queue: true),
        new("production-home", VesselRequired,
            ["departure_decisions", "tug_decisions", "tug_assignments_pending", "towage_plans_in_review", "deck_log_reviews", "port_sof_open", "engine_log_reviews",
                "critical_overdue_jobs", "condition_alerts", "service_reports_submitted", "risk_reviews", "certificates", "safety_actions", "voyage"],
            ["departure_decisions", "tug_decisions", "deck_log_reviews", "port_sof_open", "engine_log_reviews", "critical_overdue_jobs", "condition_alerts", "risk_reviews", "certificates", "safety_actions"],
            [], ["vessel-dashboard", "command-bridge", "today", "departure-signoff", "tug-command"], Queue: true),
        new("command-bridge", VesselRequired,
            ["departure_decisions", "tug_decisions", "safety_events_open", "safety_actions", "coordination_case", "shore_support", "dpa_receipts", "vessel_position"],
            ["departure_decisions", "tug_decisions", "safety_events_open"], [], ["departure-signoff", "tug-readiness", "safety-events", "master-dashboard", "dpa-dashboard"]),
        new("fleet-dashboard", VesselOptional, ["departure_decisions", "tug_jobs_open"], [], MetricRegistry.Operational, ["vessel-dashboard", "executive-dashboard", "fleet", "analytics-reports"]),
        new("vessel-dashboard", VesselRequired,
            ["departure_decisions", "tug_decisions", "tug_jobs_open", "critical_overdue_jobs", "condition_alerts", "open_work_orders", "certificates", "safety_events_open", "safety_actions"],
            ["departure_decisions", "tug_decisions", "critical_overdue_jobs", "condition_alerts", "certificates", "safety_events_open"],
            MetricRegistry.Operational, ["fleet-dashboard", "pms-command-center", "certificate-command-center", "safety-events", "crew", "equipment"]),
        new("master-dashboard", VesselRequired,
            ["departure_decisions", "tug_decisions", "tug_assignments_pending", "towage_plans_in_review", "risk_reviews", "safety_events_open", "certificates", "handover"],
            ["departure_decisions", "tug_decisions"], [.. CertificateMetrics, .. SafetyMetrics],
            ["departure-signoff", "tug-readiness", "safe-manning", "noon-report", "deck-daily-log", "safety-events"]),
        new("dpa-dashboard", VesselOptional,
            ["safety_events_triage", "safety_investigations_review", "safety_actions", "departure_decisions", "dpa_receipts"],
            ["safety_events_triage"], SafetyMetrics, ["safety-events", "command-bridge", "document-compare", "audit-ready"]),
        new("chief-engineer-dashboard", VesselRequired,
            ["critical_overdue_jobs", "overdue_jobs", "open_work_orders", "condition_alerts", "critical_spare_gaps", "service_reports_submitted", "postponements_requested", "engine_log_reviews"],
            ["critical_overdue_jobs", "open_work_orders", "condition_alerts", "engine_log_reviews"], TechnicalMetrics,
            ["pms-command-center", "equipment", "maintenance", "work-order-center", "defects", "critical-spares", "engine-daily-log", "drydock-planning"]),
        new("chief-officer-dashboard", VesselRequired,
            ["deck_log_reviews", "port_sof_open", "risk_reviews", "safety_actions", "certificates"],
            ["deck_log_reviews", "risk_reviews"], CertificateMetrics, ["deck-daily-log", "port-activity-sof", "high-risk-work", "risk-template-library", "crew", "pre-survey-checklist"]),
        new("crew-dashboard", Self, ["own_documents", "own_actions", "own_reports", "crew_duty", "crew_training"],
            ["own_documents", "own_actions", "own_reports"], [], ["today", "document-compare", "safety-events", "voice-event-draft", "notification-escalation"]),
        new("auditor-dashboard", VesselOptional, ["assurance_findings", "regulatory_reviews", "certificates", "safety_actions"],
            ["assurance_findings", "regulatory_reviews"], [.. CertificateMetrics, MetricRegistry.SafetyActionsOverdue],
            ["audit-ready", "audit", "industry-assurance", "regulatory-review", "requirements", "sources", "data-trust-center"]),
        new("admin-dashboard", Tenant, ["invitations_pending", "invitation_deliveries_failed", "parameter_decisions_pending", "notification_dispatch"],
            ["invitations_pending", "parameter_decisions_pending", "notification_dispatch"], [], ["user-admin", "tenant-configuration", "system-health", "companies", "audit"]),
        // SCREENS-READONLY-A (13.05 "Filo ve Varlıklar" and "Operasyonlar"; 59.01, 60.01, 60.02): projections of existing
        // records. None of them holds a live position, a threshold, an arrival clearance or a COLREG assessment.
        new("my-vessel", VesselRequired, ["vessel_types", "vessel_types_missing", "certificates", "noon_reports", "type_profile"], ["vessel_types"], [],
            ["fleet", "vessel-dashboard", "crew", "equipment", "maintenance", "certificate-command-center", "noon-report", "deck-daily-log", "engine-daily-log", "safety-events", "document-compare"])
            { Facts = ["imo", "flag", "shipType", "classSociety", "classNumber", "gt", "nt", "dwt", "loa", "breadth", "draft", "buildDate", "mainPropulsionKw", "tradingArea", "cargoContext"] },
        new("tug-workspace", VesselOptional, ["tug_jobs_open", "tug_assignments_pending", "towage_plans_in_review", "tug_decisions", "certificates", "type_profile"], ["tug_jobs_open"], [],
            ["tug-command", "tug-job-board", "tug-assignment", "tug-readiness", "tug-equipment-readiness", "tug-crew-readiness", "towage-plan", "towage-execution", "tug-daily-log", "tug-operation-history"], Queue: true) { Mode = TugMode },
        new("operations-workspace", VesselOptional, ["departure_decisions", "deck_log_reviews", "engine_log_reviews", "port_sof_open", "downtime_open", "noon_reports", "operation_plan"],
            ["departure_decisions", "deck_log_reviews", "engine_log_reviews", "port_sof_open", "downtime_open", "noon_reports"], [],
            ["ship-operations", "voyage-live", "arrival-readiness", "environmental-ops", "colreg-navigation", "watch-handover", "departure-signoff", "noon-report", "deck-daily-log", "engine-daily-log",
                "fuel-bunker-log", "port-activity-sof", "operational-downtime"], Queue: true) { Mode = ShipMode },
        new("ship-operations", VesselRequired, ["port_events", "fuel_records", "port_sof_open", "downtime_open", "risk_reviews", "operation_plan"], ["port_events", "fuel_records"], [],
            ["operations-workspace", "port-activity-sof", "fuel-bunker-log", "operational-downtime", "risk-assessment", "high-risk-work"]) { Mode = ShipMode },
        new("vessel-type-hub", VesselOptional, ["vessel_types", "vessel_types_missing", "type_profile"], ["vessel_types"], [],
            ["tanker-workspace", "oil-tanker-workspace", "chemical-tanker-workspace", "gas-tanker-workspace", "bulk-workspace", "container-workspace", "special-ship-profile", "tug-workspace", "fleet"]) { Facts = TypeFacts },
        TypeScreen("tanker-workspace", VesselTypeWorkspaces.Tanker, ["cargo_profile"]),
        TypeScreen("oil-tanker-workspace", VesselTypeWorkspaces.OilTanker, ["cargo_profile"]),
        TypeScreen("chemical-tanker-workspace", VesselTypeWorkspaces.ChemicalTanker, ["cargo_profile"]),
        TypeScreen("gas-tanker-workspace", VesselTypeWorkspaces.GasTanker, ["cargo_conditions"]),
        TypeScreen("bulk-workspace", VesselTypeWorkspaces.Bulk, ["cargo_profile"]),
        TypeScreen("container-workspace", VesselTypeWorkspaces.Container, ["cargo_profile"]),
        new("special-ship-profile", VesselOptional, ["vessel_types_other", "vessel_types_missing", "code_profiles", "type_profile"], ["vessel_types_other"], [], ["vessel-type-hub", "fleet"]) { Mode = ShipMode, Facts = TypeFacts },
        new("voyage-live", VesselRequired, ["noon_reports", "deck_navigation", "port_events", "departure_decisions", "downtime_open", "voyage", "vessel_position"], ["noon_reports", "deck_navigation"], [],
            ["operations-workspace", "noon-report", "deck-daily-log", "port-activity-sof", "departure-signoff"]) { Mode = ShipMode },
        new("arrival-readiness", VesselRequired, ["noon_reports", "certificates", "critical_overdue_jobs", "condition_alerts", "risk_reviews", "safety_actions", "port_events", "arrival_assessment"], ["noon_reports", "port_events"], [],
            ["operations-workspace", "voyage-live", "certificate-command-center", "pms-command-center", "port-activity-sof", "safety-events"]) { Mode = ShipMode },
        new("environmental-ops", VesselRequired, ["environment_engine", "environment_deck", "fuel_records", "environmental_events", "environmental_record_book"], ["environment_engine", "environment_deck", "fuel_records"], [],
            ["operations-workspace", "engine-daily-log", "deck-daily-log", "fuel-bunker-log", "safety-events"]) { Mode = ShipMode },
        new("colreg-navigation", VesselRequired, ["deck_navigation", "safety_events_open", "navigation_observation", "vessel_position"], ["deck_navigation"], [],
            ["operations-workspace", "watch-handover", "deck-daily-log", "safety-events"]) { Mode = ShipMode },
        new("watch-handover", VesselRequired, ["deck_handover_notes", "engine_handover_notes", "handover"], ["deck_handover_notes", "engine_handover_notes"], [],
            ["operations-workspace", "colreg-navigation", "deck-daily-log", "engine-daily-log", "watchkeeping"]) { Mode = ShipMode },
        // SCREENS-READONLY-B (13.05 screens 26, 42, 54, 64, 65, 96, 122, 137 and 166; 17.01, 58.02, 63.02-63.06, 65.01).
        // None of them computes a score, a readiness or a go-live verdict, approves a decision or reports an integration health.
        new("controlled-knowledge", VesselOptional, ["documents_unpublished", "documents_effective", "knowledge_review"], ["documents_effective"], [],
            ["document-compare", "audit-ready", "data-trust-center", "regulatory-review", "crew-dashboard"]),
        new("evidence-quality", VesselRequired, ["controls_without_evidence", "evidence_to_review", "evidence_verified", "evidence_set"], ["evidence_to_review"], [],
            ["data-trust-center", "requirements", "regulatory-review", "audit-ready", "controlled-knowledge"]),
        new("integration-hub", VesselOptional, ["reconciliations_open", "assurance_imports_pending", "assurance_mappings", "invitation_deliveries_failed", "notification_dispatch", "connector_records"],
            ["reconciliations_open", "assurance_imports_pending", "notification_dispatch"], [], ["import", "data-reconciliation", "industry-assurance", "user-admin", "system-health"]),
        new("decision-center", VesselOptional,
            ["tug_assignments_pending", "towage_plans_in_review", "postponements_requested", "risk_reviews", "safety_investigations_review", "assurance_imports_pending", "reconciliations_open",
                "parameter_decisions_pending", "departure_decisions", "tug_decisions", "towage_decisions", "manning_decisions", "postponement_decisions", "risk_decisions", "workflow_tasks", "ai_suggestions"],
            ["tug_assignments_pending", "postponements_requested", "risk_reviews", "safety_investigations_review", "parameter_decisions_pending", "departure_decisions", "manning_decisions"], [],
            ["command-center", "departure-signoff", "tug-readiness", "towage-plan", "safe-manning", "risk-assessment", "maintenance", "tenant-configuration"], Queue: true),
        new("mobile-operations", Self, ["offline_conflicts", "offline_permissions", "device_queue", "equipment_labels"], ["offline_conflicts"], [],
            ["today", "crew-dashboard", "offline-conflict-center", "tug-operations-offline", "voice-event-draft"]),
        new("management-review", VesselOptional,
            ["assurance_inspections", "assurance_findings", "safety_investigations_review", "safety_events_open", "safety_actions", "regulatory_reviews", "certificates", "management_meeting"],
            ["assurance_inspections", "safety_investigations_review"], MetricRegistry.Operational, ["analytics-reports", "executive-dashboard", "auditor-dashboard", "dpa-dashboard", "audit-ready"]),
        new("pilot-mode", Tenant, ["pilot_issues_open", "pilot_programs", "pilot_week_closes", "pilot_measurements", "pilot_decisions"], ["pilot_programs"], [], ["pilot-program", "pilot-gate", "role-uat", "production-readiness"]),
        new("production-readiness", Tenant, ["uat_findings_open", "uat_runs_submitted", "support_items_open", "pilot_gate_decisions", "notification_dispatch", "release_records"],
            ["uat_findings_open", "support_items_open"], [], ["role-uat", "pilot-gate", "pilot-mode", "system-health", "data-reconciliation"]),
        new("cyber-incident", VesselOptional, ["cyber_events", "cyber_actions", "cyber_case"], ["cyber_events"], [], ["safety-events", "dpa-dashboard", "notification-escalation", "system-health"])
    ];

    public static CommandScreen? Find(string? id) => Screens.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.Ordinal));
    // Screens whose address carries the selected vessel as ?vessel=<id>.
    public static bool VesselHref(string id) => Find(id) is { Scope: VesselRequired or VesselOptional } screen && screen.Id != "fleet-dashboard";
    public static CommandSectionDefinition Section(string key) => Sections.Single(s => s.Key == key);

    public static string[] DueReasons(DateOnly? due, DateOnly today) => due < today ? [Overdue] : [];
    // A recorded departure decision covers only its own window; current use is decided on the owning screen.
    public static string DecisionReason(DateOnly to, DateOnly today) => to < today ? WindowPassed : CurrentUseNotChecked;

    // Earliest due date first, then undated records, oldest first. Severity is displayed, never used to rank: the owning
    // modules use different severity scales. Recorded decisions are not work and never enter the queue.
    public static CommandRow[] Queue(IEnumerable<CommandRow> rows) => rows.Where(r => Section(r.Section).Kind != Record)
        .OrderBy(r => r.DueDate ?? DateOnly.MaxValue).ThenBy(r => r.At ?? DateTimeOffset.MaxValue).ThenBy(r => r.SourceId).Take(MaxRows).ToArray();
}
