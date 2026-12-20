import { ApiError, request } from './api'
import { arr, bool, decodeHr, guid, int, labelShape, nul, one, rec, text, time, type Check, type PersonLabel } from './hr-api'

// STCW-01 (53.01 §11-12, §26; PO-20261219-01/02): personnel documents belong to the person. The server decides every allowed step
// (canEdit/canSubmit/canVerify/canRenew); the client never derives a verified or ready state on its own.
export const credentialStates = ['Draft', 'Submitted', 'Verified', 'Rejected', 'Superseded', 'Cancelled'] as const
export const expiryKinds = ['Dated', 'NoStatedExpiry', 'Unknown'] as const
export const alertStates = ['BLOCKING', 'REVIEW_REQUIRED', 'EXPIRED', 'DUE_SOON', 'NONE'] as const
export const badges = ['BLOCKED', 'EXPIRED', 'REVIEW_REQUIRED', 'CRITICAL', 'RENEWAL_DUE', 'OK'] as const
export const decisions = ['Verified', 'Rejected', 'Inconclusive'] as const
const day: Check<string> = (v): v is string => typeof v === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(v)
const signed: Check<number> = (v): v is number => typeof v === 'number' && Number.isSafeInteger(v)

export type PersonCredential = {
  id: string; personId: string; typeCode: string | null; number: string | null; numberAbsentReason: string | null; issuer: string | null; issuingCountryCode: string | null
  issueDate: string | null; expiryKind: typeof expiryKinds[number] | null; expiryDate: string | null; noExpiryReason: string | null; limitations: string | null
  vesselTypeScope: string | null; stcwReference: string | null; endorsementNumber: string | null; endorsementExpiry: string | null; notes: string | null
  state: typeof credentialStates[number]; alertState: typeof alertStates[number]; badge: typeof badges[number]; daysLeft: number | null; tier: number | null; reasons: string[]
  evidenceFileId: string | null; supersedesCredentialId: string | null; supersededById: string | null; legacyCredentialId: string | null; provenance: string
  revision: number; version: number; createdAt: string; submittedAt: string | null
  canEdit: boolean; canSubmit: boolean; canVerify: boolean; canRenew: boolean; submitBlockers: string[]
}
export const credentialShape = rec<PersonCredential>({
  id: guid, personId: guid, typeCode: nul(text), number: nul(text), numberAbsentReason: nul(text), issuer: nul(text), issuingCountryCode: nul(text),
  issueDate: nul(day), expiryKind: nul(one(expiryKinds)), expiryDate: nul(day), noExpiryReason: nul(text), limitations: nul(text),
  vesselTypeScope: nul(text), stcwReference: nul(text), endorsementNumber: nul(text), endorsementExpiry: nul(day), notes: nul(text),
  state: one(credentialStates), alertState: one(alertStates), badge: one(badges), daysLeft: nul(signed), tier: nul(int), reasons: arr(text, 20),
  evidenceFileId: nul(guid), supersedesCredentialId: nul(guid), supersededById: nul(guid), legacyCredentialId: nul(guid), provenance: text,
  revision: int, version: int, createdAt: time, submittedAt: nul(time),
  canEdit: bool, canSubmit: bool, canVerify: bool, canRenew: bool, submitBlockers: arr(text, 30),
})
export type CredentialSummary = { total: number; critical: number; renewalDue: number; expired: number; reviewRequired: number; unverified: number }
export type CredentialList = { personId: string; person: PersonLabel | null; items: PersonCredential[]; summary: CredentialSummary; referenceDate: string; canCreate: boolean
  tiers: number[]; expiryKinds: string[]; qualifications: string[] }
const listShape = rec<CredentialList>({ personId: guid, person: nul(labelShape), items: arr(credentialShape, 500),
  summary: rec<CredentialSummary>({ total: int, critical: int, renewalDue: int, expired: int, reviewRequired: int, unverified: int }), referenceDate: day, canCreate: bool,
  tiers: arr(int, 20), expiryKinds: arr(text, 10), qualifications: arr(text, 20) })

export type CredentialHistory = { revision: number; action: string; state: string; actorId: string; recordedAt: string }
export type CredentialDecision = { id: string; credentialRevision: number; sequence: number; decision: typeof decisions[number]; reasonCode: string | null; actorId: string; recordedAt: string }
export type CredentialFile = { id: string; name: string; mime: string; length: number; state: string; current: boolean; createdAt: string; version: number }
export type CredentialDetail = { credential: PersonCredential; history: CredentialHistory[]; verifications: CredentialDecision[]; files: CredentialFile[]; canUpload: boolean
  canOpenFiles: boolean; filesAvailable: boolean; maxBytes: number; allowedTypes: string[]; rejectReasons: string[]; verifyBlockers: string[] }
const fileShape = rec<CredentialFile>({ id: guid, name: text, mime: text, length: int, state: text, current: bool, createdAt: time, version: int })
const detailShape = rec<CredentialDetail>({ credential: credentialShape,
  history: arr(rec<CredentialHistory>({ revision: int, action: text, state: text, actorId: text, recordedAt: time }), 50),
  verifications: arr(rec<CredentialDecision>({ id: guid, credentialRevision: int, sequence: int, decision: one(decisions), reasonCode: nul(text), actorId: text, recordedAt: time }), 25),
  files: arr(fileShape, 20), canUpload: bool, canOpenFiles: bool, filesAvailable: bool, maxBytes: int, allowedTypes: arr(text, 10), rejectReasons: arr(text, 10), verifyBlockers: arr(text, 10) })

export const credentialApi = {
  list: async (person: string, signal: AbortSignal) =>
    decodeHr(listShape, await request<unknown>(`hr/people/${person}/credentials`, signal), x => x.personId.toLowerCase() === person.toLowerCase() && x.items.every(i => i.personId.toLowerCase() === person.toLowerCase())),
  detail: async (id: string, signal: AbortSignal) =>
    decodeHr(detailShape, await request<unknown>(`hr/person-credentials/${id}`, signal), x => x.credential.id.toLowerCase() === id.toLowerCase()),
}

async function sha256(bytes: ArrayBuffer) {
  return [...new Uint8Array(await crypto.subtle.digest('SHA-256', bytes))].map(b => b.toString(16).padStart(2, '0')).join('').toUpperCase()
}
export async function sendCredentialFile(credential: string, file: File, csrf: string, signal: AbortSignal) {
  const path = `hr/person-credentials/${credential}/files`, bytes = await file.arrayBuffer()
  const staged = decodeHr(fileShape, await request<unknown>(path, signal, { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': crypto.randomUUID() },
    body: JSON.stringify({ mime: file.type, length: bytes.byteLength, checksum: await sha256(bytes) }) }))
  return decodeHr(fileShape, await request<unknown>(`${path}/${staged.id}/bytes`, signal, { method: 'PUT', headers: { 'Content-Type': file.type, 'X-CSRF-TOKEN': csrf }, body: bytes }),
    x => x.id === staged.id && x.state === 'CleanTransport')
}
export async function openCredentialFile(credential: string, file: CredentialFile, csrf: string, signal: AbortSignal) {
  const path = `hr/person-credentials/${credential}/files/${file.id}`
  const access = decodeHr(rec<{ token: string; expiresAt: string }>({ token: text, expiresAt: time }), await request<unknown>(`${path}/access`, signal, { method: 'POST', headers: { 'X-CSRF-TOKEN': csrf } }))
  const response = await fetch(`/api/v1/${path}/bytes`, { credentials: 'same-origin', signal, headers: { 'X-File-Capability': access.token } })
  if (!response.ok) throw new ApiError(response.status)
  const bytes = await response.arrayBuffer()
  if (bytes.byteLength !== file.length) throw new ApiError(502, 'invalid_hr_contract')
  return new Blob([bytes], { type: file.mime })
}

// Calendar days are shown as dd.mm.yyyy in Turkish (PO-20261219-01 E2) and in the reader's own locale elsewhere; never shifted by a time zone.
export function showDay(language: string, value: string | null) {
  if (!value) return '—'
  const [y, m, d] = value.split('-')
  if (language === 'tr') return `${d}.${m}.${y}`
  return new Intl.DateTimeFormat(language, { timeZone: 'UTC', year: 'numeric', month: '2-digit', day: '2-digit' }).format(new Date(`${value}T00:00:00Z`))
}
