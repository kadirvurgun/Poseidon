import { request } from './api'
import { timestamp } from './date-validation'
import { company, filled, flag, guid, history, list, maybe, one, person, shape, state, text, version, whole, type DefinitionEvent, type DefinitionState } from './integration-definition-api'
import type { Company, Person } from './management-review-api'
import { content, decoded, href, moduleStep, nodeKinds, subject, type Content, type ModuleStep, type NodeKind } from './workflow-api'

// 54.03 §7-9. Closed wire decoding of the company settings, the runs and the tasks. A run that is blocked without a reason, or a finished run with
// an open task, is rejected instead of being rendered.
export const runStates = ['RUNNING', 'BLOCKED', 'APPROVED', 'REJECTED', 'RETURNED', 'CANCELLED'] as const
export const blockCodes = ['SOURCE_CHANGED', 'DECIDED_EARLY', 'APPROVER_UNAVAILABLE', 'DUE_UNRESOLVED', 'CONDITION_UNRESOLVED', 'SEPARATION_OF_DUTIES'] as const
export const phases = ['ON_TIME', 'REMINDER', 'OVERDUE', 'ESCALATED'] as const
export const taskStates = ['OPEN', 'DONE', 'REASSIGNED', 'CLOSED'] as const
export const eventKinds = ['STARTED', 'TASK_ASSIGNED', 'VOTED', 'MODULE_DECISION', 'TASK_REASSIGNED', 'BLOCKED', 'UNBLOCKED', 'FINISHED', 'CANCELLED'] as const
export const votes = ['APPROVE', 'REJECT', 'RETURN'] as const

export type Span = { from: string; to: string }
export type Calendar = { name: string | null; timeZone: string | null; days: { day: number; spans: Span[] }[]; holidays: { date: string; name: string | null; spans: Span[] }[]; notes: string | null }
export type Approvers = { name: string | null; steps: { step: string; people: string[]; durationMinutes: number | null }[]; additionalMinutes: number | null; reminderMinutes: number | null; escalationMinutes: number | null; escalationId: string | null; notes: string | null; deputies: Deputy[] | null }
// UAT-WF-02 (54.03 paragraph 311): an approved, time-bounded deputy of one approver; the deputy decides in the principal's slot and is never a principal.
export type Deputy = { principalId: string; deputyId: string; from: string; until: string }
export type SettingRow = { id: string; company: Company; kind: 'CALENDAR' | 'APPROVERS'; subjectType: string | null; name: string | null; versionNo: number; approvedVersionNo: number | null; state: DefinitionState; savedAt: string }
export type SettingList = { items: SettingRow[]; companies: Company[]; subjectTypes: string[]; canWrite: boolean }
export type Setting = { id: string; company: Company; kind: 'CALENDAR' | 'APPROVERS'; subjectType: string | null; versionNo: number; revision: number; version: number; state: DefinitionState; contentHash: string; approvedVersionNo: number | null; missing: string[]
  calendar: Calendar | null; approvers: Approvers | null; moduleSteps: ModuleStep[]; asOf: string; examples: { minutes: number; dueAt: string | null }[]; history: DefinitionEvent[]; people: Person[]
  canEdit: boolean; canSubmit: boolean; canDecide: boolean; canApprove: boolean; canRevise: boolean; canRetire: boolean; provenance: string; savedAt: string }
export type StartOption = { subjectType: string; company: Company; versionNo: number; missing: string[]; records: { id: string; reference: string | null; at: string | null }[]; more: boolean }
export type RunRow = { id: string; company: Company; subjectType: string; reference: string | null; versionNo: number; state: typeof runStates[number]; blockCode: string | null; openTasks: number; overdueTasks: number; startedAt: string; endedAt: string | null }
export type RunPage = { items: RunRow[]; offset: number; limit: number; hasMore: boolean; canStart: boolean }
export type Task = { id: string; nodeId: string; label: string | null; step: string | null; assigneeId: string; state: typeof taskStates[number]; phase: typeof phases[number] | null; openedAt: string; dueAt: string; escalateAt: string | null; escalationId: string | null
  outcome: string | null; reason: string | null; decidedBy: string | null; decidedAt: string | null; decidedAsDeputy: boolean; votes: string[]; asDeputy: boolean; canReassign: boolean }
export type RunEvent = { revision: number; ordinal: number; kind: typeof eventKinds[number]; nodeId: string | null; code: string | null; reason: string | null; personId: string | null; actorId: string | null; at: string }
export type WorkflowRun = { id: string; company: Company; subjectType: string; subjectId: string; reference: string | null; href: string | null; sourceState: string; definitionId: string; definitionCode: string; versionNo: number; calendarVersionNo: number; approversVersionNo: number; timeZone: string | null
  state: typeof runStates[number]; blockCode: string | null; revision: number; version: number; content: Content; trace: { nodeId: string; kind: NodeKind; result: string }[]; tasks: Task[]; events: RunEvent[]; assignable: { nodeId: string; people: string[]; additional: string[] }[]; people: Person[]
  startedBy: string; startedAt: string; endedAt: string | null; asOf: string; canAdvance: boolean; canAssign: boolean; canCancel: boolean }
export type MyTask = { id: string; instanceId: string; subjectType: string; reference: string | null; href: string | null; label: string | null; step: string | null; role: 'ASSIGNEE' | 'ESCALATION' | 'DEPUTY'; phase: typeof phases[number]; openedAt: string; dueAt: string; assigneeId: string; readable: boolean }
export type MyTasks = { asOf: string; items: MyTask[]; total: number }

const kind = one(['CALENDAR', 'APPROVERS']), spans = list(shape({ from: filled, to: filled })), date = (v: unknown) => text(v) && /^\d{4}-\d\d-\d\d$/.test(v)
const calendar = shape({ name: maybe(filled), timeZone: maybe(filled), days: list(shape({ day: v => whole(1)(v) && (v as number) <= 7, spans })), holidays: list(shape({ date, name: maybe(filled), spans })), notes: maybe(filled) })
const approvers = shape({ name: maybe(filled), steps: list(shape({ step: filled, people: list(guid), durationMinutes: maybe(version) })), additionalMinutes: maybe(version), reminderMinutes: maybe(version), escalationMinutes: maybe(version), escalationId: maybe(guid), notes: maybe(filled), deputies: maybe(list(shape({ principalId: guid, deputyId: guid, from: timestamp, until: timestamp }))) })
const settingList = shape({ items: list(shape({ id: guid, company, kind, subjectType: maybe(subject), name: maybe(filled), versionNo: version, approvedVersionNo: maybe(version), state, savedAt: timestamp })), companies: list(company), subjectTypes: list(subject), canWrite: flag })
const setting = shape({ id: guid, company, kind, subjectType: maybe(subject), versionNo: version, revision: version, version: whole(0), state, contentHash: filled, approvedVersionNo: maybe(version), missing: list(filled), calendar: maybe(calendar), approvers: maybe(approvers),
  moduleSteps: list(moduleStep), asOf: timestamp, examples: list(shape({ minutes: version, dueAt: maybe(timestamp) })), history, people: list(person), canEdit: flag, canSubmit: flag, canDecide: flag, canApprove: flag, canRevise: flag, canRetire: flag, provenance: filled, savedAt: timestamp })
const startOptions = list(shape({ subjectType: subject, company, versionNo: version, missing: list(filled), records: list(shape({ id: guid, reference: maybe(filled), at: maybe(timestamp) })), more: flag }))
const runState = one(runStates), blockCode = maybe(one(blockCodes)), blocked = (v: unknown) => (v as RunRow).state === 'BLOCKED' === ((v as RunRow).blockCode !== null) && ['RUNNING', 'BLOCKED'].includes((v as RunRow).state) === ((v as RunRow).endedAt === null)
const runPage = shape({ items: list(v => shape({ id: guid, company, subjectType: subject, reference: maybe(filled), versionNo: version, state: runState, blockCode, openTasks: whole(0), overdueTasks: whole(0), startedAt: timestamp, endedAt: maybe(timestamp) })(v) && blocked(v)), offset: whole(0), limit: version, hasMore: flag, canStart: flag })
const task = shape({ id: guid, nodeId: filled, label: maybe(filled), step: maybe(filled), assigneeId: guid, state: one(taskStates), phase: maybe(one(phases)), openedAt: timestamp, dueAt: timestamp, escalateAt: maybe(timestamp), escalationId: maybe(guid), outcome: maybe(one(votes)), reason: maybe(filled),
  decidedBy: maybe(guid), decidedAt: maybe(timestamp), decidedAsDeputy: flag, votes: list(one(votes)), asDeputy: flag, canReassign: flag })
const run = shape({ id: guid, company, subjectType: subject, subjectId: guid, reference: maybe(filled), href: maybe(href), sourceState: one(['WAITING', 'MOVED_ON', 'UNAVAILABLE']), definitionId: guid, definitionCode: filled, versionNo: version, calendarVersionNo: version, approversVersionNo: version, timeZone: maybe(filled),
  state: runState, blockCode, revision: version, version: whole(0), content, trace: list(shape({ nodeId: filled, kind: one(nodeKinds), result: filled })), tasks: list(task),
  events: list(shape({ revision: version, ordinal: whole(0), kind: one(eventKinds), nodeId: maybe(filled), code: maybe(filled), reason: maybe(filled), personId: maybe(guid), actorId: maybe(guid), at: timestamp })), assignable: list(shape({ nodeId: filled, people: list(guid), additional: list(guid) })), people: list(person),
  startedBy: guid, startedAt: timestamp, endedAt: maybe(timestamp), asOf: timestamp, canAdvance: flag, canAssign: flag, canCancel: flag })
const myTasks = shape({ asOf: timestamp, items: list(v => shape({ id: guid, instanceId: guid, subjectType: subject, reference: maybe(filled), href: maybe(href), label: maybe(filled), step: maybe(filled), role: one(['ASSIGNEE', 'ESCALATION', 'DEPUTY']), phase: one(phases), openedAt: timestamp, dueAt: timestamp, assigneeId: guid, readable: flag })(v) &&
  // Without the reading right of the module there is no number and no link.
  ((v as MyTask).readable || (v as MyTask).reference === null && (v as MyTask).href === null)), total: whole(0) })

const own = <T extends { id: string }>(value: T, id?: string): T => decoded<T>(() => id === undefined || value.id === id, value)
export const decodeSettings = (v: unknown) => decoded<SettingList>(settingList, v)
export const decodeSetting = (v: unknown, id?: string) => own(decoded<Setting>(s => setting(s) && (s as Setting).kind === 'CALENDAR' === ((s as Setting).calendar !== null) && (s as Setting).kind === 'APPROVERS' === ((s as Setting).approvers !== null), v), id)
export const decodeStartOptions = (v: unknown) => decoded<StartOption[]>(startOptions, v)
export const decodeRunPage = (v: unknown) => decoded<RunPage>(runPage, v)
export const decodeWorkflowRun = (v: unknown, id?: string) => own(decoded<WorkflowRun>(r => run(r) && blocked(r) && ((r as WorkflowRun).endedAt === null || (r as WorkflowRun).tasks.every(t => t.state !== 'OPEN')), v), id)
export const decodeMyTasks = (v: unknown) => decoded<MyTasks>(myTasks, v)
export const settingPath = 'workflows/settings', runPath = 'workflows/instances'
export const workflowRunApi = {
  settings: async (signal: AbortSignal) => decodeSettings(await request<unknown>(settingPath, signal)),
  setting: async (id: string, signal: AbortSignal) => decodeSetting(await request<unknown>(`${settingPath}/${id}`, signal), id),
  startOptions: async (signal: AbortSignal) => decodeStartOptions(await request<unknown>('workflows/start-options', signal)),
  runs: async (offset: number, signal: AbortSignal) => decodeRunPage(await request<unknown>(`${runPath}?offset=${Math.max(0, Math.trunc(offset))}`, signal)),
  run: async (id: string, signal: AbortSignal) => decodeWorkflowRun(await request<unknown>(`${runPath}/${id}`, signal), id),
  tasks: async (signal: AbortSignal) => decodeMyTasks(await request<unknown>('workflows/tasks', signal)),
}

// Working hours as one line of text, for example "09:00-12:30, 13:30-18:00". null: the text cannot be read, so nothing is sent.
export const spansText = (value: readonly Span[]) => value.map(s => `${s.from}-${s.to}`).join(', ')
export function parseSpans(value: string): Span[] | null {
  if (value.trim() === '') return []
  const found = value.split(',').map(part => /^\s*([01]\d|2[0-3]):([0-5]\d)\s*[-–]\s*(?:([01]\d|2[0-3]):([0-5]\d)|(24):(00))\s*$/.exec(part))
  if (found.some(m => m === null)) return null
  const spans = found.map(m => ({ from: `${m![1]}:${m![2]}`, to: `${m![3] ?? m![5]}:${m![4] ?? m![6]}` }))
  return spans.every((s, at) => s.from < s.to && (at === 0 || spans[at - 1].to <= s.from)) ? spans : null
}
