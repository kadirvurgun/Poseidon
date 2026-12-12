import type { GridQuery } from '../components/patterns'
import { ApiError, request } from './api'
import { readEntityRoute } from './entity-route'

// MD-01 (docs/analysis/product-ux-gap-20261211.md §3): the fleet-wide vessel and tug definitions list
// (GET /api/v1/vessel-registry), one row (GET /api/v1/vessel-registry/{id}) and retire / reactivate
// (POST /api/v1/vessels/{id}/status). Particulars (IMO, flag, type, class, GT) are read from the vessel's regulatory
// profile; when that profile is not readable for the caller the server withholds them (particularsWithheld).
export type VesselStatus = 'Active' | 'Retired'
export type RegistryRow = Readonly<{
  id: string; code: string; name: string; kind: 'Ship' | 'Tug'
  companyId: string; companyCode: string; companyName: string
  status: VesselStatus; statusChangedAt: string | null; statusReason: string | null
  version: number; canEdit: boolean; canManage: boolean
  imo: string | null; flag: string | null; shipType: string | null; classSociety: string | null; grossTonnage: number | null
  particularsWithheld: boolean
  /** MD-02 tenant classification; null = not assigned. A retired group or type stays on the vessels that carry it. */
  fleetGroup: RegistryRef | null; vesselType: RegistryRef | null
}>
export type RegistryRef = Readonly<{ id: string; code: string; name: string; status: VesselStatus }>
export type RegistryPage = Readonly<{ items: readonly RegistryRow[]; offset: number; limit: number; total: number }>

const isObject = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const str = (v: unknown) => typeof v === 'string'
const optStr = (v: unknown) => v === null || v === undefined || typeof v === 'string'
function decodeRef(v: unknown): RegistryRef | null {
  if (v === null || v === undefined) return null
  if (!isObject(v) || !str(v.id) || !str(v.code) || !str(v.name) || (v.status !== 'Active' && v.status !== 'Retired')) throw new ApiError(502, 'invalid_contract')
  return { id: v.id as string, code: v.code as string, name: v.name as string, status: v.status }
}
const count = (v: unknown) => typeof v === 'number' && Number.isSafeInteger(v) && v >= 0

export function decodeRegistryRow(value: unknown): RegistryRow {
  if (!isObject(value)) throw new ApiError(502, 'invalid_contract')
  const v = value
  if (!str(v.id) || !str(v.code) || !str(v.name) || (v.kind !== 'Ship' && v.kind !== 'Tug') || !str(v.companyId) || !optStr(v.companyCode) || !optStr(v.companyName) ||
      (v.status !== 'Active' && v.status !== 'Retired') || !optStr(v.statusChangedAt) || !optStr(v.statusReason) ||
      typeof v.version !== 'number' || !Number.isInteger(v.version) || v.version < 1 || typeof v.canEdit !== 'boolean' || typeof v.canManage !== 'boolean' ||
      !optStr(v.imo) || !optStr(v.flag) || !optStr(v.shipType) || !optStr(v.classSociety) ||
      !(v.grossTonnage === null || v.grossTonnage === undefined || (typeof v.grossTonnage === 'number' && Number.isFinite(v.grossTonnage))) ||
      typeof v.particularsWithheld !== 'boolean') throw new ApiError(502, 'invalid_contract')
  return {
    id: v.id as string, code: v.code as string, name: v.name as string, kind: v.kind,
    companyId: v.companyId as string, companyCode: (v.companyCode as string | null) ?? '', companyName: (v.companyName as string | null) ?? '',
    status: v.status, statusChangedAt: (v.statusChangedAt as string | null) ?? null, statusReason: (v.statusReason as string | null) ?? null,
    version: v.version, canEdit: v.canEdit, canManage: v.canManage,
    imo: (v.imo as string | null) ?? null, flag: (v.flag as string | null) ?? null, shipType: (v.shipType as string | null) ?? null,
    classSociety: (v.classSociety as string | null) ?? null, grossTonnage: (v.grossTonnage as number | null) ?? null,
    particularsWithheld: v.particularsWithheld,
    fleetGroup: decodeRef(v.fleetGroup), vesselType: decodeRef(v.vesselType),
  }
}
export function decodeRegistryPage(value: unknown): RegistryPage {
  if (!isObject(value) || !Array.isArray(value.items) || !count(value.offset) || !count(value.total) || typeof value.limit !== 'number' || !Number.isSafeInteger(value.limit) || value.limit < 1)
    throw new ApiError(502, 'invalid_contract')
  return { items: value.items.map(decodeRegistryRow), offset: value.offset as number, limit: value.limit, total: value.total as number }
}

/** Grid column keys are the server sort keys; kind and status are the server filters. */
export const registrySortKeys = ['code', 'name', 'kind', 'company', 'status', 'imo', 'flag', 'shipType', 'gt', 'fleetGroup', 'vesselType'] as const
export function registryPath(query: GridQuery): string {
  const params = new URLSearchParams()
  const q = query.q.trim()
  if (q) params.set('q', q.slice(0, 100))
  const kind = query.filters.kind, status = query.filters.status
  if (kind === 'Ship' || kind === 'Tug') params.set('kind', kind)
  if (status === 'Active' || status === 'Retired') params.set('status', status)
  for (const key of ['fleetGroup', 'vesselType'] as const) {
    const value = query.filters[key]
    if (value && (value === 'none' || /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value))) params.set(key, value)
  }
  // MD-03: the companies page links "this company's vessels" with f.company=<id>.
  const company = query.filters.company
  if (company && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(company)) params.set('company', company)
  if (query.sort && (registrySortKeys as readonly string[]).includes(query.sort)) { params.set('sort', query.sort); params.set('dir', query.dir) }
  params.set('offset', String((query.page - 1) * query.pageSize))
  params.set('limit', String(Math.min(100, query.pageSize)))
  return 'vessel-registry?' + params.toString()
}
export const listRegistry = async (query: GridQuery, signal: AbortSignal) => decodeRegistryPage(await request<unknown>(registryPath(query), signal))
export const registryRow = async (id: string, signal: AbortSignal) => decodeRegistryRow(await request<unknown>(`vessel-registry/${encodeURIComponent(id)}`, signal))
export async function setVesselStatus(id: string, body: { status: VesselStatus; reason: string | null; expectedVersion: number }, csrf: string, key: string, signal: AbortSignal) {
  return decodeRegistryRow(await request<unknown>(`vessels/${encodeURIComponent(id)}/status`, signal, {
    method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': key }, body: JSON.stringify(body),
  }))
}

export type RegistryRoute = Readonly<{ view: 'list' } | { view: 'new' } | { view: 'record'; id: string; edit: boolean; retire: boolean }>
export function readRegistryRoute(pathname: string, search = ''): RegistryRoute | null {
  const route = readEntityRoute('/app/vessel-registry', pathname, search)
  return route?.view === 'record' ? { view: 'record', id: route.id, edit: route.edit, retire: route.action === 'retire' } : route
}

/** MD-02: sets the vessel's whole classification (null clears one); the server checks kind, retired records and version. */
export async function setVesselClassification(id: string, body: { fleetGroupId: string | null; vesselTypeId: string | null; expectedVersion: number }, csrf: string, key: string, signal: AbortSignal) {
  return decodeRegistryRow(await request<unknown>(`vessels/${encodeURIComponent(id)}/classification`, signal, {
    method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': key }, body: JSON.stringify(body),
  }))
}
