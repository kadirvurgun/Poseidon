import { useId, type ReactNode } from 'react'
import { SegmentedControl } from '../patterns/SegmentedControl'
import { Button } from '../ui/button'
import { useInsightsCopy } from './insights-copy'
import './insights.css'

/**
 * DESIGN-D5-20261206 (Analiz.dc.html "Dönem seç → göster"): start and end date of a period plus quick presets. A preset only
 * fills the two dates of the draft; nothing is read until the person presses the screen's own submit button. The end date
 * keeps the screen's meaning (inclusive or exclusive) through its label.
 */
export type Period = Readonly<{ from: string; to: string }>
const presetDays = [30, 90, 365] as const
type Preset = 'custom' | `${typeof presetDays[number]}`

/** `days` days before `to` (YYYY-MM-DD, UTC calendar). */
export function periodBefore(to: string, days: number): string {
  const end = Date.parse(to + 'T00:00:00Z')
  return Number.isNaN(end) ? '' : new Date(end - days * 86400000).toISOString().slice(0, 10)
}

export function PeriodPicker({ legend, fromLabel, toLabel, submitLabel, value, onChange, onSubmit, min, max, valid, disabled, presets = true, invalidText, children }: {
  legend: string; fromLabel: string; toLabel: string; submitLabel: string; value: Period; onChange: (value: Period) => void; onSubmit: (value: Period) => void
  min?: string; max?: string; valid: boolean; disabled?: boolean; presets?: boolean; invalidText?: string; children?: ReactNode
}) {
  const k = useInsightsCopy(), id = useId()
  const active: Preset = presetDays.find(d => value.to && value.from === periodBefore(value.to, d))?.toString() as Preset | undefined ?? 'custom'
  const options = [...presetDays.map(d => ({ value: String(d) as Preset, label: d === 30 ? k.last30 : d === 90 ? k.last90 : k.last365 })), { value: 'custom' as Preset, label: k.custom }]
  return <form className="period-picker" aria-label={legend} onSubmit={e => { e.preventDefault(); if (valid && !disabled) onSubmit(value) }}>
    <div className="period-picker-head"><h2 className="period-picker-title">{legend}</h2>
      {presets && <SegmentedControl label={k.presets} value={active} options={options} className="period-picker-presets"
        onChange={choice => { if (choice !== 'custom') onChange({ from: periodBefore(value.to || (max ?? new Date().toISOString().slice(0, 10)), Number(choice)), to: value.to || (max ?? new Date().toISOString().slice(0, 10)) }) }}/>}</div>
    <div className="period-picker-fields">
      <label className="pms-field period-picker-field" htmlFor={`${id}-from`}><span>{fromLabel}</span>
        <input id={`${id}-from`} type="date" required min={min} max={value.to || max} value={value.from} aria-invalid={!valid && value.from !== '' && value.to !== '' || undefined}
          onChange={e => onChange({ ...value, from: e.target.value })}/></label>
      <label className="pms-field period-picker-field" htmlFor={`${id}-to`}><span>{toLabel}</span>
        <input id={`${id}-to`} type="date" required min={value.from || min} max={max} value={value.to} aria-invalid={!valid && value.from !== '' && value.to !== '' || undefined}
          onChange={e => onChange({ ...value, to: e.target.value })}/></label>
      {children}
      <Button type="submit" className="period-picker-submit" disabled={!valid || disabled}>{submitLabel}</Button>
    </div>
    {!valid && invalidText && value.from !== '' && value.to !== '' && <p role="alert" className="period-picker-error">{invalidText}</p>}
  </form>
}
