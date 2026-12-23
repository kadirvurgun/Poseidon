import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { VdrWorkspace } from './VdrWorkspace'
import { askAiSummary, hasZone, isSha256, readCase, readDevice } from './vdr-api'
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
  automaticIntake: false, aiSummary: false, intakes: [], ...patch })
const intakeId = '77777777-7777-4777-8777-777777777777'
const intake = (patch: Record<string, unknown> = {}) => ({ id: intakeId, caseId, vesselId: ship, vesselName: 'FICTIONAL Alpha', eventNo: 'RK-SYNTH-1', state: 'AUTO_RECEIVED_UNREVIEWED', errorCode: null,
  packageId: deviceId, copyId: taskId, sampleCount: 3, excludedCount: 1, byteCount: 400, sha256: 'a'.repeat(64), receivedAt: at, receivedByMe: false, decidedAt: null, decisionNote: null, version: 7, canDecide: true, ...patch })
const content = (patch: Record<string, unknown> = {}) => ({ automaticIntake: false, aiSummary: false, aiObservationText: false, intakeConsentRef: null, ...patch })
const revision = (patch: Record<string, unknown> = {}) => ({ id: actor, revision: 1, version: 4, state: 'PROPOSED', content: content({ automaticIntake: true, intakeConsentRef: 'FICTIONAL-CONSENT-1' }), hash: 'b'.repeat(64),
  proposalReason: 'FICTIONAL reason for the change', proposedAt: at, proposedByMe: true, decidedAt: null, decisionReason: null, decidedByMe: false, canApprove: false, canReject: false, canWithdraw: true,
  approveBlockedReason: 'separation_of_duties', ...patch })
const settings = (patch: Record<string, unknown> = {}) => ({ effective: content(), approved: null, pending: null, history: [], canPropose: true, canApprove: false, aiBlocker: null, maxIntakeBytes: 184320, ...patch })
const summary = (patch: Record<string, unknown> = {}) => ({ status: 'ANSWER', label: 'AI_DRAFT_NOT_A_SAFETY_ASSESSMENT', provider: 'TEST_EXTRACT', model: null, text: 'FICTIONAL draft line', citations: [
  { sourceId: taskId, kind: 'SAMPLES', source: 'VDR', channel: 'SOG', fromUtc: at, toUtc: at, intake: 'AUTO_RECEIVED_UNREVIEWED' }], rowsSent: 3, rowsWithheld: 1, observationTextSent: false,
  unreviewedIncluded: true, partial: true, incompleteReason: null, answeredAt: at, ...patch })
let settingsReply: () => Response, intakesReply: () => Response
let deviceReply: () => Response, caseReply: () => Response, postReply: () => Response
let calls: { url: string; body: Record<string, unknown>; headers: Record<string, string> }[] = []
beforeEach(async () => {
  await changeAppLanguage('en', false)
  calls = []; deviceReply = () => json(view()); caseReply = () => json(theCase()); postReply = () => json(theCase())
  settingsReply = () => json(settings()); intakesReply = () => json({ items: [intake()], automaticIntake: true })
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, canReadCompanies: true, canCreate: true, canSearch: false, actorId: actor,
      tenantId: '66666666-6666-4666-8666-666666666666', csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if ((init?.method ?? 'GET') === 'POST') { calls.push({ url, body: JSON.parse(String(init!.body)), headers: init!.headers as Record<string, string> }); return postReply() }
    if (url.includes('/vdr/device?')) return deviceReply()
    if (url.endsWith('/vdr/settings')) return settingsReply()
    if (url.endsWith('/vdr/intakes')) return intakesReply()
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
  it('rejects an unknown intake state, an AI draft without its label or a certificate called valid', async () => {
    expect((await readCase(ship, caseId, new AbortController().signal)).tasks).toHaveLength(1)
    caseReply = () => json(theCase({ automaticIntake: true, intakes: [intake()] }))
    expect((await readCase(ship, caseId, new AbortController().signal)).intakes).toHaveLength(1)
    caseReply = () => json(theCase({ automaticIntake: true, intakes: [intake({ state: 'VERIFIED' })] }))
    await expect(readCase(ship, caseId, new AbortController().signal)).rejects.toMatchObject({ status: 502 })
    postReply = () => json(summary({ label: 'SAFETY_ASSESSMENT' }))
    await expect(askAiSummary(ship, caseId, 'en', 'synthetic-only')).rejects.toMatchObject({ status: 502 })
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
    expect(screen.getByTestId('vdr-phases')).toHaveTextContent('second person')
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
      sourceVersion: null, rangeFrom: null, rangeTo: null, scanResult: 'NOT_SCANNED', state: 'VERIFYING', errorCode: null, onboardOnly: true, receivedBy: actor, receivedAt: at, copies: [], intake: null }] }))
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

describe('vdr phases 2-3 (G22)', () => {
  it('keeps a proposal from being approved by its proposer and sends a proposal with the share consent', async () => {
    settingsReply = () => json(settings({ pending: revision() }))
    history.replaceState(null, '', '/app/vdr?tab=settings')
    render(<VdrWorkspace/>)
    const pending = await screen.findByTestId('vdr-setting-pending')
    expect(within(pending).queryByRole('button', { name: 'Approve' })).toBeNull()
    expect(within(pending).getByText(/proposed by you/)).toBeInTheDocument()
    expect(screen.queryByRole('form', { name: 'Propose a change' })).toBeNull()
    settingsReply = () => json(settings())
  })
  it('proposes intake on only with a consent reference and a reason', async () => {
    postReply = () => json(revision())
    history.replaceState(null, '', '/app/vdr?tab=settings')
    render(<VdrWorkspace/>)
    const form = await screen.findByRole('form', { name: 'Propose a change' })
    await userEvent.click(within(form).getByLabelText('Automatic intake of onboard exports (read-only)'))
    await userEvent.type(within(form).getByLabelText('Reason'), 'FICTIONAL reason for the change')
    expect(within(form).getByRole('button', { name: 'Propose a change' })).toBeDisabled()
    await userEvent.type(within(form).getByLabelText('Share consent reference'), 'FICTIONAL-CONSENT-1')
    await userEvent.click(within(form).getByRole('button', { name: 'Propose a change' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0].url).toBe('/api/v1/vdr/settings')
    expect(calls[0].body).toMatchObject({ content: { automaticIntake: true, aiSummary: false, aiObservationText: false, intakeConsentRef: 'FICTIONAL-CONSENT-1' }, expectedApprovedVersion: null })
    expect(calls[0].headers['Idempotency-Key']).toBeTruthy()
  })
  it('lists intakes as not reviewed in a grid and accepts one for review with the expected version', async () => {
    postReply = () => json(intake({ state: 'HUMAN_REVIEWED', canDecide: false }))
    history.replaceState(null, '', '/app/vdr?tab=intakes')
    render(<VdrWorkspace/>)
    const grid = await screen.findByTestId('vdr-intakes')
    expect(within(grid).getAllByText('Automatically received, not reviewed')[0].closest('[data-tone]')).toHaveAttribute('data-tone', 'warning')
    await userEvent.click(within(grid).getAllByText('RK-SYNTH-1')[0])
    const decision = await screen.findByTestId('vdr-intake-decision')
    expect(within(decision).getByRole('button', { name: 'Reject intake' })).toBeDisabled()
    await userEvent.click(within(decision).getByRole('button', { name: 'Accept for review' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0].url).toBe(`/api/v1/vdr/intakes/${intakeId}/decision?vesselId=${ship}`)
    expect(calls[0].body).toEqual({ expectedVersion: 7, decision: 'ACCEPT_FOR_REVIEW', note: null })
  })
  it('always shows the AI draft label and marks a cut draft as incomplete', async () => {
    caseReply = () => json(theCase({ aiSummary: true }))
    postReply = () => json(summary({ status: 'INCOMPLETE', incompleteReason: 'CUT' }))
    history.replaceState(null, '', `/app/vdr/${caseId}?vessel=${ship}`)
    render(<VdrWorkspace/>)
    await userEvent.click(await screen.findByRole('tab', { name: 'AI summary' }))
    expect(screen.getByTestId('vdr-ai-label')).toHaveTextContent('AI draft — not a safety or accident assessment, human review required')
    await userEvent.click(screen.getByRole('button', { name: 'Prepare AI draft' }))
    const draft = await screen.findByTestId('vdr-ai-draft')
    expect(within(draft).getByTestId('vdr-ai-incomplete')).toHaveTextContent('length limit')
    expect(within(draft).getByTestId('vdr-ai-partial')).toBeInTheDocument()
    expect(within(draft).getByText(/not a safety or accident assessment/)).toBeInTheDocument()
    expect(calls[0].url).toBe(`/api/v1/vdr/cases/${caseId}/ai-summary?vesselId=${ship}`)
    expect(calls[0].body).toEqual({ language: 'en' })
    expect(calls[0].headers['Idempotency-Key']).toBeUndefined()
  })
  it('offers no AI draft while the company setting is off', async () => {
    history.replaceState(null, '', `/app/vdr/${caseId}?vessel=${ship}`)
    render(<VdrWorkspace/>)
    await userEvent.click(await screen.findByRole('tab', { name: 'AI summary' }))
    expect(screen.getByText('The AI summary is off for this company.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Prepare AI draft' })).toBeNull()
  })
})
