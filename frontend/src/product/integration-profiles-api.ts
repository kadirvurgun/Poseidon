import type { GridQuery } from '../components/patterns'
import { ApiError, request } from './api'

// UXF-05 (docs/tasks/ux-feedback-20261221.md): "Entegrasyon profilleri" (/api/v1/integration/profiles). A profile names a company's connection to
// an outside system: type, direction, address, sign-in with the NAME of an operator secret store entry (never a value), events, schedule and
// state (Taslak / Etkin / Pasif). The connection test is a real outbound call made by the server; its result is a closed code, never a message.
export const profileTypes = ['WEBHOOK_OUT', 'REST_API', 'SFTP_CSV', 'EMAIL', 'ERP'] as const
export type ProfileType = typeof profileTypes[number]
export const profileDirections = ['OUTBOUND', 'INBOUND'] as const
export type ProfileDirection = typeof profileDirections[number]
export const profileAuthTypes = ['NONE', 'BEARER_TOKEN', 'BASIC', 'HMAC_SIGNATURE'] as const
export type ProfileAuthType = typeof profileAuthTypes[number]
export const profileSchedules = ['ON_EVENT', 'HOURLY', 'DAILY', 'MANUAL'] as const
export type ProfileSchedule = typeof profileSchedules[number]
export const profileStatuses = ['DRAFT', 'ENABLED', 'DISABLED'] as const
export type ProfileStatus = typeof profileStatuses[number]
export const httpTypes: readonly ProfileType[] = ['WEBHOOK_OUT', 'REST_API', 'ERP']
// NP-08: the ERP of an ERP profile; it chooses the mapping template. Optional on a draft (POL-DEFAULT-01), reported in `missing` as 'erpSystem'.
export const erpSystems = ['SAP_S4HANA', 'D365_BC', 'LOGO'] as const
export type ErpSystem = typeof erpSystems[number]

export type ProfileTest = Readonly<{ at: string; outcome: 'OK' | 'FAILED'; statusCode: number | null; durationMs: number | null; errorCode: string | null; current: boolean }>
export type IntegrationProfile = Readonly<{
  id: string; companyId: string; companyName: string; name: string; connectorType: ProfileType; direction: ProfileDirection; endpointUrl: string | null
  authType: ProfileAuthType; secretId: string | null; secretVersion: string | null; secretAvailable: boolean; events: readonly string[]; schedule: ProfileSchedule | null
  catalogConnectorId: string | null; catalogConnectorCode: string | null; notes: string | null; status: ProfileStatus; statusChangedAt: string | null
  revision: number; version: number; lastTest: ProfileTest | null; missing: readonly string[]; deliveries: number
  canManage: boolean; canEdit: boolean; canDelete: boolean; canTest: boolean; provenance: string; createdAt: string; updatedAt: string
  // The address is an operator allow-list entry of the company (needed for a signed-in test and for switching on).
  endpointListed: boolean
  erpSystem: ErpSystem | null
}>
export type ProfilePage = Readonly<{ items: readonly IntegrationProfile[]; offset: number; limit: number; total: number; canManage: boolean }>
export type ProfileOptions = Readonly<{
  companies: readonly Readonly<{ id: string; code: string; name: string }>[]
  connectors: readonly Readonly<{ id: string; companyId: string; code: string; state: string }>[]
  events: readonly Readonly<{ code: string; delivered: boolean }>[]
  allowPrivateAddresses: boolean
}>
export type ProfileDelivery = Readonly<{ id: string; eventType: string; sourceId: string; occurredAt: string; state: 'PENDING' | 'DELIVERED' | 'FAILED'; attempts: number
  lastAttemptAt: string | null; nextAttemptAt: string | null; statusCode: number | null; durationMs: number | null; errorCode: string | null }>
export type DeliveryPage = Readonly<{ items: readonly ProfileDelivery[]; offset: number; limit: number; total: number }>

const isObject = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const optStr = (v: unknown) => v === null || v === undefined || typeof v === 'string'
const optInt = (v: unknown) => v === null || v === undefined || (typeof v === 'number' && Number.isSafeInteger(v))
const count = (v: unknown) => typeof v === 'number' && Number.isSafeInteger(v) && v >= 0
const text = (v: unknown) => (v as string | null | undefined) ?? null
const num = (v: unknown) => (v as number | null | undefined) ?? null
const oneOf = <T extends string>(list: readonly T[], v: unknown): v is T => typeof v === 'string' && (list as readonly string[]).includes(v)
const strings = (v: unknown): v is string[] => Array.isArray(v) && v.every(x => typeof x === 'string')
const bad = () => new ApiError(502, 'invalid_contract')

function decodeTest(v: unknown): ProfileTest | null {
  if (v === null || v === undefined) return null
  if (!isObject(v) || typeof v.at !== 'string' || (v.outcome !== 'OK' && v.outcome !== 'FAILED') || !optInt(v.statusCode) || !optInt(v.durationMs) || !optStr(v.errorCode) || typeof v.current !== 'boolean') throw bad()
  return { at: v.at, outcome: v.outcome, statusCode: num(v.statusCode), durationMs: num(v.durationMs), errorCode: text(v.errorCode), current: v.current }
}

export function decodeProfile(value: unknown): IntegrationProfile {
  if (!isObject(value)) throw bad()
  const v = value
  if (typeof v.id !== 'string' || typeof v.companyId !== 'string' || typeof v.companyName !== 'string' || typeof v.name !== 'string' || !oneOf(profileTypes, v.connectorType) ||
      !oneOf(profileDirections, v.direction) || !optStr(v.endpointUrl) || !oneOf(profileAuthTypes, v.authType) || !optStr(v.secretId) || !optStr(v.secretVersion) ||
      typeof v.secretAvailable !== 'boolean' || !strings(v.events) || !(v.schedule === null || v.schedule === undefined || oneOf(profileSchedules, v.schedule)) ||
      !optStr(v.catalogConnectorId) || !optStr(v.catalogConnectorCode) || !optStr(v.notes) || !oneOf(profileStatuses, v.status) || !optStr(v.statusChangedAt) ||
      !count(v.revision) || typeof v.version !== 'number' || !Number.isSafeInteger(v.version) || !strings(v.missing) || !count(v.deliveries) ||
      typeof v.canManage !== 'boolean' || typeof v.canEdit !== 'boolean' || typeof v.canDelete !== 'boolean' || typeof v.canTest !== 'boolean' ||
      typeof v.provenance !== 'string' || typeof v.createdAt !== 'string' || typeof v.updatedAt !== 'string' ||
      !(v.erpSystem === null || v.erpSystem === undefined || oneOf(erpSystems, v.erpSystem))) throw bad()
  // The answer never carries a secret value; a field with such a name is a broken contract.
  if ('secret' in v || 'secretValue' in v || 'password' in v || 'token' in v) throw bad()
  return {
    id: v.id, companyId: v.companyId, companyName: v.companyName, name: v.name, connectorType: v.connectorType, direction: v.direction, endpointUrl: text(v.endpointUrl),
    authType: v.authType, secretId: text(v.secretId), secretVersion: text(v.secretVersion), secretAvailable: v.secretAvailable, events: v.events,
    schedule: (v.schedule as ProfileSchedule | null | undefined) ?? null, catalogConnectorId: text(v.catalogConnectorId), catalogConnectorCode: text(v.catalogConnectorCode),
    notes: text(v.notes), status: v.status, statusChangedAt: text(v.statusChangedAt), revision: v.revision as number, version: v.version, lastTest: decodeTest(v.lastTest),
    missing: v.missing, deliveries: v.deliveries as number, canManage: v.canManage, canEdit: v.canEdit, canDelete: v.canDelete, canTest: v.canTest,
    provenance: v.provenance, createdAt: v.createdAt, updatedAt: v.updatedAt, endpointListed: v.endpointListed === true, erpSystem: oneOf(erpSystems, v.erpSystem) ? v.erpSystem : null,
  }
}
export function decodeProfilePage(value: unknown): ProfilePage {
  if (!isObject(value) || !Array.isArray(value.items) || !count(value.offset) || !count(value.total) || typeof value.limit !== 'number' || value.limit < 1 || typeof value.canManage !== 'boolean') throw bad()
  return { items: value.items.map(decodeProfile), offset: value.offset as number, limit: value.limit, total: value.total as number, canManage: value.canManage }
}
export function decodeOptions(value: unknown): ProfileOptions {
  if (!isObject(value) || !Array.isArray(value.companies) || !Array.isArray(value.connectors) || !Array.isArray(value.events) || typeof value.allowPrivateAddresses !== 'boolean') throw bad()
  const companies = value.companies.map(c => { if (!isObject(c) || typeof c.id !== 'string' || typeof c.code !== 'string' || typeof c.name !== 'string') throw bad(); return { id: c.id, code: c.code, name: c.name } })
  const connectors = value.connectors.map(c => { if (!isObject(c) || typeof c.id !== 'string' || typeof c.companyId !== 'string' || typeof c.code !== 'string' || typeof c.state !== 'string') throw bad()
    return { id: c.id, companyId: c.companyId, code: c.code, state: c.state } })
  const events = value.events.map(e => { if (!isObject(e) || typeof e.code !== 'string' || typeof e.delivered !== 'boolean') throw bad(); return { code: e.code, delivered: e.delivered } })
  return { companies, connectors, events, allowPrivateAddresses: value.allowPrivateAddresses }
}
export function decodeDeliveries(value: unknown): DeliveryPage {
  if (!isObject(value) || !Array.isArray(value.items) || !count(value.offset) || !count(value.total) || typeof value.limit !== 'number') throw bad()
  const items = value.items.map(d => {
    if (!isObject(d) || typeof d.id !== 'string' || typeof d.eventType !== 'string' || typeof d.sourceId !== 'string' || typeof d.occurredAt !== 'string' ||
        (d.state !== 'PENDING' && d.state !== 'DELIVERED' && d.state !== 'FAILED') || !count(d.attempts) || !optStr(d.lastAttemptAt) || !optStr(d.nextAttemptAt) ||
        !optInt(d.statusCode) || !optInt(d.durationMs) || !optStr(d.errorCode)) throw bad()
    return { id: d.id, eventType: d.eventType, sourceId: d.sourceId, occurredAt: d.occurredAt, state: d.state as ProfileDelivery['state'], attempts: d.attempts as number, lastAttemptAt: text(d.lastAttemptAt),
      nextAttemptAt: text(d.nextAttemptAt), statusCode: num(d.statusCode), durationMs: num(d.durationMs), errorCode: text(d.errorCode) }
  })
  return { items, offset: value.offset as number, limit: value.limit, total: value.total as number }
}

export const profileSortKeys: readonly string[] = ['name', 'connectorType', 'direction', 'status', 'lastTestAt', 'updatedAt']
export function profilesPath(query: GridQuery): string {
  const params = new URLSearchParams()
  const q = query.q.trim()
  if (q) params.set('q', q.slice(0, 100))
  const { status, connectorType, direction } = query.filters
  params.set('status', oneOf(profileStatuses, status) ? status : 'all')
  if (oneOf(profileTypes, connectorType)) params.set('connectorType', connectorType)
  if (oneOf(profileDirections, direction)) params.set('direction', direction)
  if (query.sort && profileSortKeys.includes(query.sort)) { params.set('sort', query.sort); params.set('dir', query.dir) }
  params.set('offset', String((query.page - 1) * query.pageSize))
  params.set('limit', String(Math.min(100, query.pageSize)))
  return `integration/profiles?${params.toString()}`
}

export type ProfileDraft = Readonly<{
  name: string; companyId: string; connectorType: string; direction: string; endpointUrl: string; authType: string; secretId: string; secretVersion: string
  events: readonly string[]; schedule: string; catalogConnectorId: string; notes: string; erpSystem: string
}>
export const emptyDraft = (companyId = ''): ProfileDraft => ({ name: '', companyId, connectorType: '', direction: 'OUTBOUND', endpointUrl: '', authType: 'NONE', secretId: '', secretVersion: '',
  events: [], schedule: '', catalogConnectorId: '', notes: '', erpSystem: '' })
export const draftOf = (p: IntegrationProfile): ProfileDraft => ({ name: p.name, companyId: p.companyId, connectorType: p.connectorType, direction: p.direction, endpointUrl: p.endpointUrl ?? '',
  authType: p.authType, secretId: p.secretId ?? '', secretVersion: p.secretVersion ?? '', events: p.events, schedule: p.schedule ?? '', catalogConnectorId: p.catalogConnectorId ?? '', notes: p.notes ?? '', erpSystem: p.erpSystem ?? '' })
/** Empty optional fields are sent as null (never a default); no secret value is part of the body, only the entry name. */
export function profileBody(d: ProfileDraft, expectedVersion: number | null) {
  const opt = (s: string) => s.trim() || null
  const noSecret = d.authType === 'NONE'
  const body = { name: d.name.trim(), companyId: d.companyId || null, connectorType: d.connectorType || null, direction: d.direction || null, endpointUrl: opt(d.endpointUrl),
    authType: d.authType || null, secretId: noSecret ? null : opt(d.secretId), secretVersion: noSecret ? null : opt(d.secretVersion),
    events: d.direction === 'INBOUND' ? [] : [...d.events].sort(), schedule: d.schedule || null, catalogConnectorId: d.catalogConnectorId || null, notes: opt(d.notes),
    // Only an ERP profile names an ERP system; any other type sends null.
    erpSystem: d.connectorType === 'ERP' && oneOf(erpSystems, d.erpSystem) ? d.erpSystem : null }
  return expectedVersion === null ? body : { ...body, expectedVersion }
}

// NP-08: ERP mapping templates (/api/v1/integration/erp-templates). Proposals from public vendor documentation, never verified against a customer system.
export const erpEntities = ['SUPPLIER', 'PURCHASE_ORDER', 'PURCHASE_ORDER_LINE', 'PURCHASE_INVOICE'] as const
export type ErpTemplateField = Readonly<{ poseidonField: string; erpField: string; required: boolean; note: string | null }>
export type ErpTemplateEntity = Readonly<{ entity: typeof erpEntities[number]; erpObject: string; direction: ProfileDirection; fields: readonly ErpTemplateField[] }>
export type ErpTemplate = Readonly<{ code: string; system: string; product: string; apiFamily: string; documentation: string; verification: 'NOT_VERIFIED'; entities: readonly ErpTemplateEntity[] }>
export function decodeErpTemplates(value: unknown): ErpTemplate[] {
  if (!isObject(value) || value.schemaVersion !== 'erp-templates.v1' || !Array.isArray(value.templates)) throw bad()
  return value.templates.map(t => {
    // Only NOT_VERIFIED is a known value: a template can never arrive as verified.
    if (!isObject(t) || typeof t.code !== 'string' || typeof t.system !== 'string' || typeof t.product !== 'string' || typeof t.apiFamily !== 'string' ||
        typeof t.documentation !== 'string' || t.verification !== 'NOT_VERIFIED' || !Array.isArray(t.entities)) throw bad()
    const entities = t.entities.map(e => {
      if (!isObject(e) || !oneOf(erpEntities, e.entity) || typeof e.erpObject !== 'string' || !oneOf(profileDirections, e.direction) || !Array.isArray(e.fields)) throw bad()
      const fields = e.fields.map(f => {
        if (!isObject(f) || typeof f.poseidonField !== 'string' || typeof f.erpField !== 'string' || typeof f.required !== 'boolean' || !optStr(f.note)) throw bad()
        return { poseidonField: f.poseidonField, erpField: f.erpField, required: f.required, note: text(f.note) }
      })
      return { entity: e.entity, erpObject: e.erpObject, direction: e.direction, fields }
    })
    return { code: t.code, system: t.system, product: t.product, apiFamily: t.apiFamily, documentation: t.documentation, verification: 'NOT_VERIFIED' as const, entities }
  })
}
export const erpTemplates = async (signal: AbortSignal) => decodeErpTemplates(await request<unknown>('integration/erp-templates', signal))

const json = (csrf: string, key: string) => ({ 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': key })
const path = (id: string) => `integration/profiles/${encodeURIComponent(id)}`
export const listProfiles = async (query: GridQuery, signal: AbortSignal) => decodeProfilePage(await request<unknown>(profilesPath(query), signal))
export const readProfile = async (id: string, signal: AbortSignal) => decodeProfile(await request<unknown>(path(id), signal))
export const profileOptions = async (signal: AbortSignal) => decodeOptions(await request<unknown>('integration/profiles/options', signal))
export const profileDeliveries = async (id: string, offset: number, signal: AbortSignal, limit = 25) =>
  decodeDeliveries(await request<unknown>(`${path(id)}/deliveries?offset=${offset}&limit=${limit}`, signal))
export async function saveProfile(id: string | null, body: object, csrf: string, key: string, signal: AbortSignal) {
  return decodeProfile(await request<unknown>(id ? path(id) : 'integration/profiles', signal, { method: id ? 'PUT' : 'POST', headers: json(csrf, key), body: JSON.stringify(body) }))
}
export async function setProfileStatus(id: string, body: { status: 'ENABLED' | 'DISABLED'; expectedVersion: number }, csrf: string, key: string, signal: AbortSignal) {
  return decodeProfile(await request<unknown>(`${path(id)}/status`, signal, { method: 'POST', headers: json(csrf, key), body: JSON.stringify(body) }))
}
/** A real outbound call from the server; nothing is sent by the browser to the address. */
export async function testProfile(id: string, csrf: string, signal: AbortSignal) {
  return decodeProfile(await request<unknown>(`${path(id)}/test`, signal, { method: 'POST', headers: { 'X-CSRF-TOKEN': csrf } }))
}
export async function deleteProfile(id: string, expectedVersion: number, csrf: string, key: string, signal: AbortSignal) {
  const response = await fetch(`/api/v1/${path(id)}`, { method: 'DELETE', credentials: 'same-origin', signal, headers: { Accept: 'application/json', ...json(csrf, key) }, body: JSON.stringify({ expectedVersion }) })
  if (!response.ok) {
    let body: { code?: string; errors?: Record<string, string[]>; correlationId?: string } = {}
    try { body = await response.json() } catch { /* Proxy errors need not be JSON. */ }
    throw new ApiError(response.status, body.code, body.errors, body.correlationId)
  }
}
