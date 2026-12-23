import { useRef, type KeyboardEvent } from 'react'
import './patterns.css'

export type SegmentedOption<T extends string> = Readonly<{ value: T; label: string; disabled?: boolean }>

/**
 * DESIGN-D2-20261206 (TasarimSistemi / KayitListe "Rahat | Sıkı"): a single choice among two to five short options,
 * used where tabs would be too heavy. ARIA radio group with a roving tab stop: Tab enters on the checked option,
 * arrow keys move and select, Home/End jump to the ends. Disabled options are skipped.
 */
export function SegmentedControl<T extends string>({ label, value, options, onChange, className }: {
  label: string; value: T; options: readonly SegmentedOption<T>[]; onChange: (value: T) => void; className?: string
}) {
  const refs = useRef<(HTMLButtonElement | null)[]>([])
  const enabled = options.map((o, i) => o.disabled ? -1 : i).filter(i => i >= 0)
  const checkedIndex = options.findIndex(o => o.value === value)
  const tabStop = checkedIndex >= 0 && !options[checkedIndex].disabled ? checkedIndex : enabled[0]
  const move = (event: KeyboardEvent<HTMLButtonElement>, index: number) => {
    const at = enabled.indexOf(index)
    const rtl = getComputedStyle(event.currentTarget).direction === 'rtl'
    const forward = event.key === (rtl ? 'ArrowLeft' : 'ArrowRight') || event.key === 'ArrowDown'
    const backward = event.key === (rtl ? 'ArrowRight' : 'ArrowLeft') || event.key === 'ArrowUp'
    const target = forward ? enabled[(at + 1) % enabled.length] : backward ? enabled[(at - 1 + enabled.length) % enabled.length]
      : event.key === 'Home' ? enabled[0] : event.key === 'End' ? enabled[enabled.length - 1] : undefined
    if (target === undefined) return
    event.preventDefault()
    refs.current[target]?.focus()
    if (options[target].value !== value) onChange(options[target].value)
  }
  return <div role="radiogroup" aria-label={label} className={['segmented-control', className].filter(Boolean).join(' ')} data-slot="segmented-control">
    {options.map((option, index) => <button key={option.value} ref={node => { refs.current[index] = node }} type="button" role="radio"
      className="segmented-control__option" aria-checked={option.value === value} disabled={option.disabled} tabIndex={index === tabStop ? 0 : -1}
      onClick={() => { if (option.value !== value) onChange(option.value) }} onKeyDown={event => move(event, index)}>{option.label}</button>)}
  </div>
}
