import { ApiError, request } from './api'
import { arr, bool, decodeHr, guid, int, nul, one, rec, text, time } from './hr-api'
import { isGuid } from './identifiers'
import { eventPurposes } from './safety-events-api'

// FIELDS-SAFETY /api/v1/safety-events/{id}/files and /people. Closed shapes: a file that names the uploader of a report is refused.
const fileTypes = ['application/pdf', 'image/jpeg', 'image/png'] as const
export type EvidencePurpose = typeof eventPurposes[number]
export type EvidenceFile = { id: string; eventId: string; purpose: EvidencePurpose; actionId: string | null; caption: string | null; name: string; mime: typeof fileTypes[number]; length: number
  state: 'Pending' | 'Receiving' | 'CleanTransport' | 'Abandoned' | 'Withdrawn'; createdAt: string; uploadedBy: string | null; canWithdraw: boolean; version: number }
export const evidenceFileShape = rec<EvidenceFile>({ id: guid, eventId: guid, purpose: one(eventPurposes), actionId: nul(guid), caption: nul(text), name: text, mime: one(fileTypes), length: int,
  state: one(['Pending', 'Receiving', 'CleanTransport', 'Abandoned', 'Withdrawn']), createdAt: time, uploadedBy: nul(guid), canWithdraw: bool, version: int })
export type EvidenceFiles = { items: EvidenceFile[]; uploadPurposes: EvidencePurpose[]; uploadActions: string[]; available: boolean; maxBytes: number; allowedTypes: typeof fileTypes[number][] }
// UAT QA-002 (29.12.2026): the server named PNG twice (configuration binding appended the configured types to its default) and this
// closed shape refused the whole list as "service unavailable". A known type or purpose may repeat; it is held once. An unknown one is still refused.
const filesShape = rec<EvidenceFiles>({ items: arr(evidenceFileShape, 200), uploadPurposes: arr(one(eventPurposes), 12), uploadActions: arr(guid), available: bool, maxBytes: int, allowedTypes: arr(one(fileTypes), 12) })
const once = <T,>(values: T[]) => [...new Set(values)]
export const decodeEvidenceFiles = (v: unknown, event: string): EvidenceFiles => {
  const page = decodeHr(filesShape, v, x => x.items.every(f => f.eventId === event && anonymousReport(f)))
  return { ...page, uploadPurposes: once(page.uploadPurposes), uploadActions: once(page.uploadActions), allowedTypes: once(page.allowedTypes) }
}
const anonymousReport = (f: EvidenceFile) => f.purpose !== 'REPORT' || f.uploadedBy === null
export type SafetyPerson = { id: string; roles: string[]; canOwn: boolean }
export const peopleShape = arr(rec<SafetyPerson>({ id: guid, roles: arr(text), canOwn: bool }))

const sha256 = async (bytes: ArrayBuffer) => Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256', bytes)), x => x.toString(16).padStart(2, '0')).join('').toUpperCase()
const path = (vessel: string, event: string, suffix = '') => { if (!isGuid(vessel) || !isGuid(event)) throw new ApiError(502, 'invalid_safety_event_contract'); return `safety-events/${event}/files${suffix}?vesselId=${vessel}` }
const command = (csrf: string, body: object): RequestInit => ({ method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': crypto.randomUUID() }, body: JSON.stringify(body) })

export const evidenceApi = {
  people: async (vessel: string, signal: AbortSignal) => decodeHr(peopleShape, await request<unknown>(`safety-events/people?vesselId=${vessel}`, signal)),
  list: async (vessel: string, event: string, signal: AbortSignal) => decodeEvidenceFiles(await request<unknown>(path(vessel, event), signal), event),
  // The declared type, size and checksum are fixed first; then exactly these bytes are sent and scanned.
  send: async (vessel: string, event: string, purpose: EvidencePurpose, actionId: string | null, caption: string | null, file: File, csrf: string, signal: AbortSignal) => {
    const bytes = await file.arrayBuffer()
    const staged = decodeHr(evidenceFileShape, await request<unknown>(path(vessel, event), signal,
      command(csrf, { id: crypto.randomUUID(), purpose, actionId, caption, mime: file.type, length: bytes.byteLength, checksum: await sha256(bytes) })), x => x.eventId === event && anonymousReport(x))
    return decodeHr(evidenceFileShape, await request<unknown>(path(vessel, event, `/${staged.id}/bytes`), signal, { method: 'PUT', headers: { 'Content-Type': file.type, 'X-CSRF-TOKEN': csrf }, body: bytes }),
      x => x.id === staged.id && x.state === 'CleanTransport')
  },
  withdraw: async (vessel: string, f: EvidenceFile, csrf: string, signal: AbortSignal) =>
    decodeHr(evidenceFileShape, await request<unknown>(path(vessel, f.eventId, `/${f.id}/withdraw`), signal, command(csrf, { expectedVersion: f.version })), x => x.id === f.id),
  open: async (vessel: string, f: EvidenceFile, csrf: string, signal: AbortSignal) => {
    const access = await request<{ token?: unknown }>(path(vessel, f.eventId, `/${f.id}/access`), signal, { method: 'POST', headers: { 'X-CSRF-TOKEN': csrf } })
    if (typeof access?.token !== 'string') throw new ApiError(502, 'invalid_safety_event_contract')
    const response = await fetch(`/api/v1/${path(vessel, f.eventId, `/${f.id}/bytes`)}`, { credentials: 'same-origin', cache: 'no-store', signal, headers: { 'X-File-Capability': access.token } })
    if (!response.ok) throw new ApiError(response.status, 'file_bytes_unavailable')
    const bytes = await response.arrayBuffer()
    if (bytes.byteLength !== f.length) throw new ApiError(502, 'file_bytes_unavailable')
    return new Blob([bytes], { type: f.mime })
  },
}
