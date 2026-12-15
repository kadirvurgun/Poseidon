import { ApiError, request } from './api'
import { isGuid } from './identifiers'
import { timestamp } from './date-validation'

// DEV-035 / T-S4-003: strict consumer of GET /api/v1/sync/conflicts (SyncConflictCenterEndpoints).
// The index carries command metadata only; captured/server values are read from each owning
// source's protected conflict detail. An extra member, a value field or a foreign vessel is a
// contract breach, never ignored.
// OFF-08: safetyEvent is a create-only offline source (CreateOnly): it never produces a material conflict row.
export type SyncConflictSource = 'crewAssignment' | 'tugPlan' | 'dailyRecord' | 'workOrderEvidence' | 'tugOperations' | 'certificateRenewal' | 'permitToWork' | 'riskAssessment' | 'safetyEvent'
export type SyncConflictSourceState = 'Included' | 'Partial' | 'NotPermitted' | 'CreateOnly'
export type SyncConflictState = 'Open' | 'Superseded' | 'Resolved'
export type SyncConflictItem = {
  source: SyncConflictSource; resourceId: string; resourceKind: string | null; enrollmentId: string; commandId: string
  baseVersion: number; serverVersionAtConflict: number; capturedAt: string | null; receivedAt: string; state: SyncConflictState
  resolutionCommandId: string | null; resolutionResult: string | null
}
export type SyncConflictPage = {
  vesselId: string; readAt: string; sources: { source: SyncConflictSource; state: SyncConflictSourceState }[]
  items: SyncConflictItem[]; offset: number; hasMore: boolean
}
// OFF-08 (RAD-002-AC2): value-free reviewer row of GET /api/v1/sync/conflicts/review. No captured/server value, version,
// enrollment or resolution payload: values open only in the owning source's protected detail, under its own rights.
export type SyncConflictActorNameState = 'Visible' | 'NotRecorded' | 'Restricted' | 'Unavailable' | 'NotLinked'
export type SyncConflictReviewItem = {
  source: SyncConflictSource; resourceId: string; resourceKind: string | null; commandId: string; actorId: string
  actorName: string | null; actorNameState: SyncConflictActorNameState; capturedAt: string | null; receivedAt: string; state: SyncConflictState
}
export type SyncConflictReviewPage = {
  vesselId: string; readAt: string; state: SyncConflictState; sources: { source: SyncConflictSource; state: SyncConflictSourceState }[]
  items: SyncConflictReviewItem[]; offset: number; hasMore: boolean
}
export const conflictStates: readonly SyncConflictState[] = ['Open', 'Superseded', 'Resolved']
export const conflictPageSize = 25
const sources: readonly string[] = ['crewAssignment', 'tugPlan', 'dailyRecord', 'workOrderEvidence', 'tugOperations', 'certificateRenewal', 'permitToWork', 'riskAssessment', 'safetyEvent']
// A conflict row can come only from a source that edits an existing server record (never the create-only safetyEvent).
const rowSources: readonly string[] = sources.filter(source => source !== 'safetyEvent')
const nameStates: readonly string[] = ['Visible', 'NotRecorded', 'Restricted', 'Unavailable', 'NotLinked']
// S10 WP-B DEV-092: tug operation captures carry their closed operation code; a create capture has base version 0.
const tugOperations: readonly string[] = ['tug.briefing.ack.v1', 'tug.execution.event.v1', 'tug.daily.entry.v1']
// OFF-05 (RAD-001-AC2): an offline permit-to-work capture carries its closed operation code; a create never conflicts.
export const permitOfflineOperations: readonly string[] = ['permit-to-work.draft.edit.v1', 'permit-to-work.gas.capture.v1', 'permit-to-work.isolation.capture.v1']
// OFF-06 (RAD-001-AC3): an offline risk assessment conflict is always a draft edit (a create never conflicts).
export const riskOfflineConflictOperations: readonly string[] = ['risk-assessment.draft.edit.v1']
// OFF-07 QA: a work order conflict carries its closed operation code (evidence capture or completion request), value-free.
export const workOrderOfflineOperations: readonly string[] = ['work-order.execution-evidence.v1', 'work-order.completion-request.v1']
const object = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const exact = (v: unknown, keys: string[]): v is Record<string, unknown> => object(v) && Object.keys(v).length === keys.length && keys.every(k => Object.hasOwn(v, k))
const version = (v: unknown) => typeof v === 'number' && Number.isSafeInteger(v) && v >= 1 && v <= 4294967295
const fail = (): never => { throw new ApiError(502, 'invalid_conflict_center_contract') }

function kindValid(source: string, kind: unknown): boolean {
  return source === 'dailyRecord' ? typeof kind === 'string' && ['Noon', 'Deck', 'Engine'].includes(kind)
    : source === 'tugOperations' ? typeof kind === 'string' && tugOperations.includes(kind)
    : source === 'permitToWork' ? typeof kind === 'string' && permitOfflineOperations.includes(kind)
    : source === 'riskAssessment' ? typeof kind === 'string' && riskOfflineConflictOperations.includes(kind)
    : source === 'workOrderEvidence' ? typeof kind === 'string' && workOrderOfflineOperations.includes(kind) : kind === null
}
// CreateOnly is reserved for the create-only safetyEvent source; every other source is Included, Partial or NotPermitted.
const sourceStatesValid = (value: unknown[]) => value.length === sources.length && value.every((s, i) => exact(s, ['source', 'state']) && s.source === sources[i] &&
  typeof s.state === 'string' && (s.source === 'safetyEvent' ? ['CreateOnly', 'NotPermitted'] : ['Included', 'Partial', 'NotPermitted']).includes(s.state))

function decodeItem(v: unknown): SyncConflictItem {
  if (!exact(v, ['source', 'resourceId', 'resourceKind', 'enrollmentId', 'commandId', 'baseVersion', 'serverVersionAtConflict',
    'capturedAt', 'receivedAt', 'state', 'resolutionCommandId', 'resolutionResult']) ||
    typeof v.source !== 'string' || !rowSources.includes(v.source) || !isGuid(v.resourceId) || !isGuid(v.enrollmentId) || !isGuid(v.commandId) ||
    !kindValid(v.source, v.resourceKind) ||
    (v.source === 'tugOperations' ? !Number.isSafeInteger(v.baseVersion) || (v.baseVersion as number) < 0 || (v.baseVersion as number) > 4294967295 ||
      !Number.isSafeInteger(v.serverVersionAtConflict) || (v.serverVersionAtConflict as number) < 0 || (v.serverVersionAtConflict as number) > 4294967295
      : !version(v.baseVersion) || !version(v.serverVersionAtConflict)) ||
    v.capturedAt !== null && !timestamp(v.capturedAt) || !timestamp(v.receivedAt) ||
    typeof v.state !== 'string' || !['Open', 'Superseded', 'Resolved'].includes(v.state)) return fail()
  // Open has no successor; Superseded only by a new MaterialConflict; Resolved only by a non-conflict outcome.
  if (v.state === 'Open' ? v.resolutionCommandId !== null || v.resolutionResult !== null
    : !isGuid(v.resolutionCommandId) || v.resolutionCommandId === v.commandId || typeof v.resolutionResult !== 'string' ||
      (v.state === 'Superseded' ? v.resolutionResult !== 'MaterialConflict'
        // OFF-07: a work order completion conflict resolved by a new request against the current record (pending review).
        : !['Committed', 'ServerRetained'].includes(v.resolutionResult) && !(v.source === 'workOrderEvidence' && v.resolutionResult === 'CompletionRequested'))) return fail()
  return v as SyncConflictItem
}

export function decodeSyncConflictPage(value: unknown, vessel: string, offset: number): SyncConflictPage {
  if (!isGuid(vessel) || !exact(value, ['vesselId', 'readAt', 'sources', 'items', 'offset', 'hasMore']) || value.vesselId !== vessel ||
    !timestamp(value.readAt) || value.offset !== offset || typeof value.hasMore !== 'boolean' ||
    !Array.isArray(value.sources) || !sourceStatesValid(value.sources) ||
    !Array.isArray(value.items) || value.items.length > conflictPageSize) return fail()
  const items = (value.items as unknown[]).map(decodeItem)
  const page = value.sources as SyncConflictPage['sources']
  if (new Set(items.map(i => `${i.enrollmentId}/${i.commandId}`)).size !== items.length ||
    items.some(i => page.find(s => s.source === i.source)?.state === 'NotPermitted')) return fail()
  return { ...(value as SyncConflictPage), items }
}

export async function loadSyncConflicts(vessel: string, offset: number, signal: AbortSignal): Promise<SyncConflictPage> {
  if (!isGuid(vessel) || !Number.isSafeInteger(offset) || offset < 0 || offset > 1000 || offset % conflictPageSize !== 0) throw new ApiError(400, 'invalid_conflict_center_context')
  const query = `vesselId=${encodeURIComponent(vessel)}${offset ? `&offset=${offset}` : ''}`
  return decodeSyncConflictPage(await request<unknown>(`sync/conflicts?${query}`, signal), vessel, offset)
}

function decodeReviewItem(v: unknown, state: SyncConflictState): SyncConflictReviewItem {
  if (!exact(v, ['source', 'resourceId', 'resourceKind', 'commandId', 'actorId', 'actorName', 'actorNameState', 'capturedAt', 'receivedAt', 'state']) ||
    typeof v.source !== 'string' || !rowSources.includes(v.source) || !isGuid(v.resourceId) || !isGuid(v.commandId) || !isGuid(v.actorId) ||
    !kindValid(v.source, v.resourceKind) || typeof v.actorNameState !== 'string' || !nameStates.includes(v.actorNameState) ||
    // A name only when the server says it is visible; never a name beside Restricted/Unavailable.
    (v.actorNameState === 'Visible' ? typeof v.actorName !== 'string' || !v.actorName.trim() || v.actorName.length > 200 : v.actorName !== null) ||
    v.capturedAt !== null && !timestamp(v.capturedAt) || !timestamp(v.receivedAt) || v.state !== state) return fail()
  return v as SyncConflictReviewItem
}

export function decodeSyncConflictReviewPage(value: unknown, vessel: string, state: SyncConflictState, offset: number): SyncConflictReviewPage {
  if (!isGuid(vessel) || !exact(value, ['vesselId', 'readAt', 'state', 'sources', 'items', 'offset', 'hasMore']) || value.vesselId !== vessel ||
    value.state !== state || !timestamp(value.readAt) || value.offset !== offset || typeof value.hasMore !== 'boolean' ||
    !Array.isArray(value.sources) || !sourceStatesValid(value.sources) || !Array.isArray(value.items) || value.items.length > conflictPageSize) return fail()
  const items = (value.items as unknown[]).map(item => decodeReviewItem(item, state))
  const page = value.sources as SyncConflictReviewPage['sources']
  if (new Set(items.map(i => `${i.source}/${i.commandId}`)).size !== items.length ||
    items.some(i => page.find(s => s.source === i.source)?.state === 'NotPermitted')) return fail()
  return { ...(value as SyncConflictReviewPage), items }
}

/** OFF-08 reviewer list (sync.conflict.review): every actor's conflicts of one vessel in one state, value-free. */
export async function loadSyncConflictReview(vessel: string, state: SyncConflictState, offset: number, signal: AbortSignal): Promise<SyncConflictReviewPage> {
  if (!isGuid(vessel) || !conflictStates.includes(state) || !Number.isSafeInteger(offset) || offset < 0 || offset > 1000 || offset % conflictPageSize !== 0)
    throw new ApiError(400, 'invalid_conflict_center_context')
  const query = `vesselId=${encodeURIComponent(vessel)}&state=${state}${offset ? `&offset=${offset}` : ''}`
  return decodeSyncConflictReviewPage(await request<unknown>(`sync/conflicts/review?${query}`, signal), vessel, state, offset)
}

// OFF-08 QA (badge/list scope): GET /api/v1/sync/conflicts/scope. canReview is the server capability for the reviewer list;
// basis says whose open conflicts are counted (the shell badge rule); vessels are the caller's scoped vessels with open
// conflicts (count 1..100, 100 shown as "99+"), most first. Counts only: no record, actor or value.
export type SyncConflictScopeVessel = { vesselId: string; openCount: number }
export type SyncConflictScope = { readAt: string; canReview: boolean; basis: 'Own' | 'AllActors'; vessels: SyncConflictScopeVessel[]; hasMore: boolean }
export const conflictScopeVesselCap = 50
export function decodeSyncConflictScope(value: unknown): SyncConflictScope {
  if (!exact(value, ['readAt', 'canReview', 'basis', 'vessels', 'hasMore']) || !timestamp(value.readAt) || typeof value.canReview !== 'boolean' ||
    value.basis !== (value.canReview ? 'AllActors' : 'Own') || typeof value.hasMore !== 'boolean' || !Array.isArray(value.vessels) ||
    value.vessels.length > conflictScopeVesselCap || value.hasMore && value.vessels.length !== conflictScopeVesselCap) return fail()
  const vessels = (value.vessels as unknown[]).map(v => exact(v, ['vesselId', 'openCount']) && isGuid(v.vesselId) && Number.isSafeInteger(v.openCount) &&
    (v.openCount as number) >= 1 && (v.openCount as number) <= 100 ? { vesselId: (v.vesselId as string).toLowerCase(), openCount: v.openCount as number } : fail())
  if (new Set(vessels.map(v => v.vesselId)).size !== vessels.length || vessels.some((v, i) => i > 0 && v.openCount > vessels[i - 1].openCount)) return fail()
  return { readAt: value.readAt as string, canReview: value.canReview as boolean, basis: value.basis as SyncConflictScope['basis'], vessels, hasMore: value.hasMore as boolean }
}
export async function loadSyncConflictScope(signal: AbortSignal): Promise<SyncConflictScope> {
  return decodeSyncConflictScope(await request<unknown>('sync/conflicts/scope', signal))
}
