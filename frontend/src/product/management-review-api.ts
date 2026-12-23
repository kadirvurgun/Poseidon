import { ApiError, request } from './api'
import { ruleRef, type RuleRef } from './company-rule-api'
import { calendar, timestamp } from './date-validation'
import { isGuid } from './identifiers'

// 63.04 company management review, shared by management-review and management-governance. Closed wire decoding: an approved
// text without the recorded step of a person, or an input of the safety module, is rejected instead of being rendered.
export const reviewStates = ['DRAFT', 'PLANNED', 'IN_PROGRESS', 'RECORD_REVIEW', 'APPROVED', 'FOLLOW_UP', 'CLOSED', 'CANCELLED'] as const
export const textStates = ['DRAFT', 'SUBMITTED', 'APPROVED', 'RETURNED', 'REJECTED', 'DEFERRED'] as const
export const commitmentStates = ['ASSIGNED', 'BLOCKED', 'IN_PROGRESS', 'VERIFICATION_PENDING', 'EFFECTIVENESS_PENDING', 'VERIFIED_EFFECTIVE', 'REWORK_REQUIRED', 'CLOSED', 'CANCELLED'] as const
export const reviewActions = ['SUBMIT', 'REVIEW', 'ACCEPT', 'DECLINE', 'COMPLETE', 'VERIFY', 'EVALUATE', 'CLOSE', 'REOPEN', 'CANCEL'] as const
export const reviewOutcomes = ['APPROVED', 'RETURNED', 'REJECTED', 'DEFERRED', 'INCONCLUSIVE', 'VALID', 'INVALID', 'EFFECTIVE', 'NOT_EFFECTIVE', 'CAPACITY', 'WRONG_OWNER', 'SCOPE_CONFLICT', 'NEW_EVIDENCE', 'SOURCE_INVALIDATED', 'DECISION_REWORK', 'CORRECTION_REQUIRED',
  'SOURCE_CHANGED', 'INEFFECTIVE'] as const
export const stepTargets = ['PLAN', 'MINUTES', 'DECISION', 'COMMITMENT', 'REVIEW'] as const
export const reviewRuleKinds = ['GOVERNANCE_REVIEW_POLICY', 'GOVERNANCE_MANDATE_POLICY', 'GOVERNANCE_INDEPENDENCE_POLICY'] as const
export const reviewKinds = ['PERIODIC', 'EXTRAORDINARY'] as const
export const inputKinds = ['DOCUMENT', 'INSPECTION', 'FINDING', 'RISK', 'CHANGE', 'SMS_RECOMMENDATION'] as const
export const conclusions = ['SATISFACTORY_REVIEW', 'GAPS_IDENTIFIED', 'INCOMPLETE', 'NO_CONCLUSION'] as const
export const decisionKinds = ['GOVERNANCE_DIRECTIVE', 'RESOURCE_ALLOCATION', 'CAPA_REFERRAL', 'SOURCE_CHANGE_REQUEST', 'NO_ACTION'] as const
export const commitmentCategories = ['POLICY_PROPOSAL', 'INFORMATION_DELIVERY', 'RESOURCE_REVIEW', 'GOVERNANCE_PROCESS'] as const
export const factKinds = ['SESSION_START', 'SESSION_FINISH', 'ATTENDANCE', 'DISCUSSION', 'DECISION_REPORTED', 'GENERAL'] as const
export const finishDispositions = ['COMPLETED_REPORTED', 'ADJOURNED_REPORTED', 'ABORTED_REPORTED'] as const
export const attendanceDispositions = ['PRESENT_REPORTED', 'ABSENT_REPORTED', 'LEFT_REPORTED'] as const
export const policyMissing = 'governance_policy'
export type ReviewState = typeof reviewStates[number]
export type FactKind = typeof factKinds[number]
export type InputKind = typeof inputKinds[number]
export type InputRef = { kind: InputKind; id: string }
export type AgendaItem = { key: string; title: string | null; ownerId: string | null; expectedOutput: string | null; inputs: InputRef[] }
export type PlanContent = { meetingFrom: string | null; meetingTo: string | null; chairId: string | null; participantIds: string[]; agenda: AgendaItem[] }
export type MinutesContent = { conclusion: string | null; summary: string | null; limitations: string | null; noDecisionReason: string | null }
export type Commitment = { key: string; category: string | null; deliverable: string | null; ownerId: string | null; dueDate: string | null; criterion: string | null; evaluatorId: string | null; effectiveFrom: string | null; effectiveTo: string | null }
export type DecisionContent = { kind: string | null; agendaKey: string | null; statement: string | null; commitments: Commitment[] }
export type Company = { id: string; code: string; name: string }
export type Person = { id: string; roles: string[] }
export type ReviewInput = { kind: InputKind; id: string; vesselId: string; label: string; title: string | null; state: string; revision: number; href: string }
export type ReviewAction = { action: typeof reviewActions[number]; outcomes: typeof reviewOutcomes[number][] }
type Saved = { revision: number; missing: string[]; savedAt: string; actorId: string; status: typeof textStates[number]; hash: string; actions: ReviewAction[] }
export type ReviewDecision = Saved & { key: string; content: DecisionContent }
export type ReviewFact = { id: string; sessionId: string; kind: FactKind; disposition: string | null; agendaKey: string | null; occurredAt: string | null; personId: string | null; personName: string | null; text: string | null
  supersedesId: string | null; correctionReason: string | null; current: boolean; recordedAt: string; actorId: string }
export type ReviewCommitment = { decisionKey: string; decisionRevision: number; spec: Commitment; state: typeof commitmentStates[number]; actions: ReviewAction[] }
export type ReviewStep = { revision: number; cycleNo: number; target: typeof stepTargets[number]; itemKey: string; itemRevision: number; commitmentKey: string; action: typeof reviewActions[number]; outcome: typeof reviewOutcomes[number] | null
  evidence: string | null; reason: string; actorId: string; recordedAt: string }
export type ReviewEvent = { revision: number; state: ReviewState; reasonCode: string; reason: string | null; savedAt: string; actorId: string }
export type Review = { id: string; company: Company; reviewNo: string; kind: typeof reviewKinds[number]; title: string; periodFrom: string; periodTo: string; state: ReviewState; revision: number; version: number
  plan: (Saved & { content: PlanContent; inputsComplete: boolean }) | null; minutes: (Saved & { content: MinutesContent }) | null; decisions: ReviewDecision[]; facts: ReviewFact[]; attendanceState: 'AVAILABLE' | 'ACCESS_REQUIRED'
  openSessionId: string | null; inputs: ReviewInput[]; people: Person[]; history: ReviewEvent[]; approvalState: 'POLICY_UNAVAILABLE' | 'READY'; currentUse: 'UNASSESSED' | 'APPROVED_RECORD'; canSavePlan: boolean; canSaveMinutes: boolean; canSaveDecision: boolean
  canRecordFact: boolean; canStartSession: boolean; canRecordAttendance: boolean; canCancel: boolean; provenance: string; savedAt: string; sourceVersion: string
  cycleNo: number; rules: RuleRef[]; commitments: ReviewCommitment[]; steps: ReviewStep[]; actions: ReviewAction[] }
export type ReviewRow = { id: string; reviewNo: string; kind: typeof reviewKinds[number]; title: string; company: Company; periodFrom: string; periodTo: string; state: ReviewState; meetings: number; decisions: number; commitments: number; earliestDue: string | null; savedAt: string }
export type ReviewPage = { items: ReviewRow[]; offset: number; limit: number; hasMore: boolean; canWrite: boolean }
export type ReviewOptions = { companies: Company[]; people: Person[]; inputs: ReviewInput[]; inputsTruncated: boolean }

const object = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const exact = (v: unknown, keys: readonly string[]): v is Record<string, unknown> => object(v) && Object.keys(v).length === keys.length && keys.every(k => Object.hasOwn(v, k))
const one = (v: unknown, set: readonly string[]) => typeof v === 'string' && set.includes(v)
const filled = (v: unknown): v is string => typeof v === 'string' && v.length > 0
const flag = (v: unknown) => typeof v === 'boolean'
const whole = (v: unknown, min = 1) => typeof v === 'number' && Number.isSafeInteger(v) && v >= min
const list = (v: unknown, valid: (item: unknown) => boolean): v is unknown[] => Array.isArray(v) && v.every(item => valid(item))
const maybe = (v: unknown, valid: (item: unknown) => boolean) => v === null || valid(v)
const guid = (v: unknown) => isGuid(v)
const company = (v: unknown) => exact(v, ['id', 'code', 'name']) && guid(v.id) && filled(v.code) && filled(v.name)
const person = (v: unknown) => exact(v, ['id', 'roles']) && guid(v.id) && list(v.roles, filled)
const input = (v: unknown) => exact(v, ['kind', 'id', 'vesselId', 'label', 'title', 'state', 'revision', 'href']) && one(v.kind, inputKinds) && guid(v.id) && guid(v.vesselId) && filled(v.label) && maybe(v.title, t => typeof t === 'string') &&
  filled(v.state) && whole(v.revision, 0) && filled(v.href) && /^\/app\/[a-z-]+(\/[0-9a-f-]{36})?(\?[a-z]+=[0-9a-f-]{36}(&[a-z]+=[0-9a-f-]{36})?)?$/.test(v.href)
const agenda = (v: unknown) => exact(v, ['key', 'title', 'ownerId', 'expectedOutput', 'inputs']) && filled(v.key) && maybe(v.title, filled) && maybe(v.ownerId, guid) && maybe(v.expectedOutput, filled) &&
  list(v.inputs, i => exact(i, ['kind', 'id']) && one(i.kind, inputKinds) && guid(i.id))
const plan = (v: unknown) => exact(v, ['meetingFrom', 'meetingTo', 'chairId', 'participantIds', 'agenda']) && maybe(v.meetingFrom, timestamp) && maybe(v.meetingTo, timestamp) && maybe(v.chairId, guid) && list(v.participantIds, guid) && list(v.agenda, agenda)
const minutes = (v: unknown) => exact(v, ['conclusion', 'summary', 'limitations', 'noDecisionReason']) && maybe(v.conclusion, c => one(c, conclusions)) && [v.summary, v.limitations, v.noDecisionReason].every(t => maybe(t, filled))
const commitment = (v: unknown) => exact(v, ['key', 'category', 'deliverable', 'ownerId', 'dueDate', 'criterion', 'evaluatorId', 'effectiveFrom', 'effectiveTo']) && filled(v.key) && maybe(v.category, c => one(c, commitmentCategories)) &&
  maybe(v.deliverable, filled) && maybe(v.criterion, filled) && maybe(v.ownerId, guid) && maybe(v.evaluatorId, guid) && [v.dueDate, v.effectiveFrom, v.effectiveTo].every(d => maybe(d, calendar))
const decision = (v: unknown) => exact(v, ['kind', 'agendaKey', 'statement', 'commitments']) && maybe(v.kind, k => one(k, decisionKinds)) && maybe(v.agendaKey, filled) && maybe(v.statement, filled) && list(v.commitments, commitment)
const savedKeys = ['revision', 'content', 'missing', 'savedAt', 'actorId', 'status', 'hash', 'actions']
const actions = (v: unknown) => list(v, a => exact(a, ['action', 'outcomes']) && one(a.action, reviewActions) && list(a.outcomes, o => one(o, reviewOutcomes)))
const saved = (v: Record<string, unknown>) => whole(v.revision) && list(v.missing, filled) && timestamp(v.savedAt) && guid(v.actorId) && one(v.status, textStates) && typeof v.hash === 'string' && /^[A-Fa-f0-9]{64}$/.test(v.hash) && actions(v.actions)
const step = (v: unknown) => exact(v, ['revision', 'cycleNo', 'target', 'itemKey', 'itemRevision', 'commitmentKey', 'action', 'outcome', 'evidence', 'reason', 'actorId', 'recordedAt']) && whole(v.revision) && whole(v.cycleNo) && one(v.target, stepTargets) &&
  typeof v.itemKey === 'string' && whole(v.itemRevision, 0) && typeof v.commitmentKey === 'string' && one(v.action, reviewActions) && maybe(v.outcome, o => one(o, reviewOutcomes)) && maybe(v.evidence, filled) && filled(v.reason) && guid(v.actorId) && timestamp(v.recordedAt)
const fact = (v: unknown) => exact(v, ['id', 'sessionId', 'kind', 'disposition', 'agendaKey', 'occurredAt', 'personId', 'personName', 'text', 'supersedesId', 'correctionReason', 'current', 'recordedAt', 'actorId']) && guid(v.id) && guid(v.sessionId) &&
  one(v.kind, factKinds) && maybe(v.disposition, d => one(d, v.kind === 'ATTENDANCE' ? attendanceDispositions : v.kind === 'SESSION_FINISH' ? finishDispositions : [])) && maybe(v.agendaKey, filled) && maybe(v.occurredAt, timestamp) &&
  maybe(v.personId, guid) && [v.personName, v.text, v.correctionReason].every(t => maybe(t, filled)) && maybe(v.supersedesId, guid) && flag(v.current) && timestamp(v.recordedAt) && guid(v.actorId)
function invalid(): never { throw new ApiError(502, 'invalid_review_contract') }

export function decodeReview(v: unknown, id?: string): Review {
  if (!exact(v, ['id', 'company', 'reviewNo', 'kind', 'title', 'periodFrom', 'periodTo', 'state', 'revision', 'version', 'plan', 'minutes', 'decisions', 'facts', 'attendanceState', 'openSessionId', 'inputs', 'people', 'history', 'approvalState',
    'currentUse', 'canSavePlan', 'canSaveMinutes', 'canSaveDecision', 'canRecordFact', 'canStartSession', 'canRecordAttendance', 'canCancel', 'provenance', 'savedAt', 'sourceVersion', 'cycleNo', 'rules', 'commitments', 'steps', 'actions']) || !guid(v.id) || id !== undefined && v.id !== id ||
    !company(v.company) || !filled(v.reviewNo) || !one(v.kind, reviewKinds) || !filled(v.title) || !calendar(v.periodFrom) || !calendar(v.periodTo) || !one(v.state, reviewStates) || !whole(v.revision) || !whole(v.version) ||
    !maybe(v.plan, p => exact(p, [...savedKeys, 'inputsComplete']) && saved(p) && plan(p.content) && flag(p.inputsComplete)) ||
    !maybe(v.minutes, m => exact(m, savedKeys) && saved(m) && minutes(m.content)) ||
    !list(v.decisions, d => exact(d, [...savedKeys, 'key']) && saved(d) && filled(d.key) && decision(d.content)) || !list(v.facts, fact) || !one(v.attendanceState, ['AVAILABLE', 'ACCESS_REQUIRED']) ||
    !maybe(v.openSessionId, guid) || !list(v.inputs, input) || !list(v.people, person) ||
    !list(v.history, e => exact(e, ['revision', 'state', 'reasonCode', 'reason', 'savedAt', 'actorId']) && whole(e.revision) && one(e.state, reviewStates) && filled(e.reasonCode) && maybe(e.reason, filled) && timestamp(e.savedAt) && guid(e.actorId)) ||
    !one(v.approvalState, ['POLICY_UNAVAILABLE', 'READY']) || !one(v.currentUse, ['UNASSESSED', 'APPROVED_RECORD']) || !whole(v.cycleNo) || !list(v.rules, ruleRef) || !list(v.steps, step) || !actions(v.actions) ||
    !list(v.commitments, c => exact(c, ['decisionKey', 'decisionRevision', 'spec', 'state', 'actions']) && filled(c.decisionKey) && whole(c.decisionRevision) && commitment(c.spec) && one(c.state, commitmentStates) && actions(c.actions)) ||
    ![v.canSavePlan, v.canSaveMinutes, v.canSaveDecision, v.canRecordFact, v.canStartSession, v.canRecordAttendance, v.canCancel].every(flag) || !filled(v.provenance) || !timestamp(v.savedAt) || !filled(v.sourceVersion)) invalid()
  const review = v as unknown as Review
  if (review.attendanceState === 'ACCESS_REQUIRED' && (review.canRecordAttendance || review.facts.some(f => f.kind === 'ATTENDANCE'))) invalid()
  const texts = [...(review.plan ? [{ ...review.plan, target: 'PLAN', key: '' }] : []), ...(review.minutes ? [{ ...review.minutes, target: 'MINUTES', key: '' }] : []), ...review.decisions.map(d => ({ ...d, target: 'DECISION' }))]
  // Without all three approved company rules every text names the missing one and no step is offered.
  if ((review.approvalState === 'READY') !== reviewRuleKinds.every(k => review.rules.some(r => r.kind === k)) || review.approvalState === 'POLICY_UNAVAILABLE' && (texts.some(t => !t.missing.includes(policyMissing) || t.actions.length > 0) ||
    review.actions.length > 0 || review.commitments.some(c => c.actions.length > 0))) invalid()
  // An approved text, and a review that rests on approved minutes, always shows the recorded step of another person than the author.
  if (texts.some(t => t.status === 'APPROVED' && !review.steps.some(s => s.target === t.target && s.itemKey === t.key && s.itemRevision === t.revision && s.outcome === 'APPROVED' && s.actorId !== t.actorId)) ||
    ['APPROVED', 'FOLLOW_UP', 'CLOSED'].includes(review.state) !== (review.currentUse === 'APPROVED_RECORD') || review.currentUse === 'APPROVED_RECORD' && !review.steps.some(s => s.target === 'MINUTES' && s.outcome === 'APPROVED' && s.cycleNo === review.cycleNo)) invalid()
  return review
}
export function decodeReviewPage(v: unknown): ReviewPage {
  if (!exact(v, ['items', 'offset', 'limit', 'hasMore', 'canWrite']) || !whole(v.offset, 0) || !whole(v.limit) || !flag(v.hasMore) || !flag(v.canWrite) ||
    !list(v.items, i => exact(i, ['id', 'reviewNo', 'kind', 'title', 'company', 'periodFrom', 'periodTo', 'state', 'meetings', 'decisions', 'commitments', 'earliestDue', 'savedAt']) && guid(i.id) && filled(i.reviewNo) && one(i.kind, reviewKinds) &&
      filled(i.title) && company(i.company) && calendar(i.periodFrom) && calendar(i.periodTo) && one(i.state, reviewStates) && [i.meetings, i.decisions, i.commitments].every(n => whole(n, 0)) && maybe(i.earliestDue, calendar) && timestamp(i.savedAt))) invalid()
  return v as unknown as ReviewPage
}
export function decodeReviewOptions(v: unknown): ReviewOptions {
  if (!exact(v, ['companies', 'people', 'inputs', 'inputsTruncated']) || !list(v.companies, company) || !list(v.people, person) || !list(v.inputs, input) || !flag(v.inputsTruncated)) invalid()
  return v as unknown as ReviewOptions
}

export const reviewPath = 'governance/reviews'
export const reviewApi = {
  list: async (offset: number, signal: AbortSignal) => decodeReviewPage(await request<unknown>(`${reviewPath}?offset=${Math.max(0, Math.trunc(offset))}`, signal)),
  read: async (id: string, signal: AbortSignal) => decodeReview(await request<unknown>(`${reviewPath}/${id}`, signal), id),
  options: async (signal: AbortSignal) => decodeReviewOptions(await request<unknown>('governance/review-options', signal)),
}
// Nothing is preset: chair, dates, conclusion, decision type and owners stay unanswered until a person answers them.
export const emptyPlan = (): PlanContent => ({ meetingFrom: null, meetingTo: null, chairId: null, participantIds: [], agenda: [] })
export const emptyMinutes = (): MinutesContent => ({ conclusion: null, summary: null, limitations: null, noDecisionReason: null })
export const emptyDecision = (): DecisionContent => ({ kind: null, agendaKey: null, statement: null, commitments: [] })
export const emptyCommitment = (key: string): Commitment => ({ key, category: null, deliverable: null, ownerId: null, dueDate: null, criterion: null, evaluatorId: null, effectiveFrom: null, effectiveTo: null })
// The first free short code of a kind, for example A-2. The server accepts capital letters, digits, hyphen and underscore.
export const nextKey = (prefix: string, used: readonly string[]) => { let n = 1; while (used.includes(`${prefix}-${n}`)) n++; return `${prefix}-${n}` }
