import { useId, type ReactNode } from 'react'
import { Badge } from '../ui/badge'
import { fillText, useManageCopy } from './manage-copy'
import './manage.css'

/**
 * DESIGN-D6-20261206 (Asistan.dc.html): the assistant panel and the suggestion card. The assistant only prepares; opening a
 * record, approving and sending stay a person's act, and nothing here approves or signs. A confidence the server did not
 * give is not drawn (undefined) or is shown as not calculated (null) — never invented.
 */
export function AssistantPanel({ title, scope, children, note = true, ...props }: {
  title?: ReactNode; scope?: ReactNode; children: ReactNode; note?: boolean; 'data-testid'?: string
}) {
  const c = useManageCopy(), id = useId()
  return <section className="assistant-panel" aria-labelledby={id} data-testid={props['data-testid']}>
    <header className="assistant-panel__head">
      <span className="assistant-panel__mark" aria-hidden="true">✦</span>
      <div><h2 id={id} className="assistant-panel__title">{title ?? c.assistantAsk}</h2>
        <p className="assistant-panel__scope">{scope ?? c.assistantScope}</p></div>
    </header>
    <div className="assistant-panel__body">{children}</div>
    {note && <AssistantDecisionNote/>}
  </section>
}

export function AssistantDecisionNote() {
  const c = useManageCopy()
  return <p className="assistant-note" role="note">{c.humanDecides}</p>
}

export type SuggestionSource = Readonly<{ key: string; label: ReactNode; onOpen?: () => void }>
export function SuggestionCard({ area, reference, title, why, state, confidence, sources, actions, current, ...props }: {
  area?: ReactNode; reference?: ReactNode; title: ReactNode; why?: ReactNode; state?: ReactNode; confidence?: number | null
  sources?: readonly SuggestionSource[]; actions?: ReactNode; current?: boolean; 'data-testid'?: string; 'data-suggestion'?: string
}) {
  const c = useManageCopy()
  return <article className="suggestion-card" aria-current={current ? 'true' : undefined} data-testid={props['data-testid']} data-suggestion={props['data-suggestion']}>
    <p className="suggestion-card__meta"><span className="suggestion-card__mark" aria-hidden="true">✦</span>
      {area && <span>{area}</span>}{reference && <span className="suggestion-card__ref">{reference}</span>}
      {confidence !== undefined && (confidence === null
        ? <Badge tone="unknown" data-confidence="unknown">{c.confidenceUnknown}</Badge>
        : <Badge tone="neutral" data-confidence={String(confidence)}>{fillText(c.confidenceValue, { value: Math.round(confidence * 100) })}</Badge>)}</p>
    <h3 className="suggestion-card__title">{title}</h3>
    {why && <div className="suggestion-card__why">{why}</div>}
    {state && <div className="suggestion-card__state">{state}</div>}
    {sources && <div className="suggestion-card__sources"><span>{c.sources}:</span> {sources.length === 0 ? <span>{c.noSources}</span>
      : <ol>{sources.map((s, i) => <li key={s.key}><span aria-hidden="true">{i + 1}</span> {s.onOpen ? <button type="button" className="suggestion-card__source" onClick={s.onOpen}>{s.label}</button> : s.label}</li>)}</ol>}</div>}
    {actions && <div className="suggestion-card__actions">{actions}</div>}
  </article>
}
