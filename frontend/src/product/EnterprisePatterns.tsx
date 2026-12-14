import type { ComponentProps, ReactNode } from 'react'
import { ChevronLeft, ChevronRight } from 'lucide-react'
import { Button } from '../components/ui/button'
import './enterprise-patterns.css'

// DESIGN-01 (14.12.2026): the page header is the title, one short description line and the page actions on the right.
// `eyebrow` is kept for API compatibility but no longer rendered (the location row of the top bar already names the area).
export function EnterprisePageHeader({ title, description, actions, actionsLabel }: { title: ReactNode; eyebrow?: ReactNode; description?: ReactNode; actions?: ReactNode; actionsLabel?: string }) {
  return <div className="enterprise-page-heading enterprise-page-header"><div className="enterprise-heading-copy"><h1>{title}</h1>{description && <p>{description}</p>}</div>{actions && <div className="enterprise-heading-actions" role={actionsLabel ? 'group' : undefined} aria-label={actionsLabel}>{actions}</div>}</div>
}

export function EnterpriseSectionHeader({ title, description, actions, headingId }: { title: ReactNode; description?: ReactNode; actions?: ReactNode; headingId?: string }) {
  return <div className="enterprise-section-header"><div className="enterprise-heading-copy"><h2 id={headingId}>{title}</h2>{description && <p>{description}</p>}</div>{actions && <div className="enterprise-heading-actions">{actions}</div>}</div>
}

export function EnterpriseActions({ children, align = 'end', layout = 'wrap', ...props }: ComponentProps<'div'> & { align?: 'start' | 'end' | 'between'; layout?: 'wrap' | 'form' }) {
  return <div {...props} data-layout={layout} role={props['aria-label'] ? 'group' : props.role} className={`enterprise-actions enterprise-actions-${align}${props.className ? ` ${props.className}` : ''}`}>{children}</div>
}

export function EnterpriseToolbar({ children, ...props }: ComponentProps<'div'>) {
  return <div {...props} className={`enterprise-toolbar${props.className ? ` ${props.className}` : ''}`}>{children}</div>
}

export function EnterpriseFormGrid({ children, ...props }: ComponentProps<'fieldset'>) {
  return <fieldset {...props} className={`enterprise-form-grid${props.className ? ` ${props.className}` : ''}`}>{children}</fieldset>
}

export function EnterpriseField({ label, htmlFor, children, ...props }: ComponentProps<'div'> & { label: ReactNode; htmlFor: string }) {
  return <div {...props} className={`enterprise-form-field${props.className ? ` ${props.className}` : ''}`}><label htmlFor={htmlFor}>{label}</label>{children}</div>
}

export function EnterprisePagination({ previous, next, onPrevious, onNext, previousDisabled, nextDisabled, children, label }: {
  previous: string; next: string; onPrevious: () => void; onNext: () => void; previousDisabled: boolean; nextDisabled: boolean; children?: ReactNode; label: string
}) {
  return <nav className="enterprise-pagination" aria-label={label}>{children && <span className="enterprise-pagination-summary">{children}</span>}<div><Button variant="ghost" size="icon-sm" aria-label={previous} title={previous} disabled={previousDisabled} onClick={onPrevious}><ChevronLeft aria-hidden="true" data-inline-navigation-icon=""/></Button><Button variant="ghost" size="icon-sm" aria-label={next} title={next} disabled={nextDisabled} onClick={onNext}><ChevronRight aria-hidden="true" data-inline-navigation-icon=""/></Button></div></nav>
}
