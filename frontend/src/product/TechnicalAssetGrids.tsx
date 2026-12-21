import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { SystemValue } from '../components/CodeLabel'
import type { GridCommand } from '../components/patterns'
import type { Locale } from '../i18n'
import { localizedCopy, localizedLabel, localizedText } from '../i18n/messages'
import { formatInstant, formatMaybeDate } from '../lib/datetime'
import { presentTitle } from '../lib/synthetic-text'
import { EquipmentStateBadge, equipmentStateLabel } from './EquipmentLifecyclePanel'
import { dueState } from './maintenance-copy'
import { RecordGrid } from './OperationRecordGrids'
import { PmsBadge } from './PmsPanels'
import { WaitingBadge } from './ReadinessChangePanel'
import type { Asset, OwnerRole, Plan, References } from './technical-api'
import { equipmentState, equipmentStates } from './technical-api'
import { assetDetailRows } from './TechnicalDetailFields'
import { codeName, detailsCopy, ownerRoleName, roleNames } from './technical-details'
import { planFields } from './technical-fields'
import { planTriggers, triggerName } from './technical-words'
import { assetFleetApi, dueStates, equipmentLevels, type EquipmentRow, type PlanRow, type PointRow, type ReliabilityFleetRow } from './technical-records-fleet-api'
import type { AssetEntry, NextDue } from './technical-screens-api'
import { copyOf, gridColumns, name, word, type Column, type Copy, type Go } from './technical-screens-view'

// UX-OPS-GRID: the equipment, plan, meter and reliability lists. One set of columns for the list of every vessel and the list of one vessel;
// a row opens the exact record. What a row says is the server's: an unknown due state, band or condition stays unknown in the list too.
const lifecycle = localizedCopy('EquipmentLifecyclePanel_tsx_copy')
export const cardHref = (vessel: string, asset: string) => `/app/equipment-component-profile/${vessel}?id=${asset}`
export const equipmentHref = (vessel: string, asset: string, edit = false) => `/app/equipment-hierarchy/${vessel}?id=${asset}${edit ? '&mode=edit' : ''}`
export const planHref = (vessel: string, plan: string, edit = false) => `/app/maintenance-plan/${vessel}?id=${plan}${edit ? '&mode=edit' : ''}`
export const pointHref = (screen: string, vessel: string, point: string) => `/app/${screen}/${vessel}?id=${point}`
const codes = <T extends string>(list: readonly T[], label: (code: T) => string) => list.map(value => ({ value, label: label(value) }))
export const bandTone = (band: string) => band === 'ALARM' || band === 'WARNING' ? 'alert' as const : band === 'NORMAL' ? 'recorded' as const : 'muted' as const
const dueText = (due: NextDue, x: Copy) => [due.date && formatMaybeDate(due.date, { locale: x.language }), due.meter].filter(Boolean).join(' · ')
export const DueMark = ({ due, x }: { due: NextDue | null; x: Copy }) => !due ? <>{x.s.noPlan}</> :
  <><Badge tone={due.state === 'Due' ? 'danger' : due.state === 'NotDue' ? 'neutral' : 'warning'} data-state={due.state}>{word(x.s, 'due_', due.state)}</Badge> {dueText(due, x)}
    {due.state === 'ReviewRequired' && <small> <SystemValue value={due.reason}/></small>}</>
export const EquipmentLink = ({ vessel, asset, text, go, x }: { vessel: string; asset: string | null; text: string; go: Go; x: Copy }) =>
  asset ? <Button variant="link" onClick={() => go(cardHref(vessel, asset))}>{text || x.s.openCard}</Button> : <>{text || x.t.notSet}</>

type Scope = { id: string; code: string; name: string }
const own = (v: Scope) => ({ vesselId: v.id, vesselCode: v.code, vesselName: v.name })
const criticality = (code: string | null): EquipmentRow['criticality'] => code === 'CRITICAL' || code === 'IMPORTANT' || code === 'STANDARD' ? code : 'UNKNOWN'
/** The rows of a page that already holds the records of one vessel. */
export const equipmentRow = (a: Asset, v: Scope, canEdit: boolean, waiting = false): EquipmentRow => ({ id: a.id, ...own(v), version: a.version, code: a.code, name: a.name, level: a.level as EquipmentRow['level'], systemFamily: a.systemFamily, equipmentType: a.equipmentType,
  criticality: criticality(a.criticality), maker: a.maker, model: a.model, serialNumber: a.serialNumber, status: a.status, canEdit, waiting })
export const planRow = (p: Plan, v: Scope, assets: readonly Asset[], references: References | null, canEdit: boolean): PlanRow => { const asset = assets.find(a => a.id === p.assetId), job = references?.jobs.find(j => j.id === p.jobId)
  return { id: p.id, ...own(v), version: p.version, assetId: p.assetId, assetCode: asset?.code ?? null, assetName: asset?.name ?? null, jobCode: job?.code ?? null, jobTitle: job?.title ?? null, planType: p.inputs.planType ?? null, triggerType: p.inputs.triggerType ?? null,
    dueState: p.due.state as PlanRow['dueState'], dueReason: p.due.reason, nextDueDate: p.due.nextDueDate, nextDueMeter: p.due.nextDueMeter, postponement: null, assetCriticality: criticality(asset?.criticality ?? null), canEdit, savedAt: p.savedAt, waiting: (p.waiting?.length ?? 0) > 0 } }

const levelName = (language: Locale) => (level: string) => localizedText(language, level === 'System' ? 'pairs.m_0e986037a7ebffd5' : level === 'Component' ? 'pairs.m_1015c6735bd0c910' : 'pairs.m_77e9d3d4c2e4b44f')
export function equipmentColumns(x: Copy): Column<EquipmentRow>[] {
  const c = lifecycle[x.language], level = levelName(x.language)
  return [[x.p.code, r => r.code, { keep: true, value: r => r.code }], [x.equipment, r => r.name, { keep: true, value: r => r.name }],
    [localizedText(x.language, 'pairs.m_496c84d8d0354fa1'), r => level(r.level), { value: r => r.level, options: codes(equipmentLevels, level) }], [x.system, r => r.systemFamily, { value: r => r.systemFamily }],
    [x.p.criticality, r => <>{word(x.p, 'crit_', r.criticality)}{r.waiting && <> <WaitingBadge language={x.language}/></>}</>, { value: r => r.criticality, options: codes(['CRITICAL', 'IMPORTANT', 'STANDARD', 'UNKNOWN'], v => word(x.p, 'crit_', v)) }],
    [x.maker, r => name(r.maker, r.model), { value: r => name(r.maker, r.model) }], [x.serial, r => r.serialNumber, { value: r => r.serialNumber }],
    [x.status, r => <EquipmentStateBadge status={r.status} language={x.language}/>, { keep: true, value: r => r.status, options: codes(equipmentStates, v => equipmentStateLabel(c, v)) }]]
}
/** Equipment is not deleted: an active one is taken out of use on its record, with a reason. */
export const equipmentSteps = (x: Copy, open: (row: EquipmentRow, edit: boolean) => void): GridCommand<EquipmentRow>[] => [
  { key: 'edit', kind: 'edit', hidden: r => !r.canEdit, run: ([r]) => open(r, true) },
  { key: 'retire', kind: 'retire', selection: 'one', label: lifecycle[x.language].deactivate, hidden: r => !r.canEdit || equipmentState(r.status) !== 'Active', run: ([r]) => open(r, false) }]

const due = (r: PlanRow): NextDue => ({ state: r.dueState, reason: r.dueReason, date: r.nextDueDate, meter: r.nextDueMeter, planId: r.id })
export function planColumns(x: Copy): Column<PlanRow>[] {
  const en = x.language === 'en', type = planFields.find(([key]) => key === 'planType')!
  return [[x.s.job, r => r.jobTitle === null && r.jobCode === null ? null : name(r.jobCode, presentTitle(r.jobTitle)), { keep: true, value: r => name(r.jobCode, r.jobTitle) }], [x.equipment, r => name(r.assetCode, r.assetName), { value: r => name(r.assetCode, r.assetName) }],
    [localizedLabel({ en: type[1], tr: type[2] }, en), r => r.planType, { value: r => r.planType }], [x.trigger, r => r.triggerType && triggerName(r.triggerType, x.language), { value: r => r.triggerType, options: codes(planTriggers, v => triggerName(v, x.language)) }],
    [x.p.criticality, r => word(x.p, 'crit_', r.assetCriticality), { value: r => r.assetCriticality, options: codes(['CRITICAL', 'IMPORTANT', 'STANDARD', 'UNKNOWN'], v => word(x.p, 'crit_', v)) }],
    [x.status, r => <><Badge tone={r.dueState === 'Due' ? 'danger' : r.dueState === 'NotDue' ? 'neutral' : 'warning'} data-state={r.dueState}>{dueState(r.dueState, en)}</Badge>{r.waiting && <> <WaitingBadge language={x.language}/></>}</>, { keep: true, value: r => r.dueState, options: codes(dueStates, v => dueState(v, en)) }],
    [x.s.nextDue, r => <>{dueText(due(r), x) || x.t.notSet}</>, { value: r => r.nextDueDate ?? r.nextDueMeter }]]
}
export const planSteps = (open: (row: PlanRow, edit: boolean) => void): GridCommand<PlanRow>[] => [{ key: 'edit', kind: 'edit', hidden: r => !r.canEdit, run: ([r]) => open(r, true) }]

export function pointColumns(x: Copy, counters: boolean, go: Go): Column<PointRow>[] {
  const open = (r: PointRow) => go(pointHref(counters ? 'running-hours-meter' : 'condition-monitoring', r.vesselId, r.id)), latest = (r: PointRow) => r.point.latest
  return [[x.p.code, r => <Button variant="link" onClick={() => open(r)}>{r.point.code}</Button>, { keep: true, value: r => r.point.code }],
    [x.equipment, r => <EquipmentLink vessel={r.vesselId} asset={r.point.assetId} text={name(r.assetCode, r.assetName)} go={go} x={x}/>, { keep: true, value: r => name(r.assetCode, r.assetName) }], [x.p.kind, r => word(x.p, 'k_', r.point.kind)],
    [x.p.latest, r => latest(r) && <>{latest(r)!.value} {latest(r)!.unit}<br/><time dateTime={latest(r)!.measuredAt}>{formatInstant(latest(r)!.measuredAt, { locale: x.language })}</time></>, { keep: true, value: r => latest(r) ? `${latest(r)!.value} ${latest(r)!.unit}` : null }],
    ...(counters ? [[x.p.parent, r => r.parentCode ?? x.p.none], [x.s.delta, r => latest(r)?.delta]] as Column<PointRow>[] :
      [[x.p.band, r => <><PmsBadge state={r.point.band} text={word(x.p, 'b_', r.point.band)} tone={bandTone(r.point.band)}/>{r.point.waiting && <> <WaitingBadge language={x.language}/></>}</>, { keep: true, value: r => r.point.band, options: codes(['NORMAL', 'CAUTION', 'WARNING', 'ALARM', 'UNKNOWN', 'UNCONFIGURED'], v => word(x.p, 'b_', v)) }],
        [x.p.policy, r => name(word(x.p, 'pol_', r.point.policyState), r.point.policyVersion)], [x.s.trend, () => x.s.trendInsufficient]] as Column<PointRow>[]),
    [x.p.freshness, r => word(x.p, 'fresh_', r.point.freshness), { keep: true, value: r => r.point.freshness, options: codes(['CURRENT', 'STALE', 'UNKNOWN', 'UNCONFIGURED'], v => word(x.p, 'fresh_', v)) }]]
}

// roles: the role names come with the equipment of one vessel; the list of every vessel leaves the columns out that need them or a link of a vessel.
export function reliabilityColumns(x: Copy, go: Go, roles?: OwnerRole[], linked = false): Column<ReliabilityFleetRow>[] {
  const d = detailsCopy[x.language]
  const gated = (source: 'maintenanceState' | 'historyState' | 'defectState' | 'conditionState', cell: (a: AssetEntry, vessel: string) => React.ReactNode) => (r: ReliabilityFleetRow) => r[source] === 'AVAILABLE' ? cell(r.entry, r.vesselId) : word(x.t, 'sst_', r[source])
  const when = (value: string) => <time dateTime={value}>{formatInstant(value, { locale: x.language })}</time>, evidence = (a: AssetEntry) => assetDetailRows(a.details, x.language).slice(-2)
  return [
    [x.equipment, r => <EquipmentLink vessel={r.vesselId} asset={r.id} text={name(r.entry.code, r.entry.name)} go={go} x={x}/>, { keep: true, value: r => name(r.entry.code, r.entry.name) }], [x.system, r => r.entry.systemFamily, { value: r => r.entry.systemFamily }],
    [x.p.criticality, r => <>{word(x.p, 'crit_', r.entry.criticality)}{r.entry.waiting && <> <WaitingBadge language={x.language}/></>}</>, { keep: true, value: r => r.entry.criticality, options: codes(['CRITICAL', 'IMPORTANT', 'STANDARD', 'UNKNOWN'], v => word(x.p, 'crit_', v)) }],
    [x.maker, r => name(r.entry.maker, r.entry.model), { value: r => name(r.entry.maker, r.entry.model) }], [x.serial, r => r.entry.serialNumber, { value: r => r.entry.serialNumber }],
    [x.s.lastMaintenance, gated('historyState', a => a.lastMaintenance), { value: r => r.entry.lastMaintenance }],
    [x.s.nextDue, gated('maintenanceState', a => <DueMark due={a.nextDue} x={x}/>), { value: r => r.maintenanceState !== 'AVAILABLE' ? r.maintenanceState : r.entry.nextDue?.state ?? 'NONE', options: [...codes(dueStates, v => word(x.s, 'due_', v)), { value: 'NONE', label: x.s.noPlan },
      ...codes(['UNKNOWN', 'ACCESS_REQUIRED'], v => word(x.t, 'sst_', v))] }],
    [x.s.openDefects, gated('defectState', (a, vessel) => !a.openDefects?.length ? x.p.none : <ul>{a.openDefects.map(f => <li key={f.defectId}>
      <Button variant="link" onClick={() => go(`/app/defects/${vessel}?id=${f.defectId}`)}>{f.defectNo ?? x.t.defectLink}</Button>{f.failureConsequence && <> · {f.failureConsequence}</>}</li>)}</ul>), { value: r => r.entry.openDefects?.length }],
    [x.s.f_CONDITION, gated('conditionState', a => a.condition === null ? x.t.unknown : <PmsBadge state={a.condition} text={word(x.p, 'b_', a.condition)} tone={bandTone(a.condition)}/>), { keep: true, value: r => r.entry.condition ?? 'UNKNOWN', options: codes(['ALARM', 'WARNING', 'CAUTION', 'NORMAL', 'UNKNOWN'], v => word(x.p, 'b_', v)) }],
    [x.s.f_REDUNDANCY, r => codeName('rd_', r.entry.details?.redundancy ?? null, x.language)], [x.status, r => codeName('st_', r.entry.details?.status ?? null, x.language)],
    [x.s.f_VERIFIER, gated('historyState', a => a.verifiedBy && roleNames(a.verifiedBy, x.language))],
    [x.s.f_RTS_VERIFICATION, gated('defectState', (a, vessel) => a.returnToService && <><Button variant="link" onClick={() => go(`/app/defects/${vessel}?id=${a.returnToService!.defectId}`)}>
      {when(a.returnToService.recordedAt)}</Button> {roleNames(a.returnToService.decidedBy, x.language)}</>)],
    [d.requirement, gated('maintenanceState', a => a.requirements.join(', '))],
    ...(linked ? [[x.s.responsible, r => ownerRoleName(r.entry.responsibleRoleId, roles, x.language)],
      [d.evidence, r => evidence(r.entry).some(([, v]) => v) && <ul>{evidence(r.entry).map(([label, v]) => v && <li key={label}>{label}: {v}</li>)}</ul>]] as Column<ReliabilityFleetRow>[] : []),
    [x.notes, r => r.entry.notes], [d.recordedAt, r => r.entry.savedAt && <>{when(r.entry.savedAt)} <small>r{r.entry.revision}</small></>, { value: r => r.entry.savedAt }]]
}

export const assetGridScreens = ['running-hours-meter', 'condition-monitoring', 'asset-reliability', 'equipment-component-profile', 'equipment-hierarchy', 'maintenance-plan'] as const
export type AssetGridScreen = typeof assetGridScreens[number]
export const isAssetGridScreen = (screen: string): screen is AssetGridScreen => (assetGridScreens as readonly string[]).includes(screen)
/** One of these lists across every vessel the reader may see. */
export function AssetFleetGrid({ screen, label, language, go }: { screen: AssetGridScreen; label: string; language: Locale; go: Go }) {
  const x = copyOf(language), counters = screen === 'running-hours-meter'
  // The query of this list stays with the record, so that "back to the list" restores it.
  const keep = (href: string) => { const now = new URLSearchParams(window.location.search); now.set('list', 'all'); return href + '&' + now.toString() }
  const shared = { label, language, vessel: null, emptyText: x.s.empty, onVessel: (v: string) => go(`/app/${screen}/${v}`) }
  if (screen === 'equipment-hierarchy' || screen === 'equipment-component-profile') {
    const open = (vessel: string, record: string, mode?: string) => go(record === 'new' ? `/app/equipment-hierarchy/${vessel}?new=1&list=all` : screen === 'equipment-component-profile' && mode !== 'edit' ? cardHref(vessel, record) : keep(equipmentHref(vessel, record, mode === 'edit')))
    return <RecordGrid id="equipment" {...shared} load={assetFleetApi.equipment} columns={gridColumns(equipmentColumns(x), x)} rowLabel={r => `${name(r.code, r.name) || r.id.slice(0, 8)} · ${r.vesselCode}`} open={open}
      commands={equipmentSteps(x, (r, edit) => go(keep(equipmentHref(r.vesselId, r.id, edit))))}/>
  }
  if (screen === 'maintenance-plan') return <RecordGrid id="maintenance-plans" {...shared} load={assetFleetApi.plans} columns={gridColumns(planColumns(x), x)} rowLabel={r => `${name(r.jobCode, r.jobTitle) || name(r.assetCode, r.assetName) || r.id.slice(0, 8)} · ${r.vesselCode}`}
    open={(vessel, record) => go(record === 'new' ? `/app/maintenance-plan/${vessel}?new=1&list=all` : keep(planHref(vessel, record)))} commands={planSteps((r, edit) => go(keep(planHref(r.vesselId, r.id, edit))))}/>
  if (screen === 'asset-reliability') return <RecordGrid id="asset-reliability" {...shared} load={assetFleetApi.reliability} columns={gridColumns(reliabilityColumns(x, go), x)} canNew={false}
    rowLabel={r => `${name(r.entry.code, r.entry.name) || r.id.slice(0, 8)} · ${r.vesselCode}`} open={(vessel, record) => go(cardHref(vessel, record))}/>
  // Readings are only added: New records one, nothing changes or removes one.
  return <RecordGrid id={screen} {...shared} load={counters ? assetFleetApi.counters : assetFleetApi.conditions} columns={gridColumns(pointColumns(x, counters, go), x)} rowLabel={r => `${r.point.code} · ${r.vesselCode}`}
    open={(vessel, record) => go(record === 'new' ? `/app/${screen}/${vessel}?new=1` : keep(pointHref(screen, vessel, record)))}/>
}
