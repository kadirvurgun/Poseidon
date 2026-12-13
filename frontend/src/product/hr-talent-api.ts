import { request } from './api'
import { calendar } from './date-validation'
import { arr, bool, decodeHr, guid, int, labelShape, nul, one, rec, text, time, type Check, type PersonLabel } from './hr-api'
import { isTrainingTypeRef, trainingTypeLinkStates, type TrainingTypeLinkState, type TrainingTypeRef } from './training-types-api'

// HR-PARTIAL-SCREENS-20261207: closed client contract of /api/v1/hr/position-definitions, /training-plan, /qualification-reviews and
// /dashboard. An unknown state, an extra member or a decision without a named reviewer is a contract failure (502), never coerced.
// "Completed", "Verified" and "fit for duty" are three different statements: the server always answers NotDecidedHere for the last.
export const positionStates = ['Active', 'Retired'] as const
export const positionChanges = ['Create', 'Edit', 'Retire', 'Reactivate'] as const
export const trainingStates = ['Planned', 'Scheduled', 'Completed', 'Cancelled'] as const
export const trainingSources = ['MatrixGap', 'Manual'] as const
export const verificationStates = ['NotVerified', 'Verified'] as const
export const timeliness = ['NoDueDate', 'OnTrack', 'DueSoon', 'Overdue', 'Closed'] as const
export const trainingActions = ['Create', 'Edit', 'Schedule', 'Cancel', 'Complete', 'Verify'] as const
export const gapStates = ['NotRequested', 'Value', 'NotPermitted', 'NotConfigured'] as const
export const gapReasons = ['NoRecord', 'DatesMissing', 'Expired'] as const
export const reviewStates = ['Open', 'NeedsInfo', 'Accepted', 'Rejected'] as const
export const reviewDecisions = ['Accepted', 'Rejected', 'NeedsInfo'] as const
export const metricStates = ['Value', 'NotPermitted', 'NotConfigured'] as const
export const metricKeys = ['contractsExpiring', 'leavePending', 'certificatesExpiring', 'certificatesWithoutExpiry', 'trainingOverdue', 'trainingUnverified', 'qualificationOpen'] as const

const day: Check<string> = (v): v is string => calendar(v)
const actions = <const T extends readonly string[]>(values: T) => arr(one(values), 8)
const refs = arr(text, 32)

export type TalentCapabilities = { positionRead: boolean; positionWrite: boolean; trainingRead: boolean; trainingPlan: boolean; trainingRecord: boolean; trainingVerify: boolean
  qualificationRead: boolean; qualificationWrite: boolean; qualificationDecide: boolean; dashboardRead: boolean }
const capabilities = rec<TalentCapabilities>({ positionRead: bool, positionWrite: bool, trainingRead: bool, trainingPlan: bool, trainingRecord: bool, trainingVerify: bool,
  qualificationRead: bool, qualificationWrite: bool, qualificationDecide: bool, dashboardRead: bool })

export type PositionLink = { crewPositionId: string; vesselId: string; vesselName: string; code: string; rank: string | null; definitionId: string | null; revision: number; version: number }
export type PositionDefinition = { id: string; code: string; title: string; department: string | null; rankLevel: string | null; requiredCertificates: string[]; requiredCompetences: string[]
  state: typeof positionStates[number]; updatedAt: string; revision: number; version: number; allowedActions: ('Edit' | 'Retire' | 'Reactivate')[]; linkedPositionIds: string[] }
export type PositionRevision = { revision: number; title: string; department: string | null; rankLevel: string | null; requiredCertificates: string[]; requiredCompetences: string[]
  state: typeof positionStates[number]; change: typeof positionChanges[number]; reason: string | null; actorId: string; recordedAt: string }
export type PositionCatalog = { items: PositionDefinition[]; truncated: boolean; vesselPositions: PositionLink[]; vesselPositionsTruncated: boolean; capabilities: TalentCapabilities }
const definitionShape = rec<PositionDefinition>({ id: guid, code: text, title: text, department: nul(text), rankLevel: nul(text), requiredCertificates: refs, requiredCompetences: refs,
  state: one(positionStates), updatedAt: time, revision: int, version: int, allowedActions: actions(['Edit', 'Retire', 'Reactivate'] as const), linkedPositionIds: arr(guid) })
const catalogShape = rec<PositionCatalog>({ items: arr(definitionShape, 500), truncated: bool,
  vesselPositions: arr(rec<PositionLink>({ crewPositionId: guid, vesselId: guid, vesselName: text, code: text, rank: nul(text), definitionId: nul(guid), revision: int, version: int }), 2000),
  vesselPositionsTruncated: bool, capabilities })
const revisionShape = rec<PositionRevision>({ revision: int, title: text, department: nul(text), rankLevel: nul(text), requiredCertificates: refs, requiredCompetences: refs,
  state: one(positionStates), change: one(positionChanges), reason: nul(text), actorId: text, recordedAt: time })

export type TrainingEvent = { revision: number; action: typeof trainingActions[number]; state: typeof trainingStates[number]; verificationState: typeof verificationStates[number]
  reason: string | null; actorId: string; recordedAt: string }
export type TrainingItem = { id: string; personId: string; person: PersonLabel | null; vesselId: string | null; requirementId: string | null; requirementCode: string | null; title: string
  source: typeof trainingSources[number]; dueDate: string | null; plannedDate: string | null; provider: string | null; state: typeof trainingStates[number]; completedOn: string | null
  verificationState: typeof verificationStates[number]; verifiedAt: string | null; fitnessForDuty: 'NotDecidedHere'; timeliness: typeof timeliness[number]; revision: number; version: number
  allowedActions: ('Edit' | 'Schedule' | 'Cancel' | 'Complete' | 'Verify')[]; history: TrainingEvent[]
  // MD-03: the catalog training type (null when none is linked) and whether a free-text code needs a person's review.
  trainingType: TrainingTypeRef | null; trainingTypeState: TrainingTypeLinkState }
export type TrainingGap = { personId: string; person: PersonLabel | null; assignmentId: string; requirementId: string; requirementType: string; reference: string; positionCode: string | null
  reason: typeof gapReasons[number] }
export type TrainingPlan = { items: TrainingItem[]; truncated: boolean; gapState: typeof gapStates[number]; gaps: TrainingGap[]; gapsTruncated: boolean; today: string; capabilities: TalentCapabilities }
const itemShape = rec<TrainingItem>({ id: guid, personId: guid, person: nul(labelShape), vesselId: nul(guid), requirementId: nul(guid), requirementCode: nul(text), title: text,
  source: one(trainingSources), dueDate: nul(day), plannedDate: nul(day), provider: nul(text), state: one(trainingStates), completedOn: nul(day),
  verificationState: one(verificationStates), verifiedAt: nul(time), fitnessForDuty: one(['NotDecidedHere'] as const), timeliness: one(timeliness), revision: int, version: int,
  allowedActions: actions(['Edit', 'Schedule', 'Cancel', 'Complete', 'Verify'] as const),
  history: arr(rec<TrainingEvent>({ revision: int, action: one(trainingActions), state: one(trainingStates), verificationState: one(verificationStates), reason: nul(text), actorId: text, recordedAt: time }), 200),
  trainingType: nul(isTrainingTypeRef as Check<TrainingTypeRef>), trainingTypeState: one(trainingTypeLinkStates) })
const planShape = rec<TrainingPlan>({ items: arr(itemShape, 500), truncated: bool, gapState: one(gapStates),
  gaps: arr(rec<TrainingGap>({ personId: guid, person: nul(labelShape), assignmentId: guid, requirementId: guid, requirementType: text, reference: text, positionCode: nul(text), reason: one(gapReasons) }), 500),
  gapsTruncated: bool, today: day, capabilities })
// A completed item is the only one that can be verified; a verified item has a verification time; a gap list exists only with a value.
const validPlan = (x: TrainingPlan) => (x.gapState === 'Value' || x.gaps.length === 0) && x.items.every(i =>
  (i.verificationState === 'Verified') === (i.verifiedAt !== null) && (i.verificationState === 'NotVerified' || i.state === 'Completed') && (i.state === 'Completed') === (i.completedOn !== null) &&
  (!i.allowedActions.includes('Verify') || i.state === 'Completed' && i.verificationState === 'NotVerified'))

export type QualificationDecision = { sequence: number; decision: typeof reviewDecisions[number]; reason: string; evidenceRefs: string[]; reviewerId: string; decidedAt: string }
export type QualificationReview = { id: string; personId: string; person: PersonLabel | null; vesselId: string | null; positionDefinitionId: string | null; positionCode: string | null
  subject: string; state: typeof reviewStates[number]; openedBy: string; openedAt: string; revision: number; version: number; allowedActions: 'Decide'[]
  decisions: QualificationDecision[]; authority: 'HumanDecisionOnly' }
export type QualificationList = { items: QualificationReview[]; truncated: boolean; capabilities: TalentCapabilities }
const reviewShape = rec<QualificationReview>({ id: guid, personId: guid, person: nul(labelShape), vesselId: nul(guid), positionDefinitionId: nul(guid), positionCode: nul(text),
  subject: text, state: one(reviewStates), openedBy: text, openedAt: time, revision: int, version: int, allowedActions: actions(['Decide'] as const),
  decisions: arr(rec<QualificationDecision>({ sequence: int, decision: one(reviewDecisions), reason: text, evidenceRefs: arr(text, 16), reviewerId: text, decidedAt: time }), 200),
  authority: one(['HumanDecisionOnly'] as const) })
// Decisions come newest first. A decided review carries the decision that set its state; an accepted review names at least one piece of evidence.
const validReview = (x: QualificationReview) => {
  const last = x.decisions[0]
  return (x.state === 'Open' ? x.decisions.length === 0 : last?.decision === x.state) && x.decisions.every(d => d.decision !== 'Accepted' || d.evidenceRefs.length > 0) &&
    (!x.allowedActions.includes('Decide') || x.state === 'Open' || x.state === 'NeedsInfo')
}

export type DashboardMetric = { key: typeof metricKeys[number]; state: typeof metricStates[number]; value: number | null; href: string }
export type Headcount = { id: string; code: string; name: string; count: number }
export type Dashboard = { asOf: string; windowDays: number; metrics: DashboardMetric[]; companyHeadcountState: typeof metricStates[number]; companies: Headcount[]
  vesselHeadcountState: typeof metricStates[number]; vessels: Headcount[]; capabilities: TalentCapabilities }
const headcount = arr(rec<Headcount>({ id: guid, code: text, name: text, count: int }), 500)
const dashboardShape = rec<Dashboard>({ asOf: day, windowDays: int,
  metrics: arr(rec<DashboardMetric>({ key: one(metricKeys), state: one(metricStates), value: nul(int), href: text }), 16),
  companyHeadcountState: one(metricStates), companies: headcount, vesselHeadcountState: one(metricStates), vessels: headcount, capabilities })
// A count exists only for a permitted, configured source; a source link stays inside the workspace.
const validDashboard = (x: Dashboard) => x.metrics.every(m => (m.state === 'Value') === (m.value !== null) && /^\/app\/[a-z0-9-]+(\/[a-z0-9-]+)?$/.test(m.href)) &&
  (x.companyHeadcountState === 'Value' || x.companies.length === 0) && (x.vesselHeadcountState === 'Value' || x.vessels.length === 0)

export type PlanQuery = { personId: string | null; vesselId: string | null; state: string | null }
export function planPath(query: PlanQuery) {
  const p = new URLSearchParams()
  for (const k of ['personId', 'vesselId', 'state'] as const) if (query[k]) p.set(k, query[k]!)
  return `hr/training-plan${p.size ? `?${p}` : ''}`
}

export const talentApi = {
  catalog: async (state: string | null, signal: AbortSignal) =>
    decodeHr(catalogShape, await request<unknown>(`hr/position-definitions${state ? `?state=${encodeURIComponent(state)}` : ''}`, signal)),
  revisions: async (id: string, signal: AbortSignal) =>
    decodeHr(rec<{ items: PositionRevision[]; truncated: boolean }>({ items: arr(revisionShape, 500), truncated: bool }), await request<unknown>(`hr/position-definitions/${id}/revisions`, signal)).items,
  plan: async (query: PlanQuery, signal: AbortSignal) => decodeHr(planShape, await request<unknown>(planPath(query), signal), validPlan),
  reviews: async (state: string | null, signal: AbortSignal) =>
    decodeHr(rec<QualificationList>({ items: arr(reviewShape, 500), truncated: bool, capabilities }), await request<unknown>(`hr/qualification-reviews${state ? `?state=${encodeURIComponent(state)}` : ''}`, signal),
      x => x.items.every(validReview)),
  dashboard: async (signal: AbortSignal) => decodeHr(dashboardShape, await request<unknown>('hr/dashboard', signal), validDashboard),
}

/** Free-text reference lists (certificates, competences, evidence): one per line, trimmed, empty lines dropped. */
export const splitRefs = (value: string) => value.split('\n').map(x => x.trim()).filter(Boolean)
