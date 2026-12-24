import { useState } from 'react'
import { Button } from '../components/ui/button'
import type { Session } from './api'
import { payrollApi, type SelfPayroll } from './payroll-api'
import { AllotmentState } from './PayrollWorkspace'
import { AccountView, periodText, usePayrollLanguage } from './payroll-view'
import { Amount, CommandNote, currencyOptions, dayText, FormActions, ReadGate, Section, SelectField, StateBadge, Table, TextField, useSupplyCommand, useSupplyList, word } from './purchasing-view'
import { CheckedForm } from './checked-form'

// NP-14 own pay page in My profile (MLC 2006 Std A2.2.2): the approved monthly accounts of the person behind the account, the allotments he chose
// and his expense claims. Only his own records; nothing here needs payroll.read. An allotment is his instruction, confirmed by the payroll office.
export function MyPayroll({ session }: { session: Session | null }) {
  const { language } = usePayrollLanguage(), mine = useSupplyList(payrollApi.mine)
  return <ReadGate data={mine.data} error={mine.error} onRetry={mine.retry} language={language}>{data => data.linkState !== 'LINKED' ? null : <Body data={data} session={session} reload={mine.retry}/>}</ReadGate>
}
function Body({ data, session, reload }: { data: SelfPayroll; session: Session | null; reload: () => void }) {
  const { language, c } = usePayrollLanguage(), [shown, setShown] = useState<string | null>(data.statements[0]?.id ?? null), statement = data.statements.find(s => s.id === shown)
  const command = useSupplyCommand(session), [asking, setAsking] = useState(false)
  return <div data-testid="my-payroll">
    <Section id="my-pay" title={c.myPayroll}><p className="vessel-registry__hint">{c.myPayrollIntro}</p>
      {data.statements.length === 0 ? <p>{c.noStatements}</p> : <>
        <SelectField id="my-pay-period" label={c.period} value={shown ?? ''} options={data.statements.map(s => [s.id, `${periodText(s.year, s.month, language)} · ${s.vesselCode}`] as const)} onChange={setShown}/>
        {statement && <AccountView row={statement} c={c} language={language}/>}</>}</Section>
    <Section id="my-allotments" title={c.t_allotments}><p className="vessel-registry__hint">{c.allotmentNote}</p>
      <CommandNote command={command} c={c} language={language}/>
      {data.allotments.length > 0 && <Table label={c.t_allotments} head={[c.beneficiary, c.amount, c.validFrom, c.validTo, c.status, '']}>{data.allotments.map(a => <tr key={a.id}><td>{a.beneficiary}</td>
        <td><Amount value={a.amount} currency={a.currency} language={language}/></td><td>{dayText(a.validFrom, language)}</td><td>{dayText(a.validTo, language)}</td><td><AllotmentState c={c} code={a.state}/>{a.decisionReason && <small> · {a.decisionReason}</small>}</td>
        <td>{a.canEnd && <Button size="sm" variant="outline" disabled={command.busy} onClick={() => void command.send('POST', `me/allotments/${a.id}/end`, { expectedVersion: a.version }, reload)}>{c.endAllotment}</Button>}</td></tr>)}</Table>}
      {asking ? <AllotmentForm currencies={data.currencies} session={session} done={() => { setAsking(false); reload() }}/> : <Button variant="outline" onClick={() => setAsking(true)}>{c.requestAllotment}</Button>}</Section>
    {data.expenses.length > 0 && <Section id="my-expenses" title={c.t_expenses}><Table label={c.t_expenses} head={[c.spentOn, c.category, c.description, c.amount, c.status]}>{data.expenses.map(x => <tr key={x.id}>
      <td>{dayText(x.spentOn, language)}</td><td>{word(c, x.category, 'c_')}</td><td>{x.description}</td><td><Amount value={x.amount} currency={x.currency} language={language}/></td><td><StateBadge c={c} code={x.state}/></td></tr>)}</Table></Section>}
  </div>
}
function AllotmentForm({ currencies, session, done }: { currencies: readonly string[]; session: Session | null; done: () => void }) {
  const { language, c } = usePayrollLanguage(), command = useSupplyCommand(session), [id] = useState(() => crypto.randomUUID())
  const [beneficiary, setBeneficiary] = useState(''), [relationship, setRelationship] = useState(''), [reference, setReference] = useState(''), [amount, setAmount] = useState(''), [currency, setCurrency] = useState('')
  const [from, setFrom] = useState(''), [to, setTo] = useState('')
  return <CheckedForm language={language} className="purchasing-form" onSubmit={e => {
    e.preventDefault()
    void command.send('POST', 'me/allotments', { id, content: { beneficiary: beneficiary.trim(), relationship: relationship.trim(), payeeReference: reference.trim(), amount: amount.trim(), currency, validFrom: from, validTo: to || null } }, done)
  }}>
    <CommandNote command={command} c={c} language={language}/>
    <TextField id="al-beneficiary" label={c.beneficiary} value={beneficiary} required onChange={setBeneficiary}/>
    <div className="purchasing-form__row"><TextField id="al-relationship" label={c.relationship} value={relationship} max={60} required onChange={setRelationship}/>
      <TextField id="al-reference" label={c.payeeReference} value={reference} max={60} required onChange={setReference}/></div>
    <div className="purchasing-form__row"><TextField id="al-amount" label={c.amount} value={amount} max={24} decimal required hint={c.decimalHint} onChange={setAmount}/>
      <SelectField id="al-currency" label={c.currency} value={currency} empty={c.choose} required options={currencyOptions(currencies, language)} onChange={setCurrency}/></div>
    <div className="purchasing-form__row"><TextField id="al-from" label={c.validFrom} value={from} type="date" required onChange={setFrom}/><TextField id="al-to" label={c.validTo} value={to} type="date" onChange={setTo}/></div>
    <FormActions c={c} language={language} busy={command.busy} onCancel={done}/></CheckedForm>
}
