import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { WorkspaceSearch } from './WorkspaceSearch'

// DESIGN-SHELL-20261205 (Arama.dc.html): Ctrl+K palette filters only the authorized menu screens it is given,
// is keyboard operable (ArrowDown/ArrowUp + Enter via aria-activedescendant) and keeps record search on Enter.
const reply = (body: unknown) => ({ ok: true, status: 200, json: async () => body }) as Response
const emptyPage = { items: [], offset: 0, limit: 25, hasMore: false }
const screens = [
  { key: 'work-order-center', href: '/app/work-order-center', label: 'Work orders' },
  { key: 'tug-job-board', href: '/app/tug-job-board', label: 'Tug job board' },
  { key: 'tug-readiness', href: '/app/tug-readiness', label: 'Tug readiness' },
]
const props = (authorization: 'allowed' | 'denied' = 'allowed') => ({ authorization, grant: {}, onRetryAuthorization: vi.fn(), language: 'en' as const, onNavigate: vi.fn(), onClose: vi.fn(), screens })

describe('DESIGN-SHELL command palette', () => {
  it('lists matching authorized screens as options and opens the highlighted one with Enter', async () => {
    const fetch = vi.fn(async () => reply(emptyPage)); vi.stubGlobal('fetch', fetch)
    const callbacks = props(); const user = userEvent.setup(); render(<WorkspaceSearch {...callbacks} />)
    const input = screen.getByRole('searchbox')
    await user.type(input, 'tug')
    const list = screen.getByRole('listbox', { name: 'Screens' })
    expect(within(list).getAllByRole('option').map(option => option.textContent)).toEqual(['Tug job board', 'Tug readiness'])
    expect(input).toHaveAttribute('aria-controls', list.id)
    expect(input).not.toHaveAttribute('aria-activedescendant')
    await user.keyboard('{ArrowDown}{ArrowDown}')
    const active = screen.getByRole('option', { name: 'Tug readiness' })
    expect(active).toHaveAttribute('aria-selected', 'true')
    expect(input).toHaveAttribute('aria-activedescendant', active.id)
    await user.keyboard('{ArrowUp}')
    expect(screen.getByRole('option', { name: 'Tug job board' })).toHaveAttribute('aria-selected', 'true')
    const reads = fetch.mock.calls.length
    await user.keyboard('{Enter}')
    expect(callbacks.onNavigate).toHaveBeenCalledWith('/app/tug-job-board')
    expect(fetch.mock.calls.length).toBe(reads)
  })

  it('keeps Enter as record search when no screen is highlighted and matches Turkish-folded labels', async () => {
    const fetch = vi.fn(async () => reply(emptyPage)); vi.stubGlobal('fetch', fetch)
    const user = userEvent.setup(); render(<WorkspaceSearch {...props()} screens={[{ key: 'defects', href: '/app/defects', label: 'Arızalar' }]} />)
    await user.type(screen.getByRole('searchbox'), 'ARIZA')
    expect(screen.getByRole('option', { name: 'Arızalar' })).toBeInTheDocument()
    await user.keyboard('{Enter}')
    expect(fetch).toHaveBeenLastCalledWith('/api/v1/workspace/search?q=ARIZA&offset=0&limit=25', expect.anything())
  })

  it('offers no screens while search is not authorized and says so when nothing matches', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => reply(emptyPage)))
    const user = userEvent.setup()
    const denied = render(<WorkspaceSearch {...props('denied')} />)
    await user.type(screen.getByRole('searchbox'), 'tug')
    expect(screen.queryByRole('listbox')).not.toBeInTheDocument()
    expect(screen.queryByRole('option')).not.toBeInTheDocument()
    denied.unmount()
    render(<WorkspaceSearch {...props()} />)
    await user.type(screen.getByRole('searchbox'), 'zzz')
    expect(screen.queryByRole('listbox')).not.toBeInTheDocument()
    expect(screen.getByText('No authorized screen matches this name.')).toBeInTheDocument()
  })
})
