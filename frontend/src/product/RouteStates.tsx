import { useEffect, useState } from 'react'
import { localizedCopy } from '../i18n/messages'
import { useAppLanguage } from '../i18n'
import { Button } from '../components/ui/button'
import * as api from './api'
import { EnterpriseChrome, screenLabel } from './EnterpriseChrome'
import { EnterprisePageHeader, EnterprisePagination } from './EnterprisePatterns'
import { decodeTodayVessels } from './today-api'
import { isGuid } from './identifiers'
import './product.css'
import { presentTitle } from '../lib/synthetic-text'
import { navigateTo, replaceTo } from './app-navigation';

const copy = localizedCopy('RouteStates_copy')
type Copy = (typeof copy)[keyof typeof copy]

function useRouteSession() {
  const [user, setUser] = useState<api.Session | null | undefined>(undefined)
  useEffect(() => {
    const c = new AbortController(); let active = true
    api.session(c.signal).then(value => { if (active) setUser(value) }).catch(() => { if (active) setUser(null) })
    return () => { active = false; c.abort() }
  }, [])
  return user
}
const go = (href: string) => navigateTo(href)

/** PO-UAT U-09: an address without a screen says so; it is not reported as missing access. */
export function RouteNotFound() {
  const [language, setLanguage] = useAppLanguage(), t = copy[language], user = useRouteSession()
  useEffect(() => { document.title = `POSEIDON · ${t.notFoundTitle}` }, [t.notFoundTitle])
  return <div className="product-shell enterprise-shell">
    <EnterpriseChrome session={user ?? null} language={language} onLanguageChange={setLanguage} onNavigate={(href, committed) => { committed?.(); go(href) }} title={t.notFoundTitle} mainId="route-not-found-main"/>
    <main id="route-not-found-main" tabIndex={-1} data-testid="route-not-found">
      <EnterprisePageHeader title={t.notFoundTitle} description={t.notFoundBody}/>
      <p><a href="/app">{t.home}</a></p>
    </main>
  </div>
}

/**
 * PO-UAT U-17/U-11: a screen that exists only for one vessel, opened without one, asks for the vessel instead of
 * answering "no access". Choosing a vessel opens `target` with `{vessel}` replaced; the page then checks access itself.
 */
export function RouteVesselPicker({ screen, target }: { screen: string; target: string }) {
  const [language, setLanguage] = useAppLanguage(), t = copy[language], user = useRouteSession()
  const title = screenLabel(screen, language) ?? t.chooseVessel
  const [offset, setOffset] = useState(0), [attempt, retry] = useState(0)
  const [page, setPage] = useState<{ key: string; data?: api.Page<api.Vessel>; failed?: boolean } | null>(null)
  const allowed = !!user?.authenticated && user.canRead, key = `${offset}:${attempt}`
  useEffect(() => { document.title = `POSEIDON · ${title}` }, [title])
  useEffect(() => {
    if (!allowed) return
    const c = new AbortController(); let active = true
    api.vessels(offset, '', c.signal).then(v => decodeTodayVessels(v, offset)).then(data => { if (active) setPage({ key, data }) })
      .catch(() => { if (active) setPage({ key, failed: true }) })
    return () => { active = false; c.abort() }
  }, [allowed, offset, key])
  const current = page?.key === key ? page : null
  // QA-009: a reader with one vessel never stops at a list of one; the page opens on it (the top bar's working vessel is opened by the chrome).
  const only = current?.data && offset === 0 && !current.data.hasMore ? current.data.items.filter(row => isGuid(row.id)) : null
  const single = only?.length === 1 ? only[0].id.toLowerCase() : null
  useEffect(() => { if (single) replaceTo(target.replace('{vessel}', single)) }, [single, target])
  return <div className="product-shell enterprise-shell">
    <EnterpriseChrome session={user ?? null} language={language} onLanguageChange={setLanguage} onNavigate={(href, committed) => { committed?.(); go(href) }} title={title} mainId="route-vessel-picker-main"/>
    <main id="route-vessel-picker-main" tabIndex={-1} data-testid="route-vessel-picker" data-screen={screen}>
      <EnterprisePageHeader title={title} description={t.chooseVesselBody}/>
      {/* DESIGN-01: the page header no longer renders an eyebrow; the picker keeps its instruction as the list heading. */}
      <h2 className="route-vessel-picker-title">{t.chooseVessel}</h2>
      <PickerBody t={t} user={user} allowed={allowed} current={current} target={target} onRetry={() => retry(n => n + 1)}/>
      {current?.data && (offset > 0 || current.data.hasMore) && <EnterprisePagination label={t.vesselList} previous={t.previous} next={t.next}
        previousDisabled={offset === 0} nextDisabled={!current.data.hasMore} onPrevious={() => setOffset(v => Math.max(0, v - 25))} onNext={() => setOffset(v => v + 25)}/>}
    </main>
  </div>
}

function PickerBody({ t, user, allowed, current, target, onRetry }: { t: Copy; user: api.Session | null | undefined; allowed: boolean; target: string; onRetry: () => void
  current: { data?: api.Page<api.Vessel>; failed?: boolean } | null }) {
  // U-24: while the session or the list is loading the page says so; access is judged only after the answer.
  if (user === undefined || allowed && !current) return <p role="status">{t.loading}</p>
  if (user === null || current?.failed) return <div role="alert"><p>{t.loadError}</p><Button variant="outline" onClick={onRetry}>{t.retry}</Button></div>
  if (!allowed) return <p role="alert">{t.denied}</p>
  const rows = current!.data!.items.filter(row => isGuid(row.id))
  if (rows.length === 0) return <p role="status">{t.noVessels}</p>
  return <nav aria-label={t.vesselList}><ul className="route-vessel-list">
    {rows.map(row => <li key={row.id}><a href={target.replace('{vessel}', row.id.toLowerCase())}>{row.code} · {presentTitle(row.name)}</a></li>)}
  </ul></nav>
}
