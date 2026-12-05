import { request } from './api'
import { arr, bool, decodeHr, guid, int, nul, one, rec, text, time, type Check, type HrCommand } from './hr-api'
import { ruleAnswers, ruleRef, type RuleAnswer, type RuleRef } from './company-rule-api'
import { send } from './tug-readiness-api'

// Names of the tugs, people and roles of one tug job, what its link fields can choose, the job record and its closing (60.02 paragraph 95-102).
// A name arrives only with the rights of the reader. Closing records that the work is finished; it is never a safety statement.
export const nameStates = ['Restricted', 'NotLinked', 'Visible', 'Unavailable', 'NotRecorded'] as const
export type TugPerson = { id: string; roles: string[]; name: string | null; nameState: typeof nameStates[number] }
export type TugRole = { id: string; bundle: string | null; tr: string | null; en: string | null; eligible: boolean }
export type TugDirectory = { vesselId: string; actorId: string; tugs: { id: string; code: string; name: string }[]; hasMoreTugs: boolean; people: TugPerson[]; roles: TugRole[] }
const person0 = rec<TugPerson>({ id: guid, roles: arr(text, 50), name: nul(text), nameState: one(nameStates) })
const person: Check<TugPerson> = (v): v is TugPerson => person0(v) && (v.name !== null) === (v.nameState === 'Visible')
const directory = rec<TugDirectory>({ vesselId: guid, actorId: guid, tugs: arr(rec<TugDirectory['tugs'][number]>({ id: guid, code: text, name: text }), 500), hasMoreTugs: bool, people: arr(person), roles: arr(rec<TugRole>({ id: guid, bundle: nul(text), tr: nul(text), en: nul(text), eligible: bool })) })

export const choiceFields = ['TOWLINE', 'EMERGENCY_RELEASE', 'RISK_ASSESSMENT', 'DEFECT', 'ASSET', 'CERTIFICATE', 'WORK_ORDER', 'SURVEY_CHECKLIST'] as const
export type ChoiceField = typeof choiceFields[number]
export type TugChoice = { id: string; label: string; state: string | null; revision: number }
export type TugChoices = { vesselId: string; field: ChoiceField; state: 'AVAILABLE' | 'ACCESS_REQUIRED'; items: TugChoice[]; hasMore: boolean }
const choices0 = rec<TugChoices>({ vesselId: guid, field: one(choiceFields), state: one(['AVAILABLE', 'ACCESS_REQUIRED']), items: arr(rec<TugChoice>({ id: guid, label: text, state: nul(text), revision: int }), 60), hasMore: bool })
const choices: Check<TugChoices> = (v): v is TugChoices => choices0(v) && (v.state === 'AVAILABLE' || v.items.length === 0)

export type TugFacts = { vesselId: string; fuel: { state: 'RECORDED' | 'NOT_RECORDED'; quantity: string | null; unit: string | null; logDate: string | null; logState: string | null }
  crew: { state: 'AVAILABLE' | 'ACCESS_REQUIRED'; people: { assignmentId: string; name: string | null; nameState: string; position: string | null; rank: string | null; presence: string }[]; attention: number | null; truncated: boolean }
  jobs: { open: number; nextFourHours: number; nextId: string | null; nextNumber: string | null; nextStart: string | null }; lastSyncAt: string | null; observedAt: string }
const facts0 = rec<TugFacts>({ vesselId: guid, fuel: rec<TugFacts['fuel']>({ state: one(['RECORDED', 'NOT_RECORDED']), quantity: nul(text), unit: nul(text), logDate: nul(text), logState: nul(text) }),
  crew: rec<TugFacts['crew']>({ state: one(['AVAILABLE', 'ACCESS_REQUIRED']), people: arr(rec<TugFacts['crew']['people'][number]>({ assignmentId: guid, name: nul(text), nameState: text, position: nul(text), rank: nul(text), presence: text })), attention: nul(int), truncated: bool }),
  jobs: rec<TugFacts['jobs']>({ open: int, nextFourHours: int, nextId: nul(guid), nextNumber: nul(text), nextStart: nul(time) }), lastSyncAt: nul(time), observedAt: time })
// No recorded quantity is never an empty tank, and a hidden crew is never an empty crew.
const facts: Check<TugFacts> = (v): v is TugFacts => facts0(v) && (v.fuel.state === 'RECORDED') === (v.fuel.quantity !== null) && (v.crew.state === 'AVAILABLE' || v.crew.people.length === 0 && v.crew.attention === null)

export const cannotReasons = ['PERMISSION_REQUIRED', 'PERSON_REQUIRED', 'TOOK_PART', 'TUG_NOT_VISIBLE'] as const
export const closureOutcomes = ['COMPLETED', 'ABORTED'] as const, closureActions = ['REQUEST', 'CLOSE', 'RETURN', 'WITHDRAW'] as const
export type ClosureStep = { sequence: number; action: typeof closureActions[number]; outcome: typeof closureOutcomes[number] | null; note: string | null; reason: string | null; answers: RuleAnswer[]; rule: RuleRef | null; actorId: string; recordedAt: string; deviations: Deviation[] }
// REJECTED: another person rejected the record of an operation. NO_EVIDENCE: it was checked without any evidence entry. Neither can be corrected any more.
export type Deviation = { executionId: string; tugId: string; kind: 'REJECTED' | 'NO_EVIDENCE'; answer: string | null; reason: string | null }
export type JobRecord = { vesselId: string; jobId: string; version: number; status: 'Draft' | 'Submitted' | 'Cancelled' | 'Closed'
  assignments: { tugId: string; role: string; masterAck: string; plannedStart: string; plannedEnd: string }[]; leadTug: string | null; towMaster: string | null; channel: string | null; standbyChannel: string | null
  planId: string | null; planState: string | null; planRevision: number | null; briefingId: string | null; briefingState: string | null; weather: string | null; wind: string | null; seaState: string | null
  riskState: 'LINKED' | 'NONE' | 'ACCESS_REQUIRED'; riskNo: string | null; riskId: string | null; riskVessel: string | null; actualStart: string | null; actualEnd: string | null
  executions: { id: string; tugId: string; state: string; verification: string; startedAt: string; endedAt: string | null; startedBy: string; evidence: number }[]; evidence: number; hiddenTugs: boolean; closedAt: string | null
  rule: RuleRef | null; blockers: string[]; deviations: Deviation[]; steps: ClosureStep[]; canRequest: boolean; canDecide: boolean; canWithdraw: boolean; cannotDecide: typeof cannotReasons[number] | null; cannotRequest: 'TUG_NOT_VISIBLE' | null; briefingAt: string | null; meaning: string; sourceVersion: string }
const long: Check<string> = (v): v is string => typeof v === 'string' && v.length > 0 && v.length <= 4000
const deviation = (answered: boolean) => rec<Deviation>({ executionId: guid, tugId: guid, kind: one(['REJECTED', 'NO_EVIDENCE']), answer: answered ? long : nul(long), reason: nul(long) })
const record0 = rec<JobRecord>({ vesselId: guid, jobId: guid, version: int, status: one(['Draft', 'Submitted', 'Cancelled', 'Closed']),
  assignments: arr(rec<JobRecord['assignments'][number]>({ tugId: guid, role: text, masterAck: text, plannedStart: time, plannedEnd: time })), leadTug: nul(guid), towMaster: nul(guid), channel: nul(text), standbyChannel: nul(text),
  planId: nul(guid), planState: nul(text), planRevision: nul(int), briefingId: nul(guid), briefingState: nul(text), weather: nul(long), wind: nul(long), seaState: nul(long), riskState: one(['LINKED', 'NONE', 'ACCESS_REQUIRED']),
  riskNo: nul(text), riskId: nul(guid), riskVessel: nul(guid), actualStart: nul(time), actualEnd: nul(time),
  executions: arr(rec<JobRecord['executions'][number]>({ id: guid, tugId: guid, state: text, verification: text, startedAt: time, endedAt: nul(time), startedBy: guid, evidence: int })), evidence: int, hiddenTugs: bool, closedAt: nul(time),
  rule: nul(ruleRef), blockers: arr(text, 600), deviations: arr(deviation(false)), steps: arr(rec<ClosureStep>({ sequence: int, action: one(closureActions), outcome: nul(one(closureOutcomes)), note: nul(long), reason: nul(long), answers: ruleAnswers, rule: nul(ruleRef), actorId: guid, recordedAt: time, deviations: arr(deviation(true)) })),
  canRequest: bool, canDecide: bool, canWithdraw: bool, cannotDecide: nul(one(cannotReasons)), cannotRequest: nul(one(['TUG_NOT_VISIBLE'])), briefingAt: nul(time), meaning: text, sourceVersion: text })
const asked = (v: JobRecord) => v.steps.at(-1)?.action === 'REQUEST'
// A closed job ends with a CLOSE step and offers nothing more; a job without one is never shown as closed.
export const validJobRecord = (v: JobRecord) => (v.status === 'Closed') === (v.closedAt !== null) && (v.status === 'Closed') === (v.steps.at(-1)?.action === 'CLOSE') && (v.status === 'Submitted' || !v.canRequest && !v.canDecide && !v.canWithdraw) &&
  v.deviations.every(d => d.answer === null) && (!v.canDecide && !v.canWithdraw || asked(v)) && (!v.canRequest || !asked(v) && v.rule !== null) && (v.cannotDecide === null || asked(v) && !v.canDecide) && (v.cannotRequest === null || !v.canRequest && !asked(v)) && (v.riskState === 'LINKED') === (v.riskId !== null)

const bound = <T extends { vesselId: string }>(vessel: string, more: (v: T) => boolean = () => true) => (v: T) => v.vesselId === vessel && more(v)
export const tugRecordApi = {
  directory: async (vessel: string, signal: AbortSignal) => decodeHr(directory, await request<unknown>(`tug-directory?vesselId=${vessel}`, signal), bound(vessel)),
  facts: async (vessel: string, signal: AbortSignal) => decodeHr(facts, await request<unknown>(`tug-facts?vesselId=${vessel}`, signal), bound(vessel)),
  choices: async (vessel: string, field: ChoiceField, query: { search?: string; job?: string; ids?: string[] }, signal: AbortSignal, drydock = false) => {
    const q = new URLSearchParams({ vesselId: vessel, field })
    if (query.search) q.set('search', query.search)
    if (query.job) q.set('job', query.job)
    if (query.ids) q.set('ids', query.ids.join(','))
    return decodeHr(choices, await request<unknown>(`${drydock ? 'drydock' : 'tug'}-choices?${q}`, signal), bound(vessel, v => v.field === field && (!query.ids || v.items.every(i => query.ids!.includes(i.id)))))
  },
  record: async (vessel: string, job: string, signal: AbortSignal) => decodeHr(record0, await request<unknown>(`tug-jobs/${job}/record?vesselId=${vessel}`, signal), bound(vessel, v => v.jobId === job && validJobRecord(v))),
}
const command = (vessel: string, job: string, step: string, body: Record<string, unknown>): HrCommand => ({ key: crypto.randomUUID(), method: 'POST', path: `tug-jobs/${job}/closure${step}?vesselId=${vessel}`, body })
export const closureCommand = {
  request: (r: JobRecord, outcome: string, note: string, answers: RuleAnswer[], deviations: { executionId: string; text: string }[] = []) => command(r.vesselId, r.jobId, '', { expectedVersion: r.version, outcome, note, ruleId: r.rule!.id, answers, ...deviations.length > 0 ? { deviations } : {} }),
  decide: (r: JobRecord, decision: 'CLOSE' | 'RETURN', reason: string) => command(r.vesselId, r.jobId, '/decision', { expectedVersion: r.version, sequence: r.steps.at(-1)!.sequence, decision, reason }),
  withdraw: (r: JobRecord, reason: string) => command(r.vesselId, r.jobId, '/withdrawal', { expectedVersion: r.version, sequence: r.steps.at(-1)!.sequence, reason }),
}
export async function sendClosure(c: HrCommand, csrf: string, signal: AbortSignal) {
  const v = decodeHr(record0, await send(c, csrf, signal), validJobRecord)
  return { id: v.jobId }
}
