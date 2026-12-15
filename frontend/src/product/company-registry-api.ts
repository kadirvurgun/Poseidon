import type { GridQuery } from '../components/patterns'
import { ApiError, request } from './api'

// MD-03 (docs/analysis/product-ux-gap-20261211.md §3): "Tanımlamalar › Şirketler". The list and record come from the company
// registry read model (/api/v1/company-registry); create and rename stay on /api/v1/companies (CompanyCreate / CompanyUpdate).
// A company is the 52.01 legal entity: its status (Draft → Active → Inactive → Active) changes only through the HR legal entity
// command (/api/v1/hr/legal-entities/{id}/status, hr.legal_entity.write) with a reason, and activation needs the legal fields
// (legal name, country, time zone, locale, effective date) that are entered on the legal entity card.
export type CompanyStatus = 'Draft' | 'Active' | 'Inactive'
export const companyStatuses: readonly CompanyStatus[] = ['Draft', 'Active', 'Inactive']
export type CompanyRow = Readonly<{
  id: string; code: string; name: string; legalName: string | null; countryCode: string | null; status: CompanyStatus
  effectiveFrom: string | null; effectiveTo: string | null; vesselCount: number; version: number; canEdit: boolean; canChangeStatus: boolean
}>
export type CompanyPage = Readonly<{ items: readonly CompanyRow[]; offset: number; limit: number; total: number }>

const isObject = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const optStr = (v: unknown) => v === null || v === undefined || typeof v === 'string'
const count = (v: unknown) => typeof v === 'number' && Number.isSafeInteger(v) && v >= 0
const status = (v: unknown): v is CompanyStatus => typeof v === 'string' && (companyStatuses as readonly string[]).includes(v)

export function decodeCompanyRow(value: unknown): CompanyRow {
  if (!isObject(value)) throw new ApiError(502, 'invalid_contract')
  const v = value
  if (typeof v.id !== 'string' || typeof v.code !== 'string' || typeof v.name !== 'string' || !optStr(v.legalName) || !optStr(v.countryCode) || !status(v.status) ||
      !optStr(v.effectiveFrom) || !optStr(v.effectiveTo) || !count(v.vesselCount) || typeof v.version !== 'number' || !Number.isSafeInteger(v.version) || v.version < 1 ||
      typeof v.canEdit !== 'boolean' || typeof v.canChangeStatus !== 'boolean') throw new ApiError(502, 'invalid_contract')
  const opt = (x: unknown) => (x as string | null | undefined) ?? null
  return { id: v.id, code: v.code, name: v.name, legalName: opt(v.legalName), countryCode: opt(v.countryCode), status: v.status, effectiveFrom: opt(v.effectiveFrom),
    effectiveTo: opt(v.effectiveTo), vesselCount: v.vesselCount as number, version: v.version, canEdit: v.canEdit, canChangeStatus: v.canChangeStatus }
}
export function decodeCompanyPage(value: unknown): CompanyPage {
  if (!isObject(value) || !Array.isArray(value.items) || !count(value.offset) || !count(value.total) || typeof value.limit !== 'number' || !Number.isSafeInteger(value.limit) || value.limit < 1)
    throw new ApiError(502, 'invalid_contract')
  return { items: value.items.map(decodeCompanyRow), offset: value.offset as number, limit: value.limit, total: value.total as number }
}

export const companySortKeys = ['code', 'name', 'status', 'vessels'] as const
export function companyPath(query: GridQuery): string {
  const params = new URLSearchParams()
  const q = query.q.trim()
  if (q) params.set('q', q.slice(0, 100))
  const s = query.filters.status
  params.set('status', status(s) ? s : 'all')
  if (query.sort && (companySortKeys as readonly string[]).includes(query.sort)) { params.set('sort', query.sort); params.set('dir', query.dir) }
  params.set('offset', String((query.page - 1) * query.pageSize))
  params.set('limit', String(Math.min(100, query.pageSize)))
  return 'company-registry?' + params.toString()
}
export const listCompanies = async (query: GridQuery, signal: AbortSignal) => decodeCompanyPage(await request<unknown>(companyPath(query), signal))
export const companyRow = async (id: string, signal: AbortSignal) => decodeCompanyRow(await request<unknown>(`company-registry/${encodeURIComponent(id)}`, signal))

const headers = (csrf: string, key: string) => ({ 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': key })
export type CompanyDraft = { code: string; name: string }
export const companyBody = (draft: CompanyDraft, expectedVersion: number | null) =>
  expectedVersion === null ? { code: draft.code.trim(), name: draft.name.trim() } : { code: draft.code.trim(), name: draft.name.trim(), expectedVersion }
/** Create or rename; the answer is the plain company record, so the page reads the registry row again for the status. */
export async function saveCompany(id: string | null, body: ReturnType<typeof companyBody>, csrf: string, key: string, signal: AbortSignal): Promise<{ id: string }> {
  const result = await request<unknown>(`companies${id ? `/${encodeURIComponent(id)}` : ''}`, signal, { method: id ? 'PUT' : 'POST', headers: headers(csrf, key), body: JSON.stringify(body) })
  if (!isObject(result) || typeof result.id !== 'string') throw new ApiError(502, 'invalid_contract')
  return { id: result.id }
}
/** Activate, deactivate or reactivate the legal entity; the reason is required and kept in the field revision history. */
export async function setCompanyStatus(id: string, body: { expectedVersion: number; targetState: CompanyStatus; reason: string }, csrf: string, key: string, signal: AbortSignal) {
  await request<unknown>(`hr/legal-entities/${encodeURIComponent(id)}/status`, signal, { method: 'POST', headers: headers(csrf, key), body: JSON.stringify(body) })
}
/** The transitions HrLegalEntityPolicy.CanTransition allows. */
export const nextStatuses = (from: CompanyStatus): readonly CompanyStatus[] => from === 'Draft' ? ['Active'] : from === 'Active' ? ['Inactive'] : ['Active']
export const legalEntityHref = (id: string) => `/app/people-workspace/organization/${id}`
