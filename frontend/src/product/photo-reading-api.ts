import { ApiError, request } from './api'
import type { components } from '../generated/api'
import { isGuid } from './identifiers'
import { pointsPath, sendPms } from './pms-api'
import { stageFile, uploadFile } from './file-api'
import { sha256Hex } from './crew-self-service-api'

// RAD-007-S1: photo reading drafts of one MANUAL measurement point. A draft is an AI suggestion and never a reading; only a named
// person's confirmation creates a PHOTO_CONFIRMED reading. Closed wire decoding: a state, read status or provenance outside the closed
// vocabularies is refused rather than rendered, so an unknown answer can never look like an accepted value.
type S = components['schemas']
export type PhotoDraft = S['PhotoReadingDraftDto']
export type PhotoPage = S['PhotoReadingPage']
export type PhotoOutcome = S['PhotoReadingOutcome']
export type PhotoCreate = S['PhotoReadingCreateCommand']
export type PhotoConfirm = S['PhotoReadingConfirmCommand']
export type PhotoReject = S['PhotoReadingRejectCommand']
export type PhotoRead = S['PhotoReadingReadCommand']

export const photoStates = ['PENDING', 'SUGGESTED', 'UNREADABLE', 'FAILED', 'CONFIRMED', 'REJECTED', 'EXPIRED'] as const
export const photoReadStatuses = ['READ', 'UNREADABLE', 'NOT_PRESENT'] as const
export type PhotoState = (typeof photoStates)[number]
// A person may confirm an answered draft (also an unreadable or failed one, by typing the value) and reject any undecided draft.
export const canConfirmState = (state: string) => state === 'SUGGESTED' || state === 'UNREADABLE' || state === 'FAILED'
export const canRejectState = (state: string) => state === 'PENDING' || canConfirmState(state)

const object = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const invalid = (): never => { throw new ApiError(502, 'invalid_photo_reading_contract') }
const oneOf = (value: unknown, values: readonly string[]) => typeof value === 'string' && values.includes(value)
const text = (v: unknown) => v === null || typeof v === 'string'

export function decodeDraft(v: unknown, point?: string): PhotoDraft {
  if (!object(v) || !isGuid(v.id) || !isGuid(v.pointId) || !isGuid(v.fileId) || (point && v.pointId !== point) || !oneOf(v.state, photoStates) ||
    !(v.readStatus === null || oneOf(v.readStatus, photoReadStatuses)) || !text(v.suggestedValue) || !text(v.suggestedUnit) || !text(v.failureCode) ||
    !(v.confidence === null || typeof v.confidence === 'number' && v.confidence >= 0 && v.confidence <= 1) || typeof v.lowConfidence !== 'boolean' ||
    typeof v.version !== 'number' || !Number.isSafeInteger(v.version) || typeof v.requestedAt !== 'string' || typeof v.expiresAt !== 'string' ||
    v.provenance !== 'AiSuggestionUnverified') return invalid()
  // A value only ever comes with a READ answer: an unreadable or missing gauge never carries a number.
  if (v.readStatus !== 'READ' && v.suggestedValue !== null) return invalid()
  return v as unknown as PhotoDraft
}
export function decodePhotoPage(v: unknown, point: string): PhotoPage {
  if (!object(v) || !Array.isArray(v.items) || typeof v.visionEnabled !== 'boolean' || typeof v.providerReady !== 'boolean' || typeof v.canRequest !== 'boolean' ||
    typeof v.canDecide !== 'boolean' || typeof v.pointUnit !== 'string' || typeof v.pointSource !== 'string') return invalid()
  v.items.forEach(x => decodeDraft(x, point))
  return v as unknown as PhotoPage
}
export function decodeOutcome(v: unknown, point: string): PhotoOutcome {
  if (!object(v)) return invalid()
  decodeDraft(v.draft, point)
  return v as unknown as PhotoOutcome
}

export const photoPath = (vessel: string, point: string) => `${pointsPath(vessel)}/${encodeURIComponent(point)}/photo-drafts`
export const readPhotoDrafts = async (vessel: string, point: string, signal: AbortSignal) => decodePhotoPage(await request<unknown>(photoPath(vessel, point), signal), point)

// The secure vessel file pipeline (stage → bytes → clean StoredFile) for a plain vessel photo: no document, person or claim owner.
export async function uploadPointPhoto(vessel: string, file: File, csrf: string, signal: AbortSignal) {
  const staged = await stageFile(vessel, { key: crypto.randomUUID(), file, checksum: await sha256Hex(file) }, csrf, signal)
  return uploadFile(vessel, staged.id, file, csrf, signal, () => undefined)
}
export const createPhotoDraft = async (vessel: string, point: string, command: PhotoCreate, key: string, csrf: string, signal: AbortSignal) =>
  decodeOutcome(await sendPms<unknown>({ path: photoPath(vessel, point), key, body: JSON.stringify(command) }, csrf, signal), point)
// The AI step is bound to the draft (a PENDING draft at the expected version), not to a receipt: no Idempotency-Key.
export async function readPhotoDraft(vessel: string, point: string, id: string, command: PhotoRead, csrf: string, signal: AbortSignal) {
  return decodeOutcome(await request<unknown>(`${photoPath(vessel, point)}/${encodeURIComponent(id)}/read`, signal, {
    method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf }, body: JSON.stringify(command) }), point)
}
export const confirmPath = (vessel: string, point: string, id: string) => `${photoPath(vessel, point)}/${encodeURIComponent(id)}/confirm`
export const rejectPath = (vessel: string, point: string, id: string) => `${photoPath(vessel, point)}/${encodeURIComponent(id)}/reject`
export const confirmBody = (command: PhotoConfirm) => JSON.stringify(command)
export const rejectBody = (command: PhotoReject) => JSON.stringify(command)
