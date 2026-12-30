import { useCallback } from 'react'
import { Badge } from '../components/ui/badge'
import { DateTimeText } from '../components/DateTimeText'
import type { GridColumn } from '../components/patterns'
import { OperationGrid, operationCopy } from './OperationGrid'
import { codeName, jobApi, type Job } from './technical-details'
import { jobSteps, MaintenanceHistoryScreen } from './TechnicalMaintenanceScreens'
import { listStateNow, pathOpener } from './operation-record-route'
import { spareHref, spareSteps } from './critical-spares-steps'
import { criticalSpareApi, requisitionStates, type CriticalSpare, type Requisition, type SupplyVessel } from './critical-spares-api'
import { ListSection, Panel, Read, word, type Copy, type Go } from './technical-screens-view'
import { PurchasingLink } from './PurchasingLink'
import { AboutNote } from '../components/patterns/AboutNote'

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
  return screen === 'job-pool' ? <FleetJobs x={x} go={go}/> : screen === 'maintenance-history' ? <MaintenanceHistoryScreen vessel={null} x={x} go={go}/>
    : screen === 'supplier-order-tracking' ? <FleetOrders x={x} go={go} target={v => `/app/supplier-order-tracking/${v}`}/>
    : <FleetSpares x={x} go={go} id={screen} target={(v, part) => part && screen === 'spare-parts-catalog' ? spareHref(v, part, 'view', true, listStateNow(null)) : `/app/${screen}/${v}`}/>
}

function FleetJobs({ x, go }: Props) {
  const load = useCallback((signal: AbortSignal) => jobApi.poolAll(signal), [])
  const o = operationCopy(x.language), open = pathOpener('/app/job-pool', null, go)
  const columns: GridColumn<Job>[] = [
    { key: 'code', keep: true, header: x.p.code, value: j => j.code, sortable: true },
    { key: 'title', keep: true, header: x.jobTitle, value: j => j.title, sortable: true },
    { key: 'state', keep: true, header: x.status, value: j => j.state, cell: j => <Badge tone={j.state === 'PUBLISHED' ? 'info' : 'neutral'} data-state={j.state}>{codeName('st_', j.state, x.language)}</Badge>,
      filter: { kind: 'select', options: ['DRAFT', 'PUBLISHED', 'RETIRED'].map(s => ({ value: s, label: codeName('st_', s, x.language) ?? s })) } },
    { key: 'savedAt', header: o.savedAt, value: j => j.savedAt, sortable: true, cell: j => j.savedAt ? <DateTimeText value={j.savedAt}/> : x.t.notSet },
  ]
  return <Read load={load} x={x}>{pool => <ListSection title={x.s.list}>
    <OperationGrid id="job-pool" label={x.s.list} language={x.language} rows={pool.items} vessels={pool.vessels} columns={columns} rowLabel={j => `${j.code} ${j.vesselCode}`}
      truncated={pool.hasMore} onOpen={j => open(j.vesselId, j.id)} onNew={vessel => open(vessel, 'new')} onVessel={vessel => go(`/app/job-pool/${vessel}`)}
      extraCommands={jobSteps(x, j => pool.vessels.some(v => v.id === j.vesselId && v.canWrite), (j, edit) => open(j.vesselId, j.id, edit ? 'edit' : 'view'))}/></ListSection>}</Read>
}

// target: the page a row of a vessel opens (the 13.05 views or the critical-spares register itself).
export function FleetSpares({ x, go, id, target }: Props & { id: string; target: (vessel: string, part?: string) => string }) {
  const load = useCallback((signal: AbortSignal) => allPages(criticalSpareApi.listAll, signal), [])
  const columns: GridColumn<CriticalSpare>[] = [
    { key: 'partNumber', keep: true, header: x.c.partNumber, value: s => s.definition.partNumber, sortable: true },
    { key: 'name', keep: true, header: x.c.name, value: s => s.definition.name, sortable: true },
    { key: 'criticality', header: x.c.criticality, value: s => s.definition.criticality, cell: s => word(x.c, 'crit', s.definition.criticality),
      filter: { kind: 'select', options: ['CRITICAL_DECLARED', 'NON_CRITICAL_DECLARED', 'UNKNOWN'].map(c => ({ value: c, label: word(x.c, 'crit', c) })) } },
    { key: 'stock', keep: true, header: x.c.stock, value: s => s.stock.state, filter: { kind: 'select', options: ['LOW_STOCK', 'ABOVE_MINIMUM', 'STOCK_UNKNOWN'].map(c => ({ value: c, label: word(x.c, 'stock', c) })) },
      cell: s => <Badge tone={s.stock.state === 'LOW_STOCK' ? 'danger' : s.stock.state === 'ABOVE_MINIMUM' ? 'neutral' : 'warning'} data-state={s.stock.state}>{word(x.c, 'stock', s.stock.state)}</Badge> },
  ]
  // The stock view keeps its card; the two registers are the grid itself.
  const Frame = id === 'inventory-stock' ? Panel : ListSection
  return <Read load={load} x={x}>{list => <Frame title={x.s.list}>{id === 'inventory-stock' && <PurchasingLink to="stock-ledger" go={go}/>}
    <OperationGrid id={id} label={x.s.list} language={x.language} rows={list.items} vessels={list.vessels} columns={columns} rowLabel={s => `${s.definition.partNumber} ${s.vesselCode}`}
      truncated={list.truncated} onOpen={s => go(target(s.vesselId, s.id))} onNew={vessel => go(`/app/critical-spares/${vessel}?new=1&list=all${id === 'inventory-stock' || id === 'spare-parts-catalog' ? '&from=' + id : ''}`)} onVessel={vessel => go(target(vessel))} extraCommands={spareSteps(x.language, (s, mode) => go(spareHref(s.vesselId, s.id, mode, true, listStateNow(null))))}/></Frame>}</Read>
}

export function FleetOrders({ x, go, target }: Props & { target: (vessel: string) => string }) {
  const load = useCallback((signal: AbortSignal) => allPages(criticalSpareApi.requisitionsAll, signal), [])
  const columns: GridColumn<Requisition>[] = [
    { key: 'partNumber', keep: true, header: x.c.partNumber, value: r => r.partNumber, sortable: true },
    { key: 'name', keep: true, header: x.c.name, value: r => r.name, sortable: true },
    { key: 'state', keep: true, header: x.status, value: r => r.state, cell: r => <Badge tone="neutral" data-state={r.state}>{word(x.c, 'req', r.state)}</Badge>,
      filter: { kind: 'select', options: requisitionStates.map(s => ({ value: s, label: word(x.c, 'req', s) })) } },
    { key: 'proposed', header: x.c.proposedQuantity, value: r => r.proposedQuantity, cell: r => r.proposedQuantity === null ? x.t.unknown : `${r.proposedQuantity} ${r.unit}` },
    { key: 'proposedAt', header: operationCopy(x.language).savedAt, value: r => r.proposedAt, sortable: true, cell: r => <DateTimeText value={r.proposedAt}/> },
    // Purchase orders belong to the ERP; an approved export reference is never shown as an order.
    { key: 'order', header: x.s.orderState, value: r => r.state, cell: r => r.state === 'APPROVED_FOR_ERP_EXPORT' ? <Badge tone="warning" data-state="UNKNOWN">{x.t.unknown}</Badge> : x.s.notOrdered },
  ]
  return <><AboutNote><p>{x.c.erpBoundary}</p></AboutNote><PurchasingLink to="purchase-orders" go={go}/>
    <Read load={load} x={x}>{list => <Panel title={x.s.list}>
      <OperationGrid id="supplier-order-tracking" label={x.s.list} language={x.language} rows={list.items} vessels={list.vessels} columns={columns} rowLabel={r => `${r.partNumber} ${r.vesselCode}`}
        truncated={list.truncated} onOpen={r => go(target(r.vesselId))} onNew={null}/></Panel>}</Read></>
}
