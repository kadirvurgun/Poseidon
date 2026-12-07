import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { analyticsApi, defaultPeriod, readReportRoute, reportHref, type ReportFilter, type ReportLibrary, type ReportResult, type ReportRow, type StandardReport } from './analytics-api'
import { AnalyticsShell, fill, useAnalyticsLocation, word, type AnalyticsCopy } from './AnalyticsShell'
import { ApiError } from './api'
import { EnterpriseActions, EnterpriseField, EnterprisePagination, EnterpriseToolbar } from './EnterprisePatterns'
import { DateTimeText } from '../components/DateTimeText'
import { SystemValue } from '../components/CodeLabel'
import { ReportCard, ReportCardGrid, RunPanel, insightsCopy } from '../components/insights'
import { useAppLanguage } from '../i18n'
import { localizeCsvHeader } from '../lib/csv-header'

// SCREENS-REPORTS, 55.01 RPT 01 (library) and RPT 04 (parameters and table view) for the fixed standard reports.
type Loaded = { library: ReportLibrary; report?: StandardReport; result?: ReportResult }
type Common = { library: ReportLibrary; report: StandardReport; filter: ReportFilter; t: AnalyticsCopy; onNavigate: (href: string) => void }
const codeColumns = ['vesselKind', 'dateState', 'verification', 'actionKind', 'dueState']
export const rowHref = (id: string, row: ReportRow) => id === 'STD-02' ? `/app/certificate-command-center/${row.vesselId}` :
  id === 'STD-05' ? `/app/safety-events?vessel=${row.vesselId}&event=${row.sourceId}` : `/app/fleet/${row.vesselId}`

export function AnalyticsReportsWorkspace() {
  const [href, navigate] = useAnalyticsLocation('/app/analytics-reports')
  const { id, filter, invalid } = readReportRoute(href), { vessel, from, to, offset } = filter
  const load = useCallback(async (signal: AbortSignal): Promise<Loaded> => {
    const library = await analyticsApi.library(signal)
    if (!id) return { library }
    const report = library.items.find(r => r.id === id)
    // The library omits reports whose dataset the actor may not read.
    if (!report) throw new ApiError(403, 'permission_denied')
    return report.datasetState === 'ACTIVE' ? { library, report, result: await analyticsApi.run(id, { vessel, from, to, offset }, signal) } : { library, report }
  }, [id, vessel, from, to, offset])
  return <AnalyticsShell titleKey="pairs.m_7e51a0c3d9b84f11" description={t => t.reportsDescription} invalid={invalid} load={load} vessel={vessel || null} onNavigate={navigate}>
    {({ library, report, result }, t) => !report ? <Library items={library.items} t={t} onNavigate={navigate}/> : <>
      <Button variant="link" onClick={() => navigate('/app/analytics-reports')}>{t.backToReports}</Button>
      <h2>{report.id} · {word(t, 'report_', report.id)}</h2>
      {result ? <ReportTable key={href} library={library} report={report} result={result} filter={filter} t={t} onNavigate={navigate}/>
        : <p className="technical-banner" role="status">{t.datasetNotActiveNote}</p>}
    </>}
  </AnalyticsShell>
}

// DESIGN-D5-20261206 (Raporlar.dc.html): the library as a report card grid. A card shows only what the library returned.
function Library({ items, t, onNavigate }: { items: StandardReport[]; t: AnalyticsCopy; onNavigate: (href: string) => void }) {
  if (!items.length) return <p role="status">{t.noReports}</p>
  return <ReportCardGrid label={t.reportName} data-testid="report-library">{items.map(r => <ReportCard key={r.id} data-report={r.id} state={r.datasetState} code={r.id} title={word(t, 'report_', r.id)}
    status={r.datasetState === 'ACTIVE' ? undefined : <Badge tone="warning">{t.datasetNotActive}</Badge>}
    meta={<dl><dt>{t.owner}</dt><dd>{r.datasetState === 'ACTIVE' ? r.ownerModule : t.unknown}</dd><dt>{t.source}</dt><dd><SystemValue value={r.source}/></dd></dl>}
    actions={r.datasetState === 'ACTIVE' && <Button variant="outline" size="sm" aria-label={`${t.openReport}: ${word(t, 'report_', r.id)}`} onClick={() => onNavigate(reportHref(r.id, defaultPeriod(r)))}>{t.openReport}</Button>}/>)}
  </ReportCardGrid>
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
    {!result.rows.length ? <p role="status">{t.emptyReport}</p> : <section className="technical-panel">
      <div className="analytics-table" tabIndex={0} role="region" aria-label={word(t, 'report_', report.id)}><table data-testid="report-table">
        <thead><tr>{result.columns.map(column => <th scope="col" key={column}>{word(t, 'col_', column)}</th>)}</tr></thead>
        <tbody>{result.rows.map((row, index) => <tr key={result.offset + index}>{result.columns.map((column, i) => {
          const cell = row.cells[i], value = row.withheld.includes(column) ? t.withheld : cell === null ? t.unknown : codeColumns.includes(column) ? word(t, 'val_', cell) : cell
          return i === 0 ? <th scope="row" key={column}><Button variant="link" onClick={() => onNavigate(rowHref(report.id, row))}>{value}</Button></th>
            : <td key={column} data-state={cell === null ? 'UNKNOWN' : undefined}>{value}</td>
        })}</tr>)}</tbody>
      </table></div>
      <EnterprisePagination label={t.pages} previous={t.previous} next={t.next} previousDisabled={result.offset === 0} nextDisabled={!result.hasMore}
        onPrevious={() => onNavigate(reportHref(report.id, { ...filter, offset: Math.max(0, result.offset - result.limit) }))}
        onNext={() => onNavigate(reportHref(report.id, { ...filter, offset: result.offset + result.limit }))}>
        {fill(t.rowsSummary, { first: result.offset + 1, last: result.offset + result.rows.length, total: result.total })}</EnterprisePagination>
    </section>}
  </>
}
