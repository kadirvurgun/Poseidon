import { IDBFactory, IDBKeyRange } from 'fake-indexeddb'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { ApiError } from './api'
import { emptyAssessment, type RiskAssessmentContent } from './risk-api'
import { changedEffectivenessClaims, decodeRiskOfflineContext, decodeRiskOutcome, isRiskRejection, newEffectivenessClaims, predecessorUnavailable, projectRiskQueue, riskConflictDiff,
  riskOfflineOperations, riskPredecessor, riskQueuedDraft, riskOfflineOps, RiskAssessmentOfflineApplication, type RiskOfflineCapture, type RiskPending } from './risk-assessment-offline'

// OFF-06 (RAD-001-AC3). The risk assessment offline draft queue: closed contract, real WebCrypto + IndexedDB (fake-indexeddb)
// device queue, and the QA OFF-05 findings not repeated here: (a) a deterministic rejection never blocks the queue and a
// chained successor of a rejected predecessor is marked for an explicit decision, (b) the conflict diff covers every field
// and flags server changes that "use my copy" would remove, (e) a committed capture is still a DRAFT (never approved).
const vessel = '11111111-1111-4111-8111-111111111111', tenant = '44444444-4444-4444-8444-444444444444', actor = '55555555-5555-4555-8555-555555555555'
const assessment = '22222222-2222-4222-8222-222222222222'
const guid = (n: number) => `${String(n).repeat(8)}-0000-4000-8000-${String(n).repeat(12)}`
const contextJson = (patch: Record<string, unknown> = {}) => {
  const now = Date.now()
  return { id: guid(3), tenantId: tenant, actorId: actor, vesselId: vessel, deviceId: guid(7), keyId: guid(8), challenge: 'A'.repeat(43) + '=', policyVersion: 'fictional-v1',
    policyDigest: 'B'.repeat(64), authorityDigest: 'C'.repeat(64), sourceVersion: 'synthetic', operations: [...riskOfflineOperations],
    allowedParts: ['assessment', 'hazards', 'controls', 'participants', 'links'], serverTime: new Date(now).toISOString(), expiresAt: new Date(now + 600000).toISOString(),
    retainUntil: new Date(now + 7200000).toISOString(), maxRecords: 32, maxEncryptedBytes: 262144, maxDeviceRecords: 64, maxDeviceEncryptedBytes: 4194304, ...patch }
}
const titled = (title: string): RiskAssessmentContent => ({ ...emptyAssessment(), title })

describe('risk assessment offline contract', () => {
  it('accepts only the exact context of the requested vessel with the closed draft operations', () => {
    expect(riskOfflineOperations).toEqual(['risk-assessment.draft.create.v1', 'risk-assessment.draft.edit.v1'])
    expect(decodeRiskOfflineContext(contextJson(), vessel).operations).toEqual(riskOfflineOperations)
    expect(() => decodeRiskOfflineContext(contextJson({ vesselId: guid(9) }), vessel)).toThrow()
    expect(() => decodeRiskOfflineContext({ ...contextJson(), extra: 1 }, vessel)).toThrow()
    expect(() => decodeRiskOfflineContext(contextJson({ operations: [riskOfflineOps.create, 'risk-assessment.approve.v1'] }), vessel)).toThrow()
  })
  it('never accepts an outcome that leaves the assessment anything but a draft', () => {
    const capture = { commandId: guid(1), operation: riskOfflineOps.edit, assessmentId: assessment, baseVersion: 3 } as RiskOfflineCapture
    const outcome = (patch: Record<string, unknown>) => ({ commandId: guid(1), operation: riskOfflineOps.edit, result: 'Committed', assessmentId: assessment, baseVersion: 3,
      serverVersion: 4, revision: 2, state: 'DRAFT', parentCommandId: null, receivedAt: '2026-12-13T08:00:00Z', ...patch })
    expect(decodeRiskOutcome(outcome({}), capture).state).toBe('DRAFT')
    for (const state of ['IN_REVIEW', 'APPROVED', 'RETURNED']) expect(() => decodeRiskOutcome(outcome({ state }), capture)).toThrow()
    expect(() => decodeRiskOutcome(outcome({ result: 'ServerRetained' }), capture)).toThrow()
  })
  it('classifies deterministic business refusals as terminal and transport, session and server failures as transient', () => {
    for (const [status, code] of [[409, 'assessment_state_locked'], [409, 'offline_assessment_exists'], [422, 'offline_effectiveness_online'], [409, 'offline_replay_refused'], [400, 'invalid_offline_command'], [404, 'resource_unavailable']] as const)
      expect(isRiskRejection(new ApiError(status, code)), code).toBe(true)
    for (const [status, code] of [[401, 'request_failed'], [408, 'request_failed'], [429, 'request_failed'], [500, 'request_failed'], [503, 'request_failed'], [409, 'offline_predecessor_pending'], [409, 'offline_retry'], [403, 'permission_denied']] as const)
      expect(isRiskRejection(new ApiError(status, code)), `${status} ${code}`).toBe(false)
    expect(isRiskRejection(new Error('network'))).toBe(false)
  })
  it('refuses a new control effectiveness PASS offline but keeps a PASS the base already stated', () => {
    const control = (id: string, effectiveness: 'PASS' | 'FAIL' | 'UNKNOWN' | null) => ({ id, description: 'FICTIONAL control', kind: 'EXISTING', owner: null, required: true, barrierRefs: [], barrierType: null, effectiveness, evidenceRefs: [] })
    const hazard = (controls: ReturnType<typeof control>[]) => ({ id: guid(6), step: null, description: 'FICTIONAL hazard', consequences: [], initial: { likelihood: null, severity: null, reason: null },
      controls, barrierRefs: [], residual: { likelihood: null, severity: null, reason: null } })
    const base = { ...emptyAssessment(), hazards: [hazard([control(guid(1), 'PASS'), control(guid(2), null)])] } as RiskAssessmentContent
    expect(newEffectivenessClaims(base, base)).toEqual([])
    expect(newEffectivenessClaims(base, { ...base, hazards: [hazard([control(guid(1), 'PASS'), control(guid(2), 'PASS')])] } as RiskAssessmentContent)).toEqual([guid(2)])
    expect(newEffectivenessClaims(null, base)).toEqual([guid(1)])
    // QA OFF-06 #3: reusing a PASS control id for changed content (or under another hazard) is a new statement.
    const stated = control(guid(1), 'PASS') as ReturnType<typeof control> & { barrierRefs: string[]; barrierType: string | null; evidenceRefs: string[]; owner: string | null }
    for (const changed of [{ ...stated, description: 'FICTIONAL other barrier' }, { ...stated, kind: 'PROPOSED' }, { ...stated, required: false }, { ...stated, barrierRefs: ['FICTIONAL-B'] },
      { ...stated, barrierType: 'PREVENTIVE' }, { ...stated, evidenceRefs: [guid(9)] }]) {
      const captured = { ...base, hazards: [hazard([changed as never, control(guid(2), null)])] } as RiskAssessmentContent
      expect(newEffectivenessClaims(base, captured)).toEqual([guid(1)])
      expect(changedEffectivenessClaims(base, captured)).toEqual([guid(1)])
    }
    const moved = { ...base, hazards: [{ ...hazard([stated as never]), id: guid(5) }] } as RiskAssessmentContent
    expect(newEffectivenessClaims(base, moved)).toEqual([guid(1)])
    expect(newEffectivenessClaims(base, { ...base, hazards: [hazard([{ ...stated, owner: 'FICTIONAL bosun' } as never])] } as RiskAssessmentContent)).toEqual([])
  })
  it('diffs every field and flags the server changes that the captured copy would remove or undo', () => {
    const base = { ...emptyAssessment(), title: 'FICTIONAL base', hazards: [{ id: guid(6), step: null, description: 'FICTIONAL hazard', consequences: [], initial: { likelihood: 'L2', severity: 'S2', reason: null },
      controls: [{ id: guid(1), description: 'FICTIONAL harness', kind: 'EXISTING', owner: null, required: true, barrierRefs: [], barrierType: null, effectiveness: null, evidenceRefs: [] }],
      barrierRefs: [], residual: { likelihood: null, severity: null, reason: null } }] } as RiskAssessmentContent
    const captured = { ...base, title: 'FICTIONAL offline title' } as RiskAssessmentContent
    const server = { ...base, hazards: [{ ...base.hazards[0], controls: [...base.hazards[0].controls, { ...base.hazards[0].controls[0], id: guid(2), description: 'FICTIONAL server-only barrier' }] }],
      stopWorkRequired: true } as RiskAssessmentContent
    const rows = riskConflictDiff({ base, captured, server, baseLinks: [], capturedLinks: [{ kind: 'WorkOrder', id: guid(9) }], serverLinks: [] })
    const byKey = Object.fromEntries(rows.map(r => [r.key, r]))
    expect(byKey.title).toMatchObject({ field: 'title', base: 'FICTIONAL base', captured: 'FICTIONAL offline title', server: 'FICTIONAL base', overwritesServer: false })
    // A control measure the server added since the base: absent from the captured copy, so applying it would remove it.
    const added = rows.find(r => r.key === `hazard:${guid(6)}:control:${guid(2)}`)!
    expect(added).toMatchObject({ field: 'control', captured: undefined, server: 'FICTIONAL server-only barrier', overwritesServer: true })
    expect(byKey.stopWorkRequired).toMatchObject({ base: null, captured: null, server: 'true', overwritesServer: true })
    expect(byKey[`link:WorkOrder:${guid(9)}`]).toMatchObject({ field: 'link', captured: `WorkOrder · ${guid(9)}`, server: undefined, overwritesServer: false })
    expect(rows.filter(r => r.key.startsWith(`hazard:${guid(6)}:control:${guid(2)}`)).map(r => r.field)).toEqual(
      ['control', 'controlKind', 'controlOwner', 'required', 'barriers', 'barrierType', 'effectiveness', 'evidence'])
    expect(rows.find(r => r.key === `hazard:${guid(6)}:control:${guid(2)}:effectiveness`)?.server).toBe('UNKNOWN')
  })
  it('projects refused and rejected captures out of the pending count', () => {
    const row = (id: number, patch: Partial<RiskPending> = {}) => ({ commandId: guid(id), revision: 1, body: '{}', capture: { assessmentId: assessment } as RiskOfflineCapture, ...patch }) as RiskPending
    const q = projectRiskQueue([row(1), row(2, { rejected: 'assessment_state_locked' }), row(3, { refusal: 'offline_capture_outside_lease' })])
    expect(q).toMatchObject({ pending: 1, committed: 0, rejected: [guid(2)], refused: [guid(3)] })
  })
})

// ---- The device queue end to end: real WebCrypto, fake IndexedDB, a scripted server --------------------------------------
type Replay = (capture: RiskOfflineCapture) => { status: number; body: unknown }
let factory: IDBFactory, replay: Replay, replayed: string[]
const json = (status: number, body: unknown) => new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })
const committed = (c: RiskOfflineCapture, serverVersion = c.baseVersion + 1) => ({ status: 200, body: { commandId: c.commandId, operation: c.operation, result: 'Committed',
  assessmentId: c.assessmentId, baseVersion: c.baseVersion, serverVersion, revision: 1, state: 'DRAFT', parentCommandId: c.parentCommandId ?? null, receivedAt: new Date().toISOString() } })
beforeEach(() => {
  factory = new IDBFactory(); vi.stubGlobal('indexedDB', factory); vi.stubGlobal('IDBKeyRange', IDBKeyRange)
  Object.defineProperty(navigator, 'serviceWorker', { configurable: true, value: { register: async () => ({ active: {} }) } })
  replayed = []; replay = c => committed(c)
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const path = url.replace('/api/v1/', '')
    if (path === 'auth/session') return json(200, { authenticated: true, actorId: actor, tenantId: tenant, csrfToken: 'csrf' })
    if (path === `risk-assessment-offline?vesselId=${vessel}`) return init?.method === 'POST' ? json(200, contextJson()) : json(200, { items: [] })
    if (path === `risk-assessment-offline/${guid(3)}/key?vesselId=${vessel}`) return json(200, { state: 'KeyEnrolled' })
    if (path === `risk-assessment-offline/${guid(3)}/replay?vesselId=${vessel}`) {
      const capture = JSON.parse(init!.body as string) as RiskOfflineCapture
      expect((init!.headers as Record<string, string>)['Idempotency-Key']).toBe(capture.commandId)
      replayed.push(capture.commandId); const answer = replay(capture); return json(answer.status, answer.body)
    }
    return json(404, { code: 'resource_unavailable' })
  }))
})
afterEach(() => { vi.unstubAllGlobals(); Reflect.deleteProperty(navigator, 'serviceWorker') })
const tick = () => new Promise(resolve => setTimeout(resolve, 5))
const online = () => true

describe('risk assessment offline device queue', () => {
  it('keeps sending after a deterministic rejection, keeps the rejected draft and never resends it', async () => {
    const app = await RiskAssessmentOfflineApplication.prepare(vessel, new AbortController().signal)
    const first = await app.captureCreate('FICTIONAL-RA-OFF-1', titled('FICTIONAL first'), []); await tick()
    const second = await app.captureCreate('FICTIONAL-RA-OFF-2', titled('FICTIONAL second'), [])
    replay = c => c.commandId === first.commandId ? { status: 409, body: { code: 'offline_assessment_exists' } } : committed(c)
    const ledger = await app.sync(new AbortController().signal, online)
    expect(ledger).toMatchObject({ committed: 1, rejected: 1, failed: null, pending: 0 })
    const rows = await app.captures()
    expect(rows.find(r => r.commandId === first.commandId)?.rejected).toBe('offline_assessment_exists')
    expect(rows.find(r => r.commandId === second.commandId)?.outcome?.state).toBe('DRAFT')
    replayed = []; await app.sync(new AbortController().signal, online)
    expect(replayed).toEqual([])
    await expect(app.discard(rows.find(r => r.commandId === first.commandId)!, false)).rejects.toThrow('discard_confirmation_required')
    await app.discard(rows.find(r => r.commandId === first.commandId)!, true)
    expect((await app.captures()).map(r => r.commandId)).toEqual([second.commandId])
    app.close()
  })
  it('keeps a draft queued on a transient failure and stops the pass', async () => {
    const app = await RiskAssessmentOfflineApplication.prepare(vessel, new AbortController().signal)
    await app.captureCreate('FICTIONAL-RA-OFF-3', titled('FICTIONAL a'), []); await tick()
    await app.captureCreate('FICTIONAL-RA-OFF-4', titled('FICTIONAL b'), [])
    for (const status of [503, 429, 401]) {
      replay = () => ({ status, body: {} }); replayed = []
      const ledger = await app.sync(new AbortController().signal, online)
      expect(ledger.failed).toBe('request_failed')
      expect(replayed).toHaveLength(1)
      expect((await app.captures()).every(r => !r.outcome && !r.rejected && !r.refusal)).toBe(true)
    }
    app.close()
  })
  it('a changed offline policy stops the pass as policyChanged (renew the enrollment) and keeps every draft queued', async () => {
    const app = await RiskAssessmentOfflineApplication.prepare(vessel, new AbortController().signal)
    await app.captureCreate('FICTIONAL-RA-OFF-5', titled('FICTIONAL c'), []); await tick()
    await app.captureCreate('FICTIONAL-RA-OFF-6', titled('FICTIONAL d'), [])
    replay = () => ({ status: 403, body: { code: 'offline_policy_denied' } }); replayed = []
    const ledger = await app.sync(new AbortController().signal, online)
    expect(ledger).toMatchObject({ policyChanged: true, failed: 'offline_policy_denied', pending: 2, rejected: 0 })
    expect(replayed).toHaveLength(1)
    expect((await app.captures()).every(r => !r.outcome && !r.rejected && !r.refusal)).toBe(true)
    app.close()
  })
  it('marks a chained edit whose predecessor was rejected for an explicit decision and rebases it on request', async () => {
    const app = await RiskAssessmentOfflineApplication.prepare(vessel, new AbortController().signal)
    const base = { id: assessment, version: 3, revision: 2 }
    const first = await app.captureEdit(base, titled('FICTIONAL edit 1'), []); await tick()
    const second = await app.captureEdit(base, titled('FICTIONAL edit 2'), [])
    expect(second.predecessorCommandId).toBe(first.commandId)
    replay = c => c.commandId === first.commandId ? { status: 409, body: { code: 'assessment_state_locked' } } : committed(c)
    const ledger = await app.sync(new AbortController().signal, online)
    expect(ledger).toMatchObject({ rejected: 2, committed: 0, failed: null })
    expect(replayed).toEqual([first.commandId])
    const successor = (await app.captures()).find(r => r.commandId === second.commandId)!
    expect(successor.rejected).toBe(predecessorUnavailable)
    const rebased = await app.rebase(successor)
    expect(rebased.commandId).not.toBe(second.commandId)
    expect(rebased.predecessorCommandId).toBeUndefined()
    expect(rebased.content?.title).toBe('FICTIONAL edit 2')
    expect((await app.captures()).map(r => r.commandId)).not.toContain(second.commandId)
    app.close()
  })
  // QA OFF-06 #1: the second edit declares the first's digest only when it was edited from the first's queued content.
  it('chains a second edit on the queued first with its digest only when built on it', async () => {
    const app = await RiskAssessmentOfflineApplication.prepare(vessel, new AbortController().signal)
    const base = { id: assessment, version: 3, revision: 2 }
    const first = await app.captureEdit(base, titled('FICTIONAL edit 1'), []); await tick()
    const rows = await app.captures(), source = riskQueuedDraft(rows, assessment, 3)!
    expect(source.commandId).toBe(first.commandId)
    const built = await app.captureEdit(base, { ...source.capture.content!, workScope: 'FICTIONAL scope' }, [], source.commandId); await tick()
    const digest = Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256', new TextEncoder().encode(source.body))), b => b.toString(16).padStart(2, '0')).join('').toUpperCase()
    expect(built).toMatchObject({ predecessorCommandId: first.commandId, predecessorDigest: digest })
    const fromServer = await app.captureEdit(base, titled('FICTIONAL from the server copy'), [])
    expect(fromServer.predecessorCommandId).toBe(built.commandId); expect(fromServer.predecessorDigest).toBeUndefined()
    const sent: RiskOfflineCapture[] = []; replay = c => { sent.push(c); return committed(c) }
    await app.sync(new AbortController().signal, online)
    expect(sent.map(c => c.commandId)).toEqual([first.commandId, built.commandId, fromServer.commandId])
    expect(sent[1].predecessorDigest).toBe(digest)
    app.close()
  })
  // QA OFF-06 #2: a create committed long ago is already part of the read: never a predecessor.
  it('never chains an edit on a capture whose recorded version is not newer than the read', () => {
    const row = (patch: Partial<RiskPending>) => ({ commandId: guid(1), revision: 1, body: '{}', capture: { commandId: guid(1), assessmentId: assessment, operation: riskOfflineOps.create,
      baseVersion: 0, baseRevision: 0, capturedAt: '2026-12-13T08:00:00Z', content: emptyAssessment(), links: [] } as unknown as RiskOfflineCapture, ...patch }) as RiskPending
    const done = { commandId: guid(1), operation: riskOfflineOps.create, result: 'Committed' as const, assessmentId: assessment, baseVersion: 0, serverVersion: 1, revision: 1, state: 'DRAFT', parentCommandId: null, receivedAt: '2026-12-13T08:01:00Z' }
    expect(riskPredecessor([row({ outcome: done })], assessment, 5)).toBeUndefined()
    expect(riskPredecessor([row({ outcome: { ...done, serverVersion: 6 } })], assessment, 5)).toBe(guid(1))
    expect(riskPredecessor([row({})], assessment, 5)).toBe(guid(1))
    expect(riskQueuedDraft([row({ outcome: done })], assessment, 5)).toBeUndefined()
  })
  it('stores the captured draft only encrypted on the device', async () => {
    const app = await RiskAssessmentOfflineApplication.prepare(vessel, new AbortController().signal)
    await app.captureCreate('FICTIONAL-RA-OFF-5', titled('FICTIONAL secret hazard title'), [])
    const raw: string[] = []
    for (const { name } of await factory.databases()) {
      const db = await new Promise<IDBDatabase>(resolve => { const q = factory.open(name!); q.onsuccess = () => resolve(q.result) })
      for (const store of Array.from(db.objectStoreNames)) raw.push(JSON.stringify(await new Promise(resolve => {
        const q = db.transaction(store).objectStore(store).getAll(); q.onsuccess = () => resolve(q.result) }),
        (_k, v) => ArrayBuffer.isView(v) || Object.prototype.toString.call(v) === '[object ArrayBuffer]' ? new TextDecoder().decode(v as ArrayBuffer) : v))
      db.close()
    }
    expect(raw.join('')).toContain('ciphertext')
    expect(raw.join('')).not.toContain('FICTIONAL secret hazard title')
    expect(raw.join('')).not.toContain('FICTIONAL-RA-OFF-5')
    app.close()
  })
})
