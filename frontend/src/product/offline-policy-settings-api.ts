import { ApiError, request } from './api'
import { command } from './config-reports-api'
import { isGuid } from './identifiers'
import { timestamp } from './date-validation'

// OFF-09 (docs/analysis/rad-001-002-gap-20261213.md OFF-09): offline policies as a customer setting. Closed client contract of
// GET /api/v1/offline-policy-settings: an unknown module, state or source, a missing member or an out-of-range number is a contract
// failure (502), never coerced. The server decides what is effective (most restrictive of operator configuration and the APPROVED
// tenant row); the screen only shows it and never computes "enabled" itself.
export const offlinePolicyModules = ['crew-watch', 'tug-plan', 'daily-logs', 'work-order', 'certificate-renewal', 'safety-event', 'tug-operations',
  'certificate-snapshot', 'document-shelf', 'permit-to-work', 'risk-assessment'] as const
export type OfflinePolicyModule = typeof offlinePolicyModules[number]
export const offlinePolicyStates = ['PROPOSED', 'APPROVED', 'SUPERSEDED', 'REJECTED', 'WITHDRAWN'] as const
export type OfflinePolicyState = typeof offlinePolicyStates[number]
export type OfflinePolicyDecision = 'APPROVE' | 'REJECT' | 'WITHDRAW'
export const hardMaxLeaseSeconds = 86400
export const minLeaseSeconds = 60

// allowCompletionRequest (work order only): false restricts the operator's completion-request opt-in; null leaves it (never loosens).
// classificationReference is informational: recorded with the setting, it never selects or changes the operator field classification.
export type OfflineModuleSetting = Readonly<{ module: OfflinePolicyModule; enabled: boolean; leaseSeconds: number | null; quota: number | null; classificationReference: string | null
  allowCompletionRequest: boolean | null }>
export const completionModule: OfflinePolicyModule = 'work-order'
export type OfflinePolicyModuleRow = Readonly<{
  module: OfflinePolicyModule; operatorAvailable: boolean; operatorLeaseSeconds: number | null; operatorQuota: number | null; maxLeaseSeconds: number
  minQuota: number | null; maxQuota: number | null; approved: OfflineModuleSetting | null; effectiveEnabled: boolean; effectiveLeaseSeconds: number | null
  effectiveQuota: number | null; source: 'OPERATOR' | 'TENANT_SETTING'
  operatorAllowCompletionRequest: boolean | null; effectiveAllowCompletionRequest: boolean | null
}>
export type OfflinePolicyRevision = Readonly<{
  // UNREADABLE: the stored content cannot be read (modules null); it enables nothing and cannot be decided.
  id: string; revision: number; version: number; state: OfflinePolicyState; contentState: 'READABLE' | 'UNREADABLE'; modules: readonly OfflineModuleSetting[] | null
  hash: string; proposalReason: string
  proposedAt: string; proposedByMe: boolean; decidedAt: string | null; decisionReason: string | null; decidedByMe: boolean; supersededAt: string | null
  provenance: string; canApprove: boolean; canReject: boolean; canWithdraw: boolean; approveBlockedReason: string | null
}>
export type OfflinePolicySettings = Readonly<{
  modules: readonly OfflinePolicyModuleRow[]; approved: OfflinePolicyRevision | null; pending: OfflinePolicyRevision | null
  history: readonly OfflinePolicyRevision[]; canPropose: boolean; canApprove: boolean; serverTime: string
}>

const object = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const exact = (v: Record<string, unknown>, keys: readonly string[]) => Object.keys(v).length === keys.length && keys.every(k => Object.hasOwn(v, k))
function fail(): never { throw new ApiError(502, 'invalid_contract') }
const int = (v: unknown, min: number, max: number): number => typeof v === 'number' && Number.isSafeInteger(v) && v >= min && v <= max ? v : fail()
const optInt = (v: unknown, min: number, max: number): number | null => v === null ? null : int(v, min, max)
const bool = (v: unknown): boolean => typeof v === 'boolean' ? v : fail()
const text = (v: unknown, max = 1000): string => typeof v === 'string' && v.length <= max ? v : fail()
const optText = (v: unknown, max = 1000): string | null => v === null ? null : text(v, max)
const time = (v: unknown): string => typeof v === 'string' && timestamp(v) ? v : fail()
const optTime = (v: unknown): string | null => v === null ? null : time(v)
const moduleKey = (v: unknown): OfflinePolicyModule => (offlinePolicyModules as readonly unknown[]).includes(v) ? v as OfflinePolicyModule : fail()

function decodeSetting(v: unknown): OfflineModuleSetting {
  if (!object(v) || !exact(v, ['module', 'enabled', 'leaseSeconds', 'quota', 'classificationReference', 'allowCompletionRequest'])) fail()
  const module = moduleKey(v.module), allowCompletionRequest = v.allowCompletionRequest === null ? null : bool(v.allowCompletionRequest)
  if (allowCompletionRequest !== null && module !== completionModule) fail()
  return { module, enabled: bool(v.enabled), leaseSeconds: optInt(v.leaseSeconds, minLeaseSeconds, hardMaxLeaseSeconds),
    quota: optInt(v.quota, 1, 512), classificationReference: optText(v.classificationReference, 256), allowCompletionRequest }
}
function decodeRow(v: unknown, index: number): OfflinePolicyModuleRow {
  if (!object(v) || !exact(v, ['module', 'operatorAvailable', 'operatorLeaseSeconds', 'operatorQuota', 'maxLeaseSeconds', 'minQuota', 'maxQuota', 'approved',
    'effectiveEnabled', 'effectiveLeaseSeconds', 'effectiveQuota', 'source', 'operatorAllowCompletionRequest', 'effectiveAllowCompletionRequest']) ||
    v.module !== offlinePolicyModules[index]) fail()
  const operatorCompletion = v.operatorAllowCompletionRequest === null ? null : bool(v.operatorAllowCompletionRequest)
  const effectiveCompletion = v.effectiveAllowCompletionRequest === null ? null : bool(v.effectiveAllowCompletionRequest)
  // Completion requests exist only for the work order module and are never effective beyond the operator opt-in.
  if ((operatorCompletion === null) !== (offlinePolicyModules[index] !== completionModule) || (operatorCompletion === null) !== (effectiveCompletion === null) ||
    effectiveCompletion && !operatorCompletion) fail()
  const effectiveEnabled = bool(v.effectiveEnabled), operatorAvailable = bool(v.operatorAvailable)
  // Never shown as open when the operator has closed it (the server is the source; this only refuses an impossible reply).
  if (effectiveEnabled && !operatorAvailable) fail()
  const effectiveLease = optInt(v.effectiveLeaseSeconds, minLeaseSeconds, hardMaxLeaseSeconds)
  if (effectiveEnabled !== (effectiveLease !== null)) fail()
  if (v.source !== 'OPERATOR' && v.source !== 'TENANT_SETTING') fail()
  return { module: offlinePolicyModules[index], operatorAvailable, operatorLeaseSeconds: optInt(v.operatorLeaseSeconds, 1, hardMaxLeaseSeconds * 30),
    operatorQuota: optInt(v.operatorQuota, 1, 512), maxLeaseSeconds: int(v.maxLeaseSeconds, minLeaseSeconds, hardMaxLeaseSeconds), minQuota: optInt(v.minQuota, 1, 512),
    maxQuota: optInt(v.maxQuota, 1, 512), approved: v.approved === null ? null : decodeSetting(v.approved), effectiveEnabled,
    effectiveLeaseSeconds: effectiveLease, effectiveQuota: optInt(v.effectiveQuota, 1, 512), source: v.source,
    operatorAllowCompletionRequest: operatorCompletion, effectiveAllowCompletionRequest: effectiveCompletion }
}
export function decodeOfflinePolicyRevision(v: unknown): OfflinePolicyRevision {
  if (!object(v) || !exact(v, ['id', 'revision', 'version', 'state', 'contentState', 'content', 'hash', 'proposalReason', 'proposedAt', 'proposedByMe', 'decidedAt', 'decisionReason',
    'decidedByMe', 'supersededAt', 'provenance', 'canApprove', 'canReject', 'canWithdraw', 'approveBlockedReason'])) fail()
  if (typeof v.id !== 'string' || !isGuid(v.id) || !(offlinePolicyStates as readonly unknown[]).includes(v.state) || typeof v.hash !== 'string' || !/^[0-9a-f]{64}$/.test(v.hash)) fail()
  const unreadable = v.contentState === 'UNREADABLE'
  if (!unreadable && v.contentState !== 'READABLE') fail()
  if (unreadable ? v.content !== null : !object(v.content) || !exact(v.content, ['modules']) || !Array.isArray(v.content.modules)) fail()
  const state = v.state as OfflinePolicyState
  // An unreadable revision is never decidable, whatever the reply claims.
  const decidable = state === 'PROPOSED' && !unreadable
  const decidedAt = optTime(v.decidedAt)
  // A decided revision always names its decision time; an open proposal never does.
  if ((state === 'PROPOSED') !== (decidedAt === null)) fail()
  return { id: v.id, revision: int(v.revision, 1, Number.MAX_SAFE_INTEGER), version: int(v.version, 0, 0xffffffff), state, contentState: unreadable ? 'UNREADABLE' : 'READABLE',
    modules: unreadable ? null : ((v.content as { modules: unknown[] }).modules).map(decodeSetting), hash: v.hash, proposalReason: text(v.proposalReason), proposedAt: time(v.proposedAt),
    proposedByMe: bool(v.proposedByMe), decidedAt, decisionReason: optText(v.decisionReason), decidedByMe: bool(v.decidedByMe), supersededAt: optTime(v.supersededAt),
    provenance: text(v.provenance, 32), canApprove: bool(v.canApprove) && decidable, canReject: bool(v.canReject) && decidable,
    canWithdraw: bool(v.canWithdraw) && decidable, approveBlockedReason: optText(v.approveBlockedReason, 64) }
}
export function decodeOfflinePolicySettings(v: unknown): OfflinePolicySettings {
  if (!object(v) || !exact(v, ['modules', 'approved', 'pending', 'history', 'canPropose', 'canApprove', 'serverTime']) || !Array.isArray(v.modules) ||
    v.modules.length !== offlinePolicyModules.length || !Array.isArray(v.history) || v.history.length > 20) fail()
  const approved = v.approved === null ? null : decodeOfflinePolicyRevision(v.approved)
  const pending = v.pending === null ? null : decodeOfflinePolicyRevision(v.pending)
  if (approved && approved.state !== 'APPROVED' || pending && pending.state !== 'PROPOSED') fail()
  return { modules: (v.modules as unknown[]).map(decodeRow), approved, pending, history: (v.history as unknown[]).map(decodeOfflinePolicyRevision),
    canPropose: bool(v.canPropose), canApprove: bool(v.canApprove), serverTime: time(v.serverTime) }
}

export const loadOfflinePolicySettings = async (signal: AbortSignal) => decodeOfflinePolicySettings(await request<unknown>('offline-policy-settings', signal))
export const proposeOfflinePolicy = (body: { id: string; expectedApprovedVersion: number | null; content: { modules: OfflineModuleSetting[] }; reason: string }, csrf: string, key: string) =>
  command('offline-policy-settings', 'POST', body, csrf, key, decodeOfflinePolicyRevision)
export const decideOfflinePolicy = (id: string, body: { expectedVersion: number; contentHash: string; decision: OfflinePolicyDecision; reason: string }, csrf: string, key: string) => {
  if (!isGuid(id)) throw new ApiError(400, 'invalid_context')
  return command(`offline-policy-settings/${id}/decision`, 'POST', body, csrf, key, decodeOfflinePolicyRevision)
}

/** Draft table for a proposal: the approved rows when they exist, otherwise every module closed (an explicit choice is required to open one). */
export function proposalDraft(settings: OfflinePolicySettings): OfflineModuleSetting[] {
  return offlinePolicyModules.map(module => settings.approved?.modules?.find(m => m.module === module)
    ?? { module, enabled: false, leaseSeconds: null, quota: null, classificationReference: null, allowCompletionRequest: null })
}

/** Client-side mirror of the server's proposal rules (the server re-checks everything). Keys are the server's error paths. */
export function proposalErrors(rows: readonly OfflineModuleSetting[], catalog: readonly OfflinePolicyModuleRow[], reason: string): Record<string, string> {
  const errors: Record<string, string> = {}
  rows.forEach((row, i) => {
    const info = catalog.find(c => c.module === row.module)
    if (row.leaseSeconds !== null && (!Number.isSafeInteger(row.leaseSeconds) || row.leaseSeconds < minLeaseSeconds || row.leaseSeconds > (info?.maxLeaseSeconds ?? hardMaxLeaseSeconds)))
      errors[`modules[${i}].leaseSeconds`] = 'out_of_range'
    if (row.quota !== null) {
      if (info?.minQuota == null || info.maxQuota == null) errors[`modules[${i}].quota`] = 'not_allowed'
      else if (!Number.isSafeInteger(row.quota) || row.quota < info.minQuota || row.quota > info.maxQuota) errors[`modules[${i}].quota`] = 'out_of_range'
    }
    if (row.allowCompletionRequest !== null && row.module !== completionModule) errors[`modules[${i}].allowCompletionRequest`] = 'not_allowed'
    const ref = row.classificationReference
    if (ref !== null && (ref.trim() === '' || ref.length > 256 || /\p{Cc}/u.test(ref))) errors[`modules[${i}].classificationReference`] = 'invalid_text'
    else if (row.enabled && ref === null) errors[`modules[${i}].classificationReference`] = 'required'
  })
  if (reason.trim().length < 10 || reason.length > 1000) errors.reason = 'invalid_reason'
  return errors
}

export type OfflinePolicyField = 'enabled' | 'leaseSeconds' | 'quota' | 'classificationReference' | 'allowCompletionRequest'
export type OfflinePolicyDiffRow = Readonly<{ module: OfflinePolicyModule; field: OfflinePolicyField; approved: OfflineModuleSetting[OfflinePolicyField]
  proposed: OfflineModuleSetting[OfflinePolicyField] }>
const diffFields: readonly OfflinePolicyField[] = ['enabled', 'leaseSeconds', 'quota', 'classificationReference', 'allowCompletionRequest']
/** Every module field the proposal changes compared with the approved revision (nothing hidden). The caller shows the full proposed
 *  table instead when there is no readable approved revision (the operator configuration applies today). */
export function proposalDiff(proposed: readonly OfflineModuleSetting[], approved: readonly OfflineModuleSetting[]): OfflinePolicyDiffRow[] {
  return offlinePolicyModules.flatMap(module => {
    const next = proposed.find(m => m.module === module), before = approved.find(m => m.module === module)
    if (!next) return []
    return diffFields.filter(f => (before?.[f] ?? null) !== next[f]).map(field => ({ module, field, approved: before?.[field] ?? null, proposed: next[field] }))
  })
}
