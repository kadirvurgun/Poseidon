import { useMemo, type ReactNode } from 'react'
import { useGridQueryState, usePatternText, type GridColumn, type GridCommand } from '../components/patterns'
import { Button } from '../components/ui/button'
import type { Locale } from '../i18n'
import { ListGrid, occurring } from './ListGrid'
import { operationCopy } from './OperationGrid'

// UX-SAFETY-GRID: the record grid of the safety screens. 64.01: a number of safety records would read as an unpublished metric, so this grid
// shows no record count; a list longer than one page has only "previous" and "next".
const pageSize = 100
export type VesselNamed = { vesselId: string; vesselCode: string; vesselName?: string }
export const vesselText = (r: VesselNamed) => r.vesselName ? `${r.vesselCode} · ${r.vesselName}` : r.vesselCode
export function SafetyRecordGrid<T extends VesselNamed>({ id, label, language, rows, columns, rowKey, rowLabel, onOpen, commands, emptyText, panel, activeKey, url = true, toolbar, scope, oneVessel = false }: {
  id: string; label: string; language: Locale; rows: readonly T[]; columns: readonly GridColumn<T>[]; rowKey: (row: T) => string; rowLabel: (row: T) => string; onOpen: (row: T) => void
  commands?: readonly GridCommand<T>[]; emptyText?: ReactNode; panel?: ReactNode; activeKey?: string | null; url?: boolean; toolbar?: ReactNode; scope?: ReactNode
  /** The page already names its one vessel: no vessel column. */ oneVessel?: boolean
}) {
  const [query, setQuery] = useGridQueryState({ url, initial: { pageSize } }), pt = usePatternText(language), pages = Math.ceil(rows.length / query.pageSize)
  const all = useMemo<GridColumn<T>[]>(() => oneVessel ? [...columns] : [{ key: 'vessel', header: operationCopy(language).vessel, value: vesselText, sortable: true, filter: occurring(rows, vesselText, v => v) }, ...columns], [rows, columns, language, oneVessel])
  return <ListGrid id={id} label={label} language={language} rows={rows} columns={all} rowKey={rowKey} rowLabel={rowLabel} onOpen={onOpen} commands={commands} emptyText={emptyText} panel={panel} activeKey={activeKey} toolbar={toolbar} scope={scope}
    query={query} onQueryChange={setQuery} footer={pages > 1 ? <nav className="technical-actions" aria-label={label}>
      <Button type="button" variant="outline" disabled={query.page <= 1} onClick={() => setQuery({ ...query, page: query.page - 1 })}>{pt('entity.previous')}</Button>
      <Button type="button" variant="outline" disabled={query.page >= pages} onClick={() => setQuery({ ...query, page: query.page + 1 })}>{pt('entity.next')}</Button></nav> : null}/>
}
/** A text column; an empty value is shown as the grid shows it ("—"). */
export const textColumn = <T,>(key: string, header: string, read: (row: T) => string | null | undefined, cell?: (row: T) => ReactNode): GridColumn<T> => ({ key, header, value: r => read(r) ?? '', ...(cell ? { cell } : {}), sortable: true })
