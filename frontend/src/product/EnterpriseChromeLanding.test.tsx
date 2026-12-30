import { cleanup, render, screen, waitFor } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { EnterpriseChrome } from './EnterpriseChrome'
import type { Session } from './directory-contract'
import { setRootEntry } from './enterprise-navigation'
import { menuOwner, writeHomeChoice } from './menu-prefs'
import { replaceTo } from './app-navigation'

// QA-048 (UAT 29.12.2026): one home page per person. /app opens the server's role default page (UAT5 landing) when it is a
// dashboard of Bugün; the other dashboards leave the menu and their old addresses move to the home page.
vi.mock('./app-navigation', async original => ({ ...await original<typeof import('./app-navigation')>(), replaceTo: vi.fn() }))
vi.mock('./WorkspaceContextBar', () => ({ WorkspaceContextBar: () => <div>Scoped context</div> }))
vi.mock('./WorkspaceRoleNavigation', () => ({ WorkspaceRoleNavigation: () => <div>Scoped work view</div> }))
const tenant = '10000000-0000-0000-0000-000000000001', actor = '20000000-0000-0000-0000-000000000002'
const session = { authenticated: true, canRead: true, canReadCompanies: false, canCreate: false, canSearch: false, setupRequired: false,
  tenantId: tenant, actorId: actor, tenantName: 'FICTIONAL workspace', csrfToken: 'synthetic' } as Session
const roleMenu = { destinations: [{ key: 'today', href: '/app/today' }, { key: 'command-center', href: '/app/command-center' }, { key: 'master-dashboard', href: '/app/master-dashboard' }], canSearch: false, canWriteRegulatory: false, landing: 'master-dashboard' }
const response = (value: unknown) => new Response(JSON.stringify(value), { headers: { 'Content-Type': 'application/json' } })
let menu: Record<string, unknown> = { ...roleMenu }
const mount = (onNavigate = vi.fn()) => {
  vi.stubGlobal('fetch', vi.fn(async (url: string) => String(url).includes('/me/notices') ? response({ items: [], unread: 0, more: false }) : String(url).endsWith('workspace/badges') ? response({ asOf: '2026-12-07T00:00:00Z', badges: [] }) : response(menu)))
  render(<div className="product-shell enterprise-shell"><EnterpriseChrome session={session} language="en" onLanguageChange={vi.fn()} onNavigate={onNavigate} title="Home" mainId="m" /><main id="m" /></div>)
  return onNavigate
}
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals(); vi.mocked(replaceTo).mockClear(); history.replaceState(null, '', '/'); setRootEntry(false); window.localStorage.clear(); menu = { ...roleMenu } })

it('opens the role home page once when the app starts at /app, whatever dashboard was chosen before', async () => {
  history.replaceState(null, '', '/app'); setRootEntry(true); writeHomeChoice(menuOwner(session), 'command-center')
  const go = mount()
  await waitFor(() => expect(go).toHaveBeenCalledWith('/app/master-dashboard'))
  expect(go).toHaveBeenCalledTimes(1)
})

it('shows no dashboard row and no other dashboard in the menu', async () => {
  history.replaceState(null, '', '/app/master-dashboard')
  mount()
  await waitFor(() => expect(document.querySelector('#workspace-navigation [data-page="today"]')?.getAttribute('data-navigation-key')).toBe('master-dashboard'))
  expect(screen.queryByRole('navigation', { name: 'Dashboards' })).toBeNull()
  for (const key of ['today', 'command-center']) expect(document.querySelector(`[data-navigation-key="${key}"], a[href="/app/${key}"]`), key).toBeNull()
  expect(replaceTo).not.toHaveBeenCalled()
})

it('moves an old dashboard address to the home page, and Bugün is the home page without a role dashboard', async () => {
  history.replaceState(null, '', '/app/command-center')
  mount()
  await waitFor(() => expect(replaceTo).toHaveBeenCalledWith('/app/master-dashboard'))
  cleanup(); vi.mocked(replaceTo).mockClear()
  menu = { ...roleMenu, landing: null }
  history.replaceState(null, '', '/app/command-center')
  mount()
  await waitFor(() => expect(replaceTo).toHaveBeenCalledWith('/app/today'))
})

it('stays on Bugün at /app without a role dashboard and never redirects another address', async () => {
  menu = { ...roleMenu, landing: null }
  for (const path of ['/app', '/app/audit']) {
    history.replaceState(null, '', path); setRootEntry(true)
    const go = mount()
    await new Promise(r => setTimeout(r, 50))
    expect(go, path).not.toHaveBeenCalled()
    expect(replaceTo, path).not.toHaveBeenCalled()
    cleanup()
  }
})
