import { request } from './api'
import { arr, bool, decodeHr, guid, int, nul, one, rec, text, time, type Check } from './hr-api'
import { minutes, requiredList, type RequiredList } from './cyber-records-api'

// RAD-003-B (docs/requirements/po-rad-20261210.md RAD-003, PO source L27-L38): the cyber resilience center. Read-only fleet reads of the
// CYP-006 restore tests (GET /api/v1/cyber-restore-tests) and one overview row per vessel (GET /api/v1/cyber-resilience). Targets and the
// test period are the approved company list (CYBER_REQUIRED_CONTROLS); without it a vessel is NOT_CONFIGURED and nothing passes.
export const resilienceStatuses = ['NOT_CONFIGURED', 'FAILED', 'REVIEW_REQUIRED', 'TARGETS_MET', 'NO_REQUIRED_SYSTEMS'] as const
export const restoreOutcomes = ['PASS', 'FAIL', 'UNKNOWN'] as const
export const restoreStates = ['RECORDED', 'VERIFIED', 'RETURNED'] as const
export type ResilienceStatus = typeof resilienceStatuses[number]
export type { RequiredList }

export type ResilienceVessel = { id: string; code: string; name: string; kind: string; canWrite: boolean; status: string }
const vessel = rec<ResilienceVessel>({ id: guid, code: text, name: text, kind: text, canWrite: bool, status: one(['Active', 'Retired']) })

export type ResilienceRow = { vesselId: string; vesselCode: string; vesselName: string; kind: string; vesselStatus: string; status: ResilienceStatus; reviewRequired: boolean
  requiredSystems: number; passing: number; failed: number; overdue: number; missing: number; notConfirmed: number; unknown: number; unclassified: number
  newestTestAt: string | null; nextDueAt: string | null; openIncidents: number | null }
const row0 = rec<ResilienceRow>({ vesselId: guid, vesselCode: text, vesselName: text, kind: text, vesselStatus: text, status: one(resilienceStatuses), reviewRequired: bool,
  requiredSystems: int, passing: int, failed: int, overdue: int, missing: int, notConfirmed: int, unknown: int, unclassified: int, newestTestAt: nul(time), nextDueAt: nul(time), openIncidents: nul(int) })
// Only a met target or no required system can be without review; a met target needs every required system passing.
const row: Check<ResilienceRow> = (v): v is ResilienceRow => row0(v) && v.reviewRequired === !(v.status === 'TARGETS_MET' || v.status === 'NO_REQUIRED_SYSTEMS') &&
  (v.status !== 'TARGETS_MET' || v.requiredSystems > 0 && v.passing === v.requiredSystems) && (v.status !== 'FAILED' || v.failed > 0) &&
  v.passing + v.failed + v.overdue + v.missing + v.notConfirmed + v.unknown === v.requiredSystems
export type ResilienceOverview = { asOf: string; items: ResilienceRow[]; vessels: ResilienceVessel[]; coverage: string[]; required: RequiredList | null; incidentsState: 'AVAILABLE' | 'WITHHELD' }
const overview0 = rec<ResilienceOverview>({ asOf: time, items: arr(row, 500), vessels: arr(vessel, 500), coverage: arr(text, 10), required: requiredList, incidentsState: one(['AVAILABLE', 'WITHHELD']) })
// Without the approved list every vessel is NOT_CONFIGURED; a withheld incident source never reads as zero cases.
const overview: Check<ResilienceOverview> = (v): v is ResilienceOverview => overview0(v) && v.items.every(i => (v.required === null) === (i.status === 'NOT_CONFIGURED') &&
  (v.incidentsState === 'WITHHELD') === (i.openIncidents === null) && v.vessels.some(x => x.id === i.vesselId))

export type FleetRestoreTest = { id: string; vesselId: string; vesselCode: string; vesselName: string; assetId: string; assetCode: string | null; assetName: string | null
  state: typeof restoreStates[number]; outcome: typeof restoreOutcomes[number]; recoveryMinutes: number; dataLossMinutes: number | null; targetRecoveryMinutes: number | null; targetDataLossMinutes: number | null
  newest: boolean; required: boolean | null; overdue: boolean; completedAt: string; dueAt: string | null; recordedAt: string; verifiedAt: string | null }
const test = rec<FleetRestoreTest>({ id: guid, vesselId: guid, vesselCode: text, vesselName: text, assetId: guid, assetCode: nul(text), assetName: nul(text), state: one(restoreStates),
  outcome: one(restoreOutcomes), recoveryMinutes: minutes, dataLossMinutes: nul(minutes), targetRecoveryMinutes: nul(int), targetDataLossMinutes: nul(int), newest: bool, required: nul(bool),
  overdue: bool, completedAt: time, dueAt: nul(time), recordedAt: time, verifiedAt: nul(time) })
export type FleetRestorePage = { items: FleetRestoreTest[]; total: number; page: number; pageSize: number; truncated: boolean; vessels: ResilienceVessel[]; coverage: string[]; required: RequiredList | null }
const page0 = rec<FleetRestorePage>({ items: arr(test, 500), total: int, page: int, pageSize: int, truncated: bool, vessels: arr(vessel, 500), coverage: arr(text, 10), required: requiredList })
// Nothing passes and nothing is overdue without the approved list; targets are shown only with it.
const page: Check<FleetRestorePage> = (v): v is FleetRestorePage => page0(v) && v.items.every(i => v.vessels.some(x => x.id === i.vesselId) &&
  (v.required === null ? i.outcome !== 'PASS' && !i.overdue && i.targetRecoveryMinutes === null && i.dueAt === null && i.required === null
    : i.targetRecoveryMinutes === v.required.recoveryMinutes && i.targetDataLossMinutes === v.required.dataLossMinutes && i.dueAt !== null))

export const readResilienceOverview = async (signal: AbortSignal) => decodeHr(overview, await request<unknown>('cyber-resilience', signal))
// The grid filters, sorts and pages the rows in the browser (OP-01); the largest server page is read and a cut list says so.
export const readFleetRestoreTests = async (signal: AbortSignal) => decodeHr(page, await request<unknown>('cyber-restore-tests?pageSize=500', signal))
