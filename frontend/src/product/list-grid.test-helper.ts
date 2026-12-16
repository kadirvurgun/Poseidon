import { screen, waitFor, within } from '@testing-library/react'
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
