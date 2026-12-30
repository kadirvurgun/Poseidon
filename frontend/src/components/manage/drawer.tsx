import { createContext, useContext, useEffect, useId, useRef, type ReactNode } from 'react'
import { useAppLanguage } from '../../i18n'
import { presentationText } from '../../i18n/presentation'
import { BackButton } from '../BackLink'
import './manage.css'

/**
 * DESIGN-D6-20261206 (Parametreler.dc.html "düzenleme çekmecesi"), reworked by QA-011 (UAT denetim 29.12.2026: "Detay ve
 * form ayrı sayfaya taşınmalı. Filo grupları ekranındaki yapı örnek alınabilir"): the record view or form of a definition
 * list no longer squeezes the list into half of the page in a 440 px side panel. While a record is open it takes the whole
 * width of the page, with a breadcrumb (list › record) and "Back to list"; the list stays mounted behind it (hidden) so its
 * search, filters, sort and page are where the reader left them. Esc and "Back to list" return to the list.
 */
const ListLabel = createContext<ReactNode>(null)

export function DetailDrawer({ title, eyebrow, onClose, children, focusOnOpen = false, ...props }: {
  title: ReactNode; eyebrow?: ReactNode; onClose?: () => void; children: ReactNode; focusOnOpen?: boolean; 'data-testid'?: string
}) {
  const [language] = useAppLanguage(), listLabel = useContext(ListLabel), id = useId(), heading = useRef<HTMLHeadingElement>(null), root = useRef<HTMLElement>(null)
  const back = presentationText('address.backToList', undefined, language)
  // A page, not a panel: it opens at its top (the list above it may have been scrolled far down).
  useEffect(() => { root.current?.scrollIntoView?.({ block: 'start' }) }, [])
  useEffect(() => { if (focusOnOpen) heading.current?.focus() }, [focusOnOpen])
  return <aside ref={root} className="detail-drawer" data-mode="page" aria-labelledby={id} data-testid={props['data-testid']}
    onKeyDown={event => { if (event.key === 'Escape' && onClose) { event.stopPropagation(); onClose() } }}>
    {(onClose || listLabel) && <nav className="detail-drawer__crumbs" aria-label={typeof listLabel === 'string' ? listLabel : undefined}>
      {/* QA-039: the shared "Geri" link at the left (its name still says "back to the list"). */}
      {onClose && <BackButton onClick={onClose} name={back}/>}
      {listLabel && <ol className="detail-drawer__trail">
        <li>{onClose ? <button type="button" className="detail-drawer__crumb" tabIndex={-1} onClick={onClose}>{listLabel}</button> : listLabel}</li>
        <li aria-current="page">{title}</li>
      </ol>}
    </nav>}
    <header className="detail-drawer__head">
      <div>{eyebrow && <p className="detail-drawer__eyebrow">{eyebrow}</p>}
        <h2 id={id} ref={heading} tabIndex={-1} className="detail-drawer__title">{title}</h2></div>
    </header>
    <div className="detail-drawer__body">{children}</div>
  </aside>
}

/**
 * A definition list with the record that is open: the list alone while nothing is open; the record page alone (full width,
 * breadcrumb, Back to list) while one is. `listLabel` names the list in the record's breadcrumb.
 */
export function DrawerLayout({ list, drawer, listLabel }: { list: ReactNode; drawer: ReactNode; listLabel?: ReactNode }) {
  return <ListLabel.Provider value={listLabel ?? null}>
    <div className="drawer-layout" data-open={drawer ? 'true' : undefined}>
      <div className="drawer-layout__list" data-hidden-behind={drawer ? 'true' : undefined}>{list}</div>
      {drawer}
    </div>
  </ListLabel.Provider>
}
