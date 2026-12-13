import { isOfflinePolicyChanged } from './offline-policy-change'
import { ApiError, request, session } from './api'
import { isGuid } from './identifiers'
import { base64, hash, vault, prepareOfflineShell, type KeySlot } from './offline-application'
import { openOfflineRecord, sealOfflineRecord } from './offline-cipher'
import { OfflineEncryptedRecordStore } from './offline-record-store'
import { offlineKeys as exact, offlineInteger as integer, offlineTime as utc } from './offline-capture-contract'
import { envelopeRefusal, OfflineRefusedError, refusalGuard, type OfflineRefusalCode } from './offline-refusal'
import { OfflineLeaseClock, type OfflineLeaseState } from './offline-lease-clock'
import { riskAssessmentStates, riskLinkKinds, type RiskAssessmentContent, type RiskLinkRequest } from './risk-api'

// OFF-06 (RAD-001-AC3): risk assessment drafts (hazard rows, control measures, draft fields) prepared offline and replayed
// safely. Same protocol as the permit-to-work offline namespace (OFF-05): server-owned per-vessel enrollment, nonextractable
// AES-GCM sealed IndexedDB records, P-256 key proof and signed idempotent replay. Only a draft create and a DRAFT edit are
// captured; submit, approve/return, amend and acknowledgement stay online human commands, and a new control effectiveness
// PASS is never captured offline. "Queued" on this device is never "saved"; "recorded" is never "approved".
//
// QA OFF-05 findings applied here: a deterministic business refusal (4xx other than the transient ones) is a terminal
// "rejected" state kept on the device for an explicit keep/discard, the pass continues with the next record; a chained
// capture whose predecessor was refused, rejected or discarded is marked for explicit review instead of waiting forever.
export const riskOfflineOps = { create: 'risk-assessment.draft.create.v1', edit: 'risk-assessment.draft.edit.v1' } as const
export const riskOfflineOperations: readonly string[] = Object.values(riskOfflineOps)
export type RiskOfflineOperation = typeof riskOfflineOps[keyof typeof riskOfflineOps]
const bad = (): never => { throw new ApiError(502, 'invalid_risk_offline_contract') }
const digest = (v: unknown) => typeof v === 'string' && /^[A-F0-9]{64}$/.test(v)
const results = ['Committed', 'MaterialConflict', 'ServerRetained'] as const
export type RiskOfflineContext = { id: string; tenantId: string; actorId: string; vesselId: string; deviceId: string; keyId: string; challenge: string; policyVersion: string
  policyDigest: string; authorityDigest: string; sourceVersion: string; operations: string[]; allowedParts: string[]; serverTime: string; expiresAt: string; retainUntil: string
  maxRecords: number; maxEncryptedBytes: number; maxDeviceRecords: number; maxDeviceEncryptedBytes: number }
export type RiskOfflineOutcome = { commandId: string; operation: RiskOfflineOperation; result: typeof results[number]; assessmentId: string; baseVersion: number; serverVersion: number
  revision: number; state: string; parentCommandId: string | null; receivedAt: string }
export type RiskOfflineCapture = { commandId: string; assessmentId: string; keyId: string; deviceId: string; policyVersion: string; policyDigest: string; sourceVersion: string
  operation: RiskOfflineOperation; baseVersion: number; baseRevision: number; capturedAt: string; offsetMinutes: number; assessmentNo?: string; content?: RiskAssessmentContent
  links?: RiskLinkRequest[]; parentCommandId?: string; expectedServerVersion?: number; choice?: 'keepServer' | 'useCaptured'
  reasonCode?: 'CURRENT_SERVER_RETAINED' | 'INPUT_CORRECTED'; predecessorCommandId?: string; predecessorDigest?: string }
// rejected: a deterministic server refusal code (or offline_predecessor_unavailable, decided on this device). Terminal: never re-sent.
export type RiskPending = { commandId: string; revision: number; body: string; capture: RiskOfflineCapture; outcome?: RiskOfflineOutcome; refusal?: OfflineRefusalCode; rejected?: string }
export type RiskOfflineConflict = { commandId: string; enrollmentId: string; assessmentId: string; operation: string; currentVersion: number; currentRevision: number; state: string
  base: RiskAssessmentContent | null; captured: RiskAssessmentContent | null; server: RiskAssessmentContent | null
  baseLinks: RiskLinkRequest[]; capturedLinks: RiskLinkRequest[]; serverLinks: RiskLinkRequest[]
  choices: ('keepServer' | 'useCaptured')[]; resolved: RiskOfflineOutcome | null }
export type RiskBase = { id: string; version: number; revision: number }
export const predecessorUnavailable = 'offline_predecessor_unavailable'

export function decodeRiskOfflineContext(v: unknown, vessel: string): RiskOfflineContext {
  if (!exact(v, ['id', 'tenantId', 'actorId', 'vesselId', 'deviceId', 'keyId', 'challenge', 'policyVersion', 'policyDigest', 'authorityDigest', 'sourceVersion', 'operations',
    'allowedParts', 'serverTime', 'expiresAt', 'retainUntil', 'maxRecords', 'maxEncryptedBytes', 'maxDeviceRecords', 'maxDeviceEncryptedBytes']) ||
    v.vesselId !== vessel || ['id', 'tenantId', 'actorId', 'deviceId', 'keyId'].some(k => !isGuid(v[k])) || typeof v.challenge !== 'string' || !/^[A-Za-z0-9+/]{43}=$/.test(v.challenge) ||
    typeof v.policyVersion !== 'string' || v.policyVersion.length < 1 || v.policyVersion.length > 80 || !digest(v.policyDigest) || !digest(v.authorityDigest) ||
    typeof v.sourceVersion !== 'string' || !Array.isArray(v.operations) || v.operations.length !== riskOfflineOperations.length ||
    v.operations.some((o, i) => o !== riskOfflineOperations[i]) || !Array.isArray(v.allowedParts) || v.allowedParts.length !== 5 ||
    !utc(v.serverTime) || !utc(v.expiresAt) || !utc(v.retainUntil) || Date.parse(v.expiresAt) <= Date.parse(v.serverTime) || Date.parse(v.retainUntil) < Date.parse(v.expiresAt) ||
    !integer(v.maxRecords, 2, 128) || !integer(v.maxEncryptedBytes, 131072, 4194304) || !integer(v.maxDeviceRecords, v.maxRecords, 512) || !integer(v.maxDeviceEncryptedBytes, v.maxEncryptedBytes, 16777216)) return bad()
  return v as RiskOfflineContext
}
const version = (v: unknown, min = 1) => integer(v, min, 4294967295)
const states: readonly string[] = riskAssessmentStates
// A replay never changes the state: a recorded offline capture leaves a DRAFT (never IN_REVIEW, never APPROVED).
export function decodeRiskOutcome(v: unknown, capture: RiskOfflineCapture): RiskOfflineOutcome {
  if (!exact(v, ['commandId', 'operation', 'result', 'assessmentId', 'baseVersion', 'serverVersion', 'revision', 'state', 'parentCommandId', 'receivedAt']) ||
    v.commandId !== capture.commandId || v.operation !== capture.operation || v.assessmentId !== capture.assessmentId || typeof v.result !== 'string' || !(results as readonly string[]).includes(v.result) ||
    v.baseVersion !== capture.baseVersion || !version(v.serverVersion) || !integer(v.revision, 1, Number.MAX_SAFE_INTEGER) || typeof v.state !== 'string' || !states.includes(v.state) ||
    (v.parentCommandId ?? undefined) !== capture.parentCommandId || !utc(v.receivedAt) ||
    v.result === 'Committed' && v.state !== 'DRAFT' ||
    capture.operation === riskOfflineOps.create && (v.result !== 'Committed' || v.state !== 'DRAFT') || v.result === 'ServerRetained' && !capture.parentCommandId) return bad()
  return v as RiskOfflineOutcome
}
const text = (v: unknown, max = 200) => typeof v === 'string' && v.trim().length > 0 && v.length <= max
const kinds: readonly string[] = riskLinkKinds
const links = (v: unknown): v is RiskLinkRequest[] => Array.isArray(v) && v.length <= 20 && v.every(l => exact(l, ['kind', 'id']) && typeof l.kind === 'string' && kinds.includes(l.kind) && isGuid(l.id))
const content = (v: unknown): v is RiskAssessmentContent => exact(v, ['title', 'operationContext', 'workType', 'workScope', 'methodId', 'hazards', 'stopWorkRequired', 'stopWorkConditions', 'participants']) &&
  Array.isArray(v.hazards) && v.hazards.length <= 30 && Array.isArray(v.stopWorkConditions) && Array.isArray(v.participants) && (v.stopWorkRequired === null || typeof v.stopWorkRequired === 'boolean')
function validCapture(v: unknown, c: RiskOfflineContext, id: string): v is RiskOfflineCapture {
  if (!exact(v, ['commandId', 'assessmentId', 'keyId', 'deviceId', 'policyVersion', 'policyDigest', 'sourceVersion', 'operation', 'baseVersion', 'baseRevision', 'capturedAt', 'offsetMinutes'],
    ['assessmentNo', 'content', 'links', 'parentCommandId', 'expectedServerVersion', 'choice', 'reasonCode', 'predecessorCommandId', 'predecessorDigest']) || v.commandId !== id || !isGuid(id) ||
    !isGuid(v.assessmentId) || v.keyId !== c.keyId || v.deviceId !== c.deviceId || v.policyVersion !== c.policyVersion || v.policyDigest !== c.policyDigest || v.sourceVersion !== c.sourceVersion ||
    typeof v.operation !== 'string' || !riskOfflineOperations.includes(v.operation) || !utc(v.capturedAt) || !integer(v.offsetMinutes, -840, 840)) return false
  const has = (k: string) => Object.hasOwn(v, k)
  if (v.parentCommandId !== undefined)
    return isGuid(v.parentCommandId) && v.parentCommandId !== id && v.operation === riskOfflineOps.edit && version(v.baseVersion) && v.expectedServerVersion === v.baseVersion &&
      ['assessmentNo', 'content', 'links', 'predecessorCommandId', 'predecessorDigest'].every(k => !has(k)) &&
      (v.choice === 'keepServer' && v.reasonCode === 'CURRENT_SERVER_RETAINED' || v.choice === 'useCaptured' && v.reasonCode === 'INPUT_CORRECTED')
  if (['expectedServerVersion', 'choice', 'reasonCode'].some(has) || v.predecessorCommandId !== undefined && (!isGuid(v.predecessorCommandId) || v.predecessorCommandId === id) ||
    has('predecessorDigest') && (v.predecessorCommandId === undefined || !digest(v.predecessorDigest)) || !content(v.content) || !links(v.links)) return false
  return v.operation === riskOfflineOps.create
    ? v.baseVersion === 0 && v.baseRevision === 0 && !has('predecessorCommandId') && text(v.assessmentNo, 50)
    : version(v.baseVersion) && integer(v.baseRevision, 1, Number.MAX_SAFE_INTEGER) && !has('assessmentNo')
}
export function decodeRiskCapture(v: unknown, c: RiskOfflineContext, id: string): RiskOfflineCapture { return validCapture(v, c, id) ? v : bad() }
export function decodeRiskConflict(v: unknown, c: RiskOfflineContext, commandId: string): RiskOfflineConflict {
  if (!exact(v, ['commandId', 'enrollmentId', 'assessmentId', 'operation', 'currentVersion', 'currentRevision', 'state', 'base', 'captured', 'server', 'baseLinks', 'capturedLinks',
    'serverLinks', 'choices', 'resolved']) ||
    v.commandId !== commandId || v.enrollmentId !== c.id || !isGuid(v.assessmentId) || v.operation !== riskOfflineOps.edit ||
    !version(v.currentVersion) || !integer(v.currentRevision, 1, Number.MAX_SAFE_INTEGER) || typeof v.state !== 'string' || !states.includes(v.state) ||
    [v.base, v.captured, v.server].some(x => x !== null && !content(x)) || !links(v.baseLinks) || !links(v.capturedLinks) || !links(v.serverLinks) ||
    !Array.isArray(v.choices) || v.choices.some(x => x !== 'keepServer' && x !== 'useCaptured') || new Set(v.choices).size !== v.choices.length ||
    v.resolved !== null && v.choices.length > 0) return bad()
  return v as RiskOfflineConflict
}
// OFF-01: refused and rejected captures are neither pending nor committed; they wait for an explicit keep/discard.
export const projectRiskQueue = (rows: readonly RiskPending[]) => ({
  pending: rows.filter(r => !r.outcome && !r.refusal && !r.rejected).length, committed: rows.filter(r => r.outcome && r.outcome.result !== 'MaterialConflict').length,
  conflicts: rows.filter(r => r.outcome?.result === 'MaterialConflict' && !rows.some(x => x.capture.parentCommandId === r.commandId)).map(r => r.commandId),
  refused: rows.filter(r => !!r.refusal).map(r => r.commandId), rejected: rows.filter(r => !!r.rejected).map(r => r.commandId) })
// The newest live capture of the same assessment made against the same read (or the device's own create of it).
// QA OFF-06 #2: a capture whose recorded server version is not newer than the read is already part of that read (a create
// committed long ago): it is never a predecessor, so it never forces a false conflict against an old base.
export function riskPredecessorRow(rows: readonly RiskPending[], assessment: string, baseVersion: number): RiskPending | undefined {
  return rows.filter(r => !r.refusal && !r.rejected && !r.capture.parentCommandId && r.capture.assessmentId === assessment &&
    (!r.outcome || r.outcome.serverVersion > baseVersion) && (r.capture.baseVersion === baseVersion || r.capture.operation === riskOfflineOps.create))
    .sort((a, b) => Date.parse(b.capture.capturedAt) - Date.parse(a.capture.capturedAt))[0]
}
export const riskPredecessor = (rows: readonly RiskPending[], assessment: string, baseVersion: number) => riskPredecessorRow(rows, assessment, baseVersion)?.commandId
// QA OFF-06 #1: the content an editor of this assessment must open from while a change is queued on this device: the newest
// live queued capture (labelled as queued content), never the server copy. Saving then chains on it with its digest.
export function riskQueuedDraft(rows: readonly RiskPending[], assessment: string, baseVersion: number) {
  const row = riskPredecessorRow(rows, assessment, baseVersion)
  return row?.capture.content && row.capture.links ? row : undefined
}
// Transient: nothing deterministic was decided (network, session, rate, server, lease to renew, predecessor in flight). Not a rejection
// either: offline_policy_denied (the record stays queued) is surfaced by sync() as policyChanged so the person renews the enrollment.
const transientCodes = ['offline_retry', 'offline_recovery_required', 'offline_predecessor_pending', 'csrf_invalid', 'command_outcome_withheld', 'offline_policy_denied', 'human_authority_required', 'permission_denied']
export function isRiskRejection(error: unknown): error is ApiError {
  return error instanceof ApiError && [400, 404, 409, 410, 422].includes(error.status) && !transientCodes.includes(error.code)
}

const limits = { plaintextBytes: 262144, contextBytes: 4096 }
const database = 'poseidon.offline.risk-assessment.v1'
const rejectionCode = (v: unknown): v is string => typeof v === 'string' && /^[a-z][a-z0-9_]{0,63}$/.test(v)
export const riskOfflineRoot = (vessel: string, suffix = '') => { if (!isGuid(vessel)) return bad(); return `risk-assessment-offline${suffix}?vesselId=${vessel}` }
const slotOf = (c: Pick<RiskOfflineContext, 'tenantId' | 'actorId' | 'vesselId' | 'id' | 'deviceId' | 'keyId' | 'policyDigest' | 'authorityDigest' | 'sourceVersion'>) =>
  hash(JSON.stringify(['risk-assessment-capture-v1', c.tenantId, c.actorId, c.vesselId, c.id, c.deviceId, c.keyId, c.policyDigest, c.authorityDigest, c.sourceVersion]))
type Inventory = { items: { id: string; expiresAt: string; retainUntil: string; revokedAt: string | null; policyVersion: string }[] }
type Envelope = { outcome?: RiskOfflineOutcome; refusal?: OfflineRefusalCode; rejected?: string }

export class RiskAssessmentOfflineApplication {
  private closed = false
  private constructor(readonly context: RiskOfflineContext, private keys: KeySlot, private slot: string, private store: OfflineEncryptedRecordStore, private started: OfflineLeaseClock) {}
  // Online only (§7.3): the server issues or renews the enrollment. An existing enrollment of this device is renewed so its
  // retained queue stays readable; without its local key a new enrollment is created and the old data stays retained.
  static async prepare(vessel: string, signal: AbortSignal) {
    if (!isGuid(vessel)) return bad()
    const listed = await request<unknown>(riskOfflineRoot(vessel), signal) as Inventory
    if (!exact(listed, ['items']) || !Array.isArray(listed.items)) return bad()
    for (const item of listed.items) {
      if (!isGuid(item.id) || item.revokedAt !== null || Date.parse(item.retainUntil) <= Date.now()) continue
      try { return await RiskAssessmentOfflineApplication.authorize(vessel, item.id, signal) }
      catch (error) { if (!(error instanceof Error && error.message === 'key_lost_data_retained') && !(error instanceof ApiError && error.status === 403)) throw error }
    }
    return RiskAssessmentOfflineApplication.authorize(vessel, null, signal)
  }
  static async authorize(vessel: string, enrollment: string | null, signal: AbortSignal) {
    const user = await session(signal)
    if (!user.authenticated || !isGuid(user.actorId) || !isGuid(user.tenantId) || !user.csrfToken || enrollment !== null && !isGuid(enrollment)) throw new ApiError(401)
    const started = OfflineLeaseClock.start()
    const ctx = decodeRiskOfflineContext(await request<unknown>(riskOfflineRoot(vessel, enrollment ? `/${enrollment}/renew` : ''), signal,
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
    const app = new RiskAssessmentOfflineApplication(ctx, keys, slot, store, started)
    try {
      if (!enrollment) {
        const publicKey = base64(await crypto.subtle.exportKey('spki', keys.signing.publicKey))
        const proof = base64(await crypto.subtle.sign({ name: 'ECDSA', hash: 'SHA-256' }, keys.signing.privateKey, new TextEncoder().encode(`risk-assessment/${vessel}/${ctx.id}/${ctx.keyId}/${ctx.challenge}`)))
        const status = await request<unknown>(riskOfflineRoot(vessel, `/${ctx.id}/key`), signal, { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': user.csrfToken }, body: JSON.stringify({ publicKey, proof }) })
        if (!exact(status, ['state']) || status.state !== 'KeyEnrolled') return bad()
      }
      return app
    } catch (error) { app.close(); throw error }
  }
  active() { return this.leaseState() === 'active' }
  private lifetime() { return Math.min(Date.parse(this.context.expiresAt), Date.parse(this.context.retainUntil)) - Date.parse(this.context.serverTime) }
  // OFF-01: monotonic AND wall elapsed time; a disagreement closes writes until online refresh.
  leaseState(): OfflineLeaseState | 'closed' { return this.closed ? 'closed' : this.started.state(this.lifetime()) }
  private requireActive() { if (!this.active()) throw new Error('reauthorization_required_data_retained') }
  private requireOpen() { if (this.closed) throw new Error('reauthorization_required_data_retained') }
  private aad(commandId: string) {
    const c = this.context
    return { tenantId: c.tenantId, actorId: c.actorId, vesselId: c.vesselId, deviceId: c.deviceId, sessionBinding: `risk-assessment/${c.vesselId}/${c.id}`,
      policyVersion: `${c.policyVersion}/${c.policyDigest}/${c.authorityDigest}/${c.sourceVersion}`, commandId }
  }
  private async reserve() {
    this.requireOpen()
    await vault<void>((s, done) => { const q = s.get(this.slot); q.onsuccess = () => { const row = q.result as KeySlot | undefined
      if (!row || row.invocations >= 4096) { s.transaction.abort(); return } s.put({ ...row, invocations: row.invocations + 1 }); done(undefined) } })
  }
  private async write(id: string, body: string, revision: number | null, envelope: Envelope = {}) {
    await this.reserve()
    const sealed = await sealOfflineRecord(crypto, this.keys.key, this.aad(id), new TextEncoder().encode(JSON.stringify({ body, ...envelope })), limits)
    this.requireOpen(); await this.store.put(id, sealed, revision)
  }
  // The retained queue is readable while the enrollment is open, also after the capture lease ended (sync needs it).
  async captures(): Promise<RiskPending[]> {
    this.requireOpen(); const values: RiskPending[] = []
    for (const row of await this.store.listRetained(128)) {
      const stored = await this.store.read(row.commandId); if (!stored) continue
      const value: unknown = JSON.parse(new TextDecoder().decode(await openOfflineRecord(crypto, this.keys.key, this.aad(row.commandId), stored.sealed, limits)))
      if (!exact(value, ['body'], ['outcome', 'refusal', 'rejected']) || typeof value.body !== 'string' ||
        value.rejected !== undefined && (!rejectionCode(value.rejected) || value.outcome !== undefined || value.refusal !== undefined)) return bad()
      const refusal = envelopeRefusal(value), capture = decodeRiskCapture(JSON.parse(value.body), this.context, row.commandId)
      values.push({ commandId: row.commandId, revision: row.revision, body: value.body, capture,
        ...(value.outcome === undefined ? {} : { outcome: decodeRiskOutcome(value.outcome, capture) }), ...(refusal ? { refusal } : {}),
        ...(value.rejected === undefined ? {} : { rejected: value.rejected as string }) })
    }
    return values.sort((a, b) => Date.parse(a.capture.capturedAt) - Date.parse(b.capture.capturedAt) || a.commandId.localeCompare(b.commandId))
  }
  private frame(assessmentId: string, operation: RiskOfflineOperation, base: { version: number; revision: number }) {
    const c = this.context, now = new Date()
    return { commandId: crypto.randomUUID(), assessmentId, keyId: c.keyId, deviceId: c.deviceId, policyVersion: c.policyVersion, policyDigest: c.policyDigest, sourceVersion: c.sourceVersion,
      operation, baseVersion: base.version, baseRevision: base.revision, capturedAt: now.toISOString(), offsetMinutes: -now.getTimezoneOffset() }
  }
  // Durable first: the frozen command is sealed in IndexedDB before any network attempt.
  private async seal(command: RiskOfflineCapture) {
    const body = JSON.stringify(command); decodeRiskCapture(JSON.parse(body), this.context, command.commandId)
    await this.write(command.commandId, body, null); return command
  }
  // A new assessment drafted offline. Saving the same unsent draft again replaces it (same assessment id, one create).
  async captureCreate(assessmentNo: string, value: RiskAssessmentContent, linked: RiskLinkRequest[], assessmentId?: string) {
    this.requireActive()
    const rows = await this.captures(), no = assessmentNo.trim()
    const live = (r: RiskPending) => r.capture.operation === riskOfflineOps.create && !r.outcome && !r.refusal && !r.rejected
    const earlier = rows.find(r => live(r) && (assessmentId ? r.capture.assessmentId === assessmentId : r.capture.assessmentNo === no))
    if (rows.some(r => live(r) && r.capture.assessmentNo === no && r !== earlier)) throw new Error('offline_assessment_number_queued')
    const id = earlier?.capture.assessmentId ?? assessmentId ?? crypto.randomUUID()
    const command = await this.seal({ ...this.frame(id, riskOfflineOps.create, { version: 0, revision: 0 }), assessmentNo: no, content: value, links: linked })
    if (earlier) await this.store.remove(earlier.commandId, earlier.revision)
    return command
  }
  // Hazard rows and control measures are part of the draft content; each save of an existing DRAFT is one edit capture.
  // basedOn = the queued capture the editor opened from (riskQueuedDraft), undefined = the server copy. QA OFF-06 #1: the
  // capture declares its predecessor's digest only when it was edited from that predecessor's content; an edit made from the
  // server copy while an earlier change is queued still chains (order) but conflicts on the server instead of erasing it.
  async captureEdit(base: RiskBase, value: RiskAssessmentContent, linked: RiskLinkRequest[], basedOn?: string) {
    this.requireActive()
    if (!isGuid(base.id) || !version(base.version) || !integer(base.revision, 1, Number.MAX_SAFE_INTEGER)) return bad()
    const predecessor = riskPredecessorRow(await this.captures(), base.id, base.version)
    const chain = !predecessor ? {} : basedOn === predecessor.commandId
      ? { predecessorCommandId: predecessor.commandId, predecessorDigest: (await hash(predecessor.body)).toUpperCase() } : { predecessorCommandId: predecessor.commandId }
    return this.seal({ ...this.frame(base.id, riskOfflineOps.edit, base), content: value, links: linked, ...chain })
  }
  // QA OFF-05: a capture whose predecessor is gone (refused, rejected or discarded) is captured again, explicitly, as a new
  // command against its own read (new key; it may then conflict, never overwrite). The old record is removed only afterwards.
  async rebase(row: RiskPending) {
    this.requireActive()
    if (row.rejected !== predecessorUnavailable || row.capture.operation !== riskOfflineOps.edit || !row.capture.content || !row.capture.links) return bad()
    const c = row.capture, rows = (await this.captures()).filter(r => r.commandId !== row.commandId && r.commandId !== c.predecessorCommandId)
    const predecessor = riskPredecessor(rows, c.assessmentId, c.baseVersion)
    const next = await this.seal({ ...this.frame(c.assessmentId, riskOfflineOps.edit, { version: c.baseVersion, revision: c.baseRevision }), content: c.content, links: c.links,
      ...(predecessor ? { predecessorCommandId: predecessor } : {}) })
    await this.store.remove(row.commandId, row.revision)
    return next
  }
  // An explicit human resolution of a recorded conflict: no values, only the choice and its reason.
  async captureResolution(conflict: RiskOfflineConflict, choice: 'keepServer' | 'useCaptured') {
    this.requireActive()
    if (conflict.enrollmentId !== this.context.id || !conflict.choices.includes(choice) || conflict.operation !== riskOfflineOps.edit) return bad()
    return this.seal({ ...this.frame(conflict.assessmentId, riskOfflineOps.edit, { version: conflict.currentVersion, revision: conflict.currentRevision }),
      parentCommandId: conflict.commandId, expectedServerVersion: conflict.currentVersion, choice, reasonCode: choice === 'keepServer' ? 'CURRENT_SERVER_RETAINED' : 'INPUT_CORRECTED' })
  }
  private async reject(row: RiskPending, code: string) { await this.write(row.commandId, row.body, row.revision, { rejected: rejectionCode(code) ? code : 'request_failed' }) }
  async replay(capture: RiskPending, signal: AbortSignal) {
    this.requireOpen(); const stored = (await this.captures()).find(c => c.commandId === capture.commandId)
    if (!stored || stored.revision !== capture.revision || stored.body !== capture.body) return bad()
    if (stored.outcome) return stored.outcome
    // OFF-01: a server refusal is terminal on this device; never re-sent, kept until an explicit keep/discard.
    if (stored.refusal) throw new OfflineRefusedError(stored.refusal)
    if (stored.rejected) throw new ApiError(409, stored.rejected)
    const user = await session(signal)
    if (!user.authenticated || user.actorId !== this.context.actorId || user.tenantId !== this.context.tenantId || !user.csrfToken) { this.close(); throw new ApiError(403) }
    const bodyDigest = (await hash(stored.body)).toUpperCase(); await this.reserve()
    const signature = base64(await crypto.subtle.sign({ name: 'ECDSA', hash: 'SHA-256' }, this.keys.signing.privateKey, new TextEncoder().encode(bodyDigest)))
    let answer: unknown
    try {
      answer = await refusalGuard(stored, () => request<unknown>(riskOfflineRoot(this.context.vesselId, `/${this.context.id}/replay`), signal,
        { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': user.csrfToken, 'Idempotency-Key': stored.commandId, 'X-Offline-Hash': bodyDigest, 'X-Offline-Signature': signature }, body: stored.body }),
        refusal => this.write(stored.commandId, stored.body, stored.revision, { refusal }))
    } catch (error) {
      // A deterministic business refusal is terminal: kept on the device with its code for an explicit keep/discard.
      if (isRiskRejection(error)) await this.reject(stored, error.code)
      throw error
    }
    const value = decodeRiskOutcome(answer, stored.capture)
    if (signal.aborted) throw new Error('response_withdrawn')
    await this.write(stored.commandId, stored.body, stored.revision, { outcome: value }); return value
  }
  // Replays the queue in capture order. A transient failure stops the pass (everything unsent stays queued); a terminal refusal
  // or rejection marks only its own record and the pass goes on. A chained capture whose predecessor is no longer live on this
  // device (refused, rejected, discarded) is marked offline_predecessor_unavailable for an explicit decision, never left waiting.
  async sync(signal: AbortSignal, online: () => boolean = () => navigator.onLine) {
    const ledger = { committed: 0, conflicts: 0, refused: 0, rejected: 0, pending: 0, failed: null as string | null, policyChanged: false }
    for (const row of await this.captures()) {
      if (row.outcome || row.refusal || row.rejected) continue
      if (!online()) { ledger.failed = 'offline'; break }
      const current = await this.captures(), predecessor = row.capture.predecessorCommandId ? current.find(r => r.commandId === row.capture.predecessorCommandId) : undefined
      if (row.capture.predecessorCommandId && (!predecessor || predecessor.refusal || predecessor.rejected)) {
        await this.reject(current.find(r => r.commandId === row.commandId)!, predecessorUnavailable); ledger.rejected++; continue
      }
      try {
        const outcome = await this.replay(current.find(r => r.commandId === row.commandId)!, signal)
        if (outcome.result === 'MaterialConflict') ledger.conflicts++; else ledger.committed++
      } catch (error) {
        if (error instanceof OfflineRefusedError) { ledger.refused++; continue }
        if (error instanceof ApiError && error.status === 409 && error.code === 'offline_predecessor_pending') continue
        if (isRiskRejection(error)) { ledger.rejected++; continue }
        // OFF-09 QA: a changed offline policy is not transient: the pass stops and the person must renew the enrollment.
        ledger.policyChanged = isOfflinePolicyChanged(error)
        ledger.failed = error instanceof ApiError ? error.code ?? String(error.status) : 'network'; break
      }
    }
    ledger.pending = (await this.captures()).filter(r => !r.outcome && !r.refusal && !r.rejected).length
    return ledger
  }
  async conflict(commandId: string, signal: AbortSignal) {
    this.requireOpen(); if (!isGuid(commandId)) return bad()
    return decodeRiskConflict(await request<unknown>(riskOfflineRoot(this.context.vesselId, `/${this.context.id}/conflicts/${commandId}`), signal), this.context, commandId)
  }
  async discard(capture: RiskPending, confirmed: boolean) {
    this.requireOpen(); if (!confirmed) throw new Error('discard_confirmation_required')
    await this.store.remove(capture.commandId, capture.revision)
  }
  async revoke(lost: boolean, signal: AbortSignal) {
    const user = await session(signal); if (!user.authenticated || !user.csrfToken) throw new ApiError(401)
    await request(riskOfflineRoot(this.context.vesselId, `/${this.context.id}/${lost ? 'lost' : 'revoke'}`), signal, { method: 'POST', headers: { 'X-CSRF-TOKEN': user.csrfToken } })
    this.close()
  }
  close() { if (this.closed) return; this.closed = true; this.store.close() }
}

// ---- Conflict diff (QA OFF-05 b) ----------------------------------------------------------------------------------------
// Every content field, hazard row, control measure, residual risk input, stop condition, participant and linked record is
// compared. A row where applying the captured copy would remove or undo something the server copy added or changed since
// the base is flagged (overwritesServer): the person sees it and must confirm before "use my copy".
export type RiskDiffValue = string | null | undefined // undefined = not present in this copy; null = present but not set (UNKNOWN)
export type RiskDiffRow = { key: string; field: string; hazard?: string; control?: string; base: RiskDiffValue; captured: RiskDiffValue; server: RiskDiffValue; overwritesServer: boolean }
const rating = (r: { likelihood: string | null; severity: string | null; reason: string | null } | null | undefined) =>
  !r || r.likelihood === null && r.severity === null && r.reason === null ? null : `${r.likelihood ?? '?'} / ${r.severity ?? '?'}${r.reason ? ` · ${r.reason}` : ''}`
const list = (values: readonly string[] | null | undefined) => !values || values.length === 0 ? null : values.join('; ')
function flatten(c: RiskAssessmentContent | null, linked: readonly RiskLinkRequest[]) {
  const out = new Map<string, { field: string; hazard?: string; control?: string; value: string | null }>()
  if (!c) return out
  const put = (key: string, field: string, value: string | null | undefined, hazard?: string, control?: string) => out.set(key, { field, hazard, control, value: value ?? null })
  put('title', 'title', c.title); put('operationContext', 'operationContext', c.operationContext); put('workType', 'workType', c.workType); put('workScope', 'workScope', c.workScope)
  put('methodId', 'methodId', c.methodId); put('stopWorkRequired', 'stopWorkRequired', c.stopWorkRequired === null ? null : String(c.stopWorkRequired))
  for (const s of c.stopWorkConditions) put(`stop:${s.id}`, 'stopCondition', s.description)
  for (const p of c.participants) put(`participant:${p.actorId}:${p.role}`, 'participant', `${p.role} · ${p.actorId}`)
  for (const h of c.hazards) {
    const hk = `hazard:${h.id}`, name = h.description || h.id.slice(0, 8)
    put(hk, 'hazard', h.description, name); put(`${hk}:step`, 'step', h.step, name); put(`${hk}:consequences`, 'consequences', list(h.consequences), name)
    put(`${hk}:initial`, 'initialRisk', rating(h.initial), name); put(`${hk}:residual`, 'residualRisk', rating(h.residual), name); put(`${hk}:barriers`, 'barriers', list(h.barrierRefs), name)
    for (const x of h.controls) {
      const ck = `${hk}:control:${x.id}`, cname = x.description || x.id.slice(0, 8)
      put(ck, 'control', x.description, name, cname); put(`${ck}:kind`, 'controlKind', x.kind, name, cname); put(`${ck}:owner`, 'controlOwner', x.owner, name, cname)
      put(`${ck}:required`, 'required', String(x.required), name, cname); put(`${ck}:barriers`, 'barriers', list(x.barrierRefs), name, cname)
      put(`${ck}:barrierType`, 'barrierType', x.barrierType ?? null, name, cname); put(`${ck}:effectiveness`, 'effectiveness', x.effectiveness ?? 'UNKNOWN', name, cname)
      put(`${ck}:evidence`, 'evidence', list(x.evidenceRefs ?? []), name, cname)
    }
  }
  for (const l of linked) put(`link:${l.kind}:${l.id}`, 'link', `${l.kind} · ${l.id}`)
  return out
}
export function riskConflictDiff(conflict: Pick<RiskOfflineConflict, 'base' | 'captured' | 'server' | 'baseLinks' | 'capturedLinks' | 'serverLinks'>): RiskDiffRow[] {
  const base = flatten(conflict.base, conflict.baseLinks), captured = flatten(conflict.captured, conflict.capturedLinks), server = flatten(conflict.server, conflict.serverLinks)
  const keys = [...new Set([...captured.keys(), ...server.keys()])]
  const rows: RiskDiffRow[] = []
  for (const key of keys) {
    const c = captured.get(key), s = server.get(key), b = conflict.base ? base.get(key) : undefined, meta = c ?? s!
    const cv = c ? c.value : undefined, sv = s ? s.value : undefined, bv = conflict.base ? (b ? b.value : undefined) : undefined
    if (cv === sv) continue
    // The server copy differs from the base here and the captured copy does not carry that server value: "use my copy" undoes it.
    const overwritesServer = conflict.base === null ? sv !== undefined : sv !== bv
    rows.push({ key, field: meta.field, hazard: meta.hazard, control: meta.control, base: bv, captured: cv, server: sv, overwritesServer })
  }
  return rows
}

// Mirror of RiskAssessmentOfflineRules.NewEffectivenessClaims: the controls stated PASS that the base copy did not state PASS
// for the same statement. QA OFF-06 #3: a PASS is kept only for the same control id under the same hazard with unchanged
// description, kind, required, barrier references, barrier type and evidence references; reusing an id for changed content
// is a new statement. Such a capture is refused on the device before it is queued (the server refuses it too: 422
// offline_effectiveness_online).
type Control = RiskAssessmentContent['hazards'][number]['controls'][number]
const statement = (c: Control) => JSON.stringify([c.description, c.kind, c.required, c.barrierRefs ?? [], c.barrierType ?? null, c.evidenceRefs ?? []])
export function newEffectivenessClaims(base: RiskAssessmentContent | null | undefined, captured: RiskAssessmentContent): string[] {
  const stated = new Map<string, { hazard: string; statement: string }>()
  for (const h of base?.hazards ?? []) for (const c of h.controls) if (c.effectiveness === 'PASS' && !stated.has(c.id)) stated.set(c.id, { hazard: h.id, statement: statement(c) })
  return captured.hazards.flatMap(h => h.controls.filter(c => {
    if (c.effectiveness !== 'PASS') return false
    const s = stated.get(c.id)
    return !s || s.hazard !== h.id || s.statement !== statement(c)
  }).map(c => c.id))
}
// The claims that reuse a control already stated PASS on the base for changed content (a clearer message on the device).
export function changedEffectivenessClaims(base: RiskAssessmentContent | null | undefined, captured: RiskAssessmentContent): string[] {
  const ids = new Set((base?.hazards ?? []).flatMap(h => h.controls).filter(c => c.effectiveness === 'PASS').map(c => c.id))
  return newEffectivenessClaims(base, captured).filter(id => ids.has(id))
}
