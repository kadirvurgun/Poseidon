import { useEffect, useId, useRef, useState, type ReactNode } from 'react'

/**
 * DESIGN-01: a small disclosure popover (a button and the panel it controls). Not an ARIA menu: Tab moves through the
 * panel, Escape and an outside click close it and Escape returns focus to the button. `children` may be a function that
 * receives `close` (a command in the panel closes it after running).
 */
export function Popover({ label, trigger, children, className, align = 'end', title }: {
  /** Accessible name of the trigger button. */
  label: string
  /** Visible trigger content (an icon, or an icon and text). */
  trigger: ReactNode
  children: ReactNode | ((close: () => void) => ReactNode)
  className?: string
  align?: 'start' | 'end'
  title?: string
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
  // Found by id, not by ref: close may be handed to the panel content during render.
  const close = () => { setOpen(false); document.getElementById(buttonId)?.focus() }
  return <span ref={root} className={['pattern-popover', className].filter(Boolean).join(' ')} data-open={open || undefined} onKeyDown={event => {
    if (event.key === 'Escape' && open) { event.preventDefault(); event.stopPropagation(); close() }
  }}>
    <button id={buttonId} type="button" className="pattern-popover__trigger" aria-label={label} title={title ?? label} aria-expanded={open} aria-controls={panelId}
      onClick={() => setOpen(value => !value)}>{trigger}</button>
    {open && <div id={panelId} className="pattern-popover__panel" data-align={align}>{typeof children === 'function' ? children(close) : children}</div>}
  </span>
}
