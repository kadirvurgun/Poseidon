import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react'
import { BackLink } from '../components/BackLink'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { analyticsApi, defaultPeriod, readReportRoute, reportHref, type ReportFilter, type ReportLibrary, type ReportResult, type ReportRow, type StandardReport } from './analytics-api'
import { AnalyticsShell, fill, useAnalyticsLocation, word, type AnalyticsCopy } from './AnalyticsShell'
import { EnterpriseActions, EnterpriseField, EnterprisePagination, EnterpriseToolbar } from './EnterprisePatterns'
import { DateTimeText } from '../components/DateTimeText'
import { TechnicalDetails } from '../components/TechnicalDetails'
import { RunPanel, insightsCopy } from '../components/insights'
import { EntityGrid, SegmentedControl, defaultGridQuery, useGridQueryState, type GridColumn, type GridCommand, type GridQuery } from '../components/patterns'
import { useAppLanguage, type Locale as AppLocale } from '../i18n'
import { localizedText } from '../i18n/messages'
import { ApiError, request } from './api'
import { decodeEnterpriseNavigation, type EnterpriseDestination } from './enterprise-navigation'
import { screenLabel } from './EnterpriseChrome'
import { menuPlace, menuViews } from './menu-v2'
import { localizeCsvHeader } from '../lib/csv-header'
import { AboutNote } from '../components/patterns/AboutNote'

// SCREENS-REPORTS, 55.01 RPT 01 (library) and RPT 04 (parameters and table view) for the fixed standard reports.
type Dashboard = { key: string; href: string; name: string; place: string; kind: 'role' | 'analysis' }
type Loaded = { library: ReportLibrary; report?: StandardReport; result?: ReportResult; dashboards?: readonly EnterpriseDestination[] }
type Common = { library: ReportLibrary; report: StandardReport; filter: ReportFilter; t: AnalyticsCopy; onNavigate: (href: string) => void }
// NP-10: the code columns of the new standard datasets too; SHORE in the vessel column is an office item (STD-07).
const codeColumns = ['vesselKind', 'dateState', 'verification', 'actionKind', 'dueState', 'state', 'criticality', 'postponement', 'observation', 'jobType', 'downtimeType',
  'lossOfHire', 'closureState', 'kind', 'endorsementExpiry']
// NP-10: a row of no vessel (office training, management review) has no page to open.
export const rowHref = (id: string, row: ReportRow) => row.vesselId === null ? null : id === 'STD-02' ? `/app/certificate-command-center/${row.vesselId}` :
  id === 'STD-05' ? `/app/safety-events?vessel=${row.vesselId}&event=${row.sourceId}` : `/app/fleet/${row.vesselId}`
// RPT-01 (docs/analysis/product-ux-gap-20261211.md §2.1): dashboards are reached from the Reports area. The catalog lists the role
// views of Bugün and the fleet analysis dashboards; a row exists only when the server navigation projected that destination.
const analysisDashboards = ['executive-dashboard', 'fleet-dashboard', 'fleet-control-tower', 'safety-intelligence', 'safety-performance', 'fleet-risk-clusters',
  'fleet-learning', 'cyber-readiness-dashboard', 'crew-hr-dashboard', 'reliability-analytics', 'pms-command-center']
export const dashboardKeys: readonly string[] = Object.freeze([...new Set([...menuViews.filter(v => v.placement === 'role').map(v => v.key), ...analysisDashboards])])
export function dashboardRows(destinations: readonly EnterpriseDestination[], language: AppLocale): Dashboard[] {
  return destinations.flatMap(d => {
    const place = dashboardKeys.includes(d.key) ? menuPlace(d.key) : null
    if (!place) return []
    const where = [place.section.label, place.page.label].map(label => localizedText(language, label)).join(' › ')
    return [{ key: d.key, href: d.href, name: screenLabel(d.key, language) ?? d.key, place: where, kind: place.view.placement === 'role' ? 'role' as const : 'analysis' as const }]
  })
}

export function AnalyticsReportsWorkspace() {
  const [href, navigate] = useAnalyticsLocation('/app/analytics-reports')
  const { id, view, filter, invalid } = readReportRoute(href), { vessel, from, to, offset } = filter
  const load = useCallback(async (signal: AbortSignal): Promise<Loaded> => {
    const library = await analyticsApi.library(signal)
    if (!id) return view === 'dashboards' ? { library, dashboards: decodeEnterpriseNavigation(await request<unknown>('workspace', signal)).destinations } : { library }
    const report = library.items.find(r => r.id === id)
    // The library omits reports whose dataset the actor may not read.
    if (!report) throw new ApiError(403, 'permission_denied')
    return report.datasetState === 'ACTIVE' ? { library, report, result: await analyticsApi.run(id, { vessel, from, to, offset }, signal) } : { library, report }
  }, [id, view, vessel, from, to, offset])
  return <AnalyticsShell titleKey="pairs.m_7e51a0c3d9b84f11" description={t => t.reportsDescription} invalid={invalid} load={load} vessel={vessel || null} onNavigate={navigate}>
    {({ library, report, result, dashboards }, t) => !report ? <>
      <SegmentedControl label={t.viewsLabel} value={view} onChange={next => navigate(next === 'dashboards' ? '/app/analytics-reports?view=dashboards' : '/app/analytics-reports')}
        options={[{ value: 'library', label: t.tabStandard }, { value: 'dashboards', label: t.tabDashboards }]}/>
      {view === 'dashboards' ? <Dashboards key="dashboards" destinations={dashboards ?? []} t={t} onNavigate={navigate}/> : <Library key="library" items={library.items} t={t} onNavigate={navigate}/>}
    </> : <>
      <BackLink href="/app/analytics-reports" go={navigate}/>
      <h2>{report.id} · {word(t, 'report_', report.id)}</h2>
      <TechnicalDetails><dl className="technical-facts"><div><dt>{t.owner}</dt><dd>{report.datasetState === 'ACTIVE' ? report.ownerModule : t.unknown}</dd></div>
        <div><dt>{t.source}</dt><dd><code>{report.source}</code></dd></div></dl></TechnicalDetails>
      {result ? <ReportTable key={href} library={library} report={report} result={result} filter={filter} t={t} onNavigate={navigate}/>
        : <p className="technical-banner" role="status">{t.datasetNotActiveNote}</p>}
    </>}
  </AnalyticsShell>
}

// RPT-01: the library is a grid (search, sort, column filters, CSV of the list). An inactive report keeps its row and says why it
// cannot be opened; it is never shown as an empty result.
function Library({ items, t, onNavigate }: { items: StandardReport[]; t: AnalyticsCopy; onNavigate: (href: string) => void }) {
  const [language] = useAppLanguage()
  const [query, setQuery] = useGridQueryState({ initial: { sort: 'code' } })
  const active = (r: StandardReport) => r.datasetState === 'ACTIVE'
  const open = (r: StandardReport) => { if (active(r)) onNavigate(reportHref(r.id, defaultPeriod(r))) }
  const columns: GridColumn<StandardReport>[] = [
    { key: 'code', header: t.reportCode, value: r => r.id, sortable: true },
    { key: 'name', header: t.reportName, value: r => word(t, 'report_', r.id), sortable: true, filter: { kind: 'text' } },
    // PO6-C: the owner and the source are document locators ("55.01/paragraph:1184", "59.01 directory and regulatory profile"); they are
    // support detail and stand under "Technical details" on the report page, not as list columns.
    { key: 'state', header: t.reportState, value: r => active(r) ? t.datasetActive : t.datasetNotActive, sortable: true,
      filter: { kind: 'select', options: [{ value: t.datasetActive, label: t.datasetActive }, { value: t.datasetNotActive, label: t.datasetNotActive }] },
      cell: r => active(r) ? <Badge tone="info">{t.datasetActive}</Badge> : <Badge tone="warning">{t.datasetNotActive}</Badge> },
  ]
  const commands: GridCommand<StandardReport>[] = [{ key: 'open', kind: 'view', label: t.openReport,
    disabledReason: rows => rows.some(r => !active(r)) ? t.reportNotActiveReason : null, run: rows => open(rows[0]) }]
  return <div data-testid="report-library"><EntityGrid id="report-library" label={t.tabStandard} columns={columns} rows={items} rowKey={r => r.id}
    rowLabel={r => `${r.id} · ${word(t, 'report_', r.id)}`} query={query} onQueryChange={setQuery} commands={commands} onOpen={open}
    emptyText={t.noReports} exportName="poseidon-report-library" language={language}/></div>
}

function Dashboards({ destinations, t, onNavigate }: { destinations: readonly EnterpriseDestination[]; t: AnalyticsCopy; onNavigate: (href: string) => void }) {
  const [language] = useAppLanguage()
  const [query, setQuery] = useGridQueryState({ initial: { sort: 'name' } })
  const rows = dashboardRows(destinations, language)
  const kindText = (d: Dashboard) => d.kind === 'role' ? t.kindRole : t.kindAnalysis
  const columns: GridColumn<Dashboard>[] = [
    { key: 'name', header: t.dashboardName, value: d => d.name, sortable: true, filter: { kind: 'text' } },
    { key: 'place', header: t.dashboardPlace, value: d => d.place, sortable: true, filter: { kind: 'text' } },
    { key: 'kind', header: t.dashboardKind, value: kindText, sortable: true,
      filter: { kind: 'select', options: [{ value: t.kindRole, label: t.kindRole }, { value: t.kindAnalysis, label: t.kindAnalysis }] } },
  ]
  return <div data-testid="dashboard-catalog"><AboutNote><p>{t.dashboardsNote}</p></AboutNote>
    <EntityGrid id="dashboard-catalog" label={t.tabDashboards} columns={columns} rows={rows} rowKey={d => d.key} rowLabel={d => d.name} query={query} onQueryChange={setQuery}
      commands={[{ key: 'open', kind: 'view', label: t.openDashboard, run: rows => onNavigate(rows[0].href) }]} onOpen={d => onNavigate(d.href)}
      emptyText={t.noDashboards} exportName="poseidon-dashboards" language={language}/></div>
}

function ReportTable({ library, report, result, filter, t, onNavigate }: Common & { result: ReportResult }) {
  const [language] = useAppLanguage()
  const [draft, setDraft] = useState(filter), [busy, setBusy] = useState(false), [failure, setFailure] = useState('')
  const exporting = useRef<AbortController | null>(null)
  useEffect(() => () => exporting.current?.abort(), [])
  const reversed = draft.from !== '' && draft.to !== '' && draft.from > draft.to, periodName = report.periodField ? word(t, 'col_', report.periodField) : ''
  const apply = (event: FormEvent) => { event.preventDefault(); if (!reversed) onNavigate(reportHref(report.id, { ...draft, offset: 0 })) }
  const download = async () => {
    const controller = new AbortController()
    exporting.current = controller; setBusy(true); setFailure('')
    try {
      // UAT3 B-12: the file's column names are the ones on screen.
      const blob = await localizeCsvHeader(await analyticsApi.download(report.id, filter, controller.signal), column => word(t, 'col_', column))
      if (controller.signal.aborted) return
      const url = URL.createObjectURL(blob), link = document.createElement('a')
      link.href = url; link.download = `poseidon-${report.id.toLowerCase()}.csv`; link.click(); URL.revokeObjectURL(url)
    } catch (error) {
      if (!controller.signal.aborted) setFailure(!(error instanceof ApiError) ? t.exportFailed : error.status === 403 ? t.denied : error.code === 'report_row_limit_exceeded' ? t.limitExceeded : t.exportFailed)
    } finally { if (!controller.signal.aborted) setBusy(false) }
  }
  const c = result.coverage
  // The server pages the result; the grid sorts and searches the page it sent (its own pager is replaced by the server pages).
  const [query, setQuery] = useState<GridQuery>({ ...defaultGridQuery, pageSize: 100 })
  type Row = { key: number; row: ReportRow }
  const rows: Row[] = result.rows.map((row, index) => ({ key: result.offset + index, row }))
  const known = (r: Row, i: number) => !r.row.withheld.includes(result.columns[i]) && r.row.cells[i] !== null
  const shown = (r: Row, i: number) => { const column = result.columns[i], cell = r.row.cells[i]
    return r.row.withheld.includes(column) ? t.withheld : cell === null ? t.unknown : codeColumns.includes(column) || column === 'vesselCode' && cell === 'SHORE' ? word(t, 'val_', cell) : cell }
  const columns: GridColumn<Row>[] = result.columns.map((column, i) => ({ key: column, header: word(t, 'col_', column), sortable: true, keep: i === 0 || undefined,
    value: r => known(r, i) ? shown(r, i) : null, text: r => shown(r, i),
    cell: r => { const href = rowHref(report.id, r.row); return i === 0 && href ? <Button variant="link" onClick={() => onNavigate(href)}>{shown(r, i)}</Button>
      : <span data-state={r.row.withheld.includes(column) ? 'ACCESS_REQUIRED' : r.row.cells[i] === null ? 'UNKNOWN' : undefined}>{shown(r, i)}</span> } }))
  return <>
    <RunPanel title={insightsCopy[language].runSettings} data-testid="report-run"><form onSubmit={apply} aria-label={t.filters}><EnterpriseToolbar>
      <EnterpriseField label={t.vessel} htmlFor="report-vessel"><select id="report-vessel" value={draft.vessel} onChange={e => setDraft({ ...draft, vessel: e.target.value })}>
        <option value="">{t.allVessels}</option>{library.vessels.map(v => <option key={v.id} value={v.id}>{v.code} · {v.name}</option>)}</select></EnterpriseField>
      {report.periodField && <>
        <EnterpriseField label={`${periodName}: ${t.from}`} htmlFor="report-from"><input id="report-from" type="date" value={draft.from} onChange={e => setDraft({ ...draft, from: e.target.value })}/></EnterpriseField>
        <EnterpriseField label={`${periodName}: ${t.to}`} htmlFor="report-to"><input id="report-to" type="date" value={draft.to} aria-invalid={reversed || undefined} onChange={e => setDraft({ ...draft, to: e.target.value })}/></EnterpriseField></>}
      <EnterpriseActions><Button type="submit" disabled={reversed}>{t.apply}</Button>
        <Button type="button" variant="outline" onClick={() => onNavigate(reportHref(report.id))}>{t.clear}</Button>
        {library.canExport && <Button type="button" variant="outline" disabled={busy} onClick={() => void download()}>{t.exportCsv}</Button>}</EnterpriseActions>
    </EnterpriseToolbar></form>
    {reversed && <p role="alert">{t.invalidPeriod}</p>}
    {failure && <p role="alert">{failure}</p>}</RunPanel>
    <p className="technical-note">{t.asOf}: <DateTimeText value={result.asOf}/> · {t.basis}</p>
    {(c.notCollected > 0 || c.unreadable > 0 || c.partial) && <ul className="technical-banner" data-testid="report-coverage">
      {c.notCollected > 0 && <li>{fill(t.covNotCollected, { count: c.notCollected, total: c.vessels })}</li>}
      {c.unreadable > 0 && <li>{fill(t.covUnreadable, { count: c.unreadable, total: c.vessels })}</li>}
      {c.partial && <li>{t.covWithheld}</li>}</ul>}
    {report.id === 'STD-02' && <p className="technical-note">{t.unknownExpiryNote}</p>}
    {/* UXF-09: the result page in the standard grid (sort, search; the full CSV is the server download above, under its export right). */}
    {!result.rows.length ? <p role="status">{t.emptyReport}</p> : <section className="technical-panel">
      <div data-testid="report-table"><EntityGrid id={`report-${report.id}`} label={word(t, 'report_', report.id)} language={language} columns={columns} rows={rows}
        rowKey={r => String(r.key)} rowLabel={r => shown(r, 0)} selection="none" query={query} onQueryChange={setQuery} onOpen={r => { const href = rowHref(report.id, r.row); if (href) onNavigate(href) }}
        footer={<EnterprisePagination label={t.pages} previous={t.previous} next={t.next} previousDisabled={result.offset === 0} nextDisabled={!result.hasMore}
          onPrevious={() => onNavigate(reportHref(report.id, { ...filter, offset: Math.max(0, result.offset - result.limit) }))}
          onNext={() => onNavigate(reportHref(report.id, { ...filter, offset: result.offset + result.limit }))}>
          {fill(t.rowsSummary, { first: result.offset + 1, last: result.offset + result.rows.length, total: result.total })}</EnterprisePagination>}/></div>
    </section>}
  </>
}
