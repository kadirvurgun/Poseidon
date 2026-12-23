import { useId, useState, type ReactNode } from 'react'
import { useInsightsCopy } from './insights-copy'
import './insights.css'

/**
 * DESIGN-D5-20261206 (Karsilastirma.dc.html): two versions side by side, field by field. The status is a word plus a mark
 * (+ added, − removed, ~ changed, = same, ? not comparable); colour only repeats it. "Not comparable" is never shown as
 * "same". Only the rows the caller computed are shown: no text diff is invented.
 */
export type DiffStatus = 'same' | 'changed' | 'added' | 'removed' | 'unknown'
export type DiffRow = Readonly<{ id: string; label: ReactNode; left: ReactNode; right: ReactNode; status: DiffStatus; attrs?: Readonly<Record<`data-${string}`, string>> }>
const marks: Record<DiffStatus, string> = { same: '=', changed: '~', added: '+', removed: '−', unknown: '?' }

export function DiffColumns({ label, fieldHeader, leftHeader, rightHeader, rows, className, toggle = true, ...props }: {
  label: string; fieldHeader: ReactNode; leftHeader: ReactNode; rightHeader: ReactNode; rows: readonly DiffRow[]; className?: string; toggle?: boolean
  'data-testid'?: string
}) {
  const k = useInsightsCopy(), id = useId(), [only, setOnly] = useState(false)
  const statusText = (s: DiffStatus) => ({ same: k.diffSame, changed: k.diffChanged, added: k.diffAdded, removed: k.diffRemoved, unknown: k.diffUnknown })[s]
  const shown = only ? rows.filter(r => r.status !== 'same') : rows
  const changed = rows.filter(r => r.status !== 'same').length
  return <div className={['diff-columns', className].filter(Boolean).join(' ')} data-testid={props['data-testid']}>
    {toggle && <div className="diff-columns-tools"><label className="diff-columns-only"><input type="checkbox" checked={only} onChange={e => setOnly(e.target.checked)}/> {k.onlyChanges}</label>
      <span className="diff-columns-count" role="status">{changed === 0 ? k.diffNone : `${k.diffChanged}: ${changed}`}</span></div>}
    {!shown.length ? <p role="status" className="diff-columns-empty">{k.diffNone}</p>
      : <div className="diff-columns-scroll" tabIndex={0} role="region" aria-labelledby={`${id}-caption`}><table className="diff-columns-table">
        <caption id={`${id}-caption`} className="sr-only">{label}</caption>
        <thead><tr><th scope="col">{fieldHeader}</th><th scope="col">{leftHeader}</th><th scope="col">{rightHeader}</th><th scope="col">{k.diffStatus}</th></tr></thead>
        <tbody>{shown.map(r => <tr key={r.id} data-diff={r.status} {...r.attrs}><th scope="row">{r.label}</th>
          <td className="diff-columns-left">{r.left}</td><td className="diff-columns-right">{r.right}</td>
          <td className="diff-columns-status"><span className="diff-columns-mark" aria-hidden="true">{marks[r.status]}</span>{statusText(r.status)}</td></tr>)}</tbody>
      </table></div>}
  </div>
}
