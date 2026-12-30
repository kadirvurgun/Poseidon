import { commandScopes } from './command-dashboard-api'
import { menuViewGroups } from './menu-v2'

// QA-048 (UAT 29.12.2026, POSEIDON_UAT_denetim_raporu QA-048): Bugün offered about fifteen near-identical dashboards side by side
// (Bugün, Operasyonel komuta ana sayfası, Komuta merkezi, Komuta köprüsü, Karar merkezi and "Diğer panolar" by role). Now every
// person has one home page: the server's role default page (UAT5 `landing`, WorkspaceEndpoints.RoleLandings) when it is one of the
// dashboards of Bugün, otherwise Bugün itself. The other dashboards leave the menu, the tab row and the search; their old addresses
// move to that home page, so a bookmark never ends on an error page. Presentation only: the server still authorizes every read,
// and no dashboard contract is removed.
type Destination = { key: string; href: string }

/** Route keys of the dashboards of Bugün (menu v2 "Bugün" tab group: page, tabs and role views; the top-bar assistant is not one). */
export const dashboardKeys: ReadonlySet<string> = new Set(menuViewGroups.find(group => group.page === 'today' && group.kind === 'tabs')?.keys ?? [])

/**
 * The one home page among the caller's granted destinations: the role default page when it is a dashboard of Bugün, else Bugün, else
 * the first granted dashboard. null: the caller has no dashboard at all.
 */
export function roleHome(destinations: readonly Destination[], landing: string | null): Destination | null {
  const granted = destinations.filter(item => dashboardKeys.has(item.key))
  return (landing ? granted.find(item => item.href === landing) : undefined) ?? granted.find(item => item.key === 'today') ?? granted[0] ?? null
}

/** The menu without the dashboards other than the home page (every other destination is kept as the server projected it). */
export function withoutOtherDashboards<T extends Destination>(items: readonly T[], home: Destination | null): T[] {
  return home ? items.filter(item => !dashboardKeys.has(item.key) || item.key === home.key) : [...items]
}

/**
 * Where an old dashboard address moves: the home page, carrying the chosen vessel when the home page takes one. null when the
 * address is no dashboard of Bugün, is the home page itself, or there is no home page.
 */
export function dashboardRedirect(path: string, search: string, home: Destination | null): string | null {
  const key = /^\/app\/([a-z0-9-]+)\/?$/.exec(path)?.[1]
  if (!home || !key || !dashboardKeys.has(key) || key === home.key) return null
  const vessel = new URLSearchParams(search).get('vessel'), scope = Object.hasOwn(commandScopes, home.key) ? commandScopes[home.key as keyof typeof commandScopes] : null
  return vessel && scope?.startsWith('VESSEL') && /^[0-9a-fA-F-]{36}$/.test(vessel) ? `${home.href}?vessel=${vessel.toLowerCase()}` : home.href
}
