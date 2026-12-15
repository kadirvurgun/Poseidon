import { useCallback, useEffect, useId, useMemo, useRef, useState, type KeyboardEvent, type MouseEvent, type ReactNode } from 'react'
import type { Locale } from '../../i18n'
import { Button } from '../ui/button'
import { ArrowDown, ArrowUp, ChevronLeft, ChevronRight, ChevronsLeft, ChevronsRight, ChevronsUpDown, Download, Ellipsis, ListFilter, Plus, Search } from 'lucide-react'
import { DataTable } from './DataTable'
import { Popover } from './Popover'
import { usePatternText } from './text'
import './patterns.css'

/**
 * UX-01 (docs/analysis/product-ux-gap-20261211.md §2.2): the standard record grid of every list page.
 * A list page opens on this grid (never on a single record or a dashboard): global search, sortable column headers,
 * per-column filters, paging, row selection, a toolbar of record commands (New · View · Edit · Delete/Retire · Export),
 * double-click or Enter to view a row, CSV export and the query kept in the address (so "back to list" restores it).
 *
 * Two data modes:
 *  - client: `rows` holds the whole list; the grid filters, sorts and pages it.
 *  - server: `rows` holds the current page only; `total` is the server count and `onQueryChange` asks for another page.
 * The grid is presentation only. Commands and their availability come from the screen, which takes them from the server
 * (allowed actions / can* flags). A command the caller may not run is not rendered; a command that needs a selection is
 * shown disabled with the reason until rows are selected.
 */
export type GridValue = string | number | boolean | Date | null | undefined
export type GridFilter = Readonly<{ kind: 'text' }> | Readonly<{ kind: 'select'; options: readonly Readonly<{ value: string; label: string }>[] }>
export type GridColumn<T> = Readonly<{
  key: string
  header: string
  /** Display content; defaults to the formatted value. */
  cell?: (row: T) => ReactNode
  /** Plain value used for sorting, filtering, search and export. */
  value?: (row: T) => GridValue
  sortable?: boolean
  filter?: GridFilter
  /** Included in the global search (default true when the column has a value). */
  searchable?: boolean
  /** Included in CSV export (default true when the column has a value). */
  exported?: boolean
  align?: 'start' | 'end'
  className?: string
}>
export type GridQuery = Readonly<{ q: string; sort: string | null; dir: 'asc' | 'desc'; page: number; pageSize: number; filters: Readonly<Record<string, string>> }>
export const defaultGridQuery: GridQuery = Object.freeze({ q: '', sort: null, dir: 'asc', page: 1, pageSize: 25, filters: Object.freeze({}) })
export const gridPageSizes = [10, 25, 50, 100] as const

/** Built-in command kinds get their label and selection rule from the pattern catalog. */
export type GridCommandKind = 'new' | 'view' | 'edit' | 'retire' | 'activate' | 'delete' | 'custom'
export type GridCommand<T> = Readonly<{
  key: string
  kind: GridCommandKind
  /** Required for 'custom'; optional label override for the built-in kinds. */
  label?: string
  /** none: always runnable; one: exactly one selected row; many: one or more. Defaults: new→none, view/edit/activate→one, delete/retire→many. */
  selection?: 'none' | 'one' | 'many'
  /** Rows the command does not exist for (an active record has no "activate"); it is left out of that row's menu. */
  hidden?: (row: T) => boolean
  /** Per-selection check; return a reason string to disable the command with that reason. */
  disabledReason?: (rows: readonly T[]) => string | null
  /** Text of an inline confirmation step shown before the command runs (delete and retire should always confirm). */
  confirm?: (rows: readonly T[]) => string
  run: (rows: readonly T[]) => void | Promise<void>
}>

/** One order on every screen: View, Edit, the screen's own commands, Deactivate / Activate, Delete last. */
const commandRank: Record<GridCommandKind, number> = { new: 0, view: 1, edit: 2, custom: 3, retire: 4, activate: 4, delete: 5 }
export const orderCommands = <T,>(commands: readonly GridCommand<T>[]): GridCommand<T>[] =>
  commands.map((command, index) => ({ command, index })).sort((a, b) => commandRank[a.command.kind] - commandRank[b.command.kind] || a.index - b.index).map(x => x.command)

function defaultSelection(kind: GridCommandKind): 'none' | 'one' | 'many' {
  return kind === 'new' || kind === 'custom' ? 'none' : kind === 'view' || kind === 'edit' || kind === 'activate' ? 'one' : 'many'
}

function comparable(value: GridValue): string | number {
  if (value === null || value === undefined) return ''
  if (value instanceof Date) return value.getTime()
  if (typeof value === 'boolean') return value ? 1 : 0
  return value
}
function textOf(value: GridValue): string {
  if (value === null || value === undefined) return ''
  if (value instanceof Date) return Number.isNaN(value.getTime()) ? '' : value.toISOString()
  return String(value)
}
const fold = (value: string) => value.toLocaleLowerCase('tr').normalize('NFKD').replace(/[̀-ͯ]/g, '')

/** Client-side query: search, column filters, sort. Paging is applied separately so the total stays known. */
export function applyGridQuery<T>(rows: readonly T[], columns: readonly GridColumn<T>[], query: GridQuery): T[] {
  const searchCols = columns.filter(c => c.value && c.searchable !== false)
  const needle = fold(query.q.trim())
  let out = rows.filter(row => {
    if (needle && !searchCols.some(c => fold(textOf(c.value!(row))).includes(needle))) return false
    for (const [key, wanted] of Object.entries(query.filters)) {
      if (!wanted) continue
      const column = columns.find(c => c.key === key)
      if (!column?.value) continue
      const actual = textOf(column.value(row))
      if (column.filter?.kind === 'select' ? actual !== wanted : !fold(actual).includes(fold(wanted))) return false
    }
    return true
  })
  const sortColumn = query.sort ? columns.find(c => c.key === query.sort && c.value) : undefined
  if (sortColumn) {
    const factor = query.dir === 'desc' ? -1 : 1
    const collator = new Intl.Collator('tr', { numeric: true, sensitivity: 'base' })
    out = out.map((row, index) => ({ row, index })).sort((a, b) => {
      const x = comparable(sortColumn.value!(a.row)), y = comparable(sortColumn.value!(b.row))
      // Empty values always sort last, whatever the direction.
      if (x === '' && y !== '') return 1
      if (y === '' && x !== '') return -1
      const order = typeof x === 'number' && typeof y === 'number' ? x - y : collator.compare(String(x), String(y))
      return order * factor || a.index - b.index
    }).map(item => item.row)
  }
  return out
}

/** CSV with a BOM (Excel opens UTF-8 correctly) and a guard against spreadsheet formula injection. */
export function gridCsv<T>(rows: readonly T[], columns: readonly GridColumn<T>[]): string {
  const cols = columns.filter(c => c.value && c.exported !== false)
  const cell = (raw: string) => {
    const guarded = /^[=+\-@\t\r]/.test(raw) ? "'" + raw : raw
    return /[",;\r\n]/.test(guarded) ? '"' + guarded.replace(/"/g, '""') + '"' : guarded
  }
  const lines = [cols.map(c => cell(c.header)).join(';'), ...rows.map(row => cols.map(c => cell(textOf(c.value!(row)))).join(';'))]
  return '﻿' + lines.join('\r\n')
}

function download(name: string, content: string) {
  const blob = new Blob([content], { type: 'text/csv;charset=utf-8' })
  const url = URL.createObjectURL(blob)
  const anchor = document.createElement('a')
  anchor.href = url; anchor.download = name; anchor.rel = 'noopener'
  document.body.appendChild(anchor); anchor.click(); anchor.remove()
  setTimeout(() => URL.revokeObjectURL(url), 0)
}

// ---- query in the address ---------------------------------------------------------------------------------------
const clampPage = (value: number) => Number.isFinite(value) && value >= 1 ? Math.floor(value) : 1
export function readGridQuery(search: string, prefix = '', base: GridQuery = defaultGridQuery): GridQuery {
  const params = new URLSearchParams(search), p = (k: string) => params.get(prefix + k)
  const filters: Record<string, string> = {}
  params.forEach((value, key) => { if (key.startsWith(prefix + 'f.') && value) filters[key.slice(prefix.length + 2)] = value.slice(0, 200) })
  const size = Number(p('pageSize'))
  return {
    q: (p('q') ?? base.q).slice(0, 200),
    sort: p('sort') || base.sort,
    dir: p('dir') === 'desc' ? 'desc' : p('dir') === 'asc' ? 'asc' : base.dir,
    page: clampPage(Number(p('page') ?? base.page)),
    pageSize: (gridPageSizes as readonly number[]).includes(size) ? size : base.pageSize,
    filters: Object.keys(filters).length ? filters : base.filters,
  }
}
export function writeGridQuery(search: string, query: GridQuery, prefix = ''): string {
  const params = new URLSearchParams(search)
  for (const key of [...params.keys()]) if (key.startsWith(prefix) && (['q', 'sort', 'dir', 'page', 'pageSize'].includes(key.slice(prefix.length)) || key.startsWith(prefix + 'f.'))) params.delete(key)
  if (query.q) params.set(prefix + 'q', query.q)
  if (query.sort) { params.set(prefix + 'sort', query.sort); params.set(prefix + 'dir', query.dir) }
  if (query.page > 1) params.set(prefix + 'page', String(query.page))
  if (query.pageSize !== defaultGridQuery.pageSize) params.set(prefix + 'pageSize', String(query.pageSize))
  for (const [key, value] of Object.entries(query.filters)) if (value) params.set(prefix + 'f.' + key, value)
  const text = params.toString()
  return text ? '?' + text : ''
}
/**
 * Grid query kept in the address with history.replaceState (no new history entry per keystroke), so leaving to a
 * record and coming back restores search, filters, sort and page. `prefix` separates two grids on one page.
 */
export function useGridQueryState(options: { prefix?: string; initial?: Partial<GridQuery>; url?: boolean } = {}): [GridQuery, (next: GridQuery) => void] {
  const { prefix = '', url = true } = options
  const base = useMemo(() => ({ ...defaultGridQuery, ...options.initial }), []) // eslint-disable-line react-hooks/exhaustive-deps
  const [query, setQuery] = useState<GridQuery>(() => url ? readGridQuery(window.location.search, prefix, base) : base)
  const change = useCallback((next: GridQuery) => {
    setQuery(next)
    if (url) {
      const search = writeGridQuery(window.location.search, next, prefix)
      window.history.replaceState(window.history.state, '', window.location.pathname + search + window.location.hash)
    }
  }, [prefix, url])
  return [query, change]
}

/** Phone width: rows become labelled blocks. Kept in script, not only in CSS, because the header (sort buttons) changes with it. */
const stackedQuery = '(max-width: 640px)'
function useStacked(): boolean {
  const [stacked, setStacked] = useState(() => typeof window.matchMedia === 'function' && !!window.matchMedia(stackedQuery)?.matches)
  useEffect(() => {
    const media = typeof window.matchMedia === 'function' ? window.matchMedia(stackedQuery) : undefined
    if (!media?.addEventListener) return
    const change = () => setStacked(media.matches)
    media.addEventListener('change', change); change()
    return () => media.removeEventListener('change', change)
  }, [])
  return stacked
}

// ---- component ----------------------------------------------------------------------------------------------------
export function EntityGrid<T>({ id, label, columns, rows, rowKey, rowLabel, mode = 'client', total, query: controlled, onQueryChange,
  commands = [], onOpen, selection = 'multi', loading = false, error, onRetry, emptyText, exportName, onExport, toolbar, offlineNote, language,
  openOnClick = false, activeKey, externalSearch = false, searchPlaceholder, searchable = true, footer }: {
  id: string
  /** Accessible name of the list (also used in export file names). */
  label: string
  columns: readonly GridColumn<T>[]
  rows: readonly T[]
  rowKey: (row: T) => string
  /** Short name of a row for screen readers ("select …"). */
  rowLabel: (row: T) => string
  mode?: 'client' | 'server'
  /** Server mode: the full count on the server. */
  total?: number
  query?: GridQuery
  onQueryChange?: (query: GridQuery) => void
  commands?: readonly GridCommand<T>[]
  /** Double-click / Enter on a row: normally the View command of the row. */
  onOpen?: (row: T) => void
  selection?: 'none' | 'single' | 'multi'
  loading?: boolean
  /** Load failure text; the last rows stay visible beneath it. */
  error?: string | null
  onRetry?: () => void
  emptyText?: ReactNode
  /** Export file base name; export is offered when set or when onExport is given. */
  exportName?: string
  /** Server mode: export all matching rows (the grid alone only knows the current page). */
  onExport?: (query: GridQuery) => void
  toolbar?: ReactNode
  /** Shown when the list comes from the offline copy (e.g. last synchronized time). */
  offlineNote?: ReactNode
  language?: Locale
  /** A single click on a row opens it (list with a side panel); without it a click selects and a double click opens. */
  openOnClick?: boolean
  /** The row whose record is open next to the list. */
  activeKey?: string | null
  /** Client mode: the screen has already applied the search text to `rows`. */
  externalSearch?: boolean
  searchPlaceholder?: string
  /** False when the list has no search (the screen offers none). */
  searchable?: boolean
  /** Replaces the range and pager line (a list that the screen pages itself). */
  footer?: ReactNode
}) {
  const t = usePatternText(language)
  const [internal, setInternal] = useState<GridQuery>(defaultGridQuery)
  const query = controlled ?? internal
  const [selected, setSelected] = useState<readonly string[]>([])
  const setQuery = useCallback((next: GridQuery) => { setSelected([]); if (onQueryChange) onQueryChange(next); if (!controlled) setInternal(next) }, [controlled, onQueryChange])
  const [pending, setPending] = useState<{ command: GridCommand<T>; rows: readonly T[]; text: string } | null>(null)
  const [busy, setBusy] = useState(false)
  const [showFilters, setShowFilters] = useState(() => Object.values(query.filters).some(Boolean))
  const searchId = useId(), sizeId = useId(), sortId = useId()
  const stacked = useStacked()

  const filtered = useMemo(() => mode === 'client' ? applyGridQuery(rows, columns, externalSearch ? { ...query, q: '' } : query) : [...rows], [mode, rows, columns, query, externalSearch])
  const count = mode === 'client' ? filtered.length : total ?? rows.length
  const pages = Math.max(1, Math.ceil(count / query.pageSize))
  const page = Math.min(query.page, pages)
  const visible = mode === 'client' ? filtered.slice((page - 1) * query.pageSize, page * query.pageSize) : filtered

  // Only rows still on screen count as selected; a query change (search, filter, sort, page) clears the selection.
  const selectedRows = useMemo(() => visible.filter(row => selected.includes(rowKey(row))), [visible, selected, rowKey])

  const update = (patch: Partial<GridQuery>) => setQuery({ ...query, page: 1, ...patch })
  const toggleSort = (column: GridColumn<T>) => {
    if (query.sort !== column.key) update({ sort: column.key, dir: 'asc' })
    else if (query.dir === 'asc') update({ dir: 'desc' })
    else update({ sort: null, dir: 'asc' })
  }
  const setFilter = (key: string, value: string) => {
    const filters = { ...query.filters }
    if (value) filters[key] = value; else delete filters[key]
    update({ filters })
  }
  const activeFilters = Object.entries(query.filters).filter(([, v]) => v)
  const chips = activeFilters.map(([key, value]) => {
    const column = columns.find(c => c.key === key)
    const shown = column?.filter?.kind === 'select' ? column.filter.options.find(o => o.value === value)?.label ?? value : value
    return { key, label: (column?.header ?? key) + ': ' + shown, onRemove: () => setFilter(key, ''), onRestore: () => setFilter(key, value) }
  })

  const toggleRow = (key: string) => setSelected(s => selection === 'single' ? (s[0] === key ? [] : [key]) : s.includes(key) ? s.filter(k => k !== key) : [...s, key])
  const allChecked = visible.length > 0 && visible.every(row => selected.includes(rowKey(row)))
  const someChecked = !allChecked && visible.some(row => selected.includes(rowKey(row)))
  const headCheck = useRef<HTMLInputElement>(null)
  useEffect(() => { if (headCheck.current) headCheck.current.indeterminate = someChecked }, [someChecked])

  const commandLabel = (c: GridCommand<T>) => c.label ?? t('entity.command.' + c.kind)
  const commandState = (c: GridCommand<T>): string | null => {
    const rule = c.selection ?? defaultSelection(c.kind)
    if (rule === 'one' && selectedRows.length !== 1) return t(selectedRows.length === 0 ? 'entity.selectOne' : 'entity.onlyOne')
    if (rule === 'many' && selectedRows.length === 0) return t('entity.selectOne')
    return c.disabledReason?.(rule === 'none' ? [] : selectedRows) ?? null
  }
  // The question takes the focus (it may be above the part of the list on screen); Escape and Cancel send nothing.
  const confirmCancel = useRef<HTMLButtonElement>(null)
  useEffect(() => { if (pending) { confirmCancel.current?.focus(); confirmCancel.current?.scrollIntoView?.({ block: 'nearest' }) } }, [pending])
  const run = async (command: GridCommand<T>, target: readonly T[]) => {
    setBusy(true)
    try { await command.run(target) } finally { setBusy(false); setPending(null) }
  }
  // Cancelled: back to the row the question was about (it may be far down the list).
  const root = useRef<HTMLDivElement>(null)
  const cancel = () => {
    const key = pending?.rows[0] === undefined ? null : rowKey(pending.rows[0])
    setPending(null)
    if (key !== null) [...root.current?.querySelectorAll<HTMLElement>('tr[data-row-key]') ?? []].find(row => row.dataset.rowKey === key)?.focus()
  }
  const start = (command: GridCommand<T>) => {
    const target = (command.selection ?? defaultSelection(command.kind)) === 'none' ? [] : selectedRows
    if (command.confirm) setPending({ command, rows: target, text: command.confirm(target) })
    else void run(command, target)
  }

  const open = (row: T) => { if (onOpen) onOpen(row) }
  const ownControl = (target: EventTarget) => target instanceof Element && !!target.closest('a, button, input, select, textarea, label, [data-row-own]')
  // On a phone a tap opens the row (there is no double click); the check box selects.
  const rowClick = (event: MouseEvent, row: T, key: string) => { if (ownControl(event.target)) return; if (openOnClick || (stacked && onOpen)) open(row); else if (selection !== 'none') toggleRow(key) }
  const rowDouble = (event: MouseEvent, row: T) => { if (!openOnClick && !stacked && !ownControl(event.target)) open(row) }
  const rowKeyDown = (event: KeyboardEvent<HTMLTableRowElement>, row: T, key: string) => {
    if (ownControl(event.target) && event.target !== event.currentTarget) return
    if (event.key === 'Enter') { event.preventDefault(); open(row) }
    else if (event.key === ' ' && selection !== 'none') { event.preventDefault(); toggleRow(key) }
    else if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      event.preventDefault()
      const sibling = (event.key === 'ArrowDown' ? event.currentTarget.nextElementSibling : event.currentTarget.previousElementSibling) as HTMLElement | null
      sibling?.focus()
    }
  }

  const exportCsv = () => {
    if (onExport) { onExport(query); return }
    download((exportName ?? id) + '.csv', gridCsv(mode === 'client' ? filtered : visible, columns))
  }
  const exportable = !!onExport || !!exportName
  const filterable = columns.some(c => c.filter && c.value)
  // DESIGN-01: columns the reader hid on this device's view (presentation only; search, sort and export are unchanged).
  const [hidden, setHidden] = useState<readonly string[]>([])
  const shown = columns.filter(c => !hidden.includes(c.key))
  const ordered = orderCommands(commands)
  const createCommands = ordered.filter(c => (c.selection ?? defaultSelection(c.kind)) === 'none')
  const recordCommands = ordered.filter(c => (c.selection ?? defaultSelection(c.kind)) !== 'none')
  const rowState = (c: GridCommand<T>, row: T): string | null => c.disabledReason?.([row]) ?? null
  const startFor = (command: GridCommand<T>, target: readonly T[]) => {
    if (command.confirm) setPending({ command, rows: target, text: command.confirm(target) })
    else void run(command, target)
  }

  const from = count === 0 ? 0 : (page - 1) * query.pageSize + 1, to = Math.min(count, page * query.pageSize)
  const sortState = (c: GridColumn<T>) => query.sort === c.key ? (query.dir === 'asc' ? 'ascending' : 'descending') : 'none'
  const SortIcon = (c: GridColumn<T>) => query.sort !== c.key ? ChevronsUpDown : query.dir === 'asc' ? ArrowUp : ArrowDown
  const columnCount = shown.length + (selection !== 'none' ? 1 : 0) + (recordCommands.length > 0 ? 1 : 0)

  return <div ref={root} className="entity-grid" data-slot="entity-grid" data-grid-id={id} data-stacked={stacked || undefined} aria-busy={loading || busy || undefined}>
    {pending && <div className="entity-grid__confirm" role="alertdialog" aria-label={commandLabel(pending.command)} aria-describedby={id + '-confirm'}
      onKeyDown={event => { if (event.key === 'Escape') { event.stopPropagation(); cancel() } }}>
      <p id={id + '-confirm'}>{pending.text}</p>
      <Button size="sm" variant={pending.command.kind === 'delete' ? 'destructive' : 'default'} disabled={busy} onClick={() => void run(pending.command, pending.rows)}>{t('entity.confirm')}</Button>
      <Button ref={confirmCancel} size="sm" variant="outline" disabled={busy} onClick={cancel}>{t('entity.cancel')}</Button>
    </div>}
    {error && <div className="entity-grid__error" role="alert"><span>{error}</span>{onRetry && <Button size="sm" variant="outline" onClick={onRetry}>{t('entity.retry')}</Button>}</div>}
    {offlineNote && <p className="entity-grid__offline" role="status">{offlineNote}</p>}
    <DataTable id={id} label={label} language={language} chips={chips} filters={<>
      {searchable && <span className="definition-grid__search entity-grid__search"><Search aria-hidden="true"/><label htmlFor={searchId} className="sr-only">{t('entity.search')}</label>
        <input id={searchId} type="search" value={query.q} placeholder={searchPlaceholder ?? t('entity.searchPlaceholder')} onChange={e => update({ q: e.target.value })}/></span>}
      {stacked && columns.some(c => c.sortable && c.value) && <span className="entity-grid__sort-select"><label htmlFor={sortId}>{t('entity.sortBy')}</label>
        <select id={sortId} value={query.sort ? query.dir + ':' + query.sort : ''} onChange={e => { const [dir, ...key] = e.target.value.split(':')
          update({ sort: key.join(':') || null, dir: dir === 'desc' ? 'desc' : 'asc' }) }}>
          <option value="">—</option>{columns.filter(c => c.sortable && c.value).flatMap(c => [<option key={c.key + 'a'} value={'asc:' + c.key}>{c.header} ↑</option>, <option key={c.key + 'd'} value={'desc:' + c.key}>{c.header} ↓</option>])}
        </select></span>}
      {filterable && <Button variant="outline" size="sm" className="entity-grid__filter-toggle" aria-expanded={showFilters} onClick={() => setShowFilters(v => !v)}>
        <ListFilter aria-hidden="true"/>{t('entity.columnFilters')}{activeFilters.length > 0 && <span className="entity-grid__filter-count" aria-hidden="true">{activeFilters.length}</span>}</Button>}
      {activeFilters.length > 0 && <Button variant="ghost" size="sm" onClick={() => update({ filters: {} })}>{t('entity.clearFilters')}</Button>}
      {toolbar}
    </>} viewOptions={columns.length > 1 ? <fieldset className="data-table__options-group entity-grid__columns">
      <legend className="data-table__options-title">{t('entity.columns')}</legend>
      {columns.map(c => <label key={c.key}><input type="checkbox" checked={!hidden.includes(c.key)} disabled={!hidden.includes(c.key) && shown.length === 1}
        onChange={() => setHidden(list => list.includes(c.key) ? list.filter(k => k !== c.key) : [...list, c.key])}/>{c.header}</label>)}
    </fieldset> : undefined} actions={commands.length > 0 || exportable ? <div className="entity-grid__commands" role="toolbar" aria-label={t('entity.commands')}>
      {selectedRows.length > 0 && recordCommands.length > 0 && <span className="entity-grid__selection" role="group" aria-label={t('selectedCount', { count: selectedRows.length })}>
        <span className="entity-grid__selection-count">{t('selectedCount', { count: selectedRows.length })}</span>
        {recordCommands.filter(c => !selectedRows.every(row => c.hidden?.(row))).map(c => { const reason = commandState(c)
          return <Button key={c.key} variant={c.kind === 'delete' ? 'outline' : 'ghost'} size="sm" data-command={c.kind} data-danger={c.kind === 'delete' || undefined}
            disabled={!!reason || busy} title={reason ?? undefined} onClick={() => start(c)}>{commandLabel(c)}</Button> })}
        <Button variant="ghost" size="sm" onClick={() => setSelected([])}>{t('clearSelection')}</Button>
      </span>}
      {exportable && <Button variant="outline" size="sm" data-command="export" disabled={count === 0} onClick={exportCsv}><Download aria-hidden="true"/>{t('entity.command.export')}</Button>}
      {createCommands.map(c => { const reason = commandState(c)
        return <Button key={c.key} variant={c.kind === 'new' ? 'default' : 'outline'} size="sm" data-command={c.kind} disabled={!!reason || busy} title={reason ?? undefined}
          onClick={() => start(c)}>{c.kind === 'new' && <Plus aria-hidden="true"/>}{commandLabel(c)}</Button> })}
    </div> : undefined}>
      {/* The explicit roles keep the table a table for screen readers when the phone layout changes its display. */}
      <table className="entity-grid__table" role="table">
        <thead role="rowgroup">
          <tr role="row" className="entity-grid__head">
            {selection !== 'none' && <th scope="col" role="columnheader" className="entity-grid__check">
              {selection === 'multi' ? <input ref={headCheck} type="checkbox" aria-label={t('entity.selectAll')} checked={allChecked}
                onChange={() => setSelected(allChecked ? [] : visible.map(rowKey))}/> : <span className="sr-only">{t('entity.select')}</span>}
            </th>}
            {shown.map(c => { const Icon = SortIcon(c)
              return <th key={c.key} scope="col" role="columnheader" className={c.className} data-align={c.align} aria-sort={c.sortable && c.value ? sortState(c) : undefined}>
              {c.sortable && c.value && !stacked ? <button type="button" className="entity-grid__sort" data-sorted={query.sort === c.key || undefined} onClick={() => toggleSort(c)}>
                {c.header}<Icon aria-hidden="true" className="entity-grid__sort-mark"/>
              </button> : c.header}
            </th> })}
            {recordCommands.length > 0 && <th scope="col" role="columnheader" className="entity-grid__row-actions"><span className="sr-only">{t('entity.rowActionsHeader')}</span></th>}
          </tr>
          {showFilters && filterable && <tr role="row" className="entity-grid__filters">
            {selection !== 'none' && <td role="cell"/>}
            {shown.map(c => <td key={c.key} role="cell" data-label={c.filter && c.value ? c.header : undefined}>{c.filter && c.value ? c.filter.kind === 'select'
              ? <select aria-label={t('entity.filterColumn', { label: c.header })} value={query.filters[c.key] ?? ''} onChange={e => setFilter(c.key, e.target.value)}>
                <option value="">{t('entity.all')}</option>{c.filter.options.map(o => <option key={o.value} value={o.value}>{o.label}</option>)}</select>
              : <input type="search" aria-label={t('entity.filterColumn', { label: c.header })} value={query.filters[c.key] ?? ''} onChange={e => setFilter(c.key, e.target.value)}/>
              : null}</td>)}
            {recordCommands.length > 0 && <td role="cell"/>}
          </tr>}
        </thead>
        <tbody role="rowgroup">
          {visible.length === 0 ? loading ? Array.from({ length: 5 }, (_, index) => <tr key={'skeleton-' + index} className="entity-grid__skeleton" aria-hidden="true">
            {Array.from({ length: columnCount }, (_, cell) => <td key={cell}><span/></td>)}</tr>)
            : <tr role="row"><td role="cell" colSpan={columnCount} className="entity-grid__empty">
            <span role="status">{query.q || activeFilters.length ? t('entity.noMatch') : emptyText ?? t('entity.empty')}</span>
          </td></tr>
          : visible.map(row => { const key = rowKey(row), isSelected = selected.includes(key)
            return <tr key={key} role="row" data-row-key={key} tabIndex={0} data-selected={isSelected || undefined} aria-label={rowLabel(row)}
              aria-current={key === activeKey ? 'true' : undefined} onClick={event => rowClick(event, row, key)} onDoubleClick={event => rowDouble(event, row)} onKeyDown={event => rowKeyDown(event, row, key)}>
              {selection !== 'none' && <td role="cell" className="entity-grid__check"><label className="entity-grid__pick"><input type={selection === 'single' ? 'radio' : 'checkbox'} name={selection === 'single' ? id + '-pick' : undefined}
                aria-label={t('entity.selectRow', { label: rowLabel(row) })} checked={isSelected} onChange={() => toggleRow(key)}/></label></td>}
              {shown.map(c => { const content = c.cell ? c.cell(row) : textOf(c.value?.(row))
                return <td key={c.key} role="cell" className={c.className} data-align={c.align} data-label={c.header}>{content === '' || content === null || content === undefined ? <span className="entity-grid__none">—</span> : content}</td> })}
              {recordCommands.length > 0 && <td role="cell" className="entity-grid__row-actions" data-row-own="">
                <Popover floating label={t('entity.rowActions', { label: rowLabel(row) })} trigger={<Ellipsis aria-hidden="true"/>} className="entity-grid__row-menu">
                  {close => <ul className="pattern-menu">{recordCommands.filter(c => !c.hidden?.(row)).map(c => { const reason = rowState(c, row)
                    return <li key={c.key}><button type="button" className="pattern-menu__item" data-command={c.kind} data-danger={c.kind === 'delete' || undefined} disabled={!!reason || busy}
                      title={reason ?? undefined} onClick={() => { close(); startFor(c, [row]) }}>{commandLabel(c)}</button>{reason && <span className="pattern-menu__reason">{reason}</span>}</li> })}</ul>}
                </Popover>
              </td>}
            </tr> })}
        </tbody>
      </table>
    </DataTable>
    {footer !== undefined ? footer : <div className="entity-grid__footer">
      <span role="status">{loading ? t('entity.loading') : t('entity.range', { from: String(from), to: String(to), total: String(count) })}</span>
      {selectedRows.length > 0 && recordCommands.length === 0 && <span>{t('selectedCount', { count: selectedRows.length })}</span>}
      <span className="data-table__toolbar-spacer"/>
      <label htmlFor={sizeId}>{t('entity.pageSize')}</label>
      <select id={sizeId} value={query.pageSize} onChange={e => update({ pageSize: Number(e.target.value) })}>{gridPageSizes.map(s => <option key={s} value={s}>{s}</option>)}</select>
      <nav className="entity-grid__pager" aria-label={t('entity.paging')}>
        <Button variant="ghost" size="icon-sm" aria-label={t('entity.first')} title={t('entity.first')} disabled={page <= 1} onClick={() => setQuery({ ...query, page: 1 })}><ChevronsLeft aria-hidden="true"/></Button>
        <Button variant="ghost" size="icon-sm" aria-label={t('entity.previous')} title={t('entity.previous')} disabled={page <= 1} onClick={() => setQuery({ ...query, page: page - 1 })}><ChevronLeft aria-hidden="true"/></Button>
        <span className="entity-grid__page">{t('entity.pageOf', { page: String(page), pages: String(pages) })}</span>
        <Button variant="ghost" size="icon-sm" aria-label={t('entity.next')} title={t('entity.next')} disabled={page >= pages} onClick={() => setQuery({ ...query, page: page + 1 })}><ChevronRight aria-hidden="true"/></Button>
        <Button variant="ghost" size="icon-sm" aria-label={t('entity.last')} title={t('entity.last')} disabled={page >= pages} onClick={() => setQuery({ ...query, page: pages })}><ChevronsRight aria-hidden="true"/></Button>
      </nav>
    </div>}
    {onOpen && visible.length > 0 && <p className="entity-grid__hint sr-only">{t('entity.rowHint')}</p>}
  </div>
}
