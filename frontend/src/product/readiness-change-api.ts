import type { components } from '../generated/api'
import { ApiError, request } from './api'
import { isGuid } from './identifiers'

// NP-01/02: a change by one person that asks less of the readiness checks waits for a second person.
export type ReadinessChanges = components['schemas']['ReadinessChangesDto']
export const readinessKinds = ['MAINTENANCE_PLAN', 'EQUIPMENT', 'MEASUREMENT_POINT', 'CRITICAL_SPARE', 'CREW_REQUIREMENT', 'SAFETY_EVENT', 'VESSEL_TYPE', 'REGULATORY_FACT'] as const
export type ReadinessKind = typeof readinessKinds[number]
export const changePath = (vessel: string, kind: ReadinessKind, id: string) => `readiness-changes/${encodeURIComponent(vessel)}/${kind}/${encodeURIComponent(id)}`

const object = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const text = (v: unknown) => v === null || typeof v === 'string'
// An answer that is not clear is an error on the page; it never reads as "nothing waits".
export function decodeChanges(v: unknown, vessel: string, kind: ReadinessKind, id: string): ReadinessChanges {
  if (!object(v) || v.vesselId !== vessel || v.kind !== kind || v.recordId !== id || !Number.isSafeInteger(v.sequence) || typeof v.waiting !== 'boolean' || typeof v.canConfirm !== 'boolean' || !text(v.blocked) ||
    v.canConfirm && !v.waiting || !Array.isArray(v.changes) || v.waiting && !v.changes.length || !v.changes.every(c => object(c) && typeof c.recordedAt === 'string' && (c.actorId === null || isGuid(c.actorId)) &&
      Array.isArray(c.facts) && c.facts.every(f => object(f) && typeof f.code === 'string' && text(f.before) && text(f.now)))) throw new ApiError(502, 'invalid_readiness_change_contract')
  return v as unknown as ReadinessChanges
}
export const readChanges = async (vessel: string, kind: ReadinessKind, id: string, signal: AbortSignal) => decodeChanges(await request<unknown>(changePath(vessel, kind, id), signal), vessel, kind, id)
