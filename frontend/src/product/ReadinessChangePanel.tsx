import { useCallback, useState } from 'react'
import { DateTimeText } from '../components/DateTimeText'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { EnterpriseActions } from './EnterprisePatterns'
import { PersonRef } from './person-directory'
import { useAttempt, useLoad } from './pms-hooks'
import { changePath, readChanges, type ReadinessKind } from './readiness-change-api'
import { businessProblemMessage } from './request-problem'
import { criticalityName, triggerName } from './technical-words'
import './pms-panels.css'
import { CheckedForm } from './checked-form'
import { openField } from './form-rules'

const copy = localizedCopy('ReadinessChange_tsx_copy'), screens = localizedCopy('TechnicalScreens_tsx_copy'), safety = localizedCopy('SafetyEvents_tsx_copy'), spares = localizedCopy('CriticalSpares_tsx_copy')
const word = (words: object, key: string) => Object.hasOwn(words, key) ? (words as Record<string, string>)[key] : null
const days = ['NEXT_DUE', 'EFFECTIVE_FROM', 'EFFECTIVE_TO']

/** In a list: the row says what one person wrote, and the readiness checks still count what was there before. */
export function WaitingBadge({ language: given }: { language?: Locale }) { const [app] = useAppLanguage(), language = given ?? app; return <Badge tone="warning" data-state="WAITING">{copy[language].badge}</Badge> }

// What a fact says in words. A name that a person gave (a code, a reference, a number) stays as it is.
function Value({ code, value, language }: { code: string; value: string | null; language: Locale }) {
  const t = copy[language]
  if (value === null) return <>—</>
  if (days.includes(code) && /^\d{4}-\d{2}-\d{2}$/.test(value)) return <DateTimeText value={value}/>
  return <bdi>{word(t, 'v_' + value) ?? (code === 'DUE_STATE' ? word(screens[language], 'due_' + value) : code === 'TRIGGER_TYPE' ? triggerName(value, language)
    : code === 'CRITICALITY' ? word(spares[language], 'crit' + value) ?? criticalityName(value, language) : code === 'SEVERITY' ? word(safety[language], 'sev_' + value) : code === 'STATUS' ? word(safety[language], 's_' + value) : null) ?? value}</bdi>
}

/** One line on the view page of a record. It shows nothing unless a change of the record waits; who may confirm is decided by the server. */
export function ReadinessChangePanel({ vessel, kind, id, version, name, language: given, onChanged }: { vessel: string; kind: ReadinessKind; id: string; version?: string | number; name?: string; language?: Locale; onChanged?: () => void }) {
  const [app] = useAppLanguage(), language = given ?? app, t = copy[language], page = useLoad(useCallback((signal: AbortSignal) => readChanges(vessel, kind, id, signal), [vessel, kind, id]), `${vessel}/${kind}/${id}/${version ?? ''}`)
  // UXF-10: Confirm stays open; a reason shorter than 10 characters is named on Confirm and nothing is sent. Who may confirm is still the server's decision.
  const command = useAttempt(() => { page.reload(); onChanged?.() }), [reason, setReason] = useState(''), reasonId = `readiness-reason-${kind}-${id}`, data = page.value, title = name ? `${t.title}: ${name}` : t.title
  if (!data) return page.issue === 'error' ? <p role="alert">{t.failed} <Button variant="outline" size="sm" onClick={page.reload}>{t.reload}</Button></p> : null
  if (!data.waiting) return command.notice ? <p role="status">{t.saved}</p> : null
  const problem = command.issue === 'offline' ? t.offline : command.issue === 'unknown' ? t.unknown : command.code ? businessProblemMessage(command.code, language) : t.failed
  return <section className="pms-panel" aria-label={title} data-testid="readiness-change">
    <h3>{title}</h3><p role="status">{t.hint}</p>
    <ul className="pms-list">{data.changes.map(change => <li key={String(change.sequence)}><DateTimeText value={change.recordedAt}/>{change.actorId && <> · <PersonRef id={change.actorId} locale={language}/></>}
      {change.facts.length > 0 && <dl className="pms-facts">{change.facts.map(f => <div key={f.code}><dt>{word(t, 'f_' + f.code) ?? f.code}</dt><dd>{f.code === 'EQUIPMENT' ? t.changed : <><Value code={f.code} value={f.before} language={language}/> → <Value code={f.code} value={f.now} language={language}/></>}</dd></div>)}</dl>}</li>)}</ul>
    {command.issue && <div role="alert"><p>{problem}</p>{command.issue !== 'unknown' && <Button variant="outline" size="sm" onClick={() => { command.clear(); page.reload() }}>{t.reload}</Button>}</div>}
    {data.canConfirm ? <CheckedForm className="pms-decision" language={language} extra={[!command.pending() && reason.trim().length < 10 && openField(reasonId, t.reason, 10, language)]} onSubmit={e => { e.preventDefault(); void command.run(command.pending() ? null : { path: changePath(vessel, kind, id) + '/confirm', key: crypto.randomUUID(), body: JSON.stringify({ expectedSequence: data.sequence, reason: reason.trim() }) }, () => setReason('')) }}>
      <label className="pms-field"><span>{t.reason}</span><textarea id={reasonId} rows={2} maxLength={2000} value={reason} disabled={command.busy || command.issue === 'unknown'} onChange={e => setReason(e.target.value)}/><small>{t.reasonHint}</small></label>
      <EnterpriseActions align="start" aria-label={title}><Button type="submit" disabled={command.busy}>{command.issue === 'unknown' ? t.again : t.save}</Button>
        <Button type="button" variant="outline" disabled={command.busy || !reason && !command.issue} onClick={() => { command.clear(); setReason('') }}>{t.cancel}</Button></EnterpriseActions></CheckedForm>
      : <p role="note">{data.blocked === 'separation_of_duties' ? t.own : data.blocked === 'person_link_required_to_decide' ? t.unlinked : data.blocked === 'writer_person_link_required' ? t.writerUnlinked : t.right}</p>}
  </section>
}
