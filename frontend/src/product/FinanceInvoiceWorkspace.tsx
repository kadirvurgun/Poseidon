import { useCallback, useMemo, useState } from 'react'
import { AboutNote, afterFirstSentence, firstSentence, type GridColumn, type GridCommand } from '../components/patterns'
import { Button } from '../components/ui/button'
import { DateTimeText } from '../components/DateTimeText'
import type { Locale } from '../i18n'
import type { Session } from './api'
import { EntityWorkspace } from './EntityWorkspace'
import { PersonRef } from './person-directory'
import { financeApi, type FinanceChoice, type Invoice, type InvoiceKind, type InvoiceLineInput, type Invoices, type Payment } from './finance-api'
import { FinanceBadge, negated, NotConfigured, useFinanceLanguage, type FinanceCopy } from './finance-view'
import { ChoiceField } from './finance-choice'
import { endCommand, SupplyGrid, useSupplyPage } from './purchasing-list'
import { Amount, ashore, CommandNote, currencyOptions, dayText, decimalText, editText, Facts, forbiddenText, FormActions, HistoryPanel, Link, PageTop, ReadGate, routeVessel, Section, SelectField, StateBadge, StepPanel, Table, TextField, textOrNull, useSupplyCommand, useSupplyList, vesselOrShore, withShore, word } from './purchasing-view'
import { CheckedForm } from './checked-form'
import { FilesSection } from './FilesSection'

// NP-13 invoices: purchase invoices from suppliers (with the three-way match against the order and its goods receipts) and sales invoices to customers.
// The person who recorded an invoice never approves it for payment, also not under another account of the same person. Payments are records of what
// was paid outside POSEIDON; nothing is sent to a bank, and a wrong payment is reversed with a reason, never deleted.
const base = '/app/finance-invoices'
type Go = (href: string) => void
const states = ['DRAFT', 'SUBMITTED', 'APPROVED', 'REJECTED', 'CANCELLED']
const param = (name: string) => new URLSearchParams(window.location.search).get(name)
const at = (path: string, vessel: string | null) => vessel === null ? path : `${path}?vesselId=${vessel}`
const kindOf = (value: string | null): InvoiceKind => value === 'SALES' ? 'SALES' : 'PURCHASE'
const party = (r: Invoice) => r.kind === 'SALES' ? r.counterparty : r.supplierName
const today = () => new Date().toISOString().slice(0, 10)

export function FinanceInvoiceWorkspace() {
  const { c } = useFinanceLanguage()
  return <EntityWorkspace base={base} title={c.t_invoices} testId="finance-invoices" notFound={c.notFound}>{({ route, session, go, setDirty }) => route.view === 'list' ? <InvoiceList go={go}/>
    : route.view === 'new' ? <NewInvoice session={session} go={go} setDirty={setDirty}/> : <InvoiceOne key={route.id} id={route.id} edit={route.edit} cancel={route.action === 'cancel'} session={session} go={go} setDirty={setDirty}/>}</EntityWorkspace>
}

function InvoiceList({ go }: { go: Go }) {
  const { c } = useFinanceLanguage(), [kind, setKind] = useState<InvoiceKind>(() => kindOf(param('kind')))
  return <><PageTop title={c.t_invoices} intro={c.i_invoices} c={c} go={go}/>
    <div role="tablist" aria-label={c.kind} className="vessel-registry__actions">{(['PURCHASE', 'SALES'] as const).map(k => <Button key={k} role="tab" aria-selected={kind === k} variant={kind === k ? 'default' : 'outline'} size="sm"
      onClick={() => { setKind(k); history.replaceState(history.state, '', `${base}?kind=${k}`) }}>{c['k_' + k as 'k_PURCHASE']}</Button>)}</div>
    <KindList key={kind} kind={kind} go={go}/></>
}
function KindList({ kind, go }: { kind: InvoiceKind; go: Go }) {
  const { language, c } = useFinanceLanguage(), load = useCallback((params: string, signal: AbortSignal) => financeApi.invoices(`${params}&kind=${kind}`, signal), [kind]), list = useSupplyPage(load), data = list.data
  const columns = useMemo<GridColumn<Invoice>[]>(() => [
    { key: 'number', header: c.number, value: r => r.number, sortable: true }, { key: 'party', header: kind === 'SALES' ? c.counterparty : c.supplier, value: r => party(r), cell: r => party(r) ?? '—' },
    { key: 'externalNumber', header: c.externalNumber, value: r => r.externalNumber, cell: r => r.externalNumber ?? '—' },
    { key: 'issuedOn', header: c.issuedOn, value: r => r.issuedOn, sortable: true, cell: r => dayText(r.issuedOn, language) },
    { key: 'dueOn', header: c.dueOn, value: r => r.dueOn, sortable: true, cell: r => <>{dayText(r.dueOn, language)} {r.overdue && <FinanceBadge c={c} code="OVERDUE"/>}</> },
    { key: 'total', header: c.total, value: r => `${r.total} ${r.currency}`, align: 'end', sortable: true, cell: r => <Amount value={r.total} currency={r.currency} language={language}/> },
    { key: 'outstanding', header: c.outstanding, value: r => `${r.outstanding} ${r.currency}`, align: 'end', cell: r => <Amount value={r.outstanding} currency={r.currency} language={language}/> },
    ...(kind === 'PURCHASE' ? [{ key: 'match', header: c.match, value: (r: Invoice) => r.match.state, cell: (r: Invoice) => <FinanceBadge c={c} code={r.match.state} prefix="ma_"/> }] : []),
    { key: 'payment', header: c.payment, value: r => r.paymentState, cell: r => <FinanceBadge c={c} code={r.paymentState}/> },
    { key: 'overdue', header: c.OVERDUE, value: r => r.overdue ? c.yes : c.no, cell: r => r.overdue ? c.yes : c.no, filter: { kind: 'select', options: [{ value: 'true', label: c.yes }] } },
    { key: 'state', header: c.status, value: r => r.state, cell: r => <StateBadge c={c} code={r.state}/>, filter: { kind: 'select', options: states.map(value => ({ value, label: word(c, value) })) } }], [c, kind, language])
  const vesselOf = useCallback((r: Invoice) => vesselOrShore(c, r.vesselId, r.vesselCode, r.vesselName), [c]), vessels = useMemo(() => data ? withShore(c, data.vessels, data.showsShore, data.canWriteShore) : [], [c, data])
  const writes = vessels.some(v => v.canWrite)
  const commands: GridCommand<Invoice>[] = writes ? [{ key: 'edit', kind: 'edit', disabledReason: picked => picked[0]?.canEdit ? null : picked[0] && picked[0].state !== 'DRAFT' ? word(c, picked[0].state) : forbiddenText(language), run: picked => go(`${base}/${picked[0].id}/edit`) },
    endCommand(c, language, 'CANCEL', r => r.steps.find(s => s.action === 'CANCEL'), r => r.state, (r, query) => go(`${base}/${r.id}${query}`))] : []
  return <ReadGate data={data} error={list.error} onRetry={list.retry} language={language}>{d => <>
    {kind === 'PURCHASE' && !d.toleranceApproved && <p role="note" data-state="tolerance-not-configured">{c.noTolerance} <Link href="/app/finance-settings" go={go}>{c.t_settings}</Link></p>}
    <SupplyGrid id={`finance-invoices-${kind.toLowerCase()}`} label={c['k_' + kind as 'k_PURCHASE']} source={list} vessels={vessels} vesselOf={vesselOf} columns={columns} rowKey={r => r.id} rowLabel={r => `${r.number} ${party(r) ?? ''}`} onOpen={r => go(`${base}/${r.id}`)}
      onNew={writes ? v => go(`${base}/new?kind=${kind}&vessel=${v}`) : null} commands={commands}/></>}</ReadGate>
}

type FormProps = { session: Session | null; go: Go; setDirty: (dirty: boolean) => void }
const around = (kind: InvoiceKind) => (signal: AbortSignal) => financeApi.invoices(`pageSize=1&kind=${kind}`, signal)
function NewInvoice(props: FormProps) {
  const { language } = useFinanceLanguage(), [kind] = useState(() => kindOf(param('kind'))), list = useSupplyList(useMemo(() => around(kind), [kind])), vessel = routeVessel(param('vessel'))
  return <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data => { const ship = data.vessels.find(v => v.id === vessel)
    return (vessel === null ? param('vessel') === ashore && data.canWriteShore : ship?.canWrite) ? <InvoiceForm data={data} row={null} kind={kind} vessel={vessel} reload={() => undefined} {...props}/> : <p role="alert">{forbiddenText(language)}</p> }}</ReadGate>
}
function InvoiceOne({ id, edit, cancel, ...props }: FormProps & { id: string; edit: boolean; cancel: boolean }) {
  const { language } = useFinanceLanguage(), one = useSupplyList(useCallback((signal: AbortSignal) => financeApi.invoice(id, signal), [id]))
  return <ReadGate data={one.data} error={one.error} onRetry={one.retry} language={language}>{row => !edit ? <InvoiceRecord key={row.version} row={row} cancel={cancel} session={props.session} go={props.go} reload={one.retry}/>
    : row.canEdit ? <EditInvoice row={row} reload={one.retry} {...props}/> : <p role="alert">{forbiddenText(language)}</p>}</ReadGate>
}
function EditInvoice({ row, reload, ...props }: FormProps & { row: Invoice; reload: () => void }) {
  const { language } = useFinanceLanguage(), list = useSupplyList(useMemo(() => around(kindOf(row.kind)), [row.kind]))
  return <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data => <><InvoiceForm key={row.version} data={data} row={row} kind={kindOf(row.kind)} vessel={row.vesselId} reload={reload} {...props}/>
    <FilesSection owner={{ kind: 'invoice', id: row.id }} language={language}/></>}</ReadGate>
}
type Line = { description: string; quantity: string; unitPrice: string; taxAmount: string; orderLineNo: string }
const emptyLine = (): Line => ({ description: '', quantity: '', unitPrice: '', taxAmount: '', orderLineNo: '' })
function InvoiceForm({ data, row, kind, vessel, session, go, reload, setDirty }: FormProps & { data: Invoices; row: Invoice | null; kind: InvoiceKind; vessel: string | null; reload: () => void }) {
  const { language, c } = useFinanceLanguage(), command = useSupplyCommand(session), [id] = useState(() => row?.id ?? crypto.randomUUID())
  const [supplier, setSupplier] = useState<FinanceChoice | null>(() => row?.supplierId ? { id: row.supplierId, label: row.supplierName ?? '', detail: null, vesselId: null, currency: null } : null)
  const [order, setOrder] = useState<FinanceChoice | null>(() => row?.orderId ? { id: row.orderId, label: row.orderNumber ?? '', detail: null, vesselId: row.vesselId, currency: row.currency } : null)
  const [counterparty, setCounterparty] = useState(row?.counterparty ?? ''), [external, setExternal] = useState(row?.externalNumber ?? ''), [issued, setIssued] = useState(row?.issuedOn ?? ''), [due, setDue] = useState(row?.dueOn ?? '')
  const [currency, setCurrency] = useState(row?.currency ?? ''), [costCentre, setCostCentre] = useState(row?.costCentre ?? ''), [category, setCategory] = useState(row?.category ?? ''), [notes, setNotes] = useState(row?.notes ?? '')
  const [lines, setLines] = useState<Line[]>(() => row?.lines.map(l => ({ description: l.description, quantity: l.quantity, unitPrice: l.unitPrice, taxAmount: l.taxAmount, orderLineNo: l.orderLineNo?.toString() ?? '' })) ?? [emptyLine()])
  const change = (set: (v: string) => void) => (v: string) => { set(v); setDirty(true) }, line = (index: number, patch: Partial<Line>) => { setLines(all => all.map((l, i) => i === index ? { ...l, ...patch } : l)); setDirty(true) }
  const back = row ? `${base}/${row.id}` : base, ship = data.vessels.find(v => v.id === vessel), purchase = kind === 'PURCHASE'
  const body = () => ({ expectedVersion: row?.version ?? 0, kind, content: { supplierId: purchase ? supplier?.id ?? null : null, orderId: purchase ? order?.id ?? null : null, counterparty: purchase ? null : textOrNull(counterparty), externalNumber: textOrNull(external),
    issuedOn: issued || null, dueOn: due || null, currency, costCentre: textOrNull(costCentre), category: textOrNull(category), notes: textOrNull(notes),
    lines: lines.map((l): InvoiceLineInput => ({ description: l.description.trim(), quantity: l.quantity.trim(), unitPrice: l.unitPrice.trim(), taxAmount: textOrNull(l.taxAmount), orderLineNo: purchase && order && l.orderLineNo.trim() ? Number(l.orderLineNo) : null })) } })
  return <><PageTop title={row ? row.number : c['k_' + kind as 'k_PURCHASE']} intro={ship ? `${ship.code} · ${ship.name}` : c.shore} back={back} c={c} go={go}/>
    <CheckedForm language={language} className="vessel-registry__section purchasing-form" onSubmit={e => { e.preventDefault(); void command.send('PUT', at(`finance/invoices/${id}`, vessel), body(), () => { setDirty(false); reload(); go(`${base}/${id}`) }) }}>
      <CommandNote command={command} c={c} language={language}/><p className="vessel-registry__hint">{c.draftNote}</p>
      {purchase ? <div className="purchasing-form__row"><ChoiceField id="fi-supplier" label={c.supplier} kind="suppliers" value={supplier} onChange={v => { setSupplier(v); setOrder(null); if (v?.currency && !currency) setCurrency(v.currency); setDirty(true) }}/>
        <ChoiceField id="fi-order" label={c.order} kind="orders" params={supplier ? 'supplierId=' + supplier.id : ''} value={order} disabled={!supplier} onChange={v => { setOrder(v); if (v?.currency) setCurrency(v.currency); setDirty(true) }}/></div>
        : <TextField id="fi-counterparty" label={c.counterparty} value={counterparty} onChange={change(setCounterparty)}/>}
      <div className="purchasing-form__row"><TextField id="fi-external" label={c.externalNumber} value={external} max={60} onChange={change(setExternal)}/><TextField id="fi-issued" label={c.issuedOn} value={issued} type="date" onChange={change(setIssued)}/>
        <TextField id="fi-due" label={c.dueOn} value={due} type="date" onChange={change(setDue)}/><SelectField id="fi-currency" label={c.currency} value={currency} empty={c.choose} required options={currencyOptions(data.currencies, language)} onChange={change(setCurrency)}/></div>
      <div className="purchasing-form__row"><TextField id="fi-cost" label={c.costCentre} value={costCentre} max={60} onChange={change(setCostCentre)}/><TextField id="fi-category" label={c.category} value={category} max={60} onChange={change(setCategory)}/></div>
      {lines.map((l, i) => <fieldset key={i} className="purchasing-form__line"><legend>{c.line} {i + 1}</legend>
        <TextField id={`fi-desc-${i}`} label={c.description} value={l.description} required onChange={description => line(i, { description })}/>
        <div className="purchasing-form__row"><TextField id={`fi-qty-${i}`} label={c.quantity} value={l.quantity} max={24} decimal required hint={i === 0 ? c.decimalHint : undefined} onChange={quantity => line(i, { quantity })}/>
          <TextField id={`fi-price-${i}`} label={c.unitPrice} value={l.unitPrice} max={24} decimal required onChange={unitPrice => line(i, { unitPrice })}/><TextField id={`fi-tax-${i}`} label={c.tax} value={l.taxAmount} max={24} decimal onChange={taxAmount => line(i, { taxAmount })}/>
          {purchase && order && <TextField id={`fi-orderline-${i}`} label={c.orderLine} value={l.orderLineNo} type="number" onChange={orderLineNo => line(i, { orderLineNo })}/>}</div>
        {lines.length > 1 && <div><Button type="button" size="sm" variant="outline" aria-label={`${c.remove}: ${c.line} ${i + 1}`} onClick={() => { setLines(all => all.filter((_, n) => n !== i)); setDirty(true) }}>{c.remove}</Button></div>}</fieldset>)}
      <div><Button type="button" size="sm" variant="outline" onClick={() => { setLines(all => [...all, emptyLine()]); setDirty(true) }}>{c.addLine}</Button></div>
      {/* UAT-QA-031: how to enter tax stays next to the lines; that POSEIDON neither calculates nor files tax is in the About note. */}
      <p className="vessel-registry__hint">{firstSentence(c.taxNote)}</p><AboutNote language={language}>{afterFirstSentence(c.taxNote)}</AboutNote>
      <TextField id="fi-notes" label={c.notes} value={notes} max={2000} multiline onChange={change(setNotes)}/>
      <FormActions c={c} language={language} busy={command.busy} onCancel={() => { setDirty(false); go(back) }}/></CheckedForm></>
}

function baseText(row: Invoice, c: FinanceCopy, language: Locale) {
  if (row.baseState === 'NOT_CONFIGURED') return <NotConfigured c={c}/>
  if (row.baseState === 'PENDING') return <span data-state="PENDING">{c.basePending}</span>
  if (row.baseState === 'NO_RATE' || row.baseTotal === null || row.baseCurrency === null) return <span data-state="UNKNOWN">{c.unknown} · {c.noRateBase}</span>
  return <span><Amount value={row.baseTotal} currency={row.baseCurrency} language={language}/>{row.baseRate && <small> · {c.rate} {decimalText(row.baseRate.rate, language)} ({dayText(row.baseRate.rateOn, language)}, {row.baseRate.source})</small>}</span>
}
function InvoiceRecord({ row, cancel, session, go, reload }: { row: Invoice; cancel: boolean; session: Session | null; go: Go; reload: () => void }) {
  const { language, c } = useFinanceLanguage(), command = useSupplyCommand(session), m = row.match, percent = (value: string | null) => value === null ? <NotConfigured c={c}/> : `${decimalText(value, language)} %`
  return <><PageTop title={`${row.number}${party(row) ? ' · ' + party(row) : ''}`} badge={<><StateBadge c={c} code={row.state}/>{row.overdue && <FinanceBadge c={c} code="OVERDUE"/>}</>} intro={row.vesselId === null ? c.shore : `${row.vesselCode} · ${row.vesselName}`} back={base} c={c} go={go}
    actions={row.canEdit ? <Button variant="outline" onClick={() => go(`${base}/${row.id}/edit`)}>{editText(language)}</Button> : undefined}/>
    <CommandNote command={command} c={c} language={language}/>
    {row.missing.length > 0 && <p role="note" data-state="incomplete">{c.missingNote} {row.missing.map(x => word(c, x, 'm_')).join(', ')}</p>}
    {row.origin === 'PORTAL' && <p role="note" data-state="portal">{c.fromPortal}</p>}
    <Section id="fi-details" title={c.details}><Facts rows={[[c.kind, c['k_' + row.kind as 'k_PURCHASE']], [row.kind === 'SALES' ? c.counterparty : c.supplier, party(row)], ...(row.orderId ? [[c.order, <Link key="o" href={`/app/purchase-orders/${row.orderId}`} go={go}>{row.orderNumber ?? row.orderId}</Link>] as const] : []),
      [c.externalNumber, row.externalNumber], [c.issuedOn, row.issuedOn && dayText(row.issuedOn, language)], [c.dueOn, row.dueOn && dayText(row.dueOn, language)], [c.costCentre, row.costCentre], [c.category, row.category],
      [c.total, <Amount key="t" value={row.total} currency={row.currency} language={language}/>], [c.tax, <Amount key="x" value={row.taxTotal} currency={row.currency} language={language}/>], [c.baseTotal, baseText(row, c, language)],
      [c.APPROVED, row.approvedBy && <span key="a"><PersonRef id={row.approvedBy}/> · <DateTimeText value={row.approvedAt}/>{row.approvedMatch && <> · <FinanceBadge c={c} code={row.approvedMatch} prefix="ma_"/></>}</span>], [c.overrideReason, row.overrideReason], [c.notes, row.notes]]}/></Section>
    <Section id="fi-lines" title={c.lines}><Table label={c.lines} head={[c.line, c.description, c.quantity, c.unitPrice, c.tax, c.amount, c.orderLine]}>{row.lines.map(l => <tr key={l.lineNo}><td>{l.lineNo}</td><td>{l.description}</td><td>{decimalText(l.quantity, language)}</td>
      <td><Amount value={l.unitPrice} currency={row.currency} language={language}/></td><td><Amount value={l.taxAmount} currency={row.currency} language={language}/></td><td><Amount value={l.amount} currency={row.currency} language={language}/></td><td>{l.orderLineNo ?? '—'}</td></tr>)}</Table></Section>
    {row.kind === 'PURCHASE' && <Section id="fi-match" title={c.match}><p><FinanceBadge c={c} code={m.state} prefix="ma_"/></p>
      {m.state === 'UNKNOWN' && <p role="note" data-state="UNKNOWN">{c.matchUnknown} <Link href="/app/finance-settings" go={go}>{c.t_settings}</Link></p>}
      {m.state === 'MISMATCH' && <p role="note" data-state="MISMATCH">{c.mismatchNote}</p>}{m.state === 'NOT_APPLICABLE' && <p className="vessel-registry__hint">{c.noOrderNote}</p>}
      <Facts rows={[[c.priceTolerance, percent(m.priceTolerancePercent)], [c.quantityTolerance, percent(m.quantityTolerancePercent)]]}/>
      {m.state !== 'NOT_APPLICABLE' && <Table label={c.match} head={[c.line, c.orderLine, c.status, c.findings, c.orderedPrice, c.accepted, c.invoiced]}>{m.lines.map(l => <tr key={l.lineNo}><td>{l.lineNo}</td><td>{l.orderLineNo ?? '—'}</td>
        <td><FinanceBadge c={c} code={l.state} prefix="ma_"/></td><td>{l.findings.length ? l.findings.map(f => word(c, f, 'f_')).join('; ') : '—'}</td><td>{l.orderedPrice === null ? (m.pricesHidden ? <span data-state="WITHHELD">{c.withheld}</span> : '—') : <Amount value={l.orderedPrice} currency={row.currency} language={language}/>}</td>
        <td>{l.accepted === null ? '—' : decimalText(l.accepted, language)}</td><td>{l.invoiced === null ? '—' : decimalText(l.invoiced, language)}</td></tr>)}</Table>}</Section>}
    {/* UAT QA-055: the scanned invoice and its papers, by the invoice's own read and write rights; the typed references above stay. */}
    <FilesSection owner={{ kind: 'invoice', id: row.id }} language={language}/>
    <StepPanel c={c} language={language} steps={row.steps} busy={command.busy} focus={cancel} onStep={(action, reason) => void command.send('POST', at(`finance/invoices/${row.id}/steps`, row.vesselId), { expectedVersion: row.version, action, reason }, reload)}/>
    {row.steps.some(s => s.action === 'APPROVE' && s.refusal === 'separation_of_duties') && <p role="note" data-state="separation-of-duties">{c.recorderNote}</p>}
    <Payments row={row} session={session} reload={reload}/>
    <HistoryPanel c={c} history={row.history}/></>
}

function Payments({ row, session, reload }: { row: Invoice; session: Session | null; reload: () => void }) {
  const { language, c } = useFinanceLanguage(), command = useSupplyCommand(session), [amount, setAmount] = useState(''), [paidOn, setPaidOn] = useState(today), [method, setMethod] = useState(''), [reference, setReference] = useState('')
  const [reversing, setReversing] = useState<Payment | null>(null), [reason, setReason] = useState(''), methods = ['BANK_TRANSFER', 'CASH', 'CARD', 'CHEQUE', 'OFFSET', 'OTHER'].map(x => [x, word(c, x, 'pm_')] as const)
  const path = at(`finance/invoices/${row.id}/payments`, row.vesselId)
  return <Section id="fi-payments" title={c.payments}><p className="vessel-registry__hint">{c.paymentsNote}</p><CommandNote command={command} c={c} language={language}/>
    <Facts rows={[[c.paid, <Amount key="p" value={row.paid} currency={row.currency} language={language}/>], [c.outstanding, <Amount key="o" value={row.outstanding} currency={row.currency} language={language}/>], [c.payment, <FinanceBadge key="s" c={c} code={row.paymentState}/>]]}/>
    {row.payments.length > 0 && <Table label={c.payments} head={[c.date, c.amount, c.method, c.payReference, c.reason, c.person, '']}>{row.payments.map(p => <tr key={p.id} data-replaced={p.reversedById ? '' : undefined}><td>{dayText(p.paidOn, language)}<small><DateTimeText value={p.recordedAt}/></small></td>
      <td><Amount value={p.amount} currency={p.currency} language={language}/>{p.reversesId && <small>{c.reversal}</small>}{p.reversedById && <small>{c.reversed}</small>}</td><td>{word(c, p.method, 'pm_')}</td><td>{p.reference ?? '—'}</td><td>{p.reason ?? '—'}</td><td><PersonRef id={p.actorId}/></td>
      <td>{row.state === 'APPROVED' && !p.reversesId && !p.reversedById && <Button size="sm" variant="outline" disabled={command.busy} onClick={() => { setReversing(p); setReason('') }}>{c.reverse}</Button>}</td></tr>)}</Table>}
    {reversing && <CheckedForm language={language} className="purchasing-form" aria-label={c.reverse} onSubmit={e => { e.preventDefault(); void command.send('POST', path, { expectedVersion: row.version, amount: negated(reversing.amount), currency: reversing.currency, paidOn: today(), method: reversing.method, reference: reversing.reference, reversesId: reversing.id, reason: reason.trim() }, () => { setReversing(null); reload() }) }}>
      <p>{c.reverseNote.replace('{{amount}}', `${decimalText(reversing.amount, language)} ${reversing.currency}`)}</p><TextField id="fi-reverse-reason" label={c.reason} value={reason} max={2000} multiline required onChange={setReason}/>
      <FormActions c={c} language={language} busy={command.busy} label={c.reverse} onCancel={() => setReversing(null)}/></CheckedForm>}
    {row.canPay && <CheckedForm language={language} className="purchasing-form" aria-label={c.recordPayment} onSubmit={e => { e.preventDefault(); void command.send('POST', path, { expectedVersion: row.version, amount: amount.trim(), currency: row.currency, paidOn, method, reference: textOrNull(reference), reversesId: null, reason: null }, () => { setAmount(''); setReference(''); reload() }) }}>
      <h3>{c.recordPayment}</h3><div className="purchasing-form__row"><TextField id="fi-pay-amount" label={`${c.amount} (${row.currency})`} value={amount} max={24} decimal required hint={c.decimalHint} onChange={setAmount}/>
        <TextField id="fi-pay-date" label={c.paidOn} value={paidOn} type="date" required onChange={setPaidOn}/><SelectField id="fi-pay-method" label={c.method} value={method} empty={c.choose} required options={methods} onChange={setMethod}/>
        <TextField id="fi-pay-reference" label={c.payReference} value={reference} max={100} onChange={setReference}/></div>
      <FormActions c={c} language={language} busy={command.busy} label={c.recordPayment}/></CheckedForm>}
  </Section>
}
