import { useEffect, useMemo, useState } from 'react'
import type { GridColumn } from '../components/patterns'
import { DateTimeText } from '../components/DateTimeText'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { ApiError } from './api'
import { OperationGrid } from './OperationGrid'
import { tugJobStateLabel } from './TugJobLifecycle'
import { tugFleetApi, tugJobStates, type TugFleetJob, type TugFleetPage, type TugJobState } from './tug-api'
import { tugLabel } from './tug-labels'

// OP-05 (docs/analysis/product-ux-gap-20261211.md §2.2): the tug pages open on the jobs, or the tugs, of every tug in the reader's
// scope instead of a bare "choose a vessel" line. Opening a row goes to the page's own one-tug view; New (job board only) asks for a
// tug the server says the reader may write on. The rows are entered request facts; readiness stays on the job record.
const copy = localizedCopy('TugFleet_tsx_copy')
export const tugFleetCopy = (language: Locale) => copy[language]

function useTugFleet(state: TugJobState | undefined) {
  const [page, setPage] = useState<TugFleetPage | null>(null), [error, setError] = useState<string | null>(null), [attempt, setAttempt] = useState(0)
  useEffect(() => {
    const c = new AbortController()
    tugFleetApi.jobs(c.signal, state ? { state } : {}).then(p => { if (!c.signal.aborted) { setError(null); setPage(p) } })
      .catch(e => { if (!c.signal.aborted) setError(e instanceof ApiError ? e.code ?? String(e.status) : 'network') })
    return () => c.abort()
  }, [state, attempt])
  return { page, error, loading: page === null && error === null, retry: () => { setError(null); setPage(null); setAttempt(n => n + 1) } }
}

export function TugJobGrid({ id, language, state, onOpen, onNew }: {
  id: string; language: Locale; state?: TugJobState; onOpen: (row: TugFleetJob) => void; onNew?: (vesselId: string) => void
}) {
  const t = copy[language], { page, error, loading, retry } = useTugFleet(state)
  const columns = useMemo<GridColumn<TugFleetJob>[]>(() => [
    { key: 'jobNumber', header: t.jobNumber, value: r => r.jobNumber, sortable: true, filter: { kind: 'text' } },
    { key: 'state', header: t.state, value: r => r.state, cell: r => tugJobStateLabel(r.state, language), sortable: true,
      filter: { kind: 'select', options: tugJobStates.map(s => ({ value: s, label: tugJobStateLabel(s, language) })) } },
    { key: 'priority', header: t.priority, value: r => r.priority ?? '', cell: r => r.priority ? tugLabel(r.priority, language) : t.notSet, sortable: true },
    { key: 'jobType', header: t.jobType, value: r => r.jobType ?? '', cell: r => r.jobType ? tugLabel(r.jobType, language) : t.notSet, sortable: true },
    { key: 'assisted', header: t.assisted, value: r => r.assistedVessel ?? '', cell: r => r.assistedVessel ?? t.notSet, sortable: true, filter: { kind: 'text' } },
    { key: 'start', header: t.start, value: r => r.requestedStart ?? '', cell: r => r.requestedStart ? <DateTimeText value={r.requestedStart}/> : t.notSet, sortable: true },
    { key: 'missing', header: t.missing, value: r => r.missingCount, sortable: true },
  ], [t, language])
  return <section aria-label={t.jobs} data-tug-fleet="jobs">
    <p role="note">{t.entered}</p>
    {page?.coverage.includes('VesselScopeLimitExceeded') && <p role="note" data-state="vessel-limit">{t.vesselLimit}</p>}
    <OperationGrid id={id} label={t.jobs} language={language} rows={page?.items ?? []} vessels={page?.fleet ?? []} columns={columns}
      rowLabel={r => `${r.jobNumber} · ${r.vesselCode}`} truncated={page?.truncated ?? false} onOpen={onOpen} onNew={onNew ?? null}
      emptyText={t.noJobs} loading={loading} error={error} onRetry={retry}/>
  </section>
}

// A page whose record is the tug itself (equipment readiness, daily log, drydock, history) opens on the tugs of the reader's scope.
type TugRow = Readonly<{ id: string; vesselId: string; vesselCode: string; vesselName: string }>
const noColumns: GridColumn<TugRow>[] = []
export function TugVesselGrid({ id, language, onOpen }: { id: string; language: Locale; onOpen: (vesselId: string) => void }) {
  const t = copy[language], { page, error, loading, retry } = useTugFleet(undefined)
  const rows = useMemo<TugRow[]>(() => (page?.fleet ?? []).map(v => ({ id: v.id, vesselId: v.id, vesselCode: v.code, vesselName: v.name })), [page])
  return <section aria-label={t.tugs} data-tug-fleet="tugs">
    <OperationGrid id={id} label={t.tugs} language={language} rows={rows} vessels={page?.fleet ?? []} columns={noColumns}
      rowLabel={r => `${r.vesselCode} · ${r.vesselName}`} truncated={page?.coverage.includes('VesselScopeLimitExceeded') ?? false}
      onOpen={r => onOpen(r.vesselId)} onNew={null} emptyText={t.noTugs} loading={loading} error={error} onRetry={retry}/>
  </section>
}
