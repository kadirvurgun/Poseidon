import { useCallback, useState, type ReactNode } from 'react'
import { NewRecordVesselField } from './NewRecordVessel'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { RecordFacts, type GridCommand } from '../components/patterns'
import { isGuid } from './identifiers'
import { CommandSection } from './PmsCommandCenterWorkspace'
import { MeasurementPointsPanel } from './PmsPanels'
import { readPoints, readReadings, type MeasurementPoint } from './pms-api'
import { plans as readPlans, snapshot, type Asset, type OwnerRole, type Plan } from './technical-api'
import { codeName, detailsCopy, jobApi, ownerRoleName, roleNames, type Job, type JobDetails } from './technical-details'
import { JobDecisionForm, JobForm } from './MaintenanceJobForm'
import { assetDetailRows, assetLinks, jobDetailGroups, jobDetailRows, jobLinks, missingAnswer } from './TechnicalDetailFields'
import { ReferenceNames } from './RecordReferences'
import { technicalApi } from './technical-records-api'
import { technicalScreensApi, type HistoryEntry, type NextDue } from './technical-screens-api'
import { fill } from './AnalyticsShell'
import { Facts, Grid, ListSection, gridColumns, Missing, name, Panel, Read, Unavailable, word, type Column, type Copy, type Go } from './technical-screens-view'
import { cardHref, DueMark, EquipmentLink, equipmentColumns, equipmentHref, equipmentRow, equipmentSteps, planHref, pointColumns, reliabilityColumns } from './TechnicalAssetGrids'
import type { EquipmentRow, PointRow, ReliabilityFleetRow } from './technical-records-fleet-api'
import { OperationGrid } from './OperationGrid'
import { RecordHead } from './OperationRecordView'
import { pathListHref, pathOpener, pathRecordHref, type ListState, type RecordMode } from './operation-record-route'
import { formatInstant } from '../lib/datetime'
import { criticalityName, technicalValue } from './technical-words'
import { SystemValue } from '../components/CodeLabel'
import { localizedCopy } from '../i18n/messages'

const recordCopy = localizedCopy('Hr_tsx_copy'), companyCopy = localizedCopy('CompanyGrid_copy')
export type ScreenProps = { vessel: string; x: Copy; go: Go }
/** The record of the page: `id` opens it, `create` its empty form, `mode` its edit form; `list` is the list it was opened from. */
export type RecordProps = { id?: string | null; create?: boolean; mode?: Exclude<RecordMode, 'view'>; list?: ListState }
const planDue = (plan: Plan): NextDue => ({ state: plan.due.state as NextDue['state'], reason: plan.due.reason, date: plan.due.nextDueDate, meter: plan.due.nextDueMeter, planId: plan.id })
const interval = (plan: Plan) => [plan.inputs.intervalValue, plan.inputs.intervalUnit].filter(Boolean).join(' ')
// A page of one vessel lists only that vessel: its rows need no vessel name.
const scope = (vessel: string) => ({ id: vessel, code: '', name: '' })

// 13.05 asset-reliability: recorded identity, criticality, last maintenance, next due and open defects of every equipment.
export function AssetReliabilityScreen({ vessel, x, go }: ScreenProps) {
  const d = detailsCopy[x.language], load = useCallback(async (signal: AbortSignal) => { const [view, equipment] = await Promise.all([technicalScreensApi.assets(vessel, signal), snapshot(vessel, signal)]); return { view, roles: equipment.roles } }, [vessel])
  return <Read load={load} x={x}>{({ view, roles }) => {
    const rows = view.items.map((entry): ReliabilityFleetRow => ({ id: entry.assetId, vesselId: vessel, vesselCode: '', vesselName: '', maintenanceState: view.maintenanceState, historyState: view.historyState, defectState: view.defectState, conditionState: view.conditionState, entry }))
    return <ReferenceNames vessel={vessel} kind="Asset" records={assetLinks(view.items.map(a => a.details))}><ListSection title={x.s.list}>{view.state === 'UNKNOWN' ? <Unavailable reason={view.reason} x={x}/> : <>
      {view.conditionState === 'UNKNOWN' && <p className="technical-note">{d.conditionLimit}</p>}<Grid rows={rows} id={r => r.id} columns={reliabilityColumns(x, go, roles, true)} exportName="asset-reliability" url
        search={({ entry: a }) => [a.code, a.name, a.systemFamily, a.maker, a.model, a.serialNumber].filter(Boolean).join(' ')} caption={x.s.list} x={x} onOpen={r => go(cardHref(vessel, r.id))}/></>}</ListSection></ReferenceNames>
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
// A row opens the job to read; its form has its own address. A job is never deleted: the decision retires it, and its revisions stay readable.
const jobPage = '/app/job-pool'
export function JobPoolScreen({ vessel, x, go, id = null, create, mode, list }: ScreenProps & RecordProps) {
  const d = detailsCopy[x.language], [history, setHistory] = useState(false), path = { vessel, id, create, mode, list }
  const load = useCallback(async (signal: AbortSignal) => {
    const [pool, plans, equipment] = await Promise.all([jobApi.pool(vessel, signal), readPlans(vessel, signal), snapshot(vessel, signal)])
    return { pool, plans, assets: new Map(equipment.items.map(a => [a.id, a])) }
  }, [vessel])
  return <Read load={load} x={x}>{({ pool, plans, assets }, reload) => {
    const used = (job: Job) => plans.items.filter(p => p.jobId === job.id), selected = pool.items.find(j => j.id === id), back = pathListHref(jobPage, path), open = pathOpener(jobPage, vessel, go)
    const record = (job: string, edit = false) => pathRecordHref(jobPage, { vessel, id: job, list, ...(edit ? { mode: 'edit' as const } : {}) })
    const badge = (code: string) => <Badge tone={code === 'PUBLISHED' ? 'info' : 'neutral'} data-state={code}>{codeName('st_', code, x.language)}</Badge>
    // A published revision stays in force while somebody edits a draft.
    const earlier = (j: Job) => j.inForce && j.inForce.revision !== j.revision ? j.inForce : null
    const state = (j: Job) => <>{badge(j.state)} <small>r{j.revision}</small>{earlier(j) && <> {badge('PUBLISHED')} <small>r{earlier(j)!.revision}</small></>}</>
    const content = (details: JobDetails, more: [string, ReactNode][] = []) => <ReferenceNames vessel={vessel} kind="Job" records={jobLinks(details)}><div className="record-plain"><RecordFacts groups={jobDetailGroups(details, x.language, more)}/></div></ReferenceNames>
    const planList = (j: Job) => !used(j).length ? x.s.noPlan : <ul>{used(j).map(p => { const a = assets.get(p.assetId); return <li key={p.id}>
      <Button variant="link" onClick={() => go(planHref(vessel, p.id))}>{name(a?.code, a?.name) || x.plan}</Button> {[technicalValue('triggerType', p.inputs.triggerType, x.language), interval(p), technicalValue('criticality', p.inputs.criticality, x.language)].filter(Boolean).join(' · ')} <DueMark due={planDue(p)} x={x}/></li> })}</ul>
    const title = (text: ReactNode, parts: Partial<Parameters<typeof RecordHead>[0]> = {}) => <RecordHead language={x.language} nav={{ back, go }} title={text} {...parts}/>
    if (create) return <>{title(x.s.addJob)}{pool.canWrite ? <JobForm vessel={vessel} x={x} record={null} onSaved={job => go(record(job))} onCancel={() => go(back)}/> : <p role="alert">{x.t.forbidden}</p>}</>
    if (id !== null && !selected) return <>{title(x.s.job)}<p role="alert">{recordCopy[x.language].notFound}</p>{pool.hasMore && <p role="status">{d.poolCut}</p>}</>
    if (selected) {
      const writes = pool.canWrite && selected.state !== 'RETIRED', editing = mode === 'edit'
      return <>{title(name(selected.code, selected.title), { badges: state(selected), edit: writes && !editing ? () => go(record(selected.id, true)) : null,
        actions: pool.canReadHistory && !editing ? <Button type="button" size="sm" variant="outline" aria-expanded={history} onClick={() => setHistory(!history)}>{d.jobHistory}</Button> : undefined })}
        {editing ? writes ? <JobForm key={`${selected.id}/${selected.revision}`} vessel={vessel} x={x} record={selected} onSaved={job => { reload(); go(record(job)) }} onCancel={() => go(record(selected.id))}/> : <p role="alert">{x.t.forbidden}</p> : <Panel title={companyCopy[x.language].details}>
          {earlier(selected) && <section aria-label={fill(d.inForce, { revision: earlier(selected)!.revision })}><h3>{fill(d.inForce, { revision: earlier(selected)!.revision })}</h3><p className="technical-note">{d.inForceNote}</p>{content(earlier(selected)!.details)}</section>}
          {earlier(selected) && <h3>{codeName('st_', selected.state, x.language)} · r{selected.revision}</h3>}{content(selected.details, [[x.s.plans, planList(selected)], [x.s.provenance, <SystemValue key="p" value={selected.provenance}/>]])}
          {selected.state !== 'PUBLISHED' && selected.missing.length > 0 && <p role="status">{d.missing}: {selected.missing.map(m => missingAnswer(m, x.language)).join(', ')}</p>}
          {selected.canDecide && <JobDecisionForm key={`${selected.id}/${selected.revision}`} vessel={vessel} x={x} record={selected} onSaved={reload}/>}
          {pool.canReadHistory && history && <JobHistoryPanel key={`${selected.id}/${selected.revision}`} vessel={vessel} job={selected.id} x={x}/>}</Panel>}</>
    }
    const columns: Column<Job>[] = [[x.p.code, j => <Button variant="link" onClick={() => open(vessel, j.id)}>{j.code}</Button>, { keep: true, value: j => j.code }], [x.jobTitle, j => j.title, { keep: true, value: j => j.title }],
      [x.status, state, { keep: true, value: j => j.state, options: ['DRAFT', 'PUBLISHED', 'RETIRED'].map(value => ({ value, label: codeName('st_', value, x.language) ?? value })) }], [d.jobType, j => codeName('jt_', j.details.jobType, x.language)],
      [x.trigger, j => codeName('tr_', j.details.triggerType, x.language)], [x.s.plans, planList, { value: j => used(j).length }]]
    return <ListSection title={x.s.list}>{pool.hasMore && <p role="status">{d.poolCut}</p>}<Grid rows={pool.items} id={j => j.id} columns={columns} search={j => j.code + ' ' + j.title} caption={x.s.list} x={x} exportName="job-pool" url rowLabel={j => name(j.code, j.title)}
      onOpen={j => open(vessel, j.id)} create={pool.canWrite ? { run: () => open(vessel, 'new') } : null} commands={jobSteps(x, () => pool.canWrite, (j, edit) => open(vessel, j.id, edit ? 'edit' : 'view'))}/></ListSection>
  }}</Read>
}
/** Edit and the decision (publish or retire) of a job; the decision asks for a reason on the record. */
export const jobSteps = (x: Copy, writes: (j: Job) => boolean, open: (j: Job, edit: boolean) => void): GridCommand<Job>[] => [
  { key: 'edit', kind: 'edit', hidden: j => !writes(j) || j.state === 'RETIRED', run: ([j]) => open(j, true) },
  { key: 'decide', kind: 'retire', selection: 'one', label: detailsCopy[x.language].retire, hidden: j => !j.canDecide, run: ([j]) => open(j, false) }]

// 13.05 maintenance-history: independently verified or closed work only, newest recorded finish first.
// vessel null: the history of every vessel in scope (OP-02). A row opens the exact work order; the history itself is never edited or deleted.
type HistoryRow = HistoryEntry & { id: string }
export function MaintenanceHistoryScreen({ vessel, x, go }: Omit<ScreenProps, 'vessel'> & { vessel: string | null }) {
  const load = useCallback((signal: AbortSignal) => vessel === null ? technicalScreensApi.historyAll(signal) : technicalScreensApi.history(vessel, signal), [vessel])
  const [from, setFrom] = useState(''), [to, setTo] = useState(''), verified = (state: string) => word(x.t, state === 'CLOSED' ? 'st_' : 'ss_', state)
  const open = (r: HistoryRow) => go(`/app/work-order-center/${r.vesselId}?id=${r.workOrderId}`)
  const columns: Column<HistoryRow>[] = [[x.s.finish, r => r.actualFinish, { keep: true, value: r => r.actualFinish }],
    [x.workOrder, r => <><Button variant="link" onClick={() => open(r)}>{r.workOrderNo ?? x.workOrder}</Button> <small>r{r.workOrderRevision}</small></>, { keep: true, value: r => r.workOrderNo }],
    [x.equipment, r => <EquipmentLink vessel={r.vesselId} asset={r.assetId} text={name(r.assetCode, r.assetName)} go={go} x={x}/>, { value: r => name(r.assetCode, r.assetName) }], [x.s.job, r => name(r.jobCode, r.jobTitle), { value: r => name(r.jobCode, r.jobTitle) }],
    [x.s.meter, r => r.meterAfter, { value: r => r.meterAfter }], [x.s.executors, r => r.executorCount || null, { value: r => r.executorCount || null }], [x.t.work, r => r.workDone, { value: r => r.workDone }], [x.findings, r => r.findings, { value: r => r.findings }],
    [x.t.parts, r => r.partsUsed.length > 0 && <ul>{r.partsUsed.map((p, i) => <li key={i}>{p.quantity} × {p.description ?? (p.spareId ? x.s.catalogPart : x.t.notSet)}</li>)}</ul>],
    [x.t.evidence, r => `${r.evidenceFiles} + ${r.readingCount}`], [x.s.verified, r => <>{verified(r.state)}<br/>{r.verifiedAt && <time dateTime={r.verifiedAt}>{formatInstant(r.verifiedAt, { locale: x.language })}</time>}{r.verifiedBy && <><br/>{roleNames(r.verifiedBy, x.language)}</>}</>,
      { keep: true, value: r => r.state, options: ['VERIFIED', 'CLOSED'].map(value => ({ value, label: verified(value) })) }],
    // Whether a defect repeats is not established by the history; it is never shown as "no".
    [x.s.repeat, () => x.t.unknown]]
  const period = <div className="grid-filters"><label><span>{x.s.periodFrom}</span><input type="date" value={from} onChange={e => setFrom(e.target.value)}/></label>
    <label><span>{x.s.periodTo}</span><input type="date" value={to} onChange={e => setTo(e.target.value)}/></label></div>
  return <Read load={load} x={x}>{view => { const rows = view.items.filter(r => !from && !to || r.actualFinish !== null && (!from || r.actualFinish >= from) && (!to || r.actualFinish <= to)).map(r => ({ ...r, id: `${r.workOrderId}:${r.workOrderRevision}` }))
    return <ListSection title={x.s.list}>{view.state === 'UNKNOWN' ? <Unavailable reason={view.reason} x={x}/> : <>
      {vessel === null ? <OperationGrid id="maintenance-history" label={x.s.list} language={x.language} rows={rows} vessels={view.vessels} columns={gridColumns(columns, x)} rowLabel={r => `${r.workOrderNo ?? r.workOrderId.slice(0, 8)} ${r.vesselCode}`} truncated={false}
        emptyText={x.s.empty} onOpen={open} onNew={null} onVessel={v => go(`/app/maintenance-history/${v}`)} toolbar={period}/>
        : <Grid rows={rows} id={r => r.id} columns={columns} search={r => [r.workOrderNo, r.assetCode, r.assetName, r.jobCode, r.jobTitle, r.workDone, r.findings].filter(Boolean).join(' ')} caption={x.s.list} x={x} exportName="maintenance-history" url toolbar={period}
          rowLabel={r => r.workOrderNo ?? r.workOrderId.slice(0, 8)} onOpen={open}/>}
      <p className="technical-note">{x.s.historyNote}</p></>}</ListSection> }}</Read>
}

// 13.05 equipment-component-profile: one equipment card over the existing equipment, plan, meter and defect records.
export function EquipmentCardScreen({ vessel, x, go, id }: ScreenProps & { id: string | null }) {
  const load = useCallback((signal: AbortSignal) => snapshot(vessel, signal), [vessel])
  return <Read load={load} x={x}>{equipment => {
    const asset = id ? equipment.items.find(a => a.id === id) : undefined
    if (asset) return <EquipmentCard vessel={vessel} x={x} go={go} asset={asset} all={equipment.items} roles={equipment.roles}/>
    const rows = equipment.items.map(a => equipmentRow(a, scope(vessel), equipment.canWrite, equipment.waiting?.includes(a.id) ?? false)), open = (r: EquipmentRow) => go(cardHref(vessel, r.id))
    return <ListSection title={x.s.chooseEquipment}>{id && <p role="alert">{x.s.equipmentMissing}</p>}<Grid rows={rows} id={r => r.id} columns={equipmentColumns(x)} search={r => [r.code, r.name, r.systemFamily, r.maker, r.model].filter(Boolean).join(' ')} caption={x.s.chooseEquipment} x={x}
      exportName="equipment" url={!id} rowLabel={r => name(r.code, r.name) || r.id.slice(0, 8)} onOpen={open} create={equipment.canWrite ? { run: () => go(`/app/equipment-hierarchy/${vessel}?new=1`) } : null}
      commands={equipmentSteps(x, (r, edit) => go(equipmentHref(vessel, r.id, edit)))}/></ListSection>
  }}</Read>
}
function EquipmentCard({ vessel, x, go, asset, all, roles }: ScreenProps & { asset: Asset; all: Asset[]; roles: OwnerRole[] | undefined }) {
  const loadPlans = useCallback((signal: AbortSignal) => readPlans(vessel, signal), [vessel])
  const parent = all.find(a => a.id === asset.parentId), children = all.filter(a => a.parentId === asset.id)
  const columns: Column<Plan>[] = [[x.plan, p => <Button variant="link" onClick={() => go(planHref(vessel, p.id))}>{p.inputs.planType ?? x.plan}</Button>],
    [x.trigger, p => technicalValue('triggerType', p.inputs.triggerType, x.language)], [x.s.interval, interval], [x.s.lastMaintenance, p => [technicalValue('lastDoneDate', p.inputs.lastDoneDate, x.language), p.inputs.lastDoneMeter].filter(Boolean).join(' · ')], [x.s.nextDue, p => <DueMark due={planDue(p)} x={x}/>]]
  return <><Panel title={name(asset.code, asset.name) || x.equipment}><ReferenceNames vessel={vessel} kind="Asset" records={assetLinks([asset.details])}><Facts x={x} rows={[[x.system, asset.systemFamily], [x.p.kind, asset.equipmentType],
    [x.p.criticality, criticalityName(asset.criticality ?? 'UNKNOWN', x.language)], [x.maker, asset.maker], [x.model, asset.model], [x.serial, asset.serialNumber], [x.location, asset.location], [x.commissioned, asset.commissionDate],
    [x.s.responsible, ownerRoleName(asset.responsibleRoleId, roles, x.language)], ...assetDetailRows(asset.details, x.language), [x.s.provenance, <SystemValue key="p" value={asset.provenance}/>], [x.notes, asset.notes],
    [x.s.parent, parent && <EquipmentLink vessel={vessel} asset={parent.id} text={name(parent.code, parent.name)} go={go} x={x}/>],
    [x.s.components, children.length > 0 && <ul>{children.map(c => <li key={c.id}><EquipmentLink vessel={vessel} asset={c.id} text={name(c.code, c.name)} go={go} x={x}/></li>)}</ul>]]}/></ReferenceNames>
    <p className="technical-note">{detailsCopy[x.language].assetNote}</p>
    <Button variant="outline" onClick={() => go(equipmentHref(vessel, asset.id))}>{x.t.openSource}</Button></Panel>
    <Panel title={x.s.plans}><Read load={loadPlans} x={x}>{plans => <Grid rows={plans.items.filter(p => p.assetId === asset.id)} id={p => p.id} columns={columns} search={p => [p.inputs.planType, p.inputs.triggerType].filter(Boolean).join(' ')} caption={x.s.plans} x={x} onOpen={p => go(planHref(vessel, p.id))}/>}</Read></Panel>
    <MeasurementPointsPanel vessel={vessel} asset={asset.id} language={x.language}/></>
}

function Readings({ vessel, point, x }: { vessel: string; point: MeasurementPoint; x: Copy }) {
  const load = useCallback((signal: AbortSignal) => readReadings(vessel, point.id, signal), [vessel, point.id])
  return <Panel title={`${x.s.readings} · ${point.code}`}><Read load={load} x={x}>{page => <Grid rows={page.items} id={r => r.id} caption={x.s.readings} x={x} search={r => r.value + ' ' + r.sourceType + ' ' + (r.sourceReference ?? '')} columns={[
    [x.p.measuredAt, r => <time dateTime={r.measuredAt}>{formatInstant(r.measuredAt, { locale: x.language })}</time>], [x.p.value, r => `${r.value} ${r.unit}`], [x.s.delta, r => r.delta],
    [x.p.sourceType, r => word(x.p, 'src_', r.sourceType)], [x.p.sourceReference, r => r.sourceReference], [x.s.provenance, r => <SystemValue value={r.provenance}/>]]}/>}</Read></Panel>
}
// 13.05 running-hours-meter (counters) and condition-monitoring (all other kinds) over the one measurement point register.
// A row opens the point with its readings. Readings are only added (New): none is edited or deleted, a wrong one is followed by the right one.
export function MeasurementsScreen({ vessel, x, go, counters, id = null, create, list }: ScreenProps & RecordProps & { counters: boolean }) {
  const load = useCallback(async (signal: AbortSignal) => {
    const [page, equipment] = await Promise.all([readPoints(vessel, signal), snapshot(vessel, signal)])
    return { page, assets: equipment.items }
  }, [vessel])
  const screen = counters ? 'running-hours-meter' : 'condition-monitoring', path = `/app/${screen}`, back = pathListHref(path, { vessel, id, create, list }), open = pathOpener(path, vessel, go)
  const [asset, setAsset] = useState('')
  return <><Read load={load} x={x}>{({ page, assets }) => {
    const byId = new Map(assets.map(a => [a.id, a])), codes = new Map(page.items.map(p => [p.id, p.code]))
    const rows = page.items.filter(p => (p.kind === 'RUNNING_HOURS') === counters).map((p): PointRow => ({ id: p.id, vesselId: vessel, vesselCode: '', vesselName: '', assetCode: byId.get(p.assetId)?.code ?? null, assetName: byId.get(p.assetId)?.name ?? null,
      parentCode: p.parentPointId ? codes.get(p.parentPointId) ?? null : null, point: p })), selected = rows.find(r => r.id === id), columns = pointColumns(x, counters, go)
    const title = (text: ReactNode, actions?: ReactNode) => <RecordHead language={x.language} nav={{ back, go }} title={text} actions={actions}/>
    const form = (equipment: string) => <MeasurementPointsPanel key={equipment} vessel={vessel} asset={equipment} language={x.language}/>
    if (create) return <>{title(x.p.recordReading)}{!page.canWrite ? <p role="alert">{x.t.forbidden}</p> : <Panel title={x.p.recordReading}>{/* QA-007: the vessel is the first field of a new reading opened by New of the grid. */}<NewRecordVesselField language={x.language}/><label className="pms-field"><span>{x.s.chooseEquipment}</span><select value={asset} onChange={e => setAsset(e.target.value)}><option value="">—</option>
      {assets.map(a => <option key={a.id} value={a.id}>{name(a.code, a.name) || a.id}</option>)}</select></label>{isGuid(asset) && form(asset)}</Panel>}</>
    if (id !== null && !selected) return <>{title(x.p.titlePoints)}<p role="alert">{recordCopy[x.language].notFound}</p></>
    if (selected) return <>{title(name(selected.point.code, name(selected.assetCode, selected.assetName)))}<Panel title={companyCopy[x.language].details}><Facts x={x} rows={columns.map(([heading, cell]) => [heading, cell(selected)] as const)}/></Panel>
      <Readings vessel={vessel} point={selected.point} x={x}/>{page.canWrite && <Panel title={x.p.recordReading}>{form(selected.point.assetId)}</Panel>}</>
    return <ListSection title={x.p.titlePoints}><Grid rows={rows} id={r => r.id} columns={columns} search={r => [r.point.code, r.point.kind, r.assetCode, r.assetName].filter(Boolean).join(' ')} caption={x.p.titlePoints} x={x} exportName={screen} url rowLabel={r => r.point.code}
      onOpen={r => open(vessel, r.id)} create={page.canWrite ? { label: x.p.recordReading, run: () => open(vessel, 'new') } : null}/></ListSection>
  }}</Read>{!counters && <Missing fields={['THRESHOLDS']} x={x}/>}</>
}
