import { request } from './api'
import { arr, bool, decodeHr, guid, int, nul, one, rec, text, time, type Check, type HrCommand } from './hr-api'

// Rules the sources leave to the company (50.01 §14-15, 60.01 paragraph 239 and 281, 63.04 §23). Closed wire decoding: a rule that calls itself
// approved without the person and the time of its approval is rejected. Nothing here is an expert approval or a legal text.
export const ruleKinds = ['MOC_IMPACT_METHOD', 'ARRIVAL_CHECKLIST', 'VOYAGE_CLOSURE_RULE', 'GOVERNANCE_REVIEW_POLICY', 'GOVERNANCE_MANDATE_POLICY', 'GOVERNANCE_INDEPENDENCE_POLICY',
  'CARGO_RULE_SET', 'SAFETY_CULTURE_METHOD', 'CUSTOMER_VALUE_METHOD', 'COPILOT_USE_RULE', 'CONFIDENTIAL_REPORTING_RULE', 'PORT_LIST', 'SUPPLIER_LIST', 'DRILL_INTERVAL_RULE'] as const
// 61.02 §6: the emergencies a drill interval can be set for.
export const emergencyScenarios = ['FIRE', 'COLLISION', 'GROUNDING', 'FLOODING', 'POLLUTION', 'MOB', 'BLACKOUT', 'STEERING_FAILURE', 'ABANDON_SHIP', 'MEDICAL', 'SECURITY'] as const
export const maxIntervalDays = 1830
// Lists of the company: every entry has a code and a name, and the other screens offer them as a choice.
export const listKinds: readonly string[] = ['PORT_LIST', 'SUPPLIER_LIST']
export const ruleKey = /^[A-Z0-9][A-Z0-9_-]{0,39}$/
export type RuleKind = typeof ruleKinds[number]
const ruleStates = ['DRAFT', 'APPROVED', 'SUPERSEDED', 'WITHDRAWN'] as const
export const mocAreas = ['PERMITS', 'OPERATIONS', 'BARRIERS', 'ISOLATIONS', 'PEOPLE', 'EQUIPMENT', 'TRAINING', 'REGULATORY'] as const
export const arrivalAreas = ['crew', 'technical', 'statutory', 'safety', 'emergency', 'duty', 'port', 'pilotage', 'cargo', 'weather'] as const
export const ruleApprovals = ['PLAN', 'MINUTES', 'GOVERNANCE_DIRECTIVE', 'RESOURCE_ALLOCATION', 'CAPA_REFERRAL', 'SOURCE_CHANGE_REQUEST', 'NO_ACTION', 'COMPLETION', 'CLOSE'] as const
export const ruleInputs = ['DOCUMENT', 'INSPECTION', 'FINDING', 'RISK', 'CHANGE'] as const
// 62.03, 61.01 §43, 63.05 §7 and 17.01 §32: what the cargo rule set, the two measuring methods and the rule for the assistant may name.
const cargoControls = ['SEGREGATION', 'MARKING', 'COMPATIBILITY', 'EVIDENCE_COMPLETENESS', 'CREW_COMPETENCE', 'EQUIPMENT', 'BULK_CONDITION', 'GRAIN_PLAN'] as const
const cargoAreas = ['CLASSIFICATION', ...cargoControls] as const, cargoForms = ['PACKAGED', 'SOLID_BULK', 'LIQUID_BULK', 'GAS_BULK', 'OTHER'] as const
const cargoApprovals = ['CARGO_CLASSIFICATION', 'CARGO_PASS', 'CARGO_NOT_APPLICABLE'] as const
const cargoPapers = ['DECLARATION', 'PACKING_CERTIFICATE', 'MANIFEST', 'STOWAGE_PLAN', 'CLASSIFICATION', 'COMPATIBILITY', 'EMS', 'MFAG', 'SDS', 'RESPONSE_PLAN', 'SHIPPER_DECLARATION', 'SCHEDULE', 'SAMPLING', 'LAB_RESULT', 'MOISTURE_SOURCE', 'TML_SOURCE',
  'GRAIN_AUTHORISATION', 'APPROVED_STABILITY_RESULT', 'LOADING_PLAN', 'OTHER_SOURCE'] as const
export const cultureMeasures = ['ORDINARY_OBSERVATION_SUBMISSIONS', 'PUBLISHED_LEARNING_CARDS', 'VERIFIED_LEARNING_FOLLOWUP_RATIO'] as const
const cultureReports = ['OBSERVATION', 'NEAR_MISS'] as const
export const valueMeasures = ['TASK_SUCCESS', 'EVIDENCE_SEARCH_TIME', 'DUPLICATE_ENTRY', 'EVIDENCE_COMPLETENESS', 'READINESS_ACCURACY', 'OFFLINE_SUCCESS', 'AI_CORRECTION', 'ADOPTION'] as const
export const copilotGroups = ['DOCUMENTS', 'CERTIFICATES', 'MAINTENANCE', 'VOYAGES', 'CARGO', 'LEARNING'] as const, answerServices = ['ANTHROPIC', 'TEST_EXTRACT'] as const
export const reportingAreas = ['PRIVACY_NOTICE', 'REPORTING_PROCEDURE'] as const
export const periods = [1, 3, 6, 12] as const
type Choices = { areas?: readonly string[]; covered?: readonly string[]; inputs?: readonly string[]; approvals?: readonly string[]; validity?: number; minimum?: number; measured?: true; required?: true; notApplicable?: true }
// What each kind asks for. A list that is not named here stays empty for that kind.
export const ruleShape: Record<RuleKind, Choices> = {
  MOC_IMPACT_METHOD: { areas: mocAreas, required: true }, ARRIVAL_CHECKLIST: { areas: arrivalAreas, covered: arrivalAreas, validity: 10080, required: true, notApplicable: true }, VOYAGE_CLOSURE_RULE: { required: true, notApplicable: true },
  GOVERNANCE_REVIEW_POLICY: { inputs: ruleInputs, minimum: 1 }, GOVERNANCE_MANDATE_POLICY: { approvals: ruleApprovals }, GOVERNANCE_INDEPENDENCE_POLICY: {},
  CARGO_RULE_SET: { areas: cargoAreas, covered: cargoForms, inputs: cargoPapers, approvals: cargoApprovals, validity: 129600, required: true, notApplicable: true },
  SAFETY_CULTURE_METHOD: { areas: cultureMeasures, covered: cultureReports, minimum: 10, measured: true }, CUSTOMER_VALUE_METHOD: { areas: valueMeasures, minimum: 1, measured: true },
  COPILOT_USE_RULE: { covered: copilotGroups, inputs: answerServices }, CONFIDENTIAL_REPORTING_RULE: { areas: reportingAreas }, PORT_LIST: {}, SUPPLIER_LIST: {}, DRILL_INTERVAL_RULE: { areas: emergencyScenarios },
}
export const everyHolder = 'PERMISSION_HOLDER'
export const checkAnswers = ['YES', 'NO', 'UNKNOWN', 'NOT_APPLICABLE'] as const
export const impactAnswers = ['AFFECTED', 'NOT_AFFECTED', 'UNKNOWN'] as const
const answers = ['YES', 'NO', 'UNKNOWN', 'NOT_APPLICABLE', 'AFFECTED', 'NOT_AFFECTED'] as const
export type Answer = typeof answers[number]

const long: Check<string> = (v): v is string => typeof v === 'string' && v.length > 0 && v.length <= 4000
const key: Check<string> = (v): v is string => typeof v === 'string' && ruleKey.test(v)
const hash: Check<string> = (v): v is string => typeof v === 'string' && /^[A-Fa-f0-9]{64}$/.test(v)
export type RuleItem = { key: string; text: string | null; area: string | null; required: boolean | null; allowNotApplicable: boolean | null; intervalDays?: number | null }
const item0 = rec<Omit<RuleItem, 'intervalDays'>>({ key, text: nul(text), area: nul(one([...mocAreas, ...arrivalAreas, ...cargoAreas, ...cultureMeasures, ...valueMeasures, ...reportingAreas, ...emergencyScenarios])), required: nul(bool), allowNotApplicable: nul(bool) })
// Only a drill interval has days; the server leaves the field out everywhere else.
const item: Check<RuleItem> = (v): v is RuleItem => {
  if (typeof v !== 'object' || v === null || !('intervalDays' in v)) return item0(v)
  const { intervalDays, ...rest } = v
  return item0(rest) && (intervalDays === null || int(intervalDays) && intervalDays >= 1 && intervalDays <= maxIntervalDays)
}
export type RuleMandate = { role: string | null; personId: string | null; approvals: string[] }
const mandate = rec<RuleMandate>({ role: nul(text), personId: nul(guid), approvals: arr(one([...ruleApprovals, ...cargoApprovals]), 20) })
export type RuleContent = { title: string | null; basis: string | null; items: RuleItem[]; acceptableAreas: string[]; validityMinutes: number | null; requireDeparture: boolean | null; minimumPresent: number | null
  requiredInputs: string[]; mandates: RuleMandate[]; chairMayApproveMinutes: boolean | null; participantMayDecide: boolean | null; verifierMayEvaluate: boolean | null; periodMonths: number | null }
const period: Check<number> = (v): v is number => typeof v === 'number' && (periods as readonly number[]).includes(v)
const covered = arr(one([...arrivalAreas, ...cargoForms, ...cultureReports, ...copilotGroups]), 10)
const content = rec<RuleContent>({ title: nul(text), basis: nul(long), items: arr(item, 500), acceptableAreas: covered, validityMinutes: nul(int), requireDeparture: nul(bool), minimumPresent: nul(int),
  requiredInputs: arr(one([...ruleInputs, ...cargoPapers, ...answerServices]), 20), mandates: arr(mandate, 200), chairMayApproveMinutes: nul(bool), participantMayDecide: nul(bool), verifierMayEvaluate: nul(bool), periodMonths: nul(period) })
// Nothing is preset: an unanswered field stays unanswered until a person answers it.
export const emptyRule = (): RuleContent => ({ title: null, basis: null, items: [], acceptableAreas: [], validityMinutes: null, requireDeparture: null, minimumPresent: null, requiredInputs: [], mandates: [],
  chairMayApproveMinutes: null, participantMayDecide: null, verifierMayEvaluate: null, periodMonths: null })
export type CompanyRule = { id: string; kind: RuleKind; revision: number; version: number; state: typeof ruleStates[number]; content: RuleContent; hash: string; missing: string[]; actorId: string; savedAt: string; provenance: string
  approvedBy: string | null; approvedAt: string | null; approvalReason: string | null; endedAt: string | null; endReason: string | null; canEdit: boolean; canApprove: boolean; canWithdraw: boolean }
const rule0 = rec<CompanyRule>({ id: guid, kind: one(ruleKinds), revision: int, version: int, state: one(ruleStates), content, hash, missing: arr(text, 20), actorId: guid, savedAt: time, provenance: text,
  approvedBy: nul(guid), approvedAt: nul(time), approvalReason: nul(text), endedAt: nul(time), endReason: nul(text), canEdit: bool, canApprove: bool, canWithdraw: bool })
const rule: Check<CompanyRule> = (v): v is CompanyRule => rule0(v) && (v.approvedBy === null) === (v.approvedAt === null) && (v.state !== 'APPROVED' || v.approvedAt !== null && v.missing.length === 0 && v.approvedBy !== v.actorId) &&
  (v.state !== 'DRAFT' || v.approvedAt === null) && (!v.canEdit || v.state === 'DRAFT') && (!v.canApprove || v.state === 'DRAFT' && v.missing.length === 0)
export type RulePerson = { id: string; roles: string[] }
export type CompanyRules = { items: CompanyRule[]; people: RulePerson[]; roles: string[]; canDraft: boolean; canApprove: boolean }
const rules0 = rec<CompanyRules>({ items: arr(rule, 200), people: arr(rec<RulePerson>({ id: guid, roles: arr(text, 50) })), roles: arr(text, 50), canDraft: bool, canApprove: bool })
// A kind never has two approved versions.
const oneApproved = (v: CompanyRules) => ruleKinds.every(k => v.items.filter(r => r.kind === k && r.state === 'APPROVED').length <= 1)

// The version an operational record works with.
export type RuleRef = { id: string; kind: RuleKind; revision: number; state: string; title: string; basis: string; items: RuleItem[]; acceptableAreas: string[]; validityMinutes: number | null; requireDeparture: boolean | null; approvedAt: string }
export const ruleRef = rec<RuleRef>({ id: guid, kind: one(ruleKinds), revision: int, state: one(['APPROVED', 'SUPERSEDED', 'WITHDRAWN']), title: text, basis: long, items: arr(item, 500), acceptableAreas: covered,
  validityMinutes: nul(int), requireDeparture: nul(bool), approvedAt: time })
export type RuleAnswer = { key: string; answer: Answer; note: string | null }
export const ruleAnswers = arr(rec<RuleAnswer>({ key, answer: one(answers), note: nul(long) }), 100)
// Every item of the rule version has exactly one answer.
export const answersMatch = (r: RuleRef, given: RuleAnswer[]) => given.length === r.items.length && r.items.every(i => given.some(a => a.key === i.key))

export const companyRuleApi = { list: async (signal: AbortSignal) => decodeHr(rules0, await request<unknown>('company-rules', signal), oneApproved) }
export const companyRuleCommand = (path: string, body: Record<string, unknown>): HrCommand => ({ key: crypto.randomUUID(), method: 'POST', path: 'company-rules' + path, body })
