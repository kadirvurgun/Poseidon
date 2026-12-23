import { request } from './api'
import { calendar } from './date-validation'
import { actor, arr, bool, decodeHr, guid, int, nul, one, rec, text, time, type Check } from './hr-api'

// REWARD-INCENTIVE-20261207: closed client contract of GET /api/v1/reward-incentive (57.01 Rev3). An unknown state, an extra member, a
// ranking or an AI suggestion is a contract failure (502), never coerced. Points are not money; this page never moves money.
export const modes = ['RECOGNITION_ONLY', 'POINTS', 'CONTROLLED_AWARD'] as const
export const privacyModes = ['PRIVATE', 'TEAM_AGGREGATE', 'CONSENTED_INTERNAL'] as const
export const definitionStates = ['DRAFT', 'IN_REVIEW', 'PUBLISHED', 'RETIRED'] as const
export const evidenceTypes = ['DOCUMENT', 'RECORD', 'OBSERVATION', 'TRAINING_RECORD', 'WITNESS_STATEMENT'] as const
export const catalogKinds = ['NON_MONETARY', 'MONETARY'] as const
export const stockModes = ['UNLIMITED', 'FINITE'] as const
export const programStates = ['DRAFT', 'IN_REVIEW', 'RETURNED', 'PUBLISHED', 'CLOSED'] as const
export const nominationStates = ['DRAFT', 'IN_REVIEW', 'RETURNED', 'APPROVED', 'REJECTED', 'WITHDRAWN'] as const
export const reviewStates = ['OPEN', 'DECIDED', 'SUPERSEDED'] as const
export const assignmentStates = ['UNASSIGNED', 'ASSIGNED', 'BLOCKED', 'COMPLETED'] as const
export const evidenceStates = ['UNVERIFIED', 'VERIFIED'] as const
export const duplicateStates = ['NONE', 'REVIEW_REQUIRED', 'RESOLVED_DISTINCT'] as const
export const entryTypes = ['CREDIT', 'REVERSAL', 'ADJUSTMENT'] as const
export const awardStates = ['REQUESTED', 'RESERVED', 'APPROVED', 'DISPATCH_PENDING', 'DELIVERED', 'CANCELLED', 'RETURNED'] as const
export const deliveryStates = ['NOT_REQUESTED', 'DISABLED_NOT_REGISTERED', 'PENDING', 'CONFIRMED', 'UNKNOWN'] as const
export const appealStates = ['OPEN', 'IN_REVIEW', 'UPHELD', 'OVERTURNED', 'REASSESS', 'WITHDRAWN'] as const
export const appealOutcomes = ['UPHELD', 'OVERTURNED', 'REASSESS'] as const
export const disabledFeatures = ['AI_ASSIST', 'EXTERNAL_DISPATCH', 'MONETARY_FULFILLMENT', 'TEAM_NOMINATION', 'ADJUST', 'INTERNAL_ANNOUNCEMENT', 'REPORT_EXPORT'] as const
export const definitionActions = ['edit', 'submit', 'approve', 'return', 'retire', 'revise'] as const
export const reviewActions = ['assign', 'block', 'verifyEvidence', 'resolveDuplicate', 'decide', 'requestAward', 'appeal'] as const
export const awardActions = ['reserve', 'approve', 'confirm', 'cancel', 'return'] as const
export const appealActions = ['assign', 'resolve', 'withdraw'] as const

const num: Check<number> = (v): v is number => typeof v === 'number' && Number.isFinite(v) && Math.abs(v) < 1e17
const day: Check<string> = (v): v is string => calendar(v)
const acts = <const T extends readonly string[]>(values: T) => arr(one(values), 8)

export type RewardEvent = { revision: number; action: string; state: string; reason: string | null; actorId: string; at: string }
const events = arr(rec<RewardEvent>({ revision: int, action: text, state: text, reason: nul(text), actorId: actor, at: time }), 50)
export type RewardCapabilities = { nominate: boolean; manage: boolean; publish: boolean; reviewAssign: boolean; reviewDecide: boolean; evidenceVerify: boolean; awardReserve: boolean
  awardApprove: boolean; fulfillmentRecord: boolean; appealAssign: boolean; appealDecide: boolean }
const capabilities = rec<RewardCapabilities>({ nominate: bool, manage: bool, publish: bool, reviewAssign: bool, reviewDecide: bool, evidenceVerify: bool, awardReserve: bool,
  awardApprove: bool, fulfillmentRecord: bool, appealAssign: bool, appealDecide: bool })

export type Criterion = { criterionId: string; label: string; description: string; minScore: number; maxScore: number; weight: number; requiredEvidenceType: typeof evidenceTypes[number] }
const criterion = rec<Criterion>({ criterionId: text, label: text, description: text, minScore: num, maxScore: num, weight: num, requiredEvidenceType: one(evidenceTypes) })
export type RubricContent = { name: string; criteria: Criterion[] }
export type CatalogContent = { name: string; kind: typeof catalogKinds[number]; unitValue: number; currency: string; stockMode: typeof stockModes[number]; stockQuantity: number | null; policyRef: string | null }
export type Stock = { quantity: number; reserved: number; committed: number; available: number }
export type Definition = { id: string; rootId: string; kind: 'RUBRIC' | 'CATALOG'; code: string; revisionNo: number; state: typeof definitionStates[number]; rubric: RubricContent | null
  catalog: CatalogContent | null; stock: Stock | null; problems: string[]; createdBy: string; savedAt: string; version: number; allowedActions: typeof definitionActions[number][]; history: RewardEvent[] }
// Drafts may be incomplete (POL-DEFAULT-01): the server still sends them, with the paths that block submission.
const definition = rec<Definition>({ id: guid, rootId: guid, kind: one(['RUBRIC', 'CATALOG'] as const), code: text, revisionNo: int, state: one(definitionStates),
  rubric: nul(rec<RubricContent>({ name: (v): v is string => typeof v === 'string' && v.length <= 1024, criteria: arr((v): v is Criterion => v === null || criterion(v), 20) })),
  catalog: nul(rec<CatalogContent>({ name: (v): v is string => typeof v === 'string' && v.length <= 1024, kind: (v): v is CatalogContent['kind'] => typeof v === 'string', unitValue: num,
    currency: (v): v is string => typeof v === 'string' && v.length <= 16, stockMode: (v): v is CatalogContent['stockMode'] => typeof v === 'string', stockQuantity: nul(num), policyRef: nul(text) })),
  stock: nul(rec<Stock>({ quantity: num, reserved: int, committed: int, available: num })), problems: arr(text, 64), createdBy: actor, savedAt: time, version: int,
  allowedActions: acts(definitionActions), history: events })

export type Settings = { mode: typeof modes[number]; privacyMode: typeof privacyModes[number]; rubricRevisionId: string | null; rubricCode: string | null; budgetRef: string | null
  budgetAmount: number | null; currency: string | null; maxPointsPerDecision: number; appealDays: number; version: number }
export type Budget = { currency: string; amount: number; reserved: number; committed: number; available: number }
export type Program = { id: string; code: string; name: string | null; state: typeof programStates[number]; periodStart: string | null; periodEnd: string | null; mode: typeof modes[number]
  privacyMode: typeof privacyModes[number]; settings: Settings | null; budget: Budget | null; missing: string[]; allowedActions: 'editSettings'[] }
const program = rec<Program>({ id: guid, code: text, name: nul(text), state: one(programStates), periodStart: nul(day), periodEnd: nul(day), mode: one(modes), privacyMode: one(privacyModes),
  settings: nul(rec<Settings>({ mode: one(modes), privacyMode: one(privacyModes), rubricRevisionId: nul(guid), rubricCode: nul(text), budgetRef: nul(guid), budgetAmount: nul(num),
    currency: nul(text), maxPointsPerDecision: num, appealDays: int, version: int })),
  budget: nul(rec<Budget>({ currency: text, amount: num, reserved: num, committed: num, available: num })), missing: arr(text, 16), allowedActions: acts(['editSettings'] as const) })

export type Score = { criterionId: string; value: number | null; evidenceRef: string | null }
export type Review = { id: string; state: typeof reviewStates[number]; assignmentState: typeof assignmentStates[number]; reviewerId: string | null; evidenceState: typeof evidenceStates[number]
  duplicateState: typeof duplicateStates[number]; decision: 'APPROVE' | 'REJECT' | null; scores: Score[]; computedPoints: number | null; maxPoints: number; criteria: Criterion[]
  reason: string | null; decidedBy: string | null; decidedAt: string | null; version: number; allowedActions: typeof reviewActions[number][]; history: RewardEvent[] }
const review = rec<Review>({ id: guid, state: one(reviewStates), assignmentState: one(assignmentStates), reviewerId: nul(guid), evidenceState: one(evidenceStates),
  duplicateState: one(duplicateStates), decision: nul(one(['APPROVE', 'REJECT'] as const)), scores: arr(rec<Score>({ criterionId: text, value: nul(num), evidenceRef: nul(text) }), 20),
  computedPoints: nul(num), maxPoints: num, criteria: arr(criterion, 20), reason: nul(text), decidedBy: nul(guid), decidedAt: nul(time), version: int, allowedActions: acts(reviewActions), history: events })
export type Nomination = { id: string; programId: string; programCode: string; mode: typeof modes[number]; title: string | null; contributionType: string | null; impactCategory: string | null
  occurredOn: string | null; evidenceReference: string | null; nomineeId: string; nominatorId: string; state: typeof nominationStates[number]; aiAssist: 'DISABLED_RELEASE_PENDING'
  review: Review | null; allowedActions: 'openReview'[] }
const nomination = rec<Nomination>({ id: guid, programId: guid, programCode: text, mode: one(modes), title: nul(text), contributionType: nul(text), impactCategory: nul(text),
  occurredOn: nul(day), evidenceReference: nul(text), nomineeId: guid, nominatorId: guid, state: one(nominationStates), aiAssist: one(['DISABLED_RELEASE_PENDING'] as const),
  review: nul(review), allowedActions: acts(['openReview'] as const) })

export type LedgerEntry = { id: string; programId: string; reviewId: string; recipientId: string; entryType: typeof entryTypes[number]; signedPoints: number; originalEntryId: string | null
  reversible: number | null; recordedAt: string; allowedActions: 'reverse'[] }
const ledgerEntry = rec<LedgerEntry>({ id: guid, programId: guid, reviewId: guid, recipientId: guid, entryType: one(entryTypes), signedPoints: num, originalEntryId: nul(guid),
  reversible: nul(num), recordedAt: time, allowedActions: acts(['reverse'] as const) })
export type Award = { id: string; reviewId: string; programId: string; recipientId: string; catalogRevisionId: string; catalogCode: string; kind: typeof catalogKinds[number]; quantity: number
  unitValue: number; totalValue: number; currency: string; state: typeof awardStates[number]; deliveryState: typeof deliveryStates[number]; proofRef: string | null; receivedAt: string | null
  financialRefund: 'NOT_HANDLED_HERE'; version: number; allowedActions: typeof awardActions[number][]; history: RewardEvent[] }
const award = rec<Award>({ id: guid, reviewId: guid, programId: guid, recipientId: guid, catalogRevisionId: guid, catalogCode: (v): v is string => typeof v === 'string' && v.length <= 64,
  kind: one(catalogKinds), quantity: int, unitValue: num, totalValue: num, currency: text, state: one(awardStates), deliveryState: one(deliveryStates), proofRef: nul(text), receivedAt: nul(time),
  financialRefund: one(['NOT_HANDLED_HERE'] as const), version: int, allowedActions: acts(awardActions), history: events })
export type Appeal = { id: string; reviewId: string; nominationId: string; filedBy: string; reason: string; late: boolean; lateReason: string | null; filedAt: string; reviewerId: string | null
  state: typeof appealStates[number]; outcome: typeof appealOutcomes[number] | null; decisionReason: string | null; decidedAt: string | null; version: number; allowedActions: typeof appealActions[number][] }
const appeal = rec<Appeal>({ id: guid, reviewId: guid, nominationId: guid, filedBy: guid, reason: text, late: bool, lateReason: nul(text), filedAt: time, reviewerId: nul(guid),
  state: one(appealStates), outcome: nul(one(appealOutcomes)), decisionReason: nul(text), decidedAt: nul(time), version: int, allowedActions: acts(appealActions) })
export type Person = { id: string; roles: string[] }

export type RewardWorkspace = { schemaVersion: 'reward-incentive.v1'; asOf: string; capabilities: RewardCapabilities; programs: Program[]; rubrics: Definition[]; catalog: Definition[]
  nominations: Nomination[]; ledger: LedgerEntry[]; ownBalance: number | null; awards: Award[]; appeals: Appeal[]; people: Person[]; disabled: typeof disabledFeatures[number][]
  usePolicy: 'NOT_FOR_EMPLOYMENT_DECISIONS'; truncated: boolean }
const workspace = rec<RewardWorkspace>({ schemaVersion: one(['reward-incentive.v1'] as const), asOf: time, capabilities, programs: arr(program, 200), rubrics: arr(definition, 200),
  catalog: arr(definition, 200), nominations: arr(nomination, 200), ledger: arr(ledgerEntry, 200), ownBalance: nul(num), awards: arr(award, 200), appeals: arr(appeal, 200),
  people: arr(rec<Person>({ id: guid, roles: arr(text, 64) }), 2000), disabled: arr(one(disabledFeatures), 16), usePolicy: one(['NOT_FOR_EMPLOYMENT_DECISIONS'] as const), truncated: bool })

// A decided approval has a total; an approval never exists without verified evidence; a credit is positive, a reversal negative and linked.
const valid = (x: RewardWorkspace) =>
  x.nominations.every(n => !n.review || (n.review.state === 'OPEN') === (n.review.decision === null) && (n.review.decision !== 'APPROVE' || n.review.evidenceState === 'VERIFIED')) &&
  x.ledger.every(e => e.entryType === 'CREDIT' ? e.signedPoints > 0 && e.originalEntryId === null : e.entryType !== 'REVERSAL' || e.signedPoints < 0 && e.originalEntryId !== null) &&
  x.awards.every(a => a.state !== 'DELIVERED' || a.proofRef !== null)

export const rewardApi = {
  workspace: async (signal: AbortSignal) => decodeHr(workspace, await request<unknown>('reward-incentive', signal), valid),
}
