import { useId, useMemo, useState, type ReactNode } from 'react'
import { EntityGrid, useGridQueryState, type GridColumn, type GridCommand } from '../components/patterns'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import type { VesselStatus } from './directory-contract'
import { activeVessel } from './vessel-context-store'
import { VesselPicker, VesselPickerPanel } from './VesselPicker'
import { openNewRecord } from './new-record-vessel'
import { NewRecordStart } from './NewRecordVessel'
import './operation-grid.css'

// OP-01 (docs/analysis/product-ux-gap-20261211.md §2.2): an operation page opens on its records across every vessel the reader
// can see, with a vessel column and filter. New asks for the vessel first (only vessels the server says the reader may write on)
// and then opens that vessel's form; the record view stays the module's own vessel page.
// B1: a Retired ("Pasif") vessel is marked in the filter and the vessel column and is never offered for New; its history stays listed.
const copy = localizedCopy('OperationGrid_tsx_copy')
export const operationCopy = (language: Locale) => copy[language]
export type OperationVessel = Readonly<{ id: string; code: string; name: string; canWrite: boolean; status: VesselStatus | string
  /** Ship or Tug when the fleet read carries it (the picker shows the matching icon and word). */
  kind?: string }>
/** The vessels New may target: the server's create predicate AND an active vessel (a retired one takes no new record). */
// Incident reporting (safety events) passes allowRetired: ISM Code 9 reporting is never blocked by the vessel status (the server guard
// does not cover it either).
export const newRecordVessels = <V extends OperationVessel>(vessels: readonly V[], allowRetired = false): V[] => vessels.filter(v => v.canWrite && (allowRetired || v.status === 'Active'))
export const operationVesselLabel = (v: Pick<OperationVessel, 'code' | 'name' | 'status'>, language: Locale) =>
  `${v.code} · ${v.name}${v.status === 'Retired' ? ` (${copy[language].retired})` : ''}`
/**
 * QA-007: the vessel New opens without asking: the working vessel of the top bar when New may target it, else the only vessel New may
 * target, else none (then the reader picks). Never a vessel outside `writable`, which is the server's create predicate.
 */
export function defaultNewVessel(writable: readonly Pick<OperationVessel, 'id'>[]): string | null {
  const working = activeVessel()?.vessel
  const match = working ? writable.find(v => v.id.toLowerCase() === working) : undefined
  return match?.id ?? (writable.length === 1 ? writable[0].id : null)
}
export type OperationRow = Readonly<{ id: string; vesselId: string; vesselCode: string; vesselName: string }>

export function OperationGrid<T extends OperationRow>({ id, label, language, rows, vessels, columns, rowLabel, truncated, onOpen, onNew, emptyText, loading, error, onRetry, allowRetiredForNew = false, extraCommands = [], toolbar }: {
  id: string; label: string; language: Locale; rows: readonly T[]; vessels: readonly OperationVessel[]; columns: readonly GridColumn<T>[]; rowLabel: (row: T) => string
  truncated: boolean; onOpen: (row: T) => void; onNew: ((vesselId: string) => void) | null; emptyText?: string; loading?: boolean; error?: string | null; onRetry?: () => void
  allowRetiredForNew?: boolean
  /** Record commands after New and View (edit, retire …); each decides its own enabled state. */
  extraCommands?: readonly GridCommand<T>[]
  /** QA-054: no longer used to leave the list; the vessel filter of the toolbar narrows the list in place and keeps the other filters. */
  onVessel?: (vesselId: string) => void
  /** Filters of the screen, in the grid's own toolbar row (never another row above the grid). */
  toolbar?: ReactNode
}) {
  const choice = useId()
  const c = copy[language]
  const [query, setQuery] = useGridQueryState()
  const [choosing, setChoosing] = useState(false)
  const writable = newRecordVessels(vessels, allowRetiredForNew)
  const retired = useMemo(() => new Set(vessels.filter(v => v.status === 'Retired').map(v => v.id)), [vessels])
  const all = useMemo<GridColumn<T>[]>(() => [
    { key: 'vessel', header: c.vessel, value: r => r.vesselId, text: r => `${r.vesselCode} · ${r.vesselName}${retired.has(r.vesselId) ? ` (${c.retired})` : ''}`,
      cell: r => `${r.vesselCode} · ${r.vesselName}${retired.has(r.vesselId) ? ` (${c.retired})` : ''}`, sortable: true,
      // QA-008: the vessel is chosen once, with the picker of the toolbar; the column filter row leaves it out.
      filter: { kind: 'select', scoped: true, options: vessels.map(v => ({ value: v.id, label: operationVesselLabel(v, language) })) } },
    ...columns,
  ], [c, vessels, columns, retired, language])
  const commands: GridCommand<T>[] = [
    ...(onNew ? [{ key: 'new', kind: 'new' as const, disabledReason: () => writable.length === 0 ? c.noWritable : null,
      run: () => { const vessel = defaultNewVessel(writable); if (vessel) openNewRecord(writable, vessel, onNew); else setChoosing(true) } }] : []),
    { key: 'view', kind: 'view', run: picked => onOpen(picked[0]) },
    ...extraCommands,
  ]
  // QA-054: choosing a vessel filters this list where it stands (the grid query of the address); it never opens another page.
  const filtered = query.filters.vessel || null
  const pickVessel = (vessel: string | null) => {
    const filters = { ...query.filters }
    if (vessel) filters.vessel = vessel; else delete filters.vessel
    setQuery({ ...query, filters, page: 1 })
  }
  const vesselChoice = vessels.length > 1 && <VesselPicker id={choice} language={language} vessels={vessels} value={filtered} onChange={pickVessel}/>
  return <>
    {/* QA-007 (UAT 30.12.2026): no vessel can be taken without asking: the new record form opens with an empty, required vessel field. */}
    {choosing && onNew ? <NewRecordStart language={language} vessels={writable} onCancel={() => setChoosing(false)}
      onPick={vesselId => { setChoosing(false); openNewRecord(writable, vesselId, onNew) }}/> : <>
    {truncated && <p role="note" data-state="truncated">{c.truncated.replace('{{count}}', String(rows.length))}</p>}
    <EntityGrid id={id} label={label} mode="client" columns={all} rows={rows} rowKey={r => r.id} rowLabel={rowLabel}
      query={query} onQueryChange={setQuery} commands={commands} selection="single" onOpen={onOpen} exportName={id}
      emptyText={emptyText} loading={loading} error={error ?? null} onRetry={onRetry} language={language}
      scope={vesselChoice || undefined} toolbar={toolbar}/></>}
  </>
}

/**
 * QA-007 (UAT 29.12.2026): New no longer opens a box of vessel cards above the grid. It opens the form of the working vessel of the top bar
 * (or of the only vessel New may target) at once; only when neither exists does this small searchable panel float over the top of the grid.
 * Presentation only: the rows are exactly the writable vessels the grid computed (newRecordVessels); the search only narrows them.
 */
export function NewRecordVesselPicker({ language, vessels, onCancel, onPick }: {
  language: Locale; vessels: readonly OperationVessel[]; cancelLabel?: string; onCancel: () => void; onPick: (vesselId: string) => void
}) {
  return <div className="vessel-picker-anchor"><div className="vessel-picker-popover">
    <VesselPickerPanel language={language} vessels={vessels} title={copy[language].newFor} testId="new-record-vessel-picker" onCancel={onCancel} onPick={id => { if (id) onPick(id) }}/>
  </div></div>
}
