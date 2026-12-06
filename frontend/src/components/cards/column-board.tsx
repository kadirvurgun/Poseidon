import { useId, type KeyboardEvent, type ReactNode } from 'react'
import { useAppLanguage } from '../../i18n'
import { cardsCopy } from './cards-copy'
import './cards.css'

// DESIGN-WAVE3-20261206 (IsPanosu.dc.html): a column board. There is no drag and drop: a card is opened with the keyboard
// or the pointer and its state changes only through the record's existing commands on its own page. Arrow keys move
// between cards (up/down in a column, left/right to the neighbouring column); Home/End go to the first/last card of the column.
export type BoardColumn<T> = { id: string; label: ReactNode; tone?: 'neutral' | 'info' | 'warning' | 'danger' | 'unknown'; items: readonly T[] }
type Props<T> = { columns: readonly BoardColumn<T>[]; itemKey: (item: T) => string; renderCard: (item: T) => ReactNode; label: string; hint?: ReactNode; emptyColumn?: ReactNode }

const focusables = 'a[href],button:not([disabled]),[tabindex="0"]'
export function ColumnBoard<T>({ columns, itemKey, renderCard, label, hint, emptyColumn }: Props<T>) {
  const [language] = useAppLanguage(), c = cardsCopy[language], id = useId()
  const onKey = (event: KeyboardEvent<HTMLDivElement>) => {
    if (!['ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight', 'Home', 'End'].includes(event.key)) return
    const card = (event.target as HTMLElement).closest<HTMLElement>('[data-board-card]')
    if (!card || !(event.target as HTMLElement).matches(focusables)) return
    const col = Number(card.dataset.col), row = Number(card.dataset.row), rtl = getComputedStyle(event.currentTarget).direction === 'rtl'
    const at = (cIndex: number, rIndex: number) => event.currentTarget.querySelector<HTMLElement>(`[data-board-card][data-col="${cIndex}"][data-row="${rIndex}"]`)
    const length = (cIndex: number) => event.currentTarget.querySelectorAll(`[data-board-card][data-col="${cIndex}"]`).length
    let target: HTMLElement | null = null
    if (event.key === 'ArrowDown') target = at(col, row + 1)
    else if (event.key === 'ArrowUp') target = at(col, row - 1)
    else if (event.key === 'Home') target = at(col, 0)
    else if (event.key === 'End') target = at(col, length(col) - 1)
    else {
      const dir = (event.key === 'ArrowRight') !== rtl ? 1 : -1
      for (let next = col + dir; next >= 0 && next < columns.length && !target; next += dir) { const n = length(next); if (n) target = at(next, Math.min(row, n - 1)) }
    }
    const focus = target?.querySelector<HTMLElement>(focusables)
    if (focus) { event.preventDefault(); focus.focus() }
  }
  return <div className="column-board" role="group" aria-label={label} aria-describedby={hint ? `${id}-hint` : undefined} onKeyDown={onKey}>
    {hint && <p id={`${id}-hint`} className="column-board-hint">{hint}</p>}
    <div className="column-board-columns">{columns.map((column, colIndex) => <section key={column.id} className="column-board-column" data-tone={column.tone ?? 'neutral'} aria-labelledby={`${id}-col-${column.id}`}>
      <h3 id={`${id}-col-${column.id}`} className="column-board-column-title"><span className="column-board-dot" aria-hidden="true"/>{column.label}<span className="column-board-count">{column.items.length}</span></h3>
      {column.items.length === 0 ? <p className="column-board-empty">{emptyColumn ?? c.boardEmptyColumn}</p>
        : <ul>{column.items.map((item, rowIndex) => <li key={itemKey(item)} className="column-board-card" data-board-card="" data-col={colIndex} data-row={rowIndex}>{renderCard(item)}</li>)}</ul>}
    </section>)}</div>
  </div>
}
