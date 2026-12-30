import { useCallback, useMemo, useState, type ReactNode } from 'react'
import { NewRecordVesselField } from './NewRecordVessel'
import { type GridColumn, type GridCommand } from '../components/patterns'
import { Button } from '../components/ui/button'
import { DateTimeText } from '../components/DateTimeText'
import type { Locale } from '../i18n'
import type { Session } from './api'
import { EntityWorkspace } from './EntityWorkspace'
import { frame, supplyApi, supplyPath, type Choice, type ExchangeRate, type Offer, type Requisition, type Rfq, type Rfqs } from './purchasing-api'
import { choice, choiceText, endCommand, Picker, SupplyGrid, useLinkedChoice, useSupplyPage } from './purchasing-list'
import { Amount, Check, CommandNote, currencyOptions, dayText, editText, Facts, forbiddenText, FormActions, HistoryPanel, Link, PageTop, Quantity, ReadGate, Section, SelectField, StateBadge, StepPanel, Table, TextField, textOrNull, usePurchasingLanguage, useSupplyCommand, useSupplyList, word } from './purchasing-view'
import { CheckedForm } from './checked-form'
import { openField } from './form-rules'

// NP-12 request for quotation: the buyer records what each supplier answered and chooses line by line. A price is shown in the currency the supplier wrote;
// it is compared only in one currency or with an exchange rate somebody recorded. The page marks the lowest comparable price and chooses nothing itself.
const base = '/app/purchase-rfqs'
type Go = (href: string) => void
type RecordProps = { data: Rfqs; row: Rfq; session: Session | null; go: Go; reload: () => void }
const around = (signal: AbortSignal) => supplyApi.rfqs(frame, signal)
const today = () => new Date().toISOString().slice(0, 10)

export function PurchaseRfqWorkspace() {
  const { language, c } = usePurchasingLanguage()
  return <EntityWorkspace base={base} title={c.t_rfqs} testId="purchase-rfqs" notFound={c.notFound}>{({ route, session, go, setDirty }) => route.view === 'list' ? <RfqList go={go}/> : <Around language={language}>{data =>
    route.view === 'new' ? <NewRfq data={data} session={session} go={go} setDirty={setDirty}/> : <RfqOne key={route.id} id={route.id} edit={route.edit} cancel={route.action === 'cancel'} data={data} session={session} go={go} setDirty={setDirty}/>}</Around>}</EntityWorkspace>
}
function Around({ language, children }: { language: Locale; children: (data: Rfqs) => ReactNode }) { const list = useSupplyList(around); return <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{children}</ReadGate> }
const onVessel = (r: Rfq) => r
function RfqList({ go }: { go: Go }) {
  const { language, c } = usePurchasingLanguage(), list = useSupplyPage(supplyApi.rfqs)
  const columns = useMemo<GridColumn<Rfq>[]>(() => [{ key: 'number', header: c.number, value: r => r.number, sortable: true }, { key: 'requisition', header: c.requisition, value: r => r.requisitionNumber, sortable: true },
    { key: 'suppliers', header: c.suppliers, value: r => r.suppliers.map(s => s.code).join(', ') || null, cell: r => r.suppliers.map(s => s.code).join(', ') || '—' }, { key: 'quotes', header: c.quotes, value: r => r.pricesWithheld ? c.withheld : r.quotations.filter(q => q.current).length, align: 'end' },
    { key: 'dueOn', header: c.answerBy, value: r => r.dueOn, cell: r => dayText(r.dueOn, language), sortable: true },
    { key: 'state', header: c.status, value: r => r.state, cell: r => <StateBadge c={c} code={r.state}/>, filter: { kind: 'select', options: ['DRAFT', 'SENT', 'AWARDED', 'CANCELLED'].map(value => ({ value, label: word(c, value) })) } },
    { key: 'savedAt', header: c.date, value: r => r.savedAt, sortable: true, cell: r => <DateTimeText value={r.savedAt}/> }], [c, language])
  return <><PageTop title={c.t_rfqs} intro={c.i_rfqs} c={c} go={go}/><ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data => {
    const writes = data.vessels.some(v => v.canWrite), commands: GridCommand<Rfq>[] = writes ? [{ key: 'edit', kind: 'edit', disabledReason: picked => picked[0]?.canEdit ? null : picked[0] && ['AWARDED', 'CANCELLED'].includes(picked[0].state) ? word(c, picked[0].state) : forbiddenText(language), run: picked => go(`${base}/${picked[0].id}/edit`) },
      endCommand(c, language, 'CANCEL', r => r.steps.find(s => s.action === 'CANCEL'), r => r.state, (r, query) => go(`${base}/${r.id}${query}`))] : []
    return <SupplyGrid id="purchase-rfqs" label={c.t_rfqs} source={list} vessels={data.vessels} vesselOf={onVessel} columns={columns} rowKey={r => r.id} rowLabel={r => `${r.number} ${r.vesselCode}`} onOpen={r => go(`${base}/${r.id}`)} onNew={writes ? v => go(`${base}/new?vessel=${v}`) : null} commands={commands}/>
  }}</ReadGate></>
}

// A request for quotation always belongs to one approved requisition.
type NewProps = { data: Rfqs; session: Session | null; go: Go; setDirty: (dirty: boolean) => void }
function NewRfq(props: NewProps) {
  const { c, language } = usePurchasingLanguage(), [start] = useState(() => new URLSearchParams(window.location.search)), params = start.get('vessel') ? 'vesselId=' + start.get('vessel') : '', [chosen, setChosen] = useState<Choice | null>(null)
  useLinkedChoice('requisitions', start.get('requisition'), '', items => setChosen(items[0] ?? null))
  return <><PageTop title={c.t_rfqs} back={base} c={c} go={props.go}/><section className="vessel-registry__section purchasing-form">{/* QA-007: the vessel is the first field of a new RFQ (before its source is picked). */}<NewRecordVesselField language={language}/><Picker id="rq-requisition" label={c.requisition} kind="requisitions" params={params} value={chosen} required onChange={setChosen}/>
    <p className="vessel-registry__hint">{c.i_requisitions} <Link href="/app/purchase-requisitions" go={props.go}>{c.t_requisitions}</Link></p></section>{chosen && <FromRequisition key={chosen.id} id={chosen.id} {...props}/>}</>
}
function FromRequisition({ id, ...props }: NewProps & { id: string }) {
  const { language } = usePurchasingLanguage(), one = useSupplyList(useCallback((signal: AbortSignal) => supplyApi.requisition(id, signal), [id]))
  return <ReadGate data={one.data} error={one.error} onRetry={one.retry} language={language}>{requisition => requisition.canQuote ? <RfqForm {...props} reload={() => undefined} row={null} requisition={requisition}/> : <p role="alert">{forbiddenText(language)}</p>}</ReadGate>
}
function RfqOne({ id, edit, cancel, data, session, go, setDirty }: NewProps & { id: string; edit: boolean; cancel: boolean }) {
  const { language, c } = usePurchasingLanguage(), one = useSupplyList(useCallback((signal: AbortSignal) => supplyApi.rfq(id, signal), [id]))
  return <ReadGate data={one.data} error={one.error} onRetry={one.retry} language={language}>{row => !edit ? <RfqRecord key={row.version} data={data} row={row} cancel={cancel} session={session} go={go} reload={one.retry}/> : <><PageTop title={row.number} intro={row.requisitionNumber} back={`${base}/${row.id}`} c={c} go={go}/>
    <RfqForm key={row.version} data={data} row={row} requisition={null} session={session} go={go} reload={one.retry} setDirty={setDirty}/></>}</ReadGate>
}
function RfqForm({ data, row, requisition, session, go, reload, setDirty }: { data: Rfqs; row: Rfq | null; requisition: Requisition | null; session: Session | null; go: Go; reload: () => void; setDirty: (dirty: boolean) => void }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), [id] = useState(() => row?.id ?? crypto.randomUUID())
  const choices = (requisition?.lines ?? row?.lines ?? []).map(l => ({ no: l.lineNo, text: ('itemName' in l && l.itemName ? `${l.itemCode} · ${l.itemName}` : l.description) ?? '—', quantity: l.quantity, unit: l.unit }))
  const [lines, setLines] = useState<number[]>(() => choices.map(l => l.no)), [suppliers, setSuppliers] = useState<Choice[]>(() => row?.suppliers.map(s => choice(s.id, s.code, s.name)) ?? []), [due, setDue] = useState(row?.dueOn ?? ''), [currency, setCurrency] = useState(row?.comparisonCurrency ?? ''), [notes, setNotes] = useState(row?.notes ?? '')
  const vessel = requisition?.vesselId ?? row!.vesselId, fixed = row !== null && row.state !== 'DRAFT'; if (row && !row.canEdit) return <p role="alert">{forbiddenText(language)}</p>
  return <CheckedForm language={language} newRecord={false} className="vessel-registry__section purchasing-form" onSubmit={e => { e.preventDefault(); void command.send('PUT', supplyPath(`purchasing/rfqs/${id}`, vessel), { expectedVersion: row?.version ?? 0, requisitionId: requisition?.id ?? row!.requisitionId, lines: [...lines].sort((a, b) => a - b), suppliers: suppliers.map(s => s.id), dueOn: due || null, comparisonCurrency: currency || null, notes: textOrNull(notes) },
    () => { setDirty(false); reload(); go(`${base}/${id}`) }) }}>
    <CommandNote command={command} c={c} language={language}/>
    <fieldset className="purchasing-form__line" disabled={fixed}><legend>{c.lines}</legend>{choices.map(l => <Check key={l.no} label={`${l.no}. ${l.text} · ${l.quantity ?? ''} ${l.unit ?? ''}`} checked={lines.includes(l.no)} onChange={on => { setLines(all => on ? [...all, l.no] : all.filter(x => x !== l.no)); setDirty(true) }}/>)}</fieldset>
    <fieldset className="purchasing-form__line" disabled={fixed}><legend>{c.suppliers}</legend>{suppliers.length === 0 && <p>{c.none}</p>}
      <ul className="purchasing-chosen">{suppliers.map(s => <li key={s.id}>{choiceText(s)} <Button type="button" size="sm" variant="outline" aria-label={`${c.remove}: ${choiceText(s)}`} onClick={() => { setSuppliers(all => all.filter(x => x.id !== s.id)); setDirty(true) }}>{c.remove}</Button></li>)}</ul>
      <Picker id="rq-supplier" label={c.addSupplier} kind="suppliers" value={null} disabled={fixed} exclude={suppliers.map(s => s.id)} onChange={s => { if (s) { setSuppliers(all => [...all, s]); setDirty(true) } }}/></fieldset>
    <div className="purchasing-form__row"><TextField id="rq-due" label={c.answerBy} type="date" value={due} onChange={v => { setDue(v); setDirty(true) }}/><SelectField id="rq-currency" label={c.compareIn} value={currency} empty={c.none} options={currencyOptions(data.currencies, language)} onChange={v => { setCurrency(v); setDirty(true) }}/></div>
    <TextField id="rq-notes" label={c.notes} value={notes} max={2000} multiline onChange={v => { setNotes(v); setDirty(true) }}/>
    <FormActions c={c} language={language} busy={command.busy} onCancel={() => { setDirty(false); go(row ? `${base}/${row.id}` : base) }}/></CheckedForm>
}

function RfqRecord({ data, row, cancel, session, go, reload }: RecordProps & { cancel: boolean }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), winners = row.suppliers.filter(s => row.lines.some(l => l.award?.supplierId === s.id))
  return <><PageTop title={row.number} badge={<StateBadge c={c} code={row.state}/>} intro={`${row.vesselCode} · ${row.vesselName}`} back={base} c={c} go={go} actions={row.canEdit ? <Button variant="outline" onClick={() => go(`${base}/${row.id}/edit`)}>{editText(language)}</Button> : undefined}/>
    <CommandNote command={command} c={c} language={language}/>
    <Section id="rq-details" title={c.details}><Facts rows={[[c.requisition, <Link key="r" href={`/app/purchase-requisitions/${row.requisitionId}`} go={go}>{row.requisitionNumber}</Link>], [c.answerBy, dayText(row.dueOn, language)], [c.compareIn, row.comparisonCurrency], [c.notes, row.notes]]}/></Section>
    <Comparison row={row}/>
    {row.canOrder && winners.length > 0 && <Section id="rq-orders" title={c.makeOrder}><div className="vessel-registry__actions">{winners.map(s => <Button key={s.id} onClick={() => go(`/app/purchase-orders/new?rfq=${row.id}&supplier=${s.id}`)}>{c.makeOrder}: {s.name}</Button>)}</div></Section>}
    {row.canAward && <AwardForm row={row} session={session} reload={reload}/>}
    {row.canQuote && <QuotationForm data={data} row={row} session={session} reload={reload}/>}
    {!row.pricesWithheld && <Rates data={data} row={row} session={session} reload={reload}/>}
    <StepPanel c={c} language={language} steps={row.steps} busy={command.busy} focus={cancel} onStep={(action, reason) => void command.send('POST', supplyPath(`purchasing/rfqs/${row.id}/steps`, row.vesselId), { expectedVersion: row.version, action, reason }, reload)}/>
    <HistoryPanel c={c} history={row.history}/></>
}
// Side by side: one row per line, one column per supplier.
function Comparison({ row }: { row: Rfq }) {
  const { language, c } = usePurchasingLanguage()
  if (row.pricesWithheld) return <Section id="rq-comparison" title={c.comparison}><p role="note" data-state="WITHHELD">{c.withheldNote}</p><Table label={c.comparison} head={[c.line, c.quantity]}>{row.lines.map(l => <tr key={l.lineNo}><td>{l.lineNo}. {l.description}</td><td><Quantity value={l.quantity} unit={l.unit} language={language} c={c}/></td></tr>)}</Table></Section>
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
  // UXF-10: Award stays open; without a chosen offer it names the first line instead of sending.
  return <CheckedForm language={language} extra={[chosen.length === 0 && open[0] && openField(`aw-${open[0].lineNo}`, `${open[0].lineNo}. ${open[0].description}`, 'required', language)]} className="vessel-registry__section purchasing-form" aria-labelledby="aw-title" onSubmit={e => { e.preventDefault(); void command.send('POST', supplyPath(`purchasing/rfqs/${row.id}/awards`, row.vesselId), { expectedVersion: row.version, awards: chosen.map(l => ({ lineNo: l.lineNo, quotationId: picked[l.lineNo], reason: textOrNull(reasons[l.lineNo] ?? '') })) }, reload) }}>
    <h2 id="aw-title">{c.awardTitle}</h2><CommandNote command={command} c={c} language={language}/>
    {open.map(l => { const offer = l.offers.find(o => o.quotationId === picked[l.lineNo]), needsReason = offer !== undefined && (!offer.lowest || !l.complete)
      return <div className="purchasing-form__row" key={l.lineNo}><SelectField id={`aw-${l.lineNo}`} label={`${l.lineNo}. ${l.description}`} value={picked[l.lineNo] ?? ''} empty={c.choose} options={l.offers.filter(o => o.state !== 'EXPIRED').map(o => [o.quotationId, `${row.suppliers.find(s => s.id === o.supplierId)?.name ?? ''} · ${o.price} ${o.currency}`])} onChange={v => setPicked(p => ({ ...p, [l.lineNo]: v }))}/>
        <TextField id={`aw-why-${l.lineNo}`} label={c.reason} value={reasons[l.lineNo] ?? ''} max={2000} required={needsReason} onChange={v => setReasons(r => ({ ...r, [l.lineNo]: v }))}/></div> })}
    <div className="vessel-registry__actions"><Button type="submit" disabled={command.busy}>{c.award}</Button></div></CheckedForm>
}
type PriceDraft = { price: string; days: string; remarks: string }
function QuotationForm({ data, row, session, reload }: { data: Rfqs; row: Rfq; session: Session | null; reload: () => void }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), [supplier, setSupplier] = useState(''), [reference, setReference] = useState(''), [currency, setCurrency] = useState(''), [until, setUntil] = useState(''), [remarks, setRemarks] = useState('')
  const [prices, setPrices] = useState<Record<number, PriceDraft>>({}), of = (no: number) => prices[no] ?? { price: '', days: '', remarks: '' }, set = (no: number, change: Partial<PriceDraft>) => setPrices(p => ({ ...p, [no]: { ...of(no), ...change } }))
  return <CheckedForm language={language} className="vessel-registry__section purchasing-form" aria-labelledby="qu-title" onSubmit={e => { e.preventDefault(); void command.send('POST', supplyPath(`purchasing/rfqs/${row.id}/quotations`, row.vesselId), { expectedVersion: row.version, supplierId: supplier, reference: reference.trim(), currency, validUntil: until, remarks: textOrNull(remarks),
    lines: row.lines.filter(l => of(l.lineNo).price.trim()).map(l => ({ lineNo: l.lineNo, unitPrice: of(l.lineNo).price.trim(), leadTimeDays: /^\d+$/.test(of(l.lineNo).days) ? Number(of(l.lineNo).days) : null, remarks: textOrNull(of(l.lineNo).remarks) })) }, reload) }}>
    <h2 id="qu-title">{c.recordQuote}</h2><CommandNote command={command} c={c} language={language}/>
    <div className="purchasing-form__row"><SelectField id="qu-supplier" label={c.supplier} value={supplier} empty={c.choose} required options={row.suppliers.map(s => [s.id, `${s.code} · ${s.name}`])} onChange={v => { setSupplier(v); setCurrency(x => x || (row.suppliers.find(s => s.id === v)?.currency ?? '')) }}/><TextField id="qu-reference" label={c.reference} value={reference} max={100} required onChange={setReference}/>
      <SelectField id="qu-currency" label={c.currency} value={currency} empty={c.choose} required options={currencyOptions(data.currencies, language)} onChange={setCurrency}/><TextField id="qu-until" label={c.validUntil} type="date" value={until} required onChange={setUntil}/></div>
    {row.lines.map((l, i) => <fieldset key={l.lineNo} className="purchasing-form__line"><legend>{l.lineNo}. {l.description}</legend><div className="purchasing-form__row"><TextField id={`qu-price-${l.lineNo}`} label={`${c.unitPrice} / ${l.unit}`} value={of(l.lineNo).price} max={24} decimal hint={i === 0 ? c.decimalHint : undefined} onChange={price => set(l.lineNo, { price })}/>
      <TextField id={`qu-days-${l.lineNo}`} label={c.leadTime} type="number" value={of(l.lineNo).days} onChange={days => set(l.lineNo, { days })}/><TextField id={`qu-remarks-${l.lineNo}`} label={c.remarks} value={of(l.lineNo).remarks} max={500} onChange={v => set(l.lineNo, { remarks: v })}/></div></fieldset>)}
    <TextField id="qu-remarks" label={c.remarks} value={remarks} max={1000} multiline onChange={setRemarks}/>
    <FormActions c={c} language={language} busy={command.busy}/></CheckedForm>
}
// A rate is never changed. A wrong one is replaced by a new one with the reason; the old one stays in the list and is not used any more.
function Rates({ data, row, session, reload }: { data: Rfqs; row: Rfq; session: Session | null; reload: () => void }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), [id, setId] = useState(() => crypto.randomUUID()), missing = row.lines.flatMap(l => l.offers).find(o => o.state === 'NO_RATE')?.currency, [wrong, setWrong] = useState<ExchangeRate | null>(null)
  const [from, setFrom] = useState(missing ?? ''), [to, setTo] = useState(row.comparisonCurrency ?? ''), [rate, setRate] = useState(''), [on, setOn] = useState(today), [source, setSource] = useState(''), [reason, setReason] = useState('')
  const used = [...new Set([...row.quotations.map(q => q.currency), ...(row.comparisonCurrency ? [row.comparisonCurrency] : [])])].sort().join(','), none = !row.comparisonCurrency || row.quotations.length === 0
  const list = useSupplyList(useCallback((signal: AbortSignal) => none ? Promise.resolve(null) : supplyApi.rates(used, 1, signal), [used, none])), shown = list.data?.items ?? []
  if (none) return null
  const correct = (r: ExchangeRate) => { setWrong(r); setFrom(r.fromCurrency); setTo(r.toCurrency); setRate(r.rate); setOn(r.rateOn); setSource(r.source); document.getElementById('ra-rate')?.focus() }
  return <Section id="rq-rates" title={c.rates}>{list.error ? <ReadGate data={null} error={list.error} onRetry={list.retry} language={language}>{() => null}</ReadGate> : shown.length > 0 && <><Table label={c.rates} head={[c.from, c.to, c.rate, c.date, c.source, c.status]}>{shown.map(r => <tr key={r.id} data-replaced={r.replacedById ? true : undefined}><td>{r.fromCurrency}</td><td>{r.toCurrency}</td><td><bdi>{r.rate}</bdi></td><td>{dayText(r.rateOn, language)}</td><td>{r.source}{r.reason && <small>{c.correct}: {r.reason}</small>}</td>
      <td>{r.replacedById ? c.replaced : row.canQuote ? <Button type="button" size="sm" variant="outline" aria-label={`${c.correct}: ${r.fromCurrency} ${r.toCurrency} ${r.rate}`} onClick={() => correct(r)}>{c.correct}</Button> : '—'}</td></tr>)}</Table>
    {list.data!.total > shown.length && <p role="note">{c.rangeOf.replace('{{from}}', '1').replace('{{to}}', String(shown.length)).replace('{{count}}', String(list.data!.total))}</p>}</>}
    <CommandNote command={command} c={c} language={language}/>
    {row.canQuote && <CheckedForm language={language} className="purchasing-form" aria-label={wrong ? c.correct : c.rates} onSubmit={e => { e.preventDefault(); void command.send('POST', 'purchasing/exchange-rates', { id, fromCurrency: from, toCurrency: to, rate: rate.trim(), rateOn: on, source: source.trim(), replacesId: wrong?.id ?? null, reason: wrong ? textOrNull(reason) : null },
      () => { setId(crypto.randomUUID()); setWrong(null); setRate(''); setReason(''); list.retry(); reload() }) }}>
      {wrong && <p role="note">{c.correctNote.replace('{{rate}}', `${wrong.fromCurrency} → ${wrong.toCurrency} ${wrong.rate}`)}</p>}
      <div className="purchasing-form__row"><SelectField id="ra-from" label={c.from} value={from} disabled={wrong !== null} empty={c.choose} required options={currencyOptions(data.currencies, language)} onChange={setFrom}/><SelectField id="ra-to" label={c.to} value={to} disabled={wrong !== null} empty={c.choose} required options={currencyOptions(data.currencies, language)} onChange={setTo}/>
        <TextField id="ra-rate" label={c.rate} value={rate} max={24} decimal required hint={c.rateHint.replace('{{from}}', from || c.from).replace('{{to}}', to || c.to)} onChange={setRate}/><TextField id="ra-on" label={c.date} type="date" value={on} required onChange={setOn}/><TextField id="ra-source" label={c.source} value={source} required onChange={setSource}/></div>
      {wrong && <TextField id="ra-reason" label={c.reason} value={reason} max={500} required onChange={setReason}/>}
      <FormActions c={c} language={language} busy={command.busy} onCancel={wrong ? () => { setWrong(null); setRate(''); setReason('') } : undefined}/></CheckedForm>}</Section>
}
