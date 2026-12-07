// DESIGN-D4 (Arama, "Son kullanılanlar"): screens recently opened on THIS device. Only menu screen keys are kept
// (no record, person, vessel, query or user data) and they are shown only when the current caller's server-projected
// menu still contains them, so a shared device never reveals a screen the signed-in user may not open.
export const recentScreensStorageKey = 'poseidon.search.recent-screens'
const maxRecent = 6
const validKey = /^[a-z0-9-]{1,64}$/

export function readRecentScreens(): string[] {
  try {
    const value: unknown = JSON.parse(window.localStorage.getItem(recentScreensStorageKey) ?? '[]')
    return Array.isArray(value) ? value.filter((key): key is string => typeof key === 'string' && validKey.test(key)).slice(0, maxRecent) : []
  } catch { return [] }
}

export function rememberRecentScreen(key: string) {
  if (!validKey.test(key)) return
  try { window.localStorage.setItem(recentScreensStorageKey, JSON.stringify([key, ...readRecentScreens().filter(item => item !== key)].slice(0, maxRecent))) }
  catch { /* storage blocked or full: nothing is remembered */ }
}

export function clearRecentScreens() {
  try { window.localStorage.removeItem(recentScreensStorageKey) } catch { /* storage blocked */ }
}
