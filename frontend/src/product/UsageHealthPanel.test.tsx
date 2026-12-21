import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { UsageHealthPanel } from './UsageHealthPanel'
import { decodeUsageHealth, usageModules } from './usage-health-api'

// UXF-06: synthetic FICTIONAL accounts and counts only.
const a = '99999999-9999-4999-8999-000000000001', b = '99999999-9999-4999-8999-000000000002', at = '2026-12-20T08:00:00Z'
const module = (name: string, over = {}) => ({ module: name, created30: 0, changes30: 0, activeUsers30: name === 'safety_events' || name === 'ideas' ? null : 0, lastActivityAt: null, everUsed: false,
  privateActors: name === 'safety_events' || name === 'ideas', ...over })
const health = (over = {}) => ({ asOf: at, accounts: 2, activeUsers7: 1, activeUsers30: 1, signIns7: 2, signIns30: 5, created30: 3, modulesUsed30: 1, modulesNeverUsed: usageModules.length - 1, neverSignedIn: 1, hasData: true,
  modules: usageModules.map(m => m === 'tug' ? module(m, { created30: 3, changes30: 8, activeUsers30: 1, lastActivityAt: at, everUsed: true }) : module(m)),
  users: [{ accountId: a, login: 'fictional.master@example.invalid', lastSignInAt: at, lastSeenAt: at, signIns30: 5, changes30: 8, modules30: ['tug'], status: 'ACTIVE' },
    { accountId: b, login: 'fictional.chief@example.invalid', lastSignInAt: null, lastSeenAt: null, signIns30: 0, changes30: 0, modules30: [], status: 'NEVER_SIGNED_IN' }], ...over })
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
function show(reply: () => Response, language: 'en' | 'tr' = 'en') {
  const fetch = vi.fn<(url: string) => Promise<Response>>(async () => reply()); vi.stubGlobal('fetch', fetch)
  render(<UsageHealthPanel language={language}/>)
  return fetch
}
beforeEach(async () => { await changeAppLanguage('en', false) })
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks() })

describe('usage health', () => {
  it('shows server counts as tiles and the modules grid, with no invented number', async () => {
    const fetch = show(() => json(health()))
    const kpis = await screen.findByTestId('usage-kpis')
    expect(String(fetch.mock.calls[0][0])).toBe('/api/v1/usage-health')
    expect(kpis.querySelector('[data-kpi="active30"] dd')).toHaveTextContent('1')
    expect(kpis.querySelector('[data-kpi="signIns30"] dd')).toHaveTextContent('5')
    expect(kpis.querySelector('[data-kpi="neverSignedIn"] dd')).toHaveTextContent('1')
    expect(screen.queryByText(/Not enough usage data yet/)).toBeNull()
    const grid = document.querySelector('[data-grid-id="usage-modules"]') as HTMLElement
    expect(within(grid).getByText('Tug jobs')).toBeInTheDocument()
    expect(grid.querySelectorAll('[data-module-state="USED"]')).toHaveLength(1)
    // Safety reports are never counted per person.
    expect(within(grid).getAllByText('Not shown per person').length).toBeGreaterThan(0)
  })

  it('switches to the users grid with status per person', async () => {
    show(() => json(health())); const user = userEvent.setup()
    await user.click(await screen.findByRole('radio', { name: 'Users' }))
    const grid = document.querySelector('[data-grid-id="usage-users"]') as HTMLElement
    expect(within(grid).getByText('fictional.master@example.invalid')).toBeInTheDocument()
    expect(grid.querySelector('[data-user-status="NEVER_SIGNED_IN"]')).toHaveTextContent('Never signed in')
    expect(grid.querySelector('[data-user-status="ACTIVE"]')).toHaveTextContent('Active')
  })

  it('says plainly that there is no data yet instead of showing confusing text', async () => {
    show(() => json(health({ hasData: false, activeUsers7: 0, activeUsers30: 0, signIns7: 0, signIns30: 0, created30: 0, modulesUsed30: 0, modulesNeverUsed: usageModules.length,
      modules: usageModules.map(m => module(m)), users: [] })), 'tr')
    expect(await screen.findByText('Henüz yeterli kullanım verisi yok; kullanıcılar sisteme giriş yaptıkça burada görünür.', { selector: '[data-state="empty"]' })).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Kullanım sağlığı' })).toBeInTheDocument()
  })

  it('explains who may see the page when the server refuses', async () => {
    show(() => json({ code: 'permission_denied' }, 403))
    expect(await screen.findByRole('alert')).toHaveTextContent('Only company administrators who may read the audit history see usage health.')
    expect(screen.queryByRole('button', { name: 'Try again' })).toBeNull()
  })

  it('refuses an answer that names people in a private module', () => {
    expect(decodeUsageHealth(health()).users).toHaveLength(2)
    expect(() => decodeUsageHealth(health({ modules: usageModules.map(m => m === 'safety_events' ? module(m, { activeUsers30: 1 }) : module(m)) }))).toThrow()
    expect(() => decodeUsageHealth(health({ accounts: -1 }))).toThrow()
  })
})
