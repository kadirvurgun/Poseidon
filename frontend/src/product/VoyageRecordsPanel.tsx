import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { NewRecordVesselField } from './NewRecordVessel'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import type { Locale } from '../i18n'
import { localizedCopy, localizedText } from '../i18n/messages'
import { session as readSession } from './api'
import { fill } from './AnalyticsShell'
import { checkAnswers, type RuleRef } from './company-rule-api'
import { answerBody, openAnswers, draftOf, ruleCopyOf, RuleAnswerList, RuleAnswers, RuleLine, type AnswerDraft } from './CompanyRuleParts'
import { Confirm, History, memberText, Missing, planningCopy, RecordState, say, showInstant, Steps, type Ctx } from './crew-planning-shared'
import { Facts, HrFieldErrors, HrForm, HrNotice, HrState, reasonField, useHrCommand, useHrData, wall, type Field } from './hr-shared'
import { openField, useFormRules } from './form-rules'
import { useOnline } from './UatWorkspace'
import { departments, navigationStates, voyageApi, voyageCommand, type Arrival, type ArrivalRow, type Handover, type HandoverList, type HandoverView, type PortCall, type Voyage, type VoyageView } from './voyage-records-api'
import './hr.css'
import { SystemValue } from '../components/CodeLabel'
import { planningCommand } from './crew-planning-api'
import { RecordHead } from './OperationRecordView'
import { CancelledBadge, useRecordCancellation } from './RecordCancellation'
import type { RecordNav } from './operation-record-route'
import { releaseLeaveGuards } from './leave-guard'
import { patternText } from '../components/patterns'
import { browserTimeZone } from '../lib/datetime'
import { AboutNote } from '../components/patterns/AboutNote'

// UAT QA-022 (29.12.2026): the voyage form asked for UTC while its record showed TSİ, and the downtime form took local time. One rule now:
// a time is entered in the reader's own zone (named next to the field), stored as the UTC instant and shown again with the same zone name.
const entryZone = () => browserTimeZone()

// SCREENS-VOYAGE (60.01 section 8, 9 and 11): the records behind watch-handover, voyage-live and arrival-readiness. Every value is a
// declaration of a named account. Nothing here is a live position or a fitness result, and no state has a "safe" colour.
// Closing a voyage and releasing an arrival follow the approved rule of the company; the rule version is shown with every result.
export const voyageCopy = localizedCopy('VoyageRecords_tsx_copy')
const departure = localizedCopy('DepartureReadiness_tsx_copy'), safety = localizedCopy('SafetyEvents_tsx_copy'), dashboard = localizedCopy('CommandDashboard_tsx_copy')
export type RecordScreen = 'watch-handover' | 'voyage-live' | 'arrival-readiness'
// The list of the owning screen is replaced by the panel, so one record is never shown twice on one page.
export const ownSections = { 'watch-handover': 'handover', 'voyage-live': 'voyage', 'arrival-readiness': 'arrival_assessment' } as const
export const ownSection = (screen: string) => Object.hasOwn(ownSections, screen) ? ownSections[screen as RecordScreen] : null

const itemNote = (v: Copy, reason: string, rule: RuleRef | null) => /^CHECKLIST/.test(reason) ? rule?.items.find(i => i.key === reason.slice(reason.indexOf(':') + 1))?.text ?? '' : reason === 'ARRIVAL_CHECKLIST_NOT_APPROVED' ? v.checklistMissing : reason === 'CONFIDENTIAL_REPORTS_NOT_INCLUDED' ? v.confidentialExcluded : reason.endsWith('_UNAVAILABLE') ? v.sourceMissing : ''
const copyOf = (language: Locale) => {
  const v = voyageCopy[language], p = planningCopy(language), d = departure[language]
  return { ...p, ...v, reasonHint: p.reasonHint,
    // One word per meaning: states, results and fields keep the label of the screen that owns them.
    st_ACCEPTED: p.v_Accepted, st_PLANNED: p.v_Planned, st_REVIEW_REQUIRED: d.REVIEW_REQUIRED, st_READY: d.READY, st_CLOSED: safety[language].s_CLOSED, a_CLOSE: v.closeVoyage, code_rule_changed: ruleCopyOf(language).ruleChanged, code_rule_not_approved: ruleCopyOf(language).noneApproved, nav_AT_ANCHOR: safety[language].ctx_AT_ANCHOR, nav_OTHER: p.v_Other,
    f_navigationState: localizedText(language, 'pairs.m_7f1dab55ffa7a939'), f_visibility: localizedText(language, 'pairs.m_c9db4738338b16ce'), a_DEPARTURE: v.f_actualDepartureAt, a_ARRIVAL: v.f_actualArrivalAt, f_decision: d.decide, f_authorityId: d.authority,
    comp_crew: d.cat_crew, comp_technical: d.cat_technical, comp_statutory: d.cat_statutory, comp_safety: d.cat_safety, comp_emergency: d.cat_emergency,
    code_code_already_used: p.code_already_used, code_arrival_release_closed: v.releaseClosed, code_arrival_authority_required: v.noAppointment, code_assessment_stale: d.staleAssessment,
    code_decision_sequence_conflict: p.notice_conflict, accessRequired: localizedText(language, 'copies.TechnicalRecords_tsx_copy.sst_ACCESS_REQUIRED') }
}
type Copy = ReturnType<typeof copyOf>
// Words of the same records on the other command screens.
export const voyageWord = (language: Locale, key: string): string | undefined => (copyOf(language) as Record<string, string>)[key]
const factKeys: Record<string, string> = { planned_departure: 'f_plannedDepartureAt', planned_arrival: 'f_plannedArrivalAt', actual_departure: 'f_actualDepartureAt', actual_arrival: 'f_actualArrivalAt', watch_start: 'f_watchStart', watch_end: 'f_watchEnd' }
export const voyageFact = (language: Locale, key: string) => voyageWord(language, factKeys[key] ?? '') ?? key

type View = Ctx & { v: Copy; nav: RecordNav }
// UX-OPS-GRID: the panel shows one record or the form of a new one; the list of the records is the grid of the page.
export function VoyageRecordsPanel({ screen, vessel, language, nav }: { screen: RecordScreen; vessel: string; language: Locale; nav: RecordNav }) {
  const v = useMemo(() => copyOf(language), [language]), offline = useOnline()
  const [reload, setReload] = useState(0), refresh = useCallback(() => setReload(x => x + 1), [setReload])
  // The signature belongs to the account the records were read with; another account on the same browser is refused.
  const head = useHrData(`session:${reload}`, readSession), user = head.data
  const at = useRef(nav)
  useEffect(() => { at.current = nav })
  // After a save, a new record and a closed form go to the record view; the steps of the view stay on it.
  const saved = useCallback((id: string) => { refresh(); const n = at.current; releaseLeaveGuards(); if (n.record === 'new') n.go(n.href(id)); else if (n.mode !== 'view') n.go(n.href(n.record)) }, [refresh])
  const cmd = useHrCommand(user, offline, saved)
  const ctx: View = { t: v, v, nav, language, vessel, window: null, reload, refresh, disabled: cmd.busy || offline || user === null || cmd.notice === 'uncertain', run: cmd.run, go: nav.go }
  const title = dashboard[language][`sec_${ownSections[screen]}`]
  const Body = { 'watch-handover': HandoverRecord, 'voyage-live': VoyageRecord, 'arrival-readiness': ArrivalRecord }[screen]
  return <section className="technical-panel hr-workspace record-plain" aria-label={title} data-testid="voyage-records">
    <HrNotice focus t={v} cmd={cmd} offline={offline} reload={() => { cmd.clear(); refresh() }}/>
    {head.error && <HrState t={v} loading={false} error={head.error} retry={refresh}/>}
    <HrFieldErrors.Provider value={cmd.errors}><Body ctx={ctx}/></HrFieldErrors.Provider>
  </section>
}

const span = (ctx: View, from: string | null, to: string | null) => `${showInstant(ctx.language, from, ctx.t)} – ${showInstant(ctx.language, to, ctx.t)}`
const note = (v: string | null, t: Copy) => v === null ? t.notRecorded : <bdi className="voyage-text">{v}</bdi>

function HandoverRecord({ ctx }: { ctx: View }) {
  const { v, vessel, reload, nav } = ctx, fresh = nav.record === 'new'
  // The crew names belong to the list read; the record and its history to the record read.
  const read = useHrData(`${vessel}:${nav.record}:${reload}`, signal => Promise.all([voyageApi.handovers(vessel, signal), fresh ? null : voyageApi.handover(vessel, nav.record, signal)])), [list, detail] = read.data ?? []
  const back = <RecordHead language={ctx.language} nav={nav} title={fresh ? v.newHandover : ''}/>
  if (!list) return <>{back}<HrState t={v} loading={read.loading} error={read.error} retry={ctx.refresh}/></>
  if (!detail) return <>{back}<p className="technical-note">{v.handoverNote}</p>{list.canPrepare ? <HandoverForm ctx={ctx} list={list}/> : <p role="alert">{v.forbidden}</p>}</>
  return <HandoverDetail key={detail.handover.revision} ctx={ctx} item={detail.handover} list={list} history={detail.history}/>
}

function HandoverDetail({ ctx, item: w, list, history }: { ctx: View; item: Handover; list: HandoverList; history: HandoverView['history'] }) {
  const { v, vessel, language, nav } = ctx, path = `watch-handovers/${w.id}/state`
  const c = w.content, signed = history.find(r => r.action === 'ACCEPT'), step = `vessels/${encodeURIComponent(vessel)}/${path}`
  const relieve = w.state === 'OFFERED' && list.canAccept && !w.preparedByYou, cancel = useRecordCancellation({ vessel, module: 'watch-handovers', id: w.id, version: w.version, language, open: nav.mode === 'remove', show: () => nav.go(nav.href(w.id, 'remove')), onDone: ctx.refresh })
  const open = (w.state === 'DRAFT' || w.state === 'RETURNED') && !cancel.cancelled, canEdit = open && list.canPrepare
  const head = <RecordHead language={language} nav={nav} title={<>{v[`dep_${c.department}`]} · {span(ctx, c.watchStart, c.watchEnd)}</>} badges={cancel.cancelled ? <CancelledBadge language={language}/> : <RecordState t={v} state={w.state}/>} edit={canEdit && nav.mode !== 'edit' ? () => nav.go(nav.href(w.id, 'edit')) : null} remove={cancel.remove}/>
  if (nav.mode === 'edit' && canEdit) return <>{head}<HandoverForm ctx={ctx} list={list} item={w}/></>
  return <div data-record={w.id}>{head}{cancel.node}
    <p className="technical-note">{v.handoverNote}</p><p className="technical-note" data-unproven={list.unprovenSources.length}>{v.unproven}</p>
    <Facts page items={[[v.f_outgoingAssignmentId, officer(v, list, c.outgoingAssignmentId)], [v.f_incomingAssignmentId, officer(v, list, c.incomingAssignmentId)],
      [v.f_navigationState, c.navigationState ? say(v, 'nav_' + c.navigationState) : v.notRecorded], [v.f_traffic, note(c.traffic, v)], [v.f_visibility, note(c.visibility, v)], [v.f_machinery, note(c.machinery, v)],
      [v.f_openOperations, note(c.openOperations, v)], [v.f_standingOrders, note(c.standingOrders, v)], [v.f_notes, note(c.notes, v)],
      ...(signed && w.state === 'ACCEPTED' ? [[v.f_takenOverAt, showInstant(language, signed.takenOverAt, v)] as [string, ReactNode]] : [])]}/>
    {w.acceptedRevision !== null && w.state !== 'ACCEPTED' && <p className="technical-note">{fill(v.acceptedKept, { n: w.acceptedRevision })}</p>}
    {open && <Missing t={v} fields={w.missingFields} label={v.missing}/>}
    {canEdit && w.missingFields.length === 0 && list.canSign && <Steps ctx={ctx} id={w.id} path={step} version={w.version} actions={['OFFER']}/>}
    {w.state === 'OFFERED' && w.preparedByYou && <p className="technical-note">{v.preparedByYou}</p>}
    {relieve && <><AcceptForm ctx={ctx} item={w}/><Steps ctx={ctx} id={w.id} path={step} version={w.version} actions={['RETURN']}/></>}
    {w.state === 'ACCEPTED' && list.canSign && <HrForm t={v} id={'correct-' + w.id} label={v.a_CORRECT} submit={v.a_CORRECT} disabled={ctx.disabled} fields={[{ ...reasonField(v), max: 1000 }]}
      onSubmit={x => void ctx.run(voyageCommand(vessel, path, { expectedVersion: w.version, action: 'CORRECT', reason: x.reason }))}/>}
    <History ctx={ctx} rows={history} extra={i => history[i].action === 'ACCEPT' && <><br/>{v.acknowledged}</>}/>
  </div>
}
const officer = (v: Copy, list: HandoverList, id: string | null) => { const m = id && list.crew.find(x => x.assignmentId === id); return !id ? v.notRecorded : m ? <bdi>{memberText(v, m)}</bdi> : <bdi dir="ltr"><SystemValue value={id.slice(0, 8)}/></bdi> }

// The relieving officer signs in person: the standing orders are acknowledged here, never by the outgoing officer.
function AcceptForm({ ctx, item: w }: { ctx: View; item: Handover }) {
  const { v, vessel } = ctx, [read, setRead] = useState(false), box = 'accept-orders-' + w.id, check = useFormRules([!read && openField(box, v.acknowledge, 'required', ctx.language)], ctx.language)
  return <HrForm t={v} id={'accept-' + w.id} label={v.a_ACCEPT} submit={v.a_ACCEPT} zone={entryZone()} disabled={ctx.disabled} fields={[{ name: 'takenOverAt', kind: 'time', hint: v.takenOverHint }]}
    onSubmit={x => { if (check.pass()) void ctx.run(voyageCommand(vessel, `watch-handovers/${w.id}/state`, { expectedVersion: w.version, action: 'ACCEPT', standingOrdersAcknowledged: true, takenOverAt: x.takenOverAt })) }}>{check.summary}
    <label><input id={box} {...check.field(box)} type="checkbox" checked={read} onChange={e => setRead(e.target.checked)}/> {v.acknowledge}</label>{check.error(box)}</HrForm>
}

function HandoverForm({ ctx, list, item }: { ctx: View; list: HandoverList; item?: Handover }) {
  const { v, vessel } = ctx, c = item?.content, [id] = useState(() => item?.id ?? crypto.randomUUID())
  const crew = list.crew.map(m => [m.assignmentId, memberText(v, m)] as const), area = (name: 'traffic' | 'visibility' | 'machinery' | 'openOperations' | 'standingOrders' | 'notes'): Field =>
    ({ name, kind: 'area', size: 'medium', max: 2000, initial: c?.[name] ?? '', hint: name === 'openOperations' || name === 'machinery' || name === 'standingOrders' ? v.noneHint : undefined })
  // Officers that are no longer in the list stay selected, so that saving never drops a recorded person.
  const people = (value: string | null | undefined) => value && !crew.some(x => x[0] === value) ? [...crew, [value, value.slice(0, 8)] as const] : crew
  const fields: Field[] = [{ name: 'department', kind: 'select', required: true, options: departments.map(x => [x, v[`dep_${x}`]]), initial: c?.department },
    { name: 'watchStart', kind: 'time', initial: wall(c?.watchStart ?? null, entryZone()), iso: c?.watchStart }, { name: 'watchEnd', kind: 'time', initial: wall(c?.watchEnd ?? null, entryZone()), iso: c?.watchEnd },
    ...(list.crewState === 'AVAILABLE' ? [{ name: 'outgoingAssignmentId', kind: 'select', options: people(c?.outgoingAssignmentId), initial: c?.outgoingAssignmentId ?? '' },
      { name: 'incomingAssignmentId', kind: 'select', options: people(c?.incomingAssignmentId), initial: c?.incomingAssignmentId ?? '' }] satisfies Field[] : []),
    { name: 'navigationState', kind: 'select', options: navigationStates.map(x => [x, say(v, 'nav_' + x)]), initial: c?.navigationState ?? '' }, ...(['traffic', 'visibility', 'machinery', 'openOperations', 'standingOrders', 'notes'] as const).map(area)]
  return <HrForm page onCancel={() => ctx.go(item ? ctx.nav.href(item.id) : ctx.nav.back)} sections={[{ title: patternText('details'), fields: ['department', 'watchStart', 'watchEnd', 'outgoingAssignmentId', 'incomingAssignmentId', 'navigationState'] }, { fields: ['traffic'] }]} t={v} id={'handover-' + (item?.id ?? 'new')} label={item ? v.edit : v.newHandover} submit={v.save} zone={entryZone()} fields={fields} disabled={ctx.disabled} onSubmit={x => void ctx.run(voyageCommand(vessel, 'watch-handovers',
    { id, expectedVersion: item?.version ?? null, content: { outgoingAssignmentId: c?.outgoingAssignmentId ?? null, incomingAssignmentId: c?.incomingAssignmentId ?? null, ...x } }))}>
    {list.crewState === 'WITHHELD' && <p className="technical-note">{v.crewWithheld}</p>}</HrForm>
}

function VoyageRecord({ ctx }: { ctx: View }) {
  const { v, vessel, reload, nav } = ctx, fresh = nav.record === 'new'
  // The closing rule of the company comes with the list read of the vessel.
  const read = useHrData(`${vessel}:${nav.record}:${reload}`, signal => Promise.all([voyageApi.voyages(vessel, signal), fresh ? null : voyageApi.voyage(vessel, nav.record, signal)])), [list, detail] = read.data ?? []
  const back = <RecordHead language={ctx.language} nav={nav} title={fresh ? v.newVoyage : ''}/>
  if (!list) return <>{back}<HrState t={v} loading={read.loading} error={read.error} retry={ctx.refresh}/></>
  if (!detail) return <>{back}<p className="technical-note">{v.voyageNote}</p>{list.canWrite ? <VoyageForm ctx={ctx}/> : <p role="alert">{v.forbidden}</p>}</>
  return <VoyageDetail key={detail.voyage.revision} ctx={ctx} detail={detail} rule={list.closureRule}/>
}
/** The planned times in one row and the actual times in the next, as the form has them. */
const pairs = ([plannedDeparture, actualDeparture, plannedArrival, actualArrival]: [string, ReactNode][]): [string, ReactNode, undefined, boolean][] =>
  [plannedDeparture, plannedArrival, actualDeparture, actualArrival].map(([label, value], i) => [label, value, undefined, i % 2 === 0])
const times = (ctx: View, x: Pick<Voyage, 'content' | 'actualDepartureAt' | 'actualArrivalAt'>): [string, ReactNode][] => { const { v, language } = ctx, at = (iso: string | null) => showInstant(language, iso, v)
  return [[v.f_plannedDepartureAt, at(x.content.plannedDepartureAt)], [v.f_actualDepartureAt, at(x.actualDepartureAt)], [v.f_plannedArrivalAt, at(x.content.plannedArrivalAt)], [v.f_actualArrivalAt, at(x.actualArrivalAt)]] }

function VoyageDetail({ ctx, detail, rule }: { ctx: View; detail: VoyageView; rule: RuleRef | null }) {
  const { v, vessel, language, nav } = ctx, x = detail.voyage, canWrite = detail.canWrite, started = (x.actualDepartureAt ?? x.actualArrivalAt) !== null
  const canEdit = canWrite && x.state === 'DRAFT', canCancel = canWrite && x.state !== 'CANCELLED' && x.state !== 'CLOSED' && !started, show = (mode: 'edit' | 'remove') => () => nav.go(nav.href(x.id, mode))
  const step = `vessels/${encodeURIComponent(vessel)}/voyages/${x.id}/state`
  const actual = (event: 'DEPARTURE' | 'ARRIVAL', at: string | null) => <HrForm t={v} id={`${event}-${x.id}`} label={v[`record_${event}`]} submit={v.save} zone={entryZone()} disabled={ctx.disabled}
    fields={[{ name: 'occurredAt', kind: 'time', required: at === null, initial: wall(at, entryZone()), iso: at, hint: at === null ? undefined : v.actualHint }, { ...reasonField(v), required: at !== null || x.state === 'CANCELLED' || x.state === 'CLOSED', max: 1000 }]}
    onSubmit={y => void ctx.run(voyageCommand(vessel, `voyages/${x.id}/actuals`, { expectedVersion: x.version, event, occurredAt: y.occurredAt, reason: y.reason }))}/>
  const head = <RecordHead language={language} nav={nav} title={<><bdi>{x.content.code}</bdi> · <bdi>{x.content.fromPort ?? v.notRecorded} – {x.content.toPort ?? v.notRecorded}</bdi></>}
    badges={<><RecordState t={v} state={x.state}/><Badge tone={x.phase === 'CONFLICT' ? 'danger' : 'neutral'} data-phase={x.phase}>{v[`PHASE_${x.phase}`]}</Badge></>}
    edit={canEdit && nav.mode !== 'edit' ? show('edit') : null} remove={canCancel && nav.mode !== 'remove' ? { label: v.a_CANCEL, run: show('remove') } : null}/>
  if (nav.mode === 'edit' && canEdit) return <>{head}<VoyageForm ctx={ctx} item={x}/></>
  if (nav.mode === 'remove' && canCancel) return <>{head}<Facts items={times(ctx, x)}/><HrForm open t={v} id={'step-CANCEL-' + x.id} label={v.a_CANCEL} submit={v.a_CANCEL} disabled={ctx.disabled} fields={[{ ...reasonField(v), max: 1000 }]}
    onSubmit={y => void ctx.run(planningCommand(step, { expectedVersion: x.version, action: 'CANCEL', reason: y.reason }))}/></>
  return <div data-record={x.id}>{head}
    <AboutNote><p>{v.voyageNote}</p></AboutNote><RuleLine rule={rule} kind="VOYAGE_CLOSURE_RULE" language={language} go={ctx.go}/>
    <Facts page items={[[v.f_code, <bdi key="code">{x.content.code}</bdi>], [v.f_fromPort, note(x.content.fromPort, v)], [v.f_toPort, note(x.content.toPort, v)], ...pairs(times(ctx, x)), [v.f_notes, note(x.content.notes, v), 'full']]}/>
    {x.state === 'DRAFT' && <Missing t={v} fields={x.missingFields} label={v.missing}/>}
    {canWrite && <>
      {x.state === 'DRAFT' && x.missingFields.length === 0 && <Steps ctx={ctx} id={x.id} path={step} version={x.version} actions={['PLAN']}/>}
      {x.state === 'PLANNED' && <Steps ctx={ctx} id={x.id} path={step} version={x.version} actions={['REVISE']}/>}
      {actual('DEPARTURE', x.actualDepartureAt)}{actual('ARRIVAL', x.actualArrivalAt)}</>}
    <PortCalls ctx={ctx} voyage={x} calls={detail.portCalls} list={detail.portList} canWrite={canWrite && x.state !== 'CANCELLED' && x.state !== 'CLOSED'}/>
    {detail.canClose && rule && <CloseForm key={rule.id} ctx={ctx} item={x} rule={rule}/>}
    {detail.closures.length > 0 && <section aria-label={v.closures}><h3>{v.closures}</h3><ol className="hr-list">{detail.closures.map(c => <li key={c.revision} data-closure={c.revision}>
      {c.revision} · {showInstant(language, c.recordedAt, v)} · {c.actorIsYou ? v.you : v.otherPerson}<RuleLine rule={c.rule} kind="VOYAGE_CLOSURE_RULE" language={language} go={ctx.go}/><RuleAnswerList items={c.rule.items} answers={c.answers} language={language}/></li>)}</ol></section>}
    <History ctx={ctx} rows={detail.history} extra={i => { const r = detail.history[i]
      return r.action === 'DEPARTURE' || r.action === 'ARRIVAL' ? <><br/>{showInstant(language, r.action === 'DEPARTURE' ? r.actualDepartureAt : r.actualArrivalAt, v)}</> : null }}/>
  </div>
}
// 60.01 paragraph 261-266: the planned calls of this voyage in their order. A call is no port approval and no arrival; the ports come from the approved list of the company.
function PortCalls({ ctx, voyage, calls, list, canWrite }: { ctx: View; voyage: Voyage; calls: PortCall[]; list: RuleRef | null; canWrite: boolean }) {
  const { v, language } = ctx, at = (iso: string | null) => showInstant(language, iso, v), path = `voyages/${voyage.id}/port-calls`
  const form = (call?: PortCall) => <PortCallForm key={call ? call.id + call.revision : `new${ctx.reload}`} ctx={ctx} path={path} call={call} list={list} next={Math.max(0, ...calls.map(c => c.content.sequence)) + 1}/>
  return <section aria-label={v.portCalls}><h3>{v.portCalls}</h3><AboutNote><p>{v.portCallNote}</p></AboutNote>
    {!list && <RuleLine rule={null} kind="PORT_LIST" language={language} go={ctx.go}/>}
    {calls.length === 0 ? <p role="status" data-state="empty">{v.empty}</p> : <ol className="hr-list">{calls.map(c => <li key={c.id} data-port-call={c.id}><strong>{c.content.sequence} · <bdi>{c.portName}</bdi></strong> <small>({c.content.portCode})</small>{c.withdrawn && <> <Badge tone="neutral">{v.st_WITHDRAWN}</Badge></>}{!c.withdrawn && !c.portInList && <> <Badge tone="warning">{v.portNotInList}</Badge></>}
      <Facts items={[[v.f_terminal, note(c.content.terminal, v)], [v.f_plannedArrivalAt, at(c.content.plannedArrivalAt)], [v.f_plannedDepartureAt, at(c.content.plannedDepartureAt)], [v.f_notes, note(c.content.notes, v)]]}/>
      {canWrite && !c.withdrawn && <>{form(c)}<HrForm t={v} id={'withdraw-' + c.id} label={v.withdrawPortCall} submit={v.withdrawPortCall} disabled={ctx.disabled} fields={[{ ...reasonField(v), max: 1000 }]}
        onSubmit={y => void ctx.run(voyageCommand(ctx.vessel, path, { id: c.id, expectedVersion: c.version, content: c.content, withdraw: true, reason: y.reason }))}/></>}</li>)}</ol>}
    {canWrite && list && form()}
  </section>
}
function PortCallForm({ ctx, path, call, list, next }: { ctx: View; path: string; call?: PortCall; list: RuleRef | null; next: number }) {
  const { v } = ctx, c = call?.content, [id] = useState(() => call?.id ?? crypto.randomUUID()), ports = (list?.items ?? []).map((i): [string, string] => [i.key, `${i.text} (${i.key})`])
  if (call && !ports.some(([code]) => code === call.content.portCode)) ports.unshift([call.content.portCode, `${call.portName} (${call.content.portCode})`])
  return <HrForm t={v} id={'port-call-' + (call?.id ?? 'new')} label={call ? v.edit : v.addPortCall} submit={v.save} zone={entryZone()} disabled={ctx.disabled} fields={[{ name: 'sequence', kind: 'number', required: true, min: 1, max: 1000, initial: String(c?.sequence ?? next) },
    { name: 'portCode', kind: 'select', required: true, options: ports, initial: c?.portCode }, { name: 'terminal', max: 200, initial: c?.terminal ?? '' }, { name: 'plannedArrivalAt', rowStart: true, kind: 'time', initial: wall(c?.plannedArrivalAt ?? null, entryZone()), iso: c?.plannedArrivalAt },
    { name: 'plannedDepartureAt', kind: 'time', initial: wall(c?.plannedDepartureAt ?? null, entryZone()), iso: c?.plannedDepartureAt }, { name: 'notes', kind: 'area', max: 2000, initial: c?.notes ?? '' }]}
    onSubmit={y => void ctx.run(voyageCommand(ctx.vessel, path, { id, expectedVersion: call?.version ?? null, content: { ...y, sequence: Number(y.sequence) }, withdraw: false, reason: null }))}/>
}
// The company rule asks, a person who did not write this voyage answers. A required question that is not settled keeps the voyage open.
function CloseForm({ ctx, item: x, rule }: { ctx: View; item: Voyage; rule: RuleRef }) {
  const { v, vessel, language } = ctx, [draft, setDraft] = useState<AnswerDraft>({}), check = useFormRules(openAnswers('close-' + x.id, rule.items, draft, language), language)
  return <HrForm t={v} id={'close-' + x.id} label={v.closeVoyage} submit={v.closeVoyage} disabled={ctx.disabled} fields={[{ ...reasonField(v), max: 1000 }]}
    onSubmit={y => { if (check.pass()) void ctx.run(voyageCommand(vessel, `voyages/${x.id}/closure`, { expectedVersion: x.version, ruleId: rule.id, answers: answerBody(rule.items, draft), reason: y.reason })) }}>{check.summary}
    <RuleAnswers check={check} id={'close-' + x.id} items={rule.items} options={checkAnswers} draft={draft} onChange={setDraft} language={language} disabled={ctx.disabled}/></HrForm>
}
function VoyageForm({ ctx, item }: { ctx: View; item?: Voyage }) {
  const { v, vessel } = ctx, c = item?.content, [id] = useState(() => item?.id ?? crypto.randomUUID())
  return <HrForm page onCancel={() => ctx.go(item ? ctx.nav.href(item.id) : ctx.nav.back)} sections={[{ title: patternText('details'), fields: ['code', 'fromPort', 'toPort', 'plannedDepartureAt', 'plannedArrivalAt', 'notes'] }]} t={v} id={'voyage-' + (item?.id ?? 'new')} label={item ? v.edit : v.newVoyage} submit={v.save} zone={entryZone()} disabled={ctx.disabled} fields={[{ name: 'code', required: true, max: 64, initial: c?.code},
    { name: 'fromPort', initial: c?.fromPort ?? '' }, { name: 'toPort', initial: c?.toPort ?? '' }, { name: 'plannedDepartureAt', rowStart: true, kind: 'time', initial: wall(c?.plannedDepartureAt ?? null, entryZone()), iso: c?.plannedDepartureAt },
    { name: 'plannedArrivalAt', kind: 'time', initial: wall(c?.plannedArrivalAt ?? null, entryZone()), iso: c?.plannedArrivalAt }, { name: 'notes', kind: 'area', max: 2000, initial: c?.notes ?? '' }]}
    onSubmit={x => void ctx.run(voyageCommand(vessel, 'voyages', { id, expectedVersion: item?.version ?? null, content: x }))}/>
}

function ArrivalRecord({ ctx }: { ctx: View }) {
  const { v, vessel, reload, nav } = ctx, fresh = nav.record === 'new', view = useHrData(`${vessel}:${nav.record}:${reload}`, signal => voyageApi.arrival(vessel, signal, fresh ? null : nav.record)), data = view.data
  const back = <RecordHead language={ctx.language} nav={nav} title={fresh ? v.assess : ''}/>
  if (!data) return <>{back}<HrState t={v} loading={view.loading} error={view.error} retry={ctx.refresh}/></>
  const d = departure[ctx.language], row = data.voyages[0], open = data.canAssess ? data.voyages.filter(x => x.refusal === null) : []
  // A new assessment belongs to one voyage of the ship, so the voyage is chosen first. PO6-A: every voyage of the list is shown; one that
  // cannot be assessed (a draft, an arrived voyage) says why instead of the page claiming that the ship has no voyage.
  const route = (x: ArrivalRow) => <><bdi>{x.voyage.content.code}</bdi> · <bdi>{x.voyage.content.fromPort ?? v.notRecorded} – {x.voyage.content.toPort ?? v.notRecorded}</bdi></>
  // QA-007: the vessel is the first field of a new assessment opened by New of the grid; another vessel lists its own voyages.
  if (fresh) return <>{back}<NewRecordVesselField language={ctx.language}/><p className="technical-note">{v.arrivalNote}</p>{data.truncated && <p className="technical-note">{v.truncated}</p>}
    {data.voyages.length === 0 ? <p role="status" data-state="empty">{v.noVoyage}</p> : <>
      {!data.canAssess ? <p role="status" data-state="denied">{v.noAssessRight}</p> : open.length === 0 && <p role="status" data-state="none-open">{v.noPlannedVoyage}</p>}
      <ul className="hr-list">{data.voyages.map(x => <li key={x.voyage.id} data-voyage={x.voyage.id} data-open={open.includes(x) || undefined}>
        {open.includes(x) ? <Button type="button" variant="link" onClick={() => nav.go(nav.href(x.voyage.id))}>{route(x)}</Button> : <span>{route(x)}</span>} <RecordState t={v} state={x.voyage.state}/>
        {x.refusal && <span className="technical-note"> · {v[`code_${x.refusal}`]}</span>}</li>)}</ul></>}</>
  if (!row || row.voyage.id.toLowerCase() !== nav.record) return <>{back}<p role="alert">{v.notFound}</p></>
  return <section aria-label={row.voyage.content.code} data-record={row.voyage.id}>
    <RecordHead language={ctx.language} nav={nav} title={<><bdi>{row.voyage.content.code}</bdi> · <bdi>{row.voyage.content.fromPort ?? v.notRecorded} – {row.voyage.content.toPort ?? v.notRecorded}</bdi></>}
      badges={<><RecordState t={v} state={row.voyage.state}/><Badge tone="neutral">{v[`PHASE_${row.voyage.phase}`]}</Badge></>}/>
    <p className="technical-note">{v.arrivalNote}</p><RuleLine rule={data.checklist} kind="ARRIVAL_CHECKLIST" language={ctx.language} go={ctx.go}/>
    <Facts items={times(ctx, row.voyage)}/>
    {row.refusal ? <p className="technical-note">{v[`code_${row.refusal}`]}</p> : data.canAssess && (data.checklist ? <AssessForm key={data.checklist.id + reload} ctx={ctx} row={row} rule={data.checklist}/> : <Confirm t={v} label={v.assess} disabled={ctx.disabled} strong={false}
      onConfirm={() => void ctx.run(voyageCommand(vessel, `voyages/${row.voyage.id}/arrival-assessments`, { expectedVersion: row.voyage.version, ruleId: null, answers: null }))}/>)}
    <Assessments ctx={ctx} row={row}/>
    {row.assessments[0]?.current && (data.canDecide ? <DecideForm key={row.assessments[0].id} ctx={ctx} row={row} data={data}/> : <p className="technical-note">{v.noAppointment}</p>)}
    {row.decisions.length > 0 && <><h3>{d.decisions}</h3><ol className="hr-list">{row.decisions.map(x => <li key={x.id} data-decision={x.decision}>
      {d[`decision_${x.decision}`]} · {d.duty_Master} · {showInstant(ctx.language, x.recordedAt, v)} · {x.actorIsYou ? v.you : v.otherPerson}{x.validUntil && <> · {d.validUntil}: {showInstant(ctx.language, x.validUntil, v)}</>}{!x.current && <> · {v.outdated}</>}<br/><bdi>{x.reason}</bdi>
      {x.conditions.length > 0 && <><br/>{v.accepted}<ul>{x.conditions.map(c => <li key={c.component} data-condition={c.component}>{say(v, 'comp_' + c.component)}: <bdi>{c.safeguard}</bdi></li>)}</ul></>}</li>)}</ol></>}
  </section>
}
// One answer for every item of the company checklist; an unknown point stays unknown.
function AssessForm({ ctx, row, rule }: { ctx: View; row: ArrivalRow; rule: RuleRef }) {
  const { v, vessel, language } = ctx, last = row.assessments[0], [draft, setDraft] = useState<AnswerDraft>(() => last?.rule?.id === rule.id ? draftOf(last.answers) : {}), check = useFormRules(openAnswers('assess-' + row.voyage.id, rule.items, draft, language), language)
  return <HrForm t={v} id={'assess-' + row.voyage.id} label={v.assess} submit={v.assess} disabled={ctx.disabled} fields={[]}
    onSubmit={() => { if (check.pass()) void ctx.run(voyageCommand(vessel, `voyages/${row.voyage.id}/arrival-assessments`, { expectedVersion: row.voyage.version, ruleId: rule.id, answers: answerBody(rule.items, draft) })) }}>{check.summary}
    <RuleAnswers check={check} id={'assess-' + row.voyage.id} items={rule.items} options={checkAnswers} draft={draft} onChange={setDraft} language={language} disabled={ctx.disabled}/></HrForm>
}
// The release is offered only when the server would accept it; every open point then needs its own safeguard of the Master who signs.
function DecideForm({ ctx, row, data }: { ctx: View; row: ArrivalRow; data: Arrival }) {
  const { v, vessel, language } = ctx, d = departure[language], form = 'decide-' + row.voyage.id, release = row.releaseRefusal === null, path = `arrival-assessments/${row.assessments[0].id}/decisions`
  const shared: Field[] = [{ name: 'authorityId', kind: 'select', required: true, options: data.authorities.map(a => [a.id, `${d.duty_Master} ${a.id.slice(0, 8)}`]) }, { name: 'reason', kind: 'area', required: true, max: 2000, hint: d.reasonHint }]
  const named = { ...v, ...Object.fromEntries(row.releaseConditions.map(c => ['f_safeguard_' + c, `${v.safeguard}: ${say(v, 'comp_' + c)}`])) }
  return <>
    <HrForm t={v} id={form} label={d.decide} submit={v.save} disabled={ctx.disabled} fields={[{ name: 'decision', kind: 'select', required: true, options: (['HOLD', 'DENY'] as const).map(x => [x, d[`decision_${x}`]]) }, ...shared]}
      onSubmit={x => void ctx.run(voyageCommand(vessel, path, { expectedSequence: row.decisionSequence, ...x, conditions: null }))}/>
    {release ? <HrForm t={named} id={form + '-release'} label={d.decision_RELEASE} submit={d.decision_RELEASE} disabled={ctx.disabled} fields={[...shared, ...row.releaseConditions.map((c): Field => ({ name: 'safeguard_' + c, kind: 'area', required: true, max: 2000, hint: d.reasonHint }))]}
        onSubmit={x => void ctx.run(voyageCommand(vessel, path, { expectedSequence: row.decisionSequence, decision: 'RELEASE', authorityId: x.authorityId, reason: x.reason, conditions: row.releaseConditions.map(c => ({ component: c, safeguard: x['safeguard_' + c] })) }))}>
        <p className="technical-note">{v.releaseNote}</p></HrForm>
      : <p className="technical-banner" data-release={row.releaseRefusal}>{v.releaseNotNow} {say(v, 'code_' + row.releaseRefusal)}</p>}
  </>
}
function Assessments({ ctx, row }: { ctx: View; row: ArrivalRow }) {
  const { v, language } = ctx, d = departure[language]
  if (row.assessments.length === 0) return <p role="status" data-state="unknown">{v.noAssessment}</p>
  return <ol className="hr-list">{row.assessments.map((a, i) => <li key={a.id} data-assessment={a.state} data-current={a.current}>
    <Badge tone={a.state === 'BLOCKED' ? 'danger' : a.state === 'READY' ? 'info' : 'warning'}>{say(v, 'st_' + a.state)}</Badge> {d[`mode_${a.mode}`]} · {showInstant(language, a.recordedAt, v)} · {a.actorIsYou ? v.you : v.otherPerson}{a.validUntil && <> · {d.validUntil}: {showInstant(language, a.validUntil, v)}</>}{!a.current && <> · {v.outdated}</>}
    {a.rule && <RuleLine rule={a.rule} kind="ARRIVAL_CHECKLIST" language={language} go={ctx.go}/>}
    <details open={i === 0}><summary>{v.openPoints} ({a.items.filter(x => x.result !== 'PASS').length})</summary><ul>{a.items.map(x => <li key={x.component + x.result + x.reason} data-result={x.result ?? 'ACCESS_REQUIRED'}>
      {say(v, 'comp_' + x.component)}: {x.accessRequired || x.reason === null ? v.accessRequired : <>{d[`result_${x.result!}`]}{x.count! > 1 && <> × {x.count}</>} · {itemNote(v, x.reason, a.rule)} <bdi dir="ltr"><SystemValue value={x.reason}/></bdi></>}</li>)}</ul>{a.rule && <RuleAnswerList items={a.rule.items} answers={a.answers} language={language}/>}</details></li>)}</ol>
}
