import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { OfflineAuthorityBadge, offlineWritesOpen, type OfflineAuthorityView } from './OfflineAuthorityBadge'

// OFF-01 QA finding 3: a closed device session is not "no copy on this device".
const authority = { grants: ['crew.read', 'crew.write', 'read', 'vessel.edit', 'write.attribution'], vesselId: '11111111-1111-4111-8111-111111111111',
  issuedAt: '2026-12-13T08:00:00Z', notAfter: '2026-12-13T09:00:00Z', policyVersion: 'synthetic', digest: 'A'.repeat(64) }
const view = (patch: Partial<OfflineAuthorityView>): OfflineAuthorityView => ({ authority, lease: 'active', allowed: true, remainingMs: 600000, ...patch })
const state = () => screen.getByRole('region', { name: 'Offline authority copy' }).getAttribute('data-state')

describe('OFF-01 offline authority badge', () => {
  it('a closed lease with a last synchronized copy says writes are closed and still shows the copy time', () => {
    render(<OfflineAuthorityBadge view={view({ lease: 'closed', remainingMs: 0 })} language="en"/>)
    expect(state()).toBe('closed')
    expect(screen.getByText(/Offline writes are closed on this device/)).toHaveAttribute('role', 'alert')
    expect(screen.getByText(/Last synchronized authority copy:/)).toBeVisible()
    expect(screen.queryByText(/No offline authority copy on this device/)).not.toBeInTheDocument()
  })
  it('a closed lease without any copy is still "closed", never "no copy" with a copy time', () => {
    render(<OfflineAuthorityBadge view={view({ authority: null, lease: 'closed', allowed: false, remainingMs: 0 })} language="en"/>)
    expect(state()).toBe('closed'); expect(screen.queryByText(/Last synchronized authority copy:/)).not.toBeInTheDocument()
  })
  it('"none" only when there is truly no copy and no session', () => {
    render(<OfflineAuthorityBadge view={view({ authority: null, lease: null, allowed: false, remainingMs: 0 })} language="en"/>)
    expect(state()).toBe('none')
    expect(screen.getByText('No offline authority copy on this device: offline writes are closed.')).toHaveAttribute('role', 'alert')
  })
  it('closed state is translated (Turkish) and the gate requires entitlement AND an active unexpired lease', () => {
    render(<OfflineAuthorityBadge view={view({ lease: 'closed' })} language="tr"/>)
    expect(screen.getByText(/Bu cihazda çevrimdışı yazma kapalı/)).toBeVisible()
    expect(offlineWritesOpen(view({}))).toBe(true)
    expect(offlineWritesOpen(view({ lease: 'closed' }))).toBe(false)
    expect(offlineWritesOpen(view({ lease: 'clock_mismatch' }))).toBe(false)
    expect(offlineWritesOpen(view({ lease: 'expired' }))).toBe(false)
    expect(offlineWritesOpen(view({ remainingMs: 0 }))).toBe(false)
    expect(offlineWritesOpen(view({ allowed: false }))).toBe(false)
    expect(offlineWritesOpen(view({ authority: null }))).toBe(false)
  })
})
