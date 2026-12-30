import { createContext, useContext, useEffect, useRef, useState, type ComponentProps, type FormEvent } from 'react'
import { FormErrorSummary, type FormErrorItem } from '../components/a11y/FormErrorSummary'
import { fixFieldsText, usePatternText } from '../components/patterns'
import type { Locale } from '../i18n'
import { openField } from './form-rules'
import { NewRecordVesselField } from './NewRecordVessel'
import { RecordFormLeadScope } from '../components/patterns/record-form-lead'

// UXF-10 (DESIGN-06 rule of useFormAttempt for the NP record forms): Save stays open and is closed only while the command is sent. Pressing
// Save with an open field sends nothing; the error summary on top of the form names each field and links to it (and takes the focus once
// per attempt), and the field is marked invalid until it is right. An untouched form warns about nothing. The open fields are those the form
// itself marks for the browser (required, a choice that was typed but not taken, a number out of its range, a half-typed date), plus
// what the screen adds (at least one line chosen); the browser's own bubbles are off (noValidate). What the server refuses is still shown
// by the screen, field by field, as before. This is presentation only: no rule of a record, step or decision changes here.
const Shown = createContext<readonly FormErrorItem[]>([])
/** The open fields after a failed Save, for the action bar of the form (RecordFormActions problems). */
export const useCheckedProblems = () => useContext(Shown)

type Control = HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement
const isControl = (node: unknown): node is Control => node instanceof HTMLInputElement || node instanceof HTMLSelectElement || node instanceof HTMLTextAreaElement
const blankable = (node: Control) => !(node instanceof HTMLInputElement) || !['checkbox', 'radio', 'file', 'hidden'].includes(node.type)
function labelOf(node: Control): string {
  const label = node.labels?.[0]
  if (label) {
    const copy = label.cloneNode(true) as HTMLElement
    copy.querySelectorAll('.form-field__required').forEach(x => x.remove())
    const text = copy.textContent?.trim()
    if (text) return text
  }
  return node.getAttribute('aria-label') ?? node.name ?? node.id
}
/** The controls of a form that its own marks say are not answered or not valid, in the order of the form. */
export function openControls(form: HTMLFormElement, language?: Locale): FormErrorItem[] {
  const out: FormErrorItem[] = []
  Array.from(form.elements).forEach((node, index) => {
    if (!isControl(node) || !node.willValidate) return
    const empty = blankable(node) && node.value.trim() === ''
    const missing = node.required && empty
    if (!missing && node.validity.valid) return
    const v = node.validity, min = node instanceof HTMLSelectElement ? 0 : node.minLength
    const why = missing || v.valueMissing || v.customError && empty ? 'required' as const : v.tooShort && min > 0 ? min : 'invalid' as const
    const id = node.id || node.name || ('field-' + index)
    if (!out.some(x => x.fieldId === id)) out.push(openField(id, labelOf(node), why, language))
  })
  return out
}
const same = (a: readonly FormErrorItem[], b: readonly FormErrorItem[]) => a.length === b.length && a.every((x, i) => x.fieldId === b[i].fieldId && x.message === b[i].message && x.label === b[i].label)

/**
 * A record form with the useFormAttempt rule. "onSubmit" runs only when nothing is open; "extra" adds the screen's own open points
 * (each names the id of the control it belongs to). Use it in place of a form element; its buttons keep "disabled" only while sending.
 */
export function CheckedForm({ onSubmit, extra, language, children, newRecord, ...props }: Omit<ComponentProps<'form'>, 'onSubmit' | 'noValidate' | 'ref'> & {
  onSubmit: (event: FormEvent<HTMLFormElement>) => void; extra?: readonly (FormErrorItem | false | null | undefined | 0 | '')[]; language?: Locale
  /** QA-007: true for a new record form a screen opens in place, false for an existing record; unset, the address New opened decides. */
  newRecord?: boolean }) {
  // Inside a RecordForm the record form offers the vessel field (once, at its top).
  const inRecordForm = useContext(RecordFormLeadScope) !== null
  const form = useRef<HTMLFormElement>(null), t = usePatternText(language), marked = useRef<string[]>([])
  const [state, setState] = useState({ attempt: 0, open: false }), [controls, setControls] = useState<readonly FormErrorItem[]>([])
  const own = (extra ?? []).filter((x): x is FormErrorItem => !!x)
  const merge = (found: readonly FormErrorItem[]) => [...found, ...own.filter(x => !found.some(c => c.fieldId === x.fieldId))]
  const shown = state.open ? merge(controls) : [], shownKey = shown.map(x => x.fieldId).join('\n')
  // After a failed Save the list follows the fields: a field leaves it as soon as it is right (also a choice that is taken with a click).
  useEffect(() => {
    const node = form.current
    if (!node || !state.open) return
    let timer = 0
    const later = () => { clearTimeout(timer); timer = window.setTimeout(() => { const now = openControls(node, language); setControls(old => same(old, now) ? old : now) }, 0) }
    const kinds = ['input', 'change', 'click', 'focusout'] as const
    kinds.forEach(kind => node.addEventListener(kind, later))
    return () => { clearTimeout(timer); kinds.forEach(kind => node.removeEventListener(kind, later)) }
  }, [state.open, language])
  // The named fields carry aria-invalid while they are named.
  useEffect(() => {
    const ids = shownKey ? shownKey.split('\n') : []
    marked.current.filter(id => !ids.includes(id)).forEach(id => document.getElementById(id)?.removeAttribute('aria-invalid'))
    ids.forEach(id => document.getElementById(id)?.setAttribute('aria-invalid', 'true'))
    marked.current = ids
  }, [shownKey])
  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    const found = openControls(event.currentTarget, language)
    setControls(found)
    if (merge(found).length) { setState(s => ({ attempt: s.attempt + 1, open: true })); return }
    setState(s => s.open ? { ...s, open: false } : s)
    onSubmit(event)
  }
  return <form ref={form} noValidate {...props} onSubmit={submit}>
    <FormErrorSummary title={fixFieldsText(t, shown.length)} errors={shown} attempt={state.attempt}/>
    {/* QA-007: a new record opened by New of a grid has its vessel as the first field (nothing for any other form). */}
    {!inRecordForm && <NewRecordVesselField language={language} newRecord={newRecord}/>}
    <Shown.Provider value={shown}>{children}</Shown.Provider>
  </form>
}
