import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { cleanup, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { CrewComplianceWorkspace } from './CrewComplianceWorkspace'
import { decodeCrewCertificateOfflineSnapshot, loadCrewCertificateSnapshot, rememberCrewCertificateReader, saveCrewCertificateSnapshot } from './crew-certificate-offline'

// OFF-03 (RAD-001-AC4) screen behavior: offline the last synchronized device copy is shown read-only with its sync time;
// an expired copy is "expired, unverified"; UNKNOWN/PENDING never reads as valid; no verify/assignment action offline.
vi.mock('./crew-certificate-offline', async original => ({
  ...(await original<typeof import('./crew-certificate-offline')>()),
  loadCrewCertificateSnapshot: vi.fn(), saveCrewCertificateSnapshot: vi.fn(), rememberCrewCertificateReader: vi.fn(),
}))
const vessel = '11111111-1111-4111-8111-111111111111', assignment = '22222222-2222-4222-8222-222222222222'
const item = (overrides: Record<string, unknown> = {}) => ({
  credentialId: '33333333-3333-4333-8333-333333333333', assignmentId: assignment, holderDisplayName: 'FICTIONAL Person', holderNameState: 'Visible',
  positionCode: 'DEMO.MASTER', rank: null, certificateTypeReference: 'FICTIONAL-COC', issueDate: '2025-01-01',
  expiryDate: '2030-01-01', endorsementRequired: false, endorsementExpiry: null, verificationState: 'PENDING_VERIFICATION', assertionState: null,
  assertionCurrent: false, statusAtSnapshot: 'UNVERIFIED', ...overrides })
const verified = item({ credentialId: '44444444-4444-4444-8444-444444444444', certificateTypeReference: 'FICTIONAL-GOC', verificationState: 'Verified',
  assertionState: 'Verified', assertionCurrent: true, statusAtSnapshot: 'VERIFIED_CURRENT' })
const unknown = item({ credentialId: '55555555-5555-4555-8555-555555555555', certificateTypeReference: 'FICTIONAL-BST', verificationState: 'UNKNOWN',
  expiryDate: null, statusAtSnapshot: 'EXPIRY_UNKNOWN' })
const snapshot = (at: Date) => decodeCrewCertificateOfflineSnapshot({
  vesselId: vessel, policyVersion: 'crew-certificate-offline-snapshot.v2', snapshotAt: at.toISOString(), notAfter: new Date(at.getTime() + 86400000).toISOString(),
  referenceDate: at.toISOString().slice(0, 10), items: [item(), verified, unknown], truncated: false, excludedHealthCount: 2, excludedFields: ['DateOfBirth'],
  qualifications: ['READ_ONLY_LAST_SYNCHRONIZED_COPY'], classification: 'ReadOnlyLookupSnapshot;NotAnEligibilityOrAssignmentDecision',
  sourceVersion: 'po-rad-20261210:RAD-001-AC4;rad-001-002-gap-20261213:OFF-03' }, vessel)
const response = (v: unknown, status = 200) => new Response(JSON.stringify(v), { status, headers: { 'Content-Type': 'application/json' } })
const session = { authenticated: true, actorId: assignment, tenantId: vessel, csrfToken: 'csrf' }
const offline = () => vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(false)

beforeEach(async () => { await changeAppLanguage('en', false); vi.mocked(rememberCrewCertificateReader).mockResolvedValue('a'.repeat(64)) })
afterEach(() => { cleanup(); vi.unstubAllGlobals(); vi.restoreAllMocks() })

describe('crew certificates offline copy', () => {
  it('shows the last synchronized copy read-only with its sync time and never shows UNKNOWN or pending as valid', async () => {
    offline(); vi.stubGlobal('fetch', vi.fn(() => Promise.reject(new TypeError('offline'))))
    vi.mocked(loadCrewCertificateSnapshot).mockResolvedValue({ state: 'available', snapshot: snapshot(new Date(Date.now() - 3600000)) })
    render(<CrewComplianceWorkspace view="certificates" vessel={vessel}/>)
    expect(await screen.findByText(/Offline read-only copy — Last sync:/)).toBeVisible()
    expect(screen.getByText(/Not an eligibility or assignment decision/)).toBeVisible()
    expect(screen.getByText('Last synchronized (server time)')).toBeVisible()
    const table = screen.getByRole('table'); expect(within(table).getByText('FICTIONAL-COC')).toBeVisible(); expect(within(table).queryByText('FICTIONAL-NO-1')).not.toBeInTheDocument()
    const pending = within(table).getByText('FICTIONAL-COC').closest('tr')!
    expect(pending).toHaveAttribute('data-status', 'UNVERIFIED'); expect(within(pending).getByText('Unverified')).toBeVisible()
    expect(within(pending).getByText('Pending verification')).toHaveAttribute('data-code', 'PENDING_VERIFICATION')
    const unknownRow = within(table).getByText('FICTIONAL-BST').closest('tr')!
    expect(unknownRow).toHaveAttribute('data-status', 'EXPIRY_UNKNOWN'); expect(within(unknownRow).getAllByText(/unknown/i).length).toBeGreaterThan(0)
    expect(within(unknownRow).queryByText(/^verified/i)).not.toBeInTheDocument()
    expect(screen.getByText(/2 health\/medical certificate\(s\) are not in this copy/)).toBeVisible()
    // Read-only: no verification, assignment or copy update offline.
    expect(screen.queryByRole('button', { name: /verify/i })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Update offline copy' })).not.toBeInTheDocument()
    expect(document.querySelector('[data-tone="success"]')).toBeNull()
  })

  it('labels an expired copy "expired, unverified" and never keeps a verified row positive', async () => {
    offline(); vi.stubGlobal('fetch', vi.fn(() => Promise.reject(new TypeError('offline'))))
    vi.mocked(loadCrewCertificateSnapshot).mockResolvedValue({ state: 'available', snapshot: snapshot(new Date(Date.now() - 2 * 86400000)) })
    render(<CrewComplianceWorkspace view="certificates" vessel={vessel}/>)
    expect(await screen.findByText(/The copy expired at .*: unverified/)).toBeVisible()
    const row = within(screen.getByRole('table')).getByText('FICTIONAL-GOC').closest('tr')!
    expect(row).toHaveAttribute('data-status', 'SNAPSHOT_EXPIRED_UNVERIFIED')
    expect(within(row).getByText('Expired copy, unverified')).toBeVisible()
    expect(within(row).queryByText('Verified by human assertion')).not.toBeInTheDocument()
  })

  it('says when there is no copy or the copy is locked to another session', async () => {
    offline(); vi.stubGlobal('fetch', vi.fn(() => Promise.reject(new TypeError('offline'))))
    vi.mocked(loadCrewCertificateSnapshot).mockResolvedValue({ state: 'locked' })
    render(<CrewComplianceWorkspace view="certificates" vessel={vessel}/>)
    expect(await screen.findByText(/cannot be opened in this session/)).toBeVisible()
    expect(document.querySelector('.offline-sync-strip')).toHaveAttribute('data-state', 'offlineUnknown')
    expect(screen.queryByRole('table')).not.toBeInTheDocument()
  })

  it('falls back to the copy when the online list fails with a network error', async () => {
    vi.stubGlobal('fetch', vi.fn((url: string) => String(url).includes('auth/session') ? Promise.resolve(response(session)) : Promise.reject(new TypeError('network'))))
    vi.mocked(loadCrewCertificateSnapshot).mockResolvedValue({ state: 'available', snapshot: snapshot(new Date(Date.now() - 60000)) })
    render(<CrewComplianceWorkspace view="certificates" vessel={vessel}/>)
    expect(await screen.findByText(/network error\); showing the last synchronized copy/)).toBeVisible()
    expect(await screen.findByText('FICTIONAL-COC')).toBeVisible()
    expect(screen.getByRole('button', { name: 'Try online again' })).toBeVisible()
    // QA finding 2: the server was not reached, so the strip never claims "synchronized".
    expect(document.querySelector('.offline-sync-strip')).toHaveAttribute('data-state', 'unreachable')
    expect(screen.queryByText(/Synchronized with the server/)).not.toBeInTheDocument()
  })

  it('updates the device copy online only on an explicit action and stores what the server returned', async () => {
    const at = new Date(Date.now() - 1000)
    const wire = { vesselId: vessel, policyVersion: 'crew-certificate-offline-snapshot.v2', snapshotAt: at.toISOString(), notAfter: new Date(at.getTime() + 86400000).toISOString(),
      referenceDate: at.toISOString().slice(0, 10), items: [item()], truncated: true, excludedHealthCount: 0, excludedFields: [], qualifications: [],
      classification: 'ReadOnlyLookupSnapshot;NotAnEligibilityOrAssignmentDecision', sourceVersion: 'po-rad-20261210:RAD-001-AC4;rad-001-002-gap-20261213:OFF-03' }
    const fetch = vi.fn((url: string) => Promise.resolve(response(String(url).includes('auth/session') ? session
      : String(url).includes('crew-certificate-offline') ? wire : { vesselId: vessel, referenceDate: '2026-12-01', truncated: false, qualifications: [], items: [] })))
    vi.stubGlobal('fetch', fetch)
    vi.mocked(loadCrewCertificateSnapshot).mockResolvedValue({ state: 'none' }); vi.mocked(saveCrewCertificateSnapshot).mockResolvedValue()
    render(<CrewComplianceWorkspace view="certificates" vessel={vessel}/>)
    expect(await screen.findByText('There is no offline copy on this device yet.')).toBeVisible()
    expect(fetch.mock.calls.some(([url]) => String(url).includes('crew-certificate-offline'))).toBe(false)
    await userEvent.click(screen.getByRole('button', { name: 'Update offline copy' }))
    expect(await screen.findByText(/Offline copy saved. Last sync:/)).toBeVisible()
    expect(saveCrewCertificateSnapshot).toHaveBeenCalledWith(expect.objectContaining({ vesselId: vessel, truncated: true }), 'a'.repeat(64))
    expect(rememberCrewCertificateReader).toHaveBeenCalledWith(vessel, assignment)
  })

  it('reports a refused copy without storing anything', async () => {
    vi.stubGlobal('fetch', vi.fn((url: string) => Promise.resolve(String(url).includes('auth/session') ? response(session)
      : String(url).includes('crew-certificate-offline') ? response({ code: 'permission_denied' }, 403) : response({ vesselId: vessel, referenceDate: '2026-12-01', truncated: false, qualifications: [], items: [] }))))
    vi.mocked(loadCrewCertificateSnapshot).mockResolvedValue({ state: 'none' }); vi.mocked(saveCrewCertificateSnapshot).mockResolvedValue()
    render(<CrewComplianceWorkspace view="certificates" vessel={vessel}/>)
    await userEvent.click(await screen.findByRole('button', { name: 'Update offline copy' }))
    expect(await screen.findByText('You are not authorized to take an offline copy.')).toBeVisible()
    expect(saveCrewCertificateSnapshot).not.toHaveBeenCalled()
  })
})
