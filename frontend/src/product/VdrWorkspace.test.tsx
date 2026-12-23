import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { VdrWorkspace } from './VdrWorkspace'
import { hasZone, isSha256, readCase, readDevice } from './vdr-api'
import { menuPlace } from './menu-v2'

// PS-VDR-AN-01 Phase 1 screens. Mocked API only; synthetic ids and FICTIONAL names; no recording, digest or person is real.
const ship = '11111111-1111-4111-8111-111111111111', caseId = '22222222-2222-4222-8222-222222222222', taskId = '33333333-3333-4333-8333-333333333333'
const deviceId = '44444444-4444-4444-8444-444444444444', actor = '55555555-5555-4555-8555-555555555555'
const at = '2026-12-15T10:00:00Z'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const device = (patch: Record<string, unknown> = {}) => ({ id: deviceId, revision: 1, version: 3, deviceStatus: 'VDR', statusReason: null, statusSourceDate: null, equipmentId: null, manufacturer: 'FICTIONAL maker',
  model: 'KURGUSAL VR-1', serialNo: null, installedOn: null, fileProfile: null, profileVersion: null, channels: [{ channel: 'SOG', support: 'UNVERIFIED' }], maintenancePlanRef: null,
  applicability: 'REVIEW_REQUIRED', applicabilityBasis: null, exemptionRef: null, applicabilityBy: null, applicabilityAt: null, missing: ['serial_no', 'installed_on', 'file_profile'], automaticReading: false,
  savedBy: actor, savedAt: at, provenance: 'SyntheticUnverified', ...patch })
const view = (patch: Record<string, unknown> = {}) => ({ vesselId: ship, vesselName: 'FICTIONAL Alpha', device: device(), tests: [], openTestTask: null, testDueState: 'DUE_DATE_UNKNOWN',
  canEdit: true, canAssess: false, channels: ['SOG', 'HEADING', 'VHF_AUDIO'], audioChannels: ['BRIDGE_AUDIO', 'VHF_AUDIO'], methods: ['MANUFACTURER_SAVE_FUNCTION'], ...patch })
const task = (patch: Record<string, unknown> = {}) => ({ id: taskId, deviceId, state: 'CONFIRMATION_REPORTED', attemptNo: 1, previousTaskId: null, policyRef: null, openReason: 'FICTIONAL reason text', openedBy: actor,
  openedAt: at, assigneeId: null, dueAt: null, revision: 2, exceptionReviewed: false, statements: [], allowed: ['VERIFY', 'RETURN'], ...patch })
const theCase = (patch: Record<string, unknown> = {}) => ({ caseId, vesselId: ship, eventNo: 'RK-SYNTH-1', state: 'SUBMITTED', category: 'NEAR_MISS', restricted: false, device: device(), tasks: [task()],
  packages: [], entries: [], tugLinks: [], reviews: [], rights: { openTask: true, report: true, verify: true, reviewException: false, import: true, draft: true, reviewDecide: false, readTimeline: true },
  automaticIntake: false, aiSummary: false, ...patch })
let deviceReply: () => Response, caseReply: () => Response, postReply: () => Response
let calls: { url: string; body: Record<string, unknown>; headers: Record<string, string> }[] = []
beforeEach(async () => {
  await changeAppLanguage('en', false)
  calls = []; deviceReply = () => json(view()); caseReply = () => json(theCase()); postReply = () => json(theCase())
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, canReadCompanies: true, canCreate: true, canSearch: false, actorId: actor,
      tenantId: '66666666-6666-4666-8666-666666666666', csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if ((init?.method ?? 'GET') === 'POST') { calls.push({ url, body: JSON.parse(String(init!.body)), headers: init!.headers as Record<string, string> }); return postReply() }
    if (url.includes('/vdr/device?')) return deviceReply()
    if (url.includes(`/vdr/cases/${caseId}`)) return caseReply()
    if (url.endsWith('/vdr/cases')) return json({ items: [{ caseId, vesselId: ship, vesselName: 'FICTIONAL Alpha', eventNo: 'RK-SYNTH-1', state: 'SUBMITTED', category: 'NEAR_MISS', restricted: false,
      taskState: 'CONFIRMATION_REPORTED', packages: 1, reviewState: null }] })
    if (url.endsWith('/vdr/fleet')) return json({ items: [{ vesselId: ship, vesselName: 'FICTIONAL Alpha', kind: 'Ship', deviceStatus: 'VDR', applicability: 'REVIEW_REQUIRED', lastTestedOn: null, lastResult: null,
      nextTestDue: null, testDueState: 'DUE_DATE_UNKNOWN', openTasks: 0, missingCount: 3 }], canEdit: true })
    return json({ code: 'resource_not_found' }, 404)
  }))
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })

describe('vdr contract', () => {
  it('rejects a case that claims automatic intake or a certificate called valid', async () => {
    expect((await readCase(ship, caseId, new AbortController().signal)).tasks).toHaveLength(1)
    caseReply = () => json(theCase({ automaticIntake: true }))
    await expect(readCase(ship, caseId, new AbortController().signal)).rejects.toMatchObject({ status: 502 })
    deviceReply = () => json(view({ tests: [{ id: taskId, testedOn: '2026-12-01', result: 'PASSED', organisation: null, certificateNo: null, evidenceRef: null, validityBasis: null,
      certificateState: 'VALID', technicalReviewRequired: false, actorId: actor, savedAt: at }] }))
    await expect(readDevice(ship, new AbortController().signal)).rejects.toMatchObject({ status: 502 })
  })
  it('checks digests and zones without inventing them', () => {
    expect(isSha256('a'.repeat(64))).toBe(true); expect(isSha256('a'.repeat(63))).toBe(false)
    expect(hasZone('2026-12-15T13:14:18+03:00')).toBe(true); expect(hasZone('2026-12-15T13:14:18')).toBe(false)
  })
  it('is a view of Olaylar ve bildirimler in the menu', () => { expect(menuPlace('vdr')?.page.id).toBe('safety-reports') })
})

describe('vdr workspace', () => {
  it('shows the phase boundary, never a green device with unverified channels, and the missing fields', async () => {
    history.replaceState(null, '', `/app/vdr?tab=fleet&device=${ship}`)
    render(<VdrWorkspace/>)
    expect(await screen.findByTestId('vdr-device')).toBeInTheDocument()
    expect(screen.getByTestId('vdr-phases')).toHaveTextContent('phase 2')
    expect(screen.getByTestId('vdr-missing')).toHaveTextContent('serial no')
    expect(screen.getAllByText('Review required')[0].closest('[data-tone]')).toHaveAttribute('data-tone', 'warning')
    expect(screen.getByText(/Not possible: profile incomplete/)).toBeInTheDocument()
  })
  it('sends a verification with the expected revision, CSRF and an idempotency key, and shows the separation of duties refusal', async () => {
    postReply = () => json({ code: 'separation_of_duties' }, 403)
    history.replaceState(null, '', `/app/vdr/${caseId}?vessel=${ship}`)
    render(<VdrWorkspace/>)
    const kind = await screen.findByLabelText('Statement')
    await userEvent.selectOptions(kind, 'VERIFY')
    await userEvent.click(screen.getByRole('button', { name: 'Save' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0].url).toBe(`/api/v1/vdr/tasks/${taskId}/statements?vesselId=${ship}`)
    expect(calls[0].body).toMatchObject({ expectedRevision: 2, kind: 'VERIFY' })
    expect(calls[0].headers['X-CSRF-TOKEN']).toBe('synthetic-only'); expect(calls[0].headers['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
    expect(await screen.findByText(/Separation of duties/)).toHaveAttribute('role', 'alert')
  })
  it('lists every case in scope without a vessel query and opens it with its vessel', async () => {
    history.replaceState(null, '', '/app/vdr?tab=cases')
    render(<VdrWorkspace/>)
    expect(await screen.findByText('RK-SYNTH-1')).toBeInTheDocument()
    expect(vi.mocked(fetch).mock.calls.some(([url]) => String(url) === '/api/v1/vdr/cases')).toBe(true)
  })
  it('records the scan and the class of a package still being checked', async () => {
    const sha = 'b'.repeat(64)
    caseReply = () => json(theCase({ packages: [{ id: taskId, deviceId, sha256: sha, sourceSha256: null, hashBasis: 'FIRST_RECEIPT', byteCount: 10, contentClass: 'UNKNOWN', format: 'POSEIDON_DERIVED_CSV_1',
      sourceVersion: null, rangeFrom: null, rangeTo: null, scanResult: 'NOT_SCANNED', state: 'VERIFYING', errorCode: null, onboardOnly: true, receivedBy: actor, receivedAt: at, copies: [] }] }))
    history.replaceState(null, '', `/app/vdr/${caseId}?vessel=${ship}`)
    render(<VdrWorkspace/>)
    await userEvent.click(await screen.findByRole('tab', { name: 'Recording packages' }))
    const form = await screen.findByTestId('vdr-package-check')
    await userEvent.selectOptions(within(form).getByLabelText('Scan result'), 'CLEAN')
    await userEvent.selectOptions(within(form).getByLabelText('Content class'), 'NO_AUDIO')
    await userEvent.click(within(form).getByRole('button', { name: 'Record check result' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0].url).toBe(`/api/v1/vdr/cases/${caseId}/package-checks?vesselId=${ship}`)
    expect(calls[0].body).toEqual({ packageId: taskId, scanResult: 'CLEAN', contentClass: 'NO_AUDIO' })
  })
  it('opens a case only with its vessel in the address', async () => {
    history.replaceState(null, '', `/app/vdr/${caseId}`)
    render(<VdrWorkspace/>)
    expect(await screen.findByText('Invalid address')).toBeInTheDocument()
  })
})
