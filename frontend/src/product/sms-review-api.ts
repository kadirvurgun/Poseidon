import { request } from './api'
import { arr, bool, decodeHr, guid, int, nul, one, rec, text, time, type Check } from './hr-api'
import { day, fleet, href, long, type Named } from './operation-records-api'
import { recordCommand, recordSender } from './record-command'
import type { SafetyPerson } from './safety-event-files-api'

// NP-11 /api/v1/sms-reviews, the Master's review of the safety management system (ISM Code 5.1.5). Closed shapes: a due date without an
// interval of the company, or an accepted recommendation without an owner, is refused instead of being shown.
export const smsSections = ['ISM_1', 'ISM_2', 'ISM_3', 'ISM_4', 'ISM_5', 'ISM_6', 'ISM_7', 'ISM_8', 'ISM_9', 'ISM_10', 'ISM_11', 'ISM_12'] as const
export const smsResults = ['EFFECTIVE', 'DEFICIENT', 'NOT_REVIEWED'] as const
const evidenceKinds = ['DRILL', 'INSPECTION', 'FINDING', 'SAFETY_EVENT', 'CHANGE', 'WORK_REST'] as const
export const reviewStates = ['DRAFT', 'SUBMITTED', 'ACKNOWLEDGED', 'RETURNED', 'WITHDRAWN'] as const
const reviewSteps = ['SUBMIT', 'ACKNOWLEDGE', 'RETURN', 'REVISE', 'WITHDRAW'] as const
export type ReviewStep = typeof reviewSteps[number]
const answerStates = ['AWAITING', 'RETURNED', 'DECLINED', 'ACCEPTED', 'COMPLETION_REPORTED', 'CLOSED', 'WITHDRAWN'] as const
const answerSteps = ['ACCEPT', 'RETURN', 'DECLINE', 'REASSIGN', 'REPORT', 'VERIFY', 'REJECT'] as const
export type AnswerStep = typeof answerSteps[number]
const dueStates = ['NO_INTERVAL', 'NEVER_REVIEWED', 'OVERDUE', 'NOT_DUE'] as const
/** Steps that the server refuses without a reason; an answer to a recommendation always needs one. */
export const reviewReasoned: readonly ReviewStep[] = ['RETURN', 'REVISE', 'WITHDRAW']

type SectionCode = typeof smsSections[number]
type Section = { code: SectionCode; result: typeof smsResults[number] | null; companyReference: string | null; remarks: string | null }
type Finding = { id: string; section: SectionCode; text: string | null }
type Recommendation = { id: string; section: SectionCode; text: string | null; findingId: string | null; documentId: string | null }
type Evidence = { kind: typeof evidenceKinds[number]; id: string; section: SectionCode | null; revision: number | null }
export type SmsContent = { periodFrom: string | null; periodTo: string | null; sections: Section[]; findings: Finding[]; recommendations: Recommendation[]; evidence: Evidence[]; conclusion: string | null }
const section = one(smsSections)
const content = rec<SmsContent>({ periodFrom: nul(day), periodTo: nul(day), conclusion: nul(long),
  sections: arr(rec<Section>({ code: section, result: nul(one(smsResults)), companyReference: nul(text), remarks: nul(long) }), 12), findings: arr(rec<Finding>({ id: guid, section, text: nul(long) }), 100),
  recommendations: arr(rec<Recommendation>({ id: guid, section, text: nul(long), findingId: nul(guid), documentId: nul(guid) }), 100), evidence: arr(rec<Evidence>({ kind: one(evidenceKinds), id: guid, section: nul(section), revision: nul(int) }), 100) })
export const emptyContent: SmsContent = { periodFrom: null, periodTo: null, sections: [], findings: [], recommendations: [], evidence: [], conclusion: null }

export type SmsReviewRow = Named & { state: typeof reviewStates[number]; version: number; edition: number; periodFrom: string | null; periodTo: string | null; reviewedOn: string | null; deficiencies: number | null; recommendations: number | null
  awaitingAnswer: number; openActions: number; overdueActions: number; canEdit: boolean; canWithdraw: boolean; savedAt: string; contentHidden: boolean }
const named = { id: guid, vesselId: guid, vesselCode: text, vesselName: text }
const row0 = rec<SmsReviewRow>({ ...named, state: one(reviewStates), version: int, edition: int, periodFrom: nul(day), periodTo: nul(day), reviewedOn: nul(day), deficiencies: nul(int), recommendations: nul(int), awaitingAnswer: int, openActions: int, overdueActions: int,
  canEdit: bool, canWithdraw: bool, savedAt: time, contentHidden: bool })
// The period and the counts of an unsent draft of the Master are never sent to somebody else.
const row: Check<SmsReviewRow> = (v): v is SmsReviewRow => row0(v) && v.contentHidden === (v.deficiencies === null) && (!v.contentHidden || v.periodFrom === null && v.periodTo === null && v.recommendations === null)
export type SmsDueRow = Named & { dueState: typeof dueStates[number]; lastReviewedOn: string | null; dueOn: string | null; intervalDays: number | null; ruleRevision: number | null }
const due0 = rec<SmsDueRow>({ ...named, dueState: one(dueStates), lastReviewedOn: nul(day), dueOn: nul(day), intervalDays: nul(int), ruleRevision: nul(int) })
const due: Check<SmsDueRow> = (v): v is SmsDueRow => due0(v) && (v.intervalDays === null) === (v.dueState === 'NO_INTERVAL') && (v.dueOn !== null) === (v.dueState === 'OVERDUE' || v.dueState === 'NOT_DUE')

export type SmsEvidence = { kind: typeof evidenceKinds[number]; id: string; label: string | null; state: string; revision: number | null; href: string | null }
type SmsDocument = { id: string; label: string | null; title: string | null; href: string | null }
const evidence = rec<SmsEvidence>({ kind: one(evidenceKinds), id: guid, label: nul(text), state: text, revision: nul(int), href: nul(href) }), document = rec<SmsDocument>({ id: guid, label: nul(text), title: nul(text), href: nul(href) })
type SmsAnswerStep = { revision: number; action: string; state: typeof answerStates[number]; actorId: string; ownerId: string | null; dueOn: string | null; reason: string | null; documentId: string | null; evidence: SmsEvidence | null; savedAt: string }
export type SmsAnswer = { id: string; state: typeof answerStates[number]; version: number; ownerId: string | null; dueOn: string | null; overdue: boolean; steps: AnswerStep[]; history: SmsAnswerStep[] }
const answer0 = rec<SmsAnswer>({ id: guid, state: one(answerStates), version: int, ownerId: nul(guid), dueOn: nul(day), overdue: bool, steps: arr(one(answerSteps), 7),
  history: arr(rec<SmsAnswerStep>({ revision: int, action: text, state: one(answerStates), actorId: guid, ownerId: nul(guid), dueOn: nul(day), reason: nul(long), documentId: nul(guid), evidence: nul(evidence), savedAt: time }), 1000) })
const answer: Check<SmsAnswer> = (v): v is SmsAnswer => answer0(v) && (!['ACCEPTED', 'COMPLETION_REPORTED', 'CLOSED'].includes(v.state) || v.ownerId !== null && v.dueOn !== null)
type SmsEdition = { edition: number; submittedBy: string; submittedAt: string; hash: string; content: SmsContent }
type SmsHistory = { revision: number; edition: number; action: string; state: typeof reviewStates[number]; actorId: string; reason: string | null; savedAt: string }
export type SmsReview = { id: string; vesselId: string; vesselCode: string; vesselName: string; state: typeof reviewStates[number]; version: number; edition: number; hash: string | null; content: SmsContent; reviewedOn: string | null; createdBy: string
  createdAt: string; savedAt: string; missing: string[]; steps: ReviewStep[]; canSave: boolean; evidence: SmsEvidence[]; documents: SmsDocument[]; actions: SmsAnswer[]; editions: SmsEdition[]; history: SmsHistory[]; contentHidden: boolean }
const review = rec<SmsReview>({ ...named, state: one(reviewStates), version: int, edition: int, hash: nul(text), content, reviewedOn: nul(day), createdBy: guid, createdAt: time, savedAt: time, missing: arr(text, 20), steps: arr(one(reviewSteps), 5), canSave: bool,
  evidence: arr(evidence, 100), documents: arr(document, 1100), actions: arr(answer, 1000), editions: arr(rec<SmsEdition>({ edition: int, submittedBy: guid, submittedAt: time, hash: text, content }), 50),
  history: arr(rec<SmsHistory>({ revision: int, edition: int, action: text, state: one(reviewStates), actorId: guid, reason: nul(long), savedAt: time }), 300), contentHidden: bool })
export type SmsOptions = { evidence: SmsEvidence[]; documents: SmsDocument[]; truncated: boolean; people: SafetyPerson[] }
const options = rec<SmsOptions>({ evidence: arr(evidence, 300), documents: arr(document, 50), truncated: bool, people: arr(rec<SafetyPerson>({ id: guid, roles: arr(text), canOwn: bool })) })

const path = (vessel: string, suffix = '') => `sms-reviews${suffix}?vesselId=${encodeURIComponent(vessel)}`
export const smsReviewApi = {
  list: (only: string | null, signal: AbortSignal) => fleet(row)('sms-reviews', only, signal),
  due: (only: string | null, signal: AbortSignal) => fleet(due)('sms-reviews/due', only, signal),
  read: async (vessel: string, id: string, signal: AbortSignal) => decodeHr(review, await request<unknown>(path(vessel, '/' + id), signal), r => r.id === id && r.vesselId === vessel),
  options: async (vessel: string, signal: AbortSignal) => decodeHr(options, await request<unknown>(path(vessel, '/options'), signal)),
  create: (vessel: string, value: SmsContent) => recordCommand('POST', path(vessel), { id: crypto.randomUUID(), content: value }),
  save: (r: SmsReview, value: SmsContent) => recordCommand('PUT', path(r.vesselId, '/' + r.id), { expectedVersion: r.version, content: value }),
  step: (r: SmsReview, action: ReviewStep, reason: string | null) => recordCommand('POST', path(r.vesselId, `/${r.id}/steps`), { action, expectedVersion: r.version, reason }),
  answer: (r: SmsReview, a: SmsAnswer, action: AnswerStep, reason: string, ownerId: string | null, dueOn: string | null, documentId: string | null, proof: { kind: string; id: string } | null = null) =>
    recordCommand('POST', path(r.vesselId, `/${r.id}/recommendations/${a.id}/steps`), { action, expectedVersion: a.version, reason, ownerId, dueOn, documentId, evidenceKind: proof?.kind ?? null, evidenceId: proof?.id ?? null }),
  send: recordSender(review),
}
