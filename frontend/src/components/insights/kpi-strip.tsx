import type { ReactNode } from 'react'
import { useInsightsCopy } from './insights-copy'
import './insights.css'

/**
 * DESIGN-D5-20261206 (Panolar.dc.html "şerit KPI satırı"): one card divided into figure cells. The four answers stay apart:
 * a figure (also 0), "unknown" (a source exists but could not be read), "no data" (the module holds no record) and
 * "withheld" (the reader may not see it). There is deliberately no success tone: a figure never says "fine".
 */
export type KpiState = 'value' | 'unknown' | 'no-data' | 'withheld'
export type KpiTone = 'neutral' | 'info' | 'warning' | 'danger'
export type KpiItem = Readonly<{
  id: string; label: string; state: KpiState; value?: ReactNode; note?: ReactNode; tone?: KpiTone
  /** Opens the source list of the figure; the cell becomes a button named after its label and value. */
  onOpen?: () => void; current?: boolean
  /** A word or date rather than a count: smaller type so it does not break mid-word. */
  compact?: boolean
}>

export function KpiStrip({ label, items, className, ...props }: { label: string; items: readonly KpiItem[]; className?: string; 'data-testid'?: string }) {
  const k = useInsightsCopy()
  if (!items.length) return null
  const toneWord = (tone: KpiTone | undefined) => tone === 'warning' ? k.toneWarning : tone === 'danger' ? k.toneDanger : ''
  return <section className={['kpi-strip', className].filter(Boolean).join(' ')} aria-label={label} data-testid={props['data-testid']}>
    <ul className="kpi-strip-list">{items.map(item => {
      const shown = item.state === 'value' ? item.value : item.state === 'no-data' ? k.noData : item.state === 'withheld' ? k.withheld : k.unknown
      const tone = item.state === 'value' ? item.tone ?? 'neutral' : item.state === 'unknown' ? 'unknown' : 'neutral'
      const body = <>
        <span className="kpi-strip-label">{tone !== 'neutral' && tone !== 'unknown' && <span className="kpi-strip-dot" aria-hidden="true"/>}{item.label}</span>
        <span className="kpi-strip-value">{shown}</span>
        {toneWord(item.state === 'value' ? item.tone : undefined) && <span className="sr-only">{toneWord(item.tone)}</span>}
        {item.note && <span className="kpi-strip-note">{item.note}</span>}
      </>
      return <li key={item.id} className="kpi-strip-cell" data-kpi={item.id} data-state={item.state} data-tone={tone} data-current={item.current || undefined} data-compact={item.compact || undefined}>
        {item.onOpen ? <button type="button" className="kpi-strip-open" aria-pressed={item.current ?? undefined} onClick={item.onOpen}>{body}</button> : body}
      </li>
    })}</ul>
  </section>
}
