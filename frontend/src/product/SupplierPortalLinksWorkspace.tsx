import { useCallback, useMemo, useState } from 'react'
import { type GridColumn, type GridCommand } from '../components/patterns'
import { Button } from '../components/ui/button'
import { DateTimeText } from '../components/DateTimeText'
import type { Session } from './api'
import { EntityWorkspace } from './EntityWorkspace'
import { PersonRef } from './person-directory'
import { financeApi, portalUrl, type FinanceChoice, type PortalLink, type PortalLinks, type PortalSubmission } from './finance-api'
import { FinanceBadge, useFinanceLanguage, type FinanceCopy } from './finance-view'
import { SupplyGrid, useSupplyPage } from './purchasing-list'
import { Amount, Check, CommandNote, dayText, decimalText, Facts, forbiddenText, FormActions, Link, PageTop, ReadGate, refusalText, Section, Table, TextField, textOrNull, useSupplyCommand, useSupplyList, word } from './purchasing-view'
import { ChoiceField } from './finance-choice'
import { CheckedForm } from './checked-form'

// NP-13 supplier portal links and the inbox of what suppliers sent through them. A link belongs to one supplier, is valid for the approved number of
// days or until it is revoked, and only the hash of its secret is kept: the full address is shown once, when it is issued. What a supplier sends is a
// proposal; it counts only after a person of the company accepts it.
const base = '/app/supplier-portal-links'
type Go = (href: string) => void
type Tab = 'links' | 'submissions'
const param = (name: string) => new URLSearchParams(window.location.search).get(name)

export function SupplierPortalLinksWorkspace() {
  const { c } = useFinanceLanguage()
  return <EntityWorkspace base={base} title={c.t_portal} testId="supplier-portal-links" notFound={c.notFound}>{({ route, session, go }) => route.view === 'new' ? <IssueLink session={session} go={go}/> : <PortalLists session={session} go={go}/>}</EntityWorkspace>
}
function PortalLists({ session, go }: { session: Session | null; go: Go }) {
  const { c } = useFinanceLanguage(), [tab, setTab] = useState<Tab>(() => param('tab') === 'submissions' ? 'submissions' : 'links')
  return <><PageTop title={c.t_portal} intro={c.i_portal} c={c} go={go}/>
    <div role="tablist" aria-label={c.t_portal} className="vessel-registry__actions">{(['links', 'submissions'] as const).map(t => <Button key={t} role="tab" aria-selected={tab === t} variant={tab === t ? 'default' : 'outline'} size="sm"
      onClick={() => { setTab(t); history.replaceState(history.state, '', `${base}?tab=${t}`) }}>{t === 'links' ? c.links : c.submissions}</Button>)}</div>
    {tab === 'links' ? <LinkList session={session} go={go}/> : <SubmissionList session={session} go={go}/>}</>
}

const linkStates = ['ACTIVE', 'EXPIRED', 'REVOKED']
function LinkList({ session, go }: { session: Session | null; go: Go }) {
  const { language, c } = useFinanceLanguage(), list = useSupplyPage(financeApi.links), [revoking, setRevoking] = useState<PortalLink | null>(null)
  const columns = useMemo<GridColumn<PortalLink>[]>(() => [{ key: 'supplier', header: c.supplier, value: r => `${r.supplierCode} ${r.supplierName}` },
    { key: 'rights', header: c.allowed, value: r => [r.allowQuotes && c.allowQuotes, r.allowInvoices && c.allowInvoices].filter(Boolean).join(', ') },
    { key: 'createdAt', header: c.issued, value: r => r.createdAt, sortable: true, cell: r => <DateTimeText value={r.createdAt}/> }, { key: 'expiresAt', header: c.expires, value: r => r.expiresAt, sortable: true, cell: r => <DateTimeText value={r.expiresAt}/> },
    { key: 'state', header: c.status, value: r => r.state, cell: r => <FinanceBadge c={c} code={r.state} prefix="l_"/>, filter: { kind: 'select', options: linkStates.map(value => ({ value, label: word(c, value, 'l_') })) } }], [c])
  return <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data => { const commands: GridCommand<PortalLink>[] = data.canIssue ? [{ key: 'revoke', kind: 'retire', label: c.revoke, selection: 'one', disabledReason: rows => rows[0]?.canRevoke ? null : word(c, rows[0]?.state, 'l_'), run: rows => setRevoking(rows[0]) }] : []
    return <>{data.linkDays === null && <p role="note" data-state="portal-lifetime-not-configured">{refusalText('portal_lifetime_not_configured', language)} <Link href="/app/finance-settings" go={go}>{c.t_settings}</Link></p>}
      {revoking && <Revoke link={revoking} session={session} done={() => { setRevoking(null); list.retry() }}/>}
      <SupplyGrid id="supplier-portal-links" label={c.links} source={list} columns={columns} rowKey={r => r.id} rowLabel={r => r.supplierName} onOpen={r => setRevoking(r.canRevoke ? r : null)} onNew={data.canIssue ? () => go(`${base}/new`) : null} commands={commands}/></>
  }}</ReadGate>
}
function Revoke({ link, session, done }: { link: PortalLink; session: Session | null; done: () => void }) {
  const { language, c } = useFinanceLanguage(), command = useSupplyCommand(session), [reason, setReason] = useState('')
  return <CheckedForm language={language} className="vessel-registry__section purchasing-form" aria-label={c.revoke} onSubmit={e => { e.preventDefault(); void command.send('POST', `finance/portal-links/${link.id}/revoke`, { expectedVersion: link.version, reason: reason.trim() }, done) }}>
    <h2>{c.revoke}: {link.supplierName}</h2><CommandNote command={command} c={c} language={language}/><p className="vessel-registry__hint">{c.revokeNote}</p>
    <TextField id="pl-revoke-reason" label={c.reason} value={reason} max={2000} multiline required onChange={setReason}/><FormActions c={c} language={language} busy={command.busy} label={c.revoke} onCancel={done}/></CheckedForm>
}

const frame = (signal: AbortSignal) => financeApi.links('pageSize=1', signal)
function IssueLink({ session, go }: { session: Session | null; go: Go }) {
  const { language, c } = useFinanceLanguage(), list = useSupplyList(frame)
  return <><PageTop title={c.issueLink} back={base} c={c} go={go}/><ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data => !data.canIssue ? <p role="alert">{forbiddenText(language)}</p>
    : data.linkDays === null ? <p role="alert" data-state="portal-lifetime-not-configured">{refusalText('portal_lifetime_not_configured', language)} <Link href="/app/finance-settings" go={go}>{c.t_settings}</Link></p> : <IssueForm data={data} session={session}/>}</ReadGate></>
}
function IssueForm({ data, session }: { data: PortalLinks; session: Session | null }) {
  const { language, c } = useFinanceLanguage(), command = useSupplyCommand(session), [id] = useState(() => crypto.randomUUID()), [supplier, setSupplier] = useState<FinanceChoice | null>(null), [days, setDays] = useState(String(data.linkDays ?? ''))
  const [quotes, setQuotes] = useState(true), [invoices, setInvoices] = useState(false), [note, setNote] = useState(''), [issued, setIssued] = useState<PortalLink | null>(null)
  if (issued) return <OneTimeLink link={issued}/>
  return <CheckedForm language={language} className="vessel-registry__section purchasing-form" onSubmit={e => { e.preventDefault(); void command.send<PortalLink>('POST', 'finance/portal-links', { id, supplierId: supplier?.id, days: Number(days), allowQuotes: quotes, allowInvoices: invoices, note: textOrNull(note) }, setIssued) }}>
    <CommandNote command={command} c={c} language={language}/><p className="vessel-registry__hint">{c.issueNote}</p>
    <ChoiceField id="pl-supplier" label={c.supplier} kind="suppliers" value={supplier} required onChange={setSupplier}/>
    <TextField id="pl-days" label={c.validDays} hint={c.validDaysHint.replace('{{max}}', String(data.linkDays))} value={days} type="number" required onChange={setDays}/>
    <fieldset className="purchasing-form__line"><legend>{c.allowed}</legend><Check label={c.allowQuotes} checked={quotes} onChange={setQuotes}/><Check label={c.allowInvoices} checked={invoices} onChange={setInvoices}/></fieldset>
    <TextField id="pl-note" label={c.notes} value={note} max={500} multiline onChange={setNote}/>
    <FormActions c={c} language={language} busy={command.busy} label={c.issueLink}/></CheckedForm>
}
/** The secret is in this answer only. It is not kept by the browser either; leaving the page loses it, and a new link has to be issued. */
function OneTimeLink({ link }: { link: PortalLink }) {
  const { c } = useFinanceLanguage(), [copied, setCopied] = useState<'copied' | 'failed' | null>(null), url = link.token ? portalUrl(window.location.origin, link.token) : null
  return <section className="vessel-registry__section purchasing-form" aria-labelledby="pl-issued"><h2 id="pl-issued">{c.linkIssued}: {link.supplierName}</h2>
    {url ? <><p role="alert" data-state="shown-once">{c.shownOnce}</p><label htmlFor="pl-url">{c.portalAddress}</label><input id="pl-url" readOnly value={url} dir="ltr" onFocus={e => e.currentTarget.select()}/>
      <div className="vessel-registry__actions"><Button type="button" onClick={async () => { try { await navigator.clipboard.writeText(url); setCopied('copied') } catch { setCopied('failed') } }}>{c.copy}</Button></div>
      {copied && <p role="status">{copied === 'copied' ? c.copied : c.copyFailed}</p>}</> : <p role="alert">{c.tokenGone}</p>}
    <Facts rows={[[c.expires, <DateTimeText key="e" value={link.expiresAt}/>], [c.allowed, [link.allowQuotes && c.allowQuotes, link.allowInvoices && c.allowInvoices].filter(Boolean).join(', ')]]}/></section>
}

// ---- Inbox ---------------------------------------------------------------------------------------------------------------------------------
const submissionStates = ['RECEIVED', 'ACCEPTED', 'DECLINED']
const onVessel = (r: PortalSubmission) => ({ vesselId: r.vesselId, vesselCode: r.vesselCode, vesselName: '' })
function SubmissionList({ session, go }: { session: Session | null; go: Go }) {
  const { language, c } = useFinanceLanguage(), list = useSupplyPage(financeApi.submissions), [open, setOpen] = useState<PortalSubmission | null>(null)
  const columns = useMemo<GridColumn<PortalSubmission>[]>(() => [{ key: 'submittedAt', header: c.date, value: r => r.submittedAt, sortable: true, cell: r => <DateTimeText value={r.submittedAt}/> }, { key: 'supplier', header: c.supplier, value: r => r.supplierName },
    { key: 'kind', header: c.kind, value: r => r.kind, cell: r => word(c, r.kind, 'sk_'), filter: { kind: 'select', options: ['QUOTE', 'INVOICE'].map(value => ({ value, label: word(c, value, 'sk_') })) } },
    { key: 'about', header: c.about, value: r => r.rfqNumber ?? r.orderNumber, cell: r => r.rfqNumber ?? r.orderNumber ?? '—' },
    { key: 'state', header: c.status, value: r => r.state, sortable: true, cell: r => <FinanceBadge c={c} code={r.state} prefix="s_"/>, filter: { kind: 'select', options: submissionStates.map(value => ({ value, label: word(c, value, 's_') })) } }], [c])
  const done = useCallback(() => { setOpen(null); list.retry() }, [list])
  return <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data => <>
    <p className="vessel-registry__hint">{c.inboxNote}</p>{open && <SubmissionPanel key={open.id} row={open} session={session} go={go} done={done} close={() => setOpen(null)}/>}
    <SupplyGrid id="supplier-portal-submissions" label={c.submissions} source={list} vessels={data.vessels} vesselOf={onVessel} columns={columns} rowKey={r => r.id} rowLabel={r => `${r.supplierName} ${word(c, r.kind, 'sk_')}`} onOpen={setOpen} onNew={null}/></>}</ReadGate>
}
type Any = Record<string, unknown>
const text = (value: unknown) => value === null || value === undefined || value === '' ? '—' : String(value)
function Content({ row, c }: { row: PortalSubmission; c: FinanceCopy }) {
  const { language } = useFinanceLanguage(), x = (row.content ?? {}) as Any, lines = Array.isArray(x.lines) ? x.lines as Any[] : [], currency = String(x.currency ?? '')
  const money = (value: unknown) => typeof value === 'string' ? <Amount value={value} currency={currency} language={language}/> : '—'
  if (row.kind === 'QUOTE') return <><Facts rows={[[c.rfq, row.rfqNumber], [c.reference, text(x.reference)], [c.currency, currency], [c.validUntil, typeof x.validUntil === 'string' ? dayText(x.validUntil, language) : '—'], [c.remarks, text(x.remarks)]]}/>
    <Table label={c.lines} head={[c.line, c.unitPrice, c.leadTime, c.remarks]}>{lines.map((l, i) => <tr key={i}><td>{text(l.lineNo)}</td><td>{row.pricesHidden ? <span data-state="WITHHELD">{c.withheld}</span> : money(l.unitPrice)}</td><td>{text(l.leadTimeDays)}</td><td>{text(l.remarks)}</td></tr>)}</Table></>
  return <><Facts rows={[[c.order, row.orderNumber], [c.externalNumber, text(x.externalNumber)], [c.issuedOn, typeof x.issuedOn === 'string' ? dayText(x.issuedOn, language) : '—'], [c.dueOn, typeof x.dueOn === 'string' ? dayText(x.dueOn, language) : '—'], [c.currency, currency], [c.notes, text(x.notes)]]}/>
    <Table label={c.lines} head={[c.line, c.description, c.quantity, c.unitPrice, c.tax, c.orderLine]}>{lines.map((l, i) => <tr key={i}><td>{i + 1}</td><td>{text(l.description)}</td><td>{typeof l.quantity === 'string' ? decimalText(l.quantity, language) : '—'}</td><td>{money(l.unitPrice)}</td><td>{l.taxAmount == null ? '—' : money(l.taxAmount)}</td><td>{text(l.orderLineNo)}</td></tr>)}</Table></>
}
function SubmissionPanel({ row, session, go, done, close }: { row: PortalSubmission; session: Session | null; go: Go; done: () => void; close: () => void }) {
  const { language, c } = useFinanceLanguage(), command = useSupplyCommand(session), [reason, setReason] = useState('')
  const decide = (decision: 'ACCEPT' | 'DECLINE') => void command.send('POST', `finance/portal-submissions/${row.id}/decision?vesselId=${row.vesselId}`, { expectedVersion: row.version, decision, reason: textOrNull(reason) }, done)
  const result = row.resultId && (row.kind === 'QUOTE' ? row.rfqId && `/app/purchase-rfqs/${row.rfqId}` : `/app/finance-invoices/${row.resultId}`)
  const buttons = [['ACCEPT', row.acceptRefusal, c.accept], ['DECLINE', row.declineRefusal, c.decline]] as const, shown = buttons.filter(([, refusal]) => refusal !== 'invalid_state')
  return <Section id="ps-detail" title={`${word(c, row.kind, 'sk_')} · ${row.supplierName}`}>
    <p><FinanceBadge c={c} code={row.state} prefix="s_"/> <DateTimeText value={row.submittedAt}/> · {row.vesselCode}</p>
    {row.state === 'RECEIVED' && <p role="note" data-state="not-counted">{c.notCountedYet}</p>}
    <Content row={row} c={c}/>
    {row.decidedBy && <Facts rows={[[c.decidedBy, <span key="d"><PersonRef id={row.decidedBy}/> · <DateTimeText value={row.decidedAt}/></span>], [c.reason, row.decisionReason]]}/>}
    {result && <p><Link href={result} go={go}>{c.openResult}</Link></p>}
    <CommandNote command={command} c={c} language={language}/>
    {shown.length > 0 && <><TextField id="ps-reason" label={c.reason} value={reason} max={2000} multiline disabled={command.busy} onChange={setReason}/>
      <div className="vessel-registry__actions">{shown.map(([decision, refusal, label]) => <Button key={decision} variant={decision === 'ACCEPT' ? 'default' : 'outline'} disabled={command.busy || refusal !== null} aria-describedby={refusal ? `ps-${decision}` : undefined} onClick={() => decide(decision)}>{label}</Button>)}</div>
      {shown.filter(([, refusal]) => refusal).map(([decision, refusal, label]) => <p key={decision} id={`ps-${decision}`} className="vessel-registry__hint">{label}: {refusalText(refusal!, language)}</p>)}</>}
    <div className="vessel-registry__actions"><Button variant="outline" onClick={close}>{c.close}</Button></div>
    {row.kind === 'INVOICE' && row.state === 'RECEIVED' && <p className="vessel-registry__hint">{c.acceptInvoiceNote}</p>}
  </Section>
}
