import { useEffect, useId, useRef, type ReactNode } from 'react'
import { useManageCopy } from './manage-copy'
import './manage.css'

/**
 * DESIGN-D6-20261206 (Parametreler.dc.html "düzenleme çekmecesi"): a side panel next to a definition list. It is not a modal:
 * the list stays usable, Esc or the close button returns to the list, and on narrow screens the panel follows the list.
 */
export function DetailDrawer({ title, eyebrow, onClose, children, focusOnOpen = false, ...props }: {
  title: ReactNode; eyebrow?: ReactNode; onClose?: () => void; children: ReactNode; focusOnOpen?: boolean; 'data-testid'?: string
}) {
  const c = useManageCopy(), id = useId(), heading = useRef<HTMLHeadingElement>(null)
  useEffect(() => { if (focusOnOpen) heading.current?.focus() }, [focusOnOpen])
  return <aside className="detail-drawer" aria-labelledby={id} data-testid={props['data-testid']}
    onKeyDown={event => { if (event.key === 'Escape' && onClose) { event.stopPropagation(); onClose() } }}>
    <header className="detail-drawer__head">
      <div>{eyebrow && <p className="detail-drawer__eyebrow">{eyebrow}</p>}
        <h2 id={id} ref={heading} tabIndex={-1} className="detail-drawer__title">{title}</h2></div>
      {onClose && <button type="button" className="detail-drawer__close" aria-label={c.drawerClose} onClick={onClose}>×</button>}
    </header>
    <div className="detail-drawer__body">{children}</div>
  </aside>
}

/** A definition list with its drawer: two columns on wide screens, one column below 1100 px. */
export function DrawerLayout({ list, drawer }: { list: ReactNode; drawer: ReactNode }) {
  return <div className="drawer-layout" data-open={drawer ? 'true' : undefined}>
    <div className="drawer-layout__list">{list}</div>
    {drawer}
  </div>
}
