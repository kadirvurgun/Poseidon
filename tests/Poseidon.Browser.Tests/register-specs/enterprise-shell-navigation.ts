import { expect, type Locator, type Page } from '@playwright/test'

// UAT2 menu v2: the rail lists sections ("<Section> area"); choosing one opens a panel with that section's pages.
export async function openEnterpriseMenu(page: Page): Promise<Locator> {
  const trigger = page.getByRole('button', { name: 'Menu', exact: true })
  if (await trigger.isVisible() && await trigger.getAttribute('aria-expanded') !== 'true') await trigger.click()
  return page.locator('#workspace-navigation')
}

// The role view selector lives in the top bar, outside the navigation drawer.
export async function openWorkView(page: Page) {
  const settings = page.locator('.enterprise-role-settings')
  if (await settings.getAttribute('open') === null) await settings.locator('summary').click()
  return page.locator('#workspace-navigation')
}

// Opens each rail section in turn until the panel shows a page with this exact label.
export async function revealEnterpriseDestination(page: Page, label: string) {
  const nav = await openEnterpriseMenu(page)
  const sections = nav.locator('.enterprise-rail-list .enterprise-nav-group-trigger')
  const count = await sections.count()
  for (let index = 0; index < count; index++) {
    const section = sections.nth(index)
    if (await section.getAttribute('aria-expanded') !== 'true') await section.click()
    const destination = nav.locator('.enterprise-area-panel .enterprise-nav-item').filter({ has: page.getByText(label, { exact: true }) })
    if (await destination.count() === 1) {
      await expect(destination).toBeVisible()
      return destination
    }
  }
  throw new Error(`No menu page labelled ${label}`)
}
