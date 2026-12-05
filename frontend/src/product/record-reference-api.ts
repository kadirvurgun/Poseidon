import { request } from './api'
import { arr, bool, decodeHr, guid, int, nul, one, rec, text, type Check } from './hr-api'
import type { RuleKind } from './company-rule-api'

// A reference field stores one exact link (source:id@revision). People choose and read names; the server decides what they may see.
export type ReferenceKind = typeof kinds[number]
export type ReferenceOption = { token: string; source: string; id: string; revision: number; label: string; qualification: string }
export type ReferenceOptions = { vesselId: string; kind: ReferenceKind; field: string; state: 'AVAILABLE' | 'ACCESS_REQUIRED' | 'LIST_NOT_APPROVED'; companyList: RuleKind | null; items: ReferenceOption[]; hasMore: boolean }
export type ReferenceName = { field: string; token: string; state: 'CURRENT' | 'CHANGED' | 'NOT_ASSIGNED_NOW' | 'REVIEW_REQUIRED' | 'UNAVAILABLE'; label: string | null }
export type ReferenceDepends = { date?: string | null; voyage?: string | null; port?: string | null }

// The ship record kinds (SHIP-RECORD-BOOKS) use the same links under the read rules of their own book.
const kinds = ['Noon', 'Deck', 'Engine', 'Fuel', 'Port', 'Downtime', 'WorkOrder', 'Job', 'Asset', 'Spare', 'SafetyRecord', 'Risk', 'OIL_PART_I', 'OIL_PART_II', 'NLS', 'GARBAGE', 'BWM', 'OTHER_ENVIRONMENTAL',
  'BWM_CONTEXT', 'BOOK_ACCEPTANCE', 'SECURITY', 'LOADLINE', 'NAVIGATION', 'OPERATION', 'WELFARE', 'DMLC'] as const
const pin = /^([a-z][a-z-]{0,30}[a-z]):([0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12})@([1-9][0-9]{0,15})$/
export const isReferenceToken = (value: unknown): value is string => typeof value === 'string' && pin.test(value)
const token: Check<string> = (v): v is string => isReferenceToken(v)
const option0 = rec<ReferenceOption>({ token, source: text, id: guid, revision: int, label: text, qualification: text })
const option: Check<ReferenceOption> = (v): v is ReferenceOption => option0(v) && v.token === `${v.source}:${v.id}@${v.revision}`
const options0 = rec<ReferenceOptions>({ vesselId: guid, kind: one(kinds), field: text, state: one(['AVAILABLE', 'ACCESS_REQUIRED', 'LIST_NOT_APPROVED']), companyList: nul(one(['PORT_LIST', 'SUPPLIER_LIST', 'RECORD_BOOK_CODES', 'LOADLINE_METHODS'])), items: arr(option, 50), hasMore: bool })
// Nothing can be chosen from a source the person may not read or from a list nobody approved.
const options: Check<ReferenceOptions> = (v): v is ReferenceOptions => options0(v) && (v.state === 'AVAILABLE' || v.items.length === 0 && !v.hasMore) && (v.state !== 'LIST_NOT_APPROVED' || v.companyList !== null)
const name0 = rec<ReferenceName>({ field: text, token, state: one(['CURRENT', 'CHANGED', 'NOT_ASSIGNED_NOW', 'REVIEW_REQUIRED', 'UNAVAILABLE']), label: nul(text) })
const name: Check<ReferenceName> = (v): v is ReferenceName => name0(v) && (v.state === 'UNAVAILABLE') === (v.label === null)
const names = rec<{ vesselId: string; kind: ReferenceKind; items: ReferenceName[] }>({ vesselId: guid, kind: one(kinds), items: arr(name, 40) })

// One unreadable entry must not take the other names away. An answer in which nothing is readable stays an error.
function readable(value: unknown, check: Check<unknown>): unknown {
  if (typeof value !== 'object' || value === null || !('items' in value) || !Array.isArray(value.items)) return value
  const items = value.items.filter(i => check(i))
  return items.length ? { ...value, items } : value
}
const query = (vessel: string, kind: ReferenceKind, more: Record<string, string | null | undefined>) => {
  const q = new URLSearchParams({ vesselId: vessel, kind })
  for (const [key, value] of Object.entries(more)) if (value) q.set(key, value)
  return q
}
export const referenceNameKey = (field: string, value: string) => `${field}~${value}`
export const recordReferenceApi = {
  options: async (vessel: string, kind: ReferenceKind, field: string, search: string, depends: ReferenceDepends, signal: AbortSignal) =>
    decodeHr(options, readable(await request<unknown>('record-references/options?' + query(vessel, kind, { field, search: search.trim(), ...depends }), signal), option), v => v.vesselId === vessel && v.kind === kind && v.field === field),
  names: async (vessel: string, kind: ReferenceKind, pins: readonly string[], signal: AbortSignal) =>
    decodeHr(names, readable(await request<unknown>('record-references/labels?' + query(vessel, kind, { pins: pins.join(',') }), signal), name), v => v.vesselId === vessel && v.kind === kind && v.items.every(i => pins.includes(referenceNameKey(i.field, i.token)))).items,
}
