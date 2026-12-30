import type { GridQuery } from '../components/patterns'
import { ApiError, request } from './api'
import { isGuid } from './identifiers'

// UXF-10 "Bildirim yükseltme kuralları" (/api/v1/notification-escalation-rules). A tenant rule names a notice kind, a minimum severity, a wait in minutes
// and the role or person to escalate to. The rules are definitions only: engineReadsRules is false on every answer and the page says so; automatic
// escalation runs from the operator's approved server configuration (Notifications:Rules), never from these rows. Closed shapes: an unknown code or an
// extra member is a contract failure (502).
export const escalationSourceKinds = ['MAINTENANCE_DUE', 'MAINTENANCE_REVIEW_REQUIRED', 'VESSEL_CERTIFICATE', 'CREW_CERTIFICATE', 'DRILL', 'TRAINING_PLAN_ITEM',
  'TEMPORARY_MOC', 'REMOTE_INTERVENTION', 'ANY'] as const
export const escalationSeverities = ['INFO', 'WARNING', 'CRITICAL'] as const
export const escalationTargetKinds = ['ROLE', 'PERSON'] as const
export const escalationSortKeys: readonly string[] = ['name', 'sourceKind', 'minSeverity', 'waitMinutes', 'active', 'updatedAt']
export type EscalationSourceKind = typeof escalationSourceKinds[number]
export type EscalationSeverity = typeof escalationSeverities[number]
export type EscalationTargetKind = typeof escalationTargetKinds[number]

export type EscalationRule = Readonly<{
  id: string; name: string; sourceKind: EscalationSourceKind; minSeverity: EscalationSeverity; waitMinutes: number; targetKind: EscalationTargetKind
  targetRoleId: string | null; targetMembershipId: string | null; targetCode: string | null; targetName: string | null; targetAvailable: boolean
  active: boolean; notes: string | null; revision: number; version: number; provenance: string; createdAt: string; updatedAt: string; canManage: boolean
}>
export type EscalationRulePage = Readonly<{ items: readonly EscalationRule[]; offset: number; limit: number; total: number; canManage: boolean; engineReadsRules: boolean }>
export type EscalationRoleOption = Readonly<{ id: string; code: string; name: string | null; system: boolean }>
export type EscalationPersonOption = Readonly<{ membershipId: string; displayName: string | null }>
export type EscalationOptions = Readonly<{ sourceKinds: readonly EscalationSourceKind[]; severities: readonly EscalationSeverity[]; targetKinds: readonly EscalationTargetKind[]
  minimumWaitMinutes: number; maximumWaitMinutes: number; roles: readonly EscalationRoleOption[]; people: readonly EscalationPersonOption[]; canManage: boolean; engineReadsRules: boolean }>

const bad = (): never => { throw new ApiError(502, 'invalid_contract') }
const object = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const exact = (v: unknown, keys: readonly string[]): v is Record<string, unknown> => object(v) && Object.keys(v).length === keys.length && keys.every(k => Object.hasOwn(v, k))
const oneOf = <T extends string>(list: readonly T[], v: unknown): v is T => typeof v === 'string' && (list as readonly string[]).includes(v)
const int = (v: unknown, min = 0): v is number => typeof v === 'number' && Number.isSafeInteger(v) && v >= min
const optText = (v: unknown): v is string | null => v === null || typeof v === 'string'
const optGuid = (v: unknown): v is string | null => v === null || isGuid(v)
const bool = (v: unknown): v is boolean => typeof v === 'boolean'
const list = <T,>(v: unknown, item: (x: unknown) => T): T[] => Array.isArray(v) ? v.map(item) : bad()

const ruleKeys = ['id', 'name', 'sourceKind', 'minSeverity', 'waitMinutes', 'targetKind', 'targetRoleId', 'targetMembershipId', 'targetCode', 'targetName', 'targetAvailable',
  'active', 'notes', 'revision', 'version', 'provenance', 'createdAt', 'updatedAt', 'canManage'] as const
export function decodeEscalationRule(v: unknown): EscalationRule {
  if (!exact(v, ruleKeys) || !isGuid(v.id) || typeof v.name !== 'string' || !oneOf(escalationSourceKinds, v.sourceKind) || !oneOf(escalationSeverities, v.minSeverity) ||
    !int(v.waitMinutes, 1) || !oneOf(escalationTargetKinds, v.targetKind) || !optGuid(v.targetRoleId) || !optGuid(v.targetMembershipId) || !optText(v.targetCode) ||
    !optText(v.targetName) || !bool(v.targetAvailable) || !bool(v.active) || !optText(v.notes) || !int(v.revision, 1) || !int(v.version) || typeof v.provenance !== 'string' ||
    typeof v.createdAt !== 'string' || typeof v.updatedAt !== 'string' || !bool(v.canManage)) return bad()
  // The target matches its kind: a role rule names a role, a person rule a membership. A reader without manage gets a person rule without the person:
  // no membership id and no name (the server withholds both), so only the kind is shown.
  const withheldPerson = v.targetKind === 'PERSON' && !v.canManage && v.targetMembershipId === null && v.targetName === null
  if ((v.targetKind === 'ROLE') !== (v.targetRoleId !== null) || (v.targetKind === 'ROLE' && v.targetMembershipId !== null) ||
    (v.targetKind === 'PERSON' && v.targetMembershipId === null && !withheldPerson)) return bad()
  return { id: v.id, name: v.name, sourceKind: v.sourceKind, minSeverity: v.minSeverity, waitMinutes: v.waitMinutes, targetKind: v.targetKind, targetRoleId: v.targetRoleId,
    targetMembershipId: v.targetMembershipId, targetCode: v.targetCode, targetName: v.targetName, targetAvailable: v.targetAvailable, active: v.active, notes: v.notes,
    revision: v.revision, version: v.version, provenance: v.provenance, createdAt: v.createdAt, updatedAt: v.updatedAt, canManage: v.canManage }
}
export function decodeEscalationPage(v: unknown): EscalationRulePage {
  if (!exact(v, ['items', 'offset', 'limit', 'total', 'canManage', 'engineReadsRules']) || !int(v.offset) || !int(v.limit, 1) || !int(v.total) || !bool(v.canManage) ||
    !bool(v.engineReadsRules)) return bad()
  return { items: list(v.items, decodeEscalationRule), offset: v.offset, limit: v.limit, total: v.total, canManage: v.canManage, engineReadsRules: v.engineReadsRules }
}
export function decodeEscalationOptions(v: unknown): EscalationOptions {
  if (!exact(v, ['sourceKinds', 'severities', 'targetKinds', 'minimumWaitMinutes', 'maximumWaitMinutes', 'roles', 'people', 'canManage', 'engineReadsRules']) ||
    !int(v.minimumWaitMinutes, 1) || !int(v.maximumWaitMinutes, 1) || !bool(v.canManage) || !bool(v.engineReadsRules)) return bad()
  return {
    sourceKinds: list(v.sourceKinds, x => oneOf(escalationSourceKinds, x) ? x : bad()), severities: list(v.severities, x => oneOf(escalationSeverities, x) ? x : bad()),
    targetKinds: list(v.targetKinds, x => oneOf(escalationTargetKinds, x) ? x : bad()), minimumWaitMinutes: v.minimumWaitMinutes, maximumWaitMinutes: v.maximumWaitMinutes,
    roles: list(v.roles, r => exact(r, ['id', 'code', 'name', 'system']) && isGuid(r.id) && typeof r.code === 'string' && optText(r.name) && bool(r.system)
      ? { id: r.id, code: r.code, name: r.name, system: r.system } : bad()),
    people: list(v.people, p => exact(p, ['membershipId', 'displayName']) && isGuid(p.membershipId) && optText(p.displayName)
      ? { membershipId: p.membershipId, displayName: p.displayName } : bad()),
    canManage: v.canManage, engineReadsRules: v.engineReadsRules,
  }
}

export function escalationRulesPath(query: GridQuery): string {
  const params = new URLSearchParams()
  const q = query.q.trim()
  if (q) params.set('q', q.slice(0, 100))
  const { active, sourceKind } = query.filters
  if (active === 'true' || active === 'false') params.set('active', active)
  if (oneOf(escalationSourceKinds, sourceKind)) params.set('sourceKind', sourceKind)
  if (query.sort && escalationSortKeys.includes(query.sort)) { params.set('sort', query.sort); params.set('dir', query.dir) }
  params.set('offset', String((query.page - 1) * query.pageSize))
  params.set('limit', String(Math.min(100, query.pageSize)))
  return `notification-escalation-rules?${params.toString()}`
}

export type EscalationDraft = Readonly<{ name: string; sourceKind: string; minSeverity: string; waitMinutes: string; targetKind: string; targetRoleId: string
  targetMembershipId: string; active: boolean; notes: string }>
export const emptyEscalationDraft = (): EscalationDraft => ({ name: '', sourceKind: '', minSeverity: '', waitMinutes: '', targetKind: 'ROLE', targetRoleId: '',
  targetMembershipId: '', active: false, notes: '' })
export const escalationDraftOf = (r: EscalationRule): EscalationDraft => ({ name: r.name, sourceKind: r.sourceKind, minSeverity: r.minSeverity, waitMinutes: String(r.waitMinutes),
  targetKind: r.targetKind, targetRoleId: r.targetRoleId ?? '', targetMembershipId: r.targetMembershipId ?? '', active: r.active, notes: r.notes ?? '' })
/** Empty fields are sent as null (the server names them as required); only the target of the chosen kind is sent. */
export function escalationBody(d: EscalationDraft, expectedVersion: number | null) {
  const wait = /^\d{1,6}$/.test(d.waitMinutes.trim()) ? Number(d.waitMinutes.trim()) : null
  return { name: d.name.trim() || null, sourceKind: d.sourceKind || null, minSeverity: d.minSeverity || null, waitMinutes: wait, targetKind: d.targetKind || null,
    targetRoleId: d.targetKind === 'ROLE' ? d.targetRoleId || null : null, targetMembershipId: d.targetKind === 'PERSON' ? d.targetMembershipId || null : null,
    active: d.active, notes: d.notes.trim() || null, expectedVersion }
}

const headers = (csrf: string, key: string) => ({ 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': key })
const path = (id: string) => { if (!isGuid(id)) throw new ApiError(400, 'invalid_context'); return `notification-escalation-rules/${id}` }
export const listEscalationRules = async (query: GridQuery, signal: AbortSignal) => decodeEscalationPage(await request<unknown>(escalationRulesPath(query), signal))
export const readEscalationRule = async (id: string, signal: AbortSignal) => decodeEscalationRule(await request<unknown>(path(id), signal))
export const escalationOptions = async (signal: AbortSignal) => decodeEscalationOptions(await request<unknown>('notification-escalation-rules/options', signal))
export async function saveEscalationRule(id: string | null, body: object, csrf: string, key: string, signal: AbortSignal) {
  return decodeEscalationRule(await request<unknown>(id ? path(id) : 'notification-escalation-rules', signal,
    { method: id ? 'PUT' : 'POST', headers: headers(csrf, key), body: JSON.stringify(body) }))
}
export async function deleteEscalationRule(id: string, expectedVersion: number, csrf: string, key: string, signal: AbortSignal) {
  const response = await fetch(`/api/v1/${path(id)}`, { method: 'DELETE', credentials: 'same-origin', signal, headers: { Accept: 'application/json', ...headers(csrf, key) },
    body: JSON.stringify({ expectedVersion }) })
  if (!response.ok) {
    let body: { code?: string; errors?: Record<string, string[]>; correlationId?: string } = {}
    try { body = await response.json() } catch { /* Proxy errors need not be JSON. */ }
    throw new ApiError(response.status, body.code, body.errors, body.correlationId)
  }
}
