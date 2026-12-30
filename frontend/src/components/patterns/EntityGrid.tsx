import { Fragment, useCallback, useEffect, useId, useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent, type MouseEvent, type ReactNode } from 'react'
import type { Locale } from '../../i18n'
import { Button } from '../ui/button'
import { ArrowDown, ArrowUp, ChevronDown, ChevronLeft, ChevronRight, ChevronsLeft, ChevronsRight, ChevronsUpDown, Download, Ellipsis, ListFilter, Plus, Search, SlidersHorizontal } from 'lucide-react'
import { DataTable } from './DataTable'
import { Popover } from './Popover'
import { AboutNote } from './AboutNote'
import { afterFirstSentence, firstSentence } from './sentence'
import { usePatternText } from './text'
import { exportText, searchTexts, sortValue, textOf } from './grid-text'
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
export type GridFilter = Readonly<{ kind: 'text' }> | Readonly<{ kind: 'select'; options: readonly Readonly<{ value: string; label: string }>[]
  /** QA-008: the page sets this filter with its own control in the toolbar (the vessel picker); the column filter row leaves it out. */
  scoped?: boolean }>
export type GridColumn<T> = Readonly<{
  key: string
  header: string
  /** Display content; defaults to the formatted value. */
  cell?: (row: T) => ReactNode
  /** Plain value used for sorting and choice filters; search, text filters and export also use the readable text. */
  value?: (row: T) => GridValue
  /**
   * The readable text of the cell for search, text filters and CSV. Needed only when `cell` is a component of its own (a state badge);
   * the label of the matching choice, plain words, a Badge and a date are found without it.
   */
  text?: (row: T) => string
  sortable?: boolean
  filter?: GridFilter
  /** Included in the global search (default true when the column has a value). */
  searchable?: boolean
  /** Included in CSV export (default true when the column has a value). */
  exported?: boolean
  align?: 'start' | 'end'
  className?: string
  /**
   * Stays in the row when the list is narrower than its columns (tablet, or a side panel beside the list). As soon as one column of a
   * grid sets it, the other columns move into the row's detail, the last one first, until the rest fits; the first column always stays.
   * A grid without any such column scrolls sideways inside its frame as before.
   */
  keep?: boolean
  /**
   * QA-027: hidden until the reader shows it in the column chooser. Without it a grid of more than six columns shows the first
   * columns, the status and the kept ones, and leaves the rest in the chooser; false keeps a column in sight.
   */
  defaultHidden?: boolean
  /** The state of the record: it stands last, beside the row commands, and stays in sight while the row scrolls. Default: key 'status' or 'state'. */
  status?: boolean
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
const fold = (value: string) => value.toLocaleLowerCase('tr').normalize('NFKD').replace(/[̀-ͯ]/g, '')

/** Client-side query: search, column filters, sort. Paging is applied separately so the total stays known. */
export function applyGridQuery<T>(rows: readonly T[], columns: readonly GridColumn<T>[], query: GridQuery, language?: Locale): T[] {
  const searchCols = columns.filter(c => c.value && c.searchable !== false)
  const needle = fold(query.q.trim())
  let out = rows.filter(row => {
    if (needle && !searchCols.some(c => searchTexts(c, row, language).some(text => fold(text).includes(needle)))) return false
    for (const [key, wanted] of Object.entries(query.filters)) {
      if (!wanted) continue
      const column = columns.find(c => c.key === key)
      if (!column?.value) continue
      if (column.filter?.kind === 'select' ? textOf(column.value(row)) !== wanted : !searchTexts(column, row, language).some(text => fold(text).includes(fold(wanted.trim())))) return false
    }
    return true
  })
  const sortColumn = query.sort ? columns.find(c => c.key === query.sort && c.value) : undefined
  if (sortColumn) {
    const factor = query.dir === 'desc' ? -1 : 1
    const collator = new Intl.Collator('tr', { numeric: true, sensitivity: 'base' })
    out = out.map((row, index) => ({ row, index, value: comparable(sortValue(sortColumn, row, language)) })).sort((a, b) => {
      const x = a.value, y = b.value
      // Empty values always sort last, whatever the direction.
      if (x === '' && y !== '') return 1
      if (y === '' && x !== '') return -1
      const order = typeof x === 'number' && typeof y === 'number' ? x - y : collator.compare(String(x), String(y))
      return order * factor || a.index - b.index
    }).map(item => item.row)
  }
  return out
}

// A negative number with at most one fraction (-5, -5.2, -5,2) is a number for the spreadsheet, never a formula.
const plainNegative = /^-\d+(?:[.,]\d+)?$/
/** CSV with a BOM (Excel opens UTF-8 correctly) and a guard against spreadsheet formula injection. */
export function gridCsv<T>(rows: readonly T[], columns: readonly GridColumn<T>[], language?: Locale): string {
  const cols = columns.filter(c => c.value && c.exported !== false)
  const cell = (raw: string) => {
    const guarded = /^[=+\-@\t\r]/.test(raw) && !plainNegative.test(raw) ? "'" + raw : raw
    return /[",;\r\n]/.test(guarded) ? '"' + guarded.replace(/"/g, '""') + '"' : guarded
  }
  const lines = [cols.map(c => cell(c.header)).join(';'), ...rows.map(row => cols.map(c => cell(exportText(c, row, language))).join(';'))]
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
export function useGridQueryState(options: { prefix?: string; initial?: Partial<GridQuery>; url?: boolean; storageKey?: string | null } = {}): [GridQuery, (next: GridQuery) => void] {
  const { prefix = '', url = true } = options
  const base = useMemo(() => ({ ...defaultGridQuery, ...options.initial }), []) // eslint-disable-line react-hooks/exhaustive-deps
  // QA-012: "Listeye dön" and the return after an edit link to the bare list address, so the query is also kept for this tab
  // (sessionStorage, per list) and restored when the address carries none of it.
  const store = useMemo(() => options.storageKey === null ? null : options.storageKey ?? gridStorageKey(window.location.pathname, prefix), []) // eslint-disable-line react-hooks/exhaustive-deps
  const [query, setQuery] = useState<GridQuery>(() => {
    if (url && hasGridParams(window.location.search, prefix)) {
      // A list opened with its query in the address (a link, a reload) keeps that query for the return too.
      const named = readGridQuery(window.location.search, prefix, base)
      if (store) storeGridQuery(store, named)
      return named
    }
    let kept = store ? readStoredGridQuery(store, base) : null
    // A vessel the address names (a link from another page) wins over the vessel kept from the last visit.
    const named = new URLSearchParams(window.location.search)
    if (kept?.filters.vessel && (named.has('vessel') || named.has('vesselId'))) { const { vessel: _, ...rest } = kept.filters; kept = { ...kept, filters: rest } } // eslint-disable-line @typescript-eslint/no-unused-vars
    if (kept && url) {
      const search = writeGridQuery(window.location.search, kept, prefix)
      window.history.replaceState(window.history.state, '', window.location.pathname + search + window.location.hash)
    }
    return kept ?? (url ? readGridQuery(window.location.search, prefix, base) : base)
  })
  const change = useCallback((next: GridQuery) => {
    setQuery(next)
    if (store) storeGridQuery(store, next)
    if (url) {
      const search = writeGridQuery(window.location.search, next, prefix)
      window.history.replaceState(window.history.state, '', window.location.pathname + search + window.location.hash)
    }
  }, [prefix, url, store])
  return [query, change]
}

/** The tab-local key of a list's query: its address (without a trailing slash) and the grid's prefix. */
export const gridStorageKey = (pathname: string, prefix = '') => 'poseidon.grid.' + pathname.replace(/\/+$/, '') + '#' + prefix
const hasGridParams = (search: string, prefix: string) => [...new URLSearchParams(search).keys()].some(key => key.startsWith(prefix)
  && (['q', 'sort', 'dir', 'page', 'pageSize'].includes(key.slice(prefix.length)) || key.startsWith(prefix + 'f.')))
export function readStoredGridQuery(key: string, base: GridQuery = defaultGridQuery): GridQuery | null {
  try {
    const raw = window.sessionStorage.getItem(key)
    if (!raw) return null
    const search = JSON.parse(raw) as unknown
    return typeof search === 'string' && search.length <= 4000 ? readGridQuery(search, '', base) : null
  } catch { return null }
}
export function storeGridQuery(key: string, query: GridQuery) {
  // Rows per page always stand in the kept text: a list whose own default differs from 25 must get 25 back when it was chosen.
  const params = new URLSearchParams(writeGridQuery('', query))
  params.set('pageSize', String(query.pageSize))
  try { window.sessionStorage.setItem(key, JSON.stringify('?' + params.toString())) } catch { /* private mode: the address alone keeps it */ }
}

/**
 * On a phone the commands of the selection stand at the bottom of the window while the list is in view, and after its pager at the end, so they
 * never lie over the last row or the pager. Their place keeps its height once it was used: neither selecting nor ending a selection moves a row.
 * What gets the focus is scrolled clear of the bar (scroll-padding of the page).
 */
function BottomBar({ children }: { children: ReactNode }) {
  const place = useRef<HTMLDivElement>(null), active = !!children
  useLayoutEffect(() => {
    const box = place.current, bar = box?.firstElementChild as HTMLElement | null, page = document.documentElement
    if (!active || !box || !bar) return
    const measure = () => {
      const height = bar.offsetHeight
      box.style.minBlockSize = `${Math.max(height, parseFloat(box.style.minBlockSize) || 0)}px`
      page.style.scrollPaddingBlockEnd = `${height + 8}px`
    }
    measure()
    const observer = typeof ResizeObserver === 'function' ? new ResizeObserver(measure) : null
    observer?.observe(bar)
    return () => { observer?.disconnect(); page.style.scrollPaddingBlockEnd = '' }
  }, [active])
  return <div ref={place} className="entity-grid__bottom" data-active={active || undefined}>{active && <div className="entity-grid__bottom-bar">{children}</div>}</div>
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

/** Filter controls of the screen that are set: a choice other than the first one, a ticked box, a text or a date. */
const countSet = (root: HTMLElement | null) => root === null ? 0 : [...root.querySelectorAll<HTMLInputElement | HTMLSelectElement>('select, input')]
  .filter(control => control instanceof HTMLSelectElement ? control.selectedIndex > 0 : control.type === 'checkbox' ? control.checked : control.type !== 'radio' && control.value !== '').length

/** How many columns have to leave the row so that the rest fits its frame. The frame is measured before the browser paints. */
function useFit(active: boolean, most: number, signature: string) {
  const ref = useRef<HTMLDivElement>(null), [width, setWidth] = useState(0), [fit, setFit] = useState({ signature: '', dropped: 0 })
  const key = `${width}|${signature}`, dropped = active && fit.signature === key ? Math.min(fit.dropped, most) : 0
  useLayoutEffect(() => {
    const grid = ref.current
    if (!active || !grid) return
    const measure = () => setWidth(grid.clientWidth)
    measure()
    if (typeof ResizeObserver !== 'function') return
    const observer = new ResizeObserver(measure)
    observer.observe(grid)
    return () => observer.disconnect()
  }, [active])
  // Runs after every layout on purpose: the width of a cell changes with its content. It stops when the rest fits or `most` columns have left.
  // eslint-disable-next-line react-hooks/exhaustive-deps
  useLayoutEffect(() => {
    const frame = ref.current?.querySelector('.data-table__scroll')
    if (active && frame && dropped < most && frame.scrollWidth > frame.clientWidth + 1) setFit({ signature: key, dropped: dropped + 1 })
  })
  return [ref, dropped] as const
}

/** QA-038: a screen's empty text adds a note only when it says more than "no records" (e.g. "unknown, not zero"). */
const genericEmpty = /^(henüz |hiç )?(kayıt|kayit) (yok|bulunamadı)\.?$|^yok\.?$|^no (records?|data|entries)( (yet|found))?\.?$|^nothing (recorded )?(yet|to show)\.?$/i
const emptyNote = (node: ReactNode) => node !== undefined && node !== null && node !== false && node !== '' && !(typeof node === 'string' && genericEmpty.test(node.trim()))
/** UAT-QA-031: a screen's empty text shows its first sentence; what follows (what the empty list does not prove or mean) is in a
 *  closed About note in the same cell, so every list keeps the fact in sight and the standing explanation one press away. */
function EmptyNote({ text, language }: { text: ReactNode; language?: Locale }) {
  if (typeof text !== 'string') return emptyNote(text) ? <span className="entity-grid__empty-note">{text}</span> : null
  const first = firstSentence(text.trim()), rest = afterFirstSentence(text.trim())
  return <>{emptyNote(first) && <span className="entity-grid__empty-note">{first}</span>}
    {rest && <AboutNote language={language}>{rest}</AboutNote>}</>
}

// ---- columns in sight ----------------------------------------------------------------------------------------------
/** QA-027: the columns a grid shows before the reader chooses (the rest wait in the column chooser). */
export const defaultVisibleColumns = 6
export const isStatusColumn = <T,>(c: GridColumn<T>) => c.status ?? (c.key === 'status' || c.key === 'state')
export function defaultHiddenColumns<T>(columns: readonly GridColumn<T>[], limit = defaultVisibleColumns): Set<string> {
  const out = new Set(columns.filter(c => c.defaultHidden).map(c => c.key))
  let visible = columns.length - out.size
  for (let i = columns.length - 1; i > 0 && visible > limit; i--) {
    const c = columns[i]
    if (out.has(c.key) || c.keep || c.defaultHidden === false || isStatusColumn(c)) continue
    out.add(c.key); visible--
  }
  return out
}
/** The status column(s) move to the end, beside the row commands; the first column stays first. */
const statusLast = <T,>(columns: readonly GridColumn<T>[]) => {
  const last = columns.filter((c, i) => i > 0 && isStatusColumn(c))
  return last.length ? [...columns.filter(c => !last.includes(c)), ...last] : columns
}
type ColumnChoice = Readonly<Record<string, boolean>>
const columnChoiceKey = (id: string) => 'poseidon.grid.columns.' + id
function readColumnChoice(id: string): ColumnChoice {
  try {
    const value = JSON.parse(window.sessionStorage.getItem(columnChoiceKey(id)) ?? 'null') as unknown
    return value && typeof value === 'object' ? Object.fromEntries(Object.entries(value).filter(([, v]) => typeof v === 'boolean')) as ColumnChoice : {}
  } catch { return {} }
}

/** The screen's line about the hidden columns; the chooser opens only from its button (an event, never during render). */
function ColumnsNote({ note, hidden, openChooser }: { note: (hidden: readonly string[], openChooser: () => void) => ReactNode; hidden: readonly string[]; openChooser: () => void }) {
  return <>{note(hidden, openChooser)}</>
}

// ---- component ----------------------------------------------------------------------------------------------------
export function EntityGrid<T>({ id, label, columns, rows, rowKey, rowLabel, mode = 'client', total, query: controlled, onQueryChange,
  commands = [], onOpen, selection = 'multi', loading = false, error, onRetry, emptyText, exportName, onExport, toolbar, scope, offlineNote, language,
  openOnClick = false, activeKey, externalSearch = false, searchPlaceholder, searchable = true, footer, columnsNote }: {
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
  /** Filters of the screen; on a phone they are behind the Filter button. */
  toolbar?: ReactNode
  /** The one choice that stays in sight on a phone, beside New: normally the vessel. */
  scope?: ReactNode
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
  /** QA-027 (m5): a line above the table about the columns waiting in the column chooser (their keys); openChooser opens that chooser.
   *  Called only while at least one column is hidden, never on a phone (the stacked list shows every value). */
  columnsNote?: (hidden: readonly string[], openChooser: () => void) => ReactNode
}) {
  const t = usePatternText(language)
  // QA-012: a grid that owns its query keeps it for this tab, so coming back from a record restores search, filters, sort and page.
  const [internal, setInternal] = useGridQueryState({ url: false, storageKey: controlled ? null : 'poseidon.grid.entity.' + id })
  const query = controlled ?? internal
  const [selected, setSelected] = useState<readonly string[]>([])
  const setQuery = useCallback((next: GridQuery) => { setSelected([]); if (onQueryChange) onQueryChange(next); if (!controlled) setInternal(next) }, [controlled, onQueryChange, setInternal])
  const [pending, setPending] = useState<{ command: GridCommand<T>; rows: readonly T[]; text: string } | null>(null)
  const [busy, setBusy] = useState(false)
  const [showFilters, setShowFilters] = useState(() => Object.values(query.filters).some(Boolean))
  const searchId = useId(), sizeId = useId(), sortId = useId()
  const stacked = useStacked()
  const panelId = useId(), screen = useRef<HTMLDivElement>(null)
  const [showPanel, setShowPanel] = useState(false), [screenFilters, setScreenFilters] = useState(0)
  // The screen owns its filters; the count is read from its controls after each render (it changes only when one of them does).
  // eslint-disable-next-line react-hooks/exhaustive-deps
  useLayoutEffect(() => { setScreenFilters(countSet(screen.current)) })

  const filtered = useMemo(() => mode === 'client' ? applyGridQuery(rows, columns, externalSearch ? { ...query, q: '' } : query, language) : [...rows], [mode, rows, columns, query, externalSearch, language])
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
  // DESIGN-01: columns the reader hid on this device's view (presentation only; search, sort and export are unchanged).
  // QA-027: a wide grid starts with its first columns and the status in sight; the reader's choice is kept for this tab.
  const [choice, setChoice] = useState<ColumnChoice>(() => readColumnChoice(id))
  const defaults = useMemo(() => defaultHiddenColumns(columns), [columns])
  const arranged = useMemo(() => statusLast(columns), [columns])
  const isHidden = (c: GridColumn<T>) => !query.filters[c.key] && (choice[c.key] === undefined ? defaults.has(c.key) : !choice[c.key])
  const toggleColumn = (c: GridColumn<T>) => setChoice(current => {
    const next = { ...current, [c.key]: isHidden(c) }
    try { window.sessionStorage.setItem(columnChoiceKey(id), JSON.stringify(next)) } catch { /* this view only */ }
    return next
  })
  const hiddenKeys = arranged.filter(isHidden).map(c => c.key)
  const chosen = arranged.filter(c => !isHidden(c)), fits = !stacked && chosen.some(c => c.keep), droppable = chosen.filter((c, i) => i > 0 && !c.keep)
  const [root, dropped] = useFit(fits, droppable.length, [language, showFilters, ...chosen.map(c => c.key), ...visible.map(rowKey)].join('|'))
  const openChooser = () => {
    const trigger = [...root.current?.querySelectorAll<HTMLButtonElement>('.data-table__options > .pattern-popover__trigger') ?? []].find(b => !b.closest('[hidden]'))
    if (!trigger) return
    if (trigger.getAttribute('aria-expanded') !== 'true') trigger.click()
    trigger.focus()
  }
  const moved = dropped ? droppable.slice(-dropped) : [], shown = chosen.filter(c => !moved.includes(c))
  const [expanded, setExpanded] = useState<readonly string[]>([])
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
      const all = [...event.currentTarget.parentElement?.querySelectorAll<HTMLElement>(':scope > tr[data-row-key]') ?? []]
      all[all.indexOf(event.currentTarget) + (event.key === 'ArrowDown' ? 1 : -1)]?.focus()
    }
  }

  const exportCsv = () => {
    if (onExport) { onExport(query); return }
    download((exportName ?? id) + '.csv', gridCsv(mode === 'client' ? filtered : visible, columns, language))
  }
  const exportable = !!onExport || !!exportName
  // A scoped filter has its control in the toolbar; it still filters, but never stands a second time in the column filter row.
  const inFilterRow = (c: GridColumn<T>) => !!c.filter && !!c.value && !(c.filter.kind === 'select' && c.filter.scoped)
  const filterable = columns.some(inFilterRow)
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
  const columnCount = shown.length + (moved.length > 0 ? 1 : 0) + (selection !== 'none' ? 1 : 0) + (recordCommands.length > 0 ? 1 : 0)

  const contentOf = (c: GridColumn<T>, row: T) => { const content = c.cell ? c.cell(row) : textOf(c.value?.(row)); return content === '' || content === null || content === undefined ? <span className="entity-grid__none">—</span> : content }
  // QA-027: the status column stays in sight beside the row commands while the row scrolls sideways.
  const cellClass = (c: GridColumn<T>) => [c.className, !stacked && isStatusColumn(c) && shown[shown.length - 1] === c ? 'entity-grid__status' : null].filter(Boolean).join(' ') || undefined
  const filterOf = (c: GridColumn<T>) => !c.filter || !c.value ? null : c.filter.kind === 'select'
    ? <select aria-label={t('entity.filterColumn', { label: c.header })} value={query.filters[c.key] ?? ''} onChange={e => setFilter(c.key, e.target.value)}>
      <option value="">{t('entity.all')}</option>{c.filter.options.map(o => <option key={o.value} value={o.value}>{o.label}</option>)}</select>
    : <input type="search" aria-label={t('entity.filterColumn', { label: c.header })} value={query.filters[c.key] ?? ''} onChange={e => setFilter(c.key, e.target.value)}/>

  const searchBox = searchable && <span className="definition-grid__search entity-grid__search"><Search aria-hidden="true"/><label htmlFor={searchId} className="sr-only">{t('entity.search')}</label>
        <input id={searchId} type="search" value={query.q} placeholder={searchPlaceholder ?? t('entity.searchPlaceholder')} onChange={e => update({ q: e.target.value })}/></span>
  const sortable = columns.some(c => c.sortable && c.value)
  // QA-040: the column headers sort; only the phone layout, which has no header row, offers the separate choice.
  const sortSelect = stacked && sortable && <span className="entity-grid__sort-select"><label htmlFor={sortId}>{t('entity.sortBy')}</label>
        <select id={sortId} value={query.sort ? query.dir + ':' + query.sort : ''} onChange={e => { const [dir, ...key] = e.target.value.split(':')
          update({ sort: key.join(':') || null, dir: dir === 'desc' ? 'desc' : 'asc' }) }}>
          <option value="">—</option>{columns.filter(c => c.sortable && c.value).flatMap(c => [<option key={c.key + 'a'} value={'asc:' + c.key}>{c.header} ↑</option>, <option key={c.key + 'd'} value={'desc:' + c.key}>{c.header} ↓</option>])}
        </select></span>
  const clearFilters = activeFilters.length > 0 && <Button variant="ghost" size="sm" onClick={() => update({ filters: {} })}>{t('entity.clearFilters')}</Button>
  // QA-040: the column filters stand together in one row under the toolbar, each with its column name (not spread over the header).
  const filterRow = showFilters && filterable && !stacked && <div className="entity-grid__filter-row entity-grid__moved-filters" role="group" aria-label={t('entity.columnFilters')}>
    {arranged.filter(inFilterRow).map(c => <span key={c.key} className="entity-grid__filter-field"><span aria-hidden="true">{c.header}</span>{filterOf(c)}</span>)}
  </div>
  const columnChoice = columns.length > 1 ? <fieldset className="data-table__options-group entity-grid__columns">
      <legend className="data-table__options-title">{t('entity.columns')}</legend>
      {arranged.map(c => <label key={c.key}><input type="checkbox" checked={!isHidden(c)} disabled={!isHidden(c) && chosen.length === 1}
        onChange={() => toggleColumn(c)}/>{c.header}</label>)}
    </fieldset> : undefined
  const exportButton = exportable && <Button variant="outline" size="sm" data-command="export" disabled={count === 0} onClick={exportCsv}><Download aria-hidden="true"/>{t('entity.command.export')}</Button>
  const createButton = (c: GridCommand<T>) => { const reason = commandState(c)
        return <Button key={c.key} variant={c.kind === 'new' ? 'default' : 'outline'} size="sm" data-command={c.kind} disabled={!!reason || busy} title={reason ?? undefined}
          onClick={() => start(c)}>{c.kind === 'new' && <Plus aria-hidden="true"/>}{commandLabel(c)}</Button> }
  const selectionBar = selectedRows.length > 0 && recordCommands.length > 0 && <span className="entity-grid__selection" role="group" aria-label={t('selectedCount', { count: selectedRows.length })}>
        <span className="entity-grid__selection-count">{t('selectedCount', { count: selectedRows.length })}</span>
        {recordCommands.filter(c => !selectedRows.every(row => c.hidden?.(row))).map(c => { const reason = commandState(c)
          return <Button key={c.key} variant={c.kind === 'delete' ? 'outline' : 'ghost'} size="sm" data-command={c.kind} data-danger={c.kind === 'delete' || undefined}
            disabled={!!reason || busy} title={reason ?? undefined} onClick={() => start(c)}>{commandLabel(c)}</Button> })}
        <Button variant="ghost" size="sm" onClick={() => setSelected([])}>{t('clearSelection')}</Button>
      </span>
  // A phone shows two toolbar lines: search and Filter, then New beside the vessel choice (or the sort order). Everything else is behind Filter;
  // the number on that button counts the filters of the columns and those the screen itself has set, so that nothing narrows the list unseen.
  const phoneToolbar = () => <>
    {searchBox}
    <Button variant="outline" size="sm" className="entity-grid__filter-toggle" aria-expanded={showPanel} aria-controls={panelId} onClick={() => setShowPanel(v => !v)}>
      <ListFilter aria-hidden="true"/>{t('entity.columnFilters')}{activeFilters.length + screenFilters > 0 && ' '}{activeFilters.length + screenFilters > 0 && <span className="entity-grid__filter-count">{activeFilters.length + screenFilters}</span>}</Button>
    {(createCommands.length > 0 || scope || sortable) && <div className="entity-grid__quick" {...(createCommands.length > 0 ? { role: 'toolbar', 'aria-label': t('entity.commands') } : {})}>{createCommands.slice(0, 1).map(createButton)}{scope || sortSelect}</div>}
    <div id={panelId} className="entity-grid__panel" role="group" aria-label={t('entity.columnFilters')} hidden={!showPanel}>
      {toolbar && <div className="entity-grid__screen" ref={screen} onChange={() => setScreenFilters(countSet(screen.current))}>{toolbar}</div>}
      {scope && sortSelect}
      {filterable && <div className="entity-grid__moved-filters">{columns.filter(inFilterRow).map(c => <span key={c.key}><span aria-hidden="true">{c.header}</span>{filterOf(c)}</span>)}</div>}
      <div className="entity-grid__panel-end">{clearFilters}{columnChoice && <Popover label={t('viewOptions')} trigger={<SlidersHorizontal aria-hidden="true"/>} className="data-table__options">{columnChoice}</Popover>}{exportButton}{createCommands.slice(1).map(createButton)}</div>
    </div>
  </>

  const confirmation = pending && <div className="entity-grid__confirm" role="alertdialog" aria-label={commandLabel(pending.command)} aria-describedby={id + '-confirm'}
      onKeyDown={event => { if (event.key === 'Escape') { event.stopPropagation(); cancel() } }}>
      <p id={id + '-confirm'}>{pending.text}</p>
      <Button size="sm" variant={pending.command.kind === 'delete' ? 'destructive' : 'default'} disabled={busy} onClick={() => void run(pending.command, pending.rows)}>{t('entity.confirm')}</Button>
      <Button ref={confirmCancel} size="sm" variant="outline" disabled={busy} onClick={cancel}>{t('entity.cancel')}</Button>
    </div>

  return <div ref={root} className="entity-grid" data-slot="entity-grid" data-grid-id={id} data-stacked={stacked || undefined} data-tight={(dropped > 0 && dropped === droppable.length) || undefined} aria-busy={loading || busy || undefined}>
    {!stacked && confirmation}
    {error && <div className="entity-grid__error" role="alert"><span>{error}</span>{onRetry && <Button size="sm" variant="outline" onClick={onRetry}>{t('entity.retry')}</Button>}</div>}
    {offlineNote && <p className="entity-grid__offline" role="status">{offlineNote}</p>}
    {columnsNote && !stacked && hiddenKeys.length > 0 && <div className="entity-grid__columns-note" data-testid="grid-columns-note"><ColumnsNote note={columnsNote} hidden={hiddenKeys} openChooser={openChooser}/></div>}
    <DataTable id={id} label={label} language={language} chips={stacked ? undefined : chips} filters={stacked ? phoneToolbar() : <>
      {searchBox}
      {sortSelect}
      {filterable && <Button variant="outline" size="sm" className="entity-grid__filter-toggle" aria-expanded={showFilters} onClick={() => setShowFilters(v => !v)}>
        <ListFilter aria-hidden="true"/>{t('entity.columnFilters')}{activeFilters.length > 0 && <span className="entity-grid__filter-count" aria-hidden="true">{activeFilters.length}</span>}</Button>}
      {clearFilters}
      {scope}
      {toolbar}
    </>} bulk={filterRow || undefined} viewOptions={stacked ? undefined : columnChoice} selection={!stacked && selectionBar || undefined} actions={!stacked && (commands.length > 0 || exportable) ? <div className="entity-grid__commands" role="toolbar" aria-label={t('entity.commands')}>
      {exportButton}
      {createCommands.map(createButton)}
    </div> : undefined}>
      {/* The explicit roles keep the table a table for screen readers when the phone layout changes its display. */}
      <table className="entity-grid__table" role="table" data-row-actions={recordCommands.length > 0 || undefined}>
        <thead role="rowgroup">
          <tr role="row" className="entity-grid__head">
            {selection !== 'none' && <th scope="col" role="columnheader" className="entity-grid__check">
              {selection === 'multi' ? <input ref={headCheck} type="checkbox" aria-label={t('entity.selectAll')} checked={allChecked}
                onChange={() => setSelected(allChecked ? [] : visible.map(rowKey))}/> : <span className="sr-only">{t('entity.select')}</span>}
            </th>}
            {moved.length > 0 && <th scope="col" role="columnheader" className="entity-grid__more"><span className="sr-only">{t('context.details')}</span></th>}
            {shown.map(c => { const Icon = SortIcon(c)
              return <th key={c.key} scope="col" role="columnheader" className={cellClass(c)} data-align={c.align} aria-sort={c.sortable && c.value ? sortState(c) : undefined}>
              {c.sortable && c.value && !stacked ? <button type="button" className="entity-grid__sort" data-sorted={query.sort === c.key || undefined} onClick={() => toggleSort(c)}>
                {c.header}<Icon aria-hidden="true" className="entity-grid__sort-mark"/>
              </button> : c.header}
            </th> })}
            {recordCommands.length > 0 && <th scope="col" role="columnheader" className="entity-grid__row-actions"><span className="sr-only">{t('entity.rowActionsHeader')}</span></th>}
          </tr>
        </thead>
        <tbody role="rowgroup">
          {visible.length === 0 ? loading ? Array.from({ length: 5 }, (_, index) => <tr key={'skeleton-' + index} className="entity-grid__skeleton" aria-hidden="true">
            {Array.from({ length: columnCount }, (_, cell) => <td key={cell}><span/></td>)}</tr>)
            : <tr role="row"><td role="cell" colSpan={columnCount} className="entity-grid__empty">
            {query.q || activeFilters.length ? <span role="status">{t('entity.noMatch')}</span> : <>
              {/* QA-038: one empty state on every list: "Henüz kayıt yok" and the screen's own note when it says more. New stays the one
                  toolbar command (always in sight, also on a phone), so the empty row does not repeat it. */}
              <span role="status">{t('entity.empty')}</span>
              <EmptyNote text={emptyText} language={language}/>
            </>}
          </td></tr>
          : visible.map(row => { const key = rowKey(row), isSelected = selected.includes(key)
            const detail = moved.length > 0 && expanded.includes(key)
            return <Fragment key={key}><tr role="row" data-row-key={key} tabIndex={0} data-selected={isSelected || undefined} aria-label={rowLabel(row)}
              aria-current={key === activeKey ? 'true' : undefined} onClick={event => rowClick(event, row, key)} onDoubleClick={event => rowDouble(event, row)} onKeyDown={event => rowKeyDown(event, row, key)}>
              {selection !== 'none' && <td role="cell" className="entity-grid__check"><label className="entity-grid__pick"><input type={selection === 'single' ? 'radio' : 'checkbox'} name={selection === 'single' ? id + '-pick' : undefined}
                aria-label={t('entity.selectRow', { label: rowLabel(row) })} checked={isSelected} onChange={() => toggleRow(key)}/></label></td>}
              {moved.length > 0 && <td role="cell" className="entity-grid__more"><button type="button" className="entity-grid__more-toggle" aria-expanded={detail} aria-label={t('entity.moreFields', { label: rowLabel(row) })}
                onClick={() => setExpanded(list => list.includes(key) ? list.filter(k => k !== key) : [...list, key])}><ChevronDown aria-hidden="true"/></button></td>}
              {shown.map(c => <td key={c.key} role="cell" className={cellClass(c)} data-align={c.align} data-label={c.header}>{contentOf(c, row)}</td>)}
              {recordCommands.length > 0 && <td role="cell" className="entity-grid__row-actions" data-row-own="">
                <Popover floating label={t('entity.rowActions', { label: rowLabel(row) })} trigger={<Ellipsis aria-hidden="true"/>} className="entity-grid__row-menu">
                  {close => <ul className="pattern-menu">{recordCommands.filter(c => !c.hidden?.(row)).map(c => { const reason = rowState(c, row)
                    return <li key={c.key}><button type="button" className="pattern-menu__item" data-command={c.kind} data-danger={c.kind === 'delete' || undefined} disabled={!!reason || busy}
                      title={reason ?? undefined} onClick={() => { close(); startFor(c, [row]) }}>{commandLabel(c)}</button>{reason && <span className="pattern-menu__reason">{reason}</span>}</li> })}</ul>}
                </Popover>
              </td>}
            </tr>
            {detail && <tr role="row" className="entity-grid__detail"><td role="cell" colSpan={columnCount}><dl>{moved.map(c => <div key={c.key}><dt>{c.header}</dt><dd>{contentOf(c, row)}</dd></div>)}</dl></td></tr>}
            </Fragment> })}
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
    {stacked && <BottomBar>{confirmation || selectionBar || null}</BottomBar>}
    {onOpen && visible.length > 0 && <p className="entity-grid__hint sr-only">{t('entity.rowHint')}</p>}
  </div>
}
