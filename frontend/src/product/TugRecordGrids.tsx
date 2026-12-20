import type { GridColumn } from '../components/patterns'
import { Badge } from '../components/ui/badge'
import { DateTimeText } from '../components/DateTimeText'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { formatDay } from '../lib/datetime'
import { occurring } from './ListGrid'
import { OperationGrid } from './OperationGrid'
import { tugFleetCopy } from './TugFleet'
import type { Fleet } from './operation-records-api'
import type { DrydockRow, LogRow } from './safety-tug-fleet-api'

// UX-SAFETY-GRID: the daily logs and the drydock packages of every vessel the reader may see, or of the chosen one, in the standard grid.
// Edit and the cancel step are offered only where the server allows them for that record.
const copy = localizedCopy('FieldOps_tsx_copy'), fleetCopy = localizedCopy('DailyFleet_tsx_copy')
// The list reads a bounded number of vessels: past it, records of the other vessels are missing and the page says so.
const VesselLimit = ({ coverage, language }: { coverage: readonly string[]; language: Locale }) =>
  coverage.includes('VesselScopeLimitExceeded') ? <p role="note" data-state="vessel-limit">{fleetCopy[language].vesselLimit}</p> : null
type Props<T> = { page: Fleet<T>; language: Locale; open: (row: T, mode?: 'edit' | 'remove') => void; onNew: (vessel: string) => void; onVessel?: (vessel: string) => void }
const word = (language: Locale, key: string) => (copy[language] as Record<string, string>)[key] ?? key
const State = ({ state, language }: { state: string; language: Locale }) =>
  <Badge tone={['RETURNED', 'CANCELLED'].includes(state) ? 'danger' : ['SUBMITTED', 'VERIFIED', 'COMPLETED'].includes(state) ? 'info' : 'warning'} data-state={state}>{word(language, 'state_' + state)}</Badge>

export function DailyLogGrid({ page, language, open, onNew, onVessel }: Props<LogRow>) {
  const t = copy[language], watch = (r: LogRow) => word(language, 'watch_' + r.watch)
  const columns: GridColumn<LogRow>[] = [
    { key: 'logDate', header: t.logDate, value: r => r.logDate, sortable: true, cell: r => <DateTimeText value={r.logDate}/> },
    { key: 'watch', header: t.watch, value: watch, sortable: true, filter: occurring(page.items, watch, v => v) },
    { key: 'state', keep: true, header: t.state, value: r => r.state, sortable: true, cell: r => <State state={r.state} language={language}/>, filter: occurring(page.items, r => r.state, v => word(language, 'state_' + v)) },
    { key: 'missing', header: tugFleetCopy(language).missing, value: r => r.missingCount, sortable: true },
    { key: 'savedAt', header: t.syncedAt, value: r => r.savedAt, sortable: true, cell: r => <DateTimeText value={r.savedAt}/> },
  ]
  return <><VesselLimit coverage={page.coverage} language={language}/><OperationGrid id="tug-daily-log" label={t.screenDailyLog} language={language} rows={page.items} vessels={page.fleet} columns={columns} rowLabel={r => `${r.vesselCode} · ${formatDay(r.logDate, { locale: language })} · ${watch(r)}`}
    truncated={page.truncated} emptyText={t.noLogs} onOpen={r => open(r)} onNew={page.fleet.some(v => v.canWrite) ? onNew : null} onVessel={onVessel}
    extraCommands={[{ key: 'edit', kind: 'edit', hidden: r => !r.canEdit, run: ([r]) => open(r, 'edit') }]}/></>
}

export function DrydockGrid({ page, language, open, onNew, onVessel }: Props<DrydockRow>) {
  const t = copy[language], day = (v: string | null) => v === null ? t.unknownValue : <DateTimeText value={v}/>
  const columns: GridColumn<DrydockRow>[] = [
    { key: 'project', header: t.projectReference, value: r => r.projectReference, sortable: true, cell: r => r.projectReference ?? t.unnamed },
    { key: 'state', keep: true, header: t.state, value: r => r.state, sortable: true, cell: r => <State state={r.state} language={language}/>, filter: occurring(page.items, r => r.state, v => word(language, 'state_' + v)) },
    { key: 'yard', header: t.yard, value: r => r.yard, sortable: true, cell: r => r.yard ?? t.unknownValue },
    { key: 'start', header: t.plannedStart, value: r => r.plannedStart, sortable: true, cell: r => day(r.plannedStart) },
    { key: 'finish', header: t.plannedFinish, value: r => r.plannedFinish, sortable: true, cell: r => day(r.plannedFinish) },
    { key: 'items', header: t.scopeItems, value: r => r.items, sortable: true },
  ]
  return <><VesselLimit coverage={page.coverage} language={language}/><OperationGrid id="drydock-planning" label={t.screenDrydock} language={language} rows={page.items} vessels={page.fleet} columns={columns} rowLabel={r => `${r.projectReference ?? t.unnamed} · ${r.vesselCode}`}
    truncated={page.truncated} emptyText={t.noPackages} onOpen={r => open(r)} onNew={page.fleet.some(v => v.canWrite) ? onNew : null} onVessel={onVessel}
    extraCommands={[{ key: 'edit', kind: 'edit', hidden: r => !r.canEdit, run: ([r]) => open(r, 'edit') },
      { key: 'cancel', kind: 'delete', selection: 'one', label: word(language, 'ddaction_CANCEL'), hidden: r => !r.canCancel, run: ([r]) => open(r, 'remove') }]}/></>
}
