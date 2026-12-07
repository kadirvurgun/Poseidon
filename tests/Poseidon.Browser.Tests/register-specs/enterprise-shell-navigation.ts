import { expect, type Locator, type Page } from '@playwright/test'
import { footerSectionKeys, menuPlace, visibleMenu, type AuthorizedItem, type VesselKind } from '../../../frontend/src/product/menu-v2.ts'

// UAT2 menu v2: the rail lists sections ("<Section> area"); choosing one opens a panel with that section's pages.
export async function openEnterpriseMenu(page: Page): Promise<Locator> {
  const trigger = page.getByRole('button', { name: 'Menu', exact: true })
  if (await trigger.isVisible() && await trigger.getAttribute('aria-expanded') !== 'true') await trigger.click()
  return page.locator('#workspace-navigation')
}

// The role view selector ("Work view" disclosure with the "Menu lens" select) lives in the top bar, outside the navigation
// drawer. Returns the disclosure, which holds the role navigation region and its status texts.
export async function openWorkView(page: Page): Promise<Locator> {
  const settings = page.locator('.enterprise-role-settings')
  if (await settings.getAttribute('open') === null) await settings.locator('summary').click()
  return settings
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

/** Landing href of the page that holds a route key, as the rail opens it for these items (null when the page is not shown). */
export function expectedLandingHref(items: readonly AuthorizedItem[], kind: VesselKind, key: string): string | null {
  const place = menuPlace(key)
  if (!place) return null
  return visibleMenu(items, kind).flatMap(s => s.pages).find(p => p.page.id === place.page.id)?.href ?? null
}

function railSections(nav: Locator) {
  return nav.locator('.enterprise-rail-list .enterprise-nav-group-trigger')
}

async function openSection(section: Locator) {
  if (await section.getAttribute('aria-expanded') !== 'true') await section.click()
  await expect(section).toHaveAttribute('aria-expanded', 'true')
}

/** Opens every rail section in turn and reads the pages its panel lists (data-page), in rail order. */
export async function menuPanelPages(page: Page): Promise<string[][]> {
  const nav = await openEnterpriseMenu(page)
  const sections = railSections(nav), count = await sections.count(), result: string[][] = []
  for (let index = 0; index < count; index++) {
    await openSection(sections.nth(index))
    result.push(await nav.locator('.enterprise-area-panel .enterprise-nav-item[data-page]').evaluateAll(nodes => nodes.map(node => node.getAttribute('data-page')!)))
  }
  return result
}

/** Asserts the rail shows exactly the sections and panel pages menu v2 derives from these authorized items. */
export async function expectMenuPanels(page: Page, items: readonly AuthorizedItem[], kind: VesselKind) {
  const expected = expectedMenuPanels(items, kind)
  await expect(async () => expect(await menuPanelPages(page)).toEqual(expected)).toPass()
}

// Opens each rail section in turn until the panel shows a page with this exact label.
export async function revealEnterpriseDestination(page: Page, label: string) {
  const nav = await openEnterpriseMenu(page)
  const sections = railSections(nav)
  const count = await sections.count()
  for (let index = 0; index < count; index++) {
    await openSection(sections.nth(index))
    const destination = nav.locator('.enterprise-area-panel .enterprise-nav-item').filter({ has: page.getByText(label, { exact: true }) })
    if (await destination.count() === 1) {
      await expect(destination).toBeVisible()
      return destination
    }
  }
  throw new Error(`No menu page labelled ${label}`)
}

// Opens each rail section in turn until the panel lists the page (menu v2 page ID) that holds this route key.
export async function revealEnterpriseKey(page: Page, key: string) {
  const place = menuPlace(key)
  if (!place) throw new Error(`Route key ${key} has no place in menu v2`)
  const nav = await openEnterpriseMenu(page)
  const sections = railSections(nav)
  const count = await sections.count()
  for (let index = 0; index < count; index++) {
    await openSection(sections.nth(index))
    const destination = nav.locator(`.enterprise-area-panel .enterprise-nav-item[data-page="${place.page.id}"]`)
    if (await destination.count() === 1) {
      await expect(destination).toBeVisible()
      return destination
    }
  }
  throw new Error(`No menu page ${place.page.id} for ${key}`)
}
