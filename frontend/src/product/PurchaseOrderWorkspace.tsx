import { useCallback, useMemo, useState } from 'react'
import { type GridColumn, type GridCommand } from '../components/patterns'
import { Button } from '../components/ui/button'
import { DateTimeInput } from '../components/DateTimeInput'
import { DateTimeText } from '../components/DateTimeText'
import type { Session } from './api'
import { EntityWorkspace } from './EntityWorkspace'
import { OperationGrid, type OperationRow } from './OperationGrid'
import { PersonRef } from './person-directory'
import { supplyApi, supplyPath, type Order, type Orders, type Rfq } from './purchasing-api'
import { Amount, Check, CommandNote, dayText, editText, Facts, failureText, forbiddenText, FormActions, HistoryPanel, Link, PageTop, Quantity, ReadGate, Section, SelectField, StateBadge, StepPanel, Table, TextField, textOrNull, usePurchasingLanguage, useSupplyCommand, useSupplyList, word } from './purchasing-view'

// NP-12 purchase order: made from chosen quotations, in one currency. Approval needs an approved limit of the company for the role, vessel and currency, and
// another person than the ones who asked, chose and wrote. A receipt of catalog goods posts the stock movement.
const base = '/app/purchase-orders'
type Go = (href: string) => void
type Row = OperationRow & { row: Order }
const states = ['DRAFT', 'SUBMITTED', 'APPROVED', 'ISSUED', 'PARTIALLY_RECEIVED', 'RECEIVED', 'CLOSED', 'CANCELLED']

export function PurchaseOrderWorkspace() {
  const { language, c } = usePurchasingLanguage(), list = useSupplyList(supplyApi.orders)
  return <EntityWorkspace base={base} title={c.t_orders} testId="purchase-orders" notFound={c.notFound}>{({ route, session, go, setDirty }) => <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data =>
    route.view === 'list' ? <OrderList data={data} go={go} retry={list.retry} loading={list.loading} error={list.error ? failureText(list.error, language) : null}/>
    : route.view === 'new' ? <NewOrder session={session} go={go} reload={list.retry} setDirty={setDirty}/>
    : <OrderOne key={route.id} id={route.id} edit={route.edit} data={data} session={session} go={go} reload={list.retry} setDirty={setDirty}/>}</ReadGate>}</EntityWorkspace>
}
function LimitsNote({ data, go }: { data: Orders; go: Go }) {
  const { c } = usePurchasingLanguage()
  return data.limitsApproved ? null : <p role="note" data-state="limits-not-configured">{c.noLimits} <Link href="/app/purchase-approval-limits" go={go}>{c.t_limits}</Link></p>
}
function OrderList({ data, go, retry, loading, error }: { data: Orders; go: Go; retry: () => void; loading: boolean; error: string | null }) {
  const { language, c } = usePurchasingLanguage()
  const rows = useMemo<Row[]>(() => data.items.map(r => ({ id: r.id, vesselId: r.vesselId, vesselCode: r.vesselCode, vesselName: r.vesselName, row: r })), [data])
  const columns = useMemo<GridColumn<Row>[]>(() => [{ key: 'number', header: c.number, value: r => r.row.number, sortable: true }, { key: 'supplier', header: c.supplier, value: r => r.row.supplier.name, sortable: true },
    { key: 'total', header: c.total, value: r => `${r.row.total} ${r.row.currency}`, align: 'end', cell: r => <Amount value={r.row.total} currency={r.row.currency} language={language}/> }, { key: 'deliveryOn', header: c.deliveryOn, value: r => r.row.deliveryOn, cell: r => dayText(r.row.deliveryOn, language), sortable: true },
    { key: 'state', header: c.status, value: r => r.row.state, cell: r => <StateBadge c={c} code={r.row.state}/>, filter: { kind: 'select', options: states.map(value => ({ value, label: word(c, value) })) } },
    { key: 'savedAt', header: c.date, value: r => r.row.savedAt, sortable: true, cell: r => <DateTimeText value={r.row.savedAt}/> }], [c, language])
  const writes = data.vessels.some(v => v.canWrite), extra: GridCommand<Row>[] = writes ? [{ key: 'edit', kind: 'edit', disabledReason: picked => picked[0]?.row.canEdit ? null : picked[0] && picked[0].row.state !== 'DRAFT' ? word(c, picked[0].row.state) : forbiddenText(language), run: picked => go(`${base}/${picked[0].id}/edit`) }] : []
  return <><PageTop title={c.t_orders} intro={c.i_orders} c={c} go={go}/><LimitsNote data={data} go={go}/>
    <OperationGrid id="purchase-orders" label={c.t_orders} language={language} rows={rows} vessels={data.vessels} columns={columns} rowLabel={r => `${r.row.number} ${r.row.supplier.name}`} truncated={data.more}
      onOpen={r => go(`${base}/${r.id}`)} onNew={writes ? v => go(`${base}/new?vessel=${v}`) : null} extraCommands={extra} loading={loading} error={error} onRetry={retry}/></>
}

// An order starts from the lines awarded to one supplier.
function NewOrder({ session, go, reload, setDirty }: { session: Session | null; go: Go; reload: () => void; setDirty: (dirty: boolean) => void }) {
  const { language, c } = usePurchasingLanguage(), list = useSupplyList(supplyApi.rfqs), [start] = useState(() => new URLSearchParams(window.location.search)), [chosen, setChosen] = useState(() => start.get('rfq') && start.get('supplier') ? `${start.get('rfq')}:${start.get('supplier')}` : '')
  return <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{page => {
    const choices = page.items.filter(r => r.canOrder && (!start.get('vessel') || r.vesselId === start.get('vessel'))).flatMap(rfq => rfq.suppliers.filter(s => rfq.lines.some(l => l.award?.supplierId === s.id)).map(supplier => ({ key: `${rfq.id}:${supplier.id}`, rfq, supplier }))), pick = choices.find(x => x.key === chosen)
    return <><PageTop title={c.t_orders} back={base} c={c} go={go}/>{choices.length === 0 ? <p role="note">{c.i_orders} <Link href="/app/purchase-rfqs" go={go}>{c.t_rfqs}</Link></p>
      : <section className="vessel-registry__section purchasing-form"><SelectField id="po-source" label={c.quote} value={chosen} empty={c.choose} required options={choices.map(x => [x.key, `${x.rfq.number} · ${x.rfq.vesselCode} · ${x.supplier.name}`])} onChange={setChosen}/></section>}
      {pick && <OrderForm key={pick.key} row={null} source={{ rfq: pick.rfq, supplier: pick.supplier.id }} session={session} go={go} reload={reload} setDirty={setDirty}/>}</>
  }}</ReadGate>
}
function OrderOne({ id, edit, data, session, go, reload, setDirty }: { id: string; edit: boolean; data: Orders; session: Session | null; go: Go; reload: () => void; setDirty: (dirty: boolean) => void }) {
  const { language, c } = usePurchasingLanguage(), one = useSupplyList(useCallback((signal: AbortSignal) => supplyApi.order(id, signal), [id])), again = () => { one.retry(); reload() }
  return <ReadGate data={one.data} error={one.error} onRetry={one.retry} language={language}>{row => !edit ? <OrderRecord key={row.version} data={data} row={row} session={session} go={go} reload={again}/> : <><PageTop title={row.number} intro={row.supplier.name} back={`${base}/${row.id}`} c={c} go={go}/>
    <OrderForm key={row.version} row={row} source={null} session={session} go={go} reload={again} setDirty={setDirty}/></>}</ReadGate>
}
type DraftLine = { no: number; text: string; unit: string; price: string; on: boolean; quantity: string; md: boolean; sdoc: boolean }
const fromOrder = (row: Order): DraftLine[] => row.lines.map(l => ({ no: l.lineNo, text: l.description, unit: l.unit, price: `${l.unitPrice} ${row.currency}`, on: true, quantity: l.quantity, md: l.requiresMaterialDeclaration, sdoc: l.requiresConformityDeclaration }))
const fromAwards = (rfq: Rfq, supplier: string): DraftLine[] => rfq.lines.filter(l => l.award?.supplierId === supplier).map(l => { const offer = l.offers.find(o => o.quotationId === l.award!.quotationId)
  return { no: l.lineNo, text: l.description, unit: l.unit, price: offer ? `${offer.price} ${offer.currency}` : '—', on: true, quantity: l.quantity, md: false, sdoc: false } })
function OrderForm({ row, source, session, go, reload, setDirty }: { row: Order | null; source: { rfq: Rfq; supplier: string } | null; session: Session | null; go: Go; reload: () => void; setDirty: (dirty: boolean) => void }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), [id] = useState(() => row?.id ?? crypto.randomUUID())
  const [lines, setLines] = useState<DraftLine[]>(() => row ? fromOrder(row) : fromAwards(source!.rfq, source!.supplier)), [place, setPlace] = useState(row?.deliveryPlace ?? ''), [on, setOn] = useState(row?.deliveryOn ?? ''), [terms, setTerms] = useState(row?.terms ?? '')
  if (row && !row.canEdit) return <p role="alert">{forbiddenText(language)}</p>
  const line = (no: number, change: Partial<DraftLine>) => { setLines(all => all.map(l => l.no === no ? { ...l, ...change } : l)); setDirty(true) }, chosen = lines.filter(l => l.on)
  return <form className="vessel-registry__section purchasing-form" onSubmit={e => { e.preventDefault(); void command.send('PUT', supplyPath(`purchasing/orders/${id}`, row?.vesselId ?? source!.rfq.vesselId), { expectedVersion: row?.version ?? 0, rfqId: row?.rfqId ?? source!.rfq.id, supplierId: row?.supplier.id ?? source!.supplier, deliveryPlace: textOrNull(place), deliveryOn: on || null, terms: textOrNull(terms),
    lines: chosen.map(l => ({ lineNo: l.no, quantity: l.quantity.trim(), requiresMaterialDeclaration: l.md, requiresConformityDeclaration: l.sdoc })) }, () => { setDirty(false); reload(); go(`${base}/${id}`) }) }}>
    <CommandNote command={command} c={c} language={language}/>
    {lines.map((l, i) => <fieldset key={l.no} className="purchasing-form__line"><legend>{l.no}. {l.text}</legend><Check label={`${c.unitPrice}: ${l.price} / ${l.unit}`} checked={l.on} onChange={v => line(l.no, { on: v })}/>
      {l.on && <><TextField id={`po-qty-${l.no}`} label={`${c.quantity} (${l.unit})`} value={l.quantity} max={24} decimal required hint={i === 0 ? c.decimalHint : undefined} onChange={quantity => line(l.no, { quantity })}/>
        <Check label={c.materialDeclaration} checked={l.md} onChange={md => line(l.no, { md })}/><Check label={c.conformityDeclaration} checked={l.sdoc} onChange={sdoc => line(l.no, { sdoc })}/></>}</fieldset>)}
    <div className="purchasing-form__row"><TextField id="po-place" label={c.deliveryPlace} value={place} onChange={v => { setPlace(v); setDirty(true) }}/><TextField id="po-on" label={c.deliveryOn} type="date" value={on} onChange={v => { setOn(v); setDirty(true) }}/></div>
    <TextField id="po-terms" label={c.terms} value={terms} max={2000} multiline onChange={v => { setTerms(v); setDirty(true) }}/>
    <FormActions c={c} language={language} busy={command.busy || chosen.length === 0} onCancel={() => { setDirty(false); go(row ? `${base}/${row.id}` : base) }}/></form>
}

function OrderRecord({ data, row, session, go, reload }: { data: Orders; row: Order; session: Session | null; go: Go; reload: () => void }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), quantity = (value: string, unit: string) => <Quantity value={value} unit={unit} language={language} c={c}/>, money = (value: string) => <Amount value={value} currency={row.currency} language={language}/>
  return <><PageTop title={`${row.number} · ${row.supplier.name}`} badge={<StateBadge c={c} code={row.state}/>} intro={`${row.vesselCode} · ${row.vesselName}`} back={base} c={c} go={go} actions={row.canEdit ? <Button variant="outline" onClick={() => go(`${base}/${row.id}/edit`)}>{editText(language)}</Button> : undefined}/>
    <CommandNote command={command} c={c} language={language}/>{['DRAFT', 'SUBMITTED'].includes(row.state) && <LimitsNote data={data} go={go}/>}
    <Section id="po-details" title={c.details}><Facts rows={[[c.total, money(row.total)], [c.orderRevision, String(row.orderRevision)], [c.quote, <Link key="r" href={`/app/purchase-rfqs/${row.rfqId}`} go={go}>{row.rfqNumber}</Link>], [c.requisition, <Link key="q" href={`/app/purchase-requisitions/${row.requisitionId}`} go={go}>{row.requisitionNumber}</Link>],
      [c.APPROVED, row.approvedBy && <span key="a"><PersonRef id={row.approvedBy}/> · <DateTimeText value={row.approvedAt}/></span>], [c.deliveryPlace, row.deliveryPlace], [c.deliveryOn, dayText(row.deliveryOn, language)], [c.terms, row.terms]]}/></Section>
    <Section id="po-lines" title={c.lines}><Table label={c.lines} head={[c.line, c.quantity, c.unitPrice, c.total, c.accepted, c.damaged, c.outstanding]}>{row.lines.map(l => <tr key={l.lineNo}><td>{l.lineNo}. {l.description}<small>{l.quotationReference}</small>{l.requiresMaterialDeclaration && <small>{c.materialDeclaration}</small>}{l.requiresConformityDeclaration && <small>{c.conformityDeclaration}</small>}</td>
      <td>{quantity(l.quantity, l.unit)}</td><td>{money(l.unitPrice)}</td><td>{money(l.total)}</td><td>{quantity(l.accepted, l.unit)}</td><td>{quantity(l.damaged, l.unit)}</td><td>{quantity(l.outstanding, l.unit)}</td></tr>)}</Table></Section>
    <StepPanel c={c} language={language} steps={row.steps} busy={command.busy} onStep={(action, reason) => void command.send('POST', supplyPath(`purchasing/orders/${row.id}/steps`, row.vesselId), { expectedVersion: row.version, action, reason }, reload)}/>
    {row.canReceive && <ReceiptForm data={data} row={row} session={session} reload={reload}/>}
    {row.receipts.length > 0 && <Section id="po-receipts" title={c.receipts}><Table label={c.receipts} head={[c.receivedAt, c.deliveryNote, c.line, c.received, c.damaged, c.accepted, c.difference]}>{row.receipts.flatMap(r => r.lines.map(l => { const unit = row.lines.find(x => x.lineNo === l.lineNo)?.unit ?? ''
      return <tr key={`${r.id}:${l.lineNo}`}><td><DateTimeText value={r.receivedAt}/></td><td>{r.deliveryNote ?? '—'}</td><td>{l.lineNo}</td><td>{quantity(l.received, unit)}</td><td>{quantity(l.damaged, unit)}</td>
        <td>{quantity(l.accepted, unit)}{l.stocked && r.locationId && <small>{data.locations.find(x => x.id === r.locationId)?.name ?? c.t_ledger}</small>}</td><td>{l.reasonCode ? word(c, l.reasonCode) : '—'}{l.note && <small>{l.note}</small>}</td></tr> }))}</Table></Section>}
    <HistoryPanel c={c} history={row.history}/></>
}
type ReceivedDraft = { received: string; damaged: string; reason: string; note: string }
function ReceiptForm({ data, row, session, reload }: { data: Orders; row: Order; session: Session | null; reload: () => void }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), places = data.locations.filter(l => l.vesselId === null || l.vesselId === row.vesselId), [place, setPlace] = useState(places.length === 1 ? places[0].id : ''), [note, setNote] = useState(''), [at, setAt] = useState(() => new Date(Math.floor(Date.now() / 60000) * 60000).toISOString())
  const [lines, setLines] = useState<Record<number, ReceivedDraft>>({}), of = (no: number) => lines[no] ?? { received: '', damaged: '', reason: '', note: '' }, set = (no: number, change: Partial<ReceivedDraft>) => setLines(all => ({ ...all, [no]: { ...of(no), ...change } })), filled = row.lines.filter(l => of(l.lineNo).received.trim())
  return <form className="vessel-registry__section purchasing-form" aria-labelledby="gr-title" onSubmit={e => { e.preventDefault(); void command.send('POST', supplyPath(`purchasing/orders/${row.id}/receipts`, row.vesselId), { expectedVersion: row.version, locationId: place || null, deliveryNote: textOrNull(note), receivedAt: at,
    lines: filled.map(l => { const x = of(l.lineNo); return { lineNo: l.lineNo, received: x.received.trim(), damaged: textOrNull(x.damaged), reasonCode: x.reason || null, note: textOrNull(x.note) } }) }, reload) }}>
    <h2 id="gr-title">{c.recordReceipt}</h2><CommandNote command={command} c={c} language={language}/>
    <div className="purchasing-form__row"><SelectField id="gr-place" label={c.location} value={place} empty={c.choose} options={places.map(l => [l.id, `${l.vesselCode ?? c.shore} · ${l.code} · ${l.name}`])} onChange={setPlace}/><TextField id="gr-note" label={c.deliveryNote} value={note} max={120} onChange={setNote}/>
      <div className="form-field"><label htmlFor="gr-at">{c.receivedAt}</label><DateTimeInput id="gr-at" value={at} required onChange={setAt}/></div></div>
    {row.lines.map((l, i) => { const x = of(l.lineNo); return <fieldset key={l.lineNo} className="purchasing-form__line"><legend>{l.lineNo}. {l.description} · {c.outstanding}: {l.outstanding} {l.unit}</legend><div className="purchasing-form__row">
      <TextField id={`gr-in-${l.lineNo}`} label={`${c.received} (${l.unit})`} value={x.received} max={24} decimal hint={i === 0 ? c.decimalHint : undefined} onChange={received => set(l.lineNo, { received })}/><TextField id={`gr-bad-${l.lineNo}`} label={`${c.damaged} (${l.unit})`} value={x.damaged} max={24} decimal onChange={damaged => set(l.lineNo, { damaged })}/>
      <SelectField id={`gr-why-${l.lineNo}`} label={c.difference} value={x.reason} empty={c.none} options={data.discrepancyReasons.map(r => [r, word(c, r)])} onChange={reason => set(l.lineNo, { reason })}/><TextField id={`gr-text-${l.lineNo}`} label={c.remarks} value={x.note} max={500} onChange={v => set(l.lineNo, { note: v })}/></div></fieldset> })}
    <FormActions c={c} language={language} busy={command.busy || filled.length === 0}/></form>
}
