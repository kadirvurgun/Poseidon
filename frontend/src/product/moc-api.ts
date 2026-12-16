import { ApiError, request } from './api'
import { isVesselStatus, type VesselStatus } from './directory-contract'
import { answersMatch, ruleAnswers, ruleRef, type RuleAnswer, type RuleRef } from './company-rule-api'
import { timestamp } from './date-validation'
import { isGuid } from './identifiers'

// 50.01 Rev3 §14-15 management of change. Closed wire decoding: an approval without its three independent reviews and
// a separate approval, or a use that does not fit the state, is rejected instead of being rendered.
export const mocStates = ['DRAFT', 'IN_REVIEW', 'RETURNED', 'REJECTED', 'APPROVED', 'CANCELLED', 'IMPLEMENTING', 'VERIFYING', 'VERIFIED', 'CLOSED', 'ROLLBACK_PENDING', 'ROLLBACK_AUTHORIZED', 'ROLLBACK_REPORTED', 'ROLLED_BACK'] as const
const openStates: readonly string[] = ['DRAFT', 'IN_REVIEW', 'RETURNED', 'REJECTED', 'CANCELLED']
export const mocActions = ['APPLY', 'FACT', 'SUBMIT_VERIFICATION', 'ROLLBACK_REQUEST', 'ROLLBACK_RECORD', 'ROLLBACK_WITHDRAW', 'VERIFY_PASS', 'VERIFY_FAIL', 'VERIFY_INCONCLUSIVE', 'ROLLBACK_PASS', 'ROLLBACK_FAIL', 'ROLLBACK_INCONCLUSIVE',
  'CLOSE', 'ROLLBACK_APPROVE', 'ROLLBACK_REJECT'] as const
export type MocAction = typeof mocActions[number]
export const mocTypes = ['EQUIPMENT', 'PROCEDURE', 'REGULATION', 'SOFTWARE', 'CREW_ORGANIZATION'] as const
export const mocReviewTypes = ['TECHNICAL', 'SAFETY', 'OPERATIONS'] as const
export type MocState = typeof mocStates[number]
export type MocReviewType = typeof mocReviewTypes[number]
export type MocUse = 'NOT_APPROVED' | 'REVIEW_REQUIRED' | 'APPROVED_NOT_APPLIED' | 'APPLIED_NOT_VERIFIED' | 'VERIFIED' | 'ROLLED_BACK'
export type MocContent = { type: string | null; title: string | null; description: string | null; justification: string | null; ownerRole: string | null; vesselIds: string[]; affectedResources: string[]; changeSources: string[]
  windowFrom: string | null; windowTo: string | null; temporary: boolean | null; expiryAt: string | null; baselineRefs: string[]; targetRefs: string[]; riskAssessmentId: string | null; rollbackPlan: string | null
  verificationCriteria: string[]; communicationPlan: string | null; trainingRequirements: string[] }
export type MocVessel = { id: string; code: string; name: string }
export type MocRisk = { id: string; assessmentNo: string; title: string | null; state: string; pinnedRevision: number | null; approvedRevision: number | null; currency: 'NOT_PINNED' | 'CURRENT' | 'STALE' }
export type MocDecision = { id: string; submittedRevision: number; reviewType: MocReviewType | 'APPROVAL'; decision: 'APPROVE' | 'RETURN' | 'REJECT'; reason: string; actorId: string; decidedAt: string; current: boolean }
export type MocRevision = { revision: number; state: MocState; reasonCode: string; reason: string | null; savedAt: string }
export type MocImpact = { id: string; purpose: 'CHANGE' | 'ROLLBACK'; rule: RuleRef; answers: RuleAnswer[]; state: 'COMPLETE' | 'INCOMPLETE'; actorId: string; recordedAt: string }
export type MocStepDetail = { planRef: string | null; observedAt: string | null; targets: string[]; deviations: string | null; evidenceRefs: string[]; criteria: RuleAnswer[]; communication: string | null; trainingDone: string[]; temporaryResolution: string | null }
export type MocStep = { revision: number; action: MocAction; detail: MocStepDetail; reason: string; actorId: string; recordedAt: string }
export type Moc = { id: string; vesselId: string; mocNo: string; revision: number; version: number; state: MocState; content: MocContent; hash: string; vessels: MocVessel[]; scopeState: 'COMPLETE' | 'SCOPE_INCOMPLETE'
  risk: MocRisk | null; missing: string[]; pendingReviews: MocReviewType[]; impactState: 'UNKNOWN' | 'COMPLETE'; currentUse: MocUse; decisions: MocDecision[]; revisions: MocRevision[]; reviewTypes: MocReviewType[]
  canEdit: boolean; canSubmit: boolean; canReview: boolean; canApprove: boolean; canCancel: boolean; canRevise: boolean; provenance: string; savedAt: string; sourceVersion: string
  method: RuleRef | null; impact: MocImpact | null; rollbackImpact: MocImpact | null; canAssessImpact: boolean; steps: MocStep[]; stepActions: MocAction[] }
export type MocListItem = { id: string; vesselId: string; mocNo: string; title: string | null; type: string | null; state: MocState; temporary: boolean | null; expiryAt: string | null; currentUse: MocUse; savedAt: string
  vesselCode: string; vesselName: string; canEdit: boolean; canCancel: boolean }
// OP-01: fleet names the reader's vessels and whether a change may be opened there; coverage says when that list was cut.
export type MocFleetVessel = { id: string; code: string; name: string; kind: string; canWrite: boolean; status: VesselStatus }
export type MocPage = { items: MocListItem[]; offset: number; limit: number; hasMore: boolean; canWrite: boolean; types: string[]; approvedRisks: MocRisk[]; vessels: MocVessel[]
  fleet: MocFleetVessel[]; coverage: string[] }

const object = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const exact = (v: unknown, keys: readonly string[]): v is Record<string, unknown> => object(v) && Object.keys(v).length === keys.length && keys.every(k => Object.hasOwn(v, k))
const one = (v: unknown, set: readonly string[]) => typeof v === 'string' && set.includes(v)
const filled = (v: unknown): v is string => typeof v === 'string' && v.length > 0
const text = (v: unknown) => v === null || filled(v)
const flag = (v: unknown) => typeof v === 'boolean'
const instant = (v: unknown) => v === null || timestamp(v)
const whole = (v: unknown, min = 1) => typeof v === 'number' && Number.isSafeInteger(v) && v >= min
const list = (v: unknown, valid: (item: unknown) => boolean): v is unknown[] => Array.isArray(v) && v.every(item => valid(item))
const validUse = (state: unknown, use: unknown) => openStates.includes(state as string) ? use === 'NOT_APPROVED' : use === 'REVIEW_REQUIRED' && state !== 'ROLLED_BACK' || use === (state === 'APPROVED' ? 'APPROVED_NOT_APPLIED' :
  state === 'IMPLEMENTING' || state === 'VERIFYING' ? 'APPLIED_NOT_VERIFIED' : state === 'VERIFIED' || state === 'CLOSED' ? 'VERIFIED' : state === 'ROLLED_BACK' ? 'ROLLED_BACK' : 'REVIEW_REQUIRED')
const vessel = (v: unknown) => exact(v, ['id', 'code', 'name']) && isGuid(v.id) && filled(v.code) && filled(v.name)
const risk = (r: unknown) => exact(r, ['id', 'assessmentNo', 'title', 'state', 'pinnedRevision', 'approvedRevision', 'currency']) && isGuid(r.id) && filled(r.assessmentNo) && (r.title === null || typeof r.title === 'string') && filled(r.state) &&
  (r.pinnedRevision === null || whole(r.pinnedRevision)) && (r.approvedRevision === null || whole(r.approvedRevision)) && one(r.currency, ['NOT_PINNED', 'CURRENT', 'STALE'])
const content = (c: unknown) => exact(c, ['type', 'title', 'description', 'justification', 'ownerRole', 'vesselIds', 'affectedResources', 'changeSources', 'windowFrom', 'windowTo', 'temporary', 'expiryAt', 'baselineRefs', 'targetRefs',
  'riskAssessmentId', 'rollbackPlan', 'verificationCriteria', 'communicationPlan', 'trainingRequirements']) && (c.type === null || one(c.type, mocTypes)) && [c.title, c.description, c.justification, c.ownerRole, c.rollbackPlan, c.communicationPlan].every(text) &&
  list(c.vesselIds, v => isGuid(v)) && [c.affectedResources, c.changeSources, c.baselineRefs, c.targetRefs, c.verificationCriteria, c.trainingRequirements].every(l => list(l, filled)) && [c.windowFrom, c.windowTo, c.expiryAt].every(instant) &&
  (c.temporary === null || flag(c.temporary)) && (c.riskAssessmentId === null || isGuid(c.riskAssessmentId))
const impact = (purpose: string) => (v: unknown) => v === null || exact(v, ['id', 'purpose', 'rule', 'answers', 'state', 'actorId', 'recordedAt']) && isGuid(v.id) && v.purpose === purpose && ruleRef(v.rule) && ruleAnswers(v.answers) && answersMatch(v.rule, v.answers) &&
  one(v.state, ['COMPLETE', 'INCOMPLETE']) && isGuid(v.actorId) && timestamp(v.recordedAt)
const detail = (d: unknown) => exact(d, ['planRef', 'observedAt', 'targets', 'deviations', 'evidenceRefs', 'criteria', 'communication', 'trainingDone', 'temporaryResolution']) && [d.planRef, d.deviations, d.communication, d.temporaryResolution].every(text) &&
  instant(d.observedAt) && [d.targets, d.evidenceRefs, d.trainingDone].every(l => list(l, filled)) && ruleAnswers(d.criteria)
function invalid(): never { throw new ApiError(502, 'invalid_moc_contract') }

export function decodeMoc(v: unknown, lead: string, id?: string): Moc {
  if (!exact(v, ['id', 'vesselId', 'mocNo', 'revision', 'version', 'state', 'content', 'hash', 'vessels', 'scopeState', 'risk', 'missing', 'pendingReviews', 'impactState', 'currentUse', 'decisions', 'revisions', 'reviewTypes', 'canEdit', 'canSubmit',
    'canReview', 'canApprove', 'canCancel', 'canRevise', 'provenance', 'savedAt', 'sourceVersion', 'method', 'impact', 'rollbackImpact', 'canAssessImpact', 'steps', 'stepActions']) || !isGuid(v.id) || id !== undefined && v.id !== id || v.vesselId !== lead || !filled(v.mocNo) || !whole(v.revision) || !whole(v.version) ||
    !one(v.state, mocStates) || !content(v.content) || typeof v.hash !== 'string' || !/^[A-Fa-f0-9]{64}$/.test(v.hash) || !list(v.vessels, vessel) || !one(v.scopeState, ['COMPLETE', 'SCOPE_INCOMPLETE']) || v.risk !== null && !risk(v.risk) ||
    !list(v.missing, filled) || !list(v.pendingReviews, t => one(t, mocReviewTypes)) || !one(v.impactState, ['UNKNOWN', 'COMPLETE']) || !validUse(v.state, v.currentUse) || !list(v.reviewTypes, t => one(t, mocReviewTypes)) ||
    !list(v.decisions, d => exact(d, ['id', 'submittedRevision', 'reviewType', 'decision', 'reason', 'actorId', 'decidedAt', 'current']) && isGuid(d.id) && whole(d.submittedRevision) && one(d.reviewType, [...mocReviewTypes, 'APPROVAL']) &&
      one(d.decision, ['APPROVE', 'RETURN', 'REJECT']) && filled(d.reason) && isGuid(d.actorId) && timestamp(d.decidedAt) && flag(d.current)) ||
    !list(v.revisions, r => exact(r, ['revision', 'state', 'reasonCode', 'reason', 'savedAt']) && whole(r.revision) && one(r.state, mocStates) && filled(r.reasonCode) && text(r.reason) && timestamp(r.savedAt)) ||
    ![v.canEdit, v.canSubmit, v.canReview, v.canApprove, v.canCancel, v.canRevise, v.canAssessImpact].every(flag) || !filled(v.provenance) || !timestamp(v.savedAt) || !filled(v.sourceVersion) ||
    v.method !== null && !ruleRef(v.method) || !impact('CHANGE')(v.impact) || !impact('ROLLBACK')(v.rollbackImpact) || !list(v.stepActions, a => one(a, mocActions)) ||
    !list(v.steps, s => exact(s, ['revision', 'action', 'detail', 'reason', 'actorId', 'recordedAt']) && whole(s.revision) && one(s.action, mocActions) && detail(s.detail) && filled(s.reason) && isGuid(s.actorId) && timestamp(s.recordedAt))) invalid()
  const moc = v as unknown as Moc, given = moc.decisions.filter(d => d.current && d.decision === 'APPROVE'), reviewed = given.filter(d => d.reviewType !== 'APPROVAL')
  // An approved change, and everything that happens after the approval, always shows three different reviewers and one further approval.
  if (!openStates.includes(moc.state) && (!mocReviewTypes.every(t => reviewed.some(d => d.reviewType === t)) || reviewed.length === given.length || new Set(reviewed.map(d => d.actorId)).size < mocReviewTypes.length)) invalid()
  if ((moc.canEdit || moc.canSubmit) && !['DRAFT', 'RETURNED'].includes(moc.state) || (moc.canReview || moc.canApprove) && moc.state !== 'IN_REVIEW' || moc.canReview !== (moc.reviewTypes.length > 0)) invalid()
  if (moc.stepActions.length > 0 && openStates.includes(moc.state) || moc.canAssessImpact && (!moc.method || !['DRAFT', 'RETURNED', 'ROLLBACK_PENDING'].includes(moc.state))) invalid()
  // 50.01 Rev3 §14-15: an unknown impact keeps submission and approval closed. It is complete only with a complete assessment of a person.
  if (moc.impactState === 'COMPLETE' && moc.impact?.state !== 'COMPLETE') invalid()
  if (moc.impactState !== 'COMPLETE' && (moc.canSubmit || moc.canApprove)) invalid()
  return moc
}
export function decodeMocPage(v: unknown): MocPage {
  if (!exact(v, ['items', 'offset', 'limit', 'hasMore', 'canWrite', 'types', 'approvedRisks', 'vessels', 'fleet', 'coverage']) || !whole(v.offset, 0) || !whole(v.limit) || !flag(v.hasMore) || !flag(v.canWrite) || !list(v.types, t => one(t, mocTypes)) ||
    !list(v.approvedRisks, risk) || !list(v.vessels, vessel) || !list(v.coverage, filled) ||
    !list(v.fleet, f => exact(f, ['id', 'code', 'name', 'kind', 'canWrite', 'status']) && isVesselStatus(f.status) && isGuid(f.id) && filled(f.code) && filled(f.name) && filled(f.kind) && flag(f.canWrite)) ||
    !list(v.items, i => exact(i, ['id', 'vesselId', 'mocNo', 'title', 'type', 'state', 'temporary', 'expiryAt', 'currentUse', 'savedAt', 'vesselCode', 'vesselName', 'canEdit', 'canCancel']) && flag(i.canEdit) && flag(i.canCancel) && isGuid(i.id) && isGuid(i.vesselId) &&
      filled(i.vesselCode) && filled(i.vesselName) && filled(i.mocNo) && text(i.title) &&
      (i.type === null || one(i.type, mocTypes)) && one(i.state, mocStates) && (i.temporary === null || flag(i.temporary)) && instant(i.expiryAt) && validUse(i.state, i.currentUse) && timestamp(i.savedAt))) invalid()
  return v as unknown as MocPage
}

export const mocPath = (lead: string, suffix = '') => { if (!isGuid(lead)) throw new ApiError(400, 'invalid_context'); return `hse/mocs${suffix}?vesselId=${lead}` }
export const mocApi = {
  listAll: async (offset: number, signal: AbortSignal) => decodeMocPage(await request<unknown>(`hse/mocs?offset=${Math.max(0, Math.trunc(offset))}`, signal)),
  list: async (lead: string, offset: number, signal: AbortSignal) => decodeMocPage(await request<unknown>(`${mocPath(lead)}&offset=${Math.max(0, Math.trunc(offset))}`, signal)),
  read: async (lead: string, id: string, signal: AbortSignal) => decodeMoc(await request<unknown>(mocPath(lead, '/' + id), signal), lead, id),
}
export const emptyStep = (): MocStepDetail => ({ planRef: null, observedAt: null, targets: [], deviations: null, evidenceRefs: [], criteria: [], communication: null, trainingDone: [], temporaryResolution: null })
// Nothing is preset: type, duration and risk link stay unanswered until a person answers them.
export const emptyMoc = (lead: string): MocContent => ({ type: null, title: null, description: null, justification: null, ownerRole: null, vesselIds: [lead], affectedResources: [], changeSources: [], windowFrom: null, windowTo: null,
  temporary: null, expiryAt: null, baselineRefs: [], targetRefs: [], riskAssessmentId: null, rollbackPlan: null, verificationCriteria: [], communicationPlan: null, trainingRequirements: [] })
