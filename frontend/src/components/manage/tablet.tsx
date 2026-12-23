import { useId, type ReactNode } from 'react'
import { Badge } from '../ui/badge'
import { useManageCopy } from './manage-copy'
import './manage.css'

/**
 * DESIGN-D6-20261206 (TabletGaz.dc.html, TabletRamak.dc.html): field-tablet controls with 56–64 px touch targets.
 * A reading inside the declared limits is shown as information ("inside limits"), never as a green pass: the server
 * evaluates the saved reading. Without limits the state is unknown.
 */
export type ReadingStateKind = 'inside' | 'outside' | 'invalid' | 'missing' | 'limit-unknown'
export function readingState(value: number | null | 'invalid', limits: { min: number | null; max: number } | null): ReadingStateKind {
  if (value === 'invalid') return 'invalid'
  if (value === null) return 'missing'
  if (!limits) return 'limit-unknown'
  return (limits.min !== null && value < limits.min) || value > limits.max ? 'outside' : 'inside'
}
const tones = { inside: 'info', outside: 'danger', invalid: 'danger', missing: 'unknown', 'limit-unknown': 'unknown' } as const
export function ReadingState({ state }: { state: ReadingStateKind }) {
  const c = useManageCopy()
  const text = { inside: c.readingInside, outside: c.readingOutside, invalid: c.readingInvalid, missing: c.readingMissing, 'limit-unknown': c.readingLimitUnknown }[state]
  return <Badge tone={tones[state]} data-reading={state} className="reading-state">{text}</Badge>
}

/** The allowed band on a scale with a marker for the typed value. Drawn only when the limits are known; decorative (the state is text). */
export function RangeMeter({ min, max, scaleMax, value }: { min: number | null; max: number; scaleMax: number; value: number | null }) {
  const pct = (x: number) => `${Math.max(0, Math.min(100, (x / scaleMax) * 100))}%`
  const low = min ?? 0
  return <div className="range-meter" aria-hidden="true">
    <span className="range-meter__band" style={{ insetInlineStart: pct(low), inlineSize: `calc(${pct(Math.min(max, scaleMax))} - ${pct(low)})` }}/>
    {value !== null && <span className="range-meter__mark" style={{ insetInlineStart: pct(value) }}/>}
  </div>
}

export type ChoiceOption<T extends string> = Readonly<{ value: T; label: ReactNode; icon?: ReactNode }>
/** Large radio tiles (category) or chips (place / time). Native radios: arrow keys move, the group has one tab stop. */
export function ChoiceTiles<T extends string>({ legend, name, options, value, onChange, disabled, variant = 'tile', number }: {
  legend: ReactNode; name: string; options: readonly ChoiceOption<T>[]; value: T | null; onChange: (value: T) => void
  disabled?: boolean; variant?: 'tile' | 'chip'; number?: number
}) {
  return <fieldset className="choice-tiles" data-variant={variant} disabled={disabled}>
    <legend className="choice-tiles__legend">{number !== undefined && <span className="choice-tiles__number" aria-hidden="true">{number}</span>}{legend}</legend>
    <div className="choice-tiles__options">{options.map(o => <label key={o.value} className="choice-tile" data-checked={o.value === value || undefined}>
      <input type="radio" name={name} value={o.value} checked={o.value === value} onChange={() => onChange(o.value)}/>
      {o.icon && <span className="choice-tile__icon" aria-hidden="true">{o.icon}</span>}<span>{o.label}</span>
    </label>)}</div>
  </fieldset>
}

/** An on/off switch with its explanation. A disabled switch states why (for example a company rule that is not open). */
export function TabletSwitch({ label, description, checked, disabled, onChange }: {
  label: ReactNode; description: ReactNode; checked: boolean; disabled?: boolean; onChange?: (checked: boolean) => void
}) {
  const id = useId()
  return <div className="tablet-switch" data-disabled={disabled || undefined}>
    <button type="button" role="switch" aria-checked={checked} aria-describedby={id + '-d'} disabled={disabled} className="tablet-switch__button"
      onClick={() => onChange?.(!checked)}><span className="tablet-switch__track" aria-hidden="true"><span className="tablet-switch__knob"/></span><span>{label}</span></button>
    <p id={id + '-d'} className="tablet-switch__note">{description}</p>
  </div>
}

/** "n of total steps done" as words plus a decorative segment bar. */
export function QuickProgress({ done }: { done: readonly boolean[] }) {
  const c = useManageCopy(), count = done.filter(Boolean).length
  return <div className="quick-progress">
    <p className="quick-progress__text">{c.progress.replace('{{done}}', String(count)).replace('{{total}}', String(done.length))}</p>
    <span className="quick-progress__bar" aria-hidden="true">{done.map((d, i) => <span key={i} data-done={d || undefined}/>)}</span>
  </div>
}
