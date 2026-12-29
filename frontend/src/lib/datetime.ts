// U-04 (PO UAT 05.12.2026, B-03/B-17/E-08): the one date/time formatter of the user interface.
// A stored instant is UTC; the reader sees it in their own language and time zone with the zone written out
// ("05.12.2026 20:36 TSİ"). UTC is shown only when asked for, and then labelled. An absent value, an
// unparsable value and the Unix epoch placeholder (1970-01-01) read as "no date", never as a fake instant.
import { isLocale, type Locale } from '../i18n'
import { currentLocale, presentationText } from '../i18n/presentation'

export type InstantFormat = {
  /** App locale; any other value (e.g. a legacy language string) falls back to the selected language. */
  locale?: Locale | string
  /** IANA zone. Default: the browser's zone. */
  timeZone?: string
  /** Show the instant in UTC with an explicit "UTC" label. */
  utc?: boolean
  seconds?: boolean
}

const isoInstant = /^\d{4}-\d{2}-\d{2}[T ]\d{2}:\d{2}(?::\d{2}(?:\.\d{1,9})?)?(?:Z|[+-]\d{2}:?\d{2})$/i
const isoDay = /^\d{4}-\d{2}-\d{2}$/
// Placeholder instants written by default-initialised server values. Anything before 1970-01-02 is not a real record time here.
const placeholderLimit = Date.UTC(1970, 0, 2)
const turkeyZones = new Set(['Europe/Istanbul', 'Asia/Istanbul', 'Turkey'])

export function isIsoInstant(value: unknown): boolean { return typeof value === 'string' && isoInstant.test(value.trim()) }
export function isIsoDay(value: unknown): boolean { return typeof value === 'string' && isoDay.test(value.trim()) }

/** Parses an ISO instant (offset required) to a Date; null for empty, invalid or placeholder values. */
export function parseInstant(value: string | Date | null | undefined): Date | null {
  if (value === null || value === undefined) return null
  const time = value instanceof Date ? value.getTime() : typeof value === 'string' && isIsoInstant(value) ? Date.parse(trimFraction(value.trim())) : Number.NaN
  return Number.isFinite(time) && time >= placeholderLimit ? new Date(time) : null
}
// Date.parse accepts at most milliseconds in some engines; .NET writes 7 fractional digits.
function trimFraction(value: string) { return value.replace(/(\.\d{3})\d+/, '$1').replace(' ', 'T') }

export function browserTimeZone(): string {
  try { return Intl.DateTimeFormat().resolvedOptions().timeZone || 'UTC' } catch { return 'UTC' }
}
function validZone(zone: string) { try { new Intl.DateTimeFormat('en', { timeZone: zone }); return true } catch { return false } }

/** The short zone name shown next to a time: TSİ/TRT for Türkiye, "UTC", else the platform's short name (e.g. GMT+1). */
export function zoneLabel(timeZone: string, at: Date = new Date(), locale: Locale = currentLocale()): string {
  if (timeZone === 'UTC' || timeZone === 'Etc/UTC') return 'UTC'
  if (turkeyZones.has(timeZone)) return presentationText('datetime.zoneTurkey', undefined, locale)
  try {
    const part = new Intl.DateTimeFormat(locale, { timeZone, timeZoneName: 'short' }).formatToParts(at).find(p => p.type === 'timeZoneName')
    return part?.value ?? timeZone
  } catch { return timeZone }
}

// QA-037 (UAT 29.12.2026, "tek tarih biçimi"): Turkish reads GG.AA.YYYY SS:DD everywhere. QA-036: in every other language the
// month is written as a word ("08 Dec 2026"), so 12/08/2026 can never be read as either 12 August or 8 December.
function dayFields(locale: Locale): Intl.DateTimeFormatOptions {
  return locale === 'tr' ? { year: 'numeric', month: '2-digit', day: '2-digit' } : { year: 'numeric', month: 'short', day: '2-digit' }
}
/** The Intl locale of a date: English is written day-first ("08 Dec 2026"), never US month-first. */
const dateLocale = (locale: Locale) => locale === 'en' ? 'en-GB' : locale
function localeOf(options: InstantFormat): Locale { return isLocale(options.locale) ? options.locale : currentLocale() }
function zoneOf(options: InstantFormat) {
  if (options.utc) return 'UTC'
  const zone = options.timeZone ?? browserTimeZone()
  return validZone(zone) ? zone : 'UTC'
}

/** "05.12.2026 20:36 TSİ" (tr) / "05 Dec 2026 20:36 GMT+3" (en)… The empty marker for no date. */
export function formatInstant(value: string | Date | null | undefined, options: InstantFormat = {}): string {
  const locale = localeOf(options), at = parseInstant(value)
  if (!at) return presentationText('datetime.empty', undefined, locale)
  const timeZone = zoneOf(options)
  const text = new Intl.DateTimeFormat(dateLocale(locale), { calendar: 'gregory', numberingSystem: 'latn', timeZone, ...dayFields(locale),
    hour: '2-digit', minute: '2-digit', second: options.seconds ? '2-digit' : undefined, hourCycle: 'h23' }).format(at)
  return `${text.replace(/,(?=\s)/, '')} ${zoneLabel(timeZone, at, locale)}`
}

/** A calendar day ("2026-12-05") or the day of an instant, without time: "05.12.2026". */
export function formatDay(value: string | null | undefined, options: InstantFormat = {}): string {
  const locale = localeOf(options)
  if (typeof value === 'string' && isIsoDay(value)) {
    const [y, m, d] = value.trim().split('-').map(Number)
    const at = new Date(Date.UTC(y, m - 1, d))
    if (at.getTime() < placeholderLimit - 86400000 || at.getUTCMonth() !== m - 1) return presentationText('datetime.empty', undefined, locale)
    return new Intl.DateTimeFormat(dateLocale(locale), { calendar: 'gregory', numberingSystem: 'latn', timeZone: 'UTC', ...dayFields(locale) }).format(at)
  }
  const at = parseInstant(value)
  if (!at) return presentationText('datetime.empty', undefined, locale)
  return new Intl.DateTimeFormat(dateLocale(locale), { calendar: 'gregory', numberingSystem: 'latn', timeZone: zoneOf(options), ...dayFields(locale) }).format(at)
}

/** Formats a value that may be an ISO instant or day; any other value is returned unchanged. */
export function formatMaybeDate(value: string, options: InstantFormat = {}): string {
  if (isIsoInstant(value)) return formatInstant(value, options)
  if (isIsoDay(value)) return formatDay(value, options)
  return value
}
/** Replaces ISO instants embedded in a sentence ("… at 2026-12-05T11:30:41Z") with the readable form. */
export function formatDatesInText(value: string, options: InstantFormat = {}): string {
  return value.replace(/\d{4}-\d{2}-\d{2}T\d{2}:\d{2}(?::\d{2}(?:\.\d{1,9})?)?(?:Z|[+-]\d{2}:?\d{2})/gi, match => formatInstant(match, options))
}

// ---- date/time inputs: the user picks local wall time; the command carries UTC.
const pad = (n: number) => String(n).padStart(2, '0')
function wallParts(at: Date, timeZone: string) {
  const parts = Object.fromEntries(new Intl.DateTimeFormat('en-GB', { timeZone, hourCycle: 'h23', year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit' })
    .formatToParts(at).map(p => [p.type, p.value]))
  return `${parts.year}-${parts.month}-${parts.day}T${parts.hour}:${parts.minute}`
}
/** ISO instant → value of <input type="datetime-local"> in the zone ("2026-12-05T20:36"); '' for no date. */
export function toLocalInputValue(value: string | null | undefined, timeZone = browserTimeZone()): string {
  const at = parseInstant(value)
  return at ? wallParts(at, validZone(timeZone) ? timeZone : 'UTC') : ''
}
/** <input type="datetime-local"> value in the zone → ISO UTC instant ("2026-12-05T17:36:00Z"); null when empty or invalid. */
export function fromLocalInputValue(local: string, timeZone = browserTimeZone()): string | null {
  const match = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})$/.exec(local.trim())
  if (!match) return null
  const [, y, mo, d, h, mi] = match.map(Number)
  const zone = validZone(timeZone) ? timeZone : 'UTC'
  const wanted = `${match[1]}-${match[2]}-${match[3]}T${match[4]}:${match[5]}`
  // Two passes resolve the zone offset at that wall time (DST-safe for whole-hour and half-hour zones).
  let guess = Date.UTC(y, mo - 1, d, h, mi)
  for (let i = 0; i < 2; i++) {
    const shown = wallParts(new Date(guess), zone), [sy, smo, sd, sh, smi] = shown.split(/[-T:]/).map(Number)
    guess += Date.UTC(y, mo - 1, d, h, mi) - Date.UTC(sy, smo - 1, sd, sh, smi)
  }
  if (wallParts(new Date(guess), zone) !== wanted) return null // A wall time skipped by a DST change.
  const at = new Date(guess)
  return `${at.getUTCFullYear()}-${pad(at.getUTCMonth() + 1)}-${pad(at.getUTCDate())}T${pad(at.getUTCHours())}:${pad(at.getUTCMinutes())}:00Z`
}
