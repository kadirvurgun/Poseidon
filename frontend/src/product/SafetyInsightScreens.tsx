import { useCallback, useState, type ReactNode } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { roleNames } from './technical-details'
import { safetyScreensApi, type BarrierRow, type Contribution, type ControlStatusRow, type EffectivenessRow, type FleetEvent, type Observation } from './safety-screens-api'
import { effectName, Open, ownerHref, ownerName, PeriodScreen, utc, workState, type SafetyCopy, type SafetyScreenProps } from './safety-screens-view'
import { Grid, Missing, name, Panel, Read, Unavailable, word, type Column, type Go } from './technical-screens-view'
import { DateTimeText } from '../components/DateTimeText'
import { SystemValue } from '../components/CodeLabel'
import { presentTitle } from '../lib/synthetic-text'

type VesselProps = SafetyScreenProps & { vessel: string }
const unread = (pairs: readonly (readonly [string, string])[], x: SafetyCopy) => { const gaps = pairs.filter(([, state]) => state !== 'AVAILABLE')
  return gaps.length > 0 && <div className="technical-banner" role="status"><ul>{gaps.map(([label, state]) => <li key={label} data-state={state}>{label}: {word(x.t, 'sst_', state)}</li>)}</ul></div> }
// null, not an empty element: an empty table cell then reads "not recorded".
const list = (items: readonly ReactNode[]) => items.length ? <ul>{items.map((item, i) => <li key={i}>{item}</li>)}</ul> : null
const observed = (o: Observation, vessel: string, x: SafetyCopy, go: Go) => <><Open href={ownerHref('SAFETY_EVENT', vessel, o.eventId)} text={o.eventNo} go={go}/> {o.name} · {word(x.e, 'bf_', o.function)} · {word(x.e, 'bp_', o.performance)} · {utc(o.approvedAt)}</>

// 13.05 safety-barrier-health; 50.01 Rev3. Barrier references written in risk assessments, with what approved investigations saw.
// The condition is UNKNOWN for every barrier: a past observation or a planned control is not a tested barrier.
export function BarrierScreen({ vessel, x, go }: VesselProps) {
  const load = useCallback((signal: AbortSignal) => safetyScreensApi.controls(vessel, signal), [vessel])
  const columns: Column<BarrierRow>[] = [[x.e.barrier, b => b.reference], [x.s.f_CONDITION, b => <Badge tone="warning" data-state={b.condition}>{x.t.unknown}</Badge>],
    [x.risks, b => list(b.assessments.map(a => <><Open href={ownerHref('RISK_ASSESSMENT', vessel, a.id)} text={name(a.assessmentNo, a.title)} go={go}/> {word(x.r, 'st_', a.state)}</>))],
    [x.r.controls, b => list(b.controls.map(c => <>{c.description}{c.required && <> · {x.r.required}</>}{c.owner && <> · {c.owner}</>}</>))],
    [x.o.observations, b => list(b.observations.map(o => observed(o, vessel, x, go)))]]
  return <Read load={load} x={x}>{view => <><Panel title={x.s.list}>{unread([[x.risks, view.riskState], [x.events, view.eventState]], x)}<p className="technical-note">{x.o.confidentialNote}</p>
    <Grid rows={view.barriers} id={b => b.reference} columns={columns} search={b => b.reference} caption={x.s.list} x={x}/>
    <Button variant="outline" onClick={() => go(`/app/control-effectiveness/${vessel}`)}>{x.effectivenessTitle}</Button></Panel>
    {view.unlinked.length > 0 && <Panel title={x.o.unlinked}>{list(view.unlinked.map(o => observed(o, vessel, x, go)))}</Panel>}<Missing fields={view.notRecorded} x={x}/></>}</Read>
}

// 13.05 control-effectiveness (detail screen, "Menüde: Hayır"). Completed, verified and effective stay separate; only a dated human review is an outcome.
export function EffectivenessScreen({ vessel, x, go }: VesselProps) {
  const load = useCallback((signal: AbortSignal) => safetyScreensApi.controls(vessel, signal), [vessel])
  const columns: Column<EffectivenessRow>[] = [[x.o.reference, r => <Open href={ownerHref(r.owner, vessel, r.id)} text={r.reference ?? x.t.openSource} go={go}/>], [x.o.source, r => ownerName(r.owner, x)], [x.r.fieldTitle, r => r.title],
    [x.e.colState, r => workState(r.owner, r.state, x)], [x.e.effectiveness, r => <Badge tone={r.effectiveness === 'EFFECTIVE' ? 'neutral' : 'warning'} data-state={r.effectiveness}>{effectName(r.effectiveness, x)}</Badge>],
    [x.o.reviewedAt, r => utc(r.reviewedAt)], [x.o.followUp, r => r.effectiveness === 'NOT_EFFECTIVE' && r.owner === 'SAFETY_ACTION' ? (r.followedUp ? x.r.yes : x.r.no) : null]]
  return <Read load={load} x={x}>{view => <><Panel title={x.s.list}>{unread([[x.e.actionsHeading, view.eventState], [x.defects, view.defectState]], x)}<p className="technical-note">{x.o.confidentialNote}</p>
    <Grid rows={view.effectiveness} id={r => r.owner + r.key} columns={columns} search={r => name(r.reference, r.title)} caption={x.s.list} x={x} tally={false}/>
    <Button variant="outline" onClick={() => go(`/app/safety-barrier-health/${vessel}`)}>{x.barriersTitle}</Button></Panel><Missing fields={['PERFORMANCE_STANDARD', 'BARRIER_TEST']} x={x}/></>}</Read>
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
  const facts: readonly (readonly [string, ReactNode])[] = [[x.e.colOccurred, utc(e.occurredAt) ?? e.occurredOn], [x.e.colSeverity, e.severity === null ? x.t.unknown : word(x.e, 'sev_', e.severity)], [x.e.colState, word(x.e, 's_', e.state)], [x.e.f_immediate_action_text, e.immediateAction],
    [x.ev.requirement, e.requirement], [x.ev.evidence, e.hasEvidence ? x.o.hasFile : x.ev.evidenceNone], [x.ev.fleetChange, e.fleetChange], [x.ev.notes, e.notes], [x.o.recorded, utc(e.submittedAt)]]
  return <><dl className="risk-facts">{facts.map(([label, value]) => <div key={label}><dt>{label}</dt><dd>{value ?? x.t.notSet}</dd></div>)}</dl>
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
    [x.e.colSeverity, e => e.severity === null ? x.t.unknown : word(x.e, 'sev_', e.severity)], [x.e.colOccurred, e => utc(e.occurredAt) ?? e.occurredOn], [x.o.recorded, e => utc(e.submittedAt)],
    [x.e.actionsHeading, e => list(e.actions.map(a => <>{presentTitle(a.title)} · {word(x.e, 'as_', a.state)} · {x.e.due} <DateTimeText value={a.dueDate}/>{a.overdue && <> <Badge tone="danger">{x.e.overdue}</Badge></>} · {x.e.effectiveness}: {effectName(a.effectiveness, x)}</>))],
    [x.e.rootCauses, e => list(e.causes.map(c => c.statement))], [x.o.details, e => <details><summary>{x.o.details}</summary><EventFacts event={e} x={x}/></details>]]
  return <Read load={load} x={x}>{view => {
    if (view.state === 'UNKNOWN') return <Panel title={x.s.list}><Unavailable reason={view.reason} x={x}/></Panel>
    const learning = view.items.filter(e => e.investigationApproved), found = screen === 'fleet-risk-clusters' ? patterns(view.items) : []
    return <><p className="technical-banner" role="status" data-state={view.metricState}>{x.o.metricNote}</p><p className="technical-note">{x.o.confidentialNote}</p>
      {screen === 'safety-performance' ? <Panel title={x.s.list}><Grid rows={view.items} id={e => e.eventId} columns={columns} search={e => name(e.vesselCode, name(e.eventNo, e.summary))} caption={x.s.list} x={x} tally={false}/></Panel>
        : screen === 'fleet-learning' ? (learning.length === 0 ? <Panel title={x.s.list}><p role="status">{x.o.noLearning}</p></Panel> : learning.map(e => <Panel key={e.eventId} title={name(e.eventNo, e.summary)}>
          <p>{name(e.vesselCode, e.vesselName)} · {category(e.category)} · {e.operationContext === null ? x.t.unknown : word(x.e, 'ctx_', e.operationContext)} · {event(e)}</p>
          <h3>{x.e.rootCauses}</h3>{list(e.causes.map(c => <>{c.statement} · {word(x.e, 'v_', c.verification)}</>))}{!e.causes.length && <p>{x.t.notSet}</p>}
          {e.uncertainties.length > 0 && <><h3>{x.e.uncertainties}</h3>{list(e.uncertainties)}</>}
          {e.barriers.length > 0 && <><h3>{x.e.barriers}</h3>{list(e.barriers.map(b => <>{presentTitle(b.name)} · {word(x.e, 'bp_', b.performance)}</>))}</>}
          <h3>{x.e.actionsHeading}</h3>{list(e.actions.map(a => <>{presentTitle(a.title)} · {word(x.e, 'as_', a.state)} · {x.e.effectiveness}: {effectName(a.effectiveness, x)}</>))}{!e.actions.length && <p>{x.e.noActions}</p>}<h3>{x.o.details}</h3><EventFacts event={e} x={x}/></Panel>))
        : <><p className="technical-note">{x.o.patternNote}</p>{found.length === 0 ? <Panel title={x.s.list}><p role="status">{x.o.noPattern}</p></Panel> : found.map(g => <Panel key={g.kind + g.value} title={`${g.kind === 'CATEGORY' ? x.o.sameCategory : x.o.sameBarrier}: ${g.kind === 'CATEGORY' ? category(g.value) : g.value}`}>
          {list(g.events.map(e => <>{name(e.vesselCode, e.vesselName)} · {event(e)}<details><summary>{x.o.details}</summary><EventFacts event={e} x={x}/></details></>))}</Panel>)}</>}
      <Missing fields={view.notRecorded} x={x}/></>
  }}</Read>
}

// 13.05 fleet-control-tower (64.01) for every vessel of the reader and safety-intelligence (60.03) for one vessel: the same control records.
export function ControlStatusScreen({ vessel, x }: SafetyScreenProps & { vessel: string | null }) {
  const [offset, setOffset] = useState(0), load = useCallback((signal: AbortSignal) => safetyScreensApi.status(vessel, offset, signal), [vessel, offset])
  const verification = { VERIFIED: x.t.oc_VERIFIED, REVIEW_REQUIRED: x.t.rs_REVIEW_REQUIRED, UNVERIFIED: x.e.v_UNVERIFIED }
  const columns: Column<ControlStatusRow>[] = [...(vessel === null ? [[x.c.vessel, (c: ControlStatusRow) => name(c.vesselCode, c.vesselName)] as const] : []),
    [x.o.control, c => <>{c.title ?? x.t.notSet}{c.critical === true && <> <Badge tone="warning">{x.t.sv_CRITICAL}</Badge></>}{c.critical === null && <> <Badge tone="warning">{x.p.criticality}: {x.t.unknown}</Badge></>}</>],
    [x.requirements, c => list(c.requirements.map(r => [r.instrument, r.clause, r.edition, r.effectiveDate, r.authority, r.sourceTitle].filter(Boolean).join(' · ') || x.t.unknown))],
    [x.e.colState, c => word(x.r, 'st_', c.definitionState)], [x.e.owner, c => c.ownerAssigned ? roleText(c.ownerRoles, x) ?? x.s.assigned : x.t.notSet], [x.o.frequency, c => c.frequency], [x.o.evidencePolicy, c => c.evidencePolicy],
    [x.s.verified, c => <Badge tone={c.verificationState === 'VERIFIED' ? 'neutral' : 'warning'} data-state={c.verificationState}>{verification[c.verificationState]}</Badge>],
    [x.s.f_VERIFIER, c => roleText(c.verifierRoles, x)], [x.o.verifiedAt, c => utc(c.lastVerifiedAt)], [x.o.recorded, c => utc(c.recordedAt)], [x.o.validity, c => <span data-state={c.timeState}>{x.time[c.timeState] ?? c.timeState}</span>], [x.s.missingReasons, c => list(c.missing.map(m => <SystemValue key={m} value={m}/>))]]
  return <Read load={load} x={x}>{view => <><Panel title={x.s.list}><p className="technical-note">{x.o.noRating}</p>
    <Grid rows={view.items} id={c => c.vesselId + c.controlId} columns={columns} search={c => name(c.vesselCode, c.title)} caption={x.s.list} x={x} tally={false}/>
    {(offset > 0 || view.hasMore) && <nav className="technical-actions" aria-label={x.c.pages}><Button variant="outline" disabled={offset === 0} onClick={() => setOffset(n => Math.max(0, n - view.limit))}>{x.c.previous}</Button>
      <Button variant="outline" disabled={!view.hasMore} onClick={() => setOffset(n => n + view.limit)}>{x.c.next}</Button></nav>}</Panel><Missing fields={view.notRecorded} x={x}/></>}</Read>
}

// 61.01 Rev3 §42: only the signed-in person's own records. No points, rank, comparison or view of another person.
export function MyImpactScreen({ x, go }: SafetyScreenProps) {
  return <PeriodScreen x={x}>{period => <ImpactRead key={period.from + period.to} period={period} x={x} go={go}/>}</PeriodScreen>
}
function ImpactRead({ period, x, go }: SafetyScreenProps & { period: { from: string; to: string } }) {
  const load = useCallback((signal: AbortSignal) => safetyScreensApi.impact(period.from, period.to, signal), [period.from, period.to])
  const owner = (i: Contribution) => i.kind === 'RISK_ACKNOWLEDGED' ? 'RISK_ASSESSMENT' as const : i.kind === 'REPORT' ? 'SAFETY_EVENT' as const : 'SAFETY_ACTION' as const
  const columns: Column<Contribution>[] = [[x.o.contribution, i => ({ REPORT: x.o.kindReport, ACTION_COMPLETED: x.o.kindAction, RISK_ACKNOWLEDGED: x.o.kindRisk })[i.kind]], [x.c.vessel, i => i.vesselCode],
    [x.o.reference, i => <Open href={ownerHref(owner(i), i.vesselId, i.id)} text={i.reference} go={go}/>], [x.r.fieldTitle, i => i.title], [x.e.colState, i => workState(owner(i), i.state, x)], [x.o.recorded, i => utc(i.recordedAt)]]
  return <Read load={load} x={x}>{view => <><Panel title={x.s.list}>{unread([[x.events, view.eventState], [x.risks, view.riskState]], x)}<p className="technical-note">{x.o.ownConfidentialNote}</p>
    <Grid rows={view.items} id={i => i.kind + i.id + i.recordedAt} columns={columns} search={i => name(i.reference, i.title)} caption={x.s.list} x={x} tally={false}/></Panel><Missing fields={view.notRecorded} x={x}/></>}</Read>
}
