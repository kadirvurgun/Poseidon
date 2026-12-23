import { ApiError, request } from './api'
import { timestamp } from './date-validation'
import { guid, list, maybe, one, shape, text, whole } from './integration-definition-api'

// UXF-06: usage health (GET /api/v1/usage-health). Counts of recorded sign-ins and audited changes; nothing is estimated.
export const usageModules = ['fleet', 'tug', 'daily_operations', 'certificates', 'regulatory', 'documents', 'maintenance', 'defects', 'safety_events', 'permits', 'risk', 'moc', 'ideas',
  'workflow', 'integrations', 'reports', 'definitions', 'hr'] as const
export const userStatuses = ['ACTIVE', 'INACTIVE', 'NEVER_SIGNED_IN'] as const
export type UsageModule = { module: typeof usageModules[number]; created30: number; changes30: number; activeUsers30: number | null; lastActivityAt: string | null; everUsed: boolean; privateActors: boolean }
export type UsageUser = { accountId: string; login: string | null; lastSignInAt: string | null; lastSeenAt: string | null; signIns30: number; changes30: number; modules30: string[]; status: typeof userStatuses[number] }
export type UsageHealth = { asOf: string; accounts: number; activeUsers7: number; activeUsers30: number; signIns7: number; signIns30: number; created30: number; modulesUsed30: number
  modulesNeverUsed: number; neverSignedIn: number; hasData: boolean; modules: UsageModule[]; users: UsageUser[] }

const flag = (v: unknown) => typeof v === 'boolean'
const count = whole(0)
const moduleRow = shape({ module: one(usageModules), created30: count, changes30: count, activeUsers30: maybe(count), lastActivityAt: maybe(timestamp), everUsed: flag, privateActors: flag })
const userRow = shape({ accountId: guid, login: maybe(text), lastSignInAt: maybe(timestamp), lastSeenAt: maybe(timestamp), signIns30: count, changes30: count, modules30: list(one(usageModules)), status: one(userStatuses) })
const usage = shape({ asOf: timestamp, accounts: count, activeUsers7: count, activeUsers30: count, signIns7: count, signIns30: count, created30: count, modulesUsed30: count, modulesNeverUsed: count,
  neverSignedIn: count, hasData: flag, modules: list(moduleRow), users: list(userRow) })

// A private module (safety reports, ideas) never carries a per-person count; a decoded answer that does is refused.
export function decodeUsageHealth(v: unknown): UsageHealth {
  if (!usage(v) || (v as UsageHealth).modules.some(m => m.privateActors !== (m.activeUsers30 === null))) throw new ApiError(502, 'invalid_usage_contract')
  return v as UsageHealth
}
export const usageHealthApi = { read: async (signal: AbortSignal) => decodeUsageHealth(await request<unknown>('usage-health', signal)) }
