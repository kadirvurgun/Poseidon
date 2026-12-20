import type { ReactNode } from 'react'
import { FieldError, patternText, type FieldSize } from '../components/patterns'
import { Button } from '../components/ui/button'
import type { TechnicalIssue } from './technical-records-api'
import { SystemValue } from '../components/CodeLabel'

type Copy = { offline: string; conflict: string; incomplete: string; forbidden: string; stale: string; error: string; reload: string }

// Shared states for the DEV-055/DEV-056/DEV-103 screens: offline, conflict, incomplete, forbidden, stale, error.
export function TechnicalBanner({ issue, t, onReload, missing }: { issue: TechnicalIssue; t: Copy; onReload?: () => void; missing?: string[] }) {
  if (!issue) return null
  const text = { offline: t.offline, conflict: t.conflict, incomplete: t.incomplete, forbidden: t.forbidden, stale: t.stale, error: t.error }[issue]
  return <div className={`technical-banner technical-banner-${issue}`} role={issue === 'offline' ? 'status' : 'alert'} data-issue={issue}>
    <p>{text}</p>
    {missing && missing.length > 0 && <ul>{missing.map(code => <li key={code}><SystemValue value={code}/></li>)}</ul>}
    {onReload && issue !== 'offline' && <Button variant="outline" size="sm" onClick={onReload}>{t.reload}</Button>}
  </div>
}
/** `size`, `rowStart` and `required` belong to the shared form layout (DESIGN-06, `form-sheet`). */
export function TechnicalField({ label, children, hint, error, size, rowStart, required }: { label: string; children: ReactNode; hint?: string; error?: { id: string; message: string | null }; size?: FieldSize; rowStart?: boolean; required?: boolean }) {
  const name = <>{label}{required && <span className="form-field__required"> ({patternText('field.required')})</span>}</>
  // With a message the label stands beside the control, so that the message and the hint never become part of its name.
  if (error) return <div className="form-field" data-size={size} data-row-start={rowStart || undefined}><label htmlFor={error.id.replace(/-error$/, '')}>{name}</label>{children}{hint && <small>{hint}</small>}<FieldError {...error}/></div>
  return <label className="technical-field risk-field" data-size={size} data-row-start={rowStart || undefined}><span>{name}</span>{children}{hint && <small>{hint}</small>}</label>
}
