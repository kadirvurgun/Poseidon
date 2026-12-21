import type { GridQuery } from '../components/patterns'
import { ApiError, request } from './api'

// MD-02 (docs/analysis/product-ux-gap-20261211.md §3): the tenant's fleet groups (/api/v1/fleet-groups) and vessel type
// catalog (/api/v1/vessel-types). Both are master data with the same life cycle: create, edit, retire / reactivate, and
// delete only while nothing uses the record (canDelete); a used record answers 409 resource_in_use and is retired instead.
// The vessel type catalog is the tenant's own classification for lists and filters; the regulatory profile's ship type
// stays the regulatory source and is never written from here.
export type ClassificationResource = 'fleet-groups' | 'vessel-types'
export type ClassificationStatus = 'Active' | 'Retired'
export type ClassificationRow = Readonly<{
  id: string; code: string; name: string; description: string | null; kind: 'Ship' | 'Tug' | null
  // UXF-02: optional English wording of the name (null = not recorded).
  nameEn: string | null
  // UXF-08: fleet groups only - optional English wording of the description (null or absent = not recorded).
  descriptionEn?: string | null
  status: ClassificationStatus; statusChangedAt: string | null; statusReason: string | null
  version: number; vesselCount: number; canManage: boolean; canDelete: boolean
}>
export type ClassificationPage = Readonly<{ items: readonly ClassificationRow[]; offset: number; limit: number; total: number }>

const isObject = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const optStr = (v: unknown) => v === null || v === undefined || typeof v === 'string'
const count = (v: unknown) => typeof v === 'number' && Number.isSafeInteger(v) && v >= 0

export function decodeClassificationRow(resource: ClassificationResource, value: unknown): ClassificationRow {
  if (!isObject(value)) throw new ApiError(502, 'invalid_contract')
  const v = value
  const kindOk = resource === 'vessel-types' ? v.kind === 'Ship' || v.kind === 'Tug' : v.kind === undefined || v.kind === null
  if (typeof v.id !== 'string' || typeof v.code !== 'string' || typeof v.name !== 'string' || !optStr(v.description) || !optStr(v.nameEn) || !optStr(v.descriptionEn) || !kindOk ||
      (v.status !== 'Active' && v.status !== 'Retired') || !optStr(v.statusChangedAt) || !optStr(v.statusReason) ||
      typeof v.version !== 'number' || !Number.isSafeInteger(v.version) || v.version < 1 || !count(v.vesselCount) ||
      typeof v.canManage !== 'boolean' || typeof v.canDelete !== 'boolean') throw new ApiError(502, 'invalid_contract')
  return {
    id: v.id, code: v.code, name: v.name, description: (v.description as string | null | undefined) ?? null, nameEn: (v.nameEn as string | null | undefined) ?? null, descriptionEn: (v.descriptionEn as string | null | undefined) ?? null,
    kind: (v.kind as 'Ship' | 'Tug' | null | undefined) ?? null, status: v.status,
    statusChangedAt: (v.statusChangedAt as string | null | undefined) ?? null, statusReason: (v.statusReason as string | null | undefined) ?? null,
    version: v.version, vesselCount: v.vesselCount as number, canManage: v.canManage, canDelete: v.canDelete,
  }
}
export function decodeClassificationPage(resource: ClassificationResource, value: unknown): ClassificationPage {
  if (!isObject(value) || !Array.isArray(value.items) || !count(value.offset) || !count(value.total) || typeof value.limit !== 'number' || !Number.isSafeInteger(value.limit) || value.limit < 1)
    throw new ApiError(502, 'invalid_contract')
  return { items: value.items.map(item => decodeClassificationRow(resource, item)), offset: value.offset as number, limit: value.limit, total: value.total as number }
}

export const classificationSortKeys: Record<ClassificationResource, readonly string[]> = {
  'fleet-groups': ['code', 'name', 'status', 'vessels'],
  'vessel-types': ['code', 'name', 'kind', 'status', 'vessels'],
}
export function classificationPath(resource: ClassificationResource, query: GridQuery): string {
  const params = new URLSearchParams()
  const q = query.q.trim()
  if (q) params.set('q', q.slice(0, 100))
  const status = query.filters.status, kind = query.filters.kind
  params.set('status', status === 'Active' || status === 'Retired' ? status : 'all')
  if (resource === 'vessel-types' && (kind === 'Ship' || kind === 'Tug')) params.set('kind', kind)
  if (query.sort && classificationSortKeys[resource].includes(query.sort)) { params.set('sort', query.sort); params.set('dir', query.dir) }
  params.set('offset', String((query.page - 1) * query.pageSize))
  params.set('limit', String(Math.min(100, query.pageSize)))
  return `${resource}?${params.toString()}`
}

const json = (csrf: string, key: string) => ({ 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': key })
export const listClassification = async (resource: ClassificationResource, query: GridQuery, signal: AbortSignal) =>
  decodeClassificationPage(resource, await request<unknown>(classificationPath(resource, query), signal))
export const classificationRow = async (resource: ClassificationResource, id: string, signal: AbortSignal) =>
  decodeClassificationRow(resource, await request<unknown>(`${resource}/${encodeURIComponent(id)}`, signal))

export type ClassificationDraft = Readonly<{ code: string; name: string; description: string; kind: 'Ship' | 'Tug' | ''; nameEn?: string; descriptionEn?: string }>
/** Create sends kind for a vessel type only; update never sends kind (it is fixed at creation). */
export function classificationBody(resource: ClassificationResource, draft: ClassificationDraft, expectedVersion: number | null) {
  // UXF-02: the English name is sent only when written; an update without it clears it.
  const base = { code: draft.code.trim(), name: draft.name.trim(), ...(draft.nameEn?.trim() ? { nameEn: draft.nameEn.trim() } : {}) }
  if (resource === 'fleet-groups') return { ...base, description: draft.description.trim() || null, ...(draft.descriptionEn?.trim() ? { descriptionEn: draft.descriptionEn.trim() } : {}), ...(expectedVersion === null ? {} : { expectedVersion }) }
  return expectedVersion === null ? { ...base, kind: draft.kind } : { ...base, expectedVersion }
}
export async function saveClassification(resource: ClassificationResource, id: string | null, body: object, csrf: string, key: string, signal: AbortSignal) {
  return decodeClassificationRow(resource, await request<unknown>(id ? `${resource}/${encodeURIComponent(id)}` : resource, signal, {
    method: id ? 'PUT' : 'POST', headers: json(csrf, key), body: JSON.stringify(body),
  }))
}
export async function setClassificationStatus(resource: ClassificationResource, id: string, body: { status: ClassificationStatus; reason: string | null; expectedVersion: number }, csrf: string, key: string, signal: AbortSignal) {
  return decodeClassificationRow(resource, await request<unknown>(`${resource}/${encodeURIComponent(id)}/status`, signal, {
    method: 'POST', headers: json(csrf, key), body: JSON.stringify(body),
  }))
}
export async function deleteClassification(resource: ClassificationResource, id: string, expectedVersion: number, csrf: string, key: string, signal: AbortSignal) {
  // 204 No Content: no body to decode (request() always reads JSON).
  const response = await fetch(`/api/v1/${resource}/${encodeURIComponent(id)}`, {
    method: 'DELETE', credentials: 'same-origin', signal, headers: { Accept: 'application/json', ...json(csrf, key) }, body: JSON.stringify({ expectedVersion }),
  })
  if (!response.ok) {
    let body: { code?: string; errors?: Record<string, string[]>; correlationId?: string } = {}
    try { body = await response.json() } catch { /* Proxy errors need not be JSON. */ }
    throw new ApiError(response.status, body.code, body.errors, body.correlationId)
  }
}
