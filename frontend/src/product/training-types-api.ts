import type { GridQuery } from '../components/patterns'
import { ApiError, request } from './api'

// MD-03 (docs/analysis/product-ux-gap-20261211.md §3): the tenant training type catalog (/api/v1/training-types). Master data with
// the MD-02/MD-04 life cycle: create, edit, deactivate (reason) / reactivate, and delete only while nothing uses the type (canDelete);
// a used type answers 409 resource_in_use (delete) or code_in_use (code change) and is deactivated instead. The category is the
// company's own grouping, never an approved STCW catalog. Validity is optional: null means "not recorded" and is never defaulted.
export type TrainingTypeStatus = 'Active' | 'Inactive'
export const trainingCategories = ['Stcw', 'Company', 'Familiarization', 'Other'] as const
export type TrainingCategory = typeof trainingCategories[number]
export type TrainingTypeRow = Readonly<{
  id: string; code: string; name: string; category: TrainingCategory; validityMonths: number | null; notes: string | null
  // UXF-02: optional English wording of the name (null = not recorded).
  nameEn: string | null
  // UXF-08: optional English wording of the notes (null or absent = not recorded).
  notesEn?: string | null
  status: TrainingTypeStatus; statusChangedAt: string | null; statusReason: string | null
  revision: number; version: number; canManage: boolean; canDelete: boolean
}>
export type TrainingTypePage = Readonly<{ items: readonly TrainingTypeRow[]; offset: number; limit: number; total: number }>

const isObject = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const optStr = (v: unknown) => v === null || v === undefined || typeof v === 'string'
const count = (v: unknown) => typeof v === 'number' && Number.isSafeInteger(v) && v >= 0
const text = (v: unknown) => (v as string | null | undefined) ?? null
export const isTrainingCategory = (v: unknown): v is TrainingCategory => typeof v === 'string' && (trainingCategories as readonly string[]).includes(v)
const validity = (v: unknown) => v === null || v === undefined || (typeof v === 'number' && Number.isSafeInteger(v) && v >= 1 && v <= 240)

export function decodeTrainingTypeRow(value: unknown): TrainingTypeRow {
  if (!isObject(value)) throw new ApiError(502, 'invalid_contract')
  const v = value
  if (typeof v.id !== 'string' || typeof v.code !== 'string' || typeof v.name !== 'string' || !isTrainingCategory(v.category) ||
      !validity(v.validityMonths) || !optStr(v.notes) || !optStr(v.nameEn) || !optStr(v.notesEn) ||
      (v.status !== 'Active' && v.status !== 'Inactive') || !optStr(v.statusChangedAt) || !optStr(v.statusReason) ||
      !count(v.revision) || (v.revision as number) < 1 || typeof v.version !== 'number' || !Number.isSafeInteger(v.version) || v.version < 1 ||
      typeof v.canManage !== 'boolean' || typeof v.canDelete !== 'boolean') throw new ApiError(502, 'invalid_contract')
  return {
    id: v.id, code: v.code, name: v.name, category: v.category, validityMonths: (v.validityMonths as number | null | undefined) ?? null, notes: text(v.notes), nameEn: text(v.nameEn), notesEn: text(v.notesEn),
    status: v.status, statusChangedAt: text(v.statusChangedAt), statusReason: text(v.statusReason), revision: v.revision as number, version: v.version,
    canManage: v.canManage, canDelete: v.canDelete,
  }
}
export function decodeTrainingTypePage(value: unknown): TrainingTypePage {
  if (!isObject(value) || !Array.isArray(value.items) || !count(value.offset) || !count(value.total) || typeof value.limit !== 'number' || !Number.isSafeInteger(value.limit) || value.limit < 1)
    throw new ApiError(502, 'invalid_contract')
  return { items: value.items.map(decodeTrainingTypeRow), offset: value.offset as number, limit: value.limit, total: value.total as number }
}

export const trainingTypeSortKeys: readonly string[] = ['code', 'name', 'category', 'validityMonths', 'status']
export function trainingTypesPath(query: GridQuery): string {
  const params = new URLSearchParams()
  const q = query.q.trim()
  if (q) params.set('q', q.slice(0, 100))
  const category = query.filters.category
  if (isTrainingCategory(category)) params.set('category', category)
  const status = query.filters.status
  params.set('status', status === 'Active' || status === 'Inactive' ? status : 'all')
  if (query.sort && trainingTypeSortKeys.includes(query.sort)) { params.set('sort', query.sort); params.set('dir', query.dir) }
  params.set('offset', String((query.page - 1) * query.pageSize))
  params.set('limit', String(Math.min(100, query.pageSize)))
  return `training-types?${params.toString()}`
}

const json = (csrf: string, key: string) => ({ 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': key })
export const listTrainingTypes = async (query: GridQuery, signal: AbortSignal) => decodeTrainingTypePage(await request<unknown>(trainingTypesPath(query), signal))
export const trainingTypeRow = async (id: string, signal: AbortSignal) => decodeTrainingTypeRow(await request<unknown>(`training-types/${encodeURIComponent(id)}`, signal))

export type TrainingTypeDraft = Readonly<{ code: string; name: string; category: string; validityMonths: string; notes: string; nameEn?: string; notesEn?: string }>
// An empty validity is sent as null ("not recorded"); it is never replaced by a default.
export function trainingTypeBody(draft: TrainingTypeDraft, expectedVersion: number | null) {
  const months = draft.validityMonths.trim()
  const body = { code: draft.code.trim(), name: draft.name.trim(), category: draft.category,
    validityMonths: months === '' ? null : Number(months), notes: draft.notes.trim() || null,
    // UXF-02: the English name is sent only when written; an update without it clears it.
    ...(draft.nameEn?.trim() ? { nameEn: draft.nameEn.trim() } : {}), ...(draft.notesEn?.trim() ? { notesEn: draft.notesEn.trim() } : {}) }
  return expectedVersion === null ? body : { ...body, expectedVersion }
}
export async function saveTrainingType(id: string | null, body: object, csrf: string, key: string, signal: AbortSignal) {
  return decodeTrainingTypeRow(await request<unknown>(id ? `training-types/${encodeURIComponent(id)}` : 'training-types', signal, {
    method: id ? 'PUT' : 'POST', headers: json(csrf, key), body: JSON.stringify(body),
  }))
}
export async function setTrainingTypeStatus(id: string, body: { status: TrainingTypeStatus; reason: string | null; expectedVersion: number }, csrf: string, key: string, signal: AbortSignal) {
  return decodeTrainingTypeRow(await request<unknown>(`training-types/${encodeURIComponent(id)}/status`, signal, {
    method: 'POST', headers: json(csrf, key), body: JSON.stringify(body),
  }))
}
export async function deleteTrainingType(id: string, expectedVersion: number, csrf: string, key: string, signal: AbortSignal) {
  // 204 No Content: no body to decode (request() always reads JSON).
  const response = await fetch(`/api/v1/training-types/${encodeURIComponent(id)}`, {
    method: 'DELETE', credentials: 'same-origin', signal, headers: { Accept: 'application/json', ...json(csrf, key) }, body: JSON.stringify({ expectedVersion }),
  })
  if (!response.ok) {
    let body: { code?: string; errors?: Record<string, string[]>; correlationId?: string } = {}
    try { body = await response.json() } catch { /* Proxy errors need not be JSON. */ }
    throw new ApiError(response.status, body.code, body.errors, body.correlationId)
  }
}

// MD-03 remainder: the catalog type a matrix requirement or an HR training plan item references (or null), and its link state:
// Linked; ReviewRequired when the record names a training by free text only (a person must choose the type); None when no type applies.
export type TrainingTypeRef = Readonly<{ id: string; code: string; name: string; status: TrainingTypeStatus }>
export const trainingTypeLinkStates = ['Linked', 'ReviewRequired', 'None'] as const
export type TrainingTypeLinkState = typeof trainingTypeLinkStates[number]
export const isTrainingTypeRef = (v: unknown): v is TrainingTypeRef => isObject(v) && Object.keys(v).length === 4 && typeof v.id === 'string' &&
  typeof v.code === 'string' && typeof v.name === 'string' && (v.status === 'Active' || v.status === 'Inactive')
export const isTrainingTypeLinkState = (v: unknown): v is TrainingTypeLinkState => typeof v === 'string' && (trainingTypeLinkStates as readonly string[]).includes(v)

/**
 * Options of a training type select: every type of the tenant (every status, so a record's deactivated type can still be named),
 * read page by page in code order like the MD-02 classification options. No silent cut: more than the page limit is an error.
 */
export const trainingTypeOptionPageLimit = 20
export async function loadAllTrainingTypes(signal: AbortSignal): Promise<readonly TrainingTypeRow[]> {
  const rows: TrainingTypeRow[] = []
  for (let page = 1; page <= trainingTypeOptionPageLimit; page++) {
    const result = await listTrainingTypes({ q: '', filters: { status: 'all' }, sort: 'code', dir: 'asc', page, pageSize: 100 }, signal)
    rows.push(...result.items)
    if (result.items.length === 0 || rows.length >= result.total) return rows
  }
  throw new ApiError(502, 'option_limit_exceeded')
}
