import { useState, type ReactNode } from 'react'
import { SegmentedControl } from '../patterns/SegmentedControl'
import { fillText, useInsightsCopy } from './insights-copy'
import './insights.css'

/**
 * DESIGN-D5-20261206 (KararKapisi.dc.html): check items on the left, the human decision panel on the right. The system's
 * own reading is only advice; the panel always says that the decision is a person's recorded act. An UNKNOWN item counts
 * as "review needed", never as passed.
 */
export type GateKind = 'block' | 'review' | 'ok'
export type GateItem = Readonly<{ id: string; kind: GateKind; content: ReactNode; attrs?: Readonly<Record<`data-${string}`, string>> }>
type Filter = 'all' | GateKind

export function DecisionGate({ main, aside, asideLabel, ...props }: { main: ReactNode; aside: ReactNode; asideLabel: string; 'data-testid'?: string }) {
  return <div className="decision-gate" data-testid={props['data-testid']}>
    <div className="decision-gate-main">{main}</div>
    <aside className="decision-gate-aside" aria-label={asideLabel}>{aside}</aside>
  </div>
}

export function GateList({ label, items, className, empty }: { label: string; items: readonly GateItem[]; className?: string; empty?: ReactNode }) {
  const k = useInsightsCopy(), [filter, setFilter] = useState<Filter>('all')
  const count = (kind: GateKind) => items.filter(i => i.kind === kind).length
  const shown = filter === 'all' ? items : items.filter(i => i.kind === filter)
  return <div className="gate-list">
    <SegmentedControl label={fillText(k.gateFilter, { name: label })} value={filter} onChange={setFilter} options={[
      { value: 'all', label: `${k.filterAll} · ${items.length}` }, { value: 'block', label: `${k.filterBlocking} · ${count('block')}` },
      { value: 'review', label: `${k.filterReview} · ${count('review')}` }, { value: 'ok', label: `${k.filterOk} · ${count('ok')}` }]}/>
    {!items.length ? empty : !shown.length ? <p role="status" className="gate-list-empty">{k.gateEmpty}</p>
      : <ul className={['gate-list-items', className].filter(Boolean).join(' ')} aria-label={label}>{shown.map(i => <li key={i.id} className="gate-item" data-kind={i.kind} {...i.attrs}>
          <span className="gate-item-mark" aria-hidden="true">{i.kind === 'block' ? '!' : i.kind === 'review' ? '◷' : '✓'}</span>
          <div className="gate-item-body">{i.content}</div></li>)}</ul>}
  </div>
}

/** The fixed reminder at the head of every decision panel. */
export function HumanDecisionNote({ children }: { children?: ReactNode }) {
  const k = useInsightsCopy()
  return <p className="human-decision-note" role="note">{children ?? k.humanDecision}</p>
}
