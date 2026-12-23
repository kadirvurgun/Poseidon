import { request } from './api'
import { arr, bool, changeShape, decodeHr, guid, int, labelShape, listed, nul, one, rec, sourceKinds, text, time, type Check, type Listed, type PersonLabel, type StateChange } from './hr-api'

// SCREENS-HR-SHIFT / 52.01 (paragraph:459-529, 547-582). Closed shapes as in hr-api; which step is possible is decided only by the server.
export const workCategories = ['Watch', 'Training', 'Drill', 'Maintenance', 'Emergency', 'Other'] as const
export const rosterStates = ['Draft', 'InReview', 'Published', 'Superseded', 'Cancelled'] as const
const templateStates = ['Draft', 'Active', 'Superseded', 'Retired', 'Cancelled'] as const
const conflictKinds = ['OtherShift', 'VesselPlan', 'PlannedLeave', 'Absence'] as const
// One command carries at most this many days or shifts.
export const maxBatch = 62
const day: Check<string> = (v): v is string => typeof v === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(v) && !Number.isNaN(Date.parse(v + 'T00:00:00Z'))
const clock: Check<string> = (v): v is string => typeof v === 'string' && /^([01]\d|2[0-3]):[0-5]\d$/.test(v)

const templateActions = ['Edit', 'Cancel', 'Approve', 'Revise', 'Retire'] as const
export type ShiftTemplate = { id: string; seriesId: string; revisionNo: number; legalEntityId: string; code: string; name: string; workCategory: typeof workCategories[number]
  startTime: string; endTime: string; endDayOffset: number; requiredCount: number; breakMinutes: number | null; state: typeof templateStates[number]; approvedAt: string | null; revision: number; version: number
  allowedActions: typeof templateActions[number][]; stateChanges: StateChange[] | null }
export const shiftTemplateShape = rec<ShiftTemplate>({ id: guid, seriesId: guid, revisionNo: int, legalEntityId: guid, code: text, name: text, workCategory: one(workCategories),
  startTime: clock, endTime: clock, endDayOffset: int, requiredCount: int, breakMinutes: nul(int), state: one(templateStates), approvedAt: nul(time), revision: int, version: int,
  allowedActions: arr(one(templateActions), 5), stateChanges: nul(arr(changeShape)) })

export type RosterSummary = { id: string; seriesId: string; revisionNo: number; legalEntityId: string; departmentId: string | null; departmentCode: string | null; departmentName: string | null
  periodFrom: string; periodTo: string; zoneId: string; state: typeof rosterStates[number]; submittedAt: string | null; publishedAt: string | null; closingState: 'Open' | 'Requested' | 'Closed'; closedAt: string | null; revision: number; version: number }
export const rosterSummaryShape = rec<RosterSummary>({ id: guid, seriesId: guid, revisionNo: int, legalEntityId: guid, departmentId: nul(guid), departmentCode: nul(text), departmentName: nul(text),
  periodFrom: day, periodTo: day, zoneId: text, state: one(rosterStates), submittedAt: nul(time), publishedAt: nul(time), closingState: one(['Open', 'Requested', 'Closed']), closedAt: nul(time), revision: int, version: int })

const rosterActions = ['Amend', 'Submit', 'Cancel', 'Withdraw', 'Publish', 'Return', 'Revise'] as const
export type RosterAction = typeof rosterActions[number]
type ShiftPerson = { assignmentId: string; employmentId: string; personId: string; person: PersonLabel | null; conflicts: typeof conflictKinds[number][]; acknowledgement: Answer | null }
export type Answer = 'Accepted' | 'Declined'
const answer = one(['Accepted', 'Declined'])
export type AppliedRule = { id: string; code: string; name: string; revisionNo: number }
const appliedRule = rec<AppliedRule>({ id: guid, code: text, name: text, revisionNo: int })
export type Violation = { personId: string; person: PersonLabel | null; kind: 'DailyLimit' | 'WeeklyLimit' | 'Rest' | 'Break'; day: string; minutes: number; limit: number }
const violation = rec<Violation>({ personId: guid, person: nul(labelShape), kind: one(['DailyLimit', 'WeeklyLimit', 'Rest', 'Break']), day, minutes: int, limit: int })
export type Shift = { id: string; templateId: string; templateCode: string; templateName: string; workCategory: typeof workCategories[number]; workDate: string; startAt: string; endAt: string
  requiredCount: number; started: boolean; people: ShiftPerson[] }
type RosterVersion = { id: string; revisionNo: number; state: typeof rosterStates[number]; publishedAt: string | null }
export type Roster = { id: string; roster: RosterSummary; shifts: Shift[]; versions: RosterVersion[]; blocker: string | null; hiddenConflicts: typeof conflictKinds[number][]
  workTimeRule: AppliedRule | null; violations: Violation[]; notConfigured: string[]
  allowedActions: RosterAction[]; stateChanges: StateChange[] | null }
const roster0 = rec<Roster>({ id: guid, roster: rosterSummaryShape,
  shifts: arr(rec<Shift>({ id: guid, templateId: guid, templateCode: text, templateName: text, workCategory: one(workCategories), workDate: day, startAt: time, endAt: time, requiredCount: int, started: bool,
    people: arr(rec<ShiftPerson>({ assignmentId: guid, employmentId: guid, personId: guid, person: nul(labelShape), conflicts: arr(one(conflictKinds), 4), acknowledgement: nul(answer) }), 1000) }), 200),
  versions: arr(rec<RosterVersion>({ id: guid, revisionNo: int, state: one(rosterStates), publishedAt: nul(time) }), 500), blocker: nul(text), hiddenConflicts: arr(one(conflictKinds), 4), workTimeRule: nul(appliedRule), violations: arr(violation, 200),
  notConfigured: arr(text, 16), allowedActions: arr(one(rosterActions), 7), stateChanges: nul(arr(changeShape)) })
// A kind that this reader may not see never appears as a mark.
export const rosterShape: Check<Roster> = (v): v is Roster => roster0(v) && v.shifts.every(s => s.people.every(p => p.conflicts.every(c => !v.hiddenConflicts.includes(c))))

const attendanceActions = ['Edit', 'Verify', 'Return', 'Annul', 'Correct', 'State'] as const
export type AttendanceAction = typeof attendanceActions[number]
const anySource = [...sourceKinds, 'Synthetic'] as const
export type Attendance = { id: string; assignmentId: string; actualFrom: string; actualTo: string | null; breakMinutes: number | null; workedMinutes: number | null; previousId: string | null
  statement: 'Accepted' | 'Disputed' | null; sourceKind: typeof anySource[number]; sourceRef: string
  state: 'Recorded' | 'Returned' | 'Verified' | 'Annulled'; recordedAt: string; verifiedAt: string | null; revision: number; version: number; allowedActions: AttendanceAction[]; stateChanges: StateChange[] | null }
const attendance0 = rec<Attendance>({ id: guid, assignmentId: guid, actualFrom: time, actualTo: nul(time), breakMinutes: nul(int), workedMinutes: nul(int), previousId: nul(guid), statement: nul(one(['Accepted', 'Disputed'])), sourceKind: one(anySource), sourceRef: text,
  state: one(['Recorded', 'Returned', 'Verified', 'Annulled']), recordedAt: time, verifiedAt: nul(time), revision: int, version: int, allowedActions: arr(one(attendanceActions), 6),
  stateChanges: nul(arr(changeShape)) })
// A verified record always has an end: an open one is unknown and not verified. Without an end or a break there is no worked time.
export const attendanceShape: Check<Attendance> = (v): v is Attendance => attendance0(v) && (v.state !== 'Verified' || v.actualTo !== null && v.statement !== 'Disputed') && (v.workedMinutes === null || v.actualTo !== null && v.breakMinutes !== null)
export type AttendanceRow = { assignmentId: string; personId: string; person: PersonLabel | null; templateCode: string; templateName: string; workDate: string; plannedFrom: string; plannedTo: string
  employeeNo: string; canRecord: boolean; attendance: Attendance | null; correction: Attendance | null; annulledCount: number; workRestVesselIds: string[] }
export type HourTotal = { personId: string; person: PersonLabel | null; employeeNo: string; plannedMinutes: number | null; workedMinutes: number | null; overtimeMinutes: number | null; withoutVerified: number }
const closingActions = ['RequestClose', 'Close', 'RefuseClose', 'Reopen'] as const
export type AttendanceSheet = { roster: RosterSummary; rows: AttendanceRow[]; totals: HourTotal[]; workTimeRule: AppliedRule | null; closingBlocker: string | null; canImport: boolean; notConfigured: string[]
  allowedActions: typeof closingActions[number][] }
export const attendanceSheetShape = rec<AttendanceSheet>({ roster: rosterSummaryShape, rows: arr(rec<AttendanceRow>({ assignmentId: guid, personId: guid, person: nul(labelShape), templateCode: text,
  templateName: text, workDate: day, plannedFrom: time, plannedTo: time, employeeNo: text, canRecord: bool, attendance: nul(attendanceShape), correction: nul(attendanceShape), annulledCount: int, workRestVesselIds: arr(guid) }), 1000),
  totals: arr(rec<HourTotal>({ personId: guid, person: nul(labelShape), employeeNo: text, plannedMinutes: nul(int), workedMinutes: nul(int), overtimeMinutes: nul(int), withoutVerified: int }), 1000),
  workTimeRule: nul(appliedRule), closingBlocker: nul(text), canImport: bool, notConfigured: arr(text, 16), allowedActions: arr(one(closingActions), 4) })

// ---------- Own shifts, swaps, absences and accounts ----------
export const absenceKinds = ['NoShow', 'Late', 'EarlyLeave', 'Unavailable'] as const
export const caseReasons = ['NotStated', 'Personal', 'ApprovedLeave', 'Other'] as const
export const importColumns = ['employeeNo', 'workDate', 'shiftCode', 'start', 'end', 'breakMinutes'] as const
export type MyShift = { assignmentId: string; rosterId: string; company: string; zoneId: string; templateName: string; workDate: string; startAt: string; endAt: string; breakMinutes: number | null; acknowledgement: Answer | null
  attendance: Attendance | null; version: number; allowedActions: ('Acknowledge' | 'Swap' | 'Unavailable' | 'Late')[] }
export type SwapOption = { assignmentId: string; rosterId: string; employeeNo: string; person: PersonLabel | null; templateName: string; workDate: string; startAt: string; endAt: string }
type CaseSide = Omit<SwapOption, 'rosterId'>
const caseActions = ['Accept', 'Decline', 'Cancel', 'Apply', 'Reject', 'Confirm', 'Return'] as const
export type ShiftCase = { id: string; rosterId: string; kind: 'Swap' | typeof absenceKinds[number]; source: CaseSide; counter: CaseSide | null; reasonCode: typeof caseReasons[number] | null
  state: 'Requested' | 'Accepted' | 'Applied' | 'Reported' | 'Confirmed' | 'Declined' | 'Rejected' | 'Returned' | 'Cancelled'; zoneId: string; createdAt: string; decidedAt: string | null; revision: number; version: number
  allowedActions: typeof caseActions[number][] }
export type MyShifts = { linked: boolean; shifts: MyShift[]; cases: ShiftCase[]; swapOptions: SwapOption[] }
export type AccountLink = { id: string; employmentId: string; personId: string; accountId: string; roles: string[]; state: 'Proposed' | 'Active' | 'Ended' | 'Cancelled'; createdAt: string; approvedAt: string | null; endedAt: string | null
  revision: number; version: number; allowedActions: ('Approve' | 'Refuse' | 'Cancel' | 'End')[] }
type AccountOption = { id: string; roles: string[] }
type AccountLinkList = { items: AccountLink[]; accounts: AccountOption[]; canLink: boolean }
const sideKeys = { assignmentId: guid, employeeNo: text, person: nul(labelShape), templateName: text, workDate: day, startAt: time, endAt: time }, side = rec<CaseSide>(sideKeys)
const case0 = rec<ShiftCase>({ id: guid, rosterId: guid, kind: one(['Swap', ...absenceKinds]), source: side, counter: nul(side), reasonCode: nul(one(caseReasons)),
  state: one(['Requested', 'Accepted', 'Applied', 'Reported', 'Confirmed', 'Declined', 'Rejected', 'Returned', 'Cancelled']), zoneId: text, createdAt: time, decidedAt: nul(time), revision: int, version: int, allowedActions: arr(one(caseActions), 7) })
export const shiftCaseShape: Check<ShiftCase> = (v): v is ShiftCase => case0(v) && (v.kind === 'Swap') === (v.counter !== null)
const mine0 = rec<MyShifts>({ linked: bool, shifts: arr(rec<MyShift>({ assignmentId: guid, rosterId: guid, company: text, zoneId: text, templateName: text, workDate: day, startAt: time, endAt: time, breakMinutes: nul(int),
  acknowledgement: nul(answer), attendance: nul(attendanceShape), version: int, allowedActions: arr(one(['Acknowledge', 'Swap', 'Unavailable', 'Late']), 4) }), 300), cases: arr(shiftCaseShape, 100),
  swapOptions: arr(rec<SwapOption>({ ...sideKeys, rosterId: guid }), 500) })
// An account without a confirmed person has no shifts of anybody.
export const myShiftsShape: Check<MyShifts> = (v): v is MyShifts => mine0(v) && (v.linked || v.shifts.length + v.cases.length + v.swapOptions.length === 0)
const accountLinksShape = rec<AccountLinkList>({ items: arr(rec<AccountLink>({ id: guid, employmentId: guid, personId: guid, accountId: guid, roles: arr(text, 100), state: one(['Proposed', 'Active', 'Ended', 'Cancelled']),
  createdAt: time, approvedAt: nul(time), endedAt: nul(time), revision: int, version: int, allowedActions: arr(one(['Approve', 'Refuse', 'Cancel', 'End']), 4) }), 50),
  accounts: arr(rec<AccountOption>({ id: guid, roles: arr(text, 100) }), 5000), canLink: bool })

// Hours only: no name, no money and no reason. A value that a spreadsheet would run as a formula is written as text.
const cell = (v: string | number | null) => { const s = v === null ? '' : String(v); return `"${(/^[=+\-@\t\r]/.test(s) ? "'" + s : s).replaceAll('"', '""')}"` }
export const attendanceCsv = (x: AttendanceSheet) => '\uFEFF' + [['employeeNo', 'workDate', 'shiftCode', 'plannedFrom', 'plannedTo', 'actualFrom', 'actualTo', 'breakMinutes', 'workedMinutes', 'state'],
  ...x.rows.map(r => [r.employeeNo, r.workDate, r.templateCode, r.plannedFrom, r.plannedTo, r.attendance?.actualFrom ?? null, r.attendance?.actualTo ?? null, r.attendance?.breakMinutes ?? null, r.attendance?.workedMinutes ?? null,
    r.attendance?.state ?? null])].map(row => row.map(cell).join(',')).join('\r\n') + '\r\n'

const path = (name: string, filters: Record<string, string>) => {
  const p = new URLSearchParams(Object.entries(filters).filter(([, v]) => v)).toString()
  return `hr/${name}${p && '?' + p}`
}
const same = (id: string) => (x: { id: string }) => x.id.toLowerCase() === id.toLowerCase()
type Filters = { legalEntityId?: string; state?: string }
export const shiftApi = {
  templates: async (filters: Filters, signal: AbortSignal): Promise<Listed<ShiftTemplate>> => decodeHr(listed(shiftTemplateShape), await request<unknown>(path('shift-templates', filters), signal)),
  rosters: async (filters: Filters, signal: AbortSignal): Promise<Listed<RosterSummary>> => decodeHr(listed(rosterSummaryShape), await request<unknown>(path('shift-rosters', filters), signal)),
  roster: async (id: string, signal: AbortSignal) => decodeHr(rosterShape, await request<unknown>(`hr/shift-rosters/${id}`, signal), x => same(id)(x) && same(id)(x.roster)),
  mine: async (signal: AbortSignal) => decodeHr(myShiftsShape, await request<unknown>('hr/my-shifts', signal)),
  cases: async (id: string, signal: AbortSignal): Promise<Listed<ShiftCase>> => decodeHr(listed(shiftCaseShape), await request<unknown>(`hr/shift-rosters/${id}/cases`, signal)),
  accounts: async (employmentId: string, signal: AbortSignal) => decodeHr(accountLinksShape, await request<unknown>(path('person-accounts', { employmentId }), signal)),
  attendance: async (id: string, signal: AbortSignal) => decodeHr(attendanceSheetShape, await request<unknown>(`hr/shift-rosters/${id}/attendance`, signal), x => same(id)(x.roster)),
}
