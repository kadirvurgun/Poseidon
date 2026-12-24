import { afterEach, expect, it, vi } from 'vitest'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { changeAppLanguage } from '../i18n'
import type { Session } from './api'
import { CompanyRulesPanel } from './CompanyRulesPanel'

afterEach(() => { vi.unstubAllGlobals() })
const person = '22222222-2222-4222-8222-222222222222', session = { authenticated: true, canRead: true, actorId: person, tenantId: person, csrfToken: 'synthetic-only' }
type Sent = { path: string; body: Record<string, unknown> }
// One server: the list answers with the given rules and rights; every command is recorded and answered as saved.
const serve = async (items: unknown[] = [], rights: { canDraft?: boolean; canApprove?: boolean; copilot?: unknown } = {}) => {
  await changeAppLanguage('en', false); const sent: Sent[] = []
  vi.stubGlobal('fetch', vi.fn(async (input: string, init?: RequestInit) => {
    const path = String(input).replace(/^.*\/api\/v1\//, ''), json = (v: unknown) => new Response(JSON.stringify(v), { headers: { 'Content-Type': 'application/json' } })
    if (path === 'auth/session') return json(session)
    if (init?.method === 'POST') { sent.push({ path, body: JSON.parse(String(init.body)) }); return json({ id: '99999999-9999-4999-8999-999999999999', revision: 1, version: 1, replayed: false }) }
    return json({ items, people: [], roles: [], canDraft: rights.canDraft ?? true, canApprove: rights.canApprove ?? false, copilot: rights.copilot ?? { provider: 'TEST_EXTRACT', models: [], defaultModel: null } })
  }))
  const view = render(<CompanyRulesPanel language="en" user={session as unknown as Session} offline={false}/>)
  return { sent, view }
}
// "New rule" → choose the type → the form of that type.
const newRule = async (name: string) => {
  fireEvent.click((await screen.findAllByRole('button', { name: 'New rule' }))[0])
  const select = screen.getByLabelText('Rule type') as HTMLSelectElement
  fireEvent.change(select, { target: { value: (within(select).getByRole('option', { name }) as HTMLOptionElement).value } })
  return screen.findByRole('form', { name: `Enter a new version: ${name}` })
}
const field = (form: HTMLElement) => (name: RegExp, value: string) => fireEvent.change(within(form).getByLabelText(name), { target: { value } })

// The form of each type still writes exactly the content schema of that type (UXF-04 changes the screen, not the rule content).
it('enters required controls with their use, the targets and the age limit', async () => {
  const { sent } = await serve(); const form = await newRule('Required cyber controls and recovery targets'), set = field(form)
  fireEvent.click(within(form).getByRole('button', { name: 'Add entry' })); set(/^Code/, 'FIC-C1'); set(/^Name(?! –)/, 'FICTIONAL control'); set(/^Area/, 'ACCESS_REVIEW'); set(/Longest recovery/, '240'); set(/Largest loss/, '60'); set(/Oldest allowed/, '6')
  fireEvent.click(within(form).getByRole('checkbox', { name: 'High' })); fireEvent.submit(form)
  await waitFor(() => expect(sent[0]?.body).toMatchObject({ kind: 'CYBER_REQUIRED_CONTROLS', expectedVersion: null, content: { items: [{ key: 'FIC-C1', area: 'ACCESS_REVIEW', required: null }], acceptableAreas: ['HIGH'], periodMonths: 6, recoveryMinutes: 240, dataLossMinutes: 60 } }))
})
it('enters the cyber inventory rule with at most one age limit and the dotted version case', async () => {
  const { sent } = await serve(); const form = await newRule('Cyber inventory rule'), set = field(form)
  expect(within(form).getByRole('checkbox', { name: 'Four-part dotted software versions (e.g. 2.1.0.4)' })).not.toBeChecked()
  fireEvent.click(within(form).getByRole('button', { name: 'Add interval' })); expect(within(form).queryByRole('button', { name: 'Add interval' })).toBeNull()
  set(/^Basis for the interval/, 'FICTIONAL yearly check'); set(/^Area/, 'VERIFICATION_MAX_AGE'); set(/^Largest age in days/, '365')
  fireEvent.click(within(form).getByRole('checkbox', { name: 'Four-part dotted software versions (e.g. 2.1.0.4)' })); fireEvent.submit(form)
  await waitFor(() => expect(sent[0]?.body).toMatchObject({ kind: 'CYBER_INVENTORY_RULE', content: { items: [{ area: 'VERIFICATION_MAX_AGE', intervalDays: 365, required: null }], acceptableAreas: ['DOTTED_SOFTWARE_VERSION'] } }))
})
it('enters required evidence with the title of its control and no area', async () => {
  const { sent } = await serve(); const form = await newRule('Required evidence list'), set = field(form)
  fireEvent.click(within(form).getByRole('button', { name: 'Add entry' })); set(/^Code/, 'FIC-E1'); set(/Title of the control/, 'FICTIONAL control '); set(/Title of the evidence(?! –)/, 'FICTIONAL evidence'); expect(within(form).queryByLabelText(/^Area/)).toBeNull(); fireEvent.submit(form)
  await waitFor(() => expect(sent[0]?.body).toMatchObject({ kind: 'REQUIRED_EVIDENCE', content: { items: [{ key: 'FIC-E1', control: 'FICTIONAL control', text: 'FICTIONAL evidence', area: null }] } }))
})
it('enters a port list with codes and names only and refuses a repeated or malformed code', async () => {
  const { sent } = await serve(); const form = await newRule('Port list'), all = (name: RegExp) => within(form).getAllByLabelText(name)
  const save = within(form).getByRole('button', { name: 'Save' }), add = within(form).getByRole('button', { name: 'Add entry' })
  // PO6-D form action standard: Cancel · Save side by side, fixed to the window, a direct child of the form.
  const bar = save.closest('[role="group"]') as HTMLElement
  expect(bar).toHaveClass('record-form-actions--sticky'); expect(bar.parentElement).toBe(form)
  expect(within(bar).getAllByRole('button').map(b => b.textContent)).toEqual(['Cancel', 'Save'])
  expect(within(form).queryByLabelText(/Required/)).toBeNull()
  fireEvent.click(add); fireEvent.click(add); fireEvent.change(all(/^Code/)[0], { target: { value: 'fic-north' } }); fireEvent.change(all(/^Name/)[0], { target: { value: 'FICTIONAL port North' } })
  fireEvent.change(all(/^Code/)[1], { target: { value: 'FIC-NORTH' } }); expect(save).toBeDisabled(); expect(form.querySelector('[data-state="form-invalid"]')).toHaveTextContent(/Correct the marked fields/)
  fireEvent.change(all(/^Code/)[1], { target: { value: 'bad code' } }); expect(save).toBeDisabled()
  fireEvent.change(all(/^Code/)[1], { target: { value: 'FIC-SOUTH' } }); expect(save).toBeEnabled(); fireEvent.submit(form)
  await waitFor(() => expect(sent).toHaveLength(1))
  expect(sent[0]).toMatchObject({ path: 'company-rules', body: { kind: 'PORT_LIST', content: { items: [{ key: 'FIC-NORTH', text: 'FICTIONAL port North', area: null, required: null }, { key: 'FIC-SOUTH', text: null }] } } })
  // A saved draft opens on its own page.
  await waitFor(() => expect(screen.getByTestId('company-rules')).toHaveAttribute('data-page', 'view'))
})

// U-19: the FICTIONAL examples of the synthetic fixture have no writer. The list loads and names the example as such;
// a writer-less rule that is not synthetic is a contract failure and says that retrying does not help.
const content = { title: 'FICTIONAL port list', basis: 'FICTIONAL example for testing.', items: [{ key: 'FIC-NORTH', text: 'FICTIONAL North Harbour', area: null, required: null, allowNotApplicable: null }],
  acceptableAreas: [], validityMinutes: null, requireDeparture: null, minimumPresent: null, requiredInputs: [], mandates: [], chairMayApproveMinutes: null, participantMayDecide: null, verifierMayEvaluate: null, periodMonths: null }
const example = (patch: object = {}) => ({ id: '55555555-5555-4555-8555-555555555555', kind: 'PORT_LIST', revision: 1, version: 7, state: 'DRAFT', content, hash: 'a'.repeat(64), missing: [], actorId: null,
  savedAt: '2026-12-05T10:00:00Z', provenance: 'SyntheticUnverified', approvedBy: null, approvedAt: null, approvalReason: null, endedAt: null, endReason: null, canEdit: true, canApprove: false, canWithdraw: false, ...patch })
const approvedRule = (patch: object = {}) => example({ id: '66666666-6666-4666-8666-666666666666', kind: 'VOYAGE_CLOSURE_RULE', state: 'APPROVED', provenance: 'UserDeclaredUnverified', actorId: '77777777-7777-4777-8777-777777777777',
  approvedBy: '88888888-8888-4888-8888-888888888888', approvedAt: '2026-12-05T11:00:00Z', approvalReason: 'FICTIONAL reason', canEdit: false, content: { ...content, title: 'FICTIONAL closure rule', items: [] }, ...patch })
const rowOf = (text: string) => screen.getByText(text).closest('tr') as HTMLElement
const statusOf = (text: string) => within(rowOf(text)).getByText((_, node) => node?.hasAttribute('data-status') === true).getAttribute('data-status')

it('loads the fictional example rules that have no writer and names them as examples', async () => {
  const { view } = await serve([example()])
  expect(await screen.findByText('FICTIONAL port list')).toBeInTheDocument()
  expect(statusOf('FICTIONAL port list')).toBe('WAITING')
  fireEvent.doubleClick(rowOf('FICTIONAL port list'))
  const detail = await screen.findByTestId('company-rule-detail')
  expect(view.container.querySelector('[data-writer="example"]')).toHaveTextContent('System (fictional example)')
  expect(within(detail).getByText(/complete and awaits approval/)).toBeInTheDocument()
  expect(screen.queryByRole('alert')).toBeNull()
})
it('treats a writer-less rule that is not synthetic as a contract failure that retrying does not fix', async () => {
  await serve([example({ provenance: 'UserDeclaredUnverified' })])
  const alert = await screen.findByRole('alert'); expect(alert.querySelector('[data-error-kind="contract"]')).toHaveTextContent(/Trying again gives the same result/)
})
it('loads the idea criteria with the anonymous-submission choice together with the other examples (UAT d14 contract failure)', async () => {
  await serve([example(), example({ id: '66666666-6666-4666-8666-666666666666', kind: 'IDEA_EVALUATION_METHOD', content: { ...content, title: 'FICTIONAL idea evaluation criteria', acceptableAreas: ['ANONYMOUS_SUBMISSION'] } })])
  expect(await screen.findByText('FICTIONAL port list')).toBeInTheDocument()
  expect(screen.queryByRole('alert')).toBeNull()
})

// UXF-04: the grid of revisions with the columns the PO asked for, status words, history behind a choice and the row commands.
it('lists every revision with type, name, status, revision, last change and changer, and every undefined type', async () => {
  await serve([example({ missing: ['title'] }), approvedRule(), approvedRule({ id: '12121212-1212-4212-8212-121212121212', state: 'SUPERSEDED', revision: 0 + 1, endedAt: '2026-12-06T09:00:00Z', endReason: 'FICTIONAL replaced', content: { ...content, title: 'FICTIONAL older closure rule', items: [] } })])
  const grid = await screen.findByRole('table')
  expect(within(grid).getAllByRole('columnheader').map(h => h.textContent)).toEqual(expect.arrayContaining(['Rule type', 'Name', 'Status', 'Revision', 'Last change', 'Changed by']))
  expect(statusOf('FICTIONAL port list')).toBe('DRAFT'); expect(statusOf('FICTIONAL closure rule')).toBe('EFFECTIVE')
  expect(within(rowOf('FICTIONAL port list')).getByText('Draft')).toBeInTheDocument(); expect(within(rowOf('FICTIONAL closure rule')).getByText('In force')).toBeInTheDocument()
  expect(within(grid).getAllByText('Not defined').length).toBeGreaterThan(20)
  // A replaced version is history: hidden until asked for.
  expect(screen.queryByText('FICTIONAL older closure rule')).toBeNull()
  fireEvent.click(screen.getByRole('checkbox', { name: /Also show replaced/ }))
  expect(statusOf('FICTIONAL older closure rule')).toBe('SUPERSEDED')
})
it('deletes only a draft, after a confirmation, as a discard command with its version and hash', async () => {
  const { sent } = await serve([example({ provenance: 'UserDeclaredUnverified', actorId: person }), approvedRule()]); await screen.findByText('FICTIONAL closure rule')
  fireEvent.click(within(rowOf('FICTIONAL closure rule')).getAllByRole('cell')[1])
  expect(screen.queryByRole('button', { name: 'Delete' })).toBeNull()
  fireEvent.click(within(rowOf('FICTIONAL port list')).getAllByRole('cell')[1])
  fireEvent.click(screen.getByRole('button', { name: 'Delete' }))
  const confirm = screen.getByRole('alertdialog'); expect(confirm).toHaveTextContent('Delete the draft "FICTIONAL port list"?')
  fireEvent.click(within(confirm).getAllByRole('button')[0])
  await waitFor(() => expect(sent).toEqual([{ path: 'company-rules/55555555-5555-4555-8555-555555555555/discard', body: { expectedVersion: 7, contentHash: 'a'.repeat(64) } }]))
})
it('edits a rule in force as a new draft revision that starts from its values', async () => {
  const { sent } = await serve([approvedRule()]); await screen.findByText('FICTIONAL closure rule')
  fireEvent.click(within(rowOf('FICTIONAL closure rule')).getAllByRole('cell')[1])
  fireEvent.click(screen.getByRole('button', { name: 'Edit' }))
  const page = await screen.findByTestId('company-rule-form')
  expect(within(page).getByText('Revision 1 in force does not change; your changes are saved as a new draft revision.')).toBeInTheDocument()
  const form = within(page).getByRole('form'); expect(within(form).getByLabelText(/^Title/)).toHaveValue('FICTIONAL closure rule')
  fireEvent.change(within(form).getByLabelText(/^Title/), { target: { value: 'FICTIONAL closure rule v2' } }); fireEvent.submit(form)
  await waitFor(() => expect(sent[0]).toMatchObject({ path: 'company-rules', body: { kind: 'VOYAGE_CLOSURE_RULE', expectedVersion: null, content: { title: 'FICTIONAL closure rule v2' } } }))
  expect((sent[0].body as { id: string }).id).not.toBe('66666666-6666-4666-8666-666666666666')
})
it('withdraws a rule in force only from its page with a written reason, never by a shortcut', async () => {
  const { sent } = await serve([approvedRule({ canWithdraw: true })], { canApprove: true }); await screen.findByText('FICTIONAL closure rule')
  fireEvent.click(within(rowOf('FICTIONAL closure rule')).getAllByRole('cell')[1])
  fireEvent.click(screen.getByRole('button', { name: 'Withdraw' }))
  const detail = await screen.findByTestId('company-rule-detail'); expect(within(detail).getByText(/write a reason below/)).toBeInTheDocument()
  const action = within(detail).getAllByRole('button', { name: 'Withdraw' }).at(-1)!; expect(action).toBeDisabled(); expect(sent).toHaveLength(0)
  fireEvent.change(within(detail).getByLabelText(/Reason/), { target: { value: 'FICTIONAL no longer used' } }); fireEvent.click(action)
  await waitFor(() => expect(sent[0]).toMatchObject({ path: 'company-rules/66666666-6666-4666-8666-666666666666/decision', body: { decision: 'WITHDRAW', reason: 'FICTIONAL no longer used' } }))
})
it('offers no new rule and no edit without the right to enter rules', async () => {
  await serve([approvedRule()], { canDraft: false })
  await screen.findByText('FICTIONAL closure rule')
  expect(screen.queryByRole('button', { name: 'New rule' })).toBeNull()
  fireEvent.click(within(rowOf('FICTIONAL closure rule')).getAllByRole('cell')[1])
  expect(screen.getByRole('button', { name: 'Edit' })).toBeDisabled()
})
it('leads a type with an open draft to that draft instead of a second one', async () => {
  await serve([example()])
  fireEvent.click((await screen.findAllByRole('button', { name: 'New rule' }))[0])
  const option = within(screen.getByLabelText('Rule type')).getByRole('option', { name: /Port list/ }) as HTMLOptionElement
  expect(option.disabled).toBe(true); expect(option.textContent).toContain('open draft')
})

// UAT5-COPILOT-MODEL: the assistant rule offers exactly the models of the configured service and "server default"; a chosen model is sent with the draft.
const anthropic = { provider: 'ANTHROPIC', models: ['claude-haiku-5-5', 'claude-sonnet-5-5', 'claude-opus-5-5'], defaultModel: 'claude-opus-5-5' }
it('offers the models of the configured answer service and sends the chosen one', async () => {
  const { sent } = await serve([], { canApprove: true, copilot: anthropic }); const form = await newRule('Rule for using the assistant'), select = within(form).getByLabelText('Model of the answer service') as HTMLSelectElement
  expect([...select.options].map(o => o.textContent)).toEqual(['Server default (claude-opus-5-5)', 'claude-haiku-5-5', 'claude-sonnet-5-5', 'claude-opus-5-5']); expect(select.value).toBe('')
  fireEvent.change(select, { target: { value: 'claude-sonnet-5-5' } }); fireEvent.submit(form)
  await waitFor(() => expect(sent[0]?.body).toMatchObject({ kind: 'COPILOT_USE_RULE', content: { model: 'claude-sonnet-5-5' } }))
})
it('keeps the server default as null and names a missing catalogue', async () => {
  const { sent } = await serve([], { canApprove: true }); const form = await newRule('Rule for using the assistant'), select = within(form).getByLabelText('Model of the answer service') as HTMLSelectElement
  expect([...select.options].map(o => o.textContent)).toEqual(['Server default']); expect(within(form).getByText(/has no models to choose from/)).toBeInTheDocument(); fireEvent.submit(form)
  await waitFor(() => expect(sent).toHaveLength(1)); expect((sent[0].body.content as Record<string, unknown>).model ?? null).toBeNull()
})
it('marks a model of an approved rule that the server no longer offers and does not save it again', async () => {
  const approved = example({ kind: 'COPILOT_USE_RULE', state: 'APPROVED', provenance: 'UserDeclaredUnverified', actorId: '77777777-7777-4777-8777-777777777777', approvedBy: '88888888-8888-4888-8888-888888888888', approvedAt: '2026-12-05T11:00:00Z',
    approvalReason: 'FICTIONAL reason', canEdit: false, content: { ...content, items: [], title: 'FICTIONAL assistant rule', acceptableAreas: ['LEARNING'], requiredInputs: ['ANTHROPIC'], model: 'claude-haiku-5-5' } })
  const { sent } = await serve([approved], { canApprove: true, copilot: { ...anthropic, models: ['claude-opus-5-5'] } })
  await screen.findByText('FICTIONAL assistant rule'); fireEvent.doubleClick(rowOf('FICTIONAL assistant rule'))
  const detail = await screen.findByTestId('company-rule-detail'); expect(within(detail).getAllByText('no longer offered by the server')[0].closest('[data-state]')).toHaveAttribute('data-state', 'model-unavailable')
  fireEvent.click(within(detail).getByRole('button', { name: 'Prepare a new revision' }))
  const form = within(await screen.findByTestId('company-rule-form')).getByRole('form'), select = within(form).getByLabelText('Model of the answer service') as HTMLSelectElement
  expect(select.value).toBe('claude-haiku-5-5'); expect(select).toHaveAttribute('aria-invalid', 'true'); expect(within(form).getByRole('button', { name: 'Save' })).toBeDisabled()
  fireEvent.change(select, { target: { value: '' } }); fireEvent.submit(form); await waitFor(() => expect(sent).toHaveLength(1)); expect((sent[0].body.content as Record<string, unknown>).model).toBeNull()
})
it('refuses a list without the catalogue of the answer service', async () => {
  await changeAppLanguage('en', false)
  vi.stubGlobal('fetch', vi.fn(async (input: string) => { const path = String(input).replace(/^.*\/api\/v1\//, ''); return new Response(JSON.stringify(path === 'auth/session' ? session : { items: [], people: [], roles: [], canDraft: true, canApprove: true }), { headers: { 'Content-Type': 'application/json' } }) }))
  render(<CompanyRulesPanel language="en" user={session as unknown as Session} offline={false}/>); expect(await screen.findByRole('alert')).toBeInTheDocument()
})
it('asks how the 24 hours of the rest rule are counted, with nothing chosen in advance', async () => {
  const { sent } = await serve(); const form = await newRule('Hours of rest')
  const last = (name: RegExp) => within(form).getAllByLabelText(name).at(-1)!, add = () => fireEvent.click(within(form).getByRole('button', { name: 'Add limit', hidden: true }))
  add(); fireEvent.change(last(/^Area/), { target: { value: 'REST_COUNT_METHOD' } })
  const method = last(/^How the 24 hours are counted/); expect(method).toHaveValue(''); expect(method).toHaveAccessibleDescription(/does not know which method your flag accepts/)
  fireEvent.change(method, { target: { value: 'FROM_DUTY' } })
  add(); fireEvent.change(last(/^Area/), { target: { value: 'REST_COUNT_REFERENCE' } }); fireEvent.change(last(/^Flag guidance for this choice/), { target: { value: 'FICTIONAL guidance' } })
  // The shortest rest is the choice of the company: nothing is filled in, and the form says that the number is no quoted value.
  add(); fireEvent.change(last(/^Area/), { target: { value: 'REST_SHORTEST_PERIOD_HOURS' } }); expect(last(/^Shortest period that counts as rest/)).toHaveValue(''); expect(last(/^Shortest period that counts as rest/)).toHaveAccessibleDescription(/your company's choice, not a quoted legal value/); fireEvent.change(last(/^Shortest period that counts as rest/), { target: { value: '1.5' } })
  fireEvent.submit(form)
  await waitFor(() => expect(sent[0]?.body).toMatchObject({ kind: 'CREW_REST_RULE', content: { items: [{ area: 'REST_COUNT_METHOD', text: 'FROM_DUTY' }, { area: 'REST_COUNT_REFERENCE', text: 'FICTIONAL guidance' }, { area: 'REST_SHORTEST_PERIOD_HOURS', text: '1.5' }] } }))
})

// PO6-D (UAT 23.12.2026): the rule pages carry the class whose rules keep them from scrolling sideways.
it('marks the rule pages so that their columns shrink to the page', async () => {
  await serve()
  await screen.findAllByRole('button', { name: 'New rule' })
  expect(screen.getByTestId('company-rules')).toHaveClass('company-rules')
})
