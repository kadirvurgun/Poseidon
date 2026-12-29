import { useCallback, useMemo, useState } from 'react'
import { type GridColumn, type GridCommand } from '../components/patterns'
import { Button } from '../components/ui/button'
import { DateTimeText } from '../components/DateTimeText'
import type { Session } from './api'
import { EntityWorkspace } from './EntityWorkspace'
import { downloadFile, fileDetail, stageFile, uploadFile, type ExpenseReceiptOwner } from './file-api'
import { sha256Hex } from './crew-self-service-api'
import { PersonRef } from './person-directory'
import { expenseCategories, manualKinds, payrollApi, type Allotment, type ExpenseClaim, type PayrollLineInput, type PayrollStatement, type PayrollStatements } from './payroll-api'
import { AccountView, PayAmount, periodText, usePayrollLanguage, type PayrollCopy } from './payroll-view'
import { endCommand, SupplyGrid, useSupplyPage } from './purchasing-list'
import { Amount, Check, CommandNote, currencyOptions, dayText, editText, Facts, forbiddenText, FormActions, HistoryPanel, PageTop, ReadGate, refusalText, Section, SelectField, StateBadge, StepPanel, TextField, textOrNull, useSupplyCommand, useSupplyList, word } from './purchasing-view'
import { CheckedForm } from './checked-form'

// NP-14 monthly pay accounts, crew expense claims and allotments. One person prepares, another approves (compared by person, never by account), and
// nobody prepares or approves his own pay or claim. POSEIDON calculates no tax and no social security: deductions are applied exactly as entered.
type Go = (href: string) => void
type FormProps = { session: Session | null; go: Go; setDirty: (dirty: boolean) => void }
const param = (name: string) => new URLSearchParams(window.location.search).get(name)
const at = (path: string, vessel: string) => `${path}?vesselId=${vessel}`
const personName = (c: PayrollCopy, p: { displayName?: string | null; nameState: string }) => p.displayName ?? (p.nameState === 'NotRecorded' ? c.unknown : c.withheld)
const statementStates = ['DRAFT', 'SUBMITTED', 'APPROVED', 'REJECTED', 'WITHDRAWN'], claimStates = [...statementStates, 'SETTLED']

// ---- Monthly accounts ------------------------------------------------------------------------------------------------
const statementBase = '/app/payroll'
export function PayrollWorkspace() {
  const { c } = usePayrollLanguage()
  return <EntityWorkspace base={statementBase} title={c.t_statements} testId="payroll" notFound={c.notFound}>{({ route, session, go, setDirty }) => route.view === 'list' ? <StatementList go={go}/>
    : route.view === 'new' ? <NewStatement session={session} go={go} setDirty={setDirty}/> : <StatementOne key={route.id} id={route.id} edit={route.edit} withdraw={route.action === 'withdraw'} session={session} go={go} setDirty={setDirty}/>}</EntityWorkspace>
}
function StatementList({ go }: { go: Go }) {
  const { language, c } = usePayrollLanguage(), list = useSupplyPage(payrollApi.statements), data = list.data
  const columns = useMemo<GridColumn<PayrollStatement>[]>(() => [
    { key: 'period', header: c.period, value: r => `${r.year}-${String(r.month).padStart(2, '0')}`, sortable: true, cell: r => periodText(r.year, r.month, language) },
    { key: 'person', header: c.seafarer, value: r => personName(c, r.person) },
    { key: 'days', header: c.daysOnBoard, value: r => r.daysOnBoard ?? c.unknown, align: 'end', cell: r => r.daysOnBoard ?? <span data-state="UNKNOWN">{c.unknown}</span> },
    { key: 'net', header: c.net, value: r => r.net === null ? c.unknown : `${r.net} ${r.currency}`, align: 'end', cell: r => <PayAmount value={r.net} currency={r.currency} language={language} c={c}/> },
    { key: 'state', header: c.status, value: r => r.state, cell: r => <StateBadge c={c} code={r.state}/>, filter: { kind: 'select', options: statementStates.map(value => ({ value, label: word(c, value) })) } },
    { key: 'savedAt', header: c.date, value: r => r.savedAt, sortable: true, cell: r => <DateTimeText value={r.savedAt}/> }], [c, language])
  const vesselOf = useCallback((r: PayrollStatement) => ({ vesselId: r.vesselId, vesselCode: r.vesselCode, vesselName: r.vesselName }), []), vessels = data?.vessels ?? [], writes = vessels.some(v => v.canWrite)
  const commands: GridCommand<PayrollStatement>[] = writes ? [{ key: 'edit', kind: 'edit', disabledReason: picked => picked[0]?.canEdit ? null : picked[0] && picked[0].state !== 'DRAFT' ? word(c, picked[0].state) : forbiddenText(language), run: picked => go(`${statementBase}/${picked[0].id}/edit`) },
    endCommand(c, language, 'WITHDRAW', r => r.steps.find(s => s.action === 'WITHDRAW'), r => r.state, (r, query) => go(`${statementBase}/${r.id}${query}`))] : []
  return <><PageTop title={c.t_statements} intro={c.i_statements} note={<p className="vessel-registry__hint">{c.noTaxNote}</p>} c={c} go={go}/><ReadGate data={data} error={list.error} onRetry={list.retry} language={language}>{() =>
    <SupplyGrid id="payroll-statements" label={c.t_statements} source={list} vessels={vessels} vesselOf={vesselOf} columns={columns} rowKey={r => r.id} rowLabel={r => `${periodText(r.year, r.month, language)} ${personName(c, r.person)}`}
      onOpen={r => go(`${statementBase}/${r.id}`)} onNew={writes ? v => go(`${statementBase}/new?vessel=${v}`) : null} commands={commands}/>}</ReadGate></>
}
const around = (signal: AbortSignal) => payrollApi.statements('pageSize=1', signal)
function NewStatement(props: FormProps) {
  const { language } = usePayrollLanguage(), list = useSupplyList(around), vessel = param('vessel')
  return <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data => vessel && data.vessels.find(v => v.id === vessel)?.canWrite
    ? <StatementForm data={data} row={null} vessel={vessel} reload={() => undefined} {...props}/> : <p role="alert">{forbiddenText(language)}</p>}</ReadGate>
}
function StatementOne({ id, edit, withdraw, ...props }: FormProps & { id: string; edit: boolean; withdraw: boolean }) {
  const { language } = usePayrollLanguage(), one = useSupplyList(useCallback((signal: AbortSignal) => payrollApi.statement(id, signal), [id])), list = useSupplyList(around)
  return <ReadGate data={one.data} error={one.error} onRetry={one.retry} language={language}>{row => !edit ? <StatementRecord key={row.version} row={row} withdraw={withdraw} session={props.session} go={props.go} reload={one.retry}/>
    : row.canEdit ? <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data => <StatementForm key={row.version} data={data} row={row} vessel={row.vesselId} reload={one.retry} {...props}/>}</ReadGate> : <p role="alert">{forbiddenText(language)}</p>}</ReadGate>
}
const emptyLine = (): PayrollLineInput => ({ kind: '', description: '', amount: '', currency: '' })
function StatementForm({ data, row, vessel, session, go, reload, setDirty }: FormProps & { data: PayrollStatements; row: PayrollStatement | null; vessel: string; reload: () => void }) {
  const { language, c } = usePayrollLanguage(), command = useSupplyCommand(session), [id] = useState(() => row?.id ?? crypto.randomUUID()), now = new Date()
  const persons = useSupplyList(useCallback((signal: AbortSignal) => payrollApi.persons(vessel, signal), [vessel]))
  const [person, setPerson] = useState(row?.personId ?? ''), [year, setYear] = useState(String(row?.year ?? now.getUTCFullYear())), [month, setMonth] = useState(String(row?.month ?? now.getUTCMonth() + 1))
  const [notes, setNotes] = useState(row?.notes ?? ''), [lines, setLines] = useState<PayrollLineInput[]>(() => row?.lines.filter(l => l.source === 'MANUAL').map(l => ({ kind: l.kind, description: l.description, amount: l.original, currency: l.originalCurrency })) ?? [])
  const [claims, setClaims] = useState<string[]>(() => row?.lines.flatMap(l => l.expenseClaimId ? [l.expenseClaimId] : []) ?? [])
  const approved = useSupplyList(useCallback((signal: AbortSignal) => payrollApi.expenses(`vesselId=${vessel}&state=APPROVED&pageSize=100`, signal), [vessel]))
  const line = (index: number, change: Partial<PayrollLineInput>) => { setLines(all => all.map((l, i) => i === index ? { ...l, ...change } : l)); setDirty(true) }, back = row ? `${statementBase}/${row.id}` : statementBase
  const change = (set: (v: string) => void) => (v: string) => { set(v); setDirty(true) }, ship = data.vessels.find(v => v.id === vessel), months = Array.from({ length: 12 }, (_, i) => [String(i + 1), periodText(2026, i + 1, language).split(' ')[0]] as const)
  const kinds = manualKinds.map(k => [k, word(c, k, 'k_')] as const), currencies = currencyOptions(data.currencies, language)
  const open = (approved.data?.items ?? []).filter(x => x.personId === person)
  return <><PageTop title={row ? `${periodText(row.year, row.month, language)} · ${personName(c, row.person)}` : c.t_statements} intro={ship ? `${ship.code} · ${ship.name}` : undefined} back={back} c={c} go={go}/>
    <CheckedForm language={language} className="vessel-registry__section purchasing-form" onSubmit={e => {
      e.preventDefault()
      void command.send('PUT', at(`payroll/statements/${id}`, vessel), { expectedVersion: row?.version ?? 0, content: { personId: person, year: Number(year), month: Number(month), notes: textOrNull(notes),
        lines: lines.map(l => ({ kind: l.kind, description: l.description.trim(), amount: l.amount.trim(), currency: l.currency })), expenseClaimIds: claims } }, () => { setDirty(false); reload(); go(`${statementBase}/${id}`) })
    }}>
      <CommandNote command={command} c={c} language={language}/>
      <p className="vessel-registry__hint">{c.computeNote}</p>
      <ReadGate data={persons.data} error={persons.error} onRetry={persons.retry} language={language}>{p => <SelectField id="ps-person" label={c.seafarer} value={person} empty={c.choose} required disabled={!!row}
        options={p.items.map(x => [x.personId, `${personName(c, x.person)}${x.rank ? ` · ${x.rank}` : ''}`] as const)} onChange={change(setPerson)}/>}</ReadGate>
      <div className="purchasing-form__row"><TextField id="ps-year" label={c.year} value={year} type="number" required onChange={change(setYear)}/>
        <SelectField id="ps-month" label={c.month} value={month} required options={months} onChange={change(setMonth)}/></div>
      <fieldset><legend>{c.entered}</legend><p className="vessel-registry__hint">{c.enteredNote}</p>
        {lines.map((l, i) => <fieldset key={i} className="purchasing-form__line"><legend>{c.line} {i + 1}</legend><div className="purchasing-form__row">
          <SelectField id={`ps-kind-${i}`} label={c.kindLabel} value={l.kind} empty={c.choose} required options={kinds} onChange={kind => line(i, { kind })}/>
          <TextField id={`ps-desc-${i}`} label={c.description} value={l.description} required onChange={description => line(i, { description })}/>
          <TextField id={`ps-amount-${i}`} label={c.amount} value={l.amount} max={24} decimal required hint={i === 0 ? c.decimalHint : undefined} onChange={amount => line(i, { amount })}/>
          <SelectField id={`ps-currency-${i}`} label={c.currency} value={l.currency} empty={c.choose} required options={currencies} onChange={currency => line(i, { currency })}/></div>
          <div><Button type="button" size="sm" variant="outline" aria-label={`${c.remove}: ${c.line} ${i + 1}`} onClick={() => { setLines(all => all.filter((_, n) => n !== i)); setDirty(true) }}>{c.remove}</Button></div></fieldset>)}
        <div><Button type="button" size="sm" variant="outline" onClick={() => { setLines(all => [...all, emptyLine()]); setDirty(true) }}>{c.addLine}</Button></div></fieldset>
      <fieldset><legend>{c.claimsToPay}</legend>{open.length === 0 && claims.length === 0 ? <p className="vessel-registry__hint">{c.noClaims}</p>
        : [...open.map(x => x.id), ...claims.filter(x => !open.some(o => o.id === x))].map(claim => { const x = open.find(o => o.id === claim)
          return <Check key={claim} label={x ? `${dayText(x.spentOn, language)} · ${word(c, x.category, 'c_')} · ${x.description} · ${x.amount} ${x.currency}` : claim} checked={claims.includes(claim)}
            onChange={on => { setClaims(all => on ? [...all, claim] : all.filter(y => y !== claim)); setDirty(true) }}/> })}</fieldset>
      <TextField id="ps-notes" label={c.notes} value={notes} max={2000} multiline onChange={change(setNotes)}/>
      <FormActions c={c} language={language} busy={command.busy} onCancel={() => { setDirty(false); go(back) }}/></CheckedForm></>
}
function StatementRecord({ row, withdraw, session, go, reload }: { row: PayrollStatement; withdraw: boolean; session: Session | null; go: Go; reload: () => void }) {
  const { language, c } = usePayrollLanguage(), command = useSupplyCommand(session)
  return <><PageTop title={`${periodText(row.year, row.month, language)} · ${personName(c, row.person)}`} badge={<StateBadge c={c} code={row.state}/>} intro={`${row.vesselCode} · ${row.vesselName}`} back={statementBase} c={c} go={go}
    actions={row.canEdit ? <Button variant="outline" onClick={() => go(`${statementBase}/${row.id}/edit`)}>{editText(language)}</Button> : undefined}/>
    <CommandNote command={command} c={c} language={language}/>
    <Section id="ps-details" title={c.details}><Facts rows={[[c.seafarer, personName(c, row.person)], [c.currency, row.currency ?? <span key="u" data-state="UNKNOWN">{c.unknown}</span>],
      [c.preparedBy, <PersonRef key="p" id={row.createdBy}/>], [c.APPROVED, row.approvedBy && <span key="a"><PersonRef id={row.approvedBy}/> · <DateTimeText value={row.approvedAt}/></span>], [c.notes, row.notes]]}/></Section>
    <AccountView row={row} c={c} language={language}/>
    <StepPanel c={c} language={language} steps={row.steps} busy={command.busy} focus={withdraw} onStep={(action, reason) => void command.send('POST', at(`payroll/statements/${row.id}/steps`, row.vesselId), { expectedVersion: row.version, action, reason }, reload)}/>
    <HistoryPanel c={c} history={row.history}/></>
}

// ---- Expense claims ----------------------------------------------------------------------------------------------------
const expenseBase = '/app/payroll-expenses'
// The receipt types the server's file store accepts (FileStore:AllowedTypes); anything else is named before an upload starts.
const receiptTypes: readonly string[] = ['image/png', 'image/jpeg', 'application/pdf']
export function PayrollExpensesWorkspace() {
  const { c } = usePayrollLanguage()
  return <EntityWorkspace base={expenseBase} title={c.t_expenses} testId="payroll-expenses" notFound={c.notFound}>{({ route, session, go, setDirty }) => route.view === 'list' ? <ExpenseList go={go}/>
    : route.view === 'new' ? <NewExpense session={session} go={go} setDirty={setDirty}/> : <ExpenseOne key={route.id} id={route.id} edit={route.edit} withdraw={route.action === 'withdraw'} session={session} go={go} setDirty={setDirty}/>}</EntityWorkspace>
}
function ExpenseList({ go }: { go: Go }) {
  const { language, c } = usePayrollLanguage(), list = useSupplyPage(payrollApi.expenses), data = list.data
  const columns = useMemo<GridColumn<ExpenseClaim>[]>(() => [
    { key: 'spentOn', header: c.spentOn, value: r => r.spentOn, sortable: true, cell: r => dayText(r.spentOn, language) },
    { key: 'person', header: c.seafarer, value: r => personName(c, r.person) },
    { key: 'category', header: c.category, value: r => word(c, r.category, 'c_'), sortable: true }, { key: 'description', header: c.description, value: r => r.description },
    { key: 'amount', header: c.amount, value: r => `${r.amount} ${r.currency}`, align: 'end', sortable: true, cell: r => <Amount value={r.amount} currency={r.currency} language={language}/> },
    { key: 'state', header: c.status, value: r => r.state, cell: r => <StateBadge c={c} code={r.state}/>, filter: { kind: 'select', options: claimStates.map(value => ({ value, label: word(c, value) })) } }], [c, language])
  const vesselOf = useCallback((r: ExpenseClaim) => ({ vesselId: r.vesselId, vesselCode: r.vesselCode, vesselName: r.vesselName }), []), vessels = data?.vessels ?? [], writes = vessels.some(v => v.canWrite)
  const commands: GridCommand<ExpenseClaim>[] = writes ? [{ key: 'edit', kind: 'edit', disabledReason: picked => picked[0]?.canEdit ? null : picked[0] && picked[0].state !== 'DRAFT' ? word(c, picked[0].state) : forbiddenText(language), run: picked => go(`${expenseBase}/${picked[0].id}/edit`) },
    endCommand(c, language, 'WITHDRAW', r => r.steps.find(s => s.action === 'WITHDRAW'), r => r.state, (r, query) => go(`${expenseBase}/${r.id}${query}`))] : []
  return <><PageTop title={c.t_expenses} intro={c.i_expenses} c={c} go={go}/><ReadGate data={data} error={list.error} onRetry={list.retry} language={language}>{() =>
    <SupplyGrid id="payroll-expenses" label={c.t_expenses} source={list} vessels={vessels} vesselOf={vesselOf} columns={columns} rowKey={r => r.id} rowLabel={r => `${r.spentOn} ${r.description}`}
      onOpen={r => go(`${expenseBase}/${r.id}`)} onNew={writes ? v => go(`${expenseBase}/new?vessel=${v}`) : null} commands={commands}/>}</ReadGate></>
}
const claimsAround = (signal: AbortSignal) => payrollApi.expenses('pageSize=1', signal)
function NewExpense(props: FormProps) {
  const { language } = usePayrollLanguage(), list = useSupplyList(claimsAround), vessel = param('vessel')
  return <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data => vessel && data.vessels.find(v => v.id === vessel)?.canWrite
    ? <ExpenseForm currencies={data.currencies} row={null} vessel={vessel} reload={() => undefined} {...props}/> : <p role="alert">{forbiddenText(language)}</p>}</ReadGate>
}
function ExpenseOne({ id, edit, withdraw, ...props }: FormProps & { id: string; edit: boolean; withdraw: boolean }) {
  const { language } = usePayrollLanguage(), one = useSupplyList(useCallback((signal: AbortSignal) => payrollApi.expense(id, signal), [id])), list = useSupplyList(claimsAround)
  return <ReadGate data={one.data} error={one.error} onRetry={one.retry} language={language}>{row => !edit ? <ExpenseRecord key={row.version} row={row} withdraw={withdraw} session={props.session} go={props.go} reload={one.retry}/>
    : row.canEdit ? <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data => <ExpenseForm key={row.version} currencies={data.currencies} row={row} vessel={row.vesselId} reload={one.retry} {...props}/>}</ReadGate> : <p role="alert">{forbiddenText(language)}</p>}</ReadGate>
}
function ExpenseForm({ currencies, row, vessel, session, go, reload, setDirty }: FormProps & { currencies: readonly string[]; row: ExpenseClaim | null; vessel: string; reload: () => void }) {
  const { language, c } = usePayrollLanguage(), command = useSupplyCommand(session), [id] = useState(() => row?.id ?? crypto.randomUUID())
  const persons = useSupplyList(useCallback((signal: AbortSignal) => payrollApi.persons(vessel, signal), [vessel]))
  const [person, setPerson] = useState(row?.personId ?? ''), [spentOn, setSpentOn] = useState(row?.spentOn ?? ''), [category, setCategory] = useState(row?.category ?? ''), [description, setDescription] = useState(row?.description ?? '')
  const [amount, setAmount] = useState(row?.amount ?? ''), [currency, setCurrency] = useState(row?.currency ?? ''), [receipts, setReceipts] = useState<string[]>(() => [...(row?.receiptFileIds ?? [])])
  const [uploading, setUploading] = useState(false), [uploadError, setUploadError] = useState<'' | 'type' | 'failed'>(''), back = row ? `${expenseBase}/${row.id}` : expenseBase
  const change = (set: (v: string) => void) => (v: string) => { set(v); setDirty(true) }
  // A receipt is a private file of this claim (QA NP-14): it is uploaded through the claim's own receipt route once the draft exists.
  const upload = async (file: File) => {
    if (!session?.csrfToken || !row) return
    // UAT QA-056 (29.12.2026): a .txt was sent, refused with 400 and named as "try again". The type is named before anything is sent.
    if (!receiptTypes.includes(file.type)) { setUploadError('type'); return }
    setUploading(true); setUploadError('')
    try {
      const owner: ExpenseReceiptOwner = { type: 'ExpenseClaim', claim: row.id }, signal = new AbortController().signal
      const staged = await stageFile(vessel, { key: crypto.randomUUID(), file, checksum: await sha256Hex(file) }, session.csrfToken, signal, owner)
      await uploadFile(vessel, staged.id, file, session.csrfToken, signal, () => undefined, owner); setReceipts(all => [...all, staged.id]); setDirty(true)
    } catch { setUploadError('failed') } finally { setUploading(false) }
  }
  return <><PageTop title={row ? row.description : c.t_expenses} back={back} c={c} go={go}/>
    <CheckedForm language={language} className="vessel-registry__section purchasing-form" onSubmit={e => {
      e.preventDefault()
      void command.send('PUT', at(`payroll/expenses/${id}`, vessel), { expectedVersion: row?.version ?? 0, content: { personId: person, spentOn, category, description: description.trim(), amount: amount.trim(), currency, receiptFileIds: receipts } },
        () => { setDirty(false); reload(); go(`${expenseBase}/${id}`) })
    }}>
      <CommandNote command={command} c={c} language={language}/>
      <ReadGate data={persons.data} error={persons.error} onRetry={persons.retry} language={language}>{p => <SelectField id="ec-person" label={c.seafarer} value={person} empty={c.choose} required disabled={!!row}
        options={p.items.map(x => [x.personId, personName(c, x.person)] as const)} onChange={change(setPerson)}/>}</ReadGate>
      <div className="purchasing-form__row"><TextField id="ec-spent" label={c.spentOn} value={spentOn} type="date" required onChange={change(setSpentOn)}/>
        <SelectField id="ec-category" label={c.category} value={category} empty={c.choose} required options={expenseCategories.map(k => [k, word(c, k, 'c_')] as const)} onChange={change(setCategory)}/></div>
      <TextField id="ec-description" label={c.description} value={description} required onChange={change(setDescription)}/>
      <div className="purchasing-form__row"><TextField id="ec-amount" label={c.amount} value={amount} max={24} decimal required hint={c.decimalHint} onChange={change(setAmount)}/>
        <SelectField id="ec-currency" label={c.currency} value={currency} empty={c.choose} required options={currencyOptions(currencies, language)} onChange={change(setCurrency)}/></div>
      <fieldset><legend>{c.receiptFiles}</legend><p className="vessel-registry__hint">{c.receiptNote}</p>
        {receipts.length > 0 && <ul>{receipts.map((r, i) => <li key={r}>{c.receipt} {i + 1} <Button type="button" size="sm" variant="outline" aria-label={`${c.remove}: ${c.receipt} ${i + 1}`} onClick={() => { setReceipts(all => all.filter(x => x !== r)); setDirty(true) }}>{c.remove}</Button></li>)}</ul>}
        {row ? <label className="purchasing-check">{c.addReceipt} <input id="ec-receipt" type="file" accept={receiptTypes.join(',')} disabled={uploading || receipts.length >= 10} onChange={e => { const file = e.target.files?.[0]; e.target.value = ''; if (file) void upload(file) }}/></label>
          : <p className="vessel-registry__hint" data-testid="receipt-save-first">{c.receiptSaveFirst}</p>}
        {uploading && <p role="status">{c.uploading}</p>}{uploadError && <p role="alert" data-testid="receipt-upload-error">{uploadError === 'type' ? c.receiptType : c.uploadFailed}</p>}</fieldset>
      <FormActions c={c} language={language} busy={command.busy || uploading} onCancel={() => { setDirty(false); go(back) }}/></CheckedForm></>
}
// The receipts of a claim, each opened with a one-time capability by a reader of payroll data.
function ReceiptLinks({ row, session }: { row: ExpenseClaim; session: Session | null }) {
  const { c } = usePayrollLanguage(), [failed, setFailed] = useState(false), owner: ExpenseReceiptOwner = { type: 'ExpenseClaim', claim: row.id }
  const open = async (id: string) => {
    if (!session?.csrfToken) return
    setFailed(false)
    try {
      const signal = new AbortController().signal, file = await fileDetail(row.vesselId, id, signal, owner), blob = await downloadFile(row.vesselId, file, session.csrfToken, signal, owner)
      const url = URL.createObjectURL(blob); window.open(url, '_blank', 'noopener'); setTimeout(() => URL.revokeObjectURL(url), 60_000)
    } catch { setFailed(true) }
  }
  if (row.receiptFileIds.length === 0) return <>0</>
  return <span>{row.receiptFileIds.map((id, i) => <Button key={id} type="button" size="sm" variant="outline" onClick={() => void open(id)}>{`${c.openReceipt} ${i + 1}`}</Button>)}
    {failed && <span role="alert"> {c.uploadFailed}</span>}</span>
}
function ExpenseRecord({ row, withdraw, session, go, reload }: { row: ExpenseClaim; withdraw: boolean; session: Session | null; go: Go; reload: () => void }) {
  const { language, c } = usePayrollLanguage(), command = useSupplyCommand(session)
  return <><PageTop title={`${dayText(row.spentOn, language)} · ${row.description}`} badge={<StateBadge c={c} code={row.state}/>} intro={`${row.vesselCode} · ${row.vesselName}`} back={expenseBase} c={c} go={go}
    actions={row.canEdit ? <Button variant="outline" onClick={() => go(`${expenseBase}/${row.id}/edit`)}>{editText(language)}</Button> : undefined}/>
    <CommandNote command={command} c={c} language={language}/>
    <Section id="ec-details" title={c.details}><Facts rows={[[c.seafarer, personName(c, row.person)], [c.category, word(c, row.category, 'c_')], [c.amount, <Amount key="a" value={row.amount} currency={row.currency} language={language}/>],
      [c.receiptFiles, <span key="r"><ReceiptLinks row={row} session={session}/>{row.canEdit && <> <Button type="button" size="sm" variant="outline" data-testid="receipt-add" onClick={() => go(`${expenseBase}/${row.id}/edit`)}>{c.addReceipt}</Button></>}</span>], [c.preparedBy, <PersonRef key="p" id={row.createdBy}/>], [c.APPROVED, row.approvedBy && <span key="a"><PersonRef id={row.approvedBy}/> · <DateTimeText value={row.approvedAt}/></span>],
      [c.settledWith, row.settledStatementId && <a key="s" href={`${statementBase}/${row.settledStatementId}`} onClick={e => { e.preventDefault(); go(`${statementBase}/${row.settledStatementId}`) }}>{c.t_statements}</a>]]}/></Section>
    <StepPanel c={c} language={language} steps={row.steps} busy={command.busy} focus={withdraw} onStep={(action, reason) => void command.send('POST', at(`payroll/expenses/${row.id}/steps`, row.vesselId), { expectedVersion: row.version, action, reason }, reload)}/>
    <HistoryPanel c={c} history={row.history}/></>
}

// ---- Allotments (payroll office) ---------------------------------------------------------------------------------------
const allotmentBase = '/app/payroll-allotments'
export function PayrollAllotmentsWorkspace() {
  const { c } = usePayrollLanguage()
  return <EntityWorkspace base={allotmentBase} title={c.t_allotments} testId="payroll-allotments" notFound={c.notFound}>{({ route, session, go }) => route.view === 'list' ? <AllotmentList session={session} go={go}/> : <p role="alert">{c.notFound}</p>}</EntityWorkspace>
}
function AllotmentList({ session, go }: { session: Session | null; go: Go }) {
  const { language, c } = usePayrollLanguage(), list = useSupplyPage(payrollApi.allotments), data = list.data, [open, setOpen] = useState<Allotment | null>(null)
  const columns = useMemo<GridColumn<Allotment>[]>(() => [
    { key: 'person', header: c.seafarer, value: r => personName(c, r.person) }, { key: 'beneficiary', header: c.beneficiary, value: r => r.beneficiary },
    { key: 'amount', header: c.amount, value: r => `${r.amount} ${r.currency}`, align: 'end', cell: r => <Amount value={r.amount} currency={r.currency} language={language}/> },
    { key: 'validFrom', header: c.validFrom, value: r => r.validFrom, sortable: true, cell: r => dayText(r.validFrom, language) },
    { key: 'state', header: c.status, value: r => r.state, cell: r => <AllotmentState c={c} code={r.state}/>, filter: { kind: 'select', options: ['REQUESTED', 'ACTIVE', 'DECLINED', 'ENDED'].map(value => ({ value, label: word(c, value, 'al_') })) } },
    { key: 'requestedAt', header: c.date, value: r => r.requestedAt, sortable: true, cell: r => <DateTimeText value={r.requestedAt}/> }], [c, language])
  return <><PageTop title={c.t_allotments} intro={c.i_allotments} c={c} go={go}/><ReadGate data={data} error={list.error} onRetry={list.retry} language={language}>{() => <>
    <SupplyGrid id="payroll-allotments" label={c.t_allotments} source={list} columns={columns} rowKey={r => r.id} rowLabel={r => `${personName(c, r.person)} ${r.beneficiary}`} onOpen={setOpen} onNew={null}/>
    {open && <AllotmentDecision key={open.id + open.version} row={open} session={session} done={() => { setOpen(null); list.retry() }}/>}</>}</ReadGate></>
}
export const AllotmentState = ({ c, code }: { c: PayrollCopy; code: string }) => <span data-state={code}>{word(c, code, 'al_')}</span>
function AllotmentDecision({ row, session, done }: { row: Allotment; session: Session | null; done: () => void }) {
  const { language, c } = usePayrollLanguage(), command = useSupplyCommand(session), [reason, setReason] = useState('')
  const decide = (decision: 'CONFIRM' | 'DECLINE') => void command.send('POST', `payroll/allotments/${row.id}/decision`, { expectedVersion: row.version, decision, reason: textOrNull(reason) }, done)
  return <Section id="al-decision" title={`${personName(c, row.person)} · ${row.beneficiary}`}>
    <CommandNote command={command} c={c} language={language}/>
    <Facts rows={[[c.relationship, row.relationship], [c.payeeReference, row.payeeReference], [c.amount, <Amount key="a" value={row.amount} currency={row.currency} language={language}/>],
      [c.validFrom, dayText(row.validFrom, language)], [c.validTo, dayText(row.validTo, language)], [c.status, <AllotmentState key="s" c={c} code={row.state}/>], [c.decidedBy, row.decidedBy && <PersonRef key="d" id={row.decidedBy}/>], [c.reason, row.decisionReason]]}/>
    {row.state === 'REQUESTED' && <><TextField id="al-reason" label={c.reason} value={reason} onChange={setReason} max={2000} multiline disabled={command.busy}/>
      <div className="vessel-registry__actions"><Button disabled={command.busy || row.confirmRefusal !== null} onClick={() => decide('CONFIRM')}>{c.confirm}</Button>
        <Button variant="outline" disabled={command.busy || row.declineRefusal !== null && row.declineRefusal !== 'reason_required'} onClick={() => decide('DECLINE')}>{c.decline}</Button></div>
      {row.confirmRefusal && <p className="vessel-registry__hint">{c.confirm}: {refusalText(row.confirmRefusal, language)}</p>}</>}
  </Section>
}
