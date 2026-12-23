import { formatDay } from '../lib/datetime'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { SafetyRecords, SafetySupport } from './SafetyRecords'
import { needsReason, partOf, safetyRecordsApi } from './safety-records-api'
import { riskApi } from './risk-api'

// FIELDS-SAFETY. FICTIONAL content only.
const id = (n: number) => `${String(n).repeat(8)}-1111-4111-8111-111111111111`
const vessel = id(1), me = id(2), shore = id(3), list = id(4), drill = id(5), ask = id(6), decision = id(7), crew = `crew-assignment:${id(8)}@3`, at = '2026-12-04T10:00:00+00:00'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const row = (patch: object) => ({ id: list, vesselId: vessel, kind: 'MUSTER', scenario: 'FIRE', state: 'IN_REVIEW', revision: 3, version: 9, hash: 'A'.repeat(64), content: {}, versionNo: null, drilledOn: null, assigneeId: null, decisionId: null, createdBy: me, createdAt: at, savedAt: at, missing: [], steps: [], canSave: false, history: null, ...patch })
const musterPart = { scenario: 'FIRE', effectiveFrom: '2026-12-01', requirementReference: 'FICTIONAL SMS 4', points: [{ code: 'A1', label: 'FICTIONAL aft deck', capacity: 20 }], duties: [{ code: 'D1', duty: 'FICTIONAL hose', person: crew, substitutes: [], point: 'A1', critical: true, vacancyReason: null }],
  contacts: [{ function: 'DPA', channel: 'FICTIONAL channel 1' }], equipment: [], communication: 'FICTIONAL channel 16', evidence: [], notes: null }
const muster = row({ content: { muster: musterPart, drill: null, support: null, departure: null }, steps: ['APPROVE', 'RETURN'] })
const supportPart = { subject: 'FICTIONAL pump', requestedOutcome: 'FICTIONAL advice', neededBy: at, operationalImpact: 'FICTIONAL one pump left', position: 'FICTIONAL anchorage', safetyEvent: null, evidence: [], notes: null }
const support = row({ id: ask, kind: 'SUPPORT', scenario: null, state: 'REQUESTED', content: { support: supportPart }, steps: ['ASSIGN'] })
const scenario = { scenario: 'FIRE', status: 'UNKNOWN', musterId: null, musterVersion: null, lastDrill: null, lastResult: null, intervalDays: null, dueState: 'NO_INTERVAL', drillDue: null }
const page = (patch: object = {}) => ({ vesselId: vessel, area: 'emergency', items: [muster, support], offset: 0, hasMore: false, scenarios: [scenario], intervalRule: null, people: [{ id: me, roles: ['master'], canOwn: false }, { id: shore, roles: ['dpa-hseq'], canOwn: true }], canCreate: ['MUSTER', 'DRILL', 'SUPPORT'], asOf: at,
  decision: { id: decision, decision: 'HOLD', recordedAt: at, windowFrom: '2026-12-05', windowTo: '2026-12-06', canAcknowledge: true, acknowledgedBy: null, acknowledgedAt: null }, ...patch })
let shown: object, answer: () => Response, sent: { url: string; method: string; key: string; body: Record<string, unknown> }[]
beforeEach(async () => {
  await changeAppLanguage('en', false); shown = page(); sent = []; answer = () => json({ ...support, state: 'ASSIGNED', steps: [] })
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, csrfToken: 'synthetic-only', tenantId: vessel, actorId: me })
    if (url.includes('record-references/labels')) return json({ vesselId: vessel, kind: 'SafetyRecord', items: [{ field: 'crew_member', token: crew, state: 'CURRENT', label: 'FICTIONAL bosun' }] })
    if (url.includes('record-references/options')) return json({ vesselId: vessel, kind: 'SafetyRecord', field: new URL(url, 'http://local').searchParams.get('field'), state: 'AVAILABLE', companyList: null, hasMore: false, items: [{ token: crew, source: 'crew-assignment', id: id(8), revision: 3, label: 'FICTIONAL bosun', qualification: 'FICTIONAL' }] })
    if (init?.method) { sent.push({ url, method: init.method, key: (init.headers as Record<string, string>)['Idempotency-Key'], body: JSON.parse(String(init.body)) as Record<string, unknown> }); return answer() }
    const one = [muster, support].find(r => url.includes(`safety-records/${r.id}`))
    return one ? json({ ...one, history: [{ revision: 1, action: 'CREATE', state: 'DRAFT', actorId: me, reason: null, savedAt: at }] }) : json(shown)
  }))
})
afterEach(() => vi.unstubAllGlobals())

it('shows no due date without an interval of the company and never a ready ship', async () => {
  render(<SafetyRecords vessel={vessel} area="emergency"/>)
  const table = await screen.findByRole('table')
  expect(within(table).getByRole('row', { name: /Fire/ })).toHaveTextContent('No interval set'); expect(screen.getByText(/The company has set no drill intervals/)).toBeInTheDocument()
  expect(screen.getByText(/does not say that the ship is ready/)).toBeInTheDocument()
  expect(screen.getByRole('link', { name: 'Open the company rules' })).toHaveAttribute('href', '/app/tenant-configuration/rules') // QA L1
})

it('shows a drill on an older list and a confirmed departure whose assessment is not approved', async () => {
  shown = page({ scenarios: [{ ...scenario, status: 'OLDER_LIST', musterId: list, musterVersion: 2, lastDrill: '2026-11-30', lastResult: 'MET' }] })
  const view = render(<SafetyRecords vessel={vessel} area="emergency"/>)
  expect(within(await screen.findByRole('table')).getByRole('row', { name: /Fire/ })).toHaveTextContent('Last drill not on the current list'); view.unmount()
  const departure = { windowFrom: '2026-12-05', windowTo: '2026-12-06', operationType: 'DEPARTURE', location: 'FICTIONAL berth', voyage: null, personInCharge: crew, requirementReference: 'FICTIONAL SMS 7',
    riskAssessment: `risk-assessment:${id(9)}@2`, permitReference: null, toolboxAt: null, toolboxLeader: null, toolboxPeople: [], toolboxTopics: null, weatherLog: null, weatherNote: null, evidence: [], notes: null }
  shown = page({ area: 'departure', scenarios: [], decision: null, canCreate: ['DEPARTURE_CONTEXT'], items: [row({ id: drill, kind: 'DEPARTURE_CONTEXT', scenario: null, state: 'CONFIRMED', content: { departure } })] })
  const read = vi.spyOn(riskApi, 'read').mockResolvedValue({ state: 'DRAFT' } as Awaited<ReturnType<typeof riskApi.read>>)
  render(<SafetyRecords vessel={vessel} area="departure" window={{ from: '2026-12-05', to: '2026-12-06' }}/>)
  expect(await screen.findByText('This risk assessment is not approved.')).toHaveAttribute('data-status', 'RISK_NOT_APPROVED'); expect(read).toHaveBeenCalledWith(vessel, id(9), expect.anything())
  // QA L7: the list is read for the window of the screen.
  expect(vi.mocked(fetch).mock.calls.some(([url]) => String(url).includes('area=departure') && String(url).includes('&from=2026-12-05&to=2026-12-06'))).toBe(true); read.mockRestore()
})

it('opens a list with names instead of ids and decides only with a reason', async () => {
  render(<SafetyRecords vessel={vessel} area="emergency"/>)
  await userEvent.click(await screen.findByRole('button', { name: new RegExp('Fire · ' + formatDay('2026-12-01')) }))
  const detail = await screen.findByTestId('safety-record'); await waitFor(() => expect(detail).toHaveTextContent('FICTIONAL bosun')); expect(detail).not.toHaveTextContent(id(8))
  const approve = within(detail).getByRole('button', { name: 'Approve' }); expect(approve).toBeDisabled()
  await userEvent.type(within(detail).getByLabelText(/Reason/), 'FICTIONAL checked on board'); answer = () => json({ code: 'separation_of_duties' }, 403); await userEvent.click(approve)
  await waitFor(() => expect(sent).toHaveLength(1)); expect(sent[0].body).toEqual({ action: 'APPROVE', expectedVersion: 9, contentHash: 'A'.repeat(64), reason: 'FICTIONAL checked on board', assignee: null })
  expect(await screen.findByText(/Another person has to decide/)).toBeInTheDocument()
})

it('gives a request to a person and repeats the same command after a lost answer', async () => {
  render(<SafetyRecords vessel={vessel} area="emergency"/>)
  await userEvent.click(await screen.findByRole('button', { name: /FICTIONAL pump/ }))
  const detail = await screen.findByTestId('safety-record'), person = within(detail).getByLabelText('Responsible person')
  expect(within(person).getAllByRole('option')).toHaveLength(2) // only the accounts that can take it
  await userEvent.selectOptions(person, shore); answer = () => { throw new TypeError('FICTIONAL connection lost') }; await userEvent.click(within(detail).getByRole('button', { name: 'Assign' }))
  expect(await screen.findByText(/outcome is unknown/)).toBeInTheDocument(); answer = () => json({ ...support, state: 'ASSIGNED', steps: [] })
  await userEvent.click(screen.getByRole('button', { name: 'Try again' })); await waitFor(() => expect(sent).toHaveLength(2))
  expect(sent[1]).toEqual(sent[0]); expect(sent[0].body.assignee).toBe(shore)
})

it('keeps an incomplete draft, refuses an empty row and names the refused link', async () => {
  render(<SafetyRecords vessel={vessel} area="emergency"/>)
  await userEvent.click(await screen.findByRole('button', { name: 'Add: Drill' }))
  const form = await screen.findByRole('form', { name: 'Drill' })
  await userEvent.click(within(form).getByRole('button', { name: 'Add: Participants' })); expect(form.querySelector('.field-error')).toBeNull(); expect(screen.getByRole('button', { name: 'Acknowledge' })).toHaveAttribute('aria-disabled', 'true'); expect(screen.getByText('Save the draft first')).toBeVisible()
  await userEvent.click(within(form).getByRole('button', { name: 'Save' })); expect(sent).toHaveLength(0); expect(form.querySelector('.field-error')).not.toBeNull()
  await userEvent.selectOptions(within(form).getByLabelText('Emergency'), 'FIRE')
  const member = within(form).getByRole('group', { name: 'Participants 1' }); await waitFor(() => expect(within(member).getByRole('option', { name: 'FICTIONAL bosun' })).toBeInTheDocument())
  expect(within(member).getByLabelText('Performance')).toBeDisabled(); await userEvent.selectOptions(member.querySelector('.record-reference select')!, crew)
  answer = () => json({ code: 'unresolved_reference', missing: ['crew_member'] }, 422); await userEvent.click(within(form).getByRole('button', { name: 'Save' }))
  await waitFor(() => expect(sent).toHaveLength(1)); const part = (sent[0].body.content as { drill: Record<string, unknown> }).drill
  expect(sent[0].body.kind).toBe('DRILL'); expect(part).toMatchObject({ scenario: 'FIRE', plannedFrom: null, leader: null, findingsComplete: null, people: [{ person: crew, attendance: 'UNKNOWN', performance: 'NOT_OBSERVED' }] })
  expect(await screen.findByText(/The linked record is not available to you/)).toBeInTheDocument(); expect(document.querySelector('[data-field=crew_member]')).toHaveTextContent('Person')
  expect(form).toBeInTheDocument() // nothing that was typed is lost
})

it('acknowledges exactly the shown decision', async () => {
  render(<SafetyRecords vessel={vessel} area="emergency"/>)
  answer = () => json(row({ id: drill, kind: 'DPA_ACK', scenario: null, state: 'ACKNOWLEDGED', decisionId: decision })); await userEvent.click(await screen.findByRole('button', { name: 'Acknowledge' }))
  await waitFor(() => expect(sent).toHaveLength(1)); expect(sent[0].body).toMatchObject({ kind: 'DPA_ACK', content: {}, decisionId: decision })
})

it('shows the open requests on a command screen and says when they may not be read', async () => {
  const view = render(<SafetySupport vessel={vessel} go={() => undefined}/>)
  expect(await screen.findByTestId('shore-support')).toHaveTextContent('Shore support'); await waitFor(() => expect(screen.getByTestId('shore-support')).toHaveTextContent('FICTIONAL one pump left')); expect(screen.queryByRole('button', { name: 'Acknowledge' })).toBeNull(); view.unmount()
  vi.stubGlobal('fetch', vi.fn(async () => json({ code: 'permission_denied' }, 403))); render(<SafetySupport vessel={vessel} go={() => undefined}/>)
  expect(await screen.findByText('You may not read these records.')).toBeInTheDocument()
})

it('refuses answers that claim more than the records can say', async () => {
  const read = (patch: object) => { shown = page(patch); return safetyRecordsApi.list(vessel, 'emergency', 0, new AbortController().signal) }
  await expect(read({})).resolves.toMatchObject({ vesselId: vessel })
  await expect(read({ items: [row({ state: 'APPROVED', content: { muster: musterPart } })] })).rejects.toMatchObject({ status: 502 }) // approved without a version
  await expect(read({ scenarios: [{ ...scenario, drillDue: '2026-12-31' }] })).rejects.toMatchObject({ status: 502 }) // a date without an interval
  await expect(read({ scenarios: [{ ...scenario, status: 'EFFECTIVE' }] })).rejects.toMatchObject({ status: 502 })
  expect(partOf('DRILL', { muster: musterPart })).toBeNull(); expect(needsReason('MUSTER', 'SUBMIT')).toBe(false); expect(needsReason('SUPPORT', 'ACCEPT')).toBe(true)
  expect(needsReason('DRILL', 'WITHDRAW')).toBe(true); expect(needsReason('DEPARTURE_CONTEXT', 'WITHDRAW')).toBe(true) // QA M4
  await expect(read({ scenarios: [{ ...scenario, status: 'READY' }] })).rejects.toMatchObject({ status: 502 })
})
