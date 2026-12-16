import { useEffect, useId, useLayoutEffect, useRef, useState, type ReactNode } from 'react'

/**
 * DESIGN-01: a small disclosure popover (a button and the panel it controls). Not an ARIA menu: Tab moves through the
 * panel, Escape and an outside click close it and Escape returns focus to the button. `children` may be a function that
 * receives `close` (a command in the panel closes it after running).
 */
export function Popover({ label, trigger, children, className, align = 'end', title, floating = false }: {
  /** Accessible name of the trigger button. */
  label: string
  /** Visible trigger content (an icon, or an icon and text). */
  trigger: ReactNode
  children: ReactNode | ((close: () => void) => ReactNode)
  className?: string
  align?: 'start' | 'end'
  title?: string
  /** Opens in the browser's top layer, kept inside the window: for a trigger in a scrolling container (a table row menu). */
  floating?: boolean
}) {
  const [open, setOpen] = useState(false)
  const root = useRef<HTMLSpanElement>(null)
  const panelId = useId(), buttonId = useId()
  useEffect(() => {
    if (!open) return
    const outside = (event: MouseEvent) => { if (root.current && !root.current.contains(event.target as Node)) setOpen(false) }
    document.addEventListener('mousedown', outside)
    return () => document.removeEventListener('mousedown', outside)
  }, [open])
  const panel = useRef<HTMLDivElement>(null)
  useLayoutEffect(() => {
    const box = panel.current, anchor = root.current
    // Without the popover API the panel stays where the style sheet puts it.
    if (!open || !floating || !box || !anchor || typeof box.showPopover !== 'function') return
    box.popover = 'manual'
    box.showPopover()
    const at = anchor.getBoundingClientRect(), size = box.getBoundingClientRect(), gap = 8
    const rtl = getComputedStyle(anchor).direction === 'rtl', toRight = (align === 'end') === rtl
    const left = Math.max(gap, Math.min(toRight ? at.left : at.right - size.width, window.innerWidth - size.width - gap))
    const below = at.bottom + 4, top = below + size.height + gap <= window.innerHeight ? below : Math.max(gap, at.top - 4 - size.height)
    Object.assign(box.style, { position: 'fixed', inset: 'auto', margin: '0', left: left + 'px', top: top + 'px' })
    // It does not follow its row: scrolling or resizing the page closes it.
    // The event of a scroll that ended just before the button was pressed arrives after the panel opened; then the row has not moved.
    const away = (event: Event) => {
      if (event.target instanceof Node && box.contains(event.target)) return
      const now = anchor.getBoundingClientRect()
      if (event.type === 'resize' || Math.abs(now.top - at.top) > 2 || Math.abs(now.left - at.left) > 2) setOpen(false)
    }
    window.addEventListener('scroll', away, true); window.addEventListener('resize', away)
    return () => { window.removeEventListener('scroll', away, true); window.removeEventListener('resize', away) }
  }, [open, floating, align])
  // Found by id, not by ref: close may be handed to the panel content during render.
  const close = () => { setOpen(false); document.getElementById(buttonId)?.focus() }
  return <span ref={root} className={['pattern-popover', className].filter(Boolean).join(' ')} data-open={open || undefined} onKeyDown={event => {
    if (event.key === 'Escape' && open) { event.preventDefault(); event.stopPropagation(); close() }
  }}>
    <button id={buttonId} type="button" className="pattern-popover__trigger" aria-label={label} title={title ?? label} aria-expanded={open} aria-controls={panelId}
      onClick={() => setOpen(value => !value)}>{trigger}</button>
    {open && <div ref={panel} id={panelId} className="pattern-popover__panel" data-align={align}>{typeof children === 'function' ? children(close) : children}</div>}
  </span>
}
