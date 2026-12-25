import { useCallback, useMemo, useState } from 'react'
import { type GridColumn, type GridCommand } from '../components/patterns'
import { Button } from '../components/ui/button'
import { DateTimeText } from '../components/DateTimeText'
import type { Session } from './api'
import { EntityWorkspace } from './EntityWorkspace'
import { PersonRef } from './person-directory'
import { financeApi, type Budget, type BudgetLineInput, type Budgets } from './finance-api'
import { MaybeAmount, monthName, useFinanceLanguage, type FinanceCopy } from './finance-view'
import { endCommand, SupplyGrid, useSupplyPage } from './purchasing-list'
import { Amount, ashore, CommandNote, currencyOptions, decimalText, editText, Facts, forbiddenText, FormActions, HistoryPanel, PageTop, ReadGate, routeVessel, Section, SelectField, StateBadge, StepPanel, Table, TextField, textOrNull, useSupplyCommand, useSupplyList, vesselOrShore, withShore, word } from './purchasing-view'
import { CheckedForm } from './checked-form'

// NP-13 budget: a plan of one year, cost centre and vessel (or the office), month by month and by category. One person writes and submits it, another
// approves it; a change of an approved plan is its next version. What was used is read from approved purchase invoices and approved orders; a month
// with an invoice in another currency and no recorded rate is unknown, not zero.
const base = '/app/finance-budgets'
type Go = (href: string) => void
const around = (signal: AbortSignal) => financeApi.budgets('pageSize=1', signal)
const states = ['DRAFT', 'SUBMITTED', 'APPROVED', 'REJECTED', 'SUPERSEDED', 'WITHDRAWN']
const param = (name: string) => new URLSearchParams(window.location.search).get(name)
const at = (path: string, vessel: string | null) => vessel === null ? path : `${path}?vesselId=${vessel}`
const place = (c: FinanceCopy, r: Budget) => r.vesselId === null ? c.shore : `${r.vesselCode} · ${r.vesselName}`

export function FinanceBudgetWorkspace() {
  const { c } = useFinanceLanguage()
  return <EntityWorkspace base={base} title={c.t_budgets} testId="finance-budgets" notFound={c.notFound}>{({ route, session, go, setDirty }) => route.view === 'list' ? <BudgetList go={go}/>
    : route.view === 'new' ? <NewBudget session={session} go={go} setDirty={setDirty}/> : <BudgetOne key={route.id} id={route.id} edit={route.edit} withdraw={route.action === 'withdraw'} session={session} go={go} setDirty={setDirty}/>}</EntityWorkspace>
}
function BudgetList({ go }: { go: Go }) {
  const { language, c } = useFinanceLanguage(), list = useSupplyPage(financeApi.budgets), data = list.data, year = new Date().getUTCFullYear()
  const columns = useMemo<GridColumn<Budget>[]>(() => [
    { key: 'year', header: c.year, value: r => r.year, sortable: true, filter: { kind: 'select', options: [year - 2, year - 1, year, year + 1].map(y => ({ value: String(y), label: String(y) })) } },
    { key: 'costCentre', header: c.costCentre, value: r => r.costCentre, sortable: true }, { key: 'title', header: c.title, value: r => r.title, sortable: true },
    { key: 'total', header: c.planned, value: r => `${r.total} ${r.currency}`, align: 'end', sortable: true, cell: r => <Amount value={r.total} currency={r.currency} language={language}/> },
    { key: 'actual', header: c.actual, value: r => r.use.actual === null ? c.unknown : `${r.use.actual} ${r.currency}`, align: 'end', cell: r => <MaybeAmount value={r.use.actual} currency={r.currency} language={language} c={c} unconverted={r.use.unconverted}/> },
    { key: 'state', header: c.status, value: r => r.state, cell: r => <StateBadge c={c} code={r.state}/>, filter: { kind: 'select', options: states.map(value => ({ value, label: word(c, value) })) } },
    { key: 'savedAt', header: c.date, value: r => r.savedAt, sortable: true, cell: r => <DateTimeText value={r.savedAt}/> }], [c, language, year])
  const vesselOf = useCallback((r: Budget) => vesselOrShore(c, r.vesselId, r.vesselCode, r.vesselName), [c]), vessels = useMemo(() => data ? withShore(c, data.vessels, data.showsShore, data.canWriteShore) : [], [c, data])
  const writes = vessels.some(v => v.canWrite)
  const commands: GridCommand<Budget>[] = writes ? [{ key: 'edit', kind: 'edit', disabledReason: picked => picked[0]?.canEdit ? null : picked[0] && picked[0].state !== 'DRAFT' ? word(c, picked[0].state) : forbiddenText(language), run: picked => go(`${base}/${picked[0].id}/edit`) },
    endCommand(c, language, 'WITHDRAW', r => r.steps.find(s => s.action === 'WITHDRAW'), r => r.state, (r, query) => go(`${base}/${r.id}${query}`))] : []
  return <><PageTop title={c.t_budgets} intro={c.i_budgets} c={c} go={go}/><ReadGate data={data} error={list.error} onRetry={list.retry} language={language}>{() =>
    <SupplyGrid id="finance-budgets" label={c.t_budgets} source={list} vessels={vessels} vesselOf={vesselOf} columns={columns} rowKey={r => r.id} rowLabel={r => `${r.year} ${r.costCentre} ${r.title}`} onOpen={r => go(`${base}/${r.id}`)} onNew={writes ? v => go(`${base}/new?vessel=${v}`) : null} commands={commands}/>}</ReadGate></>
}

type FormProps = { session: Session | null; go: Go; setDirty: (dirty: boolean) => void }
/** A new plan for the vessel (or the office) of the address, or the next version of the approved plan named by `revises`. */
function NewBudget(props: FormProps) {
  const { language } = useFinanceLanguage(), list = useSupplyList(around), revises = param('revises')
  if (revises) return <Revision id={revises} list={list} {...props}/>
  const vessel = routeVessel(param('vessel'))
  return <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data => { const ship = data.vessels.find(v => v.id === vessel)
    return (vessel === null ? param('vessel') === ashore && data.canWriteShore : ship?.canWrite) ? <BudgetForm data={data} row={null} from={null} vessel={vessel} reload={() => undefined} {...props}/> : <p role="alert">{forbiddenText(language)}</p> }}</ReadGate>
}
function Revision({ id, list, ...props }: FormProps & { id: string; list: ReturnType<typeof useSupplyList<Budgets>> }) {
  const { language } = useFinanceLanguage(), one = useSupplyList(useCallback((signal: AbortSignal) => financeApi.budget(id, signal), [id]))
  return <ReadGate data={one.data} error={one.error} onRetry={one.retry} language={language}>{from => <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data =>
    from.canRevise ? <BudgetForm data={data} row={null} from={from} vessel={from.vesselId} reload={() => undefined} {...props}/> : <p role="alert">{forbiddenText(language)}</p>}</ReadGate>}</ReadGate>
}
function BudgetOne({ id, edit, withdraw, ...props }: FormProps & { id: string; edit: boolean; withdraw: boolean }) {
  const { language } = useFinanceLanguage(), one = useSupplyList(useCallback((signal: AbortSignal) => financeApi.budget(id, signal), [id])), list = useSupplyList(around)
  return <ReadGate data={one.data} error={one.error} onRetry={one.retry} language={language}>{row => !edit ? <BudgetRecord key={row.version} row={row} withdraw={withdraw} session={props.session} go={props.go} reload={one.retry}/>
    : row.canEdit ? <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data => <BudgetForm key={row.version} data={data} row={row} from={null} vessel={row.vesselId} reload={one.retry} {...props}/>}</ReadGate> : <p role="alert">{forbiddenText(language)}</p>}</ReadGate>
}
const emptyLine = (): BudgetLineInput => ({ period: 1, category: '', amount: '' })
function BudgetForm({ data, row, from, vessel, session, go, reload, setDirty }: FormProps & { data: Budgets; row: Budget | null; from: Budget | null; vessel: string | null; reload: () => void }) {
  const { language, c } = useFinanceLanguage(), command = useSupplyCommand(session), [id] = useState(() => row?.id ?? crypto.randomUUID()), source = row ?? from
  const [title, setTitle] = useState(source?.title ?? ''), [year, setYear] = useState(String(source?.year ?? new Date().getUTCFullYear())), [costCentre, setCostCentre] = useState(source?.costCentre ?? '')
  const [currency, setCurrency] = useState(source?.currency ?? ''), [notes, setNotes] = useState(source?.notes ?? ''), [lines, setLines] = useState<BudgetLineInput[]>(() => source?.lines.map(l => ({ period: l.period, category: l.category, amount: l.amount })) ?? [emptyLine()])
  const line = (index: number, change: Partial<BudgetLineInput>) => { setLines(all => all.map((l, i) => i === index ? { ...l, ...change } : l)); setDirty(true) }, back = row ? `${base}/${row.id}` : from ? `${base}/${from.id}` : base
  const change = (set: (v: string) => void) => (v: string) => { set(v); setDirty(true) }, ship = data.vessels.find(v => v.id === vessel), months = Array.from({ length: 12 }, (_, i) => [String(i + 1), monthName(i + 1, language)] as const)
  return <><PageTop title={row ? `${row.year} · ${row.costCentre}` : from ? `${c.newVersion}: ${from.year} · ${from.costCentre}` : c.t_budgets} intro={ship ? `${ship.code} · ${ship.name}` : c.shore} back={back} c={c} go={go}/>
    <CheckedForm language={language} className="vessel-registry__section purchasing-form" onSubmit={e => {
      e.preventDefault()
      void command.send('PUT', at(`finance/budgets/${id}`, vessel), { expectedVersion: row?.version ?? 0, revisesId: from?.id ?? null, content: { title: title.trim(), year: Number(year), costCentre: costCentre.trim(), currency, notes: textOrNull(notes),
        lines: lines.map(l => ({ period: Number(l.period), category: l.category.trim(), amount: l.amount.trim() })) } }, () => { setDirty(false); reload(); go(`${base}/${id}`) })
    }}>
      <CommandNote command={command} c={c} language={language}/>
      <TextField id="fb-title" label={c.title} value={title} required onChange={change(setTitle)}/>
      <div className="purchasing-form__row"><TextField id="fb-year" label={c.year} value={year} type="number" required disabled={!!from || !!row && row.versionNo > 1} onChange={change(setYear)}/>
        <TextField id="fb-cost" label={c.costCentre} value={costCentre} max={60} required disabled={!!from || !!row && row.versionNo > 1} onChange={change(setCostCentre)}/>
        <SelectField id="fb-currency" label={c.currency} value={currency} empty={c.choose} required options={currencyOptions(data.currencies, language)} onChange={change(setCurrency)}/></div>
      {lines.map((l, i) => <fieldset key={i} className="purchasing-form__line"><legend>{c.line} {i + 1}</legend><div className="purchasing-form__row">
        <SelectField id={`fb-period-${i}`} label={c.month} value={String(l.period)} required options={months} onChange={v => line(i, { period: Number(v) })}/>
        <TextField id={`fb-category-${i}`} label={c.category} value={l.category} max={60} required onChange={category => line(i, { category })}/>
        <TextField id={`fb-amount-${i}`} label={c.amount} value={l.amount} max={24} decimal required hint={i === 0 ? c.decimalHint : undefined} onChange={amount => line(i, { amount })}/></div>
        {lines.length > 1 && <div><Button type="button" size="sm" variant="outline" aria-label={`${c.remove}: ${c.line} ${i + 1}`} onClick={() => { setLines(all => all.filter((_, n) => n !== i)); setDirty(true) }}>{c.remove}</Button></div>}</fieldset>)}
      <div><Button type="button" size="sm" variant="outline" onClick={() => { setLines(all => [...all, emptyLine()]); setDirty(true) }}>{c.addLine}</Button></div>
      <TextField id="fb-notes" label={c.notes} value={notes} max={2000} multiline onChange={change(setNotes)}/>
      <FormActions c={c} language={language} busy={command.busy} onCancel={() => { setDirty(false); go(back) }}/></CheckedForm></>
}
function BudgetRecord({ row, withdraw, session, go, reload }: { row: Budget; withdraw: boolean; session: Session | null; go: Go; reload: () => void }) {
  const { language, c } = useFinanceLanguage(), command = useSupplyCommand(session), u = row.use, money = (value: string | null) => <MaybeAmount value={value} currency={row.currency} language={language} c={c} unconverted={u.unconverted}/>
  const withheld = <span data-state="WITHHELD">{c.withheld}</span>
  return <><PageTop title={`${row.year} · ${row.costCentre} · ${row.title}`} badge={<StateBadge c={c} code={row.state}/>} intro={place(c, row)} back={base} c={c} go={go} actions={<>
    {row.canEdit && <Button variant="outline" onClick={() => go(`${base}/${row.id}/edit`)}>{editText(language)}</Button>}{row.canRevise && <Button variant="outline" onClick={() => go(`${base}/new?revises=${row.id}`)}>{c.newVersion}</Button>}</>}/>
    <CommandNote command={command} c={c} language={language}/>
    <Section id="fb-details" title={c.details}><Facts rows={[[c.versionNo, String(row.versionNo)], [c.currency, row.currency], [c.APPROVED, row.approvedBy && <span key="a"><PersonRef id={row.approvedBy}/> · <DateTimeText value={row.approvedAt}/></span>], [c.notes, row.notes]]}/></Section>
    {/* QA NP-13: committed spend comes from order prices; without purchase.price.read it is withheld, never zero. */}
    <Section id="fb-use" title={c.use}>{u.unconverted > 0 && <p role="note" data-state="UNKNOWN">{c.unconvertedNote.replace('{{count}}', String(u.unconverted))}</p>}
      <Facts rows={[[c.planned, <Amount key="p" value={u.planned} currency={row.currency} language={language}/>], [c.committed, u.committedHidden ? withheld : money(u.committed)], [c.actual, money(u.actual)], [c.remaining, u.committedHidden ? withheld : money(u.remaining)],
        [c.percentUsed, u.committedHidden ? withheld : u.percent === null ? <span key="u" data-state="UNKNOWN">{c.unknown}</span> : `${decimalText(u.percent, language)} %`]]}/>
      <p className="vessel-registry__hint">{c.useNote}</p></Section>
    <Section id="fb-periods" title={c.periods}><Table label={c.periods} head={[c.month, c.planned, c.actual]}>{row.periods.map(p => <tr key={p.period}><td>{monthName(p.period, language)}</td><td><Amount value={p.planned} currency={row.currency} language={language}/></td>
      <td><MaybeAmount value={p.actual} currency={row.currency} language={language} c={c}/></td></tr>)}</Table></Section>
    <Section id="fb-lines" title={c.lines}><Table label={c.lines} head={[c.line, c.month, c.category, c.amount]}>{row.lines.map(l => <tr key={l.lineNo}><td>{l.lineNo}</td><td>{monthName(l.period, language)}</td><td>{l.category}</td><td><Amount value={l.amount} currency={row.currency} language={language}/></td></tr>)}</Table></Section>
    <StepPanel c={c} language={language} steps={row.steps} busy={command.busy} focus={withdraw} onStep={(action, reason) => void command.send('POST', at(`finance/budgets/${row.id}/steps`, row.vesselId), { expectedVersion: row.version, action, reason }, reload)}/>
    <HistoryPanel c={c} history={row.history}/></>
}
