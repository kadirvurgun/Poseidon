import type { ReactNode } from 'react'
import { useAppLanguage } from '../../i18n'
import { cn } from '../../lib/utils'
import { StateMessage } from '../ui/state-message'
import { cardsCopy } from './cards-copy'
import './cards.css'

// DESIGN-WAVE3-20261206 (GunlukKayit.dc.html): the time line of daily records and the watch/shift header above a record.
export type TimelineItem = { id: string; time: ReactNode; title: ReactNode; meta?: ReactNode; badges?: ReactNode; current?: boolean }
export function Timeline({ items, label, empty, className }: { items: readonly TimelineItem[]; label: string; empty?: ReactNode; className?: string }) {
  const [language] = useAppLanguage(), c = cardsCopy[language]
  if (items.length === 0) return <StateMessage kind="empty" title={empty ?? c.timelineEmpty}/>
  return <ol className={cn('timeline', className)} aria-label={label}>{items.map(item => <li key={item.id} className="timeline-item" aria-current={item.current ? 'true' : undefined}>
    <span className="timeline-marker" aria-hidden="true"/>
    <span className="timeline-time">{item.time}</span>
    <div className="timeline-content"><div className="timeline-title" dir="auto">{item.title}</div>{item.meta && <div className="timeline-meta" dir="auto">{item.meta}</div>}</div>
    {item.badges && <div className="timeline-badges">{item.badges}</div>}
  </li>)}</ol>
}

/** One day of the strip: how many records of the shown page carry that date. Null = the page cannot say. */
export type ShiftDay = { id: string; weekday: string; day: string; count: number | null; today?: boolean; label: string }
type ShiftProps = { title: ReactNode; context?: ReactNode; shift?: ReactNode; shiftLabel?: ReactNode; badges?: ReactNode; days?: readonly ShiftDay[]; daysLabel?: string; note?: ReactNode; headingLevel?: 2 | 3 }

export function ShiftHeader({ title, context, shift, shiftLabel, badges, days, daysLabel, note, headingLevel = 2 }: ShiftProps) {
  const [language] = useAppLanguage(), c = cardsCopy[language], Heading = headingLevel === 2 ? 'h2' : 'h3'
  return <div className="shift-header">
    <div className="shift-header-main">
      <div className="shift-header-names"><Heading dir="auto">{title}</Heading>{context && <p dir="auto">{context}</p>}</div>
      {shift && <div className="shift-header-shift"><span>{shiftLabel ?? c.shift}</span><strong>{shift}</strong></div>}
      {badges && <div className="shift-header-badges">{badges}</div>}
    </div>
    {days && days.length > 0 && <ol className="shift-days" aria-label={daysLabel ?? c.lastDays}>{days.map(d =>
      <li key={d.id} aria-current={d.today ? 'date' : undefined} data-state={d.count === null ? 'unknown' : d.count > 0 ? 'recorded' : 'none'} aria-label={d.label}>
        <span className="shift-day-weekday" aria-hidden="true">{d.weekday}</span><span className="shift-day-number" aria-hidden="true">{d.day}</span>
        <span className="shift-day-mark" aria-hidden="true">{d.count === null ? '?' : d.count > 0 ? d.count : '·'}</span></li>)}</ol>}
    {note && <p className="shift-header-note">{note}</p>}
  </div>
}

/** The seven days ending today (device local time), counted from the record dates of the shown page only. */
export function shiftDays(dates: readonly (string | null | undefined)[], language: string, words: { recorded: string; none: string }, now = new Date()): ShiftDay[] {
  const key = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`
  const counts = new Map<string, number>()
  for (const value of dates) if (value && /^\d{4}-\d{2}-\d{2}/.test(value)) counts.set(value.slice(0, 10), (counts.get(value.slice(0, 10)) ?? 0) + 1)
  const weekday = new Intl.DateTimeFormat(language, { weekday: 'short' }), long = new Intl.DateTimeFormat(language, { dateStyle: 'long' })
  return Array.from({ length: 7 }, (_, i) => {
    const d = new Date(now.getFullYear(), now.getMonth(), now.getDate() - 6 + i), id = key(d), count = counts.get(id) ?? 0
    return { id, weekday: weekday.format(d), day: String(d.getDate()).padStart(2, '0'), count, today: i === 6,
      label: `${long.format(d)}: ${count > 0 ? words.recorded.replace('{{count}}', String(count)) : words.none}` }
  })
}
