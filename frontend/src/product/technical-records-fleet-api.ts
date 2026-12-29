import { bool, guid, int, nul, one, rec, text, time, type Check } from './hr-api'
import { executionStates } from './work-order-execution-api'
import { defectTemporalStates, type DefectTemporalState } from './defect-api'
import { fleet, long, named, type Named } from './operation-records-api'
import { calendar } from './date-validation'
import { criticalities, postponementStates, validPoint, type MeasurementPoint } from './pms-api'
import { readableEntry, sourceStates, validAssetEntry, type AssetEntry, type AssetView } from './technical-screens-api'

// UX-OPS-GRID client contract of the work order and the defect list: the records of every vessel the reader may see, or of one of them.
// A fact keeps the state in which it was declared; canEdit and canCancel are the server's word for this reader and this record now.
export type FleetFact = { state: 'Known' | 'Missing' | 'Unknown'; value: string | null }
const fact: Check<FleetFact> = (v): v is FleetFact => rec<FleetFact>({ state: one(['Known', 'Missing', 'Unknown']), value: nul(long) })(v) && (v.state === 'Known') === (v.value !== null)
type Steps = { cancelled: boolean; canEdit: boolean; canCancel: boolean; savedAt: string; version: number }
const steps = { cancelled: bool, canEdit: bool, canCancel: bool, savedAt: time, version: int }
const open = <T extends Steps>(check: Check<T>): Check<T> => (v): v is T => check(v) && (!v.cancelled || !v.canEdit && !v.canCancel)

export const workOrderStates = ['DRAFT', ...executionStates] as const
export type WorkOrderRow = Named & Steps & { number: FleetFact; description: FleetFact; type: FleetFact; priority: FleetFact; dueDate: FleetFact; state: typeof workOrderStates[number] }
const workOrder = open(rec<WorkOrderRow>({ ...named, ...steps, number: fact, description: fact, type: fact, priority: fact, dueDate: fact, state: one(workOrderStates) }))

export const defectStages = ['DETECT', 'ASSESS', 'SAFEGUARD', 'ACTION', 'VERIFY', 'EFFECTIVENESS', 'CLOSED'] as const
// UAT QA-001: linkedSourceWithheld marks a record whose pinned linked source no longer holds for this reader; it is listed, never hidden, and never editable.
export type DefectRow = Named & Steps & { number: FleetFact; consequence: FleetFact; criticality: FleetFact; recordedAt: FleetFact; assessedCriticality: string | null; stage: typeof defectStages[number] | null; temporaryMeasure: DefectTemporalState; linkedSourceWithheld: boolean }
const defectRow = open(rec<DefectRow>({ ...named, ...steps, number: fact, consequence: fact, criticality: fact, recordedAt: fact, assessedCriticality: nul(text), stage: nul(one(defectStages)), temporaryMeasure: one(defectTemporalStates), linkedSourceWithheld: bool }))
const defect: Check<DefectRow> = (v): v is DefectRow => defectRow(v) && (!v.linkedSourceWithheld || !v.canEdit && !v.canCancel)

export const technicalFleetApi = {
  workOrders: (only: string | null, signal: AbortSignal) => fleet(workOrder)('work-orders/fleet', only, signal),
  defects: (only: string | null, signal: AbortSignal) => fleet(defect)('defects/fleet', only, signal),
}

// The equipment, plan, meter and reliability lists. A due state, a band or a source state outside its closed vocabulary is refused, never rendered.
const str: Check<string> = (v): v is string => typeof v === 'string' && v.length <= 4000
const day: Check<string> = (v): v is string => typeof v === 'string' && calendar(v)
export const equipmentLevels = ['System', 'Equipment', 'Component'] as const
export type EquipmentRow = Named & { version: number; code: string | null; name: string | null; level: typeof equipmentLevels[number]; systemFamily: string | null; equipmentType: string | null; criticality: typeof criticalities[number]
  maker: string | null; model: string | null; serialNumber: string | null; status: string; canEdit: boolean
  // NP-01 QA4: criticality is the one in force; waiting says that a lower one written by one person waits for a second person.
  waiting: boolean }
const equipment = rec<EquipmentRow>({ ...named, version: int, code: nul(str), name: nul(str), level: one(equipmentLevels), systemFamily: nul(str), equipmentType: nul(str), criticality: one(criticalities), maker: nul(str), model: nul(str), serialNumber: nul(str),
  status: text, canEdit: bool, waiting: bool })
export const dueStates = ['Due', 'NotDue', 'ReviewRequired'] as const
export type PlanRow = Named & { version: number; assetId: string; assetCode: string | null; assetName: string | null; jobCode: string | null; jobTitle: string | null; planType: string | null; triggerType: string | null; dueState: typeof dueStates[number]
  dueReason: string; nextDueDate: string | null; nextDueMeter: string | null; postponement: typeof postponementStates[number] | null; assetCriticality: typeof criticalities[number]; canEdit: boolean; savedAt: string
  // NP-01 QA5: like the equipment list, waiting says that a less strict change one person made waits for a second person.
  waiting: boolean }
const plan = rec<PlanRow>({ ...named, version: int, assetId: guid, assetCode: nul(str), assetName: nul(str), jobCode: nul(str), jobTitle: nul(str), planType: nul(str), triggerType: nul(str), dueState: one(dueStates), dueReason: str, nextDueDate: nul(day),
  nextDueMeter: nul(str), postponement: nul(one(postponementStates)), assetCriticality: one(criticalities), canEdit: bool, savedAt: time, waiting: bool })
export type PointRow = Named & { assetCode: string | null; assetName: string | null; parentCode: string | null; point: MeasurementPoint }
const point = rec<PointRow>({ ...named, assetCode: nul(str), assetName: nul(str), parentCode: nul(str), point: validPoint })
type Sources = Pick<AssetView, 'maintenanceState' | 'historyState' | 'defectState' | 'conditionState'>
export type ReliabilityFleetRow = Named & Sources & { entry: AssetEntry }
const state = one(sourceStates), reliabilityRow = rec<ReliabilityFleetRow>({ ...named, maintenanceState: state, historyState: state, defectState: state, conditionState: state, entry: validAssetEntry })
const reliability: Check<ReliabilityFleetRow> = (v): v is ReliabilityFleetRow => reliabilityRow(v) && v.entry.assetId === v.id && readableEntry(v.entry, v)

export const assetFleetApi = {
  equipment: (only: string | null, signal: AbortSignal) => fleet(equipment)('pms/equipment/fleet', only, signal),
  plans: (only: string | null, signal: AbortSignal) => fleet(plan)('pms/maintenance-plans/fleet', only, signal),
  counters: (only: string | null, signal: AbortSignal) => fleet(point)('pms/running-hours/fleet', only, signal),
  conditions: (only: string | null, signal: AbortSignal) => fleet(point)('pms/condition-points/fleet', only, signal),
  reliability: (only: string | null, signal: AbortSignal) => fleet(reliability)('pms/asset-reliability/fleet', only, signal),
}
