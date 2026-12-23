import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react'
import type { Locale } from '../../i18n'
import { usePatternText } from './text'
import './patterns.css'

export const undoDurationMs = 6000

/**
 * DESIGN-D2-20261206 (Durumlar "Başarılı işlem · bildirim balonu"): a 6 second "Undo" toast.
 * Only for a LOCAL, reversible change in this tab (a removed filter, a removed unsaved row). It never claims to undo a
 * server command: a sent command is undone only by its own audited command on the server, never by this toast.
 * The countdown pauses while the pointer or keyboard focus is inside, so a keyboard user can reach the button; Escape closes.
 */
export function UndoToast({ message, onUndo, onClose, duration = undoDurationMs, language }: {
  message: ReactNode; onUndo: () => void; onClose: () => void; duration?: number; language?: Locale
}) {
  const t = usePatternText(language)
  const [paused, setPaused] = useState(false)
  const left = useRef(duration), started = useRef(0)
  useEffect(() => {
    if (paused) return
    started.current = Date.now()
    const timer = setTimeout(onClose, left.current)
    return () => { clearTimeout(timer); left.current = Math.max(0, left.current - (Date.now() - started.current)) }
  }, [paused, onClose])
  return <div className="undo-toast-region">
    <div role="status" className="undo-toast" data-slot="undo-toast" onMouseEnter={() => setPaused(true)} onMouseLeave={() => setPaused(false)}
      onFocus={() => setPaused(true)} onBlur={event => { if (!event.currentTarget.contains(event.relatedTarget as Node | null)) setPaused(false) }}
      onKeyDown={event => { if (event.key === 'Escape') { event.stopPropagation(); onClose() } }}>
      <span className="undo-toast__mark" aria-hidden="true">✓</span>
      <span className="undo-toast__text">{message}</span>
      <button type="button" className="undo-toast__undo" onClick={() => { onUndo(); onClose() }}>{t('undo')}</button>
      <button type="button" className="undo-toast__close" aria-label={t('dismiss')} onClick={onClose}>×</button>
    </div>
  </div>
}

/** One toast at a time: `offer(message, undo)` replaces any open toast (its undo is dropped, the change stays). */
export function useUndoToast(language?: Locale) {
  const [toast, setToast] = useState<{ id: number; message: ReactNode; undo: () => void } | null>(null)
  const counter = useRef(0)
  const offer = useCallback((message: ReactNode, undo: () => void) => setToast({ id: ++counter.current, message, undo }), [])
  const close = useCallback(() => setToast(null), [])
  const node = toast ? <UndoToast key={toast.id} message={toast.message} onUndo={toast.undo} onClose={close} language={language}/> : null
  return { offer, node }
}
