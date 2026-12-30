import { useCallback, useMemo, useState } from 'react'
import { NewRecordVesselField } from './NewRecordVessel'
import { type GridColumn, type GridCommand } from '../components/patterns'
import { Button } from '../components/ui/button'
import { DateTimeInput } from '../components/DateTimeInput'
import { DateTimeText } from '../components/DateTimeText'
import type { Session } from './api'
import { EntityWorkspace } from './EntityWorkspace'
import { PersonRef } from './person-directory'
import { frame, supplyApi, supplyPath, type Choice, type Order, type Orders, type Rfq } from './purchasing-api'
import { endCommand, Picker, SupplyGrid, useLinkedChoice, useSupplyPage } from './purchasing-list'
import { Check, CommandNote, dayText, decimalText, editText, Facts, forbiddenText, FormActions, HistoryPanel, Link, PageTop, Price, Quantity, ReadGate, refusalText, Section, SelectField, StateBadge, StepPanel, Table, TextField, textOrNull, usePurchasingLanguage, useSupplyCommand, useSupplyList, word } from './purchasing-view'
import { CheckedForm } from './checked-form'
import { openField } from './form-rules'
import { AboutNote } from '../components/patterns/AboutNote'

// NP-12 purchase order: made from chosen quotations, in one currency. Approval needs an approved limit of the company for the role, vessel and currency, and
// another person than the ones who asked, chose and wrote. A receipt of catalog goods posts the stock movement.
const base = '/app/purchase-orders'
type Go = (href: string) => void
const around = (signal: AbortSignal) => supplyApi.orders(frame, signal)
const states = ['DRAFT', 'SUBMITTED', 'APPROVED', 'ISSUED', 'PARTIALLY_RECEIVED', 'RECEIVED', 'CLOSED', 'CANCELLED']

export function PurchaseOrderWorkspace() {
  const { c } = usePurchasingLanguage()
  return <EntityWorkspace base={base} title={c.t_orders} testId="purchase-orders" notFound={c.notFound}>{({ route, session, go, setDirty }) => route.view === 'list' ? <OrderList go={go}/> : route.view === 'new' ? <NewOrder session={session} go={go} setDirty={setDirty}/>
    : <OrderOne key={route.id} id={route.id} edit={route.edit} cancel={route.action === 'cancel'} session={session} go={go} setDirty={setDirty}/>}</EntityWorkspace>
}
function LimitsNote({ data, go }: { data: Orders; go: Go }) {
  const { c } = usePurchasingLanguage()
  return data.limitsApproved ? null : <span role="note" data-state="limits-not-configured">{c.noLimits} <Link href="/app/purchase-approval-limits" go={go}>{c.t_limits}</Link></span>
}
const onVessel = (r: Order) => r
function OrderList({ go }: { go: Go }) {
  const { language, c } = usePurchasingLanguage(), list = useSupplyPage(supplyApi.orders)
  const columns = useMemo<GridColumn<Order>[]>(() => [{ key: 'number', header: c.number, value: r => r.number, sortable: true }, { key: 'supplier', header: c.supplier, value: r => r.supplier.name, sortable: true },
    { key: 'total', header: c.total, value: r => r.total === null ? c.withheld : `${r.total} ${r.currency}`, align: 'end', cell: r => <Price value={r.total} currency={r.currency} language={language} c={c}/> }, { key: 'deliveryOn', header: c.deliveryOn, value: r => r.deliveryOn, cell: r => dayText(r.deliveryOn, language), sortable: true },
    { key: 'state', header: c.status, value: r => r.state, cell: r => <StateBadge c={c} code={r.state}/>, filter: { kind: 'select', options: states.map(value => ({ value, label: word(c, value) })) } },
    { key: 'savedAt', header: c.date, value: r => r.savedAt, sortable: true, cell: r => <DateTimeText value={r.savedAt}/> }], [c, language])
  return <><PageTop title={c.t_orders} intro={c.i_orders} note={list.data && !list.data.limitsApproved && <LimitsNote data={list.data} go={go}/>} c={c} go={go}/><ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data => {
    const writes = data.vessels.some(v => v.canWrite), commands: GridCommand<Order>[] = writes ? [{ key: 'edit', kind: 'edit', disabledReason: picked => picked[0]?.canEdit ? null : picked[0] && picked[0].state !== 'DRAFT' ? word(c, picked[0].state) : forbiddenText(language), run: picked => go(`${base}/${picked[0].id}/edit`) },
      endCommand(c, language, 'CANCEL', r => r.steps.find(s => s.action === 'CANCEL'), r => r.state, (r, query) => go(`${base}/${r.id}${query}`))] : []
    return <SupplyGrid id="purchase-orders" label={c.t_orders} source={list} vessels={data.vessels} vesselOf={onVessel} columns={columns} rowKey={r => r.id} rowLabel={r => `${r.number} ${r.supplier.name}`} onOpen={r => go(`${base}/${r.id}`)} onNew={writes ? v => go(`${base}/new?vessel=${v}`) : null} commands={commands}/>
  }}</ReadGate></>
}

// An order starts from the lines awarded to one supplier.
type NewProps = { session: Session | null; go: Go; setDirty: (dirty: boolean) => void }
function NewOrder(props: NewProps) {
  const { c, language } = usePurchasingLanguage(), [start] = useState(() => new URLSearchParams(window.location.search)), params = start.get('vessel') ? 'vesselId=' + start.get('vessel') : '', [chosen, setChosen] = useState<Choice | null>(null)
  useLinkedChoice('awards', start.get('rfq'), '', items => setChosen(items.find(x => x.supplierId === start.get('supplier')) ?? (items.length === 1 ? items[0] : null)))
  return <><PageTop title={c.t_orders} back={base} c={c} go={props.go}/><section className="vessel-registry__section purchasing-form">{/* QA-007: the vessel is the first field of a new order (before its source is picked). */}<NewRecordVesselField language={language}/><Picker id="po-source" label={c.quote} kind="awards" params={params} value={chosen} required onChange={setChosen}/>
    <p className="vessel-registry__hint">{c.i_orders} <Link href="/app/purchase-rfqs" go={props.go}>{c.t_rfqs}</Link></p></section>{chosen?.supplierId && <FromAward key={`${chosen.id}:${chosen.supplierId}`} id={chosen.id} supplier={chosen.supplierId} {...props}/>}</>
}
function FromAward({ id, supplier, ...props }: NewProps & { id: string; supplier: string }) {
  const { language } = usePurchasingLanguage(), one = useSupplyList(useCallback((signal: AbortSignal) => supplyApi.rfq(id, signal), [id]))
  return <ReadGate data={one.data} error={one.error} onRetry={one.retry} language={language}>{rfq => rfq.canOrder ? <OrderForm row={null} source={{ rfq, supplier }} reload={() => undefined} {...props}/> : <p role="alert">{forbiddenText(language)}</p>}</ReadGate>
}
function OrderOne({ id, edit, cancel, session, go, setDirty }: NewProps & { id: string; edit: boolean; cancel: boolean }) {
  const { language, c } = usePurchasingLanguage(), one = useSupplyList(useCallback((signal: AbortSignal) => supplyApi.order(id, signal), [id])), list = useSupplyList(around)
  return <ReadGate data={one.data} error={one.error} onRetry={one.retry} language={language}>{row => edit ? <><PageTop title={row.number} intro={row.supplier.name} back={`${base}/${row.id}`} c={c} go={go}/>
    <OrderForm key={row.version} row={row} source={null} session={session} go={go} reload={one.retry} setDirty={setDirty}/></> : <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data => <OrderRecord key={row.version} data={data} row={row} cancel={cancel} session={session} go={go} reload={() => { one.retry(); list.retry() }}/>}</ReadGate>}</ReadGate>
}
type DraftLine = { no: number; text: string; unit: string; price: string; on: boolean; quantity: string; md: boolean; sdoc: boolean }
const fromOrder = (row: Order): DraftLine[] => row.lines.map(l => ({ no: l.lineNo, text: l.description, unit: l.unit, price: l.unitPrice === null ? '—' : `${l.unitPrice} ${row.currency}`, on: true, quantity: l.quantity, md: l.requiresMaterialDeclaration, sdoc: l.requiresConformityDeclaration }))
const fromAwards = (rfq: Rfq, supplier: string): DraftLine[] => rfq.lines.filter(l => l.award?.supplierId === supplier).map(l => { const offer = l.offers.find(o => o.quotationId === l.award!.quotationId)
  return { no: l.lineNo, text: l.description, unit: l.unit, price: offer ? `${offer.price} ${offer.currency}` : '—', on: true, quantity: l.quantity, md: false, sdoc: false } })
function OrderForm({ row, source, session, go, reload, setDirty }: { row: Order | null; source: { rfq: Rfq; supplier: string } | null; session: Session | null; go: Go; reload: () => void; setDirty: (dirty: boolean) => void }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), [id] = useState(() => row?.id ?? crypto.randomUUID())
  const [lines, setLines] = useState<DraftLine[]>(() => row ? fromOrder(row) : fromAwards(source!.rfq, source!.supplier)), [place, setPlace] = useState(row?.deliveryPlace ?? ''), [on, setOn] = useState(row?.deliveryOn ?? ''), [terms, setTerms] = useState(row?.terms ?? '')
  if (row && !row.canEdit) return <p role="alert">{forbiddenText(language)}</p>
  const line = (no: number, change: Partial<DraftLine>) => { setLines(all => all.map(l => l.no === no ? { ...l, ...change } : l)); setDirty(true) }, chosen = lines.filter(l => l.on)
  // UXF-10: Save stays open; with no line taken it names the first line instead of sending.
  return <CheckedForm language={language} newRecord={false} extra={[chosen.length === 0 && lines[0] && openField(`po-on-${lines[0].no}`, `${lines[0].no}. ${lines[0].text}`, 'required', language)]} className="vessel-registry__section purchasing-form" onSubmit={e => { e.preventDefault(); void command.send('PUT', supplyPath(`purchasing/orders/${id}`, row?.vesselId ?? source!.rfq.vesselId), { expectedVersion: row?.version ?? 0, rfqId: row?.rfqId ?? source!.rfq.id, supplierId: row?.supplier.id ?? source!.supplier, deliveryPlace: textOrNull(place), deliveryOn: on || null, terms: textOrNull(terms),
    lines: chosen.map(l => ({ lineNo: l.no, quantity: l.quantity.trim(), requiresMaterialDeclaration: l.md, requiresConformityDeclaration: l.sdoc })) }, () => { setDirty(false); reload(); go(`${base}/${id}`) }) }}>
    <CommandNote command={command} c={c} language={language}/>
    {lines.map((l, i) => <fieldset key={l.no} className="purchasing-form__line"><legend>{l.no}. {l.text}</legend><Check id={`po-on-${l.no}`} label={`${c.unitPrice}: ${l.price} / ${l.unit}`} checked={l.on} onChange={v => line(l.no, { on: v })}/>
      {l.on && <><TextField id={`po-qty-${l.no}`} label={`${c.quantity} (${l.unit})`} value={l.quantity} max={24} decimal required hint={i === 0 ? c.decimalHint : undefined} onChange={quantity => line(l.no, { quantity })}/>
        <Check label={c.materialDeclaration} checked={l.md} onChange={md => line(l.no, { md })}/><Check label={c.conformityDeclaration} checked={l.sdoc} onChange={sdoc => line(l.no, { sdoc })}/></>}</fieldset>)}
    <div className="purchasing-form__row"><TextField id="po-place" label={c.deliveryPlace} value={place} onChange={v => { setPlace(v); setDirty(true) }}/><TextField id="po-on" label={c.deliveryOn} type="date" value={on} onChange={v => { setOn(v); setDirty(true) }}/></div>
    <TextField id="po-terms" label={c.terms} value={terms} max={2000} multiline onChange={v => { setTerms(v); setDirty(true) }}/>
    <FormActions c={c} language={language} busy={command.busy} onCancel={() => { setDirty(false); go(row ? `${base}/${row.id}` : base) }}/></CheckedForm>
}

function OrderRecord({ data, row, cancel, session, go, reload }: { data: Orders; row: Order; cancel: boolean; session: Session | null; go: Go; reload: () => void }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), quantity = (value: string, unit: string) => <Quantity value={value} unit={unit} language={language} c={c}/>, money = (value: string | null) => <Price value={value} currency={row.currency} language={language} c={c}/>
  return <><PageTop title={`${row.number} · ${row.supplier.name}`} badge={<StateBadge c={c} code={row.state}/>} intro={`${row.vesselCode} · ${row.vesselName}`} back={base} c={c} go={go} actions={row.canEdit ? <Button variant="outline" onClick={() => go(`${base}/${row.id}/edit`)}>{editText(language)}</Button> : undefined}/>
    <CommandNote command={command} c={c} language={language}/>{['DRAFT', 'SUBMITTED'].includes(row.state) && !data.limitsApproved && <p><LimitsNote data={data} go={go}/></p>}{row.pricesWithheld && <p role="note" data-state="WITHHELD">{c.withheldNote}</p>}
    {row.lines.some(l => l.excess !== '0') && <p role="note" data-state="EXCESS">{c.excessNote}</p>}
    <Section id="po-details" title={c.details}><Facts rows={[[c.total, money(row.total)], [c.orderRevision, String(row.orderRevision)], [c.quote, <Link key="r" href={`/app/purchase-rfqs/${row.rfqId}`} go={go}>{row.rfqNumber}</Link>], [c.requisition, <Link key="q" href={`/app/purchase-requisitions/${row.requisitionId}`} go={go}>{row.requisitionNumber}</Link>],
      [c.APPROVED, row.approvedBy && <span key="a"><PersonRef id={row.approvedBy}/> · <DateTimeText value={row.approvedAt}/></span>], [c.deliveryPlace, row.deliveryPlace], [c.deliveryOn, dayText(row.deliveryOn, language)], [c.terms, row.terms]]}/></Section>
    <Section id="po-lines" title={c.lines}><Table label={c.lines} head={[c.line, c.quantity, c.unitPrice, c.total, c.accepted, c.damaged, c.excess, c.outstanding]}>{row.lines.map(l => <tr key={l.lineNo}><td>{l.lineNo}. {l.description}<small>{l.quotationReference}</small>{l.requiresMaterialDeclaration && <small>{c.materialDeclaration}</small>}{l.requiresConformityDeclaration && <small>{c.conformityDeclaration}</small>}</td>
      <td>{quantity(l.quantity, l.unit)}</td><td>{money(l.unitPrice)}</td><td>{money(l.total)}</td><td>{quantity(l.accepted, l.unit)}</td><td>{quantity(l.damaged, l.unit)}</td><td>{quantity(l.excess, l.unit)}</td><td>{quantity(l.outstanding, l.unit)}</td></tr>)}</Table></Section>
    {row.sum && <OrderSum sum={row.sum} go={go}/>}{row.related && <RelatedOrders related={row.related} go={go}/>}
    <StepPanel c={c} language={language} steps={row.steps} busy={command.busy} focus={cancel} onStep={(action, reason) => void command.send('POST', supplyPath(`purchasing/orders/${row.id}/steps`, row.vesselId), { expectedVersion: row.version, action, reason }, reload)}/>
    {row.receiveRefusal === null ? row.lines.some(l => l.takeOver !== '0') ? <TakeOverForm row={row} session={session} reload={reload}/> : <ReceiptForm data={data} row={row} session={session} reload={reload}/> : row.receiveRefusal === 'separation_of_duties' && <p role="note" data-state="receive-refused">{c.recordReceipt}: {refusalText(row.receiveRefusal, language)}</p>}
    {row.receipts.length > 0 && <Section id="po-receipts" title={c.receipts}><Table label={c.receipts} head={[c.receivedAt, c.deliveryNote, c.line, c.received, c.damaged, c.accepted, c.excess, c.difference]}>{row.receipts.flatMap(r => r.lines.map(l => { const unit = row.lines.find(x => x.lineNo === l.lineNo)?.unit ?? ''
      return <tr key={`${r.id}:${l.lineNo}`}><td><DateTimeText value={r.receivedAt}/></td><td>{r.deliveryNote ?? '—'}</td><td>{l.lineNo}</td><td>{quantity(l.received, unit)}</td><td>{quantity(l.damaged, unit)}</td>
        <td>{quantity(l.accepted, unit)}{l.stocked && r.location && <small>{r.location}</small>}</td><td>{quantity(l.excess, unit)}</td><td>{l.received === '0' ? c.takenOver : l.reasonCode ? word(c, l.reasonCode) : '—'}{l.note && <small>{l.note}</small>}</td></tr> }))}</Table></Section>}
    <HistoryPanel c={c} history={row.history}/></>
}
// What the approver decides on: everything that was ordered for the same requisition, not only this order.
function OrderSum({ sum, go }: { sum: NonNullable<Order['sum']>; go: Go }) {
  const { language, c } = usePurchasingLanguage()
  return <Section id="po-sum" title={c.sumTitle}><AboutNote><p>{c.sumNote}</p></AboutNote><Table label={c.sumTitle} head={[c.number, c.status, c.total, sum.currency]}>{sum.orders.map(o => <tr key={o.id}><td><Link href={`${base}/${o.id}`} go={go}>{o.number}</Link></td><td><StateBadge c={c} code={o.state}/></td>
      <td><Price value={o.total} currency={o.currency} language={language} c={c}/></td><td>{o.converted === null ? <span data-state="NO_RATE">{c.NO_RATE}</span> : <Price value={o.converted} currency={sum.currency} language={language} c={c}/>}</td></tr>)}
    <tr><td colSpan={3}><strong>{c.sumTitle}</strong></td><td>{sum.amount === null ? <strong data-state="UNKNOWN">{c.sumUnknown}</strong> : <strong><Price value={sum.amount} currency={sum.currency} language={language} c={c}/></strong>}</td></tr></Table></Section>
}
// Information only: another requisition may ask for the same thing again. Nothing here stops an approval.
function RelatedOrders({ related, go }: { related: NonNullable<Order['related']>; go: Go }) {
  const { language, c } = usePurchasingLanguage()
  return <Section id="po-related" title={c.relatedTitle}><p className="vessel-registry__hint">{c.relatedNote.replace('{{days}}', String(related.days))}</p>{related.total === 0 ? <p>{c.none}</p> : <>
    <Table label={c.relatedTitle} head={[c.number, c.status, c.supplier, c.item, c.total, c.date]}>{related.items.map(o => <tr key={o.id}><td><Link href={`${base}/${o.id}`} go={go}>{o.number}</Link></td><td><StateBadge c={c} code={o.state}/></td><td>{o.supplier}{o.sameSupplier && <small>{c.sameSupplier}</small>}</td>
      <td>{o.sameItems.length > 0 ? <>{o.sameItems.join(', ')}<small>{c.sameItem}</small></> : '—'}</td><td><Price value={o.total} currency={o.currency} language={language} c={c}/></td><td><DateTimeText value={o.savedAt}/></td></tr>)}</Table>
    {related.total > related.items.length && <p role="note">{c.rangeOf.replace('{{from}}', '1').replace('{{to}}', String(related.items.length)).replace('{{count}}', String(related.total))}</p>}</>}</Section>
}
// The goods are already here: one confirmed step moves them from the excess into the order. A second receipt would count them twice.
function TakeOverForm({ row, session, reload }: { row: Order; session: Session | null; reload: () => void }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), [place, setPlace] = useState<Choice | null>(null), taken = row.lines.filter(l => l.takeOver !== '0'), stocked = taken.some(l => l.itemId !== null)
  return <CheckedForm language={language} className="vessel-registry__section purchasing-form" aria-labelledby="ge-title" onSubmit={e => { e.preventDefault(); void command.send('POST', supplyPath(`purchasing/orders/${row.id}/excess`, row.vesselId), { expectedVersion: row.version, locationId: place?.id ?? null }, reload) }}>
    <h2 id="ge-title">{c.takeOverTitle}</h2><CommandNote command={command} c={c} language={language}/><p>{c.takeOverNote}</p>
    <ul>{taken.map(l => <li key={l.lineNo}>{l.lineNo}. {l.description}: <Quantity value={l.takeOver} unit={l.unit} language={language} c={c}/></li>)}</ul>
    {stocked && <Picker id="ge-place" label={c.location} kind="locations" params={`vesselId=${row.vesselId}&shore=true`} value={place} required single onChange={setPlace}/>}
    <FormActions c={c} language={language} busy={command.busy} label={c.takeOverExcess}/></CheckedForm>
}
type ReceivedDraft = { received: string; damaged: string; reason: string; note: string }
function ReceiptForm({ data, row, session, reload }: { data: Orders; row: Order; session: Session | null; reload: () => void }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), [place, setPlace] = useState<Choice | null>(null), [note, setNote] = useState(''), [at, setAt] = useState(() => new Date(Math.floor(Date.now() / 60000) * 60000).toISOString())
  const [lines, setLines] = useState<Record<number, ReceivedDraft>>({}), of = (no: number) => lines[no] ?? { received: '', damaged: '', reason: '', note: '' }, set = (no: number, change: Partial<ReceivedDraft>) => setLines(all => ({ ...all, [no]: { ...of(no), ...change } })), filled = row.lines.filter(l => of(l.lineNo).received.trim())
  // UXF-10: Save stays open; with no received quantity it names the first line instead of sending.
  return <CheckedForm language={language} extra={[filled.length === 0 && row.lines[0] && openField(`gr-in-${row.lines[0].lineNo}`, `${row.lines[0].lineNo}. ${row.lines[0].description}`, 'required', language)]} className="vessel-registry__section purchasing-form" aria-labelledby="gr-title" onSubmit={e => { e.preventDefault(); void command.send('POST', supplyPath(`purchasing/orders/${row.id}/receipts`, row.vesselId), { expectedVersion: row.version, locationId: place?.id ?? null, deliveryNote: textOrNull(note), receivedAt: at,
    lines: filled.map(l => { const x = of(l.lineNo); return { lineNo: l.lineNo, received: x.received.trim(), damaged: textOrNull(x.damaged), reasonCode: x.reason || null, note: textOrNull(x.note) } }) }, reload) }}>
    <h2 id="gr-title">{c.recordReceipt}</h2><CommandNote command={command} c={c} language={language}/>
    <div className="purchasing-form__row"><Picker id="gr-place" label={c.location} kind="locations" params={`vesselId=${row.vesselId}&shore=true`} value={place} single onChange={setPlace}/><TextField id="gr-note" label={c.deliveryNote} value={note} max={100} onChange={setNote}/>
      <div className="form-field"><label htmlFor="gr-at">{c.receivedAt}</label><DateTimeInput id="gr-at" value={at} required onChange={setAt}/></div></div>
    <p className="vessel-registry__hint">{c.toleranceNote.replace('{{percent}}', decimalText(data.receiptTolerancePercent, language) ?? '0')}</p>
    {row.lines.map((l, i) => { const x = of(l.lineNo); return <fieldset key={l.lineNo} className="purchasing-form__line"><legend>{l.lineNo}. {l.description} · {c.outstanding}: {l.outstanding} {l.unit}</legend><div className="purchasing-form__row">
      <TextField id={`gr-in-${l.lineNo}`} label={`${c.received} (${l.unit})`} value={x.received} max={24} decimal hint={i === 0 ? c.decimalHint : undefined} onChange={received => set(l.lineNo, { received })}/><TextField id={`gr-bad-${l.lineNo}`} label={`${c.damaged} (${l.unit})`} value={x.damaged} max={24} decimal onChange={damaged => set(l.lineNo, { damaged })}/>
      <SelectField id={`gr-why-${l.lineNo}`} label={c.difference} value={x.reason} empty={c.none} options={data.discrepancyReasons.map(r => [r, word(c, r)])} onChange={reason => set(l.lineNo, { reason })}/><TextField id={`gr-text-${l.lineNo}`} label={c.remarks} value={x.note} max={500} onChange={v => set(l.lineNo, { note: v })}/></div></fieldset> })}
    <FormActions c={c} language={language} busy={command.busy}/></CheckedForm>
}
