import { useEffect, useState } from 'react'
import { useAppLanguage, type Locale } from '../i18n'
import type { GridColumn } from '../components/patterns'
import { ListHeader } from './ListHeader'
import { ListGrid, occurring } from './ListGrid'
import { operationCopy } from './OperationGrid'
import { isGridKey } from './operation-record-route'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { EnterpriseActions, EnterpriseField, EnterpriseToolbar } from './EnterprisePatterns'
import { EnterpriseChrome } from './EnterpriseChrome'
import { ApiError, session as readSession, type Session } from './api'
import { isGuid } from './identifiers'
import { useCommand, useOffline, usePageRoute } from './follow-up-view'
import { decodeRiskReviewRow, readRiskReviews, reviewDecisions, reviewStates, type RiskReviewList, type RiskReviewRow } from './ideas-risk-api'
import { riskApi, type RiskAssessment } from './risk-api'
import { CommandState, Facts, ReadState, showDay, showInstant, StatusBadge, ideasRiskCopy, word, type IdeasRiskCopy } from './ideas-risk-view'
import { TimeLane, insightsCopy } from '../components/insights'

// risk-register (fleet list), risk-periodic-review (Takvim + KararKapisi) and risk-control-matrix (Matris) — v6 RISK-01..07, PO UAT 05.12.2026 U-01;
// 50.01 Rev3 §5-6. Results come only from the published method; a missing method, rating or company interval stays shown as unknown.
export const riskViews = ['register', 'periodic-review', 'control-matrix'] as const
export type RiskView = typeof riskViews[number]
type Route = { view: RiskView; vessel: string | null; id: string | null; review: string | null; invalid: boolean }
export function readRiskRoute(location: { pathname: string; search: string }): Route {
  const match = /^\/app\/risk-(register|periodic-review|control-matrix)(?:\/([0-9a-fA-F-]{36}))?\/?$/.exec(location.pathname), params = new URLSearchParams(location.search)
  const view = (match?.[1] ?? 'register') as RiskView, vessel = match?.[2]?.toLowerCase() ?? null, id = params.get('id')?.toLowerCase() ?? null, review = params.get('review')
  const invalid = !match || [...params.keys()].some(k => !['id', 'review'].includes(k) && !(view === 'register' && isGridKey(k)) || params.getAll(k).length > 1) || id !== null && !isGuid(id) || vessel !== null && (!isGuid(vessel) || view !== 'control-matrix') ||
    review !== null && (view !== 'periodic-review' || !(reviewStates as readonly string[]).includes(review))
  return { view, vessel, id: invalid ? null : id, review: invalid ? null : review, invalid }
}
const inside = /^\/app\/risk-(register|periodic-review|control-matrix)(?:\/|$|\?)/
const href = (view: RiskView, vessel: string | null, extra: Record<string, string> = {}) => { const q = new URLSearchParams(extra); return `/app/risk-${view}${vessel ? `/${vessel}` : ''}${q.size ? `?${q}` : ''}` }

export function RiskReviewWorkspace() {
  const [language, setLanguage] = useAppLanguage(), t = ideasRiskCopy[language], offline = useOffline(), [route, go] = usePageRoute(inside, readRiskRoute), title = word(t, 'rview_', route.view)
  const [user, setUser] = useState<Session | null>(null), [loaded, setLoaded] = useState<{ data: RiskReviewList } | null>(null), [failed, setFailed] = useState<ApiError | null>(null), [attempt, setAttempt] = useState(0)
  useEffect(() => { document.title = `POSEIDON · ${title}` }, [title])
  // UAT4 (B-13 follow-up): the session is read on its own, so the top context bar (fleet, company, role, sign out) stays when the data read fails.
  useEffect(() => {
    const controller = new AbortController()
    readSession(controller.signal).then(who => { if (!controller.signal.aborted) setUser(who) }).catch(() => { /* The chrome stays signed-out; the page shows its own read failure. */ })
    return () => controller.abort()
  }, [attempt])
  useEffect(() => {
    if (route.invalid) return
    const controller = new AbortController(), signal = controller.signal
    readRiskReviews(route.view === 'control-matrix' ? route.vessel : null, signal).then(data => { if (!signal.aborted) { setFailed(null); setLoaded({ data }) } })
      .catch(error => { if (!signal.aborted) setFailed(error instanceof ApiError ? error : new ApiError(0, 'network')) })
    return () => controller.abort()
  }, [route.invalid, route.view, route.vessel, attempt])
  const command = useCommand(user?.csrfToken, answer => { if (route.id) decodeRiskReviewRow(answer, route.id); setAttempt(n => n + 1) })
  const reload = () => { command.clear(); setFailed(null); setAttempt(n => n + 1) }
  const data = loaded?.data, busy = command.busy || offline || command.pending !== null
  // DESIGN-D4: the shared shell wrapper (layout, rail and U-12 table rules apply only inside .product-shell/.enterprise-shell).
  return <div className="product-shell enterprise-shell">
    <EnterpriseChrome session={user} vessel={route.vessel} language={language} onLanguageChange={setLanguage} onNavigate={go} title={title} mainId="risk-review-main"
      // DESIGN-02 (no in-page tab rows): the views of this screen are sub-pages listed under it in the sidebar.
      localViews={riskViews.map(v => ({ key: v, label: word(t, 'rview_', v), href: href(v, v === 'control-matrix' ? route.vessel ?? data?.items[0]?.vesselId ?? null : null), current: v === route.view }))}/>
    <main id="risk-review-main" tabIndex={-1} className="ir-page" data-testid={`risk-${route.view}`}>
      <ListHeader language={language} title={title} description={word(t, 'rviewText_', route.view)} note="risk" onRefresh={route.view === 'register' ? reload : undefined}/>
      <CommandState t={t} command={command} offline={offline} onReload={reload}/>
      {route.invalid ? <StateMessage kind="not-found" title={t.invalidAddress}>{t.invalidAddressText}</StateMessage>
        : !data ? <ReadState t={t} failed={failed} onRetry={reload}/>
        : route.view === 'register' ? <Register t={t} language={language} data={data} go={go}/>
        : route.view === 'periodic-review' ? <Periodic t={t} language={language} data={data} route={route} go={go} busy={busy}
            send={(row, body) => command.send('POST', `hse/risk-reviews/${row.assessmentId}/decision?vesselId=${row.vesselId}`, body, row.vesselId)}/>
        : <ControlMatrix t={t} data={data} route={route} go={go}/>}
    </main>
  </div>
}

function ResultCell({ t, row }: { t: IdeasRiskCopy; row: RiskReviewRow }) {
  return row.highestResidual.state === 'ASSESSED' ? <strong data-rank={row.highestResidual.rank}>{row.highestResidual.result}</strong> : <StatusBadge t={t} prefix="res_" code={row.highestResidual.state}/>
}

// The register only reads: a row opens the exact assessment, where its own steps are.
function Register({ t, language, data, go }: { t: IdeasRiskCopy; language: Locale; data: RiskReviewList; go: (h: string) => void }) {
  const o = operationCopy(language)
  const columns: GridColumn<RiskReviewRow>[] = [
    { key: 'vesselName', header: o.vessel, value: r => `${r.vesselCode} · ${r.vesselName}`, sortable: true, filter: occurring(data.items, r => `${r.vesselCode} · ${r.vesselName}`, v => v) },
    { key: 'assessmentNo', header: t.assessmentNo, value: r => r.assessmentNo, sortable: true },
    { key: 'title', header: t.titleField, value: r => r.title, cell: r => r.title ?? t.untitled },
    { key: 'workType', header: t.workType, value: r => word(t, 'wt_', r.workType), filter: occurring(data.items, r => word(t, 'wt_', r.workType), v => v) },
    { key: 'state', keep: true, header: t.state, value: r => r.state, sortable: true, cell: r => <StatusBadge t={t} prefix="ra_" code={r.state}/>, filter: occurring(data.items, r => r.state, v => word(t, 'ra_', v)) },
    { key: 'result', header: t.highestResidual, value: r => r.highestResidual.state === 'ASSESSED' ? `${String(r.highestResidual.rank).padStart(2, '0')} · ${r.highestResidual.result}` : word(t, 'res_', r.highestResidual.state), sortable: true, cell: r => <ResultCell t={t} row={r}/> },
    { key: 'counts', header: t.hazardsControls, value: r => `${r.hazardCount} / ${r.controlCount}` },
    { key: 'reviewState', header: t.reviewState, value: r => r.reviewState, sortable: true, cell: r => <StatusBadge t={t} prefix="rs_" code={r.reviewState}/>, filter: occurring(data.items, r => r.reviewState, v => word(t, 'rs_', v)) },
    { key: 'dueOn', header: t.reviewDue, value: r => r.dueOn, sortable: true, cell: r => r.dueOn ? showDay(language, r.dueOn) : null },
  ]
  return <section className="ir-list" aria-label={t.riskRegister}>
    <ListGrid id="risk-register" label={t.riskRegister} language={language} rows={data.items} columns={columns} rowKey={r => r.assessmentId} rowLabel={r => `${r.assessmentNo} · ${r.vesselName}`} url exportName="risk-register"
      onOpen={r => go(`/app/risk-assessment/${r.vesselId}?id=${r.assessmentId}`)} emptyText={t.noAssessments}/>
    {data.more && <p className="ir-note">{t.newestOnly}</p>}
    <p className="ir-note">{t.resultNote}</p>
  </section>
}

// Takvim: overdue and "revision required" first, then the coming reviews by month; reviews without a company interval are listed apart as unknown.
function Periodic({ t, language, data, route, go, busy, send }: { t: IdeasRiskCopy; language: string; data: RiskReviewList; route: Route; go: (h: string) => void; busy: boolean
  send: (row: RiskReviewRow, body: unknown) => void }) {
  const approved = data.items.filter(r => r.reviewState !== 'NOT_APPROVED' && (route.review === null || r.reviewState === route.review)), chosen = data.items.find(r => r.assessmentId === route.id) ?? null
  const months = new Map<string, RiskReviewRow[]>()
  for (const r of approved.filter(r => r.dueOn !== null && r.reviewState !== 'OVERDUE').sort((a, b) => a.dueOn!.localeCompare(b.dueOn!))) months.set(r.dueOn!.slice(0, 7), [...months.get(r.dueOn!.slice(0, 7)) ?? [], r])
  const monthName = (key: string) => new Intl.DateTimeFormat(language, { month: 'long', year: 'numeric', timeZone: 'UTC' }).format(new Date(key + '-01T00:00:00Z'))
  const open = (r: RiskReviewRow) => go(href('periodic-review', null, { id: r.assessmentId, ...(route.review ? { review: route.review } : {}) }))
  const g = { t, language, current: route.id, open }
  return <div className="ir-layout">
    <section className="ir-panel" aria-label={t.calendar}>
      <EnterpriseToolbar className="ir-filters" aria-label={t.filters}>
        <label>{t.reviewState} <select value={route.review ?? ''} onChange={e => go(href('periodic-review', null, { ...(route.id ? { id: route.id } : {}), ...(e.target.value ? { review: e.target.value } : {}) }))}>
          <option value="">{t.all}</option>{reviewStates.filter(s => s !== 'NOT_APPROVED').map(s => <option key={s} value={s}>{word(t, 'rs_', s)}</option>)}</select></label>
      </EnterpriseToolbar>
      {data.rule === null && <StateMessage kind="unknown" title={t.intervalRuleMissing}>{t.intervalRuleMissingText}</StateMessage>}
      {approved.length > 0 && <ReviewLane language={language} rows={approved} open={open} untitled={t.untitled}/>}
      {approved.length === 0 ? <StateMessage kind="empty" title={t.noApproved}/> : <>
        <Group {...g} heading={word(t, 'rs_', 'OVERDUE')} rows={approved.filter(r => r.reviewState === 'OVERDUE')} kind="OVERDUE"/>
        <Group {...g} heading={word(t, 'rs_', 'REVISION_REQUIRED')} rows={approved.filter(r => r.reviewState === 'REVISION_REQUIRED')} kind="REVISION_REQUIRED"/>
        {[...months.entries()].map(([key, rows]) => <Group key={key} {...g} heading={monthName(key)} rows={rows} kind="MONTH"/>)}
        <Group {...g} heading={word(t, 'rs_', 'INTERVAL_UNSET')} rows={approved.filter(r => r.reviewState === 'INTERVAL_UNSET')} kind="INTERVAL_UNSET"/></>}
      <p className="ir-note">{t.dueSoonNote.replace('{{days}}', String(data.dueSoonDays))}</p>
    </section>
    {chosen && <ReviewGate key={`${chosen.assessmentId}:${chosen.reviews.length}`} t={t} language={language} row={chosen} busy={busy} send={send}/>}
  </div>
}

function Group({ t, language, current, open, heading, rows, kind }: { t: IdeasRiskCopy; language: string; current: string | null; open: (r: RiskReviewRow) => void; heading: string; rows: RiskReviewRow[]; kind: string }) {
  return rows.length === 0 ? null : <section className="ir-calendar-group" data-kind={kind} aria-label={heading}>
    <h3>{heading}</h3><ul className="ir-list">{rows.map(r => <li key={r.assessmentId} aria-current={r.assessmentId === current ? 'true' : undefined}>
      <Button variant="link" onClick={() => open(r)}>{r.vesselName} · {r.assessmentNo} · {r.title ?? t.untitled}</Button> <StatusBadge t={t} prefix="rs_" code={r.reviewState}/>
      {r.dueOn && <small> {showDay(language, r.dueOn)}</small>}</li>)}</ul></section>
}

function ReviewGate({ t, language, row, busy, send }: { t: IdeasRiskCopy; language: string; row: RiskReviewRow; busy: boolean; send: (row: RiskReviewRow, body: unknown) => void }) {
  const [reason, setReason] = useState(''), ready = !busy && reason.trim().length >= 10, own = row.reviews.filter(r => r.assessmentRevision === row.approvedRevision)
  return <aside className="ir-panel ir-side ir-gate decision-gate-aside" aria-labelledby="risk-gate-title">
    <h2 id="risk-gate-title">{row.assessmentNo} · {row.title ?? t.untitled}</h2><p><StatusBadge t={t} prefix="rs_" code={row.reviewState}/></p>
    <Facts rows={[[t.vessel, row.vesselName], [t.workType, word(t, 'wt_', row.workType)], [t.approvedRevision, row.approvedRevision === null ? null : String(row.approvedRevision)],
      [t.basis, showDay(language, row.basis)], [t.interval, row.intervalDays === null ? t.intervalUnknown : `${row.intervalDays} ${t.days}`], [t.reviewDue, row.dueOn ? showDay(language, row.dueOn) : t.intervalUnknown],
      [t.highestResidual, <ResultCell key="r" t={t} row={row}/>]]}/>
    <p className="ir-note" role="note">{t.reviewHuman}</p>
    {row.canReview ? <div><EnterpriseField label={t.reason} htmlFor="risk-review-reason"><textarea id="risk-review-reason" rows={3} maxLength={1000} value={reason} onChange={e => setReason(e.target.value)}/>
      <small>{t.reasonHint}</small></EnterpriseField>
      {row.intervalDays === null && <StateMessage kind="unknown" title={t.confirmNeedsInterval}/>}
      <EnterpriseActions>{reviewDecisions.map(d => <Button key={d} variant={d === 'CONFIRM' ? 'default' : 'outline'} disabled={!ready || d === 'CONFIRM' && row.intervalDays === null}
        onClick={() => send(row, { revision: row.approvedRevision, expectedLastReviewId: own[0]?.id ?? null, decision: d, reason: reason.trim() })}>{word(t, 'rdec_', d)}</Button>)}</EnterpriseActions></div>
      : <StateMessage kind="info" title={t.cannotReview}>{t.cannotReviewText}</StateMessage>}
    {row.reviews.length > 0 && <><h3>{t.earlierReviews}</h3><ol className="ir-timeline">{row.reviews.map(r => <li key={r.id}><time dateTime={r.decidedAt}>{showInstant(language, r.decidedAt)}</time>
      <div><StatusBadge t={t} prefix="rdec_" code={r.decision}/> · {t.revision} {r.assessmentRevision}{r.nextDueOn && <> · {t.nextDue} {showDay(language, r.nextDueOn)}</>}<p>{r.reason}</p></div></li>)}</ol></>}
  </aside>
}

// Matris: hazards of one assessment against existing and proposed controls, with the initial and residual result of the published method.
function ControlMatrix({ t, data, route, go }: { t: IdeasRiskCopy; data: RiskReviewList; route: Route; go: (h: string) => void }) {
  const chosen = data.items.find(r => r.assessmentId === route.id) ?? data.items[0] ?? null, vesselId = chosen?.vesselId ?? null, assessmentId = chosen?.assessmentId ?? null
  // The answer is kept with the assessment it belongs to, so another assessment's answer is never shown under this one.
  const [read, setRead] = useState<{ id: string; assessment: RiskAssessment | null; failed: ApiError | null } | null>(null)
  useEffect(() => {
    if (!vesselId || !assessmentId) return
    const controller = new AbortController()
    riskApi.read(vesselId, assessmentId, controller.signal).then(a => { if (!controller.signal.aborted) setRead({ id: assessmentId, assessment: a, failed: null }) })
      .catch(error => { if (!controller.signal.aborted) setRead({ id: assessmentId, assessment: null, failed: error instanceof ApiError ? error : new ApiError(0, 'network') }) })
    return () => controller.abort()
  }, [vesselId, assessmentId])
  const current = read?.id === assessmentId ? read : null, assessment = current?.assessment ?? null, failed = current?.failed ?? null
  if (!route.vessel) return <StateMessage kind="info" title={t.chooseVessel}/>
  if (!chosen) return <StateMessage kind="empty" title={t.noAssessments}/>
  const barriers = assessment ? [...new Set(assessment.content.hazards.flatMap(h => [...h.barrierRefs, ...h.controls.flatMap(c => c.barrierRefs)]))] : []
  const result = (hazard: string, which: 'initial' | 'residual') => { const r = assessment?.results.find(x => x.hazardId === hazard)?.[which]; return r?.state === 'ASSESSED' ? <strong>{r.result}</strong> : <StatusBadge t={t} prefix="res_" code={r?.state ?? 'NOT_ASSESSED'}/> }
  // DESIGN-D5-20261206 (Matris.dc.html): a result the published method did not give is a dashed unknown cell, never a blank or a pass.
  const cellOf = (hazard: string, which: 'initial' | 'residual') => assessment?.results.find(x => x.hazardId === hazard)?.[which]?.state === 'ASSESSED' ? 'value' : 'unknown'
  return <section className="ir-panel" aria-label={t.controlMatrix}>
    <EnterpriseToolbar className="ir-filters" aria-label={t.filters}>
      <label>{t.assessment} <select value={chosen.assessmentId} onChange={e => go(href('control-matrix', route.vessel, { id: e.target.value }))}>
        {data.items.map(r => <option key={r.assessmentId} value={r.assessmentId}>{r.assessmentNo} · {r.title ?? t.untitled}</option>)}</select></label>
      <StatusBadge t={t} prefix="ra_" code={chosen.state}/>
    </EnterpriseToolbar>
    {failed ? <StateMessage kind="error" title={t.readFailed} supportCode={failed.code}/> : !assessment ? <StateMessage kind="loading" title={t.loading}/>
      : assessment.content.hazards.length === 0 ? <StateMessage kind="empty" title={t.noHazards}/>
      : <div className="ir-matrix-scroll matrix-sticky" tabIndex={0} role="region" aria-label={t.controlMatrix}><table className="ir-table ir-matrix"><thead><tr><th scope="col">{t.hazard}</th><th scope="col">{t.initial}</th><th scope="col">{t.existingControls}</th>
          <th scope="col">{t.proposedControls}</th>{barriers.map(b => <th key={b} scope="col">{b}</th>)}<th scope="col">{t.residual}</th></tr></thead>
        <tbody>{assessment.content.hazards.map(h => { const existing = h.controls.filter(c => c.kind === 'EXISTING'), proposed = h.controls.filter(c => c.kind === 'PROPOSED')
          return <tr key={h.id} data-gap={existing.length === 0 ? 'NO_EXISTING_CONTROL' : undefined}><th scope="row">{h.description}</th><td data-cell={cellOf(h.id, 'initial')}>{result(h.id, 'initial')}</td>
            <td>{existing.length === 0 ? <span className="ir-gap">{t.noExistingControl}</span> : <ul>{existing.map(c => <li key={c.id}>{c.description}{c.required && <small> · {t.required}</small>}</li>)}</ul>}</td>
            <td>{proposed.length === 0 ? '—' : <ul>{proposed.map(c => <li key={c.id}>{c.description}{c.required && <small> · {t.required}</small>}</li>)}</ul>}</td>
            {barriers.map(b => <td key={b} data-covered={h.barrierRefs.includes(b) || h.controls.some(c => c.barrierRefs.includes(b))}>{h.barrierRefs.includes(b) || h.controls.some(c => c.barrierRefs.includes(b)) ? '●' : ''}</td>)}
            <td data-cell={cellOf(h.id, 'residual')}>{result(h.id, 'residual')}</td></tr> })}</tbody></table></div>}
    <p className="ir-note">{t.matrixNote}</p>
  </section>
}

// DESIGN-D5-20261206 (Takvim.dc.html): review due dates as markers on one axis. A review without a company interval has no date
// and is listed as "date unknown"; overdue markers keep the danger tone with their word in the label.
function ReviewLane({ language, rows, open, untitled }: { language: string; rows: RiskReviewRow[]; open: (r: RiskReviewRow) => void; untitled: string }) {
  const k = insightsCopy[language as keyof typeof insightsCopy] ?? insightsCopy.en, t = ideasRiskCopy[language as keyof typeof ideasRiskCopy] ?? ideasRiskCopy.en
  const [today] = useState(() => new Date().toISOString().slice(0, 10))
  const dates = [today, ...rows.flatMap(r => r.dueOn ? [r.dueOn] : [])].sort()
  const shift = (day: string, n: number) => new Date(Date.parse(day + 'T00:00:00Z') + n * 86400000).toISOString().slice(0, 10)
  const format = (day: string) => showDay(language, day) ?? day
  return <TimeLane data-testid="review-lane" label={k.laneReview} rowHeader={k.rowAssessment} from={shift(dates[0], -14)} to={shift(dates.at(-1)!, 14)} formatDay={format}
    rows={rows.map(r => ({ id: r.assessmentId, label: `${r.assessmentNo} · ${r.title ?? untitled}`, sub: r.vesselName,
      bars: [{ id: 'due', point: true, start: r.dueOn, end: null, label: word(t, 'rs_', r.reviewState), tone: r.reviewState === 'OVERDUE' ? 'danger' as const : r.reviewState === 'REVISION_REQUIRED' ? 'warning' as const : r.dueOn ? 'accent' as const : 'unknown' as const, onOpen: () => open(r) }] }))}/>
}
