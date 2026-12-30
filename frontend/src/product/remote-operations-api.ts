import { ApiError, request } from './api'
import type { components } from '../generated/api'
import { isGuid } from './identifiers'

// RAD-008-S1 (docs/analysis/rad-008-remote-operations-20261230.md §3, §6): the remote operation profile (four eyes), the append-only operation
// event log and the intervention queue of one vessel. POSEIDON records and queues; it never sends anything to a vessel or a remote operation
// centre. Closed wire decoding: a state, type, origin or trigger outside the closed vocabularies is refused rather than rendered, and a
// LINK_RESTORED / ALARM_CLEARED_BY_SOURCE event is only ever a note on an intervention (it cannot carry the closure of one).
type S = components['schemas']
export type RemoteOverview = S['RemoteOperationOverview']
export type RemoteProfile = S['RemoteOperationProfileDto']
export type RemoteEvent = S['RemoteOperationEventDto']
export type Intervention = S['RemoteOperationInterventionDto']
export type InterventionOutcome = S['RemoteOperationInterventionOutcome']
export type ProfileDraft = S['RemoteOperationProfileDraftCommand']
export type EventCommand = S['RemoteOperationEventCommand']
export type InterventionOpen = S['RemoteOperationInterventionOpenCommand']
export type InterventionNotice = S['RemoteInterventionNoticeDto']
export type RoleOption = S['RemoteOperationRoleOption']

export const overviewStates = ['NOT_CONFIGURED', 'PENDING_APPROVAL', 'ACTIVE'] as const
export const profileStates = ['DRAFT', 'ACTIVE', 'SUPERSEDED', 'DISCARDED', 'RETIRED'] as const
// CONFIGURATION: approved -> ACTIVE; RETIREMENT: approved -> RETIRED (the feature is switched off again, four eyes as well).
export const profileKinds = ['CONFIGURATION', 'RETIREMENT'] as const
export const eventTypes = ['MODE_CHANGE', 'CONTROL_HANDOVER', 'LINK_LOST', 'LINK_RESTORED', 'ALARM_RAISED', 'ALARM_CLEARED_BY_SOURCE', 'OPERATOR_NOTE'] as const
export const personEventTypes = ['OPERATOR_NOTE', 'MODE_CHANGE', 'CONTROL_HANDOVER'] as const
export const openingTypes = ['LINK_LOST', 'ALARM_RAISED'] as const
export const origins = ['INTEGRATION', 'PERSON'] as const
export const interventionStates = ['OPEN', 'CLAIMED', 'RESOLVED', 'HANDED_OVER'] as const
export const triggers = ['RULE', 'PERSON'] as const
export const remoteProvenance = 'UserDeclaredUnverified'
// RAD-008-S2: who was told about an intervention (closed codes and a count, never names). NO_RECIPIENT: nobody could be told yet - never "all fine".
export const noticeKinds = ['OVERDUE', 'ESCALATION'] as const
export const noticeStates = ['RAISED', 'NO_RECIPIENT'] as const
export const targetKinds = ['ROLE', 'PERSON'] as const
// Events a source sends when its situation went away: shown as a note on the intervention, never as its closure.
export const sourceNoteTypes: readonly string[] = ['LINK_RESTORED', 'ALARM_CLEARED_BY_SOURCE']
// Event types that carry a subject code (the new mode, the new controlling station, the alarm class).
export const subjectTypes: readonly string[] = ['MODE_CHANGE', 'CONTROL_HANDOVER', 'ALARM_RAISED']
// The server limits (RemoteOperationPolicy) the forms check before sending; the note limit comes from the overview.
export const limits = { code: 64, text: 120, contact: 200, summary: 200, reason: 1000, actionTaken: 2000, recipient: 200, alarmClasses: 20, minMinutes: 1, maxMinutes: 1440, maxDelay: 1440 } as const
// The same code rule as the server (RemoteOperationPolicy.Code): letters, digits and _ . : - only, never starting with a separator.
export const isRemoteCode = (v: string) => v.length > 0 && v.length <= limits.code && /^[A-Za-z0-9][A-Za-z0-9_.:-]*$/.test(v)
export const live = (state: string) => state === 'OPEN' || state === 'CLAIMED'

const object = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const invalid = (): never => { throw new ApiError(502, 'invalid_remote_operations_contract') }
const oneOf = (value: unknown, values: readonly string[]) => typeof value === 'string' && values.includes(value)
const text = (v: unknown) => v === null || typeof v === 'string'
const time = (v: unknown) => typeof v === 'string' && !Number.isNaN(Date.parse(v))
const optionalTime = (v: unknown) => v === null || time(v)
const optionalGuid = (v: unknown) => v === null || isGuid(v)
const integer = (v: unknown) => typeof v === 'number' && Number.isSafeInteger(v)
const codes = (v: unknown, values?: readonly string[]) => Array.isArray(v) && v.every(x => typeof x === 'string' && (!values || values.includes(x)))

export function decodeProfile(v: unknown, vessel?: string): RemoteProfile {
  if (!object(v) || !isGuid(v.id) || !isGuid(v.vesselId) || (vessel && v.vesselId !== vessel) || !integer(v.revision) || !oneOf(v.state, profileStates) || !oneOf(v.kind, profileKinds) ||
    typeof v.autonomyClass !== 'string' || !text(v.rocName) || !text(v.rocIdentifier) || !text(v.rocContact) || !codes(v.openOn, openingTypes) || !codes(v.alarmClasses) ||
    !integer(v.responseMinutes) || !isGuid(v.draftedBy) || !time(v.draftedAt) || !optionalGuid(v.approvedBy) || !optionalTime(v.approvedAt) || !integer(v.version) ||
    v.provenance !== remoteProvenance || !integer(v.openDelayMinutes) || (v.openDelayMinutes as number) < 0 || (v.openDelayMinutes as number) > limits.maxDelay ||
    !(v.overdueTargetRoleId === undefined || optionalGuid(v.overdueTargetRoleId))) return invalid()
  // RAD-008-S2: the delay belongs to the LINK_LOST rule.
  if ((v.openDelayMinutes as number) > 0 && !(v.openOn as string[]).includes('LINK_LOST')) return invalid()
  // Only an approved revision (ACTIVE, SUPERSEDED by a later one, or RETIRED) names its approver; ACTIVE is a configuration, RETIRED a retirement.
  if ((v.state === 'ACTIVE' || v.state === 'SUPERSEDED' || v.state === 'RETIRED') !== (v.approvedBy !== null)) return invalid()
  if ((v.state === 'ACTIVE' && v.kind !== 'CONFIGURATION') || (v.state === 'RETIRED' && v.kind !== 'RETIREMENT')) return invalid()
  return v as unknown as RemoteProfile
}
export function decodeEvent(v: unknown, vessel?: string): RemoteEvent {
  if (!object(v) || !isGuid(v.id) || !isGuid(v.vesselId) || (vessel && v.vesselId !== vessel) || !oneOf(v.type, eventTypes) || !oneOf(v.origin, origins) ||
    !text(v.source) || !text(v.externalId) || !text(v.subjectCode) || !text(v.note) || !time(v.sourceTime) || !time(v.receivedAt) || !isGuid(v.recordedBy) ||
    !optionalGuid(v.interventionId) || !optionalGuid(v.openedInterventionId) || !(v.opensAt === undefined || optionalTime(v.opensAt))) return invalid()
  // Only a connected system's LINK_LOST that opened nothing and is on nothing waits for a delayed opening.
  if (v.opensAt != null && (v.type !== 'LINK_LOST' || v.origin !== 'INTEGRATION' || v.interventionId !== null || v.openedInterventionId !== null)) return invalid()
  // A person writes notes and declared changes only; a connected system names its source and never writes a person's note.
  if (v.origin === 'PERSON' ? !personEventTypes.includes(v.type as never) || v.source !== null : v.type === 'OPERATOR_NOTE' || v.source === null) return invalid()
  // A restored link or a cleared alarm never opens an intervention.
  if (sourceNoteTypes.includes(v.type as string) && v.openedInterventionId !== null) return invalid()
  return v as unknown as RemoteEvent
}
export function decodeNotice(v: unknown): InterventionNotice {
  if (!object(v) || !oneOf(v.kind, noticeKinds) || !oneOf(v.state, noticeStates) || !(v.targetKind === null || oneOf(v.targetKind, targetKinds)) || !integer(v.recipientCount) ||
    (v.recipientCount as number) < 0 || !time(v.raisedAt) || !time(v.updatedAt) || !(v.step == null || (integer(v.step) && (v.step as number) > 0)) ||
    !(v.waitMinutes == null || (integer(v.waitMinutes) && (v.waitMinutes as number) >= 1))) return invalid()
  // RAISED always reached somebody; NO_RECIPIENT nobody. An escalation step names the kind of its target and its number; an overdue notice names
  // the profile's role (ROLE) or nobody in particular (the people who may act) - RAD-008-S3.
  if ((v.state === 'RAISED') !== ((v.recipientCount as number) > 0)) return invalid()
  if (v.kind === 'ESCALATION' ? v.targetKind === null || v.step == null : (v.targetKind !== null && v.targetKind !== 'ROLE') || v.step != null) return invalid()
  return v as unknown as InterventionNotice
}
export function decodeIntervention(v: unknown, vessel?: string): Intervention {
  if (!object(v) || !isGuid(v.id) || !isGuid(v.vesselId) || (vessel && v.vesselId !== vessel) || !oneOf(v.state, interventionStates) || !oneOf(v.trigger, triggers) ||
    !text(v.summary) || !optionalGuid(v.openingEventId) || !(v.openingType === null || oneOf(v.openingType, eventTypes)) || !text(v.openingSource) || !text(v.openingSubject) ||
    !isGuid(v.profileId) || !integer(v.profileRevision) || !isGuid(v.openedBy) || !time(v.openedAt) || !time(v.dueAt) || typeof v.overdue !== 'boolean' ||
    !optionalGuid(v.claimedBy) || !optionalTime(v.claimedAt) || !optionalGuid(v.closedBy) || !optionalTime(v.closedAt) || !text(v.reason) || !text(v.actionTaken) ||
    !text(v.recipient) || !integer(v.revision) || !integer(v.version) || typeof v.canClaim !== 'boolean' || typeof v.canClose !== 'boolean' || !Array.isArray(v.notices)) return invalid()
  v.notices.forEach(decodeNotice)
  // One overdue notice; the escalation steps numbered 1..n (RAD-008-S3 chain).
  const notices = v.notices as { kind: string; step?: number | null }[]
  const steps = notices.filter(n => n.kind === 'ESCALATION').map(n => n.step)
  if (notices.filter(n => n.kind === 'OVERDUE').length > 1 || steps.some((step, i) => step !== i + 1)) return invalid()
  const closed = v.state === 'RESOLVED' || v.state === 'HANDED_OVER'
  // A closed intervention names the person and the reason; RESOLVED also the action taken, HANDED_OVER the recipient. Overdue is for a live one only.
  if (closed !== (v.closedBy !== null) || (closed && (v.reason === null || v.closedAt === null)) || (v.state === 'RESOLVED' && v.actionTaken === null) ||
    (v.state === 'HANDED_OVER' && v.recipient === null) || (v.state !== 'OPEN' && v.claimedBy === null) || (closed && (v.overdue || v.canClaim || v.canClose))) return invalid()
  if (v.trigger === 'RULE' && !oneOf(v.openingType, openingTypes)) return invalid()
  return v as unknown as Intervention
}
export function decodeOverview(v: unknown, vessel: string): RemoteOverview {
  if (!object(v) || v.vesselId !== vessel || !oneOf(v.state, overviewStates) || !(v.active === null || object(v.active)) || !(v.draft === null || object(v.draft)) ||
    !Array.isArray(v.events) || !Array.isArray(v.interventions) || !integer(v.openInterventions) || !integer(v.overdueInterventions) || !integer(v.pendingOpenings) ||
    (v.pendingOpenings as number) < 0 || typeof v.canWrite !== 'boolean' ||
    typeof v.canConfigure !== 'boolean' || typeof v.canApprove !== 'boolean' || !codes(v.eventTypes, eventTypes) || !codes(v.personEventTypes, personEventTypes) ||
    !codes(v.openingTypes, openingTypes) || !integer(v.maxNote) || (v.maxNote as number) < 1 || !time(v.now) ||
    !(v.targetRoles == null || (Array.isArray(v.targetRoles) && v.targetRoles.every(r => object(r) && isGuid(r.id) && typeof r.code === 'string' && text(r.name))))) return invalid()
  if (v.active) { if (decodeProfile(v.active, vessel).state !== 'ACTIVE') invalid() }
  if (v.draft) { if (decodeProfile(v.draft, vessel).state !== 'DRAFT') invalid() }
  // The feature is ACTIVE only with an approved profile; a draft alone is PENDING_APPROVAL; nothing at all is NOT_CONFIGURED.
  const expected = v.active ? 'ACTIVE' : v.draft ? 'PENDING_APPROVAL' : 'NOT_CONFIGURED'
  if (v.state !== expected || (v.canApprove && !v.draft) || (!v.active && v.pendingOpenings !== 0)) return invalid()
  // A switch-off draft retires the profile in effect; without one there is nothing to switch off.
  if ((v.draft as { kind?: string } | null)?.kind === 'RETIREMENT' && !v.active) return invalid()
  v.events.forEach(e => decodeEvent(e, vessel)); v.interventions.forEach(i => decodeIntervention(i, vessel))
  return v as unknown as RemoteOverview
}
export function decodeInterventionOutcome(v: unknown, vessel: string): InterventionOutcome {
  if (!object(v) || !Array.isArray(v.events)) return invalid()
  decodeIntervention(v.intervention, vessel); v.events.forEach(e => decodeEvent(e, vessel))
  return v as unknown as InterventionOutcome
}

export const remotePath = (vessel: string) => `remote-operations/${encodeURIComponent(vessel)}`
export const interventionPath = (vessel: string, id: string) => `${remotePath(vessel)}/interventions/${encodeURIComponent(id)}`
export const readOverview = async (vessel: string, signal: AbortSignal) => decodeOverview(await request<unknown>(remotePath(vessel), signal), vessel)
export const readIntervention = async (vessel: string, id: string, signal: AbortSignal) => decodeInterventionOutcome(await request<unknown>(interventionPath(vessel, id), signal), vessel)

// The commands, as an attempt (path + body) the shared runner sends with CSRF and an Idempotency-Key; a retry resends the same key and body.
export const draftProfileAttempt = (vessel: string, body: ProfileDraft, key: string) => ({ path: `${remotePath(vessel)}/profiles`, key, body: JSON.stringify(body) })
export const approveProfileAttempt = (vessel: string, id: string, expectedVersion: number, key: string) =>
  ({ path: `${remotePath(vessel)}/profiles/${encodeURIComponent(id)}/approve`, key, body: JSON.stringify({ expectedVersion }) })
export const retireProfileAttempt = (vessel: string, body: { id: string; draftVersion: number | null }, key: string) =>
  ({ path: `${remotePath(vessel)}/profiles/retire`, key, body: JSON.stringify(body) })
export const recordEventAttempt = (vessel: string, body: EventCommand, key: string) => ({ path: `${remotePath(vessel)}/events`, key, body: JSON.stringify(body) })
export const openInterventionAttempt = (vessel: string, body: InterventionOpen, key: string) => ({ path: `${remotePath(vessel)}/interventions`, key, body: JSON.stringify(body) })
export const claimAttempt = (vessel: string, id: string, expectedVersion: number, key: string) =>
  ({ path: `${interventionPath(vessel, id)}/claim`, key, body: JSON.stringify({ expectedVersion }) })
export const resolveAttempt = (vessel: string, id: string, body: { expectedVersion: number; reason: string; actionTaken: string }, key: string) =>
  ({ path: `${interventionPath(vessel, id)}/resolve`, key, body: JSON.stringify(body) })
export const handOverAttempt = (vessel: string, id: string, body: { expectedVersion: number; reason: string; recipient: string }, key: string) =>
  ({ path: `${interventionPath(vessel, id)}/handover`, key, body: JSON.stringify(body) })
