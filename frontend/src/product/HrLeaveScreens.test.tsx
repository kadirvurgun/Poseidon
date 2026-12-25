import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { PeopleWorkspace, readPeopleRoute } from './PeopleWorkspace'
import { awayOn, dayStart, leaveCopy } from './HrLeaveScreens'
import { decodeHr } from './hr-api'
import { absenceShape, awayShape, leaveBalanceShape, leaveRequestShape, type AwayItem } from './hr-leave-api'
import { ruleSetShape } from './hr-rule-api'
import { changeAppLanguage } from '../i18n'

// SCREENS-HR-LEAVE: the leave section of people-workspace. Fictional people and companies only.
const actorId = '44444444-4444-4444-8444-444444444444', tenantId = '55555555-5555-4555-8555-555555555555'
const id = '11111111-1111-4111-8111-111111111111', companyId = '22222222-2222-4222-8222-222222222222', employmentId = '33333333-3333-4333-8333-333333333333'
const typeId = '66666666-6666-4666-8666-666666666666', personId = '77777777-7777-4777-8777-777777777777'
const from = '2027-02-01T05:00:00Z', to = '2027-02-06T05:00:00Z'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const person = { id: personId, displayName: 'FICTIONAL Person', nameState: 'Visible' }
const request = (patch: object = {}) => ({ id, employmentId, personId, legalEntityId: companyId, leaveTypeId: typeId, leaveTypeCode: 'SYN', leaveTypeName: 'FICTIONAL leave', balanceMode: 'CompanyLedger',
  fromAt: from, toAt: to, zoneId: 'Europe/Istanbul', declaredMinutes: 2400, personInformed: true, state: 'Submitted', phase: null, submittedAt: from, decidedAt: null, revision: 2, version: 9,
  allowedActions: ['Approve', 'Reject'], person, stateChanges: [], ...patch })
const noRule = { ruleSetId: null, ruleCode: null, ruleName: null, ruleRevisionNo: null, missing: 'hr_leave_rule_missing', accruedThrough: null, canCalculate: false, blocked: 'hr_leave_rule_missing' }
const withRule = { ruleSetId: id, ruleCode: 'SYN-R', ruleName: 'FICTIONAL rule', ruleRevisionNo: 2, missing: null, accruedThrough: '2026-12-31', canCalculate: true, blocked: null }
const accrual = { ruleSetId: id, ruleCode: 'SYN-R', ruleName: 'FICTIONAL rule', ruleRevisionNo: 1, periodFrom: '2026-01-01', periodTo: '2026-12-31', creditedMinutes: 4800, lapsedMinutes: 0 }
const balance = (patch: object = {}) => ({ leaveTypeId: typeId, leaveTypeCode: 'SYN', leaveTypeName: 'FICTIONAL leave', leaveTypeState: 'Active', configured: false, asOf: null, creditedMinutes: null,
  reservedMinutes: null, usedMinutes: null, availableMinutes: null, entries: [], entitlement: noRule, ...patch })
const entry = (patch: object = {}) => ({ id, employmentId, leaveTypeId: typeId, kind: 'Accrual', minutes: 4800, asOf: from, sourceKind: 'Document', sourceRef: 'SYN', state: 'Proposed', proposedBy: actorId, proposedAt: from,
  decidedBy: null, decidedAt: null, version: 6, allowedActions: [], accrual, ...patch })
const rule = (patch: object = {}) => ({ id, seriesId: id, revisionNo: 1, legalEntityId: companyId, kind: 'LeaveEntitlement', code: 'SYN-R', name: 'FICTIONAL rule', effectiveFrom: '2026-01-01', effectiveTo: null,
  leave: { leaveTypeId: typeId, countryCode: null, contractTypeId: null, employmentType: null, basis: 'EmploymentYear', grant: 'PeriodStart', prorate: false, carryOver: 'Limited', carryOverMinutes: 2400,
    tiers: [{ fromYears: 0, minutes: 4800 }, { fromYears: 5, minutes: 7200 }] }, workTime: null, checklist: null, state: 'Draft', approvedAt: null, revision: 1, version: 8, allowedActions: ['Edit', 'Cancel'], stateChanges: [], ...patch })
const absence = (patch: object = {}) => ({ id, employmentId, personId, legalEntityId: companyId, leaveRequestId: null, actualFrom: from, actualTo: null, zoneId: 'UTC', reasonCategory: 'NotProvided',
  sourceKind: 'Document', sourceRef: 'REG-1', state: 'Verified', returnAt: null, recordedAt: from, verifiedAt: from, revision: 2, version: 4, allowedActions: ['RecordReturn'], person, stateChanges: [], ...patch })
const employment = { id: employmentId, personId, legalEntityId: companyId, employeeNo: 'SYN-1', employmentType: 'Employee', canApprove: false, startAt: '2026-01-01T00:00:00Z', endAt: null, state: 'Active', activatedAt: from,
  revision: 2, version: 3, stateChanges: null, person }
const leaveType = { id: typeId, legalEntityId: companyId, code: 'SYN', name: 'FICTIONAL leave', balanceMode: 'CompanyLedger', state: 'Active', approvedAt: from, revision: 2, version: 5, allowedActions: ['Retired'], stateChanges: [] }
const caps = { legalEntityRead: false, legalEntityWrite: false, personRead: true, personWrite: false, personVerify: false, identityWrite: false, employmentRead: true, employmentWrite: false,
  employmentApprove: false, organizationRead: false, organizationWrite: false, organizationApprove: false, assignmentRead: false, assignmentWrite: false, assignmentApprove: false, actualRecord: false, credentialRead: false }
const all = { read: true, write: true, approve: true, cancelApprove: true, typeWrite: true, balanceWrite: true, balanceApprove: true, calendarRead: true, absenceRead: true, absenceCapture: true, absenceVerify: true }
const none = Object.fromEntries(Object.keys(all).map(k => [k, false])) as typeof all
const item = (patch: object = {}) => ({ kind: 'PlannedLeave', personId, person, legalEntityId: companyId, from, to, zoneId: 'UTC', state: 'Approved', recordId: id, ...patch })

const fetcher = vi.fn()
let rules = { read: true, write: true, approve: true }, settings = [rule()]
let leave = all, row = request(), balances = [balance()], away: unknown[] = [], fact = absence(), reply = () => json({ id })
let writes: { url: string; init: RequestInit }[] = []
const body = (i: number) => JSON.parse(String(writes[i].init.body)) as Record<string, unknown>
const reads = (part: string) => fetcher.mock.calls.map(([url]) => String(url)).filter(url => url.includes(part))
const open = (path: string) => { history.replaceState(null, '', '/app/people-workspace/' + path); render(<PeopleWorkspace/>) }
const form = (name: string) => screen.findByRole('form', { name, hidden: true })
beforeEach(async () => {
  await changeAppLanguage('en', false)
  Object.defineProperty(navigator, 'onLine', { value: true, configurable: true })
  rules = { read: true, write: true, approve: true }; settings = [rule()]
  leave = all; row = request(); balances = [balance()]; away = []; fact = absence(); reply = () => json({ id }); writes = []
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId, tenantId, csrfToken: 'synthetic-only' })
    if (init?.method === 'POST' || init?.method === 'PUT') { writes.push({ url, init }); return reply() }
    if (url.endsWith('hr/workspace')) return json({ capabilities: caps, legalEntities: [{ id: companyId, code: 'DEMO', name: 'FICTIONAL company', status: 'Active', hrTimeZone: 'Europe/Istanbul' }],
      vessels: [], positions: [], truncated: false, leave, contracts: { read: false, write: false, verify: false, activate: false, typeWrite: false, transferRead: false, transferWrite: false, transferApprove: false },
      shifts: { templateRead: false, templateWrite: false, templateApprove: false, rosterRead: false, rosterWrite: false, rosterApprove: false,
        attendanceRead: false, attendanceCapture: false, attendanceVerify: false, self: false, accountWrite: false, accountApprove: false }, rules })
    if (/hr\/leave-requests(?:\?|$)/.test(url)) return json({ items: [{ ...row, stateChanges: null }], truncated: false })
    if (url.endsWith(`hr/leave-requests/${id}`)) return json(row)
    if (url.includes('hr/leave-balances?')) return json({ items: balances, truncated: false })
    if (/hr\/absences(?:\?|$)/.test(url)) return json({ items: [], truncated: false })
    if (url.endsWith(`hr/absences/${id}`)) return json(fact)
    if (url.includes('hr/rule-sets')) return json({ items: settings, truncated: false })
    if (url.includes('hr/leave-types')) return json({ items: [leaveType], truncated: false })
    if (url.endsWith(`hr/employments/${employmentId}`)) return json(employment)
    if (url.includes('hr/employments?')) return json({ items: [employment], truncated: false })
    if (url.includes('hr/away?')) return json({ from, to, items: away, truncated: false })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })

it('accepts only closed shapes; an unconfigured balance carries no number', () => {
  expect(decodeHr(leaveRequestShape, request()).state).toBe('Submitted')
  expect(() => decodeHr(leaveRequestShape, request({ state: 'InProgress' }))).toThrow()
  expect(() => decodeHr(leaveRequestShape, request({ diagnosis: 'x' }))).toThrow()
  expect(decodeHr(leaveBalanceShape, balance()).availableMinutes).toBeNull()
  expect(() => decodeHr(leaveBalanceShape, balance({ availableMinutes: 0 }))).toThrow()
  expect(() => decodeHr(leaveBalanceShape, balance({ configured: true }))).toThrow()
  expect(decodeHr(leaveBalanceShape, balance({ configured: true, asOf: from, creditedMinutes: 10, reservedMinutes: 0, usedMinutes: 20, availableMinutes: -10 })).availableMinutes).toBe(-10)
  // A calculated entry always names its rule version, and a balance names a rule or the reason why there is none.
  expect(decodeHr(leaveBalanceShape, balance({ entries: [entry()], entitlement: withRule })).entries[0].accrual?.ruleRevisionNo).toBe(1)
  expect(() => decodeHr(leaveBalanceShape, balance({ entries: [entry({ accrual: null })] }))).toThrow()
  expect(() => decodeHr(leaveBalanceShape, balance({ entitlement: { ...withRule, missing: 'hr_leave_rule_missing' } }))).toThrow()
  expect(decodeHr(ruleSetShape, rule()).leave?.tiers).toHaveLength(2)
  expect(() => decodeHr(ruleSetShape, rule({ leave: null }))).toThrow()
  expect(() => decodeHr(absenceShape, absence({ reasonCategory: 'Sickness' }))).toThrow()
  expect(decodeHr(awayShape, { from, to, items: [item()], truncated: false }).items).toHaveLength(1)
  expect(() => decodeHr(awayShape, { from, to, items: [item({ kind: 'ActualAbsence' })], truncated: false })).toThrow()
  expect(() => decodeHr(awayShape, { from, to, items: [item({ leaveTypeName: 'x' })], truncated: false })).toThrow()
})

it('reads closed leave routes without any query', () => {
  const at = (path: string) => readPeopleRoute('/app/people-workspace/leave' + path)
  expect(at('')).toEqual({ view: 'leave', leave: { page: 'requests' } })
  expect(at('/away')).toEqual({ view: 'leave', leave: { page: 'away' } })
  expect(at('/new')).toEqual({ view: 'leave', leave: { page: 'new', id: '' } })
  expect(at(`/new/${employmentId}`)).toEqual({ view: 'leave', leave: { page: 'new', id: employmentId } })
  expect(at(`/${id}`)).toEqual({ view: 'leave', leave: { page: 'request', id } })
  expect(at(`/balance/${employmentId}`)).toEqual({ view: 'leave', leave: { page: 'balance', id: employmentId } })
  expect(at(`/absences/${id}`)).toEqual({ view: 'leave', leave: { page: 'absence', id } })
  for (const path of ['?state=Draft', '/x', '/new/x', `/types/${id}`, `/${id}/x`, '/absences/new/x']) expect(at(path).view).toBe('invalid')
})

it('puts each record on the days it touches, in the chosen zone', () => {
  const row0 = item({ from: '2027-02-01T21:00:00Z', to: '2027-02-03T21:00:00Z' }) as AwayItem
  expect(dayStart('2027-02-02', 'Europe/Istanbul')).toBe('2027-02-01T21:00:00.000Z')
  expect(awayOn([row0], '2027-02-01', 'Europe/Istanbul')).toHaveLength(0)
  expect(awayOn([row0], '2027-02-02', 'Europe/Istanbul')).toHaveLength(1)
  expect(awayOn([row0], '2027-02-04', 'Europe/Istanbul')).toHaveLength(0)
  expect(awayOn([{ ...row0, to: null }], '2027-03-01', 'UTC')).toHaveLength(1)
})

it('shows no leave section without a leave permission and requests nothing', async () => {
  leave = none; open('leave')
  expect(await screen.findByText('You are not authorized to see this section.')).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'Leave' })).toBeNull()
  expect(reads('leave-')).toHaveLength(0)
})

it('saves a draft request for an employment with the exact times and declared minutes', async () => {
  const user = userEvent.setup(); open(`leave/new/${employmentId}`)
  const f = within(await form('New leave request'))
  await user.selectOptions(f.getByLabelText(/^Leave type/), typeId)
  await user.type(f.getByLabelText(/^Leave start/), '2027-02-01T08:00'); await user.type(f.getByLabelText(/^Leave end/), '2027-02-06T08:00')
  await user.type(f.getByLabelText(/^Working minutes/), '2400'); await user.selectOptions(f.getByLabelText(/^Has the person been informed/), 'true')
  await user.click(f.getByRole('button', { name: 'Save draft' }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(writes[0].url).toMatch(/hr\/leave-requests$/)
  expect(body(0)).toEqual({ employmentId, leaveTypeId: typeId, fromAt: '2027-02-01T05:00:00.000Z', toAt: '2027-02-06T05:00:00.000Z', zoneId: 'Europe/Istanbul', declaredMinutes: 2400, personInformed: true })
  await waitFor(() => expect(window.location.pathname).toBe(`/app/people-workspace/leave/${id}`))
})

it('offers only the steps the server allows and sends a closed reason for a rejection', async () => {
  const user = userEvent.setup(); open(`leave/${id}`)
  const reject = within(await form('Reject'))
  for (const name of ['Submit for approval', 'Request cancellation', 'Approve cancellation', 'Withdraw request', 'Edit draft']) expect(screen.queryByRole('form', { name, hidden: true })).toBeNull()
  expect(screen.getByText(/neither zero nor unlimited/)).toBeTruthy()
  expect(screen.getByText('This is a plan. It does not prove that the person was absent.')).toBeTruthy()
  await user.click(reject.getByRole('button', { name: 'Reject', hidden: true }))
  expect(writes).toHaveLength(0)
  await user.selectOptions(reject.getByLabelText(/Reason/), 'OperationalConflict'); await user.click(reject.getByRole('button', { name: 'Reject', hidden: true }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(body(0)).toEqual({ expectedVersion: 9, action: 'Reject', reasonCode: 'OperationalConflict' })
})

it('explains why an approver cannot decide their own record and shows the refusal code as text', async () => {
  row = request({ state: 'Draft', allowedActions: ['Edit', 'Submit', 'Withdraw'], submittedAt: null }); reply = () => json({ code: 'hr_leave_balance_insufficient' }, 422)
  const user = userEvent.setup(); open(`leave/${id}`)
  await user.click(within(await form('Submit for approval')).getByRole('button', { name: 'Submit for approval', hidden: true }))
  expect(await screen.findByText(/The balance is not enough for this request/)).toBeTruthy()
  row = request({ allowedActions: ['Withdraw'] })
  await user.click(screen.getByRole('button', { name: 'Refresh' }))
  expect(await screen.findByText('Someone other than the person who prepared the record must do this.')).toBeTruthy()
})

it('sends a negative adjustment as it was entered', async () => {
  balances = [balance({ configured: true, asOf: from, creditedMinutes: 4800, reservedMinutes: 2400, usedMinutes: 0, availableMinutes: 2400 })]
  const user = userEvent.setup(); open(`leave/balance/${employmentId}`)
  const f = within(await form('Enter balance'))
  expect(document.querySelector('[data-balance="available"]')?.textContent).toBe('40 hr')
  await user.selectOptions(f.getByLabelText(/^Leave type/), typeId); await user.selectOptions(f.getByLabelText(/^Entry type/), 'Adjustment')
  await user.type(f.getByLabelText(/^Minutes/), '-60'); await user.type(f.getByLabelText(/^As of/), '2026-12-01T03:00')
  await user.selectOptions(f.getByLabelText(/^Source \(required\)/), 'Document'); await user.type(f.getByLabelText(/^Source reference/), 'REG-7')
  await user.click(f.getByRole('button', { name: 'Send for approval', hidden: true }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(body(0)).toEqual({ employmentId, leaveTypeId: typeId, kind: 'Adjustment', minutes: -60, asOf: '2026-12-01T00:00:00.000Z', sourceKind: 'Document', sourceRef: 'REG-7' })
})

it('records an absence only from entered times, never from the leave plan', async () => {
  row = request({ state: 'Approved', phase: 'Past', allowedActions: [] })
  const user = userEvent.setup(); open(`leave/absences/new/${employmentId}`)
  const f = within(await form('Record absence'))
  await user.selectOptions(f.getByLabelText(/^Approved leave/), id)
  expect((f.getByLabelText(/^Actual start/) as HTMLInputElement).value).toBe('')
  await user.type(f.getByLabelText(/^Actual start/), '2027-02-01T09:00'); await user.selectOptions(f.getByLabelText(/^Source \(required\)/), 'UserDeclared'); await user.type(f.getByLabelText(/^Source reference/), 'REG-8')
  await user.click(f.getByRole('button', { name: 'Save' }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(body(0)).toEqual({ employmentId, leaveRequestId: id, actualFrom: '2027-02-01T06:00:00.000Z', actualTo: null, zoneId: 'Europe/Istanbul', reasonCategory: 'ApprovedLeave', sourceKind: 'UserDeclared', sourceRef: 'REG-8' })
})

it('records a return on an open absence through the capture route', async () => {
  const user = userEvent.setup(); open(`leave/absences/${id}`)
  const f = within(await form('Record return'))
  expect(screen.getByText('Return not recorded')).toBeTruthy()
  await user.type(f.getByLabelText(/^Return time/), '2027-02-03T07:00'); await user.click(f.getByRole('button', { name: 'Record return', hidden: true }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(writes[0].url).toMatch(/\/status$/)
  expect(body(0)).toEqual({ expectedVersion: 4, action: 'RecordReturn', reasonCode: null, returnAt: '2027-02-03T07:00:00.000Z' })
})

it('lists plan and fact apart for a calendar reader and never calls an empty day "present"', async () => {
  leave = { ...none, calendarRead: true }
  const day = new Date().toISOString().slice(0, 10)
  away = [item({ from: `${day}T01:00:00Z`, to: `${day}T02:00:00Z`, recordId: null }), item({ kind: 'ActualAbsence', state: 'Recorded', from: `${day}T01:00:00Z`, to: `${day}T03:00:00Z`, recordId: null })]
  open('leave/away')
  await screen.findByRole('heading', { name: 'Who is away' })
  await waitFor(() => expect(document.querySelectorAll('[data-day]')).toHaveLength(7))
  const first = within(document.querySelector<HTMLElement>(`[data-day="${day}"]`)!)
  expect(first.getByText('Plan')).toBeTruthy(); expect(first.getByText('Actual')).toBeTruthy(); expect(first.getByText('Recorded, not verified')).toBeTruthy()
  expect(first.queryAllByRole('button')).toHaveLength(0)
  expect(screen.getAllByText(/This does not show that everyone was present/)).toHaveLength(6)
  expect(reads('leave-requests')).toHaveLength(0)
})

it('has a text for every closed value in Turkish', async () => {
  await changeAppLanguage('tr', false)
  expect(leaveCopy.tr.v_CancelRequested).toBe('İptal istendi')
  open('leave')
  expect(await screen.findByRole('heading', { name: 'İzin talepleri' })).toBeTruthy()
  expect((await screen.findAllByText('Onay bekliyor')).length).toBeGreaterThan(0)
})

it('names the missing rule with a way to the settings and shows no number', async () => {
  const user = userEvent.setup(); open(`leave/balance/${employmentId}`)
  expect(await screen.findByText(/No approved company rule for this leave type applies/)).toBeTruthy()
  expect(document.querySelector('[data-balance="available"]')).toBeNull()
  expect(screen.queryByRole('form', { name: 'Calculate leave', hidden: true })).toBeNull()
  await user.click(screen.getByRole('button', { name: 'Open settings' }))
  expect(window.location.pathname).toBe('/app/people-workspace/settings')
})

it('calculates leave with the approved rule and keeps the rule version on the entry', async () => {
  balances = [balance({ configured: true, asOf: from, creditedMinutes: 4800, reservedMinutes: 0, usedMinutes: 0, availableMinutes: 4800, entries: [entry({ state: 'Approved', decidedBy: personId, decidedAt: to })], entitlement: withRule })]
  const user = userEvent.setup(); open(`leave/balance/${employmentId}`)
  const f = within(await form('Calculate leave'))
  expect(document.querySelector(`[data-accrual="${id}"]`)?.textContent).toContain('Version 1')
  await user.type(f.getByLabelText(/^Calculate up to/), '2026-12-31'); await user.click(f.getByRole('button', { name: 'Calculate leave' }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(writes[0].url).toMatch(/hr\/leave-accruals$/)
  expect(body(0)).toEqual({ employmentId, leaveTypeId: typeId, through: '2026-12-31' })
})

it('writes a setting with every value the company stated and offers no approval to its author', async () => {
  const user = userEvent.setup(); open('settings')
  expect(await screen.findByText('FICTIONAL rule')).toBeTruthy()
  expect(screen.queryByRole('form', { name: 'Approve', hidden: true })).toBeNull()
  // UAT5: a new setting is entered in the side panel next to the list.
  await user.click(screen.getByRole('button', { name: 'Add setting' }))
  const f = within(await form('Leave entitlement')); expect(screen.getByTestId('rule-new-panel')).toBeInTheDocument()
  await user.type(f.getByLabelText(/^Code/), 'SYN-NEW'); await user.type(f.getByLabelText(/^Name/), 'FICTIONAL new'); await user.type(f.getByLabelText(/^Valid from/), '2027-01-01')
  await user.selectOptions(f.getByLabelText(/^Leave type/), typeId); await user.selectOptions(f.getByLabelText(/^Leave year/), 'CalendarYear'); await user.selectOptions(f.getByLabelText(/^When leave is added/), 'Monthly')
  await user.selectOptions(f.getByLabelText(/^Share for a part year/), 'true'); await user.selectOptions(f.getByLabelText(/^Unused leave/), 'None'); await user.type(f.getByLabelText(/^Minutes per leave year \(1\)/), '4800')
  await user.type(f.getByLabelText(/^From full years of service \(2\)/), '5'); await user.type(f.getByLabelText(/^Minutes per leave year \(2\)/), '7200')
  await user.click(f.getByRole('button', { name: 'Save draft' }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(writes[0].url).toMatch(/hr\/rule-sets$/)
  expect(body(0)).toEqual({ legalEntityId: companyId, kind: 'LeaveEntitlement', code: 'SYN-NEW', revisionOfId: null, name: 'FICTIONAL new', effectiveFrom: '2027-01-01',
    leave: { leaveTypeId: typeId, countryCode: null, contractTypeId: null, employmentType: null, basis: 'CalendarYear', grant: 'Monthly', prorate: true, carryOver: 'None', carryOverMinutes: null,
      tiers: [{ fromYears: 0, minutes: 4800 }, { fromYears: 5, minutes: 7200 }] } })
})

it('sends the approval of an independent person and hides the settings without permission', async () => {
  settings = [rule({ allowedActions: ['Approve'] })]
  const user = userEvent.setup(); open('settings')
  // UAT5: a row of the grid opens the setting in the side panel; only the server's actions are offered there.
  await user.click(await screen.findByRole('button', { name: 'FICTIONAL rule' }))
  expect(screen.getByRole('complementary', { name: 'FICTIONAL rule' })).toBeInTheDocument()
  await user.click(within(await form('Approve')).getByRole('button', { name: 'Approve' }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(writes[0].url).toMatch(new RegExp(`hr/rule-sets/${id}/decision$`)); expect(body(0)).toEqual({ expectedVersion: 8, action: 'Approve', reasonCode: null })
})

it('writes working time as minutes and leaves unstated values empty', async () => {
  const user = userEvent.setup(); open('settings')
  await user.click(await screen.findByRole('button', { name: 'Add setting' }))
  await user.selectOptions(await screen.findByLabelText('What the setting governs'), 'WorkTime')
  const f = within(await form('Working time'))
  await user.type(f.getByLabelText(/^Code/), 'SYN-WT'); await user.type(f.getByLabelText(/^Name/), 'FICTIONAL hours'); await user.type(f.getByLabelText(/^Valid from/), '2027-01-01')
  await user.type(f.getByLabelText(/^Most minutes a day/), '600'); await user.type(f.getByLabelText(/^Company holidays/), '2027-01-01{enter}2027-05-01')
  await user.click(f.getByRole('button', { name: 'Save draft' }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(body(0)).toEqual({ legalEntityId: companyId, kind: 'WorkTime', code: 'SYN-WT', revisionOfId: null, name: 'FICTIONAL hours', effectiveFrom: '2027-01-01',
    workTime: { maxDailyMinutes: 600, maxWeeklyMinutes: null, minRestMinutes: null, overtimeDailyMinutes: null, overtimeWeeklyMinutes: null, breakAfterMinutes: null, breakMinutes: null, holidays: ['2027-01-01', '2027-05-01'] } })
})

it('writes a checklist with the stated items only and shows what a version asks for', async () => {
  settings = [{ ...rule(), kind: 'TransitionChecklist', leave: null, checklist: { process: 'Exit', items: [{ title: 'FICTIONAL handover', category: 'Handover', required: true }] } }] as unknown as typeof settings
  const user = userEvent.setup(); open('settings')
  await user.click(await screen.findByRole('button', { name: 'FICTIONAL rule' }))
  expect(await screen.findByText('FICTIONAL handover')).toBeTruthy()
  await user.click(screen.getByRole('button', { name: 'Add setting' }))
  await user.selectOptions(await screen.findByLabelText('What the setting governs'), 'TransitionChecklist')
  const f = within(await screen.findByRole('form', { name: 'Checklist for leaving, transfer or change', hidden: true }))
  await user.type(f.getByLabelText(/^Code/), 'CL-1'); await user.type(f.getByLabelText(/^(?:Department n|N)ame/), 'FICTIONAL list'); await user.type(f.getByLabelText(/^Valid from/), '2027-01-01'); await user.selectOptions(f.getByLabelText(/^Used for/), 'Transfer')
  await user.type(f.getByLabelText(/^Item \(1\)/), 'FICTIONAL keys'); await user.selectOptions(f.getByLabelText(/^Subject \(1\)/), 'Equipment'); await user.selectOptions(f.getByLabelText(/^Must it be done\? \(1\)/), 'false')
  await user.type(f.getByLabelText(/^Item \(3\)/), 'FICTIONAL half')
  await user.click(f.getByRole('button', { name: 'Save draft', hidden: true }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(body(0).checklist).toEqual({ process: 'Transfer', items: [{ title: 'FICTIONAL keys', category: 'Equipment', required: false }, { title: 'FICTIONAL half', category: null, required: null }] })
})
