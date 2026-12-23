import type { GridQuery } from '../components/patterns'
import { ApiError, request } from './api'
import { readEntityRoute } from './entity-route'

// MD-01 (docs/analysis/product-ux-gap-20261211.md §3): the fleet-wide vessel and tug definitions list
// (GET /api/v1/vessel-registry), one row (GET /api/v1/vessel-registry/{id}) and retire / reactivate
// (POST /api/v1/vessels/{id}/status). Particulars (IMO, flag, type, class, GT) are read from the vessel's regulatory
// profile; when that profile is not readable for the caller the server withholds them (particularsWithheld).
// The registry particulars (IMO number, MMSI, call sign, tonnages, build year, port of registry, tug bollard pull) are recorded on
// the definition itself (POST /api/v1/vessels/{id}/registry-particulars): declared values, null = not recorded, never 0.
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
  registryParticulars: RegistryParticulars
  /** NP-02 QA4: another vessel type written by one person; the earlier type still counts for the readiness checks until a second person confirms. */
  typeWaiting: boolean
}>
export type RegistryParticulars = Readonly<{
  imoNumber: string | null; mmsi: string | null; callSign: string | null
  grossTonnage: number | null; netTonnage: number | null; deadweight: number | null
  buildYear: number | null; portOfRegistry: string | null; bollardPullTonnes: number | null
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
const optNum = (v: unknown) => v === null || v === undefined || (typeof v === 'number' && Number.isFinite(v))
function decodeParticulars(v: unknown): RegistryParticulars {
  if (!isObject(v) || !optStr(v.imoNumber) || !optStr(v.mmsi) || !optStr(v.callSign) || !optNum(v.grossTonnage) || !optNum(v.netTonnage) ||
      !optNum(v.deadweight) || !(v.buildYear === null || v.buildYear === undefined || (typeof v.buildYear === 'number' && Number.isInteger(v.buildYear))) ||
      !optStr(v.portOfRegistry) || !optNum(v.bollardPullTonnes)) throw new ApiError(502, 'invalid_contract')
  const s = (x: unknown) => (x as string | null | undefined) ?? null, n = (x: unknown) => (x as number | null | undefined) ?? null
  return { imoNumber: s(v.imoNumber), mmsi: s(v.mmsi), callSign: s(v.callSign), grossTonnage: n(v.grossTonnage), netTonnage: n(v.netTonnage),
    deadweight: n(v.deadweight), buildYear: n(v.buildYear), portOfRegistry: s(v.portOfRegistry), bollardPullTonnes: n(v.bollardPullTonnes) }
}

export function decodeRegistryRow(value: unknown): RegistryRow {
  if (!isObject(value)) throw new ApiError(502, 'invalid_contract')
  const v = value
  if (!str(v.id) || !str(v.code) || !str(v.name) || (v.kind !== 'Ship' && v.kind !== 'Tug') || !str(v.companyId) || !optStr(v.companyCode) || !optStr(v.companyName) ||
      (v.status !== 'Active' && v.status !== 'Retired') || !optStr(v.statusChangedAt) || !optStr(v.statusReason) ||
      typeof v.version !== 'number' || !Number.isInteger(v.version) || v.version < 1 || typeof v.canEdit !== 'boolean' || typeof v.canManage !== 'boolean' ||
      !optStr(v.imo) || !optStr(v.flag) || !optStr(v.shipType) || !optStr(v.classSociety) ||
      !(v.grossTonnage === null || v.grossTonnage === undefined || (typeof v.grossTonnage === 'number' && Number.isFinite(v.grossTonnage))) ||
      typeof v.particularsWithheld !== 'boolean' || !(v.typeWaiting === undefined || typeof v.typeWaiting === 'boolean')) throw new ApiError(502, 'invalid_contract')
  return {
    id: v.id as string, code: v.code as string, name: v.name as string, kind: v.kind,
    companyId: v.companyId as string, companyCode: (v.companyCode as string | null) ?? '', companyName: (v.companyName as string | null) ?? '',
    status: v.status, statusChangedAt: (v.statusChangedAt as string | null) ?? null, statusReason: (v.statusReason as string | null) ?? null,
    version: v.version, canEdit: v.canEdit, canManage: v.canManage,
    imo: (v.imo as string | null) ?? null, flag: (v.flag as string | null) ?? null, shipType: (v.shipType as string | null) ?? null,
    classSociety: (v.classSociety as string | null) ?? null, grossTonnage: (v.grossTonnage as number | null) ?? null,
    particularsWithheld: v.particularsWithheld,
    fleetGroup: decodeRef(v.fleetGroup), vesselType: decodeRef(v.vesselType),
    registryParticulars: decodeParticulars(v.registryParticulars),
    typeWaiting: v.typeWaiting === true,
  }
}
export function decodeRegistryPage(value: unknown): RegistryPage {
  if (!isObject(value) || !Array.isArray(value.items) || !count(value.offset) || !count(value.total) || typeof value.limit !== 'number' || !Number.isSafeInteger(value.limit) || value.limit < 1)
    throw new ApiError(502, 'invalid_contract')
  return { items: value.items.map(decodeRegistryRow), offset: value.offset as number, limit: value.limit, total: value.total as number }
}

/** Grid column keys are the server sort keys; kind and status are the server filters. */
export const registrySortKeys = ['code', 'name', 'kind', 'company', 'status', 'imo', 'flag', 'shipType', 'gt', 'fleetGroup', 'vesselType', 'imoNumber', 'mmsi', 'callSign'] as const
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

/** Only a vessel that no record names is deleted; the server answers 409 resource_in_use for any other (retire it instead). */
export const deleteVessel = (id: string, expectedVersion: number, csrf: string, key: string, signal: AbortSignal) =>
  request<unknown>(`vessels/${encodeURIComponent(id)}`, signal, {
    method: 'DELETE', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': key }, body: JSON.stringify({ expectedVersion }),
  })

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

/** MD-01 registry particulars command body: the whole record (null clears a value). */
export type RegistryParticularsBody = RegistryParticulars & Readonly<{ expectedVersion: number }>
export async function setRegistryParticulars(id: string, body: RegistryParticularsBody, csrf: string, key: string, signal: AbortSignal) {
  return decodeRegistryRow(await request<unknown>(`vessels/${encodeURIComponent(id)}/registry-particulars`, signal, {
    method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': key }, body: JSON.stringify(body),
  }))
}

// Client-side mirrors of VesselRegistryParticularsPolicy (the server decides; these only say what is wrong before sending).
/** Trims and drops an optional printed "IMO" prefix. */
export const normalizeImo = (value: string) => value.trim().replace(/^imo\s*/i, '')
/** IMO number: 7 digits; the weighted sum of the first six (weights 7..2) mod 10 equals the seventh. */
export function isImoNumber(value: string): boolean {
  if (!/^[0-9]{7}$/.test(value)) return false
  let sum = 0
  for (let i = 0; i < 6; i++) sum += Number(value[i]) * (7 - i)
  return sum % 10 === Number(value[6])
}
export const isMmsi = (value: string) => /^[0-9]{9}$/.test(value)
// ASCII letters only are upper-cased (as .NET ToUpperInvariant leaves e.g. 'ß' alone and the server then refuses it); JS would turn 'ß' into 'SS'.
export const normalizeCallSign = (value: string) => value.trim().replace(/ /g, '').replace(/[a-z]/g, ch => ch.toUpperCase())
export const isCallSign = (value: string) => /^[A-Z0-9]{2,12}$/.test(value) && /[A-Z]/.test(value)
export type ParticularsField = 'imoNumber' | 'mmsi' | 'callSign' | 'grossTonnage' | 'netTonnage' | 'deadweight' | 'buildYear' | 'portOfRegistry' | 'bollardPullTonnes'
export type ParticularsDraft = Readonly<Record<ParticularsField, string>>
export const particularsDraft = (p: RegistryParticulars): ParticularsDraft => ({
  imoNumber: p.imoNumber ?? '', mmsi: p.mmsi ?? '', callSign: p.callSign ?? '', grossTonnage: p.grossTonnage?.toString() ?? '',
  netTonnage: p.netTonnage?.toString() ?? '', deadweight: p.deadweight?.toString() ?? '', buildYear: p.buildYear?.toString() ?? '',
  portOfRegistry: p.portOfRegistry ?? '', bollardPullTonnes: p.bollardPullTonnes?.toString() ?? '',
})
/** A decimal typed with either separator: '' is unknown (null), never 0. NaN marks an unreadable value. */
const amount = (text: string): number | null => {
  const t = text.trim().replace(',', '.')
  return t === '' ? null : /^[0-9]+(\.[0-9]+)?$/.test(t) ? Number(t) : Number.NaN
}
/**
 * Validates and converts the form. Field codes are the server's (VesselRegistryParticularsPolicy); an empty field is a valid
 * unknown value. Bollard pull belongs to tugs only.
 */
export function readParticulars(draft: ParticularsDraft, tug: boolean, currentYear: number): { value: RegistryParticulars | null; errors: Partial<Record<ParticularsField, string>> } {
  const errors: Partial<Record<ParticularsField, string>> = {}
  const imo = normalizeImo(draft.imoNumber), mmsi = draft.mmsi.trim(), callSign = normalizeCallSign(draft.callSign), port = draft.portOfRegistry.trim()
  if (imo && !/^[0-9]{7}$/.test(imo)) errors.imoNumber = 'seven_digits_required'
  else if (imo && !isImoNumber(imo)) errors.imoNumber = 'invalid_check_digit'
  if (mmsi && !isMmsi(mmsi)) errors.mmsi = 'nine_digits_required'
  if (callSign && !isCallSign(callSign)) errors.callSign = 'invalid_call_sign'
  const tonnage = (field: 'grossTonnage' | 'netTonnage' | 'deadweight' | 'bollardPullTonnes', limit: number) => {
    const value = amount(draft[field])
    if (value === null) return null
    if (Number.isNaN(value) || value <= 0 || value > limit) errors[field] = 'out_of_range'
    else if (Math.round(value * 100) / 100 !== value) errors[field] = 'too_many_decimals'
    return value
  }
  const gt = tonnage('grossTonnage', 1_000_000), nt = tonnage('netTonnage', 1_000_000), dwt = tonnage('deadweight', 1_000_000)
  const bollard = tug ? tonnage('bollardPullTonnes', 1_000) : null
  if (!errors.grossTonnage && !errors.netTonnage && gt !== null && nt !== null && nt > gt) errors.netTonnage = 'exceeds_gross_tonnage'
  const yearText = draft.buildYear.trim()
  const year = yearText === '' ? null : /^[0-9]{4}$/.test(yearText) ? Number(yearText) : Number.NaN
  if (year !== null && (Number.isNaN(year) || year < 1850 || year > currentYear + 5)) errors.buildYear = 'out_of_range'
  if (port.length > 100 || [...port].some(ch => { const c = ch.charCodeAt(0); return c < 32 || (c >= 127 && c <= 159) })) errors.portOfRegistry = 'invalid_length_or_control'
  if (Object.keys(errors).length > 0) return { value: null, errors }
  return { value: { imoNumber: imo || null, mmsi: mmsi || null, callSign: callSign || null, grossTonnage: gt, netTonnage: nt, deadweight: dwt,
    buildYear: year, portOfRegistry: port || null, bollardPullTonnes: bollard }, errors }
}
