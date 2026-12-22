import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { EntityGrid, type GridColumn } from '../components/patterns'
import { name } from './technical-screens-view'
import type { StepView, Subject, WaitingRow } from './workflow-api'
import { subjectName, waitingState, type WorkflowCopy } from './workflow-view'

// UXF-06 (PO UAT 21.12.2026 "İş akışı ve onaylar ... gride dönmeli"): every record that waits for a decision, of every module the reader may
// read, in one grid. "View" opens the owning record, where the module itself takes the decision; nothing is decided here.
export const workflowGridCopy = localizedCopy('WorkflowGrid_tsx_copy')
export type PendingRow = { key: string; subject: Subject; row: WaitingRow }

export const pendingRows = (view: StepView): PendingRow[] =>
  view.subjects.flatMap(subject => subject.waiting.rows.map(row => ({ key: `${subject.code}:${row.id}`, subject, row })))
/** Milliseconds the record has waited at the time of the answer; null when the module recorded no time. */
export const waited = (row: WaitingRow, asOf: string) => row.at === null ? null : Math.max(0, Date.parse(asOf) - Date.parse(row.at))

export function PendingApprovals({ view, x, language, go }: { view: StepView; x: WorkflowCopy; language: Locale; go: (href: string) => void }) {
  const wg = workflowGridCopy[language], rows = pendingRows(view)
  const age = (r: PendingRow) => { const ms = waited(r.row, view.asOf); if (ms === null) return wg.waitUnknown
    const hours = Math.floor(ms / 3_600_000); return hours >= 24 ? wg.waitDays.replace('{{count}}', String(Math.floor(hours / 24))) : wg.waitHours.replace('{{count}}', String(hours)) }
  const owner = (r: PendingRow) => r.subject.steps.some(s => s.held) ? wg.owner_you : wg.owner_role
  const modules = [...new Set(rows.map(r => r.subject.code))]
  const columns: GridColumn<PendingRow>[] = [
    { key: 'record', header: wg.col_record, value: r => name(r.row.reference, r.row.title) || r.row.id.slice(0, 8), sortable: true, keep: true },
    { key: 'module', header: wg.col_module, value: r => subjectName(r.subject.code, x), sortable: true,
      filter: { kind: 'select', options: modules.map(code => ({ value: subjectName(code, x), label: subjectName(code, x) })) } },
    { key: 'vessel', header: wg.col_vessel, value: r => r.row.vesselName ?? wg.noVessel, sortable: true },
    { key: 'decision', header: wg.col_decision, value: r => waitingState(r.row.state, x), sortable: true },
    { key: 'waiting', header: wg.col_waiting, value: r => waited(r.row, view.asOf), cell: age, text: age, sortable: true, align: 'end' },
    { key: 'owner', header: wg.col_owner, value: owner, sortable: true },
  ]
  // A list that was not read, or that only its own page shows, is named; it never reads as "nothing waits".
  const unreadable = view.subjects.filter(s => s.waiting.state === 'UNAVAILABLE').map(s => subjectName(s.code, x))
  const ownerOnly = view.subjects.filter(s => s.waiting.state === 'OWNER_SCREEN').map(s => subjectName(s.code, x))
  const partial = view.subjects.some(s => s.waiting.partial || (s.waiting.total ?? 0) > s.waiting.rows.length)
  return <section aria-label={wg.tab_pending} data-testid="workflow-pending">
    <EntityGrid id="workflow-pending" label={wg.tab_pending} language={language} columns={columns} rows={rows} rowKey={r => r.key} rowLabel={r => name(r.row.reference, r.row.title) || r.row.id.slice(0, 8)}
      selection="single" exportName="pending-approvals" emptyText={wg.pendingEmpty} onOpen={r => go(r.row.href)}
      commands={[{ key: 'view', kind: 'view', label: wg.openRecord, run: selected => go(selected[0].row.href) }]}/>
    {partial && <p className="risk-note" data-state="partial">{wg.pendingPartial}</p>}
    {unreadable.length > 0 && <p className="risk-note" data-state="unreadable">{wg.notReadable} {unreadable.join(', ')}</p>}
    {ownerOnly.length > 0 && <p className="risk-note" data-state="owner-screen">{wg.ownerOnly} {ownerOnly.join(', ')}</p>}
  </section>
}
