import { useEffect, useState } from 'react'
import { useAppLanguage } from '../i18n'
import { StateMessage } from '../components/ui/state-message'
import { ListHeader } from './ListHeader'
import { EnterpriseChrome } from './EnterpriseChrome'
import { ApiError, session as readSession, type Session } from './api'
import { isGuid } from './identifiers'
import { usePageRoute } from './follow-up-view'
import { actionStates, readActionRegister, type ActionRegister } from './ideas-risk-api'
import { ReadState, showDay, StatusBadge, ideasRiskCopy, word } from './ideas-risk-view'
import { operationCopy } from './OperationGrid'
import type { GridColumn } from '../components/patterns'
import { ListGrid, occurring } from './ListGrid'
import { isGridKey, withGridQuery } from './operation-record-route'

// action-plan (KayitListe; v6 INC, PO UAT 05.12.2026 U-01): corrective and preventive actions across safety events; OP-01: all vessels in scope
// by default, one vessel with ?vessel=. Read-only:
// completing, verifying and judging an action stay steps of a person inside its event; this list only leads there.
type Route = { vessel: string | null; state: string | null; invalid: boolean }
export function readActionRoute(location: { pathname: string; search: string }): Route {
  const params = new URLSearchParams(location.search), vessel = params.get('vessel')?.toLowerCase() ?? null, state = params.get('state')
  const invalid = !/^\/app\/action-plan\/?$/.test(location.pathname) || [...params.keys()].some(k => !['vessel', 'state'].includes(k) && !isGridKey(k) || params.getAll(k).length > 1) ||
    vessel !== null && !isGuid(vessel) || state !== null && !(actionStates as readonly string[]).includes(state)
  return { vessel: invalid ? null : vessel, state: invalid ? null : state, invalid }
}
const inside = /^\/app\/action-plan(?:\/|$|\?)/
const href = (vessel: string | null, state: string | null = null) => {
  const q = new URLSearchParams(); if (vessel) q.set('vessel', vessel); if (state) q.set('state', state)
  return '/app/action-plan' + (q.size ? '?' + q.toString() : '')
}

export function ActionRegisterWorkspace() {
  const [language, setLanguage] = useAppLanguage(), t = ideasRiskCopy[language], o = operationCopy(language), [route, go] = usePageRoute(inside, readActionRoute), title = t.actionRegister
  const [user, setUser] = useState<Session | null>(null), [loaded, setData] = useState<ActionRegister | null>(null)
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
    readActionRegister(route.vessel, signal)
      .then(register => { if (signal.aborted) return; setFailed(null); setData(register) })
      .catch(error => { if (!signal.aborted) setFailed(error instanceof ApiError ? error : new ApiError(0, 'network')) })
    return () => controller.abort()
  }, [route.invalid, route.vessel, attempt])
  // A register of another vessel is never shown while the chosen one is read.
  const data = loaded && loaded.vesselId === route.vessel ? loaded : null
  const rows = data?.items.filter(a => route.state === null || a.state === route.state) ?? []
  type Row = ActionRegister['items'][number]
  const columns: GridColumn<Row>[] = [
    { key: 'title', header: t.titleField, value: a => a.title, sortable: true },
    { key: 'vessel', header: o.vessel, value: a => `${a.vesselCode} · ${a.vesselName}`, sortable: true },
    { key: 'event', header: t.event, value: a => a.eventNo, sortable: true },
    { key: 'category', header: t.category, value: a => a.eventCategory, cell: a => word(t, 'cat_', a.eventCategory), sortable: true, filter: occurring(rows, a => a.eventCategory, v => word(t, 'cat_', v)) },
    { key: 'kind', header: t.actionKind, value: a => a.kind, cell: a => word(t, 'ak_', a.kind), sortable: true, filter: occurring(rows, a => a.kind, v => word(t, 'ak_', v)) },
    { key: 'due', header: t.dueDate, value: a => a.dueDate ?? '', sortable: true, cell: a => <span data-overdue={a.overdue}>{showDay(language, a.dueDate)}{a.overdue && <> <StatusBadge t={t} prefix="rs_" code="OVERDUE"/></>}</span> },
    { key: 'state', keep: true, header: t.state, value: a => a.state, text: a => word(t, 'as_', a.state), cell: a => <StatusBadge t={t} prefix="as_" code={a.state}/>, sortable: true },
    { key: 'effectiveness', header: t.effectiveness, value: a => a.effectiveness, cell: a => <StatusBadge t={t} prefix="ef_" code={a.effectiveness}/>, sortable: true, filter: occurring(rows, a => a.effectiveness, v => word(t, 'ef_', v)) },
  ]
  // DESIGN-D4: the shared shell wrapper (layout, rail and U-12 table rules apply only inside .product-shell/.enterprise-shell).
  return <div className="product-shell enterprise-shell">
    <EnterpriseChrome session={user} vessel={route.vessel} language={language} onLanguageChange={setLanguage} onNavigate={go} title={title} mainId="action-register-main"/>
    <main id="action-register-main" tabIndex={-1} className="ir-page" data-testid="action-plan">
      <ListHeader language={language} title={title} description={`${t.actionRegisterText} ${t.actionRegisterNote}`} note="actions" onRefresh={() => setAttempt(n => n + 1)}
        context={data && <span>{t.overdueCount}: <strong>{data.items.filter(a => a.overdue).length}</strong></span>}/>
      {route.invalid ? <StateMessage kind="not-found" title={t.invalidAddress}>{t.invalidAddressText}</StateMessage>
        : failed ? <ReadState t={t} failed={failed} onRetry={() => setAttempt(n => n + 1)}/>
        : !data ? <ReadState t={t} failed={null} onRetry={() => setAttempt(n => n + 1)}/>
        : <section className="ir-list" aria-label={t.actionRegister}>
          <ListGrid id="action-plan" label={t.actionRegister} language={language} rows={rows} columns={columns} rowKey={a => a.id} rowLabel={a => `${a.title} · ${a.eventNo}`} url exportName="action-plan" toolbar={<div role="group" className="grid-filters" aria-label={t.filters}>
            <label>{o.vessel} <select aria-label={o.vessel} value={route.vessel ?? ''} onChange={e => go(withGridQuery(href(e.target.value || null, route.state)))}><option value="">{o.allVessels}</option>
              {data.vessels.map(v => <option key={v.id} value={v.id}>{v.code} · {v.name}</option>)}</select></label>
            <label>{t.state} <select aria-label={t.state} value={route.state ?? ''} onChange={e => go(withGridQuery(href(route.vessel, e.target.value || null)))}><option value="">{t.all}</option>
              {actionStates.map(s => <option key={s} value={s}>{word(t, 'as_', s)}</option>)}</select></label>
          </div>}
            onOpen={a => go(`/app/safety-events?vessel=${a.vesselId}&event=${a.eventId}`)} emptyText={<><strong>{data.items.length ? t.noMatch : t.noActions}</strong> {t.noActionsText}</>}/>
          {data.hasMore && <p className="ir-note">{t.newestOnly}</p>}
          <p className="ir-note">{t.actionRegisterNote}</p>
        </section>}
    </main>
  </div>
}
