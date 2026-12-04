import { request } from './api'
import { arr, bool, decodeHr, guid, int, nul, one, rec, text, time, type Check, type HrCommand } from './hr-api'
import { member, type Member } from './crew-planning-api'

// SCREENS-VOYAGE client contract. Closed server shapes only: an unknown state or an extra member is a contract failure (502).
// No decoder turns a missing source into a position, a fitness result or a readiness.
const long: Check<string> = (v): v is string => typeof v === 'string' && v.length > 0 && v.length <= 2000
const code: Check<string> = (v): v is string => typeof v === 'string' && /^[A-Z0-9_:-]{1,200}$/.test(v)
const codes = arr(code, 20), fields = arr(text, 20)

export const handoverStates = ['DRAFT', 'OFFERED', 'RETURNED', 'ACCEPTED'] as const
const handoverActions = ['SAVE', 'OFFER', 'ACCEPT', 'RETURN', 'CORRECT'] as const
export const departments = ['DECK', 'ENGINE'] as const
export const navigationStates = ['UNDERWAY', 'AT_ANCHOR', 'MOORED', 'PILOTAGE', 'RESTRICTED', 'OTHER'] as const
export type HandoverContent = { department: typeof departments[number]; watchStart: string | null; watchEnd: string | null; outgoingAssignmentId: string | null; incomingAssignmentId: string | null
  navigationState: typeof navigationStates[number] | null; traffic: string | null; visibility: string | null; machinery: string | null; openOperations: string | null; standingOrders: string | null; notes: string | null }
const handoverContent = rec<HandoverContent>({ department: one(departments), watchStart: nul(time), watchEnd: nul(time), outgoingAssignmentId: nul(guid), incomingAssignmentId: nul(guid),
  navigationState: nul(one(navigationStates)), traffic: nul(long), visibility: nul(long), machinery: nul(long), openOperations: nul(long), standingOrders: nul(long), notes: nul(long) })
export type Handover = { id: string; state: typeof handoverStates[number]; revision: number; acceptedRevision: number | null; version: number; content: HandoverContent; missingFields: string[]; preparedByYou: boolean; savedAt: string }
const handover0 = rec<Handover>({ id: guid, state: one(handoverStates), revision: int, acceptedRevision: nul(int), version: int, content: handoverContent, missingFields: fields, preparedByYou: bool, savedAt: time })
// Only the accepted version itself is shown as accepted.
const handover: Check<Handover> = (v): v is Handover => handover0(v) && (v.state === 'ACCEPTED') === (v.acceptedRevision === v.revision)
export type HandoverStep = { revision: number; state: string; action: string; reason: string | null; standingOrdersAcknowledged: boolean; takenOverAt: string | null; actorId: string; actorIsYou: boolean; savedAt: string; content: HandoverContent }
const handoverStep0 = rec<HandoverStep>({ revision: int, state: one(handoverStates), action: one(handoverActions), reason: nul(text), standingOrdersAcknowledged: bool, takenOverAt: nul(time), actorId: guid, actorIsYou: bool, savedAt: time, content: handoverContent })
const handoverStep: Check<HandoverStep> = (v): v is HandoverStep => handoverStep0(v) && (v.action === 'ACCEPT') === v.standingOrdersAcknowledged
export type HandoverList = { vesselId: string; items: Handover[]; truncated: boolean; crewState: 'AVAILABLE' | 'WITHHELD'; crew: Member[]; canPrepare: boolean; canSign: boolean; canAccept: boolean; departments: string[]; navigationStates: string[]; unprovenSources: string[] }
const handoverList0 = rec<HandoverList>({ vesselId: guid, items: arr(handover, 50), truncated: bool, crewState: one(['AVAILABLE', 'WITHHELD']), crew: arr(member, 500), canPrepare: bool, canSign: bool, canAccept: bool,
  departments: arr(one(departments), 2), navigationStates: arr(one(navigationStates), 6), unprovenSources: codes })
// The outgoing officer signs only what the same account may prepare.
const handoverList: Check<HandoverList> = (v): v is HandoverList => handoverList0(v) && (v.canPrepare || !v.canSign)
export type HandoverView = { handover: Handover; history: HandoverStep[]; historyTruncated: boolean; canPrepare: boolean; canSign: boolean; canAccept: boolean }
const handoverView = rec<HandoverView>({ handover, history: arr(handoverStep, 50), historyTruncated: bool, canPrepare: bool, canSign: bool, canAccept: bool })

export const voyageStates = ['DRAFT', 'PLANNED', 'CANCELLED'] as const
const voyageActions = ['SAVE', 'PLAN', 'REVISE', 'CANCEL', 'DEPARTURE', 'ARRIVAL'] as const
export const phases = ['NOT_OBSERVED', 'UNDERWAY', 'ARRIVED', 'CONFLICT'] as const
export type VoyageContent = { code: string; fromPort: string | null; toPort: string | null; plannedDepartureAt: string | null; plannedArrivalAt: string | null; notes: string | null }
const voyageContent = rec<VoyageContent>({ code: text, fromPort: nul(text), toPort: nul(text), plannedDepartureAt: nul(time), plannedArrivalAt: nul(time), notes: nul(long) })
export type Voyage = { id: string; state: typeof voyageStates[number]; phase: typeof phases[number]; revision: number; version: number; content: VoyageContent; actualDepartureAt: string | null; actualArrivalAt: string | null; missingFields: string[]; savedAt: string }
const voyage0 = rec<Voyage>({ id: guid, state: one(voyageStates), phase: one(phases), revision: int, version: int, content: voyageContent, actualDepartureAt: nul(time), actualArrivalAt: nul(time), missingFields: fields, savedAt: time })
// The phase comes from the recorded times alone; a phase without its time is refused.
const voyage: Check<Voyage> = (v): v is Voyage => voyage0(v) && v.phase === (v.state === 'CANCELLED' && (v.actualDepartureAt ?? v.actualArrivalAt) !== null ? 'CONFLICT'
  : v.actualArrivalAt !== null ? 'ARRIVED' : v.actualDepartureAt !== null ? 'UNDERWAY' : 'NOT_OBSERVED')
export type VoyageStep = { revision: number; state: string; action: string; reason: string | null; actorId: string; actorIsYou: boolean; savedAt: string; content: VoyageContent; actualDepartureAt: string | null; actualArrivalAt: string | null }
const voyageStep = rec<VoyageStep>({ revision: int, state: one(voyageStates), action: one(voyageActions), reason: nul(text), actorId: guid, actorIsYou: bool, savedAt: time, content: voyageContent, actualDepartureAt: nul(time), actualArrivalAt: nul(time) })
export type VoyageList = { vesselId: string; items: Voyage[]; truncated: boolean; canWrite: boolean; livePosition: 'NOT_CONFIGURED'; closureState: 'POLICY_NOT_PUBLISHED' }
const voyageList = rec<VoyageList>({ vesselId: guid, items: arr(voyage, 50), truncated: bool, canWrite: bool, livePosition: one(['NOT_CONFIGURED']), closureState: one(['POLICY_NOT_PUBLISHED']) })
export type VoyageView = { voyage: Voyage; history: VoyageStep[]; historyTruncated: boolean; canWrite: boolean }
const voyageView = rec<VoyageView>({ voyage, history: arr(voyageStep, 50), historyTruncated: bool, canWrite: bool })

export const components = ['crew', 'technical', 'statutory', 'safety', 'emergency', 'duty', 'port', 'pilotage', 'cargo', 'weather', 'checklist'] as const
const results = ['FAIL', 'UNKNOWN', 'CONDITIONAL', 'PASS'] as const
const sources: readonly string[] = ['crew', 'technical', 'statutory', 'safety']
// Without the right to the source the component is named once, and its result, reason and number stay empty.
export type ArrivalItem = { component: typeof components[number]; accessRequired: boolean; result: typeof results[number] | null; reason: string | null; count: number | null }
const item0 = rec<ArrivalItem>({ component: one(components), accessRequired: bool, result: nul(one(results)), reason: nul(code), count: nul(int) })
const item: Check<ArrivalItem> = (v): v is ArrivalItem => item0(v) && (v.accessRequired ? sources.includes(v.component) && v.result === null && v.reason === null && v.count === null : v.result !== null && v.reason !== null && v.count !== null)
export type Assessment = { id: string; voyageId: string; voyageRevision: number; sequence: number; mode: 'CURRENT' | 'FORECAST'; state: 'BLOCKED' | 'REVIEW_REQUIRED'; items: ArrivalItem[]; current: boolean
  actorId: string; actorIsYou: boolean; recordedAt: string }
const assessment0 = rec<Assessment>({ id: guid, voyageId: guid, voyageRevision: int, sequence: int, mode: one(['CURRENT', 'FORECAST']), state: one(['BLOCKED', 'REVIEW_REQUIRED']),
  items: arr(item, 516), current: bool, actorId: guid, actorIsYou: bool, recordedAt: time })
// A known failure always blocks; a blocked state without a visible failure is possible only behind a withheld component. The missing
// arrival checklist is always listed, and the safety component is never positive: confidential reports are not part of it.
const assessment: Check<Assessment> = (v): v is Assessment => {
  if (!assessment0(v)) return false
  const failed = v.items.some(i => i.result === 'FAIL'), withheld = v.items.filter(i => i.accessRequired)
  return (v.state === 'BLOCKED' ? failed || withheld.length > 0 : !failed) && withheld.every(w => v.items.filter(i => i.component === w.component).length === 1) &&
    v.items.some(i => i.component === 'checklist' && i.result === 'UNKNOWN') && v.items.some(i => i.component === 'safety' && (i.accessRequired || i.reason === 'CONFIDENTIAL_REPORTS_NOT_INCLUDED')) &&
    !v.items.some(i => i.component === 'safety' && i.result === 'PASS')
}
export type Decision = { id: string; voyageId: string; assessmentId: string; sequence: number; decision: 'HOLD' | 'DENY'; reason: string; duty: 'Master'; current: boolean; actorId: string; actorIsYou: boolean; recordedAt: string }
const decision = rec<Decision>({ id: guid, voyageId: guid, assessmentId: guid, sequence: int, decision: one(['HOLD', 'DENY']), reason: long, duty: one(['Master']), current: bool, actorId: guid, actorIsYou: bool, recordedAt: time })
export type ArrivalRow = { voyage: Voyage; refusal: 'voyage_not_planned' | 'voyage_already_arrived' | null; assessments: Assessment[]; decisions: Decision[]; decisionSequence: number }
const arrivalRow0 = rec<ArrivalRow>({ voyage, refusal: nul(one(['voyage_not_planned', 'voyage_already_arrived'])), assessments: arr(assessment, 10), decisions: arr(decision, 10), decisionSequence: int })
const arrivalRow: Check<ArrivalRow> = (v): v is ArrivalRow => arrivalRow0(v) && v.assessments.every((a, i) => a.voyageId === v.voyage.id && (!a.current || i === 0 && a.voyageRevision === v.voyage.revision)) &&
  v.decisions.every((d, i) => d.voyageId === v.voyage.id && (!d.current || i === 0 && v.assessments.some(a => a.current && a.id === d.assessmentId)))
export type Arrival = { vesselId: string; voyages: ArrivalRow[]; truncated: boolean; canAssess: boolean; canDecide: boolean; authorities: { id: string; roleId: string; duty: 'Master' }[]; allowedDecisions: ('HOLD' | 'DENY')[]; releaseBlockers: string[] }
const arrival0 = rec<Arrival>({ vesselId: guid, voyages: arr(arrivalRow, 10), truncated: bool, canAssess: bool, canDecide: bool, authorities: arr(rec<Arrival['authorities'][number]>({ id: guid, roleId: guid, duty: one(['Master']) }), 256),
  allowedDecisions: arr(one(['HOLD', 'DENY']), 2), releaseBlockers: codes })
const arrival: Check<Arrival> = (v): v is Arrival => arrival0(v) && v.canDecide === v.authorities.length > 0 && v.releaseBlockers.length > 0

const base = (vessel: string) => `vessels/${encodeURIComponent(vessel)}/`
const read = async <T,>(check: Check<T>, path: string, signal: AbortSignal, valid?: (x: T) => boolean) => decodeHr(check, await request<unknown>(path, signal), valid)
// An answer for another vessel or record is a contract failure, never shown under the requested one.
const same = (vessel: string) => (v: { vesselId: string }) => v.vesselId.toLowerCase() === vessel.toLowerCase()
export const voyageApi = {
  handovers: (vessel: string, signal: AbortSignal) => read(handoverList, base(vessel) + 'watch-handovers', signal, same(vessel)),
  handover: (vessel: string, id: string, signal: AbortSignal) => read(handoverView, `${base(vessel)}watch-handovers/${encodeURIComponent(id)}`, signal, v => v.handover.id === id),
  voyages: (vessel: string, signal: AbortSignal) => read(voyageList, base(vessel) + 'voyages', signal, same(vessel)),
  voyage: (vessel: string, id: string, signal: AbortSignal) => read(voyageView, `${base(vessel)}voyages/${encodeURIComponent(id)}`, signal, v => v.voyage.id === id),
  arrival: (vessel: string, signal: AbortSignal) => read(arrival, base(vessel) + 'arrival-assessments', signal, same(vessel)),
}
export const voyageCommand = (vessel: string, path: string, body: Record<string, unknown>): HrCommand => ({ key: crypto.randomUUID(), method: 'POST', path: base(vessel) + path, body })
