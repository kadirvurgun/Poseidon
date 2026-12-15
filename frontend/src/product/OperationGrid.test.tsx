import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { NewRecordVesselPicker, OperationGrid, type OperationVessel } from './OperationGrid'

// DESIGN-03 (PO 15.12.2026): "Yeni kayıt hangi gemi için?" is a grid of vessel cards (listbox), not a column of links.
// Synthetic FICTIONAL vessels only.
const vessel = (n: number, kind: 'Ship' | 'Tug' = 'Ship', extra: Partial<OperationVessel> = {}): OperationVessel =>
  ({ id: `30000000-0000-4000-8000-00000000000${n}`, code: `FIC-${100 + n}`, name: `FICTIONAL ${kind} ${n}`, canWrite: true, status: 'Active', kind, ...extra })

describe('new record vessel picker', () => {
  it('offers only writable active vessels, as cards with their kind, and opens New on the chosen one', async () => {
    const onNew = vi.fn(), user = userEvent.setup()
    render(<OperationGrid id="fic-grid" label="FICTIONAL records" language="en" rows={[]} truncated={false} onOpen={() => {}} onNew={onNew} rowLabel={() => ''} columns={[]}
      vessels={[vessel(1), vessel(2, 'Tug'), vessel(3, 'Ship', { canWrite: false }), vessel(4, 'Ship', { status: 'Retired' })]}/>)
    await user.click(screen.getByRole('button', { name: /new/i }))
    const picker = screen.getByRole('dialog', { name: 'Which vessel is the new record for?' })
    const options = within(picker).getAllByRole('option')
    expect(options.map(o => o.getAttribute('aria-label'))).toEqual(['FIC-101 · FICTIONAL Ship 1', 'FIC-102 · FICTIONAL Tug 2'])
    expect(options[1].textContent).toContain('FIC-102 · Tug')
    // Six or fewer vessels need no filter.
    expect(within(picker).queryByRole('searchbox')).toBeNull()
    await user.click(options[1])
    expect(onNew).toHaveBeenCalledWith(vessel(2).id)
    expect(screen.queryByRole('dialog')).toBeNull()
  })

  it('filters more than six vessels and moves through the cards with the keyboard', async () => {
    const onPick = vi.fn(), onCancel = vi.fn(), user = userEvent.setup()
    const fleet = Array.from({ length: 8 }, (_, i) => vessel(i + 1, i % 3 ? 'Ship' : 'Tug'))
    render(<NewRecordVesselPicker language="en" vessels={fleet} cancelLabel="Cancel" onCancel={onCancel} onPick={onPick}/>)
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
    expect(document.activeElement?.getAttribute('aria-selected')).toBe('true')
    await user.keyboard('{Enter}')
    expect(onPick).toHaveBeenCalledWith(vessel(7).id)
    await user.keyboard('{Escape}')
    expect(onCancel).toHaveBeenCalledTimes(1)
  })
})
