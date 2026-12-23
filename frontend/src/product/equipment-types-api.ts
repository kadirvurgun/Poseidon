import type { GridQuery } from '../components/patterns'
import { ApiError, request } from './api'

// MD-03 (docs/analysis/product-ux-gap-20261211.md §3): the tenant equipment type catalog (/api/v1/equipment-types). Master data with
// the MD-02/MD-04 life cycle: create, edit (the code is fixed once created), deactivate (reason) / reactivate, and delete only while no
// equipment record uses the type (canDelete); a used type answers 409 resource_in_use and is deactivated instead. Category and
// description are optional: null means "not recorded". A type is the company's vocabulary, not a class-approved equipment list.
export type EquipmentTypeStatus = 'Active' | 'Inactive'
export type EquipmentTypeRow = Readonly<{
  id: string; code: string; name: string; category: string | null; description: string | null
  // UXF-02: optional English wording of the name (null = not recorded).
  nameEn: string | null
  // UXF-08: optional English wording of the description (null or absent = not recorded).
  descriptionEn?: string | null
  status: EquipmentTypeStatus; statusChangedAt: string | null; statusReason: string | null
  revision: number; version: number; canManage: boolean; canDelete: boolean
}>
export type EquipmentTypePage = Readonly<{ items: readonly EquipmentTypeRow[]; offset: number; limit: number; total: number }>

const isObject = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const optStr = (v: unknown) => v === null || v === undefined || typeof v === 'string'
const count = (v: unknown) => typeof v === 'number' && Number.isSafeInteger(v) && v >= 0
const text = (v: unknown) => (v as string | null | undefined) ?? null

export function decodeEquipmentTypeRow(value: unknown): EquipmentTypeRow {
  if (!isObject(value)) throw new ApiError(502, 'invalid_contract')
  const v = value
  if (typeof v.id !== 'string' || typeof v.code !== 'string' || typeof v.name !== 'string' || !optStr(v.category) || !optStr(v.description) || !optStr(v.nameEn) || !optStr(v.descriptionEn) ||
      (v.status !== 'Active' && v.status !== 'Inactive') || !optStr(v.statusChangedAt) || !optStr(v.statusReason) ||
      !count(v.revision) || (v.revision as number) < 1 || typeof v.version !== 'number' || !Number.isSafeInteger(v.version) || v.version < 1 ||
      typeof v.canManage !== 'boolean' || typeof v.canDelete !== 'boolean') throw new ApiError(502, 'invalid_contract')
  return {
    id: v.id, code: v.code, name: v.name, category: text(v.category), description: text(v.description), nameEn: text(v.nameEn), descriptionEn: text(v.descriptionEn),
    status: v.status, statusChangedAt: text(v.statusChangedAt), statusReason: text(v.statusReason), revision: v.revision as number, version: v.version,
    canManage: v.canManage, canDelete: v.canDelete,
  }
}
export function decodeEquipmentTypePage(value: unknown): EquipmentTypePage {
  if (!isObject(value) || !Array.isArray(value.items) || !count(value.offset) || !count(value.total) || typeof value.limit !== 'number' || !Number.isSafeInteger(value.limit) || value.limit < 1)
    throw new ApiError(502, 'invalid_contract')
  return { items: value.items.map(decodeEquipmentTypeRow), offset: value.offset as number, limit: value.limit, total: value.total as number }
}

// The server refuses any other query key (400 invalid_query): only these are ever sent.
export const equipmentTypeSortKeys: readonly string[] = ['code', 'name', 'category', 'status']
export function equipmentTypesPath(query: GridQuery): string {
  const params = new URLSearchParams()
  const q = query.q.trim()
  if (q) params.set('q', q.slice(0, 100))
  const status = query.filters.status
  params.set('status', status === 'Active' || status === 'Inactive' ? status : 'all')
  if (query.sort && equipmentTypeSortKeys.includes(query.sort)) { params.set('sort', query.sort); params.set('dir', query.dir) }
  params.set('offset', String((query.page - 1) * query.pageSize))
  params.set('limit', String(Math.min(100, query.pageSize)))
  return `equipment-types?${params.toString()}`
}

const json = (csrf: string, key: string) => ({ 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': key })
export const listEquipmentTypes = async (query: GridQuery, signal: AbortSignal) => decodeEquipmentTypePage(await request<unknown>(equipmentTypesPath(query), signal))
export const equipmentTypeRow = async (id: string, signal: AbortSignal) => decodeEquipmentTypeRow(await request<unknown>(`equipment-types/${encodeURIComponent(id)}`, signal))

export type EquipmentTypeDraft = Readonly<{ code: string; name: string; category: string; description: string; nameEn?: string; descriptionEn?: string }>
// Create sends the code; an update never does (the code is fixed and the server refuses a code member). Blank optional texts are null.
export function equipmentTypeBody(draft: EquipmentTypeDraft, expectedVersion: number | null) {
  // UXF-02: the English name is sent only when written; an update without it clears it.
  const texts = { name: draft.name.trim(), ...(draft.nameEn?.trim() ? { nameEn: draft.nameEn.trim() } : {}), category: draft.category.trim() || null, description: draft.description.trim() || null,
    ...(draft.descriptionEn?.trim() ? { descriptionEn: draft.descriptionEn.trim() } : {}) }
  return expectedVersion === null ? { code: draft.code.trim(), ...texts } : { ...texts, expectedVersion }
}
export async function saveEquipmentType(id: string | null, body: object, csrf: string, key: string, signal: AbortSignal) {
  return decodeEquipmentTypeRow(await request<unknown>(id ? `equipment-types/${encodeURIComponent(id)}` : 'equipment-types', signal, {
    method: id ? 'PUT' : 'POST', headers: json(csrf, key), body: JSON.stringify(body),
  }))
}
export async function setEquipmentTypeStatus(id: string, body: { status: EquipmentTypeStatus; reason: string | null; expectedVersion: number }, csrf: string, key: string, signal: AbortSignal) {
  return decodeEquipmentTypeRow(await request<unknown>(`equipment-types/${encodeURIComponent(id)}/status`, signal, {
    method: 'POST', headers: json(csrf, key), body: JSON.stringify(body),
  }))
}
export async function deleteEquipmentType(id: string, expectedVersion: number, csrf: string, key: string, signal: AbortSignal) {
  // 204 No Content: no body to decode (request() always reads JSON).
  const response = await fetch(`/api/v1/equipment-types/${encodeURIComponent(id)}`, {
    method: 'DELETE', credentials: 'same-origin', signal, headers: { Accept: 'application/json', ...json(csrf, key) }, body: JSON.stringify({ expectedVersion }),
  })
  if (!response.ok) {
    let body: { code?: string; errors?: Record<string, string[]>; correlationId?: string } = {}
    try { body = await response.json() } catch { /* Proxy errors need not be JSON. */ }
    throw new ApiError(response.status, body.code, body.errors, body.correlationId)
  }
}

// How an equipment record names its type: Linked to a catalog type; ReviewRequired when it carries free text only (a person must
// choose the catalog type, nothing is guessed); None when nothing is recorded (unknown, never "not applicable").
export type EquipmentTypeLinkState = 'Linked' | 'ReviewRequired' | 'None'
export const equipmentTypeLinkState = (equipmentTypeId: string | null | undefined, text: string | null | undefined): EquipmentTypeLinkState =>
  equipmentTypeId ? 'Linked' : text && text.trim() ? 'ReviewRequired' : 'None'

/**
 * Options of an equipment type select: every type of the tenant (every status, so a record's deactivated type can still be named),
 * read page by page in code order. No silent cut: more than the page limit is an error.
 */
export const equipmentTypeOptionPageLimit = 20
export async function loadAllEquipmentTypes(signal: AbortSignal): Promise<readonly EquipmentTypeRow[]> {
  const rows: EquipmentTypeRow[] = []
  for (let page = 1; page <= equipmentTypeOptionPageLimit; page++) {
    const result = await listEquipmentTypes({ q: '', filters: { status: 'all' }, sort: 'code', dir: 'asc', page, pageSize: 100 }, signal)
    rows.push(...result.items)
    if (result.items.length === 0 || rows.length >= result.total) return rows
  }
  throw new ApiError(502, 'option_limit_exceeded')
}
