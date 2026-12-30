import { useCallback, type ReactNode } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { safetyScreensApi, type SafetyWork, type WorkOwner, type WorkRow, type WorkSource, type WorkStep } from './safety-screens-api'
import { Open, ownerHref, ownerName, SourceBadge, stepName, utc, workState, type SafetyCopy, type SafetyScreenProps } from './safety-screens-view'
import { SafetyRecords, SafetySupport } from './SafetyRecords'
import { roleNames } from './technical-details'
import type { GridColumn } from '../components/patterns'
import { occurring } from './ListGrid'
import { SafetyRecordGrid, textColumn } from './SafetyRecordGrid'
import { operationCopy } from './OperationGrid'
import { technicalScreensApi } from './technical-screens-api'
import { Grid, Missing, name, Panel, Read, Unavailable, word, type Column, type Go } from './technical-screens-view'
import { DateTimeText } from '../components/DateTimeText'
import { SystemValue } from '../components/CodeLabel'
import { AboutNote } from '../components/patterns/AboutNote'
import { afterFirstSentence, firstSentence } from './ContextLine'

// 61.03 Rev3 §36-38: steps that need a person other than the one who did the work, or a decision ashore.
export const shoreSteps: readonly WorkStep[] = ['TRIAGE', 'INVESTIGATE', 'REVIEW_INVESTIGATION', 'CLOSE_EVENT', 'ADD_FOLLOW_UP', 'VERIFY_ACTION', 'REVIEW_EFFECTIVENESS', 'REVIEW_RISK', 'REVIEW_CHANGE', 'APPROVE_CHANGE', 'VERIFY_CHANGE', 'CLOSE_CHANGE', 'DECIDE_ROLLBACK']
// Steps that are done on board, and prepared changes that wait for an impact calculation.
export const onboardSteps: readonly WorkStep[] = ['COMPLETE_REPORT', 'COMPLETE_ACTION', 'TRACK_ACTIONS', 'PREPARE_RISK', 'ACKNOWLEDGE_RISK', 'RESOLVE_DISPUTE', 'PREPARE_CHANGE', 'AWAIT_IMPACT', 'IMPLEMENT_CHANGE', 'CONTINUE_DEFECT']

// The open steps as one grid for the inbox and the command screens. A row opens the record at its owner, where the step is taken.
type NamedRow = WorkRow & { vesselCode: string; vesselName: string }
function WorkGrid({ id, rows, x, go, oneVessel, emptyText, scope, details = true }: { id: string; rows: readonly NamedRow[]; x: SafetyCopy; go: Go; oneVessel?: boolean; emptyText?: ReactNode; scope?: ReactNode; details?: boolean }) {
  const severity = (r: WorkRow) => r.severity === null ? x.t.unknown : r.owner === 'DEFECT' ? word(x.t, 'cr_', r.severity) : word(x.e, 'sev_', r.severity)
  const columns: GridColumn<NamedRow>[] = [
    textColumn('reference', x.o.reference, r => r.reference), { ...textColumn<NamedRow>('source', x.o.source, r => r.owner, r => ownerName(r.owner, x)), defaultHidden: true, filter: occurring(rows, r => r.owner, v => ownerName(v as WorkOwner, x)) },
    textColumn('title', x.r.fieldTitle, r => r.title), { ...textColumn<NamedRow>('state', x.e.colState, r => workState(r.owner, r.state, x)), keep: true },
    { ...textColumn<NamedRow>('step', x.o.nextStep, r => stepName(r.nextAction, x), r => <>{stepName(r.nextAction, x)}{details && r.mine && <> <Badge tone="neutral">{x.o.yourStep}</Badge></>}</>), defaultHidden: false, filter: occurring(rows, r => stepName(r.nextAction, x), v => v) },
    // QA-027: the source waits in the column chooser (its filter stays); the next step and the due date with Overdue stay in sight,
    // who acts comes next (before severity), so it stays in sight on a one-vessel screen.
    { ...textColumn<NamedRow>('due', x.e.due, r => r.dueDate, r => r.dueDate && <><DateTimeText value={r.dueDate}/>{r.overdue && <> <Badge tone="danger">{x.e.overdue}</Badge></>}</>), defaultHidden: false },
    textColumn('owner', x.e.owner, r => r.ownerRoles.length ? roleNames(r.ownerRoles, x.language) : null), textColumn('severity', x.e.colSeverity, severity),
    ...(details ? [textColumn<NamedRow>('verifier', x.s.f_VERIFIER, r => r.verifierRoles.length ? roleNames(r.verifierRoles, x.language) : null), textColumn<NamedRow>('requirement', x.ev.requirement, r => r.requirement), textColumn<NamedRow>('evidence', x.ev.evidence, r => r.hasEvidence === null ? null : r.hasEvidence ? x.o.hasFile : x.ev.evidenceNone)] : []),
    textColumn('recorded', x.o.recorded, r => r.recordedAt, r => utc(r.recordedAt))]
  return <SafetyRecordGrid id={id} label={x.s.list} language={x.language} rows={rows} columns={columns} rowKey={r => r.owner + r.key} rowLabel={r => name(r.reference, r.title) || ownerName(r.owner, x)} oneVessel={oneVessel}
    onOpen={r => go(ownerHref(r.owner, r.vesselId, r.id))} emptyText={emptyText ?? x.s.empty} scope={scope}/>
}
// A source that was not read stays visible next to the list, so that a short list is never read as "nothing open".
export const Gaps = ({ work, x, note = true }: { work: Pick<SafetyWork, 'sources'>; x: SafetyCopy; note?: boolean }) => { const gaps = work.sources.filter(s => s.state !== 'AVAILABLE' || s.reason !== null)
  return <>{gaps.length > 0 && <div className="technical-banner" role="status"><ul>{gaps.map(s => <li key={s.owner} data-state={s.state}>{ownerName(s.owner, x)}: {s.reason === 'OWN_RECORDS_ONLY' ? x.o.ownOnly : word(x.t, 'sst_', s.state)}</li>)}</ul></div>}
    {note && <p className="technical-note">{x.o.confidentialNote}</p>}</> }
const Decisions = ({ work, x, go }: { work: SafetyWork; x: SafetyCopy; go: Go }) => { const source = work.sources.find(s => s.owner === 'DEPARTURE_DECISION')!
  return <Panel title={x.d.decisions}>{source.state !== 'AVAILABLE' ? <p role="status" data-state={source.state}>{word(x.t, 'sst_', source.state)}</p> : !work.masterDecisions.length ? <p role="status">{x.s.empty}</p> :
    <ul className="technical-records">{work.masterDecisions.map(d => <li key={d.id}>{word(x.d, 'decision_', d.decision)} · <DateTimeText value={d.windowFrom}/> – <DateTimeText value={d.windowTo}/> · {x.o.recorded} {utc(d.recordedAt)} · <SystemValue value={d.assessedState}/></li>)}</ul>}
    <Button variant="outline" onClick={() => go(`/app/departure-signoff/${work.vesselId}`)}>{x.departure}</Button></Panel> }

export type WorkScreen = 'safety-workspace' | 'safety-command' | 'dpa-bridge' | 'masters-command'
const stepsOf = (screen: WorkScreen, rows: readonly WorkRow[]) => rows.filter(r => screen === 'dpa-bridge' ? shoreSteps.includes(r.nextAction) : screen === 'masters-command' ? onboardSteps.includes(r.nextAction) : true)
// One read and one grid; the screens differ only in the rows and in the records of the vessel below the grid.
export function SafetyWorkScreen({ vessel, screen, x, go }: SafetyScreenProps & { vessel: string; screen: WorkScreen }) {
  const load = useCallback((signal: AbortSignal) => safetyScreensApi.work(vessel, signal), [vessel])
  return <Read load={load} x={x}>{work => {
    if (screen === 'safety-workspace') return <Sources work={work} x={x} go={go}/>
    const support = <SafetySupport vessel={vessel} go={go}/>
    return <>{screen === 'masters-command' && <p className={work.masterDuty === 'CONFIRMED' ? 'technical-note' : 'technical-banner'} role="status" data-state={work.masterDuty}>{work.masterDuty === 'CONFIRMED' ? x.o.dutyConfirmed : x.o.dutyUnconfirmed}</p>}
      <section aria-label={x.s.list}><Gaps work={work} x={x} note={false}/><WorkGrid id={screen} rows={stepsOf(screen, work.items).map(r => ({ ...r, vesselCode: work.vesselCode, vesselName: work.vesselName }))} x={x} go={go} oneVessel/></section>
      {screen !== 'safety-command' && <Decisions work={work} x={x} go={go}/>}
      {screen === 'masters-command' && <Panel title={x.highRisk}><Button variant="outline" onClick={() => go('/app/high-risk-work')}>{x.t.openSource}</Button></Panel>}
      {support}{screen === 'safety-command' && work.notRecorded.length > 0 && <Missing fields={work.notRecorded} x={x}/>}</>
  }}</Read>
}

// The same steps on every vessel of the reader. The decisions, the duty of the master and the shore support belong to one vessel: the vessel choice opens them.
export function SafetyWorkFleetScreen({ screen, x, go }: SafetyScreenProps & { screen: Exclude<WorkScreen, 'safety-workspace'> }) {
  const load = useCallback((signal: AbortSignal) => safetyScreensApi.workFleet(null, signal), [])
  return <Read load={load} x={x}>{work => {
    const at = new Map(work.fleet.map(v => [v.id, v]))
    return <section aria-label={x.s.list}><Gaps work={work} x={x} note={false}/>
      <WorkGrid id={screen} rows={stepsOf(screen, work.items).map(r => ({ ...r, vesselCode: at.get(r.vesselId)!.code, vesselName: at.get(r.vesselId)!.name }))} x={x} go={go}
        scope={<VesselChoice fleet={work.fleet} x={x} onVessel={id => go(`/app/${screen}/${id}`)}/>}/></section>
  }}</Read>
}
export const VesselChoice = ({ fleet, x, onVessel }: { fleet: readonly { id: string; code: string; name: string }[]; x: SafetyCopy; onVessel: (id: string) => void }) => fleet.length === 0 ? null :
  <div className="grid-filters"><label>{x.c.vessel}<select aria-label={x.c.vessel} value="" onChange={e => { if (e.target.value) onVessel(e.target.value) }}>
    <option value="">{operationCopy(x.language).allVessels}</option>{fleet.map(v => <option key={v.id} value={v.id}>{v.code} · {v.name}</option>)}</select></label></div>

// UX-SAFETY-GRID: the own steps on every vessel of the reader, or on the chosen one. A row opens the record at its owner, where the step is taken.
export function SafetyInboxScreen({ vessel, x, go }: SafetyScreenProps & { vessel: string | null }) {
  const load = useCallback((signal: AbortSignal) => safetyScreensApi.workFleet(vessel, signal), [vessel])
  return <Read load={load} x={x}>{work => {
    const at = new Map(work.fleet.map(v => [v.id, v]))
    return <section aria-label={x.s.list}><Gaps work={work} x={x} note={false}/>
      <WorkGrid id="safety-inbox" rows={work.items.filter(r => r.mine).map(r => ({ ...r, vesselCode: at.get(r.vesselId)!.code, vesselName: at.get(r.vesselId)!.name }))} x={x} go={go} details={false}
        emptyText={<><span data-state="NO_OWN_STEP">{firstSentence(x.o.noOwnStep)}</span><AboutNote><p>{afterFirstSentence(x.o.noOwnStep)}</p></AboutNote></>}/></section>
  }}</Read>
}

// 61.03 safety-workspace: separate sources with their own state. No row count and no combined readiness.
function Sources({ work, x, go }: { work: SafetyWork; x: SafetyCopy; go: Go }) {
  const href = (owner: WorkSource['owner']) => ({ SAFETY_EVENT: `/app/safety-events?vessel=${work.vesselId}`, SAFETY_ACTION: `/app/safety-events?vessel=${work.vesselId}`, RISK_ASSESSMENT: `/app/risk-assessment/${work.vesselId}`,
    CHANGE: `/app/management-of-change/${work.vesselId}`, DEFECT: `/app/defects/${work.vesselId}`, DEPARTURE_DECISION: `/app/departure-signoff/${work.vesselId}` })[owner]
  return <><p className="technical-note">{x.o.confidentialNote}</p><div className="technical-sections">{work.sources.map(s => <section key={s.owner} className="technical-panel technical-section" data-state={s.state} aria-label={ownerName(s.owner, x)}>
    <h2>{ownerName(s.owner, x)}</h2><p><SourceBadge state={s.state} x={x}/>{s.reason === 'OWN_RECORDS_ONLY' && <> {x.o.ownOnly}</>}</p>
    {s.state !== 'ACCESS_REQUIRED' && <Button variant="outline" onClick={() => go(href(s.owner))}>{x.t.openSource}</Button>}</section>)}
    <section className="technical-panel" aria-label={x.highRisk}><h2>{x.highRisk}</h2><Button variant="outline" onClick={() => go('/app/high-risk-work')}>{x.t.openSource}</Button></section></div></>
}

// 13.05 emergency-readiness; 61.02 Rev3 §6-13 and §25: the critical equipment, the muster lists, the drills and the shore support.
// The state is read from these records; the screen never states that a ship is ready.
export function EmergencyReadinessScreen({ vessel, x, go }: SafetyScreenProps & { vessel: string }) {
  const load = useCallback((signal: AbortSignal) => technicalScreensApi.assets(vessel, signal), [vessel])
  return <><Read load={load} x={x}>{view => {
    const gated = (state: string, cell: ReactNode) => state === 'AVAILABLE' ? cell : word(x.t, 'sst_', state), critical = view.items.filter(a => a.criticality === 'CRITICAL'), undecided = view.items.some(a => a.criticality === 'UNKNOWN')
    const columns: Column<typeof critical[number]>[] = [[x.equipment, a => <Open href={`/app/equipment-component-profile/${vessel}?id=${a.assetId}`} text={name(a.code, a.name) || x.s.openCard} go={go}/>],
      [x.s.lastMaintenance, a => gated(view.historyState, a.lastMaintenance)], [x.s.nextDue, a => gated(view.maintenanceState, a.nextDue ? <>{word(x.s, 'due_', a.nextDue.state)} {a.nextDue.date && <DateTimeText value={a.nextDue.date}/>}</> : x.s.noPlan)],
      [x.s.openDefects, a => gated(view.defectState, a.openDefects?.length ? <ul>{a.openDefects.map(d => <li key={d.defectId}><Open href={`/app/defects/${vessel}?id=${d.defectId}`} text={d.defectNo ?? x.t.defectLink} go={go}/> {d.failureConsequence}</li>)}</ul> : x.s.empty)]]
    return <Panel title={x.o.criticalEquipment}>{view.state !== 'AVAILABLE' ? <Unavailable reason={view.reason} x={x}/> : <>{undecided && <p className="technical-banner" role="status">{x.o.criticalityGap}</p>}
      <Grid rows={critical} id={a => a.assetId} columns={columns} search={a => name(a.code, a.name)} caption={x.o.criticalEquipment} x={x}/></>}</Panel>
  }}</Read><SafetyRecords vessel={vessel} area="emergency"/></>
}
