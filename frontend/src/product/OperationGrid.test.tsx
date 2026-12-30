import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { NewRecordVesselPicker, OperationGrid, type OperationRow, type OperationVessel } from './OperationGrid'
import { forgetVessel, rememberVessel, setVesselOwner } from './vessel-context-store'

// QA-007/QA-008/QA-054 (UAT 29.12.2026): New opens the form of the top bar's working vessel (or the only writable vessel) without a box of
// vessel cards; otherwise a small searchable panel floats over the grid. The vessel filter is one searchable picker that narrows the list
// in place. Synthetic FICTIONAL vessels only.
const vessel = (n: number, kind: 'Ship' | 'Tug' = 'Ship', extra: Partial<OperationVessel> = {}): OperationVessel =>
  ({ id: `30000000-0000-4000-8000-00000000000${n}`, code: `FIC-${100 + n}`, name: `FICTIONAL ${kind} ${n}`, canWrite: true, status: 'Active', kind, ...extra })
const tenant = '30000000-0000-4000-8000-0000000000a1', actor = '30000000-0000-4000-8000-0000000000a2'
const fleet = [vessel(1), vessel(2, 'Tug'), vessel(3, 'Ship', { canWrite: false }), vessel(4, 'Ship', { status: 'Retired' })]
const grid = (onNew: (id: string) => void, vessels: readonly OperationVessel[] = fleet, rows: readonly OperationRow[] = [], onVessel?: (id: string) => void) =>
  render(<OperationGrid id="fic-grid" label="FICTIONAL records" language="en" rows={rows} truncated={false} onOpen={() => {}} onNew={onNew} rowLabel={r => r.id} columns={[]}
    vessels={vessels} onVessel={onVessel}/>)

// The grid shows New in its toolbar (and again in the bottom bar of a phone): the first one is the toolbar's.
const newButton = () => screen.getAllByRole('button', { name: /^new$/i })[0]

beforeEach(() => { window.history.replaceState(null, '', '/app/fic-grid'); setVesselOwner(tenant, actor) })
afterEach(() => { forgetVessel(); setVesselOwner(null, null); window.sessionStorage.clear() })

describe('New on a grid of every vessel', () => {
  it('opens the form of the top bar working vessel at once when New may target it', async () => {
    rememberVessel(tenant, actor, vessel(2).id, 'Tug')
    const onNew = vi.fn(), user = userEvent.setup()
    grid(onNew)
    await user.click(newButton())
    expect(onNew).toHaveBeenCalledWith(vessel(2).id)
    expect(screen.queryByRole('dialog')).toBeNull()
  })

  it('never uses a working vessel New may not target, nor one kept for another person', async () => {
    const onNew = vi.fn(), user = userEvent.setup()
    rememberVessel(tenant, actor, vessel(3).id, 'Ship')
    const view = grid(onNew)
    await user.click(newButton())
    expect(onNew).not.toHaveBeenCalled()
    expect(screen.getByRole('form', { name: 'New record' })).toBeVisible()
    view.unmount()
    rememberVessel('30000000-0000-4000-8000-0000000000b1', actor, vessel(1).id, 'Ship')
    grid(onNew)
    await user.click(newButton())
    expect(onNew).not.toHaveBeenCalled()
  })

  it('opens the only writable vessel at once', async () => {
    const onNew = vi.fn(), user = userEvent.setup()
    grid(onNew, [vessel(1), vessel(3, 'Ship', { canWrite: false })])
    await user.click(newButton())
    expect(onNew).toHaveBeenCalledWith(vessel(1).id)
  })

  it('without a working vessel opens the new record form with an empty required vessel field, never a box of cards', async () => {
    const onNew = vi.fn(), user = userEvent.setup()
    grid(onNew)
    await user.click(newButton())
    const form = screen.getByRole('form', { name: 'New record' })
    expect(screen.queryByRole('grid')).toBeNull()
    expect(form.querySelector('.vessel-picker__card')).toBeNull()
    const field = within(form).getByRole('button', { name: /^Vessel ?\(required\)/ })
    expect(field.textContent).toContain('Choose a vessel')
    // Continue without a vessel picks nothing and names the field.
    await user.click(within(form).getByRole('button', { name: 'Continue' }))
    expect(onNew).not.toHaveBeenCalled()
    expect(field.getAttribute('aria-invalid')).toBe('true')
    expect(screen.getByText('! Choose the vessel of the record.')).toBeVisible()
    await user.click(field)
    const options = within(screen.getByRole('dialog', { name: 'Vessel' })).getAllByRole('option')
    expect(options.map(o => o.getAttribute('aria-label'))).toEqual(['FIC-101 · FICTIONAL Ship 1', 'FIC-102 · FICTIONAL Tug 2'])
    expect(options[1].textContent).toContain('FIC-102 · Tug')
    await user.click(options[1])
    expect(onNew).toHaveBeenCalledWith(vessel(2).id)
  })

  it('Cancel of the new record form goes back to the grid', async () => {
    const onNew = vi.fn(), user = userEvent.setup()
    grid(onNew)
    await user.click(newButton())
    await user.click(screen.getByRole('button', { name: 'Cancel' }))
    expect(screen.queryByRole('form', { name: 'New record' })).toBeNull()
    expect(onNew).not.toHaveBeenCalled()
  })

  it('searches the vessels and moves through them with the keyboard', async () => {
    const onPick = vi.fn(), onCancel = vi.fn(), user = userEvent.setup()
    const many = Array.from({ length: 8 }, (_, i) => vessel(i + 1, i % 3 ? 'Ship' : 'Tug'))
    render(<NewRecordVesselPicker language="en" vessels={many} onCancel={onCancel} onPick={onPick}/>)
    const filter = screen.getByRole('searchbox', { name: 'Filter vessels and tugs' })
    expect(document.activeElement).toBe(filter)
    await user.type(filter, 'fic-10 tug 4')
    expect(screen.getByRole('status').textContent).toBe('No vessel matches the filter.')
    await user.clear(filter)
    await user.type(filter, 'tug')
    expect(screen.getAllByRole('option').map(o => o.getAttribute('aria-label'))).toEqual(['FIC-101 · FICTIONAL Tug 1', 'FIC-104 · FICTIONAL Tug 4', 'FIC-107 · FICTIONAL Tug 7'])
    await user.keyboard('{ArrowDown}')
    expect(document.activeElement?.getAttribute('aria-label')).toBe('FIC-101 · FICTIONAL Tug 1')
    await user.keyboard('{End}')
    expect(document.activeElement?.getAttribute('aria-label')).toBe('FIC-107 · FICTIONAL Tug 7')
    await user.keyboard('{Enter}')
    expect(onPick).toHaveBeenCalledWith(vessel(7).id)
    await user.keyboard('{Escape}')
    expect(onCancel).toHaveBeenCalledTimes(1)
  })
})

describe('vessel filter of a grid of every vessel', () => {
  const rows: OperationRow[] = [
    { id: 'r1', vesselId: vessel(1).id, vesselCode: 'FIC-101', vesselName: 'FICTIONAL Ship 1' },
    { id: 'r2', vesselId: vessel(2).id, vesselCode: 'FIC-102', vesselName: 'FICTIONAL Tug 2' },
  ]
  it('narrows the list in place, keeps the other filters and never opens a vessel page', async () => {
    window.history.replaceState(null, '', '/app/fic-grid?q=FIC')
    const onVessel = vi.fn(), user = userEvent.setup()
    grid(vi.fn(), fleet, rows, onVessel)
    expect(screen.getAllByRole('row', { name: /r[12]/ })).toHaveLength(2)
    await user.click(screen.getByRole('button', { name: 'Vessel', expanded: false }))
    const panel = screen.getByRole('dialog', { name: 'Vessel' })
    await user.type(within(panel).getByRole('searchbox'), 'tug')
    await user.click(within(panel).getByRole('option', { name: 'FIC-102 · FICTIONAL Tug 2' }))
    expect(onVessel).not.toHaveBeenCalled()
    expect(window.location.pathname).toBe('/app/fic-grid')
    expect(screen.getAllByRole('row', { name: /r[12]/ }).map(r => r.getAttribute('aria-label') ?? r.textContent)).toHaveLength(1)
    expect(screen.queryByRole('row', { name: /r1/ })).toBeNull()
    const query = new URLSearchParams(window.location.search)
    expect(query.get('q')).toBe('FIC')
    expect([...query.values()]).toContain(vessel(2).id)
    expect(screen.getByRole('button', { name: 'Vessel', expanded: false })).toHaveTextContent('FIC-102 · FICTIONAL Tug 2')
    await user.click(screen.getByRole('button', { name: 'Vessel', expanded: false }))
    await user.click(within(screen.getByRole('dialog', { name: 'Vessel' })).getByRole('option', { name: 'All vessels' }))
    expect(screen.getAllByRole('row', { name: /r[12]/ })).toHaveLength(2)
  })
})
