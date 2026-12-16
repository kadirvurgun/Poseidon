import { cleanup, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { EnterpriseChrome } from './EnterpriseChrome'
import type { Session } from './directory-contract'
import { setRootEntry } from './enterprise-navigation'
import { menuOwner, writeHomeChoice } from './menu-prefs'

// DESIGN-04 (PO 15.12.2026): /app is Bugün, or the dashboard this person last chose in its tab row while the server still
// projects it. The server's role default page (UAT5 landing) redirects nobody; it stands first in the row after Bugün.
vi.mock('./WorkspaceContextBar', () => ({ WorkspaceContextBar: () => <div>Scoped context</div> }))
vi.mock('./WorkspaceRoleNavigation', () => ({ WorkspaceRoleNavigation: () => <div>Scoped work view</div> }))
const tenant = '10000000-0000-0000-0000-000000000001', actor = '20000000-0000-0000-0000-000000000002'
const session = { authenticated: true, canRead: true, canReadCompanies: false, canCreate: false, canSearch: false, setupRequired: false,
  tenantId: tenant, actorId: actor, tenantName: 'FICTIONAL workspace', csrfToken: 'synthetic' } as Session
const menu = { destinations: [{ key: 'today', href: '/app/today' }, { key: 'command-center', href: '/app/command-center' }, { key: 'master-dashboard', href: '/app/master-dashboard' }], canSearch: false, canWriteRegulatory: false, landing: 'master-dashboard' }
const response = (value: unknown) => new Response(JSON.stringify(value), { headers: { 'Content-Type': 'application/json' } })
const mount = (onNavigate = vi.fn()) => {
  vi.stubGlobal('fetch', vi.fn(async (url: string) => String(url).includes('/me/notices') ? response({ items: [], unread: 0, more: false }) : String(url).endsWith('workspace/badges') ? response({ asOf: '2026-12-07T00:00:00Z', badges: [] }) : response(menu)))
  render(<div className="product-shell enterprise-shell"><EnterpriseChrome session={session} language="en" onLanguageChange={vi.fn()} onNavigate={onNavigate} title="Home" mainId="m" /><main id="m" /></div>)
  return onNavigate
}
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals(); history.replaceState(null, '', '/'); setRootEntry(false); window.localStorage.clear() })

it('opens the last chosen dashboard once when the app starts at /app', async () => {
  history.replaceState(null, '', '/app'); setRootEntry(true); writeHomeChoice(menuOwner(session), 'command-center')
  const go = mount()
  await waitFor(() => expect(go).toHaveBeenCalledWith('/app/command-center'))
  expect(go).toHaveBeenCalledTimes(1)
})

it('stays on Bugün without a choice, with the role dashboard first in the row', async () => {
  history.replaceState(null, '', '/app'); setRootEntry(true)
  const go = mount()
  const row = await screen.findByRole('navigation', { name: 'Dashboards' })
  expect(within(row).getAllByRole('link').map(link => link.getAttribute('href'))).toEqual(['/app/today', '/app/master-dashboard', '/app/command-center'])
  await new Promise(r => setTimeout(r, 50))
  expect(go).not.toHaveBeenCalled()
})

it('ignores a remembered dashboard the server no longer projects, or a key that is no dashboard, and never redirects another address', async () => {
  for (const [path, choice] of [['/app', 'dpa-dashboard'], ['/app', 'audit'], ['/app/audit', 'command-center']]) {
    history.replaceState(null, '', path); setRootEntry(true); writeHomeChoice(menuOwner(session), choice)
    const go = mount()
    await new Promise(r => setTimeout(r, 50))
    expect(go, path + ' ' + choice).not.toHaveBeenCalled()
    cleanup()
  }
})
