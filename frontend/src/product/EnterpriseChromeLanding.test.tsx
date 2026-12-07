import { render, waitFor } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { EnterpriseChrome } from './EnterpriseChrome'
import type { Session } from './directory-contract'
import { setRootEntry } from './enterprise-navigation'
import { menuOwner, writeLensChoice } from './menu-prefs'

// UAT5 role landing: a page load at the bare /app address opens the server's role default page once, unless the user saved a
// role-view choice; any other address is never redirected.
vi.mock('./WorkspaceContextBar', () => ({ WorkspaceContextBar: () => <div>Scoped context</div> }))
vi.mock('./WorkspaceRoleNavigation', () => ({ WorkspaceRoleNavigation: () => <div>Scoped work view</div> }))
const tenant = '10000000-0000-0000-0000-000000000001', actor = '20000000-0000-0000-0000-000000000002'
const session = { authenticated: true, canRead: true, canReadCompanies: false, canCreate: false, canSearch: false, setupRequired: false,
  tenantId: tenant, actorId: actor, tenantName: 'FICTIONAL workspace', csrfToken: 'synthetic' } as Session
const menu = { destinations: [{ key: 'today', href: '/app/today' }, { key: 'master-dashboard', href: '/app/master-dashboard' }], canSearch: false, canWriteRegulatory: false, landing: 'master-dashboard' }
const response = (value: unknown) => new Response(JSON.stringify(value), { headers: { 'Content-Type': 'application/json' } })
const mount = (onNavigate = vi.fn()) => {
  vi.stubGlobal('fetch', vi.fn(async (url: string) => String(url).includes('/me/notices') ? response({ items: [], unread: 0, more: false }) : String(url).endsWith('workspace/badges') ? response({ asOf: '2026-12-07T00:00:00Z', badges: [] }) : response(menu)))
  render(<div className="product-shell enterprise-shell"><EnterpriseChrome session={session} language="en" onLanguageChange={vi.fn()} onNavigate={onNavigate} title="Home" mainId="m" /><main id="m" /></div>)
  return onNavigate
}
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals(); history.replaceState(null, '', '/'); setRootEntry(false); writeLensChoice(menuOwner(session), null) })

it('opens the role default page once when the app starts at /app', async () => {
  history.replaceState(null, '', '/app'); setRootEntry(true)
  const go = mount()
  await waitFor(() => expect(go).toHaveBeenCalledWith('/app/master-dashboard'))
  expect(go).toHaveBeenCalledTimes(1)
})

it('keeps a saved role-view choice and never redirects another address', async () => {
  history.replaceState(null, '', '/app'); setRootEntry(true); writeLensChoice(menuOwner(session), 'all')
  const kept = mount()
  await new Promise(r => setTimeout(r, 50))
  expect(kept).not.toHaveBeenCalledWith('/app/master-dashboard')
  writeLensChoice(menuOwner(session), null); history.replaceState(null, '', '/app/audit'); setRootEntry(true)
  const elsewhere = vi.fn(); mount(elsewhere)
  await new Promise(r => setTimeout(r, 50))
  expect(elsewhere).not.toHaveBeenCalledWith('/app/master-dashboard')
})
