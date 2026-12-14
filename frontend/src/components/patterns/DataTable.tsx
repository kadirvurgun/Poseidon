import { useCallback, useState, type ReactNode } from 'react'
import type { Locale } from '../../i18n'
import { SlidersHorizontal } from 'lucide-react'
import { Popover } from './Popover'
import { SegmentedControl } from './SegmentedControl'
import { usePatternText } from './text'
import { useUndoToast } from './UndoToast'
import './patterns.css'

export type Density = 'comfortable' | 'compact'
export type FilterChip = Readonly<{ key: string; label: string; onRemove: () => void; /** Local, reversible removal only: offers a 6 s undo. */ onRestore?: () => void }>
/** A saved view is a device-local preference (localStorage), never a server record and never shared with other users. */
export type SavedViewOption = Readonly<{ current: string; apply: (value: string) => void }>
type Stored = { density?: Density; view?: string }

const storageKey = (id: string) => 'poseidon.view.' + id
function readStored(id: string): Stored {
  try {
    const raw = localStorage.getItem(storageKey(id)), value = raw ? JSON.parse(raw) as unknown : null
    if (!value || typeof value !== 'object') return {}
    const v = value as Record<string, unknown>
    return { density: v.density === 'compact' || v.density === 'comfortable' ? v.density : undefined, view: typeof v.view === 'string' && v.view.length <= 2000 ? v.view : undefined }
  } catch { return {} }
}
function writeStored(id: string, patch: Stored) {
  try { localStorage.setItem(storageKey(id), JSON.stringify({ ...readStored(id), ...patch })) } catch { /* Private mode: the preference lives for this view only. */ }
}

/** Density preference of one table, kept on this device. */
export function useTableDensity(id: string): [Density, (value: Density) => void] {
  const [density, setDensity] = useState<Density>(() => readStored(id).density ?? 'comfortable')
  const change = useCallback((value: Density) => { setDensity(value); writeStored(id, { density: value }) }, [id])
  return [density, change]
}

/**
 * DESIGN-D2-20261206 (KayitListe): the record list frame. It wraps an ordinary <table> (the screen keeps its own rows,
 * links and commands) and adds: a filter toolbar slot, removable filter chips, comfortable 48 px / compact 36 px rows,
 * the selected-row inline-start line (rows mark themselves with data-selected / aria-current), status chips, a footer,
 * an optional bulk bar and a device-local saved view.
 * The scroll container is the table's direct parent, so components/data-table.css (U-12) keeps applying:
 * horizontal scrolling inside the page and position:relative for screen-reader-only cell content.
 */
export function DataTable({ id, label, children, filters, chips, footer, bulk, savedView, viewOptions, actions, language, className }: {
  id: string; label: string; children: ReactNode
  filters?: ReactNode; chips?: readonly FilterChip[]; footer?: ReactNode; bulk?: ReactNode; savedView?: SavedViewOption
  /** DESIGN-01: extra entries of the view-options popover (e.g. column visibility), next to the row density. */
  viewOptions?: ReactNode
  /** DESIGN-01: commands at the end of the toolbar (export, the primary "New"). */
  actions?: ReactNode
  language?: Locale; className?: string
}) {
  const t = usePatternText(language)
  const [density, setDensity] = useTableDensity(id)
  const [saved, setSaved] = useState(() => readStored(id).view ?? null)
  const [note, setNote] = useState<string | null>(null)
  const undo = useUndoToast(language)
  const remove = (chip: FilterChip) => {
    chip.onRemove()
    if (chip.onRestore) undo.offer(t('filterRemoved', { label: chip.label }), chip.onRestore)
  }
  return <div className={['data-table', className].filter(Boolean).join(' ')} data-density={density} data-slot="data-table" data-table-id={id}>
    <div className="data-table__toolbar">
      {filters}
      {chips && chips.length > 0 && <ul className="data-table__chips" aria-label={t('activeFilters')}>{chips.map(chip => <li key={chip.key} className="filter-chip">
        <span>{chip.label}</span>
        <button type="button" className="filter-chip__remove" aria-label={t('removeFilter', { label: chip.label })} onClick={() => remove(chip)}>×</button>
      </li>)}</ul>}
      <span className="data-table__toolbar-spacer"/>
      {savedView && <span className="data-table__view">
        <button type="button" className="segmented-control__option" onClick={() => { writeStored(id, { view: savedView.current }); setSaved(savedView.current); setNote(t('viewSaved')) }}>{t('saveView')}</button>
        {saved !== null && saved !== savedView.current && <button type="button" className="segmented-control__option" onClick={() => savedView.apply(saved)}>{t('applyView')}</button>}
        {note && <span className="data-table__view-note" role="status">{note}</span>}
      </span>}
      <Popover label={t('viewOptions')} trigger={<SlidersHorizontal aria-hidden="true"/>} className="data-table__options">
        <div className="data-table__options-group">
          <span className="data-table__options-title">{t('density')}</span>
          <SegmentedControl label={t('density')} value={density} onChange={setDensity}
            options={[{ value: 'comfortable', label: t('comfortable') }, { value: 'compact', label: t('compact') }]}/>
        </div>
        {viewOptions}
      </Popover>
      {actions}
    </div>
    {bulk}
    <div className="data-table__frame">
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
