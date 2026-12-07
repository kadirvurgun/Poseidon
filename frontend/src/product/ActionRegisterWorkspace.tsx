import { useEffect, useState } from 'react'
import { useAppLanguage } from '../i18n'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { EnterprisePageHeader, EnterpriseToolbar } from './EnterprisePatterns'
import { EnterpriseChrome } from './EnterpriseChrome'
import { ApiError, session as readSession, vessels as listVessels, type Session } from './api'
import { isGuid } from './identifiers'
import { usePageRoute } from './follow-up-view'
import { actionStates, readActionRegister, type ActionRegister } from './ideas-risk-api'
import { ReadState, showDay, StatusBadge, ideasRiskCopy, word } from './ideas-risk-view'

// action-plan (KayitListe; v6 INC, PO UAT 05.12.2026 U-01): corrective and preventive actions of one vessel across its safety events. Read-only:
// completing, verifying and judging an action stay steps of a person inside its event; this list only leads there.
type Route = { vessel: string | null; state: string | null; invalid: boolean }
export function readActionRoute(location: { pathname: string; search: string }): Route {
  const params = new URLSearchParams(location.search), vessel = params.get('vessel')?.toLowerCase() ?? null, state = params.get('state')
  const invalid = !/^\/app\/action-plan\/?$/.test(location.pathname) || [...params.keys()].some(k => !['vessel', 'state'].includes(k) || params.getAll(k).length > 1) ||
    vessel !== null && !isGuid(vessel) || state !== null && !(actionStates as readonly string[]).includes(state)
  return { vessel: invalid ? null : vessel, state: invalid ? null : state, invalid }
}
const inside = /^\/app\/action-plan(?:\/|$|\?)/
const href = (vessel: string, state: string | null = null) => `/app/action-plan?vessel=${vessel}${state ? `&state=${state}` : ''}`

export function ActionRegisterWorkspace() {
  const [language, setLanguage] = useAppLanguage(), t = ideasRiskCopy[language], [route, go] = usePageRoute(inside, readActionRoute), title = t.actionRegister
  const [user, setUser] = useState<Session | null>(null), [loaded, setData] = useState<ActionRegister | null>(null), [choices, setChoices] = useState<{ id: string; name: string }[] | null>(null)
  const [failed, setFailed] = useState<ApiError | null>(null), [attempt, setAttempt] = useState(0)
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
    Promise.all([route.vessel ? readActionRegister(route.vessel, signal) : Promise.resolve(null), route.vessel ? Promise.resolve(null) : listVessels(0, '', signal)])
      .then(([register, list]) => { if (signal.aborted) return; setFailed(null); setData(register); setChoices(list ? list.items.map(v => ({ id: v.id, name: v.name })) : null) })
      .catch(error => { if (!signal.aborted) setFailed(error instanceof ApiError ? error : new ApiError(0, 'network')) })
    return () => controller.abort()
  }, [route.invalid, route.vessel, attempt])
  // A register of another vessel is never shown while the chosen one is read.
  const data = loaded && loaded.vesselId === route.vessel ? loaded : null
  const rows = data?.items.filter(a => route.state === null || a.state === route.state) ?? []
  // DESIGN-D4: the shared shell wrapper (layout, rail and U-12 table rules apply only inside .product-shell/.enterprise-shell).
  return <div className="product-shell enterprise-shell">
    <EnterpriseChrome session={user} vessel={route.vessel} language={language} onLanguageChange={setLanguage} onNavigate={go} title={title} mainId="action-register-main"/>
    <main id="action-register-main" tabIndex={-1} className="ir-page" data-testid="action-plan">
      <EnterprisePageHeader eyebrow={t.safetyEyebrow} title={title} description={t.actionRegisterText}/>
      {route.invalid ? <StateMessage kind="not-found" title={t.invalidAddress}>{t.invalidAddressText}</StateMessage>
        : failed ? <ReadState t={t} failed={failed} onRetry={() => setAttempt(n => n + 1)}/>
        : !route.vessel ? (choices === null ? <ReadState t={t} failed={null} onRetry={() => setAttempt(n => n + 1)}/> : <section className="ir-panel" aria-label={t.chooseVessel}><h2>{t.chooseVessel}</h2>
            <ul className="ir-list">{choices.map(v => <li key={v.id}><Button variant="link" onClick={() => go(href(v.id))}>{v.name}</Button></li>)}</ul></section>)
        : !data ? <ReadState t={t} failed={null} onRetry={() => setAttempt(n => n + 1)}/>
        : <section className="ir-panel" aria-label={t.actionRegister}>
          <EnterpriseToolbar className="ir-filters" aria-label={t.filters}>
            <label>{t.state} <select value={route.state ?? ''} onChange={e => go(href(route.vessel!, e.target.value || null))}><option value="">{t.all}</option>
              {actionStates.map(s => <option key={s} value={s}>{word(t, 'as_', s)}</option>)}</select></label>
            <span>{t.overdueCount}: <strong>{data.items.filter(a => a.overdue).length}</strong></span>
          </EnterpriseToolbar>
          {rows.length === 0 ? <StateMessage kind="empty" title={data.items.length ? t.noMatch : t.noActions}>{t.noActionsText}</StateMessage>
            : <table className="ir-table"><thead><tr><th scope="col">{t.event}</th><th scope="col">{t.category}</th><th scope="col">{t.actionKind}</th><th scope="col">{t.titleField}</th>
              <th scope="col">{t.dueDate}</th><th scope="col">{t.state}</th><th scope="col">{t.effectiveness}</th></tr></thead>
              <tbody>{rows.map(a => <tr key={a.id} data-overdue={a.overdue}>
                <td><Button variant="link" onClick={() => go(`/app/safety-events?vessel=${data.vesselId}&event=${a.eventId}`)}>{a.eventNo}</Button></td>
                <td>{word(t, 'cat_', a.eventCategory)}</td><td>{word(t, 'ak_', a.kind)}</td><td>{a.title}</td>
                <td>{showDay(language, a.dueDate)}{a.overdue && <> <StatusBadge t={t} prefix="rs_" code="OVERDUE"/></>}</td>
                <td><StatusBadge t={t} prefix="as_" code={a.state}/></td><td><StatusBadge t={t} prefix="ef_" code={a.effectiveness}/></td></tr>)}</tbody></table>}
          {data.hasMore && <p className="ir-note">{t.newestOnly}</p>}
          <p className="ir-note">{t.actionRegisterNote}</p>
        </section>}
    </main>
  </div>
}
