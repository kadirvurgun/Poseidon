import { useEffect, useMemo, useState } from 'react'
import type { GridColumn, GridCommand } from '../components/patterns'
import { DateTimeText } from '../components/DateTimeText'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { ApiError } from './api'
import { OperationGrid } from './OperationGrid'
import { FleetSummary } from './FleetSummary'
import { tugJobStateLabel } from './TugJobLifecycle'
import { tugFleetApi, tugJobStates, type TugFleetJob, type TugFleetPage, type TugJobState } from './tug-api'
import { tugLabel } from './tug-labels'
import { occurring } from './ListGrid'
import { JobNumber } from './TugJobNumber'

// OP-05 (docs/analysis/product-ux-gap-20261211.md §2.2): the tug pages open on the jobs, or the tugs, of every tug in the reader's
// scope instead of a bare "choose a vessel" line. Opening a row goes to the page's own one-tug view; New (job board only) asks for a
// tug the server says the reader may write on. The rows are entered request facts; readiness stays on the job record.
const copy = localizedCopy('TugFleet_tsx_copy'), towage = localizedCopy('Towage_tsx_copy'), operations = localizedCopy('TugOperations_tsx_copy')
export const tugFleetCopy = (language: Locale) => copy[language]

function useTugFleet(state: TugJobState | undefined, vessel?: string) {
  const [page, setPage] = useState<TugFleetPage | null>(null), [error, setError] = useState<string | null>(null), [attempt, setAttempt] = useState(0)
  useEffect(() => {
    const c = new AbortController()
    tugFleetApi.jobs(c.signal, { ...(vessel ? { vesselId: vessel } : {}), ...(state ? { state } : {}) }).then(p => { if (!c.signal.aborted) { setError(null); setPage(p) } })
      .catch(e => { if (!c.signal.aborted) setError(e instanceof ApiError ? e.code ?? String(e.status) : 'network') })
    return () => c.abort()
  }, [state, vessel, attempt])
  // The jobs of a duty page change while it is open: the list is read again quietly, the present rows stay until the answer is there.
  useEffect(() => {
    const again = () => { if (navigator.onLine) setAttempt(n => n + 1) }, timer = window.setInterval(again, 60000)
    window.addEventListener('online', again)
    return () => { window.clearInterval(timer); window.removeEventListener('online', again) }
  }, [])
  return { page, error, loading: page === null && error === null, retry: () => { setError(null); setPage(null); setAttempt(n => n + 1) } }
}

export function TugJobGrid({ id, language, state, vessel, show, onOpen, onNew, onVessel, extraCommands }: {
  id: string; language: Locale; state?: TugJobState; onOpen: (row: TugFleetJob) => void; onNew?: (vesselId: string) => void
  /** One tug: the same grid filtered to it. */
  vessel?: string
  /** The towage pages show the state of the plan or of the briefing of each job. */
  show?: 'plan' | 'briefing'
  onVessel?: (vesselId: string) => void; extraCommands?: readonly GridCommand<TugFleetJob>[]
}) {
  const t = copy[language], { page, error, loading, retry } = useTugFleet(state, vessel)
  const columns = useMemo<GridColumn<TugFleetJob>[]>(() => { const word = (v: string | null) => v === null ? t.notSet : (towage[language] as Record<string, string>)['state_' + v] ?? v
    const extra = (key: 'planState' | 'briefingState', header: string): GridColumn<TugFleetJob> => ({ key, keep: true, header, value: r => word(r[key]), sortable: true, filter: occurring(page?.items ?? [], r => word(r[key]), v => v) })
    return [
    { key: 'jobNumber', header: t.jobNumber, value: r => r.jobNumber, cell: r => <JobNumber value={r.jobNumber}/>, sortable: true, filter: { kind: 'text' } },
    { key: 'state', keep: true, header: t.state, value: r => r.state, cell: r => tugJobStateLabel(r.state, language), sortable: true,
      filter: { kind: 'select', options: tugJobStates.map(s => ({ value: s, label: tugJobStateLabel(s, language) })) } },
    ...(show === 'plan' ? [extra('planState', towage[language].planState)] : show === 'briefing' ? [extra('briefingState', operations[language].briefing)] : []),
    { key: 'priority', header: t.priority, value: r => r.priority ?? '', cell: r => r.priority ? tugLabel(r.priority, language) : t.notSet, sortable: true },
    { key: 'jobType', header: t.jobType, value: r => r.jobType ?? '', cell: r => r.jobType ? tugLabel(r.jobType, language) : t.notSet, sortable: true },
    // UAT-QA-016: the served vessel and the requested time stay in sight in the all-tugs view, as in the one-tug view.
    { key: 'assisted', keep: true, header: t.assisted, value: r => r.assistedVessel ?? '', cell: r => r.assistedVessel ?? t.notSet, sortable: true, filter: { kind: 'text' } },
    { key: 'start', keep: true, header: t.start, value: r => r.requestedStart ?? '', cell: r => r.requestedStart ? <DateTimeText value={r.requestedStart}/> : t.notSet, sortable: true },
    { key: 'missing', header: t.missing, value: r => r.missingCount, sortable: true },
  ] }, [t, language, show, page])
  return <section aria-label={t.jobs} data-tug-fleet="jobs">
    {page?.coverage.includes('VesselScopeLimitExceeded') && <p role="note" data-state="vessel-limit">{t.vesselLimit}</p>}
    <OperationGrid id={id} label={t.jobs} language={language} rows={page?.items ?? []} vessels={(page?.fleet ?? []).filter(v => !vessel || v.id === vessel)} columns={columns}
      rowLabel={r => `${r.jobNumber} · ${r.vesselCode}`} truncated={page?.truncated ?? false} onOpen={onOpen} onNew={onNew ?? null} onVessel={onVessel} extraCommands={extraCommands}
      emptyText={t.noJobs} loading={loading} error={error} onRetry={retry}/>
  </section>
}

// A page whose record is the tug itself (equipment readiness, daily log, drydock, history) opens on the tugs of the reader's scope.
type TugRow = Readonly<{ id: string; vesselId: string; vesselCode: string; vesselName: string }>
const noColumns: GridColumn<TugRow>[] = [], noRows: TugRow[] = []
export function TugVesselGrid({ id, language, onOpen }: { id: string; language: Locale; onOpen: (vesselId: string) => void }) {
  const t = copy[language], { page, error, loading, retry } = useTugFleet(undefined)
  // QA-009 (UAT 30.12.2026): once the tugs are read, the fleet summary (one row per tug; a row opens the page for that tug). Until then the
  // empty grid says that the list is loading or could not be read.
  if (page) return <section data-tug-fleet="tugs"><FleetSummary id={id} language={language} vessels={page.fleet} open={onOpen}
    truncated={page.coverage.includes('VesselScopeLimitExceeded')}/></section>
  return <section aria-label={t.tugs} data-tug-fleet="tugs">
    <OperationGrid id={id} label={t.tugs} language={language} rows={noRows} vessels={[]} columns={noColumns}
      rowLabel={r => `${r.vesselCode} · ${r.vesselName}`} truncated={false}
      onOpen={r => onOpen(r.vesselId)} onNew={null} emptyText={t.noTugs} loading={loading} error={error} onRetry={retry}/>
  </section>
}
