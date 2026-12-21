import { useEffect, useSyncExternalStore } from 'react'
import { setTenantDefaultAppearance } from '../theme/appearance-store'
import { decodeBranding, type Branding } from './config-reports-api'

// v6 system-branding in the shell: read after sign-in. A failure leaves the product defaults (never an error in the chrome);
// the person's own appearance choice in this browser always overrides the tenant default palette and mode.
// UXF-04 (PO 21.12.2026 "şirket adı pek sağlıklı çalışmıyor"): the first read ran before sign-in at page load; its 401 left the store empty and
// marked as requested, so the name never reached the shell until a full reload. Now a refused or failed read can be retried, the shell asks
// again once it has a signed-in person, and a save publishes the new name at once (top bar).
let current: Branding | null = null
let state: 'idle' | 'loading' | 'loaded' = 'idle'
const listeners = new Set<() => void>()
export function publishTenantBranding(next: Branding | null) {
  current = next
  if (next) state = 'loaded'
  setTenantDefaultAppearance(next?.configured ? { mode: next.mode, palette: next.palette } : null)
  listeners.forEach(listener => listener())
}

/** Reads the branding once; `force` reads it again (another tenant, or after a save elsewhere). */
export function loadTenantBranding(force = false) {
  if (state === 'loading' || state === 'loaded' && !force) return
  state = 'loading'
  void fetch('/api/v1/tenant-branding', { credentials: 'same-origin', headers: { Accept: 'application/json' } })
    .then(response => response.ok ? response.json() : null)
    .then(value => { if (value) publishTenantBranding(decodeBranding(value)); else state = 'idle' })
    .catch(() => { state = 'idle' })
}

/** Test seam: forget what was read. */
export function resetTenantBranding() { current = null; state = 'idle'; listeners.forEach(listener => listener()) }

function subscribe(listener: () => void) { listeners.add(listener); return () => { listeners.delete(listener) } }
/** The branding for the shell; with `signedIn` the hook asks the server when nothing was read yet (sign-in without a page reload). */
export function useTenantBranding(signedIn = false) {
  const value = useSyncExternalStore(subscribe, () => current)
  useEffect(() => { if (signedIn && current === null) loadTenantBranding() }, [signedIn])
  return value
}
