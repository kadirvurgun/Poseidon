import { useId, type ReactNode } from 'react'
import { useManageCopy } from './manage-copy'
import './manage.css'

/**
 * DESIGN-D6-20261206 (IsAkisi.dc.html): a read-only flow diagram. Steps are boxes in their declared order, each with the
 * ways out of it written as words ("→ target · outcome"). Nothing can be dragged or edited here; changes go through the
 * definition form and its own approval.
 */
export type FlowNode = Readonly<{ id: string; title: ReactNode; kind?: ReactNode; meta?: ReactNode; tone?: 'start' | 'end' | 'approval' | 'step' }>
export type FlowEdge = Readonly<{ from: string; to: string; label: ReactNode }>
export function FlowDiagram({ label, nodes, edges, ...props }: { label: string; nodes: readonly FlowNode[]; edges: readonly FlowEdge[]; 'data-testid'?: string }) {
  const c = useManageCopy(), captionId = useId()
  const title = (id: string) => nodes.find(n => n.id === id)?.title ?? c.flowUnknownStep
  return <figure className="flow-diagram" aria-labelledby={captionId} data-testid={props['data-testid']}>
    <figcaption id={captionId} className="flow-diagram__caption">{label} <span className="flow-diagram__readonly">· {c.flowReadOnly}</span></figcaption>
    {nodes.length === 0 ? <p className="flow-diagram__empty">{c.flowEmpty}</p> :
      <ol className="flow-diagram__nodes">{nodes.map((n, i) => { const out = edges.filter(e => e.from === n.id)
        return <li key={n.id} className="flow-node" data-tone={n.tone ?? 'step'} data-flow-node={n.id}>
          <span className="flow-node__index">{fillStep(c.flowStep, i + 1)}</span>
          <strong className="flow-node__title">{n.title}</strong>
          {n.kind && <span className="flow-node__kind">{n.kind}</span>}
          {n.meta && <span className="flow-node__meta">{n.meta}</span>}
          {out.length > 0 ? <ul className="flow-node__ways" aria-label={c.flowWaysOut}>{out.map((e, j) => <li key={j}><span aria-hidden="true">→ </span>{title(e.to)} <small>· {e.label}</small></li>)}</ul>
            : <span className="flow-node__meta">{c.flowNoWayOut}</span>}
        </li> })}</ol>}
  </figure>
}
const fillStep = (template: string, n: number) => template.replace('{{n}}', String(n))
