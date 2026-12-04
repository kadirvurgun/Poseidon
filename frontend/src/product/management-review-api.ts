import { ApiError, request } from './api'
import { calendar, timestamp } from './date-validation'
import { isGuid } from './identifiers'

// 63.04 company management review, shared by management-review and management-governance. Closed wire decoding: an approved, closed or
// effective review, or an input of the safety module, is rejected instead of being rendered.
export const reviewStates = ['DRAFT', 'IN_PROGRESS', 'CANCELLED'] as const
export const reviewKinds = ['PERIODIC', 'EXTRAORDINARY'] as const
export const inputKinds = ['DOCUMENT', 'INSPECTION', 'FINDING', 'RISK', 'CHANGE'] as const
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
type Saved = { revision: number; missing: string[]; savedAt: string; actorId: string }
export type ReviewDecision = Saved & { key: string; content: DecisionContent }
export type ReviewFact = { id: string; sessionId: string; kind: FactKind; disposition: string | null; agendaKey: string | null; occurredAt: string | null; personId: string | null; personName: string | null; text: string | null
  supersedesId: string | null; correctionReason: string | null; current: boolean; recordedAt: string; actorId: string }
export type ReviewEvent = { revision: number; state: ReviewState; reasonCode: string; reason: string | null; savedAt: string; actorId: string }
export type Review = { id: string; company: Company; reviewNo: string; kind: typeof reviewKinds[number]; title: string; periodFrom: string; periodTo: string; state: ReviewState; revision: number; version: number
  plan: (Saved & { content: PlanContent; inputsComplete: boolean }) | null; minutes: (Saved & { content: MinutesContent }) | null; decisions: ReviewDecision[]; facts: ReviewFact[]; attendanceState: 'AVAILABLE' | 'ACCESS_REQUIRED'
  openSessionId: string | null; inputs: ReviewInput[]; people: Person[]; history: ReviewEvent[]; approvalState: 'POLICY_UNAVAILABLE'; currentUse: 'UNASSESSED'; canSavePlan: boolean; canSaveMinutes: boolean; canSaveDecision: boolean
  canRecordFact: boolean; canStartSession: boolean; canRecordAttendance: boolean; canCancel: boolean; provenance: string; savedAt: string; sourceVersion: string }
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
// The missing governance policy is part of every text: a text without it would claim that it can be approved.
const saved = (v: Record<string, unknown>) => whole(v.revision) && list(v.missing, filled) && v.missing.includes(policyMissing) && timestamp(v.savedAt) && guid(v.actorId)
const fact = (v: unknown) => exact(v, ['id', 'sessionId', 'kind', 'disposition', 'agendaKey', 'occurredAt', 'personId', 'personName', 'text', 'supersedesId', 'correctionReason', 'current', 'recordedAt', 'actorId']) && guid(v.id) && guid(v.sessionId) &&
  one(v.kind, factKinds) && maybe(v.disposition, d => one(d, v.kind === 'ATTENDANCE' ? attendanceDispositions : v.kind === 'SESSION_FINISH' ? finishDispositions : [])) && maybe(v.agendaKey, filled) && maybe(v.occurredAt, timestamp) &&
  maybe(v.personId, guid) && [v.personName, v.text, v.correctionReason].every(t => maybe(t, filled)) && maybe(v.supersedesId, guid) && flag(v.current) && timestamp(v.recordedAt) && guid(v.actorId)
function invalid(): never { throw new ApiError(502, 'invalid_review_contract') }

export function decodeReview(v: unknown, id?: string): Review {
  if (!exact(v, ['id', 'company', 'reviewNo', 'kind', 'title', 'periodFrom', 'periodTo', 'state', 'revision', 'version', 'plan', 'minutes', 'decisions', 'facts', 'attendanceState', 'openSessionId', 'inputs', 'people', 'history', 'approvalState',
    'currentUse', 'canSavePlan', 'canSaveMinutes', 'canSaveDecision', 'canRecordFact', 'canStartSession', 'canRecordAttendance', 'canCancel', 'provenance', 'savedAt', 'sourceVersion']) || !guid(v.id) || id !== undefined && v.id !== id ||
    !company(v.company) || !filled(v.reviewNo) || !one(v.kind, reviewKinds) || !filled(v.title) || !calendar(v.periodFrom) || !calendar(v.periodTo) || !one(v.state, reviewStates) || !whole(v.revision) || !whole(v.version) ||
    !maybe(v.plan, p => exact(p, ['revision', 'content', 'inputsComplete', 'missing', 'savedAt', 'actorId']) && saved(p) && plan(p.content) && flag(p.inputsComplete)) ||
    !maybe(v.minutes, m => exact(m, ['revision', 'content', 'missing', 'savedAt', 'actorId']) && saved(m) && minutes(m.content)) ||
    !list(v.decisions, d => exact(d, ['key', 'revision', 'content', 'missing', 'savedAt', 'actorId']) && saved(d) && filled(d.key) && decision(d.content)) || !list(v.facts, fact) || !one(v.attendanceState, ['AVAILABLE', 'ACCESS_REQUIRED']) ||
    !maybe(v.openSessionId, guid) || !list(v.inputs, input) || !list(v.people, person) ||
    !list(v.history, e => exact(e, ['revision', 'state', 'reasonCode', 'reason', 'savedAt', 'actorId']) && whole(e.revision) && one(e.state, reviewStates) && filled(e.reasonCode) && maybe(e.reason, filled) && timestamp(e.savedAt) && guid(e.actorId)) ||
    v.approvalState !== 'POLICY_UNAVAILABLE' || v.currentUse !== 'UNASSESSED' ||
    ![v.canSavePlan, v.canSaveMinutes, v.canSaveDecision, v.canRecordFact, v.canStartSession, v.canRecordAttendance, v.canCancel].every(flag) || !filled(v.provenance) || !timestamp(v.savedAt) || !filled(v.sourceVersion)) invalid()
  const review = v as unknown as Review
  if (review.attendanceState === 'ACCESS_REQUIRED' && (review.canRecordAttendance || review.facts.some(f => f.kind === 'ATTENDANCE'))) invalid()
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
