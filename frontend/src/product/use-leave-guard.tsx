import { useEffect, useLayoutEffect, useRef, useState, type ReactNode } from 'react'
import { useAppLanguage } from '../i18n'
import { DraftConfirmation } from './DraftConfirmation'
import { guards, type LeaveGuard } from './leave-guard'
import { unsavedState, useUnsavedChangesSource } from './unsaved-changes'

/**
 * Asks in the page before the unsaved values of this form are left; render what it returns. See leave-guard.ts.
 * `live` answers before the next render: a form that was saved and moves on in the same step is not asked about.
 */
export function useLeaveGuard(dirty: boolean, live?: { readonly current: boolean }): ReactNode {
  const [language] = useAppLanguage(), [pending, setPending] = useState<(() => void) | null>(null)
  const open = useRef(dirty), place = useRef({ href: '', state: null as unknown })
  useLayoutEffect(() => { open.current = dirty }, [dirty])
  useLayoutEffect(() => { place.current = { href: window.location.href, state: window.history.state } })
  useUnsavedChangesSource(() => unsavedState(open.current))
  useEffect(() => {
    const guard: LeaveGuard = { dirty: () => open.current && live?.current !== false, ask: action => setPending(() => action), release: () => { open.current = false }, place: () => place.current }
    const unload = (event: BeforeUnloadEvent) => { if (guard.dirty()) event.preventDefault() }
    guards.add(guard); window.addEventListener('beforeunload', unload)
    return () => { guards.delete(guard); window.removeEventListener('beforeunload', unload) }
  }, [live])
  return pending && <DraftConfirmation language={language} onStay={() => setPending(null)} onDiscard={() => { open.current = false; setPending(null); pending() }}/>
}
