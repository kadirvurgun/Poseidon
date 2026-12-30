import { useId, useRef, useState, type KeyboardEvent, type ReactNode } from 'react'
import { useAppLanguage } from '../../i18n'
import { Badge, type BadgeTone } from '../ui/badge'
import { StateMessage } from '../ui/state-message'
import { cardsCopy } from './cards-copy'
import './cards.css'
import { AboutNote } from '../patterns/AboutNote'

// DESIGN-WAVE3-20261206 (Bugun.dc.html "Sırada"): the records that follow, grouped into tabs. Each row carries a short
// record-kind tile (with its full name for assistive technology), a title, a line of context and a status chip.
// An empty tab says so without claiming that there is no work: the list shows only what the server returned.
export type QueueItem = { id: string; kind: string; kindLabel: string; title: ReactNode; meta?: ReactNode; status?: { label: ReactNode; tone: BadgeTone }
  href?: string; onOpen?: () => void }
export type QueueTab = { id: string; label: ReactNode; items: readonly QueueItem[] }
type Props = { title: ReactNode; tabs: readonly QueueTab[]; emptyNote?: ReactNode; headingLevel?: 2 | 3; 'data-testid'?: string; tabsLabel?: string }

export function TaskQueue({ title, tabs, emptyNote, headingLevel = 2, tabsLabel, ...rest }: Props) {
  const [language] = useAppLanguage(), c = cardsCopy[language], id = useId(), Heading = headingLevel === 2 ? 'h2' : 'h3'
  const [chosen, setChosen] = useState((tabs.find(t => t.items.length > 0) ?? tabs[0])?.id), list = useRef<HTMLDivElement>(null)
  const active = tabs.find(t => t.id === chosen) ?? tabs[0], many = tabs.length > 1
  const tabId = (tab: string) => `${id}-tab-${tab}`
  const onKey = (event: KeyboardEvent<HTMLDivElement>) => {
    if (!['ArrowLeft', 'ArrowRight', 'Home', 'End'].includes(event.key)) return
    event.preventDefault()
    const index = tabs.findIndex(t => t.id === active?.id), rtl = getComputedStyle(event.currentTarget).direction === 'rtl'
    const step = event.key === 'ArrowRight' ? (rtl ? -1 : 1) : event.key === 'ArrowLeft' ? (rtl ? 1 : -1) : 0
    const next = event.key === 'Home' ? 0 : event.key === 'End' ? tabs.length - 1 : (index + step + tabs.length) % tabs.length
    setChosen(tabs[next].id)
    list.current?.querySelector<HTMLButtonElement>(`#${CSS.escape(tabId(tabs[next].id))}`)?.focus()
  }
  const items = active?.items ?? []
  const body = items.length === 0
    ? <StateMessage kind="empty" title={c.queueEmpty}>{emptyNote ?? <AboutNote><p>{c.queueEmptyNote}</p></AboutNote>}</StateMessage>
    : <ul className="task-queue-list">{items.map(item => {
      const content = <>
        <span className="task-queue-kind" title={item.kindLabel}><span aria-hidden="true">{item.kind}</span><span className="sr-only">{item.kindLabel}</span></span>{" "}
        <span className="task-queue-text"><span className="task-queue-title" dir="auto">{item.title}</span>{item.meta && <span className="task-queue-meta" dir="auto">{item.meta}</span>}</span>
        {item.status && <Badge tone={item.status.tone}>{item.status.label}</Badge>}</>
      return <li key={item.id}>{item.href
        ? <a className="task-queue-row" href={item.href} onClick={item.onOpen ? event => { event.preventDefault(); item.onOpen!() } : undefined}>{content}</a>
        : item.onOpen ? <button type="button" className="task-queue-row" onClick={item.onOpen}>{content}</button>
          : <div className="task-queue-row">{content}</div>}</li>
    })}</ul>
  return <section className="task-queue" aria-labelledby={`${id}-title`} {...rest}>
    <div className="task-queue-head">
      <Heading id={`${id}-title`}>{title}</Heading>
      {many && <div ref={list} role="tablist" aria-label={tabsLabel ?? c.tabs} className="task-queue-tabs" onKeyDown={onKey}>{tabs.map(tab =>
        <button key={tab.id} id={tabId(tab.id)} type="button" role="tab" aria-selected={tab.id === active?.id} aria-controls={`${id}-panel`} tabIndex={tab.id === active?.id ? 0 : -1}
          onClick={() => setChosen(tab.id)}>{tab.label}<span className="task-queue-tab-count">{tab.items.length}</span></button>)}</div>}
    </div>
    {many ? <div role="tabpanel" id={`${id}-panel`} aria-labelledby={active ? tabId(active.id) : undefined}>{body}</div> : body}
  </section>
}

/** Short tile text for a record kind: the first letters of its words, never a code. */
export function kindTile(label: string): string {
  const words = label.split(/\s+/).filter(Boolean)
  const letters = words.length >= 3 ? words.slice(0, 3).map(w => Array.from(w)[0]) : Array.from(words.join('')).slice(0, 3)
  return letters.join('').toLocaleUpperCase()
}
