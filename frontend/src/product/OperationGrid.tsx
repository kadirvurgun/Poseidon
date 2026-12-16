import { useEffect, useId, useMemo, useRef, useState, type KeyboardEvent as ReactKeyboardEvent, type ReactNode } from 'react'
import { Anchor, Search, Ship, X } from 'lucide-react'
import { EntityGrid, useGridQueryState, usePatternText, type GridColumn, type GridCommand } from '../components/patterns'
import { Button } from '../components/ui/button'
import type { Locale } from '../i18n'
import { localizedCopy, localizedText } from '../i18n/messages'
import type { VesselStatus } from './directory-contract'
import { foldMenuText } from './EnterpriseSidebarNav'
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
export type OperationRow = Readonly<{ id: string; vesselId: string; vesselCode: string; vesselName: string }>

export function OperationGrid<T extends OperationRow>({ id, label, language, rows, vessels, columns, rowLabel, truncated, onOpen, onNew, emptyText, loading, error, onRetry, allowRetiredForNew = false, extraCommands = [], onVessel, toolbar }: {
  id: string; label: string; language: Locale; rows: readonly T[]; vessels: readonly OperationVessel[]; columns: readonly GridColumn<T>[]; rowLabel: (row: T) => string
  truncated: boolean; onOpen: (row: T) => void; onNew: ((vesselId: string) => void) | null; emptyText?: string; loading?: boolean; error?: string | null; onRetry?: () => void
  allowRetiredForNew?: boolean
  /** Record commands after New and View (edit, retire …); each decides its own enabled state. */
  extraCommands?: readonly GridCommand<T>[]
  /** Set on a list of every vessel: opens the page of one vessel, with what it shows beside the list. */
  onVessel?: (vesselId: string) => void
  /** Filters of the screen, in the grid's own toolbar row (never another row above the grid). */
  toolbar?: ReactNode
}) {
  const choice = useId()
  const c = copy[language], pt = usePatternText(language)
  const [query, setQuery] = useGridQueryState()
  const [choosing, setChoosing] = useState(false)
  const writable = newRecordVessels(vessels, allowRetiredForNew)
  const retired = useMemo(() => new Set(vessels.filter(v => v.status === 'Retired').map(v => v.id)), [vessels])
  const all = useMemo<GridColumn<T>[]>(() => [
    { key: 'vessel', header: c.vessel, value: r => r.vesselId, text: r => `${r.vesselCode} · ${r.vesselName}${retired.has(r.vesselId) ? ` (${c.retired})` : ''}`,
      cell: r => `${r.vesselCode} · ${r.vesselName}${retired.has(r.vesselId) ? ` (${c.retired})` : ''}`, sortable: true,
      filter: { kind: 'select', options: vessels.map(v => ({ value: v.id, label: operationVesselLabel(v, language) })) } },
    ...columns,
  ], [c, vessels, columns, retired, language])
  const commands: GridCommand<T>[] = [
    ...(onNew ? [{ key: 'new', kind: 'new' as const, disabledReason: () => writable.length === 0 ? c.noWritable : null,
      run: () => { if (writable.length === 1) onNew(writable[0].id); else setChoosing(true) } }] : []),
    { key: 'view', kind: 'view', run: picked => onOpen(picked[0]) },
    ...extraCommands,
  ]
  const vesselChoice = onVessel && vessels.length > 1 && <div className="operation-grid__vessel"><label htmlFor={choice}>{c.vessel}</label>
    <select id={choice} value="" onChange={event => { if (event.target.value) onVessel(event.target.value) }}><option value="">{c.allVessels}</option>
      {vessels.map(v => <option key={v.id} value={v.id}>{operationVesselLabel(v, language)}</option>)}</select></div>
  return <>
    {choosing && onNew && <NewRecordVesselPicker language={language} vessels={writable} cancelLabel={pt('entity.cancel')}
      onCancel={() => setChoosing(false)} onPick={vesselId => { setChoosing(false); onNew(vesselId) }}/>}
    {truncated && <p role="note" data-state="truncated">{c.truncated.replace('{{count}}', String(rows.length))}</p>}
    <EntityGrid id={id} label={label} mode="client" columns={all} rows={rows} rowKey={r => r.id} rowLabel={rowLabel}
      query={query} onQueryChange={setQuery} commands={commands} selection="single" onOpen={onOpen} exportName={id}
      emptyText={emptyText} loading={loading} error={error ?? null} onRetry={onRetry} language={language}
      scope={vesselChoice || undefined} toolbar={toolbar}/>
  </>
}

/** More vessels than this get a filter box above the picker. */
const filterFrom = 7
/**
 * DESIGN-03 (PO 15.12.2026, "Yeni kayıt hangi gemi için?": "alt alta listelemişsin, daha iyi sun"): the vessels New may target as a
 * compact grid of cards (ship or tug icon, name, code and kind), a filter above more than six of them. A listbox: arrow keys,
 * Home and End move between the cards, Enter, Space or a click opens the new record on that vessel, Escape cancels.
 * Presentation only: the cards are exactly the writable vessels the grid computed (newRecordVessels); the filter only narrows them.
 */
export function NewRecordVesselPicker({ language, vessels, cancelLabel, onCancel, onPick }: {
  language: Locale; vessels: readonly OperationVessel[]; cancelLabel: string; onCancel: () => void; onPick: (vesselId: string) => void
}) {
  const c = copy[language], id = useId()
  const [filter, setFilter] = useState('')
  const [active, setActive] = useState(0)
  const list = useRef<HTMLDivElement>(null), filterInput = useRef<HTMLInputElement>(null)
  // Opening the picker moves focus into it: the filter when there is one, else the first vessel.
  useEffect(() => { (filterInput.current ?? list.current?.querySelector<HTMLElement>('[role="option"]'))?.focus() }, [])
  const needle = foldMenuText(filter, language)
  const shown = needle ? vessels.filter(v => foldMenuText(`${v.code} ${v.name}`, language).includes(needle)) : vessels
  const current = Math.min(active, Math.max(shown.length - 1, 0))
  const kindWord = (v: OperationVessel) => v.kind === 'Tug' ? localizedText(language, 'pairs.m_306aaabcb4e04a9f') : v.kind === 'Ship' ? localizedText(language, 'pairs.m_bb1dbfbac5d5c650') : null
  const focusAt = (index: number) => { setActive(index); list.current?.querySelectorAll<HTMLElement>('[role="option"]')[index]?.focus() }
  const keys = (event: ReactKeyboardEvent<HTMLDivElement>) => {
    const last = shown.length - 1
    if (last < 0) return
    // Columns of the grid as laid out now, so Up/Down move by one row.
    const options = list.current ? [...list.current.querySelectorAll<HTMLElement>('[role="option"]')] : []
    const columns = Math.max(1, options.filter(o => o.offsetTop === options[0]?.offsetTop).length)
    const next = event.key === 'ArrowRight' ? current + 1 : event.key === 'ArrowLeft' ? current - 1 : event.key === 'ArrowDown' ? current + columns
      : event.key === 'ArrowUp' ? current - columns : event.key === 'Home' ? 0 : event.key === 'End' ? last : null
    if (next !== null) { event.preventDefault(); focusAt(Math.min(Math.max(next, 0), last)); return }
    if (event.key === 'Enter' || event.key === ' ') { event.preventDefault(); onPick(shown[current].id) }
  }
  return <div className="vessel-picker" role="dialog" aria-labelledby={`${id}-title`} data-testid="new-record-vessel-picker"
    onKeyDown={event => { if (event.key === 'Escape' && !event.defaultPrevented) { event.preventDefault(); onCancel() } }}>
    <div className="vessel-picker__head">
      <p className="vessel-picker__title" id={`${id}-title`}>{c.newFor}</p>
      {vessels.length >= filterFrom && <label className="vessel-picker__filter"><Search aria-hidden="true"/>
        <span className="sr-only">{c.filterVessels}</span>
        <input ref={filterInput} type="search" value={filter} onKeyDown={event => { if (event.key === 'ArrowDown' && shown.length) { event.preventDefault(); focusAt(0) } }} placeholder={c.filterVessels} aria-controls={`${id}-list`} maxLength={100} onChange={event => { setFilter(event.target.value); setActive(0) }}/></label>}
      <Button size="icon-sm" variant="ghost" className="vessel-picker__close" aria-label={cancelLabel} title={cancelLabel} onClick={onCancel}><X aria-hidden="true"/></Button>
    </div>
    {shown.length === 0 ? <p className="vessel-picker__empty" role="status">{c.noVesselMatch}</p> :
      <div ref={list} id={`${id}-list`} className="vessel-picker__grid" role="listbox" aria-labelledby={`${id}-title`} onKeyDown={keys}>
        {shown.map((v, index) => { const Icon = v.kind === 'Tug' ? Anchor : Ship, kind = kindWord(v)
          return <div key={v.id} role="option" aria-selected={index === current} tabIndex={index === current ? 0 : -1} className="vessel-picker__card" data-kind={v.kind}
            aria-label={`${v.code} · ${v.name}`} aria-describedby={kind ? `${id}-${v.id}-meta` : undefined} onClick={() => onPick(v.id)} onFocus={() => setActive(index)}>
            <span className="vessel-picker__icon" aria-hidden="true"><Icon/></span>
            <span className="vessel-picker__text"><strong>{v.name}</strong><small id={`${id}-${v.id}-meta`}>{v.code}{kind ? ` · ${kind}` : ''}</small></span>
          </div> })}
      </div>}
  </div>
}
