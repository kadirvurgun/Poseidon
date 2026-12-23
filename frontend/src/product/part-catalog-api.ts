import type { GridQuery } from '../components/patterns'
import { ApiError, request } from './api'

// MD-04 (docs/analysis/product-ux-gap-20261211.md §3): the tenant part catalog (/api/v1/part-catalog). Master data with the
// MD-02 life cycle: create, edit, deactivate (reason) / reactivate, and delete only while nothing uses the part (canDelete);
// a used part answers 409 resource_in_use and is deactivated instead. A catalog part is not stock or an approval.
// MD-03/MD-04: the equipment type is chosen from the tenant catalog (equipmentTypeId); equipmentType is the linked type's name or,
// unlinked, the free text recorded before the catalog (equipmentTypeLinkState ReviewRequired: a person must choose, nothing is guessed).
export type PartStatus = 'Active' | 'Inactive'
export type PartEquipmentTypeLinkState = 'Linked' | 'ReviewRequired' | 'None'
const linkStates: readonly string[] = ['Linked', 'ReviewRequired', 'None']
export type PartRow = Readonly<{
  id: string; code: string; name: string; maker: string | null; makerPartNumber: string | null; unit: string
  equipmentType: string | null; notes: string | null; status: PartStatus; statusChangedAt: string | null; statusReason: string | null
  revision: number; version: number; canManage: boolean; canDelete: boolean
  equipmentTypeId: string | null; equipmentTypeLinkState: PartEquipmentTypeLinkState
  // UXF-08: optional English wording of the name and the notes (null or absent = not recorded).
  nameEn?: string | null; notesEn?: string | null
}>
export type PartPage = Readonly<{ items: readonly PartRow[]; offset: number; limit: number; total: number }>

const isObject = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const optStr = (v: unknown) => v === null || v === undefined || typeof v === 'string'
const count = (v: unknown) => typeof v === 'number' && Number.isSafeInteger(v) && v >= 0
const text = (v: unknown) => (v as string | null | undefined) ?? null

export function decodePartRow(value: unknown): PartRow {
  if (!isObject(value)) throw new ApiError(502, 'invalid_contract')
  const v = value
  if (typeof v.id !== 'string' || typeof v.code !== 'string' || typeof v.name !== 'string' || typeof v.unit !== 'string' ||
      !optStr(v.maker) || !optStr(v.makerPartNumber) || !optStr(v.equipmentType) || !optStr(v.notes) || !optStr(v.nameEn) || !optStr(v.notesEn) ||
      (v.status !== 'Active' && v.status !== 'Inactive') || !optStr(v.statusChangedAt) || !optStr(v.statusReason) ||
      !count(v.revision) || (v.revision as number) < 1 || typeof v.version !== 'number' || !Number.isSafeInteger(v.version) || v.version < 1 ||
      typeof v.canManage !== 'boolean' || typeof v.canDelete !== 'boolean' || !optStr(v.equipmentTypeId) ||
      typeof v.equipmentTypeLinkState !== 'string' || !linkStates.includes(v.equipmentTypeLinkState) ||
      (v.equipmentTypeLinkState === 'Linked') !== !!v.equipmentTypeId) throw new ApiError(502, 'invalid_contract')
  return {
    equipmentTypeId: text(v.equipmentTypeId), equipmentTypeLinkState: v.equipmentTypeLinkState as PartEquipmentTypeLinkState,
    id: v.id, code: v.code, name: v.name, maker: text(v.maker), makerPartNumber: text(v.makerPartNumber), unit: v.unit,
    equipmentType: text(v.equipmentType), notes: text(v.notes), nameEn: text(v.nameEn), notesEn: text(v.notesEn), status: v.status, statusChangedAt: text(v.statusChangedAt),
    statusReason: text(v.statusReason), revision: v.revision as number, version: v.version, canManage: v.canManage, canDelete: v.canDelete,
  }
}
export function decodePartPage(value: unknown): PartPage {
  if (!isObject(value) || !Array.isArray(value.items) || !count(value.offset) || !count(value.total) || typeof value.limit !== 'number' || !Number.isSafeInteger(value.limit) || value.limit < 1)
    throw new ApiError(502, 'invalid_contract')
  return { items: value.items.map(decodePartRow), offset: value.offset as number, limit: value.limit, total: value.total as number }
}

export const partSortKeys: readonly string[] = ['code', 'name', 'maker', 'makerPartNumber', 'unit', 'status']
export function partCatalogPath(query: GridQuery): string {
  const params = new URLSearchParams()
  const q = query.q.trim()
  if (q) params.set('q', q.slice(0, 100))
  const status = query.filters.status
  params.set('status', status === 'Active' || status === 'Inactive' ? status : 'all')
  if (query.sort && partSortKeys.includes(query.sort)) { params.set('sort', query.sort); params.set('dir', query.dir) }
  params.set('offset', String((query.page - 1) * query.pageSize))
  params.set('limit', String(Math.min(100, query.pageSize)))
  return `part-catalog?${params.toString()}`
}

const json = (csrf: string, key: string) => ({ 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': key })
export const listParts = async (query: GridQuery, signal: AbortSignal) => decodePartPage(await request<unknown>(partCatalogPath(query), signal))
export const partRow = async (id: string, signal: AbortSignal) => decodePartRow(await request<unknown>(`part-catalog/${encodeURIComponent(id)}`, signal))

// equipmentTypeId is the chosen catalog type (null: none chosen; the server then keeps an unlinked text as review required).
export type PartDraft = Readonly<{ code: string; name: string; maker: string; makerPartNumber: string; unit: string; equipmentType: string; equipmentTypeId: string | null; notes: string; nameEn?: string; notesEn?: string }>
export function partBody(draft: PartDraft, expectedVersion: number | null) {
  const optional = (value: string) => value.trim() || null
  const body = { code: draft.code.trim(), name: draft.name.trim(), maker: optional(draft.maker), makerPartNumber: optional(draft.makerPartNumber),
    unit: draft.unit.trim(), equipmentType: optional(draft.equipmentType), equipmentTypeId: draft.equipmentTypeId, notes: optional(draft.notes),
    // UXF-08: the English wordings are sent only when written; an update without them clears them.
    ...(draft.nameEn?.trim() ? { nameEn: draft.nameEn.trim() } : {}), ...(draft.notesEn?.trim() ? { notesEn: draft.notesEn.trim() } : {}) }
  return expectedVersion === null ? body : { ...body, expectedVersion }
}
export async function savePart(id: string | null, body: object, csrf: string, key: string, signal: AbortSignal) {
  return decodePartRow(await request<unknown>(id ? `part-catalog/${encodeURIComponent(id)}` : 'part-catalog', signal, {
    method: id ? 'PUT' : 'POST', headers: json(csrf, key), body: JSON.stringify(body),
  }))
}
export async function setPartStatus(id: string, body: { status: PartStatus; reason: string | null; expectedVersion: number }, csrf: string, key: string, signal: AbortSignal) {
  return decodePartRow(await request<unknown>(`part-catalog/${encodeURIComponent(id)}/status`, signal, {
    method: 'POST', headers: json(csrf, key), body: JSON.stringify(body),
  }))
}
export async function deletePart(id: string, expectedVersion: number, csrf: string, key: string, signal: AbortSignal) {
  // 204 No Content: no body to decode (request() always reads JSON).
  const response = await fetch(`/api/v1/part-catalog/${encodeURIComponent(id)}`, {
    method: 'DELETE', credentials: 'same-origin', signal, headers: { Accept: 'application/json', ...json(csrf, key) }, body: JSON.stringify({ expectedVersion }),
  })
  if (!response.ok) {
    let body: { code?: string; errors?: Record<string, string[]>; correlationId?: string } = {}
    try { body = await response.json() } catch { /* Proxy errors need not be JSON. */ }
    throw new ApiError(response.status, body.code, body.errors, body.correlationId)
  }
}
