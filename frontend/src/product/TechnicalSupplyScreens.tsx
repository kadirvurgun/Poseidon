import { useCallback, useState } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { criticalSpareApi, type CriticalSpare, type Requisition } from './critical-spares-api'
import { equipmentName, loadSpareSources, type SpareSources } from './CriticalSparesWorkspace'
import { spareHref, spareSteps } from './critical-spares-steps'
import { PurchasingLink } from './PurchasingLink'
import { codeName, detailsCopy } from './technical-details'
import { linkFacts } from './TechnicalDetailFields'
import { factValue, ReferenceNames } from './RecordReferences'
import { cardHref } from './TechnicalAssetGrids'
import type { ScreenProps } from './TechnicalMaintenanceScreens'
import { technicalScreensApi, type Metric, type ReliabilityEntry } from './technical-screens-api'
import { Grid, Missing, name, ListSection, Panel, Read, Unavailable, word, type Column, type Copy } from './technical-screens-view'
import { formatInstant } from '../lib/datetime'
import { SystemValue } from '../components/CodeLabel'
import { BarList, ChartCard, PeriodPicker, insightsCopy } from '../components/insights'
import { AboutNote } from '../components/patterns/AboutNote'

const Pages = ({ offset, hasMore, onOffset, x }: { offset: number; hasMore: boolean; onOffset: (value: number) => void; x: Copy }) => offset === 0 && !hasMore ? null :
  <nav className="technical-actions" aria-label={x.c.pages}><Button variant="outline" disabled={offset === 0} onClick={() => onOffset(Math.max(0, offset - 25))}>{x.c.previous}</Button>
    <span>{offset / 25 + 1}</span><Button variant="outline" disabled={!hasMore} onClick={() => onOffset(offset + 25)}>{x.c.next}</Button></nav>
const Quantity = ({ value, unit, x }: { value: string | null; unit: string; x: Copy }) => <>{value === null ? x.t.unknown : `${value} ${unit}`}</>

// 13.05 spare-parts-catalog and inventory-stock are two views of the one existing spare register (DEV-110).
// There is no second stock ledger: counts, use and requisitions are still recorded on /app/critical-spares.
export function SparesScreen({ vessel, x, go, stock }: ScreenProps & { stock: boolean }) {
  const [offset, setOffset] = useState(0)
  const d = detailsCopy[x.language], load = useCallback(async (signal: AbortSignal) => { const [page, sources] = await Promise.all([criticalSpareApi.list(vessel, offset, signal), loadSpareSources(vessel, signal)]); return { page, sources } }, [vessel, offset])
  const limit = (value: string | null, unit: string) => value === null ? x.c.unconfigured : `${value} ${unit}`
  const part: Column<CriticalSpare>[] = [[d.partCode, s => s.definition.partCode], [x.c.partNumber, s => <SystemValue value={s.definition.partNumber}/>], [x.c.name, s => s.definition.name]]
  const card = (sources: SpareSources, id: string) => <Button key={id} variant="link" onClick={() => go(cardHref(vessel, id))}>{equipmentName(sources, id, x.language)}</Button>
  const columns = (sources: SpareSources): Column<CriticalSpare>[] => stock ? [...part, [x.location, s => s.definition.location],
    [x.s.counted, s => s.count && <>{s.count.quantity} {s.definition.unit}<br/><time dateTime={s.count.countedAt}>{formatInstant(s.count.countedAt, { locale: x.language })}</time></>],
    [x.s.consumed, s => <Quantity value={s.stock.consumedSinceCount} unit={s.definition.unit} x={x}/>], [x.c.projected, s => <Quantity value={s.stock.projected} unit={s.definition.unit} x={x}/>],
    [x.c.minMax, s => `${limit(s.stock.minimum, s.definition.unit)} / ${limit(s.stock.maximum, s.definition.unit)}`], [x.s.f_REORDER, s => limit(s.definition.reorderPoint, s.definition.unit)],
    [d.shortage, s => <Quantity value={s.stock.shortage} unit={s.definition.unit} x={x}/>], [x.s.f_VARIANCE, s => <Quantity value={s.stock.variance} unit={s.definition.unit} x={x}/>],
    [d.batchNo, s => s.count?.batchNo], [d.expiresOn, s => s.count?.expiresOn], [x.c.criticality, s => word(x.c, 'crit', s.definition.criticality)], [x.c.demand, s => String(s.openWorkOrderDemand)],
    [x.c.stock, s => <Badge tone={s.stock.state === 'LOW_STOCK' ? 'danger' : s.stock.state === 'ABOVE_MINIMUM' ? 'neutral' : 'warning'} data-state={s.stock.state}>{word(x.c, 'stock', s.stock.state)}</Badge>]]
    : [...part, [x.c.unit, s => s.definition.unit], [x.c.criticality, s => word(x.c, 'crit', s.definition.criticality)],
      [x.equipment, s => s.definition.assetId && card(sources, s.definition.assetId)], [d.compatibility, s => s.definition.compatibility?.map(id => card(sources, id))],
      [x.s.f_MANUFACTURER, s => s.definition.manufacturer], [x.s.f_REORDER, s => limit(s.definition.reorderPoint, s.definition.unit)], [x.s.f_HAZMAT, s => codeName('hz_', s.definition.hazardState, x.language)],
      [d.shelfLifeDays, s => s.definition.shelfLifeDays !== null && String(s.definition.shelfLifeDays)], [d.supplier, s => s.definition.preferredSupplier && factValue('preferred_supplier', s.definition.preferredSupplier)],
      [x.status, s => codeName('st_', s.definition.status, x.language)],
      [x.c.equipmentCriticality, s => word(x.p, 'crit_', s.equipmentCriticality)], [x.c.minMax, s => `${limit(s.definition.minQuantity, s.definition.unit)} / ${limit(s.definition.maxQuantity, s.definition.unit)}`],
      [x.location, s => s.definition.location], [x.s.provenance, s => <SystemValue value={s.provenance}/>]]
  // The catalogue is the grid itself; the stock view keeps its card.
  const title = x.s.list, Frame = stock ? Panel : ListSection
  return <><Read load={load} x={x}>{({ page, sources }) => <ReferenceNames vessel={vessel} kind="Spare" records={linkFacts(page.items.map(s => ['preferred_supplier', s.definition.preferredSupplier] as const))}><Frame title={title}>{stock && <><AboutNote><p>{x.c.qualification}</p></AboutNote><PurchasingLink to="stock-ledger" go={go}/></>}
    <Grid rows={page.items} id={s => s.id} columns={columns(sources)} search={s => [s.definition.partCode, s.definition.partNumber, s.definition.name, s.definition.location, s.definition.manufacturer].filter(Boolean).join(' ')} caption={title} x={x}
      {...(stock ? {} : { rowLabel: (s: CriticalSpare) => `${s.definition.partNumber} · ${s.definition.name}`, onOpen: (s: CriticalSpare) => go(spareHref(vessel, s.id)), create: page.canWrite ? { label: x.c.newSpare, run: () => go(`/app/critical-spares/${vessel}?new=1`) } : null, commands: spareSteps(x.language, (s, mode) => go(spareHref(vessel, s.id, mode))) })}/>
    <Pages offset={offset} hasMore={page.hasMore} onOffset={setOffset} x={x}/>
    {!stock && <AboutNote><p>{x.c.qualification}</p></AboutNote>}
    <Button variant="outline" onClick={() => go(`/app/critical-spares/${vessel}`)}>{page.canWrite ? x.s.editSpares : x.t.openSource}</Button></Frame></ReferenceNames>}</Read>
    <Missing fields={stock ? ['RESERVED'] : ['PRICE']} x={x}/></>
}

// 13.05 supplier-order-tracking. 63.01: purchase orders belong to the ERP only. Until an ERP order feed exists the screen shows
// the approved export references of this product and names every order field as unknown.
export function OrdersScreen({ vessel, x, go }: ScreenProps) {
  const [offset, setOffset] = useState(0)
  const load = useCallback((signal: AbortSignal) => criticalSpareApi.requisitions(vessel, offset, signal), [vessel, offset])
  const columns: Column<Requisition>[] = [[x.c.partNumber, r => <SystemValue value={r.partNumber}/>], [x.c.name, r => r.name], [x.status, r => <Badge tone="neutral" data-state={r.state}>{word(x.c, 'req', r.state)}</Badge>],
    [x.c.proposedQuantity, r => <Quantity value={r.proposedQuantity} unit={r.unit} x={x}/>], [x.c.approvedQuantity, r => r.approvedQuantity && `${r.approvedQuantity} ${r.unit}`],
    [x.s.decided, r => r.decidedAt && <time dateTime={r.decidedAt}>{formatInstant(r.decidedAt, { locale: x.language })}</time>], [x.c.erpReference, r => r.erpReference && <SystemValue value={r.erpReference.referenceId}/>],
    [x.s.orderState, r => r.state === 'APPROVED_FOR_ERP_EXPORT' ? <Badge tone="warning" data-state="UNKNOWN">{x.t.unknown}</Badge> : x.s.notOrdered]]
  return <><AboutNote><p>{x.c.erpBoundary}</p></AboutNote><PurchasingLink to="purchase-orders" go={go}/>
    <Read load={load} x={x}>{page => <Panel title={x.s.list}><Grid rows={page.items} id={r => r.id} columns={columns} search={r => r.partNumber + ' ' + r.name} caption={x.s.list} x={x}/>
      <Pages offset={offset} hasMore={page.hasMore} onOffset={setOffset} x={x}/>
      <Button variant="outline" onClick={() => go(`/app/critical-spares/${vessel}?tab=requisitions`)}>{x.t.openSource}</Button></Panel>}</Read>
    <Missing fields={['ORDER_NO', 'SUPPLIER', 'ORDER_DATES', 'SHIPMENT']} x={x}/></>
}

const day = (offset: number) => new Date(Date.now() - offset * 86400000).toISOString().slice(0, 10)
const MetricCell = ({ metric, x }: { metric: Metric; x: Copy }) => <span data-state={metric.state}>{metric.state === 'KNOWN' ? metric.value : metric.state === 'NOT_ESTIMABLE' ? x.s.notEstimable : x.t.unknown}</span>
// 13.05 reliability-analytics (PMS_RELIABILITY_V1, server calculated). The period is chosen by the user; nothing is estimated here.
export function ReliabilityScreen({ vessel, x, go }: ScreenProps) {
  const [draft, setDraft] = useState(() => ({ from: day(365), to: day(0) })), [today] = useState(() => day(0)), [period, setPeriod] = useState<{ from: string; to: string } | null>(null)
  const load = useCallback((signal: AbortSignal) => technicalScreensApi.reliability(vessel, `${period!.from}T00:00:00Z`, `${period!.to}T00:00:00Z`, signal), [vessel, period])
  const number = (value: number | null) => value === null ? x.t.unknown : String(value)
  const columns: Column<ReliabilityEntry>[] = [[x.s.rank, r => number(r.result.badActorRank)], [x.equipment, r => <Button variant="link" onClick={() => go(cardHref(vessel, r.result.assetId))}>{name(r.assetCode, r.assetName) || x.s.openCard}</Button>],
    [x.s.failures, r => number(r.result.failureCount)], [x.s.restored, r => number(r.result.restoredFailureCount)], [x.s.openFailures, r => number(r.result.openFailureCount)],
    [x.s.unconfirmed, r => String(r.result.unconfirmedFailures)], [x.s.downtimeHours, r => <MetricCell metric={r.result.downtimeHours} x={x}/>], [x.s.mtbf, r => <MetricCell metric={r.result.mtbfHours} x={x}/>],
    [x.s.mttr, r => <MetricCell metric={r.result.mttrHours} x={x}/>], [x.s.repeatRate, r => <MetricCell metric={r.result.repeatDefectRate} x={x}/>],
    [x.s.missingReasons, r => <ul>{r.result.missingReasons.map(code => <li key={code}>{word(x.s, 'mr_', code)}</li>)}</ul>]]
  // DESIGN-D5-20261206 (Analiz.dc.html): period picker + one chart card of the server's failure counts, with a table view.
  return <><PeriodPicker legend={x.s.period} fromLabel={x.s.periodFrom} toLabel={x.s.periodToExclusive} submitLabel={x.s.calculate} value={draft} onChange={setDraft}
      onSubmit={value => setPeriod({ ...value })} max={today} valid={!!draft.from && !!draft.to && draft.from < draft.to}/>
    {period && <Read load={load} x={x}>{view => <Panel title={x.s.list}>{view.state === 'UNKNOWN' ? <Unavailable reason={view.reason} x={x}/> : <>
      <p className="technical-note">{x.s.resultsNote} <SystemValue value={view.algorithm}/></p>
      {view.items.length > 0 && <FailureChart items={view.items} x={x}/>}
      {view.downtimesWithoutDefect > 0 && <p role="status">{x.s.withoutDefect.replace('{{count}}', String(view.downtimesWithoutDefect))}</p>}
      {view.defectsWithoutEquipment > 0 && <p role="status">{x.s.withoutEquipment.replace('{{count}}', String(view.defectsWithoutEquipment))}</p>}
      <Grid rows={view.items} id={r => r.result.assetId} columns={columns} search={r => name(r.assetCode, r.assetName)} caption={x.s.list} x={x}/></>}</Panel>}</Read>}</>
}

// One measure (recorded failures per equipment) in the server's order. An unknown count has no bar and says unknown.
function FailureChart({ items, x }: { items: readonly ReliabilityEntry[]; x: Copy }) {
  const k = insightsCopy[x.language], label = (r: ReliabilityEntry) => name(r.assetCode, r.assetName) || x.s.openCard
  return <ChartCard title={k.failuresByEquipment} note={k.serverOrderNote}
    chart={<BarList label={k.failuresByEquipment} items={items.map(r => ({ id: r.result.assetId, label: label(r), name: label(r), value: r.result.failureCount,
      text: r.result.failureCount === null ? x.t.unknown : String(r.result.failureCount) }))}/>}
    table={<div className="analytics-table" tabIndex={0} role="region" aria-label={k.failuresByEquipment}><table><thead><tr><th scope="col">{x.equipment}</th><th scope="col">{x.s.failures}</th></tr></thead>
      <tbody>{items.map(r => <tr key={r.result.assetId}><th scope="row">{label(r)}</th><td data-state={r.result.failureCount === null ? 'UNKNOWN' : undefined}>{r.result.failureCount ?? x.t.unknown}</td></tr>)}</tbody></table></div>}/>
}
