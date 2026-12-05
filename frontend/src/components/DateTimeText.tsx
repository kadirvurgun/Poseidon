import { useAppLanguage, type Locale } from '../i18n'
import './date-time.css'
import { presentationText } from '../i18n/presentation'
import { formatDay, formatInstant, isIsoDay, isIsoInstant, parseInstant } from '../lib/datetime'

// U-04: every displayed instant goes through lib/datetime. The machine value stays in dateTime for
// assistive technology and copy; the text is the reader's language, zone and an explicit zone label.
export function DateTimeText({ value, language, timeZone, utc, seconds, day, empty }: {
  value: string | null | undefined; language?: Locale; timeZone?: string; utc?: boolean; seconds?: boolean
  /** Show only the calendar day. */ day?: boolean
  /** Text for no date; default "—" with "No date" as the accessible title. */ empty?: string
}) {
  const [current] = useAppLanguage(), locale = language ?? current
  const real = isIsoDay(value) || parseInstant(value) !== null
  // A value that is not an ISO date at all (free text, a period label) is shown as written, not hidden.
  if (!real && typeof value === 'string' && value.trim() && !isIsoInstant(value)) return <span>{value}</span>
  if (!real) return <span className="date-empty" title={presentationText('datetime.noDate', undefined, locale)} data-empty-date="">{empty ?? presentationText('datetime.empty', undefined, locale)}</span>
  const text = day || isIsoDay(value) ? formatDay(value, { locale, timeZone, utc }) : formatInstant(value, { locale, timeZone, utc, seconds })
  return <time dateTime={value!} className="date-text">{text}</time>
}
