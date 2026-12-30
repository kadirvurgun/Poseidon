import { isValidElement, useCallback, useEffect, useId, useRef, useState, type KeyboardEvent, type ReactNode } from 'react'
import type { Locale } from '../../i18n'
import { Button } from '../ui/button'
import { DetailDrawer, DrawerLayout } from '../manage/drawer'
import { PublishFlow, type PublishStage } from '../manage/publish-flow'
import { EntityGrid, readStoredGridQuery, storeGridQuery, type GridColumn, type GridCommand, type GridFilter, type GridQuery, type GridValue } from './EntityGrid'
import type { FieldSize } from './RecordFacts'
import { FieldError } from './RecordForm'
import { usePatternText } from './text'
import './patterns.css'

/**
 * UAT2-DEFS-20261207 (PO 022 "Parametreler ve tanımlar", 030 "Ayar ve tanım", 004 "Kayıt listesi ve detay"):
 * the definition list. Category chips above the one standard record grid (EntityGrid: search, column filters, sort, paging,
 * export, "New" in the toolbar, the row action menu); a row click opens the side panel (view, edit, add) next to the list.
 * DEF-GRID-20261215 (PO: "all definition screens must have a grid with new, edit, delete and view"): the grid and the row
 * menu come from EntityGrid, so every definition screen looks and behaves the same. "View" is always offered; the other
 * commands come from the screen, which takes them from the server (allowedActions / can* flags). A command the caller may
 * never run is left out; one that this record does not allow is shown disabled with its reason.
 */
export type DefinitionColumn<T> = Readonly<{ key: string; header: ReactNode; cell: (row: T) => ReactNode; className?: string
  /** Plain value for sorting, column filters and export; by default the text of the cell. */
  value?: (row: T) => GridValue; filter?: GridFilter; align?: 'start' | 'end'
  /** QA-027: see GridColumn.defaultHidden (false keeps a column in sight in a wide list, as the modules of a permission matrix). */
  defaultHidden?: boolean }>
export type DefinitionCategory = Readonly<{ key: string; label: ReactNode; count?: number }>

/** The plain text of a cell (used for sort and export when the column gives no value of its own). */
export function nodeText(node: ReactNode): string {
  if (node === null || node === undefined || typeof node === 'boolean') return ''
  if (Array.isArray(node)) return node.map(nodeText).filter(text => text !== '').join(' ').replace(/\s+/g, ' ').trim()
  if (isValidElement<{ children?: ReactNode; value?: unknown }>(node)) return node.props.children === undefined && typeof node.props.value === 'string' ? node.props.value : nodeText(node.props.children)
  return typeof node === 'object' ? '' : String(node)
}

export function DefinitionGrid<T>({ id, label, rows, rowKey, rowTitle, rowMeta, titleHeader, columns, selected, onSelect, categories, category, onCategory,
  search, onSearch, searchPlaceholder, filters, toolbar, panel, empty, language, commands = [], exportName, footer, columnsNote }: {
  id: string; label: string; rows: readonly T[]; rowKey: (row: T) => string
  /** The name shown in the first column; it is also the row's button text. */
  rowTitle: (row: T) => ReactNode; rowMeta?: (row: T) => ReactNode; titleHeader: ReactNode
  columns: readonly DefinitionColumn<T>[]; selected?: string | null; onSelect: (key: string) => void
  categories?: readonly DefinitionCategory[]; category?: string; onCategory?: (key: string) => void
  search?: string; onSearch?: (value: string) => void; searchPlaceholder?: string
  filters?: ReactNode; toolbar?: ReactNode; panel?: ReactNode; empty?: ReactNode; total?: number; language?: Locale
  /** New, Edit, Deactivate / Activate, Delete and the screen's own commands; "View" opens the row and is always there. */
  commands?: readonly GridCommand<T>[]
  /** Export file name; null when the screen must not offer an export. */
  exportName?: string | null
  /** Replaces the range and pager line (a list that the screen pages itself). */
  footer?: ReactNode
  /** See EntityGrid.columnsNote: a line about the columns waiting in the column chooser. */
  columnsNote?: (hidden: readonly string[], openChooser: () => void) => ReactNode
}) {
  const t = usePatternText(language)
  // QA-012: the list query (search, filters, sort, page, rows per page) is kept for this tab, so leaving to a record or saving an edit
  // and coming back to the list restores it. A screen that owns the search text gets its kept text back once.
  const storeKey = 'poseidon.grid.definition.' + id
  const [query, setQueryState] = useState<GridQuery>(() => readStoredGridQuery(storeKey, { q: '', sort: null, dir: 'asc', page: 1, pageSize: 50, filters: {} }) ?? { q: '', sort: null, dir: 'asc', page: 1, pageSize: 50, filters: {} })
  const setQuery = (next: GridQuery) => { setQueryState(next); storeGridQuery(storeKey, next) }
  const restoredSearch = useRef(false)
  useEffect(() => {
    if (restoredSearch.current) return
    restoredSearch.current = true
    if (onSearch && !search && query.q) onSearch(query.q)
  }, []) // eslint-disable-line react-hooks/exhaustive-deps
  // The panel closed and nothing else took the focus: back to the row it belonged to.
  const root = useRef<HTMLDivElement>(null), openRow = useRef<string | null>(null), hasPanel = !!panel
  useEffect(() => {
    if (hasPanel) { openRow.current = selected ?? null; return }
    const key = openRow.current
    openRow.current = null
    if (key === null || (document.activeElement && document.activeElement !== document.body)) return
    [...root.current?.querySelectorAll<HTMLElement>('tr[data-row-key]') ?? []].find(row => row.dataset.rowKey === key)?.focus()
  }, [hasPanel, selected])
  const titleText = (row: T) => nodeText(rowTitle(row)) || rowKey(row)
  const gridColumns: GridColumn<T>[] = [
    { key: '_name', header: nodeText(titleHeader), sortable: true, className: 'definition-grid__name', value: titleText,
      cell: row => { const key = rowKey(row)
        return <><button type="button" className="definition-grid__open" aria-expanded={key === selected} onClick={event => { event.stopPropagation(); onSelect(key) }}>{rowTitle(row)}</button>
          {rowMeta && <span className="definition-grid__meta">{rowMeta(row)}</span>}</> } },
    ...columns.map(c => ({ key: c.key, header: nodeText(c.header), cell: c.cell, className: c.className, sortable: true, filter: c.filter, align: c.align, defaultHidden: c.defaultHidden,
      value: c.value ?? ((row: T) => nodeText(c.cell(row))) })),
  ]
  // The screen that owns the search text has already applied it to the rows (it may match fields that are not shown).
  const external = !!onSearch
  const change = (next: GridQuery) => { if (external && next.q !== (search ?? '')) onSearch(next.q); setQuery(next) }
  const list = <div ref={root} className="definition-grid" data-slot="definition-grid" data-grid-id={id}>
    {categories && categories.length > 0 && onCategory && <div className="definition-grid__chips" role="group" aria-label={t('grid.categories')}>
      {categories.map(c => <button key={c.key} type="button" className="definition-grid__chip" aria-pressed={c.key === category} onClick={() => onCategory(c.key)}>
        <span>{c.label}</span>{c.count !== undefined && <span className="definition-grid__chip-count">{c.count}</span>}
      </button>)}
    </div>}
    <EntityGrid id={id} label={label} language={language} columns={gridColumns} rows={rows} rowKey={rowKey} rowLabel={titleText} selection="none"
      query={external ? { ...query, q: search ?? '' } : query} onQueryChange={change} externalSearch={external} searchPlaceholder={searchPlaceholder ?? t('grid.searchPlaceholder')}
      commands={[{ key: 'view', kind: 'view', run: picked => onSelect(rowKey(picked[0])) }, ...commands]} onOpen={row => onSelect(rowKey(row))} openOnClick activeKey={selected}
      toolbar={filters} scope={toolbar} emptyText={empty} exportName={exportName === null ? undefined : exportName ?? id} footer={footer} columnsNote={columnsNote}/>
  </div>
  return <DrawerLayout list={list} drawer={panel ?? null} listLabel={label}/>
}

/**
 * The side panel of one definition: eyebrow, title, the mono key, the draft → approval → published strip (server facts
 * only; 'unknown' never reads as published), the body, and the action bar at the bottom.
 */
export function DefinitionPanel({ title, eyebrow, code, stage, onClose, children, actions, fourEyes = false, testId, language }: {
  title: ReactNode; eyebrow?: ReactNode; code?: ReactNode; stage?: PublishStage; onClose?: () => void; children: ReactNode
  actions?: ReactNode; fourEyes?: boolean; testId?: string; language?: Locale
}) {
  return <DetailDrawer title={title} eyebrow={eyebrow} onClose={onClose} focusOnOpen data-testid={testId}>
    <div className="definition-panel">
      {code && <p className="definition-panel__code">{code}</p>}
      {stage && <PublishFlow stage={stage} language={language}/>}
      {children}
      {fourEyes && <FourEyesNote language={language}/>}
      {actions && <div className="definition-panel__actions">{actions}</div>}
    </div>
  </DetailDrawer>
}

/** "Kendi önerinizi onaylayamazsınız": shown next to a decision; the server enforces the rule (separation_of_duties). */
export function FourEyesNote({ language, children }: { language?: Locale; children?: ReactNode }) {
  const t = usePatternText(language)
  return <p className="definition-panel__note" role="note" data-slot="four-eyes">{children ?? t('fourEyes')}</p>
}

/** Current value / allowed range tiles at the top of a panel. */
export function DefinitionFacts({ items }: { items: readonly Readonly<{ key: string; label: ReactNode; value: ReactNode }>[] }) {
  return <dl className="definition-facts">{items.map(i => <div key={i.key}><dt>{i.label}</dt><dd>{i.value}</dd></div>)}</dl>
}

/** A labelled field with its hint and its error right next to it (never only at the top of the page). */
export function FormField({ id, label, hint, error, required, children, language, size }: {
  id: string; label: ReactNode; hint?: ReactNode; error?: string | null; required?: boolean; children: ReactNode; language?: Locale; size?: FieldSize
}) {
  const t = usePatternText(language)
  return <div className="form-field" data-size={size} data-invalid={error ? 'true' : undefined}>
    <label htmlFor={id}>{label}{required && <span className="form-field__required"> ({t('field.required')})</span>}</label>
    {children}
    {hint && <p id={`${id}-hint`} className="form-field__hint">{hint}</p>}
    <FieldError id={`${id}-error`} message={error}/>
  </div>
}
/** Props that tie an input to its hint and error (use with FormField). */
export const fieldProps = (id: string, error?: string | null, hint = false) => ({
  id, 'aria-invalid': error ? true as const : undefined,
  'aria-describedby': [hint ? `${id}-hint` : null, error ? `${id}-error` : null].filter(Boolean).join(' ') || undefined,
})

/**
 * A button for an irreversible command (publish, retire, reject, close). The first press opens a confirmation in place
 * (an alert dialog with Cancel and the named action); only the second, explicit press runs it. Escape cancels.
 */
export function ConfirmAction({ label, title, description, confirmLabel, onConfirm, disabled, variant = 'default', size, language }: {
  label: ReactNode; title?: ReactNode; description?: ReactNode; confirmLabel?: ReactNode; onConfirm: () => void; disabled?: boolean
  variant?: 'default' | 'outline' | 'destructive'; size?: 'sm' | 'default'; language?: Locale
}) {
  const t = usePatternText(language), [open, setOpen] = useState(false), titleId = useId(), bodyId = useId()
  const cancelRef = useRef<HTMLButtonElement>(null), openerRef = useRef<HTMLButtonElement>(null)
  useEffect(() => { if (open) cancelRef.current?.focus() }, [open])
  const close = () => { setOpen(false); openerRef.current?.focus() }
  const key = (event: KeyboardEvent) => { if (event.key === 'Escape') { event.stopPropagation(); close() } }
  return <span className="confirm-action">
    <Button ref={openerRef} variant={variant} size={size} disabled={disabled} aria-haspopup="dialog" aria-expanded={open} onClick={() => setOpen(true)}>{label}</Button>
    {open && <div className="confirm-action__dialog" role="alertdialog" aria-modal="false" aria-labelledby={titleId} aria-describedby={bodyId} onKeyDown={key}>
      <p id={titleId} className="confirm-action__title">{title ?? t('confirm.title')}</p>
      <p id={bodyId} className="confirm-action__body">{description ?? t('confirm.body')}</p>
      <span className="confirm-action__buttons">
        <Button ref={cancelRef} variant="outline" size="sm" onClick={close}>{t('confirm.cancel')}</Button>
        <Button variant={variant === 'destructive' ? 'destructive' : 'default'} size="sm" disabled={disabled} onClick={() => { setOpen(false); onConfirm() }}>{confirmLabel ?? label}</Button>
      </span>
    </div>}
  </span>
}

/**
 * "Delete" of one record in its own view, next to Edit and Deactivate. It is permanent, so the question names the record; a
 * record other records use cannot be deleted: the button stays visible, disabled, and `blocked` says why and what to do instead.
 */
export function DeleteRecord({ confirm, blocked, onDelete, busy, language }: { confirm: string; blocked: string | null; onDelete: () => void; busy?: boolean; language?: Locale }) {
  const t = usePatternText(language), label = t('entity.command.delete')
  if (blocked) return <Button variant="outline" disabled title={blocked} data-command="delete">{label}</Button>
  return <ConfirmAction variant="destructive" label={label} title={label} description={confirm} confirmLabel={t('entity.confirm')} disabled={busy} onConfirm={onDelete} language={language}/>
}

/** One success toast at a time (role=status, 5 s, Escape or × closes). Used after the server confirmed a command. */
export function useSuccessToast(language?: Locale) {
  const t = usePatternText(language)
  const [toast, setToast] = useState<{ id: number; message: ReactNode } | null>(null), counter = useRef(0)
  const show = useCallback((message: ReactNode) => setToast({ id: ++counter.current, message }), [])
  const close = useCallback(() => setToast(null), [])
  useEffect(() => {
    if (!toast) return
    const timer = setTimeout(close, 5000)
    return () => clearTimeout(timer)
  }, [toast, close])
  const node = <div className="undo-toast-region" aria-live="polite">{toast && <div key={toast.id} role="status" className="undo-toast success-toast" data-slot="success-toast"
    onKeyDown={event => { if (event.key === 'Escape') close() }}>
    <span className="undo-toast__mark" aria-hidden="true">✓</span><span className="undo-toast__text">{toast.message}</span>
    <button type="button" className="undo-toast__close" aria-label={t('dismiss')} onClick={close}>×</button>
  </div>}</div>
  return { show, close, node }
}

/** Case- and accent-insensitive match of a search text against several fields (Turkish İ/ı aware). */
export function matchesSearch(query: string, ...fields: readonly (string | null | undefined)[]): boolean {
  const fold = (value: string) => value.toLocaleLowerCase('tr').normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/ı/g, 'i')
  const q = fold(query.trim())
  return !q || fields.some(f => f != null && fold(f).includes(q))
}
