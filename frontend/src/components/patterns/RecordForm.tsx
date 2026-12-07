import { useId, type ReactNode } from 'react'
import type { Locale } from '../../i18n'
import { FormErrorSummary, type FormErrorItem } from '../a11y/FormErrorSummary'
import { RequestProblemNotice } from '../../product/RequestProblemNotice'
import { UncertainOutcomePanel } from '../../product/UncertainOutcomePanel'
import { fieldCodeMessage } from '../../product/request-problem'
import { usePatternText } from './text'
import './patterns.css'

/** Field errors as the server sends them: `errors: { "fields.endAt": ["end_before_start"] }`. */
export type FieldErrors = Readonly<Record<string, readonly string[]>>
export type StatusTone = 'neutral' | 'info' | 'success' | 'warning' | 'danger' | 'unknown'

/** Words for the codes of one field path (or its last segment). Unknown codes read "Invalid value"; codes are never shown raw. */
export function fieldErrorText(errors: FieldErrors | undefined, path: string, locale?: Locale): string | null {
  if (!errors) return null
  const last = (p: string) => p.split(/[.[\]]/).filter(Boolean).pop() ?? p
  const codes = Object.entries(errors).filter(([key]) => key === path || last(key) === path).flatMap(([, value]) => value)
  return codes.length ? Array.from(new Set(codes.map(code => fieldCodeMessage(code, locale)))).join(' ') : null
}
/** Summary rows for FormErrorSummary: each links to its field by id. */
export function fieldErrorItems(errors: FieldErrors | undefined, labelOf: (path: string) => string, idOf: (path: string) => string, locale?: Locale): FormErrorItem[] {
  return Object.keys(errors ?? {}).map(path => ({ fieldId: idOf(path), label: labelOf(path), message: fieldErrorText(errors, path, locale) ?? '' }))
}
/** Props for an invalid input: aria-invalid plus the id of its message (render <FieldError id=...> next to it). */
export const invalidProps = (message: string | null | undefined, messageId: string) => message ? { 'aria-invalid': true as const, 'aria-describedby': messageId } : {}
export function FieldError({ id, message }: { id: string; message: string | null | undefined }) {
  return message ? <span id={id} className="field-error">! {message}</span> : null
}

export type RecordFormProblem =
  | Readonly<{ kind: 'request'; error: unknown; onRetry?: () => void; onReloadLatest?: () => void; fieldLabel?: (path: string) => string | undefined; fieldId?: (path: string) => string | undefined; attempt?: number }>
  | Readonly<{ kind: 'uncertain'; busy: boolean; parked?: boolean; onCheck: () => void; onEdit?: () => void; onLeave?: () => void }>

/**
 * DESIGN-D2-20261206 (KayitForm): the record form frame. Main column: optional step progress, a heading with the save
 * status chip, the problem area (the shared U-14 RequestProblemNotice — 409 offers "load latest and reapply" — or the
 * U-07 UncertainOutcomePanel), the field error summary on top, then the screen's own sections and actions.
 * Right column: summary / evidence panels. The frame is presentation only: it renders no <form> and sends nothing; the
 * screen keeps its form element, validation, commands and permissions.
 */
export function RecordForm({ label, title, status, steps, problem, errors, errorAttempt = 0, aside, policyNote, children, language, className }: {
  label: string; title?: ReactNode; status?: Readonly<{ text: ReactNode; tone: StatusTone }>
  steps?: ReactNode; problem?: RecordFormProblem | null; errors?: readonly FormErrorItem[]; errorAttempt?: number
  aside?: ReactNode; policyNote?: boolean; children: ReactNode; language?: Locale; className?: string
}) {
  const t = usePatternText(language), headingId = useId()
  return <div className={['record-form', className].filter(Boolean).join(' ')} data-slot="record-form">
    <section className="record-form__main" aria-label={title ? undefined : label} aria-labelledby={title ? headingId : undefined}>
      {steps}
      {(title || status) && <div className="record-form__head">
        {title && <h2 id={headingId}>{title}</h2>}
        {status && <span className="record-form__status" data-tone={status.tone}>{status.text}</span>}
      </div>}
      {problem?.kind === 'request' && <RequestProblemNotice error={problem.error} language={language} onRetry={problem.onRetry} onReloadLatest={problem.onReloadLatest}
        fieldLabel={problem.fieldLabel} fieldId={problem.fieldId} attempt={problem.attempt}/>}
      {problem?.kind === 'uncertain' && <UncertainOutcomePanel busy={problem.busy} parked={problem.parked} language={language} onCheck={problem.onCheck} onEdit={problem.onEdit} onLeave={problem.onLeave}/>}
      {errors && errors.length > 0 && <FormErrorSummary title={t('fixFields', { count: errors.length })} errors={errors} attempt={errorAttempt}/>}
      {policyNote && <p className="record-form__policy">{t('draftPolicy')}</p>}
      {children}
    </section>
    {aside && <aside className="record-form__aside" aria-label={t('summaryPanel')}>{aside}</aside>}
  </div>
}

/** One titled section of a record form (a fieldset when `fieldset` is set, so `disabled` still locks its controls). */
export function RecordFormSection({ title, description, children, fieldset = false, disabled }: { title: ReactNode; description?: ReactNode; children: ReactNode; fieldset?: boolean; disabled?: boolean }) {
  const id = useId()
  if (fieldset) return <fieldset className="record-form-section" disabled={disabled}><legend className="record-form-section__title">{title}</legend>
    {description && <p className="record-form-section__description">{description}</p>}{children}</fieldset>
  return <section className="record-form-section" aria-labelledby={id}><h3 id={id} className="record-form-section__title">{title}</h3>
    {description && <p className="record-form-section__description">{description}</p>}{children}</section>
}

/**
 * The action row: back / cancel at the start, then "save draft" (always allowed, POL-DEFAULT-01) and "submit" (blocked
 * while required data is missing) at the end. Slots only: the screen passes its own buttons and their disabled rules.
 */
export function RecordFormActions({ start, draft, submit, label }: { start?: ReactNode; draft?: ReactNode; submit?: ReactNode; label?: string }) {
  return <div className="record-form-actions" role="group" aria-label={label}>
    {start}<span className="record-form-actions__spacer"/>{draft}{submit}
  </div>
}

export type CheckItem = Readonly<{ key: string; text: ReactNode; tone: StatusTone }>
const checkMarks: Record<StatusTone, string> = { success: '✓', warning: '!', danger: '!', info: 'i', neutral: '·', unknown: '?' }
/** A right-column panel ("Otomatik kontroller", "Özet", "Kanıt"): a title and a list of items whose state is a mark and text. */
export function RecordSummaryPanel({ title, items, children, language }: { title: ReactNode; items?: readonly CheckItem[]; children?: ReactNode; language?: Locale }) {
  const t = usePatternText(language), id = useId()
  return <section className="record-form-panel" aria-labelledby={id}>
    <h3 id={id}>{title}</h3>
    {items && items.length > 0 && <ul className="record-form-panel__items">{items.map(item => <li key={item.key} className="record-form-panel__item" data-tone={item.tone}>
      <span className="record-form-panel__mark" aria-hidden="true">{checkMarks[item.tone]}</span>
      <span>{item.text}<span className="sr-only"> ({t('tone.' + item.tone)})</span></span>
    </li>)}</ul>}
    {children}
  </section>
}
