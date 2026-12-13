import { ApiError, request, session } from './api'
import type { components } from '../generated/api'
import { isGuid } from './identifiers'
import { hash, vault } from './offline-application'
import { openOfflineRecord, sealOfflineRecord, type OfflineCipherContext } from './offline-cipher'
import { offlineKeys, offlineInteger as integer, offlineTime as utc, invalidOffline as bad } from './offline-capture-contract'
import { OfflineEncryptedRecordStore } from './offline-record-store'
import { freezeS9Command, sendS9Command, type ContentAccess } from './s9-wpc-api'

// OFF-04 / RAD-001-AC7 "çevrimdışı doküman". The server lists ONLY the controlled document revisions in force for
// the vessel (ControlledDocumentOfflineEndpoints). Bytes come one revision at a time through the EXISTING
// classification-aware content-access record (purpose DOWNLOAD: a device copy is a stored copy) and the secure
// file bytes route; their SHA-256 is verified before anything is stored. The copy is sealed with a
// nonextractable AES-GCM key in IndexedDB (never a service-worker cache) and re-verified on every open.
// It is a reading aid only: no offline edit, acknowledgement or approval exists here.
type S = components['schemas']
export const offlineDocumentContentStates = ['INCLUDED', 'DOWNLOAD_RESTRICTED', 'OVER_QUOTA'] as const
export type OfflineDocumentContentState = typeof offlineDocumentContentStates[number]
export type OfflineDocumentItem = Omit<S['ControlledDocumentOfflineItemDto'], 'contentState'> & { contentState: OfflineDocumentContentState }
export type OfflineDocumentSnapshot = Omit<S['ControlledDocumentOfflineSnapshotDto'], 'items' | 'classification'> & {
  items: OfflineDocumentItem[]; classification: typeof snapshotClassification }
export const offlineDocumentPolicyVersion = 'controlled-document-offline-v1'
const snapshotClassification = 'ReadOnlyControlledCopy;NotAnAcknowledgementOrApproval'
const maxItems = 50, maxBytes = 32 * 1024 * 1024
const itemFields = ['documentId', 'code', 'title', 'classification', 'revision', 'effectiveFrom', 'fileId', 'mime', 'contentSha256', 'contentLength', 'contentState'] as const
const snapshotFields = ['vesselId', 'policyVersion', 'snapshotAt', 'notAfter', 'maxItems', 'maxContentBytes', 'itemCount', 'contentBytes', 'omittedCount', 'truncated', 'items', 'classification'] as const
// A generated schema change requires an explicit review of these runtime field boundaries.
void ({ documentId: true, code: true, title: true, classification: true, revision: true, effectiveFrom: true, fileId: true, mime: true, contentSha256: true,
  contentLength: true, contentState: true } satisfies Record<keyof S['ControlledDocumentOfflineItemDto'], true>)
void ({ vesselId: true, policyVersion: true, snapshotAt: true, notAfter: true, maxItems: true, maxContentBytes: true, itemCount: true, contentBytes: true,
  omittedCount: true, truncated: true, items: true, classification: true } satisfies Record<keyof S['ControlledDocumentOfflineSnapshotDto'], true>)
const text = (v: unknown, max: number): v is string => typeof v === 'string' && v.length > 0 && v.length <= max && !/\p{Cc}/u.test(v)
const sha = (v: unknown): v is string => typeof v === 'string' && /^[0-9A-Fa-f]{64}$/.test(v)

function decodeItem(v: unknown, snapshotAt: number): OfflineDocumentItem {
  if (!offlineKeys(v, itemFields) || !isGuid(v.documentId) || !isGuid(v.fileId) || !text(v.code, 64) || !text(v.title, 200) ||
    !['INTERNAL', 'CONFIDENTIAL', 'RESTRICTED'].includes(v.classification as string) || !integer(v.revision, 1, Number.MAX_SAFE_INTEGER) ||
    !utc(v.effectiveFrom) || Date.parse(v.effectiveFrom) > snapshotAt || !text(v.mime, 32) || !sha(v.contentSha256) ||
    !integer(v.contentLength, 1, maxBytes) || !offlineDocumentContentStates.includes(v.contentState as OfflineDocumentContentState)) return bad()
  return { ...(v as OfflineDocumentItem), documentId: (v.documentId as string).toLowerCase(), fileId: (v.fileId as string).toLowerCase(), contentSha256: (v.contentSha256 as string).toUpperCase() }
}

// Strict closed decoder: an unknown field, a future effective date, an over-quota total or a hidden truncation is refused.
export function decodeOfflineDocumentSnapshot(v: unknown, vessel: string): OfflineDocumentSnapshot {
  if (!isGuid(vessel) || !offlineKeys(v, snapshotFields) || typeof v.vesselId !== 'string' || v.vesselId.toLowerCase() !== vessel.toLowerCase() ||
    v.policyVersion !== offlineDocumentPolicyVersion || v.classification !== snapshotClassification ||
    !utc(v.snapshotAt) || !utc(v.notAfter) || Date.parse(v.notAfter) <= Date.parse(v.snapshotAt) ||
    !integer(v.maxItems, 1, maxItems) || !integer(v.maxContentBytes, 1, maxBytes) || !Array.isArray(v.items) || v.items.length > (v.maxItems as number) ||
    v.itemCount !== v.items.length || !integer(v.contentBytes, 0, v.maxContentBytes as number) || !integer(v.omittedCount, 0, Number.MAX_SAFE_INTEGER) ||
    typeof v.truncated !== 'boolean') return bad()
  const at = Date.parse(v.snapshotAt as string)
  const items = v.items.map(x => decodeItem(x, at))
  const included = items.filter(x => x.contentState === 'INCLUDED').reduce((sum, x) => sum + x.contentLength, 0)
  if (new Set(items.map(x => x.documentId)).size !== items.length || included !== v.contentBytes ||
    v.truncated !== ((v.omittedCount as number) > 0 || items.some(x => x.contentState === 'OVER_QUOTA'))) return bad()
  return { ...(v as unknown as OfflineDocumentSnapshot), vesselId: vessel.toLowerCase(), items }
}

const snapshotPath = (vessel: string) => `vessels/${vessel}/controlled-documents/offline-snapshot`
export async function fetchOfflineDocumentSnapshot(vessel: string, signal: AbortSignal) {
  if (!isGuid(vessel)) return bad()
  return decodeOfflineDocumentSnapshot(await request<unknown>(snapshotPath(vessel), signal), vessel)
}

export async function sha256Hex(bytes: Uint8Array<ArrayBuffer>) {
  return Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256', bytes)), b => b.toString(16).padStart(2, '0')).join('').toUpperCase()
}

// Bytes through the existing access record + capability. The access answer must name exactly this revision and
// hash, and the received bytes must match length and SHA-256; anything else is refused before storage.
export async function downloadVerifiedRevision(vessel: string, item: OfflineDocumentItem, csrf: string, signal: AbortSignal) {
  if (item.contentState !== 'INCLUDED') throw new ApiError(403, 'document_download_restricted')
  const access = await sendS9Command<ContentAccess>(freezeS9Command('POST',
    `vessels/${vessel}/controlled-documents/${item.documentId}/revisions/${item.revision}/content-access`, { purpose: 'DOWNLOAD' }), csrf, signal)
  if (!access || access.documentId?.toLowerCase() !== item.documentId || access.revision !== item.revision || access.fileId?.toLowerCase() !== item.fileId ||
    typeof access.contentSha256 !== 'string' || access.contentSha256.toUpperCase() !== item.contentSha256 || typeof access.capability !== 'string')
    throw new ApiError(409, 'offline_copy_mismatch')
  const response = await fetch(`/api/v1/vessels/${vessel}/files/${item.fileId}/bytes`, { credentials: 'same-origin', cache: 'no-store', signal,
    headers: { 'X-File-Capability': access.capability } })
  if (!response.ok) throw new ApiError(response.status, response.status === 403 ? 'document_download_restricted' : 'file_bytes_unavailable')
  const bytes = new Uint8Array(await response.arrayBuffer())
  if (bytes.byteLength !== item.contentLength || await sha256Hex(bytes) !== item.contentSha256) throw new ApiError(409, 'offline_copy_hash_mismatch')
  return { bytes, attribution: typeof access.attribution === 'string' ? access.attribution.slice(0, 400) : '' }
}

// Presentation of the stored copy. "valid" is only "last synchronized copy within its window", never "current":
// after notAfter it is expired; a device clock earlier than the server snapshot time is suspect (never current).
export type OfflineCopyWindow = 'valid' | 'expired' | 'clockSuspect'
export function offlineCopyWindow(snapshot: Pick<OfflineDocumentSnapshot, 'snapshotAt' | 'notAfter'>, now = Date.now()): OfflineCopyWindow {
  const at = Date.parse(snapshot.snapshotAt), until = Date.parse(snapshot.notAfter)
  if (!Number.isFinite(at) || !Number.isFinite(until) || !Number.isFinite(now)) return 'clockSuspect'
  if (now < at - 5 * 60_000) return 'clockSuspect'
  return now > until ? 'expired' : 'valid'
}

// Back online: compare the stored revision with what the server lists in force NOW. Unknown (no server answer)
// is never shown as current; a document the server no longer lists in force is withdrawn from this reader.
export type OfflineDocumentFreshness = 'current' | 'stale' | 'withdrawn' | 'unknown'
export function offlineDocumentFreshness(stored: { documentId: string; revision: number }, server: OfflineDocumentSnapshot | null): OfflineDocumentFreshness {
  if (!server) return 'unknown'
  const live = server.items.find(x => x.documentId === stored.documentId)
  if (!live) return 'withdrawn'
  return live.revision > stored.revision ? 'stale' : live.revision === stored.revision ? 'current' : 'unknown'
}

export type StoredOfflineDocument = { documentId: string; revision: number; contentSha256: string; contentLength: number; mime: string; attribution: string }
// QA finding 6: an INCLUDED revision this device could not store is recorded explicitly, never silently omitted and never
// presented as a current copy. The reason is a closed code for the UI, never server text.
export const offlineDocumentNotStoredReasons = ['ACCESS_REFUSED', 'NOT_FOUND', 'INTEGRITY_MISMATCH', 'REFUSED', 'SERVER_ERROR', 'STORAGE_FAILED'] as const
export type OfflineDocumentNotStoredReason = typeof offlineDocumentNotStoredReasons[number]
export type NotStoredOfflineDocument = { documentId: string; revision: number; state: 'NOT_STORED'; reason: OfflineDocumentNotStoredReason }
export type OfflineDocumentShelfState = { snapshot: OfflineDocumentSnapshot; stored: StoredOfflineDocument[]; notStored: NotStoredOfflineDocument[] }

// Per-item refusal from a server that answered (the item becomes NOT_STORED, the rest of the sync continues) versus a
// transport/session failure (null: the whole sync is abandoned and the previous shelf is kept). A fetch TypeError
// (link dropped), an abort, a 401 and gateway/timeout/throttle answers say nothing about this one revision.
export function offlineDocumentItemFailure(error: unknown): OfflineDocumentNotStoredReason | null {
  if (!(error instanceof ApiError) || error.status < 400 || [401, 407, 408, 429, 502, 503, 504].includes(error.status)) return null
  if (error.status === 403) return 'ACCESS_REFUSED'
  if (error.status === 404 || error.status === 410) return 'NOT_FOUND'
  if (error.status === 409) return 'INTEGRITY_MISMATCH'
  return error.status >= 500 ? 'SERVER_ERROR' : 'REFUSED'
}
type Identity = { tenantId: string; actorId: string }
type Slot = { id: string; key: CryptoKey; invocations: number }
const database = 'poseidon.offline.controlled-documents.v1'
const metaId = '00000000-0000-4000-8000-0000000000d0'
const limits = { plaintextBytes: maxBytes, contextBytes: 4096 }
const quotas = { maxRecords: maxItems + 2, maxEncryptedBytes: maxBytes + 2 * 1024 * 1024, maxDeviceRecords: 512, maxDeviceEncryptedBytes: 128 * 1024 * 1024 }

// The signed-in identity verified ONLINE in this tab (memory only, never persisted): an offline in-app navigation can
// reopen the copy, a cold offline restart cannot (RAD gap §7.3 restart authority stays fail-closed until decided).
let verifiedIdentity: Identity | null = null
export function rememberOfflineIdentity(value: Identity | null) { verifiedIdentity = value && isGuid(value.tenantId) && isGuid(value.actorId) ? { ...value } : null }
export function offlineIdentity() { return verifiedIdentity }

export class ControlledDocumentShelf {
  private closed = false
  private constructor(private identity: Identity, readonly vessel: string, private slot: Slot, private store: OfflineEncryptedRecordStore) {}
  // Opening needs a slot bound to tenant + actor + vessel; no enrollment exists for a read-only copy, so the device key
  // is created on first use exactly like the tug operations queue.
  static async open(identity: Identity, vessel: string) {
    if (!isGuid(identity.tenantId) || !isGuid(identity.actorId) || !isGuid(vessel)) return bad()
    const v = vessel.toLowerCase()
    const id = await hash(JSON.stringify(['controlled-documents-offline-v1', identity.tenantId.toLowerCase(), identity.actorId.toLowerCase(), v]))
    let slot = await vault<Slot | null>((s, done) => { const q = s.get(id); q.onsuccess = () => done((q.result as Slot | undefined) ?? null) })
    if (!slot) {
      const key = await crypto.subtle.generateKey({ name: 'AES-GCM', length: 256 }, false, ['encrypt', 'decrypt'])
      slot = await vault<Slot>((s, done) => { const row = { id, key, invocations: 0 }; s.put(row); done(row) })
    }
    if (!slot.key || slot.key.extractable) throw new Error('key_lost_data_retained')
    const store = await OfflineEncryptedRecordStore.open(indexedDB, id, quotas, database)
    return new ControlledDocumentShelf(identity, v, slot, store)
  }
  private aad(recordId: string): OfflineCipherContext {
    return { tenantId: this.identity.tenantId, actorId: this.identity.actorId, vesselId: this.vessel, deviceId: this.slot.id,
      sessionBinding: `controlled-documents/${this.vessel}`, policyVersion: offlineDocumentPolicyVersion, commandId: recordId }
  }
  private requireOpen() { if (this.closed) throw new Error('shelf_closed') }
  private async write(recordId: string, plaintext: Uint8Array<ArrayBuffer>) {
    this.requireOpen()
    await vault<void>((s, done) => { const q = s.get(this.slot.id); q.onsuccess = () => { const row = q.result as Slot | undefined
      if (!row || row.invocations >= 1_000_000) { s.transaction.abort(); return } s.put({ ...row, invocations: row.invocations + 1 }); done(undefined) } })
    const sealed = await sealOfflineRecord(crypto, this.slot.key, this.aad(recordId), plaintext, limits)
    const current = await this.store.read(recordId)
    return this.store.put(recordId, sealed, current?.revision ?? null)
  }
  private async open(recordId: string) {
    this.requireOpen()
    const stored = await this.store.read(recordId)
    return stored ? openOfflineRecord(crypto, this.slot.key, this.aad(recordId), stored.sealed, limits) : null
  }
  async read(): Promise<OfflineDocumentShelfState | null> {
    const plain = await this.open(metaId)
    if (!plain) return null
    const value: unknown = JSON.parse(new TextDecoder().decode(plain))
    // 'notStored' is optional so a shelf written before QA finding 6 still opens (it had no partial outcome).
    if (!offlineKeys(value, ['snapshot', 'stored'], ['notStored']) || !Array.isArray(value.stored) ||
      (value.notStored !== undefined && !Array.isArray(value.notStored))) return bad()
    const snapshot = decodeOfflineDocumentSnapshot(value.snapshot, this.vessel)
    const stored = value.stored.map(x => {
      if (!offlineKeys(x, ['documentId', 'revision', 'contentSha256', 'contentLength', 'mime', 'attribution']) || !isGuid(x.documentId) ||
        !integer(x.revision, 1, Number.MAX_SAFE_INTEGER) || !sha(x.contentSha256) || !integer(x.contentLength, 1, maxBytes) || !text(x.mime, 32) ||
        typeof x.attribution !== 'string' || x.attribution.length > 400) return bad()
      return x as StoredOfflineDocument
    })
    const notStored = ((value.notStored ?? []) as unknown[]).map(x => {
      if (!offlineKeys(x, ['documentId', 'revision', 'state', 'reason']) || !isGuid(x.documentId) || !integer(x.revision, 1, Number.MAX_SAFE_INTEGER) ||
        x.state !== 'NOT_STORED' || !offlineDocumentNotStoredReasons.includes(x.reason as OfflineDocumentNotStoredReason)) return bad()
      return x as NotStoredOfflineDocument
    })
    if (notStored.some(x => stored.some(y => y.documentId === x.documentId))) return bad()
    return { snapshot, stored, notStored }
  }
  // Decrypt and re-verify: a copy whose bytes no longer match the recorded SHA-256 is never shown.
  async content(document: StoredOfflineDocument) {
    const bytes = await this.open(document.documentId)
    if (!bytes || bytes.byteLength !== document.contentLength || await sha256Hex(bytes) !== document.contentSha256.toUpperCase())
      throw new ApiError(409, 'offline_copy_hash_mismatch')
    return bytes
  }
  // Online, explicit user action: fetch the in-force list, download only changed revisions (each through an attributed
  // access record), verify, then store. Outcome is per item (QA finding 6), in three phases:
  //  1. Network: every changed revision is downloaded and SHA-verified into memory. A per-item refusal from a server
  //     that answered (403/404/409/...) records that item NOT_STORED and continues. A transport failure (link dropped,
  //     abort, 401, gateway timeout) throws before anything is written, so the previous shelf - its bytes AND its
  //     meta record with the OLD sync time - stays exactly as it was.
  //  2. Local: verified bytes are written one record per document. A failed write marks that item STORAGE_FAILED.
  //     (Should the tab die here, the old meta still names the old revision/SHA, so content() refuses an overwritten
  //     record rather than show it under the wrong label: fail-closed. Separate per-revision records would keep the old
  //     shelf fully readable, but would need room for two full sets and break the 32 MiB device quota.)
  //  3. The meta record (snapshot + stored + notStored) is ONE sealed put, i.e. all-or-nothing. It lists as stored only
  //     the revisions whose verified bytes this device actually holds, so the new snapshot time never vouches for bytes
  //     that are missing: everything else is explicitly NOT_STORED.
  // Finally copies no longer referenced (superseded, withdrawn, not stored) are removed; best-effort, as the meta record
  // already no longer references them and they cannot be opened through the shelf.
  async synchronize(signal: AbortSignal, onProgress?: (done: number, total: number) => void): Promise<OfflineDocumentShelfState> {
    this.requireOpen()
    const user = await session(signal)
    if (!user.authenticated || user.tenantId !== this.identity.tenantId || user.actorId !== this.identity.actorId || !user.csrfToken) throw new ApiError(403)
    const snapshot = await fetchOfflineDocumentSnapshot(this.vessel, signal)
    const previous = await this.read().catch(() => null)
    const wanted = snapshot.items.filter(x => x.contentState === 'INCLUDED')
    const fetched = new Map<string, { bytes: Uint8Array<ArrayBuffer>; attribution: string }>()
    const failed = new Map<string, OfflineDocumentNotStoredReason>()
    const kept = new Map<string, StoredOfflineDocument>()
    let done = 0
    for (const item of wanted) {
      const candidate = previous?.stored.find(x => x.documentId === item.documentId && x.revision === item.revision && x.contentSha256.toUpperCase() === item.contentSha256)
      if (candidate && await this.content(candidate).then(() => true, () => false)) kept.set(item.documentId, candidate)
      else {
        try { fetched.set(item.documentId, await downloadVerifiedRevision(this.vessel, item, user.csrfToken, signal)) }
        catch (error) {
          const reason = offlineDocumentItemFailure(error)
          if (reason === null || signal.aborted) throw error
          failed.set(item.documentId, reason)
        }
      }
      onProgress?.(++done, wanted.length)
    }
    if (signal.aborted) throw new Error('synchronization_aborted')
    for (const [documentId, value] of fetched) {
      try { await this.write(documentId, value.bytes) } catch { fetched.delete(documentId); failed.set(documentId, 'STORAGE_FAILED') }
    }
    const stored: StoredOfflineDocument[] = [], notStored: NotStoredOfflineDocument[] = []
    for (const item of wanted) {
      const attribution = fetched.get(item.documentId)?.attribution ?? kept.get(item.documentId)?.attribution
      if (attribution === undefined) notStored.push({ documentId: item.documentId, revision: item.revision, state: 'NOT_STORED', reason: failed.get(item.documentId) ?? 'STORAGE_FAILED' })
      else stored.push({ documentId: item.documentId, revision: item.revision, contentSha256: item.contentSha256, contentLength: item.contentLength, mime: item.mime, attribution })
    }
    await this.write(metaId, new TextEncoder().encode(JSON.stringify({ snapshot, stored, notStored })))
    // A copy the server no longer lists in force for this reader (or one that could not be refreshed) is removed during
    // this authorized sync only.
    try {
      for (const header of await this.store.listRetained(quotas.maxRecords))
        if (header.commandId !== metaId && !stored.some(x => x.documentId === header.commandId))
          await this.store.remove(header.commandId, header.revision).catch(() => undefined)
    } catch { /* unreferenced records are unreachable through the shelf; the next sync retries the cleanup */ }
    return { snapshot, stored, notStored }
  }
  close() { if (!this.closed) { this.closed = true; this.store.close() } }
}
