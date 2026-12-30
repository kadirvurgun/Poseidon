import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { PeopleWorkspace, readPeopleRoute } from './PeopleWorkspace'
import { daysOf } from './HrShiftScreens'
import { decodeHr } from './hr-api'
import { attendanceCsv, attendanceSheetShape, attendanceShape, myShiftsShape, rosterShape, shiftCaseShape, shiftTemplateShape } from './hr-shift-api'
import { changeAppLanguage } from '../i18n'

// SCREENS-HR-SHIFT: the shift section of people-workspace. Fictional people and companies only.
const actorId = '44444444-4444-4444-8444-444444444444', tenantId = '55555555-5555-4555-8555-555555555555', companyId = '22222222-2222-4222-8222-222222222222'
const id = '11111111-1111-4111-8111-111111111111', employmentId = '33333333-3333-4333-8333-333333333333', templateId = '66666666-6666-4666-8666-666666666666'
const personId = '77777777-7777-4777-8777-777777777777', shiftId = '88888888-8888-4888-8888-888888888888', assignmentId = '99999999-9999-4999-8999-999999999999'
const attendanceId = 'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa', vesselId = 'bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb'
const from = '2027-02-01T05:00:00Z', to = '2027-02-01T14:00:00Z'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const person = { id: personId, displayName: 'FICTIONAL Person', nameState: 'Visible' }
const template = (patch: object = {}) => ({ id: templateId, seriesId: templateId, revisionNo: 1, legalEntityId: companyId, code: 'SYN-DAY', name: 'FICTIONAL day', workCategory: 'Other', startTime: '08:00', endTime: '17:00',
  endDayOffset: 0, requiredCount: 1, breakMinutes: null, state: 'Draft', approvedAt: null, revision: 1, version: 5, allowedActions: ['Edit', 'Cancel'], stateChanges: [], ...patch })
const summary = (patch: object = {}) => ({ id, seriesId: id, revisionNo: 1, legalEntityId: companyId, departmentId: null, departmentCode: null, departmentName: null, periodFrom: '2027-02-01', periodTo: '2027-02-03',
  zoneId: 'Europe/Istanbul', state: 'Draft', submittedAt: null, publishedAt: null, closingState: 'Open', closedAt: null, revision: 1, version: 9, ...patch })
const shift = (patch: object = {}) => ({ id: shiftId, templateId, templateCode: 'SYN-DAY', templateName: 'FICTIONAL day', workCategory: 'Other', workDate: '2027-02-01', startAt: from, endAt: to, requiredCount: 2,
  started: false, people: [{ assignmentId, employmentId, personId, person, conflicts: ['PlannedLeave'], acknowledgement: null }], ...patch })
const roster = (patch: object = {}, head: object = {}) => ({ id, roster: summary(head), shifts: [shift()], versions: [{ id, revisionNo: 1, state: 'Draft', publishedAt: null }], blocker: 'hr_shift_unfilled',
  hiddenConflicts: ['Absence'], workTimeRule: null, violations: [], notConfigured: ['DailyLimit', 'PersonReservation'], allowedActions: ['Amend', 'Submit', 'Cancel'], stateChanges: [], ...patch })
const attendance = (patch: object = {}) => ({ id: attendanceId, assignmentId, actualFrom: from, actualTo: to, breakMinutes: 30, workedMinutes: 510, previousId: null, statement: null, sourceKind: 'Document', sourceRef: 'REG-1', state: 'Recorded', recordedAt: to, verifiedAt: null, revision: 1,
  version: 3, allowedActions: ['Verify', 'Return'], stateChanges: [], ...patch })
const sheet = (patch: object = {}) => ({ roster: summary({ state: 'Published', publishedAt: from }), rows: [{ assignmentId, personId, person, templateCode: 'SYN-DAY', templateName: 'FICTIONAL day', workDate: '2027-02-01',
  plannedFrom: from, plannedTo: to, employeeNo: 'SYN-1', canRecord: false, attendance: null, correction: null, annulledCount: 0, workRestVesselIds: [], ...patch }],
  totals: [{ personId, person, employeeNo: 'SYN-1', plannedMinutes: 540, workedMinutes: null, overtimeMinutes: null, withoutVerified: 1 }], workTimeRule: null, closingBlocker: 'hr_shift_attendance_missing', canImport: false,
  notConfigured: ['BreakRules', 'Overtime'], allowedActions: [] })
const employment = { id: employmentId, personId, legalEntityId: companyId, employeeNo: 'SYN-1', employmentType: 'Employee', canApprove: false, startAt: '2026-01-01T00:00:00Z', endAt: null, state: 'Active', activatedAt: from,
  revision: 2, version: 3, stateChanges: null, person }
const caps = { legalEntityRead: false, legalEntityWrite: false, personRead: true, personWrite: false, personVerify: false, identityWrite: false, employmentRead: true, employmentWrite: false,
  employmentApprove: false, organizationRead: false, organizationWrite: false, organizationApprove: false, assignmentRead: false, assignmentWrite: false, assignmentApprove: false, actualRecord: false, credentialRead: false }
const leave = { read: false, write: false, approve: false, cancelApprove: false, typeWrite: false, balanceWrite: false, balanceApprove: false, calendarRead: false, absenceRead: false, absenceCapture: false, absenceVerify: false }
const all = { templateRead: true, templateWrite: true, templateApprove: true, rosterRead: true, rosterWrite: true, rosterApprove: true, attendanceRead: true, attendanceCapture: true, attendanceVerify: true, self: true, accountWrite: true, accountApprove: true }
const none = Object.fromEntries(Object.keys(all).map(k => [k, false])) as typeof all

const fetcher = vi.fn()
let shifts = all, templates = [template()], card = roster(), page = sheet(), mine: object = {}, cases: object[] = [], accounts: object = {}, reply = () => json({ id })
let writes: { url: string; init: RequestInit }[] = []
const body = (i: number) => JSON.parse(String(writes[i].init.body)) as Record<string, unknown>
const reads = (part: string) => fetcher.mock.calls.map(([url]) => String(url)).filter(url => url.includes(part))
const open = (path: string) => { history.replaceState(null, '', '/app/people-workspace/' + path); render(<PeopleWorkspace/>) }
const form = (name: string) => screen.findByRole('form', { name, hidden: true })
const noForm = (name: string) => expect(screen.queryByRole('form', { name, hidden: true })).toBeNull()
beforeEach(async () => {
  await changeAppLanguage('en', false)
  Object.defineProperty(navigator, 'onLine', { value: true, configurable: true })
  shifts = all; templates = [template()]; card = roster(); page = sheet(); cases = []; accounts = { items: [], accounts: [], canLink: false }; reply = () => json({ id }); writes = []
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId, tenantId, csrfToken: 'synthetic-only' })
    if (init?.method === 'POST' || init?.method === 'PUT') { writes.push({ url, init }); return reply() }
    if (url.endsWith('hr/workspace')) return json({ capabilities: caps, legalEntities: [{ id: companyId, code: 'DEMO', name: 'FICTIONAL company', status: 'Active', hrTimeZone: 'Europe/Istanbul' }],
      vessels: [{ id: vesselId, code: 'DEMO-SHIP', name: 'FICTIONAL ship' }], positions: [], truncated: false, leave, shifts, rules: { read: false, write: false, approve: false },
      contracts: { read: false, write: false, verify: false, activate: false, typeWrite: false, transferRead: false, transferWrite: false, transferApprove: false } })
    if (url.includes('hr/shift-templates')) return json({ items: templates, truncated: false })
    if (/hr\/shift-rosters(?:\?|$)/.test(url)) return json({ items: [summary()], truncated: false })
    if (url.endsWith(`hr/shift-rosters/${id}`)) return json(card)
    if (url.endsWith(`hr/shift-rosters/${id}/attendance`)) return json(page)
    if (url.endsWith(`hr/employments/${employmentId}`)) return json(employment)
    if (/hr\/(exit-plans|transfers|contracts)\?/.test(url)) return json({ items: [], truncated: false })
    if (url.includes('hr/employments?')) return json({ items: [employment, { ...employment, id: personId, employeeNo: 'SYN-2', state: 'Draft' }], truncated: false })
    if (url.endsWith('hr/my-shifts')) return json(mine)
    if (url.endsWith('/cases')) return json({ items: cases, truncated: false })
    if (url.includes('hr/person-accounts?')) return json(accounts)
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })

it('accepts only closed shapes', () => {
  expect(decodeHr(shiftTemplateShape, template()).startTime).toBe('08:00')
  for (const patch of [{ startTime: '24:00' }, { workCategory: 'Overtime' }, { state: 'Approved' }, { overtimeRate: 1 }]) expect(() => decodeHr(shiftTemplateShape, template(patch))).toThrow()
  expect(decodeHr(rosterShape, roster()).shifts).toHaveLength(1)
  // A conflict kind the reader may not see can not be marked on a person.
  expect(() => decodeHr(rosterShape, roster({ hiddenConflicts: ['PlannedLeave'] }))).toThrow()
  expect(() => decodeHr(rosterShape, roster({}, { periodFrom: '2027-02-01T00:00:00Z' }))).toThrow()
  expect(decodeHr(attendanceShape, attendance({ actualTo: null, workedMinutes: null })).actualTo).toBeNull()
  for (const patch of [{ actualTo: null }, { breakMinutes: null }, { state: 'Verified', verifiedAt: to, statement: 'Disputed' }]) expect(() => decodeHr(attendanceShape, attendance(patch))).toThrow()
  expect(() => decodeHr(attendanceShape, attendance({ actualTo: null, workedMinutes: null, state: 'Verified', verifiedAt: to }))).toThrow()
  expect(() => decodeHr(attendanceSheetShape, sheet({ leaveType: 'x' }))).toThrow()
})

it('reads closed shift routes without any query and lists calendar days without a zone', () => {
  const at = (path: string) => readPeopleRoute('/app/people-workspace/shifts' + path)
  expect(at('')).toEqual({ view: 'shifts', shifts: { page: 'rosters' } })
  expect(at('/templates')).toEqual({ view: 'shifts', shifts: { page: 'templates' } })
  expect(at(`/${id}`)).toEqual({ view: 'shifts', shifts: { page: 'roster', id } })
  expect(at(`/${id}/attendance`)).toEqual({ view: 'shifts', shifts: { page: 'attendance', id } })
  for (const path of ['?state=Draft', '/x', `/templates/${id}`, `/${id}/x`, `/${id}/attendance/x`, '/mine/x']) expect(at(path).view).toBe('invalid')
  expect(daysOf('2027-03-27', '2027-03-30')).toEqual(['2027-03-27', '2027-03-28', '2027-03-29', '2027-03-30'])
  expect(daysOf('2027-01-01', '2027-12-31')).toHaveLength(62)
})

it('shows no shift section without a shift permission and requests nothing', async () => {
  shifts = none; open('shifts')
  expect(await screen.findByText('You are not authorized to see this section.')).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'Shifts' })).toBeNull()
  expect(reads('hr/shift-')).toHaveLength(0)
})

it('saves a new template and tells an author that another person must approve', async () => {
  const user = userEvent.setup(); open('shifts/templates')
  // UAT5: a template opens in the side panel of the grid; a new template is entered there too.
  await user.click(await screen.findByRole('button', { name: 'FICTIONAL day' }))
  expect(await screen.findByText(/Another person must decide/)).toBeTruthy()
  noForm('Approve')
  await user.click(screen.getByRole('button', { name: 'Add shift template' }))
  const f = within(await form('Add shift template')); expect(screen.getByTestId('shift-template-new')).toBeInTheDocument()
  await user.selectOptions(f.getByLabelText(/^Company/), companyId); await user.type(f.getByLabelText(/^Code/), 'SYN-NIGHT'); await user.type(f.getByLabelText(/^Name/), 'FICTIONAL night')
  await user.selectOptions(f.getByLabelText(/^Work category/), 'Maintenance'); await user.type(f.getByLabelText(/^Start time/), '22:00'); await user.type(f.getByLabelText(/^End time/), '06:00')
  await user.clear(f.getByLabelText(/^Days until the end/)); await user.type(f.getByLabelText(/^Days until the end/), '1')
  await user.click(f.getByRole('button', { name: 'Save draft' }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(writes[0].url).toMatch(/hr\/shift-templates$/)
  expect(body(0)).toEqual({ legalEntityId: companyId, code: 'SYN-NIGHT', name: 'FICTIONAL night', workCategory: 'Maintenance', startTime: '22:00', endTime: '06:00', endDayOffset: 1, requiredCount: 1, breakMinutes: null })
})

it('changes an approved template only as a new version', async () => {
  templates = [template({ state: 'Active', approvedAt: from, allowedActions: ['Revise', 'Retire'] })]
  const user = userEvent.setup(); open('shifts/templates')
  await user.click(await screen.findByRole('button', { name: 'FICTIONAL day' }))
  const f = within(await form('New version'))
  noForm('Edit draft')
  await user.click(f.getByRole('button', { name: 'Save draft', hidden: true }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(body(0)).toEqual({ revisionOfId: templateId, name: 'FICTIONAL day', workCategory: 'Other', startTime: '08:00', endTime: '17:00', endDayOffset: 0, requiredCount: 1, breakMinutes: null })
})

it('creates a plan for the whole company when departments may not be read', async () => {
  const user = userEvent.setup(); open('shifts')
  await user.selectOptions(await screen.findByLabelText('Company', { selector: '#roster-new-company' }), companyId)
  const f = within(await form('New shift plan'))
  expect(f.getByText(/You may not see departments/)).toBeTruthy()
  expect(reads('departments')).toHaveLength(0)
  await user.type(f.getByLabelText(/^First day/), '2027-02-01'); await user.type(f.getByLabelText(/^Last day/), '2027-02-07')
  await user.click(f.getByRole('button', { name: 'Save draft' }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(body(0)).toEqual({ legalEntityId: companyId, departmentId: null, periodFrom: '2027-02-01', periodTo: '2027-02-07' })
  await waitFor(() => expect(window.location.pathname).toBe(`/app/people-workspace/shifts/${id}`))
})

it('shows conflicts, the server blocker and missing rules without calling anything checked', async () => {
  open(`shifts/${id}`)
  expect(await screen.findByText(/Some places are not filled/)).toBeTruthy()
  expect(screen.getByText('Planned leave')).toBeTruthy()
  expect(screen.getByText(/You are not authorized to see: Absence/)).toBeTruthy()
  expect(screen.getByText('Places filled: 1 / 2')).toBeTruthy()
  const missing = within(screen.getByRole('region', { name: 'Not set up' }))
  expect(missing.getByText('Limit for one day')).toBeTruthy(); expect(missing.getByText(/This is not an approval/)).toBeTruthy()
  expect(document.querySelector('[data-tone="success"]')).toBeNull()
  for (const name of ['Publish', 'Send back', 'New version']) noForm(name)
})

it('adds shifts only for the days the planner ticks and assigns only active employment', async () => {
  templates = [template({ state: 'Active', approvedAt: from, allowedActions: [] })]
  const user = userEvent.setup(); open(`shifts/${id}`)
  const add = within(await form('Add shifts'))
  expect(add.getByRole('button', { name: 'Add shifts', hidden: true })).toHaveProperty('disabled', true)
  const days = add.getAllByRole('checkbox', { hidden: true })
  expect(days).toHaveLength(3); expect(days.every(x => !(x as HTMLInputElement).checked)).toBe(true)
  await user.selectOptions(add.getByLabelText(/^Shift template/), templateId); await user.click(days[2]); await user.click(days[0])
  await user.click(add.getByRole('button', { name: 'Add shifts', hidden: true }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(writes[0].url).toMatch(new RegExp(`hr/shift-rosters/${id}/amendments$`))
  expect(body(0)).toEqual({ expectedVersion: 9, action: 'AddShifts', templateId, workDates: ['2027-02-01', '2027-02-03'], requiredCount: null, fold: null })
  const assign = within(await form('Assign a person'))
  expect(assign.queryByRole('option', { name: /SYN-2/, hidden: true })).toBeNull()
  await user.selectOptions(assign.getByLabelText(/^Employment/), employmentId); await user.click(assign.getByRole('checkbox', { hidden: true }))
  await user.click(assign.getByRole('button', { name: 'Assign a person', hidden: true }))
  await waitFor(() => expect(writes).toHaveLength(2))
  expect(body(1)).toEqual({ expectedVersion: 9, action: 'Assign', employmentId, shiftIds: [shiftId] })
})

it('publishes without a reason, returns with a closed reason, and offers neither to an author', async () => {
  card = roster({ blocker: null, allowedActions: ['Publish', 'Return'] }, { state: 'InReview', submittedAt: from })
  const user = userEvent.setup(); open(`shifts/${id}`)
  const back = within(await form('Send back'))
  expect(screen.queryByRole('button', { name: 'Take out' })).toBeNull()
  await user.click(back.getByRole('button', { name: 'Send back', hidden: true }))
  expect(writes).toHaveLength(0)
  await user.click(within(await form('Publish')).getByRole('button', { name: 'Publish', hidden: true }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(writes[0].url).toMatch(new RegExp(`hr/shift-rosters/${id}/decision$`))
  expect(body(0)).toEqual({ expectedVersion: 9, action: 'Publish', reasonCode: null })
})

it('explains to an author why publishing is not offered', async () => {
  card = roster({ blocker: null, allowedActions: ['Withdraw'] }, { state: 'InReview', submittedAt: from }); open(`shifts/${id}`)
  expect(await screen.findByText(/Another person must decide/)).toBeTruthy()
  noForm('Publish')
})

it('changes a published plan by a new version and opens it', async () => {
  card = roster({ blocker: null, allowedActions: ['Revise'] }, { state: 'Published', publishedAt: from })
  reply = () => json({ id: shiftId })
  const user = userEvent.setup(); open(`shifts/${id}`)
  const f = within(await form('New version'))
  expect(screen.getByText(/does not prove that anyone worked/)).toBeTruthy()
  noForm('Add shifts')
  await user.click(f.getByRole('button', { name: 'New version', hidden: true }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(writes[0].url).toMatch(/\/revisions$/); expect(body(0)).toEqual({ expectedVersion: 9 })
  await waitFor(() => expect(window.location.pathname).toBe(`/app/people-workspace/shifts/${shiftId}`))
})

it('records attendance with typed times; the plan fills nothing in', async () => {
  page = sheet({ canRecord: true })
  const user = userEvent.setup(); open(`shifts/${id}/attendance`)
  const f = within(await form('Record attendance'))
  expect(screen.getByText('No record')).toBeTruthy()
  expect((f.getByLabelText(/^Actual start/) as HTMLInputElement).value).toBe('')
  await user.type(f.getByLabelText(/^Actual start/), '2027-02-01T08:10'); await user.selectOptions(f.getByLabelText(/^Source \(required\)/), 'Document'); await user.type(f.getByLabelText(/^Source reference/), 'REG-2')
  await user.click(f.getByRole('button', { name: 'Save', hidden: true }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(writes[0].url).toMatch(/hr\/shift-attendance$/)
  expect(body(0)).toEqual({ assignmentId, actualFrom: '2027-02-01T05:10:00.000Z', actualTo: null, breakMinutes: null, sourceKind: 'Document', sourceRef: 'REG-2' })
})

it('verifies attendance as a separate step', async () => {
  page = sheet({ attendance: attendance() })
  const user = userEvent.setup(); open(`shifts/${id}/attendance`)
  const f = within(await form('Verify attendance'))
  expect(screen.getByText('Statement by the person').parentElement?.textContent).toContain('Not recorded')
  await user.click(f.getByRole('button', { name: 'Verify attendance', hidden: true }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(writes[0].url).toMatch(new RegExp(`hr/shift-attendance/${attendanceId}/decision$`))
  expect(body(0)).toEqual({ expectedVersion: 3, action: 'Verify', reasonCode: null })
})

it('links to the crew work and rest screen and never copies those hours', async () => {
  page = sheet({ workRestVesselIds: [vesselId] })
  open(`shifts/${id}/attendance`)
  expect((await screen.findByRole('link', { name: /FICTIONAL ship/ })).getAttribute('href')).toBe(`/app/watchkeeping/${vesselId}`)
  expect(reads('work-rest')).toHaveLength(0)
})

it('tells an author of attendance that another person must verify', async () => {
  page = sheet({ attendance: attendance({ allowedActions: ['Edit'] }) }); open(`shifts/${id}/attendance`)
  expect(await screen.findByText(/Another person must decide/)).toBeTruthy()
  noForm('Verify attendance'); expect(await form('Correct')).toBeTruthy()
})

const side = { assignmentId, employeeNo: 'SYN-1', person: null, templateName: 'FICTIONAL day', workDate: '2027-02-01', startAt: from, endAt: to }
const other = { ...side, assignmentId: shiftId, employeeNo: 'SYN-2', workDate: '2027-02-02' }
const request = (patch: object = {}) => ({ id: templateId, rosterId: id, kind: 'Swap', source: side, counter: other, reasonCode: 'Personal', state: 'Requested', zoneId: 'Europe/Istanbul', createdAt: from, decidedAt: null, revision: 1, version: 4, allowedActions: [], ...patch })
const own = (patch: object = {}) => ({ linked: true, shifts: [{ assignmentId, rosterId: id, company: 'FICTIONAL company', zoneId: 'Europe/Istanbul', templateName: 'FICTIONAL day', workDate: '2027-02-01', startAt: from, endAt: to, breakMinutes: 30,
  acknowledgement: null, attendance: attendance({ allowedActions: ['State'] }), version: 7, allowedActions: ['Acknowledge', 'Swap', 'Unavailable'], ...patch }], cases: [], swapOptions: [{ ...other, rosterId: id }] })

it('opens only the own shifts for a person without any other shift permission and explains a missing link', async () => {
  shifts = { ...none, self: true }; mine = { linked: false, shifts: [], cases: [], swapOptions: [] }; open('shifts/mine')
  expect(await screen.findByText(/not linked to a person yet/)).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'Shift plans' })).toBeNull(); expect(reads('hr/shift-')).toHaveLength(0)
  // Shifts of somebody are never accepted for an account without a confirmed person.
  expect(() => decodeHr(myShiftsShape, { ...own(), linked: false })).toThrow()
  expect(() => decodeHr(shiftCaseShape, request({ counter: null }))).toThrow()
})

it('answers the own shift, asks a colleague for a swap and disputes wrong times', async () => {
  shifts = { ...none, self: true }; mine = own(); const user = userEvent.setup(); open('shifts/mine')
  await user.click(await screen.findByRole('button', { name: 'I will come' }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(writes[0].url).toMatch(new RegExp(`hr/my-shifts/${assignmentId}/acknowledgement$`)); expect(body(0)).toEqual({ expectedVersion: 7, choice: 'Accepted' })
  const swap = within(await form('Ask for a swap'))
  await user.selectOptions(swap.getByLabelText(/^Shift of the colleague/), shiftId); await user.selectOptions(swap.getByLabelText(/^Reason/), 'Personal')
  await user.click(swap.getByRole('button', { name: 'Ask for a swap', hidden: true }))
  await waitFor(() => expect(writes).toHaveLength(2))
  expect(writes[1].url).toMatch(/hr\/my-shifts\/cases$/); expect(body(1)).toEqual({ kind: 'Swap', assignmentId, counterAssignmentId: shiftId, reasonCode: 'Personal' })
  await user.click(await screen.findByRole('button', { name: 'These times are wrong' }))
  await waitFor(() => expect(writes).toHaveLength(3))
  expect(writes[2].url).toMatch(new RegExp(`my-shifts/attendance/${attendanceId}/statement$`)); expect(body(2)).toEqual({ expectedVersion: 3, choice: 'Disputed' })
})

it('lets the planner decide an agreed swap and tells an involved person that another one decides', async () => {
  card = roster({ blocker: null, allowedActions: [] }, { state: 'Published', publishedAt: from }); cases = [request({ state: 'Accepted', allowedActions: ['Apply', 'Reject'] }), request({ id: vesselId, state: 'Accepted' })]
  const user = userEvent.setup(); open(`shifts/${id}`)
  const list = within(await screen.findByRole('region', { name: 'Swaps and absences' }))
  expect(list.getAllByText(/Another person must decide/)).toHaveLength(1)
  await user.click(list.getByRole('button', { name: 'Approve swap' }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(writes[0].url).toMatch(new RegExp(`hr/shift-cases/${templateId}/decision$`)); expect(body(0)).toEqual({ expectedVersion: 4, action: 'Apply' })
})

it('writes a weekly pattern and shows the company rule and what is outside it', async () => {
  templates = [template({ state: 'Active', approvedAt: from, allowedActions: [] })]
  card = roster({ blocker: 'hr_work_time_violation', workTimeRule: { id: vesselId, code: 'SYN-WT', name: 'FICTIONAL rule', revisionNo: 2 }, violations: [{ personId, person, kind: 'Rest', day: '2027-02-02', minutes: 600, limit: 660 }] })
  const user = userEvent.setup(); open(`shifts/${id}`)
  expect((await screen.findByRole('region', { name: 'Outside the company limits' })).textContent).toContain('10 hr (company limit: 11 hr)')
  expect(screen.getByText(/no proof that the plan follows the law/)).toBeInTheDocument() // UAT-QA-031: the disclaimer sits in the About note
  expect(document.querySelector('[data-work-time-rule]')?.textContent).toContain('FICTIONAL rule')
  const f = within(await form('Add a weekly pattern'))
  await user.selectOptions(f.getByLabelText(/^Shift template/), templateId); await user.selectOptions(f.getByLabelText(/^Holidays/), 'true')
  await user.click(f.getByRole('checkbox', { name: 'Monday', hidden: true })); await user.click(f.getByRole('checkbox', { name: 'Wednesday', hidden: true }))
  await user.click(f.getByRole('button', { name: 'Add a weekly pattern', hidden: true }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(body(0)).toEqual({ expectedVersion: 9, action: 'GenerateShifts', templateId, from: '2027-02-01', to: '2027-02-03', weekdays: [1, 3], everyWeeks: 1, skipHolidays: true, requiredCount: null })
})

it('corrects a verified record as a new one and shows unknown hours as unknown', async () => {
  page = sheet({ attendance: attendance({ state: 'Verified', verifiedAt: to, allowedActions: ['Correct'] }) })
  const user = userEvent.setup(); open(`shifts/${id}/attendance`)
  const f = within(await form('Correct verified attendance'))
  expect((await screen.findByRole('region', { name: 'Hours' })).textContent).toContain('Worked: Unknown · Overtime: Unknown')
  expect(screen.getByText(/neither verified attendance nor a confirmed absence/)).toBeTruthy(); noForm('Ask to close')
  await user.click(f.getByRole('button', { name: 'Save', hidden: true }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(body(0)).toEqual({ assignmentId, correctsId: attendanceId, actualFrom: from, actualTo: to, breakMinutes: 30, sourceKind: 'Document', sourceRef: 'REG-1' })
})

it('shows planned hours as unknown when a planned break is unknown', async () => {
  const base = sheet(); page = { ...base, totals: base.totals.map(x => ({ ...x, plannedMinutes: null })) } as unknown as typeof page; open(`shifts/${id}/attendance`)
  expect((await screen.findByRole('region', { name: 'Hours' })).textContent).toContain('Planned: Unknown')
})

it('imports a file and names its wrong lines', async () => {
  page = { ...sheet(), canImport: true } as typeof page
  reply = () => json({ code: 'hr_attendance_import_invalid', errors: { lines: ['3:assignment_unknown'] } }, 400)
  const user = userEvent.setup({ applyAccept: false }); open(`shifts/${id}/attendance`)
  const f = within(await form('Import attendance from a file')), file = new File(['x'], 'hours.csv', { type: 'text/csv' })
  Object.defineProperty(file, 'text', { value: async () => 'employeeNo;workDate' })
  await user.type(f.getByLabelText(/^Source reference/), 'FILE-1'); await user.upload(f.getByLabelText('CSV file'), file)
  await waitFor(() => expect(f.getByRole('button', { name: 'Import attendance from a file', hidden: true })).toHaveProperty('disabled', false))
  await user.click(f.getByRole('button', { name: 'Import attendance from a file', hidden: true }))
  expect(await screen.findByText(/Line 3: No single shift/)).toBeTruthy()
  expect(body(0)).toEqual({ sourceRef: 'FILE-1', csv: 'employeeNo;workDate' })
})

it('exports hours without a name or money and never as a formula', () => {
  const text = attendanceCsv(decodeHr(attendanceSheetShape, sheet({ employeeNo: '=1+1', attendance: attendance() })))
  expect(text).toContain(`"'=1+1","2027-02-01","SYN-DAY"`); expect(text).toContain('"30","510","Recorded"')
  expect(text).not.toContain('FICTIONAL'); expect(text.split('\r\n')[0]).not.toMatch(/pay|salary|rate|cost/i)
})

it('links an account to a person and leaves the approval to somebody else', async () => {
  const link = { id: templateId, employmentId, personId, accountId: vesselId, roles: ['CREW'], state: 'Proposed', createdAt: from, approvedAt: null, endedAt: null, revision: 1, version: 2, allowedActions: ['Cancel'] }
  accounts = { items: [link], accounts: [{ id: actorId, roles: [] }], canLink: true }
  const user = userEvent.setup(); open(`employment/${employmentId}`)
  const part = within(await screen.findByRole('region', { name: 'Account for own shifts' }))
  expect(await part.findByText(/Another person must decide/)).toBeTruthy(); noForm('Approve link')
  const f = within(await form('Link an account')); await user.selectOptions(f.getByLabelText(/^Account/), actorId)
  await user.click(f.getByRole('button', { name: 'Link an account', hidden: true }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(writes[0].url).toMatch(/hr\/person-accounts$/); expect(body(0)).toEqual({ employmentId, accountId: actorId })
})
