import { request } from './api'
import { ruleAnswers, ruleRef, type RuleAnswer, type RuleRef } from './company-rule-api'
import { calendar } from './date-validation'
import { arr, bool, decodeHr, guid, int, nul, one, rec, text, time, type Check, type HrCommand } from './hr-api'

// SCREENS-CREW client contract. Closed server shapes only: an unknown state, an extra member or a missing member is a
// contract failure (502). No decoder turns an unknown or withheld value into zero, ready or compliant.
export const crewPlanningKeys = ['competency-pool', 'competency-management', 'watchkeeping', 'emergency-role-readiness', 'crew-eligibility', 'crew-rotation-planner', 'ocimf-crew-matrix', 'fatigue-intelligence', 'crew-competence'] as const
export type CrewPlanningKey = typeof crewPlanningKeys[number]

const long: Check<string> = (v): v is string => typeof v === 'string' && v.length > 0 && v.length <= 4000
const date: Check<string> = (v): v is string => calendar(v)
const list = arr(text, 50)

export const definitionStates = ['DRAFT', 'IN_REVIEW', 'PUBLISHED', 'RETIRED'] as const
export const evidenceTypes = ['OBSERVED_TASK', 'SIMULATOR', 'DRILL', 'ORAL', 'WRITTEN', 'DOCUMENT_REVIEW'] as const
export type DefinitionContent = { title: string; family: string | null; statement: string | null; critical: boolean | null; vesselTypeScope: string | null; evidenceType: typeof evidenceTypes[number] | null
  sourceReference: string | null; regulatoryReference: string | null; validityMonths: number | null; scale: string | null; knowledge?: string; evaluationCriteria?: string }
const content0 = rec<Omit<DefinitionContent, 'knowledge' | 'evaluationCriteria'>>({ title: text, family: nul(text), statement: nul(long), critical: nul(bool), vesselTypeScope: nul(text), evidenceType: nul(one(evidenceTypes)),
  sourceReference: nul(text), regulatoryReference: nul(text), validityMonths: nul(int), scale: nul(text) })
// Optional parts of the standard: the server leaves them out when nobody entered them.
const content: Check<DefinitionContent> = (v): v is DefinitionContent => { const { knowledge, evaluationCriteria, ...base } = Object(v) as Record<string, unknown>; return [knowledge, evaluationCriteria].every(x => x === undefined || long(x)) && content0(base) }
export type Definition = { id: string; code: string; state: typeof definitionStates[number]; revision: number; publishedRevision: number | null; version: number; content: DefinitionContent
  missingFields: string[]; provenance: string; savedAt: string }
const definition = rec<Definition>({ id: guid, code: text, state: one(definitionStates), revision: int, publishedRevision: nul(int), version: int, content, missingFields: list, provenance: text, savedAt: time })
export type Pool = { items: Definition[]; truncated: boolean; canEdit: boolean; canPublish: boolean; evidenceTypes: string[]; qualifications: string[] }
const pool = rec<Pool>({ items: arr(definition, 500), truncated: bool, canEdit: bool, canPublish: bool, evidenceTypes: list, qualifications: list })
export type HistoryRow = { revision: number; state: string; action: string; reason: string | null; actorIsYou: boolean; savedAt: string }
export type DefinitionView = { definition: Definition; history: (HistoryRow & { content: DefinitionContent })[]; usage: { vesselId: string; vesselName: string; requirements: number }[]
  preparedByYou: boolean; canEdit: boolean; canPublish: boolean }
const definitionView = rec<DefinitionView>({ definition, history: arr(rec<HistoryRow & { content: DefinitionContent }>({ revision: int, state: text, action: text, reason: nul(text), actorIsYou: bool, savedAt: time, content }), 50),
  usage: arr(rec<DefinitionView['usage'][number]>({ vesselId: guid, vesselName: text, requirements: int }), 100), preparedByYou: bool, canEdit: bool, canPublish: bool })

export const nameStates = ['Visible', 'NotRecorded', 'Restricted', 'Unavailable'] as const
export type Member = { assignmentId: string; personId: string; displayName: string | null; nameState: typeof nameStates[number]; positionCode: string | null; rank: string | null
  from: string | null; to: string | null; presence: string }
const member0 = rec<Member>({ assignmentId: guid, personId: guid, displayName: nul(text), nameState: one(nameStates), positionCode: nul(text), rank: nul(text), from: nul(date), to: nul(date), presence: text })
// A name may appear only when the server says that it is visible.
export const member: Check<Member> = (v): v is Member => member0(v) && (v.nameState === 'Visible') === (v.displayName !== null)
const members = arr(member, 100)
type Window = { from: string; to: string }
const windowOf = rec<Window & { valid?: boolean }>({ from: date, to: date, valid: bool })

export const gapStates = ['SATISFIED', 'GAP', 'REVIEW_REQUIRED', 'ATTENTION', 'NOT_APPLICABLE'] as const
export type Standing = { assignmentId: string; requirementId: string; requirementType: string; reference: string; mandatory: boolean; gapState: typeof gapStates[number]; reason: string
  completedOn: string | null; validUntil: string | null; signOffOutcome: string | null; definitionId: string | null; definitionTitle: string | null; critical: boolean | null; publishedRevision: number | null
  recordId: string | null; requiredLevel: string | null; currentLevel: string | null; assessmentMethod: string | null; recordReference: string | null; objectiveEvidence: string | null; developmentAction: string | null; notes: string | null
  evidenceLabel: string | null; assessorDuty: string | null; assessorName: string | null; signedOffAt: string | null; renewalRule: string | null; requirementRegulatoryReference: string | null; companyStandardReference: string | null }
export type Standard = { id: string; statement: string | null; knowledge: string | null; evaluationCriteria: string | null; evidenceType: string | null; scale: string | null; vesselTypeScope: string | null; validityMonths: number | null
  sourceReference: string | null; regulatoryReference: string | null }
export type Management = { vesselId: string; window: Window; members: Member[]; rows: Standing[]; standards: Standard[]; truncated: boolean; qualifications: string[] }
const management = rec<Management>({ vesselId: guid, window: windowOf, members, truncated: bool, qualifications: list, rows: arr(rec<Standing>({ assignmentId: guid, requirementId: guid, requirementType: text,
  reference: text, mandatory: bool, gapState: one(gapStates), reason: text, completedOn: nul(date), validUntil: nul(date), signOffOutcome: nul(text), definitionId: nul(guid), definitionTitle: nul(text),
  critical: nul(bool), publishedRevision: nul(int), recordId: nul(guid), requiredLevel: nul(text), currentLevel: nul(text), assessmentMethod: nul(text), recordReference: nul(text), objectiveEvidence: nul(long),
  developmentAction: nul(long), notes: nul(long), evidenceLabel: nul(text), assessorDuty: nul(text), assessorName: nul(text), signedOffAt: nul(time), renewalRule: nul(text), requirementRegulatoryReference: nul(text),
  companyStandardReference: nul(text) }), 20000), standards: arr(rec<Standard>({ id: guid, statement: nul(long), knowledge: nul(long), evaluationCriteria: nul(long), evidenceType: nul(text), scale: nul(text), vesselTypeScope: nul(text),
  validityMonths: nul(int), sourceReference: nul(text), regulatoryReference: nul(text) }), 500) })

export const restStates = ['NO_VERIFIED_RECORD', 'INCOMPLETE_RECORD', 'BELOW_STATED_MINIMUM', 'STATED_MINIMUM_MET_RULE_NOT_APPROVED'] as const
const measureStates = ['UNKNOWN', ...restStates] as const
export type Measurement = { code: string; windowSeconds: number; minimumRestSeconds: number; state: typeof measureStates[number]; lowestRestSeconds: number | null; lowestWindowEndUtc: string | null
  completeCoverage: boolean; source: string }
const measurement = rec<Measurement>({ code: text, windowSeconds: int, minimumRestSeconds: int, state: one(measureStates), lowestRestSeconds: nul(int), lowestWindowEndUtc: nul(time), completeCoverage: bool, source: text })
export type RestResult = { state: typeof restStates[number]; measurements: Measurement[]; workSeconds: number; restSeconds: number; unknownSeconds: number }
// The judgement with the approved company rule; null while no rule is approved.
export type RestVerdict = { state: 'COMPLIANT' | 'NON_COMPLIANT' | 'UNKNOWN'; reason: string }
export type RestRow = { member: Member; result: RestResult; coverage: 'COMPLETE' | 'INCOMPLETE' | 'NO_RECORD'; verdict: RestVerdict | null }
export const ledgerStates = ['DRAFT', 'SUBMITTED', 'RETURNED', 'VERIFIED', 'WITHDRAWN'] as const
export type Ledger = { id: string; assignmentId: string; coverageStart: string; coverageEnd: string; state: typeof ledgerStates[number]; revision: number; version: number }
const ledger = rec<Ledger>({ id: guid, assignmentId: guid, coverageStart: time, coverageEnd: time, state: one(ledgerStates), revision: int, version: int })
export type RestRule = { code: string; windowSeconds: number; minimumRestSeconds: number; source: string }
export type WorkRest = { vesselId: string; periodStart: string; periodEnd: string; assessedAt: string; rows: RestRow[]; ledgers: Ledger[]; truncated: boolean; statedMinimums: RestRule[]; ruleState: 'REVIEW' | 'APPROVED'
  workCategories: string[]; canWrite: boolean; canVerify: boolean; qualifications: string[] }
const workRest0 = rec<WorkRest>({ vesselId: guid, periodStart: time, periodEnd: time, assessedAt: time, truncated: bool, ledgers: arr(ledger, 500), ruleState: one(['REVIEW', 'APPROVED']), workCategories: list, canWrite: bool,
  canVerify: bool, qualifications: list, statedMinimums: arr(rec<RestRule>({ code: text, windowSeconds: int, minimumRestSeconds: int, source: text }), 10),
  rows: arr(rec<RestRow>({ member, verdict: nul(rec<RestVerdict>({ state: one(['COMPLIANT', 'NON_COMPLIANT', 'UNKNOWN']), reason: text })), coverage: one(['COMPLETE', 'INCOMPLETE', 'NO_RECORD']), result: rec<RestResult>({ state: one(restStates), measurements: arr(measurement, 10), workSeconds: int, restSeconds: int, unknownSeconds: int }) }), 100) })
// "Minimum met" with incomplete coverage is contradictory and refused instead of shown.
const consistent = (v: WorkRest) => v.rows.every(r => r.verdict === null || v.ruleState === 'APPROVED' || r.verdict.state === 'UNKNOWN' && ['WORK_REST_COUNT_METHOD_NOT_SET', 'WORK_REST_SHORTEST_PERIOD_NOT_SET'].includes(r.verdict.reason)) && v.rows.every(r => r.result.state !== 'STATED_MINIMUM_MET_RULE_NOT_APPROVED' || r.result.measurements.length > 0 && r.result.measurements.every(m => m.completeCoverage && m.lowestRestSeconds !== null))
export const classifications = ['WORK', 'REST', 'UNKNOWN'] as const
export type Segment = { startUtc: string; endUtc: string; classification: typeof classifications[number]; workCategory: string | null }
export type LedgerView = { ledger: Ledger; segments: Segment[]; uncoveredSeconds: number; history: (HistoryRow & { origin: string; sourceReference: string | null })[]; preparedByYou: boolean; canWrite: boolean; canVerify: boolean }
const ledgerView = rec<LedgerView>({ ledger, segments: arr(rec<Segment>({ startUtc: time, endUtc: time, classification: one(classifications), workCategory: nul(text) }), 96), uncoveredSeconds: int, preparedByYou: bool,
  canWrite: bool, canVerify: bool, history: arr(rec<LedgerView['history'][number]>({ revision: int, state: text, action: text, reason: nul(text), actorIsYou: bool, savedAt: time, origin: text, sourceReference: nul(text) }), 50) })

export const eligibilityStates = ['ELIGIBLE', 'ATTENTION', 'NOT_ELIGIBLE', 'REVIEW_REQUIRED'] as const
const severities = [...eligibilityStates, 'INFO'] as const
export type Reason = { code: string; dimension: string; severity: typeof severities[number]; requirementId: string | null; sourceId: string | null }
export type Gap = { requirementId: string; type: string; mandatory: boolean; state: typeof gapStates[number]; reason: string; satisfiedBy: string | null }
export type EligibilityRow = { member: Member; state: typeof eligibilityStates[number]; reasons: Reason[]; gaps: Gap[] }
export type RequirementOption = { id: string; positionId: string; requirementType: string; reference: string }
const requirements = arr(rec<RequirementOption>({ id: guid, positionId: guid, requirementType: text, reference: text }), 500)
export type Eligibility = { vesselId: string; window: Window; rows: EligibilityRow[]; requirements: RequirementOption[]; truncated: boolean; authority: 'ADVISORY_ONLY_NOT_A_DECISION'; qualifications: string[] }
const eligibilityRow0 = rec<EligibilityRow>({ member, state: one(eligibilityStates), reasons: arr(rec<Reason>({ code: text, dimension: text, severity: one(severities), requirementId: nul(guid), sourceId: nul(guid) }), 500),
  gaps: arr(rec<Gap>({ requirementId: guid, type: text, mandatory: bool, state: one(gapStates), reason: text, satisfiedBy: nul(guid) }), 500) })
// ELIGIBLE together with a blocking reason is contradictory and refused.
const eligibilityRow: Check<EligibilityRow> = (v): v is EligibilityRow => eligibilityRow0(v) && (v.state !== 'ELIGIBLE' || v.reasons.every(r => r.severity === 'INFO'))
const eligibility = rec<Eligibility>({ vesselId: guid, window: windowOf, rows: arr(eligibilityRow, 100), requirements, truncated: bool, authority: one(['ADVISORY_ONLY_NOT_A_DECISION']), qualifications: list })

const checkStates = ['PASS', 'FAIL', 'UNKNOWN', 'NOT_APPLICABLE'] as const
export type Duty = { id: string; scenario: string; dutyCode: string; duty: string | null; assemblyPoint: string | null; primaryAssignmentId: string | null; substituteAssignmentId: string | null; requirementId: string | null
  vacancyReason: string | null; status: 'ACTIVE' | 'RETIRED'; revision: number; version: number; result: 'FAIL' | 'UNKNOWN' | 'RETIRED'; checks: { code: string; state: typeof checkStates[number] }[] }
const duty = rec<Duty>({ id: guid, scenario: text, dutyCode: text, duty: nul(text), assemblyPoint: nul(text), primaryAssignmentId: nul(guid), substituteAssignmentId: nul(guid), requirementId: nul(guid), vacancyReason: nul(text),
  status: one(['ACTIVE', 'RETIRED']), revision: int, version: int, result: one(['FAIL', 'UNKNOWN', 'RETIRED']), checks: arr(rec<Duty['checks'][number]>({ code: text, state: one(checkStates) }), 20) })
export type EmergencyRoles = { vesselId: string; window: Window; duties: Duty[]; members: Member[]; requirements: RequirementOption[]; truncated: boolean; canWrite: boolean; qualifications: string[] }
const emergencyRoles = rec<EmergencyRoles>({ vesselId: guid, window: windowOf, duties: arr(duty, 200), members, requirements, truncated: bool, canWrite: bool, qualifications: list })

export const planStates = ['DRAFT', 'SUBMITTED', 'RETURNED', 'REJECTED', 'CANCELLED', 'APPROVED', 'APPLIED'] as const
export const planningReasons = ['INITIAL_JOIN', 'RELIEF', 'TRANSFER'] as const
export type Plan = { id: string; personId: string; displayName: string | null; nameState: typeof nameStates[number]; currentAssignmentId: string | null; outgoingAssignmentId: string | null; positionId: string | null
  planningReason: typeof planningReasons[number]; plannedReliefOn: string | null; proposedFrom: string | null; proposedTo: string | null; travelLeadDays: number | null; notes: string | null
  state: typeof planStates[number]; stateReason: string | null; missingFields: string[]; preparedByYou: boolean; revision: number; version: number; savedAt: string }
const plan = rec<Plan>({ id: guid, personId: guid, displayName: nul(text), nameState: one(nameStates), currentAssignmentId: nul(guid), outgoingAssignmentId: nul(guid), positionId: nul(guid), planningReason: one(planningReasons),
  plannedReliefOn: nul(date), proposedFrom: nul(date), proposedTo: nul(date), travelLeadDays: nul(int), notes: nul(long), state: one(planStates), stateReason: nul(text), missingFields: list, preparedByYou: bool,
  revision: int, version: int, savedAt: time })
export type AssignmentOption = { assignmentId: string; personId: string; vesselId: string; vesselName: string; displayName: string | null; nameState: typeof nameStates[number]; positionCode: string | null
  from: string | null; to: string | null; contractEndDate: string | null }
const handover: Check<RuleRef> = (v): v is RuleRef => ruleRef(v) && v.kind === 'CREW_HANDOVER_RULE'
export type Rotation = { vesselId: string; plans: Plan[]; assignments: AssignmentOption[]; positions: { id: string; code: string; rank: string | null }[]; truncated: boolean; canWrite: boolean; canReview: boolean
  planningReasons: string[]; handoverRule: RuleRef | null; qualifications: string[] }
const rotation = rec<Rotation>({ vesselId: guid, plans: arr(plan, 200), truncated: bool, canWrite: bool, canReview: bool, planningReasons: list, handoverRule: nul(handover), qualifications: list,
  assignments: arr(rec<AssignmentOption>({ assignmentId: guid, personId: guid, vesselId: guid, vesselName: text, displayName: nul(text), nameState: one(nameStates), positionCode: nul(text), from: nul(date), to: nul(date), contractEndDate: nul(date) }), 500),
  positions: arr(rec<Rotation['positions'][number]>({ id: guid, code: text, rank: nul(text) }), 200) })

export type RotationSource = { code: 'SUITABILITY' | 'TRAVEL'; state: 'SUITABLE' | 'NOT_SUITABLE' | 'UNKNOWN' | 'WITHHELD'; reasons: string[] }
// There is no source for travel data, so it can never be anything but unknown.
const source0 = rec<RotationSource>({ code: one(['SUITABILITY', 'TRAVEL']), state: one(['SUITABLE', 'NOT_SUITABLE', 'UNKNOWN', 'WITHHELD']), reasons: list })
const source: Check<RotationSource> = (v): v is RotationSource => source0(v) && (v.code !== 'TRAVEL' || v.state === 'UNKNOWN')
export type RotationStep = HistoryRow & { positionId: string | null; planningReason: typeof planningReasons[number]; plannedReliefOn: string | null; proposedFrom: string | null; proposedTo: string | null; travelLeadDays: number | null; notes: string | null
  rule: RuleRef | null; answers: RuleAnswer[] | null; sources: RotationSource[] | null }
export type RotationDetail = { vesselId: string; plan: Plan; sources: RotationSource[]; handoverRule: RuleRef | null; approvalValidUntil: string | null; assignmentId: string | null; steps: { action: 'APPROVE' | 'APPLY'; refusal: string | null }[]; history: RotationStep[] }
const rotationDetail0 = rec<RotationDetail>({ vesselId: guid, plan, sources: arr(source, 5), handoverRule: nul(handover), approvalValidUntil: nul(time), assignmentId: nul(guid),
  steps: arr(rec<RotationDetail['steps'][number]>({ action: one(['APPROVE', 'APPLY']), refusal: nul(text) }), 2), history: arr(rec<RotationStep>({ revision: int, action: text, state: one(planStates), reason: nul(text), actorIsYou: bool, savedAt: time,
    positionId: nul(guid), planningReason: one(planningReasons), plannedReliefOn: nul(date), proposedFrom: nul(date), proposedTo: nul(date), travelLeadDays: nul(int), notes: nul(long), rule: nul(handover), answers: nul(ruleAnswers), sources: nul(arr(source, 5)) }), 200) })
// An approval always names its end, and an applied plan always names the assignment it created.
const rotationDetail: Check<RotationDetail> = (v): v is RotationDetail => rotationDetail0(v) && (v.plan.state !== 'APPROVED' || v.approvalValidUntil !== null) && (v.plan.state === 'APPLIED') === (v.assignmentId !== null) &&
  v.steps.every(s => v.plan.state === (s.action === 'APPROVE' ? 'SUBMITTED' : 'APPROVED'))

export const certificateStates = ['VERIFIED_CURRENT', 'UNVERIFIED', 'EXPIRED', 'EXPIRY_UNKNOWN', 'VERIFICATION_NEGATIVE', 'VERIFICATION_NOT_CURRENT'] as const
export type OcimfRow = { member: Member; declaredDaysOnVessel: number | null; declaredDaysInScope: number | null; experienceState: 'WITHHELD' | 'NOT_RECORDED' | 'DECLARED_UNVERIFIED' | 'UNAVAILABLE'
  declaredSeaServiceMonths: string | null; declaredTankerMonths: string | null; declaredCompanyMonths: string | null; certificateState: 'DECLARED' | 'WITHHELD'
  certificates: { typeReference: string | null; stcwReference: string | null; tankerRelevance: string | null; expiryDate: string | null; status: typeof certificateStates[number] }[] }
export type Ocimf = { vesselId: string; vesselName: string; matrixDate: string; rows: OcimfRow[]; truncated: boolean; ruleState: 'NOT_CONFIGURED'; unavailableFields: string[]; qualifications: string[] }
const ocimf = rec<Ocimf>({ vesselId: guid, vesselName: text, matrixDate: date, truncated: bool, ruleState: one(['NOT_CONFIGURED']), unavailableFields: list, qualifications: list, rows: arr(rec<OcimfRow>({ member,
  declaredDaysOnVessel: nul(int), declaredDaysInScope: nul(int), experienceState: one(['WITHHELD', 'NOT_RECORDED', 'DECLARED_UNVERIFIED', 'UNAVAILABLE']), declaredSeaServiceMonths: nul(text), declaredTankerMonths: nul(text),
  declaredCompanyMonths: nul(text), certificateState: one(['DECLARED', 'WITHHELD']), certificates: arr(rec<OcimfRow['certificates'][number]>({ typeReference: nul(text), stcwReference: nul(text), tankerRelevance: nul(text),
    expiryDate: nul(date), status: one(certificateStates) }), 1000) }), 100) })

const crew = (vessel: string) => `vessels/${encodeURIComponent(vessel)}/crew`
const range = (w: Window | null) => w ? `?from=${w.from}&to=${w.to}` : ''
const read = async <T,>(check: Check<T>, path: string, signal: AbortSignal, valid?: (x: T) => boolean) => decodeHr(check, await request<unknown>(path, signal), valid)
// An answer for another vessel is a contract failure, never shown under the requested one.
const same = (vessel: string) => (v: { vesselId: string }) => v.vesselId.toLowerCase() === vessel.toLowerCase()
export const crewPlanningApi = {
  pool: (signal: AbortSignal) => read(pool, 'competency-pool', signal),
  definition: (id: string, signal: AbortSignal) => read(definitionView, `competency-pool/${encodeURIComponent(id)}`, signal),
  management: (vessel: string, w: Window | null, signal: AbortSignal) => read(management, `${crew(vessel)}/competency-management${range(w)}`, signal, same(vessel)),
  workRest: (vessel: string, w: Window | null, signal: AbortSignal) => read(workRest0, `${crew(vessel)}/work-rest${range(w)}`, signal, v => same(vessel)(v) && consistent(v)),
  ledger: (vessel: string, id: string, signal: AbortSignal) => read(ledgerView, `${crew(vessel)}/work-rest/ledgers/${encodeURIComponent(id)}`, signal),
  eligibility: (vessel: string, w: Window | null, signal: AbortSignal) => read(eligibility, `${crew(vessel)}/eligibility${range(w)}`, signal, same(vessel)),
  emergencyRoles: (vessel: string, w: Window | null, signal: AbortSignal) => read(emergencyRoles, `${crew(vessel)}/emergency-roles${range(w)}`, signal, same(vessel)),
  rotation: (vessel: string, signal: AbortSignal) => read(rotation, `${crew(vessel)}/rotation-plans`, signal, same(vessel)),
  rotationPlan: (vessel: string, id: string, signal: AbortSignal) => read(rotationDetail, `${crew(vessel)}/rotation-plans/${encodeURIComponent(id)}`, signal, v => same(vessel)(v) && v.plan.id === id),
  ocimf: (vessel: string, day: string, signal: AbortSignal) => read(ocimf, `${crew(vessel)}/ocimf-matrix${day ? `?date=${day}` : ''}`, signal, same(vessel)),
}
// NP-04 monthly rest-hour record (MLC A2.3, STCW A-VIII/1): one month in half-hour cells, day checks of the approved rule, signatures, A2.3.14 exceptions and the breach list.
export const restCells = ['W', 'R', 'U', 'M'] as const
export const restSignatureRoles = ['SEAFARER', 'MASTER'] as const
export const restExceptionStates = ['REQUESTED', 'APPROVED', 'REJECTED'] as const
const verdictStates = ['COMPLIANT', 'NON_COMPLIANT', 'UNKNOWN'] as const
const gridRow: Check<string> = (v): v is string => typeof v === 'string' && /^[WRUM]{48}$/.test(v)
export type RestDay = { date: string; workSeconds: number; restSeconds: number; unknownSeconds: number; restPeriods: number; longestRestSeconds: number; state: typeof verdictStates[number]; reason: string }
const restDay = rec<RestDay>({ date, workSeconds: int, restSeconds: int, unknownSeconds: int, restPeriods: int, longestRestSeconds: int, state: one(verdictStates), reason: text })
// NP-04: a master signature names the Master appointment it was given under and whether that appointment is still valid; both null for the seafarer.
// REST-BACKEND-20261224 (MLC A2.3.12): a master signature given by a person authorized by the master names the authorization, the delegate's position and whether the
// authorization still holds; authorityId/appointmentCurrent then describe the granting master's appointment.
export type RestSignature = { id: string; role: typeof restSignatureRoles[number]; contentRevision: number; current: boolean; signerName: string | null; signerIsYou: boolean; signedAt: string
  authorityId: string | null; appointmentCurrent: boolean | null; delegationId: string | null; onBehalfPosition: string | null; authorizationCurrent: boolean | null }
const restSignature = rec<RestSignature>({ id: guid, role: one(restSignatureRoles), contentRevision: int, current: bool, signerName: nul(text), signerIsYou: bool, signedAt: time,
  authorityId: nul(guid), appointmentCurrent: nul(bool), delegationId: nul(guid), onBehalfPosition: nul(text), authorizationCurrent: nul(bool) })
export const restAuthorizationStates = ['ACTIVE', 'SCHEDULED', 'EXPIRED', 'REVOKED'] as const
export type RestAuthorization = { id: string; delegateAssignmentId: string; delegatePositionCode: string | null; delegateName: string | null; validFrom: string; validTo: string
  state: typeof restAuthorizationStates[number]; grantedByYou: boolean; forYou: boolean; reason: string | null; grantedAt: string; revokedAt: string | null; canRevoke: boolean; revision: number; version: number }
export type RestAuthorizations = { vesselId: string; items: RestAuthorization[]; canAuthorize: boolean; maximumDays: number; qualifications: string[] }
const restAuthorizations0 = rec<RestAuthorizations>({ vesselId: guid, canAuthorize: bool, maximumDays: int, qualifications: list,
  items: arr(rec<RestAuthorization>({ id: guid, delegateAssignmentId: guid, delegatePositionCode: nul(text), delegateName: nul(text), validFrom: time, validTo: time, state: one(restAuthorizationStates),
    grantedByYou: bool, forYou: bool, reason: nul(long), grantedAt: time, revokedAt: nul(time), canRevoke: bool, revision: int, version: int }), 100) })
export type RestException = { id: string; assignmentId: string; periodStart: string; periodEnd: string; basis: string; reason: string; state: typeof restExceptionStates[number]; requestedByYou: boolean
  requestedAt: string; decidedAt: string | null; decisionReason: string | null; revision: number; version: number }
const restException = rec<RestException>({ id: guid, assignmentId: guid, periodStart: time, periodEnd: time, basis: text, reason: long, state: one(restExceptionStates), requestedByYou: bool,
  requestedAt: time, decidedAt: nul(time), decisionReason: nul(long), revision: int, version: int })
export type RestMonth = { vesselId: string; month: string; member: Member; ledger: Ledger | null; grid: string[]; days: RestDay[]; contentRevision: number | null; signatures: RestSignature[]
  exceptions: RestException[]; ruleState: 'REVIEW' | 'APPROVED'; ruleReason: string; assessedAt: string; canWrite: boolean; canVerify: boolean; canSignAsSeafarer: boolean; canSignAsMaster: boolean; aligned: boolean; qualifications: string[]
  signAsDelegate: boolean; canAuthorize: boolean }
const restMonth0 = rec<RestMonth>({ vesselId: guid, month: text, member, ledger: nul(ledger), grid: arr(gridRow, 31), days: arr(restDay, 31), contentRevision: nul(int), signatures: arr(restSignature, 50),
  exceptions: arr(restException, 100), ruleState: one(['REVIEW', 'APPROVED']), ruleReason: text, assessedAt: time, canWrite: bool, canVerify: bool, canSignAsSeafarer: bool, canSignAsMaster: bool, aligned: bool, qualifications: list,
  signAsDelegate: bool, canAuthorize: bool })
// A compliant day needs an approved rule; without one every listed day stays unknown.
const restMonthConsistent = (v: RestMonth) => v.ruleState === 'APPROVED' || v.days.every(d => d.state === 'UNKNOWN')
export type RestViolationRow = { member: Member; day: string; state: 'BREACH' | 'EXCEPTED_A2_3_14'; reason: string; excepted: boolean; exceptionId: string | null }
export type RestViolations = { vesselId: string; month: string; rows: RestViolationRow[]; unknown: { member: Member; unknownDays: number; reason: string }[]; exceptions: RestException[]
  ruleState: 'REVIEW' | 'APPROVED'; ruleReason: string; truncated: boolean; assessedAt: string; canRequestException: boolean; canDecideException: boolean; exceptionBases: string[]; qualifications: string[] }
const restViolations0 = rec<RestViolations>({ vesselId: guid, month: text, truncated: bool, assessedAt: time, canRequestException: bool, canDecideException: bool, exceptionBases: list, qualifications: list,
  ruleState: one(['REVIEW', 'APPROVED']), ruleReason: text, exceptions: arr(restException, 500),
  rows: arr(rec<RestViolationRow>({ member, day: date, state: one(['BREACH', 'EXCEPTED_A2_3_14']), reason: text, excepted: bool, exceptionId: nul(guid) }), 5000),
  unknown: arr(rec<RestViolations['unknown'][number]>({ member, unknownDays: int, reason: text }), 100) })
const monthOf = (month: string) => /^\d{4}-\d{2}$/.test(month) ? month : ''
export const restRecordApi = {
  month: (vessel: string, assignment: string, month: string, signal: AbortSignal) =>
    read(restMonth0, `${crew(vessel)}/work-rest/months?assignmentId=${encodeURIComponent(assignment)}&month=${monthOf(month)}`, signal, v => same(vessel)(v) && v.member.assignmentId === assignment && restMonthConsistent(v)),
  violations: (vessel: string, month: string, signal: AbortSignal) =>
    read(restViolations0, `${crew(vessel)}/work-rest/violations?month=${monthOf(month)}`, signal, v => same(vessel)(v) && (v.ruleState === 'APPROVED' || v.rows.length === 0)),
  // A delegate signs on behalf of the master only while the authorization is current; the server decides, the list only shows.
  authorizations: (vessel: string, signal: AbortSignal) => read(restAuthorizations0, `${crew(vessel)}/work-rest/authorizations`, signal, same(vessel)),
  exportHref: (vessel: string, ledger: string, format: 'csv' | 'pdf') => `/api/v1/${crew(vessel)}/work-rest/ledgers/${encodeURIComponent(ledger)}/export?format=${format}`,
  violationsHref: (vessel: string, month: string) => `/api/v1/${crew(vessel)}/work-rest/violations/export?month=${monthOf(month)}`,
}

const pad = (n: number) => String(n).padStart(2, '0')
export const monthDays = (month: string) => { const [y, m] = month.split('-').map(Number); return new Date(Date.UTC(y, m, 0)).getUTCDate() }
export const monthStartIso = (month: string) => `${month}-01T00:00:00Z`
// The inverse of the server grid: equal neighbouring cells become one segment, unknown and mixed cells none, nothing after "end".
export function gridSegments(month: string, grid: string[], endMs: number): Segment[] {
  const start = Date.parse(monthStartIso(month)), out: Segment[] = []; let open: string | null = null, from = 0
  const iso = (ms: number) => { const d = new Date(ms); return `${d.getUTCFullYear()}-${pad(d.getUTCMonth() + 1)}-${pad(d.getUTCDate())}T${pad(d.getUTCHours())}:${pad(d.getUTCMinutes())}:00Z` }
  const close = (at: number) => { if (open && at > from) out.push({ startUtc: iso(from), endUtc: iso(at), classification: open === 'W' ? 'WORK' : 'REST', workCategory: null }); open = null }
  for (let d = 0; d < grid.length; d++) for (let c = 0; c < 48; c++) {
    const at = start + (d * 48 + c) * 1800000
    if (at >= endMs) { close(Math.min(at, endMs)); return out }
    const cell = grid[d][c]
    if (cell !== 'W' && cell !== 'R') { close(at); continue }
    if (open !== cell) { close(at); open = cell; from = at }
  }
  close(Math.min(start + grid.length * 86400000, endMs))
  return out
}
// The end of the record of a month: the month end, or the last whole half hour before now.
export const monthEndMs = (month: string, now: number) => Math.min(Date.parse(monthStartIso(month)) + monthDays(month) * 86400000, Math.floor(now / 1800000) * 1800000)

export const planningCommand = (path: string, body: Record<string, unknown>): HrCommand => ({ key: crypto.randomUUID(), method: 'POST', path, body })
export const crewPath = (vessel: string, path: string) => `${crew(vessel)}/${path}`
