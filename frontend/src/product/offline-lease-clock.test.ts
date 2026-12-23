import { describe, expect, it } from 'vitest'
import { OFFLINE_CLOCK_TOLERANCE_MS, OfflineLeaseClock } from './offline-lease-clock'
import { crewOfflineWriteGrants, offlineAuthorityAllows, type OfflineAuthoritySnapshot } from './offline-authority'

// OFF-01 / RAD-001-AC6: elapsed lease time uses BOTH clocks; a disagreement (sleep, clock change)
// closes writes until an explicit online refresh. Neither clock can extend the lease.
function fakeClock(mono = 1000, wall = Date.UTC(2026, 11, 13)) {
  const source = { mono, wall }
  return { source, clock: OfflineLeaseClock.start({ monotonic: () => source.mono, wall: () => source.wall }) }
}
const hour = 3600000

describe('OfflineLeaseClock (OFF-01 clock sanity)', () => {
  it('is active while both clocks agree and inside the lease, then expires exactly at the lifetime', () => {
    const { source, clock } = fakeClock()
    expect(clock.state(hour)).toBe('active'); expect(clock.remaining(hour)).toBe(hour)
    source.mono += hour - 1; source.wall += hour - 1
    expect(clock.state(hour)).toBe('active'); expect(clock.remaining(hour)).toBe(1)
    source.mono += 1; source.wall += 1
    expect(clock.state(hour)).toBe('expired'); expect(clock.remaining(hour)).toBe(0)
  })
  it('tolerates ordinary drift up to the named tolerance', () => {
    const { source, clock } = fakeClock()
    source.mono += 10 * 60000; source.wall += 10 * 60000 + OFFLINE_CLOCK_TOLERANCE_MS
    expect(clock.state(hour)).toBe('active')
    // The larger elapsed value bounds the lease: drift can only shorten it.
    expect(clock.remaining(hour)).toBe(hour - 10 * 60000 - OFFLINE_CLOCK_TOLERANCE_MS)
  })
  it('device sleep (monotonic paused, wall advanced) closes writes fail-closed and stays closed', () => {
    const { source, clock } = fakeClock()
    source.wall += OFFLINE_CLOCK_TOLERANCE_MS + 1 // slept; performance.now() did not advance
    expect(clock.state(hour)).toBe('clock_mismatch'); expect(clock.remaining(hour)).toBe(0)
    source.mono += OFFLINE_CLOCK_TOLERANCE_MS + 1 // even if the clocks re-converge later
    expect(clock.state(hour)).toBe('clock_mismatch')
  })
  it('wall clock moved backward (rollback) never extends the lease: writes close', () => {
    const { source, clock } = fakeClock()
    source.mono += 30 * 60000; source.wall -= 6 * hour
    expect(clock.state(hour)).toBe('clock_mismatch')
  })
  it('wall clock moved forward closes writes', () => {
    const { source, clock } = fakeClock()
    source.wall += 2 * hour
    expect(clock.state(24 * hour)).toBe('clock_mismatch')
  })
  it('monotonic clock going backward or non-finite readings close writes', () => {
    const backward = fakeClock(); backward.source.mono -= 1
    expect(backward.clock.state(hour)).toBe('clock_mismatch')
    const broken = fakeClock(); broken.source.wall = Number.NaN
    expect(broken.clock.state(hour)).toBe('clock_mismatch')
  })
  it('a zero, negative or non-finite lifetime never counts as active', () => {
    const { clock } = fakeClock()
    for (const lifetime of [0, -1, Number.NaN, Number.POSITIVE_INFINITY]) expect(clock.state(lifetime)).toBe('expired')
  })
})

describe('offline authority copy gating (OFF-01)', () => {
  const copy = (grants: string[]): OfflineAuthoritySnapshot => ({ grants, vesselId: '11111111-1111-4111-8111-111111111111',
    issuedAt: '2026-12-13T00:00:00Z', notAfter: '2026-12-13T01:00:00Z', policyVersion: 'synthetic', digest: 'A'.repeat(64) })
  it('allows only when the last synchronized copy holds every required grant', () => {
    expect(offlineAuthorityAllows(copy([...crewOfflineWriteGrants]), crewOfflineWriteGrants)).toBe(true)
    expect(offlineAuthorityAllows(copy(['crew.read', 'read', 'vessel.edit', 'write.attribution']), crewOfflineWriteGrants)).toBe(false)
  })
  it('missing copy or empty requirement is never allowed (UNKNOWN is not ready)', () => {
    expect(offlineAuthorityAllows(null, crewOfflineWriteGrants)).toBe(false)
    expect(offlineAuthorityAllows(undefined, crewOfflineWriteGrants)).toBe(false)
    expect(offlineAuthorityAllows(copy([...crewOfflineWriteGrants]), [])).toBe(false)
  })
})
