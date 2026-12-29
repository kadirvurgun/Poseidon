import { useEffect, useState } from 'react'
import { leaveThen } from './leave-guard'

// PO 06.12: moving between menu pages changes only the work area. Every /app page used to be opened with a full
// browser load (window.location.assign), so the whole screen, menu included, was rebuilt on each click. While the
// /app router is mounted, a same-origin /app address is now opened in place (history.pushState + re-render);
// anything else, and any page that asks the browser to confirm leaving (unsaved work), still uses a normal load so
// the browser's own "leave page?" prompt keeps protecting that work.
const NAVIGATE = 'poseidon:navigate'
let routerMounted = 0
let entry = 0
// Whether the history entry on screen was created by navigateTo (so leaving it by Back/Forward remounts the page).
let onOurEntry = false

function isAppAddress(url: URL) {
  return url.origin === window.location.origin && (url.pathname === '/app' || url.pathname.startsWith('/app/'))
}

/** True when the current page has unsaved work and would ask the browser to confirm leaving. */
function leavingNeedsConfirmation() {
  const probe = new Event('beforeunload', { cancelable: true }) as Event & { returnValue: unknown }
  window.dispatchEvent(probe)
  return probe.defaultPrevented || (typeof probe.returnValue === 'string' && probe.returnValue !== '')
}

/** Opens an address; a form with unsaved values asks first (leave-guard.ts). */
export function navigateTo(href: string) { leaveThen(() => open(href)) }
/**
 * Hardening FE-XSS-02: only http(s) addresses are ever opened. A javascript:, data:, blob: or other scheme (or an address
 * that does not parse) gives null and is dropped, so an unexpected server value can never run script through a navigation.
 */
export function navigableUrl(href: string): URL | null {
  let url: URL
  try { url = new URL(href, window.location.href) } catch { return null }
  return url.protocol === 'https:' || url.protocol === 'http:' ? url : null
}
function open(href: string) {
  const url = navigableUrl(href)
  if (!url) return
  if (!routerMounted || !isAppAddress(url) || leavingNeedsConfirmation()) { window.location.assign(href); return }
  const target = url.pathname + url.search + url.hash
  if (target !== window.location.pathname + window.location.search + window.location.hash)
    window.history.pushState({ poseidonNavigation: ++entry }, '', target)
  onOurEntry = true
  window.scrollTo(0, 0)
  window.dispatchEvent(new CustomEvent(NAVIGATE))
}

/** Replaces the address on screen without a new history entry (Back does not return to it) and renders it in place. */
export function replaceTo(href: string) {
  if (!routerMounted) { window.location.replace(href); return }
  window.history.replaceState({ poseidonNavigation: ++entry }, '', href)
  onOurEntry = true
  window.dispatchEvent(new CustomEvent(NAVIGATE))
}

/** Plain same-origin /app links (no handler of their own) open in place too. */
function interceptLinks(event: MouseEvent) {
  if (event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return
  const anchor = (event.target as Element | null)?.closest?.('a[href]') as HTMLAnchorElement | null
  if (!anchor || (anchor.target && anchor.target !== '_self') || anchor.hasAttribute('download')) return
  const url = new URL(anchor.href, window.location.href)
  if (!isAppAddress(url) || (url.pathname === window.location.pathname && url.search === window.location.search && url.hash)) return
  event.preventDefault()
  navigateTo(url.pathname + url.search + url.hash)
}

/**
 * The address the /app router renders and a render generation. The generation changes on every in-place navigation
 * (so a page is mounted fresh, exactly as after a full load) and on Back/Forward across such entries; a page's own
 * history entries (its own pushState) are left to that page, unless the route itself changes.
 */
export function useAppLocation(routeOf: (path: string) => string | null) {
  const [state, setState] = useState(() => ({ path: window.location.pathname, generation: 0 }))
  useEffect(() => {
    routerMounted++
    document.addEventListener('click', interceptLinks)
    const navigated = () => setState(s => ({ path: window.location.pathname, generation: s.generation + 1 }))
    const popped = (event: PopStateEvent) => {
      const path = window.location.pathname
      const ours = typeof (event.state as { poseidonNavigation?: unknown } | null)?.poseidonNavigation === 'number'
      const remount = ours || onOurEntry
      onOurEntry = ours
      setState(s => remount || routeOf(path) !== routeOf(s.path) ? { path, generation: s.generation + 1 } : { ...s, path })
    }
    window.addEventListener(NAVIGATE, navigated)
    window.addEventListener('popstate', popped)
    return () => { routerMounted--; document.removeEventListener('click', interceptLinks); window.removeEventListener(NAVIGATE, navigated); window.removeEventListener('popstate', popped) }
  }, [routeOf])
  return state
}
