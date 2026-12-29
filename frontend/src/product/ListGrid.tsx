import type { ReactNode } from 'react'
import { EntityGrid, useGridQueryState, type GridColumn, type GridCommand, type GridQuery } from '../components/patterns'
import { DrawerLayout } from '../components/manage/drawer'
import type { Locale } from '../i18n'
import { useFormTarget } from './form-target'

// UX-LIST-GRID (PO 15.12.2026: every screen with a list of records opens on the standard grid): one frame for the record lists of the people,
// regulation, audit, cyber and culture pages. View is always the first row action; the screen adds Edit and its own cancel, withdraw or retire
// step from what the server allows for that record. The query stays out of the address unless the page says otherwise: many of these lists
// search names, and several pages accept only opaque identifiers in their address.
// The state of a record is never the column that is cut or moved away when the list is narrow.
const stateKeys = ['state', 'status', 'presence', 'lifecycle', 'decision']
const keeping = <T,>(columns: readonly GridColumn<T>[]) => columns.map(c => c.keep === undefined && stateKeys.includes(c.key) ? { ...c, keep: true } : c)

export function ListGrid<T>({ id, label, language, rows, columns, rowKey, rowLabel, onOpen, create, commands = [], loading = false, emptyText, exportName, footer, searchable, searchPlaceholder, toolbar, scope, activeKey, mode, total, openOnClick, query, onQueryChange, url = false, prefix, initial, panel }: {
  id: string; label: string; language: Locale; rows: readonly T[]; columns: readonly GridColumn<T>[]; rowKey: (row: T) => string; rowLabel: (row: T) => string
  /** View: the record page, or the panel beside the list. */
  onOpen: (row: T) => void
  /** New; null or false when the reader may not add a record. `blocked` keeps the button visible and says why it is off. */
  create?: { label?: string; run: () => void; blocked?: string | null } | null | false
  commands?: readonly GridCommand<T>[]; loading?: boolean; emptyText?: ReactNode; exportName?: string; footer?: ReactNode; searchable?: boolean; searchPlaceholder?: string; toolbar?: ReactNode
  /** The vessel choice: stays in sight beside New on a phone. */
  scope?: ReactNode
  activeKey?: string | null; mode?: 'client' | 'server'; total?: number; openOnClick?: boolean; query?: GridQuery; onQueryChange?: (query: GridQuery) => void
  /** The record or the new form beside the list (DefinitionPanel); null while nothing is open. */
  panel?: ReactNode
  /** Keeps the query in the address (pages whose address reader accepts the grid keys). */
  url?: boolean; prefix?: string; initial?: Partial<GridQuery>
}) {
  const [own, setOwn] = useGridQueryState({ url, prefix, initial })
  useFormTarget(panel != null)
  const grid = <EntityGrid id={id} label={label} language={language} mode={mode ?? 'client'} total={total} rows={rows} columns={keeping(columns)} rowKey={rowKey} rowLabel={rowLabel} selection="single"
    query={query ?? own} onQueryChange={onQueryChange ?? setOwn} onOpen={onOpen} openOnClick={openOnClick} activeKey={activeKey} loading={loading} emptyText={emptyText} exportName={exportName}
    footer={footer} searchable={searchable} searchPlaceholder={searchPlaceholder} toolbar={toolbar} scope={scope}
    commands={[...(create ? [{ key: 'new', kind: 'new' as const, label: create.label, disabledReason: () => create.blocked ?? null, run: create.run }] : []),
      { key: 'view', kind: 'view', run: picked => onOpen(picked[0]) }, ...commands]}/>
  return panel === undefined ? grid : <DrawerLayout list={grid} drawer={panel} listLabel={label}/>
}

/** Values that occur in the rows as filter options, in their shown words. */
export const occurring = <T,>(rows: readonly T[], read: (row: T) => string | null, word: (value: string) => string) =>
  ({ kind: 'select' as const, options: [...new Set(rows.map(read).filter((v): v is string => v !== null && v !== ''))].map(value => ({ value, label: word(value) })) })
