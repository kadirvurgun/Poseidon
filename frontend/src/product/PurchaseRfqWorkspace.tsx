import { useCallback, useMemo, useState } from 'react'
import { type GridColumn, type GridCommand } from '../components/patterns'
import { Button } from '../components/ui/button'
import { DateTimeText } from '../components/DateTimeText'
import type { Session } from './api'
import { EntityWorkspace } from './EntityWorkspace'
import { OperationGrid, type OperationRow } from './OperationGrid'
import { supplyApi, supplyPath, type Offer, type Requisition, type Rfq, type Rfqs } from './purchasing-api'
import { Amount, Check, CommandNote, currencyOptions, dayText, editText, Facts, failureText, forbiddenText, FormActions, HistoryPanel, Link, PageTop, Quantity, ReadGate, Section, SelectField, StateBadge, StepPanel, Table, TextField, textOrNull, usePurchasingLanguage, useSupplyCommand, useSupplyList, word } from './purchasing-view'

// NP-12 request for quotation: the buyer records what each supplier answered and chooses line by line. A price is shown in the currency the supplier wrote;
// it is compared only in one currency or with an exchange rate somebody recorded. The page marks the lowest comparable price and chooses nothing itself.
const base = '/app/purchase-rfqs'
type Go = (href: string) => void
type Row = OperationRow & { row: Rfq }
type RecordProps = { data: Rfqs; row: Rfq; session: Session | null; go: Go; reload: () => void }
const today = () => new Date().toISOString().slice(0, 10)

export function PurchaseRfqWorkspace() {
  const { language, c } = usePurchasingLanguage(), list = useSupplyList(supplyApi.rfqs)
  return <EntityWorkspace base={base} title={c.t_rfqs} testId="purchase-rfqs" notFound={c.notFound}>{({ route, session, go, setDirty }) => <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data =>
    route.view === 'list' ? <RfqList data={data} go={go} retry={list.retry} loading={list.loading} error={list.error ? failureText(list.error, language) : null}/>
    : route.view === 'new' ? <NewRfq data={data} session={session} go={go} reload={list.retry} setDirty={setDirty}/>
    : <RfqOne key={route.id} id={route.id} edit={route.edit} data={data} session={session} go={go} reload={list.retry} setDirty={setDirty}/>}</ReadGate>}</EntityWorkspace>
}
function RfqList({ data, go, retry, loading, error }: { data: Rfqs; go: Go; retry: () => void; loading: boolean; error: string | null }) {
  const { language, c } = usePurchasingLanguage()
  const rows = useMemo<Row[]>(() => data.items.map(r => ({ id: r.id, vesselId: r.vesselId, vesselCode: r.vesselCode, vesselName: r.vesselName, row: r })), [data])
  const columns = useMemo<GridColumn<Row>[]>(() => [{ key: 'number', header: c.number, value: r => r.row.number, sortable: true }, { key: 'requisition', header: c.requisition, value: r => r.row.requisitionNumber, sortable: true },
    { key: 'suppliers', header: c.suppliers, value: r => r.row.suppliers.map(s => s.code).join(', ') || null, cell: r => r.row.suppliers.map(s => s.code).join(', ') || '—' }, { key: 'quotes', header: c.quotes, value: r => r.row.quotations.filter(q => q.current).length, align: 'end' },
    { key: 'dueOn', header: c.answerBy, value: r => r.row.dueOn, cell: r => dayText(r.row.dueOn, language), sortable: true },
    { key: 'state', header: c.status, value: r => r.row.state, cell: r => <StateBadge c={c} code={r.row.state}/>, filter: { kind: 'select', options: ['DRAFT', 'SENT', 'AWARDED', 'CANCELLED'].map(value => ({ value, label: word(c, value) })) } },
    { key: 'savedAt', header: c.date, value: r => r.row.savedAt, sortable: true, cell: r => <DateTimeText value={r.row.savedAt}/> }], [c, language])
  const writes = data.vessels.some(v => v.canWrite), extra: GridCommand<Row>[] = writes ? [{ key: 'edit', kind: 'edit', disabledReason: picked => picked[0]?.row.canEdit ? null : picked[0] && ['AWARDED', 'CANCELLED'].includes(picked[0].row.state) ? word(c, picked[0].row.state) : forbiddenText(language), run: picked => go(`${base}/${picked[0].id}/edit`) }] : []
  return <><PageTop title={c.t_rfqs} intro={c.i_rfqs} c={c} go={go}/>
    <OperationGrid id="purchase-rfqs" label={c.t_rfqs} language={language} rows={rows} vessels={data.vessels} columns={columns} rowLabel={r => `${r.row.number} ${r.row.vesselCode}`} truncated={data.more}
      onOpen={r => go(`${base}/${r.id}`)} onNew={writes ? v => go(`${base}/new?vessel=${v}`) : null} extraCommands={extra} loading={loading} error={error} onRetry={retry}/></>
}

// A request for quotation always belongs to one approved requisition.
function NewRfq(props: { data: Rfqs; session: Session | null; go: Go; reload: () => void; setDirty: (dirty: boolean) => void }) {
  const { language, c } = usePurchasingLanguage(), list = useSupplyList(supplyApi.requisitions), [start] = useState(() => new URLSearchParams(window.location.search)), [chosen, setChosen] = useState(start.get('requisition') ?? '')
  return <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{page => {
    const usable = page.items.filter(r => r.canQuote && (!start.get('vessel') || r.vesselId === start.get('vessel'))), requisition = usable.find(r => r.id === chosen)
    return <><PageTop title={c.t_rfqs} back={base} c={c} go={props.go}/>{usable.length === 0 ? <p role="note">{c.i_requisitions} <Link href="/app/purchase-requisitions" go={props.go}>{c.t_requisitions}</Link></p>
      : <section className="vessel-registry__section purchasing-form"><SelectField id="rq-requisition" label={c.requisition} value={chosen} empty={c.choose} required options={usable.map(r => [r.id, `${r.number} · ${r.vesselCode} · ${r.title}`])} onChange={setChosen}/></section>}
      {requisition && <RfqForm key={requisition.id} {...props} row={null} requisition={requisition}/>}</>
  }}</ReadGate>
}
function RfqOne({ id, edit, data, session, go, reload, setDirty }: { id: string; edit: boolean; data: Rfqs; session: Session | null; go: Go; reload: () => void; setDirty: (dirty: boolean) => void }) {
  const { language, c } = usePurchasingLanguage(), one = useSupplyList(useCallback((signal: AbortSignal) => supplyApi.rfq(id, signal), [id])), again = () => { one.retry(); reload() }
  return <ReadGate data={one.data} error={one.error} onRetry={one.retry} language={language}>{row => !edit ? <RfqRecord key={row.version} data={data} row={row} session={session} go={go} reload={again}/> : <><PageTop title={row.number} intro={row.requisitionNumber} back={`${base}/${row.id}`} c={c} go={go}/>
    <RfqForm key={row.version} data={data} row={row} requisition={null} session={session} go={go} reload={again} setDirty={setDirty}/></>}</ReadGate>
}
function RfqForm({ data, row, requisition, session, go, reload, setDirty }: { data: Rfqs; row: Rfq | null; requisition: Requisition | null; session: Session | null; go: Go; reload: () => void; setDirty: (dirty: boolean) => void }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), [id] = useState(() => row?.id ?? crypto.randomUUID())
  const choices = (requisition?.lines ?? row?.lines ?? []).map(l => ({ no: l.lineNo, text: l.description ?? '—', quantity: l.quantity, unit: l.unit }))
  const [lines, setLines] = useState<number[]>(() => choices.map(l => l.no)), [suppliers, setSuppliers] = useState<string[]>(() => row?.suppliers.map(s => s.id) ?? []), [due, setDue] = useState(row?.dueOn ?? ''), [currency, setCurrency] = useState(row?.comparisonCurrency ?? ''), [notes, setNotes] = useState(row?.notes ?? '')
  const vessel = requisition?.vesselId ?? row!.vesselId, fixed = row !== null && row.state !== 'DRAFT'; if (row && !row.canEdit) return <p role="alert">{forbiddenText(language)}</p>
  const toggle = <T,>(all: T[], value: T, on: boolean) => on ? [...all, value] : all.filter(x => x !== value)
  return <form className="vessel-registry__section purchasing-form" onSubmit={e => { e.preventDefault(); void command.send('PUT', supplyPath(`purchasing/rfqs/${id}`, vessel), { expectedVersion: row?.version ?? 0, requisitionId: requisition?.id ?? row!.requisitionId, lines: [...lines].sort((a, b) => a - b), suppliers, dueOn: due || null, comparisonCurrency: currency || null, notes: textOrNull(notes) },
    () => { setDirty(false); reload(); go(`${base}/${id}`) }) }}>
    <CommandNote command={command} c={c} language={language}/>
    <fieldset className="purchasing-form__line" disabled={fixed}><legend>{c.lines}</legend>{choices.map(l => <Check key={l.no} label={`${l.no}. ${l.text} · ${l.quantity ?? ''} ${l.unit ?? ''}`} checked={lines.includes(l.no)} onChange={on => { setLines(all => toggle(all, l.no, on)); setDirty(true) }}/>)}</fieldset>
    <fieldset className="purchasing-form__line" disabled={fixed}><legend>{c.suppliers}</legend>{data.suppliers.length === 0 && <p>{c.none}</p>}{data.suppliers.filter(s => s.status === 'Active' || suppliers.includes(s.id)).map(s => <Check key={s.id} label={`${s.code} · ${s.name}`} checked={suppliers.includes(s.id)} onChange={on => { setSuppliers(all => toggle(all, s.id, on)); setDirty(true) }}/>)}</fieldset>
    <div className="purchasing-form__row"><TextField id="rq-due" label={c.answerBy} type="date" value={due} onChange={v => { setDue(v); setDirty(true) }}/><SelectField id="rq-currency" label={c.compareIn} value={currency} empty={c.none} options={currencyOptions(data.currencies, language)} onChange={v => { setCurrency(v); setDirty(true) }}/></div>
    <TextField id="rq-notes" label={c.notes} value={notes} max={2000} multiline onChange={v => { setNotes(v); setDirty(true) }}/>
    <FormActions c={c} language={language} busy={command.busy} onCancel={() => { setDirty(false); go(row ? `${base}/${row.id}` : base) }}/></form>
}

function RfqRecord({ data, row, session, go, reload }: RecordProps) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), winners = row.suppliers.filter(s => row.lines.some(l => l.award?.supplierId === s.id))
  return <><PageTop title={row.number} badge={<StateBadge c={c} code={row.state}/>} intro={`${row.vesselCode} · ${row.vesselName}`} back={base} c={c} go={go} actions={row.canEdit ? <Button variant="outline" onClick={() => go(`${base}/${row.id}/edit`)}>{editText(language)}</Button> : undefined}/>
    <CommandNote command={command} c={c} language={language}/>
    <Section id="rq-details" title={c.details}><Facts rows={[[c.requisition, <Link key="r" href={`/app/purchase-requisitions/${row.requisitionId}`} go={go}>{row.requisitionNumber}</Link>], [c.answerBy, dayText(row.dueOn, language)], [c.compareIn, row.comparisonCurrency], [c.notes, row.notes]]}/></Section>
    <Comparison row={row}/>
    {row.canOrder && winners.length > 0 && <Section id="rq-orders" title={c.makeOrder}><div className="vessel-registry__actions">{winners.map(s => <Button key={s.id} onClick={() => go(`/app/purchase-orders/new?rfq=${row.id}&supplier=${s.id}`)}>{c.makeOrder}: {s.name}</Button>)}</div></Section>}
    {row.canAward && <AwardForm row={row} session={session} reload={reload}/>}
    {row.canQuote && <QuotationForm data={data} row={row} session={session} reload={reload}/>}
    <Rates data={data} row={row} session={session} reload={reload}/>
    <StepPanel c={c} language={language} steps={row.steps} busy={command.busy} onStep={(action, reason) => void command.send('POST', supplyPath(`purchasing/rfqs/${row.id}/steps`, row.vesselId), { expectedVersion: row.version, action, reason }, reload)}/>
    <HistoryPanel c={c} history={row.history}/></>
}
// Side by side: one row per line, one column per supplier.
function Comparison({ row }: { row: Rfq }) {
  const { language, c } = usePurchasingLanguage()
  const cell = (offer: Offer, chosen: boolean, currency: string | null) => { const quote = row.quotations.find(q => q.id === offer.quotationId)
    return <td key={offer.quotationId} data-lowest={offer.lowest || undefined}><Amount value={offer.price} currency={offer.currency} language={language}/>
      {offer.state !== 'COMPARABLE' ? <small data-state={offer.state}>{word(c, offer.state)}</small> : offer.rateId && offer.comparedPrice && currency && <small>= <Amount value={offer.comparedPrice} currency={currency} language={language}/></small>}
      {offer.lowest && <small><strong>{c.lowest}</strong></small>}{chosen && <small><strong>{c.awarded}</strong></small>}{offer.leadTimeDays !== null && <small>{c.leadTime}: {offer.leadTimeDays}</small>}{quote && <small>{c.validUntil}: {dayText(quote.validUntil, language)}</small>}{offer.remarks && <small>{offer.remarks}</small>}</td> }
  return <Section id="rq-comparison" title={c.comparison}>{row.lines.some(l => !l.complete && l.offers.length > 1) && <p role="note" data-state="NOT_COMPARABLE">{c.notComplete}</p>}
    <Table label={c.comparison} head={[c.line, c.quantity, ...row.suppliers.map(s => s.name), c.awarded]}>{row.lines.map(l => <tr key={l.lineNo}><td>{l.lineNo}. {l.description}</td><td><Quantity value={l.quantity} unit={l.unit} language={language} c={c}/></td>
      {row.suppliers.map(s => { const offer = l.offers.find(o => o.supplierId === s.id); return offer ? cell(offer, l.award?.quotationId === offer.quotationId, l.comparisonCurrency) : <td key={s.id}>{c.notOffered}</td> })}
      <td>{l.award ? <>{row.suppliers.find(s => s.id === l.award!.supplierId)?.name}<small>{word(c, l.award.basis)}{l.award.reason && `: ${l.award.reason}`}</small></> : '—'}</td></tr>)}</Table></Section>
}
function AwardForm({ row, session, reload }: { row: Rfq; session: Session | null; reload: () => void }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), open = row.lines.filter(l => !l.award && l.offers.some(o => o.state !== 'EXPIRED')), [picked, setPicked] = useState<Record<number, string>>({}), [reasons, setReasons] = useState<Record<number, string>>({})
  const chosen = open.filter(l => picked[l.lineNo])
  return <form className="vessel-registry__section purchasing-form" aria-labelledby="aw-title" onSubmit={e => { e.preventDefault(); void command.send('POST', supplyPath(`purchasing/rfqs/${row.id}/awards`, row.vesselId), { expectedVersion: row.version, awards: chosen.map(l => ({ lineNo: l.lineNo, quotationId: picked[l.lineNo], reason: textOrNull(reasons[l.lineNo] ?? '') })) }, reload) }}>
    <h2 id="aw-title">{c.awardTitle}</h2><CommandNote command={command} c={c} language={language}/>
    {open.map(l => { const offer = l.offers.find(o => o.quotationId === picked[l.lineNo]), needsReason = offer !== undefined && (!offer.lowest || !l.complete)
      return <div className="purchasing-form__row" key={l.lineNo}><SelectField id={`aw-${l.lineNo}`} label={`${l.lineNo}. ${l.description}`} value={picked[l.lineNo] ?? ''} empty={c.choose} options={l.offers.filter(o => o.state !== 'EXPIRED').map(o => [o.quotationId, `${row.suppliers.find(s => s.id === o.supplierId)?.name ?? ''} · ${o.price} ${o.currency}`])} onChange={v => setPicked(p => ({ ...p, [l.lineNo]: v }))}/>
        <TextField id={`aw-why-${l.lineNo}`} label={c.reason} value={reasons[l.lineNo] ?? ''} max={2000} required={needsReason} onChange={v => setReasons(r => ({ ...r, [l.lineNo]: v }))}/></div> })}
    <div className="vessel-registry__actions"><Button type="submit" disabled={command.busy || chosen.length === 0}>{c.award}</Button></div></form>
}
type PriceDraft = { price: string; days: string; remarks: string }
function QuotationForm({ data, row, session, reload }: { data: Rfqs; row: Rfq; session: Session | null; reload: () => void }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), [supplier, setSupplier] = useState(''), [reference, setReference] = useState(''), [currency, setCurrency] = useState(''), [until, setUntil] = useState(''), [remarks, setRemarks] = useState('')
  const [prices, setPrices] = useState<Record<number, PriceDraft>>({}), of = (no: number) => prices[no] ?? { price: '', days: '', remarks: '' }, set = (no: number, change: Partial<PriceDraft>) => setPrices(p => ({ ...p, [no]: { ...of(no), ...change } }))
  return <form className="vessel-registry__section purchasing-form" aria-labelledby="qu-title" onSubmit={e => { e.preventDefault(); void command.send('POST', supplyPath(`purchasing/rfqs/${row.id}/quotations`, row.vesselId), { expectedVersion: row.version, supplierId: supplier, reference: reference.trim(), currency, validUntil: until, remarks: textOrNull(remarks),
    lines: row.lines.filter(l => of(l.lineNo).price.trim()).map(l => ({ lineNo: l.lineNo, unitPrice: of(l.lineNo).price.trim(), leadTimeDays: /^\d+$/.test(of(l.lineNo).days) ? Number(of(l.lineNo).days) : null, remarks: textOrNull(of(l.lineNo).remarks) })) }, reload) }}>
    <h2 id="qu-title">{c.recordQuote}</h2><CommandNote command={command} c={c} language={language}/>
    <div className="purchasing-form__row"><SelectField id="qu-supplier" label={c.supplier} value={supplier} empty={c.choose} required options={row.suppliers.map(s => [s.id, `${s.code} · ${s.name}`])} onChange={v => { setSupplier(v); setCurrency(x => x || (row.suppliers.find(s => s.id === v)?.currency ?? '')) }}/><TextField id="qu-reference" label={c.reference} value={reference} max={120} required onChange={setReference}/>
      <SelectField id="qu-currency" label={c.currency} value={currency} empty={c.choose} required options={currencyOptions(data.currencies, language)} onChange={setCurrency}/><TextField id="qu-until" label={c.validUntil} type="date" value={until} required onChange={setUntil}/></div>
    {row.lines.map((l, i) => <fieldset key={l.lineNo} className="purchasing-form__line"><legend>{l.lineNo}. {l.description}</legend><div className="purchasing-form__row"><TextField id={`qu-price-${l.lineNo}`} label={`${c.unitPrice} / ${l.unit}`} value={of(l.lineNo).price} max={24} decimal hint={i === 0 ? c.decimalHint : undefined} onChange={price => set(l.lineNo, { price })}/>
      <TextField id={`qu-days-${l.lineNo}`} label={c.leadTime} type="number" value={of(l.lineNo).days} onChange={days => set(l.lineNo, { days })}/><TextField id={`qu-remarks-${l.lineNo}`} label={c.remarks} value={of(l.lineNo).remarks} max={500} onChange={v => set(l.lineNo, { remarks: v })}/></div></fieldset>)}
    <TextField id="qu-remarks" label={c.remarks} value={remarks} max={2000} multiline onChange={setRemarks}/>
    <FormActions c={c} language={language} busy={command.busy}/></form>
}
function Rates({ data, row, session, reload }: { data: Rfqs; row: Rfq; session: Session | null; reload: () => void }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), [id] = useState(() => crypto.randomUUID()), missing = row.lines.flatMap(l => l.offers).find(o => o.state === 'NO_RATE')?.currency
  const [from, setFrom] = useState(missing ?? ''), [to, setTo] = useState(row.comparisonCurrency ?? ''), [rate, setRate] = useState(''), [on, setOn] = useState(today), [source, setSource] = useState('')
  const used = new Set(row.quotations.map(q => q.currency)), shown = data.rates.filter(r => used.has(r.fromCurrency))
  if (!row.comparisonCurrency || used.size === 0) return null
  return <Section id="rq-rates" title={c.rates}>{shown.length > 0 && <Table label={c.rates} head={[c.from, c.to, c.rate, c.date, c.source]}>{shown.map(r => <tr key={r.id}><td>{r.fromCurrency}</td><td>{r.toCurrency}</td><td><bdi>{r.rate}</bdi></td><td>{dayText(r.rateOn, language)}</td><td>{r.source}</td></tr>)}</Table>}
    <CommandNote command={command} c={c} language={language}/>
    {row.canQuote && <form className="purchasing-form" onSubmit={e => { e.preventDefault(); void command.send('POST', 'purchasing/exchange-rates', { id, fromCurrency: from, toCurrency: to, rate: rate.trim(), rateOn: on, source: source.trim() }, reload) }}>
      <div className="purchasing-form__row"><SelectField id="ra-from" label={c.from} value={from} empty={c.choose} required options={currencyOptions(data.currencies, language)} onChange={setFrom}/><SelectField id="ra-to" label={c.to} value={to} empty={c.choose} required options={currencyOptions(data.currencies, language)} onChange={setTo}/>
        <TextField id="ra-rate" label={c.rate} value={rate} max={24} decimal required hint={c.rateHint.replace('{{from}}', from || c.from).replace('{{to}}', to || c.to)} onChange={setRate}/><TextField id="ra-on" label={c.date} type="date" value={on} required onChange={setOn}/><TextField id="ra-source" label={c.source} value={source} required onChange={setSource}/></div>
      <FormActions c={c} language={language} busy={command.busy}/></form>}</Section>
}
