import { useId, useState, type InputHTMLAttributes } from 'react'
import { useAppLanguage } from '../i18n'
import './date-time.css'
import { presentationText } from '../i18n/presentation'
import { browserTimeZone, fromLocalInputValue, toLocalInputValue, zoneLabel } from '../lib/datetime'

// U-04: a date-time picker in the user's local time. The value in and out is an ISO UTC instant (or ''),
// so commands keep their UTC contract; the zone is written under the field instead of asking for UTC by hand.
type Props = Omit<InputHTMLAttributes<HTMLInputElement>, 'value' | 'onChange' | 'type' | 'defaultValue'> & {
  value: string | null | undefined
  onChange: (utcIso: string) => void
  timeZone?: string
}
export function DateTimeInput({ value, onChange, timeZone, id, ...rest }: Props) {
  const [locale] = useAppLanguage(), zone = timeZone ?? browserTimeZone(), hintId = useId(), inputId = id ?? hintId + '-input'
  const shown = toLocalInputValue(value, zone)
  // Keep the half-typed text locally: the UTC value only changes on a complete wall time.
  const [draft, setDraft] = useState<{ basis: string; text: string } | null>(null)
  const text = draft && draft.basis === shown ? draft.text : shown
  const describedBy = [rest['aria-describedby'], hintId].filter(Boolean).join(' ')
  return <span className="date-time-input">
    <input {...rest} id={inputId} type="datetime-local" step={60} value={text} aria-describedby={describedBy}
      onChange={event => {
        const next = event.target.value, utc = next ? fromLocalInputValue(next, zone) : ''
        setDraft({ basis: shown, text: next })
        if (utc !== null) onChange(utc)
      }}/>
    <small id={hintId} className="date-time-input__hint">{presentationText('datetime.inputHint', { zone: zoneLabel(zone, new Date(), locale) }, locale)}</small>
  </span>
}
