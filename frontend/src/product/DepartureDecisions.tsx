import { useMemo, type ReactNode } from 'react'
import type { GridColumn } from '../components/patterns'
import { DateTimeText } from '../components/DateTimeText'
import { Badge } from '../components/ui/badge'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { Facts, hrCopy, HrState, useHrData } from './hr-shared'
import { RecordGrid } from './OperationRecordGrids'
import { RecordHead } from './OperationRecordView'
import { operationRecordsApi, type DepartureRow } from './operation-records-api'

// UX-OPS-GRID (PO: "Kalkış hazırlığı ve Kaptan kararı'nda da grid yok"): the recorded decisions of the Master on every ship in scope. A decision
// is a signed safety record: it is viewed here, never edited, cancelled or deleted. A new one starts with a new assessment of the ship and
// replaces nothing; whether an earlier decision still fits is told only by that assessment.
const copy = localizedCopy('DepartureReadiness_tsx_copy'), dashboard = localizedCopy('CommandDashboard_tsx_copy')
const word = (t: (typeof copy)[Locale], key: string) => (t as Record<string, string>)[key] ?? key
const decisions = ['HOLD', 'DENY', 'RELEASE'], states = ['READY', 'CONDITIONAL', 'NOT_READY', 'REVIEW_REQUIRED']
const stateBadge = (t: (typeof copy)[Locale], state: string) => <Badge tone={state === 'NOT_READY' ? 'danger' : state === 'READY' ? 'info' : 'warning'} data-readiness={state}>{word(t, state)}</Badge>
const span = (r: DepartureRow): ReactNode => <><DateTimeText value={r.windowFrom}/> – <DateTimeText value={r.windowTo}/></>

// Assessing a departure only reads; every reader may start one. Recording the decision stays with the appointed Master.
const load = async (only: string | null, signal: AbortSignal) => { const page = await operationRecordsApi.departures(only, signal); return { ...page, canWrite: true, fleet: page.fleet.map(v => ({ ...v, canWrite: true })) } }
export function DepartureDecisionGrid({ vessel, language, onOpen, onNew, onVessel }: { vessel: string | null; language: Locale; onOpen: (vessel: string, id: string) => void; onNew: (vessel: string) => void; onVessel: (vessel: string) => void }) {
  const t = copy[language]
  const columns = useMemo<GridColumn<DepartureRow>[]>(() => [
    { key: 'decision', header: t.decisions, value: r => r.decision, cell: r => <Badge tone="neutral" data-decision={r.decision}>{word(t, 'decision_' + r.decision)}</Badge>, sortable: true, filter: { kind: 'select', options: decisions.map(value => ({ value, label: word(t, 'decision_' + value) })) } },
    { key: 'assessed', header: t.assessment, value: r => r.assessedState, cell: r => stateBadge(t, r.assessedState), sortable: true, filter: { kind: 'select', options: states.map(value => ({ value, label: word(t, value) })) } },
    { key: 'from', header: t.from, value: r => r.windowFrom, cell: r => <DateTimeText value={r.windowFrom}/>, sortable: true },
    { key: 'to', header: t.to, value: r => r.windowTo, cell: r => <DateTimeText value={r.windowTo}/>, sortable: true },
    { key: 'reason', header: t.reason, value: r => r.reason, cell: r => <bdi>{r.reason.length > 80 ? r.reason.slice(0, 80) + '…' : r.reason}</bdi> },
    { key: 'recordedAt', header: dashboard[language].colAt, value: r => r.recordedAt, cell: r => <DateTimeText value={r.recordedAt}/>, sortable: true }], [t, language])
  return <RecordGrid onVessel={onVessel} id="departure-decisions" label={t.decisions} language={language} vessel={vessel} load={load} columns={columns} rowLabel={r => `${word(t, 'decision_' + r.decision)} · ${r.vesselCode} #${r.sequence}`}
    open={(target, id) => id === 'new' ? onNew(target) : onOpen(target, id)}/>
}

export function DepartureDecisionView({ vessel, id, language, back, go }: { vessel: string; id: string; language: Locale; back: string; go: (href: string) => void }) {
  const t = copy[language], read = useHrData(`${vessel}:${id}`, signal => operationRecordsApi.departures(vessel, signal)), row = read.data?.items.find(r => r.id.toLowerCase() === id)
  const head = (title: ReactNode, badges?: ReactNode) => <RecordHead language={language} nav={{ back, go }} title={title} badges={badges}/>
  if (!read.data) return <>{head('')}<HrState t={hrCopy[language]} loading={read.loading} error={read.error} retry={() => go(window.location.pathname + window.location.search)}/></>
  if (!row) return <>{head('')}<p role="alert">{hrCopy[language].notFound}</p></>
  return <section aria-label={t.decisions} data-record={row.id} data-decision={row.decision}>
    {head(<>{word(t, 'decision_' + row.decision)} · <bdi>{row.vesselCode} · {row.vesselName}</bdi> #{row.sequence}</>, stateBadge(t, row.assessedState))}
    <Facts items={[[t.window, span(row)], [t.assessment, word(t, row.assessedState)], [t.authority, word(t, 'duty_' + row.duty)], [dashboard[language].colAt, <DateTimeText key="at" value={row.recordedAt}/>], [t.reason, <bdi key="why" className="voyage-text">{row.reason}</bdi>]]}/>
    <p className="technical-note">{t.boundary}</p>
  </section>
}
