import { afterEach, expect, it, vi } from 'vitest'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { changeAppLanguage } from '../i18n'
import type { Session } from './api'
import { CompanyRulesPanel } from './CompanyRulesPanel'

afterEach(() => { vi.unstubAllGlobals() })
// UAT5: the rules are a definition grid; a kind opens in the side panel next to the list.
const openKind = async (name: string) => fireEvent.click(await screen.findByRole('button', { name }))
const start = async () => {
  await changeAppLanguage('en', false); const sent: { path: string; body: Record<string, unknown> }[] = [], person = '22222222-2222-4222-8222-222222222222', session = { authenticated: true, canRead: true, actorId: person, tenantId: person, csrfToken: 'synthetic-only' }
  vi.stubGlobal('fetch', vi.fn(async (input: string, init?: RequestInit) => {
    const path = String(input).replace(/^.*\/api\/v1\//, ''), json = (v: unknown) => new Response(JSON.stringify(v), { headers: { 'Content-Type': 'application/json' } })
    if (path === 'auth/session') return json(session)
    if (init?.method === 'POST') { sent.push({ path, body: JSON.parse(String(init.body)) }); return json({ id: person, revision: 1, version: 1, replayed: false }) }
    return json({ items: [], people: [], roles: [], canDraft: true, canApprove: false , copilot: { provider: 'TEST_EXTRACT', models: [], defaultModel: null } })
  }))
  render(<CompanyRulesPanel language="en" user={session as unknown as Session} offline={false}/>); return sent
}
it('enters required controls with their use, the targets and the age limit', async () => {
  const sent = await start(); await openKind('Required cyber controls and recovery targets'); const form = await screen.findByRole('form', { name: 'Enter a new version: Required cyber controls and recovery targets', hidden: true }), set = (name: RegExp, value: string) => fireEvent.change(within(form).getByLabelText(name), { target: { value } })
  fireEvent.click(within(form).getByRole('button', { name: 'Add entry', hidden: true })); set(/^Code/, 'FIC-C1'); set(/^Name/, 'FICTIONAL control'); set(/^Area/, 'ACCESS_REVIEW'); set(/Longest recovery/, '240'); set(/Largest loss/, '60'); set(/Oldest allowed/, '6')
  fireEvent.click(within(form).getByRole('checkbox', { name: 'High', hidden: true })); fireEvent.submit(form)
  await waitFor(() => expect(sent[0]?.body).toMatchObject({ kind: 'CYBER_REQUIRED_CONTROLS', content: { items: [{ key: 'FIC-C1', area: 'ACCESS_REVIEW', required: null }], acceptableAreas: ['HIGH'], periodMonths: 6, recoveryMinutes: 240, dataLossMinutes: 60 } }))
})
// QA RAD-005 m1/m2: one age limit in days and the dotted version case; nothing is preset.
it('enters the cyber inventory rule with at most one age limit and the dotted version case', async () => {
  const sent = await start(); await openKind('Cyber inventory rule'); const form = await screen.findByRole('form', { name: 'Enter a new version: Cyber inventory rule', hidden: true }), set = (name: RegExp, value: string) => fireEvent.change(within(form).getByLabelText(name), { target: { value } })
  expect(within(form).getByRole('checkbox', { name: 'Four-part dotted software versions (e.g. 2.1.0.4)', hidden: true })).not.toBeChecked()
  fireEvent.click(within(form).getByRole('button', { name: 'Add interval', hidden: true })); expect(within(form).queryByRole('button', { name: 'Add interval', hidden: true })).toBeNull()
  set(/^Basis for the interval/, 'FICTIONAL yearly check'); set(/^Area/, 'VERIFICATION_MAX_AGE'); set(/^Largest age in days/, '365')
  fireEvent.click(within(form).getByRole('checkbox', { name: 'Four-part dotted software versions (e.g. 2.1.0.4)', hidden: true })); fireEvent.submit(form)
  await waitFor(() => expect(sent[0]?.body).toMatchObject({ kind: 'CYBER_INVENTORY_RULE', content: { items: [{ area: 'VERIFICATION_MAX_AGE', intervalDays: 365, required: null }], acceptableAreas: ['DOTTED_SOFTWARE_VERSION'] } }))
})
it('enters required evidence with the title of its control and no area', async () => {
  const sent = await start(); await openKind('Required evidence list'); const form = await screen.findByRole('form', { name: 'Enter a new version: Required evidence list', hidden: true }), set = (name: RegExp, value: string) => fireEvent.change(within(form).getByLabelText(name), { target: { value } })
  fireEvent.click(within(form).getByRole('button', { name: 'Add entry', hidden: true })); set(/^Code/, 'FIC-E1'); set(/Title of the control/, 'FICTIONAL control '); set(/Title of the evidence/, 'FICTIONAL evidence'); expect(within(form).queryByLabelText(/^Area/)).toBeNull(); fireEvent.submit(form)
  await waitFor(() => expect(sent[0]?.body).toMatchObject({ kind: 'REQUIRED_EVIDENCE', content: { items: [{ key: 'FIC-E1', control: 'FICTIONAL control', text: 'FICTIONAL evidence', area: null }] } }))
})
it('enters a port list with codes and names only and refuses a repeated or malformed code', async () => {
  await changeAppLanguage('en', false); const sent: { path: string; body: Record<string, unknown> }[] = [], person = '22222222-2222-4222-8222-222222222222'
  const session = { authenticated: true, canRead: true, actorId: person, tenantId: person, csrfToken: 'synthetic-only' }
  vi.stubGlobal('fetch', vi.fn(async (input: string, init?: RequestInit) => {
    const path = String(input).replace(/^.*\/api\/v1\//, ''), json = (v: unknown) => new Response(JSON.stringify(v), { headers: { 'Content-Type': 'application/json' } })
    if (path === 'auth/session') return json(session)
    if (init?.method === 'POST') { sent.push({ path, body: JSON.parse(String(init.body)) }); return json({ id: person, revision: 1, version: 1, replayed: false }) }
    return json({ items: [], people: [], roles: [], canDraft: true, canApprove: false , copilot: { provider: 'TEST_EXTRACT', models: [], defaultModel: null } })
  }))
  render(<CompanyRulesPanel language="en" user={session as unknown as Session} offline={false}/>)
  await openKind('Port list'); expect(screen.getByTestId('company-rule-detail')).toBeInTheDocument()
  const form = await screen.findByRole('form', { name: 'Enter a new version: Port list', hidden: true }), field = (name: RegExp) => within(form).getAllByLabelText(name), save = within(form).getByRole('button', { name: 'Save draft', hidden: true }), add = within(form).getByRole('button', { name: 'Add entry', hidden: true })
  expect(within(form).queryByLabelText(/Required/)).toBeNull()
  fireEvent.click(add); fireEvent.click(add); fireEvent.change(field(/^Code/)[0], { target: { value: 'fic-north' } }); fireEvent.change(field(/^Name/)[0], { target: { value: 'FICTIONAL port North' } })
  fireEvent.change(field(/^Code/)[1], { target: { value: 'FIC-NORTH' } }); expect(save).toBeDisabled()
  fireEvent.change(field(/^Code/)[1], { target: { value: 'bad code' } }); expect(save).toBeDisabled()
  fireEvent.change(field(/^Code/)[1], { target: { value: 'FIC-SOUTH' } }); expect(save).toBeEnabled(); fireEvent.submit(form)
  await waitFor(() => expect(sent).toHaveLength(1))
  expect(sent[0]).toMatchObject({ path: 'company-rules', body: { kind: 'PORT_LIST', content: { items: [{ key: 'FIC-NORTH', text: 'FICTIONAL port North', area: null, required: null }, { key: 'FIC-SOUTH', text: null }] } } })
})

// U-19: the FICTIONAL examples of the synthetic fixture have no writer. The list loads and names the example as such;
// a writer-less rule that is not synthetic is a contract failure and says that retrying does not help.
const content = { title: 'FICTIONAL port list', basis: 'FICTIONAL example for testing.', items: [{ key: 'FIC-NORTH', text: 'FICTIONAL North Harbour', area: null, required: null, allowNotApplicable: null }],
  acceptableAreas: [], validityMinutes: null, requireDeparture: null, minimumPresent: null, requiredInputs: [], mandates: [], chairMayApproveMinutes: null, participantMayDecide: null, verifierMayEvaluate: null, periodMonths: null }
const example = (patch: object = {}) => ({ id: '55555555-5555-4555-8555-555555555555', kind: 'PORT_LIST', revision: 1, version: 7, state: 'DRAFT', content, hash: 'a'.repeat(64), missing: [], actorId: null,
  savedAt: '2026-12-05T10:00:00Z', provenance: 'SyntheticUnverified', approvedBy: null, approvedAt: null, approvalReason: null, endedAt: null, endReason: null, canEdit: true, canApprove: false, canWithdraw: false, ...patch })
const list = async (items: unknown[]) => {
  await changeAppLanguage('en', false); const person = '22222222-2222-4222-8222-222222222222', session = { authenticated: true, canRead: true, actorId: person, tenantId: person, csrfToken: 'synthetic-only' }
  vi.stubGlobal('fetch', vi.fn(async (input: string) => {
    const path = String(input).replace(/^.*\/api\/v1\//, ''), json = (v: unknown) => new Response(JSON.stringify(v), { headers: { 'Content-Type': 'application/json' } })
    return path === 'auth/session' ? json(session) : json({ items, people: [], roles: [], canDraft: true, canApprove: true , copilot: { provider: 'TEST_EXTRACT', models: [], defaultModel: null } })
  }))
  return render(<CompanyRulesPanel language="en" user={session as unknown as Session} offline={false}/>)
}
it('loads the fictional example rules that have no writer and names them as examples', async () => {
  const shown = await list([example()])
  expect(await screen.findByText('FICTIONAL port list', { exact: false })).toBeInTheDocument()
  // The grid names the waiting draft; the side panel shows who wrote it.
  fireEvent.click(screen.getByRole('button', { name: /Draft waiting/ })); expect(screen.getAllByRole('row')).toHaveLength(2)
  await openKind('Port list')
  expect(shown.container.querySelector('[data-writer="example"]')).toHaveTextContent('System (fictional example)')
  expect(screen.queryByRole('alert')).toBeNull()
})
it('treats a writer-less rule that is not synthetic as a contract failure that retrying does not fix', async () => {
  await list([example({ provenance: 'UserDeclaredUnverified' })])
  const alert = await screen.findByRole('alert'); expect(alert.querySelector('[data-error-kind="contract"]')).toHaveTextContent(/Trying again gives the same result/)
})
it('loads the idea criteria with the anonymous-submission choice together with the other examples (UAT d14 contract failure)', async () => {
  await list([example(), example({ id: '66666666-6666-4666-8666-666666666666', kind: 'IDEA_EVALUATION_METHOD', content: { ...content, title: 'FICTIONAL idea evaluation criteria', acceptableAreas: ['ANONYMOUS_SUBMISSION'] } })])
  expect(await screen.findByText('FICTIONAL port list', { exact: false })).toBeInTheDocument()
  expect(screen.queryByRole('alert')).toBeNull()
})

// UAT5-COPILOT-MODEL: the assistant rule offers exactly the models of the configured service and "server default"; a chosen model is sent with the draft.
const copilotList = async (catalogue: object, items: unknown[] = []) => {
  await changeAppLanguage('en', false); const sent: { path: string; body: Record<string, unknown> }[] = [], person = '22222222-2222-4222-8222-222222222222', session = { authenticated: true, canRead: true, actorId: person, tenantId: person, csrfToken: 'synthetic-only' }
  vi.stubGlobal('fetch', vi.fn(async (input: string, init?: RequestInit) => {
    const path = String(input).replace(/^.*\/api\/v1\//, ''), json = (v: unknown) => new Response(JSON.stringify(v), { headers: { 'Content-Type': 'application/json' } })
    if (path === 'auth/session') return json(session)
    if (init?.method === 'POST') { sent.push({ path, body: JSON.parse(String(init.body)) }); return json({ id: person, revision: 1, version: 1, replayed: false }) }
    return json({ items, people: [], roles: [], canDraft: true, canApprove: true, copilot: catalogue })
  }))
  render(<CompanyRulesPanel language="en" user={session as unknown as Session} offline={false}/>); return sent
}
const anthropic = { provider: 'ANTHROPIC', models: ['claude-haiku-5-5', 'claude-sonnet-5-5', 'claude-opus-5-5'], defaultModel: 'claude-opus-5-5' }
it('offers the models of the configured answer service and sends the chosen one', async () => {
  const sent = await copilotList(anthropic); await openKind('Rule for using the assistant')
  const form = await screen.findByRole('form', { name: 'Enter a new version: Rule for using the assistant', hidden: true }), select = within(form).getByLabelText('Model of the answer service') as HTMLSelectElement
  expect([...select.options].map(o => o.textContent)).toEqual(['Server default (claude-opus-5-5)', 'claude-haiku-5-5', 'claude-sonnet-5-5', 'claude-opus-5-5']); expect(select.value).toBe('')
  fireEvent.change(select, { target: { value: 'claude-sonnet-5-5' } }); fireEvent.submit(form)
  await waitFor(() => expect(sent[0]?.body).toMatchObject({ kind: 'COPILOT_USE_RULE', content: { model: 'claude-sonnet-5-5' } }))
})
it('keeps the server default as null and names a missing catalogue', async () => {
  const sent = await copilotList({ provider: 'TEST_EXTRACT', models: [], defaultModel: null }); await openKind('Rule for using the assistant')
  const form = await screen.findByRole('form', { name: 'Enter a new version: Rule for using the assistant', hidden: true }), select = within(form).getByLabelText('Model of the answer service') as HTMLSelectElement
  expect([...select.options].map(o => o.textContent)).toEqual(['Server default']); expect(within(form).getByText(/has no models to choose from/)).toBeInTheDocument(); fireEvent.submit(form)
  await waitFor(() => expect(sent).toHaveLength(1)); expect((sent[0].body.content as Record<string, unknown>).model ?? null).toBeNull()
})
it('marks a model of an approved rule that the server no longer offers and does not save it again', async () => {
  const approved = example({ kind: 'COPILOT_USE_RULE', state: 'APPROVED', provenance: 'UserDeclaredUnverified', actorId: '77777777-7777-4777-8777-777777777777', approvedBy: '88888888-8888-4888-8888-888888888888', approvedAt: '2026-12-05T11:00:00Z',
    approvalReason: 'FICTIONAL reason', canEdit: false, content: { ...content, items: [], title: 'FICTIONAL assistant rule', acceptableAreas: ['LEARNING'], requiredInputs: ['ANTHROPIC'], model: 'claude-haiku-5-5' } })
  const sent = await copilotList({ ...anthropic, models: ['claude-opus-5-5'] }, [approved]); await openKind('Rule for using the assistant')
  const detail = await screen.findByTestId('company-rule-detail'); expect(within(detail).getAllByText('no longer offered by the server')[0].closest('[data-state]')).toHaveAttribute('data-state', 'model-unavailable')
  const form = within(detail).getByRole('form', { name: 'Enter a new version: Rule for using the assistant', hidden: true }), select = within(form).getByLabelText('Model of the answer service') as HTMLSelectElement
  expect(select.value).toBe('claude-haiku-5-5'); expect(select).toHaveAttribute('aria-invalid', 'true'); expect(within(form).getByRole('button', { name: 'Save draft', hidden: true })).toBeDisabled()
  fireEvent.change(select, { target: { value: '' } }); fireEvent.submit(form); await waitFor(() => expect(sent).toHaveLength(1)); expect((sent[0].body.content as Record<string, unknown>).model).toBeNull()
})
it('refuses a list without the catalogue of the answer service', async () => {
  await changeAppLanguage('en', false); const person = '22222222-2222-4222-8222-222222222222', session = { authenticated: true, canRead: true, actorId: person, tenantId: person, csrfToken: 'synthetic-only' }
  vi.stubGlobal('fetch', vi.fn(async (input: string) => { const path = String(input).replace(/^.*\/api\/v1\//, ''); return new Response(JSON.stringify(path === 'auth/session' ? session : { items: [], people: [], roles: [], canDraft: true, canApprove: true }), { headers: { 'Content-Type': 'application/json' } }) }))
  render(<CompanyRulesPanel language="en" user={session as unknown as Session} offline={false}/>); expect(await screen.findByRole('alert')).toBeInTheDocument()
})
it('asks how the 24 hours of the rest rule are counted, with nothing chosen in advance', async () => {
  const sent = await start(); await openKind('Hours of rest'); const form = await screen.findByRole('form', { name: 'Enter a new version: Hours of rest', hidden: true })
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
