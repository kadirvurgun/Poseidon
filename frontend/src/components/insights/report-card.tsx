import type { ReactNode } from 'react'
import './insights.css'

/**
 * DESIGN-D5-20261206 (Raporlar.dc.html): report library as a card grid and the run panel above a result. A card shows
 * only what the server returned (name, owner, source, status); there is no invented "last run" or usage figure.
 */
export function ReportCardGrid({ label, children, ...props }: { label: string; children: ReactNode; 'data-testid'?: string }) {
  return <section className="report-grid" aria-label={label} data-testid={props['data-testid']}><ul className="report-grid-list">{children}</ul></section>
}

export function ReportCard({ code, title, meta, status, actions, state, ...props }: {
  code?: ReactNode; title: ReactNode; meta?: ReactNode; status?: ReactNode; actions?: ReactNode; state?: string; 'data-report'?: string
}) {
  return <li className="report-card" data-state={state} data-report={props['data-report']}>
    <div className="report-card-head">{code && <span className="report-card-code">{code}</span>}{status && <span className="report-card-status">{status}</span>}</div>
    <h3 className="report-card-title">{title}</h3>
    {meta && <div className="report-card-meta">{meta}</div>}
    {actions && <div className="report-card-actions">{actions}</div>}
  </li>
}

/** The parameters of one run (vessel, period ...) in one card; the result follows below it. */
export function RunPanel({ title, children, ...props }: { title: ReactNode; children: ReactNode; 'data-testid'?: string }) {
  return <section className="run-panel" data-testid={props['data-testid']}><h3 className="run-panel-title">{title}</h3>{children}</section>
}
