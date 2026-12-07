import { useCallback, useEffect, useState } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { localizedCopy } from '../i18n/messages'
import type { Locale } from '../i18n'
import { analyticsCopy } from './AnalyticsShell'
import { ApiError } from './api'
import { EnterpriseActions, EnterprisePagination } from './EnterprisePatterns'
import { configApi, cadences, minuteToTime, timeToMinute, type Cadence, type ReportCenter, type ReportDefinition, type ReportDesign, type ReportInbox, type ReportResult } from './config-reports-api'
import { ConfigShell, configCopy, day, failureText, fieldError, fill, when, word, useConfigLocation, type ConfigCopy, type ConfigView } from './ConfigShell'
import { isGuid } from './identifiers'
import { ReportCard, ReportCardGrid } from '../components/insights'
import { localizeCsvHeader } from '../lib/csv-header'

// v6 report-builder / saved-reports / scheduled-reports (Raporlar design). Sources are the active standard reports the reader may read; every result
// is computed with the reader's own rights, also for a report someone shared. E-mail delivery is not configured: schedules fill the in-app box.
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
const codeColumns = ['vesselKind', 'dateState', 'verification', 'actionKind', 'dueState']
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
      {route.tab === 'builder' ? <Builder key={route.id ?? 'new'} center={data.center} id={route.id} view={view} onSaved={id => navigate(`/app/saved-reports?id=${id}`)}/>
        : route.tab === 'saved' ? <Saved center={data.center} id={route.id} view={view} onNavigate={navigate}/>
        : <Scheduled center={data.center} inbox={data.inbox!} view={view}/>}
    </>}
  </ConfigShell>
}

const col = (language: Locale, column: string) => column === 'count' ? configCopy[language].rowCount : (analyticsCopy[language] as Record<string, string>)['col_' + column] ?? column
const source = (language: Locale, id: string) => `${(analyticsCopy[language] as Record<string, string>)['report_' + id.replace(/[^A-Za-z0-9]/g, '_')] ?? id}`

function Builder({ center, id, view, onSaved }: { center: ReportCenter; id: string | null; view: ConfigView; onSaved: (id: string) => void }) {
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
    <EnterpriseActions><Button type="submit" disabled={busy || view.offline || !name.trim() || !design.columns.length}>{t.saveReport}</Button></EnterpriseActions>
  </form>
}

function ResultTable({ result, language, t, onPage }: { result: ReportResult; language: Locale; t: ConfigCopy; onPage?: (offset: number) => void }) {
  const a = analyticsCopy[language] as Record<string, string>
  const c = result.coverage
  return <>
    <p className="config-meta">{fill(t.asOf, { date: when(result.asOf, language)! })}{result.from && <> · {fill(t.period, { from: day(result.from, language)!, to: day(result.to, language)! })}</>}</p>
    {(c.notCollected > 0 || c.unreadable > 0 || c.partial) && <ul className="config-coverage">
      {c.notCollected > 0 && <li>{fill(t.covNotCollected, { count: c.notCollected, total: c.vessels })}</li>}
      {c.unreadable > 0 && <li>{fill(t.covUnreadable, { count: c.unreadable, total: c.vessels })}</li>}
      {c.partial && <li>{t.covWithheld}</li>}</ul>}
    {!result.rows.length ? <StateMessage kind="empty" title={t.emptyResult}/> : <div className="config-scroll" tabIndex={0} role="region" aria-label={t.result}><table className="config-table" data-testid="report-result">
      <thead><tr>{result.columns.map(column => <th key={column} scope="col">{col(language, column)}</th>)}</tr></thead>
      <tbody>{result.rows.map((row, i) => <tr key={result.offset + i}>{row.cells.map((cell, j) => {
        const column = result.columns[j], withheld = row.withheld.includes(column) || result.grouped && j === 0 && row.withheld.length > 0
        const value = withheld ? t.withheld : cell === null ? t.unknown : codeColumns.includes(column) ? a['val_' + cell] ?? cell : cell
        return <td key={j} data-state={withheld ? 'ACCESS_REQUIRED' : cell === null ? 'UNKNOWN' : undefined}>{value}</td>
      })}</tr>)}</tbody></table></div>}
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
  return <div className="config-layout">
    <section className="config-panel" aria-label={t.tabSaved}>
      {!active.length ? <StateMessage kind="empty" title={t.noSaved} actions={<Button onClick={() => onNavigate('/app/report-builder')}>{t.newReport}</Button>}/> :
        <ReportCardGrid label={t.tabSaved}>{active.map(d => <ReportCard key={d.id} data-report={d.id} state={d.id === id ? 'current' : d.sourceAvailable ? undefined : 'unknown'}
          title={<Button variant="link" aria-current={d.id === id ? 'true' : undefined} onClick={() => { setOffset(0); onNavigate(`/app/saved-reports?id=${d.id}`) }}>{d.name}</Button>}
          status={d.sourceAvailable ? undefined : <Badge tone="warning">{t.sourceUnavailable}</Badge>}
          meta={<dl><dt>{t.source}</dt><dd>{source(language, d.sourceReportId)}</dd>
            <dt>{t.owner}</dt><dd>{d.mine ? t.mine : t.sharedWithMe}{d.mine && d.sharedRoles.length > 0 && <> · <Badge tone="info">{fill(t.sharedCount, { count: d.sharedRoles.length })}</Badge></>}</dd>
            <dt>{t.schedule}</dt><dd>{d.schedule?.active ? word(t, 'cadence_', d.schedule.cadence) : t.notScheduled}</dd></dl>}/>)}</ReportCardGrid>}
    </section>
    {selected && <section className="config-panel" aria-labelledby="saved-title">
      <h2 id="saved-title">{selected.name}</h2>
      {message && <p role="status">{message}</p>}
      {/* UAT2 T20: a stored report lands in the ready reports list of another tab; say where and open it. */}
      {message === t.storedToBox && <p data-state="stored-where">{t.storedWhere} <Button variant="link" onClick={() => onNavigate('/app/scheduled-reports')}>{t.openReady}</Button></p>}
      <EnterpriseActions>
        {center.canExport && <><Button variant="outline" disabled={busy || view.offline} onClick={() => void exportCsv(selected.id)}>{t.exportCsv}</Button>
          <a className="config-link-button" href={configApi.exportHref(selected.id, 'xlsx', language)} download>{t.exportXlsx}</a></>}
        <Button variant="outline" disabled={busy || view.offline} onClick={() => void act(() => configApi.produce(selected.id, user.csrfToken!, crypto.randomUUID()), t.storedToBox, false)}>{t.storeToBox}</Button>
        {selected.mine && <Button variant="outline" onClick={() => onNavigate(`/app/report-builder?id=${selected.id}`)}>{t.edit}</Button>}
        {selected.mine && <Button variant="outline" disabled={busy || view.offline} onClick={() => void act(() => configApi.archiveReport(selected.id, selected.version, user.csrfToken!, crypto.randomUUID()), t.archived)}>{t.archive}</Button>}
      </EnterpriseActions>
      {failure ? <p role="alert">{failure}</p> : !result ? <p role="status">{t.loading}</p> : <ResultTable result={result} language={language} t={t} onPage={setOffset}/>}
    </section>}
  </div>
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
  const show = async (runId: string) => {
    try { const detail = await configApi.run(runId, new AbortController().signal); setOpen({ id: runId, result: detail.result, code: detail.run.failureCode }) }
    catch (error) { setMessage(failureText(t, error)) }
  }
  return <div className="config-stack">
    <StateMessage kind="info" title={t.deliveryTitle}>{t.deliveryNote}</StateMessage>
    <section className="config-panel" aria-labelledby="schedules-title">
      <h2 id="schedules-title">{t.schedules}</h2>
      {!mine.length ? <StateMessage kind="empty" title={t.noOwnReports}/> : <table className="config-table"><thead><tr><th scope="col">{t.reportName}</th><th scope="col">{t.cadence}</th>
        <th scope="col">{t.timeUtc}</th><th scope="col">{t.nextRun}</th><th scope="col"><span className="sr-only">{t.actions}</span></th></tr></thead>
        <tbody>{mine.map(d => <ScheduleRow key={`${d.id}:${d.schedule?.version ?? 0}`} definition={d} view={view}/>)}</tbody></table>}
    </section>
    <section className="config-panel" aria-labelledby="inbox-title">
      <h2 id="inbox-title">{t.readyBox}</h2>
      {message && <p role="status">{message}</p>}
      {inbox.dueRuns > 0 && <EnterpriseActions align="start"><Button disabled={busy || view.offline} onClick={() => void produceDue()}>{fill(t.produceDue, { count: inbox.dueRuns })}</Button></EnterpriseActions>}
      {!inbox.items.length ? <StateMessage kind="empty" title={t.boxEmpty}/> : <table className="config-table"><thead><tr><th scope="col">{t.reportName}</th><th scope="col">{t.trigger}</th>
        <th scope="col">{t.producedAt}</th><th scope="col">{t.status}</th></tr></thead>
        <tbody>{inbox.items.map(r => <tr key={r.id}>
          <th scope="row"><Button variant="link" onClick={() => void show(r.id)}>{r.definitionName ?? t.reportUnavailable}</Button></th>
          <td>{r.trigger === 'SCHEDULED' ? fill(t.scheduledFor, { date: when(r.dueAt, language)! }) : t.manual}</td>
          <td>{when(r.producedAt, language)}</td>
          <td>{r.state === 'READY' ? <Badge tone="info">{fill(t.readyRows, { count: r.rowCount })}</Badge> : <Badge tone="warning">{word(t, 'err_', r.failureCode!)}</Badge>}</td></tr>)}</tbody></table>}
      {open && <div className="config-panel" aria-live="polite">{open.result ? <ResultTable result={open.result} language={language} t={t}/> : <p role="alert">{word(t, 'err_', open.code ?? 'request_failed')}</p>}</div>}
    </section>
  </div>
}

function ScheduleRow({ definition: d, view }: { definition: ReportDefinition; view: ConfigView }) {
  const { t, language, user } = view
  const s = d.schedule
  const [cadence, setCadence] = useState<Cadence>(s?.cadence ?? 'WEEKLY'), [time, setTime] = useState(minuteToTime(s?.minuteOfDay ?? 450))
  const [weekday, setWeekday] = useState(s?.weekday ?? 1), [monthDay, setMonthDay] = useState(s?.monthDay ?? 1), [active, setActive] = useState(s?.active ?? true)
  const [message, setMessage] = useState<string | null>(null), [errors, setErrors] = useState<Record<string, string[]>>({}), [busy, setBusy] = useState(false)
  const minute = timeToMinute(time)
  const save = async () => {
    if (!user.csrfToken || minute === null) return
    setBusy(true); setMessage(null); setErrors({})
    try {
      await configApi.saveSchedule({ id: s?.id ?? crypto.randomUUID(), definitionId: d.id, expectedVersion: s?.version ?? null, cadence, minuteOfDay: minute,
        weekday: cadence === 'WEEKLY' ? weekday : null, monthDay: cadence === 'MONTHLY' ? monthDay : null, active }, user.csrfToken, crypto.randomUUID())
      view.reload()
    } catch (error) { setErrors(error instanceof ApiError ? error.errors : {}); setMessage(failureText(t, error)) }
    finally { setBusy(false) }
  }
  const id = `schedule-${d.id}`
  return <tr data-definition={d.id}>
    <th scope="row">{d.name}{message && <p role="alert">{message}</p>}</th>
    <td><select aria-label={`${t.cadence}: ${d.name}`} value={cadence} onChange={e => setCadence(e.target.value as Cadence)}>{cadences.map(c => <option key={c} value={c}>{word(t, 'cadence_', c)}</option>)}</select>
      {cadence === 'WEEKLY' && <select aria-label={`${t.weekday}: ${d.name}`} value={weekday} onChange={e => setWeekday(Number(e.target.value))}>
        {[1, 2, 3, 4, 5, 6, 7].map(n => <option key={n} value={n}>{new Intl.DateTimeFormat(language, { weekday: 'long', timeZone: 'UTC' }).format(new Date(Date.UTC(2026, 10, 29 + n)))}</option>)}</select>}
      {cadence === 'MONTHLY' && <input aria-label={`${t.monthDay}: ${d.name}`} type="number" min={1} max={28} value={monthDay} onChange={e => setMonthDay(Number(e.target.value))}/>}
      {fieldError(t, errors, 'monthDay') && <span className="config-error">{fieldError(t, errors, 'monthDay')}</span>}</td>
    <td><input id={id} aria-label={`${t.timeUtc}: ${d.name}`} type="time" value={time} onChange={e => setTime(e.target.value)}/></td>
    <td>{s ? (s.active ? when(s.nextRunAt, language) : t.paused) : t.notScheduled}</td>
    <td><label className="config-check"><input type="checkbox" checked={active} onChange={e => setActive(e.target.checked)}/>{t.activeSchedule}</label>
      <Button size="sm" disabled={busy || view.offline || minute === null} onClick={() => void save()}>{t.saveSchedule}</Button></td>
  </tr>
}
