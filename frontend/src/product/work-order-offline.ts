import { ApiError, request, session } from './api'
import { isGuid } from './identifiers'
import { base64, hash, vault, prepareOfflineShell, type KeySlot } from './offline-application'
import { openOfflineRecord, sealOfflineRecord } from './offline-cipher'
import { OfflineEncryptedRecordStore } from './offline-record-store'
import { maxSyncOperations, reconcileOperations, type SyncState } from './sync-operations'
import { offlineKeys as exact, offlineInteger as integer, offlineTime as utc } from './offline-capture-contract'
import { validEvidence, executionStates, evidenceKinds, type Evidence, type EvidenceKind, type ExecutionState } from './work-order-execution-api'
import { envelopeRefusal, OfflineRefusedError, refusalGuard, type OfflineRefusalCode } from './offline-refusal'
import { OfflineLeaseClock, type OfflineLeaseState } from './offline-lease-clock'

// DEV-057 / T-S8-006 work order offline execution evidence. Same protocol as the shared offline
// application (DEV-033..035): server-owned enrollment, nonextractable AES-GCM sealed IndexedDB records,
// P-256 key proof, signed idempotent replay and DEV-034 reconnect reconciliation. Only evidence capture
// is offline; release/start/submit/verify/close remain online human/server commands.
export const workOrderOfflineOperation = 'work-order.execution-evidence.v1'
// OFF-07 (RAD-001-AC5): "completed locally". Replayed only as a completion request pending review: it never moves the
// execution state (no Completed/Verified/Effective, D-STATE-01 open) and is never displayed as completed or verified.
export const workOrderCompletionOperation = 'work-order.completion-request.v1'
export type WorkOrderOfflineOperation = typeof workOrderOfflineOperation | typeof workOrderCompletionOperation
const operations: readonly string[] = [workOrderOfflineOperation, workOrderCompletionOperation]
const bad = (): never => { throw new ApiError(502, 'invalid_work_order_offline_contract') }
const digest = (v: unknown) => typeof v === 'string' && /^[A-F0-9]{64}$/.test(v)
export type SpareOption = { id: string; revision: number; partNumber: string; name: string; unit: string }
export type WorkOrderOfflineContext = { id: string; tenantId: string; actorId: string; vesselId: string; workOrderId: string; deviceId: string; keyId: string; challenge: string
  policyVersion: string; policyDigest: string; authorityDigest: string; sourceVersion: string; operation: string; allowedParts: string[]; baseVersion: number; baseRevision: number
  baseEvidence: Evidence; state: ExecutionState; requiredEvidence: EvidenceKind[] | null; workOrderFields: Record<string, { state: string; value: string | null }>; spareOptions: SpareOption[]
  serverTime: string; expiresAt: string; retainUntil: string; maxRecords: number; maxEncryptedBytes: number; maxDeviceRecords: number; maxDeviceEncryptedBytes: number
  completionRequestAllowed: boolean }
export type WorkOrderCapture = { commandId: string; workOrderId: string; keyId: string; deviceId: string; policyVersion: string; policyDigest: string; sourceVersion: string; operation: string
  baseVersion: number; capturedAt: string; offsetMinutes: number; evidence: Evidence | null; parentCommandId?: string; expectedServerVersion?: number; choice?: 'keepServer' | 'useCaptured'
  reasonCode?: 'CURRENT_SERVER_RETAINED' | 'INPUT_CORRECTED'; predecessorCommandId?: string }
export type WorkOrderOfflineOutcome = { commandId: string; result: 'Committed' | 'MaterialConflict' | 'ServerRetained' | 'CompletionRequested'; workOrderId: string; baseVersion: number
  serverVersion: number; revision: number; parentCommandId: string | null; receivedAt: string }
// OFF-07 QA #1: a completion statement whose named predecessor (the device's earlier evidence capture) was refused or discarded
// on this device can never be recorded by the server (409 offline_predecessor_pending forever). It is marked terminal on the
// device with this code (same code as the OFF-05/06 chained records), never re-sent, and kept for an explicit discard.
export const workOrderPredecessorUnavailable = 'offline_predecessor_unavailable' as const
export type WorkOrderPending = { commandId: string; revision: number; body: string; outcome?: WorkOrderOfflineOutcome; refusal?: OfflineRefusalCode
  rejected?: typeof workOrderPredecessorUnavailable }
export type WorkOrderConflict = { commandId: string; enrollmentId: string; workOrderId: string; currentVersion: number; base: Evidence; captured: Evidence; server: Evidence
  choices: ('keepServer' | 'useCaptured')[]; resolved: WorkOrderOfflineOutcome | null; operation: WorkOrderOfflineOperation; currentState: ExecutionState }

export function decodeWorkOrderOfflineContext(v: unknown, vessel: string, workOrder: string): WorkOrderOfflineContext {
  if (!exact(v, ['id', 'tenantId', 'actorId', 'vesselId', 'workOrderId', 'deviceId', 'keyId', 'challenge', 'policyVersion', 'policyDigest', 'authorityDigest', 'sourceVersion', 'operation',
    'allowedParts', 'baseVersion', 'baseRevision', 'baseEvidence', 'state', 'requiredEvidence', 'workOrderFields', 'spareOptions', 'serverTime', 'expiresAt', 'retainUntil', 'maxRecords',
    'maxEncryptedBytes', 'maxDeviceRecords', 'maxDeviceEncryptedBytes', 'completionRequestAllowed']) || v.vesselId !== vessel || typeof v.completionRequestAllowed !== 'boolean' || v.workOrderId !== workOrder ||
    ['id', 'tenantId', 'actorId', 'deviceId', 'keyId'].some(k => !isGuid(v[k])) || typeof v.challenge !== 'string' || !/^[A-Za-z0-9+/]{43}=$/.test(v.challenge) ||
    typeof v.policyVersion !== 'string' || v.policyVersion.length < 1 || v.policyVersion.length > 80 || !digest(v.policyDigest) || !digest(v.authorityDigest) ||
    typeof v.sourceVersion !== 'string' || v.operation !== workOrderOfflineOperation || !Array.isArray(v.allowedParts) || v.allowedParts.length !== 5 ||
    !integer(v.baseVersion, 1, 4294967295) || !integer(v.baseRevision, 1, Number.MAX_SAFE_INTEGER) || !validEvidence(v.baseEvidence) ||
    !executionStates.includes(v.state as ExecutionState) || !(v.requiredEvidence === null || Array.isArray(v.requiredEvidence) && v.requiredEvidence.every(k => evidenceKinds.includes(k as EvidenceKind))) ||
    !v.workOrderFields || typeof v.workOrderFields !== 'object' || !Array.isArray(v.spareOptions) || v.spareOptions.length > 200 ||
    v.spareOptions.some(s => !exact(s, ['id', 'revision', 'partNumber', 'name', 'unit']) || !isGuid(s.id) || !integer(s.revision, 1, Number.MAX_SAFE_INTEGER) ||
      typeof s.partNumber !== 'string' || typeof s.name !== 'string' || typeof s.unit !== 'string') ||
    !utc(v.serverTime) || !utc(v.expiresAt) || !utc(v.retainUntil) || Date.parse(v.expiresAt) <= Date.parse(v.serverTime) || Date.parse(v.retainUntil) < Date.parse(v.expiresAt) ||
    !integer(v.maxRecords, 2, 128) || !integer(v.maxEncryptedBytes, 131072, 4194304) || !integer(v.maxDeviceRecords, v.maxRecords, 512) || !integer(v.maxDeviceEncryptedBytes, v.maxEncryptedBytes, 16777216)) return bad()
  return v as WorkOrderOfflineContext
}
export function decodeWorkOrderCapture(v: unknown, c: WorkOrderOfflineContext, id: string): WorkOrderCapture {
  if (!exact(v, ['commandId', 'workOrderId', 'keyId', 'deviceId', 'policyVersion', 'policyDigest', 'sourceVersion', 'operation', 'baseVersion', 'capturedAt', 'offsetMinutes', 'evidence'],
    ['parentCommandId', 'expectedServerVersion', 'choice', 'reasonCode', 'predecessorCommandId']) || v.commandId !== id || !isGuid(id) || v.workOrderId !== c.workOrderId || v.keyId !== c.keyId ||
    v.deviceId !== c.deviceId || v.policyVersion !== c.policyVersion || v.policyDigest !== c.policyDigest || v.sourceVersion !== c.sourceVersion || !operations.includes(String(v.operation)) ||
    !utc(v.capturedAt) || !integer(v.offsetMinutes, -840, 840) ||
    // OFF-07: only a first-hand completion statement names its device predecessor (an earlier evidence capture).
    Object.hasOwn(v, 'predecessorCommandId') && (v.operation !== workOrderCompletionOperation || v.parentCommandId !== undefined || !isGuid(v.predecessorCommandId) || v.predecessorCommandId === id) ||
    (v.parentCommandId === undefined ? v.baseVersion !== c.baseVersion || (v.operation === workOrderCompletionOperation ? v.evidence !== null : !validEvidence(v.evidence)) ||
        ['expectedServerVersion', 'choice', 'reasonCode'].some(k => Object.hasOwn(v, k))
      : !isGuid(v.parentCommandId) || v.parentCommandId === id || !integer(v.baseVersion, 1, 4294967295) || v.expectedServerVersion !== v.baseVersion || v.evidence !== null ||
        !['keepServer', 'useCaptured'].includes(String(v.choice)) || v.reasonCode !== (v.choice === 'keepServer' ? 'CURRENT_SERVER_RETAINED' : 'INPUT_CORRECTED'))) return bad()
  return v as WorkOrderCapture
}
export function decodeWorkOrderOutcome(v: unknown, workOrder: string, capture?: WorkOrderCapture): WorkOrderOfflineOutcome {
  if (!exact(v, ['commandId', 'result', 'workOrderId', 'baseVersion', 'serverVersion', 'revision', 'parentCommandId', 'receivedAt']) || !isGuid(v.commandId) || v.workOrderId !== workOrder ||
    !['Committed', 'MaterialConflict', 'ServerRetained', 'CompletionRequested'].includes(String(v.result)) || !integer(v.baseVersion, 1, 4294967295) || !integer(v.serverVersion, 1, 4294967295) ||
    !integer(v.revision, 1, Number.MAX_SAFE_INTEGER) || v.result === 'ServerRetained' && v.parentCommandId === null || v.parentCommandId !== null && !isGuid(v.parentCommandId) || !utc(v.receivedAt) ||
    capture && (v.commandId !== capture.commandId || v.baseVersion !== capture.baseVersion || v.parentCommandId !== (capture.parentCommandId ?? null) ||
      // A completion statement is only ever recorded as a request (never Committed evidence); evidence never becomes a request.
      (capture.operation === workOrderCompletionOperation ? v.result === 'Committed' : v.result === 'CompletionRequested'))) return bad()
  return v as WorkOrderOfflineOutcome
}
export function decodeWorkOrderConflict(v: unknown, c: WorkOrderOfflineContext, id: string): WorkOrderConflict {
  if (!exact(v, ['commandId', 'enrollmentId', 'workOrderId', 'currentVersion', 'base', 'captured', 'server', 'choices', 'resolved', 'operation', 'currentState']) || v.commandId !== id || v.enrollmentId !== c.id ||
    !operations.includes(String(v.operation)) || !executionStates.includes(v.currentState as ExecutionState) ||
    v.operation === workOrderCompletionOperation && v.currentState !== 'IN_PROGRESS' && Array.isArray(v.choices) && v.choices.includes('useCaptured') ||
    v.workOrderId !== c.workOrderId || !integer(v.currentVersion, 1, 4294967295) || ![v.base, v.captured, v.server].every(validEvidence) || !Array.isArray(v.choices) || v.choices.length > 2 ||
    v.choices.some(x => !['keepServer', 'useCaptured'].includes(String(x))) || new Set(v.choices).size !== v.choices.length || v.resolved !== null && v.choices.length !== 0) return bad()
  if (v.resolved !== null) { const resolved = decodeWorkOrderOutcome(v.resolved, c.workOrderId); if (resolved.parentCommandId !== id || resolved.result === 'MaterialConflict') return bad() }
  return v as WorkOrderConflict
}
// Pending = captured and not yet terminally recorded. A conflict stays pending until a same-context
// child records Committed/ServerRetained; malformed rows conservatively remain pending.
export function projectWorkOrderQueue(rows: readonly WorkOrderPending[]) {
  const resolved = new Set(rows.flatMap(row => { try { const body = JSON.parse(row.body) as { parentCommandId?: string }
    return row.outcome && row.outcome.result !== 'MaterialConflict' && body.parentCommandId ? [body.parentCommandId] : [] } catch { return [] } }))
  // OFF-01: a refused capture is neither pending nor committed; it waits for an explicit keep/discard.
  // OFF-07 QA #1: a completion marked predecessor-unavailable is terminal like a refusal (listed for an explicit discard).
  return { resolved, completions: completionRows(rows, resolved), pending: rows.filter(row => !row.outcome && !row.refusal && !row.rejected || row.outcome?.result === 'MaterialConflict' && !resolved.has(row.commandId)).length,
    refused: rows.filter(row => !!row.refusal).map(row => row.commandId), rejected: rows.filter(row => !!row.rejected).map(row => row.commandId),
    conflicts: rows.filter(row => row.outcome?.result === 'MaterialConflict' && !resolved.has(row.commandId)).map(row => row.commandId) }
}

const bodyOf = (row: WorkOrderPending): Partial<WorkOrderCapture> => { try { return JSON.parse(row.body) as Partial<WorkOrderCapture> } catch { return {} } }
export const isCompletionRow = (row: WorkOrderPending) => bodyOf(row).operation === workOrderCompletionOperation
// OFF-07 display state of a completion statement on this device. None of these is "completed" or "verified":
// - pendingSync: sealed on the device, not yet sent ("Completed – pending sync");
// - requested: the server recorded a completion REQUEST pending review ("Completion requested – awaiting review");
// - conflict: the work order moved on the server; an explicit human choice is needed;
// - withdrawn: the human kept the server record, no request exists; refused: terminal server refusal (OFF-01);
// - stale: never sent, the earlier evidence it relied on was refused or discarded on this device (OFF-07 QA #1).
export type CompletionDisplay = 'pendingSync' | 'requested' | 'conflict' | 'withdrawn' | 'refused' | 'stale'
export function completionDisplay(row: WorkOrderPending, resolved: ReadonlySet<string> = new Set()): CompletionDisplay {
  if (row.refusal) return 'refused'
  if (row.rejected) return 'stale'
  if (!row.outcome) return 'pendingSync'
  if (row.outcome.result === 'CompletionRequested') return 'requested'
  if (row.outcome.result === 'ServerRetained') return 'withdrawn'
  return resolved.has(row.commandId) ? 'withdrawn' : 'conflict'
}
function completionRows(rows: readonly WorkOrderPending[], resolved: ReadonlySet<string>) {
  // A resolution child (parentCommandId) is shown through its parent's line: requested or withdrawn.
  const children = new Map(rows.flatMap(row => { const body = bodyOf(row); return isCompletionRow(row) && body.parentCommandId && row.outcome ? [[body.parentCommandId, row] as const] : [] }))
  return rows.filter(row => isCompletionRow(row) && !bodyOf(row).parentCommandId).map(row => {
    const child = children.get(row.commandId), effective = child ?? row
    const display = child ? completionDisplay(child) : completionPredecessorUnavailable(row, rows) ? 'stale' : completionDisplay(row, resolved)
    // The execution revision a recorded request was made against (lets a later return to IN_PROGRESS free a new statement).
    return { commandId: row.commandId, capturedAt: bodyOf(row).capturedAt ?? '', display, ...(display === 'requested' && effective.outcome ? { requestRevision: effective.outcome.revision } : {}) }
  }).sort((a, b) => a.capturedAt.localeCompare(b.capturedAt))
}
// OFF-07 QA #1: an unsent first-hand completion statement whose named predecessor is no longer live on this device (refused,
// marked unavailable, or discarded) can never be recorded; it must not wait forever.
export function completionPredecessorUnavailable(row: WorkOrderPending, rows: readonly WorkOrderPending[]) {
  const id = bodyOf(row).predecessorCommandId
  if (!isCompletionRow(row) || !id || row.outcome || row.refusal) return false
  const predecessor = rows.find(r => r.commandId === id)
  return !predecessor || !!predecessor.refusal || !!predecessor.rejected
}
// The device's latest evidence capture (incl. an explicit resolution) that was not refused: the completion statement is
// made after it, so the server judges the completion against what that capture left behind (never against an older base).
export function completionPredecessor(rows: readonly WorkOrderPending[]): string | undefined {
  return rows.filter(row => !isCompletionRow(row) && !row.refusal && !row.rejected).map(row => ({ id: row.commandId, at: bodyOf(row).capturedAt ?? '' }))
    .sort((a, b) => a.at.localeCompare(b.at) || a.id.localeCompare(b.id)).at(-1)?.id
}
// Whether a new completion statement may be made: none is waiting, requested or in conflict (a refused, stale or withdrawn one
// does not count). OFF-07 QA #6: a recorded request no longer blocks once the online execution is IN_PROGRESS at a newer
// revision (e.g. submitted and returned): the server records the new statement as a material conflict first and only an
// explicit human "request against the current record" makes it a second request pending review. Without a known online
// execution (offline) a recorded request keeps blocking.
export function canMarkCompleted(rows: readonly WorkOrderPending[], current?: { state: ExecutionState | null; revision: number }) {
  const { completions } = projectWorkOrderQueue(rows)
  const superseded = (requestRevision?: number) => current?.state === 'IN_PROGRESS' && requestRevision !== undefined && requestRevision < current.revision
  return !completions.some(c => c.display === 'pendingSync' || c.display === 'conflict' || c.display === 'requested' && !superseded(c.requestRevision))
}
// Replay order: evidence before completion statements, each in capture order, so a named predecessor is recorded first.
export function replayOrder(rows: readonly WorkOrderPending[]) {
  return [...rows].sort((a, b) => Number(isCompletionRow(a)) - Number(isCompletionRow(b)) || (bodyOf(a).capturedAt ?? '').localeCompare(bodyOf(b).capturedAt ?? ''))
}

type WorkOrderInventory = { items: { id: string; expiresAt: string; retainUntil: string; revokedAt: string | null; policyVersion: string }[] }
const limits = { plaintextBytes: 1048576, contextBytes: 4096 }
const database = 'poseidon.offline.work-order.v1'
export const workOrderOfflineRoot = (vessel: string, workOrder: string, suffix = '') => {
  if (!isGuid(vessel) || !isGuid(workOrder)) return bad()
  return `work-order-offline/${workOrder}${suffix}?vesselId=${vessel}`
}
const slotOf = (c: Pick<WorkOrderOfflineContext, 'tenantId' | 'actorId' | 'vesselId' | 'workOrderId' | 'id' | 'deviceId' | 'keyId' | 'policyDigest' | 'authorityDigest' | 'sourceVersion'>) =>
  hash(JSON.stringify(['work-order-evidence-v1', c.tenantId, c.actorId, c.vesselId, c.workOrderId, c.id, c.deviceId, c.keyId, c.policyDigest, c.authorityDigest, c.sourceVersion]))

// Only explicitly authorized in-memory handles can use the retained nonextractable keys. A restart
// exposes no plaintext until current online renewal and key proof; captures persist encrypted first.
export class WorkOrderOfflineApplication {
  private closed = false
  private constructor(readonly context: WorkOrderOfflineContext, private keys: KeySlot, private slot: string, private store: OfflineEncryptedRecordStore, private started: OfflineLeaseClock) {}
  // OFF-10-F1: online only. An existing live enrollment of this device for the work order is renewed, so its sealed queue
  // (evidence and completion statements) is opened again after a reload instead of being stranded behind a new enrollment.
  // A server enrollment without keys on this device (another device or cleared storage) or no longer authorized is skipped.
  static async prepare(vessel: string, workOrder: string, signal: AbortSignal) {
    const listed = await request<unknown>(workOrderOfflineRoot(vessel, workOrder), signal) as WorkOrderInventory
    if (!exact(listed, ['items']) || !Array.isArray(listed.items)) return bad()
    for (const item of listed.items) {
      if (!item || !isGuid(item.id) || item.revokedAt !== null || !(Date.parse(item.retainUntil) > Date.now())) continue
      try { return await WorkOrderOfflineApplication.authorize(vessel, workOrder, item.id, signal) }
      catch (error) { if (!(error instanceof Error && error.message === 'key_lost_data_retained') && !(error instanceof ApiError && (error.status === 403 || error.status === 404))) throw error }
    }
    return WorkOrderOfflineApplication.authorize(vessel, workOrder, null, signal)
  }
  static async authorize(vessel: string, workOrder: string, enrollment: string | null, signal: AbortSignal) {
    const user = await session(signal)
    if (!user.authenticated || !isGuid(user.actorId) || !isGuid(user.tenantId) || !user.csrfToken || enrollment !== null && !isGuid(enrollment)) throw new ApiError(401)
    const started = OfflineLeaseClock.start()
    const ctx = decodeWorkOrderOfflineContext(await request<unknown>(workOrderOfflineRoot(vessel, workOrder, enrollment ? `/${enrollment}/renew` : ''), signal,
      { method: 'POST', headers: { 'X-CSRF-TOKEN': user.csrfToken } }), vessel, workOrder)
    if (ctx.actorId !== user.actorId || ctx.tenantId !== user.tenantId || signal.aborted || enrollment !== null && ctx.id !== enrollment) throw new ApiError(403)
    await prepareOfflineShell(signal)
    const slot = await slotOf(ctx)
    let keys = await vault<KeySlot | null>((s, done) => { const q = s.get(slot); q.onsuccess = () => done(q.result ?? null) })
    if (!keys && enrollment) throw new Error('key_lost_data_retained')
    if (!keys) {
      const key = await crypto.subtle.generateKey({ name: 'AES-GCM', length: 256 }, false, ['encrypt', 'decrypt'])
      const signing = await crypto.subtle.generateKey({ name: 'ECDSA', namedCurve: 'P-256' }, false, ['sign', 'verify'])
      keys = await vault<KeySlot>((s, done) => { const row = { id: slot, key, signing, invocations: 0 }; s.put(row); done(row) })
    }
    if (!keys.key || keys.key.extractable || !keys.signing?.privateKey || keys.signing.privateKey.extractable) throw new Error('key_lost_data_retained')
    const store = await OfflineEncryptedRecordStore.open(indexedDB, slot, { maxRecords: ctx.maxRecords, maxEncryptedBytes: ctx.maxEncryptedBytes, maxDeviceRecords: ctx.maxDeviceRecords, maxDeviceEncryptedBytes: ctx.maxDeviceEncryptedBytes }, database)
    const app = new WorkOrderOfflineApplication(ctx, keys, slot, store, started)
    try {
      if (!enrollment) {
        const publicKey = base64(await crypto.subtle.exportKey('spki', keys.signing.publicKey))
        const proof = base64(await crypto.subtle.sign({ name: 'ECDSA', hash: 'SHA-256' }, keys.signing.privateKey, new TextEncoder().encode(`work-order/${workOrder}/${ctx.id}/${ctx.keyId}/${ctx.challenge}`)))
        const status = await request<unknown>(workOrderOfflineRoot(vessel, workOrder, `/${ctx.id}/key`), signal, { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': user.csrfToken }, body: JSON.stringify({ publicKey, proof }) })
        if (!exact(status, ['state']) || status.state !== 'KeyEnrolled') return bad()
      }
      // The prefetched context (WO declaration, requirements, spare options) is retained sealed for offline use.
      await app.write(ctx.id, JSON.stringify({ context: ctx }), (await store.read(ctx.id))?.revision ?? null)
      return app
    } catch (error) { app.close(); throw error }
  }
  active() { return this.leaseState() === 'active' }
  private lifetime() { return Math.min(Date.parse(this.context.expiresAt), Date.parse(this.context.retainUntil)) - Date.parse(this.context.serverTime) }
  // OFF-01: monotonic AND wall elapsed time; a disagreement closes writes until online refresh.
  leaseState(): OfflineLeaseState | 'closed' { return this.closed ? 'closed' : this.started.state(this.lifetime()) }
  remaining() { return this.started.remaining(this.lifetime()) }
  private requireActive() { if (!this.active()) throw new Error('reauthorization_required_data_retained') }
  private aad(commandId: string) {
    const c = this.context
    return { tenantId: c.tenantId, actorId: c.actorId, vesselId: c.vesselId, deviceId: c.deviceId, sessionBinding: `work-order/${c.workOrderId}/${c.id}`,
      policyVersion: `${c.policyVersion}/${c.policyDigest}/${c.authorityDigest}/${c.sourceVersion}`, commandId }
  }
  private async reserve() {
    this.requireActive()
    await vault<void>((s, done) => { const q = s.get(this.slot); q.onsuccess = () => { const row = q.result as KeySlot | undefined
      if (!row || row.invocations >= 4096) { s.transaction.abort(); return } s.put({ ...row, invocations: row.invocations + 1 }); done(undefined) } })
  }
  private async write(id: string, body: string, revision: number | null, outcome?: WorkOrderOfflineOutcome, refusal?: OfflineRefusalCode, rejected?: typeof workOrderPredecessorUnavailable) {
    await this.reserve()
    const sealed = await sealOfflineRecord(crypto, this.keys.key, this.aad(id), new TextEncoder().encode(JSON.stringify({ body, ...(outcome ? { outcome } : {}), ...(refusal ? { refusal } : {}),
      ...(rejected ? { rejected } : {}) })), limits)
    this.requireActive(); await this.store.put(id, sealed, revision)
  }
  async captures(): Promise<WorkOrderPending[]> {
    this.requireActive(); const values: WorkOrderPending[] = []
    for (const row of await this.store.listRetained(128)) {
      if (row.commandId === this.context.id) continue
      const stored = await this.store.read(row.commandId); if (!stored) continue
      const value: unknown = JSON.parse(new TextDecoder().decode(await openOfflineRecord(crypto, this.keys.key, this.aad(row.commandId), stored.sealed, limits)))
      if (!exact(value, ['body'], ['outcome', 'refusal', 'rejected']) || typeof value.body !== 'string') return bad()
      const refusal = envelopeRefusal(value)
      const command = decodeWorkOrderCapture(JSON.parse(value.body), this.context, row.commandId)
      // The predecessor-unavailable marker exists only on an unsent first-hand completion statement.
      if (value.rejected !== undefined && (value.rejected !== workOrderPredecessorUnavailable || value.outcome !== undefined || refusal || command.operation !== workOrderCompletionOperation ||
        !command.predecessorCommandId)) return bad()
      values.push({ commandId: row.commandId, revision: row.revision, body: value.body, ...(value.outcome === undefined ? {} : { outcome: decodeWorkOrderOutcome(value.outcome, this.context.workOrderId, command) }), ...(refusal ? { refusal } : {}),
        ...(value.rejected === undefined ? {} : { rejected: workOrderPredecessorUnavailable }) })
    }
    return values
  }
  // Durable first: the frozen command is sealed in IndexedDB before any network attempt.
  async capture(evidence: Evidence | null, resolution?: { conflict: WorkOrderConflict; choice: 'keepServer' | 'useCaptured' }) {
    this.requireActive()
    if (resolution ? resolution.conflict.enrollmentId !== this.context.id || resolution.conflict.operation !== workOrderOfflineOperation || !resolution.conflict.choices.includes(resolution.choice)
      : !validEvidence(evidence)) return bad()
    const commandId = crypto.randomUUID(), c = this.context
    const body = JSON.stringify({ commandId, workOrderId: c.workOrderId, keyId: c.keyId, deviceId: c.deviceId, policyVersion: c.policyVersion, policyDigest: c.policyDigest,
      sourceVersion: c.sourceVersion, operation: c.operation, baseVersion: resolution?.conflict.currentVersion ?? c.baseVersion, capturedAt: new Date().toISOString(),
      offsetMinutes: -new Date().getTimezoneOffset(), evidence: resolution ? null : evidence,
      ...(resolution ? { parentCommandId: resolution.conflict.commandId, expectedServerVersion: resolution.conflict.currentVersion, choice: resolution.choice,
        reasonCode: resolution.choice === 'keepServer' ? 'CURRENT_SERVER_RETAINED' : 'INPUT_CORRECTED' } : {}) })
    decodeWorkOrderCapture(JSON.parse(body), c, commandId); await this.write(commandId, body, null); return commandId
  }
  // OFF-07: "mark completed locally". Sealed in the encrypted device queue first; on replay the server records only a
  // completion REQUEST pending review. A conflict is resolved with the same explicit human keep-server/request-again choice.
  async markCompleted(resolution?: { conflict: WorkOrderConflict; choice: 'keepServer' | 'useCaptured' }) {
    this.requireActive()
    const c = this.context
    if (!c.completionRequestAllowed) throw new Error('completion_request_not_configured')
    if (resolution ? resolution.conflict.enrollmentId !== c.id || resolution.conflict.operation !== workOrderCompletionOperation || !resolution.conflict.choices.includes(resolution.choice) : false) return bad()
    const rows = await this.captures()
    if (!resolution && !canMarkCompleted(rows)) throw new Error('completion_already_requested')
    const predecessor = resolution ? undefined : completionPredecessor(rows)
    const commandId = crypto.randomUUID()
    const body = JSON.stringify({ commandId, workOrderId: c.workOrderId, keyId: c.keyId, deviceId: c.deviceId, policyVersion: c.policyVersion, policyDigest: c.policyDigest,
      sourceVersion: c.sourceVersion, operation: workOrderCompletionOperation, baseVersion: resolution?.conflict.currentVersion ?? c.baseVersion, capturedAt: new Date().toISOString(),
      offsetMinutes: -new Date().getTimezoneOffset(), evidence: null,
      ...(resolution ? { parentCommandId: resolution.conflict.commandId, expectedServerVersion: resolution.conflict.currentVersion, choice: resolution.choice,
        reasonCode: resolution.choice === 'keepServer' ? 'CURRENT_SERVER_RETAINED' : 'INPUT_CORRECTED' } : predecessor ? { predecessorCommandId: predecessor } : {}) })
    decodeWorkOrderCapture(JSON.parse(body), c, commandId); await this.write(commandId, body, null); return commandId
  }
  async replay(capture: WorkOrderPending, signal: AbortSignal) {
    this.requireActive(); const rows = await this.captures(), stored = rows.find(c => c.commandId === capture.commandId)
    if (!stored || stored.revision !== capture.revision || stored.body !== capture.body) return bad()
    // OFF-01: a server refusal is terminal on this device; never re-sent, kept until an explicit keep/discard.
    if (stored.refusal) throw new OfflineRefusedError(stored.refusal)
    // OFF-07 QA #1: terminal on this device, never sent; a predecessor that is gone is decided here, before any network call.
    if (stored.rejected) throw new ApiError(409, stored.rejected)
    if (completionPredecessorUnavailable(stored, rows)) {
      await this.write(stored.commandId, stored.body, stored.revision, undefined, undefined, workOrderPredecessorUnavailable)
      throw new ApiError(409, workOrderPredecessorUnavailable)
    }
    const user = await session(signal)
    if (!user.authenticated || user.actorId !== this.context.actorId || user.tenantId !== this.context.tenantId || !user.csrfToken) { this.close(); throw new ApiError(403) }
    const bodyDigest = (await hash(stored.body)).toUpperCase(); await this.reserve()
    const signature = base64(await crypto.subtle.sign({ name: 'ECDSA', hash: 'SHA-256' }, this.keys.signing.privateKey, new TextEncoder().encode(bodyDigest)))
    const value = decodeWorkOrderOutcome(await refusalGuard(stored, () => request<unknown>(workOrderOfflineRoot(this.context.vesselId, this.context.workOrderId, `/${this.context.id}/replay`), signal,
      { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': user.csrfToken, 'Idempotency-Key': stored.commandId, 'X-Offline-Hash': bodyDigest, 'X-Offline-Signature': signature }, body: stored.body }), refusal => this.write(stored.commandId, stored.body, stored.revision, undefined, refusal)),
      this.context.workOrderId, decodeWorkOrderCapture(JSON.parse(stored.body), this.context, stored.commandId))
    if (signal.aborted) throw new Error('response_withdrawn')
    await this.write(stored.commandId, stored.body, stored.revision, value); return value
  }
  // DEV-034 reconnect: recover lost replay receipts without re-sending; unproven captures stay pending.
  async reconcile(signal: AbortSignal): Promise<ReadonlyMap<string, SyncState>> {
    const pending = (await this.captures()).filter(row => !row.outcome && !row.refusal && !row.rejected).slice(0, maxSyncOperations), states = new Map<string, SyncState>()
    if (pending.length === 0) return states
    const refs = await Promise.all(pending.map(async row => ({ operationId: row.commandId, domain: 'WorkOrderEvidence' as const, resourceId: this.context.workOrderId, payloadDigest: await hash(row.body) })))
    const results = await reconcileOperations(this.context.vesselId, refs, signal)
    for (const [index, item] of results.entries()) {
      const row = pending[index]; states.set(row.commandId, item.state)
      if (item.state !== 'Recorded') continue
      await this.write(row.commandId, row.body, row.revision, decodeWorkOrderOutcome({ commandId: row.commandId, result: item.result, workOrderId: this.context.workOrderId, baseVersion: item.baseVersion,
        serverVersion: item.serverVersion, revision: item.revision, parentCommandId: item.parentCommandId, receivedAt: item.receivedAt }, this.context.workOrderId,
        decodeWorkOrderCapture(JSON.parse(row.body), this.context, row.commandId)))
    }
    return states
  }
  async conflict(commandId: string, signal: AbortSignal) {
    this.requireActive(); if (!isGuid(commandId)) return bad()
    return decodeWorkOrderConflict(await request<unknown>(workOrderOfflineRoot(this.context.vesselId, this.context.workOrderId, `/${this.context.id}/conflicts/${commandId}`), signal), this.context, commandId)
  }
  async discard(capture: WorkOrderPending, confirmed: boolean) {
    this.requireActive(); if (!confirmed) throw new Error('discard_confirmation_required')
    await this.store.remove(capture.commandId, capture.revision)
  }
  async revoke(lost: boolean, signal: AbortSignal) {
    const user = await session(signal); if (!user.authenticated || !user.csrfToken) throw new ApiError(401)
    await request(workOrderOfflineRoot(this.context.vesselId, this.context.workOrderId, `/${this.context.id}/${lost ? 'lost' : 'revoke'}`), signal, { method: 'POST', headers: { 'X-CSRF-TOKEN': user.csrfToken } })
    this.close()
  }
  close() { if (this.closed) return; this.closed = true; this.store.close() }
}

// OFF-07: value-free pending-review list of completion requests (GET work-order-offline/{wo}/completion-requests).
// A request is never a completion: the qualification is fixed and the state is only PENDING_REVIEW until D-STATE-01.
export const completionEvaluations = ['NO_EVIDENCE_RECORDED', 'REQUIRED_EVIDENCE_MISSING', 'REQUIRED_EVIDENCE_POLICY_UNCONFIGURED', 'EVIDENCE_PRESENT_PENDING_HUMAN_REVIEW'] as const
export type CompletionEvaluation = typeof completionEvaluations[number]
export type WorkOrderCompletionRequest = { id: string; commandId: string; state: 'PENDING_REVIEW'; provenance: 'OfflineCapturedUnverified'; requestedByMe: boolean
  executionRevision: number; evidenceHash: string; evaluation: CompletionEvaluation; executionChangedSince: boolean; capturedAt: string; receivedAt: string }
export type WorkOrderCompletionRequestList = { workOrderId: string; vesselId: string; executionState: ExecutionState | null; executionRevision: number | null
  items: WorkOrderCompletionRequest[]; hasMore: boolean; qualification: 'REQUEST_PENDING_REVIEW_NOT_COMPLETION' }
export function decodeCompletionRequests(v: unknown, vessel: string, workOrder: string): WorkOrderCompletionRequestList {
  if (!exact(v, ['workOrderId', 'vesselId', 'executionState', 'executionRevision', 'items', 'hasMore', 'qualification']) || v.workOrderId !== workOrder || v.vesselId !== vessel ||
    !(v.executionState === null || executionStates.includes(v.executionState as ExecutionState)) || !(v.executionRevision === null || integer(v.executionRevision, 1, Number.MAX_SAFE_INTEGER)) ||
    (v.executionState === null) !== (v.executionRevision === null) || typeof v.hasMore !== 'boolean' || v.qualification !== 'REQUEST_PENDING_REVIEW_NOT_COMPLETION' ||
    !Array.isArray(v.items) || v.items.length > 25 ||
    v.items.some(i => !exact(i, ['id', 'commandId', 'state', 'provenance', 'requestedByMe', 'executionRevision', 'evidenceHash', 'evaluation', 'executionChangedSince', 'capturedAt', 'receivedAt']) ||
      !isGuid(i.id) || !isGuid(i.commandId) || i.state !== 'PENDING_REVIEW' || i.provenance !== 'OfflineCapturedUnverified' || typeof i.requestedByMe !== 'boolean' ||
      !integer(i.executionRevision, 1, Number.MAX_SAFE_INTEGER) || !digest(i.evidenceHash) || !completionEvaluations.includes(i.evaluation as CompletionEvaluation) ||
      typeof i.executionChangedSince !== 'boolean' || !utc(i.capturedAt) || !utc(i.receivedAt))) return bad()
  return v as WorkOrderCompletionRequestList
}
export async function loadCompletionRequests(vessel: string, workOrder: string, signal: AbortSignal) {
  return decodeCompletionRequests(await request<unknown>(workOrderOfflineRoot(vessel, workOrder, '/completion-requests'), signal), vessel, workOrder)
}
