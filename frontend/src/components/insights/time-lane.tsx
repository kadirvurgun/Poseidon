import { useId, type ReactNode } from 'react'
import { fillText, useInsightsCopy } from './insights-copy'
import './insights.css'

/**
 * DESIGN-D5-20261206 (Takvim.dc.html): rows on one time axis (rotation, survey windows, dry-dock packages, review dates).
 * Positions come only from recorded dates. A missing start is "date unknown" (dashed chip, no bar); a missing end is drawn
 * to the edge of the range and named "open-ended", never as a closed period. A bar outside the range is named, not hidden.
 */
export type LaneTone = 'neutral' | 'info' | 'warning' | 'danger' | 'unknown' | 'accent'
export type LaneBar = Readonly<{
  id: string; start: string | null; end: string | null; label: string; tone?: LaneTone
  /** A single date (review due, survey due): drawn as a marker, `end` is ignored. */
  point?: boolean; onOpen?: () => void
}>
export type LaneRow = Readonly<{ id: string; label: ReactNode; sub?: ReactNode; bars: readonly LaneBar[] }>

const ms = (day: string) => Date.parse(day.slice(0, 10) + 'T00:00:00Z')
const isDay = (v: string | null): v is string => !!v && !Number.isNaN(ms(v))

/** Month starts inside [from, to] as YYYY-MM-01, at most `limit` (thinned evenly). */
export function monthTicks(from: string, to: string, limit = 12): string[] {
  if (!isDay(from) || !isDay(to) || ms(to) < ms(from)) return []
  const ticks: string[] = [], start = new Date(ms(from)), end = ms(to)
  const y = start.getUTCFullYear()
  let m = start.getUTCMonth() + (start.getUTCDate() === 1 ? 0 : 1)
  for (;;) { const t = Date.UTC(y + Math.floor(m / 12), m % 12, 1); if (t > end) break; ticks.push(new Date(t).toISOString().slice(0, 10)); m++ }
  if (ticks.length <= limit) return ticks
  const step = Math.ceil(ticks.length / limit)
  return ticks.filter((_, i) => i % step === 0)
}

export function TimeLane({ label, from, to, rows, rowHeader, formatDay, emptyText, ...props }: {
  label: string; from: string; to: string; rows: readonly LaneRow[]; rowHeader: string; formatDay: (day: string) => string; emptyText?: string; 'data-testid'?: string
}) {
  const k = useInsightsCopy(), id = useId()
  const start = ms(from), span = Math.max(86400000, ms(to) - start + 86400000)
  const at = (day: string) => Math.min(100, Math.max(0, (ms(day) - start) / span * 100))
  const ticks = monthTicks(from, to)
  const month = (day: string) => new Intl.DateTimeFormat(document.documentElement.lang || undefined, { month: 'short', year: '2-digit', timeZone: 'UTC' }).format(new Date(ms(day)))
  const today = new Date().toISOString().slice(0, 10)
  if (!rows.length) return <p role="status" className="time-lane-empty">{emptyText ?? k.laneEmpty}</p>
  return <section className="time-lane" aria-labelledby={`${id}-title`} data-testid={props['data-testid']}>
    <h3 id={`${id}-title`} className="time-lane-title">{label} <span className="time-lane-range">{formatDay(from)} – {formatDay(to)}</span></h3>
    <div className="time-lane-grid" role="list">
      <div className="time-lane-axis" aria-hidden="true"><span className="time-lane-axis-head">{rowHeader}</span>
        <span className="time-lane-scale">{ticks.map(t => <span key={t} className="time-lane-tick" style={{ insetInlineStart: `${at(t)}%` }}>{month(t)}</span>)}
          {today >= from && today <= to && <span className="time-lane-today" style={{ insetInlineStart: `${at(today)}%` }}>{k.today}</span>}</span></div>
      {rows.map(row => <div key={row.id} className="time-lane-row" role="listitem">
        <div className="time-lane-head"><span className="time-lane-name">{row.label}</span>{row.sub && <span className="time-lane-sub">{row.sub}</span>}</div>
        <div className="time-lane-track" style={{ blockSize: `${Math.max(1, row.bars.length) * 28 + 4}px` }}>{row.bars.filter(b => isDay(b.start)).concat(row.bars.filter(b => !isDay(b.start))).map((bar, lane) => {
          const tone = bar.tone ?? 'accent'
          if (!isDay(bar.start)) {
            const text = `${bar.label}: ${k.dateUnknown}`, at = { insetBlockStart: `${4 + lane * 28}px` }
            return bar.onOpen ? <button key={bar.id} type="button" className="time-lane-chip" data-tone="unknown" style={at} onClick={bar.onOpen}>{text}</button>
              : <span key={bar.id} className="time-lane-chip" data-tone="unknown" style={at}>{text}</span>
          }
          const end = bar.point ? bar.start : isDay(bar.end) ? bar.end : to
          const outside = ms(end) < start || ms(bar.start) > ms(to)
          const left = at(bar.start), width = bar.point ? 0 : Math.max(0.8, at(end) - left + 100 / (span / 86400000))
          const when = bar.point ? formatDay(bar.start) : `${formatDay(bar.start)} – ${isDay(bar.end) ? formatDay(bar.end) : k.openEnded}`
          const name = `${bar.label}, ${when}${outside ? ` (${k.outsideRange})` : ''}`
          const style = outside ? { insetInlineStart: ms(bar.start) > ms(to) ? 'auto' : 0, insetInlineEnd: ms(bar.start) > ms(to) ? 0 : 'auto', insetBlockStart: `${4 + lane * 28}px` }
            : { insetInlineStart: `${left}%`, insetBlockStart: `${4 + lane * 28}px`, inlineSize: bar.point ? undefined : `${Math.min(100 - left, width)}%` }
          const content = <><span className="time-lane-bar-text" aria-hidden="true">{outside ? `${bar.label} · ${k.outsideRange}` : bar.label}</span><span className="sr-only">{name}</span></>
          const cls = ['time-lane-bar', bar.point && 'time-lane-point', !bar.point && !isDay(bar.end) && 'time-lane-open', outside && 'time-lane-outside'].filter(Boolean).join(' ')
          return bar.onOpen ? <button key={bar.id} type="button" className={cls} data-tone={tone} style={style} title={name} onClick={bar.onOpen}>{content}</button>
            : <span key={bar.id} className={cls} data-tone={tone} style={style} title={name}>{content}</span>
        })}</div>
      </div>)}
    </div>
    <p className="time-lane-note">{fillText(k.laneNote, { count: rows.length })}</p>
  </section>
}
