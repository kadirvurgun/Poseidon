import { useMemo } from 'react'
import type { GridColumn } from '../components/patterns'
import { DateTimeText } from '../components/DateTimeText'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { OperationGrid } from './OperationGrid'
import { shipOpsCodeOptions, type ShipOpsKind } from './ship-operation-fields'
import { shipOpsOptionLabel } from './ship-operation-copy'
import { sofStateLabel } from './ShipOperationsRecordView'
import type { ShipOpsCoverage, ShipOpsRecord, ShipOpsVessel } from './ship-operations-api'

// OP-05 (docs/analysis/product-ux-gap-20261211.md §2.2): the fuel/bunker log and the port activity/SOF pages open on the current
// records of every Ship in the reader's scope. A row is the declared draft as entered (never verified, never "ready"); opening it
// goes to that Ship's own record view, New asks for a Ship the server says the reader may write on.
const copy = localizedCopy('ShipOpsFleet_tsx_copy')
export type ShipOpsFleet = { items: ShipOpsRecord[]; vessels: ShipOpsVessel[]; truncated: boolean; coverage: ShipOpsCoverage[] }
type Row = ShipOpsRecord & { vesselCode: string; vesselName: string }

export function ShipOpsFleetGrid({ kind, fleet, language, onOpen, onNew, onEdit, onVessel }: {
  kind: ShipOpsKind; fleet: ShipOpsFleet; language: Locale; onOpen: (row: ShipOpsRecord) => void; onNew: ((vesselId: string) => void) | null
  onEdit: (row: ShipOpsRecord) => void; onVessel?: (vesselId: string) => void
}) {
  const t = copy[language], en = language === 'en'
  const typeKey = kind === 'Fuel' ? 'record_type' : 'activity_type', whenKey = kind === 'Fuel' ? 'record_date' : 'event_start'
  const rows = useMemo<Row[]>(() => {
    const names = new Map(fleet.vessels.map(v => [v.id, v]))
    return fleet.items.map(r => ({ ...r, vesselCode: names.get(r.vesselId)?.code ?? r.vesselId, vesselName: names.get(r.vesselId)?.name ?? '' }))
  }, [fleet])
  const columns = useMemo<GridColumn<Row>[]>(() => {
    const known = (r: Row, key: string) => r.fields[key]?.state === 'Known' ? r.fields[key].value : null
    const missing = (r: Row, key: string) => r.fields[key]?.state === 'Unknown' ? t.unknown : t.notEntered
    return [
      { key: 'type', header: t.type, value: r => known(r, typeKey) ?? '', sortable: true,
        cell: r => { const v = known(r, typeKey); return v ? shipOpsOptionLabel(v, en) : missing(r, typeKey) },
        filter: { kind: 'select', options: shipOpsCodeOptions[typeKey].map(v => ({ value: v, label: shipOpsOptionLabel(v, en) })) } },
      { key: 'when', header: kind === 'Fuel' ? t.recordDate : t.eventStart, value: r => known(r, whenKey) ?? '', sortable: true,
        cell: r => { const v = known(r, whenKey); return v ? <DateTimeText value={v}/> : missing(r, whenKey) } },
      ...(kind === 'Port' ? [{ key: 'sof', header: t.sofState, value: (r: Row) => known(r, 'sof_state') ?? '', sortable: true, cell: (r: Row) => sofStateLabel(r.fields.sof_state, en) }] : []),
      { key: 'blockers', header: t.blockers, value: r => r.blockers.length, sortable: true },
      { key: 'revision', header: t.revision, value: r => r.revision, sortable: true, cell: r => 'r' + r.revision },
      { key: 'savedAt', header: t.savedAt, value: r => r.savedAt, sortable: true, cell: r => <DateTimeText value={r.savedAt}/> },
    ]
  }, [t, en, kind, typeKey, whenKey])
  return <section aria-label={t.records} data-ship-ops-fleet={kind}>
    <p role="note">{t.entered}</p>
    {fleet.coverage.includes('VesselScopeLimitExceeded') && <p role="note" data-state="vessel-limit">{t.vesselLimit}</p>}
    {fleet.coverage.includes('ShipOperationsWithheld') && <p role="note" data-state="withheld">{t.withheld}</p>}
    <OperationGrid onVessel={onVessel} id={kind === 'Fuel' ? 'fuel-bunker-log' : 'port-activity-sof'} label={t.records} language={language} rows={rows} vessels={fleet.vessels} columns={columns}
      rowLabel={r => `${r.vesselCode} · r${r.revision}`} truncated={fleet.truncated} onOpen={onOpen} onNew={onNew} emptyText={t.empty}
      extraCommands={[{ key: 'edit', kind: 'edit', hidden: r => !r.canEdit || !r.currentRevision, run: ([r]) => onEdit(r) }]}/>
  </section>
}
