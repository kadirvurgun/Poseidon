import { ApiError, request } from './api'
import { isVesselStatus, type VesselStatus } from './directory-contract'
import { calendar, timestamp } from './date-validation'
import { isGuid } from './identifiers'
import { company, filled, flag, guid, list, maybe, one, person, shape, text, whole } from './integration-definition-api'
import type { Company, Person } from './management-review-api'
import { riskResultStates } from './risk-api'

// IDEAS-RISK (PO UAT 05.12.2026 U-01). Closed wire decoding of /api/v1/ideas, /api/v1/hse/risk-reviews and /api/v1/safety-events/actions.
// A shape that claims a decision, a score or a review date outside the closed vocabularies is refused instead of being shown as decided.
export const ideaStates = ['DRAFT', 'SUBMITTED', 'ACCEPTED', 'REJECTED', 'DEFERRED', 'IMPLEMENTED', 'WITHDRAWN'] as const
export const ideaAreas = ['SAFETY', 'OPERATIONS', 'TECHNICAL', 'ENVIRONMENT', 'CREW_WELFARE', 'COST', 'OTHER'] as const
export const benefitUnits = ['HOURS', 'MONEY', 'LITRES', 'KWH', 'KG_CO2', 'EVENTS', 'PERCENT', 'OTHER'] as const
export const ideaDecisions = ['ACCEPT', 'REJECT', 'DEFER'] as const
export const ideaReasonCodes = ['CREATE', 'EDIT', 'SUBMIT', ...ideaDecisions, 'BENEFIT', 'IMPLEMENT', 'WITHDRAW'] as const
export const minScore = 1, maxScore = 5
export const reviewStates = ['NOT_APPROVED', 'INTERVAL_UNSET', 'CURRENT', 'DUE_SOON', 'OVERDUE', 'REVISION_REQUIRED'] as const
export const reviewDecisions = ['CONFIRM', 'REVISE'] as const
export type IdeaState = typeof ideaStates[number]
export type IdeaContent = { title: string | null; area: string | null; problem: string | null; proposal: string | null; expectedBenefit: string | null; anonymous: boolean }
export type IdeaBenefit = { unit: string | null; estimated: number | null; realised: number | null; measuredOn: string | null; note: string | null }
export type IdeaScore = { key: string; score: number }
export type IdeaEvent = { revision: number; state: IdeaState; reasonCode: string; reason: string | null; actorId: string | null; savedAt: string }
export type IdeaEvaluation = { revision: number; decision: string; reason: string; scores: IdeaScore[]; ruleRevision: number; actorId: string; decidedAt: string }
export type Idea = { id: string; company: Company; vesselId: string | null; code: string; content: IdeaContent; benefit: IdeaBenefit; state: IdeaState; revision: number; version: number
  submitterId: string | null; mine: boolean; missing: string[]; benefitMissing: string[]; history: IdeaEvent[]; evaluations: IdeaEvaluation[]
  canEdit: boolean; canSubmit: boolean; canEvaluate: boolean; canRecordBenefit: boolean; canImplement: boolean; canWithdraw: boolean; recognisable: boolean }
export type RuleItemRef = { key: string; text: string | null; area: string | null; intervalDays?: number | null }
export type RuleRef = { id: string; kind: string; revision: number; title: string; items: RuleItemRef[]; acceptableAreas: string[]; approvedAt: string }
export type IdeaVessel = { id: string; companyId: string; code: string; name: string }
export type Ideas = { schemaVersion: 'ideas.v1'; items: Idea[]; more: boolean; companies: Company[]; vessels: IdeaVessel[]; method: RuleRef | null; anonymityAllowed: boolean
  areas: string[]; units: string[]; states: string[]; people: Person[]; canSubmit: boolean; canEvaluate: boolean; canRecordBenefit: boolean; sourceVersion: string }

type Check = (v: unknown) => boolean
const all = (...checks: Check[]): Check => v => checks.every(c => c(v))
const rule = <T,>(valid: (v: T) => boolean): Check => v => valid(v as T)
const amount: Check = v => v === null || typeof v === 'number' && Number.isFinite(v) && v >= 0
const revision = whole(1), day: Check = calendar
const actor: Check = v => isGuid(v) || v === '00000000-0000-0000-0000-000000000000'
// The rule reference carries more fields than a screen uses; only the used ones are checked strictly.
const ruleRef: Check = v => v === null || !!v && typeof v === 'object' && guid((v as RuleRef).id) && filled((v as RuleRef).kind) && revision((v as RuleRef).revision) &&
  Array.isArray((v as RuleRef).items) && (v as RuleRef).items.every(i => filled(i.key)) && list(filled)((v as RuleRef).acceptableAreas) && timestamp((v as RuleRef).approvedAt)
const content = shape({ title: maybe(filled), area: maybe(one(ideaAreas)), problem: maybe(filled), proposal: maybe(filled), expectedBenefit: maybe(filled), anonymous: flag })
const benefit = all(shape({ unit: maybe(one(benefitUnits)), estimated: amount, realised: amount, measuredOn: maybe(day), note: maybe(filled) }),
  rule<IdeaBenefit>(b => (b.realised === null) === (b.measuredOn === null)))
const score = shape({ key: filled, score: (v: unknown) => typeof v === 'number' && Number.isInteger(v) && v >= minScore && v <= maxScore })
const idea = all(shape({ id: guid, company, vesselId: maybe(guid), code: filled, content, benefit, state: one(ideaStates), revision, version: whole(0), submitterId: maybe(guid), mine: flag,
  missing: list(filled), benefitMissing: list(filled), history: list(shape({ revision, state: one(ideaStates), reasonCode: one(ideaReasonCodes), reason: maybe(filled), actorId: maybe(actor), savedAt: timestamp })),
  evaluations: list(shape({ revision, decision: one(ideaDecisions), reason: filled, scores: list(score), ruleRevision: revision, actorId: guid, decidedAt: timestamp })),
  canEdit: flag, canSubmit: flag, canEvaluate: flag, canRecordBenefit: flag, canImplement: flag, canWithdraw: flag, recognisable: flag }),
// A decided state names its human evaluation; an evaluation is never offered on a draft; recognition only after acceptance.
rule<Idea>(i => (!['ACCEPTED', 'REJECTED', 'IMPLEMENTED'].includes(i.state) || i.evaluations.length > 0) && (!i.canEvaluate || ['SUBMITTED', 'DEFERRED'].includes(i.state)) &&
  i.recognisable === ['ACCEPTED', 'IMPLEMENTED'].includes(i.state) && (!i.canEdit || i.state === 'DRAFT')))
const ideas = shape({ schemaVersion: one(['ideas.v1']), items: list(idea), more: flag, companies: list(company), vessels: list(shape({ id: guid, companyId: guid, code: filled, name: filled })),
  method: ruleRef, anonymityAllowed: flag, areas: list(filled), units: list(filled), states: list(filled), people: list(person), canSubmit: flag, canEvaluate: flag, canRecordBenefit: flag, sourceVersion: filled })

function decoded<T>(valid: Check, v: unknown, same: (value: T) => boolean = () => true): T { if (!valid(v) || !same(v as T)) throw new ApiError(502, 'invalid_ideas_risk_contract'); return v as T }
export const decodeIdeas = (v: unknown) => decoded<Ideas>(ideas, v)
export const decodeIdea = (v: unknown, id?: string) => decoded<Idea>(idea, v, x => id === undefined || x.id === id)
export const readIdeas = async (signal: AbortSignal) => decodeIdeas(await request<unknown>('ideas', signal))
export const emptyIdea = (): IdeaContent => ({ title: null, area: null, problem: null, proposal: null, expectedBenefit: null, anonymous: false })
export const emptyBenefit = (): IdeaBenefit => ({ unit: null, estimated: null, realised: null, measuredOn: null, note: null })

// ---- Risk register and periodic review ------------------------------------------------
export type RiskResultView = { state: typeof riskResultStates[number]; result: string | null; rank: number | null }
export type RiskReview = { id: string; assessmentRevision: number; decision: string; reason: string; intervalDays: number | null; ruleRevision: number | null; nextDueOn: string | null; actorId: string; decidedAt: string }
export type RiskReviewRow = { assessmentId: string; vesselId: string; vesselCode: string; vesselName: string; assessmentNo: string; title: string | null; workType: string | null; state: string; revision: number
  approvedRevision: number | null; hazardCount: number; controlCount: number; highestResidual: RiskResultView; reviewState: typeof reviewStates[number]; basis: string | null; dueOn: string | null; intervalDays: number | null
  reviews: RiskReview[]; canReview: boolean }
export type RiskReviewList = { schemaVersion: 'risk-reviews.v1'; asOf: string; vesselId: string | null; items: RiskReviewRow[]; more: boolean; rule: RuleRef | null; dueSoonDays: number; reviewStates: string[]; sourceVersion: string }
const result = all(shape({ state: one(riskResultStates), result: maybe(filled), rank: (v: unknown) => v === null || typeof v === 'number' }),
  rule<RiskResultView>(r => r.state === 'ASSESSED' ? r.result !== null && r.rank !== null : r.result === null && r.rank === null))
const review = shape({ id: guid, assessmentRevision: revision, decision: one(reviewDecisions), reason: filled, intervalDays: maybe(whole(1)), ruleRevision: maybe(revision), nextDueOn: maybe(day), actorId: guid, decidedAt: timestamp })
const reviewRow = all(shape({ assessmentId: guid, vesselId: guid, vesselCode: filled, vesselName: filled, assessmentNo: filled, title: maybe(filled), workType: maybe(filled), state: filled, revision, approvedRevision: maybe(revision),
  hazardCount: whole(0), controlCount: whole(0), highestResidual: result, reviewState: one(reviewStates), basis: maybe(day), dueOn: maybe(day), intervalDays: maybe(whole(1)), reviews: list(review), canReview: flag }),
// A due date exists only for an approved assessment with a company interval; a review is offered only on an approved one.
rule<RiskReviewRow>(r => (r.dueOn !== null) === ['CURRENT', 'DUE_SOON', 'OVERDUE'].includes(r.reviewState) && (r.reviewState === 'NOT_APPROVED') === (r.state !== 'APPROVED') && (!r.canReview || r.state === 'APPROVED')))
const reviewList = shape({ schemaVersion: one(['risk-reviews.v1']), asOf: day, vesselId: maybe(guid), items: list(reviewRow), more: flag, rule: ruleRef, dueSoonDays: whole(0), reviewStates: list(filled), sourceVersion: filled })
export const decodeRiskReviews = (v: unknown, vessel: string | null = null) => decoded<RiskReviewList>(reviewList, v, x => x.vesselId === vessel && x.items.every(i => vessel === null || i.vesselId === vessel))
export const decodeRiskReviewRow = (v: unknown, id: string) => decoded<RiskReviewRow>(reviewRow, v, x => x.assessmentId === id)
export const readRiskReviews = async (vessel: string | null, signal: AbortSignal) => {
  if (vessel !== null && !isGuid(vessel)) throw new ApiError(400, 'invalid_context')
  return decodeRiskReviews(await request<unknown>('hse/risk-reviews' + (vessel ? `?vesselId=${vessel}` : ''), signal), vessel)
}

// ---- Action register (action-plan) ------------------------------------------------------
export const actionStates = ['OPEN', 'COMPLETED', 'VERIFIED'] as const
export const effectivenessStates = ['PENDING', 'EFFECTIVE', 'NOT_EFFECTIVE', 'INCONCLUSIVE', 'NO_ACTIONS', 'WITHHELD'] as const
export type ActionRow = { id: string; eventId: string; eventNo: string; eventCategory: string | null; kind: string; title: string; ownerId: string; dueDate: string; overdue: boolean; state: string; effectiveness: string; createdAt: string
  vesselId: string; vesselCode: string; vesselName: string }
export type ActionVessel = { id: string; code: string; name: string; kind: string; canWrite: boolean; status: VesselStatus }
// OP-01: vesselId is null when the register lists every vessel in scope; the page then names its vessels.
export type ActionRegister = { vesselId: string | null; asOf: string; items: ActionRow[]; hasMore: boolean; sourceVersion: string; vessels: ActionVessel[]; coverage: string[] }
const actionRow = all(shape({ id: guid, eventId: guid, eventNo: filled, eventCategory: maybe(filled), kind: one(['CORRECTIVE', 'PREVENTIVE']), title: text, ownerId: guid, dueDate: day, overdue: flag,
  state: one(actionStates), effectiveness: one(effectivenessStates), createdAt: timestamp, vesselId: guid, vesselCode: filled, vesselName: filled }), rule<ActionRow>(a => !a.overdue || a.state === 'OPEN'))
const actionVessel = shape({ id: guid, code: filled, name: filled, kind: filled, canWrite: flag, status: isVesselStatus })
const actionRegister = shape({ vesselId: maybe(guid), asOf: day, items: list(actionRow), hasMore: flag, sourceVersion: filled, vessels: list(actionVessel), coverage: list(filled) })
// A row of another vessel than the asked one, or of a vessel the page does not name, is refused.
export const decodeActionRegister = (v: unknown, vessel: string | null) => decoded<ActionRegister>(actionRegister, v, x => x.vesselId === vessel &&
  x.items.every(a => (vessel === null || a.vesselId === vessel) && x.vessels.some(s => s.id === a.vesselId)))
export const readActionRegister = async (vessel: string | null, signal: AbortSignal) => {
  if (vessel !== null && !isGuid(vessel)) throw new ApiError(400, 'invalid_context')
  return decodeActionRegister(await request<unknown>('safety-events/actions' + (vessel ? `?vesselId=${vessel}` : ''), signal), vessel)
}
