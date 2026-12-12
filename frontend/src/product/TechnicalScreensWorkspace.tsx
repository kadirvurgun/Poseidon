import { useCallback, useEffect, useState } from 'react'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedText } from '../i18n/messages'
import { Button } from '../components/ui/button'
import { EnterprisePageHeader } from './EnterprisePatterns'
import { EnterpriseChrome } from './EnterpriseChrome'
import { ApiError, session as readSession, vessels as readVessels, type Session, type Vessel } from './api'
import { isGuid } from './identifiers'
import { AssetReliabilityScreen, EquipmentCardScreen, JobPoolScreen, MaintenanceHistoryScreen, MeasurementsScreen, TechnicalReadinessScreen } from './TechnicalMaintenanceScreens'
import { AssetScanScreen } from './AssetScanScreen'
import { OrdersScreen, ReliabilityScreen, SparesScreen } from './TechnicalSupplyScreens'
import { copyOf, word, type Go } from './technical-screens-view'
import { problemText } from './request-problem'
import { navigateTo } from './app-navigation';
import { TechnicalFleet, technicalFleetScreens, type TechnicalFleetScreen } from './TechnicalFleetScreens'
import { operationCopy } from './OperationGrid'

// 13.05 "Teknik ve PMS" screens. Each screen opens at its 13.05 Screen ID: /app/<screen-id>[/<vessel>]. The equipment card is a
// detail screen (13.05 "Menüde: Hayır") and is opened from equipment rows with ?id=<equipment>.
const titles = { 'technical-workspace': 'pairs.m_1305000000000001', 'job-pool': 'pairs.m_1305000000000002', 'maintenance-history': 'pairs.m_1305000000000003',
  'equipment-component-profile': 'pairs.m_1305000000000004', 'running-hours-meter': 'pairs.m_1305000000000005', 'spare-parts-catalog': 'pairs.m_1305000000000006',
  'inventory-stock': 'pairs.m_1305000000000007', 'condition-monitoring': 'pairs.m_1305000000000008', 'supplier-order-tracking': 'pairs.m_1305000000000009',
  'asset-reliability': 'pairs.m_130500000000000a', 'reliability-analytics': 'pairs.m_130500000000000b', 'qr-asset-scan': 'pairs.m_13a0000000000004' } as const
export type TechnicalScreen = keyof typeof titles
export type TechnicalScreenRoute = { screen: TechnicalScreen; vessel: string | null; id: string | null; invalid: boolean }
const pattern = /^\/app\/(technical-workspace|job-pool|maintenance-history|equipment-component-profile|running-hours-meter|spare-parts-catalog|inventory-stock|condition-monitoring|supplier-order-tracking|asset-reliability|reliability-analytics|qr-asset-scan)(?:\/([^/]+))?\/?$/
export function readTechnicalScreenRoute(pathname: string, search = ''): TechnicalScreenRoute {
  const match = pattern.exec(pathname), params = new URLSearchParams(search)
  if (!match) return { screen: 'technical-workspace', vessel: null, id: null, invalid: true }
  const screen = match[1] as TechnicalScreen, vessel = match[2]?.toLowerCase() ?? null, id = params.get('id')?.toLowerCase() ?? null
  const invalid = vessel !== null && !isGuid(vessel) || [...params.keys()].some(k => k !== 'id') || params.getAll('id').length > 1 || id !== null && (screen !== 'equipment-component-profile' && screen !== 'job-pool' || !vessel || !isGuid(id))
  return invalid ? { screen, vessel: null, id: null, invalid } : { screen, vessel, id, invalid }
}
const here = () => readTechnicalScreenRoute(window.location.pathname, window.location.search)

export function TechnicalScreensWorkspace() {
  const [language, setLanguage] = useAppLanguage()
  const [route, setRoute] = useState(here)
  useEffect(() => { const pop = () => setRoute(here()); window.addEventListener('popstate', pop); return () => window.removeEventListener('popstate', pop) }, [])
  const navigate = useCallback((target: string) => {
    if (target !== '/app' && !target.startsWith('/app/') || /[\\\p{Cc}]/u.test(target)) return
    if (pattern.test(target.split('?')[0])) { window.history.pushState(null, '', target); setRoute(here()) }
    else navigateTo(target)
  }, [])
  return <Surface key={`${route.screen}/${route.vessel ?? ''}/${route.id ?? ''}`} route={route} language={language} onLanguage={setLanguage} go={navigate}/>
}

function Surface({ route, language, onLanguage, go }: { route: TechnicalScreenRoute; language: Locale; onLanguage: (value: Locale) => void; go: Go }) {
  const { screen, vessel, id, invalid } = route, x = copyOf(language), title = localizedText(language, titles[screen]), fleet = technicalFleetScreens.includes(screen)
  const [loaded, setLoaded] = useState<{ user: Session; vessels?: Vessel[] } | null>(null), [failed, setFailed] = useState<ApiError | null>(null), [attempt, setAttempt] = useState(0)
  const [offline, setOffline] = useState(() => navigator.onLine === false)
  useEffect(() => { const on = () => setOffline(false), off = () => setOffline(true); window.addEventListener('online', on); window.addEventListener('offline', off)
    return () => { window.removeEventListener('online', on); window.removeEventListener('offline', off) } }, [])
  useEffect(() => { document.title = `POSEIDON · ${title}` }, [title])
  useEffect(() => {
    const controller = new AbortController()
    ;(async () => {
      const user = await readSession(controller.signal)
      // OP-02: the technical lists open on every vessel in scope; only the per-vessel views still ask for a vessel.
      return vessel || fleet ? { user } : { user, vessels: (await readVessels(0, '', controller.signal)).items }
    })().then(value => { if (!controller.signal.aborted) { setFailed(null); setLoaded(value) } })
      .catch(error => { if (!controller.signal.aborted) setFailed(error instanceof ApiError ? error : new ApiError(0, 'network')) })
    return () => controller.abort()
  }, [vessel, attempt, fleet])
  const props = vessel ? { vessel, x, go } : null
  return <div className="product-shell enterprise-shell technical-workspace">
    <EnterpriseChrome session={loaded?.user ?? null} vessel={vessel} language={language} onLanguageChange={onLanguage} onNavigate={go} title={title} mainId="technical-screen-main"/>
    <main id="technical-screen-main" tabIndex={-1} data-testid={screen}>
      <EnterprisePageHeader eyebrow={x.t.eyebrow} title={title} description={<span className="technical-note">{word(x.s, 'notice_', screen)}</span>}
        actions={vessel || fleet ? <Button variant="outline" disabled={offline} onClick={() => setAttempt(n => n + 1)}>{x.t.refresh}</Button> : undefined}/>
      {vessel && fleet && !invalid && <p><Button variant="link" onClick={() => go(`/app/${screen}`)}>{operationCopy(language).backToAll}</Button></p>}
      {offline && <div className="technical-banner" role="status"><p>{x.t.offlineStale}</p></div>}
      {invalid ? <p role="alert">{x.t.invalidRoute}</p>
        : failed ? <div role="alert" className="technical-banner"><p>{failed.status === 403 ? x.t.forbidden : failed.status === 0 ? x.t.offline : problemText(failed, x.t.error)}</p>
            <Button variant="outline" onClick={() => setAttempt(n => n + 1)}>{x.t.reload}</Button></div>
        : !loaded ? <p role="status">{x.t.loading}</p>
        : !props && fleet ? <TechnicalFleet key={attempt} screen={screen as TechnicalFleetScreen} x={x} go={go}/>
        : !props ? <section className="technical-panel"><p>{x.t.chooseVessel}</p>{!loaded.vessels?.length ? <p role="status">{x.t.noVessels}</p> :
            <ul className="technical-list">{loaded.vessels.map(v => <li key={v.id}><Button variant="link" onClick={() => go(`/app/${screen}/${v.id}`)}>{v.code} · {v.name}</Button></li>)}</ul>}</section>
        : <div key={attempt}>{screen === 'technical-workspace' ? <TechnicalReadinessScreen {...props}/> : screen === 'job-pool' ? <JobPoolScreen {...props} id={id}/>
          : screen === 'maintenance-history' ? <MaintenanceHistoryScreen {...props}/> : screen === 'equipment-component-profile' ? <EquipmentCardScreen {...props} id={id}/>
          : screen === 'running-hours-meter' ? <MeasurementsScreen {...props} counters/> : screen === 'condition-monitoring' ? <MeasurementsScreen {...props} counters={false}/>
          : screen === 'spare-parts-catalog' ? <SparesScreen {...props} stock={false}/> : screen === 'inventory-stock' ? <SparesScreen {...props} stock/>
          : screen === 'supplier-order-tracking' ? <OrdersScreen {...props}/> : screen === 'asset-reliability' ? <AssetReliabilityScreen {...props}/> : screen === 'qr-asset-scan' ? <AssetScanScreen {...props}/> : <ReliabilityScreen {...props}/>}</div>}
    </main>
  </div>
}
