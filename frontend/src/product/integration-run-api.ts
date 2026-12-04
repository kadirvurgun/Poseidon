import { ApiError, request } from './api'
import { timestamp } from './date-validation'
import { directions, filled, flag, guid, healthStates, list, maybe, one, protocols, shape, targetSchemas, text, whole } from './integration-definition-api'
import type { Person } from './management-review-api'

// 63.02 §9-14 and §18 approved connectors in use and their runs. Closed wire decoding: an accepted run without a reviewer, an open run with an
// end, content the reader may not see and a state this page does not know are refused instead of being shown.
export const activationStates = ['ACTIVE', 'PAUSED', 'ENDED'] as const
export const openStates = ['QUEUED', 'RUNNING', 'RETRY_WAIT', 'STAGED', 'PREPARED', 'UNKNOWN'] as const
export const runStates = [...openStates, 'CHECKED', 'UNCHANGED', 'ACCEPTED', 'REJECTED', 'RELEASED', 'DELIVERED', 'DEAD_LETTER', 'CANCELLED', 'CLOSED'] as const
export const triggers = ['MANUAL', 'SCHEDULE', 'FILE', 'REPLAY'] as const
export const errorCodes = ['ADDRESS_NOT_RESOLVED', 'ADDRESS_NOT_PUBLIC', 'CONNECTION_FAILED', 'TLS_FAILED', 'TIMEOUT', 'REDIRECT_REFUSED', 'ACCESS_REFUSED', 'REQUEST_REFUSED', 'SOURCE_UNAVAILABLE', 'ANSWER_TOO_LARGE', 'ANSWER_TYPE_INVALID', 'SECRET_UNAVAILABLE',
  'NOT_CONFIGURED', 'ACTIVATOR_UNAVAILABLE', 'LEASE_LOST', 'RESULT_UNKNOWN', 'SOURCE_INVALID', 'SOURCE_EMPTY', 'SOURCE_TOO_LARGE', 'MAPPING_STOPPED', 'MAPPING_LIMIT_EXCEEDED', 'NO_USABLE_ROW', 'PROTECTED_STORAGE_UNAVAILABLE'] as const
export const exportDomains: readonly string[] = ['vessel', 'equipment']
// One command holds at most 256 KB, and a file travels as text in it.
export const maxFileBytes = 180 * 1024

export type RunState = typeof runStates[number]
export type Vessel = { id: string; code: string; name: string }
export type RunOptions = { connectorId: string; versionNo: number | null; revision: number | null; direction: string | null; domains: string[]; blockers: string[]; author: boolean; canActivate: boolean; vessels: Vessel[]
  mappings: { id: string; code: string; versionNo: number; revision: number; targetSchema: string }[] }
export type Activation = { id: string; connectorId: string; connectorCode: string; connectorVersionNo: number; mappingCode: string | null; mappingVersionNo: number | null; vessel: Vessel; category: string; direction: string; protocol: string; state: typeof activationStates[number]
  healthState: string; lastRunState: RunState | null; lastAttemptAt: string | null; lastSuccessAt: string | null; intervalSeconds: number | null; nextRunAt: string | null; missing: string[]; openRunId: string | null; activatedBy: string; activatedAt: string; reason: string
  changedBy: string | null; changeReason: string | null; endedAt: string | null; people: Person[]; version: number; canPause: boolean; canResume: boolean; canEnd: boolean; canStart: boolean; canUpload: boolean; sampleFile: boolean }
export type RunRow = { id: string; connectorId: string; connectorCode: string; connectorName: string | null; vessel: Vessel; category: string; direction: string; trigger: string; dryRun: boolean; state: RunState; errorCode: string | null; totalRows: number; mappedRows: number; attempts: number
  createdAt: string; savedAt: string }
type Page<T> = { items: T[]; offset: number; limit: number; hasMore: boolean }
export type RunPage = Page<RunRow>
export type ActivationPage = Page<Activation>
export type RunContent = { state: 'NONE' | 'AVAILABLE' | 'ACCESS_REQUIRED'; headers: string[]; rows: string[][]; document: string | null }
export type Run = { run: RunRow; connectorVersionNo: number; mappingCode: string | null; mappingVersionNo: number | null; protocol: string; sourceHash: string | null; httpStatus: number | null; maxAttempts: number; lastAttemptAt: string | null; nextAttemptAt: string | null; endedAt: string | null
  startedBy: string | null; reviewedBy: string | null; reviewedAt: string | null; replayOfId: string | null; replayedById: string | null; importBatchId: string | null; results: { number: number; outcome: string; codes: string[] }[]; content: RunContent
  history: { revision: number; state: RunState; code: string | null; reason: string | null; actorId: string | null; at: string }[]; people: Person[]; version: number; canAccept: boolean; canReject: boolean; canCancel: boolean; canReplay: boolean; canDownload: boolean }

const version = whole(1), count = whole(0), vessel = shape({ id: guid, code: filled, name: filled }), people = list(shape({ id: guid, roles: list(filled) })), schema = one(targetSchemas), runState = one(runStates), error = maybe(one(errorCodes))
const runOptions = shape({ connectorId: guid, versionNo: maybe(version), revision: maybe(version), direction: maybe(one(directions)), domains: list(schema), blockers: list(filled), author: flag, canActivate: flag, vessels: list(vessel),
  mappings: list(shape({ id: guid, code: filled, versionNo: version, revision: version, targetSchema: schema })) })
const activation = shape({ id: guid, connectorId: guid, connectorCode: filled, connectorVersionNo: version, mappingCode: maybe(filled), mappingVersionNo: maybe(version), vessel, category: schema, direction: one(directions), protocol: one(protocols), state: one(activationStates),
  healthState: one(healthStates), lastRunState: maybe(runState), lastAttemptAt: maybe(timestamp), lastSuccessAt: maybe(timestamp), intervalSeconds: maybe(version), nextRunAt: maybe(timestamp), missing: list(filled), openRunId: maybe(guid), activatedBy: guid, activatedAt: timestamp, reason: filled,
  changedBy: maybe(guid), changeReason: maybe(filled), endedAt: maybe(timestamp), people, version: count, canPause: flag, canResume: flag, canEnd: flag, canStart: flag, canUpload: flag, sampleFile: flag })
const runRow = shape({ id: guid, connectorId: guid, connectorCode: filled, connectorName: maybe(filled), vessel, category: schema, direction: one(directions), trigger: one(triggers), dryRun: flag, state: runState, errorCode: error, totalRows: count, mappedRows: count, attempts: count,
  createdAt: timestamp, savedAt: timestamp })
const paged = { offset: count, limit: version, hasMore: flag }
const run = shape({ run: runRow, connectorVersionNo: version, mappingCode: maybe(filled), mappingVersionNo: maybe(version), protocol: one(protocols), sourceHash: maybe(filled), httpStatus: maybe(version), maxAttempts: version, lastAttemptAt: maybe(timestamp), nextAttemptAt: maybe(timestamp),
  endedAt: maybe(timestamp), startedBy: maybe(guid), reviewedBy: maybe(guid), reviewedAt: maybe(timestamp), replayOfId: maybe(guid), replayedById: maybe(guid), importBatchId: maybe(guid), results: list(shape({ number: version, outcome: filled, codes: list(filled) })),
  content: shape({ state: one(['NONE', 'AVAILABLE', 'ACCESS_REQUIRED']), headers: list(filled), rows: list(list(text)), document: maybe(filled) }),
  history: list(shape({ revision: version, state: runState, code: error, reason: maybe(filled), actorId: maybe(guid), at: timestamp })), people, version: count, canAccept: flag, canReject: flag, canCancel: flag, canReplay: flag, canDownload: flag })

function decoded<T>(valid: (v: unknown) => boolean, v: unknown, rule: (value: T) => boolean = () => true): T { if (!valid(v) || !rule(v as T)) throw new ApiError(502, 'invalid_integration_contract'); return v as T }
// An approved version that still lacks something cannot be put into use, and what is missing is always named.
export const decodeRunOptions = (v: unknown) => decoded<RunOptions>(runOptions, v, o => !o.canActivate || o.blockers.length === 0 && !o.author && o.revision !== null)
const honest = (a: Activation) => (a.state === 'ENDED') === (a.endedAt !== null) && !(a.missing.length > 0 && (a.canStart || a.canUpload || a.healthState === 'HEALTHY')) && !(a.lastAttemptAt === null && a.healthState === 'HEALTHY')
export const decodeActivation = (v: unknown) => decoded<Activation>(activation, v, honest)
export const decodeActivationPage = (v: unknown) => decoded<ActivationPage>(shape({ ...paged, items: list(activation) }), v, p => p.items.every(honest))
export const decodeRunPage = (v: unknown) => decoded<RunPage>(shape({ ...paged, items: list(runRow) }), v)
export const decodeRun = (v: unknown, id?: string) => decoded<Run>(run, v, r => (id === undefined || r.run.id === id) && openStates.some(s => s === r.run.state) === (r.endedAt === null) && !(['ACCEPTED', 'REJECTED', 'RELEASED', 'DELIVERED'].includes(r.run.state) && r.reviewedBy === null) &&
  !(r.reviewedBy !== null && r.reviewedBy === r.startedBy) && (r.content.state === 'AVAILABLE' || r.content.rows.length === 0 && r.content.document === null && !r.canAccept && !r.canDownload) && r.content.rows.every(row => row.length === r.content.headers.length))

export const activationPath = 'integration/activations', exchangePath = 'integration/runs'
const at = (path: string, offset: number, connector: string | null) => `${path}?offset=${Math.max(0, Math.trunc(offset))}${connector ? `&connectorId=${connector}` : ''}`
export const integrationRunApi = {
  options: async (connector: string, signal: AbortSignal) => decodeRunOptions(await request<unknown>(`integration/run-options/${connector}`, signal)),
  activations: async (connector: string, offset: number, signal: AbortSignal) => decodeActivationPage(await request<unknown>(at(activationPath, offset, connector), signal)),
  runs: async (offset: number, signal: AbortSignal) => decodeRunPage(await request<unknown>(at(exchangePath, offset, null), signal)),
  run: async (id: string, signal: AbortSignal) => decodeRun(await request<unknown>(`${exchangePath}/${id}`, signal), id),
}
export async function saveFile(path: string, fileName: string) {
  const response = await fetch('/api/v1/' + path, { credentials: 'same-origin', cache: 'no-store' })
  if (!response.ok) throw new ApiError(response.status)
  const url = URL.createObjectURL(await response.blob()), link = document.createElement('a')
  link.href = url; link.download = fileName; link.click(); URL.revokeObjectURL(url)
}
// The bytes as base64 text. null: the file is empty or too large, so nothing is sent.
export function fileText(file: File): Promise<string | null> {
  if (file.size === 0 || file.size > maxFileBytes) return Promise.resolve(null)
  return new Promise((resolve, reject) => {
    const reader = new FileReader(); reader.onerror = () => reject(new Error('file_unreadable'))
    reader.onload = () => { const url = String(reader.result); resolve(url.slice(url.indexOf(',') + 1)) }
    reader.readAsDataURL(file)
  })
}
