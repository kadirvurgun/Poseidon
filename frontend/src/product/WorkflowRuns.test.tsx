import { fireEvent, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage, locales } from '../i18n'
import { techActor, techTenant } from './technical-records-test-fixtures'
import { emptyNode } from './workflow-api'
import { blockCodes, decodeMyTasks, decodeRunPage, decodeSetting, decodeWorkflowRun, eventKinds, parseSpans, phases, spansText } from './workflow-run-api'
import { blockerText, missingText, refusalText, subjectName, workflowCopyOf } from './workflow-view'
import { WorkflowWorkspace } from './WorkflowWorkspace'
import { deputyProblem } from './WorkflowRuns'

// OPEN-AUTOMATION; 54.03 Rev4 §7-9 and §12. Synthetic FICTIONAL data only.
const id = (n: number) => `99999999-9999-4999-8999-${String(n).padStart(12, '0')}`
const settingId = id(1), runId = id(2), first = id(3), second = id(4), taskId = id(5), recordId = id(6), at = '2026-12-04T08:00:00Z', due = '2026-12-07T08:00:00Z', company = { id: id(7), code: 'FICTIONAL-C1', name: 'Synthetic Company' }, people = [{ id: first, roles: ['master'] }, { id: second, roles: ['dpa'] }]
const decision = { code: 'DECISION', permission: 'hse.risk.approve', appointment: false, humanOnly: true, excluded: ['AUTHOR', 'SUBMITTER'], after: [], outcomes: ['APPROVE', 'RETURN'], held: false }
const head = { id: settingId, company, versionNo: 1, revision: 1, version: 4, state: 'DRAFT', contentHash: 'a'.repeat(64), approvedVersionNo: null, missing: [], asOf: at, history: [], people, canEdit: true, canSubmit: true, canDecide: false, canApprove: false, canRevise: false, canRetire: false, provenance: 'UserDeclaredUnverified', savedAt: at }
const calendar = { name: 'FICTIONAL week', timeZone: 'Europe/Istanbul', days: [{ day: 1, spans: [{ from: '09:00', to: '18:00' }] }], holidays: [], notes: null }
const calendarSetting = (over = {}) => ({ ...head, kind: 'CALENDAR', subjectType: null, calendar, approvers: null, moduleSteps: [], examples: [{ minutes: 60, dueAt: due }, { minutes: 2400, dueAt: null }], ...over })
const approverSetting = { ...head, kind: 'APPROVERS', subjectType: 'RISK_ASSESSMENT', calendar: null, approvers: { name: 'FICTIONAL people', steps: [{ step: 'DECISION', people: [], durationMinutes: null }], additionalMinutes: null, reminderMinutes: null, escalationMinutes: null, escalationId: null, notes: null, deputies: null }, moduleSteps: [decision], examples: [], missing: ['step_people:DECISION'] }
const content = { name: 'FICTIONAL risk steps', risk: 'HIGH', ownerId: first, notes: null, nodes: [emptyNode('start', 'START'), { ...emptyNode('approval_1', 'APPROVAL'), named: [first] }, emptyNode('step_decision', 'APPROVAL', 'DECISION'), { ...emptyNode('approved', 'END'), result: 'APPROVED' }],
  edges: [['start', 'approval_1', 'NEXT'], ['approval_1', 'step_decision', 'APPROVE'], ['step_decision', 'approved', 'APPROVE']].map(([from, to, outcome]) => ({ from, to, outcome, priority: null, condition: null })) }
const task = { id: taskId, nodeId: 'approval_1', label: null, step: null, assigneeId: techActor, state: 'OPEN', phase: 'OVERDUE', openedAt: at, dueAt: due, escalateAt: null, escalationId: null, outcome: null, reason: null, decidedBy: null, decidedAt: null, decidedAsDeputy: false, votes: ['APPROVE'], asDeputy: false, canReassign: true }
const run = (over = {}) => ({ id: runId, company, subjectType: 'RISK_ASSESSMENT', subjectId: recordId, reference: 'FICTIONAL-RA-1', href: `/app/risk-assessment/${id(8)}?id=${recordId}`, sourceState: 'WAITING', definitionId: id(9), definitionCode: 'FICTIONAL_RISK', versionNo: 2, calendarVersionNo: 3, approversVersionNo: 4, timeZone: 'Europe/Istanbul',
  state: 'RUNNING', blockCode: null, revision: 2, version: 7, content, trace: [{ nodeId: 'approval_1', kind: 'APPROVAL', result: 'WAITING' }], tasks: [task], events: [{ revision: 2, ordinal: 0, kind: 'STARTED', nodeId: null, code: null, reason: null, personId: null, actorId: first, at }, { revision: 2, ordinal: 1, kind: 'TASK_ASSIGNED', nodeId: 'approval_1', code: null, reason: null, personId: first, actorId: null, at }],
  assignable: [{ nodeId: 'approval_1', people: [second], additional: [second] }], people, startedBy: first, startedAt: at, endedAt: null, asOf: at, canAdvance: false, canAssign: false, canCancel: false, ...over })
const runRow = { id: runId, company, subjectType: 'RISK_ASSESSMENT', reference: 'FICTIONAL-RA-1', versionNo: 2, state: 'BLOCKED', blockCode: 'DECIDED_EARLY', openTasks: 0, overdueTasks: 0, startedAt: at, endedAt: null }
const mine = (over = {}) => ({ id: taskId, instanceId: runId, subjectType: 'RISK_ASSESSMENT', reference: 'FICTIONAL-RA-1', href: `/app/risk-assessment/${id(8)}?id=${recordId}`, label: null, step: 'DECISION', role: 'ASSIGNEE', phase: 'REMINDER', openedAt: at, dueAt: due, assigneeId: techActor, readable: true, ...over })

const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status })
function open(search: string, answers: Record<string, unknown>, write: () => Response) {
  window.history.replaceState(null, '', '/app/workflow-engine' + search)
  const fetch = vi.fn(async (url: string, init?: RequestInit) => {
    const route = new URL(url, 'https://synthetic.invalid').pathname.replace('/api/v1/', '')
    if (route === 'auth/session') return json({ authenticated: true, canRead: true, actorId: techActor, tenantId: techTenant, csrfToken: 'synthetic-csrf' })
    if (init?.method === 'POST' || init?.method === 'PUT') return write()
    return Object.hasOwn(answers, route) ? json(answers[route]) : json({ code: 'permission_denied' }, 403)
  })
  vi.stubGlobal('fetch', fetch); render(<WorkflowWorkspace/>)
  return () => fetch.mock.calls.filter(([, init]) => init?.method === 'POST' || init?.method === 'PUT').map(([url, init]) => ({ url: String(url).replace(/^.*\/api\/v1\//, ''), method: init!.method, body: JSON.parse(String(init!.body)) as Record<string, unknown> }))
}
const settings = { items: [], companies: [company], subjectTypes: ['RISK_ASSESSMENT', 'TOWAGE_PLAN'], canWrite: true }, runs = { items: [runRow], offset: 0, limit: 25, hasMore: false, canStart: true }
beforeEach(async () => { vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true); await changeAppLanguage('en', false) })
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })

describe('wire contract', () => {
  it('refuses a blocked run without a reason, an ended run with an open task and a number without the reading right', () => {
    expect(decodeWorkflowRun(run(), runId).state).toBe('RUNNING'); expect(() => decodeWorkflowRun(run(), second)).toThrow()
    for (const over of [{ state: 'BLOCKED' }, { blockCode: 'DECIDED_EARLY' }, { state: 'APPROVED' }, { state: 'APPROVED', endedAt: at }, { href: 'https://other.example.invalid' }, { state: 'ACTIVE' }]) expect(() => decodeWorkflowRun(run(over))).toThrow()
    expect(decodeRunPage(runs).items).toHaveLength(1); expect(() => decodeRunPage({ ...runs, items: [{ ...runRow, blockCode: null }] })).toThrow()
    expect(decodeMyTasks({ asOf: at, items: [mine()], total: 1 }).total).toBe(1); expect(() => decodeMyTasks({ asOf: at, items: [mine({ readable: false })], total: 1 })).toThrow()
    expect(() => decodeSetting(calendarSetting({ calendar: null }))).toThrow(); expect(() => decodeSetting(calendarSetting({ approvers: approverSetting.approvers }))).toThrow()
  })
  it('reads working hours only when they are complete and in order', () => {
    expect(parseSpans('')).toEqual([]); expect(parseSpans('09:00-12:30, 13:30 - 24:00')).toEqual([{ from: '09:00', to: '12:30' }, { from: '13:30', to: '24:00' }]); expect(spansText([{ from: '09:00', to: '12:30' }])).toBe('09:00-12:30')
    for (const bad of ['9-17', '09:00', '18:00-09:00', '09:00-12:00, 11:00-13:00', '09:00-25:00', '13:00-14:00, 09:00-10:00']) expect(parseSpans(bad)).toBeNull()
  })
  it('has a word in every language for every code', async () => {
    for (const language of locales) {
      await changeAppLanguage(language, false); const x = workflowCopyOf(language), words = x.w as Record<string, string>
      for (const code of phases) expect(words['ph_' + code]).toBeTruthy()
      for (const code of eventKinds) expect(words['ev_' + code]).toBeTruthy()
      for (const code of blockCodes) expect(words['bc_' + code] ?? words['rc_' + code]).toBeTruthy()
      for (const code of ['approved_version', 'business_calendar', 'approver_mapping', 'named_permission:x', 'cycle:x']) expect(blockerText(code, [], x).split(':')[0]).not.toBe(code.split(':')[0])
      for (const code of ['time_zone', 'working_days', 'step_people:DECISION', 'step_duration:DECISION', 'step_permission:DECISION', 'additional_duration', 'escalation', 'escalation_account']) expect(missingText(code, [], x).split(':')[0]).not.toBe(code.split(':')[0])
      for (const code of ['workflow_setting_exists', 'workflow_source_not_waiting', 'source_changed', 'workflow_running', 'workflow_already_finished', 'workflow_not_published', 'workflow_module_decision', 'workflow_task_closed', 'workflow_already_assigned', 'workflow_cancelled_after_vote', 'workflow_person_not_missing', 'workflow_due_unresolved']) expect(refusalText(code, x)).toBeTruthy()
    }
  }, 20_000)
})

describe('company settings', () => {
  it('creates a calendar for the chosen company and opens it', async () => {
    const writes = open('?tab=settings', { 'workflows/settings': settings }, () => json(calendarSetting())), user = userEvent.setup()
    // DEF-GRID-20261215: the form is in the side panel behind "New", not permanently under the list.
    await user.click(await screen.findByRole('button', { name: 'New' })); const save = within(screen.getByTestId('workflow-setting-new')).getByRole('button', { name: 'New setting' }); expect(save).toBeDisabled()
    await user.selectOptions(screen.getByLabelText('Type of setting'), 'CALENDAR'); await user.click(save); expect(writes()[0]).toMatchObject({ url: 'workflows/settings', method: 'POST', body: { companyId: company.id, kind: 'CALENDAR', subjectType: null } })
  })
  it('sends working hours and holidays and refuses hours that cannot be read', async () => {
    const writes = open(`?setting=${settingId}`, { 'workflows/settings': settings, [`workflows/settings/${settingId}`]: calendarSetting() }, () => json(calendarSetting())), user = userEvent.setup()
    expect(await screen.findByText(/This is not a legal or class approval/)).toBeInTheDocument(); expect(document.querySelector('[data-day="7"]')).toHaveTextContent('Closed'); expect(document.querySelector('[data-example="60"]')).toHaveTextContent('Europe/Istanbul'); expect(document.querySelector('[data-example="2400"]')).toHaveTextContent('too little working time')
    await user.click(screen.getByRole('button', { name: 'Edit draft' })); const tuesday = screen.getByLabelText('Tuesday'), save = screen.getByRole('button', { name: 'Save draft' }); await user.type(tuesday, '09:00'); expect(save).toBeDisabled(); await user.type(tuesday, '-12:00')
    await user.click(screen.getByRole('button', { name: 'Add day' })); expect(save).toBeDisabled(); await user.type(screen.getByLabelText('Date'), '2027-01-01'); await user.click(save)
    expect(writes()[0]).toEqual({ url: `workflows/settings/${settingId}/draft`, method: 'PUT', body: { expectedVersion: 4, approvers: null, calendar: { ...calendar, days: [...calendar.days, { day: 2, spans: [{ from: '09:00', to: '12:00' }] }], holidays: [{ date: '2027-01-01', name: null, spans: [] }] } } })
  })
  it('asks people and times for every step of the module', async () => {
    const writes = open(`?setting=${settingId}`, { 'workflows/settings': settings, [`workflows/settings/${settingId}`]: approverSetting }, () => json(approverSetting)), user = userEvent.setup()
    await screen.findByRole('heading', { name: `Approvers: ${subjectName('RISK_ASSESSMENT', workflowCopyOf('en'))}` }); expect(document.querySelector('[data-missing="step_people:DECISION"]')).toHaveTextContent('No person for the step: Decision'); await user.click(screen.getByRole('button', { name: 'Edit draft' }))
    const step = within(screen.getByRole('group', { name: 'Step of the module: Decision' })); expect(step.getByText('Permission: hse.risk.approve')).toBeInTheDocument(); await user.click(step.getAllByRole('checkbox')[1]); await user.type(step.getByLabelText(/^Time for this step/), '480'); await user.click(screen.getByRole('button', { name: 'Save draft' }))
    expect(writes()[0].body).toMatchObject({ calendar: null, approvers: { steps: [{ step: 'DECISION', people: [second], durationMinutes: 480 }], escalationId: null } })
  })
})

describe('runs and tasks', () => {
  it('starts a run only for a record that waits, and says why a type cannot start', async () => {
    const options = [{ subjectType: 'RISK_ASSESSMENT', company, versionNo: 2, missing: [], records: [{ id: recordId, reference: 'FICTIONAL-RA-1', at }], more: false }, { subjectType: 'TOWAGE_PLAN', company, versionNo: 1, missing: ['business_calendar'], records: [], more: false }]
    const writes = open('?tab=runs', { 'workflows/instances': runs, 'workflows/start-options': options }, () => json(run())), user = userEvent.setup(), form = within(await screen.findByRole('region', { name: 'Start a run' })); expect(screen.getByText(/^Blocked: The module decided before all steps/)).toBeInTheDocument()
    await user.selectOptions(form.getByLabelText('Record type'), `TOWAGE_PLAN ${company.id}`); expect(form.getByText('No approved working calendar for the company')).toBeInTheDocument(); expect(form.queryByRole('button', { name: 'Start a run' })).toBeNull()
    await user.selectOptions(form.getByLabelText('Record type'), `RISK_ASSESSMENT ${company.id}`); await user.selectOptions(form.getByLabelText('Record'), recordId); await user.click(form.getByRole('button', { name: 'Start a run' })); expect(writes()[0]).toMatchObject({ url: 'workflows/instances', body: { companyId: company.id, subjectType: 'RISK_ASSESSMENT', subjectId: recordId } })
  })
  it('gives an additional decision with a reason on the version that was read', async () => {
    const writes = open(`?run=${runId}`, { 'workflows/instances': { ...runs, canStart: false }, [`workflows/instances/${runId}`]: run() }, () => json(run({ version: 8 }))), user = userEvent.setup(), approve = await screen.findByRole('button', { name: 'Approve' }); expect(approve).toBeDisabled(); expect(screen.getByText(/Automatic check of the server/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Cancel the run' })).toBeNull(); await user.type(screen.getByLabelText('Reason (at least 10 characters)'), 'FICTIONAL second look'); await user.click(approve); expect(writes()[0]).toEqual({ url: `workflows/instances/${runId}/tasks/${taskId}/vote`, method: 'POST', body: { expectedVersion: 7, vote: 'APPROVE', reason: 'FICTIONAL second look' } })
  })
  it('DESIGN-D6 shows the run position: passed trace steps done, the open task current', async () => {
    open(`?run=${runId}`, { 'workflows/instances': { ...runs, canStart: false }, [`workflows/instances/${runId}`]: run() }, () => json(run()))
    const progress = await screen.findByRole('group', { name: 'Steps of this run' })
    const states = [...progress.querySelectorAll('[data-state]')].filter(e => e.classList.contains('step-progress__item')).map(e => e.getAttribute('data-state'))
    expect(states).toEqual(['done', 'current'])
  })
  it('offers no decision for a step of the module, only the way to its page', async () => {
    open(`?run=${runId}`, { 'workflows/instances': runs, [`workflows/instances/${runId}`]: run({ tasks: [{ ...task, nodeId: 'step_decision', step: 'DECISION', votes: [], canReassign: false }] }) }, () => json({}, 500)); expect(await screen.findByText(/^This decision is given on the page of the module/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Open the record' })).toBeInTheDocument(); for (const label of ['Approve', 'Reject', 'Return']) expect(screen.queryByRole('button', { name: label })).toBeNull()
  })
  it('lets an operator assign a person and cancel only the run', async () => {
    const writes = open(`?run=${runId}`, { 'workflows/instances': runs, [`workflows/instances/${runId}`]: run({ state: 'BLOCKED', blockCode: 'APPROVER_UNAVAILABLE', tasks: [], canAssign: true, canCancel: true }) }, () => json(run())), user = userEvent.setup(), group = within(await screen.findByRole('group', { name: 'Assign another person: Additional decision (approval_1)' }))
    expect(screen.getByText('Only the run ends. The record does not change.')).toBeInTheDocument(); await user.type(screen.getByLabelText('Reason (at least 10 characters)'), 'FICTIONAL person is absent'); await user.selectOptions(group.getByRole('combobox'), second); await user.click(group.getByRole('button')); expect(writes()[0]).toMatchObject({ url: `workflows/instances/${runId}/assign`, body: { expectedVersion: 7, nodeId: 'approval_1', personId: second } })
  })
  it('offers a further person only where one is missing and only from the named people', async () => {
    const third = id(77); open(`?run=${runId}`, { 'workflows/instances': runs, [`workflows/instances/${runId}`]: run({ state: 'BLOCKED', blockCode: 'APPROVER_UNAVAILABLE', tasks: [], canAssign: true, assignable: [{ nodeId: 'approval_1', people: [second, third], additional: [second] }, { nodeId: 'approval_2', people: [second], additional: [] }] }) }, () => json(run()))
    const group = within(await screen.findByRole('group', { name: 'Assign another person: Additional decision (approval_1)' })); expect(group.getAllByRole('option').map(o => (o as HTMLOptionElement).value)).toEqual(['', second]); expect(screen.getAllByRole('group', { name: /^Assign another person/ })).toHaveLength(1)
  })
  it('shows a task without the reading right as existing, without number and link', async () => {
    open('?tab=tasks', { 'workflows/tasks': { asOf: at, items: [mine(), mine({ id: id(20), reference: null, href: null, readable: false, role: 'ESCALATION', phase: 'ESCALATED' })], total: 2 } }, () => json({}, 500)); await screen.findByText('You may not read this record. Ask an operator to assign another person.')
    expect(document.querySelector('[data-phase="REMINDER"]')).toHaveTextContent(`${subjectName('RISK_ASSESSMENT', workflowCopyOf('en'))} · FICTIONAL-RA-1 · Decision · Due soon`); const hidden = document.querySelector<HTMLElement>('[data-phase="ESCALATED"]')!; expect(hidden).toHaveTextContent('Escalated to you'); expect(within(hidden).queryByRole('button')).toBeNull()
  })
})

// UAT-WF-02 (54.03 paragraph 311): an approved, time-bounded deputy decides in the approver's slot and says so; the task keeps its owner.
describe('UAT-WF-02 deputies', () => {
  const window = { principalId: first, deputyId: second, from: '2026-12-01T00:00:00.000Z', until: '2026-12-10T00:00:00.000Z' }
  it('checks a deputy rule before it can be saved', () => {
    expect(deputyProblem([window])).toBeNull(); expect(deputyProblem([])).toBeNull()
    expect(deputyProblem([{ ...window, deputyId: first }])).toBe('deputy_self')
    expect(deputyProblem([window, { ...window, principalId: second, deputyId: techActor }])).toBe('deputy_chain')
    expect(deputyProblem([{ ...window, until: window.from }])).toBe('deputy_window')
    expect(deputyProblem([{ ...window, until: '2027-03-15T00:00:00.000Z' }])).toBe('deputy_window')
    expect(deputyProblem([{ ...window, from: '' }])).toBe('deputy_incomplete')
    expect(deputyProblem([window, window])).toBe('deputy_duplicate')
  })
  it('reads deputy rules, deputy votes and deputy tasks on the wire', () => {
    expect(decodeSetting({ ...approverSetting, approvers: { ...approverSetting.approvers, deputies: [window] } }).approvers?.deputies).toEqual([window])
    expect(() => decodeSetting({ ...approverSetting, approvers: { ...approverSetting.approvers, deputies: [{ ...window, principalId: 'x' }] } })).toThrow()
    expect(() => decodeWorkflowRun(run({ tasks: [{ ...task, asDeputy: undefined }] }))).toThrow()
    expect(decodeMyTasks({ asOf: at, items: [mine({ role: 'DEPUTY' })], total: 1 }).items[0].role).toBe('DEPUTY')
  })
  it('votes as deputy with the flag and shows who decided for whom', async () => {
    const offered = { ...task, assigneeId: first, asDeputy: true, canReassign: false }
    const writes = open(`?run=${runId}`, { 'workflows/instances': { ...runs, canStart: false }, [`workflows/instances/${runId}`]: run({ tasks: [offered] }) }, () => json(run({ version: 8 }))), user = userEvent.setup()
    const approve = await screen.findByRole('button', { name: 'Approve' }); expect(screen.getByTestId('workflow-as-deputy')).toHaveTextContent('You decide as deputy of')
    await user.type(screen.getByLabelText('Reason (at least 10 characters)'), 'FICTIONAL second look'); await user.click(approve)
    expect(writes()[0]).toEqual({ url: `workflows/instances/${runId}/tasks/${taskId}/vote`, method: 'POST', body: { expectedVersion: 7, vote: 'APPROVE', reason: 'FICTIONAL second look', asDeputy: true } })
  })
  it('names the deputy decision in the run and the deputy task in the list', async () => {
    const done = { ...task, assigneeId: first, state: 'DONE', phase: null, outcome: 'APPROVE', reason: 'FICTIONAL second look', decidedBy: second, decidedAt: at, decidedAsDeputy: true, votes: [], canReassign: false }
    open(`?run=${runId}`, { 'workflows/instances': runs, [`workflows/instances/${runId}`]: run({ tasks: [done] }) }, () => json({}, 500))
    expect(await screen.findByText(/as deputy of/)).toBeInTheDocument()
  })
  it('edits deputy windows next to the approvers and refuses a self deputy', async () => {
    const writes = open(`?setting=${settingId}`, { 'workflows/settings': settings, [`workflows/settings/${settingId}`]: approverSetting }, () => json(approverSetting)), user = userEvent.setup()
    await user.click(await screen.findByRole('button', { name: 'Edit draft' })); await user.click(screen.getByRole('button', { name: 'Add deputy' }))
    const row = within(screen.getByRole('group', { name: 'Deputies 1' }))
    await user.selectOptions(row.getByLabelText('Approver'), first); expect([...(row.getByLabelText('Deputy') as HTMLSelectElement).options].map(o => o.value)).not.toContain(first)
    await user.selectOptions(row.getByLabelText('Deputy'), second); expect(screen.getByText(/^Every deputy row needs/)).toHaveAttribute('role', 'alert')
    expect(screen.getByRole('button', { name: 'Save draft' })).toBeDisabled()
    fireEvent.change(row.getByLabelText('From'), { target: { value: '2026-12-01T08:00' } }); fireEvent.change(row.getByLabelText('Until'), { target: { value: '2026-12-08T08:00' } })
    await user.click(screen.getByRole('button', { name: 'Save draft' }))
    expect(writes()[0].body).toMatchObject({ approvers: { deputies: [{ principalId: first, deputyId: second }] } })
    const saved = (writes()[0].body.approvers as { deputies: { from: string; until: string }[] }).deputies[0]; expect(Date.parse(saved.until) - Date.parse(saved.from)).toBe(7 * 86400000)
  })
})
