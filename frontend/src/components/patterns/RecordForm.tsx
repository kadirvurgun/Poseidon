import { useEffect, useId, useLayoutEffect, useRef, useState, type ReactNode, type RefObject } from 'react'
import type { Locale } from '../../i18n'
import { FormErrorSummary, type FormErrorItem } from '../a11y/FormErrorSummary'
import { Button } from '../ui/button'
import { RequestProblemNotice } from '../../product/RequestProblemNotice'
import { UncertainOutcomePanel } from '../../product/UncertainOutcomePanel'
import { fieldCodeMessage } from '../../product/request-problem'
import { RecordFormLead, RecordFormLeadScope } from './record-form-lead'
import { usePatternText } from './text'
import './patterns.css'
import './form-layout.css'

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

// DESIGN-06: a form with noValidate gets no help from the browser, which sends a half-typed date, time or datetime as an empty value. Such a
// submit is stopped here, before any screen sees it, and nothing is sent. Inside RecordForm the field is marked and named in the error
// summary, which takes the focus; elsewhere the browser names the field itself. Typed text is noted for browsers that report no badInput.
const partialTypes = new Set(['date', 'time', 'datetime-local', 'month', 'week'])
const isDateInput = (node: unknown): node is HTMLInputElement => node instanceof HTMLInputElement && partialTypes.has(node.type)
/** The date and time fields of a form that hold typed text but no complete value. */
export const partialDateFields = (form: HTMLFormElement) => Array.from(form.elements).filter(isDateInput)
  .filter(input => !input.disabled && (input.validity.badInput || input.value === '' && input.dataset.typed === 'true'))
export const partialDateEvent = 'poseidon:partial-date'
if (typeof window !== 'undefined') {
  window.addEventListener('keydown', event => {
    const input = event.target
    if (!isDateInput(input)) return
    if (/^\d$/.test(event.key)) input.dataset.typed = 'true'
    else if (event.key === 'Backspace' || event.key === 'Delete') delete input.dataset.typed
  }, true)
  // Any input event the browser reports without badInput is a complete value or an empty field (also the picker's Clear button).
  window.addEventListener('input', event => { if (isDateInput(event.target) && !event.target.validity.badInput) delete event.target.dataset.typed }, true)
  window.addEventListener('submit', event => {
    const form = event.target
    if (!(form instanceof HTMLFormElement) || !form.noValidate) return
    const partial = partialDateFields(form)
    if (!partial.length) return
    event.preventDefault(); event.stopImmediatePropagation()
    const note = new CustomEvent<HTMLInputElement[]>(partialDateEvent, { detail: partial, bubbles: true, cancelable: true })
    form.dispatchEvent(note)
    // Outside RecordForm: the browser's own message at the field (badInput), or at least the focus there.
    if (!note.defaultPrevented && partial[0].reportValidity()) partial[0].focus()
  }, true)
}
/** The half-typed date fields that RecordForm names; they leave the list once they change. */
function usePartialDates(box: RefObject<HTMLDivElement | null>, language?: Locale) {
  const [partial, setPartial] = useState<{ items: FormErrorItem[]; count: number }>({ items: [], count: 0 })
  useEffect(() => {
    const node = box.current
    if (!node) return
    const found = (event: Event) => {
      event.preventDefault()
      const inputs = (event as CustomEvent<HTMLInputElement[]>).detail
      inputs.forEach(input => { input.setAttribute('aria-invalid', 'true'); input.dataset.partial = 'true' })
      setPartial(p => ({ count: p.count + 1, items: inputs.map(input => ({ fieldId: input.id, label: input.labels?.[0]?.textContent?.trim() || input.getAttribute('aria-label') || input.name,
        message: fieldErrorText({ x: ['invalid'] }, 'x', language) ?? '' })) }))
    }
    const changed = (event: Event) => {
      const input = event.target
      if (!isDateInput(input) || input.dataset.partial !== 'true') return
      delete input.dataset.partial; input.removeAttribute('aria-invalid')
      setPartial(p => ({ ...p, items: p.items.filter(i => i.fieldId !== input.id) }))
    }
    node.addEventListener(partialDateEvent, found); node.addEventListener('input', changed); node.addEventListener('change', changed)
    return () => { node.removeEventListener(partialDateEvent, found); node.removeEventListener('input', changed); node.removeEventListener('change', changed) }
  }, [box, language])
  return partial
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
export function RecordForm({ label, title, status, steps, problem, errors, errorAttempt = 0, aside, policyNote, children, language, className, columns, newRecord }: {
  label: string; title?: ReactNode; status?: Readonly<{ text: ReactNode; tone: StatusTone }>
  steps?: ReactNode; problem?: RecordFormProblem | null; errors?: readonly FormErrorItem[]; errorAttempt?: number
  aside?: ReactNode; policyNote?: boolean; children: ReactNode; language?: Locale; className?: string
  /** DESIGN-06: the one form layout. The screen puts its fields in a `form-sheet` with RecordFormSection columns / EnterpriseFormGrid columns. */
  columns?: boolean
  /** QA-007: true for a new record form a screen opens in place, false for an existing record; unset, the address New opened decides. */
  newRecord?: boolean
}) {
  const t = usePatternText(language), headingId = useId(), box = useRef<HTMLDivElement>(null), partial = usePartialDates(box, language)
  const named = [...partial.items, ...(errors ?? []).filter(e => !partial.items.some(p => p.fieldId === e.fieldId))]
  return <div ref={box} className={['record-form', columns && 'record-form--columns', className].filter(Boolean).join(' ')} data-slot="record-form">
    <section className="record-form__main" aria-label={title ? undefined : label} aria-labelledby={title ? headingId : undefined}>
      {steps}
      {(title || status) && <div className="record-form__head">
        {title && <h2 id={headingId}>{title}</h2>}
        {status && <span className="record-form__status" data-tone={status.tone}>{status.text}</span>}
      </div>}
      {problem?.kind === 'request' && <RequestProblemNotice error={problem.error} language={language} onRetry={problem.onRetry} onReloadLatest={problem.onReloadLatest}
        fieldLabel={problem.fieldLabel} fieldId={problem.fieldId} attempt={problem.attempt}/>}
      {problem?.kind === 'uncertain' && <UncertainOutcomePanel busy={problem.busy} parked={problem.parked} language={language} onCheck={problem.onCheck} onEdit={problem.onEdit} onLeave={problem.onLeave}/>}
      {/* Stays mounted without errors, so that it remembers which attempt already took the focus. */}
      {(errors || partial.count > 0) && <FormErrorSummary title={fixFieldsText(t, named.length)} errors={named} attempt={errorAttempt + partial.count}/>}
      {policyNote && <p className="record-form__policy">{t('draftPolicy')}</p>}
      {/* QA-007: a new record opened by New of a grid has its vessel as the first field (nothing for any other form). */}
      <RecordFormLead language={language} newRecord={newRecord}/>
      <RecordFormLeadScope.Provider value={{ language, newRecord }}>{children}</RecordFormLeadScope.Provider>
    </section>
    {aside && <aside className="record-form__aside" aria-label={t('summaryPanel')}>{aside}</aside>}
  </div>
}

/** One titled section of a record form (a fieldset when `fieldset` is set, so `disabled` still locks its controls). */
export function RecordFormSection({ title, description, children, fieldset = false, disabled, columns = false }: { title?: ReactNode; description?: ReactNode; children: ReactNode; fieldset?: boolean; disabled?: boolean
  /** DESIGN-06: the fields stand in the shared column grid. `rows` keeps the section for repeated rows that bring their own grids. */
  columns?: boolean | 'rows' }) {
  const id = useId()
  if (columns) { const body = <>{description && <p className="form-section__description">{description}</p>}<div className={`form-section__body ${columns === 'rows' ? 'form-rows' : 'form-grid'}`}>{children}</div></>
    return fieldset ? <fieldset className="form-section" disabled={disabled}>{title && <legend>{title}</legend>}{body}</fieldset>
      : <section className="form-section" aria-labelledby={title ? id : undefined}>{title && <h3 id={id} className="form-section__title">{title}</h3>}{body}</section> }
  if (fieldset) return <fieldset className="record-form-section" disabled={disabled}><legend className="record-form-section__title">{title}</legend>
    {description && <p className="record-form-section__description">{description}</p>}{children}</fieldset>
  return <section className="record-form-section" aria-labelledby={id}><h3 id={id} className="record-form-section__title">{title}</h3>
    {description && <p className="record-form-section__description">{description}</p>}{children}</section>
}

/**
 * The action row: back / cancel at the start, then "save draft" (always allowed, POL-DEFAULT-01) and "submit" (blocked
 * while required data is missing) at the end. Slots only: the screen passes its own buttons and their disabled rules.
 */
export function RecordFormActions({ start, draft, submit, label, sticky = false, note, problems, language }: { start?: ReactNode; draft?: ReactNode; submit?: ReactNode; label?: string
  /** DESIGN-06: the action bar of a form: cancel and save side by side at its end, at the bottom of the screen while the form is longer than it. */
  sticky?: boolean; note?: ReactNode
  /** The open errors after a person pressed Save (useFormAttempt `shown`), never those of an untouched form. The bar says how many there are and leads to the first one. */
  problems?: readonly FormErrorItem[]; language?: Locale }) {
  const t = usePatternText(language), bar = useRef<HTMLDivElement>(null)
  // A field that gets the focus is scrolled clear of the bar (scroll padding of the page).
  useLayoutEffect(() => {
    const box = bar.current, page = document.documentElement
    if (!sticky || !box) return
    const measure = () => {
      page.style.scrollPaddingBlockEnd = `${box.offsetHeight + 12}px`
      // The bar grew (its message came) over the field that is being filled in: the field moves clear of it.
      const at = document.activeElement
      if (at && !box.contains(at) && box.parentElement?.contains(at) && at.getBoundingClientRect().bottom > box.getBoundingClientRect().top) at.scrollIntoView?.({ block: 'nearest' })
    }
    measure()
    const observer = typeof ResizeObserver === 'function' ? new ResizeObserver(measure) : null
    observer?.observe(box)
    return () => { observer?.disconnect(); page.style.scrollPaddingBlockEnd = '' }
  }, [sticky])
  // PO6-D form action standard (docs/design/form-actions-standard.md): every button of the bar stands together at its end, in the order
  // Cancel · Save draft · Save, also when the bar is not fixed to the bottom of the window.
  if (!sticky) return <div className="record-form-actions" role="group" aria-label={label}>
    <span className="record-form-actions__spacer"/>{start}{draft}{submit}
  </div>
  const text = problems?.length ? <Button type="button" variant="link" onClick={() => document.getElementById(problems[0].fieldId)?.focus()}>{fixFieldsText(t, problems.length)}</Button> : note
  return <div ref={bar} className="record-form-actions record-form-actions--sticky" role="group" aria-label={label}>
    {text && <span className="record-form-actions__note">{text}</span>}<span className="record-form-actions__spacer"/>{start}{draft}{submit}
  </div>
}
/**
 * PO6-D form action standard (docs/design/form-actions-standard.md): the one action bar of a record form. At the bottom right, fixed to the
 * window while the form is longer than it, in the order "Cancel · Save draft · Save" ("Cancel · Save" when the form keeps no draft). The primary
 * action is always called "Save"; a screen whose save does something more says so in `note` or its description, not in the button.
 * `onSave` absent: the Save button submits the surrounding <form>.
 */
export function FormActionBar({ language, onCancel, onDraft, onSave, busy = false, saveDisabled = false, draftDisabled = false, problems, note, sticky = true, label }: {
  language?: Locale; onCancel?: () => void; onDraft?: () => void; onSave?: () => void; busy?: boolean; saveDisabled?: boolean; draftDisabled?: boolean
  problems?: readonly FormErrorItem[]; note?: ReactNode; sticky?: boolean; label?: string
}) {
  const t = usePatternText(language)
  // No wrapper element: the bar stays a direct child of the form, so that position: sticky holds it at the bottom of the window.
  return <RecordFormActions sticky={sticky} language={language} label={label ?? t('form.actions')} problems={problems} note={note}
      start={onCancel && <Button type="button" variant="outline" disabled={busy} onClick={onCancel} data-action="cancel">{t('form.cancel')}</Button>}
      draft={onDraft && <Button type="button" variant="outline" disabled={busy || draftDisabled} onClick={onDraft} data-action="draft">{t('form.saveDraft')}</Button>}
      submit={<Button type={onSave ? 'button' : 'submit'} disabled={busy || saveDisabled} onClick={onSave} data-action="save">{busy ? t('form.saving') : t('form.save')}</Button>}/>
}
/**
 * DESIGN-06: how a form asks for what is missing. Save stays open and an untouched form warns about nothing. Pressing Save with open
 * `problems` sends nothing: `pass()` answers false, and from then on `shown` names the fields (for the error summary, the fields and the
 * action bar). The summary takes the focus for each such attempt. Save is closed only while saving or without the right to write.
 */
export function useFormAttempt(problems: readonly FormErrorItem[]) {
  // The count only grows, so that the summary takes the focus for every failed attempt, also after a successful one; `open` says whether
  // the open fields are named now (from a failed attempt until the next successful one).
  const [state, setState] = useState({ attempt: 0, open: false }), shown: readonly FormErrorItem[] = state.open ? problems : []
  return { attempt: state.attempt, shown, pass: () => { setState(s => problems.length ? { attempt: s.attempt + 1, open: true } : { ...s, open: false }); return problems.length === 0 },
    /** The message of one field after the first attempt. */
    of: (fieldId: string) => shown.find(x => x.fieldId === fieldId)?.message ?? null }
}
/** "Fix 1 field", "Fix 3 fields". */
export const fixFieldsText = (t: (key: string, options?: { count: number }) => string, count: number) => count === 1 ? t('fixField') : t('fixFields', { count })
/** Counts the failed saves of a form, so that the error summary takes the focus once for each of them. */
export function useFailureCount(failure: unknown): number {
  const [seen, setSeen] = useState<{ failure: unknown; count: number }>({ failure: null, count: 0 })
  if (seen.failure !== failure) setSeen({ failure, count: seen.count + (failure ? 1 : 0) })
  return seen.count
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
