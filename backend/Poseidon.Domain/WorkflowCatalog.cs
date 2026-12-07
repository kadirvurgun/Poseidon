namespace Poseidon.Domain;

// One decision the owning module really takes. Permission null: the module asks for a duty appointment on the vessel instead.
// HumanOnly: the module refuses an automation account. Excluded: the people the module refuses for this decision.
// After: steps the module wants first. Outcomes: the decisions the module can record.
public sealed record WorkflowStep(string Code, string? Permission, bool Appointment, bool HumanOnly, string[] Excluded, string[] After, string[] Outcomes);
// Type: ENUM, BOOLEAN or INTEGER. Values: the owner's own vocabulary without "unknown"; an unknown value is never compared.
public sealed record WorkflowField(string Key, string Type, string[] Values);
// Section: the existing work list that holds the waiting records. null: this package reads them itself, or they are shown on the owner screen only.
public sealed record WorkflowSubject(string Code, string Group, string Screen, string[] Waiting, string? Section, bool OwnQueue, bool Definable, WorkflowStep[] Steps, WorkflowField[] Fields);

// 54.03 §3 and §17: the approval steps that exist in the code today, written down once. This list describes; it controls nothing. The owning
// module keeps its own rule and its own check. Confidential safety reports and their investigation are left out on purpose.
public static class WorkflowCatalog
{
    public const string Author = "AUTHOR", Submitter = "SUBMITTER", EarlierDecider = "EARLIER_DECIDER", ActionOwner = "ACTION_OWNER";
    public const string Approve = "APPROVE", Return = "RETURN", Reject = "REJECT", Enum = "ENUM", Boolean = "BOOLEAN", Integer = "INTEGER";
    public const string Definition = "WORKFLOW_DEFINITION";
    // UAT-WF-02 risk-based routing (54.03 §4 paragraphs 134-148; 50.01 paragraph 38): the highest residual rank of the published risk method
    // lookup. Ranks are method-defined; there is no universal LOW/HIGH. A missing method or rating is UNKNOWN and stops a condition on it.
    public const string ResidualRiskRank = "residual_risk_rank";
    private static readonly string[] Writers = [Author, Submitter], Two = [Approve, Return], Three = [Approve, Return, Reject], YesNo = [Approve, Reject], Only = [Approve];
    private static WorkflowStep Step(string code, string permission, string[] excluded, string[] outcomes, params string[] after) => new(code, permission, false, true, excluded, after, outcomes);
    private static string[] Known(string[] values) => [.. values.Where(v => v != "UNKNOWN")];

    public static readonly WorkflowSubject[] Subjects =
    [
        new("RISK_ASSESSMENT", "SAFETY", "risk-assessment", [RiskPolicy.InReview], "risk_reviews", false, true, [Step("DECISION", "hse.risk.approve", Writers, Two)],
            [new("work_type", Enum, RiskPolicy.WorkTypes), new("stop_work_required", Boolean, []), new(ResidualRiskRank, Integer, [])]),
        new("RISK_TEMPLATE", "SAFETY", "risk-template-library", [RiskPolicy.InReview], null, true, true, [Step("DECISION", "hse.risk_template.publish", Writers, Two)], [new("work_type", Enum, RiskPolicy.WorkTypes)]),
        new("MANAGEMENT_OF_CHANGE", "SAFETY", "management-of-change", [MocPolicy.InReview], null, true, true,
            [.. MocPolicy.ReviewTypes.Select(t => Step(t, MocPolicy.ReviewPermission, [Author, Submitter, EarlierDecider], Three)), Step("DECISION", MocPolicy.ApprovePermission, [Author, Submitter, EarlierDecider], Three, MocPolicy.ReviewTypes)],
            [new("change_type", Enum, MocPolicy.Types), new("temporary", Boolean, []), new(ResidualRiskRank, Integer, [])]),
        new("TOWAGE_PLAN", "OPERATIONS", "towage-plan", ["IN_REVIEW"], "towage_plans_in_review", false, true, [new("DECISION", null, true, true, Writers, [], Two)], []),
        new("TUG_DAILY_LOG", "OPERATIONS", "tug-daily-log", ["SUBMITTED"], null, false, true, [new("DECISION", null, true, true, Writers, [], Two)], []),
        new("DECK_LOG", "OPERATIONS", "deck-daily-log", ["PENDING"], "deck_log_reviews", false, true, [new("DECISION", "daily.deck.review", true, true, [Author], [], Two)], []),
        new("ENGINE_LOG", "OPERATIONS", "engine-daily-log", ["PENDING"], "engine_log_reviews", false, true, [new("DECISION", "daily.engine.review", true, true, [Author], [], Two)], []),
        new("MAINTENANCE_POSTPONEMENT", "TECHNICAL", "maintenance", [MaintenancePostponementPolicy.Requested], "postponements_requested", false, true, [Step("DECISION", "maintenance.postponement.decide", [Submitter], YesNo)],
            [new("criticality", Enum, EquipmentCriticality.Declared), new("extension_days", Integer, [])]),
        new("SERVICE_REPORT", "TECHNICAL", "service-engineer-report", [ServiceReportPolicy.Submitted], "service_reports_submitted", false, true, [Step("DECISION", ServiceReportPolicy.VerifyPermission, Writers, Two)], []),
        new("DEFECT_CLOSURE", "TECHNICAL", "defects", ["COMPUTED"], null, false, true, [Step("VERIFY", "defect.verify", [ActionOwner], Only), Step("EFFECTIVENESS", "defect.effectiveness", [ActionOwner], Two, "VERIFY"),
            Step("CLOSE", "defect.close", [ActionOwner], Only, "EFFECTIVENESS")], []),
        new("CERTIFICATE_RENEWAL", "COMPLIANCE", "renewal-workflow", [CertificateRenewalWorkflow.IssuedUnverified, CertificateRenewalWorkflow.Verified], "certificate_renewals_open", false, true,
            [Step("VERIFY", "certificate.renewal.verify", [Author], Only), Step("COMPLETE", "certificate.renewal.complete", [Author, EarlierDecider], Only, "VERIFY")], []),
        new("CYBER_CONTROL", "COMPLIANCE", "cyber-control", [CyberControlPolicy.InReview], "cyber_controls_review", false, true, [Step("DECISION", CyberControlPolicy.ApprovePermission, Writers, Three)],
            [new("likelihood", Enum, Known(CyberControlPolicy.Likelihoods)), new("exposure", Enum, Known(CyberControlPolicy.Exposures)), new("safety_impact", Enum, Known(CyberControlPolicy.Impacts))]),
        new("LEAVE_REQUEST", "PEOPLE", "people-workspace", ["Submitted"], null, true, true, [Step("DECISION", "hr.leave.approve", Writers, YesNo)], [new("declared_minutes", Integer, [])]),
        new("LEAVE_CANCELLATION", "PEOPLE", "people-workspace", ["CancelRequested"], null, true, true, [Step("DECISION", "hr.leave.cancel.approve", [Submitter], YesNo)], []),
        new("EMPLOYMENT_CONTRACT", "PEOPLE", "people-workspace", ["InReview"], null, true, true, [Step("EVIDENCE", "hr.contract.verify", [Author], Two), Step("DECISION", "hr.contract.activate", [Author], Three, "EVIDENCE")], []),
        new("EMPLOYMENT_TRANSFER", "PEOPLE", "people-workspace", ["InReview", "PartlyApproved"], null, true, true,
            [Step("SOURCE_SIDE", "hr.transfer.approve", [Author, EarlierDecider], Three), Step("TARGET_SIDE", "hr.transfer.approve", [Author, EarlierDecider], Three)], []),
        new("EMPLOYMENT_EXIT", "PEOPLE", "people-workspace", ["InReview"], null, true, true, [Step("DECISION", "hr.employment.approve", [Author], Three)], []),
        new("SHIFT_ROSTER", "PEOPLE", "people-workspace", ["InReview"], null, true, true, [Step("DECISION", "hr.shift.roster.approve", [Author], Two)], []),
        new("PARAMETER_CHANGE", "ADMINISTRATION", "tenant-configuration", ["PENDING"], "parameter_decisions_pending", false, true, [Step("DECISION", "config.approve", [Author], YesNo)], []),
        new("CONNECTOR_DEFINITION", "ADMINISTRATION", "connector-catalog", [IntegrationPolicy.InReview], null, true, true, [Step("DECISION", IntegrationPolicy.ConnectorApprove, Writers, Three)],
            [new("criticality", Enum, IntegrationPolicy.Criticalities), new("direction", Enum, IntegrationPolicy.Directions)]),
        new("MAPPING_DEFINITION", "ADMINISTRATION", "integration-mapping", [IntegrationPolicy.InReview], null, true, true, [Step("DECISION", IntegrationPolicy.MappingApprove, Writers, Three)],
            [new("target_schema", Enum, IntegrationPolicy.TargetSchemas)]),
        // A definition about the approval of definitions could describe its own release, so it cannot be written.
        new(Definition, "ADMINISTRATION", "workflow-engine", [IntegrationPolicy.InReview], null, true, false, [Step("DECISION", WorkflowPolicy.ApprovePermission, Writers, Three)], []),
    ];
    private static readonly Dictionary<string, WorkflowSubject> ByCode = Subjects.ToDictionary(s => s.Code, StringComparer.Ordinal);
    public static WorkflowSubject? Find(string? code) => code != null ? ByCode.GetValueOrDefault(code) : null;
    public static WorkflowSubject? Definable(string? code) => Find(code) is { Definable: true } s ? s : null;
    public static string[] DefinableCodes => [.. Subjects.Where(s => s.Definable).Select(s => s.Code)];
}
