import { useId, useState, type ComponentProps, type CSSProperties, type ReactNode } from 'react'
import { ChevronLeft, ChevronRight, Info, RefreshCw, Search } from 'lucide-react'
import { Button } from '../components/ui/button'
import { Popover } from '../components/patterns/Popover'
import { usePatternText } from '../components/patterns/text'
import type { FieldSize } from '../components/patterns/RecordFacts'
import type { FieldNote, SectionNote } from './fact-notes'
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

/** `columns` (DESIGN-06): the shared form layout, one to three columns by width. It needs a `form-sheet` around it. */
export function EnterpriseFormGrid({ children, columns, ...props }: ComponentProps<'fieldset'> & { columns?: boolean }) {
  return <fieldset {...props} className={`enterprise-form-grid${columns ? ' form-grid' : ''}${props.className ? ` ${props.className}` : ''}`}>{children}</fieldset>
}

/** `size`: short for a date, number or code, full for a note (form layout of DESIGN-06). `rowStart`: the field begins a row (first of a start / end pair). `required` adds the shared "(required)" word. */
export function EnterpriseField({ label, htmlFor, children, size, required, rowStart, ...props }: ComponentProps<'div'> & { label: ReactNode; htmlFor: string; size?: FieldSize; required?: boolean; rowStart?: boolean }) {
  const t = usePatternText()
  return <div {...props} data-size={size} data-row-start={rowStart || undefined} className={`enterprise-form-field${props.className ? ` ${props.className}` : ''}`}><label htmlFor={htmlFor}>{label}{required && <span className="form-field__required"> ({t('field.required')})</span>}</label>{children}</div>
}

export type Fact = { state: 'Known' | 'Missing' | 'Unknown'; value: string | null }
export type FactInput = { id: string; value: string; disabled: boolean; 'aria-invalid': boolean; 'aria-describedby': string | undefined; onChange: (event: { target: { value: string } }) => void }
/**
 * A declared fact of a draft: the state (Missing, Unknown, Known) and the value side by side under one label; both keep their own names.
 * A value can be entered at any time: entering one sets the state to Known in view. Choosing Missing or Unknown afterwards sends no value, as before,
 * but the value is kept under the field and comes back with Known. An untouched field stays as it is. `children` draws the control from the given props.
 * `show` words a kept code, reference or instant. `note` comes from sectionNotes (help shared by a section). `noKnown`: the value comes from another record and cannot be entered here.
 */
export function EnterpriseFactField<F extends Fact>({ label, stateLabel, id, fact, words, onFact, disabled = false, noKnown = false, invalid = false, hint, error, note, show, children, size = 'medium', rowStart }: {
  label: ReactNode; stateLabel: ReactNode; id: string; fact: F; words: (state: Fact['state']) => string; onFact: (fact: Fact) => void; disabled?: boolean; noKnown?: boolean; invalid?: boolean
  hint?: ReactNode; error?: ReactNode; note?: FieldNote; show?: (value: string) => ReactNode; children: (input: FactInput, set: (value: string) => void) => ReactNode; size?: FieldSize; rowStart?: boolean }) {
  const t = usePatternText(), [kept, setKept] = useState<{ fact: Fact; value: string } | null>(null), held = kept && kept.fact === (fact as Fact) ? kept.value : null
  const set = (value: string) => { if (!disabled && !noKnown) onFact({ state: 'Known', value }) }
  const choose = (state: string) => {
    if (disabled) return
    if (state === 'Known') { if (!noKnown) onFact({ state, value: fact.value ?? held ?? '' }) }
    else if (state === 'Missing' || state === 'Unknown') { const next: Fact = { state, value: null }, value = fact.value || held; setKept(value ? { fact: next, value } : null); onFact(next) }
  }
  const input: FactInput = { id, value: fact.value ?? '', disabled: disabled || noKnown, 'aria-invalid': invalid, onChange: event => set(event.target.value),
    'aria-describedby': [note?.describedBy, hint && `${id}-help`, held && `${id}-kept`, invalid && `${id}-error`].filter(Boolean).join(' ') || undefined }
  return <div className="fact-field" data-size={size === 'full' ? 'full' : undefined} data-row-start={rowStart || undefined} data-note-mark={note?.mark} style={note?.mark ? { '--note-mark': `"${note.mark}"` } as CSSProperties : undefined}>
    <EnterpriseField className="fact-field__state" htmlFor={`${id}-state`} label={stateLabel}><select id={`${id}-state`} value={fact.state} disabled={disabled} onChange={event => choose(event.target.value)}>
      <option value="Missing">{words('Missing')}</option><option value="Unknown">{words('Unknown')}</option><option value="Known" disabled={noKnown}>{words('Known')}</option></select></EnterpriseField>
    <EnterpriseField className="fact-field__value" htmlFor={id} label={label}><div className="fact-field__control">{children(input, set)}</div>
      {hint && <p id={`${id}-help`} className="fact-field__hint">{hint}</p>}
      {held && <p id={`${id}-kept`} role="status" className="fact-field__kept">{t('valueKept', { state: words('Known') })} <bdi>{show ? show(held) : held}</bdi></p>}
      {invalid && error && <p id={`${id}-error`} className="field-error">{error}</p>}</EnterpriseField>
  </div>
}
/** The help that the fields of a section share, once under its title (sectionNotes). */
export const EnterpriseSectionNotes = ({ notes }: { notes: readonly SectionNote[] }) => notes.map(note => <p key={note.id} id={note.id} className="form-section__note">{note.mark && <span aria-hidden="true">{note.mark} </span>}{note.text}</p>)

export function EnterprisePagination({ previous, next, onPrevious, onNext, previousDisabled, nextDisabled, children, label }: {
  previous: string; next: string; onPrevious: () => void; onNext: () => void; previousDisabled: boolean; nextDisabled: boolean; children?: ReactNode; label: string
}) {
  return <nav className="enterprise-pagination" aria-label={label}>{children && <span className="enterprise-pagination-summary">{children}</span>}<div><Button variant="ghost" size="icon-sm" aria-label={previous} title={previous} disabled={previousDisabled} onClick={onPrevious}><ChevronLeft aria-hidden="true" data-inline-navigation-icon=""/></Button><Button variant="ghost" size="icon-sm" aria-label={next} title={next} disabled={nextDisabled} onClick={onNext}><ChevronRight aria-hidden="true" data-inline-navigation-icon=""/></Button></div></nav>
}
