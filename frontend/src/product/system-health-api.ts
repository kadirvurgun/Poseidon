import { ApiError, request } from './api'
import { isGuid } from './identifiers'
import { timestamp } from './date-validation'

// Coordinated S4 contract. Actual OpenAPI regeneration is deferred to the PR gate.
type ProcessObservation<T> = { state: 'Observed' | 'Unavailable'; scope: 'TenantProcessSinceStart' } & T
export type SystemHealth = {
  vesselId: string; readAt: string
  api: ProcessObservation<{ requests: number | null; errors: number | null; averageLatencyMs: number | null }>
  audit: ProcessObservation<{ persisted: number | null; unavailable: number | null; averageLatencyMs: number | null }>
  sync: { state: 'Observed'; scope: 'SelectedVesselServerOutcomes'; committed: number; unresolvedConflicts: number; localBacklog: null; lastCommittedAt: string | null }
  files: { state: 'ConfiguredUnprobed' | 'Unavailable'; adapter: 'LocalDevelopment' | 'S3' | 'Unavailable'; scanState: 'ConfiguredUnprobed' | 'Unavailable' }
  freshness: ProcessObservation<{ current: number | null; stale: number | null; future: number | null; unknown: number | null; unavailable: number | null }>
  service: { state: 'Observed' | 'Unavailable'; startedAt: string | null; uptimeSeconds: number | null }
  notifications: { state: 'Observed'; scope: 'SelectedVesselDurable'; openUnacknowledged: number; overdueEscalations: number; dispatch: NotificationDispatch; lastCompletedAt: string | null; nextRunAt: string | null }
}
export const notificationDispatchStates = ['NotObserved', 'Running', 'LeaseExpired', 'SchedulerDisabled', 'Overdue', 'Current'] as const
export type NotificationDispatch = typeof notificationDispatchStates[number]
const object = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const exact = (v: unknown, keys: string[]): v is Record<string, unknown> => object(v) && Object.keys(v).length === keys.length && keys.every(k => Object.hasOwn(v, k))
const count = (v: unknown) => typeof v === 'number' && Number.isSafeInteger(v) && v >= 0
const optionalTime = (v: unknown) => v === null || timestamp(v)
const latency = (v: unknown) => typeof v === 'number' && Number.isFinite(v) && v >= 0
function process(v: unknown, fields: string[], latencyField = false) {
  return exact(v, ['state', 'scope', ...fields]) && v.scope === 'TenantProcessSinceStart' && typeof v.state === 'string' && ['Observed', 'Unavailable'].includes(v.state) &&
    fields.every(field => v.state === 'Unavailable' ? v[field] === null : latencyField && field === 'averageLatencyMs' ? latency(v[field]) : count(v[field]))
}
export function decodeSystemHealth(value: unknown, vessel: string): SystemHealth {
  if (!isGuid(vessel) || !exact(value, ['vesselId', 'readAt', 'api', 'audit', 'sync', 'files', 'freshness', 'service', 'notifications']) || value.vesselId !== vessel || !timestamp(value.readAt) ||
    !process(value.api, ['requests', 'errors', 'averageLatencyMs'], true) || !process(value.audit, ['persisted', 'unavailable', 'averageLatencyMs'], true) ||
    !process(value.freshness, ['current', 'stale', 'future', 'unknown', 'unavailable']) ||
    !exact(value.sync, ['state', 'scope', 'committed', 'unresolvedConflicts', 'localBacklog', 'lastCommittedAt']) || value.sync.state !== 'Observed' || value.sync.scope !== 'SelectedVesselServerOutcomes' ||
    !count(value.sync.committed) || !count(value.sync.unresolvedConflicts) || value.sync.localBacklog !== null || !optionalTime(value.sync.lastCommittedAt) ||
    // A committed count without a last-commit time (or the reverse) is contradictory, not "healthy".
    (value.sync.committed === 0) !== (value.sync.lastCommittedAt === null) ||
    !exact(value.service, ['state', 'startedAt', 'uptimeSeconds']) ||
    !(value.service.state === 'Observed' && timestamp(value.service.startedAt) && count(value.service.uptimeSeconds) ||
      value.service.state === 'Unavailable' && value.service.startedAt === null && value.service.uptimeSeconds === null) ||
    !exact(value.notifications, ['state', 'scope', 'openUnacknowledged', 'overdueEscalations', 'dispatch', 'lastCompletedAt', 'nextRunAt']) ||
    value.notifications.state !== 'Observed' || value.notifications.scope !== 'SelectedVesselDurable' ||
    !count(value.notifications.openUnacknowledged) || !count(value.notifications.overdueEscalations) || (value.notifications.overdueEscalations as number) > (value.notifications.openUnacknowledged as number) ||
    typeof value.notifications.dispatch !== 'string' || !(notificationDispatchStates as readonly string[]).includes(value.notifications.dispatch) ||
    !optionalTime(value.notifications.lastCompletedAt) || !optionalTime(value.notifications.nextRunAt) ||
    !exact(value.files, ['state', 'adapter', 'scanState']) || typeof value.files.state !== 'string' || !['ConfiguredUnprobed', 'Unavailable'].includes(value.files.state) ||
    typeof value.files.adapter !== 'string' || !['LocalDevelopment', 'S3', 'Unavailable'].includes(value.files.adapter) || typeof value.files.scanState !== 'string' || !['ConfiguredUnprobed', 'Unavailable'].includes(value.files.scanState)) throw new ApiError(502, 'invalid_health_contract')
  return value as SystemHealth
}
export async function loadSystemHealth(vessel: string, signal: AbortSignal) {
  if (!isGuid(vessel)) throw new ApiError(400, 'invalid_health_context')
  return decodeSystemHealth(await request<unknown>(`system-health?vesselId=${encodeURIComponent(vessel)}`, signal), vessel)
}

// U-25: tenant-wide services, queues and integrations. No vessel; an unknown key or state is a contract failure, never "up".
export const serviceKeys = ['API', 'DATABASE', 'NOTIFICATION_SCHEDULER', 'INVITATION_EMAIL', 'INTEGRATION_RUNS', 'FILE_STORAGE', 'MALWARE_SCAN'] as const
export const serviceStates = ['UP', 'DEGRADED', 'DOWN', 'DISABLED', 'NOT_CONFIGURED', 'CONFIGURED_UNPROBED', 'NOT_OBSERVED'] as const
export type ServiceKey = typeof serviceKeys[number]
export type ServiceState = typeof serviceStates[number]
export type ServiceCheck = { key: ServiceKey; state: ServiceState; reasons: string[]; count: number | null; lastAt: string | null }
export type SystemServices = { readAt: string; services: ServiceCheck[] }
const reasonCode = (v: unknown) => typeof v === 'string' && /^[A-Z][A-Z0-9_]{1,63}$/.test(v)
export function decodeSystemServices(value: unknown): SystemServices {
  const ok = exact(value, ['readAt', 'services']) && timestamp(value.readAt) && Array.isArray(value.services) && value.services.length <= serviceKeys.length &&
    new Set((value.services as unknown[]).map(s => object(s) ? s.key : null)).size === value.services.length &&
    (value.services as unknown[]).every(s => exact(s, ['key', 'state', 'reasons', 'count', 'lastAt']) && typeof s.key === 'string' && (serviceKeys as readonly string[]).includes(s.key) &&
      typeof s.state === 'string' && (serviceStates as readonly string[]).includes(s.state) && Array.isArray(s.reasons) && s.reasons.length <= 8 && s.reasons.every(reasonCode) &&
      (s.count === null || count(s.count)) && optionalTime(s.lastAt))
  if (!ok) throw new ApiError(502, 'invalid_health_contract')
  return value as SystemServices
}
export async function loadSystemServices(signal: AbortSignal) {
  return decodeSystemServices(await request<unknown>('system-health/services', signal))
}
