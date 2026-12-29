import { useMemo, type ReactNode } from 'react'
import type { GridColumn, GridCommand } from '../components/patterns'
import { DateTimeText } from '../components/DateTimeText'
import { Badge } from '../components/ui/badge'
import type { Locale } from '../i18n'
import { localizedCopy, localizedLabel, localizedText } from '../i18n/messages'
import { defectTemporalStates } from './defect-api'
import { defectTemporalLabel } from './defect-copy'
import { defectCodeLabel, defectFactLabel, defectFieldInfo } from './defect-fields'
import { label as word, technicalCopy } from './DefectLifecyclePanel'
import { RecordGrid, savedColumn } from './OperationRecordGrids'
import type { RecordMode } from './operation-record-route'
import { cancelCopy, cancelLabel, CancelledBadge } from './RecordCancellation'
import { defectStages, technicalFleetApi, workOrderStates, type DefectRow, type FleetFact, type WorkOrderRow } from './technical-records-fleet-api'
import { workOrderOption } from './work-order-copy'
import { workOrderFactLabel, workOrderFieldInfo } from './work-order-fields'

// UX-OPS-GRID: the work order and the defect page open on their records across every vessel in scope, or of the chosen one. A row opens the
// exact record to read; edit and cancel are offered only where the server says this reader may do them with the record as it is now.
const execution = localizedCopy('WorkOrderExecution_tsx_copy'), details = localizedCopy('TechnicalDetails_tsx_copy'), shipOpsCopy = localizedCopy('ShipOpsFleet_tsx_copy')
export type TechnicalGridProps = { vessel: string | null; label: string; language: Locale; canNew: boolean; open: (vessel: string, record: string, mode?: RecordMode) => void; onVessel?: (vessel: string) => void; above?: ReactNode }
/** Edit and cancel of a row; the cancel form with its reason has its own address. */
export const recordCommands = <T extends { id: string; vesselId: string; canEdit: boolean; canCancel: boolean }>(language: Locale, open: TechnicalGridProps['open']): GridCommand<T>[] => [
  { key: 'edit', kind: 'edit', hidden: r => !r.canEdit, run: ([r]) => open(r.vesselId, r.id, 'edit') },
  { key: 'cancel', kind: 'delete', selection: 'one', label: cancelLabel(language), hidden: r => !r.canCancel, run: ([r]) => open(r.vesselId, r.id, 'remove') }]

export function WorkOrderGrid({ vessel, label, language, canNew, open, onVessel, above }: TechnicalGridProps) {
  const en = language === 'en'
  const columns = useMemo<GridColumn<WorkOrderRow>[]>(() => {
    const header = (key: string) => { const f = workOrderFieldInfo().find(x => x.key === key); return f ? localizedLabel(f, en) : key }
    // QA-043: a value never recorded is shown as —; an unknown one keeps its word.
    const show = (f: FleetFact) => f.state === 'Missing' ? null : workOrderFactLabel(f.state, en), option = (field: string) => (f: FleetFact) => f.value === null ? show(f) : workOrderOption(field, f.value, language)
    const states = { DRAFT: details[language].st_DRAFT, ...Object.fromEntries(workOrderStates.slice(1).map(s => [s, (execution[language] as Record<string, string>)[`state${s}`] ?? s])), CANCELLED: cancelCopy[language].cancelled } as Record<string, string>
    const state = (r: WorkOrderRow) => r.cancelled ? 'CANCELLED' : r.state
    return [
      { key: 'number', keep: true, header: header('work_order_no'), value: r => r.number.value ?? '', cell: r => r.number.value ? <bdi>{r.number.value}</bdi> : show(r.number), sortable: true },
      { key: 'description', keep: true, header: header('description'), value: r => r.description.value ?? '', cell: r => r.description.value ? <bdi>{r.description.value}</bdi> : show(r.description), sortable: true },
      // QA-027: the type waits in the column chooser so that the due date stays in sight.
      { key: 'type', defaultHidden: true, header: header('work_order_type'), value: r => option('work_order_type')(r.type), sortable: true, filter: { kind: 'text' } },
      { key: 'priority', header: header('priority'), value: r => option('priority')(r.priority), sortable: true, filter: { kind: 'text' } },
      { key: 'due', header: header('due_date'), value: r => r.dueDate.value ?? '', cell: r => r.dueDate.value === null ? show(r.dueDate) : <DateTimeText value={r.dueDate.value}/>, sortable: true },
      { key: 'state', keep: true, header: execution[language].state, value: state, cell: r => r.cancelled ? <CancelledBadge language={language}/> : <Badge tone="neutral" data-status={r.state}>{states[r.state]}</Badge>, sortable: true,
        filter: { kind: 'select', options: Object.entries(states).map(([value, text]) => ({ value, label: text })) } }, savedColumn(language)]
  }, [en, language])
  return <RecordGrid id="work-orders" label={label} language={language} vessel={vessel} load={technicalFleetApi.workOrders} columns={columns} canNew={canNew} open={open} onVessel={onVessel} above={above}
    emptyText={localizedText(en, 'pairs.m_cb3e179286d4cfa0')} rowLabel={r => `${r.number.value ?? r.id.slice(0, 8)} · ${r.vesselCode}`} commands={recordCommands(language, open)}/>
}

export function DefectGrid({ vessel, label, language, canNew, open, onVessel, above }: TechnicalGridProps) {
  const en = language === 'en'
  const columns = useMemo<GridColumn<DefectRow>[]>(() => {
    const t = technicalCopy[language], header = (key: string) => { const f = defectFieldInfo().find(x => x.key === key); return f ? localizedLabel(f, en) : key }
    // QA-043: a value never recorded is shown as — (the rows were all "Eksik / Eksik / Eksik"); an unknown one keeps its word.
    const show = (f: FleetFact) => f.state === 'Missing' ? null : defectFactLabel(f.state, en)
    const stages = { NONE: t.lcNotStarted, ...Object.fromEntries(defectStages.map(s => [s, word(t, 'st_', s)])), CANCELLED: cancelCopy[language].cancelled } as Record<string, string>, stage = (r: DefectRow) => r.cancelled ? 'CANCELLED' : r.stage ?? 'NONE'
    // The recorded assessment stands before the declaration; an unknown criticality stays unknown.
    const severity = (r: DefectRow) => r.assessedCriticality ?? r.criticality.value ?? r.criticality.state
    return [
      // UAT QA-001: a record whose linked source no longer holds for this reader is listed with this mark, never hidden.
      { key: 'number', keep: true, header: header('defect_no'), value: r => r.number.value ?? '', cell: r => !r.linkedSourceWithheld && !r.number.value ? show(r.number) : <>{r.number.value ? <bdi>{r.number.value}</bdi> : show(r.number) ?? '—'}{r.linkedSourceWithheld && <> <Badge tone="unknown" data-testid="defect-linked-withheld">{shipOpsCopy[language].linkedWithheld}</Badge></>}</>, sortable: true },
      { key: 'consequence', keep: true, header: header('failure_consequence'), value: r => r.consequence.value ?? '', cell: r => r.consequence.value ? <bdi>{r.consequence.value}</bdi> : show(r.consequence), sortable: true },
      { key: 'criticality', keep: true, header: header('criticality'), value: severity, sortable: true, cell: r => { const v = r.assessedCriticality ?? r.criticality.value
        return v === null ? r.criticality.state === 'Missing' ? null : <Badge tone="unknown">{show(r.criticality)}</Badge> : <Badge tone={v === 'Critical' ? 'danger' : v === 'High' ? 'warning' : 'neutral'} data-criticality={v}>{word(t, 'cr_', v) === v ? defectCodeLabel(v, en) : word(t, 'cr_', v)}</Badge> },
        filter: { kind: 'select', options: [...['Critical', 'High', 'Medium', 'Low'].map(value => ({ value, label: word(t, 'cr_', value) })), { value: 'Unknown', label: defectFactLabel('Unknown', en) }, { value: 'Missing', label: defectFactLabel('Missing', en) }] } },
      { key: 'stage', keep: true, header: t.stage, value: stage, cell: r => r.cancelled ? <CancelledBadge language={language}/> : <Badge tone={r.stage === 'CLOSED' ? 'neutral' : 'warning'} data-stage={stage(r)}>{stages[stage(r)]}</Badge>, sortable: true,
        filter: { kind: 'select', options: Object.entries(stages).map(([value, text]) => ({ value, label: text })) } },
      { key: 'measure', header: header('temporary_measure'), value: r => r.temporaryMeasure, // QA-042: plain words; only an expired measure stands out.
        cell: r => r.temporaryMeasure === 'EXPIRED_DECLARED' ? <Badge tone="danger" data-measure={r.temporaryMeasure}>{defectTemporalLabel(r.temporaryMeasure, en)}</Badge> : <span data-measure={r.temporaryMeasure}>{defectTemporalLabel(r.temporaryMeasure, en)}</span>, sortable: true,
        filter: { kind: 'select', options: defectTemporalStates.map(value => ({ value, label: defectTemporalLabel(value, en) })) } },
      { key: 'recordedAt', header: header('record_datetime'), value: r => r.recordedAt.value ?? '', cell: r => r.recordedAt.value ? <DateTimeText value={r.recordedAt.value}/> : show(r.recordedAt), sortable: true }, savedColumn(language)]
  }, [en, language])
  return <RecordGrid id="defects" label={label} language={language} vessel={vessel} load={technicalFleetApi.defects} columns={columns} canNew={canNew} open={open} onVessel={onVessel} above={above}
    rowLabel={r => `${r.number.value ?? r.id.slice(0, 8)} · ${r.vesselCode}`} commands={recordCommands(language, open)}/>
}
