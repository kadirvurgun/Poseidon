import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { FleetSummary } from './FleetSummary'

// QA-009 (UAT 30.12.2026): an overview page without a vessel in the top bar shows a fleet summary, one row per readable vessel, each opening
// the page for that vessel. A state the screen did not read stays visibly unknown, never "ready". Synthetic FICTIONAL vessels only.
const vessel = (n: number, kind = 'Ship', status = 'Active') => ({ id: `30000000-0000-4000-8000-00000000000${n}`, code: `FIC-${100 + n}`, name: `FICTIONAL ${kind} ${n}`, kind, status })

beforeEach(() => window.history.replaceState(null, '', '/app/fic-overview'))
afterEach(() => vi.unstubAllGlobals())

describe('fleet summary', () => {
  it('lists the given vessels with their type and an unknown state, and a row opens the page for that vessel', async () => {
    const open = vi.fn(), user = userEvent.setup()
    render(<FleetSummary id="fic" language="en" vessels={[vessel(1), vessel(2, 'Tug', 'Retired')]} open={open}/>)
    expect(screen.getByRole('heading', { name: 'Fleet summary' })).toBeVisible()
    const rows = screen.getAllByRole('row').slice(1)
    expect(rows).toHaveLength(2)
    expect(rows[1].textContent).toContain('FIC-102 · FICTIONAL Tug 2 (Inactive)')
    expect(rows[1].textContent).toContain('Tug')
    const unknown = rows[0].querySelector('[data-state="UNKNOWN"]')
    expect(unknown?.textContent).toBe('Unknown · read when the vessel is opened')
    expect(screen.queryByText(/ready/i)).toBeNull()
    await user.dblClick(within(rows[0]).getAllByRole('cell')[0])
    expect(open).toHaveBeenCalledWith(vessel(1).id)
  })

  it('shows a figure the screen read and keeps a missing one unknown', () => {
    render(<FleetSummary id="fic" language="en" vessels={[vessel(1), vessel(2)]} open={() => {}}
      columns={[{ key: 'open', header: 'Open items', cell: v => v.id === vessel(1).id ? '3' : null, text: v => v.id === vessel(1).id ? '3' : null }]}/>)
    const rows = screen.getAllByRole('row').slice(1)
    expect(within(rows[0]).getByText('3')).toBeVisible()
    expect(rows[1].querySelector('[data-state="UNKNOWN"]')).not.toBeNull()
    expect(screen.queryByRole('columnheader', { name: /State on this page/ })).toBeNull()
  })

  it('reads the vessels of the reader when the screen did not, and says when there is none', async () => {
    const fetch = vi.fn(async () => new Response(JSON.stringify({ items: [], offset: 0, limit: 25, hasMore: false }), { status: 200, headers: { 'Content-Type': 'application/json' } }))
    vi.stubGlobal('fetch', fetch)
    render(<FleetSummary id="fic" language="en" open={() => {}}/>)
    await waitFor(() => expect(screen.getByText('There is no vessel you can read.')).toBeVisible())
    expect(String((fetch.mock.calls[0] as unknown[])[0])).toContain('vessels?offset=0&limit=25')
  })
})
