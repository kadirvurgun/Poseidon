import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { defaultGridQuery } from '../components/patterns'
import { changeAppLanguage } from '../i18n'
import { DueNoticeDeliveries } from './DueNoticeDeliveries'
import { DueNoticeWorkspace } from './DueNoticeWorkspace'
import { NoticePreferences } from './NoticePreferences'
import { currentRules, decodeDueRules, decodePreference, decodeReminderPage, readThresholds, remindersPath, type DueRule } from './due-notice-api'

// NP-03: reminder rules, delivery status and own preferences. Mocked API only; synthetic ids and FICTIONAL names.
const id = (n: number) => `66666666-6666-4666-8666-${String(n).padStart(12, '0')}`
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const content = { name: 'FICTIONAL vessel rule', source: 'VESSEL_CERTIFICATE', thresholdDays: [90, 30], notifyOverdue: true, recipientRole: 'master', escalationRole: 'dpa-hseq', escalateAfterDays: 7, channels: ['IN_APP', 'EMAIL'], mandatory: true, active: true }
const empty = { name: null, source: null, thresholdDays: [], notifyOverdue: null, recipientRole: null, escalationRole: null, escalateAfterDays: null, channels: [], mandatory: null, active: null }
const rule = (patch: Record<string, unknown> = {}) => ({ id: id(1), ruleKey: id(101), revision: 1, version: 3, state: 'DRAFT', content, hash: 'a'.repeat(64), missing: [], actorId: id(201), savedAt: '2026-12-15T08:00:00Z', provenance: 'UserDeclaredUnverified',
  approvedBy: null, approvedAt: null, approvalReason: null, endedAt: null, endReason: null, canEdit: true, canApprove: true, canWithdraw: true, unreadable: false, ...patch })
const approved = (patch: Record<string, unknown> = {}) => rule({ state: 'APPROVED', approvedBy: id(202), approvedAt: '2026-12-15T09:00:00Z', approvalReason: 'FICTIONAL reason', canEdit: false, canApprove: false, ...patch })
const list = (items: unknown[], patch: Record<string, unknown> = {}) => ({ items, sources: ['VESSEL_CERTIFICATE', 'CREW_CERTIFICATE', 'DRILL', 'TRAINING_PLAN_ITEM', 'TEMPORARY_MOC'], roles: ['PERMISSION_HOLDER', 'master', 'dpa-hseq'], channels: ['IN_APP', 'EMAIL'],
  suggestedThresholds: [90, 60, 30], canDraft: true, canApprove: true, emailState: 'CONFIGURED', checkRunning: true, calendarZone: 'UTC', calendarBasis: 'UTC_NO_CALENDAR', lastCheck: null, ...patch })
const delivery = (patch: Record<string, unknown> = {}) => ({ id: id(31), recipientId: id(203), roles: ['master'], channel: 'IN_APP', state: 'SENT', attempts: 0, nextAttemptAt: null, completedAt: '2026-12-15T09:10:00Z', errorCode: null, ...patch })
const reminder = (patch: Record<string, unknown> = {}) => ({ id: id(21), ruleName: 'FICTIONAL vessel rule', ruleRevision: 1, source: 'VESSEL_CERTIFICATE', detail: null, vesselId: id(301), vesselName: 'FICTIONAL One', dueDate: '2027-01-10', step: 'D30', level: 'PRIMARY',
  state: 'RAISED', mandatory: true, raisedAt: '2026-12-15T09:10:00Z', deliveries: [delivery()], withheld: false, ...patch })
const page = (items: unknown[], patch: Record<string, unknown> = {}) => ({ items, vessels: [{ id: id(301), name: 'FICTIONAL One' }], offset: 0, limit: 25, total: items.length, emailState: 'CONFIGURED', ...patch })
const preference = (patch: Record<string, unknown> = {}) => ({ version: null, mutedInApp: [], mutedEmail: [], sources: ['VESSEL_CERTIFICATE', 'DRILL'], mandatorySources: ['VESSEL_CERTIFICATE'], emailState: 'CONFIGURED', emailAddressConfirmed: true, mutedPush: [], pushState: 'NOT_CONFIGURED', pushDevice: false, ...patch })

let rules: unknown, reminders: unknown, own: unknown, answer: (url: string) => Response
let calls: { url: string; body: Record<string, unknown>; headers: Record<string, string> }[] = []
beforeEach(async () => {
  await changeAppLanguage('en', false)
  calls = []; rules = list([rule()]); reminders = page([reminder()]); own = preference()
  answer = () => json(rule({ version: 4 }))
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    if (init?.method === 'POST') { calls.push({ url, body: JSON.parse(String(init.body)), headers: init.headers as Record<string, string> }); return answer(url) }
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, canReadCompanies: true, canCreate: true, canSearch: false, actorId: id(204), tenantId: id(401), csrfToken: 'synthetic-only' })
    if (url.includes('/due-notices/rules')) return json(rules)
    if (url.includes('/due-notices/deliveries')) return json(reminders)
    if (url.includes('/me/notice-preferences')) return json(own)
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    return json({}, 404)
  }))
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })
const open = (path: string) => { history.replaceState(null, '', path); render(<DueNoticeWorkspace/>) }

describe('wire contract', () => {
  it('refuses what the server never sends', () => {
    expect(decodeDueRules(list([rule(), approved({ id: id(2), revision: 2 })])).items).toHaveLength(2)
    expect(() => decodeDueRules(list([approved(), approved({ id: id(2), revision: 2 })]))).toThrow() // two versions in force
    expect(() => decodeDueRules(list([rule({ missing: ['name'] })]))).toThrow() // approvable although something is missing
    expect(() => decodeDueRules(list([rule({ content: { ...content, source: 'WEATHER' } })]))).toThrow()
    expect(decodeReminderPage(page([reminder({ dueDate: null, step: 'REVIEW' })])).items[0].dueDate).toBeNull()
    expect(() => decodeReminderPage(page([reminder({ dueDate: null })]))).toThrow() // an unknown date never counts as a step before the date
    expect(() => decodeReminderPage(page([reminder({ deliveries: [delivery({ state: 'READ' })] })]))).toThrow()
    expect(() => decodeReminderPage(page([reminder({ deliveries: [delivery({ address: 'fictional@example.invalid' })] })]))).toThrow() // an address is never part of it
    expect(decodeReminderPage(page([reminder({ withheld: true, dueDate: null, step: null })])).items[0].withheld).toBe(true)
    expect(() => decodeReminderPage(page([reminder({ withheld: true })]))).toThrow() // withheld, yet the date is there
    expect(() => decodeReminderPage(page([reminder({ step: null })]))).toThrow()
    expect(() => decodePreference(preference({ mutedInApp: ['WEATHER'] }))).toThrow()
  })
  it('reads thresholds and builds the delivery address from known filters only', () => {
    expect(readThresholds(' 30, 90;60 ')).toEqual([90, 60, 30])
    expect(readThresholds('')).toEqual([])
    for (const wrong of ['30, 30', '-1', '1.5', '1096', 'x', Array.from({ length: 13 }, (_, i) => i).join(',')]) expect(readThresholds(wrong)).toBeNull()
    const query = new URLSearchParams(remindersPath({ ...defaultGridQuery, page: 2, filters: { vessel: id(301), source: 'DRILL', state: 'NO_RECIPIENT' } }).split('?')[1])
    expect(Object.fromEntries(query)).toEqual({ offset: '25', limit: '25', vesselId: id(301), source: 'DRILL', state: 'NO_RECIPIENT' })
    expect(remindersPath({ ...defaultGridQuery, filters: { vessel: 'x', source: 'x', state: 'x' } })).toBe('due-notices/deliveries?offset=0&limit=25')
  })
  it('keeps the draft beside the approved version and hides replaced ones', () => {
    const items = [rule({ id: id(3), revision: 3 }), approved({ id: id(2), revision: 2 }), approved({ state: 'SUPERSEDED' }), approved({ id: id(4), ruleKey: id(104), state: 'WITHDRAWN' })] as DueRule[]
    expect(currentRules(items).map(r => r.id)).toEqual([id(3), id(2), id(4)])
  })
})

describe('reminder rules', () => {
  it('opens on the grid and says when e-mail cannot leave or the check is stopped', async () => {
    rules = list([rule()], { emailState: 'NOT_CONFIGURED', checkRunning: false })
    open('/app/due-notices')
    const grid = await screen.findByRole('table')
    expect(await within(grid).findByText('FICTIONAL vessel rule')).toBeInTheDocument()
    expect(within(grid).getByText(/90 \/ 30 days before/)).toBeInTheDocument()
    expect(within(grid).getByText('DPA / HSEQ, after 7 days')).toBeInTheDocument()
    expect(screen.getByText(/No reminder goes out by e-mail/)).toBeInTheDocument()
    expect(screen.getByText(/due date check is switched off/)).toBeInTheDocument()
  })
  it('names the day that counts, what the last check missed and a version that cannot be read', async () => {
    rules = list([approved({ content: empty, unreadable: true })], { calendarZone: 'Europe/Istanbul', calendarBasis: 'COMPANY_CALENDAR', lastCheck: { at: '2026-12-15T09:00:00Z', failedSources: ['DRILL'], failed: 2 } })
    open(`/app/due-notices/${id(1)}`)
    expect(await screen.findByText(/stored text of this version cannot be read/)).toHaveAttribute('role', 'alert')
    expect(screen.getByText(/approved company calendar: Europe\/Istanbul/)).toBeInTheDocument()
    expect(screen.getByText(/was incomplete: 2 problems/)).toHaveTextContent('Drill')
  })
  it('explains on the form that one clock runs from the raising, also when nobody can be told', async () => {
    open('/app/due-notices/new')
    expect(await screen.findByText(/count from the moment the reminder is raised, also when nobody in the first role can be told or people switched it off/)).toBeInTheDocument()
  })
  it('presets nothing: a suggestion is offered and unanswered questions are sent as unanswered', async () => {
    const user = userEvent.setup()
    open('/app/due-notices/new')
    const days = await screen.findByLabelText('Days before the due date')
    expect(days).toHaveValue('')
    await user.type(screen.getByLabelText('Name of the rule'), 'FICTIONAL')
    // PO6-D form action standard: Cancel · Save at the bottom right, fixed to the window, a direct child of the form; the note says a second person approves.
    const bar = screen.getByRole('button', { name: 'Save' }).closest('[role="group"]') as HTMLElement
    expect(bar).toHaveClass('record-form-actions--sticky'); expect(bar.parentElement?.tagName).toBe('FORM')
    expect(within(bar).getAllByRole('button').map(b => b.textContent)).toEqual(['Cancel', 'Save'])
    expect(bar).toHaveTextContent('stays a draft until another person approves it')
    await user.type(days, '30, 30'); await user.click(screen.getByRole('button', { name: 'Save' }))
    expect(screen.getByText(/up to 12 different whole numbers/)).toBeInTheDocument(); expect(calls).toHaveLength(0)
    await user.click(screen.getByRole('button', { name: 'Use the suggestion: 90, 60, 30' })); await user.click(screen.getByRole('button', { name: 'Save' }))
    expect(calls).toHaveLength(1)
    expect(calls[0].body.content).toEqual({ ...empty, name: 'FICTIONAL', thresholdDays: [90, 60, 30] })
    expect(calls[0].body.expectedVersion).toBeNull(); expect(calls[0].headers['Idempotency-Key']).toBeTruthy()
  })
  // UAT QA-005 (29.12.2026): an empty rule was saved and listed as "unnamed rule". A draft may stay incomplete, but it has a name.
  it('refuses to save a rule without a name and sends nothing', async () => {
    const user = userEvent.setup()
    open('/app/due-notices/new')
    await user.click(await screen.findByRole('button', { name: 'Save' }))
    expect(await screen.findByText(/An empty record cannot be saved/)).toBeInTheDocument()
    expect(screen.getByLabelText('Name of the rule')).toHaveAttribute('aria-invalid', 'true'); expect(calls).toHaveLength(0)
  })
  it('edits an approved rule as a new draft of the same rule and keeps its source', async () => {
    const user = userEvent.setup()
    rules = list([approved()])
    open(`/app/due-notices/${id(1)}/edit`)
    expect(await screen.findByText(/Saving creates a new draft/)).toBeInTheDocument()
    expect(screen.getByLabelText('What falls due')).toBeDisabled()
    await user.click(screen.getByRole('button', { name: 'Save' }))
    expect(calls[0].body).toMatchObject({ ruleKey: id(101), expectedVersion: null, content })
    expect(calls[0].body.id).not.toBe(id(1))
  })
  it('names why an approval is closed and needs a reason', async () => {
    const user = userEvent.setup()
    rules = list([rule({ content: empty, missing: ['name', 'thresholds'], canApprove: false })])
    open(`/app/due-notices/${id(1)}`)
    expect(await screen.findByText('Cannot be approved yet. Still open: name, days before the due date')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Approve' })).toBeDisabled()
    await user.type(screen.getByLabelText('Reason'), 'short'); await user.click(screen.getByRole('button', { name: 'Withdraw' }))
    expect(calls).toHaveLength(0); expect(screen.getByText(/at least 10 characters/)).toHaveAttribute('role', 'alert')
  })
  it('tells the writer that another person approves', async () => {
    rules = list([rule({ canApprove: false })])
    open(`/app/due-notices/${id(1)}`)
    expect(await screen.findByText('You worked on this version, so another person has to approve it.')).toBeInTheDocument()
  })
  it('sends the version and the hash the person saw', async () => {
    const user = userEvent.setup()
    answer = () => { rules = list([approved({ version: 4 })]); return json(approved({ version: 4 })) }
    open(`/app/due-notices/${id(1)}`)
    await user.type(await screen.findByLabelText('Reason'), 'FICTIONAL review done'); await user.click(screen.getByRole('button', { name: 'Approve' }))
    expect(calls[0].body).toEqual({ expectedVersion: 3, contentHash: 'a'.repeat(64), decision: 'APPROVE', reason: 'FICTIONAL review done' })
    expect(await screen.findByText(/The rule is approved/)).toBeInTheDocument()
  })
})

describe('delivery status', () => {
  it('names what did not arrive and never shows an undated record as fine', async () => {
    const user = userEvent.setup()
    reminders = page([reminder({ dueDate: null, step: 'REVIEW', deliveries: [delivery(), delivery({ id: id(32), channel: 'EMAIL', state: 'NOT_CONFIGURED', errorCode: 'not_configured' })] }),
      reminder({ id: id(22), source: 'DRILL', detail: 'FIRE', state: 'NO_RECIPIENT', deliveries: [] })], { emailState: 'NOT_CONFIGURED' })
    history.replaceState(null, '', '/app/due-notices/deliveries'); render(<DueNoticeDeliveries/>)
    const grid = await screen.findByRole('table')
    expect((await within(grid).findAllByText('No due date: needs review')).length).toBeGreaterThan(0)
    expect(within(grid).getByText('Not sent: e-mail not set up: 1')).toBeInTheDocument()
    expect(within(grid).getByText('Nobody could be told')).toBeInTheDocument()
    await user.dblClick(within(grid).getByText('Drill · Fire'))
    expect(screen.getByText(/as soon as somebody may/)).toBeInTheDocument()
  })
})

describe('what a reminder may claim', () => {
  it('claims no more than the mail server said, and withholds what the viewer may not read', async () => {
    const user = userEvent.setup()
    reminders = page([reminder({ withheld: true, dueDate: null, step: null, deliveries: [delivery(), delivery({ id: id(32), channel: 'EMAIL' })] })])
    history.replaceState(null, '', '/app/due-notices/deliveries'); render(<DueNoticeDeliveries/>)
    const grid = await screen.findByRole('table')
    expect(await within(grid).findByText('In the notice inbox: 1')).toBeInTheDocument(); expect(within(grid).getByText('Accepted by the mail server: 1')).toBeInTheDocument()
    expect(within(grid).getAllByText('Withheld').length).toBeGreaterThan(0)
    await user.dblClick(within(grid).getByText('Vessel certificate')); expect(screen.getByText(/Its due date and details are withheld/)).toBeInTheDocument()
  })
})

describe('own preferences', () => {
  it('keeps a mandatory kind on in the app and saves the rest', async () => {
    const user = userEvent.setup()
    answer = () => json(preference({ version: 1, mutedEmail: ['VESSEL_CERTIFICATE'], mutedInApp: ['DRILL'] }))
    render(<NoticePreferences language="en"/>)
    const fixed = within(await screen.findByRole('group', { name: 'Vessel certificate' })), free = within(screen.getByRole('group', { name: 'Drill' }))
    expect(fixed.getByLabelText('In the app')).toBeDisabled(); expect(fixed.getByLabelText('In the app')).toBeChecked()
    expect(fixed.getByText(/Your company made this reminder mandatory/)).toBeInTheDocument()
    await user.click(fixed.getByLabelText('By e-mail')); await user.click(free.getByLabelText('In the app')); await user.click(screen.getByRole('button', { name: 'Save' }))
    expect(calls[0].body).toEqual({ expectedVersion: null, mutedInApp: ['DRILL'], mutedEmail: ['VESSEL_CERTIFICATE'], mutedPush: [] })
    expect(await screen.findByText('Your choice is saved.')).toBeInTheDocument()
  })
  it('says when no e-mail can reach the person', async () => {
    own = preference({ emailAddressConfirmed: false })
    render(<NoticePreferences language="en"/>)
    expect(await screen.findByText(/no confirmed e-mail address/)).toBeInTheDocument()
  })
})
