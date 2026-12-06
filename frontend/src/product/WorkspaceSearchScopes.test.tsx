import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { WorkspaceSearch } from './WorkspaceSearch'
import { clearRecentScreens, readRecentScreens, recentScreensStorageKey, rememberRecentScreen } from './recent-screens'

// DESIGN-D4 (Arama.dc.html): scope chips only for the kinds the workspace search API returns (screens, ships and tugs; no
// people or commands), and "recently used" screens kept on this device as screen keys only.
afterEach(() => window.localStorage.clear())
const reply = (body: unknown) => ({ ok: true, status: 200, json: async () => body }) as Response
const ship = '0a000000-0000-4000-8000-00000000000a', tug = '0b000000-0000-4000-8000-00000000000b'
const page = { items: [
  { key: 'defects', href: '/app/defects', label: 'Defects', kind: 'Destination' },
  { key: ship, href: `/app/fleet/${ship}`, label: 'MV Atlas', kind: 'Ship' },
  { key: tug, href: `/app/fleet/${tug}`, label: 'Korfez 1', kind: 'Tug' },
], offset: 0, limit: 25, hasMore: false }
const screens = [
  { key: 'work-order-center', href: '/app/work-order-center', label: 'Work orders' },
  { key: 'defects', href: '/app/defects', label: 'Defects' },
]
const props = () => ({ authorization: 'allowed' as const, grant: {}, onRetryAuthorization: vi.fn(), language: 'en' as const, onNavigate: vi.fn(), onClose: vi.fn(), screens })

describe('DESIGN-D4 search scopes', () => {
  it('offers only All, Screens and Ships and tugs, and filters screens and server results by kind', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => reply(page)))
    const user = userEvent.setup(); render(<WorkspaceSearch {...props()} />)
    const chips = screen.getByRole('group', { name: 'Search scope' })
    expect(within(chips).getAllByRole('button').map(button => button.textContent)).toEqual(['All', 'Screens', 'Ships and tugs'])
    expect(within(chips).getByRole('button', { name: 'All' })).toHaveAttribute('aria-pressed', 'true')
    expect(screen.queryByRole('button', { name: /people|person|command/i })).not.toBeInTheDocument()
    await user.type(screen.getByRole('searchbox'), 'o')
    await screen.findByRole('link', { name: /MV Atlas/ })
    expect(screen.getByRole('listbox', { name: 'Screens' })).toBeInTheDocument()
    expect(screen.getAllByRole('link').map(link => link.textContent?.trim())).toEqual([expect.stringMatching(/^Defects/), 'MV Atlas · Ship', 'Korfez 1 · Tug'])

    await user.click(within(chips).getByRole('button', { name: 'Ships and tugs' }))
    expect(within(chips).getByRole('button', { name: 'Ships and tugs' })).toHaveAttribute('aria-pressed', 'true')
    expect(screen.queryByRole('listbox')).not.toBeInTheDocument()
    expect(screen.getAllByRole('link').map(link => link.textContent?.trim())).toEqual(['MV Atlas · Ship', 'Korfez 1 · Tug'])

    await user.click(within(chips).getByRole('button', { name: 'Screens' }))
    expect(screen.getByRole('listbox', { name: 'Screens' })).toBeInTheDocument()
    expect(screen.getAllByRole('link').map(link => link.textContent?.trim())).toEqual([expect.stringMatching(/^Defects/)])
  })

  it('shows recently used screens of this device only while they are authorized, opens them with the keyboard and clears them', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => reply({ items: [], offset: 0, limit: 25, hasMore: false })))
    rememberRecentScreen('defects'); rememberRecentScreen('user-admin'); rememberRecentScreen('work-order-center')
    // Only screen keys are stored: no labels, records, people, queries or user identity.
    expect(JSON.parse(window.localStorage.getItem(recentScreensStorageKey)!)).toEqual(['work-order-center', 'user-admin', 'defects'])
    const callbacks = props(), user = userEvent.setup(); render(<WorkspaceSearch {...callbacks} />)
    const list = screen.getByRole('listbox', { name: 'Recently used' })
    // user-admin is not among this caller's screens: it is neither shown nor counted.
    expect(within(list).getAllByRole('option').map(option => option.textContent)).toEqual(['Work orders', 'Defects'])
    expect(list).toHaveAccessibleDescription('Kept on this device only; only the screen is stored.')
    await user.click(screen.getByRole('searchbox'))
    await user.keyboard('{ArrowDown}{ArrowDown}{Enter}')
    expect(callbacks.onNavigate).toHaveBeenCalledWith('/app/defects')
    await user.click(screen.getByRole('button', { name: 'Clear list' }))
    expect(screen.queryByRole('listbox', { name: 'Recently used' })).not.toBeInTheDocument()
    expect(readRecentScreens()).toEqual([])
  })

  it('keeps at most six valid keys, newest first, and ignores malformed storage', () => {
    for (const key of ['a', 'b', 'c', 'd', 'e', 'f', 'g', 'b']) rememberRecentScreen(key)
    expect(readRecentScreens()).toEqual(['b', 'g', 'f', 'e', 'd', 'c'])
    rememberRecentScreen('Not A Key!')
    expect(readRecentScreens()).toHaveLength(6)
    window.localStorage.setItem(recentScreensStorageKey, '{"x":1}')
    expect(readRecentScreens()).toEqual([])
    window.localStorage.setItem(recentScreensStorageKey, '["defects", 3, "../x"]')
    expect(readRecentScreens()).toEqual(['defects'])
    clearRecentScreens()
    expect(window.localStorage.getItem(recentScreensStorageKey)).toBeNull()
  })
})
