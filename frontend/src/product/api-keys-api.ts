import { ApiError, request } from './api'

// NP-08 (docs/tasks/nozzle-parity): read-only API keys of the company for outside systems (/api/v1/integration/api-keys). A key is shown in full only in the
// answer that created it; the server keeps only its hash and the first characters (keyPrefix) as a hint. A key ends on its expiry date or when it is revoked.
// Every use is written to the security audit by the server; the key record itself keeps no use history.
export const apiKeyStates = ['ACTIVE', 'EXPIRED', 'REVOKED'] as const
export type ApiKeyState = typeof apiKeyStates[number]
export type ApiKey = Readonly<{
  id: string; name: string; companyId: string | null; companyName: string | null; keyPrefix: string; scopes: readonly string[]; state: ApiKeyState
  createdBy: string; createdAt: string; expiresAt: string; revokedBy: string | null; revokedAt: string | null; revokeReason: string | null
  revision: number; version: number; canRevoke: boolean
  /** The full key: only in the answer of the create command, null everywhere else. Never stored by the browser. */
  secret: string | null
}>
export type ApiKeys = Readonly<{
  schemaVersion: 'api-keys.v1'; items: readonly ApiKey[]; total: number; page: number; pageSize: number
  canManage: boolean; scopes: readonly string[]; maxDays: number; rateLimitPerMinute: number
}>
export type ApiKeyCompany = Readonly<{ id: string; code: string; name: string }>

const isObject = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const optStr = (v: unknown) => v === null || v === undefined || typeof v === 'string'
const count = (v: unknown) => typeof v === 'number' && Number.isSafeInteger(v) && v >= 0
const strings = (v: unknown): v is string[] => Array.isArray(v) && v.every(x => typeof x === 'string')
const text = (v: unknown) => (v as string | null | undefined) ?? null
const bad = () => new ApiError(502, 'invalid_contract')

export function decodeApiKey(value: unknown): ApiKey {
  if (!isObject(value)) throw bad()
  const v = value
  if (typeof v.id !== 'string' || typeof v.name !== 'string' || !optStr(v.companyId) || !optStr(v.companyName) || typeof v.keyPrefix !== 'string' || !strings(v.scopes) ||
      !(apiKeyStates as readonly unknown[]).includes(v.state) || typeof v.createdBy !== 'string' || typeof v.createdAt !== 'string' || typeof v.expiresAt !== 'string' ||
      !optStr(v.revokedBy) || !optStr(v.revokedAt) || !optStr(v.revokeReason) || !count(v.revision) || typeof v.version !== 'number' || !Number.isSafeInteger(v.version) ||
      typeof v.canRevoke !== 'boolean' || !optStr(v.secret)) throw bad()
  // A key hash must never travel to the browser.
  if ('keyHash' in v || 'hash' in v) throw bad()
  return { id: v.id, name: v.name, companyId: text(v.companyId), companyName: text(v.companyName), keyPrefix: v.keyPrefix, scopes: v.scopes, state: v.state as ApiKeyState,
    createdBy: v.createdBy, createdAt: v.createdAt, expiresAt: v.expiresAt, revokedBy: text(v.revokedBy), revokedAt: text(v.revokedAt), revokeReason: text(v.revokeReason),
    revision: v.revision as number, version: v.version, canRevoke: v.canRevoke, secret: text(v.secret) }
}
export function decodeApiKeys(value: unknown): ApiKeys {
  if (!isObject(value) || value.schemaVersion !== 'api-keys.v1' || !Array.isArray(value.items) || !count(value.total) || !count(value.page) || !count(value.pageSize) ||
      typeof value.canManage !== 'boolean' || !strings(value.scopes) || !count(value.maxDays) || !count(value.rateLimitPerMinute)) throw bad()
  // A list never carries a secret: only the create answer does.
  const items = value.items.map(decodeApiKey)
  if (items.some(item => item.secret !== null)) throw bad()
  return { schemaVersion: 'api-keys.v1', items, total: value.total as number, page: value.page as number, pageSize: value.pageSize as number, canManage: value.canManage,
    scopes: value.scopes, maxDays: value.maxDays as number, rateLimitPerMinute: value.rateLimitPerMinute as number }
}
export function decodeCompanies(value: unknown): ApiKeyCompany[] {
  if (!isObject(value) || !Array.isArray(value.companies)) throw bad()
  return value.companies.map(c => { if (!isObject(c) || typeof c.id !== 'string' || typeof c.code !== 'string' || typeof c.name !== 'string') throw bad(); return { id: c.id, code: c.code, name: c.name } })
}

/** The grid query as the server reads it (useSupplyPage params), restricted to what this list understands. */
export function apiKeysPath(params: string): string {
  const given = new URLSearchParams(params), out = new URLSearchParams({ page: given.get('page') ?? '1', pageSize: given.get('pageSize') ?? '25' })
  const q = given.get('q')?.trim()
  if (q) out.set('q', q.slice(0, 100))
  const state = given.get('state')
  if (state && (apiKeyStates as readonly string[]).includes(state)) out.set('state', state)
  const sort = given.get('sort')
  if (sort && ['createdAt', 'expiresAt', 'name'].includes(sort)) { out.set('sort', sort); out.set('dir', given.get('dir') === 'asc' ? 'asc' : 'desc') }
  return 'integration/api-keys?' + out.toString()
}
export const apiKeysApi = {
  list: async (params: string, signal: AbortSignal) => decodeApiKeys(await request<unknown>(apiKeysPath(params), signal)),
  companies: async (signal: AbortSignal) => decodeCompanies(await request<unknown>('integration/profiles/options', signal)),
}
/** The body of the create command: a client id (the idempotent receipt), an optional company, the chosen scopes and the number of days. */
export const createBody = (id: string, name: string, companyId: string, scopes: readonly string[], days: number) =>
  ({ id, name: name.trim(), companyId: companyId || null, scopes: [...scopes].sort(), days })
