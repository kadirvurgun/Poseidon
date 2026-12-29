import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { gridRow, rowAction, rowActions, showAllColumns } from './list-grid.test-helper'
import { rowCommands } from './grid-test-helpers'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { decodeEnterpriseNavigation, enterpriseDestinationKeys } from './enterprise-navigation'
import { centerFixture, techActor, techTenant, techVessel } from './technical-records-test-fixtures'
import { decodeAssets, decodeHistory, decodeReliability } from './technical-screens-api'
import { readTechnicalScreenRoute, TechnicalScreensWorkspace } from './TechnicalScreensWorkspace'
import { vesselContextHref } from './WorkspaceVesselSwitcher'
import { lensHref } from './workspace-lens-api'
import { isSeparateWorkspaceDestination } from './workspace-search-api'
import { emptyAssetDetails, emptyJobDetails } from './technical-details'

// The router is not mounted here: an address of another page is only written down, never loaded.
vi.mock('./app-navigation', async original => ({ ...(await original<typeof import('./app-navigation')>()), navigateTo: (href: string) => window.history.pushState(null, '', href) }))

// 13.05 "Teknik ve PMS" screens. Synthetic FICTIONAL data only. AUTHORED; execution DEFERRED to the bundle gate.
const menu = ['technical-workspace', 'asset-reliability', 'job-pool', 'maintenance-history', 'running-hours-meter', 'condition-monitoring', 'reliability-analytics', 'spare-parts-catalog', 'inventory-stock', 'supplier-order-tracking', 'qr-asset-scan']
const asset = '44444444-4444-4444-8444-444444444444', job = '55555555-5555-4555-8555-555555555555', plan = '66666666-6666-4666-8666-666666666666', point = '77777777-7777-4777-8777-777777777777',
  order = '88888888-8888-4888-8888-888888888888', spare = '99999999-9999-4999-8999-999999999999', at = '2026-11-20T08:00:00Z', hash = 'a'.repeat(64)
const history = (over = {}, row = {}) => ({ vesselId: techVessel, state: 'AVAILABLE', reason: null, asOf: at, items: [{ workOrderId: order, workOrderRevision: 2, state: 'VERIFIED', workOrderNo: 'FICTIONAL-WO-1', assetId: asset,
  assetCode: 'FICTIONAL-P1', assetName: 'Pump', jobId: job, jobCode: 'FICTIONAL-J1', jobTitle: 'Overhaul', actualFinish: '2026-11-10', meterAfter: '1200', executorCount: 1, workDone: 'FICTIONAL overhauled', findings: null,
  partsUsed: [{ spareId: null, quantity: '2', description: 'FICTIONAL gasket' }], evidenceFiles: 1, readingCount: 0, verifiedAt: at, closedAt: null, repeatDefect: 'UNKNOWN', verifiedBy: ['superintendent'], vesselId: techVessel, vesselCode: 'FICTIONAL-V1', vesselName: 'Synthetic Tug', ...row }], vessels: [{ id: techVessel, code: 'FICTIONAL-V1', name: 'Synthetic Tug', kind: 'Tug', status: 'Active', canWrite: true }], coverage: [], ...over })
const assets = (over = {}, row = {}) => ({ vesselId: techVessel, state: 'AVAILABLE', reason: null, maintenanceState: 'AVAILABLE', historyState: 'AVAILABLE', defectState: 'AVAILABLE', conditionState: 'AVAILABLE', asOf: at,
  items: [{ assetId: asset, code: 'FICTIONAL-P1', name: 'Pump', systemFamily: null, maker: null, model: null, serialNumber: null, criticality: 'UNKNOWN', status: 'Draft', responsibleRoleId: null, lastMaintenance: null, nextDue: null, openDefects: [],
    revision: 1, savedAt: at, details: null, notes: null, requirements: [], condition: null, verifiedBy: null, returnToService: null, waiting: false, ...row }], ...over })
const unknown = { state: 'UNKNOWN', value: null }
const reliability = (over = {}, result = {}) => ({ vesselId: techVessel, state: 'AVAILABLE', reason: null, periodFrom: '2026-01-01T00:00:00Z', periodTo: '2026-07-01T00:00:00Z', algorithm: 'PMS_RELIABILITY_V1', sourceVersion: 'synthetic', asOf: at,
  downtimesWithoutDefect: 2, defectsWithoutEquipment: 0, items: [{ assetCode: 'FICTIONAL-P1', assetName: 'Pump', result: { assetId: asset, state: 'UNKNOWN', failureCount: null, restoredFailureCount: null, openFailureCount: null,
    unconfirmedFailures: 1, downtimeHours: unknown, mtbfHours: unknown, mttrHours: unknown, repeatDefectRate: unknown, badActorRank: null, missingReasons: ['METER_READINGS_NOT_VALIDATED'], ...result } }], ...over })
const equipment = { complete: true, canWrite: true, canReadHistory: true, items: [{ id: asset, vesselId: techVessel, parentId: null, code: 'FICTIONAL-P1', name: 'Pump', level: 'Equipment', systemFamily: null, equipmentType: null, criticality: null,
  maker: null, model: null, serialNumber: null, location: 'Engine room', commissionDate: null, responsibleRoleId: null, notes: null, status: 'Draft', provenance: 'SyntheticUnverified', revision: 1, version: 3 }] }
const plans = { canWrite: true, canReadHistory: true, items: [{ id: plan, assetId: asset, jobId: job, ownerRoleId: null, inputs: { triggerType: 'Calendar', intervalValue: '30', intervalUnit: 'Day' }, revision: 1, version: 2, assetRevision: 1, status: 'Draft',
  provenance: 'UserDeclaredUnverified', referenceAt: at, savedAt: at, due: { state: 'ReviewRequired', reason: 'IncompletePlanContext', nextDueDate: null, nextDueMeter: null, algorithm: 'planning-v1' } }] }
const jobRow = { id: job, code: 'FICTIONAL-J1', title: 'Overhaul', revision: 1, state: 'DRAFT', details: emptyJobDetails, missing: ['job_type'], provenance: 'UserDeclaredUnverified', savedAt: at, canDecide: false, inForce: null, vesselId: techVessel, vesselCode: 'FICTIONAL-V1', vesselName: 'Synthetic Tug' }
const pool = (row = {}, over = {}) => ({ vesselId: techVessel, items: [{ ...jobRow, ...row }], canWrite: true, hasMore: false, canReadHistory: true, vessels: [{ id: techVessel, code: 'FICTIONAL-V1', name: 'Synthetic Tug', kind: 'Tug', status: 'Active', canWrite: true }], coverage: [], ...over })
const measurement = (id: string, code: string, kind: string, unit: string) => ({ id, assetId: asset, code, kind, unit, source: 'MANUAL', precision: 1, rangeMin: null, rangeMax: null, parentPointId: null, revision: 1, version: 5,
  provenance: 'UserDeclaredUnverified', latest: null, band: kind === 'RUNNING_HOURS' ? 'COUNTER' : 'UNCONFIGURED', policyState: 'UNCONFIGURED', policyVersion: null, freshnessMinutes: null, freshness: 'UNCONFIGURED' })
const points = { items: [measurement(point, 'FICTIONAL-RH', 'RUNNING_HOURS', 'HOUR'), measurement(order, 'FICTIONAL-TEMP', 'TEMPERATURE', 'CEL')], canWrite: false, kinds: [], units: {}, sources: [], sourceVersion: 'synthetic' }
const spares = { items: [{ id: spare, vesselId: techVessel, revision: 1, version: 1, definition: { partNumber: 'FICTIONAL-SP', name: 'Seal kit', unit: 'pcs', criticality: 'UNKNOWN', assetId: null, minQuantity: null, maxQuantity: null, location: null,
    partCode: null, manufacturer: null, reorderPoint: null, hazardState: null, shelfLifeDays: null, compatibility: null, preferredSupplier: null, riskImpact: null, responsibleRoleId: null, status: null },
  count: null, stock: { state: 'STOCK_UNKNOWN', counted: null, countedAt: null, consumedSinceCount: null, projected: null, minimum: null, maximum: null, proposedQuantity: null, reasons: [], qualification: 'DECLARED_COUNT_UNVERIFIED_ADVISORY', shortage: null, variance: null },
  equipmentCriticality: 'UNKNOWN', openWorkOrderDemand: 0, openRequisitionId: null, transition: 'CREATE', sourceVersion: 'synthetic', hash, savedAt: at, provenance: 'UserDeclaredUnverified', waiting: false, currentRevision: true, canEdit: false, vesselCode: 'FICTIONAL-V1', vesselName: 'Synthetic Tug' }],
  offset: 0, limit: 25, hasMore: false, lowStock: 0, reviewRequired: 1, canWrite: false, canPropose: false, canApprove: false, criticalities: [], rejectReasons: [], qualification: 'synthetic', erpBoundary: 'EXPORT_REFERENCE_ONLY_NO_PURCHASE_ORDER', sourceVersion: 'synthetic', vessels: [{ id: techVessel, code: 'FICTIONAL-V1', name: 'Synthetic Tug', kind: 'Tug', status: 'Active', canWrite: true }], coverage: [] }
const requisitions = { offset: 0, limit: 25, hasMore: false, vessels: [{ id: techVessel, code: 'FICTIONAL-V1', name: 'Synthetic Tug', kind: 'Tug', status: 'Active', canWrite: true }], coverage: [], items: [{ id: order, vesselId: techVessel, vesselCode: 'FICTIONAL-V1', vesselName: 'Synthetic Tug', spareId: spare, spareRevision: 1, revision: 2, version: 2, state: 'APPROVED_FOR_ERP_EXPORT', proposedQuantity: '4', basisState: 'LOW_STOCK', basisProjected: '1',
  basisMinimum: '1', basisMaximum: '5', spareCriticality: 'UNKNOWN', equipmentCriticality: 'UNKNOWN', openWorkOrderDemand: 0, proposedAt: at, approvedQuantity: '4', decidedAt: at, reasonCode: null, proposedByCurrentActor: false, decidedByCurrentActor: false,
  partNumber: 'FICTIONAL-SP', name: 'Seal kit', unit: 'pcs', erpReference: { kind: 'TechnicalRequisition', referenceId: order, vesselId: techVessel, partNumber: 'FICTIONAL-SP', unit: 'pcs', quantity: '4', sourceVersion: 'synthetic',
    boundary: 'EXPORT_REFERENCE_ONLY_NO_PURCHASE_ORDER' }, transition: 'APPROVE', hash, savedAt: at, currentRevision: true, canDecide: false, erpBoundary: 'EXPORT_REFERENCE_ONLY_NO_PURCHASE_ORDER' }] }

const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status })
function open(path: string, routes: Record<string, unknown>) {
  window.history.replaceState(null, '', path)
  const fetch = vi.fn(async (url: string, init?: RequestInit) => {
    const route = new URL(url, 'https://synthetic.invalid').pathname.replace('/api/v1/', '')
    if (route === 'auth/session') return json({ authenticated: true, canRead: true, actorId: techActor, tenantId: techTenant, csrfToken: 'synthetic-csrf' })
    if (init?.method === 'POST' && route.startsWith('pms/jobs')) return json({ ...jobRow, id: route.endsWith('/decision') ? job : JSON.parse(String(init.body)).id })
    return Object.hasOwn(routes, route) ? json(routes[route]) : json({ code: 'permission_denied' }, 403)
  })
  vi.stubGlobal('fetch', fetch)
  render(<TechnicalScreensWorkspace/>)
  return fetch
}
beforeEach(async () => { vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true); await changeAppLanguage('en', false) })
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })

describe('navigation and routes', () => {
  it.each(menu)('%s opens at its 13.05 screen id in every navigation list', key => {
    expect(enterpriseDestinationKeys).toContain(key)
    expect(decodeEnterpriseNavigation({ destinations: [{ key, href: '/app/' + key }], canSearch: false, canWriteRegulatory: false }).destinations).toHaveLength(1)
    expect(lensHref(key, techVessel)).toBe(`/app/${key}/${techVessel}`); expect(lensHref(key, null)).toBe('/app/' + key)
    expect(isSeparateWorkspaceDestination('/app/' + key)).toBe(true)
    expect(vesselContextHref(`/app/${key}/${techVessel}`, techTenant, 'Ship')).toBe(`/app/${key}/${techTenant}`)
    expect(readTechnicalScreenRoute(`/app/${key}/${techVessel}`)).toEqual({ screen: key, vessel: techVessel, id: null, invalid: false })
  })
  it('accepts a record id only on the equipment card and (OP-02) a job of the job pool', () => {
    expect(enterpriseDestinationKeys).not.toContain('equipment-component-profile')
    expect(readTechnicalScreenRoute(`/app/equipment-component-profile/${techVessel}`, `?id=${asset}`)).toMatchObject({ id: asset, invalid: false })
    expect(readTechnicalScreenRoute(`/app/job-pool/${techVessel}`, `?id=${job}`)).toMatchObject({ id: job, invalid: false })
    expect(readTechnicalScreenRoute('/app/job-pool', `?id=${job}`).invalid).toBe(true)
    expect(readTechnicalScreenRoute(`/app/inventory-stock/${techVessel}`, `?id=${asset}`).invalid).toBe(true)
    expect(readTechnicalScreenRoute('/app/job-pool/not-a-guid').invalid).toBe(true)
    expect(readTechnicalScreenRoute(`/app/job-pool/${techVessel}`, '?tenant=x').invalid).toBe(true)
  })
})

describe('strict contracts', () => {
  it('accepts the fixtures and refuses shapes that could hide missing data', () => {
    expect(decodeHistory(history(), techVessel).items).toHaveLength(1)
    expect(() => decodeHistory(history({}, { state: 'EVIDENCE_SUBMITTED' }), techVessel)).toThrow()
    expect(() => decodeHistory(history({}, { verifierId: techActor }), techVessel)).toThrow()
    expect(() => decodeHistory(history({ state: 'UNKNOWN', reason: 'X' }), techVessel)).toThrow()
    expect(() => decodeHistory(history(), techTenant)).toThrow()
    expect(() => decodeAssets(assets({ defectState: 'ACCESS_REQUIRED' }), techVessel)).toThrow()
    expect(() => decodeReliability(reliability({}, { failureCount: 0 }), techVessel)).toThrow()
    expect(() => decodeReliability(reliability({}, { mtbfHours: { state: 'UNKNOWN', value: '0' } }), techVessel)).toThrow()
  })
})

describe('record addresses', () => {
  it('accepts a record, its form and the query of its list only where the screen has them', () => {
    const read = (screen: string, search: string) => readTechnicalScreenRoute(`/app/${screen}/${techVessel}`, search)
    expect(read('job-pool', `?id=${job}&mode=edit&list=all&q=oil`)).toEqual({ screen: 'job-pool', vessel: techVessel, id: job, invalid: false, mode: 'edit', list: { grid: 'q=oil', all: true } })
    expect(read('running-hours-meter', '?new=1')).toEqual({ screen: 'running-hours-meter', vessel: techVessel, id: null, invalid: false, create: true })
    expect(read('condition-monitoring', `?id=${point}`).invalid).toBe(false); expect(read('equipment-component-profile', `?id=${asset}&list=all`).invalid).toBe(false)
    for (const [screen, search] of [['condition-monitoring', `?id=${point}&mode=edit`], ['asset-reliability', `?id=${asset}`], ['asset-reliability', '?new=1'], ['job-pool', `?id=${job}&mode=remove`], ['job-pool', `?id=${job}&new=1`], ['job-pool', '?mode=edit']])
      expect(read(screen, search).invalid).toBe(true)
  })
})
describe('screens', () => {
  it('shows the exception sections and the equipment list without a combined readiness badge', async () => {
    open(`/app/technical-workspace/${techVessel}`, { 'pms/command-center': centerFixture(), 'pms/asset-reliability': assets(), [`equipment-hierarchy/${techVessel}`]: equipment })
    const main = await screen.findByTestId('technical-workspace')
    expect(await within(main).findByRole('button', { name: 'FICTIONAL-P1 · Pump' })).toBeInTheDocument()
    expect((await within(main).findAllByText(/Source unavailable: unknown, not zero/)).length).toBeGreaterThan(0)
    expect(within(main).queryByText('Blocked')).toBeNull()
  })
  it('keeps one failed section failed while the other section stays readable', async () => {
    open(`/app/technical-workspace/${techVessel}`, { 'pms/asset-reliability': assets(), [`equipment-hierarchy/${techVessel}`]: equipment })
    expect(await screen.findByRole('button', { name: 'FICTIONAL-P1 · Pump' })).toBeInTheDocument()
    expect(await screen.findByText('You do not have the server permission for this action or record.')).toBeInTheDocument()
  })
  it('labels a defect source without permission as access required, never as none', async () => {
    open(`/app/asset-reliability/${techVessel}`, { 'pms/asset-reliability': assets({ defectState: 'ACCESS_REQUIRED' }, { openDefects: null }), [`equipment-hierarchy/${techVessel}`]: equipment })
    const table = await screen.findByRole('table'); await showAllColumns()
    expect(table).toHaveTextContent('Access required: not shown'); expect(table).not.toHaveTextContent('None')
  })
  it('shows condition, redundancy, verifier and return to service from their own records', async () => {
    const details = { ...emptyAssetDetails, redundancy: 'FULL' }, decided = { defectId: order, recordedAt: at, decidedBy: ['superintendent'] }
    open(`/app/asset-reliability/${techVessel}`, { 'pms/asset-reliability': assets({}, { details, condition: 'ALARM', verifiedBy: ['superintendent'], returnToService: decided, requirements: ['SYNTHETIC-RULE'] }), [`equipment-hierarchy/${techVessel}`]: equipment })
    await screen.findByRole('button', { name: 'FICTIONAL-P1 · Pump' }); await showAllColumns()
    const row = screen.getByRole('button', { name: 'FICTIONAL-P1 · Pump' }).closest('tr')!
    for (const shown of ['Alarm', 'Full', 'SYNTHETIC-RULE']) expect(row).toHaveTextContent(shown)
  })
  // NP-01: a lower criticality that one person wrote never looks in force; the list shows the criticality that counts and that it waits.
  it('marks equipment whose change waits for a second person', async () => {
    open(`/app/asset-reliability/${techVessel}`, { 'pms/asset-reliability': assets({}, { criticality: 'CRITICAL', condition: 'ALARM', waiting: true }), [`equipment-hierarchy/${techVessel}`]: equipment })
    const row = (await screen.findByRole('button', { name: 'FICTIONAL-P1 · Pump' })).closest('tr')!
    expect(row).toHaveTextContent('Critical'); expect(row.querySelector('[data-state="WAITING"]')).not.toBeNull()
  })
  it('says that the condition is not calculated when there are too many measurement points', async () => {
    open(`/app/asset-reliability/${techVessel}`, { 'pms/asset-reliability': assets({ conditionState: 'UNKNOWN' }, { condition: null }), [`equipment-hierarchy/${techVessel}`]: equipment })
    expect(await screen.findByText(/more than 2000 measurement points/)).toBeInTheDocument()
  })
  it('shows the published job in force next to the open draft, a readable history and a cut list', async () => {
    const published = { ...emptyJobDetails, instructions: 'FICTIONAL published text' }, draft = { ...emptyJobDetails, instructions: 'FICTIONAL draft text' }, entry = { action: 'SAVE', reason: null, by: ['superintendent'], savedAt: at }
    const jobs = pool({ revision: 5, details: draft, missing: [], inForce: { revision: 4, details: published, savedAt: at } }, { hasMore: true })
    const past = { vesselId: techVessel, jobId: job, hasMore: false, items: [{ ...entry, revision: 5, state: 'DRAFT', details: draft }, { ...entry, revision: 4, action: 'PUBLISH', state: 'PUBLISHED', details: published, reason: 'FICTIONAL checked' }, { ...entry, revision: 2, action: 'PUBLISH', state: 'SUPERSEDED', details: emptyJobDetails, reason: 'FICTIONAL first' }] }
    open(`/app/job-pool/${techVessel}`, { 'pms/jobs': jobs, [`pms/jobs/${job}/history`]: past, [`maintenance-plan/${techVessel}`]: plans, [`equipment-hierarchy/${techVessel}`]: equipment }); const user = userEvent.setup()
    expect(await screen.findByText(/only the first 2000 jobs/)).toBeInTheDocument(); await user.click(screen.getByRole('button', { name: 'FICTIONAL-J1' }))
    expect(location.search).toBe(`?id=${job}`); await screen.findByRole('region', { name: 'In force: revision 4' })
    const inForce = screen.getByRole('region', { name: 'In force: revision 4' }); expect(inForce).toHaveTextContent('FICTIONAL published text'); expect(inForce).not.toHaveTextContent('FICTIONAL draft text'); expect(screen.getByText('FICTIONAL draft text')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'History of the job' })); const history = await screen.findByRole('region', { name: 'History of the job' }); await within(history).findByText(/FICTIONAL checked/)
    expect(history.querySelectorAll('li')).toHaveLength(3); expect(history).toHaveTextContent('Replaced'); expect(history).toHaveTextContent('FICTIONAL first'); expect(history).not.toHaveTextContent(techActor)
  })
  it('lists jobs with their plans and records a new job once per client id', async () => {
    const fetch = open(`/app/job-pool/${techVessel}`, { 'pms/jobs': pool(), [`maintenance-plan/${techVessel}`]: plans, [`equipment-hierarchy/${techVessel}`]: equipment })
    const row = (await screen.findByText('FICTIONAL-J1')).closest('tr')!
    expect(row).toHaveTextContent('Calendar · 30 Day'); expect(row).toHaveTextContent('Review required')
    // QA-017: the reason code reads as words; the raw code is not printed in the row.
    expect(row).toHaveTextContent('Incomplete plan context'); expect(row).not.toHaveTextContent('IncompletePlanContext')
    const user = userEvent.setup()
    await user.click(screen.getByRole('button', { name: 'New' })); expect(location.search).toBe('?new=1')
    await user.type(await screen.findByLabelText('Code (required)'), 'FICTIONAL-J2'); await user.type(screen.getByLabelText('Title (required)'), 'Inspect'); await user.click(screen.getByRole('button', { name: 'Save draft' }))
    await waitFor(() => expect(location.search).toMatch(/^\?id=/))
    const call = fetch.mock.calls.find(([, init]) => init?.method === 'POST')!
    expect((call[1]!.headers as Record<string, string>)['X-CSRF-TOKEN']).toBe('synthetic-csrf'); expect(JSON.parse(String(call[1]!.body))).toMatchObject({ code: 'FICTIONAL-J2', title: 'Inspect', expectedVersion: null, details: { estimatedMinutes: null, permitRequired: null } })
  })
  it('edits job content in hours and keeps an unanswered question unanswered', async () => {
    const fetch = open(`/app/job-pool/${techVessel}`, { 'pms/jobs': pool(), [`maintenance-plan/${techVessel}`]: plans, [`equipment-hierarchy/${techVessel}`]: equipment }), user = userEvent.setup()
    await user.click(await screen.findByRole('button', { name: 'FICTIONAL-J1' })); expect(await screen.findByText(/Missing before publication/)).toHaveTextContent('Job type')
    expect(screen.queryByRole('button', { name: 'Publish' })).toBeNull()
    await user.click(screen.getByRole('button', { name: 'Edit' })); expect(location.search).toBe(`?id=${job}&mode=edit`)
    await user.selectOptions(await screen.findByLabelText('Job type'), 'Repair'); await user.type(screen.getByLabelText('Estimated duration (hours)'), '1.5'); await user.selectOptions(screen.getByLabelText('Permit required'), 'Yes')
    await user.click(screen.getByRole('button', { name: 'Save draft' }))
    const body = JSON.parse(String(fetch.mock.calls.find(([, init]) => init?.method === 'POST')![1]!.body))
    expect(body).toMatchObject({ id: job, expectedVersion: 1, code: null, title: null, details: { jobType: 'REPAIR', estimatedMinutes: 90, permitRequired: true, riskAssessmentRequired: null } })
  })
  it('lets a person with the right publish a complete job only with a reason', async () => {
    const fetch = open(`/app/job-pool/${techVessel}`, { 'pms/jobs': pool({ canDecide: true, missing: [] }, { canWrite: false }), [`maintenance-plan/${techVessel}`]: plans, [`equipment-hierarchy/${techVessel}`]: equipment }), user = userEvent.setup()
    await gridRow('FICTIONAL-J1'); expect(await rowCommands(document, 'FICTIONAL-J1')).toEqual(['View', 'Retire']); await user.click(screen.getByRole('button', { name: 'FICTIONAL-J1' }))
    const publish = await screen.findByRole('button', { name: 'Publish' }); expect(publish).toBeDisabled()
    await user.type(within(screen.getByRole('form', { name: 'Decision on this job' })).getByRole('textbox'), 'Synthetic check'); await user.click(publish)
    const call = fetch.mock.calls.find(([, init]) => init?.method === 'POST')!
    expect(screen.queryByRole('button', { name: 'Edit' })).toBeNull(); expect(String(call[0])).toContain(`pms/jobs/${job}/decision`); expect(JSON.parse(String(call[1]!.body))).toEqual({ expectedVersion: 1, action: 'PUBLISH', reason: 'Synthetic check' })
  })
  it('offers no history of a job without the right to read it', async () => {
    open(`/app/job-pool/${techVessel}`, { 'pms/jobs': pool({}, { canReadHistory: false }), [`maintenance-plan/${techVessel}`]: plans, [`equipment-hierarchy/${techVessel}`]: equipment })
    await userEvent.setup().click(await screen.findByRole('button', { name: 'FICTIONAL-J1' })); expect(screen.queryByRole('button', { name: 'History of the job' })).not.toBeInTheDocument()
  })

  it('filters maintenance history by the recorded finish and never claims that a defect is not repeated', async () => {
    open(`/app/maintenance-history/${techVessel}`, { 'pms/maintenance-history': history() })
    await screen.findByText('FICTIONAL-WO-1'); await showAllColumns()
    const row = screen.getByText('FICTIONAL-WO-1').closest('tr')!
    expect(row).toHaveTextContent('FICTIONAL gasket'); expect(row).toHaveTextContent('Unknown')
    fireEvent.change(screen.getByLabelText('From'), { target: { value: '2026-11-11' } })
    expect(screen.queryByText('FICTIONAL-WO-1')).toBeNull()
  })
  it('opens the exact work order from the history of one vessel and of every vessel', async () => {
    open(`/app/maintenance-history/${techVessel}`, { 'pms/maintenance-history': history() })
    const row = await gridRow('FICTIONAL-WO-1'); expect(await rowCommands(document, 'FICTIONAL-WO-1')).toEqual(['View']); fireEvent.doubleClick(row)
    expect(location.pathname + location.search).toBe(`/app/work-order-center/${techVessel}?id=${order}`)
  })
  it('opens a measurement point with its readings and records a new one only at its own address', async () => {
    const reading = { id: order, pointId: point, value: '1200', unit: 'HOUR', measuredAt: at, recordedAt: at, sourceType: 'MANUAL', sourceReference: null, delta: null, provenance: 'UserDeclaredUnverified' }
    open(`/app/running-hours-meter/${techVessel}`, { [`equipment-hierarchy/${techVessel}/measurement-points`]: { ...points, canWrite: true }, [`equipment-hierarchy/${techVessel}`]: equipment, [`equipment-hierarchy/${techVessel}/measurement-points/${point}/readings`]: { items: [reading] } })
    await rowAction(await gridRow('FICTIONAL-RH'), 'View'); expect(location.search).toBe(`?id=${point}`)
    expect(await screen.findByRole('heading', { name: /^FICTIONAL-RH/, level: 2 })).toBeVisible(); expect(screen.queryByRole('button', { name: 'Edit' })).toBeNull()
  })
  it('shows an over-limit history as unknown instead of an empty list', async () => {
    open(`/app/maintenance-history/${techVessel}`, { 'pms/maintenance-history': history({ state: 'UNKNOWN', reason: 'HISTORY_PROJECTION_UNAVAILABLE', items: [] }) })
    // QA-017: the reason reads as words; the code stays on the label (title/data-code) for support.
    const status = await waitFor(() => { const s = document.querySelector<HTMLElement>('[role="status"][data-state="UNKNOWN"] [data-code="HISTORY_PROJECTION_UNAVAILABLE"]'); if (!s) throw new Error('no unknown status'); return s })
    expect(status).toHaveTextContent(/history projection unavailable/i); expect(screen.queryByText('No records.')).toBeNull()
  })
  it('opens the equipment card for one equipment and shows its recorded facts', async () => {
    open(`/app/equipment-component-profile/${techVessel}?id=${asset}`, { [`equipment-hierarchy/${techVessel}`]: equipment, [`maintenance-plan/${techVessel}`]: plans, [`equipment-hierarchy/${techVessel}/measurement-points`]: points })
    const card = await screen.findByRole('region', { name: 'FICTIONAL-P1 · Pump' })
    expect(card).toHaveTextContent('Engine room'); expect(card).toHaveTextContent('Unknown')
    expect(within(card).getByText('Maintenance strategy')).toBeInTheDocument(); expect(card).toHaveTextContent('full redundancy removes no blocker')
  })
  it('finds equipment only by its exact code, opens no link and says what a code does not prove', async () => {
    const fetch = open(`/app/qr-asset-scan/${techVessel}`, { [`equipment-hierarchy/${techVessel}`]: equipment, [`equipment-hierarchy/${techVessel}/measurement-points`]: points }), user = userEvent.setup()
    const code = await screen.findByLabelText('Equipment code'), before = fetch.mock.calls.length
    for (const wrong of ['https://synthetic.invalid/FICTIONAL-P1', 'FICTIONAL', 'fictional-p1']) {
      await user.clear(code); await user.type(code, wrong); await user.click(screen.getByRole('button', { name: 'Find' }))
      expect(document.querySelector('[data-state="not-found"]')).toHaveTextContent(wrong); expect(screen.queryByRole('region', { name: 'FICTIONAL-P1 · Pump' })).toBeNull()
    }
    expect(fetch.mock.calls.length).toBe(before)
    await user.clear(code); await user.type(code, ' FICTIONAL-P1 '); await user.click(screen.getByRole('button', { name: 'Find' }))
    const found = screen.getByRole('region', { name: 'FICTIONAL-P1 · Pump' })
    expect(found).toHaveTextContent('This does not prove that you stand at this equipment'); expect(found).toHaveTextContent('Engine room')
    expect(screen.getByText(/Identity of the physical equipment:/)).toHaveTextContent('Unknown')
    await user.click(screen.getByRole('button', { name: 'Open equipment card' })); expect(location.pathname + location.search).toBe(`/app/equipment-component-profile/${techVessel}?id=${asset}`)
  })
  it('asks for the camera only after a click and stops it when a code is read', async () => {
    const stop = vi.fn(), getUserMedia = vi.fn(async () => ({ getTracks: () => [{ stop }] }) as unknown as MediaStream)
    vi.stubGlobal('BarcodeDetector', class { detect = async () => [{ rawValue: 'FICTIONAL-P1' }] }); Object.defineProperty(navigator, 'mediaDevices', { value: { getUserMedia }, configurable: true })
    vi.spyOn(HTMLMediaElement.prototype, 'play').mockResolvedValue(undefined)
    try {
      open(`/app/qr-asset-scan/${techVessel}`, { [`equipment-hierarchy/${techVessel}`]: equipment })
      const scan = await screen.findByRole('button', { name: 'Scan with camera' }); expect(getUserMedia).not.toHaveBeenCalled()
      await userEvent.setup().click(scan)
      expect(await screen.findByRole('region', { name: 'FICTIONAL-P1 · Pump' })).toBeVisible()
      expect(getUserMedia).toHaveBeenCalledTimes(1); expect(getUserMedia).toHaveBeenCalledWith({ video: { facingMode: 'environment' }, audio: false }); expect(stop).toHaveBeenCalledTimes(1); expect(document.querySelector('video')).toBeNull()
    } finally { Reflect.deleteProperty(navigator, 'mediaDevices') }
  })
  it('says that the camera could not be used when the permission is refused', async () => {
    vi.stubGlobal('BarcodeDetector', class { detect = async () => [] }); Object.defineProperty(navigator, 'mediaDevices', { value: { getUserMedia: async () => { throw new Error('NotAllowedError') } }, configurable: true })
    try {
      open(`/app/qr-asset-scan/${techVessel}`, { [`equipment-hierarchy/${techVessel}`]: equipment })
      await userEvent.setup().click(await screen.findByRole('button', { name: 'Scan with camera' }))
      expect(await screen.findByText(/The camera could not be used/)).toBeVisible(); expect(document.querySelector('[data-equipment]')).toBeNull()
    } finally { Reflect.deleteProperty(navigator, 'mediaDevices') }
  })
  it('types the code when the browser cannot read codes', async () => {
    open(`/app/qr-asset-scan/${techVessel}`, { [`equipment-hierarchy/${techVessel}`]: equipment })
    expect(await screen.findByText(/cannot read codes with the camera/)).toBeVisible(); expect(screen.queryByRole('button', { name: 'Scan with camera' })).toBeNull()
  })
  it.each([['running-hours-meter', 'FICTIONAL-RH', 'FICTIONAL-TEMP'], ['condition-monitoring', 'FICTIONAL-TEMP', 'FICTIONAL-RH']])('%s shows only its own measurement kinds', async (key, shown, hidden) => {
    open(`/app/${key}/${techVessel}`, { [`equipment-hierarchy/${techVessel}/measurement-points`]: points, [`equipment-hierarchy/${techVessel}`]: equipment })
    const table = await screen.findByRole('table'); await showAllColumns()
    expect(table).toHaveTextContent(shown); expect(table).not.toHaveTextContent(hidden); expect(table).toHaveTextContent('Unconfigured')
    if (key === 'condition-monitoring') { expect(table).toHaveTextContent('Not enough validated readings'); expect(table).not.toHaveTextContent('Normal') }
  })
  it('shows an uncounted spare as unknown stock in both views of the one register', async () => {
    open(`/app/inventory-stock/${techVessel}`, { 'critical-spares': spares })
    await gridRow('FICTIONAL-SP'); await showAllColumns()
    const row = await gridRow('FICTIONAL-SP')
    expect(row).toHaveTextContent('Stock unknown'); expect(row).toHaveTextContent('not configured / not configured'); expect(row).toHaveTextContent('Not recorded')
    expect(screen.getByText(/Reserved/)).toHaveTextContent('Unknown')
  })
  it('never derives an ERP order status from an approved requisition', async () => {
    open(`/app/supplier-order-tracking/${techVessel}`, { 'technical-requisitions': requisitions })
    await gridRow('FICTIONAL-SP'); await showAllColumns()
    const row = await gridRow('FICTIONAL-SP')
    expect(row).toHaveTextContent('Approved for ERP export'); expect(row.querySelector('[data-state="UNKNOWN"]')).toHaveTextContent('Unknown')
    expect(screen.getByText(/Order number:/)).toHaveTextContent('Unknown')
  })
  it('calculates reliability only for a chosen period and keeps insufficient data unknown', async () => {
    const fetch = open(`/app/reliability-analytics/${techVessel}`, { 'pms/reliability': reliability() })
    const calculate = await screen.findByRole('button', { name: 'Calculate' })
    expect(fetch.mock.calls.some(([url]) => String(url).includes('pms/reliability'))).toBe(false)
    await userEvent.setup().click(calculate)
    const table = await screen.findByRole('table'); await showAllColumns()
    expect(within(table).getAllByText('Unknown').length).toBeGreaterThanOrEqual(8); expect(table).toHaveTextContent('Running-hours readings are not validated')
    expect(screen.getByText(/without a linked defect, not counted: 2/)).toBeInTheDocument()
  })
})

describe('all vessels (OP-02)', () => {
  it('opens the job pool on every vessel with a vessel column; a row opens that job on its vessel', async () => {
    open('/app/job-pool', { 'pms/jobs': pool({}, { vesselId: null }) })
    const grid = await screen.findByRole('table')
    expect(within(grid).getByText('FICTIONAL-V1 · Synthetic Tug')).toBeInTheDocument()
    await userEvent.setup().dblClick(within(grid).getByText('FICTIONAL-J1'))
    await waitFor(() => expect(window.location.pathname + window.location.search).toBe(`/app/job-pool/${techVessel}?id=${job}&list=all`))
  })
  it('shows the all-vessel maintenance history and never claims a repeated defect is ruled out', async () => {
    open('/app/maintenance-history', { 'pms/maintenance-history': history({ vesselId: null }) })
    const grid = await screen.findByRole('table'); await gridRow('FICTIONAL-WO-1'); await showAllColumns()
    expect(within(grid).getByText('FICTIONAL-V1 · Synthetic Tug')).toBeInTheDocument()
    expect(within(grid).getAllByText('Unknown').length).toBeGreaterThan(0)
  })
  const fleet = [{ id: techVessel, code: 'FICTIONAL-V1', name: 'Synthetic Tug', kind: 'Tug', status: 'Active', canWrite: true }], scope = { vesselId: techVessel, vesselCode: 'FICTIONAL-V1', vesselName: 'Synthetic Tug' }
  const many = (items: unknown[]) => ({ items, truncated: false, canWrite: true, fleet, coverage: [] })
  const equipmentRow = { id: asset, ...scope, version: 3, code: 'FICTIONAL-P1', name: 'Pump', level: 'Equipment', systemFamily: null, equipmentType: null, criticality: 'UNKNOWN', maker: null, model: null, serialNumber: null, status: 'Draft', canEdit: true, waiting: false }
  const pointRow = (kind: string, code: string) => ({ id: point, ...scope, assetCode: 'FICTIONAL-P1', assetName: 'Pump', parentCode: null, point: measurement(point, code, kind, kind === 'RUNNING_HOURS' ? 'HOUR' : 'CEL') })
  it('lists the equipment of every vessel; a row opens that equipment and its form, never only the vessel', async () => {
    open('/app/equipment-hierarchy', { 'pms/equipment/fleet': many([equipmentRow, { ...equipmentRow, id: order, code: 'FICTIONAL-P2', canEdit: false, criticality: 'CRITICAL', waiting: true }]) })
    expect(await rowActions(await gridRow('FICTIONAL-P2'))).toEqual(['View']); await showAllColumns()
    // NP-01 QA4: a criticality that waits for a second person is shown with the badge, the one in force first.
    expect(await gridRow('FICTIONAL-P2')).toHaveTextContent(/Waits for a second person/); expect(await gridRow('FICTIONAL-P1')).not.toHaveTextContent(/Waits for a second person/)
    const row = await gridRow('FICTIONAL-P1'); expect(row).toHaveTextContent('FICTIONAL-V1 · Synthetic Tug'); expect(await rowActions(row)).toEqual(['View', 'Edit'])
    await rowAction(row, 'Edit'); await waitFor(() => expect(location.pathname + location.search).toBe(`/app/equipment-hierarchy/${techVessel}?id=${asset}&mode=edit&list=all`))
  })
  it.each([['running-hours-meter', 'pms/running-hours/fleet', 'RUNNING_HOURS', 'FICTIONAL-RH'], ['condition-monitoring', 'pms/condition-points/fleet', 'TEMPERATURE', 'FICTIONAL-TEMP']])('%s lists the points of every vessel without an edit or a delete of a reading', async (key, path, kind, code) => {
    open(`/app/${key}`, { [path]: many([pointRow(kind, code)]) })
    const row = await gridRow(code); expect(row).toHaveTextContent('Unconfigured'); expect(await rowActions(row)).toEqual(['View'])
    await rowAction(row, 'View'); await waitFor(() => expect(location.pathname + location.search).toBe(`/app/${key}/${techVessel}?id=${point}&list=all`))
  })
  it('lists the plans of every vessel and keeps a plan without a full context under review', async () => {
    open('/app/maintenance-plan', { 'pms/maintenance-plans/fleet': many([{ id: plan, ...scope, version: 2, assetId: asset, assetCode: 'FICTIONAL-P1', assetName: 'Pump', jobCode: 'FICTIONAL-J1', jobTitle: 'Overhaul', planType: null, triggerType: 'Calendar', dueState: 'ReviewRequired', dueReason: 'IncompletePlanContext',
      nextDueDate: null, nextDueMeter: null, postponement: null, assetCriticality: 'UNKNOWN', canEdit: true, savedAt: at, waiting: true }]) })
    expect(document.querySelector('[data-state="due-limited"]')).toBeNull()
    // NP-01 QA5: a plan whose due waits for a second person shows the badge, like the equipment list.
    const row = await gridRow('FICTIONAL-J1'); expect(row).toHaveTextContent(/review/i); expect(row).toHaveTextContent(/Waits for a second person/); expect(await rowActions(row)).toEqual(['View', 'Edit'])
    await rowAction(row, 'View'); await waitFor(() => expect(location.pathname + location.search).toBe(`/app/maintenance-plan/${techVessel}?id=${plan}&list=all`))
  })
  it('says plainly that due plans may be missing when not every plan could be calculated', async () => {
    open('/app/maintenance-plan', { 'pms/maintenance-plans/fleet': { ...many([]), truncated: true, coverage: ['DueSelectionLimited'] } })
    expect(await screen.findByText(/Due plans may be missing here; choose a vessel/)).toBeVisible()
  })
  it('refuses an all-vessel row of a vessel the page does not name', async () => {
    open('/app/job-pool', { 'pms/jobs': pool({}, { vesselId: null, vessels: [] }) })
    expect((await screen.findAllByRole('alert')).length).toBeGreaterThan(0)
    expect(screen.queryByRole('table')).toBeNull()
  })
})
