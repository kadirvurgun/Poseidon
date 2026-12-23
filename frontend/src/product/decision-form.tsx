import { useEffect, useState, type ReactNode } from 'react'
import type { FormErrorItem } from '../components/a11y/FormErrorSummary'
import { FieldError, RecordForm, RecordFormActions, RecordFormSection, useFormAttempt, usePatternText } from '../components/patterns'
import { useLeaveGuard } from './use-leave-guard'

/**
 * DESIGN-07: a human decision or record form on the one form layout of DESIGN-06. `values` are the entries of the form (compared with the
 * first ones for the leave guard); `problems` are the rules a press must meet, in the order of the form. Pressing the action with open
 * problems sends nothing and names them; an untouched form warns about nothing. Nothing here chooses or defaults a decision.
 */
/** `baseline`: owned by a parent that keeps the values while the form itself remounts (a reload), so the entries stay unsaved across it. */
export function useDecisionForm(values: unknown, problems: readonly (FormErrorItem | false | null | undefined | '' | 0)[], baseline?: { value: string | null; set: (value: string) => void }) {
  // With a baseline the parent value is compared on every render, so a remount before settle() cannot keep a saved form dirty (QA PR #80 note 1).
  const snapshot = JSON.stringify(values), [first, setFirstState] = useState(() => baseline?.value ?? snapshot), dirty = snapshot !== (baseline?.value ?? first)
  const keep = baseline?.value === null ? baseline.set : null
  useEffect(() => { keep?.(first) }, [keep, first])
  const setFirst = (value: string) => { baseline?.set(value); setFirstState(value) }
  const check = useFormAttempt(problems.filter((x): x is FormErrorItem => !!x)), guard = useLeaveGuard(dirty)
  return { ...check, dirty, guard,
    /** The entries were recorded: they are no longer unsaved (the form stays as it is). */
    settle: () => setFirst(snapshot),
    /** Props of a control: its id, and after a failed press aria-invalid with its message (`hint`: the id of standing help). */
    input: (id: string, hint?: string) => { const wrong = !!check.of(id), by = [hint, wrong && `${id}-error`].filter(Boolean).join(' ')
      return { id, 'aria-invalid': wrong || undefined, 'aria-describedby': by || undefined } },
    error: (id: string) => <FieldError id={`${id}-error`} message={check.of(id)}/> }
}
export type DecisionFormState = ReturnType<typeof useDecisionForm>

export { openField } from './form-rules'

/** The shared "(required)" word after a label that is not an EnterpriseField (a legend of choices). */
export function RequiredMark() {
  const t = usePatternText()
  return <span className="form-field__required"> ({t('field.required')})</span>
}

/**
 * The frame: RecordForm with the error summary, the form (noValidate), the fields in the shared column grid and the sticky action bar
 * (start: Cancel; submit: the action that records). The screen keeps its own command, body, permissions and disabled rules.
 */
export function DecisionForm({ label, title, form, onSubmit, intro, after, start, submit, children, testId }: {
  label: string; title?: ReactNode; form: DecisionFormState; onSubmit: () => void; intro?: ReactNode; after?: ReactNode
  start?: ReactNode; submit: ReactNode; children: ReactNode; testId?: string }) {
  const t = usePatternText()
  return <RecordForm columns label={label} title={title} errors={form.shown} errorAttempt={form.attempt}>
    <form className="form-sheet" aria-label={label} noValidate data-testid={testId} onSubmit={e => { e.preventDefault(); if (form.pass()) onSubmit() }}>{form.guard}
      {intro}
      <RecordFormSection columns>{children}</RecordFormSection>
      {after}
      <RecordFormActions sticky label={`${label}: ${t('panel.actions')}`} problems={form.shown} start={start} submit={submit}/>
    </form>
  </RecordForm>
}
