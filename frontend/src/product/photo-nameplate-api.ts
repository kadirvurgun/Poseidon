import { ApiError, request } from './api'
import type { components } from '../generated/api'
import { isGuid } from './identifiers'
import { sendPms } from './pms-api'

// RAD-007-S3: equipment nameplate photo drafts of one vessel. A draft is an AI reading of a plate (maker, model, serial) and never an equipment
// change; the server lists equipment the plate may belong to (a suggestion, never a choice). Only a named person's confirmation, with the
// equipment the person chose and the values the person typed, links the photo and changes equipment. Closed wire decoding: a state, read
// status, match or provenance outside the closed vocabularies is refused rather than rendered; plate values come only with a READ answer
// and candidates only on an undecided READ draft, so an unreadable plate or a decided draft can never carry a suggestion.
type S = components['schemas']
export type NameplateDraft = S['PhotoNameplateDraftDto']
export type NameplatePage = S['PhotoNameplatePage']
export type NameplateOutcome = S['PhotoNameplateOutcome']
export type NameplateCreate = S['PhotoNameplateCreateCommand']
export type NameplateConfirm = S['PhotoNameplateConfirmCommand']
export type NameplateReject = S['PhotoNameplateRejectCommand']
export type NameplateRead = S['PhotoNameplateReadCommand']
export type NameplateCandidate = S['NameplateCandidate']

export const nameplateStates = ['PENDING', 'SUGGESTED', 'UNREADABLE', 'NOT_FOUND', 'FAILED', 'CONFIRMED', 'REJECTED', 'EXPIRED'] as const
// NOT_PRESENT: the service saw no nameplate in the photo; UNREADABLE: a plate it could not read.
export const nameplateReadStatuses = ['READ', 'UNREADABLE', 'NOT_PRESENT'] as const
// SERIAL is the strongest match, then MAKER_MODEL, then MODEL.
export const nameplateMatches = ['SERIAL', 'MAKER_MODEL', 'MODEL'] as const
export const nameplateFields = ['MAKER', 'MODEL', 'SERIAL'] as const
export const nameplateProvenance = 'AiSuggestionUnverified'
export const nameplateTask = 'NAMEPLATE_READING'
const undecided = ['PENDING', 'SUGGESTED', 'UNREADABLE', 'NOT_FOUND', 'FAILED']
// A person may link the photo from any answered draft (also when the plate could not be read: the person reads it) and reject any undecided one.
export const canConfirmNameplateState = (state: string) => state === 'SUGGESTED' || state === 'UNREADABLE' || state === 'NOT_FOUND' || state === 'FAILED'
export const canRejectNameplateState = (state: string) => state === 'PENDING' || canConfirmNameplateState(state)
// The answer each stored undecided state must carry (decided or expired drafts keep whatever answer they had).
const answerOf: Partial<Record<string, string | null>> = { PENDING: null, SUGGESTED: 'READ', NOT_FOUND: 'NOT_PRESENT', UNREADABLE: 'UNREADABLE', FAILED: null }

// The same character rule as the server (PhotoNameplatePolicy.Value): letters, digits, space and - / . _ # ( ) + , : only.
const valueChars = /^[\p{L}\p{Nd} \-/._#()+,:]+$/u
export const nameplateValue = (text: string, max: number): string | null => {
  const v = text.trim()
  return v && v.length <= max && valueChars.test(v) ? v : null
}

const object = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const invalid = (): never => { throw new ApiError(502, 'invalid_photo_nameplate_contract') }
const oneOf = (value: unknown, values: readonly string[]) => typeof value === 'string' && values.includes(value)
const text = (v: unknown) => v === null || typeof v === 'string'
const integer = (v: unknown) => typeof v === 'number' && Number.isSafeInteger(v)
const validApplied = (v: unknown) => typeof v === 'string' && (v === '' || (() => {
  const parts = v.split(',')
  return parts.every(p => oneOf(p, nameplateFields)) && new Set(parts).size === parts.length && parts.join(',') === nameplateFields.filter(f => parts.includes(f)).join(',')
})())

function decodeCandidate(v: unknown): NameplateCandidate {
  if (!object(v) || !isGuid(v.assetId) || !text(v.code) || !text(v.name) || !text(v.maker) || !text(v.model) || !text(v.serialNumber) ||
    typeof v.status !== 'string' || !integer(v.version) || (v.version as number) < 1 || !oneOf(v.match, nameplateMatches)) return invalid()
  return v as unknown as NameplateCandidate
}

export function decodeNameplateDraft(v: unknown, vessel?: string): NameplateDraft {
  if (!object(v) || !isGuid(v.id) || !isGuid(v.vesselId) || !isGuid(v.fileId) || (vessel && v.vesselId !== vessel) || !oneOf(v.state, nameplateStates) ||
    v.provenance !== nameplateProvenance || v.task !== nameplateTask || !(v.readStatus === null || oneOf(v.readStatus, nameplateReadStatuses)) ||
    !text(v.suggestedMaker) || !text(v.suggestedModel) || !text(v.suggestedSerial) || !text(v.failureCode) || !text(v.decisionReason) ||
    !(v.confidence === null || typeof v.confidence === 'number' && v.confidence >= 0 && v.confidence <= 1) || typeof v.lowConfidence !== 'boolean' ||
    !integer(v.version) || !integer(v.revision) || !integer(v.fileRevision) || typeof v.requestedAt !== 'string' || typeof v.expiresAt !== 'string' ||
    !(v.assetId === null || isGuid(v.assetId)) || !(v.assetRevision === null || integer(v.assetRevision)) || !(v.appliedFields === null || typeof v.appliedFields === 'string') ||
    !(v.decidedBy === null || isGuid(v.decidedBy)) || !Array.isArray(v.candidates)) return invalid()
  const values = [v.suggestedMaker, v.suggestedModel, v.suggestedSerial]
  // Plate values only ever come with a READ answer, and a READ answer carries at least one value.
  if (v.readStatus === 'READ' ? values.every(x => x === null) : values.some(x => x !== null) || v.lowConfidence) return invalid()
  if ((v.state as string) in answerOf && answerOf[v.state as string] !== v.readStatus) return invalid()
  // Candidates are a suggestion for an undecided READ draft only; a decided or expired draft lists none.
  if (v.candidates.length && (!undecided.includes(v.state as string) || v.readStatus !== 'READ')) return invalid()
  v.candidates.forEach(decodeCandidate)
  // Only a confirmed draft names the equipment it was linked to, its revision and the fields the person changed.
  const confirmed = v.state === 'CONFIRMED'
  if (confirmed !== (v.assetId !== null) || confirmed !== (v.assetRevision !== null) || (confirmed ? !validApplied(v.appliedFields) : v.appliedFields !== null)) return invalid()
  return v as unknown as NameplateDraft
}
export function decodeNameplatePage(v: unknown, vessel: string): NameplatePage {
  if (!object(v) || !Array.isArray(v.items) || typeof v.visionEnabled !== 'boolean' || typeof v.providerReady !== 'boolean' || typeof v.canRequest !== 'boolean' ||
    typeof v.canDecide !== 'boolean' || typeof v.lowConfidence !== 'number' || !integer(v.draftDays) || !integer(v.maxValue) || (v.maxValue as number) <= 0) return invalid()
  v.items.forEach(x => decodeNameplateDraft(x, vessel))
  return v as unknown as NameplatePage
}
export function decodeNameplateOutcome(v: unknown, vessel: string): NameplateOutcome {
  if (!object(v)) return invalid()
  decodeNameplateDraft(v.draft, vessel)
  return v as unknown as NameplateOutcome
}

export const nameplatePath = (vessel: string) => `equipment-photo-drafts/${encodeURIComponent(vessel)}`
export const readNameplateDrafts = async (vessel: string, signal: AbortSignal) => decodeNameplatePage(await request<unknown>(nameplatePath(vessel), signal), vessel)
export const createNameplateDraft = async (vessel: string, command: NameplateCreate, key: string, csrf: string, signal: AbortSignal) =>
  decodeNameplateOutcome(await sendPms<unknown>({ path: nameplatePath(vessel), key, body: JSON.stringify(command) }, csrf, signal), vessel)
// The AI step is bound to the draft (a PENDING draft at the expected version), not to a receipt: no Idempotency-Key.
export async function askNameplateDraft(vessel: string, id: string, command: NameplateRead, csrf: string, signal: AbortSignal) {
  return decodeNameplateOutcome(await request<unknown>(`${nameplatePath(vessel)}/${encodeURIComponent(id)}/read`, signal, {
    method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf }, body: JSON.stringify(command) }), vessel)
}
export const confirmNameplatePath = (vessel: string, id: string) => `${nameplatePath(vessel)}/${encodeURIComponent(id)}/confirm`
export const rejectNameplatePath = (vessel: string, id: string) => `${nameplatePath(vessel)}/${encodeURIComponent(id)}/reject`
export const confirmNameplateBody = (command: NameplateConfirm) => JSON.stringify(command)
export const rejectNameplateBody = (command: NameplateReject) => JSON.stringify(command)
