using System.Globalization;
using System.Text.Json;
using Poseidon.Domain;
using Microsoft.EntityFrameworkCore;
using Poseidon.Persistence;

namespace Poseidon.Api;

public sealed record AuditRecordDto(Guid Id, DateTimeOffset OccurredAt, string? ActorReference, string ActorType,
    string Action, string EntityType, Guid? ResourceId, Guid? VesselId, string? CapabilityContext, string? RoleContext,
    string? ChangeSummary, uint? BeforeVersion, uint? AfterVersion, long? BeforeRevision, long? AfterRevision, string? ReasonStatus,
    string? CorrelationId, string MetadataStatus, string? RevisionHref,
    // U-15 (PO UAT 05.12.2026): stable codes the screen maps to localized labels. No persisted person name exists for an
    // account yet, so the actor is described by a closed kind instead of a raw id: System, CurrentUser, TenantUser, UnknownUser,
    // or Withheld (UAT5: a safety-event reporter or an anonymous idea sender; actor, role, capability and correlation are null).
    string EntityCode = "unknown", string ActorDisplay = "UnknownUser");
public sealed record TugAuditRevisionDto(Guid JobId, long Revision, string JobNumber, string SourceVersion, DateTimeOffset SavedAt, string Provenance,
    DateTimeOffset? RequestedStart, DateTimeOffset? RequestedEnd, string? RequiredBollardPull, int? RequiredTugCount, string? JobType, string? Priority, Guid? OwnerRoleReference);
public sealed record AuditEvidenceDto(string Kind, RegulatoryRevisionDto? Profile, RegisterRevisionDto? Register, TugAuditRevisionDto? Tug = null);
public sealed record AuditPageDto(AuditRecordDto[] Items, int Total, int Limit, string? NextCursor);
// QA-062 remainder: a person to filter the history by. Only names this reader may see (personnel-link readers, the crew identity policy); Incomplete as in the user search.
public sealed record AuditPersonDto(Guid AccountId, string DisplayName);
public sealed record AuditPersonPageDto(AuditPersonDto[] Items, bool Incomplete);

// AUDIT-TRACE-01 / T-S1-004. Security events and internal receipt rows are deliberately not a log viewer.
public static class AuditHistoryEndpoints
{
    // UAT2 T37 (07.12.2026): defect lifecycle steps, review decisions and returns, and confidential identity reads were already
    // written by the audited SaveChanges path (AuditMetadata closed projections) but never offered here.
    // UAT5 (B-02, UAT-SEC-05, 07.12.2026): work permits and SIMOPS reviews, risk assessments/templates/methods, the safety event
    // itself, MOC, work orders, tug readiness decisions, ideas, saved reports, tenant definitions and the core HR records are
    // added. Each family needs its module's own read right and the module's own record scope; the reporter of a safety event
    // and the sender of an anonymous idea are never named (actor, role, capability and correlation are withheld for those rows).
    // Identity vault rows, reporter follow-up messages and HR state-change rows (whose subject kind is not on the audit row)
    // stay out.
    private static readonly string[] DefectTypes = [nameof(Defect), nameof(DefectRevision), nameof(DefectLifecycle), nameof(DefectLifecycleRecord)];
    private static readonly string[] SafetyReviewTypes = [nameof(SafetyEventTriage), nameof(SafetyInvestigation), nameof(SafetyInvestigationRevision), nameof(SafetyInvestigationDecision)];
    private static readonly string[] WorkflowTypes = [nameof(WorkflowTask), nameof(WorkflowInstanceEvent), nameof(WorkflowDefinitionDecision), nameof(WorkflowSettingDecision)];
    private static readonly string[] PermitTypes = [nameof(WorkPermit), nameof(WorkPermitEvent), nameof(WorkPermitIsolation), nameof(WorkPermitGasReading), nameof(SimopsReview), nameof(SimopsReviewEvent)];
    private static readonly string[] RiskTypes = [nameof(RiskAssessment), nameof(RiskAssessmentRevision), nameof(RiskAssessmentDecision), nameof(RiskAssessmentAcknowledgement), nameof(RiskPeriodicReview)];
    private static readonly string[] RiskTemplateTypes = [nameof(RiskTemplate), nameof(RiskTemplateRevision), nameof(RiskTemplateDecision), nameof(RiskTemplateSuggestion)];
    internal static readonly string[] SafetyEventTypes = [nameof(SafetyEvent), nameof(SafetyEventRevision)];
    private static readonly string[] MocTypes = [nameof(MocRecord), nameof(MocRevision), nameof(MocDecision), nameof(MocVessel), nameof(MocImpactAssessment), nameof(MocStep)];
    private static readonly string[] WorkOrderTypes = [nameof(WorkOrder), nameof(WorkOrderRevision), nameof(WorkOrderExecution), nameof(WorkOrderExecutionRevision)];
    internal static readonly string[] IdeaTypes = [nameof(IdeaRecord), nameof(IdeaEvent), nameof(IdeaEvaluation)];
    private static readonly string[] ReportTypes = [nameof(ReportDefinition), nameof(ReportSchedule), nameof(ReportRun)];
    // HR rows are tenant-person data: each type needs its own HR read right with tenant-wide scope (HrEndpoints.Allowed).
    internal static readonly IReadOnlyDictionary<string, string> HrTypes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [nameof(Person)] = "hr.person.read", [nameof(PersonFieldRevision)] = "hr.person.read", [nameof(Employment)] = "hr.employment.read",
        [nameof(HrExitPlan)] = "hr.employment.read", [nameof(HrPlacement)] = "hr.employment.read", [nameof(HrAssignment)] = "hr.assignment.read",
        [nameof(HrLeaveRequest)] = "hr.leave.read", [nameof(HrLeaveBalanceEntry)] = "hr.leave.read", [nameof(HrAbsence)] = "hr.absence.read",
        [nameof(HrContract)] = "hr.contract.read", [nameof(HrTransfer)] = "hr.transfer.read", [nameof(HrDepartment)] = "hr.organization.read",
        [nameof(HrRuleSet)] = "hr.rule.read", [nameof(HrShiftTemplate)] = "hr.shift.template.read", [nameof(HrShiftRoster)] = "hr.shift.roster.read",
    };
    internal static readonly string[] Types = [nameof(Tenant), nameof(Company), nameof(Vessel), nameof(VesselProfile),
        nameof(TugJob), nameof(TugJobRevision), nameof(TugAssignment), nameof(TugDraftPlan), nameof(TugDraftPlanRevision), nameof(TugDraftPlanTug), nameof(TugProfile), nameof(RegulatoryDraft), nameof(RegulatoryDraftRevision), nameof(RegisterDraft), nameof(RegisterRevision), nameof(FileStage), nameof(StoredFile),
        .. DefectTypes, .. SafetyReviewTypes, nameof(SafetyEventIdentityAccess), .. WorkflowTypes, nameof(IntegrationDefinitionDecision),
        .. PermitTypes, .. RiskTypes, .. RiskTemplateTypes, nameof(RiskMethod), .. SafetyEventTypes, .. MocTypes, .. WorkOrderTypes, nameof(TugReadinessDecision),
        .. IdeaTypes, .. ReportTypes, nameof(TenantDefinition), .. HrTypes.Keys];
    public static void MapAuditHistory(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/audit").RequireAuthorization("AuditRead");
        group.MapGet("", List).WithName("GetAuditHistory").Produces<AuditPageDto>().Produces(400).Produces(401).Produces(403).Produces(503);
        group.MapGet("/people", People).WithName("GetAuditPeople").Produces<AuditPersonPageDto>().Produces(400).Produces(401).Produces(403);
        group.MapGet("/{id:guid}", Detail).WithName("GetAuditRecord").Produces<AuditRecordDto>().Produces(400).Produces(401).Produces(403).Produces(404).Produces(503);
        group.MapGet("/{id:guid}/revision", Revision).WithName("GetAuditRevision").Produces<AuditEvidenceDto>().Produces(400).Produces(401).Produces(403).Produces(404).Produces(503);
    }

    private static TrustedActor Actor(HttpContext h) => h.RequestServices.GetRequiredService<ActorResolver>().Resolve(h.User)!;
    private static async Task<IQueryable<AuditEvent>> Scoped(PoseidonDbContext db, TrustedActor actor, CancellationToken ct)
    {
        // Tenant filter is explicit as well as in EF. Apply every restriction before count, paging or detail.
        var rows = db.AuditEvents.AsNoTracking().Where(x => x.TenantId == actor.TenantId && Types.Contains(x.EntityType));
        if (!actor.CanReadAudit) return rows.Where(_ => false);
        if (!(actor.TenantWideRead || actor.TenantWideManage))
        {
            var ids = actor.VesselGrants.Select(x => x.VesselId).ToArray();
            rows = rows.Where(x => x.VesselId != null && ids.Contains(x.VesselId.Value));
        }
        // Catalog identifiers and source lineage require the same capability as the actual resource.
        if (!actor.CanReadRegulatory) rows = rows.Where(x => x.EntityType != nameof(RegisterDraft) && x.EntityType != nameof(RegisterRevision));
        if (!actor.Permissions.Contains("file.read")) rows = rows.Where(x => x.EntityType != nameof(FileStage) && x.EntityType != nameof(StoredFile));
        var modeIds = actor.Scope(db.Vessels).Select(v => v.Id);
        rows = rows.Where(x => x.VesselId == null || modeIds.Contains(x.VesselId.Value));
        // Each module's rows need that module's own read permission, exactly as the record itself.
        if (!actor.Permissions.Contains("defect.read")) rows = rows.Where(x => !DefectTypes.Contains(x.EntityType));
        if (!actor.Permissions.Contains("hse.safety_event.read")) rows = rows.Where(x => !SafetyReviewTypes.Contains(x.EntityType) && x.EntityType != nameof(SafetyEventIdentityAccess));
        if (!actor.Permissions.Contains("hse.safety_event.identity.read")) rows = rows.Where(x => x.EntityType != nameof(SafetyEventIdentityAccess));
        if (!actor.Permissions.Contains("workflow.read")) rows = rows.Where(x => !WorkflowTypes.Contains(x.EntityType));
        if (!actor.Permissions.Contains("integration.connector.read")) rows = rows.Where(x => x.EntityType != nameof(IntegrationDefinitionDecision));
        if (!actor.CanReadTug) rows = rows.Where(x => x.EntityType != nameof(TugJob) && x.EntityType != nameof(TugJobRevision) && x.EntityType != nameof(TugAssignment) && x.EntityType != nameof(TugDraftPlan) && x.EntityType != nameof(TugDraftPlanRevision) && x.EntityType != nameof(TugDraftPlanTug) && x.EntityType != nameof(TugReadinessDecision));
        // UAT5: the same read predicates as the module endpoints (PermitToWork, Risk, RiskTemplate, Moc, WorkOrder, Idea, ReportDesign, TenantDefinition, Hr).
        if (!PermitToWorkEndpoints.CanRead(actor)) rows = rows.Where(x => !PermitTypes.Contains(x.EntityType));
        if (!RiskAssessmentEndpoints.CanRead(actor)) rows = rows.Where(x => !RiskTypes.Contains(x.EntityType));
        if (!RiskTemplateEndpoints.CanRead(actor)) rows = rows.Where(x => !RiskTemplateTypes.Contains(x.EntityType));
        if (!RiskTemplateEndpoints.CanReadMethods(actor)) rows = rows.Where(x => x.EntityType != nameof(RiskMethod));
        if (!MocEndpoints.CanRead(actor)) rows = rows.Where(x => !MocTypes.Contains(x.EntityType));
        if (!WorkOrderEndpoints.CanRead(actor)) rows = rows.Where(x => !WorkOrderTypes.Contains(x.EntityType));
        if (!TenantDefinitionEndpoints.CanRead(actor)) rows = rows.Where(x => x.EntityType != nameof(TenantDefinition));
        // A safety event is read by a safety reader only once it left the reporter's draft (SafetyEventReader.Visible).
        if (!SafetyEventAccess.Reader(actor)) rows = rows.Where(x => !SafetyEventTypes.Contains(x.EntityType));
        else
        {
            var events = db.SafetyEvents.AsNoTracking().Where(e => e.State != SafetyEventPolicy.Draft && e.State != SafetyEventPolicy.Withdrawn).Select(e => e.Id);
            rows = rows.Where(x => !SafetyEventTypes.Contains(x.EntityType) || x.ResourceId != null && events.Contains(x.ResourceId.Value));
        }
        // Ideas: only those the module shows the reader (own ideas; every sent idea of the reader's companies for an evaluator).
        if (!IdeaEndpoints.CanRead(actor)) rows = rows.Where(x => !IdeaTypes.Contains(x.EntityType));
        else
        {
            var ideas = IdeaEndpoints.Visible(db, actor).AsNoTracking().Select(r => r.Id);
            rows = rows.Where(x => !IdeaTypes.Contains(x.EntityType) || x.ResourceId != null && ideas.Contains(x.ResourceId.Value));
        }
        // Saved reports: only definitions the reader owns or that are shared with one of the reader's roles (ReportDesignEndpoints.Visible).
        Guid[] reports = [];
        if (ReportDesignEndpoints.CanUse(actor))
            reports = (await db.ReportDefinitions.AsNoTracking().Where(d => d.OwnerId == actor.Id || d.State == ReportDesignPolicy.Active && d.SharedRolesJson != "[]")
                .Take(500).ToArrayAsync(ct)).Where(d => ReportDesignEndpoints.Visible(actor, d)).Select(d => d.Id).ToArray();
        rows = rows.Where(x => !ReportTypes.Contains(x.EntityType) || x.ResourceId != null && reports.Contains(x.ResourceId.Value));
        // HR: each record type needs its own HR read right with tenant-wide scope; an assignment on a vessel also needs that vessel in scope.
        var hidden = HrTypes.Where(t => !HrEndpoints.Allowed(actor, t.Value)).Select(t => t.Key).ToArray();
        if (hidden.Length > 0) rows = rows.Where(x => !hidden.Contains(x.EntityType));
        if (!hidden.Contains(nameof(HrAssignment)))
        {
            var assignments = db.HrAssignments.AsNoTracking().Where(a => a.VesselId == null || modeIds.Contains(a.VesselId.Value)).Select(a => a.Id);
            rows = rows.Where(x => x.EntityType != nameof(HrAssignment) || x.ResourceId != null && assignments.Contains(x.ResourceId.Value));
        }
        return rows;
    }

    // Stable, closed entity codes (snake case) for localized labels; a CLR rename must not change what users see.
    internal static readonly IReadOnlyDictionary<string, string> EntityCodes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [nameof(Tenant)] = "tenant", [nameof(Company)] = "company", [nameof(Vessel)] = "vessel", [nameof(VesselProfile)] = "vessel_profile",
        [nameof(TugJob)] = "tug_job", [nameof(TugJobRevision)] = "tug_job_revision", [nameof(TugAssignment)] = "tug_assignment",
        [nameof(TugDraftPlan)] = "tug_draft_plan", [nameof(TugDraftPlanRevision)] = "tug_draft_plan_revision", [nameof(TugDraftPlanTug)] = "tug_draft_plan_tug",
        [nameof(TugProfile)] = "tug_profile", [nameof(RegulatoryDraft)] = "regulatory_draft", [nameof(RegulatoryDraftRevision)] = "regulatory_draft_revision",
        [nameof(RegisterDraft)] = "register_draft", [nameof(RegisterRevision)] = "register_revision", [nameof(FileStage)] = "file_stage", [nameof(StoredFile)] = "stored_file",
        [nameof(Defect)] = "defect", [nameof(DefectRevision)] = "defect_revision", [nameof(DefectLifecycle)] = "defect_lifecycle", [nameof(DefectLifecycleRecord)] = "defect_lifecycle_record",
        [nameof(SafetyEventTriage)] = "safety_event_triage", [nameof(SafetyInvestigation)] = "safety_investigation", [nameof(SafetyInvestigationRevision)] = "safety_investigation_revision",
        [nameof(SafetyInvestigationDecision)] = "safety_investigation_decision", [nameof(SafetyEventIdentityAccess)] = "safety_identity_access",
        [nameof(WorkflowTask)] = "workflow_task", [nameof(WorkflowInstanceEvent)] = "workflow_event", [nameof(WorkflowDefinitionDecision)] = "workflow_definition_decision",
        [nameof(WorkflowSettingDecision)] = "workflow_setting_decision", [nameof(IntegrationDefinitionDecision)] = "integration_definition_decision",
        // UAT5 (B-02).
        [nameof(WorkPermit)] = "work_permit", [nameof(WorkPermitEvent)] = "work_permit_event", [nameof(WorkPermitIsolation)] = "work_permit_isolation",
        [nameof(WorkPermitGasReading)] = "work_permit_gas_reading", [nameof(SimopsReview)] = "simops_review", [nameof(SimopsReviewEvent)] = "simops_review_event",
        [nameof(RiskAssessment)] = "risk_assessment", [nameof(RiskAssessmentRevision)] = "risk_assessment_revision", [nameof(RiskAssessmentDecision)] = "risk_assessment_decision",
        [nameof(RiskAssessmentAcknowledgement)] = "risk_assessment_acknowledgement", [nameof(RiskPeriodicReview)] = "risk_periodic_review",
        [nameof(RiskTemplate)] = "risk_template", [nameof(RiskTemplateRevision)] = "risk_template_revision", [nameof(RiskTemplateDecision)] = "risk_template_decision",
        [nameof(RiskTemplateSuggestion)] = "risk_template_suggestion", [nameof(RiskMethod)] = "risk_method",
        [nameof(SafetyEvent)] = "safety_event", [nameof(SafetyEventRevision)] = "safety_event_revision",
        [nameof(MocRecord)] = "moc", [nameof(MocRevision)] = "moc_revision", [nameof(MocDecision)] = "moc_decision", [nameof(MocVessel)] = "moc_vessel",
        [nameof(MocImpactAssessment)] = "moc_impact", [nameof(MocStep)] = "moc_step",
        [nameof(WorkOrder)] = "work_order", [nameof(WorkOrderRevision)] = "work_order_revision", [nameof(WorkOrderExecution)] = "work_order_execution",
        [nameof(WorkOrderExecutionRevision)] = "work_order_execution_revision", [nameof(TugReadinessDecision)] = "tug_readiness_decision",
        [nameof(IdeaRecord)] = "idea", [nameof(IdeaEvent)] = "idea_event", [nameof(IdeaEvaluation)] = "idea_evaluation",
        [nameof(ReportDefinition)] = "saved_report", [nameof(ReportSchedule)] = "report_schedule", [nameof(ReportRun)] = "report_run",
        [nameof(TenantDefinition)] = "tenant_definition",
        [nameof(Person)] = "hr_person", [nameof(PersonFieldRevision)] = "hr_person_revision", [nameof(Employment)] = "hr_employment",
        [nameof(HrExitPlan)] = "hr_exit_plan", [nameof(HrPlacement)] = "hr_placement", [nameof(HrAssignment)] = "hr_assignment",
        [nameof(HrLeaveRequest)] = "hr_leave_request", [nameof(HrLeaveBalanceEntry)] = "hr_leave_balance", [nameof(HrAbsence)] = "hr_absence",
        [nameof(HrContract)] = "hr_contract", [nameof(HrTransfer)] = "hr_transfer", [nameof(HrDepartment)] = "hr_department",
        [nameof(HrRuleSet)] = "hr_rule_set", [nameof(HrShiftTemplate)] = "hr_shift_template", [nameof(HrShiftRoster)] = "hr_shift_roster",
    };
    // A reporter of a safety event and the sender of an anonymous idea are never named in the feed: the actor, its role and
    // capability context and the correlation (which could tie the row to the reporter's other rows) are withheld.
    internal const string Withheld = "Withheld";
    internal static string ActorDisplay(AuditEvent e, Guid requester, IReadOnlySet<Guid> tenantAccounts) =>
        e.ActorType == "System" || e.ActorId.StartsWith("system:", StringComparison.Ordinal) ? "System" :
        !Guid.TryParse(e.ActorId, out var id) ? "UnknownUser" : id == requester ? "CurrentUser" : tenantAccounts.Contains(id) ? "TenantUser" : "UnknownUser";

    private static AuditRecordDto Dto(AuditEvent e, uint? afterVersion, string actorDisplay) => actorDisplay == Withheld ? Withhold(e, afterVersion) : new(e.Id, e.OccurredAt,
        Guid.TryParse(e.ActorId, out var actor) ? actor.ToString() : e.ActorId == "system:seed-import" ? e.ActorId : null,
        e.ActorType is "User" or "System" ? e.ActorType : "Unavailable", e.Action, e.EntityType,
        e.ResourceId, e.VesselId, e.CapabilityContext, e.RoleContext, e.ChangeSummary, e.BeforeVersion, afterVersion, e.BeforeRevision, e.AfterRevision, e.ReasonStatus,
        (e.CorrelationId.Length == 32 && Guid.TryParseExact(e.CorrelationId, "N", out _) || e.CorrelationId.Length == 36 && Guid.TryParseExact(e.CorrelationId, "D", out _)) ? e.CorrelationId : null,
        e.Source == null ? "HistoricalMetadataUnavailable" : e.CapabilityContext == null ? "CapabilityContextUnavailable" : "Recorded",
        e.AfterRevision is > 0 && e.ResourceId != null && (e.EntityType is nameof(RegulatoryDraft) or nameof(RegulatoryDraftRevision) or nameof(RegisterDraft) or nameof(RegisterRevision) or nameof(TugJob) or nameof(TugJobRevision))
            ? $"/api/v1/audit/{e.Id}/revision" : null,
        EntityCodes.GetValueOrDefault(e.EntityType, "unknown"), actorDisplay);

    private static AuditRecordDto Withhold(AuditEvent e, uint? afterVersion) => new(e.Id, e.OccurredAt, null,
        e.ActorType is "User" or "System" ? e.ActorType : "Unavailable", e.Action, e.EntityType, e.ResourceId, e.VesselId, null, null, e.ChangeSummary,
        e.BeforeVersion, afterVersion, e.BeforeRevision, e.AfterRevision, e.ReasonStatus, null,
        e.Source == null ? "HistoricalMetadataUnavailable" : e.CapabilityContext == null ? "CapabilityContextUnavailable" : "Recorded", null,
        EntityCodes.GetValueOrDefault(e.EntityType, "unknown"), Withheld);

    /// <summary>Whether the actor of a row must be withheld: a safety event's own rows, and the rows of an anonymous idea, unless the reader is that actor.</summary>
    internal static bool WithholdActor(AuditEvent e, Guid requester, IReadOnlySet<Guid> anonymousIdeas) =>
        !(Guid.TryParse(e.ActorId, out var id) && id == requester) && e.ActorType != "System" &&
        (SafetyEventTypes.Contains(e.EntityType) || e.EntityType is nameof(IdeaRecord) or nameof(IdeaEvent) && e.ResourceId is { } idea && anonymousIdeas.Contains(idea));

    private static async Task<AuditRecordDto[]> Project(PoseidonDbContext db, TrustedActor requester, AuditEvent[] authorized, CancellationToken ct)
    {
        // Only enrich already-authorized records; receipt keys, fingerprints and source IDs never leave storage.
        var resources = authorized.Where(x => x.ResourceId != null).Select(x => x.ResourceId!.Value).Distinct().ToArray();
        var correlations = authorized.Select(x => x.CorrelationId).Distinct().ToArray();
        var receipts = await db.AuditEvents.AsNoTracking().Where(x => x.TenantId == db.TenantId && x.EntityType == nameof(CommandReceipt) &&
            x.ResourceId != null && resources.Contains(x.ResourceId.Value) && correlations.Contains(x.CorrelationId) && x.AfterVersion != null).ToArrayAsync(ct);
        var actorIds = authorized.Select(x => Guid.TryParse(x.ActorId, out var id) ? id : Guid.Empty).Where(x => x != Guid.Empty).Distinct().ToArray();
        var accounts = (await db.UserAccounts.AsNoTracking().Where(a => a.TenantId == requester.TenantId && actorIds.Contains(a.Id)).Select(a => a.Id).ToArrayAsync(ct)).ToHashSet();
        var ideaIds = authorized.Where(x => x.EntityType is nameof(IdeaRecord) or nameof(IdeaEvent) && x.ResourceId != null).Select(x => x.ResourceId!.Value).Distinct().ToArray();
        var anonymous = ideaIds.Length == 0 ? new HashSet<Guid>() :
            (await db.Ideas.AsNoTracking().Where(i => ideaIds.Contains(i.Id) && i.Anonymous).Select(i => i.Id).ToArrayAsync(ct)).ToHashSet();
        return authorized.Select(e => Dto(e, receipts.FirstOrDefault(r => r.TenantId == e.TenantId && r.ResourceId == e.ResourceId && r.CorrelationId == e.CorrelationId)?.AfterVersion,
            WithholdActor(e, requester.Id, anonymous) ? Withheld : ActorDisplay(e, requester.Id, accounts))).ToArray();
    }

    internal static readonly string[] Sorts = ["time", "actor", "action", "entityType"];
    // The deepest position a page chosen by number may start at; a deeper page is refused (audit_page_too_deep): the filter is narrowed instead.
    internal const int MaxOffset = 10000;
    // The rows whose actor the feed withholds for this reader (the SQL form of WithholdActor): a safety event's own rows and the rows of an anonymous idea,
    // unless the reader is that actor or the row is a system write.
    internal static System.Linq.Expressions.Expression<Func<AuditEvent, bool>> Withholding(PoseidonDbContext db, TrustedActor requester)
    {
        var me = requester.Id.ToString("D"); var safety = SafetyEventTypes;
        var anonymous = db.Ideas.AsNoTracking().Where(i => i.Anonymous).Select(i => i.Id);
        return x => x.ActorId != me && x.ActorType != "System" && (safety.Contains(x.EntityType) ||
            (x.EntityType == nameof(IdeaRecord) || x.EntityType == nameof(IdeaEvent)) && x.ResourceId != null && anonymous.Contains(x.ResourceId.Value));
    }
    private static System.Linq.Expressions.Expression<Func<AuditEvent, bool>> Not(System.Linq.Expressions.Expression<Func<AuditEvent, bool>> e) =>
        System.Linq.Expressions.Expression.Lambda<Func<AuditEvent, bool>>(System.Linq.Expressions.Expression.Not(e.Body), e.Parameters);
    // "actor" GROUPS the rows of one account together (by the stored account id, not alphabetically by display name); the screen calls it
    // "group by person". Ordering by the shown name was not chosen: a name order needs the reader's name rights per account and would still have
    // to keep the withheld rows out of the order of their real author. A withheld row sorts by actor as one block with an empty key, so the
    // order never places it next to its author's other rows.
    internal static IQueryable<AuditEvent> Sorted(IQueryable<AuditEvent> rows, string sort, string dir, System.Linq.Expressions.Expression<Func<AuditEvent, bool>> withheld)
    {
        var desc = dir == "desc";
        if (sort == "time") return desc ? rows.OrderByDescending(x => x.OccurredAt).ThenByDescending(x => x.Id) : rows.OrderBy(x => x.OccurredAt).ThenBy(x => x.Id);
        IOrderedQueryable<AuditEvent> first;
        if (sort == "actor")
        {
            var p = withheld.Parameters[0];
            var key = System.Linq.Expressions.Expression.Lambda<Func<AuditEvent, string>>(System.Linq.Expressions.Expression.Condition(withheld.Body,
                System.Linq.Expressions.Expression.Constant(""), System.Linq.Expressions.Expression.Property(p, nameof(AuditEvent.ActorId))), p);
            first = desc ? rows.OrderByDescending(key) : rows.OrderBy(key);
        }
        else if (sort == "action") first = desc ? rows.OrderByDescending(x => x.Action) : rows.OrderBy(x => x.Action);
        else first = desc ? rows.OrderByDescending(x => x.EntityType) : rows.OrderBy(x => x.EntityType);
        return first.ThenByDescending(x => x.OccurredAt).ThenByDescending(x => x.Id);
    }

    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db, SecurityAudit audit)
    {
        var q = h.Request.Query;
        var keys = new[] { "vesselId", "resourceId", "entityType", "action", "from", "to", "limit", "cursor", "actorId", "sort", "dir" };
        async Task<IResult> Invalid() { await audit.WriteAsync(h, "AuditQuery", "Invalid"); return Results.BadRequest(new { code = "invalid_audit_query" }); }
        if (q.Any(x => !keys.Contains(x.Key) || x.Value.Count != 1 || x.Value[0]?.Length > 256)) return await Invalid();
        var take = 25;
        if (q.ContainsKey("limit") && (!int.TryParse(q["limit"], NumberStyles.None, CultureInfo.InvariantCulture, out take) || take is < 1 or > 100)) return await Invalid();
        var requester = Actor(h);
        var rows = await Scoped(db, requester, h.RequestAborted);
        // QA-062 remainder (UAT 30.12.2026): the rows of one person. A row whose actor this feed withholds (the reporter of a safety event, the
        // sender of an anonymous idea) is never found by that person, so the filter cannot tie such a report to its author; only the
        // author themself finds their own rows. The same rows sort as one block with no actor (see Withheld below).
        var withheld = Withholding(db, requester);
        if (q.ContainsKey("actorId"))
        {
            if (q["actorId"].ToString().Length != 36 || !Guid.TryParseExact(q["actorId"], "D", out var person) || person == Guid.Empty) return await Invalid();
            var actorId = person.ToString("D");
            rows = rows.Where(x => x.ActorId == actorId);
            if (person != requester.Id) rows = rows.Where(Not(withheld));
        }
        var sort = q.ContainsKey("sort") ? q["sort"].ToString() : "time"; var dir = q.ContainsKey("dir") ? q["dir"].ToString() : "desc";
        if (!Sorts.Contains(sort) || dir is not ("asc" or "desc")) return await Invalid();
        var keyset = sort == "time";
        foreach (var key in new[] { "vesselId", "resourceId" })
        {
            if (!q.ContainsKey(key)) continue;
            if (q[key].ToString().Length != 36 || !Guid.TryParseExact(q[key], "D", out var id) || id == Guid.Empty) return await Invalid();
            rows = key == "vesselId" ? rows.Where(x => x.VesselId == id) : rows.Where(x => x.ResourceId == id);
        }
        if (q.ContainsKey("entityType")) {
            var type = q["entityType"].ToString(); if (!Types.Contains(type)) return await Invalid();
            rows = rows.Where(x => x.EntityType == type);
        }
        if (q.ContainsKey("action")) {
            var action = q["action"].ToString(); if (action is not ("Added" or "Modified" or "Deleted")) return await Invalid();
            rows = rows.Where(x => x.Action == action);
        }
        // QA-062 (UAT 29.12.2026): a date range, inclusive UTC calendar days (yyyy-MM-dd), applied by the server before counting and paging.
        DateTimeOffset? fromDay = null, toDay = null;
        foreach (var key in new[] { "from", "to" })
        {
            if (!q.ContainsKey(key)) continue;
            if (!DateOnly.TryParseExact(q[key].ToString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return await Invalid();
            var start = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            if (key == "from") fromDay = start; else toDay = start.AddDays(1);
        }
        if (fromDay != null && toDay != null && fromDay >= toDay) return await Invalid();
        if (fromDay != null) { var lower = fromDay.Value; rows = rows.Where(x => x.OccurredAt >= lower); }
        if (toDay != null) { var upper = toDay.Value; rows = rows.Where(x => x.OccurredAt < upper); }
        // OccurredAt is stamped by the audit clock, so the page cutoff and cursor bound must use the same clock.
        var cutoff = PoseidonDbContext.AuditRecordingClock.GetUtcNow(); DateTimeOffset? lastTime = null; Guid lastId = default; var skip = 0;
        if (q.ContainsKey("cursor") && (!keyset || q["cursor"].ToString().Split('~').Length == 2)) {
            // A sort other than time, and a page chosen by number, page by position under the same cutoff: "{cutoff ticks}~p{offset}".
            keyset = false;
            var parts = q["cursor"].ToString().Split('~');
            if (parts.Length != 2 || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var upper) || upper < DateTimeOffset.UnixEpoch.Ticks ||
                upper > PoseidonDbContext.AuditRecordingClock.GetUtcNow().Ticks || !parts[1].StartsWith('p') ||
                !int.TryParse(parts[1].AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out skip) || skip < 1) return await Invalid();
            if (skip > MaxOffset) { await audit.WriteAsync(h, "AuditQuery", "Invalid"); return Results.BadRequest(new { code = "audit_page_too_deep" }); }
            cutoff = new(upper, TimeSpan.Zero);
        }
        else if (q.ContainsKey("cursor")) {
            var parts = q["cursor"].ToString().Split('~');
            if (parts.Length != 3 || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var upper) ||
                !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var last) ||
                upper < DateTimeOffset.UnixEpoch.Ticks || upper > PoseidonDbContext.AuditRecordingClock.GetUtcNow().Ticks || last < DateTimeOffset.UnixEpoch.Ticks || last > upper ||
                parts[2].Length != 36 || !Guid.TryParseExact(parts[2], "D", out lastId) || lastId == Guid.Empty) return await Invalid();
            cutoff = new(upper, TimeSpan.Zero); lastTime = new(last, TimeSpan.Zero);
        }
        rows = rows.Where(x => x.OccurredAt <= cutoff);
        var total = await rows.CountAsync(h.RequestAborted);
        if (lastTime != null) {
            var last = lastTime.Value;
            rows = dir == "desc" ? rows.Where(x => EF.Functions.LessThan(ValueTuple.Create(x.OccurredAt, x.Id), ValueTuple.Create(last, lastId)))
                : rows.Where(x => EF.Functions.GreaterThan(ValueTuple.Create(x.OccurredAt, x.Id), ValueTuple.Create(last, lastId)));
        }
        // QA-062 remainder: the server sorts every matching record (not the shown page) by a whitelisted key, with time and id as the stable tie-breakers.
        var result = await Sorted(rows, sort, dir, withheld).Skip(skip).Take(take + 1).ToArrayAsync(h.RequestAborted);
        var page = result.Take(take).ToArray();
        var cursor = result.Length <= take ? null : keyset ? $"{cutoff.Ticks}~{page[^1].OccurredAt.Ticks}~{page[^1].Id:D}" : $"{cutoff.Ticks}~p{skip + take}";
        var projection = await Project(db, requester, page, h.RequestAborted);
        await audit.WriteAsync(h, "AuditQuery", "Success");
        return Results.Ok(new AuditPageDto(projection, total, take, cursor));
    }

    // The person picker of the history: the QA-003 name search (MembershipEndpoints.NameMatches) under this reader's own name rights, at most 20.
    // Finding a person says nothing about anonymous reports: the list filter never returns that person's withheld rows.
    private static async Task<IResult> People(HttpContext h, PoseidonDbContext db, SecurityAudit audit)
    {
        h.Response.Headers.CacheControl = "no-store";
        var q = h.Request.Query; var needle = q["q"].ToString().Trim();
        if (q.Keys.Any(k => k != "q") || q["q"].Count != 1 || needle.Length < MembershipEndpoints.SearchMin || needle.Length > 100 || needle.Any(char.IsControl)) {
            await audit.WriteAsync(h, "AuditQuery", "Invalid");
            return Results.BadRequest(new { code = "invalid_audit_query" });
        }
        var actor = Actor(h);
        var (accounts, incomplete) = await MembershipEndpoints.NameMatches(h, db, actor, needle, h.RequestAborted);
        var labels = await AccountPersonLabels.ResolveAsync(h, db, actor, accounts.Take(20), h.RequestAborted);
        var items = labels.Values.Where(l => l.NameState == AccountPersonLabels.Visible && l.DisplayName != null).Select(l => new AuditPersonDto(l.AccountId, l.DisplayName!))
            .OrderBy(x => x.DisplayName, StringComparer.CurrentCultureIgnoreCase).ThenBy(x => x.AccountId).ToArray();
        await audit.WriteAsync(h, "AuditQuery", "Success");
        return Results.Ok(new AuditPersonPageDto(items, incomplete || accounts.Length > 20));
    }

    private static async Task<IResult> Detail(Guid id, HttpContext h, PoseidonDbContext db, SecurityAudit audit)
    {
        if (h.Request.Query.Count != 0) {
            await audit.WriteAsync(h, "AuditDetail", "Invalid");
            return Results.BadRequest(new { code = "invalid_audit_query" });
        }
        var row = await (await Scoped(db, Actor(h), h.RequestAborted)).SingleOrDefaultAsync(x => x.Id == id, h.RequestAborted);
        var projection = row == null ? null : (await Project(db, Actor(h), [row], h.RequestAborted))[0];
        await audit.WriteAsync(h, "AuditDetail", row == null ? "NotFound" : "Success");
        return projection == null ? Results.NotFound() : Results.Ok(projection);
    }

    private static async Task<IResult> Revision(Guid id, HttpContext h, PoseidonDbContext db, SecurityAudit audit)
    {
        if (h.Request.Query.Count != 0) {
            await audit.WriteAsync(h, "AuditRevision", "Invalid");
            return Results.BadRequest(new { code = "invalid_audit_query" });
        }
        var row = await (await Scoped(db, Actor(h), h.RequestAborted)).SingleOrDefaultAsync(x => x.Id == id, h.RequestAborted);
        // Only exact, committed immutable revisions. Historical gaps produce 404, never an invented snapshot.
        AuditEvidenceDto? evidence = null;
        if (row != null && row.AfterRevision is > 0 && row.ResourceId != null) {
            if (row.EntityType is nameof(RegulatoryDraft) or nameof(RegulatoryDraftRevision)) {
                var r = await db.RegulatoryDraftRevisions.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == row.ResourceId && x.Revision == row.AfterRevision, h.RequestAborted);
                if (r != null) evidence = new("RegulatoryProfile", new(r.Revision, r.SavedAt, r.Provenance, RegulatoryDraftStorage.Deserialize(r.ContentJson)), null);
            } else if (Actor(h).CanReadTug && (row.EntityType is nameof(TugJob) or nameof(TugJobRevision))) {
                var revision = await db.TugJobRevisions.AsNoTracking().SingleOrDefaultAsync(x => x.JobId == row.ResourceId && x.VesselId == row.VesselId && x.Revision == row.AfterRevision, h.RequestAborted);
                if (revision != null) {
                    var inputs = JsonSerializer.Deserialize<TugRequestInputs>(revision.ContentJson)!;
                    // Closed source facts. Arbitrary customer/vessel/note text remains outside generic audit projections.
                    evidence = new("TugJob", null, null, new(revision.JobId, revision.Revision, revision.JobNumber, revision.SourceVersion, revision.SavedAt, revision.Provenance,
                        inputs.RequestedStart, inputs.RequestedEnd, inputs.RequiredBollardPull, inputs.RequiredTugCount, inputs.JobType, inputs.Priority, inputs.RequestOwner));
                }
            } else if (Actor(h).CanReadRegulatory && (row.EntityType is nameof(RegisterDraft) or nameof(RegisterRevision))) {
                var r = await db.RegisterRevisions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == row.ResourceId && x.Kind == row.ResourceKind && x.Revision == row.AfterRevision, h.RequestAborted);
                if (r != null) evidence = new(r.Kind, null, new(r.Id, r.Kind, r.Revision, r.SavedAt, r.Provenance, r.Hash, RegisterStorage.Deserialize(r.ContentJson), r.SourceId, r.SourceRevision));
            }
        }
        await audit.WriteAsync(h, "AuditRevision", evidence == null ? "NotFound" : "Success");
        return evidence == null ? Results.NotFound(new { code = "historical_evidence_unavailable" }) : Results.Ok(evidence);
    }
}
