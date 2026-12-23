import { useId, useRef, type KeyboardEvent, type ReactNode } from 'react'
import { useAppLanguage } from '../../i18n'
import { cn } from '../../lib/utils'
import type { BadgeTone } from '../ui/badge'
import { cardsCopy } from './cards-copy'
import './cards.css'

// DESIGN-WAVE3-20261206 (GemiKarti.dc.html, PersonelKarti.dc.html): one card for a vessel or a person — a header strip
// (monogram, name, identity line, badges, key figures), tabs and a right information column. A figure the server did not
// give is shown as "Unknown" with the dashed unknown look; it is never written as zero or as a good state.
export type EntityFact = { id: string; label: ReactNode; value: ReactNode | null; note?: ReactNode; tone?: BadgeTone }
export type EntityTab = { id: string; label: ReactNode; count?: number | null; href?: string }
/**
 * tablist: in-page tabs over one panel (ARIA tabs, arrow keys).
 * route:   each tab opens another address of the same card (links with href, aria-current="page").
 * sections: every section stays on the page; the tabs jump to them (links).
 */
export type EntityTabMode = 'tablist' | 'route' | 'sections'

type Props = {
  monogram: string
  title: ReactNode
  headingLevel?: 2 | 3
  eyebrow?: ReactNode
  meta?: ReactNode
  badges?: ReactNode
  facts?: readonly EntityFact[]
  factsLabel?: string
  tabs?: readonly EntityTab[]
  tabMode?: EntityTabMode
  activeTab?: string
  onTabChange?: (id: string) => void
  tabsLabel?: string
  actions?: ReactNode
  aside?: ReactNode
  asideLabel?: string
  children?: ReactNode
  className?: string
  'aria-label'?: string
  'data-testid'?: string
}

export function EntityCard({ monogram, title, headingLevel = 2, eyebrow, meta, badges, facts, factsLabel, tabs, tabMode = 'tablist', activeTab, onTabChange,
  tabsLabel, actions, aside, asideLabel, children, className, ...rest }: Props) {
  const [language] = useAppLanguage(), c = cardsCopy[language], id = useId(), Heading = headingLevel === 2 ? 'h2' : 'h3'
  const selected = tabs?.some(t => t.id === activeTab) ? activeTab : tabs?.[0]?.id
  const tabList = useRef<HTMLDivElement>(null)
  const tabId = (tab: string) => `${id}-tab-${tab}`, panelId = `${id}-panel`
  const onKey = (event: KeyboardEvent<HTMLDivElement>) => {
    if (!tabs?.length || !['ArrowLeft', 'ArrowRight', 'Home', 'End'].includes(event.key)) return
    event.preventDefault()
    const index = tabs.findIndex(t => t.id === selected), rtl = getComputedStyle(event.currentTarget).direction === 'rtl'
    const step = event.key === 'ArrowRight' ? (rtl ? -1 : 1) : event.key === 'ArrowLeft' ? (rtl ? 1 : -1) : 0
    const next = event.key === 'Home' ? 0 : event.key === 'End' ? tabs.length - 1 : (index + step + tabs.length) % tabs.length
    onTabChange?.(tabs[next].id)
    tabList.current?.querySelector<HTMLButtonElement>(`#${CSS.escape(tabId(tabs[next].id))}`)?.focus()
  }
  const count = (tab: EntityTab) => tab.count === undefined ? null : <span className="entity-card-tab-count">{tab.count === null ? c.unknown : tab.count}</span>
  return <article className={cn('entity-card', className)} {...rest}>
    <header className="entity-card-strip">
      <div className="entity-card-identity">
        <span className="entity-card-monogram" aria-hidden="true">{monogram}</span>
        <div className="entity-card-names">
          {eyebrow && <p className="entity-card-eyebrow">{eyebrow}</p>}
          <Heading className="entity-card-title" dir="auto">{title}</Heading>
          {meta && <p className="entity-card-meta" dir="auto">{meta}</p>}
          {badges && <div className="entity-card-badges">{badges}</div>}
        </div>
      </div>
      {facts && facts.length > 0 && <dl className="entity-card-facts" aria-label={factsLabel}>{facts.map(f =>
        <div key={f.id} className="entity-card-fact" data-tone={f.value === null ? 'unknown' : f.tone}>
          <dt>{f.label}</dt><dd><span className="entity-card-fact-value">{f.value === null ? c.unknown : f.value}</span>{f.note && <span className="entity-card-fact-note">{f.note}</span>}</dd>
        </div>)}</dl>}
      {actions && <div className="entity-card-actions">{actions}</div>}
    </header>
    {tabs && tabs.length > 0 && (tabMode === 'tablist'
      ? <div ref={tabList} className="entity-card-tabs" role="tablist" aria-label={tabsLabel ?? c.tabs} onKeyDown={onKey}>{tabs.map(tab =>
        <button key={tab.id} type="button" role="tab" id={tabId(tab.id)} aria-selected={tab.id === selected} aria-controls={panelId} tabIndex={tab.id === selected ? 0 : -1}
          className="entity-card-tab" onClick={() => onTabChange?.(tab.id)}>{tab.label}{count(tab)}</button>)}</div>
      : <nav className="entity-card-tabs" aria-label={tabsLabel ?? (tabMode === 'sections' ? c.sections : c.tabs)}><ul>{tabs.map(tab => <li key={tab.id}>
        {tabMode === 'route'
          ? <a className="entity-card-tab" href={tab.href ?? `#${tab.id}`} aria-current={tab.id === selected ? 'page' : undefined} onClick={event => {
            if (event.ctrlKey || event.metaKey || event.shiftKey || event.button !== 0) return
            event.preventDefault(); onTabChange?.(tab.id) }}>{tab.label}{count(tab)}</a>
          : <a className="entity-card-tab" href={`#${tab.id}`} onClick={event => {
            const target = document.getElementById(tab.id)
            if (!target) return
            event.preventDefault(); target.scrollIntoView?.({ block: "start" }); if (!target.hasAttribute('tabindex')) target.setAttribute('tabindex', '-1'); target.focus({ preventScroll: true })
          }}>{tab.label}{count(tab)}</a>}</li>)}</ul></nav>)}
    {(children || aside) && <div className={cn('entity-card-body', aside && 'entity-card-body-with-aside')}>
      <div className="entity-card-main" {...(tabs?.length && tabMode === 'tablist' ? { role: 'tabpanel', id: panelId, 'aria-labelledby': selected ? tabId(selected) : undefined } : {})}>{children}</div>
      {aside && <aside className="entity-card-aside" aria-label={asideLabel ?? c.information}>{aside}</aside>}
    </div>}
  </article>
}

/** A label/value list for the right information column. A value the server did not give reads "Unknown". */
export function EntityInfoList({ items, label }: { items: readonly { id: string; label: ReactNode; value: ReactNode | null; badge?: ReactNode }[]; label?: string }) {
  const [language] = useAppLanguage(), c = cardsCopy[language]
  return <dl className="entity-info-list" aria-label={label}>{items.map(item => <div key={item.id} data-state={item.value === null ? 'unknown' : undefined}>
    <dt>{item.label}</dt><dd dir="auto">{item.value === null ? c.unknown : item.value}{item.badge}</dd></div>)}</dl>
}
