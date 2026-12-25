import { request } from './api'
import { calendar } from './date-validation'
import { arr, bool, changeShape, decodeHr, guid, int, labelShape, listed, nul, one, optionalMember, rec, sourceKinds, text, time, type Listed, type PersonLabel, type StateChange, type Check } from './hr-api'

// SCREENS-HR-LEAVE / 52.01 HR09. Closed shapes as in hr-api; which step is possible is decided only by the server (allowedActions).
export const balanceModes = ['None', 'CompanyLedger'] as const
export const requestStates = ['Draft', 'Submitted', 'Approved', 'CancelRequested', 'Rejected', 'Cancelled'] as const
export const absenceStates = ['Recorded', 'Verified', 'ReturnRecorded', 'Cancelled'] as const
export const absenceCategories = ['NotProvided', 'ApprovedLeave', 'Personal', 'Other'] as const
export const reasonCodes = ['PersonWithdrew', 'EnteredByMistake', 'DatesChanged', 'OperationalConflict', 'EvidenceMissing', 'Other'] as const
export const entryKinds = ['Opening', 'Adjustment'] as const
const signed: Check<number> = (v): v is number => typeof v === 'number' && Number.isSafeInteger(v)

const typeActions = ['Active', 'Cancelled', 'Retired'] as const
export type LeaveType = { id: string; legalEntityId: string; code: string; name: string; nameEn?: string | null; balanceMode: typeof balanceModes[number]; state: 'Draft' | 'Active' | 'Retired' | 'Cancelled'
  approvedAt: string | null; revision: number; version: number; allowedActions: typeof typeActions[number][]; stateChanges: StateChange[] | null }
export const leaveTypeShape = optionalMember(rec<Omit<LeaveType, 'nameEn'>>({ id: guid, legalEntityId: guid, code: text, name: text, balanceMode: one(balanceModes), state: one(['Draft', 'Active', 'Retired', 'Cancelled']),
  approvedAt: nul(time), revision: int, version: int, allowedActions: arr(one(typeActions), 3), stateChanges: nul(arr(changeShape)) }), 'nameEn', nul(text))

const requestActions = ['Edit', 'Submit', 'Withdraw', 'Approve', 'Reject', 'RequestCancel', 'ApproveCancel', 'RefuseCancel'] as const
export type LeaveAction = typeof requestActions[number]
export type LeaveRequest = { id: string; employmentId: string; personId: string; legalEntityId: string; leaveTypeId: string; leaveTypeCode: string; leaveTypeName: string
  balanceMode: typeof balanceModes[number]; fromAt: string; toAt: string; zoneId: string; declaredMinutes: number | null; personInformed: boolean; state: typeof requestStates[number]
  phase: 'Upcoming' | 'Running' | 'Past' | null; submittedAt: string | null; decidedAt: string | null; revision: number; version: number; allowedActions: LeaveAction[]
  person: PersonLabel | null; stateChanges: StateChange[] | null }
export const leaveRequestShape = rec<LeaveRequest>({ id: guid, employmentId: guid, personId: guid, legalEntityId: guid, leaveTypeId: guid, leaveTypeCode: text, leaveTypeName: text,
  balanceMode: one(balanceModes), fromAt: time, toAt: time, zoneId: text, declaredMinutes: nul(int), personInformed: bool, state: one(requestStates),
  phase: nul(one(['Upcoming', 'Running', 'Past'])), submittedAt: nul(time), decidedAt: nul(time), revision: int, version: int, allowedActions: arr(one(requestActions), 8),
  person: nul(labelShape), stateChanges: nul(arr(changeShape)) })

// A calculated entry names the approved company rule version it was calculated with.
export type Accrual = { ruleSetId: string; ruleCode: string; ruleName: string; ruleRevisionNo: number; periodFrom: string; periodTo: string; creditedMinutes: number; lapsedMinutes: number }
export type Entitlement = { ruleSetId: string | null; ruleCode: string | null; ruleName: string | null; ruleRevisionNo: number | null; missing: string | null; accruedThrough: string | null; canCalculate: boolean; blocked: string | null }
const accrualShape = rec<Accrual>({ ruleSetId: guid, ruleCode: text, ruleName: text, ruleRevisionNo: int, periodFrom: calendar, periodTo: calendar, creditedMinutes: int, lapsedMinutes: int })
const entitlement0 = rec<Entitlement>({ ruleSetId: nul(guid), ruleCode: nul(text), ruleName: nul(text), ruleRevisionNo: nul(int), missing: nul(text), accruedThrough: nul(calendar), canCalculate: bool, blocked: nul(text) })
// Either the governing rule is named or the reason why there is none.
const entitlementShape: Check<Entitlement> = (v): v is Entitlement => entitlement0(v) && [v.ruleSetId, v.ruleCode, v.ruleName, v.ruleRevisionNo].every(x => (x !== null) === (v.missing === null))
export type BalanceEntry = { id: string; employmentId: string; leaveTypeId: string; kind: typeof entryKinds[number] | 'Accrual'; minutes: number; asOf: string; sourceKind: typeof sourceKinds[number]; sourceRef: string; accrual: Accrual | null
  state: 'Proposed' | 'Approved' | 'Rejected'; proposedBy: string; proposedAt: string; decidedBy: string | null; decidedAt: string | null; version: number; allowedActions: ('Approve' | 'Reject')[] }
export type LeaveBalance = { leaveTypeId: string; leaveTypeCode: string; leaveTypeName: string; leaveTypeState: 'Active' | 'Retired'; configured: boolean; asOf: string | null
  creditedMinutes: number | null; reservedMinutes: number | null; usedMinutes: number | null; availableMinutes: number | null; entries: BalanceEntry[]; entitlement: Entitlement }
const balance0 = rec<LeaveBalance>({ leaveTypeId: guid, leaveTypeCode: text, leaveTypeName: text, leaveTypeState: one(['Active', 'Retired']), configured: bool, asOf: nul(time),
  creditedMinutes: nul(signed), reservedMinutes: nul(int), usedMinutes: nul(int), availableMinutes: nul(signed),
  entitlement: entitlementShape,
  entries: arr(rec<BalanceEntry>({ id: guid, employmentId: guid, leaveTypeId: guid, accrual: nul(accrualShape), kind: one([...entryKinds, 'Accrual']), minutes: signed, asOf: time, sourceKind: one(sourceKinds), sourceRef: text,
    state: one(['Proposed', 'Approved', 'Rejected']), proposedBy: text, proposedAt: time, decidedBy: nul(text), decidedAt: nul(time), version: int, allowedActions: arr(one(['Approve', 'Reject']), 2) })) })
// A balance without an approved opening carries no number at all, and a configured one carries every number.
export const leaveBalanceShape: Check<LeaveBalance> = (v): v is LeaveBalance => balance0(v) &&
  [v.asOf, v.creditedMinutes, v.reservedMinutes, v.usedMinutes, v.availableMinutes].every(x => (x !== null) === v.configured) &&
  v.entries.every(x => (x.kind === 'Accrual') === (x.accrual !== null))

const absenceActions = ['Cancel', 'RecordReturn', 'Verify', 'Annul', 'VerifyReturn', 'RefuseReturn'] as const
export type AbsenceAction = typeof absenceActions[number]
export type Absence = { id: string; employmentId: string; personId: string; legalEntityId: string; leaveRequestId: string | null; actualFrom: string; actualTo: string | null; zoneId: string
  reasonCategory: typeof absenceCategories[number]; sourceKind: typeof sourceKinds[number]; sourceRef: string; state: typeof absenceStates[number]; returnAt: string | null; recordedAt: string
  verifiedAt: string | null; revision: number; version: number; allowedActions: AbsenceAction[]; person: PersonLabel | null; stateChanges: StateChange[] | null }
export const absenceShape = rec<Absence>({ id: guid, employmentId: guid, personId: guid, legalEntityId: guid, leaveRequestId: nul(guid), actualFrom: time, actualTo: nul(time), zoneId: text,
  reasonCategory: one(absenceCategories), sourceKind: one(sourceKinds), sourceRef: text, state: one(absenceStates), returnAt: nul(time), recordedAt: time,
  verifiedAt: nul(time), revision: int, version: int, allowedActions: arr(one(absenceActions), 6), person: nul(labelShape), stateChanges: nul(arr(changeShape)) })

export type AwayItem = { kind: 'PlannedLeave' | 'ActualAbsence'; personId: string; person: PersonLabel | null; legalEntityId: string; from: string; to: string | null; zoneId: string
  state: 'Approved' | 'CancelRequested' | 'Recorded' | 'Verified' | 'ReturnRecorded'; recordId: string | null }
export type Away = { from: string; to: string; items: AwayItem[]; truncated: boolean }
const item0 = rec<AwayItem>({ kind: one(['PlannedLeave', 'ActualAbsence']), personId: guid, person: nul(labelShape), legalEntityId: guid, from: time, to: nul(time), zoneId: text,
  state: one(['Approved', 'CancelRequested', 'Recorded', 'Verified', 'ReturnRecorded']), recordId: nul(guid) })
// A plan always has an end and a plan state; a fact never carries one.
const awayItem: Check<AwayItem> = (v): v is AwayItem => item0(v) && (v.kind === 'PlannedLeave') === (v.state === 'Approved' || v.state === 'CancelRequested') && (v.kind === 'ActualAbsence' || v.to !== null)
export const awayShape = rec<Away>({ from: time, to: time, items: arr(awayItem, 1000), truncated: bool })

const path = (name: string, filters: Record<string, string>) => {
  const p = new URLSearchParams(Object.entries(filters).filter(([, v]) => v)).toString()
  return `hr/${name}${p && '?' + p}`
}
const list = async <T,>(shape: Check<T>, url: string, signal: AbortSignal): Promise<Listed<T>> => decodeHr(listed(shape), await request<unknown>(url, signal))
const same = (id: string) => (x: { id: string }) => x.id.toLowerCase() === id.toLowerCase()
export const leaveApi = {
  types: (legalEntityId: string, signal: AbortSignal) => list(leaveTypeShape, path('leave-types', { legalEntityId }), signal),
  requests: (filters: { legalEntityId?: string; employmentId?: string; state?: string }, signal: AbortSignal) => list(leaveRequestShape, path('leave-requests', filters), signal),
  request: async (id: string, signal: AbortSignal) => decodeHr(leaveRequestShape, await request<unknown>(`hr/leave-requests/${id}`, signal), same(id)),
  balances: (employmentId: string, signal: AbortSignal) => list(leaveBalanceShape, path('leave-balances', { employmentId }), signal),
  absences: (filters: { legalEntityId?: string; employmentId?: string; leaveRequestId?: string; state?: string }, signal: AbortSignal) => list(absenceShape, path('absences', filters), signal),
  absence: async (id: string, signal: AbortSignal) => decodeHr(absenceShape, await request<unknown>(`hr/absences/${id}`, signal), same(id)),
  away: async (from: string, to: string, legalEntityId: string, signal: AbortSignal) => decodeHr(awayShape, await request<unknown>(path('away', { from, to, legalEntityId }), signal)),
}
