import { ApiError, request } from './api'
import { emergencyScenarios } from './company-rule-api'
import { arr, bool, decodeHr, guid, int, nul, one, rec, text, time, type Check } from './hr-api'
import { isGuid } from './identifiers'
import { isReferenceToken } from './record-reference-api'
import type { SafetyPerson } from './safety-event-files-api'

// FIELDS-SAFETY /api/v1/safety-records (61.02 Rev3 §6-13 and §25, 61.03 §9 and §37). Closed shapes: a record that calls itself approved without a
// version, or a due date without an interval of the company, is refused instead of being shown.
export const recordKinds = ['MUSTER', 'DRILL', 'SUPPORT', 'DPA_ACK', 'DEPARTURE_CONTEXT'] as const
export type RecordKind = typeof recordKinds[number]
const states = ['DRAFT', 'IN_REVIEW', 'APPROVED', 'SUPERSEDED', 'WITHDRAWN', 'PLANNED', 'EXECUTED', 'REVIEWED', 'CANCELLED', 'REQUESTED', 'ASSIGNED', 'IN_PROGRESS', 'COMPLETION_REPORTED', 'COMPLETED', 'ACKNOWLEDGED', 'CONFIRMED'] as const
const actions = ['CREATE', 'SAVE', 'SUBMIT', 'RECALL', 'APPROVE', 'RETURN', 'WITHDRAW', 'SUPERSEDE', 'EXECUTE', 'ACCEPT', 'REOPEN', 'CANCEL', 'ASSIGN', 'START', 'REPORT', 'REVISE'] as const
export type RecordAction = typeof actions[number]
// Steps the server refuses without a reason.
const reasoned: Readonly<Partial<Record<RecordKind, readonly RecordAction[]>>> = { MUSTER: ['APPROVE', 'RETURN', 'WITHDRAW'], DRILL: ['CANCEL', 'ACCEPT', 'RETURN', 'REOPEN', 'WITHDRAW'], SUPPORT: ['REPORT', 'ACCEPT', 'RETURN', 'CANCEL'], DEPARTURE_CONTEXT: ['APPROVE', 'RETURN', 'REVISE', 'WITHDRAW'] }
export const needsReason = (kind: RecordKind, action: RecordAction) => reasoned[kind]?.includes(action) === true

export const attendances = ['UNKNOWN', 'PRESENT', 'ABSENT', 'EXCUSED'] as const, performances = ['NOT_OBSERVED', 'SATISFACTORY', 'NEEDS_PRACTICE', 'UNSATISFACTORY'] as const
export const equipmentResults = ['PASS', 'FAIL', 'INCONCLUSIVE', 'NOT_TESTED'] as const, criticalities = ['CRITICAL', 'NONCRITICAL', 'UNDETERMINED'] as const
export const drillOutcomes = ['COMPLETED', 'ABORTED', 'INTERRUPTED'] as const, drillResults = ['MET', 'PARTLY_MET', 'NOT_MET', 'NOT_ASSESSED'] as const
export const operationTypes = ['DEPARTURE', 'SHIFTING', 'BUNKERING', 'CARGO', 'TOWAGE', 'OTHER'] as const

// Free text in one record is at most 4000 characters; the general text check is shorter.
const long: Check<string> = (v): v is string => typeof v === 'string' && v.length > 0 && v.length <= 4000
const day: Check<string> = (v): v is string => typeof v === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(v)
const pin: Check<string> = (v): v is string => isReferenceToken(v), pins = arr(pin, 200), scenario = one(emergencyScenarios)
export type Scenario = typeof emergencyScenarios[number]
const muster = rec<{ scenario: Scenario | null; effectiveFrom: string | null; requirementReference: string | null; points: { code: string; label: string | null; capacity: number | null }[]
  duties: { code: string; duty: string | null; person: string | null; substitutes: string[]; point: string | null; critical: boolean | null; vacancyReason: string | null }[]; contacts: { function: string; channel: string | null }[]
  equipment: { equipment: string; location: string | null }[]; communication: string | null; evidence: string[]; notes: string | null }>({ scenario: nul(scenario), effectiveFrom: nul(day), requirementReference: nul(long),
  points: arr(rec<{ code: string; label: string | null; capacity: number | null }>({ code: text, label: nul(text), capacity: nul(int) }), 200),
  duties: arr(rec<{ code: string; duty: string | null; person: string | null; substitutes: string[]; point: string | null; critical: boolean | null; vacancyReason: string | null }>({ code: text, duty: nul(text), person: nul(pin), substitutes: pins, point: nul(text), critical: nul(bool), vacancyReason: nul(text) }), 200),
  contacts: arr(rec<{ function: string; channel: string | null }>({ function: text, channel: nul(text) }), 200), equipment: arr(rec<{ equipment: string; location: string | null }>({ equipment: pin, location: nul(text) }), 200),
  communication: nul(long), evidence: pins, notes: nul(long) })
const drill = rec<{ scenario: Scenario | null; plannedFrom: string | null; plannedTo: string | null; requirementReference: string | null; musterList: string | null; noMusterReason: string | null; leader: string | null; objectives: string | null
  people: { person: string; duty: string | null; attendance: typeof attendances[number]; performance: typeof performances[number]; note: string | null }[]; equipment: { equipment: string; result: typeof equipmentResults[number] | null; note: string | null }[]
  startedAt: string | null; endedAt: string | null; outcome: typeof drillOutcomes[number] | null; result: typeof drillResults[number] | null; findings: { text: string; criticality: typeof criticalities[number]; disposition: string | null; safetyEvent: string | null }[]
  findingsComplete: boolean | null; learning: string | null; evidence: string[]; notes: string | null }>({ scenario: nul(scenario), plannedFrom: nul(time), plannedTo: nul(time), requirementReference: nul(long), musterList: nul(pin), noMusterReason: nul(text), leader: nul(pin), objectives: nul(long),
  people: arr(rec<{ person: string; duty: string | null; attendance: typeof attendances[number]; performance: typeof performances[number]; note: string | null }>({ person: pin, duty: nul(text), attendance: one(attendances), performance: one(performances), note: nul(text) }), 200),
  equipment: arr(rec<{ equipment: string; result: typeof equipmentResults[number] | null; note: string | null }>({ equipment: pin, result: nul(one(equipmentResults)), note: nul(text) }), 200), startedAt: nul(time), endedAt: nul(time), outcome: nul(one(drillOutcomes)), result: nul(one(drillResults)),
  findings: arr(rec<{ text: string; criticality: typeof criticalities[number]; disposition: string | null; safetyEvent: string | null }>({ text: long, criticality: one(criticalities), disposition: nul(text), safetyEvent: nul(pin) }), 200),
  findingsComplete: nul(bool), learning: nul(long), evidence: pins, notes: nul(long) })
const support = rec<{ subject: string | null; requestedOutcome: string | null; neededBy: string | null; operationalImpact: string | null; position: string | null; safetyEvent: string | null; evidence: string[]; notes: string | null }>({
  subject: nul(text), requestedOutcome: nul(long), neededBy: nul(time), operationalImpact: nul(long), position: nul(text), safetyEvent: nul(pin), evidence: pins, notes: nul(long) })
const departure = rec<{ windowFrom: string | null; windowTo: string | null; operationType: typeof operationTypes[number] | null; location: string | null; voyage: string | null; personInCharge: string | null; requirementReference: string | null
  riskAssessment: string | null; permitReference: string | null; toolboxAt: string | null; toolboxLeader: string | null; toolboxPeople: string[]; toolboxTopics: string | null; weatherLog: string | null; weatherNote: string | null; evidence: string[]; notes: string | null }>({
  windowFrom: nul(day), windowTo: nul(day), operationType: nul(one(operationTypes)), location: nul(text), voyage: nul(pin), personInCharge: nul(pin), requirementReference: nul(text), riskAssessment: nul(pin), permitReference: nul(text), toolboxAt: nul(time),
  toolboxLeader: nul(pin), toolboxPeople: pins, toolboxTopics: nul(long), weatherLog: nul(pin), weatherNote: nul(long), evidence: pins, notes: nul(long) })

export type RecordPart = Record<string, unknown>
// The part of the content that belongs to the kind; an acknowledgement has none.
const parts: Record<Exclude<RecordKind, 'DPA_ACK'>, readonly [key: string, check: Check<object>]> = { MUSTER: ['muster', muster], DRILL: ['drill', drill], SUPPORT: ['support', support], DEPARTURE_CONTEXT: ['departure', departure] }
export const contentOf = (kind: RecordKind, part: RecordPart) => kind === 'DPA_ACK' ? {} : { [parts[kind][0]]: part }
export function partOf(kind: RecordKind, content: unknown): RecordPart | null {
  if (typeof content !== 'object' || content === null) return null
  const given = Object.entries(content).filter(([, v]) => v !== null), own = kind === 'DPA_ACK' ? null : parts[kind]
  return own ? given.length === 1 && given[0][0] === own[0] && own[1](given[0][1]) ? given[0][1] as RecordPart : null : given.length === 0 ? {} : null
}

export type RecordHistory = { revision: number; action: RecordAction; state: typeof states[number]; actorId: string; reason: string | null; savedAt: string }
export type SafetyRecord = { id: string; vesselId: string; kind: RecordKind; scenario: Scenario | null; state: typeof states[number]; revision: number; version: number; hash: string; content: object; versionNo: number | null; drilledOn: string | null
  assigneeId: string | null; decisionId: string | null; createdBy: string; createdAt: string; savedAt: string; missing: string[]; steps: RecordAction[]; canSave: boolean; history: RecordHistory[] | null }
const row0 = rec<SafetyRecord>({ id: guid, vesselId: guid, kind: one(recordKinds), scenario: nul(scenario), state: one(states), revision: int, version: int, hash: text, content: (v): v is object => typeof v === 'object' && v !== null, versionNo: nul(int), drilledOn: nul(day),
  assigneeId: nul(guid), decisionId: nul(guid), createdBy: guid, createdAt: time, savedAt: time, missing: arr(text, 40), steps: arr(one(actions), 16), canSave: bool,
  history: nul(arr(rec<RecordHistory>({ revision: int, action: one(actions), state: one(states), actorId: guid, reason: nul(text), savedAt: time }), 200)) })
const row: Check<SafetyRecord> = (v): v is SafetyRecord => row0(v) && partOf(v.kind, v.content) !== null && (v.state !== 'APPROVED' || v.kind === 'MUSTER' && v.versionNo !== null) && (v.drilledOn === null || v.kind === 'DRILL' && v.state === 'REVIEWED')
export type ScenarioState = { scenario: Scenario; status: 'OPEN' | 'IN_REVIEW' | 'ATTENTION' | 'UNKNOWN' | 'OLDER_LIST' | 'EFFECTIVE'; musterId: string | null; musterVersion: number | null; lastDrill: string | null; lastResult: typeof drillResults[number] | null
  intervalDays: number | null; dueState: 'NO_INTERVAL' | 'NEVER_DRILLED' | 'OVERDUE' | 'NOT_DUE'; drillDue: string | null }
const state0 = rec<ScenarioState>({ scenario, status: one(['OPEN', 'IN_REVIEW', 'ATTENTION', 'UNKNOWN', 'OLDER_LIST', 'EFFECTIVE']), musterId: nul(guid), musterVersion: nul(int), lastDrill: nul(day), lastResult: nul(one(drillResults)), intervalDays: nul(int),
  dueState: one(['NO_INTERVAL', 'NEVER_DRILLED', 'OVERDUE', 'NOT_DUE']), drillDue: nul(day) })
const scenarioState: Check<ScenarioState> = (v): v is ScenarioState => state0(v) && (v.drillDue === null || v.intervalDays !== null && v.lastDrill !== null) && (v.status !== 'EFFECTIVE' || v.musterId !== null && v.dueState === 'NOT_DUE')
export type SafetyDecision = { id: string; decision: 'RELEASE' | 'HOLD' | 'DENY'; recordedAt: string; windowFrom: string; windowTo: string; canAcknowledge: boolean; acknowledgedBy: string | null; acknowledgedAt: string | null }
export type SafetyRecordPage = { vesselId: string; area: 'emergency' | 'departure'; items: SafetyRecord[]; offset: number; hasMore: boolean; scenarios: ScenarioState[]; intervalRule: number | null; decision: SafetyDecision | null; people: SafetyPerson[]; canCreate: RecordKind[]; asOf: string }
const page = rec<SafetyRecordPage>({ vesselId: guid, area: one(['emergency', 'departure']), items: arr(row, 50), offset: int, hasMore: bool, scenarios: arr(scenarioState, 11), intervalRule: nul(int),
  decision: nul(rec<SafetyDecision>({ id: guid, decision: one(['RELEASE', 'HOLD', 'DENY']), recordedAt: time, windowFrom: day, windowTo: day, canAcknowledge: bool, acknowledgedBy: nul(guid), acknowledgedAt: nul(time) })),
  people: arr(rec<SafetyPerson>({ id: guid, roles: arr(text), canOwn: bool })), canCreate: arr(one(recordKinds), 5), asOf: time })

// One command keeps one key, so that the same step is never recorded twice after a lost answer.
export type RecordCommand = { key: string; method: 'POST' | 'PUT'; path: string; body: string }
const path = (vessel: string, suffix = '') => { if (!isGuid(vessel)) throw new ApiError(400, 'invalid_context'); return `safety-records${suffix}?vesselId=${vessel}` }
const command = (method: RecordCommand['method'], target: string, body: object): RecordCommand => ({ key: crypto.randomUUID(), method, path: target, body: JSON.stringify(body) })
export const safetyRecordsApi = {
  // The departure screen asks for the information of its own window.
  list: async (vessel: string, area: SafetyRecordPage['area'], offset: number, signal: AbortSignal, window?: { from: string; to: string }) => decodeHr(page,
    await request<unknown>(`${path(vessel)}&area=${area}&offset=${offset}${window && area === 'departure' ? `&from=${encodeURIComponent(window.from)}&to=${encodeURIComponent(window.to)}` : ''}`, signal),
    p => p.vesselId === vessel && p.area === area && p.offset === offset && p.items.every(i => i.vesselId === vessel && (i.kind === 'DEPARTURE_CONTEXT') === (area === 'departure'))),
  read: async (vessel: string, id: string, signal: AbortSignal) => decodeHr(row, await request<unknown>(path(vessel, '/' + id), signal), r => r.id === id && r.vesselId === vessel && r.history !== null),
  create: (vessel: string, kind: RecordKind, part: RecordPart, decisionId: string | null = null) => command('POST', path(vessel), { id: crypto.randomUUID(), kind, content: contentOf(kind, part), decisionId }),
  save: (r: SafetyRecord, part: RecordPart) => command('PUT', path(r.vesselId, '/' + r.id), { expectedVersion: r.version, content: contentOf(r.kind, part) }),
  step: (r: SafetyRecord, action: RecordAction, reason: string | null, assignee: string | null) => command('POST', path(r.vesselId, `/${r.id}/steps`), { action, expectedVersion: r.version, contentHash: r.hash, reason, assignee }),
  // A refusal names the missing or refused fields.
  send: async (c: RecordCommand, csrf: string, signal: AbortSignal): Promise<SafetyRecord> => {
    const response = await fetch(`/api/v1/${c.path}`, { method: c.method, credentials: 'same-origin', signal, headers: { Accept: 'application/json', 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': c.key }, body: c.body })
    const body: unknown = await response.json().catch(() => null)
    if (response.ok) return decodeHr(row, body)
    const refusal = (body ?? {}) as { code?: unknown; missing?: unknown }
    throw new ApiError(response.status, typeof refusal.code === 'string' ? refusal.code : undefined, Object.fromEntries((Array.isArray(refusal.missing) ? refusal.missing : []).filter(m => typeof m === 'string').map(m => [m, []])))
  },
}
