import { useCallback, useEffect, useState } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { localizedCopy } from '../i18n/messages'
import type { Locale } from '../i18n'
import { analyticsCopy } from './AnalyticsShell'
import { ApiError } from './api'
import { EnterpriseActions, EnterprisePagination } from './EnterprisePatterns'
import { configApi, cadences, minuteToTime, timeToMinute, type Cadence, type PausedSchedule, type ReportCenter, type ReportDefinition, type ReportDesign, type ReportInbox, type ReportResult } from './config-reports-api'
import { ConfigShell, configCopy, day, failureText, fieldError, fill, when, word, useConfigLocation, type ConfigCopy, type ConfigView } from './ConfigShell'
import { isGuid } from './identifiers'
import { DefinitionGrid, DefinitionPanel, EntityGrid, RecordFormActions, defaultGridQuery, patternText, type GridColumn, type GridCommand, type GridQuery } from '../components/patterns'
import { BarList, ChartCard, type BarItem } from '../components/insights/chart-card'
import { localizeCsvHeader } from '../lib/csv-header'

// v6 report-builder / saved-reports / scheduled-reports (Raporlar design). Sources are the active standard reports the reader may read; every result
// is computed with the reader's own rights, also for a report someone shared. NP-10: the server produces due schedules into the in-app box with the
// owner's current rights and, when asked, e-mails the owner's own verified address (no rows); a grouped result also shows as a bar chart.
const paths = ['/app/report-builder', '/app/saved-reports', '/app/scheduled-reports'] as const
type Tab = 'builder' | 'saved' | 'scheduled'
export function reportRoute(href: string): { tab: Tab; id: string | null } | null {
  const [pathname, search = ''] = href.split('?')
  const match = /^\/app\/(report-builder|saved-reports|scheduled-reports)\/?$/.exec(pathname); if (!match) return null
  const params = new URLSearchParams(search), id = params.get('id')
  if ([...params.keys()].some(k => k !== 'id') || id !== null && !isGuid(id)) return null
  return { tab: match[1] === 'report-builder' ? 'builder' : match[1] === 'saved-reports' ? 'saved' : 'scheduled', id: id?.toLowerCase() ?? null }
}
const bundles = localizedCopy('UserAdmin_tsx_copy')
// NP-10: closed codes of the owning modules are shown with their label (an unknown code stays as it is).
export const codeColumns = ['vesselKind', 'dateState', 'verification', 'actionKind', 'dueState', 'state', 'criticality', 'postponement', 'observation', 'jobType', 'downtimeType',
  'lossOfHire', 'closureState', 'kind', 'endorsementExpiry']
const SHORE = 'SHORE'
type Loaded = { center: ReportCenter; inbox?: ReportInbox }

export function ReportCenterWorkspace() {
  const [href, navigate] = useConfigLocation(paths)
  const route = reportRoute(href) ?? { tab: 'builder' as const, id: null }
  const load = useCallback(async (signal: AbortSignal): Promise<Loaded> => {
    const center = await configApi.center(signal)
    return route.tab === 'scheduled' ? { center, inbox: await configApi.inbox(signal) } : { center }
  }, [route.tab])
  return <ConfigShell titleKey="pairs.m_c0f1a2b3c4d5e603" description={t => t.reportsDescription} load={load} onNavigate={navigate}
    tabs={t => [{ href: '/app/report-builder', label: t.tabBuilder, current: route.tab === 'builder' }, { href: '/app/saved-reports', label: t.tabSaved, current: route.tab === 'saved' },
      { href: '/app/scheduled-reports', label: t.tabScheduled, current: route.tab === 'scheduled' }]}>
    {(data, view) => <>
      <p className="config-note" role="note">{view.t.rightsNote}</p>
      {route.tab === 'builder' ? <Builder key={route.id ?? 'new'} center={data.center} id={route.id} view={view} onSaved={id => navigate(`/app/saved-reports?id=${id}`)}
        onCancel={() => navigate(route.id ? `/app/saved-reports?id=${route.id}` : '/app/saved-reports')}/>
        : route.tab === 'saved' ? <Saved center={data.center} id={route.id} view={view} onNavigate={navigate}/>
        : <Scheduled center={data.center} inbox={data.inbox!} view={view}/>}
    </>}
  </ConfigShell>
}

const col = (language: Locale, column: string) => column === 'count' ? configCopy[language].rowCount : (analyticsCopy[language] as Record<string, string>)['col_' + column] ?? column
const source = (language: Locale, id: string) => `${(analyticsCopy[language] as Record<string, string>)['report_' + id.replace(/[^A-Za-z0-9]/g, '_')] ?? id}`

function Builder({ center, id, view, onSaved, onCancel }: { center: ReportCenter; id: string | null; view: ConfigView; onSaved: (id: string) => void; onCancel: () => void }) {
  const { t, language, user } = view
  const existing = id ? center.definitions.find(d => d.id === id && d.mine) ?? null : null
  const [name, setName] = useState(existing?.name ?? ''), [sourceId, setSourceId] = useState(existing?.sourceReportId ?? center.sources[0]?.id ?? '')
  const [design, setDesign] = useState<ReportDesign>(existing?.design ?? { columns: [], vesselId: null, periodDays: null, groupBy: null })
  const [shared, setShared] = useState<string[]>(existing?.sharedRoles ?? [])
  const [errors, setErrors] = useState<Record<string, string[]>>({}), [message, setMessage] = useState<string | null>(null), [busy, setBusy] = useState(false)
  const src = center.sources.find(s => s.id === sourceId)
  if (id && !existing) return <StateMessage kind="not-found" title={t.reportNotFound}/>
  if (!center.sources.length) return <StateMessage kind="empty" title={t.noSources}>{t.noSourcesHint}</StateMessage>
  const toggle = (column: string) => setDesign(d => {
    const columns = d.columns.includes(column) ? d.columns.filter(c => c !== column) : [...d.columns, column]
    return { ...d, columns, groupBy: d.groupBy && columns.includes(d.groupBy) ? d.groupBy : null }
  })
  const save = async () => {
    if (!user.csrfToken) return
    setBusy(true); setErrors({}); setMessage(null)
    try {
      const saved = await configApi.saveReport({ id: existing?.id ?? crypto.randomUUID(), expectedVersion: existing?.version ?? null, name: name.trim(), sourceReportId: sourceId, design, sharedRoles: shared },
        user.csrfToken, crypto.randomUUID())
      onSaved(saved.id)
    } catch (error) { setErrors(error instanceof ApiError ? error.errors : {}); setMessage(failureText(t, error)) }
    finally { setBusy(false) }
  }
  const err = (path: string) => fieldError(t, errors, path)
  return <form className="config-panel config-builder" onSubmit={e => { e.preventDefault(); void save() }} aria-labelledby="builder-title">
    <h2 id="builder-title">{existing ? t.editReport : t.newReport}</h2>
    {message && <p role="alert">{message}</p>}
    <ol className="config-steps">
      <li><h3>{t.step1}</h3>
        <label htmlFor="report-source">{t.source}</label>
        <select id="report-source" value={sourceId} disabled={!!existing} aria-invalid={!!err('sourceReportId') || undefined}
          onChange={e => { setSourceId(e.target.value); setDesign({ columns: [], vesselId: design.vesselId, periodDays: null, groupBy: null }) }}>
          {center.sources.map(s => <option key={s.id} value={s.id}>{source(language, s.id)}</option>)}</select>
        {err('sourceReportId') && <p className="config-error">{err('sourceReportId')}</p>}</li>
      <li><h3>{t.step2}</h3>
        <fieldset aria-describedby="columns-hint"><legend>{t.columns}</legend>
          {src?.columns.map(c => <label key={c} className="config-check"><input type="checkbox" checked={design.columns.includes(c)} onChange={() => toggle(c)}/>{col(language, c)}</label>)}</fieldset>
        <p id="columns-hint" className="config-hint">{t.columnsHint}</p>
        {err('design.columns') && <p className="config-error">{err('design.columns')}</p>}
        <label htmlFor="report-vessel">{t.vessel}</label>
        <select id="report-vessel" value={design.vesselId ?? ''} onChange={e => setDesign(d => ({ ...d, vesselId: e.target.value || null }))}>
          <option value="">{t.allVessels}</option>{center.vessels.map(v => <option key={v.id} value={v.id}>{v.code} · {v.name}</option>)}</select>
        {src?.periodField && <><label htmlFor="report-period">{fill(t.periodDays, { field: col(language, src.periodField) })}</label>
          <input id="report-period" type="number" min={1} max={366} value={design.periodDays ?? ''} aria-invalid={!!err('design.periodDays') || undefined} aria-describedby="period-hint"
            onChange={e => setDesign(d => ({ ...d, periodDays: e.target.value ? Number(e.target.value) : null }))}/>
          <p id="period-hint" className="config-hint">{t.periodHint}</p></>}
        <label htmlFor="report-group">{t.groupBy}</label>
        <select id="report-group" value={design.groupBy ?? ''} onChange={e => setDesign(d => ({ ...d, groupBy: e.target.value || null }))}>
          <option value="">{t.noGrouping}</option>{design.columns.map(c => <option key={c} value={c}>{col(language, c)}</option>)}</select></li>
      <li><h3>{t.step3}</h3>
        <label htmlFor="report-name">{t.reportName}</label>
        <input id="report-name" value={name} maxLength={120} required aria-invalid={!!err('name') || undefined} onChange={e => setName(e.target.value)}/>
        {err('name') && <p className="config-error">{err('name')}</p>}
        <fieldset disabled={!center.canShare} aria-describedby="share-hint"><legend>{t.shareWith}</legend>
          {center.roles.map(r => <label key={r} className="config-check"><input type="checkbox" checked={shared.includes(r)}
            onChange={e => setShared(s => e.target.checked ? [...s, r] : s.filter(x => x !== r))}/>{word(bundles[language] as unknown as ConfigCopy, 'bundle_', r)}</label>)}</fieldset>
        <p id="share-hint" className="config-hint">{center.canShare ? t.shareHint : t.shareNeedsRight}</p></li>
    </ol>
    <RecordFormActions sticky label={existing ? t.editReport : t.newReport} language={language}
      start={<Button type="button" variant="outline" disabled={busy} onClick={onCancel}>{t.cancel}</Button>}
      submit={<Button type="submit" disabled={busy || view.offline || !name.trim() || !design.columns.length}>{patternText('form.save', undefined, language)}</Button>}/>
  </form>
}

// QA-UXF-09: the result grid offers no browser-made CSV; export goes only through the server's audited export (configApi.exportHref).
function ResultTable({ result, language, t, onPage }: { result: ReportResult; language: Locale; t: ConfigCopy; onPage?: (offset: number) => void }) {
  const a = analyticsCopy[language] as Record<string, string>
  const c = result.coverage
  // The server pages the result (onPage); the grid shows the whole page it sent, so its own pager is not used.
  const [query, setQuery] = useState<GridQuery>({ ...defaultGridQuery, pageSize: 100 })
  type Row = { key: number; cells: ReportResult['rows'][number]['cells']; withheld: readonly string[] }
  const rows: Row[] = result.rows.map((row, i) => ({ key: result.offset + i, cells: row.cells, withheld: row.withheld }))
  const isWithheld = (r: Row, j: number) => r.withheld.includes(result.columns[j]) || result.grouped && j === 0 && r.withheld.length > 0
  const shown = (r: Row, j: number) => { const cell = r.cells[j], column = result.columns[j]
    return isWithheld(r, j) ? t.withheld : cell === null ? t.unknown : codeColumns.includes(column) || column === 'vesselCode' && cell === SHORE ? a['val_' + cell] ?? String(cell) : String(cell) }
  // One bar per group: the count is the server's row count of the group; a group named UNKNOWN or ACCESS_REQUIRED keeps its own label.
  const bars = (list: Row[]): BarItem[] => list.map(r => {
    const name = shown(r, 0), count = r.cells[1] === null ? null : Number(r.cells[1]), state = isWithheld(r, 0) ? 'ACCESS_REQUIRED' : r.cells[0] === null ? 'UNKNOWN' : undefined
    return { id: String(r.key), name, label: <span data-state={state}>{name}</span>, value: count !== null && Number.isFinite(count) ? count : null, text: count === null ? t.unknown : String(count) }
  })
  const columns: GridColumn<Row>[] = result.columns.map((column, j) => ({ key: column + ':' + j, header: col(language, column), sortable: true,
    value: r => isWithheld(r, j) || r.cells[j] === null ? null : shown(r, j),
    text: r => shown(r, j),
    cell: r => <span data-state={isWithheld(r, j) ? 'ACCESS_REQUIRED' : r.cells[j] === null ? 'UNKNOWN' : undefined}>{shown(r, j)}</span> }))
  const grid = <div data-testid="report-result"><EntityGrid id={`report-result-${result.definitionId}`} label={t.result} language={language}
    columns={columns} rows={rows} rowKey={r => String(r.key)} rowLabel={r => String(r.key + 1)} selection="none"
    query={query} onQueryChange={setQuery} footer={null}/></div>
  return <>
    <p className="config-meta">{fill(t.asOf, { date: when(result.asOf, language)! })}{result.from && <> · {fill(t.period, { from: day(result.from, language)!, to: day(result.to, language)! })}</>}</p>
    {(c.notCollected > 0 || c.unreadable > 0 || c.partial) && <ul className="config-coverage">
      {c.notCollected > 0 && <li>{fill(t.covNotCollected, { count: c.notCollected, total: c.vessels })}</li>}
      {c.unreadable > 0 && <li>{fill(t.covUnreadable, { count: c.unreadable, total: c.vessels })}</li>}
      {c.partial && <li>{t.covWithheld}</li>}</ul>}
    {/* UXF-09: the result in the standard grid (sort, search; no browser CSV, QA-UXF-09). A withheld or unknown cell sorts last and never reads as a value.
        NP-10: a grouped result is also a bar chart (Grafik | Tablo); the UNKNOWN and ACCESS_REQUIRED groups stay their own bars and are never 0 or dropped. */}
    {!result.rows.length ? <StateMessage kind="empty" title={t.emptyResult}/> : result.grouped
      ? <ChartCard title={fill(t.chartTitle, { column: col(language, result.columns[0]) })} note={t.chartNote} data-testid="report-chart" chart={<BarList label={t.result} items={bars(rows)}/>} table={grid}/>
      : grid}
    {onPage && (result.offset > 0 || result.hasMore) && <EnterprisePagination label={t.pages} previous={t.previous} next={t.next} previousDisabled={result.offset === 0} nextDisabled={!result.hasMore}
      onPrevious={() => onPage(Math.max(0, result.offset - result.limit))} onNext={() => onPage(result.offset + result.limit)}>
      {fill(t.rowsSummary, { first: result.offset + 1, last: result.offset + result.rows.length, total: result.total })}</EnterprisePagination>}
  </>
}

function Saved({ center, id, view, onNavigate }: { center: ReportCenter; id: string | null; view: ConfigView; onNavigate: (href: string) => void }) {
  const { t, language, user } = view
  const [offset, setOffset] = useState(0), [result, setResult] = useState<ReportResult | null>(null), [failure, setFailure] = useState<string | null>(null)
  const [message, setMessage] = useState<string | null>(null), [busy, setBusy] = useState(false)
  const selected = id ? center.definitions.find(d => d.id === id) ?? null : null
  useEffect(() => {
    if (!selected) return
    const controller = new AbortController()
    configApi.result(selected.id, offset, controller.signal).then(r => { if (!controller.signal.aborted) { setResult(r); setFailure(null) } })
      .catch(error => { if (!controller.signal.aborted) { setResult(null); setFailure(failureText(t, error)) } })
    return () => controller.abort()
  }, [selected, offset, t])
  // A stored run changes nothing on this tab; reloading would unmount it and drop the receipt message (UAT2 T20).
  const act = async (action: () => Promise<unknown>, done: string, reload = true) => {
    if (!user.csrfToken) return
    setBusy(true); setMessage(null)
    try { await action(); setMessage(done); if (reload) view.reload() } catch (error) { setMessage(failureText(t, error)) } finally { setBusy(false) }
  }
  // UAT3 B-12: the CSV is read here so that its header row carries the column names shown on screen, not the technical keys.
  const exportCsv = async (reportId: string) => {
    setBusy(true); setMessage(null)
    try {
      const response = await fetch(configApi.exportHref(reportId, 'csv'), { credentials: 'same-origin', cache: 'no-store', headers: { Accept: 'text/csv' } })
      if (!response.ok) {
        let code: string | undefined
        try { code = ((await response.json()) as { code?: string }).code } catch { /* Proxy errors need not be JSON. */ }
        throw new ApiError(response.status, code)
      }
      const blob = await localizeCsvHeader(await response.blob(), column => col(language, column))
      const url = URL.createObjectURL(blob), link = document.createElement('a')
      link.href = url; link.download = 'poseidon-report.csv'; link.click(); URL.revokeObjectURL(url)
    } catch (error) { setMessage(failureText(t, error)) } finally { setBusy(false) }
  }
  const active = center.definitions.filter(d => d.state === 'ACTIVE')
  // DEF-GRID-20261215: the saved reports as the standard grid. Only the owner edits or archives a report; an archived report is kept (its produced
  // runs refer to it), so there is no permanent delete.
  const archive = (d: ReportDefinition) => act(() => configApi.archiveReport(d.id, d.version, user.csrfToken!, crypto.randomUUID()), t.archived)
  const pt = (key: string, values?: Record<string, string>) => patternText('entity.' + key, values, language), offline = () => view.offline ? t.offline : null
  const commands: GridCommand<ReportDefinition>[] = [
    { key: 'new', kind: 'new', run: () => onNavigate('/app/report-builder') },
    { key: 'edit', kind: 'edit', hidden: d => !d.mine, run: picked => onNavigate(`/app/report-builder?id=${picked[0].id}`) },
    { key: 'retire', kind: 'retire', label: t.archive, selection: 'one', hidden: d => !d.mine, disabledReason: offline, confirm: picked => `${t.archive}: ${picked[0]?.name ?? ''}`, run: picked => archive(picked[0]) },
  ]
  return <section className="config-panel" aria-label={t.tabSaved}>
    {message && !selected && <p role="status">{message}</p>}
    <DefinitionGrid id="saved-reports" label={t.tabSaved} language={language} rows={active} rowKey={d => d.id} rowTitle={d => d.name} titleHeader={t.reportName} selected={selected?.id ?? null}
      onSelect={key => { setOffset(0); setMessage(null); onNavigate(`/app/saved-reports?id=${key}`) }} commands={commands} exportName="kayitli-raporlar" empty={active.length ? undefined : t.noSaved}
      columns={[{ key: 'source', header: t.source, value: d => source(language, d.sourceReportId), cell: d => <>{source(language, d.sourceReportId)}{!d.sourceAvailable && <> <Badge tone="warning">{t.sourceUnavailable}</Badge></>}</> },
        { key: 'owner', header: t.owner, value: d => d.mine ? t.mine : t.sharedWithMe, cell: d => <>{d.mine ? t.mine : t.sharedWithMe}{d.mine && d.sharedRoles.length > 0 && <> · <Badge tone="info">{fill(t.sharedCount, { count: d.sharedRoles.length })}</Badge></>}</> },
        { key: 'schedule', header: t.schedule, cell: d => d.schedule?.active ? word(t, 'cadence_', d.schedule.cadence) : t.notScheduled }]}
      panel={selected && <DefinitionPanel title={selected.name} eyebrow={t.tabSaved} onClose={() => onNavigate('/app/saved-reports')} language={language} testId="saved-report">
      {message && <p role="status">{message}</p>}
      {/* UAT2 T20: a stored report lands in the ready reports list of another tab; say where and open it. */}
      {message === t.storedToBox && <p data-state="stored-where">{t.storedWhere} <Button variant="link" onClick={() => onNavigate('/app/scheduled-reports')}>{t.openReady}</Button></p>}
      <EnterpriseActions>
        {center.canExport && <><Button variant="outline" disabled={busy || view.offline} onClick={() => void exportCsv(selected.id)}>{t.exportCsv}</Button>
          <a className="config-link-button" href={configApi.exportHref(selected.id, 'xlsx', language)} download>{t.exportXlsx}</a></>}
        <Button variant="outline" disabled={busy || view.offline} onClick={() => void act(() => configApi.produce(selected.id, user.csrfToken!, crypto.randomUUID()), t.storedToBox, false)}>{t.storeToBox}</Button>
        {selected.mine && <Button variant="outline" onClick={() => onNavigate(`/app/report-builder?id=${selected.id}`)}>{pt('command.edit')}</Button>}
        {selected.mine && <Button variant="outline" disabled={busy || view.offline} onClick={() => void archive(selected)}>{t.archive}</Button>}
      </EnterpriseActions>
      {failure ? <p role="alert">{failure}</p> : !result ? <p role="status">{t.loading}</p> : <ResultTable result={result} language={language} t={t} onPage={setOffset}/>}
    </DefinitionPanel>}/>
  </section>
}

function Scheduled({ center, inbox, view }: { center: ReportCenter; inbox: ReportInbox; view: ConfigView }) {
  const { t, language, user } = view
  const mine = center.definitions.filter(d => d.mine && d.state === 'ACTIVE')
  const [message, setMessage] = useState<string | null>(null), [busy, setBusy] = useState(false), [open, setOpen] = useState<{ id: string; result: ReportResult | null; code: string | null } | null>(null)
  const produceDue = async () => {
    if (!user.csrfToken) return
    setBusy(true); setMessage(null)
    try { await configApi.produceDue(user.csrfToken, crypto.randomUUID()); setMessage(t.dueProduced); view.reload() } catch (error) { setMessage(failureText(t, error)) } finally { setBusy(false) }
  }
  // DEF-GRID-20261215: one grid for the schedules (one per own report, so "Edit" also sets the first one up) and one for the produced reports.
  const [schedule, setSchedule] = useState<string | null>(null), [editing, setEditing] = useState(false), chosen = mine.find(d => d.id === schedule) ?? null
  const openSchedule = (id: string, edit: boolean) => { setEditing(edit); setSchedule(id) }, edit = patternText('entity.command.edit', undefined, language)
  const schedules: GridCommand<ReportDefinition>[] = [{ key: 'edit', kind: 'edit', disabledReason: () => view.offline ? t.offline : null, run: picked => openSchedule(picked[0].id, true) }]
  // NP-10: a schedule the server paused says why (invalid owner or repeated failures); one the owner switched off says "paused".
  const next = (d: ReportDefinition) => d.schedule ? d.schedule.active ? when(d.schedule.nextRunAt, language) : d.schedule.pausedReason ? word(t, 'pause_', d.schedule.pausedReason) : t.paused : t.notScheduled
  const resume = async (scheduleId: string, version: number) => {
    if (!user.csrfToken) return
    setBusy(true); setMessage(null)
    try { await configApi.resumeSchedule(scheduleId, version, user.csrfToken, crypto.randomUUID()); setMessage(t.resumed); view.reload() } catch (error) { setMessage(failureText(t, error)) } finally { setBusy(false) }
  }
  const [pausedOpen, setPausedOpen] = useState<string | null>(null), others = center.canResumeOthers ? center.pausedSchedules.filter(p => !p.mine) : []
  const pausedRow = others.find(p => p.scheduleId === pausedOpen) ?? null
  const run = open && inbox.items.find(r => r.id === open.id)
  const show = async (runId: string) => {
    try { const detail = await configApi.run(runId, new AbortController().signal); setOpen({ id: runId, result: detail.result, code: detail.run.failureCode }) }
    catch (error) { setMessage(failureText(t, error)) }
  }
  return <div className="config-stack">
    {center.delivery === 'EMAIL' ? <StateMessage kind="info" title={t.deliveryOnTitle}>{t.deliveryOnNote}</StateMessage>
      : <StateMessage kind="info" title={t.deliveryTitle}>{t.deliveryNote}</StateMessage>}
    <section className="config-panel" aria-labelledby="schedules-title">
      <h2 id="schedules-title">{t.schedules}</h2>
      <DefinitionGrid id="report-schedules" label={t.schedules} language={language} rows={mine} rowKey={d => d.id} rowTitle={d => d.name} titleHeader={t.reportName} selected={schedule} onSelect={key => openSchedule(key, false)}
        commands={schedules} exportName="rapor-zamanlamalari" empty={mine.length ? undefined : t.noOwnReports}
        columns={[{ key: 'cadence', header: t.cadence, cell: d => d.schedule ? word(t, 'cadence_', d.schedule.cadence) : '—' }, { key: 'time', header: t.timeUtc, cell: d => d.schedule ? minuteToTime(d.schedule.minuteOfDay) : '—' }, { key: 'next', header: t.nextRun, cell: next }]}
        panel={chosen && <DefinitionPanel title={chosen.name} eyebrow={t.schedules} onClose={() => setSchedule(null)} language={language} testId="report-schedule"
          actions={!editing ? <>{chosen.schedule?.pausedReason && <Button disabled={busy || view.offline} data-testid="resume-own" onClick={() => void resume(chosen.schedule!.id, chosen.schedule!.version)}>{t.resume}</Button>}
            <Button variant="outline" disabled={view.offline} onClick={() => setEditing(true)}>{edit}</Button></> : undefined}>
          {editing ? <ScheduleForm key={`${chosen.id}:${chosen.schedule?.version ?? 0}`} definition={chosen} center={center} view={view} onCancel={() => setEditing(false)} onSaved={() => setEditing(false)}/>
            : <dl className="config-facts"><dt>{t.cadence}</dt><dd>{chosen.schedule ? word(t, 'cadence_', chosen.schedule.cadence) : t.notScheduled}</dd>{chosen.schedule && <><dt>{t.timeUtc}</dt><dd>{minuteToTime(chosen.schedule.minuteOfDay)}</dd><dt>{t.nextRun}</dt><dd>{next(chosen)}</dd>
              <dt>{t.emailDelivery}</dt><dd>{chosen.schedule.emailDelivery ? t.emailOn : t.emailOff}</dd>
              {chosen.schedule.pausedReason && <><dt>{t.pausedBecause}</dt><dd data-testid="pause-reason" data-reason={chosen.schedule.pausedReason}>{word(t, 'pause_', chosen.schedule.pausedReason)} ({when(chosen.schedule.pausedAt, language)})</dd></>}
              {chosen.schedule.consecutiveFailures > 0 && <><dt>{t.failuresInRow}</dt><dd>{chosen.schedule.consecutiveFailures}{chosen.schedule.retryAt && <> · {fill(t.retryAt, { date: when(chosen.schedule.retryAt, language)! })}</>}</dd></>}</>}</dl>}
        </DefinitionPanel>}/>
    </section>
    {others.length > 0 && <section className="config-panel" aria-labelledby="paused-title">
      <h2 id="paused-title">{t.pausedSchedules}</h2>
      <p className="config-hint">{t.pausedSchedulesHint}</p>
      <DefinitionGrid id="paused-schedules" label={t.pausedSchedules} language={language} rows={others} rowKey={(p: PausedSchedule) => p.scheduleId} rowTitle={p => p.definitionName} titleHeader={t.reportName}
        selected={pausedOpen} onSelect={key => setPausedOpen(key)} exportName="duraklatilan-zamanlamalar"
        columns={[{ key: 'owner', header: t.owner, cell: p => p.ownerName ?? '—' }, { key: 'reason', header: t.pausedBecause, cell: p => <Badge tone="warning">{word(t, 'pause_', p.pausedReason)}</Badge> },
          { key: 'at', header: t.pausedAt, value: p => p.pausedAt, cell: p => when(p.pausedAt, language) }]}
        panel={pausedRow && <DefinitionPanel title={pausedRow.definitionName} eyebrow={t.pausedSchedules} onClose={() => setPausedOpen(null)} language={language} testId="paused-schedule"
          actions={<Button disabled={busy || view.offline} data-testid="resume-other" onClick={() => void resume(pausedRow.scheduleId, pausedRow.version)}>{t.resume}</Button>}>
          <dl className="config-facts"><dt>{t.owner}</dt><dd>{pausedRow.ownerName ?? '—'}</dd><dt>{t.pausedBecause}</dt><dd>{word(t, 'pause_', pausedRow.pausedReason)}</dd>
            <dt>{t.pausedAt}</dt><dd>{when(pausedRow.pausedAt, language)}</dd>{pausedRow.consecutiveFailures > 0 && <><dt>{t.failuresInRow}</dt><dd>{pausedRow.consecutiveFailures}</dd></>}</dl>
        </DefinitionPanel>}/>
    </section>}
    <section className="config-panel" aria-labelledby="inbox-title">
      <h2 id="inbox-title">{t.readyBox}</h2>
      {message && <p role="status">{message}</p>}
      {inbox.dueRuns > 0 && <EnterpriseActions align="start"><Button disabled={busy || view.offline} onClick={() => void produceDue()}>{fill(t.produceDue, { count: inbox.dueRuns })}</Button></EnterpriseActions>}
      <DefinitionGrid id="ready-reports" label={t.readyBox} language={language} rows={inbox.items} rowKey={r => r.id} rowTitle={r => r.definitionName ?? t.reportUnavailable} titleHeader={t.reportName} selected={open?.id ?? null}
        onSelect={key => void show(key)} exportName="hazir-raporlar" empty={inbox.items.length ? undefined : t.boxEmpty}
        columns={[{ key: 'trigger', header: t.trigger, cell: r => r.trigger === 'SCHEDULED' ? fill(t.scheduledFor, { date: when(r.dueAt, language)! }) : t.manual }, { key: 'produced', header: t.producedAt, value: r => r.producedAt, cell: r => when(r.producedAt, language) },
          { key: 'state', header: t.status, cell: r => r.state === 'READY' ? <Badge tone="info">{fill(t.readyRows, { count: r.rowCount })}</Badge> : <Badge tone="warning">{word(t, 'err_', r.failureCode!)}</Badge> },
          // NP-10: the e-mail of the run as the server recorded it; none when no e-mail was asked.
          { key: 'delivery', header: t.deliveryColumn, value: r => r.deliveryState ?? '', cell: r => r.deliveryState ? <span data-testid="run-delivery" data-state={r.deliveryState}>
            <Badge tone={r.deliveryState === 'SENT' || r.deliveryState === 'PENDING' ? 'info' : 'warning'}>{word(t, 'delivery_', r.deliveryState)}</Badge>
            {r.deliveryFailureCode && r.deliveryState === 'FAILED' && <> {word(t, 'deliveryErr_', r.deliveryFailureCode)}</>}</span> : '—' }]}
        panel={open && <DefinitionPanel title={run?.definitionName ?? t.reportUnavailable} eyebrow={t.readyBox} onClose={() => setOpen(null)} language={language} testId="ready-report">
          {open.result ? <ResultTable result={open.result} language={language} t={t}/> : <p role="alert">{word(t, 'err_', open.code ?? 'request_failed')}</p>}</DefinitionPanel>}/>
    </section>
  </div>
}

function ScheduleForm({ definition: d, center, view, onCancel, onSaved }: { definition: ReportDefinition; center: ReportCenter; view: ConfigView; onCancel: () => void; onSaved: () => void }) {
  const { t, language, user } = view
  const s = d.schedule
  const [cadence, setCadence] = useState<Cadence>(s?.cadence ?? 'WEEKLY'), [time, setTime] = useState(minuteToTime(s?.minuteOfDay ?? 450))
  const [weekday, setWeekday] = useState(s?.weekday ?? 1), [monthDay, setMonthDay] = useState(s?.monthDay ?? 1), [active, setActive] = useState(s?.active ?? true)
  const [email, setEmail] = useState(s?.emailDelivery ?? false)
  const [message, setMessage] = useState<string | null>(null), [errors, setErrors] = useState<Record<string, string[]>>({}), [busy, setBusy] = useState(false)
  const minute = timeToMinute(time)
  const save = async () => {
    if (!user.csrfToken || minute === null) return
    setBusy(true); setMessage(null); setErrors({})
    try {
      await configApi.saveSchedule({ id: s?.id ?? crypto.randomUUID(), definitionId: d.id, expectedVersion: s?.version ?? null, cadence, minuteOfDay: minute,
        weekday: cadence === 'WEEKLY' ? weekday : null, monthDay: cadence === 'MONTHLY' ? monthDay : null, active, emailDelivery: email }, user.csrfToken, crypto.randomUUID())
      onSaved(); view.reload()
    } catch (error) { setErrors(error instanceof ApiError ? error.errors : {}); setMessage(failureText(t, error)) }
    finally { setBusy(false) }
  }
  const id = `schedule-${d.id}`
  return <form className="config-form" aria-label={`${t.schedule}: ${d.name}`} onSubmit={e => { e.preventDefault(); void save() }}>
    {message && <p role="alert" className="config-error">{message}</p>}
    <label htmlFor={id + '-cadence'}>{t.cadence}</label>
    <select id={id + '-cadence'} value={cadence} onChange={e => setCadence(e.target.value as Cadence)}>{cadences.map(c => <option key={c} value={c}>{word(t, 'cadence_', c)}</option>)}</select>
    {cadence === 'WEEKLY' && <><label htmlFor={id + '-weekday'}>{t.weekday}</label><select id={id + '-weekday'} value={weekday} onChange={e => setWeekday(Number(e.target.value))}>
      {[1, 2, 3, 4, 5, 6, 7].map(n => <option key={n} value={n}>{new Intl.DateTimeFormat(language, { weekday: 'long', timeZone: 'UTC' }).format(new Date(Date.UTC(2026, 10, 29 + n)))}</option>)}</select></>}
    {cadence === 'MONTHLY' && <><label htmlFor={id + '-day'}>{t.monthDay}</label><input id={id + '-day'} type="number" min={1} max={28} value={monthDay} onChange={e => setMonthDay(Number(e.target.value))}/></>}
    {fieldError(t, errors, 'monthDay') && <span className="config-error">{fieldError(t, errors, 'monthDay')}</span>}
    <label htmlFor={id}>{t.timeUtc}</label><input id={id} type="time" value={time} onChange={e => setTime(e.target.value)}/>
    <label className="config-check"><input type="checkbox" checked={active} onChange={e => setActive(e.target.checked)}/>{t.activeSchedule}</label>
    {/* NP-10: the only recipient is the owner's own verified sign-in e-mail; no address can be typed. */}
    <label className="config-check"><input type="checkbox" checked={email} aria-describedby={id + '-email-hint'} onChange={e => setEmail(e.target.checked)}/>{t.emailDelivery}</label>
    <p id={id + '-email-hint'} className="config-hint" data-testid="email-hint">{center.delivery !== 'EMAIL' ? t.emailNotConfigured : !center.emailAddressVerified ? t.emailNoAddress : t.emailHint}</p>
    <RecordFormActions label={`${t.schedule}: ${d.name}`} language={language} start={<Button type="button" variant="outline" onClick={onCancel}>{t.cancel}</Button>}
      submit={<Button type="submit" disabled={busy || view.offline || minute === null}>{t.saveSchedule}</Button>}/>
  </form>
}
