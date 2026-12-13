import { describe, expect, it } from 'vitest'
import { emptyPermit } from './permit-api'
import { decodePermitCapture, decodePermitConflict, decodePermitOfflineContext, decodePermitOutcome, permitOfflineOperations, permitOfflineOps, permitOfflineRoot,
  permitPredecessor, projectPermitQueue, type PermitOfflineCapture, type PermitPending } from './permit-to-work-offline'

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
