import { request } from './api'
import { calendar } from './date-validation'
import { arr, bool, changeShape, decodeHr, guid, int, listed, nul, one, rec, text, time, type Listed, type StateChange } from './hr-api'

// OPEN-HR: company-defined, versioned settings. Closed shapes as in hr-api; which step is possible is decided only by the server.
export const ruleKinds = ['LeaveEntitlement'] as const
export const leaveBases = ['CalendarYear', 'EmploymentYear'] as const
export const leaveGrants = ['PeriodStart', 'Monthly'] as const
export const carryOvers = ['None', 'Limited', 'All'] as const
export const ruleEmploymentTypes = ['Employee', 'Agency', 'Contractor'] as const
export const ruleReasons = ['EnteredByMistake', 'Other'] as const
export type LeaveRule = { leaveTypeId: string; countryCode: string | null; contractTypeId: string | null; employmentType: string | null; basis: typeof leaveBases[number]; grant: typeof leaveGrants[number]
  prorate: boolean; carryOver: typeof carryOvers[number]; carryOverMinutes: number | null; tiers: { fromYears: number; minutes: number }[] }
const leaveRule = rec<LeaveRule>({ leaveTypeId: guid, countryCode: nul(text), contractTypeId: nul(guid), employmentType: nul(text), basis: one(leaveBases), grant: one(leaveGrants), prorate: bool,
  carryOver: one(carryOvers), carryOverMinutes: nul(int), tiers: arr(rec<{ fromYears: number; minutes: number }>({ fromYears: int, minutes: int }), 8) })

const ruleActions = ['Edit', 'Cancel', 'Approve', 'Revise', 'Retire'] as const
export type RuleSet = { id: string; seriesId: string; revisionNo: number; legalEntityId: string; kind: typeof ruleKinds[number]; code: string; name: string; effectiveFrom: string; effectiveTo: string | null
  leave: LeaveRule | null; state: 'Draft' | 'Active' | 'Superseded' | 'Retired' | 'Cancelled'; approvedAt: string | null; revision: number; version: number; allowedActions: typeof ruleActions[number][]
  stateChanges: StateChange[] | null }
const row0 = rec<RuleSet>({ id: guid, seriesId: guid, revisionNo: int, legalEntityId: guid, kind: one(ruleKinds), code: text, name: text, effectiveFrom: calendar, effectiveTo: nul(calendar), leave: nul(leaveRule),
  state: one(['Draft', 'Active', 'Superseded', 'Retired', 'Cancelled']), approvedAt: nul(time), revision: int, version: int, allowedActions: arr(one(ruleActions), 5), stateChanges: nul(arr(changeShape)) })
// Exactly the content of the version's own kind is present.
export const ruleSetShape = (v: unknown): v is RuleSet => row0(v) && (v.kind === 'LeaveEntitlement') === (v.leave !== null)

export const ruleApi = {
  list: async (legalEntityId: string, signal: AbortSignal): Promise<Listed<RuleSet>> =>
    decodeHr(listed(ruleSetShape), await request<unknown>(`hr/rule-sets${legalEntityId && `?legalEntityId=${legalEntityId}`}`, signal)),
}
