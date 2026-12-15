import { useCallback, useState, type ReactNode } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { isGuid } from './identifiers'
import { CommandSection } from './PmsCommandCenterWorkspace'
import { MeasurementPointsPanel, PmsBadge } from './PmsPanels'
import { readPoints, readReadings, type MeasurementPoint } from './pms-api'
import { plans as readPlans, snapshot, type Asset, type OwnerRole, type Plan } from './technical-api'
import { codeName, detailsCopy, jobApi, ownerRoleName, roleNames, type Job, type JobDetails } from './technical-details'
import { JobDecisionForm, JobForm } from './MaintenanceJobForm'
import { assetDetailRows, assetLinks, jobDetailRows, jobLinks, missingAnswer } from './TechnicalDetailFields'
import { ReferenceNames } from './RecordReferences'
import { technicalApi } from './technical-records-api'
import { technicalScreensApi, type AssetEntry, type HistoryEntry, type NextDue } from './technical-screens-api'
import { fill } from './AnalyticsShell'
import { Facts, Grid, Missing, name, Panel, Read, Unavailable, word, type Column, type Copy, type Go } from './technical-screens-view'
import { formatInstant } from '../lib/datetime'
import { SystemValue } from '../components/CodeLabel'

export type ScreenProps = { vessel: string; x: Copy; go: Go }
export const cardHref = (vessel: string, asset: string) => `/app/equipment-component-profile/${vessel}?id=${asset}`
const EquipmentLink = ({ vessel, asset, text, go, x }: { vessel: string; asset: string | null; text: string; go: Go; x: Copy }) =>
  asset ? <Button variant="link" onClick={() => go(cardHref(vessel, asset))}>{text || x.s.openCard}</Button> : <>{text || x.t.notSet}</>
const Due = ({ due, x }: { due: NextDue | null; x: Copy }) => !due ? <>{x.s.noPlan}</> :
  <><Badge tone={due.state === 'Due' ? 'danger' : due.state === 'NotDue' ? 'neutral' : 'warning'} data-state={due.state}>{word(x.s, 'due_', due.state)}</Badge> {[due.date, due.meter].filter(Boolean).join(' · ')}
    {due.state === 'ReviewRequired' && <small> <SystemValue value={due.reason}/></small>}</>
const planDue = (plan: Plan): NextDue => ({ state: plan.due.state as NextDue['state'], reason: plan.due.reason, date: plan.due.nextDueDate, meter: plan.due.nextDueMeter, planId: plan.id })
const interval = (plan: Plan) => [plan.inputs.intervalValue, plan.inputs.intervalUnit].filter(Boolean).join(' ')

// 13.05 asset-reliability: recorded identity, criticality, last maintenance, next due and open defects of every equipment.
export function AssetReliabilityScreen({ vessel, x, go }: ScreenProps) {
  const d = detailsCopy[x.language], load = useCallback(async (signal: AbortSignal) => { const [view, equipment] = await Promise.all([technicalScreensApi.assets(vessel, signal), snapshot(vessel, signal)]); return { view, roles: equipment.roles } }, [vessel])
  return <Read load={load} x={x}>{({ view, roles }) => {
    const gated = (state: string, cell: (a: AssetEntry) => ReactNode) => (a: AssetEntry) => state === 'AVAILABLE' ? cell(a) : word(x.t, 'sst_', state)
    const columns: Column<AssetEntry>[] = [
      [x.equipment, a => <EquipmentLink vessel={vessel} asset={a.assetId} text={name(a.code, a.name)} go={go} x={x}/>], [x.system, a => a.systemFamily],
      [x.p.criticality, a => word(x.p, 'crit_', a.criticality)], [x.maker, a => name(a.maker, a.model)], [x.serial, a => a.serialNumber],
      [x.s.lastMaintenance, gated(view.historyState, a => a.lastMaintenance)], [x.s.nextDue, gated(view.maintenanceState, a => <Due due={a.nextDue} x={x}/>)],
      [x.s.openDefects, gated(view.defectState, a => !a.openDefects?.length ? x.p.none : <ul>{a.openDefects.map(d => <li key={d.defectId}>
        <Button variant="link" onClick={() => go(`/app/defects/${vessel}?id=${d.defectId}`)}>{d.defectNo ?? x.t.defectLink}</Button>{d.failureConsequence && <> · {d.failureConsequence}</>}</li>)}</ul>)],
      [x.s.f_CONDITION, gated(view.conditionState, a => a.condition === null ? x.t.unknown : <PmsBadge state={a.condition} text={word(x.p, 'b_', a.condition)} tone={bandTone(a.condition)}/>)],
      [x.s.f_REDUNDANCY, a => codeName('rd_', a.details?.redundancy ?? null, x.language)], [x.status, a => codeName('st_', a.details?.status ?? null, x.language)],
      [x.s.f_VERIFIER, gated(view.historyState, a => a.verifiedBy && roleNames(a.verifiedBy, x.language))],
      [x.s.f_RTS_VERIFICATION, gated(view.defectState, a => a.returnToService && <><Button variant="link" onClick={() => go(`/app/defects/${vessel}?id=${a.returnToService!.defectId}`)}>
        <time dateTime={a.returnToService.recordedAt}>{formatInstant(a.returnToService.recordedAt, { locale: x.language })}</time></Button> {roleNames(a.returnToService.decidedBy, x.language)}</>)],
      [d.requirement, gated(view.maintenanceState, a => a.requirements.join(', '))], [x.s.responsible, a => ownerRoleName(a.responsibleRoleId, roles, x.language)],
      [d.evidence, a => assetDetailRows(a.details, x.language).slice(-2).some(([, v]) => v) && <ul>{assetDetailRows(a.details, x.language).slice(-2).map(([label, v]) => v && <li key={label}>{label}: {v}</li>)}</ul>],
      [x.notes, a => a.notes], [d.recordedAt, a => a.savedAt && <><time dateTime={a.savedAt}>{formatInstant(a.savedAt, { locale: x.language })}</time> <small>r{a.revision}</small></>]]
    return <ReferenceNames vessel={vessel} kind="Asset" records={assetLinks(view.items.map(a => a.details))}><Panel title={x.s.list}>{view.state === 'UNKNOWN' ? <Unavailable reason={view.reason} x={x}/> : <>
      <p className="technical-note">{view.conditionState === 'UNKNOWN' ? d.conditionLimit : d.conditionNote}</p><Grid rows={view.items} id={a => a.assetId} columns={columns} search={a => [a.code, a.name, a.systemFamily, a.maker, a.model, a.serialNumber].join(' ')} caption={x.s.list} x={x}/></>}</Panel></ReferenceNames>
  }}</Read>
}

// 13.05 technical-workspace: the existing exception sections and the equipment list, side by side. No combined readiness is computed.
export function TechnicalReadinessScreen(props: ScreenProps) {
  const { vessel, x, go } = props
  const load = useCallback((signal: AbortSignal) => technicalApi.commandCenter(vessel, signal), [vessel])
  return <><Read load={load} x={x}>{center => <div className="technical-sections">{center.sections.map(s => <CommandSection key={s.key} section={s} vessel={vessel} t={x.t} onNavigate={go}/>)}</div>}</Read>
    <AssetReliabilityScreen {...props}/></>
}

// Every saved revision of a job with its decision. Nothing is overwritten: a replaced publication stays readable.
function JobHistoryPanel({ vessel, job, x }: { vessel: string; job: string; x: Copy }) {
  const d = detailsCopy[x.language], load = useCallback((signal: AbortSignal) => jobApi.history(vessel, job, signal), [vessel, job])
  return <section aria-label={d.jobHistory}><h3>{d.jobHistory}</h3><Read load={load} x={x}>{h => !h.items.length ? <p>{x.p.none}</p> : <ReferenceNames vessel={vessel} kind="Job" records={h.items.flatMap(e => jobLinks(e.details))}><ol>{h.items.map(e => <li key={e.revision}>
    <details><summary>r{e.revision} · {codeName('st_', e.state, x.language)} · <time dateTime={e.savedAt}>{formatInstant(e.savedAt, { locale: x.language })}</time> · {roleNames(e.by, x.language)}{e.reason && ` · ${e.reason}`}</summary>
      <Facts x={x} rows={jobDetailRows(e.details, x.language)}/></details></li>)}</ol>{h.hasMore && <p className="technical-note">{d.historyCut}</p>}</ReferenceNames>}</Read></section>
}

// 13.05 job-pool: the maintenance jobs with their content, and the plans that use them. Another person publishes a job.
// OP-02: id (from the all-vessel list) opens that job of the vessel.
export function JobPoolScreen({ vessel, x, go, id = null }: ScreenProps & { id?: string | null }) {
  const d = detailsCopy[x.language], [open, setOpen] = useState<string | null>(id), [editing, setEditing] = useState(false), [history, setHistory] = useState(false)
  const load = useCallback(async (signal: AbortSignal) => {
    const [pool, plans, equipment] = await Promise.all([jobApi.pool(vessel, signal), readPlans(vessel, signal), snapshot(vessel, signal)])
    return { pool, plans, assets: new Map(equipment.items.map(a => [a.id, a])) }
  }, [vessel])
  return <Read load={load} x={x}>{({ pool, plans, assets }, reload) => {
    const used = (job: Job) => plans.items.filter(p => p.jobId === job.id), selected = pool.items.find(j => j.id === open), done = () => { setEditing(false); reload() }
    const badge = (code: string) => <Badge tone={code === 'PUBLISHED' ? 'info' : 'neutral'} data-state={code}>{codeName('st_', code, x.language)}</Badge>
    // A published revision stays in force while somebody edits a draft.
    const earlier = (j: Job) => j.inForce && j.inForce.revision !== j.revision ? j.inForce : null
    const state = (j: Job) => <>{badge(j.state)} <small>r{j.revision}</small>{earlier(j) && <> {badge('PUBLISHED')} <small>r{earlier(j)!.revision}</small></>}</>
    const content = (details: JobDetails, more: [string, ReactNode][] = []) => <ReferenceNames vessel={vessel} kind="Job" records={jobLinks(details)}><Facts x={x} rows={[...jobDetailRows(details, x.language), ...more]}/></ReferenceNames>
    const columns: Column<Job>[] = [[x.p.code, j => <Button variant="link" aria-expanded={open === j.id} onClick={() => { setEditing(false); setHistory(false); setOpen(open === j.id ? null : j.id) }}>{j.code}</Button>], [x.jobTitle, j => j.title],
      [x.status, state], [d.jobType, j => codeName('jt_', j.details.jobType, x.language)], [x.trigger, j => codeName('tr_', j.details.triggerType, x.language)],
      [x.s.plans, j => !used(j).length ? x.s.noPlan : <ul>{used(j).map(p => { const a = assets.get(p.assetId); return <li key={p.id}>
        <Button variant="link" onClick={() => go(`/app/maintenance-plan/${vessel}?id=${p.id}`)}>{name(a?.code, a?.name) || x.plan}</Button> {[p.inputs.triggerType, interval(p), p.inputs.criticality].filter(Boolean).join(' · ')} <Due due={planDue(p)} x={x}/></li> })}</ul>]]
    return <><Panel title={x.s.list}><Grid rows={pool.items} id={j => j.id} columns={columns} search={j => j.code + ' ' + j.title} caption={x.s.list} x={x}/>{pool.hasMore && <p role="status">{d.poolCut}</p>}</Panel>
      {selected && <Panel title={name(selected.code, selected.title)}>{state(selected)}
        {earlier(selected) && <section aria-label={fill(d.inForce, { revision: earlier(selected)!.revision })}><h3>{fill(d.inForce, { revision: earlier(selected)!.revision })}</h3><p className="technical-note">{d.inForceNote}</p>{content(earlier(selected)!.details)}</section>}
        {earlier(selected) && <h3>{codeName('st_', selected.state, x.language)} · r{selected.revision}</h3>}{content(selected.details, [[x.s.provenance, <SystemValue key="p" value={selected.provenance}/>]])}
        {selected.state !== 'PUBLISHED' && selected.missing.length > 0 && <p role="status">{d.missing}: {selected.missing.map(m => missingAnswer(m, x.language)).join(', ')}</p>}
        {pool.canWrite && selected.state !== 'RETIRED' && !editing && <Button variant="outline" onClick={() => setEditing(true)}>{d.editJob}</Button>}
        {editing && <JobForm key={`${selected.id}/${selected.revision}`} vessel={vessel} x={x} record={selected} onSaved={done} onCancel={() => setEditing(false)}/>}
        {selected.canDecide && !editing && <JobDecisionForm key={`${selected.id}/${selected.revision}`} vessel={vessel} x={x} record={selected} onSaved={done}/>}
        {pool.canReadHistory && <Button variant="outline" aria-expanded={history} onClick={() => setHistory(!history)}>{d.jobHistory}</Button>}{pool.canReadHistory && history && <JobHistoryPanel key={`${selected.id}/${selected.revision}`} vessel={vessel} job={selected.id} x={x}/>}</Panel>}
      {pool.canWrite && !selected && <JobForm vessel={vessel} x={x} record={null} onSaved={done}/>}</>
  }}</Read>
}

// 13.05 maintenance-history: independently verified or closed work only, newest recorded finish first.
export function MaintenanceHistoryScreen({ vessel, x, go }: ScreenProps) {
  const load = useCallback((signal: AbortSignal) => technicalScreensApi.history(vessel, signal), [vessel])
  const [from, setFrom] = useState(''), [to, setTo] = useState('')
  const columns: Column<HistoryEntry>[] = [[x.s.finish, r => r.actualFinish],
    [x.workOrder, r => <><Button variant="link" onClick={() => go(`/app/work-order-center/${vessel}`)}>{r.workOrderNo ?? x.workOrder}</Button> <small>r{r.workOrderRevision}</small></>],
    [x.equipment, r => <EquipmentLink vessel={vessel} asset={r.assetId} text={name(r.assetCode, r.assetName)} go={go} x={x}/>], [x.s.job, r => name(r.jobCode, r.jobTitle)],
    [x.s.meter, r => r.meterAfter], [x.s.executors, r => r.executorCount || null], [x.t.work, r => r.workDone], [x.findings, r => r.findings],
    [x.t.parts, r => r.partsUsed.length > 0 && <ul>{r.partsUsed.map((p, i) => <li key={i}>{p.quantity} × {p.description ?? (p.spareId ? x.s.catalogPart : x.t.notSet)}</li>)}</ul>],
    [x.t.evidence, r => `${r.evidenceFiles} + ${r.readingCount}`], [x.s.verified, r => <>{word(x.t, r.state === 'CLOSED' ? 'st_' : 'ss_', r.state)}<br/>{r.verifiedAt && <time dateTime={r.verifiedAt}>{formatInstant(r.verifiedAt, { locale: x.language })}</time>}{r.verifiedBy && <><br/>{roleNames(r.verifiedBy, x.language)}</>}</>],
    [x.s.repeat, () => x.t.unknown]]
  return <Read load={load} x={x}>{view => <Panel title={x.s.list}>{view.state === 'UNKNOWN' ? <Unavailable reason={view.reason} x={x}/> : <>
    <div className="technical-filters"><label className="pms-field"><span>{x.s.periodFrom}</span><input type="date" value={from} onChange={e => setFrom(e.target.value)}/></label>
      <label className="pms-field"><span>{x.s.periodTo}</span><input type="date" value={to} onChange={e => setTo(e.target.value)}/></label></div>
    <p className="technical-note">{x.s.historyNote}</p>
    <Grid rows={view.items.filter(r => !from && !to || r.actualFinish !== null && (!from || r.actualFinish >= from) && (!to || r.actualFinish <= to))} id={r => r.workOrderId} columns={columns}
      search={r => [r.workOrderNo, r.assetCode, r.assetName, r.jobCode, r.jobTitle, r.workDone, r.findings].join(' ')} caption={x.s.list} x={x}/></>}</Panel>}</Read>
}

// 13.05 equipment-component-profile: one equipment card over the existing equipment, plan, meter and defect records.
export function EquipmentCardScreen({ vessel, x, go, id }: ScreenProps & { id: string | null }) {
  const load = useCallback((signal: AbortSignal) => snapshot(vessel, signal), [vessel])
  return <Read load={load} x={x}>{equipment => {
    const asset = id ? equipment.items.find(a => a.id === id) : undefined
    if (asset) return <EquipmentCard vessel={vessel} x={x} go={go} asset={asset} all={equipment.items} roles={equipment.roles}/>
    const columns: Column<Asset>[] = [[x.equipment, a => <EquipmentLink vessel={vessel} asset={a.id} text={name(a.code, a.name)} go={go} x={x}/>], [x.system, a => a.systemFamily], [x.maker, a => name(a.maker, a.model)]]
    return <Panel title={x.s.chooseEquipment}>{id && <p role="alert">{x.s.equipmentMissing}</p>}<Grid rows={equipment.items} id={a => a.id} columns={columns}
      search={a => [a.code, a.name, a.systemFamily, a.maker, a.model].join(' ')} caption={x.s.chooseEquipment} x={x}/></Panel>
  }}</Read>
}
function EquipmentCard({ vessel, x, go, asset, all, roles }: ScreenProps & { asset: Asset; all: Asset[]; roles: OwnerRole[] | undefined }) {
  const loadPlans = useCallback((signal: AbortSignal) => readPlans(vessel, signal), [vessel])
  const parent = all.find(a => a.id === asset.parentId), children = all.filter(a => a.parentId === asset.id)
  const columns: Column<Plan>[] = [[x.plan, p => <Button variant="link" onClick={() => go(`/app/maintenance-plan/${vessel}?id=${p.id}`)}>{p.inputs.planType ?? x.plan}</Button>],
    [x.trigger, p => p.inputs.triggerType], [x.s.interval, interval], [x.s.lastMaintenance, p => [p.inputs.lastDoneDate, p.inputs.lastDoneMeter].filter(Boolean).join(' · ')], [x.s.nextDue, p => <Due due={planDue(p)} x={x}/>]]
  return <><Panel title={name(asset.code, asset.name) || x.equipment}><ReferenceNames vessel={vessel} kind="Asset" records={assetLinks([asset.details])}><Facts x={x} rows={[[x.system, asset.systemFamily], [x.p.kind, asset.equipmentType],
    [x.p.criticality, word(x.p, 'crit_', asset.criticality ?? 'UNKNOWN')], [x.maker, asset.maker], [x.model, asset.model], [x.serial, asset.serialNumber], [x.location, asset.location], [x.commissioned, asset.commissionDate],
    [x.s.responsible, ownerRoleName(asset.responsibleRoleId, roles, x.language)], ...assetDetailRows(asset.details, x.language), [x.s.provenance, <SystemValue key="p" value={asset.provenance}/>], [x.notes, asset.notes],
    [x.s.parent, parent && <EquipmentLink vessel={vessel} asset={parent.id} text={name(parent.code, parent.name)} go={go} x={x}/>],
    [x.s.components, children.length > 0 && <ul>{children.map(c => <li key={c.id}><EquipmentLink vessel={vessel} asset={c.id} text={name(c.code, c.name)} go={go} x={x}/></li>)}</ul>]]}/></ReferenceNames>
    <p className="technical-note">{detailsCopy[x.language].assetNote}</p>
    <Button variant="outline" onClick={() => go(`/app/equipment-hierarchy/${vessel}?id=${asset.id}`)}>{x.t.openSource}</Button></Panel>
    <Panel title={x.s.plans}><Read load={loadPlans} x={x}>{plans => <Grid rows={plans.items.filter(p => p.assetId === asset.id)} id={p => p.id} columns={columns} search={p => [p.inputs.planType, p.inputs.triggerType].join(' ')} caption={x.s.plans} x={x}/>}</Read></Panel>
    <MeasurementPointsPanel vessel={vessel} asset={asset.id} language={x.language}/></>
}

const bandTone = (band: string) => band === 'ALARM' || band === 'WARNING' ? 'alert' as const : band === 'NORMAL' ? 'recorded' as const : 'muted' as const
function Readings({ vessel, point, x }: { vessel: string; point: MeasurementPoint; x: Copy }) {
  const load = useCallback((signal: AbortSignal) => readReadings(vessel, point.id, signal), [vessel, point.id])
  return <Panel title={`${x.s.readings} · ${point.code}`}><Read load={load} x={x}>{page => <Grid rows={page.items} id={r => r.id} caption={x.s.readings} x={x} search={r => r.value + ' ' + r.sourceType + ' ' + (r.sourceReference ?? '')} columns={[
    [x.p.measuredAt, r => <time dateTime={r.measuredAt}>{formatInstant(r.measuredAt, { locale: x.language })}</time>], [x.p.value, r => `${r.value} ${r.unit}`], [x.s.delta, r => r.delta],
    [x.p.sourceType, r => word(x.p, 'src_', r.sourceType)], [x.p.sourceReference, r => r.sourceReference], [x.s.provenance, r => <SystemValue value={r.provenance}/>]]}/>}</Read></Panel>
}
// 13.05 running-hours-meter (counters) and condition-monitoring (all other kinds) over the one measurement point register.
export function MeasurementsScreen({ vessel, x, go, counters }: ScreenProps & { counters: boolean }) {
  const load = useCallback(async (signal: AbortSignal) => {
    const [page, equipment] = await Promise.all([readPoints(vessel, signal), snapshot(vessel, signal)])
    return { page, assets: equipment.items }
  }, [vessel])
  const [open, setOpen] = useState<string | null>(null), [asset, setAsset] = useState('')
  return <><Read load={load} x={x}>{({ page, assets }, reload) => {
    const byId = new Map(assets.map(a => [a.id, a])), points = page.items.filter(p => (p.kind === 'RUNNING_HOURS') === counters), selected = points.find(p => p.id === open)
    const label = (p: MeasurementPoint) => name(byId.get(p.assetId)?.code, byId.get(p.assetId)?.name)
    const columns: Column<MeasurementPoint>[] = [[x.p.code, p => <Button variant="link" aria-expanded={open === p.id} onClick={() => setOpen(open === p.id ? null : p.id)}>{p.code}</Button>],
      [x.equipment, p => <EquipmentLink vessel={vessel} asset={p.assetId} text={label(p)} go={go} x={x}/>], [x.p.kind, p => word(x.p, 'k_', p.kind)],
      [x.p.latest, p => p.latest && <>{p.latest.value} {p.latest.unit}<br/><time dateTime={p.latest.measuredAt}>{formatInstant(p.latest.measuredAt, { locale: x.language })}</time></>],
      ...(counters ? [[x.p.parent, p => page.items.find(q => q.id === p.parentPointId)?.code ?? x.p.none], [x.s.delta, p => p.latest?.delta]] as Column<MeasurementPoint>[] :
        [[x.p.band, p => <PmsBadge state={p.band} text={word(x.p, 'b_', p.band)} tone={bandTone(p.band)}/>], [x.p.policy, p => name(word(x.p, 'pol_', p.policyState), p.policyVersion)],
          [x.s.trend, () => x.s.trendInsufficient]] as Column<MeasurementPoint>[]),
      [x.p.freshness, p => word(x.p, 'fresh_', p.freshness)]]
    return <><Panel title={x.p.titlePoints}><Grid rows={points} id={p => p.id} columns={columns} search={p => p.code + ' ' + p.kind + ' ' + label(p)} caption={x.p.titlePoints} x={x}/>
      <Button variant="outline" onClick={reload}>{x.t.refresh}</Button></Panel>
      {selected && <Readings vessel={vessel} point={selected} x={x}/>}
      {page.canWrite && <Panel title={x.p.recordReading}><label className="pms-field"><span>{x.s.chooseEquipment}</span><select value={asset} onChange={e => setAsset(e.target.value)}><option value="">—</option>
        {assets.map(a => <option key={a.id} value={a.id}>{name(a.code, a.name) || a.id}</option>)}</select></label>
        {isGuid(asset) && <MeasurementPointsPanel key={asset} vessel={vessel} asset={asset} language={x.language}/>}</Panel>}</>
  }}</Read>{!counters && <Missing fields={['THRESHOLDS']} x={x}/>}</>
}
