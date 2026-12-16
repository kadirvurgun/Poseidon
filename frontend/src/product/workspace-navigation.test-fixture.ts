import type { Lenses } from './workspace-lens-api'
import type { WorkspaceContext } from './workspace-context-api'
import { screen, waitFor } from '@testing-library/react'

// Synthetic server projections for existing mocked shell/form tests. New endpoint,
// wire-boundary and signed-host cases separately cover actual trusted provisioning.
export const navigationTestIdentity = { tenantId: '10000000-0000-0000-0000-000000000098', actorId: '10000000-0000-0000-0000-000000000099' }
export const navigationTestRole = '20000000-0000-0000-0000-000000000099'
export const navigationTestOtherRole = '20000000-0000-0000-0000-000000000098'
export function navigationTestWorkspace(canSearch = false, companies = true) {
  return { destinations: [
    ...(companies ? [{ key: 'companies', href: '/app/companies' }] : []),
    { key: 'fleet', href: '/app/fleet' }, { key: 'today', href: '/app/today' },
  ], canSearch, canWriteRegulatory: false }
}
export async function openNavigationTestWorkView(user: { click: (target: Element) => Promise<void> }) {
  // DESIGN-04: the role view selector is a section of the signed-in person's menu (absent for a single choice).
  await openNavigationTestUserMenu(user)
}
// DESIGN-01: My account and sign out live in the signed-in person's menu at the end of the top bar.
export async function openNavigationTestUserMenu(user: { click: (target: Element) => Promise<void> }) {
  const trigger = await waitFor(() => {
    const found = document.querySelector<HTMLButtonElement>('.user-menu__trigger')
    if (!found) throw new Error('user menu not rendered')
    return found
  })
  if (trigger.getAttribute('aria-expanded') !== 'true') await user.click(trigger)
}
// UAT2 menu v2: the fleet list is the "Fleet overview" page of the "Fleet" section; its panel opens from the rail.
export async function openNavigationTestOverview(user: { click: (target: Element) => Promise<void> }) {
  const trigger = await screen.findByRole('button', { name: /^(Fleet area|Filo alanı)$/ })
  if (trigger.getAttribute('aria-expanded') !== 'true') await user.click(trigger)
}
export function navigationTestLenses(tenantId: string, actorId: string, vesselId: string | null, canSearch = false, companies = true): Lenses {
  return { tenantId, actorId, vesselId, mode: vesselId ? 'Ship' : 'Fleet', state: 'Configured', version: 'synthetic-menu-v1', canSearch,
    lenses: [{ reference: navigationTestRole, tr: 'KURGUSAL test menüsü', en: 'FICTIONAL test menu', items: [
      ...(companies ? [{ key: 'companies', href: '/app/companies', group: 'daily' as const }] : []),
      { key: 'today', href: '/app/today' + (vesselId ? '/' + vesselId : ''), group: 'daily' },
      { key: 'fleet', href: '/app/fleet', group: 'daily' },
    ] },
    // A second role view: the selector exists only while there is a choice (DESIGN-04).
    { reference: navigationTestOtherRole, tr: 'KURGUSAL dar menü', en: 'FICTIONAL narrow menu', items: [{ key: 'fleet', href: '/app/fleet', group: 'daily' }] }] }
}
export async function navigationTestContext(tenantId: string, actorId: string, vessel: string | null): Promise<WorkspaceContext> {
  return { tenantId, actorId, roleContext: { state: 'Missing', catalogVersion: null, roles: [] },
    company: { id: tenantId, code: 'SYN-CO', name: 'Synthetic company' },
    vessel: vessel ? { id: vessel, companyId: tenantId, code: 'SYNTHETIC', name: 'Synthetic vessel', kind: 'Ship', status: 'Active' } : null }
}
