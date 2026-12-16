import { useId, useState } from 'react'
import { localizedCopy } from '../i18n/messages'
import { type Locale } from '../i18n'
import { Button } from '../components/ui/button'
import { DateTimeText } from '../components/DateTimeText'
import * as service from './control-evidence-api'
import { ApiError } from './api'
import { businessProblemMessage } from './request-problem'
import { EnterpriseActions, EnterpriseField } from './EnterprisePatterns'

const copies = localizedCopy('EvidenceWithdrawal_tsx_copy')
export const withdrawnLabel = (language: Locale) => copies[language].withdrawn
export const withdrawnNotice = (language: Locale) => copies[language].done
type Props = { vessel: string; evidence: service.Row; state: service.Withdrawal; language: Locale; csrf: string; locked: boolean; onDone: () => void }
// The author takes back a draft that was entered by mistake. The versions stay readable; a closed or foreign record says why nothing can be done.
export function EvidenceWithdrawalPanel({ vessel, evidence, state, language, csrf, locked, onDone }: Props) {
  const c = copies[language], id = useId(), [reason, setReason] = useState(''), [busy, setBusy] = useState(false), [problem, setProblem] = useState<string | null>(null)
  const [frozen, setFrozen] = useState<{ body: string; key: string } | null>(null)
  async function run() {
    if (busy || locked || !state.canWithdraw || !reason.trim()) return
    const body = JSON.stringify({ expectedVersion: evidence.version, revision: evidence.revision, reason: reason.trim() })
    const command = frozen?.body === body ? frozen : { body, key: crypto.randomUUID() } // an unanswered request is sent again, not recorded twice
    setFrozen(command); setBusy(true); setProblem(null)
    try { await service.withdraw(vessel, evidence.id, command, csrf, new AbortController().signal); onDone() }
    catch (e) { setProblem(e instanceof ApiError && e.code && e.status < 500 && e.status !== 0 ? businessProblemMessage(e.code, language) : c.failed); setBusy(false) }
  }
  return <section aria-labelledby={id + '-title'} data-withdrawn={state.withdrawnAt !== null}>
    <h3 id={id + '-title'}>{c.title}</h3>
    {state.withdrawnAt !== null ? <p role="note"><strong>{c.withdrawn}</strong> · <DateTimeText value={state.withdrawnAt}/>{state.reason && <> · {state.reason}</>}</p> : <>
      <p id={id + '-hint'}>{state.canWithdraw ? c.hint : c.notAllowed}</p>
      {state.canWithdraw && <EnterpriseField label={c.reason} htmlFor={id + '-reason'}><textarea id={id + '-reason'} rows={2} maxLength={2000} value={reason} disabled={busy} onChange={e => setReason(e.target.value)}/></EnterpriseField>}
      {problem && <p role="alert">{problem}</p>}
      <EnterpriseActions><Button type="button" variant="outline" aria-describedby={id + '-hint'} disabled={busy || locked || !state.canWithdraw || !reason.trim()} onClick={() => void run()}>{c.action}</Button></EnterpriseActions></>}
  </section>
}
