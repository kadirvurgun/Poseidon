import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { AnalyticsReportsWorkspace, dashboardKeys, dashboardRows, rowHref } from './AnalyticsReportsWorkspace'
import { decodeExecutiveDashboard, decodeReportLibrary, decodeReportResult, defaultPeriod, readReportRoute, reportHref } from './analytics-api'
import { ExecutiveDashboardWorkspace, indicatorHref, readDashboardRoute } from './ExecutiveDashboardWorkspace'
import { MetricCatalogWorkspace } from './MetricCatalogWorkspace'

// SCREENS-REPORTS UI. Synthetic values only. AUTHORED; execution DEFERRED.
const ship = '11111111-1111-4111-8111-111111111111', tug = '22222222-2222-4222-8222-222222222222', source = '33333333-3333-4333-8333-333333333333'
const at = '2026-12-04T08:00:00Z'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const vessels = [{ id: ship, code: 'FIC-1', name: 'FICTIONAL ship', kind: 'Ship' }, { id: tug, code: 'FIC-2', name: 'FICTIONAL tug', kind: 'Tug' }]
const scope = (patch: Record<string, unknown> = {}) => ({ kind: 'TENANT_VISIBLE', vesselId: null, expectedSources: 2, readSources: 1, withheldSources: 0, unreadableSources: 0, notCollectedSources: 1, ...patch })
const metric = (metricId: string, patch: Record<string, unknown> = {}) => ({ metricId, definitionVersion: 1, ownerModule: 'FICTIONAL owner', state: 'VALUE', value: '3', unitCode: 'defect',
  quality: 'PARTIAL', asOf: at, sourceProjectionId: 'projection.fictional.v1', sourceWatermark: at, scope: scope(), unknownCount: 1, reasons: ['PARTIAL_SOURCE_COVERAGE', 'SOURCE_NOT_COLLECTED'],
  basis: 'DECLARED_UNVERIFIED', freshnessRule: 'LIVE_READ', source: '55.01', ...patch })
const value = (vesselId: string, patch: Record<string, unknown> = {}) => ({ vesselId, state: 'VALUE', value: '3', quality: 'COMPLETE', unknownCount: 0, reasons: [], ...patch })
const unknownMetric = { state: 'UNKNOWN', value: null, quality: 'UNKNOWN', sourceWatermark: null }
const missing = { state: 'UNKNOWN', value: null, quality: 'UNKNOWN', unknownCount: 1, reasons: ['SOURCE_NOT_COLLECTED'] }
const dashboard = () => ({ contractVersion: 'executive-dashboard.v1', asOf: at, vesselId: null, vessels, indicators: [
  { metric: metric('technical.defects.open'), byVessel: [value(ship), value(tug, missing)] },
  { metric: metric('tug.jobs.open', { ...unknownMetric, scope: scope({ expectedSources: 1, readSources: 0 }), reasons: ['SOURCE_NOT_COLLECTED'] }), byVessel: [value(tug, missing)] }] })
const reports = () => ({ contractVersion: 'standard-reports.v1', canExport: true, vessels, items: [
  { id: 'STD-02', datasetState: 'ACTIVE', columns: ['vesselCode', 'expiryDate', 'dateState'], filters: ['vesselId', 'from', 'to'], periodField: 'expiryDate', defaultPeriodDays: 30, ownerModule: 'FICTIONAL owner', source: '55.01' },
  { id: 'STD-04', datasetState: 'DATASET_NOT_ACTIVE', columns: [], filters: [], periodField: null, defaultPeriodDays: null, ownerModule: '55.01', source: '55.01' }] })
const report = (patch: Record<string, unknown> = {}) => ({ contractVersion: 'standard-reports.v1', reportId: 'STD-02', asOf: at, vesselId: null, from: null, to: null,
  columns: ['vesselCode', 'expiryDate', 'dateState'], rows: [{ vesselId: ship, sourceId: source, cells: ['FIC-1', null, 'REVIEW_REQUIRED'], withheld: [] }], total: 1, offset: 0, limit: 50, hasMore: false,
  coverage: { vessels: 2, read: 1, notCollected: 1, unreadable: 0, partial: false }, basis: 'DECLARED_UNVERIFIED', ...patch })
const empty = { vessel: '', from: '', to: '', offset: 0 }
const fetcher = vi.fn()
let replies: Record<string, () => Response> = {}

beforeEach(async () => {
  await changeAppLanguage('en', false)
  replies = { 'executive-dashboard': () => json(dashboard()), 'standard-reports': () => json(reports()), 'standard-reports/STD-02': () => json(report()) }
  fetcher.mockReset()
  fetcher.mockImplementation(async (input: string) => {
    const path = String(input).split('?')[0]
    if (path.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId: ship, tenantId: tug, csrfToken: 'synthetic-only' })
    if (path.endsWith('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    const key = Object.keys(replies).find(k => path.endsWith('/' + k))
    return key ? replies[key]() : json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })

it('decoders fail closed on a false zero, a foreign vessel, a filled inactive report or a withheld value', () => {
  expect(decodeExecutiveDashboard(dashboard()).indicators).toHaveLength(2)
  const zero = dashboard(); zero.indicators[1].byVessel = [value(tug, { ...missing, value: '0' })]
  expect(() => decodeExecutiveDashboard(zero)).toThrow()
  const foreign = dashboard(); foreign.indicators[0].byVessel = [value(source)]
  expect(() => decodeExecutiveDashboard(foreign)).toThrow()
  expect(() => decodeExecutiveDashboard(dashboard(), ship)).toThrow()
  expect(decodeReportLibrary(reports()).items).toHaveLength(2)
  const filled = reports(); filled.items[1].columns = ['vesselCode']
  expect(() => decodeReportLibrary(filled)).toThrow()
  expect(decodeReportResult(report(), 'STD-02', empty).rows).toHaveLength(1)
  expect(() => decodeReportResult(report(), 'STD-02', { ...empty, vessel: ship })).toThrow()
  expect(() => decodeReportResult(report({ rows: [{ vesselId: ship, sourceId: source, cells: ['FIC-1', '2027-01-01', 'VALID'], withheld: ['expiryDate'] }] }), 'STD-02', empty)).toThrow()
  expect(() => decodeReportResult(report({ coverage: { vessels: 3, read: 1, notCollected: 1, unreadable: 0, partial: false } }), 'STD-02', empty)).toThrow()
})

it('reads closed routes and builds source links', () => {
  expect(readDashboardRoute(`/app/executive-dashboard?vessel=${ship}`)).toEqual({ vessel: ship, invalid: false })
  expect(readDashboardRoute('/app/executive-dashboard?tenant=x').invalid).toBe(true)
  expect(readReportRoute('/app/analytics-reports/std-02?from=2026-02-01&to=2026-01-01').invalid).toBe(true)
  expect(readReportRoute('/app/analytics-reports/std-11').invalid).toBe(true)
  expect(readReportRoute(reportHref('STD-02', { vessel: ship, from: '2026-01-01', offset: 50 }))).toEqual({ id: 'STD-02', view: 'library', invalid: false, filter: { vessel: ship, from: '2026-01-01', to: '', offset: 50 } })
  expect(defaultPeriod(decodeReportLibrary(reports()).items[0], new Date('2026-12-04T23:00:00Z'))).toEqual({ from: '2026-12-04', to: '2027-01-03' })
  expect(indicatorHref('tug.jobs.open', tug)).toBe(`/app/tug-job-board?vessel=${tug}`)
  expect(rowHref('STD-05', { vesselId: ship, sourceId: source, cells: [], withheld: [] })).toBe(`/app/safety-events?vessel=${ship}&event=${source}`)
  // NP-10: an office training item or a management review has no vessel and no page to open.
  expect(rowHref('STD-07', { vesselId: null, sourceId: source, cells: [], withheld: [] })).toBeNull()
})

it('dashboard shows a partial count as a lower bound and missing data as unknown without a bar', async () => {
  history.replaceState(null, '', '/app/executive-dashboard')
  render(<ExecutiveDashboardWorkspace/>)
  const breakdown = await screen.findByTestId('dashboard-breakdown')
  const tiles = document.querySelectorAll('.analytics-tile')
  expect(tiles[0]).toHaveTextContent('At least 3')
  expect(tiles[1].querySelector('.analytics-value')).toHaveTextContent('No data (no record in this module)') // U-18: no record in the module is not "unknown"
  const [known, unknown] = within(breakdown).getAllByRole('listitem')
  expect(known.querySelector('.analytics-track > span')).not.toBeNull()
  expect(unknown).toHaveTextContent('No data (no record in this module)'); expect(unknown.querySelector('.analytics-track > span')).toBeNull()
  // UI-ALIGN-20261223: coverage and the card action sit together in the card foot; the action is a button, not an inline link.
  const action = within(tiles[1] as HTMLElement).getByRole('button', { name: 'Show by vessel' })
  expect(action.closest('.analytics-tile-foot')).not.toBeNull()
  expect(action).toHaveAttribute('data-variant', 'outline')
  await userEvent.click(action)
  expect(within(screen.getByTestId('dashboard-breakdown')).getAllByRole('listitem')).toHaveLength(1)
  // Tug jobs do not apply to the ship: neither zero nor unknown.
  expect(within(screen.getByRole('table')).getByRole('row', { name: /FIC-1/ })).toHaveTextContent('Not in scope')
})

it('dashboard keeps access denial separate from an error and from an empty result', async () => {
  replies['executive-dashboard'] = () => json({ code: 'permission_denied' }, 403)
  history.replaceState(null, '', '/app/executive-dashboard')
  render(<ExecutiveDashboardWorkspace/>)
  expect(await screen.findByText('You do not have permission for this data.')).toBeInTheDocument()
  expect(document.querySelector('.analytics-tile')).toBeNull()
})

it('library offers only active reports and never presents an inactive one as empty', async () => {
  history.replaceState(null, '', '/app/analytics-reports')
  render(<AnalyticsReportsWorkspace/>)
  const library = await screen.findByTestId('report-library')
  const inactive = within(library).getByRole('row', { name: /STD-04/ })
  expect(inactive).toHaveTextContent('Dataset not active')
  // Selecting the inactive report keeps "Open report" disabled with the reason.
  await userEvent.click(inactive)
  const open = within(library).getByRole('button', { name: /^Open report/ })
  expect(open).toBeDisabled()
  expect(open).toHaveAttribute('title', 'A report whose dataset is not active cannot be opened.')
  await userEvent.dblClick(inactive)
  expect(window.location.pathname).toBe('/app/analytics-reports')
  // Double-clicking the active report opens it with its default period.
  await userEvent.dblClick(within(library).getByRole('row', { name: /STD-02/ }))
  await waitFor(() => expect(window.location.pathname).toBe('/app/analytics-reports/std-02'))
  expect(window.location.search).toMatch(/^\?from=\d{4}-\d{2}-\d{2}&to=/)
})

it('report table shows unknown cells and coverage, applies filters to the URL and exports with the same filters', async () => {
  history.replaceState(null, '', '/app/analytics-reports/std-02')
  render(<AnalyticsReportsWorkspace/>)
  const table = await screen.findByTestId('report-table')
  expect(within(table).getByText('Unknown')).toBeInTheDocument(); expect(within(table).getByText('Review required')).toBeInTheDocument()
  expect(screen.getByTestId('report-coverage')).toHaveTextContent('1 of 2 vessels have no record')
  replies['standard-reports/STD-02/export'] = () => json({ code: 'report_row_limit_exceeded' }, 422)
  await userEvent.click(screen.getByRole('button', { name: 'Download CSV' }))
  expect(await screen.findByText(/no partial file is created/)).toBeInTheDocument()
  replies['standard-reports/STD-02'] = () => json(report({ vesselId: ship, rows: [], total: 0, coverage: { vessels: 1, read: 1, notCollected: 0, unreadable: 0, partial: false } }))
  await userEvent.selectOptions(document.getElementById('report-vessel')!, ship)
  await userEvent.click(screen.getByRole('button', { name: 'Apply' }))
  await waitFor(() => expect(window.location.search).toBe(`?vessel=${ship}`))
  expect(await screen.findByText(/does not prove that there is nothing to do/)).toBeInTheDocument()
  expect(fetcher.mock.calls.some(([url]) => String(url).endsWith(`STD-02?vesselId=${ship}`))).toBe(true)
})

it('metric catalog shows definition and live computability; one failed metric stays unknown', async () => {
  const definition = (id: string, scopes: string[]) => ({ id, version: 1, ownerModule: 'FICTIONAL owner', label: 'FICTIONAL', unitCode: 'defect', sourceProjectionId: 'projection.fictional.v1', aggregation: 'COUNT',
    minCohort: 1, freshnessRule: 'LIVE_READ', requiredPermissions: ['directory.read'], allowedActions: ['view'], scopes, basis: 'DECLARED_UNVERIFIED', source: '55.01' })
  replies['metrics/definitions'] = () => json({ contractVersion: 'metrics.v1', items: [definition('technical.defects.open', ['TENANT_VISIBLE', 'VESSEL']), definition('pilot.sync.conflicts', ['PILOT_WINDOW'])] })
  replies['metrics/scalar'] = () => json({ code: 'unavailable' }, 503)
  history.replaceState(null, '', '/app/metric-catalog')
  render(<MetricCatalogWorkspace/>)
  expect(await screen.findByText('The status could not be read')).toBeInTheDocument()
  expect(screen.getByText('Defects not closed')).toBeInTheDocument()
  expect(screen.getByText(/Calculated only for a pilot period/)).toBeInTheDocument()
  expect(fetcher.mock.calls.filter(([url]) => String(url).includes('metrics/scalar'))).toHaveLength(1)
  // PO navigation finding 2: owner unit and record type in the user's language; key and locators only under technical details.
  // DEF-GRID-20261215: a grid row per definition; the row opens the read-only view, and nothing can be created, changed or deleted.
  const row = document.querySelector('tr[data-row-key="technical.defects.open"]') as HTMLElement
  expect(within(row).getByText('Technical management')).toBeVisible()
  expect(screen.queryByRole('button', { name: 'New' })).toBeNull()
  await userEvent.click(within(row).getByRole('button', { name: 'Defects not closed' }))
  const card = screen.getByTestId('metric-detail')
  expect(within(card).getByText('Technical management')).toBeVisible()
  expect(within(card).getByText('Defect records')).toBeVisible()
  expect(within(card).getByText(/technical\.defects\.open · v1/).closest('details')).not.toBeNull()
  expect(within(card).getByText('FICTIONAL owner').closest('details')).not.toBeNull()
})

// U-18: "no data" (no record in the module), "unknown" (a record that could not be read) and zero are three different answers,
// and a cell that shows only a number still has a name for a screen reader.
it('keeps no data, unknown and zero apart and names every matrix cell', async () => {
  const { metricText, analyticsCopy } = await import('./AnalyticsShell'), { Matrix } = await import('./ExecutiveDashboardWorkspace')
  const t = analyticsCopy.en
  expect(metricText(t, { state: 'UNKNOWN', value: null, quality: 'UNKNOWN', reasons: ['SOURCE_NOT_COLLECTED'] })).toBe('No data (no record in this module)')
  expect(metricText(t, { state: 'UNKNOWN', value: null, quality: 'UNKNOWN', reasons: ['SOURCE_NOT_COLLECTED', 'SOURCE_UNREADABLE'] })).toBe(t.unknown)
  expect(metricText(t, { state: 'UNKNOWN', value: null, quality: 'UNKNOWN', reasons: [] })).toBe(t.unknown)
  expect(metricText(t, { state: 'VALUE', value: '0', quality: 'COMPLETE', reasons: [] })).toBe('0')
  const vessel = '30000000-0000-4000-8000-000000000001'
  const metric = { metricId: 'technical.defects.open' } as never
  render(<Matrix t={t} onNavigate={() => {}} data={{ vessels: [{ id: vessel, code: 'DEMO-SHIP', name: 'Synthetic Ship A', kind: 'Ship' }],
    indicators: [{ metric, byVessel: [{ vesselId: vessel, state: 'VALUE', value: '0', quality: 'COMPLETE', unknownCount: 0, reasons: [] }] }] }}/>)
  const cell = screen.getByRole('button', { name: /^DEMO-SHIP · .+: 0$/ }); expect(cell).toHaveTextContent('0')
})

// DESIGN-D5-20261206 (Panolar.dc.html / Analiz.dc.html): the KPI tone says how complete a figure is, never whether it is good, and
// the by-vessel chart has a table view with the same values.
it('marks a partial figure with the warning tone, keeps no data apart from unknown and offers the chart as a table', async () => {
  history.replaceState(null, '', '/app/executive-dashboard')
  render(<ExecutiveDashboardWorkspace/>)
  const breakdown = await screen.findByTestId('dashboard-breakdown')
  const tiles = document.querySelectorAll('.analytics-tile')
  expect(tiles[0]).toHaveAttribute('data-tone', 'warning')
  expect(tiles[1]).toHaveAttribute('data-tone', 'none')
  expect(document.querySelector('.analytics-tile[data-tone="success"]')).toBeNull()
  await userEvent.click(within(breakdown).getByRole('radio', { name: 'Table' }))
  const table = within(breakdown).getByRole('table')
  expect(within(table).getByRole('row', { name: /FIC-1/ })).toHaveTextContent('3'); expect(within(table).getByRole('row', { name: /FIC-2/ })).toHaveTextContent('No data (no record in this module)')
})

it('RPT-01: the report library is a grid whose search and state filter stay in the address', async () => {
  history.replaceState(null, '', '/app/analytics-reports?f.state=Active')
  render(<AnalyticsReportsWorkspace/>)
  const library = await screen.findByTestId('report-library')
  expect(within(library).getByRole('row', { name: /STD-02/ })).toBeInTheDocument()
  expect(within(library).queryByRole('row', { name: /STD-04/ })).toBeNull()
  expect(within(library).getByRole('columnheader', { name: /Dataset/ })).toBeInTheDocument()
})

it('RPT-01: report routes accept grid state on the library only', () => {
  expect(readReportRoute('/app/analytics-reports?q=cert&sort=name&dir=desc&page=2&f.state=Active')).toMatchObject({ id: null, view: 'library', invalid: false })
  expect(readReportRoute('/app/analytics-reports?view=dashboards&f.kind=Role%20dashboard')).toMatchObject({ view: 'dashboards', invalid: false })
  expect(readReportRoute('/app/analytics-reports?view=other').invalid).toBe(true)
  expect(readReportRoute('/app/analytics-reports?vessel=' + ship).invalid).toBe(true)
  expect(readReportRoute('/app/analytics-reports?q=a&q=b').invalid).toBe(true)
  expect(readReportRoute('/app/analytics-reports/std-02?q=cert').invalid).toBe(true)
})

it('RPT-01: the dashboard catalog lists only dashboards the server navigation projected', async () => {
  fetcher.mockImplementation(async (input: string) => {
    const path = String(input).split('?')[0]
    if (path.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId: ship, tenantId: tug, csrfToken: 'synthetic-only' })
    if (path.endsWith('/workspace')) return json({ destinations: [{ key: 'executive-dashboard', href: '/app/executive-dashboard' }, { key: 'fleet-learning', href: '/app/fleet-learning' },
      { key: 'vessel-registry', href: '/app/vessel-registry' }], canSearch: false, canWriteRegulatory: false })
    if (path.endsWith('/standard-reports')) return json(reports())
    return json({}, 404)
  })
  history.replaceState(null, '', '/app/analytics-reports')
  render(<AnalyticsReportsWorkspace/>)
  await screen.findByTestId('report-library')
  await userEvent.click(screen.getByRole('radio', { name: 'Dashboards' }))
  const catalog = await screen.findByTestId('dashboard-catalog')
  expect(window.location.search).toBe('?view=dashboards')
  const rows = within(catalog).getAllByRole('row').slice(1)
  expect(rows).toHaveLength(2) // the vessel registry is a definition page, not a dashboard
  expect(catalog).toHaveTextContent('Role dashboard'); expect(catalog).toHaveTextContent('Analysis dashboard')
  expect(catalog).toHaveTextContent('Only dashboards you may open are listed.')
})

it('RPT-01: dashboard rows come from projected destinations only and keep their menu place', () => {
  const rows = dashboardRows([{ key: 'fleet-learning', href: '/app/fleet-learning' }, { key: 'reports', href: '/app/reports' }], 'en')
  expect(rows).toHaveLength(1)
  expect(rows[0]).toMatchObject({ key: 'fleet-learning', href: '/app/fleet-learning', kind: 'analysis' })
  expect(rows[0].place).toContain('Reports')
  expect(dashboardKeys).toContain('master-dashboard')
})

// UXF-09: the report page is the standard grid (sort and search of the page); an unknown cell keeps its state and the grid adds no export of its own.
it('shows the report rows in the grid with sort and search and keeps unknown cells unknown', async () => {
  replies['standard-reports/STD-02'] = () => json(report({ total: 2, rows: [{ vesselId: ship, sourceId: source, cells: ['FIC-2', null, 'REVIEW_REQUIRED'], withheld: [] },
    { vesselId: ship, sourceId: source, cells: ['FIC-1', null, 'REVIEW_REQUIRED'], withheld: [] }] }))
  history.replaceState(null, '', '/app/analytics-reports/std-02')
  render(<AnalyticsReportsWorkspace/>)
  const table = await screen.findByTestId('report-table')
  expect(table.querySelector('[data-slot=entity-grid]')).not.toBeNull()
  expect(table.querySelectorAll('[data-state=UNKNOWN]')).toHaveLength(2)
  expect(within(table).queryByRole('button', { name: 'Export' })).toBeNull()
  await userEvent.click(within(table).getAllByRole('button').find(b => b.classList.contains('entity-grid__sort'))!)
  expect([...table.querySelectorAll('tbody tr[data-row-key]')].map(r => r.querySelector('td')!.textContent)).toEqual(['FIC-1', 'FIC-2'])
  await userEvent.type(within(table).getByRole('searchbox'), 'FIC-2')
  expect(table.querySelectorAll('tbody tr[data-row-key]')).toHaveLength(1)
})
