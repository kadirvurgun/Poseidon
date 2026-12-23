import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react'
import { LanguageSelector } from '../components/LanguageSelector'
import { Badge, type BadgeTone } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { DateTimeText } from '../components/DateTimeText'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { identityCall } from '../identity/identity-http'
import { ApiError } from './api'
import { portalPage, type PortalOrder, type PortalReceipt, type PortalRfq, type PortalView } from './finance-api'
import { decimalText, refusalText } from './purchasing-view'
import './purchasing.css'
import './supplier-portal.css'

// NP-13 public supplier portal (/app/supplier-portal#<secret>). No sign-in and no application menu: the secret of the link is the only key. It is read
// from the address fragment (never sent as a query, so it stays out of server logs and Referer headers), the fragment is cleared at once, and the
// secret travels in the body of each request. Every refusal of the link is the same neutral sentence. What the supplier sends is a proposal: the
// company still has to accept it.
export const supplierPortalCopy = localizedCopy('SupplierPortal_tsx_copy')
type Copy = (typeof supplierPortalCopy)[Locale]
const storageKey = 'poseidon.supplier-portal'
const tokenShape = /^[A-Za-z0-9_.-]{16,512}$/
function storage(): Storage | null { try { return window.sessionStorage } catch { return null } }
/** Reads the secret once: from the fragment (then removed from the address bar) or from this tab's session storage after a reload. */
export function takePortalToken(): string | null {
  const url = new URL(window.location.href), fragment = url.hash.replace(/^#/, '')
  if (url.hash !== '' || url.search !== '') history.replaceState(null, '', portalPage)
  if (fragment) {
    if (!tokenShape.test(fragment)) return null
    try { storage()?.setItem(storageKey, fragment) } catch { /* The secret then lives in memory only. */ }
    return fragment
  }
  let stored: string | null
  try { stored = storage()?.getItem(storageKey) ?? null } catch { stored = null }
  return stored && tokenShape.test(stored) ? stored : null
}
const forget = () => { try { storage()?.removeItem(storageKey) } catch { /* Storage unavailable. */ } }

type State = { kind: 'loading' } | { kind: 'no-link' } | { kind: 'unavailable' } | { kind: 'rate-limited' } | { kind: 'error' } | { kind: 'ready'; view: PortalView }
const failure = (e: unknown): State => !(e instanceof ApiError) ? { kind: 'error' } : e.status === 409 || e.status === 404 || e.code === 'portal_link_unavailable' ? { kind: 'unavailable' } : e.status === 429 ? { kind: 'rate-limited' } : { kind: 'error' }
const tones: Record<string, BadgeTone> = { RECEIVED: 'info', ACCEPTED: 'success', DECLINED: 'neutral' }
const word = (t: Copy, key: string) => (t as Record<string, string>)[key] ?? key
const day = (value: string | null, language: Locale) => value ? new Intl.DateTimeFormat(language, { dateStyle: 'medium', timeZone: 'UTC' }).format(new Date(value + 'T00:00:00Z')) : '—'
const blank = (value: string) => value.trim() === '' ? null : value.trim()

export function SupplierPortalPage() {
  const [language, setLanguage] = useAppLanguage(), t = supplierPortalCopy[language], [token] = useState(takePortalToken), [state, setState] = useState<State>(() => token ? { kind: 'loading' } : { kind: 'no-link' }), [attempt, setAttempt] = useState(0)
  const [sent, setSent] = useState<PortalReceipt | null>(null)
  useEffect(() => { document.title = `POSEIDON · ${t.title}` }, [t.title])
  useEffect(() => {
    if (!token) return
    const controller = new AbortController()
    identityCall<PortalView>('supplier-portal/view', { body: { token }, signal: controller.signal })
      .then(view => { if (!controller.signal.aborted) setState(view?.schemaVersion === 'supplier-portal.v1' ? { kind: 'ready', view } : { kind: 'error' }) })
      .catch(e => { if (controller.signal.aborted) return; const next = failure(e); if (next.kind === 'unavailable') forget(); setState(next) })
    return () => controller.abort()
  }, [token, attempt])
  const reload = useCallback((receipt: PortalReceipt) => { setSent(receipt); setAttempt(n => n + 1) }, [])
  return <div className="supplier-portal" data-testid="supplier-portal" data-state={state.kind}>
    <header className="supplier-portal__top"><strong>POSEIDON</strong><span>{t.title}</span><LanguageSelector locale={language} onChange={setLanguage}/></header>
    <main id="main" className="supplier-portal__main">
      <h1>{t.title}</h1><p className="vessel-registry__hint">{t.intro}</p>
      {state.kind === 'loading' && <p role="status">{t.loading}</p>}
      {state.kind === 'no-link' && <p role="alert">{t.noLink}</p>}
      {state.kind === 'unavailable' && <p role="alert" data-code="portal_link_unavailable">{t.unavailable}</p>}
      {state.kind === 'rate-limited' && <p role="alert">{t.rateLimited}</p>}
      {state.kind === 'error' && <div role="alert"><p>{t.error}</p><Button variant="outline" onClick={() => setAttempt(n => n + 1)}>{t.retry}</Button></div>}
      {sent && <p role="status" data-state="sent" className="supplier-portal__sent">{t.sent} {t.mustAccept}</p>}
      {state.kind === 'ready' && token && <Portal view={state.view} token={token} t={t} language={language} onSent={reload} onLost={() => { forget(); setState({ kind: 'unavailable' }) }}/>}
    </main>
  </div>
}

function Portal({ view, token, t, language, onSent, onLost }: { view: PortalView; token: string; t: Copy; language: Locale; onSent: (r: PortalReceipt) => void; onLost: () => void }) {
  return <>
    <dl className="vessel-registry__facts"><div><dt>{t.supplier}</dt><dd>{view.supplierName}</dd></div><div><dt>{t.validUntilLink}</dt><dd><DateTimeText value={view.expiresAt}/></dd></div></dl>
    {view.allowQuotes && <section aria-labelledby="sp-rfqs" className="vessel-registry__section"><h2 id="sp-rfqs">{t.rfqs}</h2>{view.rfqs.length === 0 ? <p>{t.none}</p>
      : view.rfqs.map(r => <QuoteForm key={r.id} rfq={r} token={token} t={t} language={language} onSent={onSent} onLost={onLost}/>)}</section>}
    {view.allowInvoices && <section aria-labelledby="sp-orders" className="vessel-registry__section"><h2 id="sp-orders">{t.orders}</h2>{view.orders.length === 0 ? <p>{t.none}</p>
      : view.orders.map(o => <InvoiceForm key={o.id} order={o} token={token} t={t} language={language} onSent={onSent} onLost={onLost}/>)}</section>}
    <section aria-labelledby="sp-mine" className="vessel-registry__section"><h2 id="sp-mine">{t.mine}</h2>{view.submissions.length === 0 ? <p>{t.none}</p>
      : <div className="purchasing-table" tabIndex={0} role="group" aria-label={t.mine}><table><thead><tr><th scope="col">{t.date}</th><th scope="col">{t.kind}</th><th scope="col">{t.reference}</th><th scope="col">{t.status}</th><th scope="col">{t.reason}</th></tr></thead>
        <tbody>{view.submissions.map(s => <tr key={s.id}><td><DateTimeText value={s.submittedAt}/></td><td>{word(t, 'k_' + s.kind)}</td><td>{s.reference ?? '—'}</td><td><Badge tone={tones[s.state] ?? 'unknown'} data-state={s.state}>{word(t, 's_' + s.state)}</Badge></td><td>{s.decisionReason ?? '—'}</td></tr>)}</tbody></table></div>}</section>
  </>
}

/** One send at a time. The submission id is kept until the server confirms, so a retry after a lost answer is recorded once. */
function useSend(path: string, onSent: (r: PortalReceipt) => void, onLost: () => void) {
  const [busy, setBusy] = useState(false), [error, setError] = useState<string | null>(null), id = useRef(crypto.randomUUID())
  const send = async (token: string, content: unknown, t: Copy, language: Locale) => {
    if (busy) return
    setBusy(true); setError(null)
    try { const receipt = await identityCall<PortalReceipt>(path, { body: { token, submissionId: id.current, content }, signal: new AbortController().signal }); id.current = crypto.randomUUID(); onSent(receipt) }
    catch (e) {
      const next = failure(e)
      if (next.kind === 'unavailable' && e instanceof ApiError && e.code === 'portal_link_unavailable') onLost()
      else setError(e instanceof ApiError && e.status === 409 && e.code !== 'request_failed' ? refusalText(e.code, language) : e instanceof ApiError && (e.status === 400 || e.status === 422) ? t.invalid : next.kind === 'rate-limited' ? t.rateLimited : t.error)
    } finally { setBusy(false) }
  }
  return { busy, error, send }
}
const Field = ({ id, label, children }: { id: string; label: string; children: ReactNode }) => <div className="form-field"><label htmlFor={id}>{label}</label>{children}</div>

function QuoteForm({ rfq, token, t, language, onSent, onLost }: { rfq: PortalRfq; token: string; t: Copy; language: Locale; onSent: (r: PortalReceipt) => void; onLost: () => void }) {
  const command = useSend('supplier-portal/quotes', onSent, onLost), [open, setOpen] = useState(false), [reference, setReference] = useState(''), [currency, setCurrency] = useState(''), [validUntil, setValidUntil] = useState(''), [remarks, setRemarks] = useState('')
  const [lines, setLines] = useState(() => rfq.lines.map(l => ({ lineNo: l.lineNo, unitPrice: '', leadTimeDays: '', remarks: '' }))), p = `sp-q-${rfq.id}`
  const line = (i: number, patch: Partial<(typeof lines)[number]>) => setLines(all => all.map((l, n) => n === i ? { ...l, ...patch } : l))
  return <article className="purchasing-form__line"><h3>{rfq.number}{rfq.dueOn && <small> · {t.answerBy} {day(rfq.dueOn, language)}</small>}</h3>
    <div className="purchasing-table" tabIndex={0} role="group" aria-label={rfq.number}><table><thead><tr><th scope="col">{t.line}</th><th scope="col">{t.description}</th><th scope="col">{t.quantity}</th><th scope="col">{t.neededBy}</th></tr></thead>
      <tbody>{rfq.lines.map(l => <tr key={l.lineNo}><td>{l.lineNo}</td><td>{l.description}</td><td>{decimalText(l.quantity, language)} {l.unit}</td><td>{day(l.neededBy, language)}</td></tr>)}</tbody></table></div>
    {!open ? <div><Button variant="outline" onClick={() => setOpen(true)}>{t.sendQuote}</Button></div> : <form className="purchasing-form" aria-label={`${t.sendQuote}: ${rfq.number}`} onSubmit={e => {
      e.preventDefault()
      void command.send(token, { rfqId: rfq.id, reference: reference.trim(), currency: currency.trim().toUpperCase(), validUntil, remarks: blank(remarks),
        lines: lines.filter(l => l.unitPrice.trim() !== '').map(l => ({ lineNo: l.lineNo, unitPrice: l.unitPrice.trim(), leadTimeDays: l.leadTimeDays.trim() === '' ? null : Number(l.leadTimeDays), remarks: blank(l.remarks) })) }, t, language)
    }}>
      {command.error && <p role="alert">{command.error}</p>}
      <div className="purchasing-form__row"><Field id={`${p}-ref`} label={t.reference}><input id={`${p}-ref`} value={reference} maxLength={60} required onChange={e => setReference(e.target.value)}/></Field>
        <Field id={`${p}-cur`} label={t.currency}><input id={`${p}-cur`} value={currency} maxLength={3} minLength={3} required pattern="[A-Za-z]{3}" dir="ltr" onChange={e => setCurrency(e.target.value)}/></Field>
        <Field id={`${p}-valid`} label={t.validUntil}><input id={`${p}-valid`} type="date" value={validUntil} required onChange={e => setValidUntil(e.target.value)}/></Field></div>
      {lines.map((l, i) => <fieldset key={l.lineNo} className="purchasing-form__row"><legend>{t.line} {l.lineNo}</legend>
        <Field id={`${p}-price-${i}`} label={t.unitPrice}><input id={`${p}-price-${i}`} value={l.unitPrice} inputMode="decimal" dir="ltr" maxLength={24} onChange={e => line(i, { unitPrice: e.target.value })}/></Field>
        <Field id={`${p}-lead-${i}`} label={t.leadTime}><input id={`${p}-lead-${i}`} type="number" min={0} value={l.leadTimeDays} onChange={e => line(i, { leadTimeDays: e.target.value })}/></Field>
        <Field id={`${p}-rem-${i}`} label={t.remarks}><input id={`${p}-rem-${i}`} value={l.remarks} maxLength={500} onChange={e => line(i, { remarks: e.target.value })}/></Field></fieldset>)}
      <p className="vessel-registry__hint">{t.emptyPrice}</p>
      <Field id={`${p}-remarks`} label={t.remarks}><textarea id={`${p}-remarks`} value={remarks} maxLength={2000} onChange={e => setRemarks(e.target.value)}/></Field>
      <div className="vessel-registry__actions"><Button type="submit" disabled={command.busy}>{t.send}</Button><Button type="button" variant="outline" disabled={command.busy} onClick={() => setOpen(false)}>{t.cancel}</Button></div></form>}
  </article>
}

function InvoiceForm({ order, token, t, language, onSent, onLost }: { order: PortalOrder; token: string; t: Copy; language: Locale; onSent: (r: PortalReceipt) => void; onLost: () => void }) {
  const command = useSend('supplier-portal/invoices', onSent, onLost), [open, setOpen] = useState(false), [external, setExternal] = useState(''), [issued, setIssued] = useState(''), [due, setDue] = useState(''), [currency, setCurrency] = useState(order.currency), [notes, setNotes] = useState('')
  const [lines, setLines] = useState(() => order.lines.map(l => ({ orderLineNo: l.lineNo, description: l.description, quantity: l.accepted, unitPrice: l.unitPrice, taxAmount: '', on: true }))), p = `sp-i-${order.id}`
  const line = (i: number, patch: Partial<(typeof lines)[number]>) => setLines(all => all.map((l, n) => n === i ? { ...l, ...patch } : l))
  return <article className="purchasing-form__line"><h3>{order.number}{order.orderRevision > 1 && <small> · {t.revision} {order.orderRevision}</small>}</h3>
    <div className="purchasing-table" tabIndex={0} role="group" aria-label={order.number}><table><thead><tr><th scope="col">{t.line}</th><th scope="col">{t.description}</th><th scope="col">{t.quantity}</th><th scope="col">{t.unitPrice}</th><th scope="col">{t.accepted}</th></tr></thead>
      <tbody>{order.lines.map(l => <tr key={l.lineNo}><td>{l.lineNo}</td><td>{l.description}</td><td>{decimalText(l.quantity, language)} {l.unit}</td><td><bdi>{decimalText(l.unitPrice, language)} {order.currency}</bdi></td><td>{decimalText(l.accepted, language)} {l.unit}</td></tr>)}</tbody></table></div>
    <p className="vessel-registry__hint">{t.total}: <bdi>{decimalText(order.total, language)} {order.currency}</bdi>{order.deliveryOn && <> · {t.deliveryOn} {day(order.deliveryOn, language)}</>}</p>
    {!open ? <div><Button variant="outline" onClick={() => setOpen(true)}>{t.sendInvoice}</Button></div> : <form className="purchasing-form" aria-label={`${t.sendInvoice}: ${order.number}`} onSubmit={e => {
      e.preventDefault()
      void command.send(token, { orderId: order.id, externalNumber: external.trim(), issuedOn: issued, dueOn: due || null, currency: currency.trim().toUpperCase(), notes: blank(notes),
        lines: lines.filter(l => l.on).map(l => ({ description: l.description.trim(), quantity: l.quantity.trim(), unitPrice: l.unitPrice.trim(), taxAmount: blank(l.taxAmount), orderLineNo: l.orderLineNo })) }, t, language)
    }}>
      {command.error && <p role="alert">{command.error}</p>}
      <div className="purchasing-form__row"><Field id={`${p}-ext`} label={t.invoiceNumber}><input id={`${p}-ext`} value={external} maxLength={60} required onChange={e => setExternal(e.target.value)}/></Field>
        <Field id={`${p}-issued`} label={t.issuedOn}><input id={`${p}-issued`} type="date" value={issued} required onChange={e => setIssued(e.target.value)}/></Field>
        <Field id={`${p}-due`} label={t.dueOn}><input id={`${p}-due`} type="date" value={due} onChange={e => setDue(e.target.value)}/></Field>
        <Field id={`${p}-cur`} label={t.currency}><input id={`${p}-cur`} value={currency} maxLength={3} minLength={3} required pattern="[A-Za-z]{3}" dir="ltr" onChange={e => setCurrency(e.target.value)}/></Field></div>
      {lines.map((l, i) => <fieldset key={l.orderLineNo} className="purchasing-form__row"><legend>{t.line} {l.orderLineNo}</legend>
        <label className="purchasing-check"><input type="checkbox" checked={l.on} onChange={e => line(i, { on: e.target.checked })}/> {t.include}</label>
        <Field id={`${p}-qty-${i}`} label={t.quantity}><input id={`${p}-qty-${i}`} value={l.quantity} inputMode="decimal" dir="ltr" maxLength={24} disabled={!l.on} required={l.on} onChange={e => line(i, { quantity: e.target.value })}/></Field>
        <Field id={`${p}-price-${i}`} label={t.unitPrice}><input id={`${p}-price-${i}`} value={l.unitPrice} inputMode="decimal" dir="ltr" maxLength={24} disabled={!l.on} required={l.on} onChange={e => line(i, { unitPrice: e.target.value })}/></Field>
        <Field id={`${p}-tax-${i}`} label={t.tax}><input id={`${p}-tax-${i}`} value={l.taxAmount} inputMode="decimal" dir="ltr" maxLength={24} disabled={!l.on} onChange={e => line(i, { taxAmount: e.target.value })}/></Field></fieldset>)}
      <Field id={`${p}-notes`} label={t.notes}><textarea id={`${p}-notes`} value={notes} maxLength={2000} onChange={e => setNotes(e.target.value)}/></Field>
      <div className="vessel-registry__actions"><Button type="submit" disabled={command.busy}>{t.send}</Button><Button type="button" variant="outline" disabled={command.busy} onClick={() => setOpen(false)}>{t.cancel}</Button></div></form>}
  </article>
}
