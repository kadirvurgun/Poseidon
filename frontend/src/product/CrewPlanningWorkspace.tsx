import { useCallback, useEffect, useMemo, useState } from 'react'
import { localizedCopy, localizedText } from '../i18n/messages'
import { useAppLanguage, type Locale } from '../i18n'
import { EntityGrid, useGridQueryState, type GridColumn } from '../components/patterns'
import { operationCopy } from './OperationGrid'
import type { Vessel } from './directory-contract'
import { Button } from '../components/ui/button'
import { EnterpriseChrome } from './EnterpriseChrome'
import { EnterpriseActions, EnterprisePageHeader } from './EnterprisePatterns'
import { session as readSession, vessels as readVessels, type Session } from './api'
import { calendar } from './date-validation'
import { isGuid } from './identifiers'
import { useOnline } from './UatWorkspace'
import { HrNotice, HrState, useHrCommand, useHrData } from './hr-shared'
import { crewPlanningKeys, type CrewPlanningKey } from './crew-planning-api'
import { planningCopy, type Ctx, type PlanCopy } from './crew-planning-shared'
import { CompetenceManagement, CompetencePool } from './CrewCompetenceViews'
import { Fatigue, Watchkeeping } from './CrewDutyViews'
import { CrewEligibilityView, EmergencyRolesView, OcimfView, RotationView } from './CrewReadinessViews'
import { CrewCompetenceOverview } from './CrewCompetenceOverview'
import './hr.css'
import { navigateTo } from './app-navigation';
import { CheckedForm } from './checked-form'

// SCREENS-CREW: shell of the 13.05 crew and competence screens. The address holds only the screen, the vessel or record id and dates.
// The server evaluates every reason; no screen here approves a person, gives a fitness result or ranks people.
const titles: Record<CrewPlanningKey, string> = Object.fromEntries(crewPlanningKeys.map((key, i) => [key, key === 'crew-competence' ? 'pairs.m_13a0000000000005' : `pairs.m_5300a0b00000000${i + 1}`])) as Record<CrewPlanningKey, string>
const oneDay: readonly CrewPlanningKey[] = ['ocimf-crew-matrix'], undated: readonly CrewPlanningKey[] = ['competency-pool', 'crew-rotation-planner']

export type PlanningRoute = { id: string; from: string; to: string; invalid: boolean }
export function readPlanningRoute(screen: CrewPlanningKey, href: string): PlanningRoute {
  const url = new URL(href, 'http://local'), q = url.searchParams, rest = url.pathname.replace(/\/$/, '').slice(`/app/${screen}`.length + 1)
  const id = isGuid(rest) ? rest.toLowerCase() : screen === 'competency-pool' && rest === 'new' ? 'new' : ''
  const keys = [...q.keys()], allowed = undated.includes(screen) ? [] : oneDay.includes(screen) ? ['date'] : ['from', 'to']
  const from = q.get(oneDay.includes(screen) ? 'date' : 'from') ?? '', to = oneDay.includes(screen) ? from : q.get('to') ?? ''
  const invalid = rest !== '' && id === '' || keys.some(k => !allowed.includes(k) || q.getAll(k).length !== 1) || (from === '') !== (to === '') || from !== '' && (!calendar(from) || !calendar(to) || to < from) || !id && from !== ''
  return { id, from, to, invalid }
}

export function CrewPlanningWorkspace({ screen }: { screen: CrewPlanningKey }) {
  const [lang, setLanguage] = useAppLanguage(), t = useMemo(() => planningCopy(lang), [lang]), title = localizedText(lang, titles[screen])
  const base = `/app/${screen}`, pool = screen === 'competency-pool'
  const [route, setRoute] = useState(() => readPlanningRoute(screen, window.location.href))
  const [user, setUser] = useState<Session | null>(null), [reload, setReload] = useState(0), [attempt, setAttempt] = useState(0)
  const offline = useOnline(), refresh = useCallback(() => setReload(x => x + 1), [])
  const go = useCallback((href: string) => { history.pushState(null, '', href); setRoute(readPlanningRoute(screen, window.location.href)); refresh() }, [refresh, screen])
  const onDone = useCallback((id: string, to?: (id: string) => string) => { if (to) go(to(id)); else refresh() }, [go, refresh])
  const cmd = useHrCommand(user, offline, onDone), { clear, busy } = cmd
  useEffect(() => {
    const pop = () => { setRoute(readPlanningRoute(screen, window.location.href)); refresh() }
    addEventListener('popstate', pop); return () => removeEventListener('popstate', pop)
  }, [refresh, screen])
  const move = useCallback((href: string) => {
    if (busy) return
    const path = href.split('?')[0]
    if (path !== base && !path.startsWith(base + '/')) { navigateTo(href); return }
    clear(); go(href)
  }, [base, busy, clear, go])
  const head = useHrData(`session:${attempt}`, async signal => { const s = await readSession(signal); setUser(s); return s })
  const vessel = pool || !route.id ? null : route.id
  const ctx: Ctx = { t, language: lang, vessel: vessel ?? '', window: route.from ? { from: route.from, to: route.to } : null, reload, refresh, disabled: busy || offline || cmd.notice === 'uncertain', run: cmd.run, go: move }
  const View = { 'competency-management': CompetenceManagement, watchkeeping: Watchkeeping, 'fatigue-intelligence': Fatigue, 'emergency-role-readiness': EmergencyRolesView, 'crew-eligibility': CrewEligibilityView,
    'crew-rotation-planner': RotationView, 'ocimf-crew-matrix': OcimfView, 'crew-competence': CrewCompetenceOverview, 'competency-pool': null }[screen]
  return <div className="product-shell enterprise-shell hr-workspace">
    <EnterpriseChrome session={user} vessel={vessel} language={lang} onLanguageChange={setLanguage} onNavigate={move} title={title} mainId="crew-planning-main"/>
    <main id="crew-planning-main" tabIndex={-1} aria-busy={head.loading || busy} data-testid={screen}>
      <EnterprisePageHeader eyebrow={t.eyebrow} title={title} description={(t as Record<string, string>)['intro_' + screen.replaceAll('-', '_')]} actions={<EnterpriseActions>
        {route.id && <Button variant="outline" disabled={busy} onClick={() => move(base)}>{pool ? t.back : t.otherVessel}</Button>}
        <Button variant="outline" disabled={offline || busy} onClick={refresh}>{t.refresh}</Button></EnterpriseActions>}/>
      {offline && <p role="alert" data-state="offline">{t.offline}</p>}
      <HrNotice t={t} cmd={cmd} offline={offline} reload={refresh}/>
      {route.invalid ? <p role="alert" data-state="error">{t.notFound}</p> : <HrState t={t} loading={head.loading} error={head.error} retry={() => setAttempt(x => x + 1)}/>}
      {!route.invalid && head.data && (!head.data.authenticated || !head.data.canRead) && <p role="alert" data-state="forbidden">{t.forbidden}</p>}
      {!route.invalid && head.data?.authenticated && head.data.canRead && <>
        {pool && <CompetencePool ctx={ctx} id={route.id}/>}
        {!pool && !vessel && <VesselChoice ctx={ctx} base={base}/>}
        {vessel && !undated.includes(screen) && <Dates key={route.from + route.to} t={t} single={oneDay.includes(screen)} from={route.from} to={route.to} disabled={busy}
          onSubmit={(from, to) => move(`${base}/${vessel}?${oneDay.includes(screen) ? `date=${from}` : `from=${from}&to=${to}`}`)}/>}
        {vessel && View && <View key={vessel} ctx={ctx}/>}</>}
    </main>
  </div>
}

const registryCopy = localizedCopy('VesselRegistryWorkspace_tsx_copy')

// OP-03: the vessel step is a grid of the reader's vessels (sort, filter, export, open) instead of a link list; the planning views
// themselves stay per vessel because every result is evaluated for one vessel. At most eight pages are read.
function VesselChoice({ ctx, base }: { ctx: Ctx; base: string }) {
  const { t, go, reload, refresh, language } = ctx, o = operationCopy(language as Locale), r = registryCopy[language as Locale]
  const kindName = (kind: string) => kind === 'Tug' ? r.kindTug : r.kindShip
  const [query, setQuery] = useGridQueryState()
  const { data, error, loading } = useHrData(`vessels:${reload}`, async signal => {
    const items: Vessel[] = []; let page = await readVessels(0, '', signal), pages = 1; items.push(...page.items)
    while (page.hasMore && pages < 8) { page = await readVessels(items.length, '', signal); items.push(...page.items); pages++ }
    return { items, truncated: page.hasMore }
  })
  const columns = useMemo<GridColumn<Vessel>[]>(() => [
    { key: 'vessel', header: o.vessel, value: v => `${v.code} · ${v.name}`, sortable: true },
    { key: 'kind', header: r.colKind, value: v => v.kind, cell: v => kindName(v.kind), filter: { kind: 'select', options: [...new Set((data?.items ?? []).map(v => v.kind))].map(k => ({ value: k, label: kindName(k) })) } },
  ], [o, r, data]) // eslint-disable-line react-hooks/exhaustive-deps
  if (!data) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  return <section aria-label={t.pickVessel}><h2>{t.pickVessel}</h2>
    {data.truncated && <p role="note" data-state="truncated">{o.truncated.replace('{{count}}', String(data.items.length))}</p>}
    <EntityGrid id="crew-planning-vessels" label={t.pickVessel} mode="client" columns={columns} rows={data.items} rowKey={v => v.id} rowLabel={v => `${v.code} ${v.name}`}
      query={query} onQueryChange={setQuery} selection="single" onOpen={v => go(`${base}/${v.id}`)} exportName="vessels" emptyText={t.empty}
      commands={[{ key: 'view', kind: 'view', run: picked => go(`${base}/${picked[0].id}`) }]} language={language as Locale}/>
  </section>
}

// Empty dates mean the server's own default; the result always shows the dates that were really used.
function Dates({ t, single, from, to, disabled, onSubmit }: { t: PlanCopy; single: boolean; from: string; to: string; disabled: boolean; onSubmit: (from: string, to: string) => void }) {
  const [start, setStart] = useState(from), [end, setEnd] = useState(to), last = single ? start : end
  const valid = calendar(start) && calendar(last) && last >= start
  // UXF-10: Apply stays open; an empty or reversed window is named on Apply and nothing changes.
  return <CheckedForm className="hr-filters" aria-label={single ? t.matrixDate : t.dates} onSubmit={e => { e.preventDefault(); if (valid) onSubmit(start, last) }}
    extra={[start !== '' && last !== '' && !valid && { fieldId: single ? 'planning-from' : 'planning-to', label: single ? t.matrixDate : t.to, message: t.windowInvalid }]}>
    <label htmlFor="planning-from">{single ? t.matrixDate : t.from}</label><input id="planning-from" type="date" required value={start} onChange={e => setStart(e.target.value)}/>
    {!single && <><label htmlFor="planning-to">{t.to}</label><input id="planning-to" type="date" required value={end} onChange={e => setEnd(e.target.value)}/></>}
    {start !== '' && last !== '' && !valid && <p role="alert">{t.windowInvalid}</p>}
    <div><Button type="submit" variant="outline" disabled={disabled}>{t.apply}</Button></div>
  </CheckedForm>
}
