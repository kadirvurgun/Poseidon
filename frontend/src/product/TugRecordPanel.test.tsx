import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { TugChoiceList, TugChoicePicker, TugNamesProvider, TugPersonSelect } from './tug-names'
import { tugRecordApi } from './tug-record-api'
import { TugRecordPanel } from './TugRecordPanel'

// FIELDS-TUG-CREW. Fictional tugs, people and records only.
const vessel = '11111111-1111-4111-8111-111111111111', job = '22222222-2222-4222-8222-222222222222', ruleId = '33333333-3333-4333-8333-333333333333', actor = '44444444-4444-4444-8444-444444444444', other = '55555555-5555-4555-8555-555555555555', work = '66666666-6666-4666-8666-666666666666'
const at = '2026-12-05T08:00:00Z', signal = () => new AbortController().signal
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const rule = { id: ruleId, kind: 'TUG_JOB_CLOSURE_RULE', revision: 2, state: 'APPROVED', title: 'FICTIONAL closing list', basis: 'FICTIONAL procedure', items: [{ key: 'GEAR', text: 'FICTIONAL towing gear is stowed', area: null, required: true, allowNotApplicable: false }], acceptableAreas: [], validityMinutes: null, requireDeparture: null, approvedAt: at }
const step = (sequence: number, action: string, patch: object = {}) => ({ sequence, action, outcome: null, note: null, reason: 'FICTIONAL recorded reason', answers: [], rule, actorId: actor, recordedAt: at, deviations: [], ...patch })
const request = step(1, 'REQUEST', { outcome: 'COMPLETED', note: 'FICTIONAL work ended', reason: null, answers: [{ key: 'GEAR', answer: 'YES', note: null }] })
const record = (patch: object = {}) => ({ vesselId: vessel, jobId: job, version: 7, status: 'Submitted', assignments: [{ tugId: vessel, role: 'Lead', masterAck: 'Accepted', plannedStart: at, plannedEnd: at }], leadTug: vessel, towMaster: other, channel: 'VHF 12', standbyChannel: null,
  planId: null, planState: null, planRevision: null, briefingId: null, briefingState: null, weather: null, wind: null, seaState: null, riskState: 'ACCESS_REQUIRED', riskNo: null, riskId: null, riskVessel: null, actualStart: at, actualEnd: at,
  executions: [{ id: work, tugId: vessel, state: 'COMPLETED', verification: 'PENDING', startedAt: at, endedAt: at, startedBy: other, evidence: 1 }], evidence: 1, hiddenTugs: false, closedAt: null,
  rule, blockers: [], deviations: [], steps: [], canRequest: true, canDecide: false, canWithdraw: false, cannotDecide: null, cannotRequest: null, briefingAt: null, meaning: 'RecordCompleteness;NoSafetyStatement', sourceVersion: 'FICTIONAL', ...patch })
const directory = { vesselId: vessel, actorId: actor, tugs: [{ id: vessel, code: 'TUG-F', name: 'FICTIONAL Tug' }], hasMoreTugs: false,
  people: [{ id: other, roles: [], name: 'FICTIONAL Master', nameState: 'Visible' }, { id: actor, roles: [], name: null, nameState: 'Restricted' }], roles: [] }
const choices = (field: string, items: object[], patch: object = {}) => ({ vesselId: vessel, field, state: 'AVAILABLE', items, hasMore: false, ...patch })
let shown: unknown, answer: (url: string) => unknown, writes: { url: string; body: Record<string, unknown> }[], reply: () => Response
beforeEach(async () => {
  await changeAppLanguage('en', false); shown = record(); writes = []; reply = () => json(shown); answer = () => null
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    if (init?.method === 'POST') { writes.push({ url, body: JSON.parse(String(init.body)) }); return reply() }
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId: actor, tenantId: ruleId, csrfToken: 'synthetic-only' })
    if (url.includes('tug-directory')) return json(directory)
    if (url.includes('/record')) return json(shown)
    const found = answer(url); return found ? json(found) : json({}, 404)
  }))
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks() })
const user = { authenticated: true, canRead: true, actorId: actor, tenantId: ruleId, csrfToken: 'synthetic-only' } as never
const open = (offline = false) => render(<TugNamesProvider vessel={vessel} language="en"><TugRecordPanel vessel={vessel} job={job} version={7} language="en" user={user} offline={offline} onChanged={() => {}}/></TugNamesProvider>)

it('refuses a record that contradicts itself', async () => {
  for (const bad of [{ status: 'Closed' }, { closedAt: at }, { canDecide: true }, { steps: [request] }, { riskState: 'LINKED' }, { status: 'Draft' }, { cannotDecide: 'TOOK_PART' }, { cannotDecide: 'SOMEONE' }, { deviations: [{ executionId: work, tugId: vessel, kind: 'REJECTED', answer: 'FICTIONAL already answered', reason: null }] }, { deviations: [{ executionId: work, tugId: vessel, kind: 'LATE', answer: null, reason: null }] }, { cannotRequest: 'TUG_NOT_VISIBLE' }, { vesselId: other }, { surprise: 1 }]) {
    shown = record(bad); await expect(tugRecordApi.record(vessel, job, signal()), JSON.stringify(bad)).rejects.toMatchObject({ status: 502 })
  }
  shown = record({ status: 'Closed', closedAt: at, canRequest: false, steps: [request, step(2, 'CLOSE')] }); await expect(tugRecordApi.record(vessel, job, signal())).resolves.toMatchObject({ status: 'Closed' })
})

it('asks for closing only with a result, a text and every answer of the company rule', async () => {
  open(); const panel = await screen.findByTestId('tug-job-record'), form = within(panel).getByRole('form', { name: 'Ask to close' }), send = within(form).getByRole('button', { name: 'Ask to close' })
  await waitFor(() => expect(panel).toHaveTextContent('TUG-F · FICTIONAL Tug')); expect(panel).toHaveTextContent('FICTIONAL Master')
  await userEvent.click(send); expect(within(form).getByText('Fix 3 fields')).toBeInTheDocument(); expect(writes).toHaveLength(0)
  await userEvent.selectOptions(form.querySelector('#tug-close-outcome')!, 'COMPLETED'); await userEvent.type(form.querySelector('#tug-close-note')!, 'FICTIONAL work ended'); await userEvent.click(send); expect(within(form).getByText('Fix 1 field')).toBeInTheDocument(); expect(form.querySelector('#tug-close-GEAR')).toHaveAttribute('aria-invalid', 'true'); expect(writes).toHaveLength(0)
  await userEvent.selectOptions(form.querySelector('#tug-close-GEAR')!, 'YES'); await userEvent.click(send)
  await waitFor(() => expect(writes).toHaveLength(1)); expect(writes[0].url).toContain(`tug-jobs/${job}/closure?vesselId=${vessel}`)
  expect(writes[0].body).toEqual({ expectedVersion: 7, outcome: 'COMPLETED', note: 'FICTIONAL work ended', ruleId, answers: [{ key: 'GEAR', answer: 'YES', note: null }] })
})

it('names the open points and offers no request without a rule', async () => {
  shown = record({ blockers: ['execution_not_finished', 'execution_evidence_missing'] }); const first = open()
  expect(await screen.findByText('A towage operation has not ended yet.')).toBeInTheDocument()
  expect(screen.getByText(/The Tug Master adds it on the operation record/)).toBeInTheDocument(); expect(screen.getByRole('button', { name: 'Ask to close' })).toBeDisabled(); first.unmount()
  shown = record({ rule: null, canRequest: false }); open(); await screen.findByTestId('tug-job-record'); expect(screen.queryByRole('button', { name: 'Ask to close' })).toBeNull()
})

// QA H1: what can no longer be corrected does not block; the request states for each how it was dealt with, and the decider reads it.
it('asks for an answer to every stated deviation and shows the answers to the person who decides', async () => {
  shown = record({ deviations: [{ executionId: work, tugId: vessel, kind: 'REJECTED', answer: null, reason: 'FICTIONAL release time is wrong' }] }); const first = open()
  const panel = await screen.findByTestId('tug-job-record'), form = within(panel).getByRole('form', { name: 'Ask to close' }), send = within(form).getByRole('button', { name: 'Ask to close' })
  expect(panel).toHaveTextContent('Another person rejected the record of this operation: FICTIONAL release time is wrong')
  await userEvent.selectOptions(form.querySelector('#tug-close-outcome')!, 'COMPLETED'); await userEvent.type(form.querySelector('#tug-close-note')!, 'FICTIONAL work ended')
  await userEvent.selectOptions(form.querySelector('#tug-close-GEAR')!, 'YES'); await userEvent.click(send); expect(form.querySelector(`#tug-close-d-${work}`)).toHaveAttribute('aria-invalid', 'true'); expect(writes).toHaveLength(0)
  await userEvent.type(form.querySelector(`#tug-close-d-${work}`)!, 'FICTIONAL corrected in the daily log'); await userEvent.click(send)
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(writes[0].body).toMatchObject({ deviations: [{ executionId: work, text: 'FICTIONAL corrected in the daily log' }] }); first.unmount()
  shown = record({ canRequest: false, canDecide: true, steps: [{ ...request, deviations: [{ executionId: work, tugId: vessel, kind: 'NO_EVIDENCE', answer: 'FICTIONAL photos were lost', reason: null }] }] }); const second = open()
  await waitFor(() => expect(document.querySelector('[data-deviation="NO_EVIDENCE"]')).toHaveTextContent('Checked without any evidence entry: FICTIONAL photos were lost')); second.unmount()
  // QA M7: a person who cannot see every tug of the job neither asks nor decides; the page says so without naming the tug, and a refusal reads as a sentence.
  shown = record({ canRequest: false, cannotRequest: 'TUG_NOT_VISIBLE', hiddenTugs: true }); const blind = open()
  expect(await screen.findByText(/You cannot see every tug of this job/)).toBeInTheDocument(); expect(screen.queryByRole('button', { name: 'Ask to close' })).toBeNull(); blind.unmount()
  shown = record({ deviations: [{ executionId: work, tugId: vessel, kind: 'NO_EVIDENCE', answer: null, reason: null }] }); reply = () => json({ code: 'tug_closure_deviation_unanswered', missing: ['deviation:' + work] }, 422); open()
  const again = await screen.findByRole('form', { name: 'Ask to close' })
  await userEvent.selectOptions(again.querySelector('#tug-close-outcome')!, 'COMPLETED'); await userEvent.type(again.querySelector('#tug-close-note')!, 'FICTIONAL work ended')
  await userEvent.selectOptions(again.querySelector('#tug-close-GEAR')!, 'YES'); await userEvent.type(again.querySelector(`#tug-close-d-${work}`)!, 'FICTIONAL photos were lost'); await userEvent.click(within(again).getByRole('button', { name: 'Ask to close' }))
  const alert = await screen.findByRole('alert'); expect(alert).toHaveTextContent('Each stated deviation needs an answer'); expect(alert).not.toHaveTextContent('deviation:')
})

it('lets only the person the server names decide, and keeps a way back', async () => {
  shown = record({ canRequest: false, canWithdraw: true, steps: [request] }); const own = open()
  expect(await screen.findByText(/Another person, who took no part in this request, decides/)).toBeInTheDocument()
  expect(screen.getByRole('button', { name: 'Withdraw the request' })).toBeInTheDocument(); expect(screen.queryByRole('button', { name: 'Close' })).toBeNull(); own.unmount()
  // The page says in plain words why this reader does not decide.
  shown = record({ canRequest: false, steps: [request], cannotDecide: 'PERMISSION_REQUIRED', briefingAt: at, weather: 'FICTIONAL SW 4' }); const plain = open()
  expect(await screen.findByText(/your account does not have the right to close tug jobs/)).toBeInTheDocument(); expect(screen.getByText(/^Weather in the briefing/)).toBeInTheDocument(); plain.unmount()
  // A point opened after the request: closing is stopped, returning is not.
  shown = record({ canRequest: false, canDecide: true, steps: [request], blockers: ['execution_not_finished'] }); reply = () => json({ code: 'tug_closure_execution_changed' }, 409); open(); await screen.findByTestId('tug-job-record')
  await userEvent.type(document.querySelector('#tug-close-reason')!, 'FICTIONAL recorded reason')
  expect(screen.getByRole('button', { name: 'Close' })).toBeDisabled(); await userEvent.click(screen.getByRole('button', { name: /^Return/ }))
  await waitFor(() => expect(writes[0].body).toEqual({ expectedVersion: 7, sequence: 1, decision: 'RETURN', reason: 'FICTIONAL recorded reason' }))
  expect(await screen.findByText(/The towage records changed after the request/)).toBeInTheDocument()
})

it('holds the decision on the saved job while the page has unsaved edits', async () => {
  shown = record({ canRequest: false, canDecide: true, steps: [request] })
  render(<TugNamesProvider vessel={vessel} language="en"><TugRecordPanel unsaved vessel={vessel} job={job} version={7} language="en" user={user} offline={false} onChanged={() => {}}/></TugNamesProvider>); await screen.findByTestId('tug-job-record')
  await userEvent.type(document.querySelector('#tug-close-reason')!, 'FICTIONAL recorded reason'); const close = screen.getByRole('button', { name: 'Close' })
  expect(close).toHaveAttribute('aria-disabled', 'true'); expect(close).toHaveAccessibleDescription('Save the draft first'); await userEvent.click(close); await userEvent.click(screen.getByRole('button', { name: /^Return/ })); expect(writes).toHaveLength(0)
})

it('shows a closed job as final and sends nothing while offline', async () => {
  shown = record({ status: 'Closed', closedAt: at, canRequest: false, steps: [request, step(2, 'CLOSE')] }); const closed = open()
  expect(await screen.findByText('This job is closed. The closed record cannot be changed or opened again.')).toBeInTheDocument(); expect(screen.queryByRole('form')).toBeNull(); closed.unmount()
  shown = record({ canRequest: false, canWithdraw: true, steps: [request] }); open(true); await screen.findByTestId('tug-job-record')
  await userEvent.type(document.querySelector('#tug-close-reason')!, 'FICTIONAL recorded reason'); expect(screen.getByRole('button', { name: 'Withdraw the request' })).toBeDisabled()
})

it('offers records and people by name and keeps a hidden saved link', async () => {
  answer = url => url.includes('ids=') ? choices('DEFECT', []) : url.includes('field=DEFECT') ? choices('DEFECT', [{ id: work, label: 'D-1 · FICTIONAL winch', state: null, revision: 3 }], { hasMore: true }) : choices('CERTIFICATE', [], { state: 'ACCESS_REQUIRED' })
  const list = vi.fn(), pick = vi.fn(), person = vi.fn()
  render(<TugNamesProvider vessel={vessel} language="en"><TugChoiceList id="d" label="Defects" field="DEFECT" vessel={vessel} disabled={false} max={5} value={[other]} onChange={list}/>
    <TugChoicePicker id="c" label="Certificate" field="CERTIFICATE" vessel={vessel} disabled={false} value={other} onChange={pick}/><TugPersonSelect id="p" label="Person" value="" onChange={person} disabled={false} taken={[actor]}/></TugNamesProvider>)
  const add = await screen.findByRole('combobox', { name: 'Add: Defects' }); await userEvent.selectOptions(add, work); expect(list).toHaveBeenCalledWith([other, work])
  expect(screen.getByRole('searchbox', { name: /Defects/ })).toBeInTheDocument(); expect(screen.getByText('There are more records. Search to find them.')).toBeInTheDocument()
  // A link the reader cannot see stays chosen; the field says why it has no names.
  expect(screen.getByLabelText('Certificate')).toHaveValue(other); await waitFor(() => expect(document.querySelector('[data-state="access-required"]')).not.toBeNull())
  const people = screen.getByLabelText('Person'); await waitFor(() => expect(within(people).getAllByRole('option').map(o => o.textContent)).toEqual(['—', 'FICTIONAL Master']))
  expect(screen.queryByRole('textbox', { name: /id$/i })).toBeNull()
})

it('refuses a name without the right to it and records behind a closed module', async () => {
  answer = () => choices('DEFECT', [{ id: work, label: 'D-1', state: null, revision: 1 }], { state: 'ACCESS_REQUIRED' }); await expect(tugRecordApi.choices(vessel, 'DEFECT', {}, signal())).rejects.toMatchObject({ status: 502 })
  const facts = (patch: object) => ({ vesselId: vessel, fuel: { state: 'NOT_RECORDED', quantity: null, unit: null, logDate: null, logState: null }, crew: { state: 'ACCESS_REQUIRED', people: [], attention: null, truncated: false }, jobs: { open: 0, nextFourHours: 0, nextId: null, nextNumber: null, nextStart: null }, lastSyncAt: null, observedAt: at, ...patch })
  answer = () => facts({}); await expect(tugRecordApi.facts(vessel, signal())).resolves.toMatchObject({ jobs: { open: 0 } })
  answer = () => facts({ fuel: { state: 'NOT_RECORDED', quantity: '0', unit: 'L', logDate: null, logState: null } }); await expect(tugRecordApi.facts(vessel, signal())).rejects.toMatchObject({ status: 502 })
})
