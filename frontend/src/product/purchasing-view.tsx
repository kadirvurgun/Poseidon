import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react'
import { FormActionBar, FormField, RecordFormActions, fieldProps, patternText, usePatternText } from '../components/patterns'
import { Badge, type BadgeTone } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { DateTimeText } from '../components/DateTimeText'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { hasPresentationText, presentationText } from '../i18n/presentation'
import * as api from './api'
import type { OperationVessel } from './OperationGrid'
import { EntityBackLink, useCommandKey } from './EntityWorkspace'
import { EnterprisePageHeader } from './EnterprisePatterns'
import type { PurchaseEvent, SupplyStep } from './purchasing-api'
import { sendSupply } from './purchasing-api'
import { readProblem } from './request-problem'
import { usePersonLabels } from './person-directory'
import { useCheckedProblems } from './checked-form'
import './purchasing.css'

// NP-12: shared words, states and form parts of the supplier, stock and purchasing screens. What the server does not know is shown as unknown;
// a refused step stays visible with its reason.
export const purchasingCopy = localizedCopy('Purchasing_tsx_copy')
export type PurchasingCopy = (typeof purchasingCopy)[Locale]
export const word = (c: PurchasingCopy, code: string | null | undefined, prefix = '') => code ? (c as Record<string, string>)[prefix + code] ?? code : c.unknown

const sentence = (code: string, language: Locale) => /^[a-z][a-z0-9_]*$/.test(code) && hasPresentationText('problem.codes.' + code, language) ? presentationText('problem.codes.' + code, undefined, language) : null
export const refusalText = (code: string, language: Locale) => sentence(code, language) ?? presentationText(code === 'permission_denied' ? 'problem.forbidden' : 'problem.business', undefined, language)
export const forbiddenText = (language: Locale) => presentationText('problem.forbidden', undefined, language)
export const editText = (language: Locale) => patternText('entity.command.edit', undefined, language)
/** What was refused, in words: the rule itself when the server named one, else the general sentence for that kind of answer. */
export function failureText(error: unknown, language: Locale): string {
  const problem = readProblem(error, language), codes = [problem.code, ...(error instanceof api.ApiError ? Object.values(error.errors ?? {}).flat().map(String) : [])]
  const known = [...new Set(codes.map(code => sentence(code, language)).filter((x): x is string => x !== null))]
  return known.length ? known.join(' ') : problem.message
}

const tones: Readonly<Record<string, BadgeTone>> = {
  DRAFT: 'neutral', SUBMITTED: 'info', APPROVED: 'success', REJECTED: 'danger', CANCELLED: 'neutral', SENT: 'info', AWARDED: 'success', ISSUED: 'info', PARTIALLY_RECEIVED: 'warning',
  RECEIVED: 'success', CLOSED: 'neutral', SUPERSEDED: 'neutral', WITHDRAWN: 'neutral', NO_MOVEMENT: 'unknown', NOT_CONFIGURED: 'unknown', BELOW_MINIMUM: 'danger', ABOVE_MAXIMUM: 'warning',
  WITHIN_LIMITS: 'neutral', NO_RATE: 'unknown', EXPIRED: 'warning', Active: 'success', Inactive: 'neutral',
}
export const StateBadge = ({ c, code }: { c: PurchasingCopy; code: string }) =>
  <Badge tone={tones[code] ?? 'unknown'} data-state={code}>{code === 'Active' ? c.active : code === 'Inactive' ? c.inactive : word(c, code)}</Badge>

/** The server's decimal text in the reader's notation; never rounded, never calculated. */
export function decimalText(value: string | null | undefined, language: Locale): string | null {
  if (value == null) return null
  return /^-?\d+(\.\d+)?$/.test(value) ? new Intl.NumberFormat(language, { maximumFractionDigits: 12 }).format(value as unknown as number) : value
}
export const Amount = ({ value, currency, language }: { value: string; currency: string; language: Locale }) => <bdi className="purchasing-amount">{decimalText(value, language)} {currency}</bdi>
export const Quantity = ({ value, unit, language, c }: { value: string | null | undefined; unit: string | null; language: Locale; c: PurchasingCopy }) =>
  value == null ? <span data-state="UNKNOWN">{c.unknown}</span> : <bdi>{decimalText(value, language)} {unit}</bdi>
/** A price the reader has no right to see. It exists or not: the server does not say. */
export const Price = ({ value, currency, language, c }: { value: string | null; currency: string; language: Locale; c: PurchasingCopy }) =>
  value === null ? <span data-state="WITHHELD">{c.withheld}</span> : <Amount value={value} currency={currency} language={language}/>
export const Absent = ({ c }: { c: PurchasingCopy }) => <span data-state="UNKNOWN">{c.unknown}</span>
export const dayText = (day: string | null, language: Locale) => day === null ? '—' : new Intl.DateTimeFormat(language, { dateStyle: 'medium', timeZone: 'UTC' }).format(new Date(day + 'T00:00:00Z'))
export const textOrNull = (value: string) => value.trim() === '' ? null : value.trim()

/** The one list a page shows, with retry. */
export function useSupplyList<T>(load: (signal: AbortSignal) => Promise<T>) {
  const [data, setData] = useState<T | null>(null), [error, setError] = useState<unknown>(null), [loading, setLoading] = useState(true), [attempt, setAttempt] = useState(0)
  useEffect(() => {
    const controller = new AbortController()
    load(controller.signal).then(value => { if (!controller.signal.aborted) { setData(value); setError(null); setLoading(false) } })
      .catch(failure => { if (!controller.signal.aborted) { setError(failure ?? new api.ApiError(0, 'network')); setLoading(false) } })
    return () => controller.abort()
  }, [load, attempt])
  const retry = useCallback(() => { setLoading(true); setAttempt(n => n + 1) }, [])
  return { data, error, loading, retry }
}
export function ReadGate<T>({ data, error, onRetry, language, children }: { data: T | null; error: unknown; onRetry: () => void; language: Locale; children: (data: T) => ReactNode }) {
  const pt = usePatternText(language)
  if (data !== null) return <>{children(data)}</>
  if (!error) return <p role="status">{pt('entity.loading')}</p>
  return <div role="alert"><p>{failureText(error, language)}</p><Button variant="outline" size="sm" onClick={onRetry}>{pt('entity.retry')}</Button></div>
}

/** A record that is not in the list: still being read again, or not there. */
export function Missing({ c, loading, language }: { c: PurchasingCopy; loading: boolean; language: Locale }) { const pt = usePatternText(language); return loading ? <p role="status">{pt('entity.loading')}</p> : <p role="alert">{c.notFound}</p> }

/** One command at a time; the same content keeps its Idempotency-Key, so a retry after a lost answer is applied once. */
export function useSupplyCommand(session: api.Session | null) {
  const [busy, setBusy] = useState(false), [error, setError] = useState<unknown>(null), [done, setDone] = useState(false), key = useCommandKey()
  const send = async <T,>(method: 'PUT' | 'POST', path: string, body: unknown, after: (answer: T) => void) => {
    if (!session || busy) return
    setBusy(true); setError(null); setDone(false)
    try { const answer = await sendSupply<T>(method, path, body, session.csrfToken, key.keyFor(path + JSON.stringify(body)), new AbortController().signal); key.done(); setDone(true); after(answer) }
    catch (failure) { setError(failure ?? new api.ApiError(0, 'network')) } finally { setBusy(false) }
  }
  return { busy, error, done, send, clear: () => { setError(null); setDone(false) } }
}
export type SupplyCommander = ReturnType<typeof useSupplyCommand>
export const CommandNote = ({ command, c, language }: { command: SupplyCommander; c: PurchasingCopy; language: Locale }) =>
  command.error ? <p role="alert">{failureText(command.error, language)}</p> : command.done ? <p role="status">{c.saved}</p> : null

// ---- Layout ------------------------------------------------------------------------------
// The page header keeps its description behind the info button, so the state of a record and a note about a whole list have their own visible line.
export const PageTop = ({ title, intro, note, badge, back, c, go, actions }: { title: string; intro?: ReactNode; note?: ReactNode; badge?: ReactNode; back?: string; c: PurchasingCopy; go: (href: string) => void; actions?: ReactNode }) => <>
  <EnterprisePageHeader title={title} description={intro} actions={actions}/>
  {(note || badge) && <div className="purchasing-context">{badge}{note}</div>}
  {back && <EntityBackLink href={back} label={c.backToList} go={go}/>}
</>
export const Section = ({ id, title, children }: { id: string; title: string; children: ReactNode }) => <section className="vessel-registry__section" aria-labelledby={id}><h2 id={id}>{title}</h2>{children}</section>
export const Facts = ({ rows }: { rows: readonly (readonly [string, ReactNode])[] }) => <dl className="vessel-registry__facts">{rows.map(([term, value]) => <div key={term}><dt>{term}</dt><dd>{value ?? '—'}</dd></div>)}</dl>
export const Table = ({ label, head, children }: { label: string; head: readonly ReactNode[]; children: ReactNode }) => <div className="purchasing-table" tabIndex={0} role="group" aria-label={label}>
  <table><thead><tr>{head.map((h, i) => <th scope="col" key={i}>{h}</th>)}</tr></thead><tbody>{children}</tbody></table></div>
export const Link = ({ href, go, children }: { href: string; go: (href: string) => void; children: ReactNode }) => <a href={href} onClick={e => { e.preventDefault(); go(href) }}>{children}</a>

// ---- Form parts --------------------------------------------------------------------------
export const TextField = ({ id, label, value, onChange, max = 200, hint, required, disabled, decimal, type = 'text', multiline }: {
  id: string; label: string; value: string; onChange: (value: string) => void; max?: number; hint?: string; required?: boolean; disabled?: boolean; decimal?: boolean; type?: string; multiline?: boolean
}) => <FormField id={id} label={label} hint={hint} required={required}>{multiline
  ? <textarea {...fieldProps(id, null, !!hint)} value={value} maxLength={max} disabled={disabled} onChange={e => onChange(e.target.value)}/>
  : <input {...fieldProps(id, null, !!hint)} type={type} value={value} maxLength={type === 'text' ? max : undefined} autoComplete="off" inputMode={decimal ? 'decimal' : undefined} dir={decimal ? 'ltr' : undefined}
    disabled={disabled} required={required} onChange={e => onChange(e.target.value)}/>}</FormField>
export const SelectField = ({ id, label, value, onChange, options, empty, hint, required, disabled }: {
  id: string; label: string; value: string; onChange: (value: string) => void; options: readonly (readonly [string, string])[]; empty?: string; hint?: string; required?: boolean; disabled?: boolean
}) => <FormField id={id} label={label} hint={hint} required={required}><select {...fieldProps(id, null, !!hint)} value={value} disabled={disabled} required={required} onChange={e => onChange(e.target.value)}>
  {empty !== undefined && <option value="">{empty}</option>}{options.map(([v, text]) => <option key={v} value={v}>{text}</option>)}</select></FormField>
export const Check = ({ id, label, checked, onChange, disabled }: { id?: string; label: string; checked: boolean; onChange: (value: boolean) => void; disabled?: boolean }) =>
  <label className="purchasing-check"><input id={id} type="checkbox" checked={checked} disabled={disabled} onChange={e => onChange(e.target.checked)}/> {label}</label>
export function currencyOptions(codes: readonly string[], language: Locale): (readonly [string, string])[] {
  const names = new Intl.DisplayNames(language, { type: 'currency' }); return codes.map(code => [code, `${code} · ${names.of(code) ?? code}`] as const)
}
/** DESIGN-06 action bar. A whole record form (no own label) uses the standard bar of docs/design/form-actions-standard.md: "Cancel · Save" at the
 * bottom right, fixed to the window while the form has Cancel (PO UAT 23.12.2026, "Düğme düzeni bozuk formlar"). A step inside a record (Reverse,
 * Record payment, Issue link...) keeps its own name and its row in place. `saveDisabled` closes Save alone, `busy` the whole bar. UXF-10: inside a
 * CheckedForm, Save stays open; after a failed Save the bar names how many fields are open and leads to the first one. */
export function FormActions({ c, language, busy, saveDisabled = false, onCancel, label, sticky }: { c: PurchasingCopy; language: Locale; busy: boolean; saveDisabled?: boolean; onCancel?: () => void; label?: string; sticky?: boolean }) {
  const pt = usePatternText(language), problems = useCheckedProblems()
  if (label === undefined) return <FormActionBar language={language} busy={busy} saveDisabled={saveDisabled} problems={problems} onCancel={onCancel} sticky={sticky ?? onCancel !== undefined}/>
  return <RecordFormActions sticky={sticky ?? false} language={language} label={label ?? c.save} problems={problems}
    start={onCancel && <Button type="button" variant="outline" disabled={busy} onClick={onCancel}>{pt('entity.cancel')}</Button>}
    submit={<Button type="submit" disabled={busy || saveDisabled}>{label}</Button>}/>
}

/** A command of the list toolbar that needs a reason opens the record with the reason field in focus. */
export function useReasonFocus(id: string, on: boolean | undefined) { useEffect(() => { if (on) document.getElementById(id)?.focus() }, [id, on]) }

// ---- Steps and history -------------------------------------------------------------------
/** Every step of the record: what can be done now as a button, what cannot with the reason. A step out of turn is left out. */
export function StepPanel({ c, language, steps, busy, focus, onStep }: { c: PurchasingCopy; language: Locale; steps: readonly SupplyStep[]; busy: boolean; focus?: boolean; onStep: (action: string, reason: string | null) => void }) {
  const [reason, setReason] = useState(''), shown = steps.filter(s => s.refusal !== 'invalid_state'); useReasonFocus('purchasing-reason', focus)
  if (shown.length === 0) return null
  return <Section id="purchasing-steps" title={c.steps}>
    <TextField id="purchasing-reason" label={c.reason} value={reason} onChange={setReason} max={2000} multiline disabled={busy}/>
    <div className="vessel-registry__actions">{shown.map(s => <Button key={s.action} variant={s.action === 'APPROVE' || s.action === 'SUBMIT' || s.action === 'SEND' || s.action === 'ISSUE' ? 'default' : 'outline'} disabled={busy || s.refusal !== null}
      aria-describedby={s.refusal ? `step-${s.action}` : undefined} onClick={() => onStep(s.action, textOrNull(reason))}>{word(c, s.action, 'a_')}</Button>)}</div>
    {shown.filter(s => s.refusal).map(s => <p key={s.action} id={`step-${s.action}`} className="vessel-registry__hint">{word(c, s.action, 'a_')}: {refusalText(s.refusal!, language)}</p>)}
  </Section>
}
export function HistoryPanel({ c, history }: { c: PurchasingCopy; history: readonly PurchaseEvent[] }) {
  const pt = usePatternText(), person = usePersonLabels(history.map(e => e.actorId))
  return <Section id="purchasing-history" title={c.history}><Table label={c.history} head={[c.date, pt('entity.command.custom'), c.status, c.reason, c.person]}>
    {history.map(e => <tr key={e.revision}><td><DateTimeText value={e.savedAt}/></td><td>{word(c, e.action, 'a_')}</td><td><StateBadge c={c} code={e.state}/></td><td>{e.reason ?? '—'}</td><td>{person(e.actorId)}</td></tr>)}</Table></Section>
}

// ---- Vessel column for records that can also be ashore ------------------------------------
export const ashore = 'shore'
export const vesselOrShore = (c: PurchasingCopy, vesselId: string | null, code: string | null, name: string | null) =>
  vesselId === null ? { vesselId: ashore, vesselCode: '—', vesselName: c.shore } : { vesselId, vesselCode: code ?? '', vesselName: name ?? '' }
export const withShore = (c: PurchasingCopy, vessels: readonly OperationVessel[], shows: boolean, canWrite: boolean): OperationVessel[] =>
  shows || canWrite ? [{ id: ashore, code: '—', name: c.shore, canWrite, status: 'Active' }, ...vessels] : [...vessels]
export const routeVessel = (value: string | null) => value === ashore ? null : value
export function usePurchasingLanguage() { const [language] = useAppLanguage(); return useMemo(() => ({ language, c: purchasingCopy[language] }), [language]) }
