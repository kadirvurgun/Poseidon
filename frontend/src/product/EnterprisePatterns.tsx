import { useId, type ComponentProps, type ReactNode } from 'react'
import { ChevronLeft, ChevronRight, Info, RefreshCw, Search } from 'lucide-react'
import { Button } from '../components/ui/button'
import { Popover } from '../components/patterns/Popover'
import { usePatternText } from '../components/patterns/text'
import './enterprise-patterns.css'

// DESIGN-01 (14.12.2026): the page header is the title, one short description line and the page actions on the right.
// `eyebrow` is kept for API compatibility but no longer rendered (the location row of the top bar already names the area).
// DESIGN-02 (PO 14.12.2026, "başlık alanı en fazla 3 satır"): one title row: the title, then the actions on the same row.
// There is no eyebrow and no description paragraph: a description stays available to assistive technology (it describes
// the heading) and behind the (i) "About this page" button next to the title.
export function EnterprisePageHeader({ title, description, actions, actionsLabel }: { title: ReactNode; eyebrow?: ReactNode; description?: ReactNode; actions?: ReactNode; actionsLabel?: string }) {
  const id = useId(), t = usePatternText()
  return <div className="enterprise-page-heading enterprise-page-header"><div className="enterprise-heading-copy"><h1 aria-describedby={description ? id : undefined}>{title}</h1>
    {description && <><span id={id} className="sr-only">{description}</span><Popover className="page-header-help" align="start" floating label={t('pageInfo')} trigger={<Info aria-hidden="true"/>}><p>{description}</p></Popover></>}</div>
    {actions && <div className="enterprise-heading-actions" role={actionsLabel ? 'group' : undefined} aria-label={actionsLabel}>{actions}</div>}</div>
}

/** Refresh, in one form on every page: an icon and the word; on a phone the icon alone, its name kept for readers and as a tooltip. */
export function RefreshButton({ label, variant = 'outline', ...props }: Omit<ComponentProps<typeof Button>, 'children'> & { label: string }) {
  return <Button type="button" title={label} {...props} variant={variant} className={`refresh-button${props.className ? ` ${props.className}` : ''}`}><RefreshCw aria-hidden="true"/><span className="refresh-button__text">{label}</span></Button>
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

/** DESIGN-02 (List.dc.html): the list search: an icon, the label as placeholder; the label stays the accessible name. */
export function EnterpriseSearchField({ label, id, ...input }: Omit<ComponentProps<'input'>, 'placeholder'> & { label: string; id: string }) {
  return <label className="enterprise-search-field" htmlFor={id}><Search aria-hidden="true"/><span className="sr-only">{label}</span><input type="search" {...input} id={id} placeholder={label}/></label>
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
