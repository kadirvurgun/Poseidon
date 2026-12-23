import { useEffect, useState, type ReactNode } from 'react'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { EntityGrid, useGridQueryState, type GridColumn } from '../components/patterns'
import { ListHeader } from './ListHeader'
import { occurring } from './ListGrid'
import { isGridKey, withGridQuery } from './operation-record-route'
import { EnterpriseChrome } from './EnterpriseChrome'
import { ApiError, session as readSession, type Session } from './api'
import { calendar } from './date-validation'
import { isGuid } from './identifiers'
import { usePageRoute } from './follow-up-view'
import { showDay } from './ideas-risk-view'
import { formatInstant } from '../lib/datetime'
import { isClosed, readSafetyRegister, recordHref, registerTypes, type RegisterRow, type RegisterType, type SafetyRegister } from './safety-register-api'
import './safety-register.css'

// UAT5 design 004 "Emniyet kayıtları" (KayitListe): permits, risk assessments, safety reports, CAPA actions, changes and ideas in one read-only list.
// Each type keeps its own module's read right and vessel scope on the server. A type the caller cannot read shows "no access" and no count;
// a type whose read failed shows "unknown", never zero. A row opens the record's own screen, where every decision stays.
export const safetyRegisterCopy = localizedCopy('SafetyRegister_tsx_copy')
type Copy = (typeof safetyRegisterCopy)[Locale]
const statuses = ['open', 'closed'] as const
type Status = typeof statuses[number]
export type RegisterRoute = { vessel: string | null; type: RegisterType | null; status: Status | null; from: string | null; to: string | null; invalid: boolean }
const keys = ['vessel', 'type', 'status', 'from', 'to']
export function readRegisterRoute(location: { pathname: string; search: string }): RegisterRoute {
  const params = new URLSearchParams(location.search), get = (k: string) => params.get(k)
  const vessel = get('vessel')?.toLowerCase() ?? null, type = get('type'), status = get('status'), from = get('from'), to = get('to')
  const invalid = !/^\/app\/safety-register\/?$/.test(location.pathname) || [...params.keys()].some(k => !keys.includes(k) && !isGridKey(k) || params.getAll(k).length > 1) ||
    vessel !== null && !isGuid(vessel) || type !== null && !(registerTypes as readonly string[]).includes(type) || status !== null && !(statuses as readonly string[]).includes(status) ||
    from !== null && !calendar(from) || to !== null && !calendar(to) || from !== null && to !== null && from > to
  return invalid ? { vessel: null, type: null, status: null, from: null, to: null, invalid }
    : { vessel, type: type as RegisterType | null, status: status as Status | null, from, to, invalid }
}
export function registerHref(route: Omit<RegisterRoute, 'invalid'>): string {
  const params = new URLSearchParams()
  for (const key of keys) { const value = route[key as keyof typeof route]; if (value) params.set(key, value) }
  return '/app/safety-register' + (params.size ? '?' + params.toString() : '')
}
const inside = /^\/app\/safety-register(?:\/|$|\?)/
const say = (t: Copy, key: string) => (t as Record<string, string>)[key]
const typeName = (t: Copy, type: RegisterType) => say(t, 't_' + type)
const stateName = (t: Copy, state: string) => say(t, 's_' + state) ?? state
const fill = (template: string, values: Record<string, string | number>) => template.replace(/\{\{(\w+)\}\}/g, (_, k: string) => String(values[k] ?? ''))
const tone = (r: RegisterRow) => r.overdue ? 'danger' : isClosed(r) ? 'neutral' : ['DRAFT', 'RETURNED'].includes(r.state) ? 'unknown' : 'info'

function ReadState({ t, failed, onRetry }: { t: Copy; failed: ApiError | null; onRetry: () => void }) {
  if (!failed) return <StateMessage kind="loading" title={t.loading}/>
  if (failed.status === 403) return <StateMessage kind="denied" title={t.denied}>{t.deniedText}</StateMessage>
  if (failed.status === 404) return <StateMessage kind="not-found" title={t.notFound}/>
  if (failed.status === 0) return <StateMessage kind="offline" title={t.offline} actions={<Button variant="outline" onClick={onRetry}>{t.retry}</Button>}>{t.offlineText}</StateMessage>
  return <StateMessage kind="error" title={t.readFailed} supportCode={failed.code} actions={<Button variant="outline" onClick={onRetry}>{t.retry}</Button>}>{t.readFailedText}</StateMessage>
}

export function SafetyRegisterWorkspace() {
  const [language, setLanguage] = useAppLanguage(), t = safetyRegisterCopy[language], [route, go] = usePageRoute(inside, readRegisterRoute)
  const [user, setUser] = useState<Session | null>(null), [loaded, setLoaded] = useState<{ key: string; data: SafetyRegister } | null>(null)
  const [failed, setFailed] = useState<{ key: string; error: ApiError } | null>(null), [attempt, setAttempt] = useState(0), [query, setQuery] = useGridQueryState()
  useEffect(() => { document.title = `POSEIDON · ${t.title}` }, [t.title])
  useEffect(() => {
    const controller = new AbortController()
    readSession(controller.signal).then(who => { if (!controller.signal.aborted) setUser(who) }).catch(() => { /* The chrome stays signed-out; the page shows its own read failure. */ })
    return () => controller.abort()
  }, [attempt])
  const queryKey = route.invalid ? null : `${route.vessel}|${route.from}|${route.to}|${attempt}`
  useEffect(() => {
    if (queryKey === null) return
    const controller = new AbortController(), signal = controller.signal
    readSafetyRegister({ vessel: route.vessel, from: route.from, to: route.to }, signal)
      .then(data => { if (!signal.aborted) setLoaded({ key: queryKey, data }) })
      .catch(error => { if (!signal.aborted) setFailed({ key: queryKey, error: error instanceof ApiError ? error : new ApiError(0, 'network') }) })
    return () => controller.abort()
  }, [queryKey, route.vessel, route.from, route.to])
  // A list read for another filter is never shown while the chosen one is read.
  const data = loaded?.key === queryKey ? loaded.data : null, error = failed?.key === queryKey ? failed.error : null
  const base = { vessel: route.vessel, type: route.type, status: route.status, from: route.from, to: route.to }
  const set = (patch: Partial<typeof base>) => go(withGridQuery(registerHref({ ...base, ...patch })))
  const matches = (r: RegisterRow) => route.status === null || (route.status === 'closed') === isClosed(r)
  const filtered = data?.items.filter(matches) ?? []
  const rows = filtered.filter(r => route.type === null || r.type === route.type)
  const vesselName = route.vessel ? data?.vessels.find(v => v.id === route.vessel)?.name ?? route.vessel : null
  const text = (key: string, header: string, value: (r: RegisterRow) => string | null, cell?: (r: RegisterRow) => ReactNode): GridColumn<RegisterRow> => ({ key, header, value: r => value(r) ?? '', cell: cell ?? (r => value(r) ?? '—'), sortable: true })
  const columns: GridColumn<RegisterRow>[] = [
    text('title', t.record, r => `${r.title ?? ''} ${r.reference ?? ''}`, r => <span className="sr-record"><span className="sr-title">{r.title || t.untitled}</span><span className="sr-ref">{r.reference ?? '—'}</span></span>),
    { ...text('type', t.types, r => r.type, r => <span className="sr-kind" data-type={r.type}>{typeName(t, r.type)}</span>) },
    text('vessel', t.vessel, r => r.vesselName ?? t.fleetWide),
    { keep: true, ...text('state', t.state, r => r.state, r => <Badge tone={tone(r)} data-state={r.state}>{stateName(t, r.state)}</Badge>), filter: occurring(rows, r => r.state, v => stateName(t, v)) },
    text('due', t.dueDate, r => r.dueDate, r => <>{r.dueDate ? showDay(language, r.dueDate) : '—'}{r.overdue && <> <Badge tone="danger">{t.overdue}</Badge></>}</>),
    text('recorded', t.recordedAt, r => r.recordedAt, r => formatInstant(r.recordedAt)),
  ]
  // A row opens the record on its own screen, where every step stays.
  const open = (r: RegisterRow) => { const href = recordHref(r); if (href) go(href) }
  const named = (state: string) => data ? data.sources.filter(s => s.state === state).map(s => typeName(t, s.type)).join(', ') : ''
  const truncated = data ? data.sources.filter(s => s.truncated).map(s => typeName(t, s.type)).join(', ') : ''
  return <div className="product-shell enterprise-shell">
    <EnterpriseChrome session={user} vessel={route.vessel} language={language} onLanguageChange={setLanguage} onNavigate={go} title={t.title} mainId="safety-register-main"/>
    <main id="safety-register-main" tabIndex={-1} className="sr-page" data-testid="safety-register">
      <ListHeader language={language} title={t.title} description={t.description} context={<span>{vesselName ?? t.allFleet}</span>} onRefresh={() => setAttempt(n => n + 1)}/>
      {route.invalid ? <StateMessage kind="not-found" title={t.invalidAddress} actions={<Button variant="outline" onClick={() => go('/app/safety-register')}>{t.clear}</Button>}>{t.invalidAddressText}</StateMessage>
        : error ? <ReadState t={t} failed={error} onRetry={() => setAttempt(n => n + 1)}/>
        : !data ? <ReadState t={t} failed={null} onRetry={() => setAttempt(n => n + 1)}/>
        : <section className="sr-list" aria-label={t.title}>
          <div className="sr-types" role="group" aria-label={t.types}>
            <Button variant={route.type === null ? 'default' : 'outline'} size="sm" aria-pressed={route.type === null} onClick={() => set({ type: null })}>
              {t.all} <span className="sr-count">{filtered.length}</span></Button>
            {data.sources.map(s => {
              const count = filtered.filter(r => r.type === s.type).length
              const badge = s.state === 'ACCESS_REQUIRED' ? t.noAccess : s.state === 'UNKNOWN' ? t.unknownCount : s.truncated ? `${count}+` : String(count)
              return <Button key={s.type} variant={route.type === s.type ? 'default' : 'outline'} size="sm" aria-pressed={route.type === s.type} data-source={s.state}
                disabled={s.state === 'ACCESS_REQUIRED'} onClick={() => set({ type: s.type })}>{typeName(t, s.type)} <span className="sr-count">{badge}</span></Button>
            })}
          </div>
          {data.sources.some(s => s.state === 'UNKNOWN') && <StateMessage kind="error" title={t.unknownTitle}>{fill(t.unknownText, { types: named('UNKNOWN') })}</StateMessage>}
          <EntityGrid id="safety-register" label={t.title} language={language} rows={rows} columns={columns} rowKey={r => r.type + r.id} rowLabel={r => r.title || r.reference || typeName(t, r.type)} selection="single" query={query} onQueryChange={setQuery}
            searchPlaceholder={t.searchPlaceholder} onOpen={open} exportName="safety-register" emptyText={<><strong>{t.empty}</strong> {t.emptyText}</>}
            scope={<div className="grid-filters">
              <label>{t.vessel} <select aria-label={t.vessel} value={route.vessel ?? ''} onChange={e => set({ vessel: e.target.value || null })}>
                <option value="">{t.allFleet}</option>{data.vessels.map(v => <option key={v.id} value={v.id}>{v.name}</option>)}</select></label>
            </div>}
            toolbar={<div className="grid-filters">
              <label>{t.status} <select aria-label={t.status} value={route.status ?? ''} onChange={e => set({ status: (e.target.value || null) as Status | null })}>
                <option value="">{t.statusAll}</option><option value="open">{t.statusOpen}</option><option value="closed">{t.statusClosed}</option></select></label>
              <label>{t.from} <input type="date" value={route.from ?? ''} max={route.to ?? undefined} onChange={e => set({ from: e.target.value || null })}/></label>
              <label>{t.to} <input type="date" value={route.to ?? ''} min={route.from ?? undefined} onChange={e => set({ to: e.target.value || null })}/></label>
            </div>}
            commands={[{ key: 'view', kind: 'view', hidden: r => recordHref(r) === null, run: ([r]) => open(r) }]}/>
          {data.sources.some(s => s.state === 'ACCESS_REQUIRED') && <p className="sr-note">{fill(t.accessText, { types: named('ACCESS_REQUIRED') })}</p>}
          {truncated && <p className="sr-note">{fill(t.truncated, { limit: data.limit, types: truncated })}</p>}
        </section>}
    </main>
  </div>
}
