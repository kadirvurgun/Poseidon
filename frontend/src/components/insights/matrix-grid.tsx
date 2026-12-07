import { useId, type ReactNode } from 'react'
import { useInsightsCopy } from './insights-copy'
import './insights.css'

/**
 * DESIGN-D5-20261206 (Matris.dc.html): row × column matrix with a sticky header row and a sticky first column. Each cell has
 * a state word next to its glyph (colour never carries the meaning alone). UNKNOWN is a dashed neutral cell and is never
 * green; "none" (nothing defined) and "not applicable" are separate from unknown.
 */
export type MatrixCellState = 'value' | 'ok' | 'review' | 'missing' | 'na' | 'none' | 'unknown' | 'withheld'
export type MatrixCell = Readonly<{ state: MatrixCellState; text?: ReactNode; label?: string; onOpen?: () => void }>
export type MatrixAxis = Readonly<{ id: string; label: ReactNode; name?: string }>

const glyphs: Partial<Record<MatrixCellState, string>> = { ok: '✓', review: '◷', missing: '!', na: '○', unknown: '?', withheld: '—', none: '·' }

export function useMatrixStateText(): (state: MatrixCellState) => string {
  const k = useInsightsCopy()
  return state => ({ value: '', ok: k.cellOk, review: k.cellReview, missing: k.cellMissing, na: k.cellNa, none: k.cellNone, unknown: k.unknown, withheld: k.withheld })[state]
}

export function MatrixGrid({ caption, corner, rows, columns, cell, legend, className, ...props }: {
  caption: string; corner: ReactNode; rows: readonly MatrixAxis[]; columns: readonly MatrixAxis[]; cell: (row: MatrixAxis, column: MatrixAxis) => MatrixCell
  legend?: readonly MatrixCellState[]; className?: string; 'data-testid'?: string
}) {
  const id = useId(), stateText = useMatrixStateText()
  return <div className={['matrix-grid', className].filter(Boolean).join(' ')} data-testid={props['data-testid']}>
    {legend && legend.length > 0 && <MatrixLegend states={legend}/>}
    <div className="matrix-scroll" tabIndex={0} role="region" aria-labelledby={`${id}-caption`}>
      <table className="matrix-table">
        <caption id={`${id}-caption`} className="sr-only">{caption}</caption>
        <thead><tr><th scope="col" className="matrix-corner">{corner}</th>{columns.map(c => <th scope="col" key={c.id}>{c.label}</th>)}</tr></thead>
        <tbody>{rows.map(r => <tr key={r.id}><th scope="row">{r.label}</th>{columns.map(c => {
          const value = cell(r, c), word = stateText(value.state), glyph = glyphs[value.state]
          const content = <>{glyph && <span className="matrix-glyph" aria-hidden="true">{glyph}</span>}<span className="matrix-text">{value.text ?? word}</span>
            {value.text !== undefined && word && <span className="sr-only"> ({word})</span>}</>
          const name = value.label ?? `${r.name ?? ''} · ${c.name ?? ''}`
          return <td key={c.id} data-cell={value.state}>{value.onOpen
            ? <button type="button" className="matrix-open" aria-label={`${name}: ${typeof value.text === 'string' ? value.text : word}${value.text !== undefined && word ? ` (${word})` : ''}`} onClick={value.onOpen}>{content}</button> : content}</td>
        })}</tr>)}</tbody>
      </table>
    </div>
  </div>
}

export function MatrixLegend({ states }: { states: readonly MatrixCellState[] }) {
  const k = useInsightsCopy(), stateText = useMatrixStateText()
  return <ul className="matrix-legend" aria-label={k.legend}>{states.map(s => <li key={s} data-cell={s}><span className="matrix-legend-swatch" aria-hidden="true">{glyphs[s]}</span>{stateText(s)}</li>)}</ul>
}
