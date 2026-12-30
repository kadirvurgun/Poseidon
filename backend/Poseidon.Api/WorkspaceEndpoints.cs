using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

public sealed record NavigationDto(string Key, string Href);
// UAT5: Landing is the route key of the caller's role default page (a key of Destinations), or null when no role view applies.
public sealed record WorkspaceDto(NavigationDto[] Destinations, bool CanSearch, bool CanWriteRegulatory = false, string? Landing = null);
public sealed record SearchItemDto(string Key, string Href, string Label, string Kind);

// NAV-01/02: projections contain implemented routes only, with the same scope as their endpoints.
public static class WorkspaceEndpoints
{
    public static NavigationDto[] Destinations(TrustedActor actor)
    {
        if (!actor.CanRead) return [];
        NavigationDto[] destinations = actor.CanReadAudit ? [.. BaseDestinations(actor), new NavigationDto("audit", "/app/audit")] : BaseDestinations(actor);
        // DEV-032: audit-ready trace only for an audit reader with the human trace capability.
        if (AuditReadyEndpoints.CanRead(actor)) destinations = [.. destinations, new("audit-ready", "/app/audit-ready")];
        if (SystemHealthEndpoints.Permitted(actor)) destinations = [.. destinations, new("system-health", "/app/system-health")];
        if (NotificationEndpoints.CanRead(actor)) destinations = [.. destinations, new("notification-escalation", "/app/notification-escalation")];
        if (SyncConflictCenterEndpoints.CanOpen(actor)) destinations = [.. destinations, new("offline-conflict-center", "/app/offline-conflict-center")];
        // OFF-09: offline policy settings (Altyapı), same predicate as GET /api/v1/offline-policy-settings.
        if (OfflinePolicySettingEndpoints.CanRead(actor)) destinations = [.. destinations, new("offline-policy-settings", "/app/offline-policy-settings")];
        if (DefectAssetContextReader.CanRead(actor)) destinations = [.. destinations, new("defects", "/app/defects")];
        if (WorkOrderEndpoints.CanRead(actor)) destinations = [.. destinations, new("work-order-center", "/app/work-order-center")];
        // DEV-056/DEV-103: the same server predicates as their endpoints.
        if (PmsCommandCenterEndpoints.CanRead(actor)) destinations = [.. destinations, new("pms-command-center", "/app/pms-command-center")];
        // 13.05 "Teknik ve PMS" screens: each key needs every read permission its screen depends on.
        if (TechnicalScreenEndpoints.CanReadAssets(actor)) destinations = [.. destinations, new("technical-workspace", "/app/technical-workspace"), new("asset-reliability", "/app/asset-reliability")];
        if (MeasurementPointEndpoints.CanRead(actor)) destinations = [.. destinations, new("job-pool", "/app/job-pool"), new("running-hours-meter", "/app/running-hours-meter"), new("condition-monitoring", "/app/condition-monitoring")];
        if (TechnicalScreenEndpoints.CanReadHistory(actor)) destinations = [.. destinations, new("maintenance-history", "/app/maintenance-history")];
        if (TechnicalScreenEndpoints.CanReadAnalytics(actor)) destinations = [.. destinations, new("reliability-analytics", "/app/reliability-analytics")];
        if (CriticalSpareEndpoints.CanRead(actor)) destinations = [.. destinations, new("spare-parts-catalog", "/app/spare-parts-catalog"), new("inventory-stock", "/app/inventory-stock"), new("supplier-order-tracking", "/app/supplier-order-tracking")];
        // S9 DEV-058/059: the same server predicate as the departure readiness endpoint.
        if (DepartureAuthorities.CanRead(actor)) destinations = [.. destinations, new("departure-signoff", "/app/departure-signoff")];
        // S11 DEV-073/093: the same server predicate as the regulatory review endpoints.
        if (RegulatoryReviewAccess.CanRead(actor)) destinations = [.. destinations, new("regulatory-review", "/app/regulatory-review")];
        if (ServiceReportEndpoints.CanRead(actor)) destinations = [.. destinations, new("service-engineer-report", "/app/service-engineer-report")];
        // S9 WP-C DEV-062 / DEV-114: the same server predicates as their endpoints.
        if (VoiceEventDraftEndpoints.CanRead(actor)) destinations = [.. destinations, new("voice-event-draft", "/app/voice-event-draft")];
        if (ControlledDocumentEndpoints.CanReadDocuments(actor)) destinations = [.. destinations, new("document-compare", "/app/document-compare")];
        // S11 WP-D DEV-074/094/075: the same server predicates as the UAT and pilot gate endpoints.
        if (PilotAccess.UatRead(actor)) destinations = [.. destinations, new("role-uat", "/app/role-uat")];
        if (PilotAccess.GateRead(actor)) destinations = [.. destinations, new("pilot-gate", "/app/pilot-gate")];
        if (PilotProgramAccess.Read(actor)) destinations = [.. destinations, new("pilot-program", "/app/pilot-program")];
        // USER-ADMIN-01 (QA N9): explicit membership.read with tenant-wide scope.
        if (MembershipEndpoints.ShowsUserAdministration(actor)) destinations = [.. destinations, new("user-admin", "/app/user-admin")];
        // 54.01 CFG-S01..S07 (module 24): the same server predicate as the parameter reads (config.read, tenant-wide).
        if (ParameterEndpoints.Can(actor, "config.read")) destinations = [.. destinations, new("tenant-configuration", "/app/tenant-configuration")];
        // MD-03: the company lists as Definitions pages; the same predicate as GET /api/v1/company-rules (config.read, tenant-wide).
        if (ParameterEndpoints.Can(actor, "config.read")) destinations = [.. destinations, new("ports", "/app/ports"), new("suppliers", "/app/suppliers"), new("ptw-work-types", "/app/ptw-work-types"), new("required-certificates", "/app/required-certificates")];
        // NP-03: due date reminder rules and what became of every reminder; the same predicate as GET /api/v1/due-notices/rules (config.read, tenant-wide).
        if (ParameterEndpoints.Can(actor, "config.read")) destinations = [.. destinations, new("due-notices", "/app/due-notices")];
        // NP-07: the own approval inbox; the same predicate as GET /api/v1/me/notices (every signed-in person who may read and write).
        if (InboxNoticeEndpoints.CanUse(actor)) destinations = [.. destinations, new("approval-inbox", "/app/approval-inbox")];
        // STCW-02: personnel document type catalog (Settings); the same predicate as GET /api/v1/hr/credential-types.
        if (HrEndpoints.Allowed(actor, HrEndpoints.CredentialRead)) destinations = [.. destinations, new("credential-types", "/app/credential-types")];
        // v6 system-lookups/dynamic-fields and system-branding: the same predicate as GET /api/v1/tenant-definitions (config.read, tenant-wide).
        if (TenantDefinitionEndpoints.CanRead(actor)) destinations = [.. destinations, new("system-lookups", "/app/system-lookups"), new("system-branding", "/app/system-branding")];
        // v6 report-builder/saved/scheduled reports: the same predicate as GET /api/v1/reporting/definitions; every result keeps the reader's own rights.
        if (ReportDesignEndpoints.CanUse(actor)) destinations = [.. destinations, new("report-builder", "/app/report-builder")];
        // Read-only role x permission matrix, groups and sign-in security: the same predicate as the user administration page.
        if (MembershipEndpoints.ShowsUserAdministration(actor)) destinations = [.. destinations, new("permission-matrix", "/app/permission-matrix")];
        // IDENTITY-LOCAL-01 WP-D: own account page for every signed-in actor; identity administration for any identity.* read/manage holder;
        // platform-admin (platform.tenant.read) is added or hidden by the tenancy mode in WithTenancy (hidden in SingleTenant unless manage).
        destinations = [.. destinations, new("account", "/app/account")];
        if (IdentityAdministrationEndpoints.ShowsIdentityAdministration(actor)) destinations = [.. destinations, new("identity-admin", "/app/identity-admin")];
        if (PlatformTenancyEndpoints.CanReadPlatform(actor)) destinations = [.. destinations, new("platform-admin", "/app/platform-admin")];
        // 52.01 HR01/HR04/HR05 and 13.05 crew-assignments: the same tenant-wide predicates as GET /api/v1/hr/*.
        if (HrEndpoints.ShowsPeople(actor)) destinations = [.. destinations, new("people-workspace", "/app/people-workspace")];
        if (HrEndpoints.Allowed(actor, "hr.assignment.read")) destinations = [.. destinations, new("crew-assignments", "/app/crew-assignments")];
        // HR-PARTIAL-SCREENS-20261207: the same tenant-wide predicates as GET /api/v1/hr/position-definitions, training-plan, qualification-reviews and dashboard.
        if (HrEndpoints.ShowsPositionCatalog(actor)) destinations = [.. destinations, new("position-definitions", "/app/position-definitions")];
        if (HrEndpoints.ShowsTrainingPlan(actor)) destinations = [.. destinations, new("training-plan", "/app/training-plan")];
        if (HrEndpoints.ShowsQualificationReviews(actor)) destinations = [.. destinations, new("crew-qualification-review", "/app/crew-qualification-review")];
        if (HrEndpoints.ShowsHrDashboard(actor)) destinations = [.. destinations, new("crew-hr-dashboard", "/app/crew-hr-dashboard")];
        // SCREENS-CREW: the same server predicates as the endpoints each screen reads first.
        if (CrewComplianceEndpoints.CompetenceRead(actor)) destinations = [.. destinations, new("competency-pool", "/app/competency-pool"),
            new("competency-management", "/app/competency-management"), new("crew-competence", "/app/crew-competence"), new("ocimf-crew-matrix", "/app/ocimf-crew-matrix")];
        if (CrewPlanningEndpoints.Has(actor, "crew.work_rest.read")) destinations = [.. destinations, new("watchkeeping", "/app/watchkeeping"), new("fatigue-intelligence", "/app/fatigue-intelligence")];
        if (CrewPlanningEndpoints.Has(actor, "crew.emergency_role.read")) destinations = [.. destinations, new("emergency-role-readiness", "/app/emergency-role-readiness")];
        if (CrewPlanningEndpoints.Has(actor, "crew.eligibility.read")) destinations = [.. destinations, new("crew-eligibility", "/app/crew-eligibility")];
        if (CrewPlanningEndpoints.Has(actor, "crew.rotation.read")) destinations = [.. destinations, new("crew-rotation-planner", "/app/crew-rotation-planner")];
        if (OperationalDowntimeEndpoints.CanRead(actor)) destinations = [.. destinations, new("operational-downtime", "/app/operational-downtime")];
        // DEV-105/DEV-106: the same server predicates as the risk endpoints.
        if (RiskAssessmentEndpoints.CanRead(actor)) destinations = [.. destinations, new("risk-assessment", "/app/risk-assessment")];
        if (RiskTemplateEndpoints.CanRead(actor)) destinations = [.. destinations, new("risk-template-library", "/app/risk-template-library")];
        // NP-09: the same predicate as GET /api/v1/hse/risk-starters.
        if (RiskTemplateEndpoints.CanRead(actor) || RiskTemplateEndpoints.CanReadMethods(actor)) destinations = [.. destinations, new("risk-starters", "/app/risk-starters")];
        // DEV-110: same server read authority as the critical spare endpoints (spare.read).
        if (CriticalSpareEndpoints.CanRead(actor)) destinations = [.. destinations, new("critical-spares", "/app/critical-spares")];
        // RAD-005: same server predicate as GET /api/v1/cyber-assets (cyber.asset.read).
        if (CyberAccess.ReadsAssets(actor)) destinations = [.. destinations, new("digital-assets", "/app/digital-assets")];
        // RAD-003-B: same server predicate as GET /api/v1/cyber-resilience and /cyber-restore-tests (cyber.asset.read + cyber.control.read).
        if (CyberAccess.ReadsControls(actor)) destinations = [.. destinations, new("cyber-resilience", "/app/cyber-resilience")];
        // S8 WP-D DEV-107: same server predicate as GET /api/v1/hse/high-risk-work.
        if (HighRiskWorkEndpoints.CanRead(actor)) destinations = [.. destinations, new("high-risk-work", "/app/high-risk-work")];
        // PTW: same server predicate as GET /api/v1/hse/permits (hse.ptw.read).
        if (PermitToWorkEndpoints.CanRead(actor)) destinations = [.. destinations, new("ptw-center", "/app/ptw-center")];
        // S9 WP-B DEV-060/061: same server predicate as GET /api/v1/safety-events (read or report permission).
        if (SafetyEventAccess.Any(actor)) destinations = [.. destinations, new("safety-events", "/app/safety-events")];
        // PS-VDR-AN-01: any vdr.* right (the same rights GET /api/v1/vdr/* check one by one).
        if (VdrEndpoints.Readable(actor)) destinations = [.. destinations, new("vdr", "/app/vdr")];
        // RAD-008-S1: the same server predicate as GET /api/v1/remote-operations/{vessel} (remoteops.read).
        if (RemoteOperationEndpoints.CanRead(actor)) destinations = [.. destinations, new("remote-operations", "/app/remote-operations")];
        // SCREENS-REMAINING-A: the channel page needs the report permission, the code page the equipment read of the register it searches.
        if (SafetyEventAccess.Reporter(actor)) destinations = [.. destinations, new("confidential-reporting", "/app/confidential-reporting")];
        if (TechnicalScreenEndpoints.CanReadAssets(actor)) destinations = [.. destinations, new("qr-asset-scan", "/app/qr-asset-scan")];
        // S9 WP-D DEV-111: same server predicate as /api/v1/drydock-packages.
        if (DrydockEndpoints.CanRead(actor)) destinations = [.. destinations, new("drydock-planning", "/app/drydock-planning")];
        // S10 WP-A DEV-065 / DEV-113: same server predicates as GET /api/v1/data-trust and GET /api/v1/industry-assurance.
        if (DataTrustSignalSource.CanRead(actor)) destinations = [.. destinations, new("data-trust-center", "/app/data-trust-center")];
        if (AssuranceAccess.Reader(actor)) destinations = [.. destinations, new("industry-assurance", "/app/industry-assurance")];
        // SCREENS-SAFETY (13.05 "Emniyet, Risk ve Acil Durum"): the same predicates as the reads behind each screen.
        if (SafetyWorkEndpoints.CanRead(actor)) destinations = [.. destinations, new("safety-inbox", "/app/safety-inbox"), new("safety-workspace", "/app/safety-workspace"),
            new("safety-command", "/app/safety-command"), new("dpa-bridge", "/app/dpa-bridge"), new("masters-command", "/app/masters-command")];
        if (ManagementReviewEndpoints.CanRead(actor)) destinations = [.. destinations, new("management-review", "/app/management-review"), new("management-governance", "/app/management-governance")];
        if (IntegrationDefinitionEndpoints.CanRead(actor, IntegrationPolicy.Connector)) destinations = [.. destinations, new("connector-catalog", "/app/connector-catalog")];
        if (IntegrationDefinitionEndpoints.CanRead(actor, IntegrationPolicy.Mapping)) destinations = [.. destinations, new("integration-mapping", "/app/integration-mapping")];
        // SCREENS-REMAINING-B: the same predicates as the reads of the follow-up list, the recognition page and the rule simulation.
        if (RecommendationEndpoints.CanRead(actor)) destinations = [.. destinations, new("recommendation-inbox", "/app/recommendation-inbox")];
        if (RecognitionEndpoints.CanRead(actor)) destinations = [.. destinations, new("recognition-review", "/app/recognition-review")];
        // REWARD-INCENTIVE-20261207: the same predicate as GET /api/v1/reward-incentive.
        if (RewardEndpoints.CanRead(actor)) destinations = [.. destinations, new("reward-and-incentive", "/app/reward-and-incentive")];
        // PO UAT 05.12.2026 U-01: the same predicates as GET /api/v1/ideas, /api/v1/hse/risk-reviews and /api/v1/safety-events/actions.
        if (IdeaEndpoints.CanRead(actor)) destinations = [.. destinations, new("idea-inbox", "/app/idea-inbox"), new("idea-new", "/app/idea-new"), new("idea-evaluation", "/app/idea-evaluation"),
            new("idea-benefit", "/app/idea-benefit"), new("idea-history", "/app/idea-history")];
        // NP-12: the same predicates as GET /api/v1/purchasing/* and /api/v1/stock/*.
        if (SupplyAccess.ReadsSuppliers(actor)) destinations = [.. destinations, new("supplier-master", "/app/supplier-master")];
        if (SupplyAccess.ReadsStock(actor)) destinations = [.. destinations, new("stock-ledger", "/app/stock-ledger"), new("stock-locations", "/app/stock-locations")];
        if (SupplyAccess.ReadsPurchases(actor)) destinations = [.. destinations, new("purchase-requisitions", "/app/purchase-requisitions"), new("purchase-rfqs", "/app/purchase-rfqs"), new("purchase-orders", "/app/purchase-orders")];
        if (SupplyAccess.ReadsPurchases(actor) || SupplyAccess.Has(actor, CompanyRulePolicy.ReadPermission)) destinations = [.. destinations, new("purchase-approval-limits", "/app/purchase-approval-limits")];
        // NP-13: the same predicates as GET /api/v1/finance/*.
        if (Finance.Reads(actor)) destinations = [.. destinations, new("finance-budgets", "/app/finance-budgets"), new("finance-invoices", "/app/finance-invoices")];
        if (SupplyAccess.Has(actor, FinancePolicy.PortalPermission)) destinations = [.. destinations, new("supplier-portal-links", "/app/supplier-portal-links")];
        if (Finance.Reads(actor) || SupplyAccess.Has(actor, CompanyRulePolicy.ReadPermission)) destinations = [.. destinations, new("finance-settings", "/app/finance-settings")];
        // NP-14: the same predicate as GET /api/v1/payroll/*; wage data needs payroll.read.
        if (Payroll.Reads(actor)) destinations = [.. destinations, new("payroll", "/app/payroll"), new("payroll-expenses", "/app/payroll-expenses"), new("payroll-allotments", "/app/payroll-allotments"), new("wage-scales", "/app/wage-scales")];
        if (RiskAssessmentEndpoints.CanRead(actor)) destinations = [.. destinations, new("risk-register", "/app/risk-register"), new("risk-periodic-review", "/app/risk-periodic-review"),
            new("risk-control-matrix", "/app/risk-control-matrix")];
        if (SafetyEventAccess.Reader(actor)) destinations = [.. destinations, new("action-plan", "/app/action-plan")];
        // UAT5 design 004: the same predicate as GET /api/v1/hse/safety-register (any one of its module reads).
        if (SafetyRegisterEndpoints.CanRead(actor)) destinations = [.. destinations, new("safety-register", "/app/safety-register")];
        if (RegulatoryScreenEndpoints.CanOpen(actor) && LifecycleApplicabilityEndpoints.Evaluate(actor)) destinations = [.. destinations, new("future-regulation-sandbox", "/app/future-regulation-sandbox")];
        // 54.03: the step view has no company scope of its own; every list in it keeps the rule of its module.
        if (WorkflowEndpoints.CanRead(actor)) destinations = [.. destinations, new("workflow-engine", "/app/workflow-engine")];
        if (MocEndpoints.CanRead(actor)) destinations = [.. destinations, new("management-of-change", "/app/management-of-change")];
        if (TechnicalScreenEndpoints.CanReadAssets(actor)) destinations = [.. destinations, new("emergency-readiness", "/app/emergency-readiness")];
        if (SafetyInsightEndpoints.CanReadControls(actor)) destinations = [.. destinations, new("safety-barrier-health", "/app/safety-barrier-health")];
        if (SafetyInsightEndpoints.CanReadFleet(actor)) destinations = [.. destinations, new("safety-performance", "/app/safety-performance"),
            new("fleet-risk-clusters", "/app/fleet-risk-clusters"), new("fleet-learning", "/app/fleet-learning")];
        if (SafetyInsightEndpoints.CanReadStatus(actor)) destinations = [.. destinations, new("fleet-control-tower", "/app/fleet-control-tower"), new("safety-intelligence", "/app/safety-intelligence")];
        if (SafetyInsightEndpoints.CanReadImpact(actor)) destinations = [.. destinations, new("my-safety-impact", "/app/my-safety-impact")];
        // SCREENS-REPORTS: executive-dashboard endpoint predicate; the report library and metric catalog open with it.
        if (ExecutiveDashboardEndpoints.CanRead(actor)) destinations = [.. destinations, new("executive-dashboard", "/app/executive-dashboard"),
            new("analytics-reports", "/app/analytics-reports"), new("metric-catalog", "/app/metric-catalog")];
        // SCREENS-COMMAND: the same predicate as GET /api/v1/command-dashboards/{screen}; an entry grants no authority.
        destinations = [.. destinations, .. CommandDashboards.Screens.Where(s => CommandDashboardEndpoints.CanOpen(actor, s)).Select(s => new NavigationDto(s.Id, "/app/" + s.Id))];
        // SCREENS-COMPLIANCE-1: the same predicate as GET /api/v1/regulatory-screens/{screen}.
        if (RegulatoryScreenEndpoints.CanOpen(actor)) destinations = [.. destinations,
            new("regulatory-library", "/app/regulatory-library"), new("compliance-workspace", "/app/compliance-workspace"), new("regulatory-control", "/app/regulatory-control"),
            new("unified-regulatory", "/app/unified-regulatory"), new("regulatory-coverage-matrix", "/app/regulatory-coverage-matrix"), new("requirement-master", "/app/requirement-master"),
            new("regulatory-trace", "/app/regulatory-trace"), new("applicability", "/app/applicability"), new("regulatory-source-governance", "/app/regulatory-source-governance"),
            new("ism-requirements", "/app/ism-requirements"), new("ism-atomic", "/app/ism-atomic"), new("ism-complete-map", "/app/ism-complete-map"),
            new("solas-control", "/app/solas-control"), new("solas-chapters", "/app/solas-chapters"), new("stcw-control", "/app/stcw-control"),
            new("mlc-control", "/app/mlc-control"), new("marpol-control", "/app/marpol-control"), new("regulatory-corpus", "/app/regulatory-corpus"),
            new("regulatory-schema", "/app/regulatory-schema"), new("regulatory-change-register", "/app/regulatory-change-register"), new("regulatory-versioning", "/app/regulatory-versioning"),
            new("regulatory-impact", "/app/regulatory-impact"), new("regulatory-change-radar", "/app/regulatory-change-radar"),
            new("why-engine", "/app/why-engine"), new("operational-control-library", "/app/operational-control-library"), new("verification-gates", "/app/verification-gates"),
            new("applicability-rule-builder", "/app/applicability-rule-builder")];
        // NP-11: offered to the holders of a permission here; WithOwn offers it to a person who has an own appraisal to see.
        if (CrewAppraisalEndpoints.Offered(actor)) destinations = [.. destinations, new("crew-appraisals", "/app/crew-appraisals")];
        // NP-06: the same predicate as GET /api/v1/crew-self-service/reviews.
        if (CrewSelfServiceEndpoints.Reviews(actor)) destinations = [.. destinations, new("self-service-reviews", "/app/self-service-reviews")];
        if (CrewAppraisalEndpoints.ReadsTemplates(actor)) destinations = [.. destinations, new("appraisal-templates", "/app/appraisal-templates")];
        // NP-11: the same predicate as GET /api/v1/sms-reviews.
        if (SmsReviewEndpoints.Reads(actor)) destinations = [.. destinations, new("master-sms-review", "/app/master-sms-review")];
        // NP-05: the same predicates as GET /api/v1/emissions/reports and /factor-sets.
        if (EmissionEndpoints.ReadsReports(actor)) destinations = [.. destinations, new("emissions", "/app/emissions")];
        if (EmissionEndpoints.ReadsFactors(actor)) destinations = [.. destinations, new("emission-factors", "/app/emission-factors")];
        // RAD-012: the same predicate as GET /api/v1/emission-applicability.
        if (EmissionApplicabilityEndpoints.CanRead(actor)) destinations = [.. destinations, new("emission-applicability", "/app/emission-applicability")];
        if (CertificateReader.Read(actor)) destinations = [.. destinations,
            new("certificate-command-center", "/app/certificate-command-center"), new("renewal-workflow", "/app/renewal-workflow"),
            // DEV-104/DEV-112: same server read authority as their endpoints (certificate.read).
            new("pre-survey-checklist", "/app/pre-survey-checklist"), new("survey-planner", "/app/survey-planner")];
        if (actor.CanReadTug) destinations = [.. destinations, new("tug-command", "/app/tug-command"), new("tug-job-board", "/app/tug-job-board"), new("tug-job-intake", "/app/tug-job-intake"),
            // S7 WP-B DEV-083..086: assignment, readiness gate, tow equipment and crew readiness screens.
            new("tug-assignment", "/app/tug-assignment"), new("tug-readiness", "/app/tug-readiness"), new("tug-equipment-readiness", "/app/tug-equipment-readiness"), new("tug-crew-readiness", "/app/tug-crew-readiness"), new("tug-weather", "/app/tug-weather"),
            // S8 WP-D DEV-087/088: towage plan and towage risk & briefing screens.
            new("towage-plan", "/app/towage-plan"), new("towage-risk-briefing", "/app/towage-risk-briefing"),
            // S9 WP-D DEV-089/090: towage execution console and tug daily log (same CanReadTug predicate as the endpoints).
            new("towage-execution", "/app/towage-execution"), new("tug-daily-log", "/app/tug-daily-log"),
            // S10 WP-B DEV-091/092/119: operation history, offline operations and demo journey (same CanReadTug predicate).
            new("tug-operation-history", "/app/tug-operation-history"), new("tug-operations-offline", "/app/tug-operations-offline"), new("tug-demo-journey", "/app/tug-demo-journey")];
        if (actor.CanSeeShip) {
            if (ShipOperationsEndpoints.CanRead(actor,"Fuel")) destinations = [.. destinations,new("fuel-bunker-log","/app/fuel-bunker-log")];
            if (ShipOperationsEndpoints.CanRead(actor,"Port")) destinations = [.. destinations,new("port-activity-sof","/app/port-activity-sof")];
            if (DailyOperationsEndpoints.CanRead(actor,"Noon")) destinations = [.. destinations,new("noon-report","/app/noon-report")];
            if (DailyOperationsEndpoints.CanRead(actor,"Deck")) destinations = [.. destinations,new("deck-daily-log","/app/deck-daily-log")];
            if (DailyOperationsEndpoints.CanRead(actor,"Engine")) destinations = [.. destinations,new("engine-daily-log","/app/engine-daily-log")];
        }
        return actor.CanReadRegulatory ? [.. destinations, new("sources", "/app/sources"), new("requirements", "/app/requirements")] : destinations;
    }
    // UAT5 role landing (PO menu v2 sheet: "Rol panoları ... Bugün ekranının rol görünümü; kişi kendi panosuna doğrudan iner").
    // Role bundle (13.03 role sections) -> its role views of menu v2, in preference order. Bundles are tried in catalog order
    // (MembershipRoleBundles.All); the first view the caller's own projection grants wins. Presentation only: it grants nothing.
    internal static readonly IReadOnlyDictionary<string, string[]> RoleLandings = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["master"] = ["master-dashboard", "masters-command"],
        ["tug-master"] = ["tug-job-board", "tug-command"],
        ["dpa-hseq"] = ["dpa-dashboard", "safety-command", "safety-events"],
        ["chief-engineer"] = ["chief-engineer-dashboard", "technical-workspace"],
        ["crew-oow"] = ["crew-dashboard"],
        ["shore-ops"] = ["fleet-dashboard", "production-home"],
        ["regulatory-assurance"] = ["auditor-dashboard", "compliance-workspace"],
        ["tenant-admin"] = ["admin-dashboard"],
        ["read-only"] = [],
    };
    public static string? Landing(TrustedActor actor, NavigationDto[] destinations)
    {
        var roles = ReportDesignEndpoints.RoleCodes(actor).ToHashSet(StringComparer.Ordinal);
        var granted = destinations.Select(d => d.Key).ToHashSet(StringComparer.Ordinal);
        return MembershipRoleBundles.Codes.Where(roles.Contains).SelectMany(code => RoleLandings.GetValueOrDefault(code, [])).FirstOrDefault(granted.Contains);
    }

    // IDENTITY-LOCAL-01 WP-D: the platform-admin entry also depends on the stored tenancy mode and operator tenant (one row read, only
    // when the actor holds a platform read permission).
    internal static async Task<NavigationDto[]> WithTenancy(HttpContext http, TrustedActor actor, NavigationDto[] destinations) =>
        destinations.Any(d => d.Key == "platform-admin") && !await PlatformTenancyEndpoints.ShowsPlatformAdministrationAsync(http, actor)
            ? [.. destinations.Where(d => d.Key != "platform-admin")] : destinations;

    private static NavigationDto[] BaseDestinations(TrustedActor actor) =>
        actor.TenantWideRead || actor.TenantWideManage
            // MD-01: the vessel and tug definitions list (Tanımlamalar) sits with the company list: tenant-wide readers and managers.
            ? [new("today", "/app/today"), new("companies", "/app/companies"), new("fleet", "/app/fleet"), new("vessel-registry", "/app/vessel-registry"),
                new("fleet-groups", "/app/fleet-groups"), new("vessel-types", "/app/vessel-types"), new("part-catalog", "/app/part-catalog"),
                // MD-03: the tenant training type catalog (Tanımlamalar), same readers and managers.
                new("training-types", "/app/training-types"),
                // MD-03: the tenant equipment type catalog (Tanımlamalar), same readers and managers.
                new("equipment-types", "/app/equipment-types"),
                // SET-01: the first-time setup checklist, same predicate as GET /api/v1/setup-checklist.
                new("setup-checklist", "/app/setup-checklist")]
            : [new("today", "/app/today"), new("fleet", "/app/fleet")];

    private static readonly string[] SearchQueryKeys = ["q", "offset", "limit"];
    internal static bool SearchQueryClosed(IQueryCollection query) =>
        query.All(p => SearchQueryKeys.Contains(p.Key, StringComparer.OrdinalIgnoreCase) && p.Value.Count == 1);

    public static void MapWorkspace(this IEndpointRouteBuilder app)
    {
        app.MapWorkspaceContext();
        app.MapWorkspaceLenses();
        app.MapWorkspaceBadges();
        app.MapGet("/api/v1/workspace", async (HttpContext http, ActorResolver actors, SecurityAudit audit) =>
        {
            // An account without a membership has no database scope either.
            if (actors.Resolve(http.User) is not { } actor) return Results.Json(new { code = "permission_denied" }, statusCode: 403);
            var db = http.RequestServices.GetRequiredService<PoseidonDbContext>();
            http.Response.Headers.CacheControl = "no-store";
            // DEV-022: the menu projection has no selector; a client tenant/role/vessel hint is rejected.
            if (http.Request.Query.Count != 0)
            {
                await audit.WriteAsync(http, "WorkspaceRead", "Invalid");
                return Results.BadRequest(new { code = "invalid_request" });
            }
            // NP-11: without the directory right only the person with an own appraisal to see gets an answer, and only that entry.
            if (!actor.CanRead)
            {
                var own = await CrewSelfServiceEndpoints.WithProfile(db, actor, await CrewAppraisalEndpoints.OwnOnly(db, actor, http.RequestAborted), http.RequestAborted);
                await audit.WriteAsync(http, "WorkspaceRead", own.Length > 0 ? "Success" : "Denied");
                return own.Length > 0 ? Results.Ok(new WorkspaceDto(own, false, false, null)) : Results.Json(new { code = "permission_denied" }, statusCode: 403);
            }
            await audit.WriteAsync(http, "WorkspaceRead", "Success");
            var destinations = await CrewSelfServiceEndpoints.WithProfile(db, actor, await CrewAppraisalEndpoints.WithOwn(db, actor, await WithTenancy(http, actor, Destinations(actor)), http.RequestAborted), http.RequestAborted);
            return Results.Ok(new WorkspaceDto(destinations, actor.CanSearch, actor.CanWriteRegulatory, Landing(actor, destinations)));
        }).RequireAuthorization().WithName("GetWorkspace").Produces<WorkspaceDto>().Produces(400).Produces(401).Produces(403).Produces(503);

        app.MapGet("/api/v1/workspace/search", async (HttpContext http, ActorResolver actors, PoseidonDbContext db, SecurityAudit audit, string? q, int? offset, int? limit) =>
        {
            var actor = actors.Resolve(http.User)!;
            if (!actor.CanSearch)
            {
                await audit.WriteAsync(http, "WorkspaceSearch", "Denied");
                return Results.StatusCode(403);
            }
            // DEV-022: closed query union (65.03 paragraph 170; 54.02 IAM_READ_V1 paragraph 13347 "unknown filter 400"). A tenant, vessel,
            // role, mode or permission selector is never an authority input and is rejected, not ignored.
            if (!SearchQueryClosed(http.Request.Query) || q is { Length: > 100 } || q?.Any(char.IsControl) == true || offset is < 0 or > 100000 || limit is < 1 or > 25)
            {
                await audit.WriteAsync(http, "WorkspaceSearch", "Invalid");
                return Results.BadRequest(new { code = "invalid_search" });
            }
            var search = q?.Trim() ?? "";
            var folded = search.ToLowerInvariant();
            var skip = offset ?? 0;
            var take = limit ?? 25;
            // Stable ordinal destination order, followed by Code/Id vessel order. No total count.
            // Destinations are matched in memory AFTER the scope projection (Destinations(actor)), by route
            // key or TR/EN display label with Turkish-aware folding; a hidden destination's label never
            // participates, so it is indistinguishable from no match.
            var needle = WorkspaceDestinationLabels.Fold(search);
            var destinations = (await CrewSelfServiceEndpoints.WithProfile(db, actor, await CrewAppraisalEndpoints.WithOwn(db, actor, await WithTenancy(http, actor, Destinations(actor)), http.RequestAborted), http.RequestAborted)).Where(x => search == "" || WorkspaceDestinationLabels.Matches(x.Key, needle))
                .Select(x => new SearchItemDto(x.Key, x.Href, x.Key, "Destination")).ToArray();
            var vesselSkip = Math.Max(0, skip - destinations.Length);
            // Scope is applied before matching and pagination, so hidden vessels never influence
            // matches, ordering, hasMore or the page boundary. Matching is case-insensitive via SQL
            // lower(); known limitation: lower() follows the database collation/ctype, so Turkish
            // dotted/dotless I and diacritics are not folded for vessel code/name (destinations are).
            var rows = await actor.Scope(db.Vessels.AsNoTracking())
                .Where(x => folded == "" || x.Code.ToLower().Contains(folded) || x.Name.ToLower().Contains(folded))
                .OrderBy(x => x.Code).ThenBy(x => x.Id).Skip(vesselSkip).Take(take + 1)
                .Select(x => new { x.Id, x.Code, x.Name, x.Kind }).ToArrayAsync(http.RequestAborted);
            var candidates = new List<SearchItemDto>();
            // Keep the destination/vessel boundary explicit, including pages inside either partition.
            for (var index = Math.Min(skip, destinations.Length); index < destinations.Length; index++)
                candidates.Add(destinations[index]);
            foreach (var row in rows)
                candidates.Add(new(row.Id.ToString(), $"/app/fleet/{row.Id}", row.Code + " · " + row.Name, row.Kind.ToString()));
            await audit.WriteAsync(http, "WorkspaceSearch", "Success");
            return Results.Ok(new PageDto<SearchItemDto>(candidates.GetRange(0, Math.Min(take, candidates.Count)).ToArray(), skip, take, candidates.Count > take));
        }).RequireAuthorization("DirectoryRead").WithName("SearchWorkspace").Produces<PageDto<SearchItemDto>>().Produces(400).Produces(401).Produces(403).Produces(503);
    }
}
