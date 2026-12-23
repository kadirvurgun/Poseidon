import { ApiError, request } from './api'
import { isVesselStatus, type VesselStatus } from './directory-contract'
import { calendar, timestamp } from './date-validation'
import { isGuid } from './identifiers'
import { company, filled, flag, guid, list, maybe, one, person, shape, whole } from './integration-definition-api'
import type { Company, Person } from './management-review-api'

// SCREENS-REMAINING-B: closed wire decoding of recommendation-inbox (17.01 §34) and recognition-review (57.01).
export const recommendationStates = ['OPEN', 'IN_REVIEW', 'DEFERRED', 'CLOSED', 'CANCELLED'] as const
export const domains = ['OPERATIONS', 'TECHNICAL', 'SAFETY', 'CREW', 'COMPLIANCE'] as const
export const priorities = ['HIGH', 'NORMAL', 'LOW'] as const
export const dispositions = ['ACKNOWLEDGED', 'DISMISSED', 'DUPLICATE'] as const
export const steps = ['BEGIN', 'DEFER', 'RESUME', 'CLOSE', 'CANCEL', 'REOPEN'] as const
export type RecommendationState = typeof recommendationStates[number]
export type Step = typeof steps[number]
export type RecommendationRow = { id: string; origin: 'SERVICE_REPORT' | 'PERSON'; title: string | null; source: { kind: string; id: string; revision: number; reference: string; state: 'CURRENT' | 'STALE' } | null; domain: string; priority: string
  state: RecommendationState; disposition: string; ownerId: string | null; dueDate: string | null; resumeOn: string | null; overdue: boolean; savedAt: string; canPlan: boolean; canCancel: boolean
  vesselId: string; vesselCode: string; vesselName: string }
export type RecommendationEvent = { revision: number; state: RecommendationState; reasonCode: string; reason: string | null; disposition: string; priority: string; ownerId: string | null; dueDate: string | null; resumeOn: string | null; actorId: string; savedAt: string }
export type Recommendation = { vesselId: string; row: RecommendationRow; text: string | null; version: number; revision: number; history: RecommendationEvent[]; people: Person[]; owners: Person[]; steps: Step[]; canPlan: boolean; sourceVersion: string }
export type ReportRecommendation = { id: string; revision: number; reference: string; serviceProvider: string | null; text: string }
// OP-06: vesselId is the vessel the inbox was read for, null for the all-vessel inbox; vessels are the reader's vessels with the create right per vessel.
export type InboxVessel = { id: string; code: string; name: string; kind: string; canWrite: boolean; status: VesselStatus }
export type RecommendationInbox = { schemaVersion: string; vesselId: string | null; asOf: string; items: RecommendationRow[]; offset: number; limit: number; hasMore: boolean; canWrite: boolean; reportsReadable: boolean; reports: ReportRecommendation[]; people: Person[]; aiOrigin: 'NOT_CONFIGURED'
  vessels: InboxVessel[]; coverage: string[] }

type Check = (v: unknown) => boolean
const all = (...checks: Check[]): Check => v => checks.every(c => c(v))
const rule = <T,>(valid: (v: T) => boolean): Check => v => valid(v as T)
const state = one(recommendationStates), outcome = one(['NONE', ...dispositions]), day: Check = calendar, revision = whole(1)
// A synthetic row is written by the administrative import, which is no person.
const actor: Check = v => isGuid(v) || v === '00000000-0000-0000-0000-000000000000'
// A row of a report always names its source; a text written by a person never pretends to have one. Only a closed row has a result.
const row = all(shape({ id: guid, origin: one(['SERVICE_REPORT', 'PERSON']), title: maybe(filled), source: maybe(shape({ kind: one(['SERVICE_REPORT']), id: guid, revision, reference: filled, state: one(['CURRENT', 'STALE']) })), domain: one(domains), priority: one(priorities),
  state, disposition: outcome, ownerId: maybe(guid), dueDate: maybe(day), resumeOn: maybe(day), overdue: flag, savedAt: timestamp, vesselId: guid, vesselCode: filled, vesselName: filled, canPlan: flag, canCancel: flag }),
rule<RecommendationRow>(r => (r.origin === 'PERSON') === (r.source === null) && (r.state === 'CLOSED') === (r.disposition !== 'NONE')))
const event = shape({ revision, state, reasonCode: filled, reason: maybe(filled), disposition: outcome, priority: one(priorities), ownerId: maybe(guid), dueDate: maybe(day), resumeOn: maybe(day), actorId: actor, savedAt: timestamp })
const detail = all(shape({ vesselId: guid, row, text: maybe(filled), version: whole(0), revision, history: list(event), people: list(person), owners: list(person), steps: list(one(steps)), canPlan: flag, sourceVersion: filled }),
  // The text of a changed report is never shown as the current one.
  rule<Recommendation>(d => d.row.vesselId === d.vesselId && (d.row.source?.state !== 'STALE' || d.text === null && !d.canPlan && d.steps.every(s => s === 'CANCEL'))))
const inboxVessel = shape({ id: guid, code: filled, name: filled, kind: filled, canWrite: flag, status: isVesselStatus })
const inbox = all(shape({ schemaVersion: one(['recommendation-inbox.v1']), vesselId: maybe(guid), asOf: timestamp, items: list(row), offset: whole(0), limit: revision, hasMore: flag, canWrite: flag, reportsReadable: flag,
  reports: list(shape({ id: guid, revision, reference: filled, serviceProvider: maybe(filled), text: filled })), people: list(person), aiOrigin: one(['NOT_CONFIGURED']), vessels: list(inboxVessel), coverage: list(filled) }),
rule<RecommendationInbox>(v => v.reportsReadable || v.reports.length === 0 && v.items.every(i => i.origin === 'PERSON')),
// Reports offered for a new follow-up belong to one vessel; a row always belongs to a vessel the page names.
rule<RecommendationInbox>(v => v.vesselId !== null || v.reports.length === 0),
rule<RecommendationInbox>(v => v.items.every(i => v.vesselId !== null ? i.vesselId === v.vesselId : v.vessels.some(s => s.id === i.vesselId))))

const decoded = <T,>(valid: Check, v: unknown, same: (value: T) => boolean = () => true): T => { if (!valid(v) || !same(v as T)) throw new ApiError(502, 'invalid_follow_up_contract'); return v as T }
export const decodeInbox = (v: unknown, vessel: string | null) => decoded<RecommendationInbox>(inbox, v, x => x.vesselId === vessel)
export const decodeRecommendation = (v: unknown, vessel: string, id?: string) => decoded<Recommendation>(detail, v, x => x.vesselId === vessel && (id === undefined || x.row.id === id))
const scoped = (path: string, vessel: string) => { if (!isGuid(vessel)) throw new ApiError(400, 'invalid_context'); return `${path}?vesselId=${vessel}` }
export const recommendationPath = (vessel: string, suffix = '') => scoped('recommendation-reviews' + suffix, vessel)
export const recommendationApi = {
  inbox: async (vessel: string, offset: number, signal: AbortSignal) => decodeInbox(await request<unknown>(`${scoped('recommendation-inbox', vessel)}&offset=${Math.max(0, Math.trunc(offset))}`, signal), vessel),
  // OP-06: the follow-ups of every vessel in the reader's scope.
  inboxAll: async (offset: number, signal: AbortSignal) => decodeInbox(await request<unknown>(`recommendation-inbox?offset=${Math.max(0, Math.trunc(offset))}`, signal), null),
  read: async (vessel: string, id: string, signal: AbortSignal) => decodeRecommendation(await request<unknown>(recommendationPath(vessel, '/' + id), signal), vessel, id),
}

export const programStates = ['DRAFT', 'IN_REVIEW', 'RETURNED', 'PUBLISHED', 'CLOSED'] as const
export const nominationStates = ['DRAFT', 'IN_REVIEW', 'RETURNED', 'APPROVED', 'REJECTED', 'WITHDRAWN'] as const
export const contributionTypes = ['NEAR_MISS', 'SAFETY_OBSERVATION', 'IMPROVEMENT', 'LEARNING', 'MENTORING'] as const
export const impactCategories = ['REPORT', 'PREVENT', 'IMPROVE', 'LEARN', 'MENTOR'] as const
export type Entry = { revision: number; state: string; reasonCode: string; reason: string | null; actorId: string; savedAt: string }
export type ProgramContent = { name: string | null; periodStart: string | null; periodEnd: string | null; criteria: string[] }
export type NominationContent = { contributionType: string | null; impactCategory: string | null; title: string | null; description: string | null; occurredOn: string | null; evidenceReference: string | null }
export type Program = { id: string; company: Company; code: string; content: ProgramContent; state: typeof programStates[number]; revision: number; version: number; missing: string[]; history: Entry[]; canEdit: boolean; canSubmit: boolean; canDecide: boolean; canClose: boolean }
export type Nomination = { id: string; programId: string; programCode: string; criteria: string[]; nomineeId: string; nominatorId: string; content: NominationContent; state: typeof nominationStates[number]; revision: number; version: number; missing: string[]
  aiImpact: 'NOT_AVAILABLE'; suggestedPoints: 'NOT_AVAILABLE'; assessment: ('MET' | 'NOT_MET')[]; history: Entry[]; canEdit: boolean; canSubmit: boolean; canDecide: boolean; canWithdraw: boolean }
export type Recognition = { schemaVersion: string; mode: 'RECOGNITION_ONLY'; programs: Program[]; nominations: Nomination[]; moreNominations: boolean; companies: Company[]; people: Person[]; canNominate: boolean; canReview: boolean; canManage: boolean; canPublish: boolean }

const entries = (states: readonly string[]) => list(shape({ revision, state: one(states), reasonCode: filled, reason: maybe(filled), actorId: actor, savedAt: timestamp })), absent = one(['NOT_AVAILABLE'])
const program = shape({ id: guid, company, code: filled, content: shape({ name: maybe(filled), periodStart: maybe(day), periodEnd: maybe(day), criteria: list(filled) }), state: one(programStates), revision, version: whole(0), missing: list(filled),
  history: entries(programStates), canEdit: flag, canSubmit: flag, canDecide: flag, canClose: flag })
// Points or a machine assessment cannot exist (57.01, RECOGNITION_ONLY); an answer that carries one is refused. A decided nomination holds one human answer per criterion.
const nomination = all(shape({ id: guid, programId: guid, programCode: filled, criteria: list(filled), nomineeId: guid, nominatorId: guid,
  content: shape({ contributionType: maybe(one(contributionTypes)), impactCategory: maybe(one(impactCategories)), title: maybe(filled), description: maybe(filled), occurredOn: maybe(day), evidenceReference: maybe(filled) }),
  state: one(nominationStates), revision, version: whole(0), missing: list(filled), aiImpact: absent, suggestedPoints: absent, assessment: list(one(['MET', 'NOT_MET'])), history: entries(nominationStates), canEdit: flag, canSubmit: flag, canDecide: flag, canWithdraw: flag }),
rule<Nomination>(n => n.assessment.length === (n.state === 'APPROVED' || n.state === 'REJECTED' ? n.criteria.length : 0) && n.nomineeId !== n.nominatorId))
const recognition = shape({ schemaVersion: one(['recognition.v1']), mode: one(['RECOGNITION_ONLY']), programs: list(program), nominations: list(nomination), moreNominations: flag, companies: list(company), people: list(person), canNominate: flag, canReview: flag, canManage: flag, canPublish: flag })
export const decodeRecognition = (v: unknown) => decoded<Recognition>(recognition, v)
export const decodeProgram = (v: unknown) => decoded<Program>(program, v)
export const decodeNomination = (v: unknown) => decoded<Nomination>(nomination, v)
export const readRecognition = async (signal: AbortSignal) => decodeRecognition(await request<unknown>('recognition', signal))
export const emptyProgram = (): ProgramContent => ({ name: null, periodStart: null, periodEnd: null, criteria: [] })
export const emptyNomination = (): NominationContent => ({ contributionType: null, impactCategory: null, title: null, description: null, occurredOn: null, evidenceReference: null })
