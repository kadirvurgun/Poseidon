import { useCallback, useState, type ReactNode } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { ApiError, session } from './api'
import { isGuid } from './identifiers'
import { CommandSection } from './PmsCommandCenterWorkspace'
import { MeasurementPointsPanel, PmsBadge } from './PmsPanels'
import { readPoints, readReadings, type MeasurementPoint } from './pms-api'
import { addJob, plans as readPlans, references, snapshot, type Asset, type Plan } from './technical-api'
import { technicalApi } from './technical-records-api'
import { technicalScreensApi, type AssetEntry, type HistoryEntry, type NextDue } from './technical-screens-api'
import { Facts, Grid, Missing, name, Panel, Read, Unavailable, word, type Column, type Copy, type Go } from './technical-screens-view'

export type ScreenProps = { vessel: string; x: Copy; go: Go }
export const cardHref = (vessel: string, asset: string) => `/app/equipment-component-profile/${vessel}?id=${asset}`
const EquipmentLink = ({ vessel, asset, text, go, x }: { vessel: string; asset: string | null; text: string; go: Go; x: Copy }) =>
  asset ? <Button variant="link" onClick={() => go(cardHref(vessel, asset))}>{text || x.s.openCard}</Button> : <>{text || x.t.notSet}</>
const Due = ({ due, x }: { due: NextDue | null; x: Copy }) => !due ? <>{x.s.noPlan}</> :
  <><Badge tone={due.state === 'Due' ? 'danger' : due.state === 'NotDue' ? 'neutral' : 'warning'} data-state={due.state}>{word(x.s, 'due_', due.state)}</Badge> {[due.date, due.meter].filter(Boolean).join(' · ')}
    {due.state === 'ReviewRequired' && <small> <code>{due.reason}</code></small>}</>
const planDue = (plan: Plan): NextDue => ({ state: plan.due.state as NextDue['state'], reason: plan.due.reason, date: plan.due.nextDueDate, meter: plan.due.nextDueMeter, planId: plan.id })
const interval = (plan: Plan) => [plan.inputs.intervalValue, plan.inputs.intervalUnit].filter(Boolean).join(' ')

// 13.05 asset-reliability: recorded identity, criticality, last maintenance, next due and open defects of every equipment.
export function AssetReliabilityScreen({ vessel, x, go }: ScreenProps) {
  const load = useCallback((signal: AbortSignal) => technicalScreensApi.assets(vessel, signal), [vessel])
  return <Read load={load} x={x}>{view => {
    const gated = (state: string, cell: (a: AssetEntry) => ReactNode) => (a: AssetEntry) => state === 'AVAILABLE' ? cell(a) : word(x.t, 'sst_', state)
    const columns: Column<AssetEntry>[] = [
      [x.equipment, a => <EquipmentLink vessel={vessel} asset={a.assetId} text={name(a.code, a.name)} go={go} x={x}/>], [x.system, a => a.systemFamily],
      [x.p.criticality, a => word(x.p, 'crit_', a.criticality)], [x.maker, a => name(a.maker, a.model)], [x.serial, a => a.serialNumber],
      [x.s.lastMaintenance, gated(view.historyState, a => a.lastMaintenance)], [x.s.nextDue, gated(view.maintenanceState, a => <Due due={a.nextDue} x={x}/>)],
      [x.s.openDefects, gated(view.defectState, a => !a.openDefects?.length ? x.p.none : <ul>{a.openDefects.map(d => <li key={d.defectId}>
        <Button variant="link" onClick={() => go(`/app/defects/${vessel}?id=${d.defectId}`)}>{d.defectNo ?? x.t.defectLink}</Button>{d.failureConsequence && <> · {d.failureConsequence}</>}</li>)}</ul>)],
      [x.s.responsible, a => a.responsibleRoleId && x.s.assigned]]
    return <><Panel title={x.s.list}>{view.state === 'UNKNOWN' ? <Unavailable reason={view.reason} x={x}/> :
      <Grid rows={view.items} id={a => a.assetId} columns={columns} search={a => [a.code, a.name, a.systemFamily, a.maker, a.model, a.serialNumber].join(' ')} caption={x.s.list} x={x}/>}</Panel>
      <Missing fields={view.notRecorded} x={x}/></>
  }}</Read>
}

// 13.05 technical-workspace: the existing exception sections and the equipment list, side by side. No combined readiness is computed.
export function TechnicalReadinessScreen(props: ScreenProps) {
  const { vessel, x, go } = props
  const load = useCallback((signal: AbortSignal) => technicalApi.commandCenter(vessel, signal), [vessel])
  return <><Read load={load} x={x}>{center => <div className="technical-sections">{center.sections.map(s => <CommandSection key={s.key} section={s} vessel={vessel} t={x.t} onNavigate={go}/>)}</div>}</Read>
    <AssetReliabilityScreen {...props}/></>
}

function JobForm({ vessel, x, onSaved }: { vessel: string; x: Copy; onSaved: () => void }) {
  // The client id stays the same until the server answers, so a retry cannot create a second job.
  const [draft, setDraft] = useState(() => ({ id: crypto.randomUUID() as string, code: '', title: '' })), [busy, setBusy] = useState(false), [issue, setIssue] = useState<string | null>(null)
  const save = async () => {
    setBusy(true); setIssue(null)
    const controller = new AbortController(), timer = setTimeout(() => controller.abort(), 20000)
    try {
      const user = await session(controller.signal)
      await addJob(vessel, { ...draft, code: draft.code.trim(), title: draft.title.trim() }, user.csrfToken, controller.signal)
      onSaved()
    } catch (error) {
      const status = error instanceof ApiError ? error.status : 0
      setIssue(status === 403 ? x.t.forbidden : status === 409 ? x.p.conflict : status >= 400 && status < 500 ? x.p.e_generic : x.p.unknownOutcome)
    } finally { clearTimeout(timer); setBusy(false) }
  }
  return <form className="pms-form" onSubmit={e => { e.preventDefault(); void save() }}><fieldset disabled={busy}><legend>{x.s.addJob}</legend>
    <label className="pms-field"><span>{x.p.code}</span><input required maxLength={64} value={draft.code} onChange={e => setDraft({ ...draft, code: e.target.value })}/></label>
    <label className="pms-field"><span>{x.jobTitle}</span><input required maxLength={200} value={draft.title} onChange={e => setDraft({ ...draft, title: e.target.value })}/></label></fieldset>
    {issue && <p role="alert">{issue}</p>}<Button type="submit" disabled={busy || !draft.code.trim() || !draft.title.trim()}>{x.s.addJob}</Button></form>
}

// 13.05 job-pool: declared maintenance jobs and the plans that use them.
export function JobPoolScreen({ vessel, x, go }: ScreenProps) {
  const load = useCallback(async (signal: AbortSignal) => {
    const [refs, plans, equipment] = await Promise.all([references(vessel, signal), readPlans(vessel, signal), snapshot(vessel, signal)])
    if (!Array.isArray(refs?.jobs) || !refs.jobs.every(j => isGuid(j.id) && typeof j.code === 'string' && typeof j.title === 'string' && typeof j.provenance === 'string')) throw new ApiError(502, 'invalid_contract')
    return { jobs: refs.jobs, plans, assets: new Map(equipment.items.map(a => [a.id, a])) }
  }, [vessel])
  return <><Read load={load} x={x}>{({ jobs, plans, assets }, reload) => {
    type Job = (typeof jobs)[number]
    const used = (job: Job) => plans.items.filter(p => p.jobId === job.id)
    const columns: Column<Job>[] = [[x.p.code, j => <code>{j.code}</code>], [x.jobTitle, j => j.title],
      [x.s.plans, j => !used(j).length ? x.s.noPlan : <ul>{used(j).map(p => { const a = assets.get(p.assetId); return <li key={p.id}>
        <Button variant="link" onClick={() => go(`/app/maintenance-plan/${vessel}?id=${p.id}`)}>{name(a?.code, a?.name) || x.plan}</Button> {[p.inputs.triggerType, interval(p), p.inputs.criticality].filter(Boolean).join(' · ')} <Due due={planDue(p)} x={x}/></li> })}</ul>],
      [x.s.provenance, j => <code>{j.provenance}</code>]]
    return <Panel title={x.s.list}><Grid rows={jobs} id={j => j.id} columns={columns} search={j => j.code + ' ' + j.title} caption={x.s.list} x={x}/>
      {plans.canWrite && <JobForm vessel={vessel} x={x} onSaved={reload}/>}</Panel>
  }}</Read><Missing fields={['DURATION', 'COMPETENCE', 'PERMIT', 'CHECKLIST']} x={x}/></>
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
    [x.t.evidence, r => `${r.evidenceFiles} + ${r.readingCount}`], [x.s.verified, r => <>{word(x.t, r.state === 'CLOSED' ? 'st_' : 'ss_', r.state)}<br/>{r.verifiedAt && <time dateTime={r.verifiedAt}>{new Date(r.verifiedAt).toLocaleString(x.language)}</time>}</>],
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
    if (asset) return <EquipmentCard vessel={vessel} x={x} go={go} asset={asset} all={equipment.items}/>
    const columns: Column<Asset>[] = [[x.equipment, a => <EquipmentLink vessel={vessel} asset={a.id} text={name(a.code, a.name)} go={go} x={x}/>], [x.system, a => a.systemFamily], [x.maker, a => name(a.maker, a.model)]]
    return <Panel title={x.s.chooseEquipment}>{id && <p role="alert">{x.s.equipmentMissing}</p>}<Grid rows={equipment.items} id={a => a.id} columns={columns}
      search={a => [a.code, a.name, a.systemFamily, a.maker, a.model].join(' ')} caption={x.s.chooseEquipment} x={x}/></Panel>
  }}</Read>
}
function EquipmentCard({ vessel, x, go, asset, all }: ScreenProps & { asset: Asset; all: Asset[] }) {
  const loadPlans = useCallback((signal: AbortSignal) => readPlans(vessel, signal), [vessel])
  const parent = all.find(a => a.id === asset.parentId), children = all.filter(a => a.parentId === asset.id)
  const columns: Column<Plan>[] = [[x.plan, p => <Button variant="link" onClick={() => go(`/app/maintenance-plan/${vessel}?id=${p.id}`)}>{p.inputs.planType ?? x.plan}</Button>],
    [x.trigger, p => p.inputs.triggerType], [x.s.interval, interval], [x.s.lastMaintenance, p => [p.inputs.lastDoneDate, p.inputs.lastDoneMeter].filter(Boolean).join(' · ')], [x.s.nextDue, p => <Due due={planDue(p)} x={x}/>]]
  return <><Panel title={name(asset.code, asset.name) || x.equipment}><Facts x={x} rows={[[x.system, asset.systemFamily], [x.p.kind, asset.equipmentType],
    [x.p.criticality, word(x.p, 'crit_', asset.criticality ?? 'UNKNOWN')], [x.maker, asset.maker], [x.model, asset.model], [x.serial, asset.serialNumber], [x.location, asset.location], [x.commissioned, asset.commissionDate],
    [x.s.responsible, asset.responsibleRoleId && x.s.assigned], [x.status, asset.status], [x.s.provenance, <code key="p">{asset.provenance}</code>], [x.notes, asset.notes],
    [x.s.parent, parent && <EquipmentLink vessel={vessel} asset={parent.id} text={name(parent.code, parent.name)} go={go} x={x}/>],
    [x.s.components, children.length > 0 && <ul>{children.map(c => <li key={c.id}><EquipmentLink vessel={vessel} asset={c.id} text={name(c.code, c.name)} go={go} x={x}/></li>)}</ul>]]}/>
    <Button variant="outline" onClick={() => go(`/app/equipment-hierarchy/${vessel}?id=${asset.id}`)}>{x.t.openSource}</Button></Panel>
    <Panel title={x.s.plans}><Read load={loadPlans} x={x}>{plans => <Grid rows={plans.items.filter(p => p.assetId === asset.id)} id={p => p.id} columns={columns} search={p => [p.inputs.planType, p.inputs.triggerType].join(' ')} caption={x.s.plans} x={x}/>}</Read></Panel>
    <MeasurementPointsPanel vessel={vessel} asset={asset.id} language={x.language}/>
    <Missing fields={['PART_NUMBER', 'CONSEQUENCE', 'STRATEGY', 'WARRANTY', 'DOCUMENTS']} x={x}/></>
}

const bandTone = (band: string) => band === 'ALARM' || band === 'WARNING' ? 'alert' as const : band === 'NORMAL' ? 'recorded' as const : 'muted' as const
function Readings({ vessel, point, x }: { vessel: string; point: MeasurementPoint; x: Copy }) {
  const load = useCallback((signal: AbortSignal) => readReadings(vessel, point.id, signal), [vessel, point.id])
  return <Panel title={`${x.s.readings} · ${point.code}`}><Read load={load} x={x}>{page => <Grid rows={page.items} id={r => r.id} caption={x.s.readings} x={x} search={r => r.value + ' ' + r.sourceType + ' ' + (r.sourceReference ?? '')} columns={[
    [x.p.measuredAt, r => <time dateTime={r.measuredAt}>{new Date(r.measuredAt).toLocaleString(x.language)}</time>], [x.p.value, r => `${r.value} ${r.unit}`], [x.s.delta, r => r.delta],
    [x.p.sourceType, r => word(x.p, 'src_', r.sourceType)], [x.p.sourceReference, r => r.sourceReference], [x.s.provenance, r => <code>{r.provenance}</code>]]}/>}</Read></Panel>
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
      [x.p.latest, p => p.latest && <>{p.latest.value} {p.latest.unit}<br/><time dateTime={p.latest.measuredAt}>{new Date(p.latest.measuredAt).toLocaleString(x.language)}</time></>],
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
