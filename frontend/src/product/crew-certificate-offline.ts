import { ApiError, request } from './api'
import { isGuid } from './identifiers'
import { calendar } from './date-validation'
import { offlineInteger as integer, offlineKeys as exact, offlineTime as utc } from './offline-capture-contract'
import { openOfflineRecord, sealOfflineRecord, type OfflineCipherContext } from './offline-cipher'
import { OfflineEncryptedRecordStore } from './offline-record-store'
import { hash, vault } from './offline-application'
import { credentialStatuses, credentialTone, type CredentialStatus } from './crew-compliance-api'

// OFF-03 (RAD-001-AC4) offline crew certificate lookup. The server issues a READ copy of the certificates of
// one vessel's active assignments with its own time (snapshotAt) and an expiry (notAfter). This client decodes it
// strictly, keeps it encrypted in IndexedDB under a non-extractable device key, and shows it read-only with the
// sync time. Nothing here can verify, assign or decide eligibility; an expired or clock-suspect copy is
// "expired, unverified", and an unverified/unknown certificate is never presented as valid.
// The service worker never caches the API response (offline-shell.js); only this encrypted copy persists.
export const crewCertificateOfflinePolicy = 'crew-certificate-offline-snapshot.v1'
export const crewCertificateOfflineSource = 'po-rad-20261210:RAD-001-AC4;rad-001-002-gap-20261213:OFF-03'
export const crewCertificateOfflineMaxItems = 200
const maxLifetimeMs = 86400000
const nameStates = ['Visible', 'NotRecorded', 'Restricted', 'Unavailable']
const itemKeys = ['credentialId', 'assignmentId', 'holderDisplayName', 'holderNameState', 'positionCode', 'rank', 'certificateTypeReference',
  'certificateNumber', 'issueDate', 'expiryDate', 'endorsementRequired', 'endorsementExpiry', 'verificationState', 'assertionState',
  'assertionCurrent', 'statusAtSnapshot'] as const
const snapshotKeys = ['vesselId', 'policyVersion', 'snapshotAt', 'notAfter', 'referenceDate', 'items', 'truncated', 'excludedHealthCount',
  'excludedFields', 'qualifications', 'classification', 'sourceVersion']

export type CrewCertificateOfflineItem = {
  credentialId: string; assignmentId: string; holderDisplayName: string | null; holderNameState: string
  positionCode: string | null; rank: string | null; certificateTypeReference: string | null; certificateNumber: string | null
  issueDate: string | null; expiryDate: string | null; endorsementRequired: boolean | null; endorsementExpiry: string | null
  verificationState: string; assertionState: string | null; assertionCurrent: boolean; statusAtSnapshot: CredentialStatus
}
export type CrewCertificateOfflineSnapshot = {
  vesselId: string; policyVersion: string; snapshotAt: string; notAfter: string; referenceDate: string
  items: CrewCertificateOfflineItem[]; truncated: boolean; excludedHealthCount: number
  excludedFields: string[]; qualifications: string[]; classification: string; sourceVersion: string
}

const bad = (): never => { throw new ApiError(502, 'invalid_crew_certificate_offline_contract') }
const text = (v: unknown, max: number, nullable = true) => v === null ? nullable : typeof v === 'string' && v.length <= max && !/\p{Cc}/u.test(v)
const date = (v: unknown) => v === null || calendar(v)
const codes = (v: unknown) => Array.isArray(v) && v.length <= 64 && v.every(x => typeof x === 'string' && /^[A-Za-z0-9_]{1,80}$/.test(x))

function decodeItem(v: unknown): CrewCertificateOfflineItem {
  if (!exact(v, itemKeys) || !isGuid(v.credentialId) || !isGuid(v.assignmentId) ||
    !nameStates.includes(String(v.holderNameState)) || !text(v.holderDisplayName, 200) || (v.holderNameState === 'Visible') !== (v.holderDisplayName !== null) ||
    !text(v.positionCode, 100) || !text(v.rank, 100) || !text(v.certificateTypeReference, 200) || !text(v.certificateNumber, 200) ||
    !date(v.issueDate) || !date(v.expiryDate) || !date(v.endorsementExpiry) || v.endorsementRequired !== null && typeof v.endorsementRequired !== 'boolean' ||
    !text(v.verificationState, 64, false) || !String(v.verificationState).trim() || !text(v.assertionState, 64) || typeof v.assertionCurrent !== 'boolean' ||
    !credentialStatuses.includes(v.statusAtSnapshot as CredentialStatus) ||
    // Only a current human "Verified" assertion can be VERIFIED_CURRENT; anything else claiming it is refused.
    v.statusAtSnapshot === 'VERIFIED_CURRENT' && (v.assertionState !== 'Verified' || v.assertionCurrent !== true)) return bad()
  return v as CrewCertificateOfflineItem
}

export function decodeCrewCertificateOfflineSnapshot(v: unknown, vessel: string): CrewCertificateOfflineSnapshot {
  if (!exact(v, snapshotKeys) || !isGuid(vessel) || typeof v.vesselId !== 'string' || v.vesselId.toLowerCase() !== vessel.toLowerCase() ||
    v.policyVersion !== crewCertificateOfflinePolicy || v.sourceVersion !== crewCertificateOfflineSource ||
    !utc(v.snapshotAt) || !utc(v.notAfter) || !calendar(v.referenceDate) ||
    !(Date.parse(v.notAfter) > Date.parse(v.snapshotAt)) || Date.parse(v.notAfter) - Date.parse(v.snapshotAt) > maxLifetimeMs ||
    v.referenceDate !== new Date(Date.parse(v.snapshotAt)).toISOString().slice(0, 10) ||
    !Array.isArray(v.items) || v.items.length > crewCertificateOfflineMaxItems || typeof v.truncated !== 'boolean' ||
    !integer(v.excludedHealthCount, 0, 100000) || !codes(v.excludedFields) || !codes(v.qualifications) ||
    typeof v.classification !== 'string' || !v.classification.includes('NotAnEligibilityOrAssignmentDecision')) return bad()
  const items = (v.items as unknown[]).map(decodeItem)
  if (new Set(items.map(i => i.credentialId)).size !== items.length) return bad()
  return { ...(v as unknown as CrewCertificateOfflineSnapshot), items }
}

export const crewCertificateOfflinePath = (vessel: string) => {
  if (!isGuid(vessel)) return bad()
  return `vessels/${encodeURIComponent(vessel)}/crew-certificate-offline/snapshot`
}
export async function fetchCrewCertificateOfflineSnapshot(vessel: string, signal: AbortSignal) {
  return decodeCrewCertificateOfflineSnapshot(await request<unknown>(crewCertificateOfflinePath(vessel), signal), vessel)
}

// 'current' only strictly before notAfter AND not before the server time (a device clock that runs behind the
// issuing server by more than two minutes is suspect). Unknown or suspect time is never current.
export type CrewCertificateSnapshotFreshness = 'current' | 'expired' | 'clock'
export function crewCertificateSnapshotFreshness(s: Pick<CrewCertificateOfflineSnapshot, 'snapshotAt' | 'notAfter'>, now = Date.now()): CrewCertificateSnapshotFreshness {
  if (!Number.isFinite(now) || now < Date.parse(s.snapshotAt) - 120000) return 'clock'
  return now < Date.parse(s.notAfter) ? 'current' : 'expired'
}

// What one row may show offline. An expired or clock-suspect copy makes every row "unverified (expired copy)";
// a certificate whose own expiry date has passed on the device's date is EXPIRED. Never a positive tone.
export type OfflineCertificateStatus = CredentialStatus | 'SNAPSHOT_EXPIRED_UNVERIFIED'
export function offlineCertificatePresentation(item: CrewCertificateOfflineItem, freshness: CrewCertificateSnapshotFreshness, today: string):
  { status: OfflineCertificateStatus; tone: 'info' | 'warning' | 'danger' } {
  if (item.expiryDate !== null && item.expiryDate <= today) return { status: 'EXPIRED', tone: 'danger' }
  if (freshness !== 'current')
    return item.statusAtSnapshot === 'VERIFICATION_NEGATIVE' ? { status: 'VERIFICATION_NEGATIVE', tone: 'danger' } : { status: 'SNAPSHOT_EXPIRED_UNVERIFIED', tone: 'warning' }
  return { status: item.statusAtSnapshot, tone: credentialTone(item.statusAtSnapshot) }
}

// ---- encrypted device copy ----
// The reader binding is an opaque hash of tenant + actor held in sessionStorage: an offline reload in the same tab
// can open the copy; a closed tab, another user or a restart cannot until the next online session (fail-closed,
// the encrypted copy is retained). No raw tenant/actor/person identifier is stored in clear.
const readerKey = 'poseidon.offline.read-owner.v1'
const database = 'poseidon.offline.read-snapshot.v1'
const cipherLimits = { plaintextBytes: 262144, contextBytes: 2048 }
const storeLimits = { maxRecords: 1, maxEncryptedBytes: 262144 + 16 + 44, maxDeviceRecords: 32, maxDeviceEncryptedBytes: 4194304 }
const maxInvocations = 1024
type ReadKeySlot = { id: string; key: CryptoKey; invocations: number }
const digest = (v: unknown): v is string => typeof v === 'string' && /^[a-f0-9]{64}$/.test(v)

export async function rememberCrewCertificateReader(tenantId: string, actorId: string) {
  if (!isGuid(tenantId) || !isGuid(actorId)) throw new Error('reader_unavailable')
  const owner = await hash(JSON.stringify(['crew-certificate-read-owner.v1', tenantId.toLowerCase(), actorId.toLowerCase()]))
  try { sessionStorage.setItem(readerKey, owner) } catch { /* storage refused: the copy stays online-only */ }
  return owner
}
function currentReader() {
  try { const value = sessionStorage.getItem(readerKey); return digest(value) ? value : null } catch { return null }
}
const slotOf = (owner: string, vessel: string) => hash(JSON.stringify(['crew-certificate-read.v1', owner, vessel]))
const context = (owner: string, vessel: string): OfflineCipherContext => ({ tenantId: owner, actorId: owner, vesselId: vessel,
  deviceId: 'crew-certificate-read', sessionBinding: owner, policyVersion: crewCertificateOfflinePolicy, commandId: vessel })
const usable = (row: ReadKeySlot | undefined | null): row is ReadKeySlot => !!row && !!row.key && row.key.extractable === false &&
  row.key.algorithm?.name === 'AES-GCM' && Number.isSafeInteger(row.invocations)

// Reserves one encryption on the slot key, creating or rotating the key when there is none or its budget is spent.
async function sealingKey(slot: string): Promise<CryptoKey> {
  const fresh = await crypto.subtle.generateKey({ name: 'AES-GCM', length: 256 }, false, ['encrypt', 'decrypt'])
  return vault<CryptoKey>((store, done) => {
    const get = store.get(slot); get.onsuccess = () => {
      const row = get.result as ReadKeySlot | undefined
      if (usable(row) && row.invocations < maxInvocations) { store.put({ ...row, invocations: row.invocations + 1 }); done(row.key); return }
      const create = () => { store.put({ id: slot, key: fresh, invocations: 1 } satisfies ReadKeySlot); done(fresh) }
      if (row) { create(); return }
      const count = store.count(); count.onsuccess = () => { if (count.result >= 512) { store.transaction.abort(); return } create() }
    }
  })
}

export async function saveCrewCertificateSnapshot(snapshot: CrewCertificateOfflineSnapshot, owner: string) {
  if (!digest(owner)) throw new Error('reader_unavailable')
  const vessel = snapshot.vesselId.toLowerCase(), slot = await slotOf(owner, vessel)
  const key = await sealingKey(slot)
  const sealed = await sealOfflineRecord(crypto, key, context(owner, vessel), new TextEncoder().encode(JSON.stringify(snapshot)), cipherLimits)
  const store = await OfflineEncryptedRecordStore.open(indexedDB, slot, storeLimits, database)
  try {
    const existing = await store.read(vessel)
    await store.put(vessel, sealed, existing?.revision ?? null)
  } finally { store.close() }
}

export type StoredCrewCertificateSnapshot = { state: 'none' } | { state: 'locked' } | { state: 'available'; snapshot: CrewCertificateOfflineSnapshot }
// 'locked': there is no reader binding in this tab (closed tab, restart or another user) — the copy is retained but not
// opened until an online session. 'none': no copy for this reader and vessel. A damaged/foreign copy is never shown.
export async function loadCrewCertificateSnapshot(vessel: string): Promise<StoredCrewCertificateSnapshot> {
  if (!isGuid(vessel)) return { state: 'none' }
  const owner = currentReader(); if (!owner) return { state: 'locked' }
  const id = vessel.toLowerCase(), slot = await slotOf(owner, id)
  const row = await vault<ReadKeySlot | null>((store, done) => { const get = store.get(slot); get.onsuccess = () => done((get.result as ReadKeySlot | undefined) ?? null) })
  if (!usable(row)) return { state: 'none' }
  const store = await OfflineEncryptedRecordStore.open(indexedDB, slot, storeLimits, database)
  try {
    const record = await store.read(id); if (!record) return { state: 'none' }
    const bytes = await openOfflineRecord(crypto, row.key, context(owner, id), record.sealed, cipherLimits)
    return { state: 'available', snapshot: decodeCrewCertificateOfflineSnapshot(JSON.parse(new TextDecoder().decode(bytes)), id) }
  } finally { store.close() }
}
