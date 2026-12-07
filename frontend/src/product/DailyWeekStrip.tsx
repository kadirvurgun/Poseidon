import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import type { DailyRecord } from './daily-operations-api'

/**
 * UAT5 (PO 009 "Günlük kayıtlar"): seven days ending today with a per-day state taken only from the records already read for the list.
 *   reviewed – every record dated that day has a recorded review (RECORDED_UNASSESSED; recorded, not an assessment of the content),
 *   pending  – at least one record dated that day waits for its review,
 *   none     – the read is complete (first page, nothing more) and holds no record of that day,
 *   unknown  – the read failed, or it is only part of the records (more pages / later page), so a day without a record here is not known.
 * A day not read is never shown as "no record" and nothing is shown as approved or valid.
 */
export const weekStripCopy = localizedCopy('DailyWeekStrip_tsx_copy')
export type WeekDayState = 'reviewed' | 'pending' | 'none' | 'unknown'
export type WeekDay = { id: string; weekday: string; day: string; today: boolean; state: WeekDayState; count: number; label: string }
type Page = { items: readonly Pick<DailyRecord, 'fields' | 'reviewState'>[]; hasMore: boolean; offset: number } | null

const dayKey = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`
const recordDay = (r: Pick<DailyRecord, 'fields'>) => {
  const f = r.fields.report_date ?? r.fields.log_date
  return f?.state === 'Known' && f.value && /^\d{4}-\d{2}-\d{2}/.test(f.value) ? f.value.slice(0, 10) : null
}

export function weekDays(page: Page, language: Locale, now = new Date()): WeekDay[] {
  const c = weekStripCopy[language], complete = page !== null && !page.hasMore && page.offset === 0
  const byDay = new Map<string, Pick<DailyRecord, 'reviewState'>[]>()
  for (const r of page?.items ?? []) { const id = recordDay(r); if (id) byDay.set(id, [...byDay.get(id) ?? [], r]) }
  const weekday = new Intl.DateTimeFormat(language, { weekday: 'short' }), long = new Intl.DateTimeFormat(language, { dateStyle: 'long' })
  return Array.from({ length: 7 }, (_, i) => {
    const d = new Date(now.getFullYear(), now.getMonth(), now.getDate() - 6 + i), id = dayKey(d), rows = byDay.get(id) ?? []
    const state: WeekDayState = rows.length > 0 ? (rows.every(r => r.reviewState === 'RECORDED_UNASSESSED') ? 'reviewed' : 'pending') : complete ? 'none' : 'unknown'
    const text = state === 'reviewed' ? c.reviewed.replace('{{count}}', String(rows.length)) : state === 'pending' ? c.pending.replace('{{count}}', String(rows.length))
      : state === 'none' ? c.none : page === null ? c.failed : c.unknown
    return { id, weekday: weekday.format(d), day: String(d.getDate()).padStart(2, '0'), today: i === 6, state, count: rows.length, label: `${long.format(d)}: ${text}` }
  })
}

const marks: Record<WeekDayState, string> = { reviewed: '✓', pending: '!', none: '·', unknown: '?' }

/** page null = the list could not be read: every day is UNKNOWN. */
export function DailyWeekStrip({ page, language, now }: { page: Page; language: Locale; now?: Date }) {
  const c = weekStripCopy[language], days = weekDays(page, language, now)
  return <div className="daily-week" data-testid="daily-week-strip">
    <ol className="shift-days daily-week-days" aria-label={c.stripLabel}>{days.map(d =>
      <li key={d.id} aria-current={d.today ? 'date' : undefined} data-state={d.state} aria-label={d.label} title={d.label}>
        <span className="shift-day-weekday" aria-hidden="true">{d.weekday}</span><span className="shift-day-number" aria-hidden="true">{d.day}</span>
        <span className="shift-day-mark" aria-hidden="true">{marks[d.state]}</span></li>)}</ol>
    <p className="shift-header-note">{c.legend}</p>
  </div>
}
