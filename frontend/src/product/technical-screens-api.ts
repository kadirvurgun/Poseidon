import { ApiError, request } from './api'
import { isVesselStatus, type VesselStatus } from './directory-contract'
import { calendar, timestamp } from './date-validation'
import { isGuid } from './identifiers'
import { validAssetDetails, type AssetDetails } from './technical-details'

// Strict client contract for the read-only 13.05 "Teknik ve PMS" projections (59.04 Rev2 routes under /api/v1/pms).
// An unexpected shape is an error, never a partly rendered list: a wrong zero here would look like good condition.
export type HistoryEntry = { workOrderId: string; workOrderRevision: number; state: 'VERIFIED' | 'CLOSED'; workOrderNo: string | null; assetId: string | null; assetCode: string | null; assetName: string | null
  jobId: string | null; jobCode: string | null; jobTitle: string | null; actualFinish: string | null; meterAfter: string | null; executorCount: number; workDone: string | null; findings: string | null
  partsUsed: { spareId: string | null; quantity: string; description: string | null }[]; evidenceFiles: number; readingCount: number; verifiedAt: string | null; closedAt: string | null; repeatDefect: 'UNKNOWN'; verifiedBy: string[] | null; vesselId: string; vesselCode: string; vesselName: string }
export type SourceState = 'AVAILABLE' | 'UNKNOWN' | 'ACCESS_REQUIRED'
type View<T> = { vesselId: string; state: 'AVAILABLE' | 'UNKNOWN'; reason: string | null; asOf: string; items: T[] }
// OP-02: the history names the reader's vessels; coverage says when that list was cut.
export type HistoryView = Omit<View<HistoryEntry>, 'vesselId'> & { vesselId: string | null; vessels: { id: string; code: string; name: string; kind: string; status: VesselStatus; canWrite: boolean }[]; coverage: string[] }
export type NextDue = { state: 'Due' | 'NotDue' | 'ReviewRequired'; reason: string; date: string | null; meter: string | null; planId: string }
export type AssetEntry = { assetId: string; code: string | null; name: string | null; systemFamily: string | null; maker: string | null; model: string | null; serialNumber: string | null
  criticality: 'CRITICAL' | 'IMPORTANT' | 'STANDARD' | 'UNKNOWN'; status: string; responsibleRoleId: string | null; lastMaintenance: string | null; nextDue: NextDue | null
  openDefects: { defectId: string; defectNo: string | null; failureConsequence: string | null }[] | null
  revision: number; savedAt: string | null; details: AssetDetails | null; notes: string | null; requirements: string[]; condition: string | null; verifiedBy: string[] | null
  returnToService: { defectId: string; recordedAt: string; decidedBy: string[] } | null
  /** A lower criticality or a better reading that one person wrote waits for a second person; criticality and condition are the stricter earlier ones. */
  waiting: boolean }
export type AssetView = View<AssetEntry> & { maintenanceState: SourceState; historyState: SourceState; defectState: SourceState; conditionState: SourceState }
export type Metric = { state: 'KNOWN' | 'UNKNOWN' | 'NOT_ESTIMABLE'; value: string | null }
export type ReliabilityRow = { assetId: string; state: 'PARTIAL' | 'UNKNOWN'; failureCount: number | null; restoredFailureCount: number | null; openFailureCount: number | null; unconfirmedFailures: number
  downtimeHours: Metric; mtbfHours: Metric; mttrHours: Metric; repeatDefectRate: Metric; badActorRank: number | null; missingReasons: string[] }
export type ReliabilityEntry = { assetCode: string | null; assetName: string | null; result: ReliabilityRow }
export type ReliabilityView = View<ReliabilityEntry> & { periodFrom: string; periodTo: string; algorithm: string; sourceVersion: string; downtimesWithoutDefect: number; defectsWithoutEquipment: number }

const object = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const exact = (v: unknown, keys: readonly string[]): v is Record<string, unknown> => object(v) && Object.keys(v).length === keys.length && keys.every(k => Object.hasOwn(v, k))
const one = (v: unknown, set: readonly string[]) => typeof v === 'string' && set.includes(v)
const text = (v: unknown) => v === null || typeof v === 'string'
const guid = (v: unknown) => v === null || isGuid(v)
const instant = (v: unknown) => v === null || timestamp(v)
const day = (v: unknown) => v === null || typeof v === 'string' && calendar(v)
const count = (v: unknown) => typeof v === 'number' && Number.isSafeInteger(v) && v >= 0
const codes = (v: unknown) => Array.isArray(v) && v.every(c => typeof c === 'string' && /^[A-Z0-9_]{1,80}$/.test(c))
const roles = (v: unknown) => v === null || Array.isArray(v) && v.length <= 20 && v.every(r => typeof r === 'string' && /^[a-z-]{1,40}$/.test(r))
const decimal = (v: unknown) => typeof v === 'string' && /^(?:0|[1-9][0-9]*)(?:\.[0-9]+)?$/.test(v)
export const sourceStates = ['AVAILABLE', 'UNKNOWN', 'ACCESS_REQUIRED'] as const, sources: readonly string[] = sourceStates
function fail(): never { throw new ApiError(502, 'invalid_technical_screen_contract') }

function view(v: unknown, vessel: string | null, extra: readonly string[], item: (row: unknown) => boolean) {
  if (!exact(v, ['vesselId', 'state', 'reason', 'asOf', 'items', ...extra]) || v.vesselId !== vessel || !one(v.state, ['AVAILABLE', 'UNKNOWN']) || !text(v.reason) || !timestamp(v.asOf) ||
    !Array.isArray(v.items) || v.items.length > 500 || !v.items.every(item)) fail()
  // UNKNOWN carries its reason and no rows; a readable source carries no reason.
  if (v.state === 'UNKNOWN' ? v.reason === null || v.items.length > 0 : v.reason !== null) fail()
  return v
}
function vesselsNamed<T extends Record<string, unknown>>(v: T): T {
  if (!Array.isArray(v.vessels) || !v.vessels.every(x => exact(x, ['id', 'code', 'name', 'kind', 'canWrite', 'status']) && isVesselStatus(x.status) && isGuid(x.id) && typeof x.code === 'string' && typeof x.name === 'string' &&
    typeof x.kind === 'string' && typeof x.canWrite === 'boolean') || !Array.isArray(v.coverage) || !v.coverage.every(c => typeof c === 'string')) fail()
  const named = new Set((v.vessels as { id: string }[]).map(x => x.id))
  if (v.vesselId === null && Array.isArray(v.items) && v.items.some(i => !named.has((i as { vesselId: string }).vesselId))) fail()
  return v
}
// vessel null: the all-vessel history (OP-02); every entry names a vessel the view names.
export const decodeHistory = (value: unknown, vessel: string | null) => vesselsNamed(view(value, vessel, ['vessels', 'coverage'], e =>
  exact(e, ['workOrderId', 'workOrderRevision', 'state', 'workOrderNo', 'assetId', 'assetCode', 'assetName', 'jobId', 'jobCode', 'jobTitle', 'actualFinish', 'meterAfter', 'executorCount', 'workDone',
    'findings', 'partsUsed', 'evidenceFiles', 'readingCount', 'verifiedAt', 'closedAt', 'repeatDefect', 'verifiedBy', 'vesselId', 'vesselCode', 'vesselName']) && roles(e.verifiedBy) &&
  (vessel === null ? isGuid(e.vesselId) : e.vesselId === vessel) && typeof e.vesselCode === 'string' && typeof e.vesselName === 'string' && isGuid(e.workOrderId) && count(e.workOrderRevision) && one(e.state, ['VERIFIED', 'CLOSED']) &&
  [e.workOrderNo, e.assetCode, e.assetName, e.jobCode, e.jobTitle, e.meterAfter, e.workDone, e.findings].every(text) && guid(e.assetId) && guid(e.jobId) && day(e.actualFinish) &&
  [e.executorCount, e.evidenceFiles, e.readingCount].every(count) && instant(e.verifiedAt) && instant(e.closedAt) && e.repeatDefect === 'UNKNOWN' && Array.isArray(e.partsUsed) &&
  e.partsUsed.every(p => exact(p, ['spareId', 'quantity', 'description']) && guid(p.spareId) && typeof p.quantity === 'string' && text(p.description)))) as unknown as HistoryView

export const validAssetEntry = (a: unknown): a is AssetEntry =>
    exact(a, ['assetId', 'code', 'name', 'systemFamily', 'maker', 'model', 'serialNumber', 'criticality', 'status', 'responsibleRoleId', 'lastMaintenance', 'nextDue', 'openDefects',
      'revision', 'savedAt', 'details', 'notes', 'requirements', 'condition', 'verifiedBy', 'returnToService', 'waiting']) && typeof a.waiting === 'boolean' && count(a.revision) && instant(a.savedAt) && validAssetDetails(a.details) && text(a.notes) && Array.isArray(a.requirements) &&
    a.requirements.every(r => typeof r === 'string') && (a.condition === null || one(a.condition, ['NORMAL', 'CAUTION', 'WARNING', 'ALARM', 'UNKNOWN'])) && roles(a.verifiedBy) &&
    (a.returnToService === null || exact(a.returnToService, ['defectId', 'recordedAt', 'decidedBy']) && isGuid(a.returnToService.defectId) && timestamp(a.returnToService.recordedAt) && Array.isArray(a.returnToService.decidedBy) && roles(a.returnToService.decidedBy)) && isGuid(a.assetId) &&
    [a.code, a.name, a.systemFamily, a.maker, a.model, a.serialNumber].every(text) && one(a.criticality, ['CRITICAL', 'IMPORTANT', 'STANDARD', 'UNKNOWN']) && typeof a.status === 'string' &&
    guid(a.responsibleRoleId) && day(a.lastMaintenance) && (a.nextDue === null || exact(a.nextDue, ['state', 'reason', 'date', 'meter', 'planId']) && one(a.nextDue.state, ['Due', 'NotDue', 'ReviewRequired']) &&
      typeof a.nextDue.reason === 'string' && day(a.nextDue.date) && text(a.nextDue.meter) && isGuid(a.nextDue.planId)) &&
    (a.openDefects === null || Array.isArray(a.openDefects) && a.openDefects.every(d => exact(d, ['defectId', 'defectNo', 'failureConsequence']) && isGuid(d.defectId) && text(d.defectNo) && text(d.failureConsequence)))
// An unreadable defect source must never arrive as "no open defects".
export const readableEntry = (a: AssetEntry, s: Pick<AssetView, 'defectState' | 'conditionState'>) => (a.openDefects === null) === (s.defectState !== 'AVAILABLE') && (a.condition === null || s.conditionState === 'AVAILABLE')
export function decodeAssets(value: unknown, vessel: string): AssetView {
  const v = view(value, vessel, ['maintenanceState', 'historyState', 'defectState', 'conditionState'], validAssetEntry)
  if (![v.maintenanceState, v.historyState, v.defectState, v.conditionState].every(s => one(s, sources))) fail()
  const typed = v as unknown as AssetView
  if (typed.items.some(a => !readableEntry(a, typed))) fail()
  return typed
}
const metric = (m: unknown) => exact(m, ['state', 'value']) && one(m.state, ['KNOWN', 'UNKNOWN', 'NOT_ESTIMABLE']) && (m.state === 'KNOWN' ? decimal(m.value) : m.value === null)
export function decodeReliability(value: unknown, vessel: string): ReliabilityView {
  const v = view(value, vessel, ['periodFrom', 'periodTo', 'algorithm', 'sourceVersion', 'downtimesWithoutDefect', 'defectsWithoutEquipment'], e => {
    if (!exact(e, ['assetCode', 'assetName', 'result']) || !text(e.assetCode) || !text(e.assetName)) return false
    const r = e.result
    return exact(r, ['assetId', 'state', 'failureCount', 'restoredFailureCount', 'openFailureCount', 'unconfirmedFailures', 'downtimeHours', 'mtbfHours', 'mttrHours', 'repeatDefectRate', 'badActorRank', 'missingReasons']) &&
      isGuid(r.assetId) && one(r.state, ['PARTIAL', 'UNKNOWN']) && [r.failureCount, r.restoredFailureCount, r.openFailureCount].every(n => r.state === 'UNKNOWN' ? n === null : count(n)) &&
      count(r.unconfirmedFailures) && [r.downtimeHours, r.mtbfHours, r.mttrHours, r.repeatDefectRate].every(metric) && (r.badActorRank === null || count(r.badActorRank)) && codes(r.missingReasons)
  })
  if (!timestamp(v.periodFrom) || !timestamp(v.periodTo) || typeof v.algorithm !== 'string' || typeof v.sourceVersion !== 'string' || !count(v.downtimesWithoutDefect) || !count(v.defectsWithoutEquipment)) fail()
  return v as unknown as ReliabilityView
}
const query = (vessel: string) => { if (!isGuid(vessel)) throw new ApiError(400, 'invalid_context'); return 'vesselId=' + vessel }
export const technicalScreensApi = {
  history: async (vessel: string, signal: AbortSignal) => decodeHistory(await request<unknown>(`pms/maintenance-history?${query(vessel)}`, signal), vessel),
  historyAll: async (signal: AbortSignal) => decodeHistory(await request<unknown>('pms/maintenance-history', signal), null),
  assets: async (vessel: string, signal: AbortSignal) => decodeAssets(await request<unknown>(`pms/asset-reliability?${query(vessel)}`, signal), vessel),
  reliability: async (vessel: string, from: string, to: string, signal: AbortSignal) => decodeReliability(await request<unknown>(
    `pms/reliability?${query(vessel)}&periodFrom=${encodeURIComponent(from)}&periodTo=${encodeURIComponent(to)}`, signal), vessel),
}
