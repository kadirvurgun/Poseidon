import { ApiError, request } from './api'
import { calendar, timestamp } from './date-validation'
import { isGuid } from './identifiers'
import type { OperationVessel } from './OperationGrid'
import { fleetVessel } from './operation-records-api'

// Strict client contract for the read-only 13.05 "Emniyet, Risk ve Acil Durum" projections under /api/v1/hse.
// An unexpected shape is an error, never a partly rendered list: a missing row here would look like a safe ship.
export type SourceState = 'AVAILABLE' | 'UNKNOWN' | 'ACCESS_REQUIRED'
export const workOwners = ['SAFETY_EVENT', 'SAFETY_ACTION', 'RISK_ASSESSMENT', 'CHANGE', 'DEFECT'] as const
export type WorkOwner = typeof workOwners[number]
export const workSteps = ['COMPLETE_REPORT', 'TRIAGE', 'CLOSE_EVENT', 'TRACK_ACTIONS', 'REVIEW_INVESTIGATION', 'INVESTIGATE', 'COMPLETE_ACTION', 'VERIFY_ACTION', 'ADD_FOLLOW_UP', 'REVIEW_EFFECTIVENESS',
  'RESOLVE_DISPUTE', 'ACKNOWLEDGE_RISK', 'REVIEW_RISK', 'PREPARE_RISK', 'PREPARE_CHANGE', 'REVIEW_CHANGE', 'APPROVE_CHANGE', 'AWAIT_IMPACT', 'IMPLEMENT_CHANGE', 'VERIFY_CHANGE', 'CLOSE_CHANGE', 'DECIDE_ROLLBACK', 'CONTINUE_DEFECT'] as const
export type WorkStep = typeof workSteps[number]
export type WorkRow = { owner: WorkOwner; key: string; id: string; vesselId: string; reference: string | null; title: string | null; state: string; severity: string | null; dueDate: string | null; overdue: boolean
  nextAction: WorkStep; mine: boolean; recordedAt: string; ownerRoles: string[]; verifierRoles: string[]; requirement: string | null; hasEvidence: boolean | null }
export type WorkSource = { owner: WorkOwner | 'DEPARTURE_DECISION'; state: SourceState; reason: string | null }
export type MasterDecision = { id: string; decision: 'RELEASE' | 'HOLD' | 'DENY'; assessedState: string; windowFrom: string; windowTo: string; recordedAt: string }
export type SafetyWork = { vesselId: string; vesselCode: string; vesselName: string; asOf: string; sources: WorkSource[]; items: WorkRow[]; masterDuty: 'CONFIRMED' | 'UNCONFIRMED'; masterDecisions: MasterDecision[]
  notRecorded: string[] }

export type Observation = { eventId: string; eventNo: string; name: string; function: string; performance: string; approvedAt: string }
export type BarrierRow = { reference: string; condition: 'UNKNOWN'; assessments: { id: string; assessmentNo: string; title: string | null; state: string }[]
  controls: { description: string; kind: string; owner: string | null; required: boolean }[]; observations: Observation[] }
export type EffectivenessRow = { owner: 'SAFETY_ACTION' | 'DEFECT'; key: string; id: string; reference: string | null; title: string | null; state: string
  effectiveness: 'PENDING' | 'EFFECTIVE' | 'NOT_EFFECTIVE' | 'INCONCLUSIVE' | 'UNKNOWN'; reviewedAt: string | null; followedUp: boolean }
export type SafetyControls = { vesselId: string; asOf: string; riskState: SourceState; eventState: SourceState; defectState: SourceState; barriers: BarrierRow[]; unlinked: Observation[]
  effectiveness: EffectivenessRow[]; notRecorded: string[] }

// UX-SAFETY-GRID: the same rows for every vessel of the reader (or for one of them). A source that could not be read whole is UNKNOWN.
export type SafetyWorkFleet = { asOf: string; sources: WorkSource[]; items: WorkRow[]; fleet: OperationVessel[]; coverage: string[] }
export type OnVessel<T> = T & { vesselId: string; vesselCode: string; vesselName: string }
export type SafetyControlsFleet = { asOf: string; riskState: SourceState; eventState: SourceState; defectState: SourceState; barriers: OnVessel<{ barrier: BarrierRow }>[]; unlinked: OnVessel<{ observation: Observation }>[]
  effectiveness: OnVessel<{ record: EffectivenessRow }>[]; notRecorded: string[]; fleet: OperationVessel[]; coverage: string[] }

export type FleetEvent = { vesselId: string; vesselCode: string; vesselName: string; eventId: string; eventNo: string; category: string | null; summary: string | null; operationContext: string | null; state: string
  severity: string | null; submittedAt: string; closedAt: string | null; investigationApproved: boolean; causes: { statement: string; verification: string }[]; uncertainties: string[]
  barriers: { name: string; performance: string; reference: string | null }[]
  actions: { id: string; title: string; kind: string; state: string; effectiveness: string; dueDate: string; overdue: boolean; ownerRoles: string[]; verifierRoles: string[]; verifiedAt: string | null; reviewedAt: string | null; review: string | null }[]
  occurredAt: string | null; occurredOn: string | null; immediateAction: string | null; hasEvidence: boolean; requirement: string | null; fleetChange: string | null; notes: string | null }
export type FleetSafety = { state: 'AVAILABLE' | 'UNKNOWN'; reason: string | null; periodFrom: string; periodTo: string; asOf: string; items: FleetEvent[]; metricState: 'PRIVACY_POLICY_UNCONFIGURED'; notRecorded: string[] }

export type ControlStatusRow = { vesselId: string; vesselCode: string; vesselName: string; controlId: string; revision: number; title: string | null; definitionState: string; critical: boolean | null; ownerAssigned: boolean
  frequency: string | null; evidencePolicy: string | null; verificationPolicy: string | null; verificationState: 'VERIFIED' | 'REVIEW_REQUIRED' | 'UNVERIFIED'; timeState: string; effectiveness: 'UNKNOWN'
  requirements: { instrument: string | null; clause: string | null; edition: string | null; effectiveDate: string | null; authority: string | null; sourceTitle: string | null }[]; missing: string[]; recordedAt: string
  ownerRoles: string[]; verifierRoles: string[]; lastVerifiedAt: string | null }
export type ControlStatus = { vesselId: string | null; asOf: string; items: ControlStatusRow[]; offset: number; limit: number; hasMore: boolean; notRecorded: string[] }

export type Contribution = { kind: 'REPORT' | 'ACTION_COMPLETED' | 'RISK_ACKNOWLEDGED'; vesselId: string; vesselCode: string; id: string; reference: string; title: string | null; state: string; recordedAt: string }
export type SafetyImpact = { periodFrom: string; periodTo: string; asOf: string; eventState: SourceState; riskState: SourceState; items: Contribution[]; notRecorded: string[] }

const object = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const exact = (v: unknown, keys: readonly string[]): v is Record<string, unknown> => object(v) && Object.keys(v).length === keys.length && keys.every(k => Object.hasOwn(v, k))
const one = (v: unknown, set: readonly string[]) => typeof v === 'string' && set.includes(v)
const filled = (v: unknown): v is string => typeof v === 'string' && v.length > 0
const text = (v: unknown) => v === null || typeof v === 'string'
const flag = (v: unknown) => typeof v === 'boolean'
const day = (v: unknown) => typeof v === 'string' && calendar(v)
const code = (v: unknown) => typeof v === 'string' && /^[A-Z][A-Z0-9_]{0,79}$/.test(v)
const whole = (v: unknown, min: number) => typeof v === 'number' && Number.isSafeInteger(v) && v >= min
const list = (v: unknown, valid: (item: unknown) => boolean): v is unknown[] => Array.isArray(v) && v.every(valid)
// People arrive as role codes only.
const roles = (v: unknown) => list(v, r => typeof r === 'string' && /^[a-z0-9][a-z0-9-]{0,79}$/.test(r))
const moment = (v: unknown) => v === null || timestamp(v)
const sources = ['AVAILABLE', 'UNKNOWN', 'ACCESS_REQUIRED']
function fail(): never { throw new ApiError(502, 'invalid_safety_contract') }

const workRow = (r: unknown) => exact(r, ['owner', 'key', 'id', 'vesselId', 'reference', 'title', 'state', 'severity', 'dueDate', 'overdue', 'nextAction', 'mine', 'recordedAt', 'ownerRoles', 'verifierRoles', 'requirement', 'hasEvidence']) && roles(r.ownerRoles) && roles(r.verifierRoles) && text(r.requirement) && (r.hasEvidence === null || flag(r.hasEvidence)) && one(r.owner, workOwners) && isGuid(r.key) && isGuid(r.id) && isGuid(r.vesselId) &&
      text(r.reference) && text(r.title) && filled(r.state) && text(r.severity) && (r.dueDate === null || day(r.dueDate)) && flag(r.overdue) && one(r.nextAction, workSteps) && flag(r.mine) && !(r.mine && r.nextAction === 'AWAIT_IMPACT') && timestamp(r.recordedAt)
const named = (v: Record<string, unknown>) => isGuid(v.vesselId) && filled(v.vesselCode) && filled(v.vesselName)
export function decodeSafetyWork(v: unknown, vessel: string): SafetyWork {
  if (!exact(v, ['vesselId', 'vesselCode', 'vesselName', 'asOf', 'sources', 'items', 'masterDuty', 'masterDecisions', 'notRecorded']) || v.vesselId !== vessel || !filled(v.vesselCode) || !filled(v.vesselName) ||
    !timestamp(v.asOf) || !one(v.masterDuty, ['CONFIRMED', 'UNCONFIRMED']) || !list(v.notRecorded, code) ||
    !list(v.sources, s => exact(s, ['owner', 'state', 'reason']) && one(s.owner, [...workOwners, 'DEPARTURE_DECISION']) && one(s.state, sources) && text(s.reason)) ||
    !list(v.items, r => workRow(r) && ((r as WorkRow).owner === 'CHANGE' || (r as WorkRow).vesselId === vessel)) ||
    !list(v.masterDecisions, d => exact(d, ['id', 'decision', 'assessedState', 'windowFrom', 'windowTo', 'recordedAt']) && isGuid(d.id) && one(d.decision, ['RELEASE', 'HOLD', 'DENY']) && filled(d.assessedState) &&
      day(d.windowFrom) && day(d.windowTo) && timestamp(d.recordedAt))) fail()
  const work = v as unknown as SafetyWork, state = new Map(work.sources.map(s => [s.owner, s.state]))
  // Every source is named once, and rows or decisions never arrive from a source that was not read.
  if (state.size !== work.sources.length || state.size !== workOwners.length + 1 || work.items.some(r => state.get(r.owner) !== 'AVAILABLE') ||
    work.masterDecisions.length > 0 && state.get('DEPARTURE_DECISION') !== 'AVAILABLE' || new Set(work.items.map(r => r.owner + r.key)).size !== work.items.length) fail()
  return work
}

export function decodeSafetyWorkFleet(v: unknown, only: string | null): SafetyWorkFleet {
  if (!exact(v, ['asOf', 'sources', 'items', 'fleet', 'coverage']) || !timestamp(v.asOf) || !list(v.fleet, fleetVessel) || !list(v.coverage, filled) || !list(v.items, workRow) ||
    !list(v.sources, s => exact(s, ['owner', 'state', 'reason']) && one(s.owner, workOwners) && one(s.state, sources) && text(s.reason))) fail()
  const work = v as unknown as SafetyWorkFleet, state = new Map(work.sources.map(s => [s.owner, s.state])), vessels = new Set(work.fleet.map(x => x.id))
  if (state.size !== work.sources.length || state.size !== workOwners.length || work.items.some(r => state.get(r.owner) !== 'AVAILABLE' || !vessels.has(r.vesselId)) ||
    only !== null && work.items.some(r => r.vesselId !== only && r.owner !== 'CHANGE') || new Set(work.items.map(r => r.owner + r.key)).size !== work.items.length) fail()
  return work
}

const observation = (o: unknown) => exact(o, ['eventId', 'eventNo', 'name', 'function', 'performance', 'approvedAt']) && isGuid(o.eventId) && filled(o.eventNo) && filled(o.name) && filled(o.function) && filled(o.performance) && timestamp(o.approvedAt)
// No barrier assurance record exists: a claimed condition is a contract violation.
const barrier = (b: unknown) => exact(b, ['reference', 'condition', 'assessments', 'controls', 'observations']) && filled(b.reference) && b.condition === 'UNKNOWN' && list(b.observations, observation) &&
      list(b.assessments, a => exact(a, ['id', 'assessmentNo', 'title', 'state']) && isGuid(a.id) && filled(a.assessmentNo) && text(a.title) && filled(a.state)) &&
      list(b.controls, c => exact(c, ['description', 'kind', 'owner', 'required']) && typeof c.description === 'string' && filled(c.kind) && text(c.owner) && flag(c.required))
const effectiveness = (e: unknown) => exact(e, ['owner', 'key', 'id', 'reference', 'title', 'state', 'effectiveness', 'reviewedAt', 'followedUp']) && one(e.owner, ['SAFETY_ACTION', 'DEFECT']) && isGuid(e.key) && isGuid(e.id) &&
      text(e.reference) && text(e.title) && filled(e.state) && one(e.effectiveness, ['PENDING', 'EFFECTIVE', 'NOT_EFFECTIVE', 'INCONCLUSIVE', 'UNKNOWN']) && (e.reviewedAt === null || timestamp(e.reviewedAt)) && flag(e.followedUp) &&
      // "Effective" is always a dated human review.
      (e.effectiveness !== 'EFFECTIVE' || e.reviewedAt !== null)
export function decodeSafetyControls(v: unknown, vessel: string): SafetyControls {
  if (!exact(v, ['vesselId', 'asOf', 'riskState', 'eventState', 'defectState', 'barriers', 'unlinked', 'effectiveness', 'notRecorded']) || v.vesselId !== vessel || !timestamp(v.asOf) ||
    ![v.riskState, v.eventState, v.defectState].every(s => one(s, sources)) || !list(v.notRecorded, code) || !list(v.unlinked, observation) ||
    !list(v.barriers, barrier) ||
    !list(v.effectiveness, effectiveness)) fail()
  return v as unknown as SafetyControls
}

export function decodeSafetyControlsFleet(v: unknown, only: string | null): SafetyControlsFleet {
  const at = (key: string, valid: (x: unknown) => boolean) => (r: unknown) => exact(r, ['vesselId', 'vesselCode', 'vesselName', key]) && named(r) && (only === null || r.vesselId === only) && valid(r[key])
  if (!exact(v, ['asOf', 'riskState', 'eventState', 'defectState', 'barriers', 'unlinked', 'effectiveness', 'notRecorded', 'fleet', 'coverage']) || !timestamp(v.asOf) || ![v.riskState, v.eventState, v.defectState].every(s => one(s, sources)) ||
    !list(v.notRecorded, code) || !list(v.fleet, fleetVessel) || !list(v.coverage, filled) || !list(v.barriers, at('barrier', barrier)) || !list(v.unlinked, at('observation', observation)) || !list(v.effectiveness, at('record', effectiveness))) fail()
  return v as unknown as SafetyControlsFleet
}

export function decodeFleetSafety(v: unknown): FleetSafety {
  if (!exact(v, ['state', 'reason', 'periodFrom', 'periodTo', 'asOf', 'items', 'metricState', 'notRecorded']) || !one(v.state, ['AVAILABLE', 'UNKNOWN']) || !text(v.reason) || !timestamp(v.periodFrom) || !timestamp(v.periodTo) ||
    !timestamp(v.asOf) || v.metricState !== 'PRIVACY_POLICY_UNCONFIGURED' || !list(v.notRecorded, code) ||
    !list(v.items, e => exact(e, ['vesselId', 'vesselCode', 'vesselName', 'eventId', 'eventNo', 'category', 'summary', 'operationContext', 'state', 'severity', 'submittedAt', 'closedAt', 'investigationApproved', 'causes', 'uncertainties',
      'barriers', 'actions', 'occurredAt', 'occurredOn', 'immediateAction', 'hasEvidence', 'requirement', 'fleetChange', 'notes']) && moment(e.occurredAt) && (e.occurredOn === null || day(e.occurredOn)) && text(e.immediateAction) && flag(e.hasEvidence) && text(e.requirement) && text(e.fleetChange) && text(e.notes) && isGuid(e.vesselId) && filled(e.vesselCode) && filled(e.vesselName) && isGuid(e.eventId) && filled(e.eventNo) && text(e.category) && text(e.summary) && text(e.operationContext) && filled(e.state) &&
      text(e.severity) && timestamp(e.submittedAt) && (e.closedAt === null || timestamp(e.closedAt)) && flag(e.investigationApproved) && list(e.uncertainties, filled) &&
      list(e.causes, c => exact(c, ['statement', 'verification']) && filled(c.statement) && filled(c.verification)) &&
      list(e.barriers, b => exact(b, ['name', 'performance', 'reference']) && filled(b.name) && filled(b.performance) && text(b.reference)) &&
      list(e.actions, a => exact(a, ['id', 'title', 'kind', 'state', 'effectiveness', 'dueDate', 'overdue', 'ownerRoles', 'verifierRoles', 'verifiedAt', 'reviewedAt', 'review']) && roles(a.ownerRoles) && roles(a.verifierRoles) && moment(a.verifiedAt) && moment(a.reviewedAt) && text(a.review) && (a.state === 'VERIFIED' || a.verifiedAt === null) && isGuid(a.id) && filled(a.title) && filled(a.kind) && filled(a.state) && filled(a.effectiveness) && day(a.dueDate) && flag(a.overdue)) &&
      (e.investigationApproved === true || [e.causes, e.uncertainties, e.barriers].every(x => (x as unknown[]).length === 0) && e.requirement === null && e.fleetChange === null && e.notes === null))) fail()
  if (v.state === 'UNKNOWN' && v.items.length > 0) fail()
  return v as unknown as FleetSafety
}

export function decodeControlStatus(v: unknown, vessel: string | null): ControlStatus {
  if (!exact(v, ['vesselId', 'asOf', 'items', 'offset', 'limit', 'hasMore', 'notRecorded']) || v.vesselId !== vessel || !timestamp(v.asOf) || !whole(v.offset, 0) || !whole(v.limit, 1) || !flag(v.hasMore) || !list(v.notRecorded, code) ||
    !list(v.items, c => exact(c, ['vesselId', 'vesselCode', 'vesselName', 'controlId', 'revision', 'title', 'definitionState', 'critical', 'ownerAssigned', 'frequency', 'evidencePolicy', 'verificationPolicy', 'verificationState', 'timeState',
      'effectiveness', 'requirements', 'missing', 'recordedAt', 'ownerRoles', 'verifierRoles', 'lastVerifiedAt']) && roles(c.ownerRoles) && roles(c.verifierRoles) && moment(c.lastVerifiedAt) && isGuid(c.vesselId) && (vessel === null || c.vesselId === vessel) && filled(c.vesselCode) && filled(c.vesselName) && isGuid(c.controlId) && whole(c.revision, 1) &&
      text(c.title) && filled(c.definitionState) && (c.critical === null || flag(c.critical)) && flag(c.ownerAssigned) && text(c.frequency) && text(c.evidencePolicy) && text(c.verificationPolicy) &&
      one(c.verificationState, ['VERIFIED', 'REVIEW_REQUIRED', 'UNVERIFIED']) && filled(c.timeState) && c.effectiveness === 'UNKNOWN' && list(c.missing, filled) && timestamp(c.recordedAt) &&
      list(c.requirements, r => exact(r, ['instrument', 'clause', 'edition', 'effectiveDate', 'authority', 'sourceTitle']) && Object.values(r).every(text)))) fail()
  return v as unknown as ControlStatus
}

export function decodeSafetyImpact(v: unknown): SafetyImpact {
  // The closed shape refuses points, ranks and person fields by construction.
  if (!exact(v, ['periodFrom', 'periodTo', 'asOf', 'eventState', 'riskState', 'items', 'notRecorded']) || !timestamp(v.periodFrom) || !timestamp(v.periodTo) || !timestamp(v.asOf) || !one(v.eventState, sources) || !one(v.riskState, sources) ||
    !list(v.notRecorded, code) || !list(v.items, i => exact(i, ['kind', 'vesselId', 'vesselCode', 'id', 'reference', 'title', 'state', 'recordedAt']) && one(i.kind, ['REPORT', 'ACTION_COMPLETED', 'RISK_ACKNOWLEDGED']) &&
      isGuid(i.vesselId) && filled(i.vesselCode) && isGuid(i.id) && filled(i.reference) && text(i.title) && filled(i.state) && timestamp(i.recordedAt))) fail()
  return v as unknown as SafetyImpact
}

const scope = (vessel: string) => { if (!isGuid(vessel)) throw new ApiError(400, 'invalid_context'); return 'vesselId=' + vessel }
const period = (from: string, to: string) => `periodFrom=${encodeURIComponent(`${from}T00:00:00Z`)}&periodTo=${encodeURIComponent(`${to}T00:00:00Z`)}`
export const safetyScreensApi = {
  work: async (vessel: string, signal: AbortSignal) => decodeSafetyWork(await request<unknown>(`hse/safety-work?${scope(vessel)}`, signal), vessel),
  workFleet: async (vessel: string | null, signal: AbortSignal) => decodeSafetyWorkFleet(await request<unknown>(`hse/safety-work/fleet${vessel === null ? '' : '?' + scope(vessel)}`, signal), vessel),
  controlsFleet: async (vessel: string | null, signal: AbortSignal) => decodeSafetyControlsFleet(await request<unknown>(`hse/safety-controls/fleet${vessel === null ? '' : '?' + scope(vessel)}`, signal), vessel),
  controls: async (vessel: string, signal: AbortSignal) => decodeSafetyControls(await request<unknown>(`hse/safety-controls?${scope(vessel)}`, signal), vessel),
  fleet: async (from: string, to: string, signal: AbortSignal) => decodeFleetSafety(await request<unknown>(`hse/fleet-safety?${period(from, to)}`, signal)),
  status: async (vessel: string | null, offset: number, signal: AbortSignal) => decodeControlStatus(await request<unknown>(`hse/control-status?${vessel === null ? '' : scope(vessel) + '&'}offset=${Math.max(0, Math.trunc(offset))}`, signal), vessel),
  impact: async (from: string, to: string, signal: AbortSignal) => decodeSafetyImpact(await request<unknown>(`hse/my-safety-impact?${period(from, to)}`, signal)),
}
