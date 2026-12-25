import { isGuid } from './identifiers'

// UX-OPS-GRID: the address of one record of an operation page. The grid keeps its query (q, sort, filters, page) in the same address, so
// "back to the list" restores it. `record` opens the record on its vessel, `mode` its edit or its cancel/withdraw form, `kind` is the record
// book of a page with several books and `list=all` says that the record was opened from the list of every vessel.
export const isGridKey = (key: string) => ['q', 'sort', 'dir', 'page', 'pageSize'].includes(key) || key.startsWith('f.')
export type RecordMode = 'view' | 'edit' | 'remove'
export type RecordRoute = Readonly<{ record: string | null; mode: RecordMode; kind: string | null; all: boolean }>
/** The command screens whose records open on a grid. */
export const recordScreens = ['voyage-live', 'watch-handover', 'arrival-readiness', 'cargo-applicability', 'imdg-control', 'bulk-cargo-readiness', 'environmental-ops', 'colreg-navigation', 'ship-operations', 'master-sms-review', 'crew-appraisals', 'emissions',
  // PO UAT 23.12.2026 "Grid olmayan sayfalar": the ballast water, load line and MARPOL record books open on the same grid.
  'bwm-compliance', 'loadline-control', 'environmental-records'] as const
export const isRecordScreen = (screen: string) => (recordScreens as readonly string[]).includes(screen)
const own = ['record', 'mode', 'kind', 'list']
/** The record screens with more than one record book: `kind` names the book. */
const bookScreens = ['environmental-ops', 'environmental-records', 'bwm-compliance']

/** null: the address is not a record address of this screen. */
export function readRecordRoute(screen: string, params: URLSearchParams): RecordRoute | null {
  const keys = [...params.keys()].filter(k => k !== 'vessel')
  if (keys.length === 0) return { record: null, mode: 'view', kind: null, all: false }
  const grid = isRecordScreen(screen) || screen === 'operations-workspace'
  if (!grid || keys.some(k => params.getAll(k).length > 1 || !isGridKey(k) && (!isRecordScreen(screen) || !own.includes(k)))) return null
  const record = params.get('record'), mode = params.get('mode'), kind = params.get('kind'), list = params.get('list')
  if (record !== null && (!params.has('vessel') || record !== 'new' && !isGuid(record)) || mode !== null && (record === null || record === 'new' || mode !== 'edit' && mode !== 'remove') ||
    kind !== null && (!bookScreens.includes(screen) || !/^[A-Z_]{2,40}$/.test(kind)) || list !== null && (list !== 'all' || record === null)) return null
  return { record: record?.toLowerCase() ?? null, mode: (mode ?? 'view') as RecordMode, kind, all: list === 'all' }
}

/** The address of a page whose records open on a grid: `?vessel=`, the grid query and the record. */
export function recordPageRoute(screen: string, location: { pathname: string; search: string }): { vessel: string | null; record: string | null; mode: RecordMode; invalid: boolean } {
  const params = new URLSearchParams(location.search), vessel = params.get('vessel'), route = readRecordRoute(screen, params)
  const invalid = route === null || location.pathname.replace(/\/$/, '') !== '/app/' + screen || params.getAll('vessel').length > 1 || vessel !== null && !isGuid(vessel)
  return invalid ? { vessel: null, record: null, mode: 'view', invalid } : { vessel: vessel?.toLowerCase() ?? null, record: route.record, mode: route.mode, invalid }
}

const build = (path: string, params: URLSearchParams) => path + (params.size ? `?${params}` : '')
/** The address of a record (or of `new`) from the present address; the grid query is kept. */
export function recordHref(path: string, search: string, vessel: string, record: string, mode: RecordMode = 'view', kind?: string | null): string {
  const now = new URLSearchParams(search), next = new URLSearchParams()
  for (const [k, v] of now) if (isGridKey(k)) next.set(k, v)
  next.set('vessel', vessel); next.set('record', record)
  if (mode !== 'view') next.set('mode', mode)
  const book = kind ?? now.get('kind'); if (book) next.set('kind', book)
  if (now.get('list') === 'all' || now.get('record') === null && now.get('vessel') === null) next.set('list', 'all')
  return build(path, next)
}
/** The list the record was opened from, with its query. */
export function recordListHref(path: string, search: string): string {
  const now = new URLSearchParams(search), next = new URLSearchParams()
  for (const [k, v] of now) if (isGridKey(k) || k === 'kind' || k === 'vessel' && now.get('list') !== 'all') next.set(k, v)
  return build(path, next)
}
/** What a record view needs to move between its modes and back to its list. */
export type RecordNav = Readonly<{ record: string; mode: RecordMode; href: (record: string, mode?: RecordMode) => string; back: string; go: (href: string) => void }>

/** Pages with the vessel in the path (daily logs, fuel and port records, downtime, departure) keep the list of a record the same way. */
export type ListState = { grid?: string; all?: boolean }
export const isListKey = (key: string) => isGridKey(key) || key === 'list'
export function readListState(params: URLSearchParams): ListState {
  const grid = new URLSearchParams([...params].filter(([k]) => isGridKey(k))).toString()
  return { ...(grid ? { grid } : {}), ...(params.get('list') === 'all' ? { all: true } : {}) }
}
export function writeListState(params: URLSearchParams, state: ListState) {
  for (const [k, v] of new URLSearchParams(state.grid ?? '')) if (isGridKey(k)) params.set(k, v)
  if (state.all) params.set('list', 'all')
}
/** The list state for a record opened now from the grid: its query, and whether the grid showed every vessel. */
export const listStateNow = (vessel: string | null): ListState => ({ ...readListState(new URLSearchParams([...new URLSearchParams(window.location.search)].filter(([k]) => isGridKey(k)))), ...(vessel === null ? { all: true } : {}) })
/** An address of a list page with the present query of its grid (a changed page filter keeps the search and the column filters, not the page). */
export function withGridQuery(href: string, search = window.location.search): string {
  const [path, query = ''] = href.split('?'), params = new URLSearchParams(query)
  for (const [k, v] of new URLSearchParams(search)) if (isGridKey(k) && k !== 'page') params.set(k, v)
  return build(path, params)
}

/** Pages with the vessel in the path whose record is `id`, its empty form `new=1` and its forms `mode` (recommendations, voice drafts, risk assessments, changes). */
export type PathRecord = { vessel: string | null; id: string | null; create?: boolean; mode?: Exclude<RecordMode, 'view'>; list?: ListState }
export const pathRecordKey = (key: string) => key === 'mode' || isListKey(key)
/** The mode and the list of such an address; `bad` when they do not fit the record. */
export function readPathRecord(params: URLSearchParams, id: string | null): Pick<PathRecord, 'mode' | 'list'> & { bad: boolean } {
  const mode = params.get('mode'), list = params.get('list'), state = readListState(params), edit = mode === 'edit' || mode === 'remove'
  return { bad: [...params.keys()].some(k => pathRecordKey(k) && params.getAll(k).length !== 1) || mode !== null && (!edit || id === null) || list !== null && (list !== 'all' || id === null && params.get('new') === null),
    ...(edit && id !== null ? { mode } : {}), ...(state.grid || state.all ? { list: state } : {}) }
}
export function pathRecordHref(path: string, r: PathRecord): string {
  const params = new URLSearchParams()
  if (r.id) params.set('id', r.id); else if (r.create) params.set('new', '1')
  if (r.id && r.mode) params.set('mode', r.mode)
  if (r.list) writeListState(params, r.id || r.create ? r.list : { grid: r.list.grid })
  return build(path + (r.vessel ? `/${r.vessel}` : ''), params)
}
/** The list a record was opened from, with its query. */
export const pathListHref = (path: string, r: PathRecord) => pathRecordHref(path, { vessel: r.list?.all ? null : r.vessel, id: null, list: r.list })
/** Opens a record, its form or the empty form from the grid of `from` (null: every vessel). */
export const pathOpener = (path: string, from: string | null, go: (href: string) => void) => (vessel: string, id: string, mode: RecordMode = 'view') =>
  go(pathRecordHref(path, { vessel, id: id === 'new' ? null : id, create: id === 'new', ...(mode !== 'view' ? { mode } : {}), list: listStateNow(from) }))

// ---- Addresses that name their record in their own keys (the tug screens) ----
/** Adds the form of a record and the list it was opened from to an address that already names the record. */
export function withRecordState(href: string, state: { mode?: RecordMode; list?: ListState }): string {
  const [path, query = ''] = href.split('?'), params = new URLSearchParams(query)
  if (state.mode && state.mode !== 'view') params.set('mode', state.mode); else params.delete('mode')
  if (state.list) writeListState(params, state.list)
  return build(path, params)
}
/** The list of such a screen: of one vessel, or of every vessel when the record was opened there. */
export const vesselListHref = (path: string, vessel: string, list?: ListState) =>
  withRecordState(vessel && !list?.all ? `${path}?vessel=${vessel}` : path, { list: list?.grid ? { grid: list.grid } : undefined })
