import { ApiError, request, session } from './api'
import { isGuid } from './identifiers'
import { base64, hash, vault, prepareOfflineShell, type KeySlot } from './offline-application'
import { openOfflineRecord, sealOfflineRecord } from './offline-cipher'
import { OfflineEncryptedRecordStore } from './offline-record-store'
import { offlineKeys as exact, offlineInteger as integer, offlineTime as utc } from './offline-capture-contract'
import { envelopeRefusal, OfflineRefusedError, refusalGuard, type OfflineRefusalCode } from './offline-refusal'
import { OfflineLeaseClock, type OfflineLeaseState } from './offline-lease-clock'
import { permitStates, type PermitContent } from './permit-api'

// OFF-05 (RAD-001-AC2): permit-to-work drafts prepared offline and replayed safely. Same protocol as the shared offline
// application (DEV-033..035) and the safety-event / certificate-renewal namespaces: server-owned per-vessel enrollment,
// nonextractable AES-GCM sealed IndexedDB records, P-256 key proof and signed idempotent replay.
// Only draft create/edit, a gas measurement and a PLANNED isolation point are captured offline; the server stores the
// last two as "captured offline, not verified". Submit, sign, approve, activate, extend, suspend, hand back, close and
// every isolation apply/verify/remove stay online human commands. "Queued" on this device is never "saved".
export const permitOfflineOps = {
  create: 'permit-to-work.draft.create.v1', edit: 'permit-to-work.draft.edit.v1', gas: 'permit-to-work.gas.capture.v1', isolation: 'permit-to-work.isolation.capture.v1',
} as const
export const permitOfflineOperations: readonly string[] = Object.values(permitOfflineOps)
export type PermitOfflineOperation = typeof permitOfflineOps[keyof typeof permitOfflineOps]
const bad = (): never => { throw new ApiError(502, 'invalid_permit_offline_contract') }
const digest = (v: unknown) => typeof v === 'string' && /^[A-F0-9]{64}$/.test(v)
const results = ['Committed', 'MaterialConflict', 'ServerRetained'] as const
export type PermitOfflineContext = { id: string; tenantId: string; actorId: string; vesselId: string; deviceId: string; keyId: string; challenge: string; policyVersion: string
  policyDigest: string; authorityDigest: string; sourceVersion: string; operations: string[]; allowedParts: string[]; serverTime: string; expiresAt: string; retainUntil: string
  maxRecords: number; maxEncryptedBytes: number; maxDeviceRecords: number; maxDeviceEncryptedBytes: number }
export type PermitOfflineOutcome = { commandId: string; operation: PermitOfflineOperation; result: typeof results[number]; permitId: string; baseVersion: number; serverVersion: number
  revision: number; state: string; parentCommandId: string | null; receivedAt: string }
export type PermitOfflineGas = { id: string; measuredAt: string; location: string; o2: number | null; lel: number | null; h2s: number | null; co: number | null; device: string; calibrationDueOn: string | null }
export type PermitOfflineIsolation = { pointId: string; description: string; method: string; assetId: string | null }
export type PermitOfflineCapture = { commandId: string; permitId: string; keyId: string; deviceId: string; policyVersion: string; policyDigest: string; sourceVersion: string
  operation: PermitOfflineOperation; baseVersion: number; baseRevision: number; capturedAt: string; offsetMinutes: number; permitNo?: string; content?: PermitContent
  gas?: PermitOfflineGas; isolation?: PermitOfflineIsolation; parentCommandId?: string; expectedServerVersion?: number; choice?: 'keepServer' | 'useCaptured'
  reasonCode?: 'CURRENT_SERVER_RETAINED' | 'INPUT_CORRECTED'; predecessorCommandId?: string; predecessorDigest?: string }
// rejection (QA OFF-05 #2): a deterministic business refusal of this one record (e.g. duplicate_code, permit_state_locked,
// gas_reading_time_invalid) or a chained capture whose predecessor was refused/discarded. Terminal like a refusal: nothing was
// applied, never re-sent automatically, kept until an explicit keep/discard. It never blocks the records queued after it.
export type PermitPending = { commandId: string; revision: number; body: string; capture: PermitOfflineCapture; outcome?: PermitOfflineOutcome; refusal?: OfflineRefusalCode
  rejection?: string }
export type PermitOfflineConflict = { commandId: string; enrollmentId: string; permitId: string; operation: string; currentVersion: number; currentRevision: number; state: string
  base: PermitContent | null; captured: PermitContent | null; server: PermitContent | null; gas: PermitOfflineGas | null; isolation: PermitOfflineIsolation | null
  choices: ('keepServer' | 'useCaptured')[]; resolved: PermitOfflineOutcome | null }
export type PermitBase = { id: string; version: number; revision: number }

export function decodePermitOfflineContext(v: unknown, vessel: string): PermitOfflineContext {
  if (!exact(v, ['id', 'tenantId', 'actorId', 'vesselId', 'deviceId', 'keyId', 'challenge', 'policyVersion', 'policyDigest', 'authorityDigest', 'sourceVersion', 'operations',
    'allowedParts', 'serverTime', 'expiresAt', 'retainUntil', 'maxRecords', 'maxEncryptedBytes', 'maxDeviceRecords', 'maxDeviceEncryptedBytes']) ||
    v.vesselId !== vessel || ['id', 'tenantId', 'actorId', 'deviceId', 'keyId'].some(k => !isGuid(v[k])) || typeof v.challenge !== 'string' || !/^[A-Za-z0-9+/]{43}=$/.test(v.challenge) ||
    typeof v.policyVersion !== 'string' || v.policyVersion.length < 1 || v.policyVersion.length > 80 || !digest(v.policyDigest) || !digest(v.authorityDigest) ||
    typeof v.sourceVersion !== 'string' || !Array.isArray(v.operations) || v.operations.length !== permitOfflineOperations.length ||
    v.operations.some((o, i) => o !== permitOfflineOperations[i]) || !Array.isArray(v.allowedParts) || v.allowedParts.length !== 5 ||
    !utc(v.serverTime) || !utc(v.expiresAt) || !utc(v.retainUntil) || Date.parse(v.expiresAt) <= Date.parse(v.serverTime) || Date.parse(v.retainUntil) < Date.parse(v.expiresAt) ||
    !integer(v.maxRecords, 2, 128) || !integer(v.maxEncryptedBytes, 131072, 4194304) || !integer(v.maxDeviceRecords, v.maxRecords, 512) || !integer(v.maxDeviceEncryptedBytes, v.maxEncryptedBytes, 16777216)) return bad()
  return v as PermitOfflineContext
}
const version = (v: unknown, min = 1) => integer(v, min, 4294967295)
// A replay never changes the workflow state: the outcome carries the state it found and left (DRAFT for a created permit).
const replayStates: readonly string[] = permitStates
export function decodePermitOutcome(v: unknown, capture: PermitOfflineCapture): PermitOfflineOutcome {
  if (!exact(v, ['commandId', 'operation', 'result', 'permitId', 'baseVersion', 'serverVersion', 'revision', 'state', 'parentCommandId', 'receivedAt']) ||
    v.commandId !== capture.commandId || v.operation !== capture.operation || v.permitId !== capture.permitId || typeof v.result !== 'string' || !(results as readonly string[]).includes(v.result) ||
    v.baseVersion !== capture.baseVersion || !version(v.serverVersion) || !integer(v.revision, 1, Number.MAX_SAFE_INTEGER) || typeof v.state !== 'string' || !replayStates.includes(v.state) ||
    (v.parentCommandId ?? undefined) !== capture.parentCommandId || !utc(v.receivedAt) ||
    capture.operation === permitOfflineOps.create && (v.result !== 'Committed' || v.state !== 'DRAFT') || v.result === 'ServerRetained' && !capture.parentCommandId) return bad()
  return v as PermitOfflineOutcome
}
const text = (v: unknown, max = 200) => typeof v === 'string' && v.trim().length > 0 && v.length <= max
const reading = (v: unknown) => v === null || typeof v === 'number' && Number.isFinite(v) && v >= 0
function validCapture(v: unknown, c: PermitOfflineContext, id: string): v is PermitOfflineCapture {
  if (!exact(v, ['commandId', 'permitId', 'keyId', 'deviceId', 'policyVersion', 'policyDigest', 'sourceVersion', 'operation', 'baseVersion', 'baseRevision', 'capturedAt', 'offsetMinutes'],
    ['permitNo', 'content', 'gas', 'isolation', 'parentCommandId', 'expectedServerVersion', 'choice', 'reasonCode', 'predecessorCommandId', 'predecessorDigest']) || v.commandId !== id || !isGuid(id) ||
    !isGuid(v.permitId) || v.keyId !== c.keyId || v.deviceId !== c.deviceId || v.policyVersion !== c.policyVersion || v.policyDigest !== c.policyDigest || v.sourceVersion !== c.sourceVersion ||
    typeof v.operation !== 'string' || !permitOfflineOperations.includes(v.operation) || !utc(v.capturedAt) || !integer(v.offsetMinutes, -840, 840)) return false
  const has = (k: string) => Object.hasOwn(v, k)
  if (v.parentCommandId !== undefined)
    return isGuid(v.parentCommandId) && v.parentCommandId !== id && v.operation !== permitOfflineOps.create && version(v.baseVersion) && v.expectedServerVersion === v.baseVersion &&
      ['permitNo', 'content', 'gas', 'isolation', 'predecessorCommandId', 'predecessorDigest'].every(k => !has(k)) &&
      (v.choice === 'keepServer' && v.reasonCode === 'CURRENT_SERVER_RETAINED' || v.choice === 'useCaptured' && v.reasonCode === 'INPUT_CORRECTED')
  if (['expectedServerVersion', 'choice', 'reasonCode'].some(has) || v.predecessorCommandId !== undefined && (!isGuid(v.predecessorCommandId) || v.predecessorCommandId === id) ||
    has('predecessorDigest') && (v.predecessorCommandId === undefined || typeof v.predecessorDigest !== 'string' || !/^[A-F0-9]{64}$/.test(v.predecessorDigest))) return false
  const only = (...keys: string[]) => ['permitNo', 'content', 'gas', 'isolation'].every(k => has(k) === keys.includes(k))
  const g = v.gas as Record<string, unknown> | undefined, i = v.isolation as Record<string, unknown> | undefined
  switch (v.operation) {
    case permitOfflineOps.create: return v.baseVersion === 0 && v.baseRevision === 0 && only('permitNo', 'content') && !has('predecessorCommandId') && text(v.permitNo, 50) && typeof v.content === 'object' && v.content !== null
    case permitOfflineOps.edit: return version(v.baseVersion) && integer(v.baseRevision, 1, Number.MAX_SAFE_INTEGER) && only('content') && typeof v.content === 'object' && v.content !== null
    case permitOfflineOps.gas: return version(v.baseVersion) && integer(v.baseRevision, 1, Number.MAX_SAFE_INTEGER) && only('gas') && exact(g, ['id', 'measuredAt', 'location', 'o2', 'lel', 'h2s', 'co', 'device', 'calibrationDueOn']) &&
      isGuid(g.id) && utc(g.measuredAt) && text(g.location) && text(g.device) && ['o2', 'lel', 'h2s', 'co'].every(k => reading(g[k])) && ['o2', 'lel', 'h2s', 'co'].some(k => g[k] !== null) &&
      (g.calibrationDueOn === null || typeof g.calibrationDueOn === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(g.calibrationDueOn))
    case permitOfflineOps.isolation: return version(v.baseVersion) && integer(v.baseRevision, 1, Number.MAX_SAFE_INTEGER) && only('isolation') && exact(i, ['pointId', 'description', 'method', 'assetId']) &&
      isGuid(i.pointId) && text(i.description) && text(i.method) && (i.assetId === null || isGuid(i.assetId))
    default: return false
  }
}
export function decodePermitCapture(v: unknown, c: PermitOfflineContext, id: string): PermitOfflineCapture { return validCapture(v, c, id) ? v : bad() }
export function decodePermitConflict(v: unknown, c: PermitOfflineContext, commandId: string): PermitOfflineConflict {
  if (!exact(v, ['commandId', 'enrollmentId', 'permitId', 'operation', 'currentVersion', 'currentRevision', 'state', 'base', 'captured', 'server', 'gas', 'isolation', 'choices', 'resolved']) ||
    v.commandId !== commandId || v.enrollmentId !== c.id || !isGuid(v.permitId) || typeof v.operation !== 'string' || !permitOfflineOperations.includes(v.operation) ||
    !version(v.currentVersion) || !integer(v.currentRevision, 1, Number.MAX_SAFE_INTEGER) || typeof v.state !== 'string' ||
    !Array.isArray(v.choices) || v.choices.some(x => x !== 'keepServer' && x !== 'useCaptured') || new Set(v.choices).size !== v.choices.length ||
    v.resolved !== null && v.choices.length > 0) return bad()
  return v as PermitOfflineConflict
}
// OFF-01: a refused (or rejected) capture is neither pending nor committed; it waits for an explicit keep/discard.
export const permitTerminal = (r: PermitPending) => !!r.refusal || !!r.rejection
export const projectPermitQueue = (rows: readonly PermitPending[]) => ({
  pending: rows.filter(r => !r.outcome && !permitTerminal(r)).length, committed: rows.filter(r => r.outcome && r.outcome.result !== 'MaterialConflict').length,
  // A conflict stays open until a resolution of it exists that was not refused/rejected (a rejected decision can be made again).
  conflicts: rows.filter(r => r.outcome?.result === 'MaterialConflict' && !rows.some(x => x.capture.parentCommandId === r.commandId && !permitTerminal(x))).map(r => r.commandId),
  refused: rows.filter(permitTerminal).map(r => r.commandId) })
// The newest capture of the same permit made against the same read (or the device's own create of it): a later capture chains on it.
// QA OFF-06 #8 (analogue of #2): a capture whose recorded server version is not newer than the read is already part of that read.
const chainable = (rows: readonly PermitPending[], permit: string, baseVersion: number) => rows.filter(r => !permitTerminal(r) && !r.capture.parentCommandId &&
  r.capture.permitId === permit && (!r.outcome || r.outcome.serverVersion > baseVersion) && (r.capture.baseVersion === baseVersion || r.capture.operation === permitOfflineOps.create))
  .sort((a, b) => Date.parse(b.capture.capturedAt) - Date.parse(a.capture.capturedAt))
export function permitPredecessorRow(rows: readonly PermitPending[], permit: string, baseVersion: number): PermitPending | undefined { return chainable(rows, permit, baseVersion)[0] }
export const permitPredecessor = (rows: readonly PermitPending[], permit: string, baseVersion: number) => permitPredecessorRow(rows, permit, baseVersion)?.commandId
// QA OFF-06 #8 (analogue of #1): the draft fields must open from the newest live queued content capture (edit or create) of this
// permit, never the server copy, while one is queued on this device. Gas readings and isolation points do not change content.
export function permitQueuedDraft(rows: readonly PermitPending[], permit: string, baseVersion: number) {
  return chainable(rows, permit, baseVersion).find(r => (r.capture.operation === permitOfflineOps.edit || r.capture.operation === permitOfflineOps.create) && r.capture.content)
}

// QA OFF-05 #2. Transient failures keep a record pending and stop the pass (network, 401, 403 other than the OFF-01 refusal,
// 408, 429, 5xx, a serialization retry, an enrollment needing renewal, a predecessor not yet recorded). Every other 4xx with a
// closed code is a deterministic business answer about THIS record: it is marked rejected (terminal, kept on the device) and
// the pass continues with the next record, so one bad record never blocks the queue behind it.
const transientCodes: readonly string[] = ['offline_predecessor_pending', 'offline_retry', 'offline_recovery_required', 'request_failed']
const rejectionCode = (v: unknown): v is string => typeof v === 'string' && /^[a-z][a-z0-9_]{0,63}$/.test(v)
export const predecessorRejected = 'offline_predecessor_rejected'
export function permitRejectionOf(error: unknown): string | null {
  if (!(error instanceof ApiError) || ![400, 404, 409, 410, 413, 422].includes(error.status) || transientCodes.includes(error.code) || !rejectionCode(error.code)) return null
  return error.code
}
export class PermitRejectedError extends Error {
  readonly rejection: string
  constructor(rejection: string) { super(rejection); this.name = 'PermitRejectedError'; this.rejection = rejection }
}
// Same rule as the server (PermitToWorkOfflineRules.ValidMeasurementTime): measured at most 5 min after and 24 h before the capture.
export function validGasMeasurementTime(measuredAt: string, capturedAt: string) {
  const m = Date.parse(measuredAt), c = Date.parse(capturedAt)
  return Number.isFinite(m) && Number.isFinite(c) && m <= c + 5 * 60_000 && m >= c - 24 * 3_600_000
}

// QA OFF-05 #3: the conflict view compares EVERY content field, safety lists included (hazards with their controls, team,
// risk assessment link, equipment references), never a scalar subset. `removals` are what applying the offline copy would
// delete from the current server copy (an item only the server has, a control only the server hazard has, a value the offline
// copy leaves empty); the UI must name them and require an explicit acknowledgement before "apply my offline copy".
export const permitContentFields = ['title', 'workType', 'location', 'equipment', 'workScope', 'plannedFrom', 'plannedTo', 'riskAssessmentId', 'team',
  'isolationRequired', 'gasTestRequired', 'hazards', 'equipmentIds'] as const
export type PermitContentField = typeof permitContentFields[number]
type Item = { id: string; text: string; raw: string }
const short = (v: string) => isGuid(v) ? v.slice(0, 8) : v
function items(c: PermitContent | null, key: PermitContentField): Item[] {
  if (!c) return []
  if (key === 'team') return (c.team ?? []).map(m => ({ id: `${m.actorId}/${m.role}`, text: `${m.role} · ${short(m.actorId)}`, raw: JSON.stringify(m) }))
  if (key === 'equipmentIds') return (c.equipmentIds ?? []).map(id => ({ id, text: short(id), raw: id }))
  if (key === 'hazards') return (c.hazards ?? []).map(h => ({ id: h.id, raw: JSON.stringify(h),
    text: `${h.description}${h.controls.length ? ': ' + h.controls.map(x => `${x.description} [${x.confirmation ?? '?'}]`).join('; ') : ''}` }))
  const v = c[key]
  return v === null || v === undefined || v === '' ? [] : [{ id: String(v), text: key === 'riskAssessmentId' ? short(String(v)) : String(v), raw: String(v) }]
}
export type PermitConflictRow = { key: PermitContentField; captured: string[]; server: string[] }
export function permitConflictDiff(conflict: Pick<PermitOfflineConflict, 'captured' | 'server'>) {
  const rows: PermitConflictRow[] = [], removals: { key: PermitContentField; text: string }[] = []
  for (const key of permitContentFields) {
    const mine = items(conflict.captured, key), theirs = items(conflict.server, key)
    if (JSON.stringify(mine.map(i => i.raw)) !== JSON.stringify(theirs.map(i => i.raw))) rows.push({ key, captured: mine.map(i => i.text), server: theirs.map(i => i.text) })
    if (!conflict.captured) continue
    if (key === 'hazards' || key === 'team' || key === 'equipmentIds') {
      for (const item of theirs) if (!mine.some(m => m.id === item.id)) removals.push({ key, text: item.text })
      if (key === 'hazards') for (const h of conflict.server?.hazards ?? []) {
        const own = conflict.captured.hazards.find(x => x.id === h.id)
        if (own) for (const control of h.controls) if (!own.controls.some(x => x.id === control.id)) removals.push({ key, text: `${h.description}: ${control.description}` })
      }
    } else if (theirs.length > 0 && mine.length === 0) removals.push({ key, text: theirs[0].text })
  }
  return { rows, removals }
}

const limits = { plaintextBytes: 262144, contextBytes: 4096 }
const database = 'poseidon.offline.permit-to-work.v1'
export const permitOfflineRoot = (vessel: string, suffix = '') => { if (!isGuid(vessel)) return bad(); return `permit-to-work-offline${suffix}?vesselId=${vessel}` }
const slotOf = (c: Pick<PermitOfflineContext, 'tenantId' | 'actorId' | 'vesselId' | 'id' | 'deviceId' | 'keyId' | 'policyDigest' | 'authorityDigest' | 'sourceVersion'>) =>
  hash(JSON.stringify(['permit-to-work-capture-v1', c.tenantId, c.actorId, c.vesselId, c.id, c.deviceId, c.keyId, c.policyDigest, c.authorityDigest, c.sourceVersion]))
type Inventory = { items: { id: string; expiresAt: string; retainUntil: string; revokedAt: string | null; policyVersion: string }[] }

export class PermitToWorkOfflineApplication {
  private closed = false
  private constructor(readonly context: PermitOfflineContext, private keys: KeySlot, private slot: string, private store: OfflineEncryptedRecordStore, private started: OfflineLeaseClock) {}
  // Online only (§7.3): the server issues or renews the enrollment. An existing enrollment of this device is renewed so its
  // retained queue stays readable; without its local key a new enrollment is created and the old data stays retained.
  static async prepare(vessel: string, signal: AbortSignal) {
    if (!isGuid(vessel)) return bad()
    const listed = await request<unknown>(permitOfflineRoot(vessel), signal) as Inventory
    if (!exact(listed, ['items']) || !Array.isArray(listed.items)) return bad()
    for (const item of listed.items) {
      if (!isGuid(item.id) || item.revokedAt !== null || Date.parse(item.retainUntil) <= Date.now()) continue
      try { return await PermitToWorkOfflineApplication.authorize(vessel, item.id, signal) }
      catch (error) { if (!(error instanceof Error && error.message === 'key_lost_data_retained') && !(error instanceof ApiError && error.status === 403)) throw error }
    }
    return PermitToWorkOfflineApplication.authorize(vessel, null, signal)
  }
  static async authorize(vessel: string, enrollment: string | null, signal: AbortSignal) {
    const user = await session(signal)
    if (!user.authenticated || !isGuid(user.actorId) || !isGuid(user.tenantId) || !user.csrfToken || enrollment !== null && !isGuid(enrollment)) throw new ApiError(401)
    const started = OfflineLeaseClock.start()
    const ctx = decodePermitOfflineContext(await request<unknown>(permitOfflineRoot(vessel, enrollment ? `/${enrollment}/renew` : ''), signal,
      { method: 'POST', headers: { 'X-CSRF-TOKEN': user.csrfToken } }), vessel)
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
    const app = new PermitToWorkOfflineApplication(ctx, keys, slot, store, started)
    try {
      if (!enrollment) {
        const publicKey = base64(await crypto.subtle.exportKey('spki', keys.signing.publicKey))
        const proof = base64(await crypto.subtle.sign({ name: 'ECDSA', hash: 'SHA-256' }, keys.signing.privateKey, new TextEncoder().encode(`permit-to-work/${vessel}/${ctx.id}/${ctx.keyId}/${ctx.challenge}`)))
        const status = await request<unknown>(permitOfflineRoot(vessel, `/${ctx.id}/key`), signal, { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': user.csrfToken }, body: JSON.stringify({ publicKey, proof }) })
        if (!exact(status, ['state']) || status.state !== 'KeyEnrolled') return bad()
      }
      return app
    } catch (error) { app.close(); throw error }
  }
  active() { return this.leaseState() === 'active' }
  private lifetime() { return Math.min(Date.parse(this.context.expiresAt), Date.parse(this.context.retainUntil)) - Date.parse(this.context.serverTime) }
  // OFF-01: monotonic AND wall elapsed time; a disagreement closes writes until online refresh.
  leaseState(): OfflineLeaseState | 'closed' { return this.closed ? 'closed' : this.started.state(this.lifetime()) }
  remaining() { return this.started.remaining(this.lifetime()) }
  private requireActive() { if (!this.active()) throw new Error('reauthorization_required_data_retained') }
  private requireOpen() { if (this.closed) throw new Error('reauthorization_required_data_retained') }
  private aad(commandId: string) {
    const c = this.context
    return { tenantId: c.tenantId, actorId: c.actorId, vesselId: c.vesselId, deviceId: c.deviceId, sessionBinding: `permit-to-work/${c.vesselId}/${c.id}`,
      policyVersion: `${c.policyVersion}/${c.policyDigest}/${c.authorityDigest}/${c.sourceVersion}`, commandId }
  }
  private async reserve() {
    this.requireOpen()
    await vault<void>((s, done) => { const q = s.get(this.slot); q.onsuccess = () => { const row = q.result as KeySlot | undefined
      if (!row || row.invocations >= 4096) { s.transaction.abort(); return } s.put({ ...row, invocations: row.invocations + 1 }); done(undefined) } })
  }
  private async write(id: string, body: string, revision: number | null, outcome?: PermitOfflineOutcome, refusal?: OfflineRefusalCode, rejection?: string) {
    await this.reserve()
    const sealed = await sealOfflineRecord(crypto, this.keys.key, this.aad(id), new TextEncoder().encode(JSON.stringify({ body, ...(outcome ? { outcome } : {}), ...(refusal ? { refusal } : {}),
      ...(rejection ? { rejection } : {}) })), limits)
    this.requireOpen(); await this.store.put(id, sealed, revision)
  }
  // The retained queue is readable while the enrollment is open, also after the capture lease ended (sync needs it).
  async captures(): Promise<PermitPending[]> {
    this.requireOpen(); const values: PermitPending[] = []
    for (const row of await this.store.listRetained(128)) {
      const stored = await this.store.read(row.commandId); if (!stored) continue
      const value: unknown = JSON.parse(new TextDecoder().decode(await openOfflineRecord(crypto, this.keys.key, this.aad(row.commandId), stored.sealed, limits)))
      if (!exact(value, ['body'], ['outcome', 'refusal', 'rejection']) || typeof value.body !== 'string') return bad()
      // outcome, refusal and rejection are mutually exclusive markers.
      if (value.rejection !== undefined && (!rejectionCode(value.rejection) || value.outcome !== undefined || value.refusal !== undefined)) return bad()
      const refusal = envelopeRefusal(value), capture = decodePermitCapture(JSON.parse(value.body), this.context, row.commandId)
      values.push({ commandId: row.commandId, revision: row.revision, body: value.body, capture,
        ...(value.outcome === undefined ? {} : { outcome: decodePermitOutcome(value.outcome, capture) }), ...(refusal ? { refusal } : {}),
        ...(value.rejection === undefined ? {} : { rejection: value.rejection as string }) })
    }
    return values.sort((a, b) => Date.parse(a.capture.capturedAt) - Date.parse(b.capture.capturedAt) || a.commandId.localeCompare(b.commandId))
  }
  private frame(permitId: string, operation: PermitOfflineOperation, base: { version: number; revision: number }) {
    const c = this.context, now = new Date()
    return { commandId: crypto.randomUUID(), permitId, keyId: c.keyId, deviceId: c.deviceId, policyVersion: c.policyVersion, policyDigest: c.policyDigest, sourceVersion: c.sourceVersion,
      operation, baseVersion: base.version, baseRevision: base.revision, capturedAt: now.toISOString(), offsetMinutes: -now.getTimezoneOffset() }
  }
  // Durable first: the frozen command is sealed in IndexedDB before any network attempt.
  private async seal(command: PermitOfflineCapture) {
    const body = JSON.stringify(command); decodePermitCapture(JSON.parse(body), this.context, command.commandId)
    await this.write(command.commandId, body, null); return command
  }
  // A new permit drafted offline. Saving the same unsent draft again replaces it (same permit id, one create).
  async captureCreate(permitNo: string, content: PermitContent, permitId?: string) {
    this.requireActive()
    const rows = await this.captures(), no = permitNo.trim()
    const earlier = rows.find(r => r.capture.operation === permitOfflineOps.create && !r.outcome && !permitTerminal(r) && (permitId ? r.capture.permitId === permitId : r.capture.permitNo === no))
    if (rows.some(r => r.capture.operation === permitOfflineOps.create && r.capture.permitNo === no && r !== earlier && !permitTerminal(r))) throw new Error('offline_permit_number_queued')
    const id = earlier?.capture.permitId ?? permitId ?? crypto.randomUUID()
    const command = await this.seal({ ...this.frame(id, permitOfflineOps.create, { version: 0, revision: 0 }), permitNo: no, content })
    if (earlier) await this.store.remove(earlier.commandId, earlier.revision)
    return command
  }
  // basedOn (draft edits only) = the queued content capture the form opened from (permitQueuedDraft), undefined = the server copy.
  // QA OFF-06 #8: an edit declares its predecessor's digest only when its content was built on the newest queued content; one
  // built on the server copy while a content change is queued still chains (order) but conflicts instead of erasing it.
  private async chained(base: PermitBase, operation: PermitOfflineOperation, payload: Pick<PermitOfflineCapture, 'content' | 'gas' | 'isolation'>, basedOn?: string) {
    this.requireActive()
    if (!isGuid(base.id) || !version(base.version) || !integer(base.revision, 1, Number.MAX_SAFE_INTEGER)) return bad()
    const rows = await this.captures(), predecessor = permitPredecessorRow(rows, base.id, base.version)
    const declares = predecessor && operation === permitOfflineOps.edit && basedOn === permitQueuedDraft(rows, base.id, base.version)?.commandId
    const chain = !predecessor ? {} : declares ? { predecessorCommandId: predecessor.commandId, predecessorDigest: (await hash(predecessor.body)).toUpperCase() }
      : { predecessorCommandId: predecessor.commandId }
    return this.seal({ ...this.frame(base.id, operation, base), ...payload, ...chain })
  }
  captureEdit(base: PermitBase, content: PermitContent, basedOn?: string) { return this.chained(base, permitOfflineOps.edit, { content }, basedOn) }
  // The measurement time is checked before sealing with the server's rule, so a reading the server must refuse is never queued.
  captureGas(base: PermitBase, gas: PermitOfflineGas) {
    if (!validGasMeasurementTime(gas.measuredAt, new Date().toISOString())) return Promise.reject(new Error('gas_reading_time_invalid'))
    return this.chained(base, permitOfflineOps.gas, { gas })
  }
  captureIsolation(base: PermitBase, isolation: PermitOfflineIsolation) { return this.chained(base, permitOfflineOps.isolation, { isolation }) }
  // An explicit human resolution of a recorded conflict: no values, only the choice and its reason.
  async captureResolution(conflict: PermitOfflineConflict, choice: 'keepServer' | 'useCaptured') {
    this.requireActive()
    if (conflict.enrollmentId !== this.context.id || !conflict.choices.includes(choice) || conflict.operation === permitOfflineOps.create) return bad()
    return this.seal({ ...this.frame(conflict.permitId, conflict.operation as PermitOfflineOperation, { version: conflict.currentVersion, revision: conflict.currentRevision }),
      parentCommandId: conflict.commandId, expectedServerVersion: conflict.currentVersion, choice, reasonCode: choice === 'keepServer' ? 'CURRENT_SERVER_RETAINED' : 'INPUT_CORRECTED' })
  }
  async replay(capture: PermitPending, signal: AbortSignal) {
    this.requireOpen(); const stored = (await this.captures()).find(c => c.commandId === capture.commandId)
    if (!stored || stored.revision !== capture.revision || stored.body !== capture.body) return bad()
    if (stored.outcome) return stored.outcome
    // OFF-01: a server refusal is terminal on this device; never re-sent, kept until an explicit keep/discard.
    if (stored.refusal) throw new OfflineRefusedError(stored.refusal)
    if (stored.rejection) throw new PermitRejectedError(stored.rejection)
    const user = await session(signal)
    if (!user.authenticated || user.actorId !== this.context.actorId || user.tenantId !== this.context.tenantId || !user.csrfToken) { this.close(); throw new ApiError(403) }
    const bodyDigest = (await hash(stored.body)).toUpperCase(); await this.reserve()
    const signature = base64(await crypto.subtle.sign({ name: 'ECDSA', hash: 'SHA-256' }, this.keys.signing.privateKey, new TextEncoder().encode(bodyDigest)))
    let response: unknown
    try {
      response = await refusalGuard(stored, () => request<unknown>(permitOfflineRoot(this.context.vesselId, `/${this.context.id}/replay`), signal,
        { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': user.csrfToken, 'Idempotency-Key': stored.commandId, 'X-Offline-Hash': bodyDigest, 'X-Offline-Signature': signature }, body: stored.body }), refusal => this.write(stored.commandId, stored.body, stored.revision, undefined, refusal))
    } catch (error) {
      const rejection = error instanceof OfflineRefusedError ? null : permitRejectionOf(error)
      if (!rejection) throw error
      await this.reject(stored, rejection); throw new PermitRejectedError(rejection)
    }
    const value = decodePermitOutcome(response, stored.capture)
    if (signal.aborted) throw new Error('response_withdrawn')
    await this.write(stored.commandId, stored.body, stored.revision, value); return value
  }
  // Marks one record rejected (same revision CAS as an outcome write); nothing was applied.
  private async reject(row: PermitPending, rejection: string) { await this.write(row.commandId, row.body, row.revision, undefined, undefined, rejection) }
  // Replays the queue in capture order; a chained capture waits for its predecessor. A transient failure stops the pass
  // (everything unsent stays queued, the reason is in ledger.failed); a terminal refusal or rejection marks only its own record
  // and the pass continues. A chained capture whose predecessor was refused, rejected or discarded can never be recorded on
  // the base it was made on: it is marked rejected (offline_predecessor_rejected) for an explicit review instead of waiting
  // forever. It is never re-based automatically: its values were chosen on top of a change that did not happen.
  async sync(signal: AbortSignal, online: () => boolean = () => navigator.onLine) {
    const ledger = { committed: 0, conflicts: 0, refused: 0, rejected: 0, pending: 0, failed: null as string | null }
    const rows = await this.captures(), dead = new Set(rows.filter(permitTerminal).map(r => r.commandId))
    const orphaned = (row: PermitPending) => { const p = row.capture.predecessorCommandId; return !!p && (dead.has(p) || !rows.some(r => r.commandId === p)) }
    for (const row of rows) {
      if (row.outcome || permitTerminal(row)) continue
      if (!online()) { ledger.failed = 'offline'; break }
      try {
        if (row.capture.predecessorCommandId && dead.has(row.capture.predecessorCommandId)) throw new ApiError(409, 'offline_predecessor_pending')
        const outcome = await this.replay(row, signal)
        if (outcome.result === 'MaterialConflict') ledger.conflicts++; else ledger.committed++
      } catch (error) {
        if (error instanceof OfflineRefusedError) { ledger.refused++; dead.add(row.commandId); continue }
        if (error instanceof PermitRejectedError) { ledger.rejected++; dead.add(row.commandId); continue }
        if (error instanceof ApiError && error.status === 409 && error.code === 'offline_predecessor_pending') {
          if (orphaned(row)) { await this.reject(row, predecessorRejected); ledger.rejected++; dead.add(row.commandId) }
          continue
        }
        ledger.failed = error instanceof ApiError ? error.code === 'request_failed' ? String(error.status) : error.code : 'network'; break
      }
    }
    ledger.pending = (await this.captures()).filter(r => !r.outcome && !permitTerminal(r)).length
    return ledger
  }
  async conflict(commandId: string, signal: AbortSignal) {
    this.requireOpen(); if (!isGuid(commandId)) return bad()
    return decodePermitConflict(await request<unknown>(permitOfflineRoot(this.context.vesselId, `/${this.context.id}/conflicts/${commandId}`), signal), this.context, commandId)
  }
  async discard(capture: PermitPending, confirmed: boolean) {
    this.requireOpen(); if (!confirmed) throw new Error('discard_confirmation_required')
    await this.store.remove(capture.commandId, capture.revision)
  }
  async revoke(lost: boolean, signal: AbortSignal) {
    const user = await session(signal); if (!user.authenticated || !user.csrfToken) throw new ApiError(401)
    await request(permitOfflineRoot(this.context.vesselId, `/${this.context.id}/${lost ? 'lost' : 'revoke'}`), signal, { method: 'POST', headers: { 'X-CSRF-TOKEN': user.csrfToken } })
    this.close()
  }
  close() { if (this.closed) return; this.closed = true; this.store.close() }
}
