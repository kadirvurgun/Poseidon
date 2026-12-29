import { ApiError, request } from './api'
import type { components } from '../generated/api'
import { isGuid } from './identifiers'
import { sendPms } from './pms-api'

// RAD-007-S2: photo defect drafts of one vessel. A draft is an AI description of a photo and never a defect; only a named person's
// confirmation (with a text the person wrote) declares one defect, whose criticality and assessment stay Missing. Closed wire decoding:
// a state, observation status, kind or provenance outside the closed vocabularies is refused rather than rendered, and a text or kind
// is accepted only with an OBSERVED answer, so "nothing visible" or an unreadable photo can never carry a description.
type S = components['schemas']
export type DefectPhotoDraft = S['PhotoDefectDraftDto']
export type DefectPhotoPage = S['PhotoDefectPage']
export type DefectPhotoOutcome = S['PhotoDefectOutcome']
export type DefectPhotoCreate = S['PhotoDefectCreateCommand']
export type DefectPhotoConfirm = S['PhotoDefectConfirmCommand']
export type DefectPhotoReject = S['PhotoDefectRejectCommand']
export type DefectPhotoRead = S['PhotoDefectReadCommand']

export const defectPhotoStates = ['PENDING', 'SUGGESTED', 'NOTHING_FOUND', 'UNREADABLE', 'FAILED', 'CONFIRMED', 'REJECTED', 'EXPIRED'] as const
// NOTHING_VISIBLE is not "no defect": the service saw no visible sign in this photo.
export const observationStatuses = ['OBSERVED', 'NOTHING_VISIBLE', 'UNREADABLE'] as const
export const defectPhotoKinds = ['CORROSION', 'LEAK', 'CRACK', 'DEFORMATION', 'WEAR', 'MISSING_PART', 'LOOSE_FASTENER', 'DAMAGED_INSULATION', 'CONTAMINATION', 'OTHER'] as const
export const defectPhotoProvenance = 'AiSuggestionUnverified'
// A person may declare from any answered draft (also from "nothing visible", unreadable or failed, by writing the text) and reject any undecided one.
export const canConfirmDefectState = (state: string) => state === 'SUGGESTED' || state === 'NOTHING_FOUND' || state === 'UNREADABLE' || state === 'FAILED'
export const canRejectDefectState = (state: string) => state === 'PENDING' || canConfirmDefectState(state)
// The answer each stored state must carry (decided or expired drafts keep whatever answer they had).
const answerOf: Partial<Record<string, string | null>> = { PENDING: null, SUGGESTED: 'OBSERVED', NOTHING_FOUND: 'NOTHING_VISIBLE', UNREADABLE: 'UNREADABLE' }

const object = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const invalid = (): never => { throw new ApiError(502, 'invalid_photo_defect_contract') }
const oneOf = (value: unknown, values: readonly string[]) => typeof value === 'string' && values.includes(value)
const text = (v: unknown) => v === null || typeof v === 'string'
const integer = (v: unknown) => typeof v === 'number' && Number.isSafeInteger(v)

export function decodeDefectPhotoDraft(v: unknown, vessel?: string): DefectPhotoDraft {
  if (!object(v) || !isGuid(v.id) || !isGuid(v.vesselId) || !isGuid(v.fileId) || (vessel && v.vesselId !== vessel) || !oneOf(v.state, defectPhotoStates) ||
    v.provenance !== defectPhotoProvenance || !(v.observationStatus === null || oneOf(v.observationStatus, observationStatuses)) ||
    !(v.suggestedKind === null || oneOf(v.suggestedKind, defectPhotoKinds)) || !text(v.suggestedText) || !text(v.failureCode) || !text(v.decisionReason) ||
    !(v.confidence === null || typeof v.confidence === 'number' && v.confidence >= 0 && v.confidence <= 1) || typeof v.lowConfidence !== 'boolean' ||
    !integer(v.version) || !integer(v.revision) || !integer(v.fileRevision) || typeof v.requestedAt !== 'string' || typeof v.expiresAt !== 'string' ||
    !(v.defectId === null || isGuid(v.defectId)) || !(v.decidedBy === null || isGuid(v.decidedBy))) return invalid()
  // A description or a kind only ever comes with an OBSERVED answer.
  if (v.observationStatus !== 'OBSERVED' && (v.suggestedText !== null || v.suggestedKind !== null || v.lowConfidence)) return invalid()
  if ((v.state as string) in answerOf && answerOf[v.state as string] !== v.observationStatus) return invalid()
  // Only a confirmed draft names the defect it declared.
  if ((v.state === 'CONFIRMED') !== (v.defectId !== null)) return invalid()
  return v as unknown as DefectPhotoDraft
}
export function decodeDefectPhotoPage(v: unknown, vessel: string): DefectPhotoPage {
  if (!object(v) || !Array.isArray(v.items) || typeof v.visionEnabled !== 'boolean' || typeof v.providerReady !== 'boolean' || typeof v.canRequest !== 'boolean' ||
    typeof v.canDecide !== 'boolean' || typeof v.lowConfidence !== 'number' || !integer(v.draftDays) || !integer(v.maxNotes) || (v.maxNotes as number) <= 0 ||
    !Array.isArray(v.kinds) || !v.kinds.every(k => oneOf(k, defectPhotoKinds))) return invalid()
  v.items.forEach(x => decodeDefectPhotoDraft(x, vessel))
  return v as unknown as DefectPhotoPage
}
export function decodeDefectPhotoOutcome(v: unknown, vessel: string): DefectPhotoOutcome {
  if (!object(v)) return invalid()
  decodeDefectPhotoDraft(v.draft, vessel)
  return v as unknown as DefectPhotoOutcome
}

export const defectPhotoPath = (vessel: string) => `defect-photo-drafts/${encodeURIComponent(vessel)}`
export const readDefectPhotoDrafts = async (vessel: string, signal: AbortSignal) => decodeDefectPhotoPage(await request<unknown>(defectPhotoPath(vessel), signal), vessel)
export const createDefectPhotoDraft = async (vessel: string, command: DefectPhotoCreate, key: string, csrf: string, signal: AbortSignal) =>
  decodeDefectPhotoOutcome(await sendPms<unknown>({ path: defectPhotoPath(vessel), key, body: JSON.stringify(command) }, csrf, signal), vessel)
// The AI step is bound to the draft (a PENDING draft at the expected version), not to a receipt: no Idempotency-Key.
export async function askDefectPhotoDraft(vessel: string, id: string, command: DefectPhotoRead, csrf: string, signal: AbortSignal) {
  return decodeDefectPhotoOutcome(await request<unknown>(`${defectPhotoPath(vessel)}/${encodeURIComponent(id)}/read`, signal, {
    method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf }, body: JSON.stringify(command) }), vessel)
}
export const confirmDefectPhotoPath = (vessel: string, id: string) => `${defectPhotoPath(vessel)}/${encodeURIComponent(id)}/confirm`
export const rejectDefectPhotoPath = (vessel: string, id: string) => `${defectPhotoPath(vessel)}/${encodeURIComponent(id)}/reject`
export const confirmDefectPhotoBody = (command: DefectPhotoConfirm) => JSON.stringify(command)
export const rejectDefectPhotoBody = (command: DefectPhotoReject) => JSON.stringify(command)
