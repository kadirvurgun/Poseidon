import { useId, useState, type ReactNode } from 'react'
import { SegmentedControl } from '../patterns/SegmentedControl'
import { useInsightsCopy } from './insights-copy'
import './insights.css'

/**
 * DESIGN-D5-20261206 (Analiz.dc.html / Panolar.dc.html chart cards). A chart is never the only form of its data: the card
 * offers the same rows as a table ("Grafik | Tablo"). Colour comes from the chart-theme tokens (`--chart-*`) only.
 */
export function ChartCard({ title, note, chart, table, actions, className, defaultView = 'chart', ...props }: {
  title: ReactNode; note?: ReactNode; chart: ReactNode; table: ReactNode; actions?: ReactNode; className?: string; defaultView?: 'chart' | 'table'
  'data-testid'?: string
}) {
  const k = useInsightsCopy(), id = useId(), [view, setView] = useState<'chart' | 'table'>(defaultView)
  return <section className={['chart-card', className].filter(Boolean).join(' ')} aria-labelledby={`${id}-title`} data-testid={props['data-testid']} data-view={view}>
    <header className="chart-card-head">
      <div className="chart-card-titles"><h2 id={`${id}-title`} className="chart-card-title">{title}</h2>{note && <p className="chart-card-note">{note}</p>}</div>
      <div className="chart-card-actions">{actions}
        <SegmentedControl label={k.view} value={view} onChange={setView} options={[{ value: 'chart', label: k.viewChart }, { value: 'table', label: k.viewTable }]}/></div>
    </header>
    <div className="chart-card-body">{view === 'chart' ? chart : table}</div>
  </section>
}

/** One bar of a single-series bar list. `value` null = no bar: the text says unknown / no data, never an empty (zero) bar. */
export type BarItem = Readonly<{ id: string; label: ReactNode; name: string; value: number | null; text: string; state?: 'value' | 'unknown' | 'no-data'; note?: string }>

/**
 * Horizontal bars of one measure (single hue, so no legend: the card title names the measure). Every bar carries its value
 * as text (direct label); hovering or focusing a row shows the same value in a tooltip. Order is the caller's order.
 */
export function BarList({ label, items }: { label: string; items: readonly BarItem[] }) {
  const max = Math.max(1, ...items.map(i => i.value ?? 0))
  return <ul className="bar-list" aria-label={label}>{items.map(item => {
    const state = item.value === null ? item.state === 'no-data' ? 'no-data' : 'unknown' : 'value'
    return <li key={item.id} className="bar-list-row" data-state={state}>
      <span className="bar-list-label">{item.label}</span>
      <span className="bar-list-track" aria-hidden="true">{item.value !== null && item.value > 0 && <span className="bar-list-bar" style={{ inlineSize: `${item.value / max * 100}%` }}/>}</span>
      <span className="bar-list-value">{item.text}</span>
      <span className="bar-list-tip" aria-hidden="true">{item.name}: {item.text}{item.note ? ` · ${item.note}` : ''}</span>
    </li>
  })}</ul>
}
