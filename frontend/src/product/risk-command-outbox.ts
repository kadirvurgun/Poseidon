import { hash, vault } from './offline-application'
import { openOfflineRecord, sealOfflineRecord, type OfflineCipherContext } from './offline-cipher'
import { OfflineEncryptedRecordStore } from './offline-record-store'
import { isGuid } from './identifiers'
import type { RiskAttempt } from './risk-api'

// OFF-06 (RAD-001-AC3): the frozen online risk assessment command (method, path, Idempotency-Key, exact body) is sealed on
// this device BEFORE it is sent and removed only when its outcome is known. A connection loss, a reload or a closed tab
// therefore never loses it and never mints a new key: after the reload the SAME command is offered again and sent with the
// SAME Idempotency-Key, so the server answers with the receipt of the first effect instead of making a second one.
// Sealed with a nonextractable AES-GCM key bound to an opaque hash of tenant + actor + vessel (no raw identifier in clear).
// A stored command is a command whose outcome is UNKNOWN: it is never shown as saved.
const database = 'poseidon.offline.risk-outbox.v1'
const cipherLimits = { plaintextBytes: 262144, contextBytes: 2048 }
const storeLimits = { maxRecords: 8, maxEncryptedBytes: 8 * (262144 + 16 + 44), maxDeviceRecords: 64, maxDeviceEncryptedBytes: 16777216 }
const maxInvocations = 1024
type OutboxKeySlot = { id: string; key: CryptoKey; invocations: number }
export type RiskOutboxOwner = { tenantId: string; actorId: string; vesselId: string }
const usable = (row: OutboxKeySlot | undefined | null): row is OutboxKeySlot => !!row && !!row.key && row.key.extractable === false &&
  row.key.algorithm?.name === 'AES-GCM' && Number.isSafeInteger(row.invocations)
const slotOf = (o: RiskOutboxOwner) => hash(JSON.stringify(['risk-command-outbox.v1', o.tenantId.toLowerCase(), o.actorId.toLowerCase(), o.vesselId.toLowerCase()]))
const context = (slot: string, o: RiskOutboxOwner, key: string): OfflineCipherContext => ({ tenantId: slot, actorId: slot, vesselId: o.vesselId.toLowerCase(),
  deviceId: 'risk-command-outbox', sessionBinding: slot, policyVersion: 'risk-command-outbox.v1', commandId: key })
const valid = (o: RiskOutboxOwner) => isGuid(o.tenantId) && isGuid(o.actorId) && isGuid(o.vesselId)

async function sealingKey(slot: string): Promise<CryptoKey> {
  const fresh = await crypto.subtle.generateKey({ name: 'AES-GCM', length: 256 }, false, ['encrypt', 'decrypt'])
  return vault<CryptoKey>((store, done) => {
    const get = store.get(slot); get.onsuccess = () => {
      const row = get.result as OutboxKeySlot | undefined
      // The key is never rotated while it may still hold an unsent command; a spent budget refuses new seals instead.
      if (usable(row)) { if (row.invocations >= maxInvocations) { store.transaction.abort(); return } store.put({ ...row, invocations: row.invocations + 1 }); done(row.key); return }
      store.put({ id: slot, key: fresh, invocations: 1 } satisfies OutboxKeySlot); done(fresh)
    }
  })
}
async function readKey(slot: string) {
  const row = await vault<OutboxKeySlot | null>((store, done) => { const get = store.get(slot); get.onsuccess = () => done((get.result as OutboxKeySlot | undefined) ?? null) })
  return usable(row) ? row.key : null
}
function decodeAttempt(v: unknown, key: string, vessel: string): RiskAttempt {
  const a = v as Record<string, unknown>
  if (!a || typeof a !== 'object' || Object.keys(a).sort().join(',') !== 'body,key,method,path,scope' || a.key !== key || !isGuid(key) ||
    a.method !== 'POST' && a.method !== 'PUT' || typeof a.path !== 'string' || !a.path.startsWith('hse/risk-assessments') || typeof a.body !== 'string' || a.scope !== vessel)
    throw new Error('invalid_outbox_record')
  return a as unknown as RiskAttempt
}

// Durable first: called before the network attempt. Storing the same key again keeps the first body (never a second command).
export async function storeRiskAttempt(owner: RiskOutboxOwner, attempt: RiskAttempt) {
  if (!valid(owner) || attempt.scope !== owner.vesselId.toLowerCase()) throw new Error('outbox_unavailable')
  decodeAttempt(attempt, attempt.key, owner.vesselId.toLowerCase())
  const slot = await slotOf(owner), store = await OfflineEncryptedRecordStore.open(indexedDB, slot, storeLimits, database)
  try {
    if (await store.read(attempt.key)) return
    const sealed = await sealOfflineRecord(crypto, await sealingKey(slot), context(slot, owner, attempt.key), new TextEncoder().encode(JSON.stringify(attempt)), cipherLimits)
    await store.put(attempt.key, sealed, null)
  } finally { store.close() }
}
// The commands of this person on this vessel whose outcome is still unknown, oldest first.
export async function pendingRiskAttempts(owner: RiskOutboxOwner): Promise<RiskAttempt[]> {
  if (!valid(owner)) return []
  const slot = await slotOf(owner), key = await readKey(slot); if (!key) return []
  const store = await OfflineEncryptedRecordStore.open(indexedDB, slot, storeLimits, database), out: RiskAttempt[] = []
  try {
    for (const header of await store.list(storeLimits.maxRecords)) {
      const record = await store.read(header.commandId); if (!record) continue
      const bytes = await openOfflineRecord(crypto, key, context(slot, owner, header.commandId), record.sealed, cipherLimits)
      out.push(decodeAttempt(JSON.parse(new TextDecoder().decode(bytes)), header.commandId, owner.vesselId.toLowerCase()))
    }
  } finally { store.close() }
  return out
}
// Called only when the outcome is known (receipt, or a definite refusal), or on an explicit discard by the person.
export async function forgetRiskAttempt(owner: RiskOutboxOwner, attemptKey: string) {
  if (!valid(owner) || !isGuid(attemptKey)) return
  const slot = await slotOf(owner), store = await OfflineEncryptedRecordStore.open(indexedDB, slot, storeLimits, database)
  try { const record = await store.read(attemptKey); if (record) await store.remove(attemptKey, record.revision) } finally { store.close() }
}
