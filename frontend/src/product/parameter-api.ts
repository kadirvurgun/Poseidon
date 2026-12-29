import { ApiError, request } from './api'
import { isGuid } from './identifiers'
import { timestamp } from './date-validation'
import type { AdminCommand } from './user-admin-api'

// 54.01 section 6 (CFG-S01..S07) client contract of the parameter registry. Closed server shapes: an unknown enum value, an
// extra member or an impossible combination is a contract failure (502). A missing value is never turned into a number here.
export const classifications = ['PARAMETER', 'POLICY_REF', 'TECHNICAL_PARAMETER', 'OWNER_FIELD', 'INVARIANT', 'ALIAS', 'FAMILY_REFERENCE'] as const
export const risks = ['SAFETY', 'HIGH'] as const
export const inventoryStatuses = ['IMPLEMENTED', 'OWNER_SCREEN', 'NOT_IMPLEMENTED'] as const
export const scopes = ['VESSEL', 'COMPANY', 'TENANT', 'GLOBAL'] as const
export const effectiveStates = ['EVALUATED', 'SELECTOR_REQUIRED', 'SCOPE_REQUIRED', 'NOT_AUTHORIZED', 'OWNER_SCREEN', 'NOT_IMPLEMENTED'] as const
export const resolutionStatuses = ['RESOLVED', 'UNCONFIGURED', 'AMBIGUOUS', 'BLOCKED', 'UNKNOWN'] as const
export const revisionStates = ['IN_REVIEW', 'APPROVED', 'REJECTED', 'UNDECIDED', 'WITHDRAWN'] as const
export const valueModes = ['VALUE', 'INHERIT'] as const
export type Scope = typeof scopes[number]
export type ValueMode = typeof valueModes[number]
export type ParameterValue = number | boolean | string | { [key: string]: ParameterValue } | ParameterValue[] | null
export type EffectiveSummary = { status: typeof resolutionStatuses[number]; value: ParameterValue; sourceScope: Scope | null; sourceVersion: number | null
  selectedFrom: string | null; fallbackUsed: boolean; positiveUseAllowed: boolean; reasonCodes: string[] }
export type InventoryItem = { ordinal: number; key: string; classification: typeof classifications[number]; ownerDomain: string; ownerDocument: string | null
  sourceLocator: string; risk: typeof risks[number] | null; valueType: string | null; unit: string | null; minimum: string | null; maximum: string | null
  allowedScopes: Scope[]; requiredSelectors: string[]; fallback: string; sourceDefault: string | null; status: typeof inventoryStatuses[number]; writable: boolean
  managedAt: string | null; effectiveState: typeof effectiveStates[number]; effective: EffectiveSummary | null
  // UXF-03: the latest step (proposal or decision) on the tenant-wide value and its open proposal, when the server reports them.
  lastChangedAt: string | null; pendingChangeId: string | null }
// `unreadable` holds the definitions whose server record broke the contract (an unknown enum value, a new field): they are
// never shown or edited, but the rest of the inventory stays usable and the page asks for a technical review (UAT2 T04).
export type Inventory = { items: InventoryItem[]; unreadable: string[]; source: { path: string; sha256: string }; canResolve: boolean; canDraft: boolean; canApprove: boolean
  canReject: boolean }
export type Decision = { id: string; outcome: 'APPROVED' | 'REJECTED' | 'WITHDRAWN'; deciderId: string; decidedAt: string; selectedFrom: string | null; reason: string }
export type Revision = { id: string; sequence: number; definitionVersion: number; valueMode: ValueMode; value: ParameterValue; effectiveFrom: string; effectiveTo: string | null
  reason: string; authorId: string; authoredAt: string; provenance: string; contentHash: string; state: typeof revisionStates[number]; decision: Decision | null }
export type ChangeRoot = { id: string; key: string; scopeKind: Scope; scopeId: string; applicability: Record<string, string>; revision: number; version: number }
export type Change = ChangeRoot & { pendingRevisionId: string | null; revisions: Revision[] }
export type ChangeSummary = ChangeRoot & { scopeLabel: string | null; pending: Revision | null; current: Revision | null; scheduled: Revision[] }
export type ChangePage = { items: ChangeSummary[]; offset: number; limit: number; hasMore: boolean; asOf: string }
export type Definition = { key: string; definitionVersion: number; ownerVerification: string; runtimeStatus: string }
export type Effective = EffectiveSummary & { requestedKey: string; key: string; aliasOf: string | null; mode: 'CURRENT' | 'HISTORICAL'; effectiveAt: string; knownAt: string
  scopeKind: Scope; scopeId: string; ownerVerification: string; contentHash: string | null }
export type Context = { key: string; scopeKind: Scope; scopeId: string | null; applicability: Record<string, string> }

function fail(): never { throw new ApiError(502, 'invalid_parameter_contract') }
const object = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const exact = (v: unknown, keys: readonly string[]): v is Record<string, unknown> =>
  object(v) && Object.keys(v).length === keys.length && keys.every(k => Object.hasOwn(v, k))
const text = (v: unknown, max = 4000): v is string => typeof v === 'string' && v.length > 0 && v.length <= max
const orNull = <T,>(v: unknown, ok: (x: unknown) => x is T): v is T | null => v === null || ok(v)
const short = (v: unknown): v is string => text(v, 400)
const int = (v: unknown, min = 0): v is number => typeof v === 'number' && Number.isSafeInteger(v) && v >= min
const bool = (v: unknown): v is boolean => typeof v === 'boolean'
const oneOf = <T extends readonly string[]>(v: unknown, values: T): v is T[number] => typeof v === 'string' && values.includes(v)
const time = (v: unknown): v is string => typeof v === 'string' && timestamp(v)
const hash = (v: unknown): v is string => typeof v === 'string' && /^[0-9a-f]{64}$/.test(v)
const scope = (v: unknown): v is Scope => oneOf(v, scopes)
// A synthetic fixture proposal has no author: the server reports the empty identity.
const noIdentity = '00000000-0000-0000-0000-000000000000'
const author = (v: unknown): v is string => v === noIdentity || isGuid(v)
/** QA-013 (UAT 29.12.2026): the invitation lifetime is edited on its own parameter page (InvitationLifetimeSetting), not on the user list. */
export const invitationLifetimeKey = 'account.invite_hours'
export const ownerScreenHref = (item: { key: string; managedAt: string | null }) =>
  item.key === invitationLifetimeKey && item.managedAt ? `/app/tenant-configuration/definitions/${invitationLifetimeKey}` : item.managedAt
export const parameterKey = (v: unknown): v is string => typeof v === 'string' && /^[A-Za-z][A-Za-z0-9_.]{1,127}$/.test(v)
const list = <T,>(v: unknown, item: (x: unknown) => T, max: number): T[] => { if (!Array.isArray(v) || v.length > max) fail(); return v.map(item) }
const strings = (v: unknown, max = 32): string[] => list(v, x => { if (!text(x, 200)) fail(); return x }, max)
function parameterValue(v: unknown, depth = 0): ParameterValue {
  if (v === null || typeof v === 'string' || typeof v === 'boolean' || typeof v === 'number' && Number.isFinite(v)) return v
  if (depth > 4) fail()
  if (Array.isArray(v)) return v.map(x => parameterValue(x, depth + 1))
  if (!object(v)) fail()
  return Object.fromEntries(Object.entries(v).map(([k, x]) => [k, parameterValue(x, depth + 1)]))
}

function summaryOf(v: Record<string, unknown>): EffectiveSummary {
  if (!oneOf(v.status, resolutionStatuses) || !orNull(v.sourceScope, scope) || !orNull(v.sourceVersion, (x): x is number => int(x, 1)) || !orNull(v.selectedFrom, time) ||
    !bool(v.fallbackUsed) || !bool(v.positiveUseAllowed)) fail()
  const value = parameterValue(v.value)
  // Only RESOLVED carries a value; only RESOLVED may allow positive use.
  if ((v.status === 'RESOLVED') !== (value !== null) || v.positiveUseAllowed && v.status !== 'RESOLVED') fail()
  return { status: v.status, value, sourceScope: v.sourceScope, sourceVersion: v.sourceVersion, selectedFrom: v.selectedFrom, fallbackUsed: v.fallbackUsed,
    positiveUseAllowed: v.positiveUseAllowed, reasonCodes: strings(v.reasonCodes) }
}

// The owning domain screen of an OWNER_SCREEN definition: only an in-app /app address, never an external or script URL.
// UAT2 T04: a closed list of two addresses rejected the contract-type screen the server added, and the whole page failed.
export const ownerScreen = (v: unknown): v is string => typeof v === 'string' && v.length <= 200 && /^\/app(?:\/[a-z0-9][a-z0-9-]*)+$/.test(v)
const itemKeys = ['ordinal', 'key', 'classification', 'ownerDomain', 'ownerDocument', 'sourceLocator', 'risk', 'valueType', 'unit', 'minimum', 'maximum', 'allowedScopes',
  'requiredSelectors', 'fallback', 'sourceDefault', 'status', 'writable', 'managedAt', 'effectiveState', 'effective'] as const
// UXF-03 adds lastChangedAt + pendingChangeId; a server of the previous release omits both (mixed deployment).
const itemKeysV2 = [...itemKeys, 'lastChangedAt', 'pendingChangeId'] as const
function item(v: unknown): InventoryItem {
  const v2 = exact(v, itemKeysV2)
  if (!v2 && !exact(v, itemKeys) || !object(v) || v2 && (!orNull(v.lastChangedAt, time) || !orNull(v.pendingChangeId, isGuid)) || !int(v.ordinal, 1) || !parameterKey(v.key) || !oneOf(v.classification, classifications) || !short(v.ownerDomain) || !orNull(v.ownerDocument, short) ||
    !short(v.sourceLocator) || !orNull(v.risk, (x): x is typeof risks[number] => oneOf(x, risks)) || !orNull(v.valueType, short) || !orNull(v.unit, short) ||
    !orNull(v.minimum, short) || !orNull(v.maximum, short) || !short(v.fallback) || !orNull(v.sourceDefault, short) || !oneOf(v.status, inventoryStatuses) || !bool(v.writable) ||
    !orNull(v.managedAt, ownerScreen) || !oneOf(v.effectiveState, effectiveStates)) fail()
  const effective = v.effective === null ? null : exact(v.effective, ['status', 'value', 'sourceScope', 'sourceVersion', 'selectedFrom', 'fallbackUsed', 'positiveUseAllowed', 'reasonCodes'])
    ? summaryOf(v.effective) : fail()
  // A definition without an implementation is never writable and never shows a value.
  if (v.status !== 'IMPLEMENTED' && (v.writable || effective !== null || v.effectiveState !== v.status) || (effective !== null) !== (v.effectiveState === 'EVALUATED') ||
    (v.managedAt !== null) !== (v.status === 'OWNER_SCREEN')) fail()
  return { ordinal: v.ordinal, key: v.key, classification: v.classification, ownerDomain: v.ownerDomain, ownerDocument: v.ownerDocument, sourceLocator: v.sourceLocator, risk: v.risk,
    valueType: v.valueType, unit: v.unit, minimum: v.minimum, maximum: v.maximum, allowedScopes: list(v.allowedScopes, x => scope(x) ? x : fail(), 4),
    requiredSelectors: strings(v.requiredSelectors), fallback: v.fallback, sourceDefault: v.sourceDefault, status: v.status, writable: v.writable, managedAt: v.managedAt,
    effectiveState: v.effectiveState, effective, lastChangedAt: v2 ? v.lastChangedAt as string | null : null, pendingChangeId: v2 ? v.pendingChangeId as string | null : null }
}
export function decodeInventory(v: unknown): Inventory {
  if (!exact(v, ['items', 'source', 'canResolve', 'canDraft', 'canApprove', 'canReject']) || !exact(v.source, ['path', 'sha256']) || !text(v.source.path) || !hash(v.source.sha256) ||
    !bool(v.canResolve) || !bool(v.canDraft) || !bool(v.canApprove) || !bool(v.canReject)) fail()
  if (!Array.isArray(v.items) || v.items.length === 0 || v.items.length > 2000) fail()
  // One definition that breaks the contract is set aside for review; it never takes the other definitions down with it.
  const items: InventoryItem[] = [], unreadable: string[] = []
  for (const [index, raw] of v.items.entries()) {
    try { items.push(item(raw)) } catch (e) {
      if (!(e instanceof ApiError)) throw e
      const key = object(raw) && parameterKey(raw.key) ? raw.key : `#${index + 1}`
      unreadable.push(key)
    }
  }
  if (items.length === 0 || new Set([...items.map(x => x.key), ...unreadable]).size !== items.length + unreadable.length) fail()
  return { items, unreadable, source: { path: v.source.path, sha256: v.source.sha256 }, canResolve: v.canResolve, canDraft: v.canDraft, canApprove: v.canApprove, canReject: v.canReject }
}

function revision(v: unknown): Revision {
  if (!exact(v, ['id', 'sequence', 'definitionVersion', 'valueMode', 'value', 'effectiveFrom', 'effectiveTo', 'reason', 'authorId', 'authoredAt', 'provenance', 'contentHash', 'state',
    'decision']) || !isGuid(v.id) || !int(v.sequence, 1) || !int(v.definitionVersion, 1) || !oneOf(v.valueMode, valueModes) || !time(v.effectiveFrom) || !orNull(v.effectiveTo, time) ||
    !text(v.reason) || !author(v.authorId) || !time(v.authoredAt) || !short(v.provenance) || !hash(v.contentHash) || !oneOf(v.state, revisionStates)) fail()
  let decision: Decision | null = null
  if (v.decision !== null) {
    const d = v.decision
    if (!exact(d, ['id', 'outcome', 'deciderId', 'decidedAt', 'selectedFrom', 'reason']) || !isGuid(d.id) || !oneOf(d.outcome, ['APPROVED', 'REJECTED', 'WITHDRAWN'] as const) || !isGuid(d.deciderId) ||
      !time(d.decidedAt) || !orNull(d.selectedFrom, time) || !text(d.reason) || (d.outcome === 'APPROVED') !== (d.selectedFrom !== null)) fail()
    decision = { id: d.id, outcome: d.outcome, deciderId: d.deciderId, decidedAt: d.decidedAt, selectedFrom: d.selectedFrom, reason: d.reason }
  }
  const value = parameterValue(v.value)
  // INHERIT never carries a value; a decided revision reports exactly its decision outcome.
  // Nobody decides an own proposal; only its author withdraws it (UXF-03).
  if ((v.valueMode === 'VALUE') !== (value !== null) || (decision !== null ? v.state !== decision.outcome : v.state === 'APPROVED' || v.state === 'REJECTED' || v.state === 'WITHDRAWN') ||
    decision !== null && (decision.outcome === 'WITHDRAWN') !== (decision.deciderId === v.authorId)) fail()
  return { id: v.id, sequence: v.sequence, definitionVersion: v.definitionVersion, valueMode: v.valueMode, value, effectiveFrom: v.effectiveFrom, effectiveTo: v.effectiveTo, reason: v.reason,
    authorId: v.authorId, authoredAt: v.authoredAt, provenance: v.provenance, contentHash: v.contentHash, state: v.state, decision }
}
function root(v: Record<string, unknown>): ChangeRoot {
  if (!isGuid(v.id) || !parameterKey(v.key) || !scope(v.scopeKind) || !isGuid(v.scopeId) || !object(v.applicability) || !int(v.revision, 1) || !int(v.version)) fail()
  const applicability: Record<string, string> = {}
  for (const [k, x] of Object.entries(v.applicability)) { if (!selectorValue(x)) fail(); applicability[k] = x }
  return { id: v.id, key: v.key, scopeKind: v.scopeKind, scopeId: v.scopeId, applicability, revision: v.revision, version: v.version }
}
const rootKeys = ['id', 'key', 'scopeKind', 'scopeId', 'applicability', 'revision', 'version'] as const
export function decodeChange(v: unknown, id?: string): Change {
  if (!exact(v, [...rootKeys, 'pendingRevisionId', 'revisions']) || !orNull(v.pendingRevisionId, isGuid)) fail()
  const base = root(v), revisions = list(v.revisions, revision, 5000), pending = v.pendingRevisionId
  if (id && base.id.toLowerCase() !== id.toLowerCase() || revisions.length === 0 ||
    revisions.filter(r => r.state === 'IN_REVIEW').length !== (pending === null ? 0 : 1) || pending !== null && revisions.find(r => r.id === pending)?.state !== 'IN_REVIEW') fail()
  return { ...base, pendingRevisionId: pending, revisions }
}
export function decodeChangePage(v: unknown): ChangePage {
  if (!exact(v, ['items', 'offset', 'limit', 'hasMore', 'asOf']) || !int(v.offset) || !int(v.limit, 1) || !bool(v.hasMore) || !time(v.asOf)) fail()
  const items = list(v.items, x => {
    if (!exact(x, [...rootKeys, 'scopeLabel', 'pending', 'current', 'scheduled']) || !orNull(x.scopeLabel, (y): y is string => text(y, 700))) fail()
    const pending = x.pending === null ? null : revision(x.pending), current = x.current === null ? null : revision(x.current), scheduled = list(x.scheduled, revision, 1000)
    if (pending && pending.state !== 'IN_REVIEW' || [...scheduled, ...current ? [current] : []].some(r => r.state !== 'APPROVED')) fail()
    return { ...root(x), scopeLabel: x.scopeLabel, pending, current, scheduled }
  }, 100)
  if (items.length > v.limit) fail()
  return { items, offset: v.offset, limit: v.limit, hasMore: v.hasMore, asOf: v.asOf }
}
// Only the registration facts that the definition list adds to the inventory (CFG-S06/S07).
export function decodeDefinitions(v: unknown): Definition[] {
  if (!object(v) || !Array.isArray(v.items)) fail()
  return list(v.items, d => {
    if (!object(d) || !parameterKey(d.key) || !int(d.definitionVersion, 1) || !short(d.ownerVerification) || !short(d.runtimeStatus)) fail()
    return { key: d.key, definitionVersion: d.definitionVersion, ownerVerification: d.ownerVerification, runtimeStatus: d.runtimeStatus }
  }, 2000)
}
const effectiveKeys = ['requestedKey', 'key', 'aliasOf', 'definitionVersion', 'mode', 'effectiveAt', 'knownAt', 'scopeKind', 'scopeId', 'status', 'valueClass', 'value', 'valueMode',
  'sourceRevisionId', 'sourceScope', 'sourceScopeId', 'sourceVersion', 'selectedFrom', 'contentHash', 'fallbackUsed', 'ownerVerification', 'positiveUseAllowed', 'reasonCodes',
  'applicabilityHash'] as const
export function decodeEffective(v: unknown, context?: Context): Effective {
  if (!exact(v, effectiveKeys) || !parameterKey(v.requestedKey) || !parameterKey(v.key) || !orNull(v.aliasOf, parameterKey) || !oneOf(v.mode, ['CURRENT', 'HISTORICAL'] as const) ||
    !time(v.effectiveAt) || !time(v.knownAt) || !scope(v.scopeKind) || !isGuid(v.scopeId) || !short(v.ownerVerification) || !orNull(v.contentHash, hash) ||
    context && (v.requestedKey !== context.key || v.scopeKind !== context.scopeKind)) fail()
  const summary = summaryOf(v)
  if (v.mode === 'HISTORICAL' && summary.positiveUseAllowed) fail()
  return { ...summary, requestedKey: v.requestedKey, key: v.key, aliasOf: v.aliasOf, mode: v.mode, effectiveAt: v.effectiveAt, knownAt: v.knownAt, scopeKind: v.scopeKind,
    scopeId: v.scopeId, ownerVerification: v.ownerVerification, contentHash: v.contentHash }
}

// The server repeats every rule below (ParameterValuePolicy); the client only stops an obviously unparsable input.
export const selectorValue = (v: unknown): v is string => typeof v === 'string' && /^[A-Za-z0-9][A-Za-z0-9._:-]{0,127}$/.test(v)
export const reasonValid = (v: string) => v.trim().length >= 10 && v.length <= 2000
export function parseInteger(raw: string, minimum: string | null, maximum: string | null): number | null {
  if (!/^-?(?:0|[1-9]\d{0,15})$/.test(raw.trim())) return null
  const value = Number(raw.trim())
  return Number.isSafeInteger(value) && (minimum === null || value >= Number(minimum)) && (maximum === null || value <= Number(maximum)) ? value : null
}
export type RevisionRef = { ownerDomain: string; objectType: string; objectId: string; revisionId: string; contentHash: string }
export const revisionRefValid = (r: RevisionRef) => /^[A-Za-z][A-Za-z0-9_.]{0,63}$/.test(r.objectType) && isGuid(r.objectId) && isGuid(r.revisionId) && hash(r.contentHash)
// Server scope order VESSEL > COMPANY > TENANT > GLOBAL: INHERIT needs an allowed, less specific scope.
export const inheritAllowed = (item: InventoryItem, kind: Scope) => item.allowedScopes.some(s => scopes.indexOf(s) > scopes.indexOf(kind))

const base64url = (value: string) => btoa(String.fromCharCode(...new TextEncoder().encode(value))).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '')
export function contextQuery(c: Context): URLSearchParams {
  const p = new URLSearchParams({ key: c.key, scopeKind: c.scopeKind })
  if (c.scopeId && c.scopeKind !== 'TENANT') p.set('scopeId', c.scopeId)
  if (Object.keys(c.applicability).length) p.set('applicability', base64url(JSON.stringify(c.applicability)))
  return p
}
export type Proposal = Context & { definitionVersion: number; expectedVersion: number; valueMode: ValueMode; value: ParameterValue; effectiveFrom: string | null; effectiveTo: string | null; reason: string
  // UXF-03: the author's own open proposal that this edited one replaces in the same transaction.
  replacesRevisionId?: string | null }
const command = (path: string, body: Record<string, unknown>): AdminCommand => ({ key: crypto.randomUUID(), path, body })
export const parameterApi = {
  inventory: async (signal: AbortSignal) => decodeInventory(await request<unknown>('parameter-inventory', signal)),
  definitions: async (signal: AbortSignal) => decodeDefinitions(await request<unknown>('parameter-definitions', signal)),
  changes: async (query: { key?: string; state?: 'PENDING' | 'SCHEDULED' | 'PLANNED' | ''; offset?: number }, signal: AbortSignal) => {
    const p = new URLSearchParams()
    if (query.key) p.set('key', query.key)
    if (query.state) p.set('state', query.state)
    if (query.offset) p.set('offset', String(query.offset))
    const s = p.toString()
    return decodeChangePage(await request<unknown>('parameter-changes' + (s ? '?' + s : ''), signal))
  },
  // Exact key + scope + selector root, or null when no value was ever proposed for this context.
  exactChange: async (context: Context, signal: AbortSignal): Promise<ChangeSummary | null> => {
    const page = decodeChangePage(await request<unknown>('parameter-changes?' + contextQuery(context).toString(), signal))
    if (page.items.length > 1 || page.items.some(i => i.key !== context.key || i.scopeKind !== context.scopeKind)) fail()
    return page.items[0] ?? null
  },
  change: async (id: string, signal: AbortSignal) => decodeChange(await request<unknown>(`parameter-changes/${id}`, signal), id),
  effective: async (context: Context, at: { effectiveAt: string; knownAt: string } | null, signal: AbortSignal) => {
    const p = contextQuery(context)
    if (at) { p.set('mode', 'HISTORICAL'); p.set('effectiveAt', at.effectiveAt); p.set('knownAt', at.knownAt) }
    return decodeEffective(await request<unknown>('effective-parameters?' + p.toString(), signal), context)
  },
  propose: (p: Proposal) => command('parameter-changes', { expectedVersion: p.expectedVersion, key: p.key, definitionVersion: p.definitionVersion, scopeKind: p.scopeKind,
    ...p.scopeKind !== 'TENANT' ? { scopeId: p.scopeId } : {}, applicability: p.applicability, valueMode: p.valueMode, ...p.valueMode === 'VALUE' ? { value: p.value } : {},
    effectiveFrom: p.effectiveFrom, effectiveTo: p.effectiveTo, reason: p.reason, ...p.replacesRevisionId ? { replacesRevisionId: p.replacesRevisionId } : {} }),
  decide: (change: ChangeRoot, revisionId: string, outcome: 'approve' | 'reject', reason: string) =>
    command(`parameter-changes/${change.id}/commands/${outcome}`, { expectedVersion: change.version, revisionId, reason }),
  // UXF-03: the author takes back an own open proposal (recorded as WITHDRAWN; nothing is deleted).
  withdraw: (change: Pick<ChangeRoot, 'id' | 'version'>, revisionId: string, reason: string) =>
    command(`parameter-changes/${change.id}/commands/withdraw`, { expectedVersion: change.version, revisionId, reason }),
}

// Sends one parameter command; the server's fieldErrors ({path, code}) are kept for inline display.
export async function sendParameter(c: AdminCommand, csrf: string, signal: AbortSignal): Promise<unknown> {
  const response = await fetch(`/api/v1/${c.path}`, { credentials: 'same-origin', signal, method: 'POST',
    headers: { Accept: 'application/json', 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': c.key }, body: JSON.stringify(c.body) })
  let body: unknown = null
  try { body = await response.json() } catch { /* Proxy errors need not be JSON. */ }
  if (!response.ok) {
    const f = object(body) ? body : {}, errors: Record<string, string[]> = {}
    if (Array.isArray(f.fieldErrors)) for (const e of f.fieldErrors) if (object(e) && typeof e.path === 'string' && typeof e.code === 'string') {
      const field = e.path.replace(/^\//, ''); errors[field] = [...errors[field] ?? [], e.code]
    }
    throw new ApiError(response.status, typeof f.code === 'string' ? f.code : 'request_failed', errors, typeof f.correlationId === 'string' ? f.correlationId : undefined)
  }
  if (!object(body) || !isGuid(body.changeId) || !isGuid(body.revisionId) || !oneOf(body.state, revisionStates)) fail()
  return body
}
