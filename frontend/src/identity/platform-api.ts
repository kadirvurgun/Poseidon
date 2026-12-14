import { ApiError } from '../product/api'
import { identityCall, type TenancyMode } from './identity-http'

// IDENTITY-LOCAL-01 WP-E: tenancy mode and tenants (WP-D platform/*). The server enforces every rule (SingleTenant refuses a
// second tenant; switching to SingleTenant needs exactly one active tenant); this page only explains and sends the request.
const bad = (): never => { throw new ApiError(502, 'invalid_platform_contract') }
const obj = (v: unknown): Record<string, unknown> => v && typeof v === 'object' && !Array.isArray(v) ? v as Record<string, unknown> : bad()
const str = (v: unknown): string => typeof v === 'string' ? v : bad()
const mode = (v: unknown): TenancyMode => v === 'SingleTenant' || v === 'MultiTenant' ? v : bad()

export type PlatformSettings = { tenancyMode: TenancyMode; defaultTenantId: string | null; version: number | null }
export function decodeSettings(v: unknown): PlatformSettings {
  const o = obj(v)
  return { tenancyMode: mode(o.tenancyMode), defaultTenantId: typeof o.defaultTenantId === 'string' ? o.defaultTenantId : null,
    version: typeof o.version === 'number' ? o.version : null }
}
export type PlatformTenant = { id: string; code: string; name: string; status: string | null; version: number | null }
export function decodeTenants(v: unknown): PlatformTenant[] {
  const items = Array.isArray(v) ? v : Array.isArray(obj(v).items) ? obj(v).items as unknown[] : bad()
  return items.map(x => { const o = obj(x); return { id: str(o.id), code: str(o.code), name: str(o.name), status: typeof o.status === 'string' ? o.status : null,
    version: typeof o.version === 'number' ? o.version : null } })
}

export const platformApi = {
  settings: async (signal: AbortSignal) => decodeSettings(await identityCall('platform/settings', { signal })),
  saveSettings: async (body: { tenancyMode: TenancyMode; defaultTenantId: string | null; expectedVersion?: number | null }, signal: AbortSignal) =>
    decodeSettings(await identityCall('platform/settings', { method: 'PUT', body, idempotencyKey: true, signal })),
  tenants: async (signal: AbortSignal) => decodeTenants(await identityCall('platform/tenants', { signal })),
  createTenant: (body: { code: string; name: string }, signal: AbortSignal) => identityCall('platform/tenants', { body, idempotencyKey: true, signal }),
  renameTenant: (id: string, body: { name: string; expectedVersion?: number | null }, signal: AbortSignal) =>
    identityCall(`platform/tenants/${encodeURIComponent(id)}`, { method: 'PUT', body, idempotencyKey: true, signal }),
}

/** Tenant code as the sign-in page uses it (?org=<code>): lower-case letters, digits and hyphens. */
export const validTenantCode = (code: string) => /^[a-z0-9](?:[a-z0-9-]{0,38}[a-z0-9])?$/.test(code)
