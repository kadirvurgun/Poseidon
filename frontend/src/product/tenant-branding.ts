import { useSyncExternalStore } from 'react'
import { setTenantDefaultAppearance } from '../theme/appearance-store'
import { decodeBranding, type Branding } from './config-reports-api'

// v6 system-branding in the shell: read once per page after sign-in. A failure leaves the product defaults (never an error in the chrome);
// the person's own appearance choice in this browser always overrides the tenant default palette and mode.
let current: Branding | null = null
let requested = false
const listeners = new Set<() => void>()

export function publishTenantBranding(next: Branding | null) {
  current = next
  setTenantDefaultAppearance(next?.configured ? { mode: next.mode, palette: next.palette } : null)
  listeners.forEach(listener => listener())
}

export function loadTenantBranding() {
  if (requested) return
  requested = true
  void fetch('/api/v1/tenant-branding', { credentials: 'same-origin', headers: { Accept: 'application/json' } })
    .then(response => response.ok ? response.json() : null)
    .then(value => { if (value) publishTenantBranding(decodeBranding(value)) })
    .catch(() => { requested = false })
}

function subscribe(listener: () => void) { listeners.add(listener); return () => { listeners.delete(listener) } }
export function useTenantBranding() { return useSyncExternalStore(subscribe, () => current) }
