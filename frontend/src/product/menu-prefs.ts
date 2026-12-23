// UAT2 menu v2: favorites, recently opened pages, the pinned panel and the chosen role view, kept on THIS device only.
// Favorites and recents are page IDs of menu-v2.ts (never a record, vessel, query or person); they are stored per signed-in
// user under a one-way digest of tenant and actor (no identifier is written in clear) and shown only while the page is still
// in the caller's server-projected menu, so a shared device never reveals a page the signed-in user may not open.
// The pin is a device presentation preference. Nothing here grants, hides or requests anything on the server.
import type { Session } from './directory-contract'

const validPage = /^[a-z0-9-]{1,64}$/
const maxFavorites = 12, maxRecents = 6
export const panelPinnedStorageKey = 'poseidon.menu.panel-pinned'

/** FNV-1a over tenant and actor: a stable storage suffix that does not store the identifiers themselves. */
export function menuOwner(session: Pick<Session, 'tenantId' | 'actorId'> | null | undefined): string | null {
  if (!session?.tenantId || !session.actorId) return null
  let hash = 0x811c9dc5
  for (const char of `${session.tenantId.toLowerCase()}:${session.actorId.toLowerCase()}`) {
    hash ^= char.charCodeAt(0)
    hash = Math.imul(hash, 0x01000193) >>> 0
  }
  return hash.toString(16).padStart(8, '0')
}
const storageKey = (kind: 'favorites' | 'recents' | 'lens' | 'home', owner: string) => `poseidon.menu.${kind}.${owner}`

function readList(key: string, max: number): string[] {
  try {
    const value: unknown = JSON.parse(window.localStorage.getItem(key) ?? '[]')
    return Array.isArray(value) ? value.filter((item): item is string => typeof item === 'string' && validPage.test(item)).slice(0, max) : []
  } catch { return [] }
}
function writeList(key: string, value: string[]) {
  try { window.localStorage.setItem(key, JSON.stringify(value)) } catch { /* storage blocked or full: kept for this page only */ }
}

export function readFavorites(owner: string | null): string[] { return owner ? readList(storageKey('favorites', owner), maxFavorites) : [] }
/** Adds or removes a page; returns the new list. */
export function toggleFavorite(owner: string | null, page: string): string[] {
  if (!owner || !validPage.test(page)) return readFavorites(owner)
  const current = readFavorites(owner)
  const next = current.includes(page) ? current.filter(item => item !== page) : [...current, page].slice(-maxFavorites)
  writeList(storageKey('favorites', owner), next)
  return next
}

export function readRecentPages(owner: string | null): string[] { return owner ? readList(storageKey('recents', owner), maxRecents) : [] }
export function rememberRecentPage(owner: string | null, page: string) {
  if (!owner || !validPage.test(page)) return
  writeList(storageKey('recents', owner), [page, ...readRecentPages(owner).filter(item => item !== page)].slice(0, maxRecents))
}

export function readPanelPinned(): boolean {
  try { return window.localStorage.getItem(panelPinnedStorageKey) === '1' } catch { return false }
}
export function writePanelPinned(value: boolean) {
  try { if (value) window.localStorage.setItem(panelPinnedStorageKey, '1'); else window.localStorage.removeItem(panelPinnedStorageKey) }
  catch { /* storage blocked: the choice lasts for this page only */ }
}

/** The role view the user chose ('all' or a lens reference); null when none was chosen (role default applies). */
export function readLensChoice(owner: string | null): string | null {
  if (!owner) return null
  try {
    const value = window.localStorage.getItem(storageKey('lens', owner))
    return value === 'all' || (value && /^[0-9a-f-]{36}$/.test(value)) ? value : null
  } catch { return null }
}
export function writeLensChoice(owner: string | null, value: string | null) {
  if (!owner) return
  try { if (value) window.localStorage.setItem(storageKey('lens', owner), value); else window.localStorage.removeItem(storageKey('lens', owner)) }
  catch { /* storage blocked */ }
}

/** DESIGN-04: the view of Bugün (route key) this person last chose in the dashboard row; null when none was chosen. */
export function readHomeChoice(owner: string | null): string | null {
  if (!owner) return null
  try {
    const value = window.localStorage.getItem(storageKey('home', owner))
    return value && validPage.test(value) ? value : null
  } catch { return null }
}
export function writeHomeChoice(owner: string | null, value: string) {
  if (!owner || !validPage.test(value)) return
  try { window.localStorage.setItem(storageKey('home', owner), value) } catch { /* storage blocked: Bugün opens next time */ }
}

// DESIGN-01: the sidebar collapsed to icons (a device presentation preference; it hides no page and grants nothing).
export const navCollapsedStorageKey = 'poseidon.menu.collapsed'
export function readNavCollapsed(): boolean {
  try { return window.localStorage.getItem(navCollapsedStorageKey) === '1' } catch { return false }
}
export function writeNavCollapsed(value: boolean) {
  try { if (value) window.localStorage.setItem(navCollapsedStorageKey, '1'); else window.localStorage.removeItem(navCollapsedStorageKey) }
  catch { /* storage blocked: the choice lasts for this page only */ }
}
