import { useMemo } from 'react'
import type { GridColumn } from '../components/patterns'
import { DateTimeText } from '../components/DateTimeText'
import { Badge } from '../components/ui/badge'
import type { Locale } from '../i18n'
import { localizedCopy, localizedLabel, localizedText } from '../i18n/messages'
import { downtimeCodeLabel, downtimeFactLabel, downtimeFieldInfo } from './downtime-fields'
import { RecordGrid, savedColumn } from './OperationRecordGrids'
import type { RecordMode } from './operation-record-route'
import { cancelCopy, CancelledBadge } from './RecordCancellation'
import { recordCommands } from './TechnicalRecordGrids'
import { operationRecordsApi, type DowntimeFact, type DowntimeRow } from './operation-records-api'

// UX-OPS-GRID: "Operasyon kesintileri" opens on the downtime records of every ship in scope, or of the chosen one. A row is the declared
// draft as entered: an unknown start or cause stays unknown, and the closure word is the state of the record, not an acceptance of it.
const lifecycle = localizedCopy('ShipOpsLifecyclePanel_tsx_copy')
// Downtime is a ship record: a tug is never offered for a new one.
const load = async (only: string | null, signal: AbortSignal) => { const page = await operationRecordsApi.downtime(only, signal); return { ...page, fleet: page.fleet.filter(v => v.kind === 'Ship') } }
export function DowntimeGrid({ vessel, label, language, canNew, open, onVessel }: { vessel: string | null; label: string; language: Locale; canNew: boolean; open: (vessel: string, record: string, mode?: RecordMode) => void; onVessel?: (vessel: string) => void }) {
  const en = language === 'en'
  const columns = useMemo<GridColumn<DowntimeRow>[]>(() => {
    const header = (key: string) => { const f = downtimeFieldInfo().find(x => x.key === key); return f ? localizedLabel(f, en) : key }
    const missing = (f: DowntimeFact) => downtimeFactLabel(f.state as Parameters<typeof downtimeFactLabel>[0], en), states = { ...lifecycle[language].states, CANCELLED: cancelCopy[language].cancelled } as Record<string, string>, state = (r: DowntimeRow) => r.cancelled ? 'CANCELLED' : r.closureState
    const at = (key: string, name: string, read: (r: DowntimeRow) => DowntimeFact): GridColumn<DowntimeRow> => ({ key, header: header(name), value: r => read(r).value ?? '', sortable: true, cell: r => read(r).value ? <DateTimeText value={read(r).value!}/> : missing(read(r)) })
    return [
      { key: 'type', keep: true, header: header('downtime_type'), value: r => r.type.value ? downtimeCodeLabel(r.type.value, en) : missing(r.type), sortable: true, filter: { kind: 'text' } },
      at('start', 'start_at', r => r.startAt), at('end', 'end_at', r => r.endAt),
      { key: 'cause', header: header('cause'), value: r => r.cause.value ?? '', cell: r => r.cause.value ? <bdi>{r.cause.value}</bdi> : missing(r.cause), sortable: true },
      { key: 'closure', keep: true, header: localizedText(en, 'pairs.m_7884f6ae0f04a382'), value: state, cell: r => r.cancelled ? <CancelledBadge language={language}/> : <Badge tone="neutral" data-status={r.closureState}>{states[r.closureState] ?? r.closureState}</Badge>, sortable: true,
        filter: { kind: 'select', options: Object.entries(states).map(([value, text]) => ({ value, label: text })) } }, savedColumn(language)]
  }, [en, language])
  return <RecordGrid onVessel={onVessel} id="operational-downtime" label={label} language={language} vessel={vessel} load={load} columns={columns} canNew={canNew} open={open}
    rowLabel={r => `${r.vesselCode} · ${r.type.value ? downtimeCodeLabel(r.type.value, en) : r.id.slice(0, 8)}`} commands={recordCommands(language, open)}/>
}
