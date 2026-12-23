import { useAppLanguage, type Locale as AppLocale } from '../i18n'
import { useEffect, useId, useState, type ReactNode } from 'react'
import { Button } from '../components/ui/button'
import { EnterpriseChrome } from './EnterpriseChrome'
import { patternText, RecordForm, RecordFormActions } from '../components/patterns'
import { EnterpriseActions, EnterpriseField, EnterpriseFormGrid } from './EnterprisePatterns'
import { openField, useFormRules } from './form-rules'
import { ListHeader } from './ListHeader'
import * as api from './api'
import { isGuid } from './identifiers'
import { certificatesApi, type CertificateDto } from './certificates-api'
import { leaveThen } from './leave-guard'
import { useLeaveGuard } from './use-leave-guard'
import { Codes, FitBadge, PreSurveyChecklistPanel, ReadinessBadge, WindowBadge, surveyCopy, type SurveyCopy } from './PreSurveyChecklistPanel'
import { surveyApi, type Planner, type PreSurveyCapabilities, type PreSurveyChecklist, type PreSurveyListItem, type PreSurveyListPage } from './survey-api'
import { OperationGrid, operationCopy } from './OperationGrid'
import { isGridKey, listStateNow, readListState, writeListState, type ListState } from './operation-record-route'
import { RecordHead } from './OperationRecordView'
import { ListGrid, occurring } from './ListGrid'
import { localizedCopy, localizedText } from '../i18n/messages'
import type { GridColumn } from '../components/patterns'
import { DateTimeText } from '../components/DateTimeText'
import './hr.css'
import './certificates-enterprise.css'
import './product.css'
import { SystemValue } from '../components/CodeLabel'
import { TimeLane, insightsCopy } from '../components/insights'
import { navigateTo } from './app-navigation';

// DEV-104 / DEV-112 workspace. Presentation only: the server authorizes every read and write and
// computes window, readiness and fit. Nothing here renders a ready/fit/green state.
// UX-SAFETY-GRID: a checklist opens read only (`id`), `mode=edit` opens its form and `id=new` the create form. The grids keep their query in the
// same address, and `list=all` says that the checklist was opened from the list of every vessel. `view=list` shows the planner as a list.

const cardWords = localizedCopy('DesignCards_tsx_copy')
export type SurveyRoute = { page: 'planner' | 'checklist'; vessel: string | null; id: string | null; certificateId: string | null; edit?: boolean; asList?: boolean; list?: ListState; invalid: boolean }
export function readSurveyLocation(pathname: string, search: string): SurveyRoute {
  const planner = /^\/app\/survey-planner\/?$/.exec(pathname), checklist = /^\/app\/pre-survey-checklist(?:\/([0-9a-f-]{36}))?\/?$/.exec(pathname)
  const params = new URLSearchParams(search), id = params.get('id'), certificateId = params.get('certificateId'), mode = params.get('mode'), view = params.get('view')
  const strange = (own: string[]) => [...params.keys()].some(k => !own.includes(k) && !isGridKey(k) || params.getAll(k).length !== 1)
  // PO UAT 23.12.2026 ("Grid olmayan sayfalar"): the planner opens on its list grid; the calendar is the other view (`?view=calendar`). `?view=list` stays a valid address.
  if (planner) return { page: 'planner', vessel: null, id: null, certificateId: null, ...(view !== 'calendar' ? { asList: true } : {}), invalid: strange(['view']) || view !== null && view !== 'list' && view !== 'calendar' }
  if (!checklist) return { page: 'checklist', vessel: null, id: null, certificateId: null, invalid: true }
  const vessel = checklist[1] ?? null, list = readListState(params)
  return { page: 'checklist', vessel, id, certificateId, ...(mode === 'edit' ? { edit: true } : {}), ...(list.grid || list.all ? { list } : {}), invalid: strange(['id', 'certificateId', 'mode', 'list']) || mode !== null && (mode !== 'edit' || id === null || id === 'new') || !!vessel && !isGuid(vessel) ||
    id !== null && (!isGuid(id) && id !== 'new' || !vessel) || certificateId !== null && (!isGuid(certificateId) || !vessel) }
}
export const checklistHref = (vessel: string | null, id?: string | null, certificateId?: string | null, more: { edit?: boolean; list?: ListState } = {}) => {
  const params = new URLSearchParams(); if (id) params.set('id', id); if (certificateId) params.set('certificateId', certificateId); if (more.edit) params.set('mode', 'edit'); if (more.list) writeListState(params, more.list)
  return `/app/pre-survey-checklist${vessel ? `/${vessel}` : ''}${params.size ? `?${params}` : ''}`
}
function useOnline() {
  const [online, setOnline] = useState(() => navigator.onLine)
  useEffect(() => {
    const update = () => setOnline(navigator.onLine)
    window.addEventListener('online', update); window.addEventListener('offline', update)
    return () => { window.removeEventListener('online', update); window.removeEventListener('offline', update) }
  }, [])
  return online
}
const isoDay = (d: Date) => d.toISOString().slice(0, 10)
const addDays = (days: number) => { const d = new Date(); d.setUTCDate(d.getUTCDate() + days); return isoDay(d) }

export function SurveyWorkspace() {
  const [language, setLanguage] = useAppLanguage(), t = surveyCopy[language], online = useOnline()
  const [route, setRoute] = useState<SurveyRoute>(() => readSurveyLocation(window.location.pathname, window.location.search))
  const [identity, setIdentity] = useState<{ user?: api.Session; error?: boolean } | null>(null), [attempt, retry] = useState(0)
  const [dirty, onDirty] = useState(false), leaving = useLeaveGuard(dirty)
  useEffect(() => {
    if (route.invalid || !online) return
    const c = new AbortController(); let active = true; const timer = setTimeout(() => c.abort(), 10000)
    api.session(c.signal).then(user => { if (active) setIdentity({ user }) }).catch(() => { if (active) setIdentity({ error: true }) }).finally(() => clearTimeout(timer))
    return () => { active = false; c.abort(); clearTimeout(timer) }
  }, [route.invalid, online, attempt])
  const title = route.page === 'planner' ? t.plannerTitle : t.checklistTitle
  useEffect(() => { document.title = `POSEIDON · ${title}` }, [title])
  useEffect(() => {
    const pop = () => setRoute(readSurveyLocation(window.location.pathname, window.location.search))
    window.addEventListener('popstate', pop); return () => window.removeEventListener('popstate', pop)
  }, [])
  const go = (href: string) => leaveThen(() => {
    onDirty(false)
    // Persist the canonical resource identity in the URL before any optional read.
    history.pushState(null, '', href); const [p, q = ''] = href.split('?'); setRoute(readSurveyLocation(p, q ? '?' + q : ''))
  })
  const words = cardWords[language], user = identity?.user ?? null, allowed = !!user?.authenticated && !!user.canRead
  return <div className="product-shell enterprise-shell"><EnterpriseChrome session={user} vessel={route.vessel} language={language} onLanguageChange={setLanguage}
      onNavigate={(href, committed) => { committed?.(); navigateTo(href) }} title={title} mainId="survey-main"/>
    {leaving}<main id="survey-main" tabIndex={-1} data-testid={route.page === 'planner' ? 'survey-planner' : 'pre-survey-checklist'}>
      <ListHeader language={language} title={title} description={route.page === 'planner' ? t.plannerDescription : t.checklistDescription} note={route.page === 'planner' ? undefined : 'survey'}
        onRefresh={() => retry(n => n + 1)} refreshDisabled={!online}
        actions={route.page === 'planner' && allowed && <div role="group" aria-label={words.viewLabel} className="tug-board-view-toggle">{[false, true].map(list => <button key={String(list)} type="button" aria-pressed={list === !!route.asList}
          onClick={() => { if (list !== !!route.asList) go('/app/survey-planner' + (list ? '' : '?view=calendar')) }}>{list ? words.viewList : localizedText(language, 'pairs.m_74edb9597529c78a')}</button>)}</div>}
        context={route.page === 'planner' ? <span role="note">{t.coordination}</span> : route.vessel && !route.id && !route.certificateId && <Button variant="link" onClick={() => go(checklistHref(null))}>{operationCopy(language).backToAll}</Button>}/>
      {!online && <p role="status" data-state="offline">{t.offline}</p>}
      {route.invalid ? <p role="alert">{t.notFound}</p> : !identity ? (online ? <p role="status">{t.loading}</p> : null) : identity.error ? <p role="alert">{t.loadError}</p> : !allowed ? <p role="alert">{t.denied}</p> :
        route.page === 'planner' ? <PlannerView key={`${user?.tenantId}:${user?.actorId}:${attempt}`} online={online} t={t} onOpen={go} asList={route.asList}/> : <>
          {route.vessel && route.id && route.id !== 'new'
            ? <ChecklistDetail key={`${user?.actorId}:${route.vessel}:${route.id}:${route.edit ?? false}:${attempt}`} route={route} vessel={route.vessel} id={route.id} online={online} t={t} language={language} onDirty={onDirty} go={go}/>
            : route.vessel && (route.id === 'new' || route.certificateId)
              ? <NewChecklist key={`${user?.actorId}:${route.vessel}:new:${attempt}`} route={route} vessel={route.vessel} online={online} t={t} language={language} go={go}/>
              : <ChecklistGrid key={`${user?.actorId}:${route.vessel}:${attempt}`} vessel={route.vessel} online={online} t={t} language={language} onOpen={go}/>}
        </>}
    </main></div>
}

// OP-04: the checklists of every vessel in scope, or of the chosen one (at most eight pages). A row opens the checklist read only; Edit is
// offered where the server allows it and New only on vessels where it allows writing. Readiness stays advisory, never survey approval.
const listHref = (route: SurveyRoute) => checklistHref(route.list?.all ? null : route.vessel, null, null, route.list?.grid ? { list: { grid: route.list.grid } } : {})
function ChecklistGrid({ vessel, online, t, language, onOpen }: { vessel: string | null; online: boolean; t: SurveyCopy; language: AppLocale; onOpen: (href: string) => void }) {
  const result = useLoad<{ items: PreSurveyListItem[]; vessels: PreSurveyListPage['vessels']; truncated: boolean }>(async signal => {
    let page = await surveyApi.listAll(0, signal, vessel), pages = 1; const items = [...page.items]
    while (page.hasMore && pages < 8) { page = await surveyApi.listAll(items.length, signal, vessel); items.push(...page.items); pages++ }
    return { items, vessels: page.vessels.filter(v => vessel === null || v.id.toLowerCase() === vessel), truncated: page.hasMore }
  }, online, ['list', vessel])
  if (!result) return online ? <p role="status">{t.loading}</p> : null
  if (!result.data) return <p role="alert">{failureText(t, result.error)}</p>
  const { items, vessels, truncated } = result.data, words = t as Record<string, string>
  const open = (to: string, id: string, edit = false) => onOpen(checklistHref(to, id, null, { edit, list: listStateNow(vessel) }))
  const columns: GridColumn<PreSurveyListItem>[] = [
    { key: 'template', header: t.template, value: r => r.templateCode, sortable: true, cell: r => <span><SystemValue value={r.templateCode}/> · r{r.revision}</span> },
    { key: 'readiness', keep: true, header: t.readiness, value: r => r.readiness.state, sortable: true, cell: r => <ReadinessBadge state={r.readiness.state} t={t}/>, filter: occurring(items, r => r.readiness.state, s => words['readiness' + s] ?? s) },
    { key: 'window', keep: true, header: t.window, value: r => r.window.state, sortable: true, cell: r => <WindowBadge state={r.window.state} t={t}/>, filter: occurring(items, r => r.window.state, s => words['window' + s] ?? s) },
    { key: 'fit', header: t.fit, value: r => r.voyageFit.state, sortable: true, cell: r => <FitBadge state={r.voyageFit.state} t={t}/>, filter: occurring(items, r => r.voyageFit.state, s => words['fit' + s] ?? s) },
    { key: 'plannedStart', header: t.plannedStart, value: r => r.plan.plannedStart ?? '', sortable: true, cell: r => <DateTimeText value={r.plan.plannedStart}/> },
    { key: 'savedAt', header: operationCopy(language).savedAt, value: r => r.savedAt, sortable: true, cell: r => <DateTimeText value={r.savedAt}/> },
  ]
  return <section aria-label={t.list}>
    <OperationGrid id="pre-survey-checklist" label={t.list} language={language} rows={items} vessels={vessels} columns={columns} rowLabel={r => `${r.templateCode} ${r.vesselCode}`}
      truncated={truncated} emptyText={localizedText(language, 'pairs.m_b30989df215b19d3')} onOpen={r => open(r.vesselId, r.id)} onNew={vessels.some(v => v.canWrite) ? to => open(to, 'new') : null} onVessel={vessel ? undefined : to => onOpen(checklistHref(to))}
      extraCommands={[{ key: 'edit', kind: 'edit', hidden: r => !r.canEdit || !r.currentRevision, run: ([r]) => open(r.vesselId, r.id, true) }]}/>
  </section>
}

type Loaded<T> = { scope: string; data?: T; error?: number }
// Results are keyed by their request scope, so a stale result never renders for new inputs.
function useLoad<T>(load: (signal: AbortSignal) => Promise<T>, online: boolean, deps: unknown[]) {
  const scope = JSON.stringify(deps)
  const [result, setResult] = useState<Loaded<T> | null>(null)
  useEffect(() => {
    if (!online) return
    const c = new AbortController(); let active = true; const timer = setTimeout(() => c.abort(), 15000)
    load(c.signal).then(data => { if (active) setResult({ scope, data }) }).catch(e => { if (active) setResult({ scope, error: e instanceof api.ApiError ? e.status : 0 }) }).finally(() => clearTimeout(timer))
    return () => { active = false; c.abort(); clearTimeout(timer) }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [online, scope])
  return result?.scope === scope ? result : null
}
const failureText = (t: SurveyCopy, status?: number) => status === 403 ? t.denied : status === 404 ? t.notFound : t.loadError

export function PlannerView({ online, t, onOpen, asList = false }: { online: boolean; t: SurveyCopy; onOpen: (href: string) => void; asList?: boolean }) {
  const [language] = useAppLanguage()
  const id = useId(), [range, setRange] = useState(() => ({ from: addDays(-30), to: addDays(365) })), [draft, setDraft] = useState(range)
  const result = useLoad<Planner>(signal => surveyApi.planner(range, signal), online, [range.from, range.to])
  const valid = /^\d{4}-\d{2}-\d{2}$/.test(draft.from) && /^\d{4}-\d{2}-\d{2}$/.test(draft.to) && draft.to >= draft.from
  const apply = (event: { preventDefault: () => void }) => { event.preventDefault(); if (valid) setRange(draft) }
  if (asList) {
    const filters = <form noValidate className="grid-filters" aria-label={t.range} onSubmit={apply}>
      <label>{t.from}<input type="date" value={draft.from} onChange={e => setDraft(d => ({ ...d, from: e.target.value }))}/></label>
      <label>{t.to}<input type="date" value={draft.to} onChange={e => setDraft(d => ({ ...d, to: e.target.value }))}/></label>
      <Button type="submit" variant="outline" disabled={!online || !valid}>{t.apply}</Button></form>
    return result?.error !== undefined || result && !result.data ? <><div className="list-filters">{filters}</div><p role="alert">{failureText(t, result.error)}</p></> : !result && !online ? null
      : <PlannerGrid planner={result?.data ?? null} filters={filters} t={t} language={language} onOpen={onOpen}/>
  }
  return <>
    <form className="form-sheet form-sheet--card" noValidate aria-label={t.range} onSubmit={apply}>
      <EnterpriseFormGrid columns disabled={!online}><legend>{t.range}</legend>
        <EnterpriseField size="short" rowStart htmlFor={`${id}-from`} label={t.from}><input id={`${id}-from`} type="date" value={draft.from} onChange={e => setDraft(d => ({ ...d, from: e.target.value }))}/></EnterpriseField>
        <EnterpriseField size="short" htmlFor={`${id}-to`} label={t.to}><input id={`${id}-to`} type="date" value={draft.to} onChange={e => setDraft(d => ({ ...d, to: e.target.value }))}/></EnterpriseField>
      </EnterpriseFormGrid>
      <EnterpriseActions align="start" aria-label={t.range}><Button type="submit" disabled={!online || !valid}>{t.apply}</Button></EnterpriseActions>
    </form>
    {!result ? (online ? <p role="status">{t.loading}</p> : null) : !result.data ? <p role="alert">{failureText(t, result.error)}</p> : <PlannerCalendar planner={result.data} range={range} t={t} onOpen={onOpen}/>}
  </>
}
// The same rows as a list: one line per certificate with its declared window. An undeclared window stays unknown.
function PlannerGrid({ planner, filters, t, language, onOpen }: { planner: Planner | null; filters: ReactNode; t: SurveyCopy; language: AppLocale; onOpen: (href: string) => void }) {
  type Row = Planner['items'][number]
  const items = planner?.items ?? []
  const words = t as Record<string, string>, text = (key: string, header: string, read: (r: Row) => string | null): GridColumn<Row> => ({ key, header, value: r => read(r) ?? '', cell: r => read(r) ?? '—', sortable: true })
  const day = (key: string, header: string, read: (r: Row) => string | null): GridColumn<Row> => ({ ...text(key, header, read), cell: r => <DateTimeText value={read(r)} language={language}/> })
  const columns: GridColumn<Row>[] = [
    { ...text('vessel', t.vessel, r => `${r.vesselCode} · ${r.vesselName}`), filter: occurring(items, r => `${r.vesselCode} · ${r.vesselName}`, v => v) },
    text('certificate', t.certificate, r => [r.certificateType ?? t.certificate, r.certificateNumber].filter(Boolean).join(' ')),
    { key: 'window', keep: true, header: t.window, value: r => r.window.state, sortable: true, cell: r => <WindowBadge state={r.window.state} t={t}/>, filter: occurring(items, r => r.window.state, s => words['window' + s] ?? s) },
    day('start', t.from, r => r.window.start), day('end', t.to, r => r.window.end), day('expiry', t.expiry, r => r.expiryDate),
    { key: 'fit', header: t.fit, value: r => r.fit.state, sortable: true, cell: r => <FitBadge state={r.fit.state} t={t}/>, filter: occurring(items, r => r.fit.state, s => words['fit' + s] ?? s) },
    { key: 'checklist', header: t.checklist, value: r => r.checklist?.readiness ?? '', text: r => r.checklist ? t[`readiness${r.checklist.readiness}`] : t.noChecklist, cell: r => r.checklist ? <ReadinessBadge state={r.checklist.readiness} t={t}/> : t.noChecklist },
  ]
  return <><ListGrid id="survey-planner" label={t.plannerTitle} language={language} rows={items} columns={columns} rowKey={r => `${r.vesselId}/${r.certificateId}`} rowLabel={r => `${r.vesselCode} ${r.certificateType ?? t.certificate}`} url
      onOpen={r => onOpen(r.href)} emptyText={t.empty} loading={planner === null} toolbar={filters} commands={[{ key: 'checklist', kind: 'custom', selection: 'one', label: t.openChecklist, hidden: r => !r.checklist, run: ([r]) => onOpen(r.checklist!.href) },
        { key: 'start', kind: 'custom', selection: 'one', label: t.create, hidden: r => !!r.checklist, run: ([r]) => onOpen(checklistHref(r.vesselId, null, r.certificateId)) }]}/>
    {planner && <><PlannerCounts counts={planner.counts} t={t}/>{(planner.truncated || planner.vesselsTruncated) && <p role="note">{t.truncated}</p>}</>}</>
}
const PlannerCounts = ({ counts: c, t }: { counts: Planner['counts']; t: SurveyCopy }) =>
  <p role="status">{t.counts.replace('{{open}}', String(c.windowOpen)).replace('{{upcoming}}', String(c.windowUpcoming)).replace('{{overdue}}', String(c.windowOverdue)).replace('{{unknown}}', String(c.windowUnknown))}</p>
function PlannerCalendar({ planner, range, t, onOpen }: { planner: Planner; range: { from: string; to: string }; t: SurveyCopy; onOpen: (href: string) => void }) {
  const [language] = useAppLanguage()
  if (planner.items.length === 0) return <p role="status" data-state="empty">{t.empty}</p>
  // Month buckets of the declared window start; undeclared windows are a separate UNKNOWN group.
  const groups = new Map<string, Planner['items']>()
  for (const row of planner.items) { const key = row.window.start ? row.window.start.slice(0, 7) : ''; groups.set(key, [...(groups.get(key) ?? []), row]) }
  return <section aria-label={t.plannerTitle}>
    <PlannerCounts counts={planner.counts} t={t}/>
    {(planner.truncated || planner.vesselsTruncated) && <p role="note">{t.truncated}</p>}
    <SurveyLane planner={planner} range={range} t={t} language={language}/>
    {[...groups.entries()].map(([month, rows]) => <section key={month || 'unknown'} aria-label={month || t.unknownMonth} className="survey-month">
      <h2><time dateTime={month || undefined}>{month || t.unknownMonth}</time></h2>
      <ul className="survey-rows">{rows.map(row => <li key={`${row.vesselId}/${row.certificateId}`} data-window={row.window.state} data-fit={row.fit.state}>
        <h3>{row.vesselCode} · {row.vesselName} — {row.certificateType ?? t.certificate} {row.certificateNumber && <bdi dir="ltr">{row.certificateNumber}</bdi>}</h3>
        <dl className="survey-summary">
          <div><dt>{t.window}</dt><dd><WindowBadge state={row.window.state} t={t}/> <DateTimeText value={row.window.start}/> → <DateTimeText value={row.window.end}/><Codes codes={row.window.qualifiers}/></dd></div>
          <div><dt>{t.expiry}</dt><dd><DateTimeText value={row.expiryDate}/></dd></div>
          <div><dt>{t.fit}</dt><dd><FitBadge state={row.fit.state} t={t}/><Codes codes={row.fit.reasons}/></dd></div>
          <div><dt>{t.issuer}</dt><dd>{row.issuer ?? '—'}</dd></div>
          <div><dt>{t.flag}</dt><dd>{row.declaredFlag ?? '—'}</dd></div>
          <div><dt>{t.basis}</dt><dd>{row.regulatoryBasis ?? '—'}</dd></div>
          <div><dt>{t.checklist}</dt><dd>{row.checklist ? <><ReadinessBadge state={row.checklist.readiness} t={t}/> <Button variant="outline" onClick={() => onOpen(row.checklist!.href)}>{t.openChecklist}</Button></>
            : <><span>{t.noChecklist}</span> <Button variant="outline" onClick={() => onOpen(checklistHref(row.vesselId, null, row.certificateId))}>{t.create}</Button></>}</dd></div>
        </dl>
        <a href={row.href}>{t.openCertificate}</a>
      </li>)}</ul>
    </section>)}
  </section>
}

function NewChecklist({ route, vessel, online, t, language, go }: { route: SurveyRoute; vessel: string; online: boolean; t: SurveyCopy; language: AppLocale; go: (href: string) => void }) {
  const result = useLoad<PreSurveyCapabilities>(signal => surveyApi.capabilities(vessel, signal), online, [vessel])
  return <><RecordHead language={language} nav={{ back: listHref(route), go }} title={t.create}/>
    {!result ? online && <p role="status">{t.loading}</p> : !result.data ? <p role="alert">{failureText(t, result.error)}</p> : !result.data.canWrite ? <p role="note">{t.readOnly}</p>
      : <CreateChecklist onCancel={() => go(listHref(route))} vessel={vessel} certificateId={route.certificateId} capabilities={result.data} online={online} t={t} onCreated={id => go(checklistHref(vessel, id, null, { edit: true, list: route.list }))}/>}</>
}

function CreateChecklist({ vessel, certificateId, capabilities, online, t, onCreated, onCancel }: { onCancel: () => void; vessel: string; certificateId: string | null; capabilities: PreSurveyCapabilities; online: boolean; t: SurveyCopy; onCreated: (id: string) => void }) {
  const id = useId()
  const certificates = useLoad<CertificateDto[]>(async signal => (await certificatesApi.center(vessel, 'Vessel', 0, null, null, signal)).items.filter(c => c.state !== 'SUPERSEDED'), online, [vessel])
  const [certificate, setCertificate] = useState(certificateId ?? ''), [template, setTemplate] = useState(capabilities.templates[0]?.code ?? '')
  const [pending, setPending] = useState<{ key: string; body: string; id: string } | null>(null), [busy, setBusy] = useState(false), [failure, setFailure] = useState<api.ApiError | null>(null)
  const chosen = certificates?.data?.find(c => c.id === certificate), check = useFormRules(pending ? [] : [!chosen && openField(`${id}-certificate`, t.certificate), !template && openField(`${id}-template`, t.template)])
  async function submit() {
    if (busy || !online || !check.pass() || !chosen && !pending) return
    setBusy(true); setFailure(null)
    const c = new AbortController(); const timer = setTimeout(() => c.abort(), 20000)
    let attempt = pending, sent = false
    try {
      if (!attempt) {
        const newId = crypto.randomUUID()
        attempt = { key: crypto.randomUUID(), id: newId, body: JSON.stringify({ id: newId, expectedVersion: 0, certificateId: chosen!.id, certificateRevision: chosen!.revision, certificateVersion: chosen!.version, templateCode: template,
          plan: { plannedStart: null, plannedEnd: null, portCallId: null, portCallRevision: null, locationText: null } }) }
      }
      const fresh = await api.session(c.signal)
      setPending(attempt); sent = true
      const receipt = await surveyApi.create({ key: attempt.key, id: attempt.id, vessel, body: attempt.body }, fresh.csrfToken, c.signal)
      setPending(null); onCreated(receipt.id)
    } catch (error) {
      const problem = error instanceof api.ApiError ? error : new api.ApiError(0)
      setFailure(problem); if (!sent || problem.status > 0 && problem.status < 500) setPending(null)
    } finally { clearTimeout(timer); setBusy(false) }
  }
  return <RecordForm columns label={t.create} errors={check.shown} errorAttempt={check.attempt}><form className="form-sheet" noValidate aria-label={t.create} onSubmit={e => { e.preventDefault(); void submit() }}>
    <EnterpriseFormGrid columns disabled={!online || busy || !!pending}><legend>{t.create}</legend>
      <EnterpriseField required htmlFor={`${id}-certificate`} label={t.certificate}><select id={`${id}-certificate`} {...check.field(`${id}-certificate`)} value={certificate} onChange={e => setCertificate(e.target.value)}>
        <option value="">{t.chooseCertificate}</option>
        {certificates?.data?.map(c => <option key={c.id} value={c.id}>{c.content.documentName ?? c.content.metadata.declaration.certificateTypeReference ?? c.id.slice(0, 8)} · r{c.revision}</option>)}
      </select>{check.error(`${id}-certificate`)}</EnterpriseField>
      <EnterpriseField htmlFor={`${id}-template`} label={t.template}><select id={`${id}-template`} {...check.field(`${id}-template`)} value={template} onChange={e => setTemplate(e.target.value)}>
        {capabilities.templates.map(x => <option key={x.code} value={x.code}>{x.code} · {x.surveyType}</option>)}
      </select>{check.error(`${id}-template`)}</EnterpriseField>
    </EnterpriseFormGrid>
    <p className="form-section__description">{t.templateStatus}</p>
    {certificates && !certificates.data && <p role="alert">{failureText(t, certificates.error)}</p>}
    {failure && <p role="alert">{pending ? t.unknownOutcome : t.failed}{failure.code && <> · <SystemValue value={failure.code}/></>}</p>}
    <RecordFormActions sticky label={t.create} problems={check.shown} start={<Button type="button" variant="outline" disabled={busy} onClick={onCancel}>{patternText('entity.cancel')}</Button>} submit={<Button type="submit" disabled={!online || busy}>{pending ? t.retrySame : patternText('form.save')}</Button>}/>
  </form></RecordForm>
}

function ChecklistDetail({ route, vessel, id, online, t, language, onDirty, go }: { route: SurveyRoute; vessel: string; id: string; online: boolean; t: SurveyCopy; language: AppLocale; onDirty: (value: boolean) => void; go: (href: string) => void }) {
  const [reload, setReload] = useState(0)
  // A receipt is immutable and read-only; editability returns only with a current owning GET.
  const result = useLoad<{ record: PreSurveyChecklist; capabilities: PreSurveyCapabilities }>(async signal => ({ record: await surveyApi.read(vessel, id, signal), capabilities: await surveyApi.capabilities(vessel, signal) }), online, [vessel, id, reload])
  const nav = { back: listHref(route), go }
  if (!result) return online ? <p role="status">{t.loading}</p> : null
  if (!result.data) return <><RecordHead language={language} nav={nav} title={t.checklistTitle}/><p role="alert">{failureText(t, result.error)}</p></>
  const { record, capabilities } = result.data, editable = record.canEdit && capabilities.canWrite && record.currentRevision
  // The independent verification is a step of the read-only record; answers and the plan change only at the edit address.
  return <>
    <RecordHead language={language} nav={nav} title={<><SystemValue value={record.templateCode}/> · r{record.revision}</>} badges={<ReadinessBadge state={record.readiness.state} t={t}/>}
      edit={editable && !route.edit ? () => go(checklistHref(vessel, id, null, { edit: true, list: route.list })) : null}/>
    <PreSurveyChecklistPanel key={`${record.id}/${record.revision}`} vessel={vessel} record={record} capabilities={capabilities} language={language} viewing={!route.edit} onCancel={route.edit ? () => go(checklistHref(vessel, id, null, { list: route.list })) : undefined} onDirty={onDirty}
      onApplied={() => setReload(n => n + 1)} onReload={() => setReload(n => n + 1)}/>
  </>
}

// DESIGN-D5-20261206 (Takvim.dc.html): the declared survey windows on one time axis, in the server's order. An undeclared window
// has no bar ("date unknown"); the tone follows the server's window state and is never green.
const windowTone = { OPEN: 'info', UPCOMING: 'neutral', OVERDUE: 'danger', UNKNOWN: 'unknown' } as const
function SurveyLane({ planner, range, t, language }: { planner: Planner; range: { from: string; to: string }; t: SurveyCopy; language: AppLocale }) {
  const k = insightsCopy[language]
  const format = (day: string) => new Intl.DateTimeFormat(language, { day: '2-digit', month: '2-digit', year: 'numeric', timeZone: 'UTC' }).format(new Date(day.slice(0, 10) + 'T00:00:00Z'))
  return <TimeLane data-testid="survey-lane" label={k.laneSurvey} rowHeader={k.rowCertificate} from={range.from} to={range.to} formatDay={format}
    rows={planner.items.map(row => ({ id: `${row.vesselId}/${row.certificateId}`, label: `${row.vesselCode} · ${row.certificateType ?? t.certificate}`, sub: row.vesselName,
      bars: [{ id: 'window', start: row.window.start, end: row.window.end, label: t[`window${row.window.state}`], tone: windowTone[row.window.state] }] }))}/>
}
