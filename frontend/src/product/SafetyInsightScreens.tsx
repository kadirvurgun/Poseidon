import { formatMaybeDate } from '../lib/datetime'
import { useCallback, useState, type ReactNode } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { roleNames } from './technical-details'
import { DefinitionFacts, DefinitionPanel, RecordFacts, type GridColumn } from '../components/patterns'
import { occurring } from './ListGrid'
import { SafetyRecordGrid, textColumn, vesselText } from './SafetyRecordGrid'
import { VesselChoice } from './SafetyWorkScreens'
import { safetyScreensApi, type Contribution, type ControlStatusRow, type FleetEvent, type Observation } from './safety-screens-api'
import { day, effectName, Open, ownerHref, ownerName, PeriodScreen, utc, workState, type SafetyCopy, type SafetyScreenProps } from './safety-screens-view'
import { Grid, Missing, name, Panel, Read, Unavailable, word, type Column, type Go } from './technical-screens-view'
import { DateTimeText } from '../components/DateTimeText'
import { SystemValue } from '../components/CodeLabel'
import { codeLabel } from '../lib/code-label'
import { presentTitle } from '../lib/synthetic-text'
import { AboutNote } from '../components/patterns/AboutNote'

const unread = (pairs: readonly (readonly [string, string])[], x: SafetyCopy) => { const gaps = pairs.filter(([, state]) => state !== 'AVAILABLE')
  return gaps.length > 0 && <div className="technical-banner" role="status"><ul>{gaps.map(([label, state]) => <li key={label} data-state={state}>{label}: {word(x.t, 'sst_', state)}</li>)}</ul></div> }
// null, not an empty element: an empty table cell then reads "not recorded".
const list = (items: readonly ReactNode[]) => items.length ? <ul className="record-lines">{items.map((item, i) => <li key={i}>{item}</li>)}</ul> : null
const observed = (o: Observation, vessel: string, x: SafetyCopy, go: Go) => <><Open href={ownerHref('SAFETY_EVENT', vessel, o.eventId)} text={o.eventNo} go={go}/> {o.name} · {word(x.e, 'bf_', o.function)} · {word(x.e, 'bp_', o.performance)} · {utc(o.approvedAt)}</>

// 13.05 safety-barrier-health; 50.01 Rev3. Barrier references written in risk assessments, with what approved investigations saw.
// The condition is UNKNOWN for every barrier: a past observation or a planned control is not a tested barrier.
export function BarrierScreen({ vessel, x, go }: SafetyScreenProps & { vessel: string | null }) {
  const [open, setOpen] = useState<string | null>(null), load = useCallback((signal: AbortSignal) => safetyScreensApi.controlsFleet(vessel, signal), [vessel])
  return <Read load={load} x={x}>{view => {
    type Row = typeof view.barriers[number]
    const key = (r: Row) => `${r.vesselId}/${r.barrier.reference}`, picked = view.barriers.find(r => key(r) === open)
    const unknown = <Badge tone="warning" data-state="UNKNOWN">{x.t.unknown}</Badge>
    const risks = (r: Row) => list(r.barrier.assessments.map(a => <><Open href={ownerHref('RISK_ASSESSMENT', r.vesselId, a.id)} text={name(a.assessmentNo, a.title)} go={go}/> {word(x.r, 'st_', a.state)}</>))
    const seen = (r: Row) => list(r.barrier.observations.map(o => observed(o, r.vesselId, x, go)))
    const columns: GridColumn<Row>[] = [textColumn('barrier', x.e.barrier, r => r.barrier.reference), { key: 'condition', keep: true, header: x.s.f_CONDITION, value: () => x.t.unknown, cell: () => unknown },
      { key: 'risks', header: x.risks, value: r => r.barrier.assessments.map(a => name(a.assessmentNo, a.title)).join(' '), cell: risks }, { key: 'observations', header: x.o.observations, value: r => r.barrier.observations.map(o => `${o.eventNo} ${o.name}`).join(' '), cell: seen }]
    return <><section aria-label={x.s.list}>{unread([[x.risks, view.riskState], [x.events, view.eventState]], x)}
      <SafetyRecordGrid id="safety-barrier-health" label={x.s.list} language={x.language} rows={view.barriers} columns={columns} rowKey={key} rowLabel={r => `${r.barrier.reference} · ${r.vesselCode}`} onOpen={r => setOpen(key(r))} activeKey={open} emptyText={x.s.empty}
        panel={picked ? <DefinitionPanel key={open} title={picked.barrier.reference} eyebrow={vesselText(picked)} language={x.language} onClose={() => setOpen(null)} testId="barrier-record"
          actions={<Button variant="outline" onClick={() => go(`/app/control-effectiveness/${picked.vesselId}`)}>{x.effectivenessTitle}</Button>}>
          <DefinitionFacts items={[{ key: 'condition', label: x.s.f_CONDITION, value: unknown }, { key: 'risks', label: x.risks, value: risks(picked) ?? x.t.notSet },
            { key: 'controls', label: x.r.controls, value: list(picked.barrier.controls.map(c => <>{c.description}{c.required && <> · {x.r.required}</>}{c.owner && <> · {c.owner}</>}</>)) ?? x.t.notSet }, { key: 'observations', label: x.o.observations, value: seen(picked) ?? x.t.notSet }]}/></DefinitionPanel> : null}/>
      {vessel && <Button variant="outline" onClick={() => go(`/app/control-effectiveness/${vessel}`)}>{x.effectivenessTitle}</Button>}</section>
      {view.unlinked.length > 0 && <Panel title={x.o.unlinked}>{list(view.unlinked.map(o => <>{vessel === null && <>{vesselText(o)} · </>}{observed(o.observation, o.vesselId, x, go)}</>))}</Panel>}<Missing fields={view.notRecorded} x={x}/></>
  }}</Read>
}

// 13.05 control-effectiveness (detail screen, "Menüde: Hayır"). Completed, verified and effective stay separate; only a dated human review is an outcome.
export function EffectivenessScreen({ vessel, x, go }: SafetyScreenProps & { vessel: string | null }) {
  const load = useCallback((signal: AbortSignal) => safetyScreensApi.controlsFleet(vessel, signal), [vessel])
  return <Read load={load} x={x}>{view => {
    type Row = typeof view.effectiveness[number]
    const columns: GridColumn<Row>[] = [textColumn('reference', x.o.reference, r => r.record.reference), { ...textColumn<Row>('source', x.o.source, r => ownerName(r.record.owner, x)), filter: occurring(view.effectiveness, r => ownerName(r.record.owner, x), v => v) },
      textColumn('title', x.r.fieldTitle, r => r.record.title), textColumn('state', x.e.colState, r => workState(r.record.owner, r.record.state, x)),
      { ...textColumn<Row>('effectiveness', x.e.effectiveness, r => effectName(r.record.effectiveness, x), r => <Badge tone={r.record.effectiveness === 'EFFECTIVE' ? 'neutral' : 'warning'} data-state={r.record.effectiveness}>{effectName(r.record.effectiveness, x)}</Badge>), keep: true, filter: occurring(view.effectiveness, r => effectName(r.record.effectiveness, x), v => v) },
      textColumn('reviewedAt', x.o.reviewedAt, r => r.record.reviewedAt, r => utc(r.record.reviewedAt)), textColumn('followUp', x.o.followUp, r => r.record.effectiveness === 'NOT_EFFECTIVE' && r.record.owner === 'SAFETY_ACTION' ? (r.record.followedUp ? x.r.yes : x.r.no) : null)]
    return <><section aria-label={x.s.list}>{unread([[x.e.actionsHeading, view.eventState], [x.defects, view.defectState]], x)}
      <SafetyRecordGrid id="control-effectiveness" label={x.s.list} language={x.language} rows={view.effectiveness} columns={columns} rowKey={r => `${r.vesselId}/${r.record.owner}${r.record.key}`} rowLabel={r => name(r.record.reference, r.record.title) || ownerName(r.record.owner, x)} oneVessel={vessel !== null}
        onOpen={r => go(ownerHref(r.record.owner, r.vesselId, r.record.id))} emptyText={x.s.empty} scope={vessel === null ? <VesselChoice fleet={view.fleet} x={x} onVessel={id => go(`/app/control-effectiveness/${id}`)}/> : undefined}/>
      <Button variant="outline" onClick={() => go(`/app/safety-barrier-health${vessel ? '/' + vessel : ''}`)}>{x.barriersTitle}</Button></section><Missing fields={['PERFORMANCE_STANDARD', 'BARRIER_TEST']} x={x}/></>
  }}</Read>
}

export type Pattern = { kind: 'CATEGORY' | 'BARRIER'; value: string; events: FleetEvent[] }
// Deterministic and unweighted: the same recorded event type, or the same barrier reference, on at least two vessels.
// Sorted by name, never by size: a size order would be a ranking of vessels or causes.
export function patterns(items: readonly FleetEvent[]): Pattern[] {
  const groups = new Map<string, Pattern>()
  const add = (kind: Pattern['kind'], value: string | null, event: FleetEvent) => { if (!value) return
    const key = kind + ':' + value, group = groups.get(key) ?? { kind, value, events: [] }
    if (!group.events.includes(event)) group.events.push(event)
    groups.set(key, group) }
  for (const event of items) { add('CATEGORY', event.category, event); for (const barrier of event.barriers) add('BARRIER', barrier.reference, event) }
  return [...groups.values()].filter(g => new Set(g.events.map(e => e.vesselId)).size > 1).sort((a, b) => a.kind === b.kind ? (a.value < b.value ? -1 : 1) : a.kind < b.kind ? 1 : -1)
}

// What the report, the approved investigation and the actions say about one event. People are shown by role; an empty line reads "not recorded".
const roleText = (codes: readonly string[], x: SafetyCopy) => codes.length ? roleNames(codes, x.language) : null
function EventFacts({ event: e, x }: { event: FleetEvent; x: SafetyCopy }) {
  const facts: readonly (readonly [string, ReactNode])[] = [[x.e.colOccurred, utc(e.occurredAt) ?? (e.occurredOn && <DateTimeText value={e.occurredOn}/>)], [x.e.colSeverity, e.severity === null ? x.t.unknown : word(x.e, 'sev_', e.severity)], [x.e.colState, word(x.e, 's_', e.state)], [x.e.f_immediate_action_text, e.immediateAction],
    [x.ev.requirement, e.requirement], [x.ev.evidence, e.hasEvidence ? x.o.hasFile : x.ev.evidenceNone], [x.ev.fleetChange, e.fleetChange], [x.ev.notes, e.notes], [x.o.recorded, utc(e.submittedAt)]]
  return <><div className="record-plain"><RecordFacts groups={[{ items: facts.map(([label, value]) => ({ key: label, label, value: value ?? x.t.notSet })) }]}/></div>
    {e.actions.length > 0 && <ul>{e.actions.map(a => <li key={a.id}>{presentTitle(a.title)} · {x.e.owner}: {roleText(a.ownerRoles, x) ?? x.t.notSet} · {x.s.f_VERIFIER}: {roleText(a.verifierRoles, x) ?? x.t.notSet} · {x.o.verifiedAt}: {utc(a.verifiedAt) ?? x.t.notSet} · {x.o.effectReview}: {a.reviewedAt ? `${utc(a.reviewedAt)} · ${a.review ?? ''}` : x.t.notSet}</li>)}</ul>}</>
}

export type FleetScreen = 'safety-performance' | 'fleet-risk-clusters' | 'fleet-learning'
// 64.01 Rev3. Records only: without a published privacy policy no count, rate, trend or comparison may be shown, so none is calculated.
export function FleetSafetyScreen({ screen, x, go }: SafetyScreenProps & { screen: FleetScreen }) {
  return <PeriodScreen x={x}>{period => <FleetRead key={period.from + period.to} period={period} screen={screen} x={x} go={go}/>}</PeriodScreen>
}
function FleetRead({ period, screen, x, go }: SafetyScreenProps & { period: { from: string; to: string }; screen: FleetScreen }) {
  const load = useCallback((signal: AbortSignal) => safetyScreensApi.fleet(period.from, period.to, signal), [period.from, period.to])
  const event = (e: FleetEvent) => <Open href={ownerHref('SAFETY_EVENT', e.vesselId, e.eventId)} text={name(e.eventNo, e.summary)} go={go}/>
  const category = (value: string | null) => value === null ? x.t.unknown : word(x.e, 'cat_', value)
  const columns: Column<FleetEvent>[] = [[x.c.vessel, e => name(e.vesselCode, e.vesselName)], [x.o.reference, event], [x.e.colCategory, e => category(e.category)], [x.e.colState, e => word(x.e, 's_', e.state)],
    [x.e.colSeverity, e => e.severity === null ? x.t.unknown : word(x.e, 'sev_', e.severity)], [x.e.colOccurred, e => utc(e.occurredAt) ?? (e.occurredOn && <DateTimeText value={e.occurredOn}/>)], [x.o.recorded, e => utc(e.submittedAt)],
    [x.e.actionsHeading, e => list(e.actions.map(a => <>{presentTitle(a.title)} · {word(x.e, 'as_', a.state)} · {x.e.due} <DateTimeText value={a.dueDate}/>{a.overdue && <> <Badge tone="danger">{x.e.overdue}</Badge></>} · {x.e.effectiveness}: {effectName(a.effectiveness, x)}</>))],
    [x.e.rootCauses, e => list(e.causes.map(c => c.statement))], [x.o.details, e => <details><summary>{x.o.details}</summary><EventFacts event={e} x={x}/></details>]]
  return <Read load={load} x={x}>{view => {
    if (view.state === 'UNKNOWN') return <Panel title={x.s.list}><Unavailable reason={view.reason} x={x}/></Panel>
    const learning = view.items.filter(e => e.investigationApproved), found = screen === 'fleet-risk-clusters' ? patterns(view.items) : []
    return <><p className="technical-banner" role="status" data-state={view.metricState}>{x.o.metricNote}</p><AboutNote><p>{x.o.confidentialNote}</p></AboutNote>
      {screen === 'safety-performance' ? <Panel title={x.s.list}><Grid rows={view.items} id={e => e.eventId} columns={columns} search={e => name(e.vesselCode, name(e.eventNo, e.summary))} caption={x.s.list} x={x} tally={false}/></Panel>
        : screen === 'fleet-learning' ? (learning.length === 0 ? <Panel title={x.s.list}><p role="status">{x.o.noLearning}</p></Panel> : learning.map(e => <Panel key={e.eventId} title={name(e.eventNo, e.summary)}>
          <p>{name(e.vesselCode, e.vesselName)} · {category(e.category)} · {e.operationContext === null ? x.t.unknown : word(x.e, 'ctx_', e.operationContext)} · {event(e)}</p>
          <h3>{x.e.rootCauses}</h3>{list(e.causes.map(c => <>{c.statement} · {word(x.e, 'v_', c.verification)}</>))}{!e.causes.length && <p>{x.t.notSet}</p>}
          {e.uncertainties.length > 0 && <><h3>{x.e.uncertainties}</h3>{list(e.uncertainties)}</>}
          {e.barriers.length > 0 && <><h3>{x.e.barriers}</h3>{list(e.barriers.map(b => <>{presentTitle(b.name)} · {word(x.e, 'bp_', b.performance)}</>))}</>}
          <h3>{x.e.actionsHeading}</h3>{list(e.actions.map(a => <>{presentTitle(a.title)} · {word(x.e, 'as_', a.state)} · {x.e.effectiveness}: {effectName(a.effectiveness, x)}</>))}{!e.actions.length && <p>{x.e.noActions}</p>}<h3>{x.o.details}</h3><EventFacts event={e} x={x}/></Panel>))
        : <><AboutNote><p>{x.o.patternNote}</p></AboutNote>{found.length === 0 ? <Panel title={x.s.list}><p role="status">{x.o.noPattern}</p></Panel> : found.map(g => <Panel key={g.kind + g.value} title={`${g.kind === 'CATEGORY' ? x.o.sameCategory : x.o.sameBarrier}: ${g.kind === 'CATEGORY' ? category(g.value) : g.value}`}>
          {list(g.events.map(e => <>{name(e.vesselCode, e.vesselName)} · {event(e)}<details><summary>{x.o.details}</summary><EventFacts event={e} x={x}/></details></>))}</Panel>)}</>}
      <Missing fields={view.notRecorded} x={x}/></>
  }}</Read>
}

// 13.05 fleet-control-tower (64.01) for every vessel of the reader and safety-intelligence (60.03) for one vessel: the same control records.
export function ControlStatusScreen({ vessel, x }: SafetyScreenProps & { vessel: string | null }) {
  const [offset, setOffset] = useState(0), load = useCallback((signal: AbortSignal) => safetyScreensApi.status(vessel, offset, signal), [vessel, offset])
  const verification = { VERIFIED: x.t.oc_VERIFIED, REVIEW_REQUIRED: x.t.rs_REVIEW_REQUIRED, UNVERIFIED: x.e.v_UNVERIFIED }
  const [open, setOpen] = useState<string | null>(null), key = (c: ControlStatusRow) => c.vesselId + c.controlId
  const verified = (c: ControlStatusRow) => <Badge tone={c.verificationState === 'VERIFIED' ? 'neutral' : 'warning'} data-state={c.verificationState}>{verification[c.verificationState]}</Badge>
  const missing = (c: ControlStatusRow) => list(c.missing.map(m => <SystemValue key={m} value={m}/>)), owner = (c: ControlStatusRow) => c.ownerAssigned ? roleText(c.ownerRoles, x) ?? x.s.assigned : x.t.notSet
  const facts = (c: ControlStatusRow): [string, ReactNode][] => [[x.requirements, list(c.requirements.map(r => [r.instrument, r.clause, r.edition, r.effectiveDate && formatMaybeDate(r.effectiveDate, { locale: x.language }), r.authority, r.sourceTitle].filter(Boolean).join(' · ') || x.t.unknown))],
    [x.e.colState, word(x.r, 'st_', c.definitionState)], [x.p.criticality, c.critical === null ? x.t.unknown : c.critical ? x.r.yes : x.r.no], [x.e.owner, owner(c)], [x.o.frequency, c.frequency], [x.o.evidencePolicy, c.evidencePolicy], [x.s.verified, verified(c)], [x.s.f_VERIFIER, roleText(c.verifierRoles, x)],
    [x.o.verifiedAt, utc(c.lastVerifiedAt)], [x.o.recorded, utc(c.recordedAt)], [x.o.validity, <span data-state={c.timeState}>{x.time[c.timeState] ?? c.timeState}</span>], [x.s.missingReasons, missing(c)]]
  const columns = (rows: readonly ControlStatusRow[]): GridColumn<ControlStatusRow>[] => [
    textColumn('control', x.o.control, c => c.title, c => <>{c.title ?? x.t.notSet}{c.critical === true && <> <Badge tone="warning">{x.t.sv_CRITICAL}</Badge></>}{c.critical === null && <> <Badge tone="warning">{x.p.criticality}: {x.t.unknown}</Badge></>}</>),
    { ...textColumn<ControlStatusRow>('state', x.e.colState, c => word(x.r, 'st_', c.definitionState)), keep: true, filter: occurring(rows, c => word(x.r, 'st_', c.definitionState), v => v) }, textColumn('owner', x.e.owner, owner),
    { ...textColumn<ControlStatusRow>('verified', x.s.verified, c => verification[c.verificationState], verified), keep: true, filter: occurring(rows, c => verification[c.verificationState], v => v) }, textColumn('verifiedAt', x.o.verifiedAt, c => c.lastVerifiedAt, c => utc(c.lastVerifiedAt)),
    // QA-027: validity and the missing reasons (why a control is not verified) stay in sight.
    { ...textColumn<ControlStatusRow>('validity', x.o.validity, c => x.time[c.timeState] ?? c.timeState, c => <span data-state={c.timeState}>{x.time[c.timeState] ?? c.timeState}</span>), defaultHidden: false }, { key: 'missing', defaultHidden: false, header: x.s.missingReasons, value: c => c.missing.map(m => codeLabel(m, x.language)).join(' · '), cell: missing }]
  return <Read load={load} x={x}>{view => { const picked = view.items.find(c => key(c) === open)
    return <><section aria-label={x.s.list}>
    <SafetyRecordGrid id={vessel === null ? 'fleet-control-tower' : 'safety-intelligence'} label={x.s.list} language={x.language} rows={view.items} columns={columns(view.items)} rowKey={key} rowLabel={c => `${c.title ?? x.t.notSet} · ${c.vesselCode}`} onOpen={c => setOpen(key(c))} activeKey={open} emptyText={x.s.empty}
      panel={picked ? <DefinitionPanel key={open} title={picked.title ?? x.t.notSet} eyebrow={vesselText(picked)} language={x.language} onClose={() => setOpen(null)} testId="control-record">
        <DefinitionFacts items={facts(picked).map(([label, value]) => ({ key: label, label, value: value ?? x.t.notSet }))}/></DefinitionPanel> : null}/>
    {(offset > 0 || view.hasMore) && <nav className="technical-actions" aria-label={x.c.pages}><Button variant="outline" disabled={offset === 0} onClick={() => setOffset(n => Math.max(0, n - view.limit))}>{x.c.previous}</Button>
      <Button variant="outline" disabled={!view.hasMore} onClick={() => setOffset(n => n + view.limit)}>{x.c.next}</Button></nav>}</section><Missing fields={view.notRecorded} x={x}/></> }}</Read>
}

// 61.01 Rev3 §42: only the signed-in person's own records. No points, rank, comparison or view of another person.
export function MyImpactScreen({ x, go }: SafetyScreenProps) {
  // Own records only, so the page opens on them at once: the last 90 days, with the period in the toolbar of the grid.
  const [period, setPeriod] = useState(() => ({ from: day(90), to: day(-1) })), [draft, setDraft] = useState(period), days = (Date.parse(draft.to) - Date.parse(draft.from)) / 86400000
  const toolbar = <form className="grid-filters" aria-label={x.s.period} onSubmit={e => { e.preventDefault(); if (days > 0 && days <= 366) setPeriod(draft) }}>
    <label>{x.s.periodFrom}<input type="date" value={draft.from} max={draft.to} onChange={e => setDraft({ ...draft, from: e.target.value })}/></label>
    <label>{x.s.periodToExclusive}<input type="date" value={draft.to} min={draft.from} max={day(-1)} onChange={e => setDraft({ ...draft, to: e.target.value })}/></label>
    <Button type="submit" variant="outline" disabled={!(days > 0 && days <= 366)}>{x.o.show}</Button></form>
  return <ImpactRead key={period.from + period.to} period={period} x={x} go={go} toolbar={toolbar}/>
}
function ImpactRead({ period, x, go, toolbar }: SafetyScreenProps & { period: { from: string; to: string }; toolbar: ReactNode }) {
  const load = useCallback((signal: AbortSignal) => safetyScreensApi.impact(period.from, period.to, signal), [period.from, period.to])
  const owner = (i: Contribution) => i.kind === 'RISK_ACKNOWLEDGED' ? 'RISK_ASSESSMENT' as const : i.kind === 'REPORT' ? 'SAFETY_EVENT' as const : 'SAFETY_ACTION' as const
  const kind = (i: Contribution) => ({ REPORT: x.o.kindReport, ACTION_COMPLETED: x.o.kindAction, RISK_ACKNOWLEDGED: x.o.kindRisk })[i.kind]
  const columns = (rows: readonly Contribution[]): GridColumn<Contribution>[] => [{ ...textColumn<Contribution>('kind', x.o.contribution, kind), filter: occurring(rows, kind, v => v) }, textColumn('reference', x.o.reference, i => i.reference), textColumn('title', x.r.fieldTitle, i => i.title),
    textColumn('state', x.e.colState, i => workState(owner(i), i.state, x)), textColumn('recorded', x.o.recorded, i => i.recordedAt, i => utc(i.recordedAt))]
  return <Read load={load} x={x}>{view => <><section aria-label={x.s.list}>{unread([[x.events, view.eventState], [x.risks, view.riskState]], x)}
    <SafetyRecordGrid id="my-safety-impact" label={x.s.list} language={x.language} rows={view.items} columns={columns(view.items)} rowKey={i => i.kind + i.id + i.recordedAt} rowLabel={i => name(i.reference, i.title)} onOpen={i => go(ownerHref(owner(i), i.vesselId, i.id))} emptyText={x.s.empty} toolbar={toolbar}/></section><Missing fields={view.notRecorded} x={x}/></>}</Read>
}
