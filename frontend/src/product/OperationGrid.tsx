import { useMemo, useState } from 'react'
import { EntityGrid, useGridQueryState, usePatternText, type GridColumn, type GridCommand } from '../components/patterns'
import { Button } from '../components/ui/button'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import type { VesselStatus } from './directory-contract'

// OP-01 (docs/analysis/product-ux-gap-20261211.md §2.2): an operation page opens on its records across every vessel the reader
// can see, with a vessel column and filter. New asks for the vessel first (only vessels the server says the reader may write on)
// and then opens that vessel's form; the record view stays the module's own vessel page.
// B1: a Retired ("Pasif") vessel is marked in the filter and the vessel column and is never offered for New; its history stays listed.
const copy = localizedCopy('OperationGrid_tsx_copy')
export const operationCopy = (language: Locale) => copy[language]
export type OperationVessel = Readonly<{ id: string; code: string; name: string; canWrite: boolean; status: VesselStatus | string }>
/** The vessels New may target: the server's create predicate AND an active vessel (a retired one takes no new record). */
// Incident reporting (safety events) passes allowRetired: ISM Code 9 reporting is never blocked by the vessel status (the server guard
// does not cover it either).
export const newRecordVessels = <V extends OperationVessel>(vessels: readonly V[], allowRetired = false): V[] => vessels.filter(v => v.canWrite && (allowRetired || v.status === 'Active'))
export const operationVesselLabel = (v: Pick<OperationVessel, 'code' | 'name' | 'status'>, language: Locale) =>
  `${v.code} · ${v.name}${v.status === 'Retired' ? ` (${copy[language].retired})` : ''}`
export type OperationRow = Readonly<{ id: string; vesselId: string; vesselCode: string; vesselName: string }>

export function OperationGrid<T extends OperationRow>({ id, label, language, rows, vessels, columns, rowLabel, truncated, onOpen, onNew, emptyText, loading, error, onRetry, allowRetiredForNew = false, extraCommands = [] }: {
  id: string; label: string; language: Locale; rows: readonly T[]; vessels: readonly OperationVessel[]; columns: readonly GridColumn<T>[]; rowLabel: (row: T) => string
  truncated: boolean; onOpen: (row: T) => void; onNew: ((vesselId: string) => void) | null; emptyText?: string; loading?: boolean; error?: string | null; onRetry?: () => void
  allowRetiredForNew?: boolean
  /** Record commands after New and View (edit, retire …); each decides its own enabled state. */
  extraCommands?: readonly GridCommand<T>[]
}) {
  const c = copy[language], pt = usePatternText(language)
  const [query, setQuery] = useGridQueryState()
  const [choosing, setChoosing] = useState(false)
  const writable = newRecordVessels(vessels, allowRetiredForNew)
  const retired = useMemo(() => new Set(vessels.filter(v => v.status === 'Retired').map(v => v.id)), [vessels])
  const all = useMemo<GridColumn<T>[]>(() => [
    { key: 'vessel', header: c.vessel, value: r => r.vesselId, cell: r => `${r.vesselCode} · ${r.vesselName}${retired.has(r.vesselId) ? ` (${c.retired})` : ''}`, sortable: true,
      filter: { kind: 'select', options: vessels.map(v => ({ value: v.id, label: operationVesselLabel(v, language) })) } },
    ...columns,
  ], [c, vessels, columns, retired, language])
  const commands: GridCommand<T>[] = [
    ...(onNew ? [{ key: 'new', kind: 'new' as const, disabledReason: () => writable.length === 0 ? c.noWritable : null,
      run: () => { if (writable.length === 1) onNew(writable[0].id); else setChoosing(true) } }] : []),
    { key: 'view', kind: 'view', run: picked => onOpen(picked[0]) },
    ...extraCommands,
  ]
  return <>
    {choosing && onNew && <div className="entity-grid__confirm" role="dialog" aria-label={c.newFor}>
      <p>{c.newFor}</p>
      <ul className="technical-list">{writable.map(v => <li key={v.id}><Button variant="link" onClick={() => { setChoosing(false); onNew(v.id) }}>{v.code} · {v.name}</Button></li>)}</ul>
      <Button size="sm" variant="outline" onClick={() => setChoosing(false)}>{pt('entity.cancel')}</Button>
    </div>}
    {truncated && <p role="note" data-state="truncated">{c.truncated.replace('{{count}}', String(rows.length))}</p>}
    <EntityGrid id={id} label={label} mode="client" columns={all} rows={rows} rowKey={r => r.id} rowLabel={rowLabel}
      query={query} onQueryChange={setQuery} commands={commands} selection="single" onOpen={onOpen} exportName={id}
      emptyText={emptyText} loading={loading} error={error ?? null} onRetry={onRetry} language={language}/>
  </>
}
