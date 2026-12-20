import { useId, type MouseEvent, type ReactNode } from 'react'
import type { Locale } from '../i18n'
import { FormErrorSummary, type FormErrorItem } from '../components/a11y/FormErrorSummary'
import { FieldError, fieldErrorText, fixFieldsText, useFormAttempt, usePatternText, patternText } from '../components/patterns'

/** One open point of a form: an empty required field, a wrong value, or a text shorter than `min` characters. */
export const openField = (fieldId: string, label: string, why: 'required' | 'invalid' | number = 'required', language?: Locale): FormErrorItem =>
  ({ fieldId, label, message: typeof why === 'number' ? patternText('minText', { count: why }, language) : fieldErrorText({ x: [why] }, 'x', language) ?? '' })

/**
 * useFormAttempt with the parts a plain form needs: the summary, and the error of each field at the field. Pressing Save with open points
 * sends nothing and names them; an untouched form warns about nothing. Put noValidate on the form.
 */
export function useFormRules(points: readonly (FormErrorItem | false | null | undefined | 0 | '')[], language?: Locale) {
  const t = usePatternText(language), check = useFormAttempt(points.filter((x): x is FormErrorItem => !!x))
  return { ...check,
    // Always in the page: it remembers for which attempt it took the focus, and shows nothing without errors.
    summary: <FormErrorSummary title={fixFieldsText(t, check.shown.length)} errors={check.shown} attempt={check.attempt}/>,
    /** Props of the control; `hint` is the id of its standing help. */
    field: (id: string, hint?: string) => { const wrong = !!check.of(id), by = [hint, wrong && `${id}-error`].filter(Boolean).join(' ')
      return { 'aria-invalid': wrong || undefined, 'aria-describedby': by || undefined } },
    error: (id: string) => <FieldError id={`${id}-error`} message={check.of(id)}/> }
}

/**
 * A step that acts on the saved version (submit, approve, close, send) waits while the page holds unsaved edits. Its button stays focusable,
 * does nothing, and names the reason that stands beside it. Nothing is saved on the way.
 */
export function useSavedSteps(unsaved: boolean, language?: Locale, /** Other words for the reason, where what waits is not a draft. */ why?: string) {
  const id = useId(), t = usePatternText(language)
  return {
    /** Props of the step button. `run` is left out for a submit button; its form asks `unsaved` as well. */
    step: (run?: () => void) => ({ 'aria-disabled': unsaved || undefined, 'aria-describedby': unsaved ? id : undefined,
      className: unsaved ? 'opacity-50 cursor-not-allowed' : undefined,
      onClick: (event: MouseEvent) => { if (unsaved) event.preventDefault(); else run?.() } }),
    reason: (unsaved ? <span id={id} className="text-sm" data-state="save-first">{why ?? t('saveDraftFirst')}</span> : null) as ReactNode }
}
