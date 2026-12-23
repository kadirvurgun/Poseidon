import { request } from './api'
import { arr, bool, decodeHr, guid, int, nul, one, rec, text, time, type Check, type HrCommand } from './hr-api'

// Rules the sources leave to the company (50.01 §14-15, 60.01 paragraph 239 and 281, 63.04 §23). Closed wire decoding: a rule that calls itself
// approved without the person and the time of its approval is rejected. Nothing here is an expert approval or a legal text.
export const ruleKinds = ['MOC_IMPACT_METHOD', 'ARRIVAL_CHECKLIST', 'VOYAGE_CLOSURE_RULE', 'GOVERNANCE_REVIEW_POLICY', 'GOVERNANCE_MANDATE_POLICY', 'GOVERNANCE_INDEPENDENCE_POLICY',
  'CARGO_RULE_SET', 'SAFETY_CULTURE_METHOD', 'CUSTOMER_VALUE_METHOD', 'COPILOT_USE_RULE', 'CONFIDENTIAL_REPORTING_RULE', 'PORT_LIST', 'SUPPLIER_LIST',
  'CYBER_SEVERITY_SCALE', 'CYBER_RESPONSE_METHOD', 'CYBER_CLOSURE_RULE', 'CYBER_REQUIRED_CONTROLS', 'CREW_HANDOVER_RULE', 'REQUIRED_CERTIFICATES', 'REQUIRED_EVIDENCE', 'DRILL_INTERVAL_RULE', 'TUG_JOB_CLOSURE_RULE',
  'RECORD_BOOK_CODES', 'LOADLINE_METHODS', 'PTW_WORK_TYPES', 'PTW_GAS_LIMITS', 'IDEA_EVALUATION_METHOD', 'RISK_REVIEW_INTERVAL', 'CYBER_INVENTORY_RULE', 'SMS_REVIEW_INTERVAL', 'TUG_WEATHER_LIMITS', 'CREW_REST_RULE', 'REPORT_SCHEDULE_RULE'] as const
// IDEAS-RISK: the work types a review interval is set for (RiskPolicy.WorkTypes) and the one choice of the idea criteria.
export const riskReviewAreas = ['MAINTENANCE', 'HOT_WORK', 'ENCLOSED_SPACE', 'BUNKERING', 'CARGO', 'NAVIGATION', 'TOWAGE', 'OTHER'] as const
export const ideaCovered = ['ANONYMOUS_SUBMISSION'] as const
// QA RAD-005 m1/m2: at most one age limit (days) of the last check of a digital system, and the dotted software version case.
export const inventoryAreas = ['VERIFICATION_MAX_AGE'] as const, inventoryAllowed = ['DOTTED_SOFTWARE_VERSION'] as const
// 61.02 §6: the emergencies a drill interval can be set for.
export const emergencyScenarios = ['FIRE', 'COLLISION', 'GROUNDING', 'FLOODING', 'POLLUTION', 'MOB', 'BLACKOUT', 'STEERING_FAILURE', 'ABANDON_SHIP', 'MEDICAL', 'SECURITY'] as const
export const maxIntervalDays = 1830
// Lists of the company: every entry has a code and a name, and the other screens offer them as a choice.
export const listKinds: readonly string[] = ['PORT_LIST', 'SUPPLIER_LIST', 'CYBER_REQUIRED_CONTROLS', 'REQUIRED_CERTIFICATES', 'REQUIRED_EVIDENCE', 'RECORD_BOOK_CODES', 'LOADLINE_METHODS', 'PTW_WORK_TYPES']
// SHIP-RECORD-BOOKS: a record code of the company belongs to exactly one book; the book is the area of the entry.
export const recordBooks = ['OIL_PART_I', 'OIL_PART_II', 'NLS', 'GARBAGE', 'BWM', 'OTHER_ENVIRONMENTAL'] as const
// PTW (50.01 Rev3 paragraph 152): the company's gas thresholds, one decimal value per area (O2 and LEL in percent, H2S and CO in ppm, retest in minutes).
export const gasLimitAreas = ['O2_MIN', 'O2_MAX', 'LEL_MAX', 'H2S_MAX', 'CO_MAX', 'RETEST_MINUTES'] as const
// NP-02 (60.02 Rev2 §9): five weather limits per type of towage work, one decimal value per area (TugWeatherPolicy.Areas).
export const towageWork = ['Harbour Towage', 'Escort', 'Berthing Assist', 'Unberthing Assist', 'Standby', 'Emergency Towage', 'Sea Towage'] as const
export const weatherMetrics = ['WIND_MAX', 'GUST_MAX', 'WAVE_MAX', 'VISIBILITY_MIN', 'CURRENT_MAX'] as const
export const weatherArea = (work: string, metric: string) => `${work.toUpperCase().replaceAll(' ', '_')}__${metric}`
// The two times of an observation belong to the same rule and not to one type of work.
export const weatherTimes = ['OBSERVATION_MAX_AGE_MINUTES', 'OBSERVATION_BEFORE_START_MINUTES'] as const
export const weatherLimitAreas = [...towageWork.flatMap(w => weatherMetrics.map(m => weatherArea(w, m))), ...weatherTimes]
// 58.04 (MLC 2006 A2.3, STCW A-VIII/1): the hours of rest of the company, one value per area (CrewRestRulePolicy.Areas); the server refuses a looser value.
export const restAreas = ['REST_24H_MIN_HOURS', 'REST_7D_MIN_HOURS', 'REST_PARTS_MAX', 'REST_LONGEST_PART_MIN_HOURS', 'REST_GAP_MAX_HOURS', 'RECORD_MAX_AGE_HOURS', 'REST_SHORTEST_PERIOD_HOURS', 'REST_COUNT_METHOD', 'REST_COUNT_REFERENCE'] as const
// How the 24 hours are counted when the division of the rest is judged. The company chooses; nothing is preselected.
export const restMethods = ['FROM_DUTY', 'ANY_MOMENT'] as const
export const ruleKey = /^[A-Z0-9][A-Z0-9_-]{0,39}$/
export type RuleKind = typeof ruleKinds[number]
const ruleStates = ['DRAFT', 'APPROVED', 'SUPERSEDED', 'WITHDRAWN'] as const
export const mocAreas = ['PERMITS', 'OPERATIONS', 'BARRIERS', 'ISOLATIONS', 'PEOPLE', 'EQUIPMENT', 'TRAINING', 'REGULATORY'] as const
export const arrivalAreas = ['crew', 'technical', 'statutory', 'safety', 'emergency', 'duty', 'port', 'pilotage', 'cargo', 'weather'] as const
export const ruleApprovals = ['PLAN', 'MINUTES', 'GOVERNANCE_DIRECTIVE', 'RESOURCE_ALLOCATION', 'CAPA_REFERRAL', 'SOURCE_CHANGE_REQUEST', 'NO_ACTION', 'COMPLETION', 'CLOSE'] as const
export const ruleInputs = ['DOCUMENT', 'INSPECTION', 'FINDING', 'RISK', 'CHANGE', 'SMS_RECOMMENDATION'] as const
// 62.03, 61.01 §43, 63.05 §7 and 17.01 §32: what the cargo rule set, the two measuring methods and the rule for the assistant may name.
const cargoControls = ['SEGREGATION', 'MARKING', 'COMPATIBILITY', 'EVIDENCE_COMPLETENESS', 'CREW_COMPETENCE', 'EQUIPMENT', 'BULK_CONDITION', 'GRAIN_PLAN'] as const
const cargoAreas = ['CLASSIFICATION', ...cargoControls] as const, cargoForms = ['PACKAGED', 'SOLID_BULK', 'LIQUID_BULK', 'GAS_BULK', 'OTHER'] as const
const cargoApprovals = ['CARGO_CLASSIFICATION', 'CARGO_PASS', 'CARGO_NOT_APPLICABLE'] as const
const cargoPapers = ['DECLARATION', 'PACKING_CERTIFICATE', 'MANIFEST', 'STOWAGE_PLAN', 'CLASSIFICATION', 'COMPATIBILITY', 'EMS', 'MFAG', 'SDS', 'RESPONSE_PLAN', 'SHIPPER_DECLARATION', 'SCHEDULE', 'SAMPLING', 'LAB_RESULT', 'MOISTURE_SOURCE', 'TML_SOURCE',
  'GRAIN_AUTHORISATION', 'APPROVED_STABILITY_RESULT', 'LOADING_PLAN', 'OTHER_SOURCE'] as const
export const cultureMeasures = ['ORDINARY_OBSERVATION_SUBMISSIONS', 'PUBLISHED_LEARNING_CARDS', 'VERIFIED_LEARNING_FOLLOWUP_RATIO'] as const
const cultureReports = ['OBSERVATION', 'NEAR_MISS'] as const
export const valueMeasures = ['TASK_SUCCESS', 'EVIDENCE_SEARCH_TIME', 'DUPLICATE_ENTRY', 'EVIDENCE_COMPLETENESS', 'READINESS_ACCURACY', 'OFFLINE_SUCCESS', 'AI_CORRECTION', 'ADOPTION'] as const
export const copilotGroups = ['DOCUMENTS', 'CERTIFICATES', 'MAINTENANCE', 'VOYAGES', 'CARGO', 'LEARNING', 'TASKS'] as const, answerServices = ['ANTHROPIC', 'TEST_EXTRACT'] as const
export const reportingAreas = ['PRIVACY_NOTICE', 'REPORTING_PROCEDURE'] as const
export const periods = [1, 3, 6, 12] as const
// 63.06 CYP-006..012 and 52.01 §67: levels, steps and lists of the cyber rules, required certificates and the handover of a crew change.
export const severityLevels = ['LOW', 'MEDIUM', 'HIGH', 'CRITICAL'] as const, responseAreas = ['CONTAINMENT', 'OT_AUTHORISATION', 'NO_CONTAINMENT'] as const
export const restorationAreas: readonly string[] = ['IMPACT', 'RESTORATION'], closingAreas: readonly string[] = ['MONITORING', 'PERSONAL_DATA', 'RETENTION']
const closureAreas = ['IMPACT', 'RESTORATION', 'MONITORING', 'PERSONAL_DATA', 'RETENTION'] as const, controlAreas = ['CONTROL', 'ACCESS_REVIEW'] as const, vesselAreas = ['ALL_VESSELS', 'SHIPS', 'TUGS'] as const, crewSources = ['SUITABILITY', 'TRAVEL'] as const
const cyberApprovals = ['CYBER_CONTAINMENT', 'CYBER_OT_AUTHORISATION', 'CYBER_NO_CONTAINMENT'] as const, closureApprovals = ['CYBER_RESTORATION', 'CYBER_CLOSURE'] as const
type Choices = { areas?: readonly string[]; covered?: readonly string[]; inputs?: readonly string[]; approvals?: readonly string[]; validity?: number; minimum?: number; measured?: true; aged?: true; objectives?: true; control?: true; required?: true; notApplicable?: true; interval?: true; maxItems?: number; maxMinimum?: number }
// What each kind asks for. A list that is not named here stays empty for that kind.
export const ruleShape: Record<RuleKind, Choices> = {
  MOC_IMPACT_METHOD: { areas: mocAreas, required: true }, ARRIVAL_CHECKLIST: { areas: arrivalAreas, covered: arrivalAreas, validity: 10080, required: true, notApplicable: true }, VOYAGE_CLOSURE_RULE: { required: true, notApplicable: true },
  GOVERNANCE_REVIEW_POLICY: { inputs: ruleInputs, minimum: 1 }, GOVERNANCE_MANDATE_POLICY: { approvals: ruleApprovals }, GOVERNANCE_INDEPENDENCE_POLICY: {},
  CARGO_RULE_SET: { areas: cargoAreas, covered: cargoForms, inputs: cargoPapers, approvals: cargoApprovals, validity: 129600, required: true, notApplicable: true },
  SAFETY_CULTURE_METHOD: { areas: cultureMeasures, covered: cultureReports, minimum: 10, measured: true }, CUSTOMER_VALUE_METHOD: { areas: valueMeasures, minimum: 1, measured: true },
  COPILOT_USE_RULE: { covered: copilotGroups, inputs: answerServices }, CONFIDENTIAL_REPORTING_RULE: { areas: reportingAreas }, PORT_LIST: {}, SUPPLIER_LIST: {},
  CYBER_SEVERITY_SCALE: { areas: severityLevels }, CYBER_RESPONSE_METHOD: { areas: responseAreas, approvals: cyberApprovals, validity: 129600, required: true, notApplicable: true },
  CYBER_CLOSURE_RULE: { areas: closureAreas, approvals: closureApprovals, validity: 129600, required: true, notApplicable: true },
  CYBER_REQUIRED_CONTROLS: { areas: controlAreas, covered: severityLevels, aged: true, objectives: true }, CREW_HANDOVER_RULE: { covered: crewSources, validity: 129600, required: true, notApplicable: true },
  REQUIRED_CERTIFICATES: { areas: vesselAreas }, REQUIRED_EVIDENCE: { control: true }, DRILL_INTERVAL_RULE: { areas: emergencyScenarios, interval: true }, TUG_JOB_CLOSURE_RULE: { required: true, notApplicable: true },
  RECORD_BOOK_CODES: { areas: recordBooks }, LOADLINE_METHODS: {}, PTW_WORK_TYPES: {}, PTW_GAS_LIMITS: { areas: gasLimitAreas },
  IDEA_EVALUATION_METHOD: { covered: ideaCovered }, RISK_REVIEW_INTERVAL: { areas: riskReviewAreas, interval: true },
  SMS_REVIEW_INTERVAL: { interval: true, maxItems: 1 },
  CYBER_INVENTORY_RULE: { areas: inventoryAreas, covered: inventoryAllowed, interval: true, maxItems: 1 },
  TUG_WEATHER_LIMITS: { areas: weatherLimitAreas, validity: 10080 }, CREW_REST_RULE: { areas: restAreas },
  // NP-10: failed scheduled runs in a row before a report schedule pauses (1..20; the product uses 5 without an approved rule).
  REPORT_SCHEDULE_RULE: { minimum: 1, maxMinimum: 20 },
}
export const everyHolder = 'PERMISSION_HOLDER'
export const checkAnswers = ['YES', 'NO', 'UNKNOWN', 'NOT_APPLICABLE'] as const
export const impactAnswers = ['AFFECTED', 'NOT_AFFECTED', 'UNKNOWN'] as const
const answers = ['YES', 'NO', 'UNKNOWN', 'NOT_APPLICABLE', 'AFFECTED', 'NOT_AFFECTED'] as const
export type Answer = typeof answers[number]

const long: Check<string> = (v): v is string => typeof v === 'string' && v.length > 0 && v.length <= 4000
// Fields that only some kinds have are left out of the answer when they are empty.
const extra = <T extends object>(names: (keyof T & string)[], check: Check<unknown>, spec: Parameters<typeof rec<T>>[0]): Check<T> => { const base = rec<T>(spec)
  return (v): v is T => { if (typeof v !== 'object' || v === null) return false; const own = { ...v } as Record<string, unknown>; for (const n of names) { if (Object.hasOwn(own, n) && !check(own[n])) return false; delete own[n] } return base(own) } }
const key: Check<string> = (v): v is string => typeof v === 'string' && ruleKey.test(v)
const hash: Check<string> = (v): v is string => typeof v === 'string' && /^[A-Fa-f0-9]{64}$/.test(v)
export type RuleItem = { key: string; text: string | null; area: string | null; required: boolean | null; allowNotApplicable: boolean | null; control?: string | null; intervalDays?: number | null
  // UXF-08: company lists only - the optional English wording of text; the server leaves it out when not recorded.
  textEn?: string | null }
const item0 = extra<Omit<RuleItem, 'intervalDays'>>(['control', 'textEn'], nul(text), { key, text: nul(text), area: nul(one([...mocAreas, ...arrivalAreas, ...cargoAreas, ...cultureMeasures, ...valueMeasures, ...reportingAreas,
  ...severityLevels, ...responseAreas, ...closureAreas, ...controlAreas, ...vesselAreas, ...emergencyScenarios, ...recordBooks, ...gasLimitAreas, ...riskReviewAreas, ...inventoryAreas, ...weatherLimitAreas, ...restAreas])), required: nul(bool), allowNotApplicable: nul(bool) } as never)
// Only a drill interval has days; the server leaves the field out everywhere else.
const item: Check<RuleItem> = (v): v is RuleItem => {
  if (typeof v !== 'object' || v === null || !('intervalDays' in v)) return item0(v)
  const { intervalDays, ...rest } = v
  return item0(rest) && (intervalDays === null || int(intervalDays) && intervalDays >= 1 && intervalDays <= maxIntervalDays)
}
export type RuleMandate = { role: string | null; personId: string | null; approvals: string[] }
const mandate = rec<RuleMandate>({ role: nul(text), personId: nul(guid), approvals: arr(one([...ruleApprovals, ...cargoApprovals, ...cyberApprovals, ...closureApprovals]), 20) })
export type RuleContent = { title: string | null; basis: string | null; items: RuleItem[]; acceptableAreas: string[]; validityMinutes: number | null; requireDeparture: boolean | null; minimumPresent: number | null
  requiredInputs: string[]; mandates: RuleMandate[]; chairMayApproveMinutes: boolean | null; participantMayDecide: boolean | null; verifierMayEvaluate: boolean | null; periodMonths: number | null; recoveryMinutes?: number | null; dataLossMinutes?: number | null
  // COPILOT_USE_RULE only (UAT5-COPILOT-MODEL): the model of the answer service; null or absent is the server default.
  model?: string | null }
const period: Check<number> = (v): v is number => typeof v === 'number' && (periods as readonly number[]).includes(v)
// Every kind's own choices (ruleShape covered); the idea criteria's ANONYMOUS_SUBMISSION was missing and broke the whole list.
const covered = arr(one([...arrivalAreas, ...cargoForms, ...cultureReports, ...copilotGroups, ...severityLevels, ...crewSources, ...ideaCovered, ...inventoryAllowed]), 10)
const content0 = extra<Omit<RuleContent, 'model'>>(['recoveryMinutes', 'dataLossMinutes'], nul(int), { title: nul(text), basis: nul(long), items: arr(item, 500), acceptableAreas: covered, validityMinutes: nul(int), requireDeparture: nul(bool), minimumPresent: nul(int),
  requiredInputs: arr(one([...ruleInputs, ...cargoPapers, ...answerServices]), 20), mandates: arr(mandate, 200), chairMayApproveMinutes: nul(bool), participantMayDecide: nul(bool), verifierMayEvaluate: nul(bool), periodMonths: nul(period) } as never)
// The same characters the server allows (CopilotPolicy.ValidModel); whether the model is offered is said by the catalogue.
export const modelName: Check<string> = (v): v is string => typeof v === 'string' && /^[A-Za-z0-9._-]{1,128}$/.test(v)
// Only the assistant rule has a model; the server leaves the field out when it is empty.
const content: Check<RuleContent> = (v): v is RuleContent => {
  if (typeof v !== 'object' || v === null || !('model' in v)) return content0(v)
  const { model, ...rest } = v
  return content0(rest) && (model === null || modelName(model))
}
// Nothing is preset: an unanswered field stays unanswered until a person answers it.
export const emptyRule = (): RuleContent => ({ title: null, basis: null, items: [], acceptableAreas: [], validityMinutes: null, requireDeparture: null, minimumPresent: null, requiredInputs: [], mandates: [],
  chairMayApproveMinutes: null, participantMayDecide: null, verifierMayEvaluate: null, periodMonths: null })
export type CompanyRule = { id: string; kind: RuleKind; revision: number; version: number; state: typeof ruleStates[number]; content: RuleContent; hash: string; missing: string[]; actorId: string | null; savedAt: string; provenance: string
  approvedBy: string | null; approvedAt: string | null; approvalReason: string | null; endedAt: string | null; endReason: string | null; canEdit: boolean; canApprove: boolean; canWithdraw: boolean }
const rule0 = rec<CompanyRule>({ id: guid, kind: one(ruleKinds), revision: int, version: int, state: one(ruleStates), content, hash, missing: arr(text, 20), actorId: nul(guid), savedAt: time, provenance: text,
  approvedBy: nul(guid), approvedAt: nul(time), approvalReason: nul(text), endedAt: nul(time), endReason: nul(text), canEdit: bool, canApprove: bool, canWithdraw: bool })
// U-19: only a FICTIONAL example of the synthetic fixture has no writer.
const rule: Check<CompanyRule> = (v): v is CompanyRule => rule0(v) && (v.actorId !== null || v.provenance === 'SyntheticUnverified') && (v.approvedBy === null) === (v.approvedAt === null) && (v.state !== 'APPROVED' || v.approvedAt !== null && v.missing.length === 0 && v.approvedBy !== v.actorId) &&
  (v.state !== 'DRAFT' || v.approvedAt === null) && (!v.canEdit || v.state === 'DRAFT') && (!v.canApprove || v.state === 'DRAFT' && v.missing.length === 0)
export type RulePerson = { id: string; roles: string[] }
// The answer service of the server and the models an assistant rule may choose (UAT5-COPILOT-MODEL). defaultModel answers when the rule chooses none.
export type CopilotCatalogue = { provider: typeof answerServices[number] | null; models: string[]; defaultModel: string | null }
export type CompanyRules = { items: CompanyRule[]; people: RulePerson[]; roles: string[]; canDraft: boolean; canApprove: boolean; copilot: CopilotCatalogue }
const catalogue = rec<CopilotCatalogue>({ provider: nul(one(answerServices)), models: arr(modelName, 20), defaultModel: nul(modelName) })
const rules0 = rec<CompanyRules>({ items: arr(rule, 200), people: arr(rec<RulePerson>({ id: guid, roles: arr(text, 50) })), roles: arr(text, 50), canDraft: bool, canApprove: bool, copilot: catalogue })
// A kind never has two approved versions.
const oneApproved = (v: CompanyRules) => ruleKinds.every(k => v.items.filter(r => r.kind === k && r.state === 'APPROVED').length <= 1)

// The version an operational record works with.
export type RuleRef = { id: string; kind: RuleKind; revision: number; state: string; title: string; basis: string; items: RuleItem[]; acceptableAreas: string[]; validityMinutes: number | null; requireDeparture: boolean | null; approvedAt: string }
export const ruleRef = rec<RuleRef>({ id: guid, kind: one(ruleKinds), revision: int, state: one(['APPROVED', 'SUPERSEDED', 'WITHDRAWN']), title: text, basis: long, items: arr(item, 500), acceptableAreas: covered,
  validityMinutes: nul(int), requireDeparture: nul(bool), approvedAt: time })
export type RuleAnswer = { key: string; answer: Answer; note: string | null }
export const ruleAnswers = arr(rec<RuleAnswer>({ key, answer: one(answers), note: nul(long) }), 100)
// The questions of one part of a rule; without areas all of them.
export const itemsOf = (r: RuleRef, areas: readonly string[]) => r.items.filter(i => i.area !== null && areas.includes(i.area))
// Every item of the rule version has exactly one answer.
export const answersMatch = (r: RuleRef, given: RuleAnswer[]) => given.length === r.items.length && r.items.every(i => given.some(a => a.key === i.key))

export const companyRuleApi = { list: async (signal: AbortSignal) => decodeHr(rules0, await request<unknown>('company-rules', signal), oneApproved) }
export const companyRuleCommand = (path: string, body: Record<string, unknown>): HrCommand => ({ key: crypto.randomUUID(), method: 'POST', path: 'company-rules' + path, body })
