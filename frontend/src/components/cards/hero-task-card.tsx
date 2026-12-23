import type { ReactNode } from 'react'
import { Badge, type BadgeTone } from '../ui/badge'
import './cards.css'

// DESIGN-WAVE3-20261206 (Bugun.dc.html "Şimdi sizde"): the one record that leads the day, on a dark card. It shows only what the
// server returned for that record; the actions are the record's own existing commands or links (the card adds no decision).
export type HeroStep = { id: string; label: ReactNode; state: 'done' | 'current' | 'todo' }
type Props = {
  eyebrow: ReactNode
  title: ReactNode
  reference?: ReactNode
  status?: { label: ReactNode; tone: BadgeTone }
  dueLabel?: ReactNode
  due?: ReactNode
  note?: ReactNode
  steps?: readonly HeroStep[]
  stepsLabel?: string
  actions?: ReactNode
  'aria-label': string
  'data-testid'?: string
}

export function HeroTaskCard({ eyebrow, title, reference, status, dueLabel, due, note, steps, stepsLabel, actions, ...rest }: Props) {
  return <section className="hero-task-card" {...rest}>
    <div className="hero-task-head">
      <span className="hero-task-eyebrow">{eyebrow}</span>
      {status && <Badge tone={status.tone}>{status.label}</Badge>}
      {reference && <span className="hero-task-reference" dir="auto">{reference}</span>}
    </div>
    <div className="hero-task-body">
      <h2 className="hero-task-title" dir="auto">{title}</h2>
      {(due || note) && <div className="hero-task-due">{dueLabel && <span className="hero-task-due-label">{dueLabel}</span>}{due && <span className="hero-task-due-value">{due}</span>}{note && <span className="hero-task-note">{note}</span>}</div>}
    </div>
    {steps && steps.length > 0 && <div className="hero-task-steps">
      <div className="hero-task-bars" aria-hidden="true" style={{ gridTemplateColumns: `repeat(${steps.length}, minmax(0, 1fr))` }}>{steps.map(s => <span key={s.id} data-state={s.state}/>)}</div>
      <ol aria-label={stepsLabel} style={{ gridTemplateColumns: `repeat(${steps.length}, minmax(0, 1fr))` }}>{steps.map(s =>
        <li key={s.id} data-state={s.state} aria-current={s.state === 'current' ? 'step' : undefined}>{s.label}</li>)}</ol>
    </div>}
    {actions && <div className="hero-task-actions">{actions}</div>}
  </section>
}
