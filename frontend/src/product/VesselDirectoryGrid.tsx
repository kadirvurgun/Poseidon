import type { ReactNode } from 'react'
import { Badge } from '../components/ui/badge'
import { EntityGrid, defaultGridQuery, type GridColumn, type GridQuery } from '../components/patterns'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { presentTitle } from '../lib/synthetic-text'
import type { Vessel } from './directory-contract'

// UX-OPS-GRID: the fleet of the workspace in the standard grid. The server searches (code or name), filters by kind and pages by 25 without a total,
// so the grid sorts nothing and its pager only says which page it is. A vessel is never deleted here: it is taken out of use on its definition
// record, which asks for the reason and keeps the history.
const registry = localizedCopy('VesselRegistryWorkspace_tsx_copy')
export const retireVesselHref = (vessel: string) => `/app/vessel-registry/${vessel}?action=retire`
export type VesselDirectoryCopy = Readonly<{ fleet: string; code: string; name: string; kind: string; ship: string; tug: string; empty: string; create: string }>

export function VesselDirectoryGrid({ language, t, rows, loading, search, kind, page, hasMore, disabled, canCreate, footer, onSearch, onKind, onPage, onCreate, onView, onEdit, onRetire }: {
  language: Locale; t: VesselDirectoryCopy; rows: readonly Vessel[]; loading: boolean; search: string; kind: string; page: number; hasMore: boolean; disabled: boolean
  /** The directory manager of the tenant: creates vessels and changes their status. The server decides each change again. */
  canCreate: boolean; footer: ReactNode; onSearch: (value: string) => void; onKind: (value: string) => void; onPage: (page: number) => void
  onCreate: () => void; onView: (row: Vessel) => void; onEdit: (row: Vessel) => void; onRetire: (row: Vessel) => void
}) {
  const r = registry[language], kindName = (value: string) => value === 'Tug' ? t.tug : t.ship
  const columns: GridColumn<Vessel>[] = [{ key: 'code', header: t.code, value: v => v.code, cell: v => <bdi dir="ltr" translate="no">{v.code}</bdi> }, { key: 'name', header: t.name, value: v => presentTitle(v.name) },
    { key: 'kind', header: t.kind, value: v => v.kind, cell: v => kindName(v.kind), filter: { kind: 'select', options: [{ value: 'Ship', label: t.ship }, { value: 'Tug', label: t.tug }] } },
    { key: 'status', header: r.colStatus, value: v => v.status, cell: v => <Badge tone="neutral" data-status={v.status}>{v.status === 'Active' ? r.statusActive : r.statusRetired}</Badge> }]
  const query: GridQuery = { ...defaultGridQuery, q: search, page, filters: kind ? { kind } : {} }
  const change = (next: GridQuery) => { if (next.q !== search) onSearch(next.q); else if ((next.filters.kind ?? '') !== kind) onKind(next.filters.kind ?? ''); else if (next.page !== page && (next.page < page || hasMore)) onPage(next.page) }
  const locked = () => disabled ? r.forbidden : null
  return <EntityGrid id="fleet" label={t.fleet} language={language} mode="server" rows={rows} columns={columns} rowKey={v => v.id} rowLabel={v => `${v.code} · ${presentTitle(v.name)}`} total={rows.length} query={query} onQueryChange={change}
    loading={loading} emptyText={t.empty} footer={footer} selection="single" onOpen={onView} commands={[
      ...(canCreate ? [{ key: 'new', kind: 'new' as const, label: t.create, disabledReason: locked, run: onCreate }] : []),
      { key: 'view', kind: 'view', run: ([v]) => onView(v) }, { key: 'edit', kind: 'edit', hidden: v => !v.canEdit, disabledReason: locked, run: ([v]) => onEdit(v) },
      { key: 'retire', kind: 'retire', selection: 'one', hidden: v => !canCreate || !v.canEdit || v.status !== 'Active', disabledReason: locked, run: ([v]) => onRetire(v) }]}/>
}
