import type { ReactNode } from 'react'
import type { Locale } from '../../i18n'
import { usePatternText } from './text'
import './patterns.css'

export type StepState = 'done' | 'current' | 'todo' | 'blocked' | 'unknown'
/** `selected` marks the screen that is open (aria-current="page" on its button); `state` is where the record is. */
export type ProgressStep = Readonly<{ key: string; label: ReactNode; hint?: ReactNode; state: StepState; disabled?: boolean; selected?: boolean }>
const marks: Record<StepState, string | null> = { done: '✓', current: null, todo: null, blocked: '!', unknown: '?' }

/**
 * DESIGN-D2-20261206 (Bugun hero, KayitForm, IsAkisi, KararKapisi): a step bar plus the step list.
 * The state of each step is text (visually hidden), not colour alone; the current step carries aria-current="step".
 * A step the server has not established is 'unknown' (dashed, never the done tick): the bar never counts it as done.
 * With `onSelect` each step is a button (navigation between record screens); without it the list is read-only.
 */
export function StepProgress({ label, steps, onSelect, orientation = 'horizontal', showBar = true, language }: {
  label: string; steps: readonly ProgressStep[]; onSelect?: (key: string) => void
  orientation?: 'horizontal' | 'vertical'; showBar?: boolean; language?: Locale
}) {
  const t = usePatternText(language)
  const currentIndex = steps.findIndex(step => step.state === 'current')
  const done = steps.filter(step => step.state === 'done').length
  const position = currentIndex >= 0 ? currentIndex + 1 : Math.min(done + 1, steps.length)
  // Selectable steps are navigation between record screens; a read-only progress is a labelled group.
  const Root = onSelect ? 'nav' : 'div'
  return <Root className="step-progress" aria-label={label} role={onSelect ? undefined : 'group'} data-orientation={orientation} data-slot="step-progress">
    {showBar && <p className="step-progress__summary">
      <span className="step-progress__count">{t('stepOf', { current: String(position), total: String(steps.length) })}</span>
      <span>{t('stepsDone', { count: done, total: String(steps.length) })}</span>
    </p>}
    {showBar && <div className="step-progress__bar" aria-hidden="true">{steps.map(step => <span key={step.key} data-state={step.state}/>)}</div>}
    <ol className="step-progress__list">{steps.map((step, index) => {
      const content = <>
        <span className="step-progress__mark" aria-hidden="true">{marks[step.state] ?? index + 1}</span>
        <span><span>{step.label}</span>{step.hint && <span className="step-progress__hint">{step.hint}</span>}<span className="sr-only"> ({t('step.' + step.state)})</span></span>
      </>
      return <li key={step.key} className="step-progress__item" data-state={step.state} data-selected={step.selected || undefined} aria-current={step.state === 'current' ? 'step' : undefined}>
        {onSelect ? <button type="button" className="step-progress__button" disabled={step.disabled} aria-current={step.selected ? 'page' : undefined} onClick={() => onSelect(step.key)}>{content}</button> : content}
      </li>
    })}</ol>
  </Root>
}

/** Steps of a linear flow from the index of the current stage. An unknown stage leaves every step 'unknown', never done. */
export function linearSteps<T extends string>(keys: readonly T[], current: T | null | undefined, label: (key: T) => ReactNode, options?: { blocked?: readonly T[]; finished?: boolean }): ProgressStep[] {
  const at = current == null ? -1 : keys.indexOf(current)
  return keys.map((key, index) => ({
    key, label: label(key),
    state: at < 0 ? 'unknown' : options?.blocked?.includes(key) ? 'blocked' : index < at || options?.finished && index === at ? 'done' : index === at ? 'current' : 'todo',
  }))
}
