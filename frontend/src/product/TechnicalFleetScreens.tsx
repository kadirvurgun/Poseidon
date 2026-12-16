import { useCallback } from 'react'
import { Badge } from '../components/ui/badge'
import { DateTimeText } from '../components/DateTimeText'
import type { GridColumn } from '../components/patterns'
import { OperationGrid, operationCopy } from './OperationGrid'
import { codeName, jobApi, type Job } from './technical-details'
import { technicalScreensApi, type HistoryEntry } from './technical-screens-api'
import { criticalSpareApi, requisitionStates, type CriticalSpare, type Requisition, type SupplyVessel } from './critical-spares-api'
import { PurchasingLink } from './PurchasingLink'
import { name, Panel, Read, Unavailable, word, type Copy, type Go } from './technical-screens-view'

// OP-02 (docs/analysis/product-ux-gap-20261211.md §2.2): the technical lists open on every vessel in the reader's scope. A row opens its
// vessel's page, where every record, form and decision stays vessel-scoped as before; New asks for a vessel the server marks writable.
export type TechnicalFleetScreen = 'job-pool' | 'maintenance-history' | 'spare-parts-catalog' | 'inventory-stock' | 'supplier-order-tracking'
export const technicalFleetScreens: readonly string[] = ['job-pool', 'maintenance-history', 'spare-parts-catalog', 'inventory-stock', 'supplier-order-tracking']
type Props = { x: Copy; go: Go }
// At most this many pages of 25 are read for the paged registers; past it the vessel filter narrows the list.
const pages = 8

async function allPages<I>(read: (offset: number, signal: AbortSignal) => Promise<{ items: I[]; hasMore: boolean; vessels: SupplyVessel[] }>, signal: AbortSignal) {
  let page = await read(0, signal), count = 1
  const items = [...page.items]
  while (page.hasMore && count < pages) { page = await read(items.length, signal); items.push(...page.items); count++ }
  return { items, vessels: page.vessels, truncated: page.hasMore }
}

export function TechnicalFleet({ screen, x, go }: Props & { screen: TechnicalFleetScreen }) {
  return screen === 'job-pool' ? <FleetJobs x={x} go={go}/> : screen === 'maintenance-history' ? <FleetHistory x={x} go={go}/>
    : screen === 'supplier-order-tracking' ? <FleetOrders x={x} go={go} target={v => `/app/supplier-order-tracking/${v}`}/>
    : <FleetSpares x={x} go={go} id={screen} target={v => `/app/${screen}/${v}`}/>
}

function FleetJobs({ x, go }: Props) {
  const load = useCallback((signal: AbortSignal) => jobApi.poolAll(signal), [])
  const o = operationCopy(x.language)
  const columns: GridColumn<Job>[] = [
    { key: 'code', header: x.p.code, value: j => j.code, sortable: true },
    { key: 'title', header: x.jobTitle, value: j => j.title, sortable: true },
    { key: 'state', header: x.status, value: j => j.state, cell: j => <Badge tone={j.state === 'PUBLISHED' ? 'info' : 'neutral'} data-state={j.state}>{codeName('st_', j.state, x.language)}</Badge>,
      filter: { kind: 'select', options: ['DRAFT', 'PUBLISHED', 'RETIRED'].map(s => ({ value: s, label: codeName('st_', s, x.language) ?? s })) } },
    { key: 'savedAt', header: o.savedAt, value: j => j.savedAt, sortable: true, cell: j => j.savedAt ? <DateTimeText value={j.savedAt}/> : x.t.notSet },
  ]
  return <Read load={load} x={x}>{pool => <Panel title={x.s.list}>
    <OperationGrid id="job-pool" label={x.s.list} language={x.language} rows={pool.items} vessels={pool.vessels} columns={columns} rowLabel={j => `${j.code} ${j.vesselCode}`}
      truncated={pool.hasMore} onOpen={j => go(`/app/job-pool/${j.vesselId}?id=${j.id}`)} onNew={vessel => go(`/app/job-pool/${vessel}`)}/></Panel>}</Read>
}

type HistoryRow = HistoryEntry & { id: string }
function FleetHistory({ x, go }: Props) {
  const load = useCallback((signal: AbortSignal) => technicalScreensApi.historyAll(signal), [])
  const columns: GridColumn<HistoryRow>[] = [
    { key: 'finish', header: x.s.finish, value: r => r.actualFinish, sortable: true },
    { key: 'workOrder', header: x.workOrder, value: r => r.workOrderNo, sortable: true, cell: r => <>{r.workOrderNo ?? x.workOrder} <small>r{r.workOrderRevision}</small></> },
    { key: 'equipment', header: x.equipment, value: r => name(r.assetCode, r.assetName) || null },
    { key: 'job', header: x.s.job, value: r => name(r.jobCode, r.jobTitle) || null },
    { key: 'state', header: x.s.verified, value: r => r.state, cell: r => word(x.t, r.state === 'CLOSED' ? 'st_' : 'ss_', r.state),
      filter: { kind: 'select', options: (['VERIFIED', 'CLOSED'] as const).map(s => ({ value: s, label: word(x.t, s === 'CLOSED' ? 'st_' : 'ss_', s) })) } },
    // Whether a defect repeats is not established by the history; it is never shown as "no".
    { key: 'repeat', header: x.s.repeat, value: () => 'UNKNOWN', cell: () => x.t.unknown },
  ]
  return <Read load={load} x={x}>{view => <Panel title={x.s.list}>{view.state === 'UNKNOWN' ? <Unavailable reason={view.reason} x={x}/> : <>
    <p className="technical-note">{x.s.historyNote}</p>
    <OperationGrid id="maintenance-history" label={x.s.list} language={x.language} rows={view.items.map(r => ({ ...r, id: `${r.workOrderId}:${r.workOrderRevision}` }))} vessels={view.vessels}
      columns={columns} rowLabel={r => `${r.workOrderNo ?? r.workOrderId.slice(0, 8)} ${r.vesselCode}`} truncated={false}
      onOpen={r => go(`/app/maintenance-history/${r.vesselId}`)} onNew={null}/></>}</Panel>}</Read>
}

// target: the page a row of a vessel opens (the 13.05 views or the critical-spares register itself).
export function FleetSpares({ x, go, id, target }: Props & { id: string; target: (vessel: string) => string }) {
  const load = useCallback((signal: AbortSignal) => allPages(criticalSpareApi.listAll, signal), [])
  const columns: GridColumn<CriticalSpare>[] = [
    { key: 'partNumber', header: x.c.partNumber, value: s => s.definition.partNumber, sortable: true },
    { key: 'name', header: x.c.name, value: s => s.definition.name, sortable: true },
    { key: 'criticality', header: x.c.criticality, value: s => s.definition.criticality, cell: s => word(x.c, 'crit', s.definition.criticality),
      filter: { kind: 'select', options: ['CRITICAL_DECLARED', 'NON_CRITICAL_DECLARED', 'UNKNOWN'].map(c => ({ value: c, label: word(x.c, 'crit', c) })) } },
    { key: 'stock', header: x.c.stock, value: s => s.stock.state, filter: { kind: 'select', options: ['LOW_STOCK', 'ABOVE_MINIMUM', 'STOCK_UNKNOWN'].map(c => ({ value: c, label: word(x.c, 'stock', c) })) },
      cell: s => <Badge tone={s.stock.state === 'LOW_STOCK' ? 'danger' : s.stock.state === 'ABOVE_MINIMUM' ? 'neutral' : 'warning'} data-state={s.stock.state}>{word(x.c, 'stock', s.stock.state)}</Badge> },
  ]
  return <Read load={load} x={x}>{list => <Panel title={x.s.list}>{id === 'inventory-stock' && <PurchasingLink to="stock-ledger" go={go}/>}
    <OperationGrid id={id} label={x.s.list} language={x.language} rows={list.items} vessels={list.vessels} columns={columns} rowLabel={s => `${s.definition.partNumber} ${s.vesselCode}`}
      truncated={list.truncated} onOpen={s => go(target(s.vesselId))} onNew={vessel => go(`/app/critical-spares/${vessel}`)}/></Panel>}</Read>
}

export function FleetOrders({ x, go, target }: Props & { target: (vessel: string) => string }) {
  const load = useCallback((signal: AbortSignal) => allPages(criticalSpareApi.requisitionsAll, signal), [])
  const columns: GridColumn<Requisition>[] = [
    { key: 'partNumber', header: x.c.partNumber, value: r => r.partNumber, sortable: true },
    { key: 'name', header: x.c.name, value: r => r.name, sortable: true },
    { key: 'state', header: x.status, value: r => r.state, cell: r => <Badge tone="neutral" data-state={r.state}>{word(x.c, 'req', r.state)}</Badge>,
      filter: { kind: 'select', options: requisitionStates.map(s => ({ value: s, label: word(x.c, 'req', s) })) } },
    { key: 'proposed', header: x.c.proposedQuantity, value: r => r.proposedQuantity, cell: r => r.proposedQuantity === null ? x.t.unknown : `${r.proposedQuantity} ${r.unit}` },
    { key: 'proposedAt', header: operationCopy(x.language).savedAt, value: r => r.proposedAt, sortable: true, cell: r => <DateTimeText value={r.proposedAt}/> },
    // Purchase orders belong to the ERP; an approved export reference is never shown as an order.
    { key: 'order', header: x.s.orderState, value: r => r.state, cell: r => r.state === 'APPROVED_FOR_ERP_EXPORT' ? <Badge tone="warning" data-state="UNKNOWN">{x.t.unknown}</Badge> : x.s.notOrdered },
  ]
  return <><p className="technical-banner" role="note">{x.c.erpBoundary}</p><PurchasingLink to="purchase-orders" go={go}/>
    <Read load={load} x={x}>{list => <Panel title={x.s.list}>
      <OperationGrid id="supplier-order-tracking" label={x.s.list} language={x.language} rows={list.items} vessels={list.vessels} columns={columns} rowLabel={r => `${r.partNumber} ${r.vesselCode}`}
        truncated={list.truncated} onOpen={r => go(target(r.vesselId))} onNew={null}/></Panel>}</Read></>
}
