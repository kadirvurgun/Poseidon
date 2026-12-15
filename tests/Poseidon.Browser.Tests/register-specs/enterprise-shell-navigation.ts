import { expect, type Locator, type Page } from '@playwright/test'
import { footerSectionKeys, menuPlace, visibleMenu, type AuthorizedItem, type VesselKind } from '../../../frontend/src/product/menu-v2.ts'

// DESIGN-04: the sidebar is an accordion of areas ("<Section> area"); unfolding one shows that section's pages in place. The Today
// pages lead it without an area button, and a long area (Settings) first unfolds to its groups.
export async function openEnterpriseMenu(page: Page): Promise<Locator> {
  const trigger = page.getByRole('button', { name: 'Menu', exact: true })
  if (await trigger.isVisible() && await trigger.getAttribute('aria-expanded') !== 'true') await trigger.click()
  return page.locator('#workspace-navigation')
}

// The role view selector ("Work view", the "Menu lens" select) is a section of the signed-in person's menu in the top bar. Returns
// the open menu panel, which holds the role navigation region and its status texts. With one role view there is no selector.
export async function openWorkView(page: Page): Promise<Locator> {
  const trigger = page.locator('.user-menu__trigger')
  if (await trigger.getAttribute('aria-expanded') !== 'true') await trigger.click()
  return page.locator('.user-menu__panel')
}

// Keys the shell adds to a role view's items from the full server projection (EnterpriseChrome.tsx `menuItems`; keep in step).
export const shellUtilityKeys = ['system-health', 'notification-escalation', 'offline-conflict-center', 'user-admin', 'permission-matrix', 'tenant-configuration',
  'system-lookups', 'system-branding', 'role-uat', 'pilot-gate', 'pilot-program'] as const

/** The items the rail is built from for a selected role view: the lens items plus the separately granted utility destinations. */
export function shellMenuItems(lensItems: readonly AuthorizedItem[], destinations: readonly AuthorizedItem[]): AuthorizedItem[] {
  return [...lensItems, ...destinations.filter(item => (shellUtilityKeys as readonly string[]).includes(item.key) && !lensItems.some(lens => lens.key === item.key))]
}

/** Vehicle kind the shell uses to hide pages of the other kind, from the lens projection mode. */
export function vesselKindOfMode(mode: string | null | undefined): VesselKind {
  return mode === 'Tug' ? 'Tug' : mode === 'Ship' ? 'Ship' : null
}

/** Page IDs per rail section in rail order (main rail, then the foot), as menu v2 derives them from the authorized items. */
export function expectedMenuPanels(items: readonly AuthorizedItem[], kind: VesselKind): string[][] {
  const sections = visibleMenu(items, kind)
  return [...sections.filter(s => !footerSectionKeys.includes(s.section.key)), ...sections.filter(s => footerSectionKeys.includes(s.section.key))]
    .map(s => s.pages.map(p => p.page.id))
}
/** Pages compared as a set per section: pages alone in their group lead the section (EnterpriseSidebarNav groupsOf). */
const sorted = (panels: string[][]) => panels.map(panel => [...panel].sort())

/** Landing href of the page that holds a route key, as the rail opens it for these items (null when the page is not shown). */
export function expectedLandingHref(items: readonly AuthorizedItem[], kind: VesselKind, key: string): string | null {
  const place = menuPlace(key)
  if (!place) return null
  return visibleMenu(items, kind).flatMap(s => s.pages).find(p => p.page.id === place.page.id)?.href ?? null
}

const areaButtons = '.app-nav__trigger:not([data-area="favorites"])'
function railSections(nav: Locator) {
  return nav.locator(areaButtons)
}
/** The page rows of the unfolded area `index`; the groups of a long area are unfolded one at a time. */
async function areaPages(nav: Locator, index: number): Promise<{ page: string; group: string | null }[]> {
  const body = nav.locator(`.app-nav__area:has(> ${areaButtons})`).nth(index).locator('.app-nav__pages')
  const read = (group: string | null) => body.locator('.enterprise-nav-item[data-page]').evaluateAll((nodes, name) => nodes.map(node => ({ page: node.getAttribute('data-page')!, group: name })), group)
  const groups = await body.locator('.app-nav__group').evaluateAll(nodes => nodes.map(node => node.getAttribute('data-group')!))
  const result = groups.length ? [] : await read(null)
  for (const group of groups) {
    const button = body.locator(`.app-nav__group[data-group="${group}"]`)
    if (await button.getAttribute('aria-expanded') !== 'true') await button.click()
    await expect(button).toHaveAttribute('aria-expanded', 'true')
    for (const row of await read(group)) if (!result.some(known => known.page === row.page)) result.push(row)
  }
  return result
}

async function openSection(section: Locator) {
  if (await section.getAttribute('aria-expanded') !== 'true') await section.click()
  await expect(section).toHaveAttribute('aria-expanded', 'true')
}

/** Opens every rail section in turn and reads the pages its panel lists (data-page), in rail order. */
export async function menuPanelPages(page: Page): Promise<string[][]> {
  const nav = await openEnterpriseMenu(page)
  const leading = await nav.locator('.app-nav__leading [data-page]').evaluateAll(nodes => nodes.map(node => node.getAttribute('data-page')!))
  const sections = railSections(nav), count = await sections.count(), result: string[][] = leading.length ? [leading] : []
  for (let index = 0; index < count; index++) {
    await openSection(sections.nth(index))
    result.push((await areaPages(nav, index)).map(row => row.page))
  }
  return result
}

/** Asserts the rail shows exactly the sections and panel pages menu v2 derives from these authorized items. */
export async function expectMenuPanels(page: Page, items: readonly AuthorizedItem[], kind: VesselKind) {
  const expected = expectedMenuPanels(items, kind)
  await expect(async () => expect(sorted(await menuPanelPages(page))).toEqual(sorted(expected))).toPass()
}

async function reveal(page: Page, matches: (nav: Locator) => Locator, wanted: string) {
  const nav = await openEnterpriseMenu(page), destination = matches(nav)
  const found = async () => { if (await destination.count() !== 1) return false; await expect(destination).toBeVisible(); return true }
  if (await found()) return destination
  const sections = railSections(nav), count = await sections.count()
  for (let index = 0; index < count; index++) {
    await openSection(sections.nth(index))
    if (await found()) return destination
    for (const group of await nav.locator('.app-nav__group').all()) {
      if (await group.getAttribute('aria-expanded') !== 'true') await group.click()
      if (await found()) return destination
    }
  }
  throw new Error(`No menu page ${wanted}`)
}

// Unfolds each area in turn until the sidebar shows a page with this exact label.
export async function revealEnterpriseDestination(page: Page, label: string) {
  return reveal(page, nav => nav.locator('.enterprise-nav-item').filter({ has: page.getByText(label, { exact: true }) }), `labelled ${label}`)
}

// Unfolds each area in turn until the sidebar lists the page (menu v2 page ID) that holds this route key.
export async function revealEnterpriseKey(page: Page, key: string) {
  const place = menuPlace(key)
  if (!place) throw new Error(`Route key ${key} has no place in menu v2`)
  return reveal(page, nav => nav.locator(`.enterprise-nav-item[data-page="${place.page.id}"]`), `${place.page.id} for ${key}`)
}
