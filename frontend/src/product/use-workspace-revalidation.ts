import { useEffect, useReducer, useState } from 'react'

/** A tab hidden at least this long reads its workspace again when it becomes visible. */
export const hiddenRevalidationMs = 5 * 60_000
/** While the tab is visible, workspaces read again at this interval. */
export const visibleRevalidationMs = 15 * 60_000
const requestEvent = 'poseidon:workspace-revalidate'

/** Asks every mounted workspace to read its server projection again (an explicit user or session action). */
export function requestWorkspaceRevalidation() {
  window.dispatchEvent(new Event(requestEvent))
}

// DESIGN-02 (PO 14.12.2026, "sayfa ~20 saniyede bir yenileniyor"): the epoch no longer moves on every window focus, every
// visibility change and every minute. It moves only when
//   (a) the tab becomes visible again after it was hidden for at least 5 minutes,
//   (b) the connection comes back (`online` after `offline`),
//   (c) every 15 minutes while the tab is visible, or
//   (d) requestWorkspaceRevalidation() is called.
// Security intent is unchanged: there is no persistent cache, and session revocation, tenant and role isolation are
// enforced by the server on EVERY request (a revoked session gets 401/403 on its next read or write, whatever this
// epoch says). The epoch only decides when a page re-reads proactively. Going offline and returning to a visible tab
// still re-render the subscribers (without a new epoch), so screens that withhold projections while offline or hidden
// show them again. Disconnected revocation cannot be known immediately.
export function useWorkspaceRevalidation() {
  const [epoch, setEpoch] = useState(0)
  const [, rerender] = useReducer((value: number) => value + 1, 0)
  useEffect(() => {
    const invalidate = () => setEpoch(value => value + 1)
    let hiddenAt: number | null = document.visibilityState === 'hidden' ? Date.now() : null
    let wasOffline = !navigator.onLine
    const visibility = () => {
      if (document.visibilityState === 'hidden') { hiddenAt ??= Date.now(); return }
      const away = hiddenAt === null ? 0 : Date.now() - hiddenAt
      hiddenAt = null
      if (away >= hiddenRevalidationMs) invalidate()
      else rerender()
    }
    const offline = () => { wasOffline = true; rerender() }
    const online = () => { if (wasOffline) { wasOffline = false; invalidate() } else rerender() }
    const timer = window.setInterval(() => { if (document.visibilityState !== 'hidden') invalidate() }, visibleRevalidationMs)
    window.addEventListener('online', online)
    window.addEventListener('offline', offline)
    window.addEventListener(requestEvent, invalidate)
    document.addEventListener('visibilitychange', visibility)
    return () => {
      window.removeEventListener('online', online); window.removeEventListener('offline', offline); window.removeEventListener(requestEvent, invalidate)
      document.removeEventListener('visibilitychange', visibility); window.clearInterval(timer)
    }
  }, [])
  return epoch
}

/**
 * DESIGN-02 background refresh: true while the shown `source` was read before the current epoch (a revalidation read is
 * still running). A list may keep showing its records meanwhile (no skeleton flash); a screen holding private, retained or
 * unsaved inputs withholds them until the new read confirms the identity, exactly as before.
 */
export function useRevalidationPending<T>(source: T, epoch: number): boolean {
  const [settled, setSettled] = useState({ source, epoch })
  if (settled.source !== source) { setSettled({ source, epoch }); return false }
  return settled.epoch !== epoch
}
