import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { OfflineSyncStrip, offlineSyncCounts, offlineSyncState, type OfflineSyncView } from './OfflineSyncStrip'

// OFF-02 (RAD-001 AC1): last synchronization time comes from the server; UNKNOWN is never "current".
const view = (patch: Partial<OfflineSyncView>): OfflineSyncView => ({ online: true, pending: 0, conflicts: 0, refused: 0, lastSyncAt: '2026-12-13T08:00:00Z', ...patch })
const strip = () => screen.getByRole('region', { name: 'Synchronization status' })

describe('OFF-02 offline sync strip', () => {
  it('only a known server time with an empty queue online is "synced", announced as status', () => {
    render(<OfflineSyncStrip view={view({})} language="en"/>)
    expect(strip()).toHaveAttribute('data-state', 'synced')
    expect(screen.getByText(/Synchronized with the server/)).toHaveAttribute('role', 'status')
    expect(screen.getByText('Last synchronized (server time)').nextSibling).toHaveAttribute('data-known', 'true')
  })
  it.each([null, '', 'not-a-time', '13/12/2026'])('an unknown last sync time (%s) is never synced, even with an empty queue', lastSyncAt => {
    render(<OfflineSyncStrip view={view({ lastSyncAt })} language="en"/>)
    expect(strip()).toHaveAttribute('data-state', 'unknown')
    expect(screen.getByText(/not treated as current/)).toHaveAttribute('role', 'status')
    expect(screen.queryByText(/Synchronized with the server/)).not.toBeInTheDocument()
    expect(screen.getByText('unknown')).toHaveAttribute('data-known', 'false')
  })
  it('offline keeps the last server time visible but warns the copy may be out of date', () => {
    render(<OfflineSyncStrip view={view({ online: false, pending: 2 })} language="en"/>)
    expect(strip()).toHaveAttribute('data-state', 'offline')
    expect(screen.getByText(/may be out of date/)).toHaveAttribute('role', 'status')
    expect(screen.getByText('Offline')).toBeVisible()
    expect(screen.getByText('Pending').nextSibling).toHaveTextContent('2')
  })
  it('online browser but unreachable server (read fallback) is never synced (QA finding 2)', () => {
    expect(offlineSyncState(view({ serverReachable: false }))).toBe('unreachable')
    expect(offlineSyncState(view({ serverReachable: false, online: false }))).toBe('offline')
    render(<OfflineSyncStrip view={view({ serverReachable: false })} language="en"/>)
    expect(screen.getByText(/could not be reached/)).toBeVisible()
  })
  it('offline with no server time is its own unknown state', () => {
    expect(offlineSyncState(view({ online: false, lastSyncAt: null }))).toBe('offlineUnknown')
  })
  it('queued, conflicting and refused records each keep the strip out of "synced" (queued is not saved)', () => {
    expect(offlineSyncState(view({ pending: 1 }))).toBe('pending')
    expect(offlineSyncState(view({ pending: 1, conflicts: 1 }))).toBe('conflict')
    expect(offlineSyncState(view({ refused: 1 }))).toBe('refused')
    expect(offlineSyncState(view({ conflicts: 1, lastSyncAt: null }))).toBe('conflict')
    render(<OfflineSyncStrip view={view({ refused: 3 })} language="en"/>)
    expect(screen.getByText('Refused').nextSibling).toHaveTextContent('3')
    expect(screen.getByText(/were not saved/)).toHaveAttribute('role', 'status')
  })
  it('counts a queue: refused is neither pending nor saved; a resolved conflict no longer needs attention', () => {
    const rows = [
      { commandId: 'a' }, { commandId: 'b', refusal: 'offline_capture_outside_lease' },
      { commandId: 'c', outcome: { result: 'MaterialConflict' } }, { commandId: 'd', outcome: { result: 'MaterialConflict' } },
      { commandId: 'e', outcome: { result: 'Committed' } }]
    expect(offlineSyncCounts(rows)).toEqual({ pending: 1, conflicts: 2, refused: 1 })
    expect(offlineSyncCounts(rows, new Set(['c']))).toEqual({ pending: 1, conflicts: 1, refused: 1 })
  })
  it('is translated (Turkish) and the unknown time reads "bilinmiyor"', () => {
    render(<OfflineSyncStrip view={view({ lastSyncAt: null })} language="tr"/>)
    expect(screen.getByRole('region', { name: 'Senkron durumu' })).toHaveAttribute('data-state', 'unknown')
    expect(screen.getByText(/Son senkron zamanı bilinmiyor/)).toBeVisible()
    expect(screen.getByText('bilinmiyor')).toBeVisible()
  })
})
