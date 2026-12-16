import { fireEvent, waitFor } from '@testing-library/react'

/** The commands of one grid row, by the name of the row; the menu is closed again. */
export async function rowCommands(container: ParentNode, row: string): Promise<string[]> {
  const trigger = await waitFor(() => { const found = [...container.querySelectorAll<HTMLElement>('.entity-grid__row-actions button')].find(b => b.getAttribute('aria-label')?.includes(row)); if (!found) throw new Error(`row ${row} not found`); return found })
  fireEvent.click(trigger)
  const items = [...document.querySelectorAll('.pattern-menu__item')].map(x => x.textContent ?? '')
  fireEvent.click(trigger)
  return items
}
