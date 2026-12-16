import { useCallback, useEffect, useState } from 'react'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedText } from '../i18n/messages'
import { Button } from '../components/ui/button'
import { ListHeader } from './ListHeader';
import { EnterpriseChrome } from './EnterpriseChrome'
import { ApiError, session as readSession, vessels as readVessels, type Session, type Vessel } from './api'
import { isGuid } from './identifiers'
import { operationCopy } from './OperationGrid'
import { isGridKey } from './operation-record-route'
import { BarrierScreen, ControlStatusScreen, EffectivenessScreen, FleetSafetyScreen, MyImpactScreen } from './SafetyInsightScreens'
import { EmergencyReadinessScreen, SafetyInboxScreen, SafetyWorkFleetScreen, SafetyWorkScreen } from './SafetyWorkScreens'
import { safetyCopyOf } from './safety-screens-view'
import { word, type Go } from './technical-screens-view'
import { problemText } from './request-problem'
import { navigateTo } from './app-navigation';

// 13.05 "Emniyet, Risk ve Acil Durum" screens. Each opens at its 13.05 Screen ID: /app/<screen-id>[/<vessel>]. Management of change writes
// records and has its own workspace. control-effectiveness is a detail screen (13.05 "Menüde: Hayır") opened from the barrier screen.
const titles = { 'safety-inbox': 'pairs.m_1305000000000101', 'safety-workspace': 'pairs.m_1305000000000102', 'safety-command': 'pairs.m_1305000000000103', 'dpa-bridge': 'pairs.m_1305000000000104',
  'masters-command': 'pairs.m_1305000000000105', 'emergency-readiness': 'pairs.m_1305000000000107', 'safety-barrier-health': 'pairs.m_1305000000000108', 'safety-intelligence': 'pairs.m_1305000000000109',
  'safety-performance': 'pairs.m_130500000000010a', 'fleet-control-tower': 'pairs.m_130500000000010b', 'fleet-risk-clusters': 'pairs.m_130500000000010c', 'fleet-learning': 'pairs.m_130500000000010d',
  'my-safety-impact': 'pairs.m_130500000000010e', 'control-effectiveness': 'pairs.m_130500000000010f' } as const
export type SafetyScreen = keyof typeof titles
// These read the reader's whole server-side scope; a vessel in their address is refused instead of being ignored.
const fleetWide: readonly SafetyScreen[] = ['safety-performance', 'fleet-control-tower', 'fleet-risk-clusters', 'fleet-learning', 'my-safety-impact']
// These keep the query of their grid in the address; every other parameter is refused.
const gridScreens: readonly SafetyScreen[] = ['safety-inbox', 'safety-barrier-health', 'safety-intelligence', 'fleet-control-tower', 'my-safety-impact', 'safety-command', 'dpa-bridge', 'masters-command', 'control-effectiveness']
// These open on every vessel of the reader; a vessel in the address opens the same page for that vessel.
const everyVessel: readonly SafetyScreen[] = ['safety-inbox', 'safety-barrier-health', 'safety-intelligence', 'safety-command', 'dpa-bridge', 'masters-command', 'control-effectiveness']
export type SafetyScreenRoute = { screen: SafetyScreen; vessel: string | null; invalid: boolean }
const pattern = /^\/app\/([a-z-]+)(?:\/([^/]+))?\/?$/
export function readSafetyScreenRoute(pathname: string, search = ''): SafetyScreenRoute | null {
  const match = pattern.exec(pathname)
  if (!match || !Object.hasOwn(titles, match[1])) return null
  const screen = match[1] as SafetyScreen, vessel = match[2]?.toLowerCase() ?? null
  const invalid = vessel !== null && (!isGuid(vessel) || fleetWide.includes(screen)) || [...new URLSearchParams(search).keys()].some(k => !isGridKey(k) || !gridScreens.includes(screen))
  return { screen, vessel: invalid ? null : vessel, invalid }
}
const here = (): SafetyScreenRoute => readSafetyScreenRoute(window.location.pathname, window.location.search) ?? { screen: 'safety-inbox', vessel: null, invalid: true }

export function SafetyScreensWorkspace() {
  const [language, setLanguage] = useAppLanguage()
  const [route, setRoute] = useState(here)
  useEffect(() => { const pop = () => setRoute(here()); window.addEventListener('popstate', pop); return () => window.removeEventListener('popstate', pop) }, [])
  const navigate = useCallback((target: string) => {
    if (target !== '/app' && !target.startsWith('/app/') || /[\\\p{Cc}]/u.test(target)) return
    if (readSafetyScreenRoute(target.split('?')[0])) { window.history.pushState(null, '', target); setRoute(here()) }
    else navigateTo(target)
  }, [])
  return <Surface key={`${route.screen}/${route.vessel ?? ''}`} route={route} language={language} onLanguage={setLanguage} go={navigate}/>
}

function Surface({ route, language, onLanguage, go }: { route: SafetyScreenRoute; language: Locale; onLanguage: (value: Locale) => void; go: Go }) {
  const { screen, vessel, invalid } = route, x = safetyCopyOf(language), title = localizedText(language, titles[screen]), fleet = fleetWide.includes(screen) || everyVessel.includes(screen)
  const [loaded, setLoaded] = useState<{ user: Session; vessels?: Vessel[] } | null>(null), [failed, setFailed] = useState<ApiError | null>(null), [attempt, setAttempt] = useState(0)
  const [offline, setOffline] = useState(() => navigator.onLine === false)
  useEffect(() => { const on = () => setOffline(false), off = () => setOffline(true); window.addEventListener('online', on); window.addEventListener('offline', off)
    return () => { window.removeEventListener('online', on); window.removeEventListener('offline', off) } }, [])
  useEffect(() => { document.title = `POSEIDON · ${title}` }, [title])
  useEffect(() => {
    const controller = new AbortController()
    ;(async () => {
      const user = await readSession(controller.signal)
      return vessel || fleet ? { user } : { user, vessels: (await readVessels(0, '', controller.signal)).items }
    })().then(value => { if (!controller.signal.aborted) { setFailed(null); setLoaded(value) } })
      .catch(error => { if (!controller.signal.aborted) setFailed(error instanceof ApiError ? error : new ApiError(0, 'network')) })
    return () => controller.abort()
  }, [vessel, fleet, attempt])
  const body = () => {
    if (screen === 'fleet-control-tower') return <ControlStatusScreen vessel={null} x={x} go={go}/>
    if (screen === 'my-safety-impact') return <MyImpactScreen x={x} go={go}/>
    if (screen === 'safety-performance' || screen === 'fleet-risk-clusters' || screen === 'fleet-learning') return <FleetSafetyScreen screen={screen} x={x} go={go}/>
    // OP-01 (docs/analysis/product-ux-gap-20261211.md §2.2): the control status opens on all vessels in scope; a vessel in the address filters it.
    if (screen === 'safety-intelligence' && !vessel) return <ControlStatusScreen vessel={null} x={x} go={go}/>
    if (screen === 'safety-inbox') return <SafetyInboxScreen vessel={vessel} x={x} go={go}/>
    if (screen === 'safety-barrier-health') return <BarrierScreen vessel={vessel} x={x} go={go}/>
    if (screen === 'control-effectiveness') return <EffectivenessScreen vessel={vessel} x={x} go={go}/>
    if (!vessel && (screen === 'safety-command' || screen === 'dpa-bridge' || screen === 'masters-command')) return <SafetyWorkFleetScreen screen={screen} x={x} go={go}/>
    if (!vessel) return <section className="technical-panel"><p>{x.t.chooseVessel}</p>{!loaded?.vessels?.length ? <p role="status">{x.t.noVessels}</p> :
      <ul className="technical-list">{loaded.vessels.map(v => <li key={v.id}><Button variant="link" onClick={() => go(`/app/${screen}/${v.id}`)}>{v.code} · {v.name}</Button></li>)}</ul>}</section>
    if (screen === 'emergency-readiness') return <EmergencyReadinessScreen vessel={vessel} x={x} go={go}/>
    if (screen === 'safety-intelligence') return <ControlStatusScreen vessel={vessel} x={x} go={go}/>
    return <SafetyWorkScreen vessel={vessel} screen={screen} x={x} go={go}/>
  }
  const confidential = everyVessel.includes(screen) && screen !== 'safety-intelligence'
  const controls = screen === 'safety-intelligence' || screen === 'fleet-control-tower'
  return <div className="product-shell enterprise-shell technical-workspace">
    <EnterpriseChrome session={loaded?.user ?? null} vessel={vessel} language={language} onLanguageChange={onLanguage} onNavigate={go} title={title} mainId="safety-screen-main"/>
    <main id="safety-screen-main" tabIndex={-1} data-testid={screen}>
      <ListHeader language={language} title={title} description={<span className="technical-note">{word(x.o, 'notice_', screen)}{controls && <> {x.o.noRating}</>}{confidential ? <> {x.o.confidentialNote}</> : null}</span>}
        note={controls ? 'controls' : confidential ? 'confidential' : undefined} context={screen === 'my-safety-impact' ? <span role="note">{x.o.ownConfidentialNote}</span> : vessel && everyVessel.includes(screen) ? <Button variant="link" onClick={() => go(`/app/${screen}`)}>{operationCopy(language).backToAll}</Button> : undefined}
        onRefresh={vessel || fleet ? () => setAttempt(n => n + 1) : undefined} refreshDisabled={offline}/>
      {offline && <div className="technical-banner" role="status"><p>{x.t.offlineStale}</p></div>}
      {invalid ? <p role="alert">{x.t.invalidRoute}</p>
        : failed ? <div role="alert" className="technical-banner"><p>{failed.status === 403 ? x.t.forbidden : failed.status === 0 ? x.t.offline : problemText(failed, x.t.error)}</p>
            <Button variant="outline" onClick={() => setAttempt(n => n + 1)}>{x.t.reload}</Button></div>
        : !loaded ? <p role="status">{x.t.loading}</p> : <div key={attempt}>{body()}</div>}
    </main>
  </div>
}
