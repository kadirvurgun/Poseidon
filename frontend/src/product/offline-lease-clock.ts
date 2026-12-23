// OFF-01 / RAD-001-AC6 clock sanity for every offline lease on this device.
//
// Elapsed lease time is measured with BOTH the monotonic clock (performance.now) and the
// wall clock (Date.now), each relative to the moment the explicit online authorization
// started. Neither absolute device time is trusted. If the two elapsed values disagree by
// more than OFFLINE_CLOCK_TOLERANCE_MS, something happened that this page cannot judge
// safely (device sleep where performance.now paused, a manual clock change, a time-zone or
// NTP jump): writes close, fail-closed, and stay closed for this authorization until an
// explicit online refresh issues a new lease. The larger elapsed value bounds the lease, so
// neither clock can lengthen it.
//
// Tolerance: 2 minutes. Ordinary timer drift and NTP slews are well below a second per
// hour; a 2 minute disagreement is an event (sleep, manual change), not drift. A smaller
// value would close leases on routine background-tab throttling; a larger one would let a
// device sleep or a clock rollback silently extend a lease. Changing it is a security
// decision; it never extends the server lease (the server still judges every replay
// against its own issued lease windows).
export const OFFLINE_CLOCK_TOLERANCE_MS = 120_000

export type OfflineLeaseState = 'active' | 'expired' | 'clock_mismatch'
export type OfflineClockSource = Readonly<{ monotonic: () => number; wall: () => number }>
export const browserClockSource: OfflineClockSource = { monotonic: () => performance.now(), wall: () => Date.now() }

export class OfflineLeaseClock {
  private tripped = false
  private constructor(private readonly mono0: number, private readonly wall0: number, private readonly source: OfflineClockSource) {}
  // Call immediately BEFORE requesting the server authorization (conservative start).
  static start(source: OfflineClockSource = browserClockSource) { return new OfflineLeaseClock(source.monotonic(), source.wall(), source) }
  private elapsed() {
    const mono = this.source.monotonic() - this.mono0, wall = this.source.wall() - this.wall0
    if (!Number.isFinite(mono) || !Number.isFinite(wall) || mono < 0 || wall < -OFFLINE_CLOCK_TOLERANCE_MS ||
      Math.abs(wall - mono) > OFFLINE_CLOCK_TOLERANCE_MS) this.tripped = true // latched: only a new online authorization reopens
    return Math.max(mono, wall)
  }
  state(lifetimeMs: number): OfflineLeaseState {
    const elapsed = this.elapsed()
    if (this.tripped) return 'clock_mismatch'
    return Number.isFinite(lifetimeMs) && lifetimeMs > 0 && elapsed < lifetimeMs ? 'active' : 'expired'
  }
  remaining(lifetimeMs: number) {
    return this.state(lifetimeMs) === 'active' ? Math.max(0, lifetimeMs - this.elapsed()) : 0
  }
}
