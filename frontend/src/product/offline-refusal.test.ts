import { describe, expect, it, vi } from 'vitest'
import { ApiError } from './api'
import { decodeOfflineRefusal, envelopeRefusal, offlineRefusalOf, OfflineRefusedError, refusalGuard } from './offline-refusal'
import { projectRenewalQueue } from './certificate-renewal-offline'
import { projectWorkOrderQueue } from './work-order-offline'
import { projectSafetyQueue } from './safety-event-offline'
import { orderReplayQueue, replayGate } from './sync-operations'

// OFF-01 QA finding 2: 409 offline_capture_outside_lease and 403 offline_authority_withdrawn are terminal
// device states shared by all six offline clients (crew, daily, work order, safety event, certificate
// renewal, tug), which all route replay through refusalGuard and decode their envelope via envelopeRefusal.
describe('OFF-01 offline refusal classification', () => {
  it('maps only the exact status/code pairs', () => {
    expect(offlineRefusalOf(new ApiError(409, 'offline_capture_outside_lease'))).toBe('offline_capture_outside_lease')
    expect(offlineRefusalOf(new ApiError(403, 'offline_authority_withdrawn'))).toBe('offline_authority_withdrawn')
    expect(offlineRefusalOf(new OfflineRefusedError('offline_authority_withdrawn'))).toBe('offline_authority_withdrawn')
    expect(offlineRefusalOf(new ApiError(403, 'offline_capture_outside_lease'))).toBeNull()
    expect(offlineRefusalOf(new ApiError(409, 'offline_authority_withdrawn'))).toBeNull()
    expect(offlineRefusalOf(new ApiError(409, 'offline_recovery_required'))).toBeNull()
    expect(offlineRefusalOf(new ApiError(403, 'permission_denied'))).toBeNull()
    expect(offlineRefusalOf(Object.assign(new Error(), { status: 409, code: 'offline_capture_outside_lease' }))).toBeNull()
    expect(offlineRefusalOf(new TypeError('Failed to fetch'))).toBeNull()
  })
  it('validates the stored marker strictly and keeps outcome and refusal mutually exclusive', () => {
    expect(decodeOfflineRefusal('offline_capture_outside_lease')).toBe('offline_capture_outside_lease')
    expect(() => decodeOfflineRefusal('Committed')).toThrow(ApiError)
    expect(() => decodeOfflineRefusal(null)).toThrow(ApiError)
    expect(envelopeRefusal({})).toBeUndefined()
    expect(envelopeRefusal({ refusal: 'offline_authority_withdrawn' })).toBe('offline_authority_withdrawn')
    expect(() => envelopeRefusal({ refusal: 'offline_authority_withdrawn', outcome: { result: 'Committed' } })).toThrow(ApiError)
    expect(() => envelopeRefusal({ refusal: 'saved' })).toThrow(ApiError)
  })
})

describe('OFF-01 terminal replay guard used by every offline client', () => {
  it('a server refusal is persisted on the record exactly once and surfaced as OfflineRefusedError', async () => {
    const send = vi.fn().mockRejectedValue(new ApiError(409, 'offline_capture_outside_lease')), persist = vi.fn().mockResolvedValue(undefined)
    const failure = await refusalGuard({}, send, persist).catch((error: unknown) => error)
    expect(failure).toBeInstanceOf(OfflineRefusedError); expect((failure as OfflineRefusedError).refusal).toBe('offline_capture_outside_lease')
    expect(send).toHaveBeenCalledOnce(); expect(persist).toHaveBeenCalledExactlyOnceWith('offline_capture_outside_lease')
  })
  it('a stored refusal never contacts the server again (no retry loop) and the record is untouched', async () => {
    const send = vi.fn(), persist = vi.fn()
    await expect(refusalGuard({ refusal: 'offline_authority_withdrawn' }, send, persist)).rejects.toMatchObject({ refusal: 'offline_authority_withdrawn' })
    expect(send).not.toHaveBeenCalled(); expect(persist).not.toHaveBeenCalled()
  })
  it('other failures are not refusals: nothing is persisted and the original error is kept (outcome stays honest)', async () => {
    for (const error of [new ApiError(409, 'offline_recovery_required'), new ApiError(403, 'permission_denied'), new TypeError('Failed to fetch')]) {
      const persist = vi.fn()
      await expect(refusalGuard({}, () => Promise.reject(error), persist)).rejects.toBe(error)
      expect(persist).not.toHaveBeenCalled()
    }
    await expect(refusalGuard({}, () => Promise.resolve('receipt'), vi.fn())).resolves.toBe('receipt')
  })
  it('if the refusal marker cannot be stored, the failure propagates and nothing claims the record was refused', async () => {
    const stored = new Error('reauthorization_required_data_retained')
    await expect(refusalGuard({}, () => Promise.reject(new ApiError(403, 'offline_authority_withdrawn')), () => Promise.reject(stored))).rejects.toBe(stored)
  })
})

describe('OFF-01 refused records in queue projections', () => {
  const row = (commandId: string, extra: object = {}) => ({ commandId, revision: 1, body: JSON.stringify({ commandId, capturedAt: '2026-12-13T00:00:00Z' }), ...extra })
  it('certificate renewal, work order and safety queues count a refused capture as neither pending nor committed', () => {
    const rows = [row('a'), row('b', { refusal: 'offline_capture_outside_lease' as const })]
    expect(projectRenewalQueue(rows)).toMatchObject({ pending: 1, committed: 0, refused: ['b'] })
    expect(projectWorkOrderQueue(rows)).toMatchObject({ pending: 1, refused: ['b'] })
    expect(projectSafetyQueue(rows)).toMatchObject({ pending: 1, committed: [], refused: ['b'] })
  })
  it('a refused capture is never sendable and does not block a newer capture of the same resource', () => {
    const ordered = orderReplayQueue([
      { operationId: 'old', resourceKey: 'r', capturedAt: '2026-12-13T00:00:00Z', refused: true },
      { operationId: 'new', resourceKey: 'r', capturedAt: '2026-12-13T01:00:00Z' }])
    expect(ordered.map(e => [e.op.operationId, e.state, e.sendable])).toEqual([['old', 'rejected', false], ['new', 'pending', true]])
    const gate = replayGate([row('a', { refusal: 'offline_authority_withdrawn' })], 'r', new Map())
    expect(gate.get('a')).toEqual({ state: 'rejected', sendable: false })
  })
})
