import { useEffect, useMemo, useState } from 'react'
import type { GridColumn } from '../components/patterns'
import { DateTimeText } from '../components/DateTimeText'
import { formatMaybeDate } from '../lib/datetime'
import { Badge } from '../components/ui/badge'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { ApiError } from './api'
import { OperationGrid, operationCopy } from './OperationGrid'
import { dailyApi, type DailyFleetItem, type DailyFleetPage } from './daily-operations-api'
import type { DailyKind } from './daily-report-fields'
import { cancelCopy, cancelLabel, CancelledBadge } from './RecordCancellation'

// OP-05 (docs/analysis/product-ux-gap-20261211.md §2.2): noon report, deck log and engine log open on the records of that kind across
// every vessel in the reader's scope. Opening a row goes to that vessel's record view; New asks for a vessel the server says the reader
// may write on and opens that vessel's new-draft flow. Rows are declared drafts: a recorded review is never shown as verified or ready.
const copy = localizedCopy('DailyFleet_tsx_copy')
export const dailyFleetCopy = (language: Locale) => copy[language]

// UX-OPS-GRID: with one vessel chosen the same grid lists that vessel's records.
export function DailyReportGrid({ kind, label, language, vessel = null, onOpen, onNew, onEdit, onCancel, onVessel }: {
  kind: DailyKind; label: string; language: Locale; vessel?: string | null; onOpen: (row: DailyFleetItem) => void; onNew: (vesselId: string) => void; onEdit: (row: DailyFleetItem) => void; onCancel: (row: DailyFleetItem) => void; onVessel?: (vesselId: string) => void
}) {
  const t = copy[language], o = operationCopy(language)
  const [page, setPage] = useState<DailyFleetPage | null>(null), [error, setError] = useState<string | null>(null), [attempt, setAttempt] = useState(0)
  useEffect(() => {
    const c = new AbortController()
    dailyApi.fleet(kind, c.signal, vessel).then(p => { if (!c.signal.aborted) { setError(null); setPage(p) } })
      .catch(e => { if (!c.signal.aborted) setError(e instanceof ApiError ? e.code ?? String(e.status) : 'network') })
    return () => c.abort()
  }, [kind, vessel, attempt])
  const columns = useMemo<GridColumn<DailyFleetItem>[]>(() => [
    { key: 'day', keep: true, header: t.day, value: r => r.day.value ?? '', sortable: true, filter: { kind: 'text' },
      cell: r => r.day.state === 'Known' ? <DateTimeText value={r.day.value}/> : r.day.state === 'Unknown' ? <Badge tone="unknown">{t.unknown}</Badge> : t.notEntered },
    { key: 'revision', header: t.revision, value: r => r.revision, sortable: true },
    { key: 'review', keep: true, header: t.review, value: r => r.cancelled ? 'CANCELLED' : r.reviewState, sortable: true,
      filter: { kind: 'select', options: [{ value: 'PENDING', label: t.reviewPending }, { value: 'RECORDED_UNASSESSED', label: t.reviewRecorded }, { value: 'CANCELLED', label: cancelCopy[language].cancelled }] },
      cell: r => r.cancelled ? <CancelledBadge language={language}/> : <Badge tone="unknown">{r.reviewState === 'PENDING' ? t.reviewPending : t.reviewRecorded}</Badge> },
    { key: 'savedAt', header: o.savedAt, value: r => r.savedAt, cell: r => <DateTimeText value={r.savedAt}/>, sortable: true },
  ], [t, o, language])
  const vessels = (page?.fleet ?? []).filter(v => vessel === null || v.id === vessel)
  return <section aria-label={label} data-daily-fleet={kind}>
    {page?.coverage.includes('VesselScopeLimitExceeded') && <p role="note" data-state="vessel-limit">{t.vesselLimit}</p>}
    <OperationGrid onVessel={onVessel} id={`daily-${kind.toLowerCase()}`} label={label} language={language} rows={page?.items ?? []} vessels={vessels} columns={columns}
      rowLabel={r => `${r.day.value ? formatMaybeDate(r.day.value, { locale: language }) : t.notEntered} · ${r.vesselCode}`} truncated={page?.truncated ?? false} onOpen={onOpen} onNew={onNew} extraCommands={[{ key: 'edit', kind: 'edit', hidden: r => !r.canEdit, run: ([r]) => onEdit(r) },
        { key: 'cancel', kind: 'delete', selection: 'one', label: cancelLabel(language), hidden: r => !r.canCancel, run: ([r]) => onCancel(r) }]}
      emptyText={t.empty} loading={page === null && error === null} error={error} onRetry={() => { setError(null); setPage(null); setAttempt(n => n + 1) }}/>
  </section>
}
