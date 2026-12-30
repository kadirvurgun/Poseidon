import { useCallback, useEffect, useMemo, useState } from 'react'
import { BackButton } from '../components/BackLink'
import { formHref } from './form-target'
import { ListGrid } from './ListGrid'
import { localizedText } from '../i18n/messages'
import { useAppLanguage, type Locale } from '../i18n'
import type { GridColumn } from '../components/patterns'
import { operationCopy } from './OperationGrid'
import { Button } from '../components/ui/button'
import { EnterpriseChrome } from './EnterpriseChrome'
import { EnterpriseActions, EnterprisePageHeader, RefreshButton } from './EnterprisePatterns'
import { session as readSession, type Session } from './api'
import { isGuid } from './identifiers'
import { useOnline } from './UatWorkspace'
import { assignmentKinds, eventKinds, hrApi, hrCommand, type Assignment, type Employment, type HrWorkspace } from './hr-api'
import { monogram } from '../components/cards/cards-copy'
import { EntityCard } from '../components/cards/entity-card'
import '../components/cards/cards.css'
import { blockedText, Changes, companyName, Facts, HrForm, HrNotice, HrState, hrCopy, options, PersonName, positionName, reasonField, showTime, StateBadge, useHrCommand, useHrData, value,
  vesselName, type HrCopy, type Run } from './hr-shared'
import { leaveThen } from './leave-guard'
import { navigateTo } from './app-navigation';

// SCREENS-HR "Atama ve giriş/çıkış" (13.05 crew-assignments; 52.01 paragraph:404-418, P5201-D17). Plan and actual facts are
// separate: an accepted check-in is a time fact only, never eligibility, safe manning or proof of being on board.
const base = '/app/crew-assignments'
export type AssignmentRoute = { view: 'list'; vesselId: string } | { view: 'new'; employmentId: string } | { view: 'detail'; id: string } | { view: 'invalid' }
export function readAssignmentRoute(href: string): AssignmentRoute {
  const url = new URL(href, 'http://local'), path = url.pathname.replace(/\/$/, ''), keys = [...url.searchParams.keys()]
  // Only opaque identifiers may appear in the address.
  const only = (name: string) => keys.length === 0 ? '' : keys.length === 1 && keys[0] === name && isGuid(url.searchParams.get(name)) ? url.searchParams.get(name)!.toLowerCase() : null
  if (path === base) { const vesselId = only('vesselId'); return vesselId === null ? { view: 'invalid' } : { view: 'list', vesselId } }
  if (path === base + '/new') { const employmentId = only('employmentId'); return employmentId === null ? { view: 'invalid' } : { view: 'new', employmentId } }
  const id = path.startsWith(base + '/') ? path.slice(base.length + 1) : ''
  return isGuid(id) && keys.length === 0 ? { view: 'detail', id: id.toLowerCase() } : { view: 'invalid' }
}

type Ctx = { t: HrCopy; language: string; ws: HrWorkspace; reload: number; refresh: () => void; disabled: boolean; run: Run; go: (href: string) => void }

export function CrewAssignmentsWorkspace() {
  const [lang, setLanguage] = useAppLanguage(), t = hrCopy[lang], title = localizedText(lang, 'pairs.m_5201a0b000000002')
  const [route, setRoute] = useState(() => readAssignmentRoute(window.location.href))
  const [user, setUser] = useState<Session | null>(null), [reload, setReload] = useState(0)
  const offline = useOnline(), refresh = useCallback(() => setReload(x => x + 1), [])
  const go = useCallback((href: string) => { history.pushState(null, '', href); setRoute(readAssignmentRoute(window.location.href)); refresh() }, [refresh])
  const onDone = useCallback((id: string, to?: (id: string) => string) => { if (to) go(to(id)); else refresh() }, [go, refresh])
  const cmd = useHrCommand(user, offline, onDone), { clear, busy } = cmd
  useEffect(() => {
    const pop = () => { setRoute(readAssignmentRoute(window.location.href)); refresh() }
    addEventListener('popstate', pop); return () => removeEventListener('popstate', pop)
  }, [refresh])
  const move = useCallback((href: string) => {
    if (busy) return
    if (!/^\/app\/crew-assignments(?:\/|\?|$)/.test(href)) { navigateTo(href); return }
    leaveThen(() => { clear(); go(href) })
  }, [busy, clear, go])
  const head = useHrData(`ws:${reload}`, async signal => { setUser(await readSession(signal)); return hrApi.workspace(signal) })
  const ws = head.data, disabled = busy || offline || cmd.notice === 'uncertain'
  const ctx: Ctx | null = ws && { t, language: lang, ws, reload, refresh, disabled, run: cmd.run, go: move }
  return <div className="product-shell enterprise-shell hr-workspace">
    <EnterpriseChrome session={user} language={lang} onLanguageChange={setLanguage} onNavigate={move} title={title} mainId="assignments-main"/>
    <main id="assignments-main" tabIndex={-1} aria-busy={head.loading || busy} data-testid="crew-assignments">
      {route.view !== 'list' && <BackButton disabled={busy} onClick={() => move(base)}/>}
      <EnterprisePageHeader eyebrow={t.eyebrow} title={title} description={t.assignmentBoundary} actions={<EnterpriseActions>
        <RefreshButton disabled={offline || busy} onClick={refresh} label={t.refresh}/></EnterpriseActions>}/>
      {offline && <p role="alert" data-state="offline">{t.offline}</p>}
      <HrNotice t={t} cmd={cmd} offline={offline} reload={refresh}/>
      {route.view === 'invalid' ? <p role="alert" data-state="error">{t.notFound}</p> : <HrState t={t} loading={head.loading} error={head.error} retry={refresh}/>}
      {ws?.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
      {ctx && !ctx.ws.capabilities.assignmentRead && <p role="alert" data-state="forbidden">{t.forbidden}</p>}
      {ctx?.ws.capabilities.assignmentRead && <>
        {route.view === 'list' && <VesselAssignments ctx={ctx} vesselId={route.vesselId}/>}
        {route.view === 'new' && <NewAssignment key={route.employmentId} ctx={ctx} employmentId={route.employmentId}/>}
        {route.view === 'detail' && <AssignmentCard key={route.id} ctx={ctx} id={route.id}/>}</>}
    </main>
  </div>
}

function VesselAssignments({ ctx, vesselId }: { ctx: Ctx; vesselId: string }) {
  const { t, ws, go } = ctx
  // OP-03: the page opens on every assignment in scope; the vessel select narrows it to one vessel (the address keeps it).
  return <>
    <div className="hr-filters"><label htmlFor="hr-vessel">{t.f_vesselId}</label>
      <select id="hr-vessel" value={ws.vessels.some(v => v.id === vesselId) ? vesselId : ''} onChange={e => go(e.target.value ? `${base}?vesselId=${e.target.value}` : base)}>
        <option value="">{operationCopy(ctx.language as Locale).allVessels}</option>{ws.vessels.map(v => <option key={v.id} value={v.id}>{v.code} · {v.name}</option>)}</select>
      <small>{t.shoreHint}</small></div>
    <AssignmentList key={vesselId || 'all'} ctx={ctx} vesselId={vesselId || null}/>
  </>
}

function AssignmentList({ ctx, vesselId }: { ctx: Ctx; vesselId: string | null }) {
  const { t, ws, reload, refresh, go, language, disabled } = ctx, can = ws.capabilities
  const { data, error, loading } = useHrData(`vessel:${vesselId ?? 'all'}:${reload}`, signal => vesselId ? hrApi.assignments('vesselId', vesselId, signal) : hrApi.allAssignments(signal))
  const columns = useMemo<GridColumn<Assignment>[]>(() => [
    { key: 'person', header: t.person, value: a => a.person?.displayName ?? null, sortable: true, cell: a => <PersonName t={t} person={a.person}/> },
    { key: 'vessel', header: t.f_vesselId, value: a => a.kind === 'Shore' ? t.v_Shore : vesselName(ws, t, a.vesselId), sortable: true,
      filter: { kind: 'select', options: [{ value: t.v_Shore, label: t.v_Shore }, ...ws.vessels.map(v => ({ value: `${v.code} · ${v.name}`, label: `${v.code} · ${v.name}` }))] } },
    { key: 'position', header: t.f_positionId, value: a => positionName(ws, t, a.positionId) },
    { key: 'plan', header: t.plan, value: a => a.plan.state, cell: a => <StateBadge t={t} state={a.plan.state}/>,
      filter: { kind: 'select', options: [...new Set((data?.items ?? []).map(a => a.plan.state))].map(s => ({ value: s, label: value(t, s) })) } },
    { key: 'actual', header: t.actual, value: a => a.actual.status, text: a => [a.actual.status, ...(a.actual.pendingReconciliation > 0 ? ['PendingReconciliation'] : [])].map(s => value(t, s)).join(', '), cell: a => <>{<StateBadge t={t} state={a.actual.status}/>}{a.actual.pendingReconciliation > 0 && <> <StateBadge t={t} state="PendingReconciliation"/></>}</> },
    { key: 'from', header: t.f_plannedFrom, value: a => a.plan.plannedFrom, sortable: true, cell: a => showTime(language, a.plan.plannedFrom, a.plan.plannedZoneId, t) },
    { key: 'to', header: t.f_plannedTo, value: a => a.plan.plannedTo, sortable: true, cell: a => showTime(language, a.plan.plannedTo, a.plan.plannedZoneId, t) },
  ], [t, ws, data, language])
  if (!data) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  return <section aria-label={t.assignments}><h2>{t.assignments}</h2>
    {data.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
    {/* Names are searched here and this address takes only opaque identifiers, so the grid query stays in memory. */}
    <ListGrid id="crew-assignments" label={t.assignments} columns={columns} rows={data.items} rowKey={a => a.id}
      rowLabel={a => `${a.person?.displayName ?? value(t, 'Name' + (a.person?.nameState ?? 'Restricted'))} ${a.kind === 'Shore' ? t.v_Shore : vesselName(ws, t, a.vesselId)}`}
      onOpen={a => go(`${base}/${a.id}`)} exportName="crew-assignments" emptyText={t.empty} language={language as Locale}
      create={can.assignmentWrite && can.employmentRead && { label: t.newAssignment, blocked: blockedText(t, disabled), run: () => go(`${base}/new`) }}
      commands={can.assignmentWrite ? [{ key: 'cancel', kind: 'delete', selection: 'one', label: t.cancelRecord, hidden: a => a.plan.state === 'Cancelled', run: ([a]) => go(formHref(`${base}/${a.id}`, 'hr-cancel')) }] : []}/>
  </section>
}

function NewAssignment({ ctx, employmentId }: { ctx: Ctx; employmentId: string }) {
  const { t, ws } = ctx, [company, setCompany] = useState('')
  if (!ws.capabilities.assignmentWrite || !ws.capabilities.employmentRead) return <p role="alert" data-state="forbidden">{t.forbidden}</p>
  if (employmentId) return <PlanForm ctx={ctx} k={`employment:${employmentId}`} load={async signal => [await hrApi.employment(employmentId, signal)]}/>
  return <><div className="hr-filters"><label htmlFor="hr-company">{t.f_legalEntityId}</label>
    <select id="hr-company" value={company} onChange={e => setCompany(e.target.value)}><option value="">{t.choose}</option>
      {ws.legalEntities.map(c => <option key={c.id} value={c.id}>{c.code} · {c.name}</option>)}</select></div>
    {company && <PlanForm key={company} ctx={ctx} k={`company:${company}`} load={async signal => (await hrApi.employments('legalEntityId', company, signal)).items}/>}</>
}

function PlanForm({ ctx, k, load }: { ctx: Ctx; k: string; load: (signal: AbortSignal) => Promise<Employment[]> }) {
  const { t, ws, reload, refresh, disabled, run, go } = ctx
  const { data, error, loading } = useHrData(`${k}:${reload}`, load)
  if (!data) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  // The server approves only for an active employment; a plan for anything else would be a dead end.
  const active = data.filter(e => e.state === 'Active')
  if (active.length === 0) return <p data-state="empty">{t.noActiveEmployment}</p>
  const name = (e: Employment) => `${e.person?.displayName ?? value(t, 'Name' + (e.person?.nameState ?? 'Restricted'))} · ${e.employeeNo} · ${companyName(ws, e.legalEntityId)}`
  return <HrForm t={t} id="hr-plan" page onCancel={() => go(base)} label={t.newAssignment} submit={t.saveDraft} disabled={disabled} fields={[
    { name: 'employmentId', kind: 'select', required: true, options: active.map(e => [e.id, name(e)] as const), initial: active.length === 1 ? active[0].id : '' },
    { name: 'kind', kind: 'select', required: true, options: options(t, assignmentKinds) },
    { name: 'vesselId', kind: 'select', options: ws.vessels.map(v => [v.id, `${v.code} · ${v.name}`] as const), hint: t.vesselKindHint },
    { name: 'positionId', kind: 'select', options: ws.positions.map(p => [p.id, `${vesselName(ws, t, p.vesselId)} · ${positionName(ws, t, p.id)}`] as const), hint: t.positionKindHint },
    { name: 'plannedZoneId', kind: 'zone', required: true, initial: active.length === 1 ? ws.legalEntities.find(c => c.id === active[0].legalEntityId)?.hrTimeZone ?? '' : '' },
    { name: 'plannedFrom', kind: 'time', required: true, rowStart: true }, { name: 'plannedTo', kind: 'time', required: true }]}
    onSubmit={v => void run(hrCommand('POST', 'assignments', { employmentId: v.employmentId, kind: v.kind, vesselId: v.vesselId, positionId: v.positionId,
      plannedFrom: v.plannedFrom, plannedTo: v.plannedTo, plannedZoneId: v.plannedZoneId }), id => `${base}/${id}`)}><p>{t.planHint}</p></HrForm>
}

function AssignmentCard({ ctx, id }: { ctx: Ctx; id: string }) {
  const { t, ws, reload, refresh, disabled, run, go, language } = ctx, can = ws.capabilities
  const { data: a, error, loading } = useHrData(`assignment:${id}:${reload}`, signal => hrApi.assignment(id, signal))
  if (!a) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  const zone = a.plan.plannedZoneId
  const status = (targetState: string, reason: string | null) => void run(hrCommand('POST', `assignments/${id}/status`, { expectedVersion: a.version, targetState, reason }))
  // DESIGN-WAVE3-20261206 (PersonelKarti.dc.html): the assignment as a person card; plan and actual stay below in the same order.
  return <EntityCard aria-label={t.assignment} monogram={monogram(a.person?.displayName)} title={<><PersonName t={t} person={a.person}/> · {a.kind === 'Shore' ? t.v_Shore : vesselName(ws, t, a.vesselId)}</>}
    meta={positionName(ws, t, a.positionId)} badges={<><StateBadge t={t} state={a.plan.state}/> <StateBadge t={t} state={a.actual.status}/></>}
    actions={<>
      {can.personRead && <Button variant="outline" onClick={() => go(`/app/people-workspace/${a.personId}`)}>{t.personCard}</Button>}
      {can.employmentRead && can.personRead && <Button variant="outline" onClick={() => go(`/app/people-workspace/employment/${a.employmentId}`)}>{t.employment}</Button>}</>}>
    <Facts items={[[t.f_kind, value(t, a.kind)], [t.f_positionId, positionName(ws, t, a.positionId)], [t.f_legalEntityId, companyName(ws, a.legalEntityId)]]}/>
    <section aria-label={t.plan}><h3>{t.plan} <StateBadge t={t} state={a.plan.state}/></h3>
      <Facts items={[[t.f_plannedFrom, showTime(language, a.plan.plannedFrom, zone, t)], [t.f_plannedTo, showTime(language, a.plan.plannedTo, zone, t)], [t.approvedAt, showTime(language, a.plan.approvedAt, zone, t)]]}/>
      {a.plan.state === 'Planned' && can.assignmentApprove && !a.canApprove && <p role="note" data-state="separation">{t.independent}</p>}
      {a.plan.state === 'Planned' && a.canApprove && <HrForm t={t} id="hr-approve" label={t.approve} submit={t.approve} disabled={disabled} fields={[reasonField(t)]}
        onSubmit={v => status('Approved', v.reason)}><p>{t.independent} {t.assignmentNeeds}</p></HrForm>}
      {a.plan.state !== 'Cancelled' && can.assignmentWrite && <HrForm t={t} id="hr-cancel" label={t.cancelRecord} submit={t.cancelRecord} disabled={disabled} fields={[reasonField(t)]}
        onSubmit={v => status('Cancelled', v.reason)}/>}
    </section>
    <Actual ctx={ctx} a={a}/>
    {/* 13.05 fields with no approved source yet stay visibly unrecorded; none of them is derived from the plan. */}
    <section aria-label={t.notConnected}><h3>{t.notConnected}</h3><p data-state="unknown">{t.notConnectedHint}</p>
      {a.vesselId && <a href={`/app/training-position-matrix/${a.vesselId}`}>{t.openCompetence}</a>}</section>
    <Changes t={t} language={language} changes={a.stateChanges}/>
  </EntityCard>
}

function Actual({ ctx, a }: { ctx: Ctx; a: Assignment }) {
  const { t, ws, disabled, run, language } = ctx, zone = a.plan.plannedZoneId
  return <section aria-label={t.actual}><h3>{t.actual} <StateBadge t={t} state={a.actual.status}/></h3><p>{t.actualHint}</p>
    <Facts items={[[t.actualFrom, showTime(language, a.actual.actualFrom, zone, t)], [t.actualTo, showTime(language, a.actual.actualTo, zone, t)]]}/>
    {a.actual.pendingReconciliation > 0 && <p role="status" data-state="pending">{t.pendingHint} ({a.actual.pendingReconciliation})</p>}
    {a.actual.events.length === 0 ? <p data-state="empty">{t.empty}</p> : <ol className="hr-list">{a.actual.events.map(e => <li key={e.id} data-event={e.id}>
      {value(t, e.kind)} · {showTime(language, e.occurredAt, e.originZoneId, t)} · {value(t, e.origin)} <StateBadge t={t} state={e.quality}/> <StateBadge t={t} state={e.disposition}/></li>)}</ol>}
    {ws.capabilities.actualRecord && a.plan.state !== 'Cancelled' && <HrForm t={t} id="hr-actual" label={t.recordActual} submit={t.recordActual} disabled={disabled} fields={[
      { name: 'kind', kind: 'select', required: true, options: options(t, eventKinds) }, { name: 'originZoneId', kind: 'zone', required: true, initial: zone },
      { name: 'occurredAt', kind: 'time', required: true }]}
      onSubmit={v => void run(hrCommand('POST', `assignments/${a.id}/actual-events`, { kind: v.kind, occurredAt: v.occurredAt, originZoneId: v.originZoneId, origin: 'SupervisorReported',
        sourceSystem: 'POSEIDON-WEB', sourceEventId: crypto.randomUUID() }))}><p>{t.recordHint}</p></HrForm>}
  </section>
}
