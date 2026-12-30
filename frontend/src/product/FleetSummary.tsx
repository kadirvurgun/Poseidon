import { useEffect, useMemo, useState, type ReactNode } from 'react'
import { EntityGrid, useGridQueryState, type GridColumn } from '../components/patterns'
import type { Locale } from '../i18n'
import { localizedCopy, localizedText } from '../i18n/messages'
import { vessels as readVessels } from './api'
import { isGuid } from './identifiers'
import { operationCopy } from './OperationGrid'
import './fleet-summary.css'

// QA-009 (UAT 30.12.2026): an overview or readiness page of one vessel opened with no vessel in the top bar shows a fleet summary instead
// of a "choose a vessel" list: one row per vessel the server lets the reader read, and opening a row opens the page for that vessel (the
// context bar then keeps it as the top-bar vessel, QA-006). A screen that has per-vessel figures without a vessel passes them as columns;
// otherwise the state of the page is shown as unknown for every vessel. Nothing here states that a vessel is ready: the figures are only
// those the screen read, and a vessel without one stays visibly unknown.
const copy = localizedCopy('FleetSummary_tsx_copy')
export type FleetSummaryVessel = Readonly<{ id: string; code: string; name: string; kind?: string | null; status?: string | null }>
/** A figure the screen read for each vessel. `cell` returns null when it has none for the vessel: the cell then says unknown. */
export type FleetSummaryColumn = Readonly<{ key: string; header: string; cell: (vessel: FleetSummaryVessel) => ReactNode | null; text?: (vessel: FleetSummaryVessel) => string | null }>
const MAX_PAGES = 8

/** The readable vessels (at most eight pages), when the screen did not read them itself. */
function useReadableVessels(given: readonly FleetSummaryVessel[] | undefined) {
  const [state, setState] = useState<{ items: FleetSummaryVessel[]; truncated: boolean } | 'failed' | null>(null), [attempt, setAttempt] = useState(0)
  useEffect(() => {
    if (given) return
    const c = new AbortController()
    void (async () => {
      const items: FleetSummaryVessel[] = []
      let page = await readVessels(0, '', c.signal), pages = 1; items.push(...page.items)
      while (page.hasMore && pages < MAX_PAGES) { page = await readVessels(items.length, '', c.signal); items.push(...page.items); pages++ }
      return { items, truncated: page.hasMore }
    })().then(value => { if (!c.signal.aborted) setState(value) }, () => { if (!c.signal.aborted) setState('failed') })
    return () => c.abort()
  }, [given, attempt])
  if (given) return { data: { items: [...given], truncated: false }, failed: false, retry: () => {} }
  return { data: state && state !== 'failed' ? state : null, failed: state === 'failed', retry: () => { setState(null); setAttempt(n => n + 1) } }
}

export function FleetSummary({ id, language, vessels, open, columns = [], truncated = false }: {
  id: string; language: Locale
  /** The vessels the screen already read for this reader; without them the component reads the reader's vessels itself. */
  vessels?: readonly FleetSummaryVessel[]
  open: (vesselId: string) => void; columns?: readonly FleetSummaryColumn[]; truncated?: boolean
}) {
  const t = copy[language], o = operationCopy(language), [query, setQuery] = useGridQueryState()
  const read = useReadableVessels(vessels)
  const rows = useMemo(() => (read.data?.items ?? []).filter(v => isGuid(v.id)), [read.data])
  const kindWord = (kind: string | null | undefined) => kind === 'Tug' ? localizedText(language, 'pairs.m_306aaabcb4e04a9f') : kind === 'Ship' ? localizedText(language, 'pairs.m_bb1dbfbac5d5c650') : '—'
  const name = (v: FleetSummaryVessel) => `${v.code} · ${v.name}${v.status === 'Retired' ? ` (${o.retired})` : ''}`
  const unknown = <span className="fleet-summary__unknown" data-state="UNKNOWN">{t.unknown}</span>
  const all = useMemo<GridColumn<FleetSummaryVessel>[]>(() => [
    { key: 'vessel', header: o.vessel, value: name, cell: v => <span className="fleet-summary__vessel">{name(v)}</span>, sortable: true, keep: true },
    { key: 'kind', header: t.kind, value: v => v.kind ?? '', text: v => kindWord(v.kind), cell: v => kindWord(v.kind), sortable: true },
    ...(columns.length ? columns.map(c => ({ key: c.key, header: c.header, value: (v: FleetSummaryVessel) => c.text?.(v) ?? '', text: (v: FleetSummaryVessel) => c.text?.(v) ?? t.unknown,
      cell: (v: FleetSummaryVessel) => c.cell(v) ?? unknown })) : [{ key: 'state', header: t.state, value: () => '', text: () => t.unknown, cell: () => unknown }]),
  ], [columns, language]) // eslint-disable-line react-hooks/exhaustive-deps
  return <section className="fleet-summary" aria-labelledby={`${id}-fleet-title`} data-testid="fleet-summary">
    <h2 id={`${id}-fleet-title`}>{t.title}</h2>
    <p className="fleet-summary__intro">{t.intro}</p>
    {(truncated || read.data?.truncated) && <p role="note" data-state="truncated">{o.truncated.replace('{{count}}', String(rows.length))}</p>}
    <EntityGrid id={`${id}-fleet`} label={t.title} mode="client" columns={all} rows={rows} rowKey={v => v.id} rowLabel={name}
      query={query} onQueryChange={setQuery} selection="single" onOpen={v => open(v.id.toLowerCase())} exportName={`${id}-fleet`}
      commands={[{ key: 'view', kind: 'view', run: picked => open(picked[0].id.toLowerCase()) }]}
      emptyText={t.noVessels} loading={!read.data && !read.failed} error={read.failed ? t.loadError : null} onRetry={read.retry} language={language}/>
  </section>
}
