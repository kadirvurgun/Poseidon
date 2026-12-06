import { useCallback, useState, type ReactNode } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { safetyScreensApi, workOwners, type SafetyWork, type WorkOwner, type WorkRow, type WorkSource, type WorkStep } from './safety-screens-api'
import { Open, ownerHref, ownerName, SourceBadge, stepName, utc, workState, type SafetyCopy, type SafetyScreenProps } from './safety-screens-view'
import { SafetyRecords, SafetySupport } from './SafetyRecords'
import { roleNames } from './technical-details'
import { technicalScreensApi } from './technical-screens-api'
import { Grid, Missing, name, Panel, Read, Unavailable, word, type Column, type Go } from './technical-screens-view'
import { DateTimeText } from '../components/DateTimeText'
import { SystemValue } from '../components/CodeLabel'

// 61.03 Rev3 §36-38: steps that need a person other than the one who did the work, or a decision ashore.
export const shoreSteps: readonly WorkStep[] = ['TRIAGE', 'INVESTIGATE', 'REVIEW_INVESTIGATION', 'CLOSE_EVENT', 'ADD_FOLLOW_UP', 'VERIFY_ACTION', 'REVIEW_EFFECTIVENESS', 'REVIEW_RISK', 'REVIEW_CHANGE', 'APPROVE_CHANGE', 'VERIFY_CHANGE', 'CLOSE_CHANGE', 'DECIDE_ROLLBACK']
// Steps that are done on board, and prepared changes that wait for an impact calculation.
export const onboardSteps: readonly WorkStep[] = ['COMPLETE_REPORT', 'COMPLETE_ACTION', 'TRACK_ACTIONS', 'PREPARE_RISK', 'ACKNOWLEDGE_RISK', 'RESOLVE_DISPUTE', 'PREPARE_CHANGE', 'AWAIT_IMPACT', 'IMPLEMENT_CHANGE', 'CONTINUE_DEFECT']

function Rows({ rows, x, go }: { rows: WorkRow[]; x: SafetyCopy; go: Go }) {
  const [owner, setOwner] = useState<WorkOwner | ''>(''), shown = owner ? rows.filter(r => r.owner === owner) : rows
  const columns: Column<WorkRow>[] = [[x.o.reference, r => <Open href={ownerHref(r.owner, r.vesselId, r.id)} text={r.reference ?? x.t.openSource} go={go}/>], [x.o.source, r => ownerName(r.owner, x)],
    [x.r.fieldTitle, r => r.title], [x.e.colState, r => workState(r.owner, r.state, x)],
    [x.o.nextStep, r => <>{stepName(r.nextAction, x)}{r.mine && <> <Badge tone="neutral">{x.o.yourStep}</Badge></>}</>],
    [x.e.colSeverity, r => r.severity === null ? x.t.unknown : r.owner === 'DEFECT' ? word(x.t, 'cr_', r.severity) : word(x.e, 'sev_', r.severity)],
    [x.e.due, r => r.dueDate && <><DateTimeText value={r.dueDate}/>{r.overdue && <> <Badge tone="danger">{x.e.overdue}</Badge></>}</>], [x.e.owner, r => r.ownerRoles.length ? roleNames(r.ownerRoles, x.language) : null], [x.s.f_VERIFIER, r => r.verifierRoles.length ? roleNames(r.verifierRoles, x.language) : null],
    [x.ev.requirement, r => r.requirement], [x.ev.evidence, r => r.hasEvidence === null ? null : r.hasEvidence ? x.o.hasFile : x.ev.evidenceNone], [x.o.recorded, r => utc(r.recordedAt)]]
  return <><div className="technical-filters"><label className="pms-field"><span>{x.o.source}</span><select value={owner} onChange={e => setOwner(e.target.value as WorkOwner | '')}>
    <option value="">{x.o.all}</option>{workOwners.map(o => <option key={o} value={o}>{ownerName(o, x)}</option>)}</select></label></div>
    <Grid rows={shown} id={r => r.owner + r.key} columns={columns} search={r => name(r.reference, r.title)} caption={x.s.list} x={x} tally={false}/></>
}
// A source that was not read stays visible next to the list, so that a short list is never read as "nothing open".
const Gaps = ({ work, x }: { work: SafetyWork; x: SafetyCopy }) => { const gaps = work.sources.filter(s => s.state !== 'AVAILABLE' || s.reason !== null)
  return <>{gaps.length > 0 && <div className="technical-banner" role="status"><ul>{gaps.map(s => <li key={s.owner} data-state={s.state}>{ownerName(s.owner, x)}: {s.reason === 'OWN_RECORDS_ONLY' ? x.o.ownOnly : word(x.t, 'sst_', s.state)}</li>)}</ul></div>}
    <p className="technical-note">{x.o.confidentialNote}</p></> }
const Decisions = ({ work, x, go }: { work: SafetyWork; x: SafetyCopy; go: Go }) => { const source = work.sources.find(s => s.owner === 'DEPARTURE_DECISION')!
  return <Panel title={x.d.decisions}>{source.state !== 'AVAILABLE' ? <p role="status" data-state={source.state}>{word(x.t, 'sst_', source.state)}</p> : !work.masterDecisions.length ? <p role="status">{x.s.empty}</p> :
    <ul className="technical-records">{work.masterDecisions.map(d => <li key={d.id}>{word(x.d, 'decision_', d.decision)} · {d.windowFrom} – {d.windowTo} · {x.o.recorded} {utc(d.recordedAt)} · <SystemValue value={d.assessedState}/></li>)}</ul>}
    <Button variant="outline" onClick={() => go(`/app/departure-signoff/${work.vesselId}`)}>{x.departure}</Button></Panel> }

export type WorkScreen = 'safety-inbox' | 'safety-workspace' | 'safety-command' | 'dpa-bridge' | 'masters-command'
// One read and one table; the five screens differ only in the rows and the surrounding records they need.
export function SafetyWorkScreen({ vessel, screen, x, go }: SafetyScreenProps & { vessel: string; screen: WorkScreen }) {
  const load = useCallback((signal: AbortSignal) => safetyScreensApi.work(vessel, signal), [vessel])
  return <Read load={load} x={x}>{work => {
    const table = (rows: WorkRow[]): ReactNode => <Panel title={x.s.list}><Gaps work={work} x={x}/><Rows rows={rows} x={x} go={go}/></Panel>
    const support = <SafetySupport vessel={vessel} go={go}/>
    if (screen === 'safety-workspace') return <Sources work={work} x={x} go={go}/>
    if (screen === 'safety-inbox') { const mine = work.items.filter(r => r.mine)
      return mine.length ? table(mine) : <Panel title={x.s.list}><Gaps work={work} x={x}/><p role="status" data-state="NO_OWN_STEP">{x.o.noOwnStep}</p></Panel> }
    if (screen === 'dpa-bridge') return <>{table(work.items.filter(r => shoreSteps.includes(r.nextAction)))}<Decisions work={work} x={x} go={go}/>{support}</>
    if (screen === 'masters-command') return <><p className={work.masterDuty === 'CONFIRMED' ? 'technical-note' : 'technical-banner'} role="status" data-state={work.masterDuty}>{work.masterDuty === 'CONFIRMED' ? x.o.dutyConfirmed : x.o.dutyUnconfirmed}</p>
      <Decisions work={work} x={x} go={go}/>{table(work.items.filter(r => onboardSteps.includes(r.nextAction)))}
      <Panel title={x.highRisk}><Button variant="outline" onClick={() => go('/app/high-risk-work')}>{x.t.openSource}</Button></Panel>{support}</>
    return <>{table(work.items)}{support}{work.notRecorded.length > 0 && <Missing fields={work.notRecorded} x={x}/>}</>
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
      [x.s.lastMaintenance, a => gated(view.historyState, a.lastMaintenance)], [x.s.nextDue, a => gated(view.maintenanceState, a.nextDue ? <>{word(x.s, 'due_', a.nextDue.state)} {a.nextDue.date}</> : x.s.noPlan)],
      [x.s.openDefects, a => gated(view.defectState, a.openDefects?.length ? <ul>{a.openDefects.map(d => <li key={d.defectId}><Open href={`/app/defects/${vessel}?id=${d.defectId}`} text={d.defectNo ?? x.t.defectLink} go={go}/> {d.failureConsequence}</li>)}</ul> : x.s.empty)]]
    return <Panel title={x.o.criticalEquipment}>{view.state !== 'AVAILABLE' ? <Unavailable reason={view.reason} x={x}/> : <>{undecided && <p className="technical-banner" role="status">{x.o.criticalityGap}</p>}
      <Grid rows={critical} id={a => a.assetId} columns={columns} search={a => name(a.code, a.name)} caption={x.o.criticalEquipment} x={x}/></>}</Panel>
  }}</Read><SafetyRecords vessel={vessel} area="emergency"/></>
}
