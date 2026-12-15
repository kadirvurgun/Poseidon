import { afterEach, describe, expect, it, vi } from 'vitest'
import { ApiError } from './api'
import { emptyPermit } from './permit-api'
import { decodePermitCapture, decodePermitConflict, decodePermitOfflineContext, decodePermitOutcome, permitConflictDiff, permitOfflineOperations, permitOfflineOps, permitOfflineRoot,
  permitPredecessor, permitQueuedDraft, permitRejectionOf, PermitToWorkOfflineApplication, predecessorRejected, projectPermitQueue, validGasMeasurementTime,
  type PermitOfflineCapture, type PermitPending } from './permit-to-work-offline'

// OFF-05 (RAD-001-AC2) strict consumer of /api/v1/permit-to-work-offline. Extra members, foreign scope, a workflow step as an
// operation, a created permit outside DRAFT or a resolution carrying values are contract breaches, never ignored.
const vessel = '11111111-1111-4111-8111-111111111111', permit = '22222222-2222-4222-8222-222222222222'
const guid = (n: number) => `${String(n).repeat(8)}-0000-4000-8000-${String(n).repeat(12)}`
const context = (patch: Record<string, unknown> = {}) => ({ id: guid(3), tenantId: guid(4), actorId: guid(5), vesselId: vessel, deviceId: guid(7), keyId: guid(8),
  challenge: 'A'.repeat(43) + '=', policyVersion: 'fictional-v1', policyDigest: 'B'.repeat(64), authorityDigest: 'C'.repeat(64), sourceVersion: 'synthetic',
  operations: [...permitOfflineOperations], allowedParts: ['application', 'hazards', 'team', 'gasMeasurement', 'isolationPoint'], serverTime: '2026-12-13T08:00:00Z',
  expiresAt: '2026-12-13T08:10:00Z', retainUntil: '2026-12-13T10:00:00Z', maxRecords: 32, maxEncryptedBytes: 262144, maxDeviceRecords: 64, maxDeviceEncryptedBytes: 4194304, ...patch })
const c = decodePermitOfflineContext(context(), vessel)
const frame = (operation: string, id = guid(1), patch: Record<string, unknown> = {}) => ({ commandId: id, permitId: permit, keyId: c.keyId, deviceId: c.deviceId, policyVersion: c.policyVersion,
  policyDigest: c.policyDigest, sourceVersion: c.sourceVersion, operation, baseVersion: 9, baseRevision: 4, capturedAt: '2026-12-13T08:01:00Z', offsetMinutes: 180, ...patch })
const gas = { id: guid(6), measuredAt: '2026-12-13T07:59:00Z', location: 'FICTIONAL tank top', o2: 20.9, lel: 0, h2s: null, co: null, device: 'FICTIONAL meter', calibrationDueOn: '2027-01-01' }

describe('permit-to-work offline contract', () => {
  it('accepts only the exact context of the requested vessel with the closed operation set', () => {
    expect(c.operations).toEqual(permitOfflineOperations)
    expect(() => decodePermitOfflineContext(context({ vesselId: guid(9) }), vessel)).toThrow()
    expect(() => decodePermitOfflineContext({ ...context(), extra: true }, vessel)).toThrow()
    expect(() => decodePermitOfflineContext(context({ operations: [...permitOfflineOperations.slice(0, 3), 'permit-to-work.approve.v1'] }), vessel)).toThrow()
    expect(() => decodePermitOfflineContext(context({ expiresAt: '2026-12-13T07:00:00Z' }), vessel)).toThrow()
    expect(permitOfflineRoot(vessel, '/x')).toBe(`permit-to-work-offline/x?vesselId=${vessel}`)
  })
  it('keeps every capture to its closed shape: draft content, one gas reading or one planned isolation point', () => {
    const create = frame(permitOfflineOps.create, guid(1), { baseVersion: 0, baseRevision: 0, permitNo: 'FICTIONAL-OFF-1', content: emptyPermit() })
    expect(decodePermitCapture(create, c, guid(1)).operation).toBe(permitOfflineOps.create)
    expect(() => decodePermitCapture({ ...create, baseVersion: 3 }, c, guid(1))).toThrow()
    expect(() => decodePermitCapture({ ...create, predecessorCommandId: guid(2) }, c, guid(1))).toThrow()
    const edit = frame(permitOfflineOps.edit, guid(1), { content: { ...emptyPermit(), title: 'FICTIONAL offline' }, predecessorCommandId: guid(2) })
    expect(decodePermitCapture(edit, c, guid(1)).predecessorCommandId).toBe(guid(2))
    expect(() => decodePermitCapture({ ...edit, gas }, c, guid(1))).toThrow()
    expect(() => decodePermitCapture({ ...edit, predecessorCommandId: guid(1) }, c, guid(1))).toThrow()
    expect(decodePermitCapture(frame(permitOfflineOps.gas, guid(1), { gas }), c, guid(1)).gas?.o2).toBe(20.9)
    expect(() => decodePermitCapture(frame(permitOfflineOps.gas, guid(1), { gas: { ...gas, o2: null, lel: null } }), c, guid(1))).toThrow()
    const isolation = { pointId: guid(6), description: 'FICTIONAL breaker 3', method: 'FICTIONAL lock 12', assetId: null }
    expect(decodePermitCapture(frame(permitOfflineOps.isolation, guid(1), { isolation }), c, guid(1)).isolation?.description).toBe('FICTIONAL breaker 3')
    expect(() => decodePermitCapture(frame(permitOfflineOps.isolation, guid(1), { isolation: { ...isolation, action: 'VERIFY' } }), c, guid(1))).toThrow()
    // A workflow step is never an offline operation.
    for (const step of ['SUBMIT', 'APPROVE', 'ACTIVATE', 'CLOSE', 'permit-to-work.approve.v1']) expect(() => decodePermitCapture(frame(step, guid(1), { content: emptyPermit() }), c, guid(1))).toThrow()
    // A resolution names the choice and its reason only.
    const resolution = frame(permitOfflineOps.edit, guid(1), { baseVersion: 11, baseRevision: 5, parentCommandId: guid(2), expectedServerVersion: 11, choice: 'useCaptured', reasonCode: 'INPUT_CORRECTED' })
    expect(decodePermitCapture(resolution, c, guid(1)).choice).toBe('useCaptured')
    expect(() => decodePermitCapture({ ...resolution, content: emptyPermit() }, c, guid(1))).toThrow()
    expect(() => decodePermitCapture({ ...resolution, reasonCode: 'CURRENT_SERVER_RETAINED' }, c, guid(1))).toThrow()
  })
  it('never accepts a created permit outside DRAFT and binds the outcome to its capture', () => {
    const capture = decodePermitCapture(frame(permitOfflineOps.create, guid(1), { baseVersion: 0, baseRevision: 0, permitNo: 'FICTIONAL-OFF-1', content: emptyPermit() }), c, guid(1))
    const outcome = { commandId: guid(1), operation: permitOfflineOps.create, result: 'Committed', permitId: permit, baseVersion: 0, serverVersion: 5, revision: 1, state: 'DRAFT', parentCommandId: null, receivedAt: '2026-12-13T08:05:00Z' }
    expect(decodePermitOutcome(outcome, capture).state).toBe('DRAFT')
    expect(() => decodePermitOutcome({ ...outcome, state: 'ACTIVE' }, capture)).toThrow()
    expect(() => decodePermitOutcome({ ...outcome, state: 'ISSUED' }, capture)).toThrow()
    expect(() => decodePermitOutcome({ ...outcome, result: 'MaterialConflict' }, capture)).toThrow()
    expect(() => decodePermitOutcome({ ...outcome, permitId: guid(9) }, capture)).toThrow()
    expect(() => decodePermitOutcome({ ...outcome, state: 'READY' }, capture)).toThrow()
  })
  it('counts the queue: queued is not saved, a conflict stays open until a resolution exists, refused is apart', () => {
    const row = (id: string, capture: Partial<PermitOfflineCapture>, extra: Partial<PermitPending> = {}): PermitPending =>
      ({ commandId: id, revision: 1, body: '{}', capture: { ...frame(permitOfflineOps.edit, id), ...capture } as PermitOfflineCapture, ...extra })
    const conflict = row(guid(1), {}, { outcome: { commandId: guid(1), operation: permitOfflineOps.edit, result: 'MaterialConflict', permitId: permit, baseVersion: 9, serverVersion: 11, revision: 5, state: 'DRAFT', parentCommandId: null, receivedAt: '2026-12-13T08:05:00Z' } })
    const queued = row(guid(2), { capturedAt: '2026-12-13T08:02:00Z' }), refused = row(guid(3), {}, { refusal: 'offline_capture_outside_lease' })
    expect(projectPermitQueue([conflict, queued, refused])).toEqual({ pending: 1, committed: 0, conflicts: [guid(1)], refused: [guid(3)] })
    const resolution = row(guid(4), { parentCommandId: guid(1) })
    expect(projectPermitQueue([conflict, resolution]).conflicts).toEqual([])
    // A later capture on the same read chains on the newest non-refused capture of that permit.
    expect(permitPredecessor([conflict, queued, refused], permit, 9)).toBe(guid(2))
    expect(permitPredecessor([conflict, queued], permit, 12)).toBeUndefined()
    expect(permitPredecessor([refused], permit, 9)).toBeUndefined()
  })
  it('decodes a conflict detail and offers no choice once resolved', () => {
    const detail = { commandId: guid(1), enrollmentId: c.id, permitId: permit, operation: permitOfflineOps.edit, currentVersion: 11, currentRevision: 5, state: 'DRAFT',
      base: emptyPermit(), captured: { ...emptyPermit(), title: 'FICTIONAL offline' }, server: { ...emptyPermit(), title: 'FICTIONAL online' }, gas: null, isolation: null,
      choices: ['keepServer', 'useCaptured'], resolved: null }
    expect(decodePermitConflict(detail, c, guid(1)).choices).toEqual(['keepServer', 'useCaptured'])
    expect(() => decodePermitConflict({ ...detail, choices: ['lastWriteWins'] }, c, guid(1))).toThrow()
    expect(() => decodePermitConflict({ ...detail, enrollmentId: guid(9) }, c, guid(1))).toThrow()
    expect(() => decodePermitConflict({ ...detail, resolved: { commandId: guid(2) } }, c, guid(1))).toThrow()
  })
})

// QA OFF-05 #2: one deterministic business refusal never blocks the queue behind it. The real sync/replay run against a
// synthetic server (fetch stub) and a synthetic sealed store (captures/write stand-ins); signing uses real WebCrypto.
describe('permit-to-work offline sync: no head-of-line blocking', () => {
  afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks() })
  const p = (n: number) => `${String(n).repeat(8)}-1111-4111-8111-111111111111`
  async function device(rows: PermitPending[]) {
    const signing = await crypto.subtle.generateKey({ name: 'ECDSA', namedCurve: 'P-256' }, false, ['sign', 'verify'])
    const app = Object.create(PermitToWorkOfflineApplication.prototype) as Record<string, unknown>
    Object.assign(app, { context: c, keys: { signing }, closed: false, reserve: async () => undefined,
      captures: async () => rows.map(r => ({ ...r })),
      write: async (id: string, _body: string, _revision: number | null, outcome?: unknown, refusal?: unknown, rejection?: string) => {
        const i = rows.findIndex(r => r.commandId === id)
        rows[i] = { ...rows[i], revision: rows[i].revision + 1, ...(outcome ? { outcome } : {}), ...(refusal ? { refusal } : {}), ...(rejection ? { rejection } : {}) } as PermitPending
      } })
    return app as unknown as PermitToWorkOfflineApplication
  }
  const pending = (id: string, capture: Record<string, unknown>): PermitPending => {
    const value = decodePermitCapture({ ...frame(permitOfflineOps.edit, id), ...capture }, c, id)
    return { commandId: id, revision: 1, body: JSON.stringify(value), capture: value }
  }
  it('marks a deterministic 4xx rejected, keeps going, never sends an orphaned successor and stops only on a transient error', async () => {
    const rows = [
      pending(guid(1), { operation: permitOfflineOps.create, permitId: p(1), baseVersion: 0, baseRevision: 0, permitNo: 'FICTIONAL-DUP', content: emptyPermit(), capturedAt: '2026-12-13T08:01:00Z' }),
      pending(guid(2), { permitId: p(1), content: { ...emptyPermit(), title: 'FICTIONAL on top of the duplicate' }, predecessorCommandId: guid(1), capturedAt: '2026-12-13T08:02:00Z' }),
      pending(guid(3), { permitId: p(3), content: { ...emptyPermit(), title: 'FICTIONAL independent' }, capturedAt: '2026-12-13T08:03:00Z' }),
      pending(guid(4), { operation: permitOfflineOps.gas, permitId: p(3), gas, capturedAt: '2026-12-13T08:04:00Z' }),
      pending(guid(5), { operation: permitOfflineOps.edit, permitId: p(5), content: emptyPermit(), capturedAt: '2026-12-13T08:05:00Z' }),
      pending(guid(6), { operation: permitOfflineOps.edit, permitId: p(6), content: emptyPermit(), capturedAt: '2026-12-13T08:06:00Z' }),
    ]
    const answers: Record<string, [number, unknown]> = {
      [guid(1)]: [409, { code: 'duplicate_code' }],
      [guid(3)]: [200, { commandId: guid(3), operation: permitOfflineOps.edit, result: 'Committed', permitId: p(3), baseVersion: 9, serverVersion: 10, revision: 5, state: 'DRAFT',
        parentCommandId: null, receivedAt: '2026-12-13T08:10:00Z' }],
      [guid(4)]: [422, { code: 'gas_reading_time_invalid' }],
      [guid(5)]: [503, { code: 'command_outcome_withheld' }],
    }
    const sent: string[] = []
    vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
      if (url.includes('auth/session')) return new Response(JSON.stringify({ authenticated: true, actorId: c.actorId, tenantId: c.tenantId, csrfToken: 'synthetic-csrf' }))
      const key = (init?.headers as Record<string, string>)['Idempotency-Key']; sent.push(key)
      const [status, body] = answers[key] ?? [500, {}]; return new Response(JSON.stringify(body), { status })
    }))
    const app = await device(rows)
    const ledger = await app.sync(new AbortController().signal, () => true)
    // The duplicate and the out-of-range reading are rejected, the independent edit is recorded, the 503 stops the pass.
    expect(sent).toEqual([guid(1), guid(3), guid(4), guid(5)])
    expect(ledger).toEqual({ committed: 1, conflicts: 0, refused: 0, rejected: 3, pending: 2, failed: 'command_outcome_withheld' })
    expect(rows.map(r => r.rejection ?? (r.outcome ? 'recorded' : 'pending'))).toEqual(['duplicate_code', predecessorRejected, 'recorded', 'gas_reading_time_invalid', 'pending', 'pending'])
    expect(projectPermitQueue(rows)).toMatchObject({ pending: 2, refused: [guid(1), guid(2), guid(4)] })
    // A rejected record is terminal: the next pass never re-sends it (and the queue behind it moves on).
    answers[guid(5)] = [200, { ...answers[guid(3)][1] as object, commandId: guid(5), permitId: p(5) }]; answers[guid(6)] = [409, { code: 'offline_retry' }]; sent.length = 0
    const second = await app.sync(new AbortController().signal, () => true)
    expect(sent).toEqual([guid(5), guid(6)])
    expect(second).toMatchObject({ committed: 1, rejected: 0, pending: 1, failed: 'offline_retry' })
    expect(rows[5].rejection).toBeUndefined()
  })
  it('classifies only closed business 4xx answers as terminal', () => {
    for (const [status, code] of [[409, 'duplicate_code'], [409, 'offline_permit_exists'], [422, 'linked_resource_unavailable'], [409, 'permit_state_locked'], [409, 'offline_conflict_changed'],
      [409, 'offline_resolution_exists'], [400, 'invalid_offline_command'], [404, 'resource_unavailable'], [422, 'gas_reading_time_invalid']] as const)
      expect(permitRejectionOf(new ApiError(status, code)), code).toBe(code)
    for (const [status, code] of [[401, 'unauthenticated'], [403, 'csrf_invalid'], [403, 'offline_authority_withdrawn'], [408, 'timeout'], [429, 'rate_limited'], [500, 'offline_replay_invariant'],
      [503, 'command_outcome_withheld'], [409, 'offline_predecessor_pending'], [409, 'offline_retry'], [409, 'offline_recovery_required'], [404, 'request_failed']] as const)
      expect(permitRejectionOf(new ApiError(status, code)), code).toBeNull()
    expect(permitRejectionOf(new Error('network'))).toBeNull()
  })
  it('checks the gas measurement time with the server rule before anything is sealed', async () => {
    expect(validGasMeasurementTime('2026-12-13T08:05:00Z', '2026-12-13T08:00:00Z')).toBe(true)
    expect(validGasMeasurementTime('2026-12-13T08:05:01Z', '2026-12-13T08:00:00Z')).toBe(false)
    expect(validGasMeasurementTime('2026-12-12T08:00:00Z', '2026-12-13T08:00:00Z')).toBe(true)
    expect(validGasMeasurementTime('2026-12-12T07:59:59Z', '2026-12-13T08:00:00Z')).toBe(false)
    const app = await device([]), seal = vi.fn(); Object.assign(app as object, { seal })
    await expect(app.captureGas({ id: permit, version: 9, revision: 4 }, { ...gas, measuredAt: new Date(Date.now() - 25 * 3_600_000).toISOString() })).rejects.toThrow('gas_reading_time_invalid')
    expect(seal).not.toHaveBeenCalled()
  })
  // QA OFF-06 #8 (analogue of OFF-06 #1/#2 in the permit queue).
  it('declares the predecessor digest only for a draft edit built on the newest queued content', async () => {
    const edit = pending(guid(1), { content: { ...emptyPermit(), title: 'FICTIONAL first' }, capturedAt: '2026-12-13T08:01:00Z' })
    const reading = pending(guid(2), { operation: permitOfflineOps.gas, gas, predecessorCommandId: guid(1), capturedAt: '2026-12-13T08:02:00Z' })
    const rows = [edit, reading]
    // The form opens from the newest queued CONTENT (the edit), not the gas reading that followed it.
    expect(permitQueuedDraft(rows, permit, 9)?.commandId).toBe(guid(1))
    const app = await device(rows); Object.assign(app as object, { requireActive: () => undefined, seal: async (command: unknown) => command })
    const base = { id: permit, version: 9, revision: 4 }
    const built = await app.captureEdit(base, { ...emptyPermit(), title: 'FICTIONAL second' }, guid(1))
    const digest = Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256', new TextEncoder().encode(reading.body))), b => b.toString(16).padStart(2, '0')).join('').toUpperCase()
    expect(built).toMatchObject({ predecessorCommandId: guid(2), predecessorDigest: digest })
    // Built on the server copy while a content change is queued: still ordered after it, but no digest (the server conflicts).
    const fromServer = await app.captureEdit(base, { ...emptyPermit(), title: 'FICTIONAL from server copy' })
    expect(fromServer.predecessorCommandId).toBe(guid(2)); expect(fromServer.predecessorDigest).toBeUndefined()
    // A gas reading never declares a digest (it replaces no content).
    expect((await app.captureGas(base, { ...gas, measuredAt: new Date().toISOString() })).predecessorDigest).toBeUndefined()
  })
  it('never chains on a capture already part of the read and keeps the digest shape closed', () => {
    const created = { ...pending(guid(1), { operation: permitOfflineOps.create, baseVersion: 0, baseRevision: 0, permitNo: 'FICTIONAL-OFF-1', content: emptyPermit() }),
      outcome: { serverVersion: 1 } } as PermitPending
    expect(permitPredecessor([created], permit, 9)).toBeUndefined()
    expect(permitPredecessor([{ ...created, outcome: undefined }], permit, 9)).toBe(guid(1))
    expect(decodePermitCapture(frame(permitOfflineOps.edit, guid(3), { content: emptyPermit(), predecessorCommandId: guid(2), predecessorDigest: 'A'.repeat(64) }), c, guid(3)).predecessorDigest).toBe('A'.repeat(64))
    expect(() => decodePermitCapture(frame(permitOfflineOps.edit, guid(3), { content: emptyPermit(), predecessorDigest: 'A'.repeat(64) }), c, guid(3))).toThrow()
    expect(() => decodePermitCapture(frame(permitOfflineOps.edit, guid(3), { content: emptyPermit(), predecessorCommandId: guid(2), predecessorDigest: 'a'.repeat(64) }), c, guid(3))).toThrow()
  })
})

// QA OFF-05 #3: a hazard-only difference is a visible difference, and applying the offline copy names what it removes.
describe('permit-to-work offline conflict diff', () => {
  const control = { id: guid(7), description: 'FICTIONAL online control', required: true, confirmation: null }
  const hazard = { id: guid(6), description: 'FICTIONAL online-only hazard', sourceHazardId: null, controls: [control] }
  it('shows a hazard added online even when every scalar is equal and lists it as removed by "use my copy"', () => {
    const base = { ...emptyPermit(), title: 'FICTIONAL same' }
    const diff = permitConflictDiff({ captured: base, server: { ...base, hazards: [hazard] } })
    expect(diff.rows).toEqual([{ key: 'hazards', captured: [], server: ['FICTIONAL online-only hazard: FICTIONAL online control [?]'] }])
    expect(diff.removals).toEqual([{ key: 'hazards', text: 'FICTIONAL online-only hazard: FICTIONAL online control [?]' }])
  })
  it('covers team, risk link, equipment references and a control added to a shared hazard', () => {
    const shared = { ...hazard, controls: [] }
    const captured = { ...emptyPermit(), hazards: [shared] }
    const server = { ...emptyPermit(), riskAssessmentId: guid(8), team: [{ actorId: guid(9), role: 'PERFORMER' }], equipmentIds: [guid(5)], hazards: [hazard] }
    const diff = permitConflictDiff({ captured, server })
    expect(diff.rows.map(r => r.key)).toEqual(['riskAssessmentId', 'team', 'hazards', 'equipmentIds'])
    expect(diff.removals.map(r => r.key)).toEqual(['riskAssessmentId', 'team', 'hazards', 'equipmentIds'])
    expect(diff.removals.find(r => r.key === 'hazards')?.text).toBe('FICTIONAL online-only hazard: FICTIONAL online control')
    // Additions made offline are differences, never removals.
    expect(permitConflictDiff({ captured: server, server: captured }).removals).toEqual([])
  })
})
