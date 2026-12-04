import { localizedCopy } from '../i18n/messages'
import { request } from './api'
import { calendar } from './date-validation'
import { arr, bool, changeShape, decodeHr, guid, int, labelShape, listed, nul, one, rec, text, time, type Listed, type PersonLabel, type StateChange } from './hr-api'

// OPEN-HR: the place inside the company and the company's own checklist. Closed shapes as in hr-api; which step is possible is decided only by the server.
export const placementCopy = localizedCopy('HrPlacement_tsx_copy')
export const departmentRoles = ['Member', 'Head'] as const
export const checklistProcesses = ['Exit', 'Transfer', 'Placement'] as const
export const checklistCategories = ['Handover', 'Access', 'DepartmentRole', 'Equipment', 'Document', 'Other'] as const
const placementStates = ['Draft', 'InReview', 'Approved', 'Cancelled'] as const, placementActions = ['Edit', 'Submit', 'Withdraw', 'Approve', 'Return', 'Cancel'] as const
export type Placement = { id: string; employmentId: string; personId: string; legalEntityId: string; employeeNo: string; departmentId: string; departmentName: string | null; positionTitle: string
  departmentRole: typeof departmentRoles[number]; managerEmploymentId: string | null; managerEmployeeNo: string | null; manager: PersonLabel | null; managerLeft: boolean; effectiveFrom: string; effectiveTo: string | null
  phase: 'Upcoming' | 'Current' | 'Past' | 'Replaced' | null; sourceRef: string | null; state: typeof placementStates[number]; submittedAt: string | null; approvedAt: string | null; revision: number; version: number
  allowedActions: typeof placementActions[number][]; person: PersonLabel | null; stateChanges: StateChange[] | null }
const placement0 = rec<Placement>({ id: guid, employmentId: guid, personId: guid, legalEntityId: guid, employeeNo: text, departmentId: guid, departmentName: nul(text), positionTitle: text, departmentRole: one(departmentRoles),
  managerEmploymentId: nul(guid), managerEmployeeNo: nul(text), manager: nul(labelShape), managerLeft: bool, effectiveFrom: calendar, effectiveTo: nul(calendar), phase: nul(one(['Upcoming', 'Current', 'Past', 'Replaced'])),
  sourceRef: nul(text), state: one(placementStates), submittedAt: nul(time), approvedAt: nul(time), revision: int, version: int, allowedActions: arr(one(placementActions), 6), person: nul(labelShape), stateChanges: nul(arr(changeShape)) })
// Only an approved place is in force at all.
const placementShape = (v: unknown): v is Placement => placement0(v) && (v.state === 'Approved') === (v.phase !== null)

const stepActions = ['Complete', 'NotApplicable', 'Reopen'] as const
export type ChecklistStep = { number: number; title: string; category: typeof checklistCategories[number]; required: boolean; state: 'Open' | 'Done' | 'NotApplicable'; reference: string | null; at: string | null; allowedActions: typeof stepActions[number][] }
export type ChecklistRuleRef = { id: string; code: string; name: string; revisionNo: number }
export type Checklist = { id: string; process: typeof checklistProcesses[number]; subjectId: string; rule: ChecklistRuleRef; steps: ChecklistStep[]; settled: boolean; createdAt: string; revision: number; version: number }
export type ChecklistView = { rule: ChecklistRuleRef | null; checklist: Checklist | null; allowedActions: 'Start'[] }
const ruleRef = rec<ChecklistRuleRef>({ id: guid, code: text, name: text, revisionNo: int })
const checklist0 = rec<Checklist>({ id: guid, process: one(checklistProcesses), subjectId: guid, rule: ruleRef, settled: bool, createdAt: time, revision: int, version: int,
  steps: arr(rec<ChecklistStep>({ number: int, title: text, category: one(checklistCategories), required: bool, state: one(['Open', 'Done', 'NotApplicable']), reference: nul(text), at: nul(time), allowedActions: arr(one(stepActions), 2) }), 20) })
// "Settled" is never shown while a required item is open.
const checklistShape = (v: unknown): v is Checklist => checklist0(v) && v.settled === v.steps.every(s => !s.required || s.state === 'Done')
const viewShape = rec<ChecklistView>({ rule: nul(ruleRef), checklist: nul(checklistShape), allowedActions: arr(one(['Start']), 1) })

export const placementApi = {
  list: async (filter: { employmentId: string } | { legalEntityId: string; state: string }, signal: AbortSignal): Promise<Listed<Placement>> =>
    decodeHr(listed(placementShape), await request<unknown>(`hr/placements?${new URLSearchParams(filter)}`, signal)),
  checklist: async (process: Checklist['process'], subjectId: string, signal: AbortSignal) => decodeHr(viewShape, await request<unknown>(`hr/checklists?process=${process}&subjectId=${subjectId}`, signal),
    x => x.checklist === null || x.checklist.process === process && x.checklist.subjectId.toLowerCase() === subjectId.toLowerCase()),
}
