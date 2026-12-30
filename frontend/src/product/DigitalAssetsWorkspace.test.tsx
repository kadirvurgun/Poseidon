import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { DigitalAssetsWorkspace } from './DigitalAssetsWorkspace'
import { clearNewRecord } from './new-record-vessel'
import { contentOf, draftOf, emptyDraft, listDigitalAssets } from './digital-assets-api'
import { menuPlace } from './menu-v2'

// RAD-005: the fleet digital infrastructure inventory. Mocked API only; synthetic ids and FICTIONAL names, no credential exists.
const shipA = '11111111-1111-4111-8111-111111111111', shipB = '22222222-2222-4222-8222-222222222222', retiredShip = '33333333-3333-4333-8333-333333333333'
const unknownId = '66666666-6666-4666-8666-666666666661', completeId = '77777777-7777-4777-8777-777777777771'
const at = '2026-12-10T08:00:00Z'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const content = (patch: Record<string, unknown> = {}) => ({ code: 'FIC-SW1', name: 'FICTIONAL switch', function: 'FICTIONAL keep', itOt: null, criticality: 'UNKNOWN', zoneName: null, responsibleRole: 'FICTIONAL officer',
  equipmentId: null, notes: null, deviceClass: null, manufacturer: null, model: null, softwareVersion: null, typeApproval: null, connectionState: null, lastVerifiedOn: null, ...patch })
const asset = (id: string, c: Record<string, unknown>, review: 'REVIEW_REQUIRED' | 'DECLARED_COMPLETE', gaps: string[], patch: Record<string, unknown> = {}) => ({
  id, companyId: null, state: 'DECLARED', revision: 1, version: 5, content: content(c), equipmentState: 'WITHHELD', equipmentLabel: null, savedAt: at, inventoryReview: review, inventoryGaps: gaps, ...patch })
const unknownRow = { vesselId: shipA, vesselCode: 'FIC-A', vesselName: 'FICTIONAL Alpha', asset: asset(unknownId, {}, 'REVIEW_REQUIRED', ['deviceClass', 'itOt', 'criticality', 'manufacturer', 'model', 'softwareVersion', 'typeApproval', 'connectionState', 'lastVerifiedOn']) }
const completeRow = { vesselId: shipB, vesselCode: 'FIC-B', vesselName: 'FICTIONAL Bravo', asset: asset(completeId, { code: 'FIC-VSAT', name: 'FICTIONAL VSAT', itOt: 'IT', criticality: 'HIGH', deviceClass: 'SATELLITE_TERMINAL',
  manufacturer: 'FICTIONAL maker', model: 'FICTIONAL model', softwareVersion: 'v4.12 build 7', typeApproval: 'FICTIONAL TA ref', connectionState: 'CONNECTED', lastVerifiedOn: '2026-12-01' }, 'DECLARED_COMPLETE', []) }
const vessels = [{ id: shipA, code: 'FIC-A', name: 'FICTIONAL Alpha', kind: 'Ship', canWrite: true, status: 'Active' }, { id: shipB, code: 'FIC-B', name: 'FICTIONAL Bravo', kind: 'Tug', canWrite: false, status: 'Active' },
  { id: retiredShip, code: 'FIC-R', name: 'FICTIONAL Retired', kind: 'Ship', canWrite: true, status: 'Retired' }]
const page = (patch: Record<string, unknown> = {}) => ({ items: [unknownRow, completeRow], truncated: false, equipmentState: 'WITHHELD', vessels, coverage: [], canWrite: true,
  deviceClasses: ['NETWORK_DEVICE'], connectionStates: ['CONNECTED'], criticalities: ['UNKNOWN'], inventoryRule: null, verificationMaxAgeDays: null, dottedVersionsAllowed: false, ...patch })
// QA RAD-005 m1/m2: the approved company rule (FICTIONAL) with an age limit and the dotted version case.
const inventoryRule = { id: '88888888-8888-4888-8888-888888888881', kind: 'CYBER_INVENTORY_RULE', revision: 3, state: 'APPROVED', title: 'FICTIONAL inventory rule', basis: 'FICTIONAL basis',
  items: [{ key: 'MAX-AGE', text: 'FICTIONAL yearly check', area: 'VERIFICATION_MAX_AGE', required: null, allowNotApplicable: null, intervalDays: 365 }], acceptableAreas: ['DOTTED_SOFTWARE_VERSION'],
  validityMinutes: null, requireDeparture: null, approvedAt: at }
const staleRow = { ...completeRow, vesselId: shipA, asset: { ...completeRow.asset, inventoryReview: 'REVIEW_REQUIRED', inventoryGaps: ['lastVerifiedStale'] } }
let reply: () => Response
let calls: { url: string; body: Record<string, unknown>; headers: Record<string, string> }[] = []
let saveFailure: Response | null = null
beforeEach(async () => {
  await changeAppLanguage('en', false)
  calls = []; saveFailure = null; reply = () => json(page())
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, canReadCompanies: true, canCreate: true, canSearch: false,
      actorId: '44444444-4444-4444-8444-444444444444', tenantId: '55555555-5555-4555-8555-555555555555', csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if ((init?.method ?? 'GET') === 'POST') {
      calls.push({ url, body: JSON.parse(String(init!.body)), headers: init!.headers as Record<string, string> })
      return saveFailure ?? json({ id: unknownId, revision: 2, version: 6, replayed: false })
    }
    if (url.endsWith('/api/v1/cyber-assets')) return reply()
    if (url.includes('/cyber-assets/')) return json({ id: url.split('/').pop(), history: [], historyTruncated: false })
    return json({ code: 'resource_not_found' }, 404)
  }))
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })

describe('digital asset contract', () => {
  it('decodes the fleet page strictly and never accepts an incomplete entry as complete', async () => {
    expect((await listDigitalAssets(new AbortController().signal)).items).toHaveLength(2)
    reply = () => json(page({ items: [{ ...unknownRow, asset: { ...unknownRow.asset, inventoryReview: 'DECLARED_COMPLETE' } }] }))
    await expect(listDigitalAssets(new AbortController().signal)).rejects.toMatchObject({ status: 502 })
    reply = () => json(page({ items: [{ ...unknownRow, asset: { ...unknownRow.asset, content: content({ deviceClass: 'ROUTER' }) } }] }))
    await expect(listDigitalAssets(new AbortController().signal)).rejects.toMatchObject({ status: 502 })
    reply = () => json(page({ items: [{ ...unknownRow, vesselId: '99999999-9999-4999-8999-999999999999' }] }))
    await expect(listDigitalAssets(new AbortController().signal)).rejects.toMatchObject({ status: 502 })
  })
  it('accepts the age limit and the dotted case only together with the approved inventory rule', async () => {
    reply = () => json(page({ items: [staleRow], inventoryRule, verificationMaxAgeDays: 365, dottedVersionsAllowed: true }))
    const decoded = await listDigitalAssets(new AbortController().signal)
    expect(decoded.items[0].asset.inventoryGaps).toEqual(['lastVerifiedStale']); expect(decoded.verificationMaxAgeDays).toBe(365)
    for (const bad of [{ verificationMaxAgeDays: 365 }, { dottedVersionsAllowed: true }, { inventoryRule: { ...inventoryRule, kind: 'RISK_REVIEW_INTERVAL' } }, { inventoryRule, verificationMaxAgeDays: 0 }, { inventoryRule, verificationMaxAgeDays: 1831 }, { inventoryRule: { ...inventoryRule, state: 'WITHDRAWN' } },
      { items: [{ ...staleRow, asset: { ...staleRow.asset, inventoryGaps: ['lastVerifiedLate'] } }] }]) {
      reply = () => json(page(bad))
      await expect(listDigitalAssets(new AbortController().signal)).rejects.toMatchObject({ status: 502 })
    }
  })
  it('sends an empty field as null and keeps the fields this page does not edit', () => {
    const saved = content({ deviceClass: 'SERVER' }) as Parameters<typeof draftOf>[0]
    const sent = contentOf({ ...draftOf(saved), softwareVersion: ' ', deviceClass: '' }, saved)
    expect(sent).toMatchObject({ function: 'FICTIONAL keep', responsibleRole: 'FICTIONAL officer', softwareVersion: null, deviceClass: null, criticality: 'UNKNOWN' })
    expect(contentOf({ ...emptyDraft, code: 'FIC-NEW', name: 'x' }, null)).toMatchObject({ function: null, itOt: null, lastVerifiedOn: null, connectionState: null })
  })
  it('is a view of the cyber security page', () => { expect(menuPlace('digital-assets')?.page.id).toBe('cyber') })
})

describe('digital asset page', () => {
  it('lists every vessel with its vessel column and shows UNKNOWN and a full declaration without a green tone', async () => {
    history.replaceState(null, '', '/app/digital-assets')
    render(<DigitalAssetsWorkspace/>)
    const grid = await screen.findByRole('table')
    expect(await within(grid).findByText('FIC-VSAT')).toBeInTheDocument()
    expect(within(grid).getByText(/FIC-A · FICTIONAL Alpha/)).toBeInTheDocument()
    expect(within(grid).getByText(/FIC-B · FICTIONAL Bravo/)).toBeInTheDocument()
    const review = within(grid).getAllByText('Review required')[0]; expect(review).toHaveAttribute('data-tone', 'warning')
    const complete = within(grid).getByText('Declared complete'); expect(complete).toHaveAttribute('data-tone', 'neutral')
    expect(grid.querySelectorAll('[data-tone="success"]')).toHaveLength(0)
    // QA-027: criticality and last verification stay in sight; their UNKNOWN reads as unknown, never as a value or a green tone.
    const unknowns = within(grid).getAllByText('Unknown')
    expect(unknowns.length).toBeGreaterThanOrEqual(2)
    for (const cell of unknowns) expect(cell).toHaveAttribute('data-tone', 'unknown')
  })

  it('shows the load failure with a retry and the offline wording for a network failure', async () => {
    const user = userEvent.setup()
    reply = () => json({ code: 'permission_denied' }, 403)
    history.replaceState(null, '', '/app/digital-assets')
    render(<DigitalAssetsWorkspace/>)
    const failure = await screen.findByText('You are not authorized for this action.')
    reply = () => json(page({ items: [] }))
    await user.click(within(failure.closest('[role="alert"]') as HTMLElement).getByRole('button'))
    expect(await screen.findByText('No digital asset is recorded for the vessels you can see.')).toBeInTheDocument()
  })

  it('creates on the chosen active vessel with CSRF, an idempotency key and nulls for unknown fields; a retired vessel is not offered', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', `/app/digital-assets/new?vessel=${shipA}`)
    render(<DigitalAssetsWorkspace/>)
    const select = await screen.findByLabelText('Vessel (required)')
    expect(within(select).queryByText(/FIC-R/)).toBeNull(); expect(within(select).queryByText(/FIC-B/)).toBeNull()
    await user.type(await screen.findByLabelText('Code (required)'), 'fic-net-1'); await user.type(screen.getByLabelText('Name (required)'), 'FICTIONAL core switch')
    await user.selectOptions(screen.getByLabelText('Device class'), 'NETWORK_DEVICE')
    await user.click(screen.getByRole('button', { name: 'Save' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0].url).toContain(`/vessels/${shipA}/cyber-assets`)
    expect(calls[0].headers).toMatchObject({ 'X-CSRF-TOKEN': 'synthetic-only' }); expect(calls[0].headers['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
    expect(calls[0].body).toMatchObject({ expectedVersion: null, content: { code: 'FIC-NET-1', deviceClass: 'NETWORK_DEVICE', softwareVersion: null, connectionState: null, lastVerifiedOn: null, criticality: 'UNKNOWN' } })
  })

  it('QA-007: New of the grid opens the form with the vessel as its first field and no second vessel choice', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', '/app/digital-assets')
    render(<DigitalAssetsWorkspace/>)
    await user.click(await waitFor(() => { const b = document.querySelector<HTMLElement>('[data-command="new"]'); if (!b) throw new Error('new'); return b }))
    const vessel = await screen.findByTestId('new-record-vessel')
    expect(vessel).toHaveTextContent('FIC-A'); expect(window.location.pathname).toBe('/app/digital-assets/new')
    expect(screen.queryByLabelText('Vessel (required)')).toBeNull()
    expect(vessel.compareDocumentPosition(await screen.findByLabelText('Code (required)')) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
    clearNewRecord()
  })

  it('names a refused network address and a retired vessel without echoing the text', async () => {
    const user = userEvent.setup()
    saveFailure = json({ code: 'network_detail_not_allowed' }, 422)
    history.replaceState(null, '', `/app/digital-assets/new?vessel=${shipA}`)
    render(<DigitalAssetsWorkspace/>)
    await user.type(await screen.findByLabelText('Code (required)'), 'FIC-X'); await user.type(screen.getByLabelText('Name (required)'), 'FICTIONAL x')
    await user.type(screen.getByLabelText('Software / firmware version'), '10.20.30.40')
    await user.click(screen.getByRole('button', { name: 'Save' }))
    expect(await screen.findByText('The text contains a network address or port. Remove it.')).toBeInTheDocument()
    saveFailure = json({ code: 'vessel_retired' }, 409)
    await user.click(screen.getByRole('button', { name: 'Save' }))
    expect(await screen.findByText('The vessel is retired and takes no new record.')).toBeInTheDocument()
  })

  it('shows the open fields of a record and retires it only with a reason', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', `/app/digital-assets/${unknownId}?action=retire`)
    render(<DigitalAssetsWorkspace/>)
    expect(await screen.findByTestId('digital-asset-gaps')).toHaveTextContent('software version')
    await user.click(screen.getAllByRole('button', { name: 'Retire' }).at(-1)!)
    expect(await screen.findByText(/Enter a reason of at least 10 characters\./)).toBeInTheDocument()
    expect(calls).toHaveLength(0)
    await user.type(screen.getByLabelText('Reason (required)'), 'FICTIONAL replaced by a new switch')
    await user.click(screen.getAllByRole('button', { name: 'Retire' }).at(-1)!)
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0].url).toContain(`/vessels/${shipA}/cyber-assets/${unknownId}/state`)
    expect(calls[0].body).toEqual({ expectedVersion: 5, action: 'RETIRE', reason: 'FICTIONAL replaced by a new switch' })
  })

  it('says that no age limit is defined and that dotted versions are refused while the company has no rule', async () => {
    history.replaceState(null, '', '/app/digital-assets')
    render(<DigitalAssetsWorkspace/>)
    const note = await screen.findByTestId('digital-asset-rule')
    expect(note).toHaveAttribute('data-max-age', 'none')
    expect(note).toHaveTextContent('No age limit is defined for the last check')
    expect(note).toHaveTextContent('are refused as network addresses')
    expect(within(note).getByRole('link', { name: 'Open company rules' })).toHaveAttribute('href', '/app/tenant-configuration/rules')
  })

  it('shows the approved limit, the stale reason of a record and the dotted hint in the form', async () => {
    const user = userEvent.setup()
    reply = () => json(page({ items: [staleRow], inventoryRule, verificationMaxAgeDays: 365, dottedVersionsAllowed: true }))
    history.replaceState(null, '', `/app/digital-assets/${completeId}`)
    render(<DigitalAssetsWorkspace/>)
    expect(await screen.findByTestId('digital-asset-gaps')).toHaveTextContent('last check older than the company limit')
    const note = screen.getByTestId('digital-asset-rule')
    expect(note).toHaveTextContent('The last check may be at most 365 days old (company rule r3).')
    expect(note).toHaveTextContent('are allowed in the software version field')
    await user.click(screen.getByRole('button', { name: /edit/i }))
    expect(await screen.findByText('As shown by the device, e.g. v4.12 build 7 or 2.1.0.4. Other network details are refused.')).toBeInTheDocument()
  })

  it('offers no edit on a vessel the reader may not write', async () => {
    history.replaceState(null, '', `/app/digital-assets/${completeId}`)
    render(<DigitalAssetsWorkspace/>)
    expect(await screen.findByText('FICTIONAL maker')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /edit/i })).toBeNull()
    expect(screen.queryByTestId('digital-asset-gaps')).toBeNull()
  })
})
