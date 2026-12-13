import { request } from './api'
import { isGuid } from './identifiers'

// RAD-006 vessel identity history (GET/POST /api/v1/vessels/{id}/identity-history): declared, append-only, effective-dated
// name / flag / registered owner / operator / MMSI / call sign entries. Provenance is always "Declared" and Screening is
// "NotConfigured": no sanctions source is connected, so the screen never shows a screening result. Strict decoder: an
// unknown attribute, provenance or screening value is a contract failure, not silently shown.
export const identityAttributes = ['Name', 'Flag', 'RegisteredOwner', 'Operator', 'Mmsi', 'CallSign'] as const
export type IdentityAttribute = typeof identityAttributes[number]
export type IdentityEntry = Readonly<{ id: string; attribute: IdentityAttribute; value: string; effectiveFrom: string; sourceReference: string | null; note: string | null
  supersedesId: string | null; supersededById: string | null; current: boolean; recordedAt: string; provenance: 'Declared' }>
export type IdentityHistory = Readonly<{ vesselId: string; imoNumber: string | null; current: readonly IdentityEntry[]; items: readonly IdentityEntry[]; total: number; offset: number; limit: number
  screening: 'NotConfigured'; canRecord: boolean }>
export type IdentityEntryBody = Readonly<{ attribute: IdentityAttribute; value: string; effectiveFrom: string; sourceReference: string | null; note: string | null; supersedesId: string | null }>

const bad = (): never => { throw new Error('invalid_identity_history') }
const text = (v: unknown) => typeof v === 'string' ? v : bad()
const optional = (v: unknown) => v === null ? null : text(v)
const guid = (v: unknown) => isGuid(v) ? v as string : bad()
const optionalGuid = (v: unknown) => v === null ? null : guid(v)
const date = (v: unknown) => typeof v === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(v) ? v : bad()
const count = (v: unknown) => Number.isInteger(v) && (v as number) >= 0 ? v as number : bad()
const record = (v: unknown) => v !== null && typeof v === 'object' && !Array.isArray(v) ? v as Record<string, unknown> : bad()

export function decodeIdentityEntry(value: unknown): IdentityEntry {
  const v = record(value)
  const attribute = identityAttributes.find(a => a === v.attribute) ?? bad()
  if (v.provenance !== 'Declared' || typeof v.current !== 'boolean' || Number.isNaN(Date.parse(text(v.recordedAt)))) bad()
  return { id: guid(v.id), attribute, value: text(v.value), effectiveFrom: date(v.effectiveFrom), sourceReference: optional(v.sourceReference), note: optional(v.note),
    supersedesId: optionalGuid(v.supersedesId), supersededById: optionalGuid(v.supersededById), current: v.current as boolean, recordedAt: text(v.recordedAt), provenance: 'Declared' }
}

export function decodeIdentityHistory(value: unknown): IdentityHistory {
  const v = record(value)
  if (!Array.isArray(v.items) || !Array.isArray(v.current) || v.screening !== 'NotConfigured' || typeof v.canRecord !== 'boolean') bad()
  return { vesselId: guid(v.vesselId), imoNumber: optional(v.imoNumber), current: (v.current as unknown[]).map(decodeIdentityEntry), items: (v.items as unknown[]).map(decodeIdentityEntry), total: count(v.total), offset: count(v.offset),
    limit: count(v.limit), screening: 'NotConfigured', canRecord: v.canRecord as boolean }
}

const path = (vessel: string) => `vessels/${encodeURIComponent(vessel)}/identity-history`
export const loadIdentityHistory = async (vessel: string, signal: AbortSignal, offset = 0, limit = 50) =>
  decodeIdentityHistory(await request<unknown>(`${path(vessel)}?offset=${offset}&limit=${limit}`, signal))
export async function recordIdentityEntry(vessel: string, body: IdentityEntryBody, csrf: string, key: string, signal: AbortSignal) {
  return decodeIdentityHistory(await request<unknown>(path(vessel), signal, {
    method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': key }, body: JSON.stringify(body),
  }))
}

// Client-side mirror of VesselIdentityHistoryPolicy.Validate: says what is wrong before sending; the server decides.
export type IdentityDraft = Readonly<{ attribute: IdentityAttribute; value: string; effectiveFrom: string; sourceReference: string; note: string; supersedesId: string | null }>
export type IdentityField = 'value' | 'effectiveFrom' | 'sourceReference' | 'note'
export function readIdentityDraft(draft: IdentityDraft, today: string): { body: IdentityEntryBody | null; errors: Partial<Record<IdentityField, string>> } {
  const errors: Partial<Record<IdentityField, string>> = {}
  let value = draft.value.trim()
  if (draft.attribute === 'Flag') value = value.toUpperCase()
  if (draft.attribute === 'CallSign') value = value.replace(/ /g, '').toUpperCase()
  // eslint-disable-next-line no-control-regex
  const control = /[\u0000-\u001f\u007f-\u009f]/
  if (!value) errors.value = 'required'
  else if (value.length > 200 || control.test(value)) errors.value = 'invalid_length_or_control'
  else if (draft.attribute === 'Flag' && !/^[A-Z]{2}$/.test(value)) errors.value = 'iso_country_code_required'
  else if (draft.attribute === 'Mmsi' && !/^[0-9]{9}$/.test(value)) errors.value = 'nine_digits_required'
  else if (draft.attribute === 'CallSign' && !(/^[A-Z0-9]{2,12}$/.test(value) && /[A-Z]/.test(value))) errors.value = 'invalid_call_sign'
  if (!/^\d{4}-\d{2}-\d{2}$/.test(draft.effectiveFrom)) errors.effectiveFrom = 'required'
  else if (draft.effectiveFrom < '1850-01-01' || draft.effectiveFrom > today) errors.effectiveFrom = 'out_of_range'
  const source = draft.sourceReference.trim(), note = draft.note.trim()
  if (source.length > 300) errors.sourceReference = 'invalid_length_or_control'
  if (note.length > 1000) errors.note = 'invalid_length_or_control'
  else if (draft.supersedesId && !note) errors.note = 'correction_reason_required'
  if (Object.keys(errors).length > 0) return { body: null, errors }
  return { body: { attribute: draft.attribute, value, effectiveFrom: draft.effectiveFrom, sourceReference: source || null, note: note || null, supersedesId: draft.supersedesId }, errors }
}
