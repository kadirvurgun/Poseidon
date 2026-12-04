import { request } from './api'
import { arr, bool, decodeHr, guid, int, nul, one, rec, text, time, type Check, type HrCommand } from './hr-api'

// Rules the sources leave to the company (50.01 §14-15, 60.01 paragraph 239 and 281, 63.04 §23). Closed wire decoding: a rule that calls itself
// approved without the person and the time of its approval is rejected. Nothing here is an expert approval or a legal text.
export const ruleKinds = ['MOC_IMPACT_METHOD', 'ARRIVAL_CHECKLIST', 'VOYAGE_CLOSURE_RULE', 'GOVERNANCE_REVIEW_POLICY', 'GOVERNANCE_MANDATE_POLICY', 'GOVERNANCE_INDEPENDENCE_POLICY', 'PORT_LIST', 'SUPPLIER_LIST'] as const
// Lists of the company: every entry has a code and a name, and the other screens offer them as a choice.
export const listKinds: readonly string[] = ['PORT_LIST', 'SUPPLIER_LIST']
export const ruleKey = /^[A-Z0-9][A-Z0-9_-]{0,39}$/
export type RuleKind = typeof ruleKinds[number]
const ruleStates = ['DRAFT', 'APPROVED', 'SUPERSEDED', 'WITHDRAWN'] as const
export const mocAreas = ['PERMITS', 'OPERATIONS', 'BARRIERS', 'ISOLATIONS', 'PEOPLE', 'EQUIPMENT', 'TRAINING', 'REGULATORY'] as const
export const arrivalAreas = ['crew', 'technical', 'statutory', 'safety', 'emergency', 'duty', 'port', 'pilotage', 'cargo', 'weather'] as const
export const ruleApprovals = ['PLAN', 'MINUTES', 'GOVERNANCE_DIRECTIVE', 'RESOURCE_ALLOCATION', 'CAPA_REFERRAL', 'SOURCE_CHANGE_REQUEST', 'NO_ACTION', 'COMPLETION', 'CLOSE'] as const
export const ruleInputs = ['DOCUMENT', 'INSPECTION', 'FINDING', 'RISK', 'CHANGE'] as const
export const everyHolder = 'PERMISSION_HOLDER'
export const checkAnswers = ['YES', 'NO', 'UNKNOWN', 'NOT_APPLICABLE'] as const
export const impactAnswers = ['AFFECTED', 'NOT_AFFECTED', 'UNKNOWN'] as const
const answers = ['YES', 'NO', 'UNKNOWN', 'NOT_APPLICABLE', 'AFFECTED', 'NOT_AFFECTED'] as const
export type Answer = typeof answers[number]

const long: Check<string> = (v): v is string => typeof v === 'string' && v.length > 0 && v.length <= 4000
const key: Check<string> = (v): v is string => typeof v === 'string' && ruleKey.test(v)
const hash: Check<string> = (v): v is string => typeof v === 'string' && /^[A-Fa-f0-9]{64}$/.test(v)
export type RuleItem = { key: string; text: string | null; area: string | null; required: boolean | null; allowNotApplicable: boolean | null }
const item = rec<RuleItem>({ key, text: nul(text), area: nul(one([...mocAreas, ...arrivalAreas])), required: nul(bool), allowNotApplicable: nul(bool) })
export type RuleMandate = { role: string | null; personId: string | null; approvals: string[] }
const mandate = rec<RuleMandate>({ role: nul(text), personId: nul(guid), approvals: arr(one(ruleApprovals), 20) })
export type RuleContent = { title: string | null; basis: string | null; items: RuleItem[]; acceptableAreas: string[]; validityMinutes: number | null; requireDeparture: boolean | null; minimumPresent: number | null
  requiredInputs: string[]; mandates: RuleMandate[]; chairMayApproveMinutes: boolean | null; participantMayDecide: boolean | null; verifierMayEvaluate: boolean | null }
const content = rec<RuleContent>({ title: nul(text), basis: nul(long), items: arr(item, 500), acceptableAreas: arr(one(arrivalAreas), 10), validityMinutes: nul(int), requireDeparture: nul(bool), minimumPresent: nul(int),
  requiredInputs: arr(one(ruleInputs), 5), mandates: arr(mandate, 200), chairMayApproveMinutes: nul(bool), participantMayDecide: nul(bool), verifierMayEvaluate: nul(bool) })
// Nothing is preset: an unanswered field stays unanswered until a person answers it.
export const emptyRule = (): RuleContent => ({ title: null, basis: null, items: [], acceptableAreas: [], validityMinutes: null, requireDeparture: null, minimumPresent: null, requiredInputs: [], mandates: [],
  chairMayApproveMinutes: null, participantMayDecide: null, verifierMayEvaluate: null })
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
export const ruleRef = rec<RuleRef>({ id: guid, kind: one(ruleKinds), revision: int, state: one(['APPROVED', 'SUPERSEDED', 'WITHDRAWN']), title: text, basis: long, items: arr(item, 500), acceptableAreas: arr(one(arrivalAreas), 10),
  validityMinutes: nul(int), requireDeparture: nul(bool), approvedAt: time })
export type RuleAnswer = { key: string; answer: Answer; note: string | null }
export const ruleAnswers = arr(rec<RuleAnswer>({ key, answer: one(answers), note: nul(long) }), 100)
// Every item of the rule version has exactly one answer.
export const answersMatch = (r: RuleRef, given: RuleAnswer[]) => given.length === r.items.length && r.items.every(i => given.some(a => a.key === i.key))

export const companyRuleApi = { list: async (signal: AbortSignal) => decodeHr(rules0, await request<unknown>('company-rules', signal), oneApproved) }
export const companyRuleCommand = (path: string, body: Record<string, unknown>): HrCommand => ({ key: crypto.randomUUID(), method: 'POST', path: 'company-rules' + path, body })
