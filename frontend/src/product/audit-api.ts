import { ApiError, request } from './api'
import type { components } from '../generated/api'
import { isGuid } from './identifiers'
import { timestamp } from './date-validation'
import { operationReasons as declaredOperationReasons, reasonCodes, scopeKinds } from './audit-command-vocabulary.json'

export const auditTypes = ['Tenant', 'Company', 'Vessel', 'VesselProfile', 'TugProfile', 'TugJob', 'TugJobRevision', 'TugAssignment', 'TugDraftPlan', 'TugDraftPlanRevision', 'TugDraftPlanTug', 'RegulatoryDraft', 'RegulatoryDraftRevision', 'RegisterDraft', 'RegisterRevision', 'FileStage', 'StoredFile',
  // UAT2 T37: defect lifecycle, review decisions and returns, confidential identity reads (AuditHistoryEndpoints.Types).
  'Defect', 'DefectRevision', 'DefectLifecycle', 'DefectLifecycleRecord', 'SafetyEventTriage', 'SafetyInvestigation', 'SafetyInvestigationRevision',
  'SafetyInvestigationDecision', 'SafetyEventIdentityAccess', 'WorkflowTask', 'WorkflowInstanceEvent', 'WorkflowDefinitionDecision', 'WorkflowSettingDecision',
  'IntegrationDefinitionDecision',
  // UAT5 B-02: permits and SIMOPS reviews, risk, safety events, MOC, work orders, tug readiness, ideas, saved reports, tenant definitions, HR.
  'WorkPermit', 'WorkPermitEvent', 'WorkPermitIsolation', 'WorkPermitGasReading', 'SimopsReview', 'SimopsReviewEvent', 'RiskAssessment',
  'RiskAssessmentRevision', 'RiskAssessmentDecision', 'RiskAssessmentAcknowledgement', 'RiskPeriodicReview', 'RiskTemplate', 'RiskTemplateRevision',
  'RiskTemplateDecision', 'RiskTemplateSuggestion', 'RiskMethod', 'SafetyEvent', 'SafetyEventRevision', 'MocRecord', 'MocRevision', 'MocDecision',
  'MocVessel', 'MocImpactAssessment', 'MocStep', 'WorkOrder', 'WorkOrderRevision', 'WorkOrderExecution', 'WorkOrderExecutionRevision',
  'TugReadinessDecision', 'IdeaRecord', 'IdeaEvent', 'IdeaEvaluation', 'ReportDefinition', 'ReportSchedule', 'ReportRun', 'TenantDefinition',
  'Person', 'PersonFieldRevision', 'Employment', 'HrExitPlan', 'HrPlacement', 'HrAssignment', 'HrLeaveRequest', 'HrLeaveBalanceEntry', 'HrAbsence',
  'HrContract', 'HrTransfer', 'HrDepartment', 'HrRuleSet', 'HrShiftTemplate', 'HrShiftRoster'] as const
/** UAT5: record types whose change fields are checked by shape (closed code, number, id or time), not by a per-field list. */
export const shapeCheckedAuditTypes: ReadonlySet<string> = new Set<string>(['WorkPermit', 'WorkPermitEvent', 'WorkPermitIsolation', 'WorkPermitGasReading', 'SimopsReview', 'SimopsReviewEvent', 'RiskAssessment', 'RiskAssessmentRevision', 'RiskAssessmentDecision', 'RiskAssessmentAcknowledgement', 'RiskPeriodicReview', 'RiskTemplate', 'RiskTemplateRevision', 'RiskTemplateDecision', 'RiskTemplateSuggestion', 'RiskMethod', 'SafetyEvent', 'SafetyEventRevision', 'MocRecord', 'MocRevision', 'MocDecision', 'MocVessel', 'MocImpactAssessment', 'MocStep', 'WorkOrder', 'WorkOrderRevision', 'WorkOrderExecution', 'WorkOrderExecutionRevision', 'TugReadinessDecision', 'IdeaRecord', 'IdeaEvent', 'IdeaEvaluation', 'ReportDefinition', 'ReportSchedule', 'ReportRun', 'TenantDefinition', 'Person', 'PersonFieldRevision', 'Employment', 'HrExitPlan', 'HrPlacement', 'HrAssignment', 'HrLeaveRequest', 'HrLeaveBalanceEntry', 'HrAbsence', 'HrContract', 'HrTransfer', 'HrDepartment', 'HrRuleSet', 'HrShiftTemplate', 'HrShiftRoster'])
// U-15: the server's stable entity codes (AuditHistoryEndpoints.EntityCodes) and closed actor kinds; labels are localized here.
export const auditEntityCodes: Record<typeof auditTypes[number], string> = {
  Tenant: 'tenant', Company: 'company', Vessel: 'vessel', VesselProfile: 'vessel_profile', TugProfile: 'tug_profile', TugJob: 'tug_job',
  TugJobRevision: 'tug_job_revision', TugAssignment: 'tug_assignment', TugDraftPlan: 'tug_draft_plan', TugDraftPlanRevision: 'tug_draft_plan_revision',
  TugDraftPlanTug: 'tug_draft_plan_tug', RegulatoryDraft: 'regulatory_draft', RegulatoryDraftRevision: 'regulatory_draft_revision',
  RegisterDraft: 'register_draft', RegisterRevision: 'register_revision', FileStage: 'file_stage', StoredFile: 'stored_file',
  Defect: 'defect', DefectRevision: 'defect_revision', DefectLifecycle: 'defect_lifecycle', DefectLifecycleRecord: 'defect_lifecycle_record',
  SafetyEventTriage: 'safety_event_triage', SafetyInvestigation: 'safety_investigation', SafetyInvestigationRevision: 'safety_investigation_revision',
  SafetyInvestigationDecision: 'safety_investigation_decision', SafetyEventIdentityAccess: 'safety_identity_access', WorkflowTask: 'workflow_task',
  WorkflowInstanceEvent: 'workflow_event', WorkflowDefinitionDecision: 'workflow_definition_decision', WorkflowSettingDecision: 'workflow_setting_decision',
  IntegrationDefinitionDecision: 'integration_definition_decision',
  WorkPermit: 'work_permit', WorkPermitEvent: 'work_permit_event', WorkPermitIsolation: 'work_permit_isolation',
  WorkPermitGasReading: 'work_permit_gas_reading', SimopsReview: 'simops_review', SimopsReviewEvent: 'simops_review_event',
  RiskAssessment: 'risk_assessment', RiskAssessmentRevision: 'risk_assessment_revision', RiskAssessmentDecision: 'risk_assessment_decision',
  RiskAssessmentAcknowledgement: 'risk_assessment_acknowledgement', RiskPeriodicReview: 'risk_periodic_review', RiskTemplate: 'risk_template',
  RiskTemplateRevision: 'risk_template_revision', RiskTemplateDecision: 'risk_template_decision', RiskTemplateSuggestion: 'risk_template_suggestion',
  RiskMethod: 'risk_method', SafetyEvent: 'safety_event', SafetyEventRevision: 'safety_event_revision', MocRecord: 'moc',
  MocRevision: 'moc_revision', MocDecision: 'moc_decision', MocVessel: 'moc_vessel', MocImpactAssessment: 'moc_impact', MocStep: 'moc_step',
  WorkOrder: 'work_order', WorkOrderRevision: 'work_order_revision', WorkOrderExecution: 'work_order_execution',
  WorkOrderExecutionRevision: 'work_order_execution_revision', TugReadinessDecision: 'tug_readiness_decision', IdeaRecord: 'idea',
  IdeaEvent: 'idea_event', IdeaEvaluation: 'idea_evaluation', ReportDefinition: 'saved_report', ReportSchedule: 'report_schedule',
  ReportRun: 'report_run', TenantDefinition: 'tenant_definition', Person: 'hr_person', PersonFieldRevision: 'hr_person_revision',
  Employment: 'hr_employment', HrExitPlan: 'hr_exit_plan', HrPlacement: 'hr_placement', HrAssignment: 'hr_assignment',
  HrLeaveRequest: 'hr_leave_request', HrLeaveBalanceEntry: 'hr_leave_balance', HrAbsence: 'hr_absence', HrContract: 'hr_contract',
  HrTransfer: 'hr_transfer', HrDepartment: 'hr_department', HrRuleSet: 'hr_rule_set', HrShiftTemplate: 'hr_shift_template',
  HrShiftRoster: 'hr_shift_roster',
}
// UAT5: Withheld = a safety-event reporter or an anonymous idea sender; actor, role, capability and correlation arrive as null.
export const auditActorDisplays = ['System', 'CurrentUser', 'TenantUser', 'UnknownUser', 'Withheld'] as const
export type AuditRecord = components['schemas']['AuditRecordDto'] & {
  beforeVersion: number | null; afterVersion: number | null; beforeRevision: number | null; afterRevision: number | null;
  entityCode: string; actorDisplay: typeof auditActorDisplays[number];
}
// `withheld`: records of this page that broke the client contract. They are not shown, but the rest of the history is (UAT2 T37).
export type AuditPage = components['schemas']['AuditPageDto'] & { items: AuditRecord[]; total: number; limit: number; withheld: number }
export type Change = { field: string; before: string | null; after: string | null; evidence: string }
const object = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const keys = (v: Record<string, unknown>, names: string[]) => Object.keys(v).length === names.length && names.every(k => Object.hasOwn(v, k))
const integer = (v: unknown, min = 0): v is number => typeof v === 'number' && Number.isSafeInteger(v) && v >= min
const nullableGuid = (v: unknown) => v === null || isGuid(v)
const revision = (v: unknown) => v === null || integer(v, 1)
const operationReasons = new Map<string, string>(Object.entries(declaredOperationReasons))
const contextFields = new Set(['CommandName', 'TechnicalReasonCode', 'ScopeKind'])
const guidFields = new Set(['CompanyId', 'RequestOwner', 'AuthorityId', 'RuleId', 'AttestationId', 'UpstreamId'])
const timeFields = new Set(['PlannedStart', 'PlannedEnd', 'RequestedStart', 'RequestedEnd'])
const withheldFields = new Set(['Code', 'Name', 'Reason', 'Text'])
const numericFields = new Set(['RequiredBollardPull', 'RequiredTugCount', 'GrossTonnage', 'BollardPullTonnes', 'Revision',
  'ActiveRevision', 'RuleRevision', 'QualificationRevision', 'ServerVersion', 'DefectRevision'])
const defectStages = ['DETECT', 'ASSESS', 'SAFEGUARD', 'ACTION', 'VERIFY', 'EFFECTIVENESS', 'CLOSED'] as const
const enumFields: Record<string, readonly string[]> = {
  ScopeKind: scopeKinds,
  TechnicalReasonCode: reasonCodes,
  State: ['Draft', 'Uploaded', 'MappingDraft', 'Previewed', 'Committed', 'Pending', 'Receiving', 'CleanTransport', 'Abandoned',
    'SyntheticUnverified', 'Reviewed', 'Adopted', 'Withdrawn', 'DRAFT', 'IN_REVIEW', 'ADOPTED', 'AWAITING', 'FUTURE_EFFECTIVE',
    'IN_FORCE', 'SUPERSEDED', 'PENDING', 'VERIFIED', 'REJECTED', 'EXPIRED', 'RECORDED',
    // SafetyInvestigationPolicy states and WorkflowRuntime.TaskStates.
    'SUBMITTED', 'RETURNED', 'APPROVED', 'OPEN', 'DONE', 'REASSIGNED', 'CLOSED'],
  Kind: ['Ship', 'Tug', 'Source', 'Requirement', 'Control', 'Evidence', 'Verification', 'Decision', 'Meter', 'Condition',
    // DefectLifecyclePolicy.Kinds and WorkflowRuntime.EventKinds.
    'START', 'ASSESS', 'SAFEGUARD', 'LIFT', 'ACTION', 'VERIFY', 'EFFECTIVENESS', 'CLOSE',
    'STARTED', 'TASK_ASSIGNED', 'VOTED', 'MODULE_DECISION', 'TASK_REASSIGNED', 'BLOCKED', 'UNBLOCKED', 'FINISHED', 'CANCELLED'],
  Stage: defectStages, StageAfter: defectStages,
  Decision: ['TRIAGE', 'RETURN', 'APPROVE', 'REJECT'],
  Severity: ['UNASSESSED', 'LOW', 'MEDIUM', 'HIGH', 'CRITICAL'],
  Purpose: ['INVESTIGATION_FOLLOW_UP', 'WELFARE_SUPPORT', 'LEGAL_OBLIGATION'],
  SourceVersion: ['poseidon-v46.3-20261030/14.02/1914-1931/TUG-FOUNDATION-01', '14.02:2316:1932-1957:v46.3'],
  Lifecycle: ['DRAFT', 'SUBMITTED', 'COMPLETED', 'Enrolled', 'KeyEnrolled', 'Renewed', 'Revoked', 'KeyLost', 'CleanupAllowed'],
  Outcome: ['Committed', 'MaterialConflict', 'PreviewRecorded', 'EvaluationRecorded', 'valid', 'rejected',
    // DefectLifecyclePolicy outcomes and WorkflowRuntime.Votes.
    'VERIFIED', 'NOT_VERIFIED', 'EFFECTIVE', 'NOT_EFFECTIVE', 'RETURNED_TO_SERVICE', 'APPROVE', 'REJECT', 'RETURN'],
  Binding: ['ServerOwnedContext', 'OwnerReference', 'ProtectedStorage', 'LegacyStorage', 'CommittedResource', 'TenantPersonRecord', 'PositionReference', 'JobReference'],
  ReasonCode: ['INITIAL_AUTHORING', 'AUTHORING_CORRECTION', 'SYNTHETIC_INCOMPLETE_DRAFT', 'SUBMIT', 'COMPLETE',
    'REQUEST_REVIEW', 'HUMAN_VERIFIED', 'HUMAN_REJECTED', 'VALIDITY_ELAPSED', 'INPUT_SUPERSEDED', 'HUMAN_DECIDED',
    // SafetyEventStorage.InvestigationReasons.
    'CREATE', 'EDIT', 'REVISE', 'SUBMIT', 'APPROVE', 'RETURN', 'REJECT'],
  ReviewStatus: ['NOT_REQUESTED', 'BLOCKED_SOURCE_ADMISSION'],
  Operation: ['LINK', 'UNLINK'],
  TargetKind: ['WorkOrder', 'Defect'],
}
const changeFields = new Set([...withheldFields, ...numericFields, ...guidFields, ...timeFields,
  ...Object.keys(enumFields), 'ContentJson', 'CommandName'])
function safeChangeValue(field: string, value: unknown): boolean {
  if (value === null) return true
  if (typeof value !== 'string' || value.length > 128 || /[\r\n\u2028\u2029]/.test(value)) return false
  if (field === 'CommandName') return operationReasons.has(value)
  if (guidFields.has(field)) return isGuid(value)
  if (timeFields.has(field)) return timestamp(value)
  if (enumFields[field]) return enumFields[field].includes(value)
  if (numericFields.has(field)) return (field.endsWith('Revision') || field === 'Revision' || field === 'ServerVersion'
    ? /^\d+$(?![\s\S])/.test(value) : /^\d+(?:\.\d+)?$(?![\s\S])/.test(value))
  return false
}
// Metadata emitted by ActorResolver's closed permission filter through
// TrustedActor.AuditCapabilities (FoundationIdentity.cs), not client authority.
const auditCapabilities = new Set([
  // NP-13 finance and supplier portal.
  'finance.read', 'finance.budget.write', 'finance.budget.approve', 'finance.invoice.write', 'finance.invoice.approve', 'finance.payment.write', 'supplier.portal.manage',
  // NP-14 payroll.
  'payroll.read', 'payroll.scale.write', 'payroll.scale.approve', 'payroll.statement.write', 'payroll.statement.approve', 'payroll.expense.write', 'payroll.expense.approve', 'payroll.allotment.manage',
  // NP-12 purchasing and stock.
  'purchase.read', 'purchase.price.read', 'purchase.request', 'purchase.request.approve', 'purchase.buy', 'purchase.order.approve', 'supplier.write', 'stock.read', 'stock.write',
  'finance.read', 'finance.budget.write', 'finance.budget.approve', 'finance.invoice.write', 'finance.invoice.approve', 'finance.payment.write', 'supplier.portal.manage',
  'reporting.run.export',
  'regulatory.review.read', 'regulatory.review.manage', 'regulatory.review.verdict', 'uat.read', 'uat.record', 'uat.threshold.record', 'uat.attest', 'pilot.gate.read', 'pilot.gate.support.record', 'pilot.gate.decide', 'pilot.program.read', 'pilot.program.manage', 'pilot.program.record', 'pilot.program.triage', 'pilot.program.decide', 'departure.readiness.read', 'departure.decide', 'operations.downtime.read', 'operations.downtime.write', 'hse.risk.read', 'hse.risk.write', 'hse.risk.approve', 'hse.risk.acknowledge', 'hse.risk_template.read', 'hse.risk_template.write', 'hse.risk_template.publish', 'hse.risk_template.suggest', 'hse.risk_method.write', 'hse.risk_method.publish', 'workorder.read', 'workorder.write', 'workorder.release', 'workorder.execute', 'workorder.verify', 'workorder.close', 'spare.read', 'spare.write', 'requisition.propose', 'requisition.approve', 'defect.read', 'defect.write', 'defect.verify', 'defect.effectiveness', 'defect.close', 'service.report.read', 'service.report.write', 'service.report.verify',
  'operations.fuel.read', 'operations.fuel.write', 'operations.port.read', 'operations.port.write',
  'certificate.verify.record', 'certificate.read', 'certificate.extract', 'certificate.write',
  'certificate.renewal.write', 'certificate.renewal.owner', 'certificate.renewal.verify', 'certificate.renewal.complete',
  'certificate.survey.plan', 'certificate.survey.review',
  'daily.noon.review', 'daily.deck.review', 'daily.engine.review', 'daily.noon.read', 'daily.noon.write',
  'daily.deck.read', 'daily.deck.write', 'daily.engine.read', 'daily.engine.write', 'system.health.read',
  'notification.evaluate', 'notification.read', 'notification.manage', 'notification.acknowledge', 'notification.preference.write',
  'crew.catalog.govern', 'crew.assessment.read', 'regulatory.qualify', 'regulatory.facts.attest',
  'human.trace.read', 'human.review.read', 'human.review.submit', 'human.verify', 'human.decide',
  'control.read', 'control.write', 'control.owner.eligible', 'evidence.read', 'evidence.write',
  'applicability.read', 'applicability.evaluate', 'rules.write', 'rules.review',
  'import.legacy.convert', 'crew.identity.convert', 'crew.documents.read', 'crew.documents.write',
  'crew.position.write', 'maintenance.observation.write', 'crew.assignment.declare', 'import.read', 'import.write',
  'crew.certificate.read', 'crew.certificate.write', 'crew.profile.identity.read', 'crew.profile.identity.write',
  'crew.profile.contact.read', 'crew.profile.contact.write', 'crew.profile.medical.read', 'crew.profile.medical.write',
  'crew.profile.employment.read', 'crew.profile.employment.write', 'mode.tug', 'mode.cross',
  'tug.read', 'tug.write', 'tug.plan.write', 'tug.owner.eligible', 'crew.read', 'crew.write',
  'crew.identity.read', 'crew.identity.write', 'crew.history.read', 'directory.read', 'directory.write',
  'workspace.search', 'regulatory.draft.read', 'regulatory.draft.write', 'audit.read', 'file.read', 'file.write',
  'equipment.read', 'equipment.write', 'equipment.history.read', 'maintenance.read', 'maintenance.write',
  'maintenance.history.read', 'maintenance.owner.eligible',
  'config.read', 'config.resolve', 'config.draft', 'config.approve', 'config.reject',
  // HR-PARTIAL-SCREENS-20261207: position catalog, training plan (53.01 paragraph:102), qualification review and HR dashboard.
  'hr.position.read', 'hr.position.write', 'training.read', 'training.plan', 'training.record', 'training.verify', 'hr.qualification.read', 'hr.qualification.write', 'hr.qualification.decide', 'hr.dashboard.read',
  // REWARD-INCENTIVE-20261207: reward review assignment, evidence verification, awards, fulfillment record and appeals (57.01 Rev3 §3).
  'reward.review.assign', 'reward.evidence.verify', 'reward.award.reserve', 'reward.award.approve', 'reward.fulfillment.record', 'reward.appeal.assign', 'reward.appeal.decide',
  // U-02: the remaining codes of ActorResolver.KnownPermissions (FoundationIdentity.cs). A broad role records them all;
  // the list stays closed so a forged or unknown code still withholds the record.
  'ai.copilot.read', 'applicability.override.approve', 'applicability.override.author', 'applicability.override.revoke', 'assurance.evidence.write', 'assurance.finding.link', 'assurance.import.accept', 'assurance.inspection.import', 'assurance.inspection.read', 'assurance.mapping.write', 'cargo.case.read', 'cargo.case.write', 'cargo.classification.verify', 'cargo.detail.read', 'cargo.logistics.read', 'cargo.observation.record', 'cargo.observation.review', 'cargo.retraction.verify', 'competence.catalog.edit', 'competence.catalog.publish', 'control.approve', 'crew.competence.assess', 'crew.competence.read', 'crew.competence.write', 'crew.credential.verify', 'crew.eligibility.read', 'crew.emergency_role.read', 'crew.emergency_role.write', 'crew.rotation.read', 'crew.rotation.review', 'crew.rotation.write', 'crew.safe_manning.decide', 'crew.safe_manning.read', 'crew.work_rest.read', 'crew.work_rest.verify', 'crew.work_rest.write', 'cyber.asset.read', 'cyber.asset.write', 'cyber.control.approve', 'cyber.control.read', 'cyber.control.write', 'cyber.incident.decide', 'cyber.incident.read', 'cyber.incident.write', 'cyber.readiness.read', 'document.acknowledge', 'document.isps.read', 'document.publish', 'document.restricted.download', 'drydock.read', 'drydock.verify', 'drydock.write', 'emergency.dangerous_goods_response.read', 'evidence.verify', 'governance.attendance.read', 'governance.read', 'governance.review.approve', 'governance.review.write', 'hr.absence.capture', 'hr.absence.read', 'hr.absence.verify', 'hr.actual.record', 'hr.assignment.approve', 'hr.assignment.read', 'hr.assignment.write', 'hr.contract.activate', 'hr.contract.document.read', 'hr.contract.read', 'hr.contract.type.approve', 'hr.contract.type.write', 'hr.contract.verify', 'hr.contract.write', 'hr.employment.approve', 'hr.employment.read', 'hr.employment.write', 'hr.leave.approve', 'hr.leave.balance.approve', 'hr.leave.balance.write', 'hr.leave.calendar.read', 'hr.leave.cancel.approve', 'hr.leave.read', 'hr.leave.type.approve', 'hr.leave.type.write', 'hr.leave.write', 'hr.legal_entity.identifier.read', 'hr.legal_entity.read', 'hr.legal_entity.write', 'hr.organization.approve', 'hr.organization.read', 'hr.organization.write', 'hr.person.account.approve', 'hr.person.account.write', 'hr.person.read', 'hr.person.verify', 'hr.person.write', 'hr.rule.approve', 'hr.rule.read', 'hr.rule.write', 'hr.shift.attendance.capture', 'hr.shift.attendance.read', 'hr.shift.attendance.verify', 'hr.shift.roster.approve', 'hr.shift.roster.read', 'hr.shift.roster.write', 'hr.shift.self', 'hr.shift.template.approve', 'hr.shift.template.read', 'hr.shift.template.write', 'hr.transfer.approve', 'hr.transfer.read', 'hr.transfer.write', 'hse.high_risk_work.read', 'hse.moc.approve', 'hse.moc.implement', 'hse.moc.read', 'hse.moc.review', 'hse.moc.verify', 'hse.moc.write', 'hse.safety_action.effectiveness', 'hse.safety_action.verify', 'hse.safety_action.write', 'hse.safety_event.identity.read', 'hse.safety_event.investigate', 'hse.safety_event.read', 'hse.safety_event.report', 'hse.safety_event.review', 'hse.safety_event.triage', 'import.reconciliation.sign', 'incident.culture.read', 'incident.culture.refresh', 'incident.learning.approve', 'incident.learning.publish', 'incident.learning.read', 'incident.learning.update', 'incident.learning.verify', 'integration.connector.approve', 'integration.connector.read', 'integration.connector.write', 'integration.mapping.approve', 'integration.mapping.read', 'integration.mapping.write', 'integration.run.activate', 'integration.run.read', 'integration.run.review', 'integration.run.start', 'maintenance.job.approve', 'maintenance.measurement.write', 'maintenance.postponement.decide', 'maintenance.postponement.request', 'membership.manage', 'membership.read', 'membership.security.suspend', 'operations.arrival.assess', 'operations.arrival.decide', 'operations.arrival.read', 'operations.downtime.review', 'operations.port.finalize', 'operations.voyage.close', 'operations.voyage.read', 'operations.voyage.write', 'operations.watch.accept', 'operations.watch.prepare', 'operations.watch.read', 'pilot.metrics.contribute', 'pilot.metrics.read', 'recommendation.read', 'recommendation.write', 'record.hold', 'record.purge.approve', 'record.purge.request', 'record.retention.manage', 'role.draft', 'role.publish', 'reward.nomination.create', 'reward.program.manage', 'reward.program.publish', 'reward.review.decide', 'improvement.benefit.write', 'improvement.idea.decide', 'improvement.idea.submit', 'tug.execution.verify', 'value.dashboard.read', 'value.measurement.verify', 'value.measurement.write', 'voice.draft.read', 'voice.draft.write', 'workflow.approve', 'workflow.draft', 'workflow.operate', 'workflow.publish', 'workflow.read', 'workflow.start', 'workflow.task.decide',
  // UAT2 T37: codes the server added later (crew welfare, PTW, emergency, operations records...). A full UAT role records
  // them all, and one missing code made every record of that user unreadable. audit-capabilities-sync.test.ts keeps this in step.
  'crew.rotation.apply', 'crew.welfare.read', 'crew.welfare.verify', 'crew.welfare.write', 'cyber.ot.authorize', 'departure.context.verify', 'departure.context.write', 'env.book.acceptance.verify', 'hse.emergency.approve', 'hse.emergency.dpa.acknowledge', 'crew.appraisal.read', 'crew.appraisal.write', 'crew.appraisal.review', 'crew.appraisal.witness', 'crew.appraisal.template.write', 'crew.appraisal.template.approve', 'hse.sms_review.read', 'hse.sms_review.write', 'hse.sms_review.dpa.respond', 'hse.sms_review.verify', 'hse.emergency.read', 'hse.emergency.support', 'hse.emergency.write', 'hse.ptw.approve', 'hse.ptw.close', 'hse.simops.create', 'hse.simops.update', 'hse.simops.submit', 'hse.simops.revise', 'hse.simops.withdraw', 'hse.simops.review.approve', 'hse.simops.review.return', 'hse.simops.review.reject', 'hse.ptw.gas.record', 'hse.ptw.isolation.verify', 'hse.ptw.read', 'hse.ptw.write', 'operations.record.read', 'operations.record.verify', 'operations.record.write', 'tug.job.closure.verify',
  // IDENTITY-LOCAL-01: built-in identity, group/title and platform tenancy administration codes.
  'identity.account.read', 'identity.account.manage', 'identity.session.manage', 'identity.policy.read', 'identity.policy.manage', 'identity.policy.approve',
  'identity.provider.manage', 'identity.impersonate', 'identity.group.read', 'identity.group.manage', 'identity.title.manage', 'platform.tenant.read', 'platform.tenant.manage',
  // OFF-08 (RAD-002-AC2): value-free review of every actor's offline material conflicts.
  'sync.conflict.review',
  // OFF-09: offline policy setting read / proposal / second-person approval.
  'sync.policy.read', 'sync.policy.draft', 'sync.policy.approve',
  // PS-VDR-AN-01: voyage data recorder device profile, preservation task, packages, timeline, review and dashboard.
  'vdr.profile.read', 'vdr.profile.edit', 'vdr.applicability.assess', 'vdr.task.open', 'vdr.task.report', 'vdr.task.verify', 'vdr.package.import', 'vdr.timeline.read', 'vdr.finding.draft', 'vdr.dashboard.read', 'vdr.exception.review',
  // PS-VDR-AN-01 G22 phases 2-3: automation setting proposal and second-person approval.
  'vdr.settings.draft', 'vdr.settings.approve',
])
/** Closed server permission vocabulary (read-only view for tests and diagnostics). */
export const knownAuditCapabilities: ReadonlySet<string> = auditCapabilities
function invalid(): never { throw new ApiError(502, 'invalid_audit_contract') }
// UAT5: the added record types carry the closed codes of their own modules (states, kinds, decisions, flags). The server
// projection (AuditMetadata) throws on any value outside its closed list; here a field of those types is checked by shape:
// a code without spaces, a number, an id or a time, never free text. Withheld fields keep null values.
const shapeField = /^[A-Z][A-Za-z]{1,47}$/
const shapeValue = (v: unknown) => v === null || typeof v === 'string' && v.length <= 64 &&
  (/^[A-Za-z0-9][A-Za-z0-9_.:-]{0,63}$/.test(v) || isGuid(v) || timestamp(v))
function shapeChanges(values: unknown[]): Change[] {
  const seen = new Set<string>()
  return values.map(v => {
    if (!object(v) || !keys(v, ['field', 'before', 'after', 'evidence']) || typeof v.field !== 'string' || !shapeField.test(v.field) || seen.has(v.field) ||
      typeof v.evidence !== 'string' || !['ValuesWithheld', 'RevisionReference', 'Allowlisted'].includes(v.evidence)) return invalid()
    seen.add(v.field)
    if (v.evidence !== 'Allowlisted' ? v.before !== null || v.after !== null : !shapeValue(v.before) || !shapeValue(v.after)) return invalid()
    if (v.field === 'CommandName' && (v.before !== null || typeof v.after !== 'string' || !operationReasons.has(v.after))) return invalid()
    if (contextFields.has(v.field) && v.field !== 'CommandName' && (v.before !== null || v.after === null || !safeChangeValue(v.field, v.after))) return invalid()
    return v as Change
  })
}
export function changes(summary: string | null, entityType?: string): Change[] {
  if (summary === null) return []
  let values: unknown
  try { values = JSON.parse(summary) } catch { return invalid() }
  if (!Array.isArray(values) || values.length > 20) return invalid()
  if (entityType && shapeCheckedAuditTypes.has(entityType)) return shapeChanges(values)
  const seen = new Set<string>()
  return values.map(v => {
    if (!object(v) || !keys(v, ['field', 'before', 'after', 'evidence']) || typeof v.field !== 'string' ||
      !changeFields.has(v.field) || seen.has(v.field) ||
      (typeof v.evidence !== 'string' || !['ValuesWithheld', 'RevisionReference', 'Allowlisted'].includes(v.evidence))) return invalid()
    const field = v.field
    seen.add(field)
    const expected = field === 'ContentJson' ? 'RevisionReference' : withheldFields.has(field) ? 'ValuesWithheld' : 'Allowlisted'
    if (v.evidence !== expected) return invalid()
    if (withheldFields.has(field) || field === 'ContentJson' ? v.before !== null || v.after !== null
      : !safeChangeValue(field, v.before) || !safeChangeValue(field, v.after)) return invalid()
    if (contextFields.has(field) && (v.before !== null || v.after === null)) return invalid()
    return v as Change
  })
}
export function decodeAuditRecord(v: unknown): AuditRecord {
  const names = ['id', 'occurredAt', 'actorReference', 'actorType', 'action', 'entityType', 'resourceId', 'vesselId', 'capabilityContext', 'roleContext', 'changeSummary', 'beforeVersion', 'afterVersion', 'beforeRevision', 'afterRevision', 'reasonStatus', 'correlationId', 'metadataStatus', 'revisionHref', 'entityCode', 'actorDisplay']
  if (!object(v) || !keys(v, names) || !isGuid(v.id) || typeof v.occurredAt !== 'string' || !timestamp(v.occurredAt) ||
    !(v.actorReference === null || isGuid(v.actorReference) || v.actorReference === 'system:seed-import') ||
    typeof v.actorType !== 'string' || !['User', 'System', 'Unavailable'].includes(v.actorType) || typeof v.action !== 'string' || !['Added', 'Modified', 'Deleted'].includes(v.action) ||
    !auditTypes.includes(v.entityType as typeof auditTypes[number]) || v.entityCode !== auditEntityCodes[v.entityType as typeof auditTypes[number]] ||
    !auditActorDisplays.includes(v.actorDisplay as typeof auditActorDisplays[number]) || !nullableGuid(v.resourceId) || !nullableGuid(v.vesselId) ||
    !revision(v.beforeVersion) || (typeof v.beforeVersion === 'number' && v.beforeVersion > 4294967295) || !revision(v.afterVersion) || (typeof v.afterVersion === 'number' && v.afterVersion > 4294967295) || !revision(v.beforeRevision) || !revision(v.afterRevision) ||
    !(v.reasonStatus === null || typeof v.reasonStatus === 'string' && ['NotRequiredForCommand', 'RecordedControlledCode', 'RecordedProtected', 'SystemOperation', 'HistoricalUnavailable'].includes(v.reasonStatus)) ||
    typeof v.metadataStatus !== 'string' || !['Recorded', 'HistoricalMetadataUnavailable', 'CapabilityContextUnavailable'].includes(v.metadataStatus) ||
    !(v.correlationId === null || isGuid(v.correlationId) || typeof v.correlationId === 'string' && v.correlationId.length === 32 && /^[0-9a-f]{32}$/i.test(v.correlationId)) || !(v.changeSummary === null || typeof v.changeSummary === 'string' && v.changeSummary.length <= 2048) ||
    !(v.roleContext === null || typeof v.roleContext === 'string' && v.roleContext.length <= 600 && v.roleContext.split(',').length <= 16 && v.roleContext.split(',').every(isGuid) && new Set(v.roleContext.split(',')).size === v.roleContext.split(',').length) ||
    // U-02: a broad role joins 300+ known codes (no 2048 cap any more); each code once and from the closed list only.
    !(v.capabilityContext === null || typeof v.capabilityContext === 'string' && v.capabilityContext.length <= 16384 && v.capabilityContext.split(',').every(p => auditCapabilities.has(p)) && new Set(v.capabilityContext.split(',')).size === v.capabilityContext.split(',').length) ||
    !(v.revisionHref === null || v.revisionHref === `/api/v1/audit/${v.id}/revision` && integer(v.afterRevision, 1) && isGuid(v.resourceId))) return invalid()
  const summary = changes(v.changeSummary as string | null, v.entityType as string)
  const withheld = v.actorDisplay === 'Withheld'
  if (withheld && (!shapeCheckedAuditTypes.has(v.entityType as string) || v.actorReference !== null || v.roleContext !== null || v.capabilityContext !== null || v.correlationId !== null)) return invalid()
  if (v.reasonStatus === 'RecordedControlledCode' || v.reasonStatus === 'RecordedProtected') {
    const command = summary.find(x => x.field === 'CommandName')?.after
    const reason = summary.find(x => x.field === 'TechnicalReasonCode')?.after
    const scope = summary.find(x => x.field === 'ScopeKind')?.after
    if (!command || !reason || operationReasons.get(command) !== reason || !scope || scope === 'Unresolved' ||
      v.actorType !== 'User' || !isGuid(v.resourceId) || (!withheld && (!isGuid(v.actorReference) || !v.roleContext || !v.capabilityContext || !v.correlationId)) || v.metadataStatus !== 'Recorded' ||
      (scope === 'Vessel' ? !isGuid(v.vesselId) : v.vesselId !== null)) return invalid()
  }
  if (v.reasonStatus === 'SystemOperation' && v.actorType !== 'System') return invalid()
  return v as AuditRecord
}
export function decodeAuditPage(v: unknown, limit: number): AuditPage {
  if (!object(v) || !keys(v, ['items', 'total', 'limit', 'nextCursor']) || !Array.isArray(v.items) || v.items.length > limit ||
    !integer(v.total) || v.total < v.items.length || v.limit !== limit || v.nextCursor !== null && v.total <= v.items.length ||
    !(v.nextCursor === null || typeof v.nextCursor === 'string' && /^\d{18}~\d{18}~[0-9a-f-]{36}$/.test(v.nextCursor) && isGuid(v.nextCursor.split('~')[2]) && v.items.length === limit)) return invalid()
  const ids = v.items.map(x => object(x) && isGuid(x.id) ? x.id : null)
  if (ids.some(x => x === null) || new Set(ids).size !== ids.length) return invalid()
  // One record outside the closed vocabulary is withheld for review; it never hides the whole history.
  const items: AuditRecord[] = []
  for (const raw of v.items) { try { items.push(decodeAuditRecord(raw)) } catch (e) { if (!(e instanceof ApiError)) throw e } }
  return { items, total: v.total, limit, nextCursor: v.nextCursor as string | null, withheld: v.items.length - items.length }
}
export const auditPage = async (query: string, signal: AbortSignal) => {
  const filters = new URLSearchParams(query)
  const allowed = ['vesselId', 'resourceId', 'entityType', 'action', 'from', 'to', 'cursor', 'actorId', 'sort', 'dir', 'limit']
  if (query.length > 1024 || Array.from(filters.keys()).some(k => !allowed.includes(k) || filters.getAll(k).length !== 1)) return invalid()
  // QA-062 remainder: the server sorts all matching records by one whitelisted key; a person filter is an account id.
  if (filters.has('sort') && !auditSorts.includes(filters.get('sort') as AuditSort) || filters.has('dir') && !['asc', 'desc'].includes(filters.get('dir')!) ||
    filters.has('actorId') && !isGuid(filters.get('actorId')) || filters.has('limit') && !['10', '25', '50', '100'].includes(filters.get('limit')!)) return invalid()
  const limit = Number(filters.get('limit') ?? 25); filters.delete('limit')
  // An account id arrives lowercase from the server; a pasted or linked uppercase id is the same person, so it is sent and compared lowercase.
  if (filters.has('actorId')) filters.set('actorId', filters.get('actorId')!.toLowerCase())
  const rest = filters.toString()
  // QA-062: the server applies the date range (inclusive UTC days); a row outside it is a contract breach, as for the other filters.
  const from = filters.get('from'), to = filters.get('to')
  if ([from, to].some(d => d !== null && !/^\d{4}-\d{2}-\d{2}$/.test(d))) return invalid()
  const page = decodeAuditPage(await request<unknown>(`audit?limit=${limit}${rest ? `&${rest}` : ''}`, signal), limit)
  if (!filters.has('cursor') && page.items.length + page.withheld !== Math.min(limit, page.total)) return invalid()
  if (page.items.some(row => ['vesselId', 'resourceId', 'entityType', 'action'].some(k => filters.has(k) && row[k as keyof AuditRecord] !== filters.get(k)))) return invalid()
  // A person's rows name that person; the server never returns a withheld row (anonymous report) for a person filter.
  if (filters.has('actorId') && page.items.some(row => row.actorDisplay === 'Withheld' || row.actorReference !== filters.get('actorId'))) return invalid()
  if (page.items.some(row => (from !== null && new Date(row.occurredAt).toISOString().slice(0, 10) < from) || (to !== null && new Date(row.occurredAt).toISOString().slice(0, 10) > to))) return invalid()
  return page
}
export const auditSorts = ['time', 'actor', 'action', 'entityType'] as const
export type AuditSort = typeof auditSorts[number]
/** The deepest position the server pages to (AuditHistoryEndpoints.MaxOffset); a deeper page is refused, narrow the filter instead. */
export const auditMaxOffset = 10000
/** The cursor of a page chosen by number: the cutoff of the first read and the position (GET /api/v1/audit pages under one cutoff).
 *  The size is the page size the cursor is read with (the current limit), never an assumed default. */
export function auditPageCursor(cursor: string | null, page: number, size: number): string | null {
  const cutoff = cursor?.split('~')[0]
  return page <= 1 || !cutoff || !/^\d{1,19}$/.test(cutoff) ? null : `${cutoff}~p${(page - 1) * size}`
}
/** The page number of an offset cursor (1 for the first page or a keyset cursor). */
export function auditCursorPage(cursor: string | null, size: number): number {
  const m = cursor ? /^\d{1,19}~p(\d{1,6})$/.exec(cursor) : null
  return m ? Math.floor(Number(m[1]) / size) + 1 : 1
}
export type AuditPerson = { accountId: string; displayName: string }
/** QA-062: people to filter the history by, found by part of their name under the reader's own name rights (at least 2 characters). */
export const auditPeople = async (q: string, signal: AbortSignal): Promise<{ items: AuditPerson[]; incomplete: boolean }> => {
  const needle = q.trim()
  if (needle.length < 2 || needle.length > 100) return { items: [], incomplete: false }
  const v = await request<unknown>(`audit/people?q=${encodeURIComponent(needle)}`, signal)
  if (!object(v) || !keys(v, ['items', 'incomplete']) || !Array.isArray(v.items) || v.items.length > 20 || typeof v.incomplete !== 'boolean' ||
    !v.items.every(p => object(p) && keys(p, ['accountId', 'displayName']) && isGuid(p.accountId) && typeof p.displayName === 'string' && p.displayName.length > 0 && p.displayName.length <= 400)) return invalid()
  return { items: v.items as AuditPerson[], incomplete: v.incomplete }
}
export const auditDetail = async (id: string, signal: AbortSignal) => {
  if (!isGuid(id)) return invalid()
  const row = decodeAuditRecord(await request<unknown>(`audit/${id}`, signal))
  if (row.id !== id) return invalid()
  return row
}
/**
 * UAT5: in-app route of the record an audit row is about (same routes as the notice bell, InboxNotices.cs). The module page
 * still authorizes the reader; null when the row has no record page. A route never carries more than the row's own ids.
 */
export function auditRecordHref(row: Pick<AuditRecord, 'entityType' | 'resourceId' | 'vesselId' | 'changeSummary'>): string | null {
  const r = row.resourceId && isGuid(row.resourceId) ? row.resourceId : null
  const v = row.vesselId && isGuid(row.vesselId) ? row.vesselId : null
  const q = (base: string, params: Record<string, string | null>) => {
    const s = new URLSearchParams(Object.entries(params).filter((e): e is [string, string] => !!e[1])).toString()
    return s ? `${base}?${s}` : base
  }
  switch (row.entityType) {
    case 'WorkPermit': case 'WorkPermitEvent': case 'WorkPermitIsolation': case 'WorkPermitGasReading':
      return q('/app/ptw-center', { vessel: v, permit: r })
    case 'SimopsReview': case 'SimopsReviewEvent': return q('/app/ptw-center', { vessel: v })
    case 'RiskAssessment': case 'RiskAssessmentRevision': case 'RiskAssessmentDecision': case 'RiskAssessmentAcknowledgement': case 'RiskPeriodicReview':
      return v ? q(`/app/risk-assessment/${v}`, { id: r }) : '/app/risk-assessment'
    case 'RiskTemplate': case 'RiskTemplateRevision': case 'RiskTemplateDecision': return q('/app/risk-template-library', { id: r })
    case 'RiskTemplateSuggestion': case 'RiskMethod': return '/app/risk-template-library'
    case 'SafetyEvent': case 'SafetyEventRevision': case 'SafetyEventTriage': case 'SafetyInvestigation': case 'SafetyInvestigationRevision': case 'SafetyInvestigationDecision':
      return q('/app/safety-events', { vessel: v, event: r })
    case 'MocRecord': case 'MocRevision': case 'MocDecision': case 'MocVessel': case 'MocImpactAssessment': case 'MocStep':
      return v ? q(`/app/management-of-change/${v}`, { id: r }) : '/app/management-of-change'
    case 'WorkOrder': case 'WorkOrderRevision': case 'WorkOrderExecution': case 'WorkOrderExecutionRevision':
      return v ? `/app/work-order-center/${v}` : '/app/work-order-center'
    case 'TugReadinessDecision': return q('/app/tug-readiness', { vessel: v })
    case 'IdeaRecord': case 'IdeaEvent': case 'IdeaEvaluation': return q('/app/idea-inbox', { id: r })
    case 'ReportDefinition': case 'ReportSchedule': case 'ReportRun': return '/app/saved-reports'
    case 'TenantDefinition': {
      let kind: string | null | undefined
      try { kind = changes(row.changeSummary, row.entityType).find(c => c.field === 'Kind')?.after } catch { kind = null }
      return kind === 'FIELD_SET' ? '/app/dynamic-fields' : '/app/system-lookups'
    }
    case 'Person': case 'PersonFieldRevision': return r ? `/app/people-workspace/${r}` : '/app/people-workspace'
    case 'Employment': return r ? `/app/people-workspace/employment/${r}` : '/app/people-workspace'
    case 'HrLeaveRequest': return r ? `/app/people-workspace/leave/${r}` : '/app/people-workspace/leave'
    case 'HrContract': return r ? `/app/people-workspace/contracts/${r}` : '/app/people-workspace/contracts'
    case 'HrShiftRoster': case 'HrShiftTemplate': return '/app/people-workspace/shifts'
    case 'HrExitPlan': case 'HrPlacement': case 'HrAssignment': case 'HrLeaveBalanceEntry': case 'HrAbsence': case 'HrTransfer': case 'HrDepartment': case 'HrRuleSet':
      return '/app/people-workspace'
    case 'Defect': case 'DefectRevision': case 'DefectLifecycle': case 'DefectLifecycleRecord': return v ? `/app/defects/${v}` : '/app/defects'
    default: return null
  }
}
