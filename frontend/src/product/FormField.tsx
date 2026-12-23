import { useEffect, useId, useRef, useState, type ReactNode } from 'react'
import { FieldError, usePatternText, type FieldSize } from '../components/patterns'
import type { Locale } from '../i18n'
import './form-field.css'

export type ControlProps = { id: string; 'aria-invalid'?: true; 'aria-describedby'?: string }
/**
 * DESIGN-06: one field of the shared form layout for a screen that has no field component of its own: the label, the control, its help and its
 * error. `children` draws the control from the given props, so the help and the error are read with the control and not as part of its name.
 */
export function FormField({ id: fixed, label, size = 'medium', rowStart, required, hint, error, children, ...data }: {
  id?: string; label: ReactNode; size?: FieldSize; rowStart?: boolean; required?: boolean; hint?: ReactNode; error?: string | null; children: (control: ControlProps) => ReactNode; [data: `data-${string}`]: string | undefined
}) {
  const own = useId(), id = fixed ?? own, t = usePatternText()
  return <div {...data} className="form-field" data-size={size} data-row-start={rowStart || undefined}>
    <label htmlFor={id}>{label}{required && <span className="form-field__required"> ({t('field.required')})</span>}</label>
    {children({ id, 'aria-invalid': error ? true : undefined, 'aria-describedby': [hint && `${id}-hint`, error && `${id}-error`].filter(Boolean).join(' ') || undefined })}
    {hint && <small id={`${id}-hint`}>{hint}</small>}<FieldError id={`${id}-error`} message={error}/></div>
}

/** For what a save said, above the fields: the box takes the focus when `seen` appears or changes. Give the box tabIndex -1. */
export function useNoticeFocus<T>(seen: T) {
  const box = useRef<HTMLDivElement>(null)
  useEffect(() => { if (seen) box.current?.focus() }, [seen])
  return box
}
/** What a save said, above the fields. It takes the focus when it appears or changes, because the Save button of a long form stands far below it. */
export function SaveNotice({ children, seen, className, code }: { children: ReactNode; seen: unknown; className?: string; code?: string }) {
  const box = useNoticeFocus(seen)
  return <div ref={box} tabIndex={-1} role="alert" className={className} data-code={code}>{children}</div>
}

/**
 * A step (submit, approve, release, close, send) acts on the saved version. While the page holds unsaved edits it does not run: its button keeps
 * the focus (aria-disabled) and `note`, shown beside it, says why. Nothing is saved for the person. `step` gives the props of the button; a screen that
 * keeps its own onClick leaves `run` out and asks `held` first.
 */
export function useSavedSteps(unsaved: boolean, reason?: string, /** The page language where the screen gets one. */ language?: Locale) {
  const id = useId(), t = usePatternText(language)
  return { held: unsaved, note: unsaved ? <span id={id} className="step-held-note" data-state="save-first">{reason ?? t('saveDraftFirst')}</span> : null,
    step: (disabled: boolean, run?: () => void) => unsaved ? { 'aria-disabled': true as const, 'aria-describedby': id, ...run && { onClick: () => {} } } : { disabled, ...run && { onClick: run } } }
}
/** Save stays open on an unchanged form; pressing it then sends nothing and says so. */
export function useChangedSave(changed: boolean) {
  const t = usePatternText(), [told, setTold] = useState(false)
  return { pass: () => { setTold(!changed); return changed }, note: told && !changed ? <span role="status">{t('nothingToSave')}</span> : null }
}
