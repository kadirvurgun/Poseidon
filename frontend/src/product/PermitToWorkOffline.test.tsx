import { act, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { PermitToWorkWorkspace, gasReadingTone } from './PermitToWorkWorkspace'
import { emptyPermit } from './permit-api'
import { permitOfflineOps, type PermitOfflineCapture, type PermitPending } from './permit-to-work-offline'
import { techActor, techTenant, techVessel } from './technical-records-test-fixtures'

// OFF-05 (RAD-001-AC2) workspace behaviour. The encrypted IndexedDB queue itself is exercised by the shared offline
// record-store suites; here the offline application is a synthetic stand-in whose queue outlives the component (a page
// reload re-reads the same queue). Synthetic FICTIONAL data only.
const device = vi.hoisted(() => ({ rows: [] as PermitPending[], app: null as unknown }))
vi.mock('./permit-to-work-offline', async importOriginal => {
  const real = await importOriginal<typeof import('./permit-to-work-offline')>()
  return { ...real, PermitToWorkOfflineApplication: { prepare: vi.fn(async () => device.app) } }
})

const id = (n: number) => `66666666-6666-4666-8666-${String(n).padStart(12, '0')}`
const permitId = id(1), at = '2026-12-13T08:00:00Z'
const draft = (over: Record<string, unknown> = {}) => ({ id: permitId, vesselId: techVessel, vesselCode: 'FICTIONAL-V1', vesselName: 'Synthetic Ship', permitNo: 'FICTIONAL-PTW-1', revision: 4, version: 9,
  state: 'DRAFT', stage: 'APPLICATION', authorization: 'UNCONFIRMED', authorizationReasons: [], expired: false, content: { ...emptyPermit(), title: 'FICTIONAL welding' }, hash: 'B'.repeat(64), team: [], risk: null,
  isolations: [], gasReadings: [], gasLimits: null, gate: [{ key: 'gas', state: 'UNKNOWN', reasons: [] }], simops: { conflicts: [], hash: 'C'.repeat(64), reviewed: false, stale: false, review: null, history: [], canCreate: false },
  missing: [], handback: null, submittedByYou: false, approvedByYou: false, handbackByYou: false, events: [], canEdit: true, canIsolate: true, canVerifyIsolation: false, canRecordGas: true,
  actions: ['SUBMIT', 'CANCEL'], provenance: 'UserDeclaredUnverified', savedAt: at, evaluatedAt: at, sourceVersion: '50.01-Rev3', equipment: [], ...over })
const options = { vesselId: techVessel, canWrite: true, canApprove: false, canVerifyIsolation: false, canRecordGas: true, canClose: false, workTypeRule: 'APPROVED', workTypes: [], riskAssessments: [],
  people: [], gasLimits: null, sourceVersion: '50.01-Rev3', equipment: [], equipmentReadable: false, simopsRights: [], offlineDraft: 'CONFIGURED_UNVERIFIED' }
const page = { items: [], offset: 0, limit: 25, hasMore: false, stages: [], workTypes: [], vessels: [{ id: techVessel, code: 'FICTIONAL-V1', name: 'Synthetic Ship', canWrite: true }], coverage: [], evaluatedAt: at }
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status })

function queued(operation: PermitOfflineCapture['operation'], patch: Partial<PermitOfflineCapture> = {}): PermitPending {
  const commandId = crypto.randomUUID()
  return { commandId, revision: 1, body: '{}', capture: { commandId, permitId, keyId: id(8), deviceId: id(7), policyVersion: 'fictional-v1', policyDigest: 'B'.repeat(64), sourceVersion: 'synthetic',
    operation, baseVersion: 9, baseRevision: 4, capturedAt: new Date().toISOString(), offsetMinutes: 0, ...patch } }
}
// The synthetic device: every capture is appended to the retained queue before anything else happens.
function fakeDevice() {
  const add = (row: PermitPending) => { device.rows.push(row); return Promise.resolve(row.capture) }
  const app = {
    context: { id: id(3), vesselId: techVessel, serverTime: at, expiresAt: '2026-12-13T09:00:00Z' },
    active: () => true, leaseState: () => 'active', close: vi.fn(),
    captures: vi.fn(async () => [...device.rows]),
    captureCreate: vi.fn((permitNo: string, content: unknown) => add(queued(permitOfflineOps.create, { permitNo, content: content as PermitOfflineCapture['content'], baseVersion: 0, baseRevision: 0 }))),
    captureEdit: vi.fn((_base: unknown, content: unknown) => add(queued(permitOfflineOps.edit, { content: content as PermitOfflineCapture['content'] }))),
    captureGas: vi.fn((_base: unknown, gas: unknown) => add(queued(permitOfflineOps.gas, { gas: gas as PermitOfflineCapture['gas'] }))),
    captureIsolation: vi.fn((_base: unknown, isolation: unknown) => add(queued(permitOfflineOps.isolation, { isolation: isolation as PermitOfflineCapture['isolation'] }))),
    sync: vi.fn(), conflict: vi.fn(), captureResolution: vi.fn(), replay: vi.fn(), discard: vi.fn(),
  }
  device.app = app; return app
}
function open(path: string, record: unknown) {
  window.history.replaceState(null, '', path)
  const fetch = vi.fn(async (url: string, init?: RequestInit) => {
    const route = new URL(url, 'https://synthetic.invalid').pathname.replace('/api/v1/', '')
    if (route === 'auth/session') return json({ authenticated: true, canRead: true, actorId: techActor, tenantId: techTenant, csrfToken: 'synthetic-csrf' })
    if (init?.method === 'POST' || init?.method === 'PUT') return json({ code: 'unexpected_write' }, 500)
    return route === 'hse/permits' ? json(page) : route === 'hse/permits/options' ? json(options) : route === 'hse/permits/' + permitId ? json(record) : json({ code: 'permission_denied' }, 403)
  })
  vi.stubGlobal('fetch', fetch)
  const view = render(<PermitToWorkWorkspace/>)
  return { fetch, view, writes: () => fetch.mock.calls.filter(([, init]) => init?.method === 'POST' || init?.method === 'PUT') }
}
let online = true
const goOffline = () => act(() => { online = false; window.dispatchEvent(new Event('offline')) })
async function prepare(user: ReturnType<typeof userEvent.setup>) {
  await user.click(await screen.findByRole('button', { name: 'Prepare this device for offline drafts' }))
  await screen.findByText('Device queue')
}
beforeEach(async () => { online = true; device.rows = []; vi.spyOn(navigator, 'onLine', 'get').mockImplementation(() => online); await changeAppLanguage('en', false) })
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })

describe('PTW offline drafts (OFF-05)', () => {
  it('saves a draft change into the device queue offline, sends nothing and keeps every workflow step disabled with its reason', async () => {
    const app = fakeDevice(), user = userEvent.setup()
    const { writes } = open(`/app/ptw-application?vessel=${techVessel}&permit=${permitId}`, draft())
    await prepare(user); goOffline()
    expect(screen.getByTestId('ptw-steps-offline')).toHaveTextContent('Submit, approval, signature, activation, extension and close need a connection')
    expect(document.querySelector('[data-step="SUBMIT"]')).toBeDisabled()
    const title = screen.getByLabelText('Job title'); await user.clear(title); await user.type(title, 'FICTIONAL offline title')
    await user.click(screen.getByRole('button', { name: 'Save draft' }))
    expect(app.captureEdit).toHaveBeenCalledWith({ id: permitId, version: 9, revision: 4 }, expect.objectContaining({ title: 'FICTIONAL offline title' }), undefined)
    expect(await screen.findByTestId('ptw-offline-notice')).toHaveTextContent('Saved encrypted on this device. Not sent yet.')
    expect(writes()).toHaveLength(0)
    const row = within(screen.getByTestId('ptw-offline-queue')).getByText('Draft change').closest('tr')!
    expect(row).toHaveAttribute('data-status', 'status_queued')
    expect(within(row).getByText('Queued on this device · not sent').closest('[data-tone]')).toHaveAttribute('data-tone', 'warning')
  })

  it('keeps the queued draft after a reload and shows it as queued, never as saved', async () => {
    fakeDevice(); device.rows.push(queued(permitOfflineOps.edit, { content: { ...emptyPermit(), title: 'FICTIONAL survived' } }))
    const user = userEvent.setup()
    const first = open(`/app/ptw-application?vessel=${techVessel}&permit=${permitId}`, draft())
    await prepare(user); first.view.unmount()
    // Reload: a new page instance re-reads the same retained device queue.
    const second = open(`/app/ptw-application?vessel=${techVessel}&permit=${permitId}`, draft())
    await prepare(user)
    const rows = within(screen.getByTestId('ptw-offline-queue')).getAllByRole('row').slice(1)
    expect(rows).toHaveLength(1); expect(rows[0]).toHaveAttribute('data-status', 'status_queued')
    expect(screen.getByRole('button', { name: 'Send queued drafts' })).toBeEnabled()
    expect(second.writes()).toHaveLength(0)
  })

  it('captures a gas reading offline and never shows an offline reading in the success tone', async () => {
    const app = fakeDevice(), user = userEvent.setup()
    const reading = { id: id(30), measuredAt: at, location: 'FICTIONAL tank top', o2: 20.9, lel: 0, h2s: 0, co: 0, device: 'FICTIONAL meter', calibrationDueOn: null, result: 'WITHIN',
      resultWhenRecorded: 'WITHIN', measuredByYou: true, recordedAt: at, capturedOffline: true }
    open(`/app/ptw-gas-check?vessel=${techVessel}&permit=${permitId}`, draft({ gasReadings: [reading] }))
    await prepare(user); goOffline()
    const badge = await screen.findByTestId('captured-offline')
    expect(badge).toHaveTextContent('Captured offline · not verified'); expect(badge).toHaveAttribute('data-tone', 'warning')
    expect(screen.getByText('Within limits').closest('[data-tone]')).not.toHaveAttribute('data-tone', 'success')
    expect(gasReadingTone({ result: 'WITHIN', capturedOffline: true })).toBe('unknown')
    expect(gasReadingTone({ result: 'OUTSIDE', capturedOffline: true })).toBe('danger')
    expect(gasReadingTone({ result: 'WITHIN', capturedOffline: false })).toBe('success')
    await user.type(document.getElementById('ptw-gas-o2')!, '20.8')
    await user.type(document.getElementById('ptw-sample_location')!, 'FICTIONAL tank top'); await user.type(document.getElementById('ptw-device')!, 'FICTIONAL meter')
    await user.click(screen.getByRole('button', { name: 'Save reading' }))
    expect(app.captureGas).toHaveBeenCalledWith({ id: permitId, version: 9, revision: 4 }, expect.objectContaining({ o2: 20.8, location: 'FICTIONAL tank top', device: 'FICTIONAL meter' }))
    expect(within(screen.getByTestId('ptw-offline-queue')).getByText('Gas measurement').closest('tr')).toHaveTextContent('Captured offline · not verified')
  })

  it('without a prepared device nothing is captured offline and drafts stay read-only', async () => {
    fakeDevice(); const user = userEvent.setup()
    const { writes } = open(`/app/ptw-application?vessel=${techVessel}&permit=${permitId}`, draft())
    await screen.findByRole('button', { name: 'Prepare this device for offline drafts' }); goOffline()
    expect(screen.getByRole('button', { name: 'Prepare this device for offline drafts' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Save draft' })).toBeDisabled()
    expect(screen.getByText('Nothing is sent while offline. The page shown may not be current.')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Save draft' }))
    expect(writes()).toHaveLength(0); expect(device.rows).toHaveLength(0)
  })

  // QA OFF-06 #8 (analogue of OFF-06 #1): a second offline change never starts from the server copy while the first is queued.
  it('opens the draft fields from the queued change, labels it, and chains the next save on it', async () => {
    const app = fakeDevice(), user = userEvent.setup()
    open(`/app/ptw-application?vessel=${techVessel}&permit=${permitId}`, draft())
    await prepare(user); goOffline()
    const title = screen.getByLabelText('Job title'); await user.clear(title); await user.type(title, 'FICTIONAL first offline title')
    await user.click(screen.getByRole('button', { name: 'Save draft' }))
    const first = device.rows[0]
    expect(app.captureEdit).toHaveBeenLastCalledWith({ id: permitId, version: 9, revision: 4 }, expect.objectContaining({ title: 'FICTIONAL first offline title' }), undefined)
    // The form now shows the queued content (not the server copy) and says so.
    expect(await screen.findByTestId('ptw-editor-queued')).toHaveTextContent('The draft fields show your offline change queued on')
    expect(screen.getByLabelText('Job title')).toHaveValue('FICTIONAL first offline title')
    await user.type(document.getElementById('ptw-location')!, 'FICTIONAL deck 2')
    await user.click(screen.getByRole('button', { name: 'Save draft' }))
    expect(app.captureEdit).toHaveBeenLastCalledWith({ id: permitId, version: 9, revision: 4 },
      expect.objectContaining({ title: 'FICTIONAL first offline title', location: 'FICTIONAL deck 2' }), first.commandId)
  })
})
