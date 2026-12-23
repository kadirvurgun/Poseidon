import { useLayoutEffect, useRef, useState, type ReactNode } from 'react'
import type { Locale } from '../../i18n'
import { SlidersHorizontal } from 'lucide-react'
import { Popover } from './Popover'
import { usePatternText } from './text'
import { useUndoToast } from './UndoToast'
import './patterns.css'

export type FilterChip = Readonly<{ key: string; label: string; onRemove: () => void; /** Local, reversible removal only: offers a 6 s undo. */ onRestore?: () => void }>
/** A saved view is a device-local preference (localStorage), never a server record and never shared with other users. */
export type SavedViewOption = Readonly<{ current: string; apply: (value: string) => void }>
type Stored = { view?: string }

const storageKey = (id: string) => 'poseidon.view.' + id
function readStored(id: string): Stored {
  try {
    const raw = localStorage.getItem(storageKey(id)), value = raw ? JSON.parse(raw) as unknown : null
    if (!value || typeof value !== 'object') return {}
    const v = value as Record<string, unknown>
    return { view: typeof v.view === 'string' && v.view.length <= 2000 ? v.view : undefined }
  } catch { return {} }
}
function writeStored(id: string, patch: Stored) {
  try { localStorage.setItem(storageKey(id), JSON.stringify({ ...readStored(id), ...patch })) } catch { /* Private mode: the preference lives for this view only. */ }
}

/**
 * A double click starts with a click that selects the row: if the toolbar grew at that moment, the second click would land on another row.
 * The selection stands in the free space of the toolbar line. When it does not fit there, it lies over the toolbar (never over the rows) and
 * the covered controls leave the tab order until the selection ends.
 */
function useSelectionPlace(active: boolean) {
  const ref = useRef<HTMLDivElement>(null)
  // After every layout: the words of the selection change with the number of rows and with the language.
  useLayoutEffect(() => {
    const toolbar = ref.current, bar = toolbar?.querySelector<HTMLElement>(':scope > .data-table__toolbar-spacer > .data-table__selection')
    if (!active || !toolbar || !bar?.parentElement) return
    const free = bar.parentElement, others = [...toolbar.children].filter(child => child !== free)
    const place = () => {
      bar.removeAttribute('data-cover'); free.removeAttribute('data-cover')
      const cover = bar.offsetWidth > free.clientWidth
      for (const element of [bar, free]) element.toggleAttribute('data-cover', cover)
      for (const other of others) other.toggleAttribute('inert', cover)
    }
    place()
    const observer = typeof ResizeObserver === 'function' ? new ResizeObserver(place) : null
    observer?.observe(toolbar)
    return () => { observer?.disconnect(); for (const other of others) other.removeAttribute('inert') }
  })
  return ref
}

/**
 * DESIGN-D2-20261206 (KayitListe): the record list frame. It wraps an ordinary <table> (the screen keeps its own rows,
 * links and commands) and adds: a filter toolbar slot, removable filter chips, one fixed dense ERP row height (DESIGN-02: 36 px rows,
 * 34 px header, 13 px text; the comfortable/compact switch is gone),
 * the selected-row inline-start line (rows mark themselves with data-selected / aria-current), status chips, a footer,
 * an optional bulk bar and a device-local saved view.
 * The scroll container is the table's direct parent, so components/data-table.css (U-12) keeps applying:
 * horizontal scrolling inside the page and position:relative for screen-reader-only cell content.
 */
export function DataTable({ id, label, children, filters, chips, footer, bulk, savedView, viewOptions, actions, selection, language, className }: {
  id: string; label: string; children: ReactNode
  filters?: ReactNode; chips?: readonly FilterChip[]; footer?: ReactNode; bulk?: ReactNode; savedView?: SavedViewOption
  /** DESIGN-01: entries of the view-options popover (e.g. column visibility). */
  viewOptions?: ReactNode
  /** DESIGN-01: commands at the end of the toolbar (export, the primary "New"). */
  actions?: ReactNode
  /** What can be done with the selected rows. It never takes part in the layout, so selecting a row cannot move the rows. */
  selection?: ReactNode
  language?: Locale; className?: string
}) {
  const t = usePatternText(language)
  const [saved, setSaved] = useState(() => readStored(id).view ?? null)
  const [note, setNote] = useState<string | null>(null)
  const undo = useUndoToast(language)
  const toolbar = useSelectionPlace(!!selection)
  const remove = (chip: FilterChip) => {
    chip.onRemove()
    if (chip.onRestore) undo.offer(t('filterRemoved', { label: chip.label }), chip.onRestore)
  }
  return <div className={['data-table', className].filter(Boolean).join(' ')} data-density="compact" data-slot="data-table" data-table-id={id}>
    {/* DESIGN-02 (List artboard): one white panel: toolbar row, the dense table and its footer. */}
    <div className="data-table__frame">
      <div className="data-table__toolbar" ref={toolbar}>
        {filters}
        {chips && chips.length > 0 && <ul className="data-table__chips" aria-label={t('activeFilters')}>{chips.map(chip => <li key={chip.key} className="filter-chip">
          <span>{chip.label}</span>
          <button type="button" className="filter-chip__remove" aria-label={t('removeFilter', { label: chip.label })} onClick={() => remove(chip)}>×</button>
        </li>)}</ul>}
        <span className="data-table__toolbar-spacer">{selection && <span className="data-table__selection">{selection}</span>}</span>
        {savedView && <span className="data-table__view">
          <button type="button" className="segmented-control__option" onClick={() => { writeStored(id, { view: savedView.current }); setSaved(savedView.current); setNote(t('viewSaved')) }}>{t('saveView')}</button>
          {saved !== null && saved !== savedView.current && <button type="button" className="segmented-control__option" onClick={() => savedView.apply(saved)}>{t('applyView')}</button>}
          {note && <span className="data-table__view-note" role="status">{note}</span>}
        </span>}
        {viewOptions && <Popover label={t('viewOptions')} trigger={<SlidersHorizontal aria-hidden="true"/>} className="data-table__options">{viewOptions}</Popover>}
        {actions}
      </div>
      {bulk}
      <div className="data-table__scroll" role="region" aria-label={t('tableRegion', { label })} tabIndex={0}>{children}</div>
      {footer && <p className="data-table__footer">{footer}</p>}
    </div>
    {undo.node}
  </div>
}

/**
 * The bulk bar appears only when rows are selected and only offers commands the screen already supports for each
 * selected row (no new server operation is introduced by this pattern).
 */
export function DataTableBulkBar({ count, onClear, children, language }: { count: number; onClear: () => void; children: ReactNode; language?: Locale }) {
  const t = usePatternText(language)
  if (count <= 0) return null
  return <div className="data-table-bulk" role="region" aria-label={t('bulkActions')}>
    <span className="data-table-bulk__count" role="status">{t('selectedCount', { count: count })}</span>
    {children}
    <button type="button" className="undo-toast__undo" onClick={onClear}>{t('clearSelection')}</button>
  </div>
}
