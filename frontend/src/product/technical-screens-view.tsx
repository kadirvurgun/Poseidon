import { useEffect, useState, type ReactNode } from 'react'
import { localizedCopy, localizedText } from '../i18n/messages'
import type { Locale } from '../i18n'
import { EntityGrid, defaultGridQuery, useGridQueryState, usePatternText, type GridColumn, type GridCommand, type GridValue } from '../components/patterns'
import { Button } from '../components/ui/button'
import { ApiError } from './api'
import { sparesCopy } from './CriticalSparesWorkspace'
import { technicalCopy } from './DefectLifecyclePanel'
import { pmsCopy } from './PmsPanels'
import './pms-panels.css'
import './technical-records.css'
import { presentText, presentValue } from '../lib/present-value'
import { SystemValue } from '../components/CodeLabel'
import { problemText } from './request-problem'

export const screensCopy = localizedCopy('TechnicalScreens_tsx_copy')
// Existing labels are reused from the owning modules; only new words live in this catalogue.
export const copyOf = (language: Locale) => ({ s: screensCopy[language], t: technicalCopy[language], p: pmsCopy[language], c: sparesCopy[language], language,
  equipment: localizedText(language, 'pairs.m_77e9d3d4c2e4b44f'), workOrder: localizedText(language, 'pairs.m_9654434147f84cde'), maker: localizedText(language, 'pairs.m_1740a7b3ca48db26'),
  model: localizedText(language, 'pairs.m_62352f83d423a51b'), serial: localizedText(language, 'pairs.m_de1ce634c1fdfc49'), system: localizedText(language, 'pairs.m_0e986037a7ebffd5'),
  location: localizedText(language, 'pairs.m_1062fe03d49acbec'), findings: localizedText(language, 'pairs.m_515d575bb23c0ba2'), status: localizedText(language, 'pairs.m_2abd66dba746a7de'),
  trigger: localizedText(language, 'pairs.m_3a79b494843d5477'), jobTitle: localizedText(language, 'pairs.m_fa3e5e76e1977a4f'), notes: localizedText(language, 'pairs.m_0fb9c90ba8619153'),
  commissioned: localizedText(language, 'pairs.m_277d70874b980dc5'), plan: localizedText(language, 'pairs.m_2546e6e66d60b12f') })
export type Copy = ReturnType<typeof copyOf>
// A server code without a label stays visible as the code; it never becomes a supported state.
export const word = (copy: Readonly<Record<string, string>>, prefix: string, code: string) => Object.hasOwn(copy, prefix + code) ? copy[prefix + code] : code
export const name = (code: string | null | undefined, title: string | null | undefined) => [code, title].filter(Boolean).join(' · ')
export type Go = (href: string) => void

// One independent read. A failed section stays failed on its own; it never empties into "no records".
export function Read<T>({ load, x, children }: { load: (signal: AbortSignal) => Promise<T>; x: Copy; children: (value: T, reload: () => void) => ReactNode }) {
  const [tick, setTick] = useState(0), [state, setState] = useState<{ load: unknown; tick: number; value?: T; issue?: ApiError } | null>(null)
  useEffect(() => {
    const controller = new AbortController()
    load(controller.signal).then(value => { if (!controller.signal.aborted) setState({ load, tick, value }) },
      error => { if (!controller.signal.aborted) setState({ load, tick, issue: error instanceof ApiError ? error : new ApiError(0, 'network') }) })
    return () => controller.abort()
  }, [load, tick])
  const current = state?.load === load && state.tick === tick ? state : null, reload = () => setTick(n => n + 1)
  if (!current) return <p role="status">{x.t.loading}</p>
  if (current.issue) return <div role="alert" className="technical-banner"><p>{current.issue.status === 403 ? x.t.forbidden : current.issue.status === 0 ? x.t.offline : problemText(current.issue, x.t.error)}</p>
    <Button variant="outline" onClick={reload}>{x.t.reload}</Button></div>
  return <>{children(current.value as T, reload)}</>
}

// facts: what the grid sorts, filters and exports for a cell that is not plain text.
export type ColumnFacts<T> = { value: (row: T) => GridValue; options?: readonly { value: string; label: string }[]
  /** Stays in the row on a narrow list; the other columns move into the row detail. */
  keep?: boolean }
export type Column<T> = readonly [heading: string, cell: (row: T) => ReactNode, facts?: ColumnFacts<T>]
const plain = (value: ReactNode): value is string | number => typeof value === 'string' || typeof value === 'number'
/** The columns of the standard grid. Without facts a column of plain text (told from the rows) sorts and exports as it is shown; one of buttons or badges does not. */
export const gridColumns = <T,>(columns: readonly Column<T>[], x: Copy, rows: readonly T[] = []): GridColumn<T>[] => columns.map(([header, cell, facts], index) => {
  const value = facts?.value ?? (rows.some(row => plain(cell(row))) ? (row: T) => { const shown = cell(row); return typeof shown === 'string' ? presentText(shown, x.language) : plain(shown) ? shown : null } : undefined)
  return { key: `c${index}`, header, ...(facts?.keep ? { keep: true } : {}), cell: row => presentValue(cell(row), x.language) || x.t.notSet, ...(value ? { value, sortable: true } : {}), ...(facts?.options ? { filter: { kind: 'select' as const, options: facts.options } } : {}) }
})
/** Yeni, Görüntüle and the steps of a record. A list without them is read only. */
export type GridSteps<T> = { rowLabel?: (row: T) => string; onOpen?: (row: T) => void; create?: { label?: string; run: () => void } | null; commands?: readonly GridCommand<T>[]; exportName?: string
  /** The query of the list is kept in the address (the main list of a page whose address reader accepts it). */
  url?: boolean
  /** The address has just changed with the query. */
  onUrl?: () => void
  /** More filters of the page, in the toolbar row of the grid. */
  toolbar?: ReactNode }
// The standard grid behind the columns of the technical and safety screens; `search` says what the search reads.
// tally={false}: the row counter is left out where a number of safety records would work as an unpublished metric (64.01).
export function Grid<T>({ rows, id, columns, search, caption, x, tally = true, rowLabel, onOpen, create, commands = [], exportName, url = false, onUrl, toolbar }: { rows: readonly T[]; id: (row: T) => string; columns: readonly Column<T>[]; search: (row: T) => string; caption: string; x: Copy; tally?: boolean } & GridSteps<T>) {
  const [query, change] = useGridQueryState({ url }), setQuery = (next: typeof query) => { change(next); onUrl?.() }, pt = usePatternText(x.language)
  const needle = query.q.trim().toLocaleLowerCase(x.language), found = needle ? rows.filter(r => search(r).toLocaleLowerCase(x.language).includes(needle)) : rows
  if (!rows.length && !create) return <p role="status">{x.s.empty}</p>
  const steps: GridCommand<T>[] = [...(create ? [{ key: 'new', kind: 'new' as const, label: create.label, run: create.run }] : []), ...(onOpen ? [{ key: 'view', kind: 'view' as const, run: (picked: readonly T[]) => onOpen(picked[0]) }] : []), ...commands]
  // Without the tally only the way to the other rows is left of the pager: neither a range nor a number of pages.
  const size = query.pageSize || defaultGridQuery.pageSize, page = Math.min(query.page, Math.max(1, Math.ceil(found.length / size)))
  const quiet = found.length <= size ? null : <div className="entity-grid__footer"><nav className="entity-grid__pager" aria-label={pt('entity.paging')}>
    <Button variant="outline" size="sm" disabled={page <= 1} onClick={() => setQuery({ ...query, page: page - 1 })}>{pt('entity.previous')}</Button>
    <Button variant="outline" size="sm" disabled={page * size >= found.length} onClick={() => setQuery({ ...query, page: page + 1 })}>{pt('entity.next')}</Button></nav></div>
  return <EntityGrid id={`technical-${caption}`.replace(/[^\p{L}\p{N}-]+/gu, '-').toLowerCase()} label={caption} language={x.language} mode="client" rows={found} columns={gridColumns(columns, x, rows)} rowKey={id} rowLabel={rowLabel ?? (r => search(r).trim().slice(0, 80) || id(r).slice(0, 8))}
    query={query} onQueryChange={setQuery} externalSearch selection={onOpen || commands.length ? 'single' : 'none'} onOpen={onOpen} commands={steps} emptyText={x.s.empty} exportName={tally ? exportName : undefined}
    searchPlaceholder={x.s.search} toolbar={toolbar} footer={tally ? undefined : quiet}/>
}

export const Panel = ({ title, children }: { title: string; children: ReactNode }) => <section className="technical-panel" aria-label={title}><h2>{title}</h2>{children}</section>
/** A list page: the grid itself is the content, without a card and without a second visible title. */
export const ListSection = ({ title, children }: { title: string; children: ReactNode }) => <section aria-label={title}><h2 className="sr-only">{title}</h2>{children}</section>
export const Facts = ({ rows, x }: { rows: readonly (readonly [string, ReactNode])[]; x: Copy }) => <dl className="technical-facts">{rows.map(([term, value]) => <div key={term} style={{ display: 'contents' }}><dt>{term}</dt><dd>{presentValue(value, x.language) || x.t.notSet}</dd></div>)}</dl>
// 13.05 / 59.04 fields that no record or connected source holds: named and unknown, never blank or zero.
export function Missing({ fields, x }: { fields: readonly string[]; x: Copy }) {
  return <section className="technical-panel technical-section" data-state="UNKNOWN" aria-label={x.s.missingTitle}><h2>{x.s.missingTitle}</h2><p>{x.s.missingText}</p>
    <ul>{fields.map(f => <li key={f}>{word(x.s, 'f_', f)}: <strong>{x.t.unknown}</strong></li>)}</ul></section>
}
export const Unavailable = ({ reason, x }: { reason: string | null; x: Copy }) => <p role="status" data-state="UNKNOWN">{x.t.sst_UNKNOWN}{reason && <> · <SystemValue value={reason}/></>}</p>
