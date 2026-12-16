import { request } from './api'
import { arr, bool, decodeHr, guid, int, nul, one, rec, text, time, type Check } from './hr-api'
import { departments, handoverStates, navigationStates, phases, voyageStates } from './voyage-records-api'
import type { OperationVessel } from './OperationGrid'

// UX-OPS-GRID client contract: the records of one module on every vessel the reader may see (or on one of them). Closed server shapes
// only. canEdit/canCancel/canWithdraw/canRetract say what this reader may do with the record in its present state; the server decides again.
export const code: Check<string> = (v): v is string => typeof v === 'string' && /^[A-Z][A-Za-z0-9_]{0,63}$/.test(v)
export const day: Check<string> = (v): v is string => typeof v === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(v)
export const long: Check<string> = (v): v is string => typeof v === 'string' && v.length > 0 && v.length <= 4000
export const fleetVessel = rec<OperationVessel & { kind: string }>({ id: guid, code: text, name: text, kind: one(['Ship', 'Tug']), canWrite: bool, status: text })
// Only an address inside the product is ever a link.
export const href: Check<string> = (v): v is string => typeof v === 'string' && /^\/app\/[\w\-/?=&.]+$/.test(v)
export type Fleet<T> = { items: T[]; truncated: boolean; canWrite: boolean; fleet: OperationVessel[]; coverage: string[] }
export type Named = { id: string; vesselId: string; vesselCode: string; vesselName: string }
export const named = { id: guid, vesselId: guid, vesselCode: text, vesselName: text }

export type VoyageRow = Named & { code: string; state: typeof voyageStates[number]; phase: typeof phases[number]; version: number; fromPort: string | null; toPort: string | null; plannedDepartureAt: string | null
  plannedArrivalAt: string | null; actualDepartureAt: string | null; actualArrivalAt: string | null; missingCount: number; canEdit: boolean; canCancel: boolean; savedAt: string }
const voyageRow = rec<VoyageRow>({ ...named, code: text, state: one(voyageStates), phase: one(phases), version: int, fromPort: nul(text), toPort: nul(text), plannedDepartureAt: nul(time), plannedArrivalAt: nul(time),
  actualDepartureAt: nul(time), actualArrivalAt: nul(time), missingCount: int, canEdit: bool, canCancel: bool, savedAt: time })
export type HandoverRow = Named & { state: typeof handoverStates[number]; version: number; department: typeof departments[number]; watchStart: string | null; watchEnd: string | null
  navigationState: typeof navigationStates[number] | null; missingCount: number; canEdit: boolean; savedAt: string; cancelled: boolean; canCancel: boolean }
const handoverRow = rec<HandoverRow>({ ...named, state: one(handoverStates), version: int, department: one(departments), watchStart: nul(time), watchEnd: nul(time), navigationState: nul(one(navigationStates)), missingCount: int, canEdit: bool, savedAt: time, cancelled: bool, canCancel: bool })
export type ShipRow = Named & { kind: string; state: string; version: number; category: string | null; occurredAt: string | null; missingCount: number; canEdit: boolean; canWithdraw: boolean; canRetract: boolean; savedAt: string }
const shipRow = rec<ShipRow>({ ...named, kind: code, state: code, version: int, category: nul(text), occurredAt: nul(time), missingCount: int, canEdit: bool, canWithdraw: bool, canRetract: bool, savedAt: time })
export type CargoRow = Named & { code: string; cargoName: string; form: string; state: string; version: number; result: 'NOT_READY' | 'UNKNOWN' | 'READY'; missingCount: number; canEdit: boolean; canRetract: boolean; savedAt: string }
const cargoRow = rec<CargoRow>({ ...named, code: text, cargoName: text, form: code, state: code, version: int, result: one(['NOT_READY', 'UNKNOWN', 'READY']), missingCount: int, canEdit: bool, canRetract: bool, savedAt: time })
export type ArrivalFleetRow = Named & { code: string; state: string; phase: typeof phases[number]; toPort: string | null; plannedArrivalAt: string | null; assessmentState: 'BLOCKED' | 'REVIEW_REQUIRED' | 'READY' | null; assessmentCurrent: boolean
  assessedAt: string | null; decision: 'HOLD' | 'DENY' | 'RELEASE' | null; decisionCurrent: boolean; decidedAt: string | null; canAssess: boolean }
const arrivalRow0 = rec<ArrivalFleetRow>({ ...named, code: text, state: one(voyageStates), phase: one(phases), toPort: nul(text), plannedArrivalAt: nul(time), assessmentState: nul(one(['BLOCKED', 'REVIEW_REQUIRED', 'READY'])), assessmentCurrent: bool,
  assessedAt: nul(time), decision: nul(one(['HOLD', 'DENY', 'RELEASE'])), decisionCurrent: bool, decidedAt: nul(time), canAssess: bool })
// A missing assessment or decision is never current.
const arrivalRow: Check<ArrivalFleetRow> = (v): v is ArrivalFleetRow => arrivalRow0(v) && (v.assessmentState !== null || !v.assessmentCurrent && !v.decisionCurrent) && (v.decision !== null || !v.decisionCurrent)
export type DepartureRow = Named & { sequence: number; decision: 'HOLD' | 'DENY' | 'RELEASE'; assessedState: string; windowFrom: string; windowTo: string; reason: string; duty: 'Master'; latest: boolean; recordedAt: string }
const departureRow0 = rec<DepartureRow>({ ...named, sequence: int, decision: one(['HOLD', 'DENY', 'RELEASE']), assessedState: code, windowFrom: day, windowTo: day, reason: long, duty: one(['Master']), latest: bool, recordedAt: time })
// A release exists only for a ready assessment.
const departureRow: Check<DepartureRow> = (v): v is DepartureRow => departureRow0(v) && (v.decision !== 'RELEASE' || v.assessedState === 'READY')
export type DowntimeFact = { state: string; value: string | null }
const fact: Check<DowntimeFact> = (v): v is DowntimeFact => rec<DowntimeFact>({ state: text, value: nul(long) })(v) && (v.state === 'Known') === (v.value !== null)
export type DowntimeRow = Named & { version: number; type: DowntimeFact; startAt: DowntimeFact; endAt: DowntimeFact; cause: DowntimeFact; closureState: string; canEdit: boolean; savedAt: string; cancelled: boolean; canCancel: boolean }
const downtimeRow = rec<DowntimeRow>({ ...named, version: int, type: fact, startAt: fact, endAt: fact, cause: fact, closureState: text, canEdit: bool, savedAt: time, cancelled: bool, canCancel: bool })

export const fleet = <T extends Named>(row: Check<T>) => async (path: string, only: string | null, signal: AbortSignal): Promise<Fleet<T>> => {
  const check = rec<Fleet<T>>({ items: arr(row, 200), truncated: bool, canWrite: bool, fleet: arr(fleetVessel, 500), coverage: arr(code, 8) })
  // Rows of another vessel than the one that was asked for are a contract failure, never shown under it.
  return decodeHr(check, await request<unknown>(path + (only ? `?vesselId=${encodeURIComponent(only)}` : ''), signal), p => only === null || p.items.every(r => r.vesselId.toLowerCase() === only.toLowerCase()))
}
export const operationRecordsApi = {
  voyages: (only: string | null, signal: AbortSignal) => fleet(voyageRow)('voyages', only, signal),
  handovers: (only: string | null, signal: AbortSignal) => fleet(handoverRow)('watch-handovers', only, signal),
  shipRecords: (kind: string, only: string | null, signal: AbortSignal) => fleet(shipRow)(`ship-records/${encodeURIComponent(kind)}/fleet`, only, signal),
  cargo: (only: string | null, signal: AbortSignal) => fleet(cargoRow)('cargo-cases', only, signal),
  arrivals: (only: string | null, signal: AbortSignal) => fleet(arrivalRow)('arrival-assessments', only, signal),
  departures: (only: string | null, signal: AbortSignal) => fleet(departureRow)('departure-decisions', only, signal),
  downtime: (only: string | null, signal: AbortSignal) => fleet(downtimeRow)('operational-downtime/fleet', only, signal),
}
