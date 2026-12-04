namespace Poseidon.Domain;

// A record the caller may read, projected for a command screen. State/Severity/Reasons are the owning module's codes;
// DueDate is a UTC calendar date. Nothing here is a readiness, fitness or safety verdict.
public sealed record CommandRow(string Section, string Kind, Guid SourceId, Guid? VesselId, string? Reference, string? Title,
    string State, string? Severity, DateOnly? DueDate, DateTimeOffset? At, string[] Reasons, string? Href);

// Kind: RECORD (a recorded decision), TASK (awaits a human in the owning module), EXCEPTION (open or dated condition).
// ListKey: menu key of the owning list. VesselBound: the owning reader works for exactly one vessel.
public sealed record CommandSectionDefinition(string Key, string Group, string Kind, string? ListKey, bool TugOnly = false, bool VesselBound = false, bool Configured = true);
public sealed record CommandScreen(string Id, string Scope, string[] Sections, string[] Anchors, string[] Metrics, string[] Links, bool Queue = false);

// SCREENS-COMMAND (13.05 screens 5-14, 68, 126; 61.03 §14-27). One registry behind one permission-filtered read: every
// screen names the work lists its role needs. A screen grants no authority and an unreadable section is omitted.
public static class CommandDashboards
{
    public const string VesselRequired = "VESSEL_REQUIRED", VesselOptional = "VESSEL_OPTIONAL", Tenant = "TENANT", Self = "SELF";
    public const string Record = "RECORD", Task = "TASK", Exception = "EXCEPTION";
    public const string Available = "AVAILABLE", NotCollected = "NOT_COLLECTED", NotConfigured = "NOT_CONFIGURED", Unavailable = "UNAVAILABLE", NeedsVessel = "VESSEL_REQUIRED";
    public const string Overdue = "OVERDUE", WindowPassed = "WINDOW_PASSED", CurrentUseNotChecked = "CURRENT_USE_NOT_CHECKED", DateNotRecorded = "DATE_NOT_RECORDED";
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
        new("dpa_receipts", "ASSURANCE", Task, null, Configured: false),
        new("crew_duty", "OWN", Record, null, Configured: false),
        new("crew_training", "OWN", Task, null, Configured: false)
    ];

    private static readonly string[] SafetyMetrics = [MetricRegistry.SafetyEventsOpen, MetricRegistry.SafetyActionsOverdue];
    private static readonly string[] CertificateMetrics = [MetricRegistry.CertificatesExpired, MetricRegistry.CertificatesDue30];
    private static readonly string[] TechnicalMetrics = [MetricRegistry.DefectsOpen, MetricRegistry.WorkOrdersOpen, MetricRegistry.SparesLowStock];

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
            ["invitations_pending", "parameter_decisions_pending", "notification_dispatch"], [], ["user-admin", "tenant-configuration", "system-health", "companies", "audit"])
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
