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
  startTime: string; endTime: string; endDayOffset: number; requiredCount: number; state: typeof templateStates[number]; approvedAt: string | null; revision: number; version: number
  allowedActions: typeof templateActions[number][]; stateChanges: StateChange[] | null }
export const shiftTemplateShape = rec<ShiftTemplate>({ id: guid, seriesId: guid, revisionNo: int, legalEntityId: guid, code: text, name: text, workCategory: one(workCategories),
  startTime: clock, endTime: clock, endDayOffset: int, requiredCount: int, state: one(templateStates), approvedAt: nul(time), revision: int, version: int,
  allowedActions: arr(one(templateActions), 5), stateChanges: nul(arr(changeShape)) })

export type RosterSummary = { id: string; seriesId: string; revisionNo: number; legalEntityId: string; departmentId: string | null; departmentCode: string | null; departmentName: string | null
  periodFrom: string; periodTo: string; zoneId: string; state: typeof rosterStates[number]; submittedAt: string | null; publishedAt: string | null; revision: number; version: number }
export const rosterSummaryShape = rec<RosterSummary>({ id: guid, seriesId: guid, revisionNo: int, legalEntityId: guid, departmentId: nul(guid), departmentCode: nul(text), departmentName: nul(text),
  periodFrom: day, periodTo: day, zoneId: text, state: one(rosterStates), submittedAt: nul(time), publishedAt: nul(time), revision: int, version: int })

const rosterActions = ['Amend', 'Submit', 'Cancel', 'Withdraw', 'Publish', 'Return', 'Revise'] as const
export type RosterAction = typeof rosterActions[number]
type ShiftPerson = { assignmentId: string; employmentId: string; personId: string; person: PersonLabel | null; conflicts: typeof conflictKinds[number][] }
export type Shift = { id: string; templateId: string; templateCode: string; templateName: string; workCategory: typeof workCategories[number]; workDate: string; startAt: string; endAt: string
  requiredCount: number; started: boolean; people: ShiftPerson[] }
type RosterVersion = { id: string; revisionNo: number; state: typeof rosterStates[number]; publishedAt: string | null }
export type Roster = { id: string; roster: RosterSummary; shifts: Shift[]; versions: RosterVersion[]; blocker: string | null; hiddenConflicts: typeof conflictKinds[number][]; notConfigured: string[]
  allowedActions: RosterAction[]; stateChanges: StateChange[] | null }
const roster0 = rec<Roster>({ id: guid, roster: rosterSummaryShape,
  shifts: arr(rec<Shift>({ id: guid, templateId: guid, templateCode: text, templateName: text, workCategory: one(workCategories), workDate: day, startAt: time, endAt: time, requiredCount: int, started: bool,
    people: arr(rec<ShiftPerson>({ assignmentId: guid, employmentId: guid, personId: guid, person: nul(labelShape), conflicts: arr(one(conflictKinds), 4) }), 1000) }), 200),
  versions: arr(rec<RosterVersion>({ id: guid, revisionNo: int, state: one(rosterStates), publishedAt: nul(time) }), 500), blocker: nul(text), hiddenConflicts: arr(one(conflictKinds), 4),
  notConfigured: arr(text, 16), allowedActions: arr(one(rosterActions), 7), stateChanges: nul(arr(changeShape)) })
// A kind that this reader may not see never appears as a mark.
export const rosterShape: Check<Roster> = (v): v is Roster => roster0(v) && v.shifts.every(s => s.people.every(p => p.conflicts.every(c => !v.hiddenConflicts.includes(c))))

const attendanceActions = ['Edit', 'Verify', 'Return', 'Annul'] as const
export type AttendanceAction = typeof attendanceActions[number]
const anySource = [...sourceKinds, 'Synthetic'] as const
export type Attendance = { id: string; assignmentId: string; actualFrom: string; actualTo: string | null; sourceKind: typeof anySource[number]; sourceRef: string
  state: 'Recorded' | 'Returned' | 'Verified' | 'Annulled'; recordedAt: string; verifiedAt: string | null; revision: number; version: number; allowedActions: AttendanceAction[]; stateChanges: StateChange[] | null }
const attendance0 = rec<Attendance>({ id: guid, assignmentId: guid, actualFrom: time, actualTo: nul(time), sourceKind: one(anySource), sourceRef: text,
  state: one(['Recorded', 'Returned', 'Verified', 'Annulled']), recordedAt: time, verifiedAt: nul(time), revision: int, version: int, allowedActions: arr(one(attendanceActions), 4),
  stateChanges: nul(arr(changeShape)) })
// A verified record always has an end: an open one is unknown and not verified.
export const attendanceShape: Check<Attendance> = (v): v is Attendance => attendance0(v) && (v.state !== 'Verified' || v.actualTo !== null)
export type AttendanceRow = { assignmentId: string; personId: string; person: PersonLabel | null; templateCode: string; templateName: string; workDate: string; plannedFrom: string; plannedTo: string
  canRecord: boolean; attendance: Attendance | null; annulledCount: number; workRestVesselIds: string[] }
export type AttendanceSheet = { roster: RosterSummary; rows: AttendanceRow[]; notConfigured: string[] }
export const attendanceSheetShape = rec<AttendanceSheet>({ roster: rosterSummaryShape, rows: arr(rec<AttendanceRow>({ assignmentId: guid, personId: guid, person: nul(labelShape), templateCode: text,
  templateName: text, workDate: day, plannedFrom: time, plannedTo: time, canRecord: bool, attendance: nul(attendanceShape), annulledCount: int, workRestVesselIds: arr(guid) }), 1000),
  notConfigured: arr(text, 16) })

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
  attendance: async (id: string, signal: AbortSignal) => decodeHr(attendanceSheetShape, await request<unknown>(`hr/shift-rosters/${id}/attendance`, signal), x => same(id)(x.roster)),
}
