import { ApiError, request } from './api'
import { calendar, timestamp } from './date-validation'
import { isGuid } from './identifiers'
import { filled, flag, guid, list, maybe, one, shape, text, whole } from './integration-definition-api'

// UAT5 design 004 "Emniyet kayıtları": closed wire decoding of GET /api/v1/hse/safety-register. A type the caller cannot read arrives as
// ACCESS_REQUIRED with no rows; a type whose module read failed arrives as UNKNOWN and is never shown as an empty list.
export const registerTypes = ['PERMIT', 'RISK_ASSESSMENT', 'INCIDENT', 'NEAR_MISS', 'OBSERVATION', 'OTHER_EVENT', 'CAPA', 'MOC', 'IDEA'] as const
export const sourceStates = ['AVAILABLE', 'ACCESS_REQUIRED', 'UNKNOWN'] as const
export type RegisterType = typeof registerTypes[number]
export type SourceState = typeof sourceStates[number]
export type RegisterRow = { type: RegisterType; id: string; eventId: string | null; vesselId: string | null; vesselCode: string | null; vesselName: string | null; reference: string | null
  title: string | null; state: string; category: string | null; dueDate: string | null; overdue: boolean; recordedAt: string }
export type RegisterSource = { type: RegisterType; state: SourceState; truncated: boolean; reason: string | null }
export type RegisterVessel = { id: string; code: string; name: string }
export type SafetyRegister = { vesselId: string | null; from: string | null; to: string | null; asOf: string; sources: RegisterSource[]; items: RegisterRow[]; vessels: RegisterVessel[]; limit: number }
export type RegisterQuery = { vessel: string | null; from: string | null; to: string | null }

const day = (v: unknown) => typeof v === 'string' && calendar(v)
const row = shape({ type: one(registerTypes), id: guid, eventId: maybe(guid), vesselId: maybe(guid), vesselCode: maybe(filled), vesselName: maybe(filled), reference: maybe(filled), title: maybe(text),
  state: filled, category: maybe(filled), dueDate: maybe(day), overdue: flag, recordedAt: timestamp })
const source = shape({ type: one(registerTypes), state: one(sourceStates), truncated: flag, reason: maybe(filled) })
const register = shape({ vesselId: maybe(guid), from: maybe(day), to: maybe(day), asOf: timestamp, sources: list(source), items: list(row),
  vessels: list(shape({ id: guid, code: filled, name: filled })), limit: whole(1) })

export function decodeSafetyRegister(value: unknown, query: RegisterQuery): SafetyRegister {
  if (!register(value)) throw new ApiError(502, 'invalid_safety_register_contract')
  const v = value as SafetyRegister
  const types = v.sources.map(s => s.type)
  // Every type exactly once; rows only of a readable type, a CAPA row always with its event, and the answer for the asked filter.
  if (types.length !== registerTypes.length || new Set(types).size !== types.length ||
      v.items.some(i => v.sources.find(s => s.type === i.type)?.state !== 'AVAILABLE' || (i.type === 'CAPA') !== (i.eventId !== null) || i.overdue && i.dueDate === null) ||
      (v.vesselId?.toLowerCase() ?? null) !== query.vessel || v.from !== query.from || v.to !== query.to)
    throw new ApiError(502, 'invalid_safety_register_contract')
  return v
}

export async function readSafetyRegister(query: RegisterQuery, signal: AbortSignal): Promise<SafetyRegister> {
  if (query.vessel !== null && !isGuid(query.vessel)) throw new ApiError(400, 'invalid_context')
  const params = new URLSearchParams()
  if (query.vessel) params.set('vesselId', query.vessel)
  if (query.from) params.set('from', query.from)
  if (query.to) params.set('to', query.to)
  const suffix = params.size ? '?' + params.toString() : ''
  return decodeSafetyRegister(await request<unknown>('hse/safety-register' + suffix, signal), query)
}

// The record's own screen. A CAPA action opens the safety event that owns it.
export function recordHref(r: RegisterRow): string | null {
  const v = r.vesselId
  switch (r.type) {
    case 'IDEA': return `/app/idea-inbox?id=${r.id}`
    case 'PERMIT': return v ? `/app/ptw-center?vessel=${v}&permit=${r.id}` : null
    case 'RISK_ASSESSMENT': return v ? `/app/risk-assessment/${v}?id=${r.id}` : null
    case 'MOC': return v ? `/app/management-of-change/${v}?id=${r.id}` : null
    case 'CAPA': return v && r.eventId ? `/app/safety-events?vessel=${v}&event=${r.eventId}` : null
    default: return v ? `/app/safety-events?vessel=${v}&event=${r.id}` : null
  }
}

const terminal = ['CLOSED', 'CANCELLED', 'REJECTED', 'WITHDRAWN', 'ROLLED_BACK', 'IMPLEMENTED']
/** Closed: no further step in the owning module. A verified CAPA action is done; a verified change still waits for its closure. */
export const isClosed = (r: Pick<RegisterRow, 'type' | 'state'>) => terminal.includes(r.state) || r.type === 'CAPA' && r.state === 'VERIFIED'
