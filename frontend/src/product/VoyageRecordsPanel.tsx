import { useCallback, useMemo, useState, type ReactNode } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import type { Locale } from '../i18n'
import { localizedCopy, localizedText } from '../i18n/messages'
import { session as readSession } from './api'
import { fill } from './AnalyticsShell'
import { Confirm, History, memberText, Missing, planningCopy, RecordState, say, showInstant, Steps, type Ctx } from './crew-planning-shared'
import { Facts, HrForm, HrNotice, HrState, reasonField, useHrCommand, useHrData, wall, type Field } from './hr-shared'
import { useOnline } from './UatWorkspace'
import { departments, navigationStates, voyageApi, voyageCommand, type ArrivalRow, type Handover, type HandoverList, type Voyage } from './voyage-records-api'
import './hr.css'

// SCREENS-VOYAGE (60.01 section 8, 9 and 11): the records behind watch-handover, voyage-live and arrival-readiness. Every value is a
// declaration of a named account. Nothing here is a live position, a fitness result or a clearance, and no state has a "safe" colour.
export const voyageCopy = localizedCopy('VoyageRecords_tsx_copy')
const departure = localizedCopy('DepartureReadiness_tsx_copy'), safety = localizedCopy('SafetyEvents_tsx_copy'), dashboard = localizedCopy('CommandDashboard_tsx_copy')
export type RecordScreen = 'watch-handover' | 'voyage-live' | 'arrival-readiness'
// The list of the owning screen is replaced by the panel, so one record is never shown twice on one page.
export const ownSections = { 'watch-handover': 'handover', 'voyage-live': 'voyage', 'arrival-readiness': 'arrival_assessment' } as const
export const ownSection = (screen: string) => Object.hasOwn(ownSections, screen) ? ownSections[screen as RecordScreen] : null

const itemNote = (v: Copy, reason: string) => reason === 'ARRIVAL_CHECKLIST_NOT_APPROVED' ? v.checklistMissing : reason === 'CONFIDENTIAL_REPORTS_NOT_INCLUDED' ? v.confidentialExcluded : reason.endsWith('_UNAVAILABLE') ? v.sourceMissing : ''
const copyOf = (language: Locale) => {
  const v = voyageCopy[language], p = planningCopy(language), d = departure[language]
  return { ...p, ...v, reasonHint: p.reasonHint,
    // One word per meaning: states, results and fields keep the label of the screen that owns them.
    st_ACCEPTED: p.v_Accepted, st_PLANNED: p.v_Planned, st_REVIEW_REQUIRED: d.REVIEW_REQUIRED, nav_AT_ANCHOR: safety[language].ctx_AT_ANCHOR, nav_OTHER: p.v_Other,
    f_navigationState: localizedText(language, 'pairs.m_7f1dab55ffa7a939'), f_visibility: localizedText(language, 'pairs.m_c9db4738338b16ce'), a_DEPARTURE: v.f_actualDepartureAt, a_ARRIVAL: v.f_actualArrivalAt, f_decision: d.decide, f_authorityId: d.authority,
    comp_crew: d.cat_crew, comp_technical: d.cat_technical, comp_statutory: d.cat_statutory, comp_safety: d.cat_safety, comp_emergency: d.cat_emergency,
    code_code_already_used: p.code_already_used, code_arrival_release_closed: v.releaseClosed, code_arrival_authority_required: v.noAppointment, code_assessment_stale: v.outdated,
    code_decision_sequence_conflict: p.notice_conflict, accessRequired: localizedText(language, 'copies.TechnicalRecords_tsx_copy.sst_ACCESS_REQUIRED') }
}
type Copy = ReturnType<typeof copyOf>
// Words of the same records on the other command screens.
export const voyageWord = (language: Locale, key: string): string | undefined => (copyOf(language) as Record<string, string>)[key]
const factKeys: Record<string, string> = { planned_departure: 'f_plannedDepartureAt', planned_arrival: 'f_plannedArrivalAt', actual_departure: 'f_actualDepartureAt', actual_arrival: 'f_actualArrivalAt', watch_start: 'f_watchStart', watch_end: 'f_watchEnd' }
export const voyageFact = (language: Locale, key: string) => voyageWord(language, factKeys[key] ?? '') ?? key

type View = Ctx & { v: Copy }
export function VoyageRecordsPanel({ screen, vessel, language }: { screen: RecordScreen; vessel: string; language: Locale }) {
  const v = useMemo(() => copyOf(language), [language]), offline = useOnline()
  const [reload, setReload] = useState(0), refresh = useCallback(() => setReload(x => x + 1), [setReload])
  // The signature belongs to the account the records were read with; another account on the same browser is refused.
  const head = useHrData(`session:${reload}`, readSession), user = head.data
  const cmd = useHrCommand(user, offline, refresh)
  const ctx: View = { t: v, v, language, vessel, window: null, reload, refresh, disabled: cmd.busy || offline || user === null || cmd.notice === 'uncertain', run: cmd.run, go: () => undefined }
  const title = dashboard[language][`sec_${ownSections[screen]}`]
  const Body = { 'watch-handover': Handovers, 'voyage-live': Voyages, 'arrival-readiness': Arrivals }[screen]
  return <section className="technical-panel hr-workspace" aria-label={title} data-testid="voyage-records">
    <h2>{title}</h2>
    <HrNotice t={v} cmd={cmd} offline={offline} reload={() => { cmd.clear(); refresh() }}/>
    {head.error && <HrState t={v} loading={false} error={head.error} retry={refresh}/>}
    <Body ctx={ctx}/>
  </section>
}

const span = (ctx: View, from: string | null, to: string | null) => `${showInstant(ctx.language, from, ctx.t)} – ${showInstant(ctx.language, to, ctx.t)}`
const note = (v: string | null, t: Copy) => v === null ? t.notRecorded : <bdi className="voyage-text">{v}</bdi>

function Handovers({ ctx }: { ctx: View }) {
  const { v, vessel, reload } = ctx, [open, setOpen] = useState<string | null>(null)
  const list = useHrData(`${vessel}:${reload}`, signal => voyageApi.handovers(vessel, signal)), data = list.data
  if (!data) return <HrState t={v} loading={list.loading} error={list.error} retry={ctx.refresh}/>
  return <>
    <p className="technical-note">{v.handoverNote}</p><p className="technical-note" data-unproven={data.unprovenSources.length}>{v.unproven}</p>
    {data.truncated && <p className="technical-note">{v.truncated}</p>}
    {data.items.length === 0 ? <p role="status" data-state="empty">{v.empty}</p> : <ul className="hr-list">{data.items.map(w => <li key={w.id} data-record={w.id}>
      <Button type="button" variant="link" aria-expanded={open === w.id} onClick={() => setOpen(open === w.id ? null : w.id)}>{v[`dep_${w.content.department}`]} · {span(ctx, w.content.watchStart, w.content.watchEnd)}</Button> <RecordState t={v} state={w.state}/>
      {open === w.id && <HandoverDetail key={w.revision} ctx={ctx} item={w} list={data}/>}</li>)}</ul>}
    {data.canPrepare && <HandoverForm ctx={ctx} list={data} key={'new' + reload}/>}
  </>
}

function HandoverDetail({ ctx, item: w, list }: { ctx: View; item: Handover; list: HandoverList }) {
  const { v, vessel, language } = ctx, path = `watch-handovers/${w.id}/state`
  const detail = useHrData(`${w.id}:${w.revision}:${ctx.reload}`, signal => voyageApi.handover(vessel, w.id, signal))
  const c = w.content, signed = detail.data?.history.find(r => r.action === 'ACCEPT'), step = `vessels/${encodeURIComponent(vessel)}/${path}`
  const relieve = w.state === 'OFFERED' && list.canAccept && !w.preparedByYou
  return <div>
    <Facts items={[[v.f_outgoingAssignmentId, officer(v, list, c.outgoingAssignmentId)], [v.f_incomingAssignmentId, officer(v, list, c.incomingAssignmentId)],
      [v.f_navigationState, c.navigationState ? say(v, 'nav_' + c.navigationState) : v.notRecorded], [v.f_traffic, note(c.traffic, v)], [v.f_visibility, note(c.visibility, v)], [v.f_machinery, note(c.machinery, v)],
      [v.f_openOperations, note(c.openOperations, v)], [v.f_standingOrders, note(c.standingOrders, v)], [v.f_notes, note(c.notes, v)],
      ...(signed && w.state === 'ACCEPTED' ? [[v.f_takenOverAt, showInstant(language, signed.takenOverAt, v)] as [string, ReactNode]] : [])]}/>
    {w.acceptedRevision !== null && w.state !== 'ACCEPTED' && <p className="technical-note">{fill(v.acceptedKept, { n: w.acceptedRevision })}</p>}
    {(w.state === 'DRAFT' || w.state === 'RETURNED') && <Missing t={v} fields={w.missingFields} label={v.missing}/>}
    {(w.state === 'DRAFT' || w.state === 'RETURNED') && list.canPrepare && <><HandoverForm ctx={ctx} list={list} item={w}/>
      {w.missingFields.length === 0 && list.canSign && <Steps ctx={ctx} id={w.id} path={step} version={w.version} actions={['OFFER']}/>}</>}
    {w.state === 'OFFERED' && w.preparedByYou && <p className="technical-note">{v.preparedByYou}</p>}
    {relieve && <><AcceptForm ctx={ctx} item={w}/><Steps ctx={ctx} id={w.id} path={step} version={w.version} actions={['RETURN']}/></>}
    {w.state === 'ACCEPTED' && list.canSign && <HrForm t={v} id={'correct-' + w.id} label={v.a_CORRECT} submit={v.a_CORRECT} disabled={ctx.disabled} fields={[{ ...reasonField(v), max: 1000 }]}
      onSubmit={x => void ctx.run(voyageCommand(vessel, path, { expectedVersion: w.version, action: 'CORRECT', reason: x.reason }))}/>}
    {!detail.data ? <HrState t={v} loading={detail.loading} error={detail.error} retry={ctx.refresh}/> : <History ctx={ctx} rows={detail.data.history} extra={i => detail.data!.history[i].action === 'ACCEPT' && <><br/>{v.acknowledged}</>}/>}
  </div>
}
const officer = (v: Copy, list: HandoverList, id: string | null) => { const m = id && list.crew.find(x => x.assignmentId === id); return !id ? v.notRecorded : m ? <bdi>{memberText(v, m)}</bdi> : <bdi dir="ltr"><code>{id.slice(0, 8)}</code></bdi> }

// The relieving officer signs in person: the standing orders are acknowledged here, never by the outgoing officer.
function AcceptForm({ ctx, item: w }: { ctx: View; item: Handover }) {
  const { v, vessel } = ctx, [read, setRead] = useState(false)
  return <HrForm t={v} id={'accept-' + w.id} label={v.a_ACCEPT} submit={v.a_ACCEPT} zone="UTC" disabled={ctx.disabled || !read} fields={[{ name: 'takenOverAt', kind: 'time', hint: v.takenOverHint }]}
    onSubmit={x => void ctx.run(voyageCommand(vessel, `watch-handovers/${w.id}/state`, { expectedVersion: w.version, action: 'ACCEPT', standingOrdersAcknowledged: true, takenOverAt: x.takenOverAt }))}>
    <label><input type="checkbox" checked={read} onChange={e => setRead(e.target.checked)}/> {v.acknowledge}</label></HrForm>
}

function HandoverForm({ ctx, list, item }: { ctx: View; list: HandoverList; item?: Handover }) {
  const { v, vessel } = ctx, c = item?.content, [id] = useState(() => item?.id ?? crypto.randomUUID())
  const crew = list.crew.map(m => [m.assignmentId, memberText(v, m)] as const), area = (name: 'traffic' | 'visibility' | 'machinery' | 'openOperations' | 'standingOrders' | 'notes'): Field =>
    ({ name, kind: 'area', max: 2000, initial: c?.[name] ?? '', hint: name === 'openOperations' || name === 'machinery' || name === 'standingOrders' ? v.noneHint : undefined })
  // Officers that are no longer in the list stay selected, so that saving never drops a recorded person.
  const people = (value: string | null | undefined) => value && !crew.some(x => x[0] === value) ? [...crew, [value, value.slice(0, 8)] as const] : crew
  const fields: Field[] = [{ name: 'department', kind: 'select', required: true, options: departments.map(x => [x, v[`dep_${x}`]]), initial: c?.department },
    { name: 'watchStart', kind: 'time', initial: wall(c?.watchStart ?? null, 'UTC'), iso: c?.watchStart }, { name: 'watchEnd', kind: 'time', initial: wall(c?.watchEnd ?? null, 'UTC'), iso: c?.watchEnd },
    ...(list.crewState === 'AVAILABLE' ? [{ name: 'outgoingAssignmentId', kind: 'select', options: people(c?.outgoingAssignmentId), initial: c?.outgoingAssignmentId ?? '' },
      { name: 'incomingAssignmentId', kind: 'select', options: people(c?.incomingAssignmentId), initial: c?.incomingAssignmentId ?? '' }] satisfies Field[] : []),
    { name: 'navigationState', kind: 'select', options: navigationStates.map(x => [x, say(v, 'nav_' + x)]), initial: c?.navigationState ?? '' }, ...(['traffic', 'visibility', 'machinery', 'openOperations', 'standingOrders', 'notes'] as const).map(area)]
  return <HrForm t={v} id={'handover-' + (item?.id ?? 'new')} label={item ? v.edit : v.newHandover} submit={v.save} zone="UTC" fields={fields} disabled={ctx.disabled} onSubmit={x => void ctx.run(voyageCommand(vessel, 'watch-handovers',
    { id, expectedVersion: item?.version ?? null, content: { outgoingAssignmentId: c?.outgoingAssignmentId ?? null, incomingAssignmentId: c?.incomingAssignmentId ?? null, ...x } }))}>
    {list.crewState === 'WITHHELD' && <p className="technical-note">{v.crewWithheld}</p>}</HrForm>
}

function Voyages({ ctx }: { ctx: View }) {
  const { v, vessel, reload } = ctx, [open, setOpen] = useState<string | null>(null)
  const list = useHrData(`${vessel}:${reload}`, signal => voyageApi.voyages(vessel, signal)), data = list.data
  if (!data) return <HrState t={v} loading={list.loading} error={list.error} retry={ctx.refresh}/>
  return <>
    <p className="technical-note">{v.voyageNote}</p>{data.truncated && <p className="technical-note">{v.truncated}</p>}
    {data.items.length === 0 ? <p role="status" data-state="empty">{v.empty}</p> : <ul className="hr-list">{data.items.map(x => <li key={x.id} data-record={x.id}>
      <Button type="button" variant="link" aria-expanded={open === x.id} onClick={() => setOpen(open === x.id ? null : x.id)}><bdi>{x.content.code}</bdi> · <bdi>{x.content.fromPort ?? v.notRecorded} – {x.content.toPort ?? v.notRecorded}</bdi></Button>
      {' '}<RecordState t={v} state={x.state}/> <Badge tone={x.phase === 'CONFLICT' ? 'danger' : 'neutral'} data-phase={x.phase}>{v[`PHASE_${x.phase}`]}</Badge>
      {open === x.id && <VoyageDetail key={x.revision} ctx={ctx} item={x} canWrite={data.canWrite}/>}</li>)}</ul>}
    {data.canWrite && <VoyageForm ctx={ctx} key={'new' + reload}/>}
  </>
}
const times = (ctx: View, x: Pick<Voyage, 'content' | 'actualDepartureAt' | 'actualArrivalAt'>): [string, ReactNode][] => { const { v, language } = ctx, at = (iso: string | null) => showInstant(language, iso, v)
  return [[v.f_plannedDepartureAt, at(x.content.plannedDepartureAt)], [v.f_actualDepartureAt, at(x.actualDepartureAt)], [v.f_plannedArrivalAt, at(x.content.plannedArrivalAt)], [v.f_actualArrivalAt, at(x.actualArrivalAt)]] }

function VoyageDetail({ ctx, item: x, canWrite }: { ctx: View; item: Voyage; canWrite: boolean }) {
  const { v, vessel, language } = ctx, started = (x.actualDepartureAt ?? x.actualArrivalAt) !== null
  const detail = useHrData(`${x.id}:${x.revision}:${ctx.reload}`, signal => voyageApi.voyage(vessel, x.id, signal))
  const step = `vessels/${encodeURIComponent(vessel)}/voyages/${x.id}/state`
  const actual = (event: 'DEPARTURE' | 'ARRIVAL', at: string | null) => <HrForm t={v} id={`${event}-${x.id}`} label={v[`record_${event}`]} submit={v.save} zone="UTC" disabled={ctx.disabled}
    fields={[{ name: 'occurredAt', kind: 'time', required: at === null, initial: wall(at, 'UTC'), iso: at, hint: at === null ? undefined : v.actualHint }, { ...reasonField(v), required: at !== null || x.state === 'CANCELLED', max: 1000 }]}
    onSubmit={y => void ctx.run(voyageCommand(vessel, `voyages/${x.id}/actuals`, { expectedVersion: x.version, event, occurredAt: y.occurredAt, reason: y.reason }))}/>
  return <div>
    <Facts items={[...times(ctx, x), [v.f_notes, note(x.content.notes, v)]]}/>
    {x.state === 'DRAFT' && <Missing t={v} fields={x.missingFields} label={v.missing}/>}
    {canWrite && <>
      {x.state === 'DRAFT' && <VoyageForm ctx={ctx} item={x}/>}
      {x.state === 'DRAFT' && x.missingFields.length === 0 && <Steps ctx={ctx} id={x.id} path={step} version={x.version} actions={['PLAN']}/>}
      {x.state === 'PLANNED' && <Steps ctx={ctx} id={x.id} path={step} version={x.version} actions={['REVISE']}/>}
      {actual('DEPARTURE', x.actualDepartureAt)}{actual('ARRIVAL', x.actualArrivalAt)}
      {x.state !== 'CANCELLED' && !started && <Steps ctx={ctx} id={x.id} path={step} version={x.version} actions={['CANCEL']}/>}</>}
    {!detail.data ? <HrState t={v} loading={detail.loading} error={detail.error} retry={ctx.refresh}/> : <History ctx={ctx} rows={detail.data.history} extra={i => { const r = detail.data!.history[i]
      return r.action === 'DEPARTURE' || r.action === 'ARRIVAL' ? <><br/>{showInstant(language, r.action === 'DEPARTURE' ? r.actualDepartureAt : r.actualArrivalAt, v)}</> : null }}/>}
  </div>
}
function VoyageForm({ ctx, item }: { ctx: View; item?: Voyage }) {
  const { v, vessel } = ctx, c = item?.content, [id] = useState(() => item?.id ?? crypto.randomUUID())
  return <HrForm t={v} id={'voyage-' + (item?.id ?? 'new')} label={item ? v.edit : v.newVoyage} submit={v.save} zone="UTC" disabled={ctx.disabled} fields={[{ name: 'code', required: true, max: 64, initial: c?.code},
    { name: 'fromPort', initial: c?.fromPort ?? '' }, { name: 'toPort', initial: c?.toPort ?? '' }, { name: 'plannedDepartureAt', kind: 'time', initial: wall(c?.plannedDepartureAt ?? null, 'UTC'), iso: c?.plannedDepartureAt },
    { name: 'plannedArrivalAt', kind: 'time', initial: wall(c?.plannedArrivalAt ?? null, 'UTC'), iso: c?.plannedArrivalAt }, { name: 'notes', kind: 'area', max: 2000, initial: c?.notes ?? '' }]}
    onSubmit={x => void ctx.run(voyageCommand(vessel, 'voyages', { id, expectedVersion: item?.version ?? null, content: x }))}/>
}

function Arrivals({ ctx }: { ctx: View }) {
  const { v, vessel, reload } = ctx, view = useHrData(`${vessel}:${reload}`, signal => voyageApi.arrival(vessel, signal)), data = view.data
  if (!data) return <HrState t={v} loading={view.loading} error={view.error} retry={ctx.refresh}/>
  const decide = data.canDecide
  return <>
    <p className="technical-note">{v.arrivalNote}</p><p className="technical-banner" data-release="closed">{v.releaseClosed}</p>
    {data.truncated && <p className="technical-note">{v.truncated}</p>}
    {data.voyages.length === 0 && <p role="status" data-state="empty">{v.noVoyage}</p>}
    {data.voyages.map(row => <section key={row.voyage.id} aria-label={row.voyage.content.code} data-record={row.voyage.id}>
      <h3><bdi>{row.voyage.content.code}</bdi> · <bdi>{row.voyage.content.fromPort ?? v.notRecorded} – {row.voyage.content.toPort ?? v.notRecorded}</bdi> <RecordState t={v} state={row.voyage.state}/> <Badge tone="neutral">{v[`PHASE_${row.voyage.phase}`]}</Badge></h3>
      <Facts items={times(ctx, row.voyage)}/>
      {row.refusal ? <p className="technical-note">{v[`code_${row.refusal}`]}</p> : data.canAssess && <Confirm t={v} label={v.assess} disabled={ctx.disabled} strong={false}
        onConfirm={() => void ctx.run(voyageCommand(vessel, `voyages/${row.voyage.id}/arrival-assessments`, { expectedVersion: row.voyage.version }))}/>}
      <Assessments ctx={ctx} row={row}/>
      {row.assessments[0]?.current && (decide ? <HrForm t={v} id={'decide-' + row.voyage.id} label={v.f_decision} submit={v.save} disabled={ctx.disabled}
        fields={[{ name: 'decision', kind: 'select', required: true, options: data.allowedDecisions.map(x => [x, departure[ctx.language][`decision_${x}`]]) },
          { name: 'authorityId', kind: 'select', required: true, options: data.authorities.map(a => [a.id, `${departure[ctx.language].duty_Master} ${a.id.slice(0, 8)}`]) },
          { name: 'reason', kind: 'area', required: true, max: 2000, hint: departure[ctx.language].reasonHint }]}
        onSubmit={x => void ctx.run(voyageCommand(vessel, `arrival-assessments/${row.assessments[0].id}/decisions`, { expectedSequence: row.decisionSequence, ...x }))}/> : <p className="technical-note">{v.noAppointment}</p>)}
      {row.decisions.length > 0 && <><h4>{departure[ctx.language].decisions}</h4><ol className="hr-list">{row.decisions.map(d => <li key={d.id} data-decision={d.decision}>
        {departure[ctx.language][`decision_${d.decision}`]} · {departure[ctx.language].duty_Master} · {showInstant(ctx.language, d.recordedAt, v)} · {d.actorIsYou ? v.you : v.otherPerson}{!d.current && <> · {v.outdated}</>}<br/><bdi>{d.reason}</bdi></li>)}</ol></>}
    </section>)}
  </>
}
function Assessments({ ctx, row }: { ctx: View; row: ArrivalRow }) {
  const { v, language } = ctx, d = departure[language]
  if (row.assessments.length === 0) return <p role="status" data-state="unknown">{v.noAssessment}</p>
  return <ol className="hr-list">{row.assessments.map((a, i) => <li key={a.id} data-assessment={a.state} data-current={a.current}>
    <Badge tone={a.state === 'BLOCKED' ? 'danger' : 'warning'}>{say(v, 'st_' + a.state)}</Badge> {d[`mode_${a.mode}`]} · {showInstant(language, a.recordedAt, v)} · {a.actorIsYou ? v.you : v.otherPerson}{!a.current && <> · {v.outdated}</>}
    <details open={i === 0}><summary>{v.openPoints} ({a.items.filter(x => x.result !== 'PASS').length})</summary><ul>{a.items.map(x => <li key={x.component + x.result + x.reason} data-result={x.result ?? 'ACCESS_REQUIRED'}>
      {say(v, 'comp_' + x.component)}: {x.accessRequired || x.reason === null ? v.accessRequired : <>{d[`result_${x.result!}`]}{x.count! > 1 && <> × {x.count}</>} · {itemNote(v, x.reason)} <bdi dir="ltr"><code>{x.reason}</code></bdi></>}</li>)}</ul></details></li>)}</ol>
}
