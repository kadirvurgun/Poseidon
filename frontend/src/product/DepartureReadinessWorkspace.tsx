import { useCallback, useEffect, useRef, useState } from 'react'
import { pilotJourneyAttempt, pilotJourneyCompleted } from './pilot-telemetry'
import { localizedCopy, localizedText } from '../i18n/messages'
import { useAppLanguage, type Locale as AppLocale } from '../i18n'
import { presentationText } from '../i18n/presentation'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { EnterpriseChrome } from './EnterpriseChrome'
import { EnterpriseActions, EnterprisePageHeader, RefreshButton } from './EnterprisePatterns'
import { ApiError, session as readSession, type Session } from './api'
import { isGuid } from './identifiers'
import { SafetyRecords } from './SafetyRecords'
import { send, type Command } from './tug-readiness-api'
import { DepartureDecisionGrid, DepartureDecisionView } from './DepartureDecisions'
import { EntityBackLink } from './EntityWorkspace'
import { isListKey, listStateNow, readListState, writeListState, type ListState } from './operation-record-route'
import { departureApi, type DepartureDecisionCode, type DepartureReadiness, type DepartureResult, type DepartureState } from './departure-readiness-api'
import { DateTimeText } from '../components/DateTimeText'
import { problemText, businessProblemMessage, isVersionConflict } from './request-problem'
import { DecisionGate, GateList, HumanDecisionNote, KpiStrip, insightsCopy, type GateKind, type KpiItem } from '../components/insights'
import { navigateTo } from './app-navigation';
import { CodeLabel, SystemValue } from '../components/CodeLabel';
import { codeText } from '../lib/code-label';
import { rulesHref } from './CompanyRuleParts';
import { operationCopy } from './OperationGrid'
import { CheckedForm } from './checked-form'

// S9 WP-A DEV-058 departure readiness (crew/technical/statutory/emergency/safety + "Why" list) and DEV-059 Master sign-off.
// UNKNOWN/REVIEW_REQUIRED is never shown as ready; READY is informational (no green "go" tone). A sign-off is the
// appointed Master's human record bound to the exact assessment; it is not a departure clearance.
const copy = localizedCopy('DepartureReadiness_tsx_copy')
type Copy = (typeof copy)[AppLocale]
type Notice = '' | 'done' | 'uncertain' | 'conflict' | 'business' | 'stale' | 'blocked' | 'denied' | 'failed'
const word = (t: Copy, key: string) => (t as Record<string, string>)[key] ?? key

// UX-OPS-GRID: without a window the page is the list of the Master's decisions; ?new=1 asks for the window of a new assessment, ?decision=
// shows one recorded decision. The grid query and list=all lead back to the list.
export type DepartureRoute = { vessel: string | null; from: string; to: string; invalid: boolean; create?: boolean; decision?: string } & ListState
const day = (v: string) => /^\d{4}-\d{2}-\d{2}$/.test(v) && !Number.isNaN(Date.parse(v + 'T00:00:00Z'))
export function readDepartureRoute(href: string): DepartureRoute {
  const url = new URL(href, 'http://local'), params = url.searchParams
  const match = /^\/app\/departure-signoff(?:\/([0-9a-fA-F-]{36}))?\/?$/.exec(url.pathname)
  const vessel = match?.[1]?.toLowerCase() ?? null
  const from = params.get('from') ?? '', to = params.get('to') ?? ''
  const create = params.get('new'), decision = params.get('decision'), list = params.get('list')
  const invalid = !match || create !== null && (create !== '1' || !vessel || from !== '' || decision !== null) || decision !== null && (!vessel || !isGuid(decision) || from !== '') || list !== null && (list !== 'all' || !vessel) || !!match[1] && !isGuid(vessel) || [...params.keys()].some(k => !['from', 'to', 'new', 'decision'].includes(k) && !isListKey(k) || params.getAll(k).length !== 1) ||
    (from !== '' && !day(from)) || (to !== '' && !day(to)) || (from !== '') !== (to !== '') || from !== '' && to < from
  return { vessel: vessel && isGuid(vessel) ? vessel : null, from, to, invalid, ...(invalid ? {} : { ...(create ? { create: true } : {}), ...(decision ? { decision: decision.toLowerCase() } : {}), ...readListState(params) }) }
}
export const departureHref = (vessel: string, from?: string, to?: string) => `/app/departure-signoff/${vessel}${from && to ? `?from=${from}&to=${to}` : ''}`

const recordPath = (vessel: string | null, set: (p: URLSearchParams) => void, state: ListState) => { const p = new URLSearchParams(); set(p); writeListState(p, state); return '/app/departure-signoff' + (vessel ? '/' + vessel : '') + (p.size ? '?' + p : '') }

export function DepartureStateBadge({ state, t }: { state: DepartureState; t: Copy }) {
  return <Badge tone={state === 'NOT_READY' ? 'danger' : state === 'READY' ? 'info' : 'warning'} data-readiness={state}>{word(t, state)}</Badge>
}
function ResultBadge({ result, t }: { result: DepartureResult; t: Copy }) {
  return <Badge tone={result === 'FAIL' ? 'danger' : result === 'PASS' ? 'neutral' : 'warning'} data-result={result}>{word(t, 'result_' + result)}</Badge>
}

export function DepartureReadinessWorkspace() {
  const [lang, setLanguage] = useAppLanguage(), t = copy[lang]
  const title = localizedText(lang, 'pairs.m_9d2a4c6e8f0b1d35')
  const [route, setRoute] = useState(() => readDepartureRoute(window.location.href))
  const [user, setUser] = useState<Session | null>(null), [reload, setReload] = useState(0)
  const [loading, setLoading] = useState(true), [error, setError] = useState<ApiError | null>(null), [offline, setOffline] = useState(!navigator.onLine)
  const [data, setData] = useState<DepartureReadiness | null>(null)
  const [notice, setNotice] = useState<Notice>(''), [refusal, setRefusal] = useState<string | null>(null), [busy, setBusy] = useState(false), [retained, setRetained] = useState<Command | null>(null)
  const [now, setNow] = useState(() => Date.now())
  const lock = useRef(false), mounted = useRef(true)
  useEffect(() => { mounted.current = true; return () => { mounted.current = false } }, [])
  useEffect(() => {
    const on = () => setOffline(false), off = () => setOffline(true), pop = () => { setRoute(readDepartureRoute(window.location.href)); setReload(n => n + 1) }
    addEventListener('online', on); addEventListener('offline', off); addEventListener('popstate', pop)
    const tick = setInterval(() => setNow(Date.now()), 5000)
    return () => { removeEventListener('online', on); removeEventListener('offline', off); removeEventListener('popstate', pop); clearInterval(tick) }
  }, [])
  const move = useCallback((href: string) => {
    if (retained || busy) return
    if (!/^\/app\/departure-signoff(?:\/|\?|$)/.test(href)) { navigateTo(href); return }
    history.pushState(null, '', href); setRoute(readDepartureRoute(window.location.href)); setNotice(''); setReload(n => n + 1)
  }, [retained, busy])
  useEffect(() => {
    const c = new AbortController()
    ;(async () => {
      await Promise.resolve()
      if (c.signal.aborted) return
      setLoading(true); setError(null); setData(null)
      if (route.invalid) throw new ApiError(400, 'invalid_route')
      const s = await readSession(c.signal); setUser(s)
      if (route.vessel && route.from && route.to) setData(await departureApi.readiness(route.vessel, route.from, route.to, c.signal))
    })().then(() => { if (!c.signal.aborted) { setLoading(false); setNow(Date.now()) } })
      .catch(e => { if (c.signal.aborted) return; setError(e instanceof ApiError ? e : new ApiError(0, 'network')); setLoading(false) })
    return () => c.abort()
  }, [route, reload])

  // One command at a time; an uncertain outcome keeps the exact key/body for an identical retry.
  const run = useCallback(async (command: Command) => {
    if (lock.current || offline || !navigator.onLine) return
    lock.current = true; setBusy(true); setNotice(''); setRetained(command)
    const c = new AbortController(), timeout = setTimeout(() => c.abort(), 15000)
    let sent = false
    try {
      const s = await readSession(c.signal)
      if (!s.authenticated || !s.csrfToken || user && `${s.tenantId}/${s.actorId}` !== `${user.tenantId}/${user.actorId}`) throw new ApiError(403, 'identity_boundary_changed')
      sent = true
      pilotJourneyAttempt('SHIP', 'SHIP_DEPARTURE')
      await send(command, s.csrfToken, c.signal)
      pilotJourneyCompleted('SHIP', 'SHIP_DEPARTURE')
      if (!mounted.current) return
      setRetained(null); setNotice('done'); setReload(n => n + 1)
    } catch (e) {
      if (!mounted.current) return
      const definite = e instanceof ApiError && [400, 401, 403, 404, 409, 422].includes(e.status)
      if (!sent || definite) setRetained(null)
      const code = e instanceof ApiError ? e.code : ''
      setRefusal(e instanceof ApiError && e.status === 409 && !isVersionConflict(e.status, e.code) ? e.code : null)
      setNotice(sent && !definite ? 'uncertain' : code === 'assessment_stale' ? 'stale' : code.startsWith('departure_release_') ? 'blocked'
        : e instanceof ApiError && e.status === 409 ? (isVersionConflict(e.status, e.code) ? 'conflict' : 'business') : e instanceof ApiError && [401, 403, 404].includes(e.status) ? 'denied' : 'failed')
    } finally { clearTimeout(timeout); lock.current = false; if (mounted.current) setBusy(false) }
  }, [offline, user])

  const listing = !route.create && !route.decision && !route.from
  const back = recordPath(route.all ? null : route.vessel, () => {}, { grid: route.grid })
  const stale = !!data && Date.parse(data.validUntil) <= now
  const disabled = busy || offline || stale || !!retained && notice !== 'uncertain'
  const message = notice === 'business' ? businessProblemMessage(refusal, lang) : notice ? word(t, 'notice_' + notice) : ''
  return <div className="product-shell enterprise-shell departure-workspace">
    <EnterpriseChrome session={user} vessel={route.vessel} language={lang} onLanguageChange={setLanguage} onNavigate={href => move(href)} title={title} mainId="departure-main"/>
    <main id="departure-main" tabIndex={-1} aria-busy={loading || busy} data-testid="departure-signoff">
      <EnterprisePageHeader eyebrow={t.eyebrow} title={title} description={<span>{t.boundary}</span>}
        actions={route.vessel && data ? <RefreshButton disabled={offline || busy} onClick={() => { setNotice(''); setReload(n => n + 1) }} label={t.refresh}/> : undefined}/>
      {offline && <p role="alert" data-state="offline">{t.offline}</p>}
      {message && <div role={notice === 'done' ? 'status' : 'alert'} data-notice={notice}><p>{message}</p>
        {notice === 'uncertain' && retained && <Button type="button" disabled={busy || offline} onClick={() => void run(retained)}>{t.retry}</Button>}
        {['conflict', 'stale'].includes(notice) && <Button type="button" variant="outline" onClick={() => { setNotice(''); setReload(n => n + 1) }}>{t.reload}</Button>}</div>}
      {loading && <p role="status">{t.loading}</p>}
      {!loading && error && <div role="alert" data-state={error.status === 403 ? 'forbidden' : 'error'}>
        <p>{error.code === 'invalid_route' ? t.invalidRoute : error.status === 403 ? t.forbidden : error.status === 404 ? t.notFound
          : error.status === 400 ? t.invalidWindow : error.status === 0 ? t.offline : problemText(error, t.error)}</p>
        {error.code !== 'invalid_route' && <Button type="button" variant="outline" onClick={() => setReload(n => n + 1)}>{t.retry}</Button>}</div>}
      {!loading && !error && listing && <>{route.vessel && <p><Button variant="link" onClick={() => move('/app/departure-signoff')}>{operationCopy(lang).backToAll}</Button></p>}
        <DepartureDecisionGrid onVessel={vessel => move(departureHref(vessel))} key={route.vessel} vessel={route.vessel} language={lang} onOpen={(vessel, id) => move(recordPath(vessel, p => p.set('decision', id), listStateNow(route.vessel)))} onNew={vessel => move(recordPath(vessel, p => p.set('new', '1'), listStateNow(route.vessel)))}/></>}
      {!loading && !error && route.vessel && route.decision && <DepartureDecisionView vessel={route.vessel} id={route.decision} language={lang} back={back} go={move}/>}
      {!loading && !error && !listing && !route.decision && <div className="operation-record__head"><EntityBackLink href={back} label={presentationText('address.backToList', undefined, lang)} go={move}/></div>}
      {!loading && !error && !listing && !route.decision && route.vessel && <WindowForm key={route.from + route.to} from={route.from} to={route.to} t={t} disabled={busy} onSubmit={(from, to) => move(recordPath(route.vessel, p => { p.set('from', from); p.set('to', to) }, route))}/>}
      {!loading && !error && route.create && <p role="status" data-state="empty">{t.chooseWindow}</p>}
      {!loading && !error && data && <ReadinessPanel data={data} vessel={route.vessel!} t={t} stale={stale} disabled={disabled} run={run}/>}
      {/* Declared links beside the assessment: they never enter its result or its hash. */}
      {!loading && !error && data && <SafetyRecords key={route.vessel} vessel={route.vessel!} area="departure" window={{ from: route.from, to: route.to }}/>}
    </main>
  </div>
}

function WindowForm({ from, to, t, disabled, onSubmit }: { from: string; to: string; t: Copy; disabled: boolean; onSubmit: (from: string, to: string) => void }) {
  const today = new Date().toISOString().slice(0, 10)
  const [start, setStart] = useState(from || today), [end, setEnd] = useState(to || today)
  const valid = day(start) && day(end) && end >= start
  // UXF-10: Assess stays open; an empty or reversed window is named on Assess and nothing is read. The assessment and the sign-off rules are unchanged.
  return <CheckedForm aria-label={t.window} onSubmit={e => { e.preventDefault(); if (valid) onSubmit(start, end) }}
    extra={[!valid && start !== '' && end !== '' && { fieldId: 'departure-to', label: t.to, message: t.invalidWindow }]}>
    <fieldset><legend>{t.window}</legend>
      <label htmlFor="departure-from">{t.from}</label><input id="departure-from" type="date" required value={start} onChange={e => setStart(e.target.value)}/>
      <label htmlFor="departure-to">{t.to}</label><input id="departure-to" type="date" required min={start} value={end} onChange={e => setEnd(e.target.value)}/>
    </fieldset>
    {!valid && <p role="alert">{t.invalidWindow}</p>}
    <EnterpriseActions layout="form" aria-label={t.window}><Button type="submit" disabled={disabled}>{t.assess}</Button></EnterpriseActions>
  </CheckedForm>
}

// Guide finding 22.11.2026: RELEASE needs a CURRENT READY assessment (60.01 p952). Explain exactly which categories keep it
// unavailable and, for structural source gaps that no record in the product can close yet, what record would satisfy them.
// The gate itself is server-owned and never lowered here; this only explains the server's categories.
// DEPARTURE-SEVERITY-UNKNOWN-20261123: an unconfigured safety event severity policy keeps the safety category Unknown.
const sourceGaps = ['CERTIFICATE_INVENTORY_COMPLETENESS_UNESTABLISHED', 'SAFETY_EVENT_SEVERITY_POLICY_UNCONFIGURED'] as const
export function ReleaseExplanation({ data, t }: { data: DepartureReadiness; t: Copy }) {
  if (data.mode === 'CURRENT' && data.state === 'READY') return null
  const open = data.categories.filter(c => c.result !== 'PASS')
  const gaps = sourceGaps.filter(code => open.some(c => c.reasons.includes(code)))
  return <section aria-label={t.releaseWhy} data-state="release-unavailable">
    <h2>{t.releaseWhy}</h2>
    {data.mode === 'FORECAST' && <p>{t.releaseForecast}</p>}
    {open.length > 0 && <><p>{t.releaseNotReady}</p>
      <ul>{open.map(c => <li key={c.category} data-category={c.category}>{word(t, 'cat_' + c.category)}: <ResultBadge result={c.result} t={t}/></li>)}</ul></>}
    {gaps.map(code => <p key={code} data-gap={code}>{word(t, 'gap_' + code)}</p>)}
    <p>{t.releaseHoldDeny}</p>
  </section>
}

// DESIGN-D5-20261206 (KararKapisi.dc.html): check items on the left, the Master's decision panel on the right. The server's
// reading is advice: UNKNOWN / REVIEW_REQUIRED items count as "review", never as passed, and nothing is green.
// NP-01: every open reason leads to the record, or to the company setting, that resolves it. Only kinds with their own page get a link.
export function sourceHref(vessel: string, kind: string | null, id: string | null): string | null {
  if (kind === 'MusterList' || kind === 'Drill') return `/app/emergency-readiness/${vessel}`
  if (kind === 'DrillIntervalRule' || kind === 'RequiredCertificateList') return rulesHref
  if (kind === 'VesselCertificate') return `/app/certificate-command-center/${vessel}${id ? `?id=${id}` : ''}`
  if (kind === 'CrewAssignment') return `/app/crew-roster/${vessel}`
  return null
}
// "DRILL_OVERDUE:FIRE": the reason in words and what it is about. The part after the colon may be a code of the company's own list, shown as it is.
function Reason({ value }: { value: string }) {
  const [lang] = useAppLanguage(), at = value.indexOf(':'), head = at < 0 ? value : value.slice(0, at), tail = at < 0 ? '' : value.slice(at + 1)
  if (!codeText(head, lang).known) return <code className="departure-reason-code" title={value}>{value}</code>
  return <span className="departure-reason-code" data-reason={value}><CodeLabel code={head}/>{tail && <>: {codeText(tail, lang).known ? <CodeLabel code={tail}/> : <bdi>{tail}</bdi>}</>}</span>
}
function ReadinessPanel({ data, vessel, t, stale, disabled, run }: { data: DepartureReadiness; vessel: string; t: Copy; stale: boolean; disabled: boolean; run: (c: Command) => Promise<void> }) {
  const [lang] = useAppLanguage(), k = insightsCopy[lang]
  const [decision, setDecision] = useState<DepartureDecisionCode | ''>(''), [reason, setReason] = useState('')
  const [authority, setAuthority] = useState(data.authorities.length === 1 ? data.authorities[0].id : '')
  const releaseAllowed = data.allowedDecisions.includes('RELEASE')
  const reasonOk = reason.trim().length >= 10 && reason.trim().length <= 2000
  const kind = (result: DepartureResult): GateKind => result === 'FAIL' ? 'block' : result === 'PASS' ? 'ok' : 'review'
  const count = (g: GateKind) => data.categories.filter(c => kind(c.result) === g).length
  const figures: KpiItem[] = [
    { id: 'state', label: t.assessment, state: 'value', value: word(t, data.state), compact: true, tone: data.state === 'NOT_READY' ? 'danger' : data.state === 'READY' ? 'neutral' : 'warning' },
    { id: 'block', label: k.filterBlocking, state: 'value', value: count('block'), tone: count('block') > 0 ? 'danger' : 'neutral' },
    { id: 'review', label: k.filterReview, state: 'value', value: count('review'), tone: count('review') > 0 ? 'warning' : 'neutral' },
    { id: 'ok', label: k.filterOk, state: 'value', value: count('ok') }]
  const main = <section aria-label={t.assessment}>
    <p>{t.assessment}: <DepartureStateBadge state={data.state} t={t}/> <Badge tone="neutral" data-mode={data.mode}>{word(t, 'mode_' + data.mode)}</Badge> <small>{t.advisory}</small></p>
    <KpiStrip label={k.gateSummary} items={figures}/>
    {data.mode === 'FORECAST' && <p data-state="forecast">{t.forecastNote}</p>}
    <p>{t.assessedAt}: <DateTimeText value={data.assessedAt}/> · {t.validUntil}: <DateTimeText value={data.validUntil}/></p>
    {stale && <p role="alert" data-state="stale">{t.staleAssessment}</p>}
    <h2>{k.gateChecks}</h2>
    <GateList label={t.category} className="departure-categories" items={data.categories.map(c => ({ id: c.category, kind: kind(c.result), attrs: { 'data-category': c.category },
      content: <><strong>{word(t, 'cat_' + c.category)}</strong> <ResultBadge result={c.result} t={t}/></> }))}/>
    <h2>{t.why}</h2>
    {data.why.length === 0 ? <p>{t.whyEmpty}</p> :
      <ol className="departure-why" aria-label={t.why}>{data.why.map((w, i) => <li key={`${w.category}-${w.reason}-${w.sourceId ?? ''}-${i}`} data-result={w.result}>
        <ResultBadge result={w.result} t={t}/> {word(t, 'cat_' + w.category)} · <Reason value={w.reason}/>
        {w.sourceKind && <> · <span><SystemValue value={w.sourceKind}/>{w.sourceRevision !== null ? ` r${w.sourceRevision}` : ''}</span></>}
        {sourceHref(vessel, w.sourceKind, w.sourceId) && <> · <a href={sourceHref(vessel, w.sourceKind, w.sourceId)!}>{t.openRecord}<span className="sr-only">: {i + 1}</span></a></>}</li>)}</ol>}
    <ReleaseExplanation data={data} t={t}/>
    <h2>{t.decisions}</h2>
    {data.decisions.length === 0 ? <p data-state="empty">{t.noDecisions}</p> :
      <ul aria-label={t.decisions}>{data.decisions.map(d => <li key={d.id} data-decision={d.decision} data-validity={d.validity}>
        #{d.sequence} · {word(t, 'decision_' + d.decision)} · {word(t, d.assessedState)} · <DateTimeText value={d.windowFrom}/>–<DateTimeText value={d.windowTo}/> · <Badge tone={d.validity === 'STALE' ? 'warning' : 'neutral'}>{word(t, 'validity_' + d.validity)}</Badge>
        {' '}· {d.reason} · <DateTimeText value={d.recordedAt}/></li>)}</ul>}
  </section>
  const aside = <>
    <h2>{t.decide}</h2>
    <HumanDecisionNote/>
    {!data.canDecide ? <p data-state="not-appointed">{t.notAppointed}</p> :
      <form aria-label={t.decide} onSubmit={e => { e.preventDefault(); if (decision && authority && reasonOk && !disabled) void run(departureApi.signoff(vessel, data, decision, authority, reason.trim())) }}>
        <fieldset><legend className="sr-only">{t.decide}</legend>
          {(['HOLD', 'DENY', 'RELEASE'] as const).map(d => <label key={d}><input type="radio" name="departure-decision" value={d} checked={decision === d}
            disabled={d === 'RELEASE' && !releaseAllowed} aria-describedby={d === 'RELEASE' ? 'departure-release-hint' : undefined} onChange={() => setDecision(d)}/>{word(t, 'decision_' + d)}</label>)}
        </fieldset>
        {!releaseAllowed && <p id="departure-release-hint">{t.releaseBlocked}</p>}
        <label htmlFor="departure-authority">{t.authority}</label>
        <select id="departure-authority" required value={authority} disabled={disabled} onChange={e => setAuthority(e.target.value)}>
          <option value="">—</option>{data.authorities.map(a => <option key={a.id} value={a.id}>{word(t, 'duty_' + a.duty)}</option>)}</select>
        <label htmlFor="departure-reason">{t.reason}</label>
        <textarea id="departure-reason" required minLength={10} maxLength={2000} aria-describedby="departure-reason-hint" value={reason} onChange={e => setReason(e.target.value)}/>
        <p id="departure-reason-hint">{t.reasonHint}</p>
        <EnterpriseActions layout="form" aria-label={t.decide}>
          <Button type="submit" disabled={disabled || !decision || !authority || !reasonOk || decision === 'RELEASE' && !releaseAllowed}>{t.record}</Button></EnterpriseActions>
      </form>}
  </>
  return <DecisionGate data-testid="departure-gate" main={main} aside={aside} asideLabel={t.decide}/>
}
