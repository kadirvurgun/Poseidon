import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { ApiError, request } from './api'
import { isVesselStatus, type VesselStatus } from './directory-contract'
import { arr, bool, guid, int, nul, one, rec, text, time, type Check } from './hr-api'
import { calendar } from './date-validation'
import { isReferenceToken } from './record-reference-api'
import type { OwnerRole } from './technical-api'

// Optional facts of equipment and maintenance jobs (11.01, 59.04 Rev2). An empty answer stays unknown; nothing here releases equipment or work.
export const strategies = ['PREVENTIVE', 'CONDITION', 'RUN_TO_FAILURE', 'COMBINED'] as const
export const assetStates = ['DRAFT', 'ACTIVE', 'IN_TRANSIT', 'RETIRED'] as const
export const consequences = ['SAFETY', 'ENVIRONMENT', 'OPERABILITY', 'QUALITY', 'COST'] as const
export const redundancies = ['NONE', 'PARTIAL', 'FULL'] as const
export const jobTypes = ['INSPECTION', 'SERVICE', 'TEST', 'CALIBRATION', 'REPAIR'] as const
export const triggers = ['CALENDAR', 'METER', 'HYBRID', 'CONDITION'] as const
export const calendarUnits = ['DAY', 'WEEK', 'MONTH', 'YEAR'] as const
export const meterUnits = ['HOUR', 'CYCLE', 'KM'] as const
const jobStates = ['DRAFT', 'PUBLISHED', 'RETIRED'] as const, historyStates = [...jobStates, 'SUPERSEDED'] as const

export type AssetDetails = { status: typeof assetStates[number] | null; partNumber: string | null; failureConsequences: (typeof consequences)[number][] | null; redundancy: typeof redundancies[number] | null
  maintenanceStrategy: typeof strategies[number] | null; warrantyExpiry: string | null; sparePartGroup: string | null; drawingRef: string | null; manualRef: string | null }
export const emptyAssetDetails: AssetDetails = { status: null, partNumber: null, failureConsequences: null, redundancy: null, maintenanceStrategy: null, warrantyExpiry: null, sparePartGroup: null, drawingRef: null, manualRef: null }
export type JobDetails = { jobType: typeof jobTypes[number] | null; maintenanceStrategy: typeof strategies[number] | null; triggerType: typeof triggers[number] | null; calendarInterval: number | null
  calendarUnit: typeof calendarUnits[number] | null; meterInterval: string | null; meterUnit: typeof meterUnits[number] | null; estimatedMinutes: number | null; permitRequired: boolean | null; riskAssessmentRequired: boolean | null
  criticalJob: boolean | null; instructions: string | null; checklistRef: string | null; equipmentScope: string[] | null; requiredRanks: string[] | null; requiredCompetences: string[] | null; requiredSpares: string[] | null; requiredTools: string[] | null }
export const emptyJobDetails: JobDetails = { jobType: null, maintenanceStrategy: null, triggerType: null, calendarInterval: null, calendarUnit: null, meterInterval: null, meterUnit: null, estimatedMinutes: null, permitRequired: null,
  riskAssessmentRequired: null, criticalJob: null, instructions: null, checklistRef: null, equipmentScope: null, requiredRanks: null, requiredCompetences: null, requiredSpares: null, requiredTools: null }
export type JobInForce = { revision: number; details: JobDetails; savedAt: string }
export type Job = { id: string; code: string; title: string; revision: number; state: typeof jobStates[number]; details: JobDetails; missing: string[]; provenance: string; savedAt: string | null; canDecide: boolean; inForce: JobInForce | null
  vesselId: string; vesselCode: string; vesselName: string }
// OP-02: vesselId is null when the pool lists every vessel in scope; vessels names them with the create predicate per vessel.
export type OperationVessel = { id: string; code: string; name: string; kind: string; canWrite: boolean; status: VesselStatus }
export type JobPool = { vesselId: string | null; items: Job[]; canWrite: boolean; hasMore: boolean; canReadHistory: boolean; vessels: OperationVessel[]; coverage: string[] }
export type JobHistoryEntry = { revision: number; action: 'SAVE' | 'PUBLISH' | 'RETIRE'; state: typeof historyStates[number]; details: JobDetails; reason: string | null; by: string[]; savedAt: string }
export type JobHistory = { vesselId: string; jobId: string; items: JobHistoryEntry[]; hasMore: boolean }

const pin: Check<string> = (v): v is string => isReferenceToken(v)
const day: Check<string> = (v): v is string => typeof v === 'string' && calendar(v)
const longText: Check<string> = (v): v is string => typeof v === 'string' && v.length > 0 && v.length <= 4000
const assetDetails = rec<AssetDetails>({ status: nul(one(assetStates)), partNumber: nul(text), failureConsequences: nul(arr(one(consequences), 5)), redundancy: nul(one(redundancies)), maintenanceStrategy: nul(one(strategies)),
  warrantyExpiry: nul(day), sparePartGroup: nul(text), drawingRef: nul(pin), manualRef: nul(pin) })
export const validAssetDetails = (v: unknown): v is AssetDetails | null | undefined => v === null || v === undefined || assetDetails(v)
const jobDetails = rec<JobDetails>({ jobType: nul(one(jobTypes)), maintenanceStrategy: nul(one(strategies)), triggerType: nul(one(triggers)), calendarInterval: nul(int), calendarUnit: nul(one(calendarUnits)), meterInterval: nul(text),
  meterUnit: nul(one(meterUnits)), estimatedMinutes: nul(int), permitRequired: nul(bool), riskAssessmentRequired: nul(bool), criticalJob: nul(bool), instructions: nul(longText), checklistRef: nul(pin), equipmentScope: nul(arr(pin, 100)),
  requiredRanks: nul(arr(pin, 20)), requiredCompetences: nul(arr(pin, 20)), requiredSpares: nul(arr(pin, 100)), requiredTools: nul(arr(text, 50)) })
const job = rec<Job>({ id: guid, code: text, title: text, revision: int, state: one(jobStates), details: jobDetails, missing: arr(text, 20), provenance: text, savedAt: nul(time), canDecide: bool, inForce: nul(rec<JobInForce>({ revision: int, details: jobDetails, savedAt: time })),
  vesselId: guid, vesselCode: text, vesselName: text })
export const operationVessel = rec<OperationVessel>({ id: guid, code: text, name: text, kind: text, canWrite: bool, status: isVesselStatus })
const pool = rec<JobPool>({ vesselId: nul(guid), items: arr(job, 2000), canWrite: bool, hasMore: bool, canReadHistory: bool, vessels: arr(operationVessel, 1000), coverage: arr(text, 10) })
const history = rec<JobHistory>({ vesselId: guid, jobId: guid, items: arr(rec<JobHistoryEntry>({ revision: int, action: one(['SAVE', 'PUBLISH', 'RETIRE']), state: one(historyStates), details: jobDetails, reason: nul(longText), by: arr(text, 50), savedAt: time }), 200), hasMore: bool })

export type JobSave = { id: string; expectedVersion: number | null; code: string | null; title: string | null; details: JobDetails }
export type JobDecision = { expectedVersion: number; action: 'PUBLISH' | 'RETIRE'; reason: string }
const fail = (): never => { throw new ApiError(502, 'invalid_maintenance_job_contract') }
// A card of another vessel than the asked one, or of a vessel the pool does not name, is refused.
export function decodeJobPool(value: unknown, vessel: string | null): JobPool {
  return pool(value) && value.vesselId === vessel && value.items.every(j => (vessel === null || j.vesselId === vessel) && value.vessels.some(v => v.id === j.vesselId)) ? value : fail()
}
async function post(path: string, body: JobSave | JobDecision, id: string, csrf: string, key: string, signal: AbortSignal): Promise<Job> {
  const value = await request<unknown>(path, signal, { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': key }, body: JSON.stringify(body) })
  return job(value) && value.id === id ? value : fail()
}
export const jobApi = {
  pool: async (vessel: string, signal: AbortSignal) => decodeJobPool(await request<unknown>(`pms/jobs?vesselId=${vessel}`, signal), vessel),
  poolAll: async (signal: AbortSignal) => decodeJobPool(await request<unknown>('pms/jobs', signal), null),
  history: async (vessel: string, id: string, signal: AbortSignal) => { const value = await request<unknown>(`pms/jobs/${id}/history?vesselId=${vessel}`, signal); return history(value) && value.vesselId === vessel && value.jobId === id ? value : fail() },
  save: (vessel: string, body: JobSave, csrf: string, key: string, signal: AbortSignal) => post(`pms/jobs?vesselId=${vessel}`, body, body.id, csrf, key, signal),
  decide: (vessel: string, id: string, body: JobDecision, csrf: string, key: string, signal: AbortSignal) => post(`pms/jobs/${id}/decision?vesselId=${vessel}`, body, id, csrf, key, signal),
}

export const detailsCopy = localizedCopy('TechnicalDetails_tsx_copy')
const roleCopy = localizedCopy('UserAdmin_tsx_copy')
// Accounts and roles are shown by the name of the role; an id never stands in for a name.
export const roleNames = (codes: readonly string[], language: Locale) => codes.map(code => (roleCopy[language] as Readonly<Record<string, string>>)['bundle_' + code] ?? code).join(', ') || detailsCopy[language].roleUnknown
export const ownerRoleName = (id: string | null, roles: readonly OwnerRole[] | undefined, language: Locale) => !id ? null : roleNames(roles?.filter(r => r.id === id).map(r => r.code) ?? [], language)
// Every code of a work order, job, equipment or spare by its name; a code of the server without a name stays the code.
export const codeName = (prefix: string, code: string | null, language: Locale) => code === null ? null : (detailsCopy[language] as Readonly<Record<string, string>>)[prefix + code] ?? code
export const hours = (minutes: number | null) => minutes === null ? '' : String(Number((minutes / 60).toFixed(4)))
// 59.04: the estimate is kept in whole minutes; hours that are no whole number of minutes are refused, not rounded.
export function minutes(value: string): number | null | undefined {
  if (!value.trim()) return null
  const result = Number(value.replace(',', '.')) * 60
  return Number.isFinite(result) && Math.abs(result - Math.round(result)) < 1e-6 && Math.round(result) > 0 && Math.round(result) <= 525600 ? Math.round(result) : undefined
}
