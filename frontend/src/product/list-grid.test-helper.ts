import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'

// The standard record grid in component tests: its data rows and the row action menu.
export const gridRows = () => [...document.querySelectorAll<HTMLTableRowElement>('tr[data-row-key]')]
export async function gridRow(text: string | RegExp) {
  return await waitFor(() => { const row = gridRows().find(r => typeof text === 'string' ? r.textContent!.includes(text) : text.test(r.textContent!)); if (!row) throw new Error(`no grid row with ${text}`); return row })
}
/** Opens the action menu of a row. */
export async function rowMenu(row: HTMLElement) {
  const own = within(row).queryByRole('list')
  if (!own) await userEvent.click(row.querySelector<HTMLElement>('.entity-grid__row-actions button')!)
  return await waitFor(() => { const menu = screen.getAllByRole('list').find(x => x.classList.contains('pattern-menu')); if (!menu) throw new Error('no row menu'); return menu })
}
export const rowActions = async (row: HTMLElement) => within(await rowMenu(row)).getAllByRole('button').map(b => b.textContent)
export async function rowAction(row: HTMLElement, name: string) { await userEvent.click(within(await rowMenu(row)).getByRole('button', { name })) }
/**
 * QA-027: a wide grid starts with six columns and keeps the rest in the column chooser. A test that reads a column the
 * reader has to show first ticks every column in the chooser of each grid on the page (as a reader would) and closes it.
 */
export async function showAllColumns(scope: ParentNode = document) {
  await waitFor(() => { if (!scope.querySelector('.entity-grid')) throw new Error('no grid') })
  for (const grid of scope.querySelectorAll<HTMLElement>('.entity-grid')) {
    const trigger = grid.querySelector<HTMLButtonElement>('.data-table__options .pattern-popover__trigger')
    if (!trigger) continue
    if (trigger.getAttribute('aria-expanded') !== 'true') fireEvent.click(trigger)
    for (const box of [...grid.querySelectorAll<HTMLInputElement>('.entity-grid__columns input[type="checkbox"]')]) if (!box.checked) fireEvent.click(box)
    fireEvent.click(trigger)
  }
}
