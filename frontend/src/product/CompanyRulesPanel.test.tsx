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
    return json({ items: [], people: [], roles: [], canDraft: true, canApprove: false })
  }))
  render(<CompanyRulesPanel language="en" user={session as unknown as Session} offline={false}/>); return sent
}
it('enters required controls with their use, the targets and the age limit', async () => {
  const sent = await start(); await openKind('Required cyber controls and recovery targets'); const form = await screen.findByRole('form', { name: 'Enter a new version: Required cyber controls and recovery targets', hidden: true }), set = (name: RegExp, value: string) => fireEvent.change(within(form).getByLabelText(name), { target: { value } })
  fireEvent.click(within(form).getByRole('button', { name: 'Add entry', hidden: true })); set(/^Code/, 'FIC-C1'); set(/^Name/, 'FICTIONAL control'); set(/^Area/, 'ACCESS_REVIEW'); set(/Longest recovery/, '240'); set(/Largest loss/, '60'); set(/Oldest allowed/, '6')
  fireEvent.click(within(form).getByRole('checkbox', { name: 'High', hidden: true })); fireEvent.submit(form)
  await waitFor(() => expect(sent[0]?.body).toMatchObject({ kind: 'CYBER_REQUIRED_CONTROLS', content: { items: [{ key: 'FIC-C1', area: 'ACCESS_REVIEW', required: null }], acceptableAreas: ['HIGH'], periodMonths: 6, recoveryMinutes: 240, dataLossMinutes: 60 } }))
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
    return json({ items: [], people: [], roles: [], canDraft: true, canApprove: false })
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
    return path === 'auth/session' ? json(session) : json({ items, people: [], roles: [], canDraft: true, canApprove: true })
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
