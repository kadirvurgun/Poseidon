import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { ApiError, request, session } from './api'
import { ReadinessChangePanel } from './ReadinessChangePanel'
import { AttestedFacts, attestedIds } from './AttestedFacts'
import { decodeChanges } from './readiness-change-api'
import { EquipmentHierarchyTree } from './EquipmentHierarchyTree'
import { TechnicalPlanList } from './TechnicalReadViews'
import type { Plan } from './technical-api'
vi.mock('./api', async () => ({ ...(await vi.importActual('./api')), request: vi.fn(), session: vi.fn() }))
const mocked = vi.mocked(request), vessel = '33333333-3333-3333-3333-333333333333', id = '44444444-4444-4444-4444-444444444444', writer = '99999999-9999-9999-9999-999999999999'
const answer = (over: object = {}) => ({ vesselId: vessel, kind: 'EQUIPMENT', recordId: id, sequence: 3, waiting: true, canConfirm: false, blocked: 'separation_of_duties',
  changes: [{ sequence: 3, recordedAt: '2026-12-16T09:00:00Z', actorId: writer, facts: [{ code: 'CRITICALITY', before: 'CRITICAL', now: 'STANDARD' }] }], ...over })
const posts = () => mocked.mock.calls.filter(call => call[2]?.method === 'POST')
let page: object
beforeEach(() => { vi.clearAllMocks(); page = answer(); vi.mocked(session).mockResolvedValue({ authenticated: true, tenantId: vessel, actorId: id, csrfToken: 'synthetic-csrf' } as Awaited<ReturnType<typeof session>>)
  mocked.mockImplementation(async (path: string, _signal, init) => { if (init?.method === 'POST') { page = answer({ waiting: false, blocked: null, changes: [] }); return page } if (path.startsWith('readiness-changes/')) return page; throw new ApiError(404, 'not_found') }) })
afterEach(() => cleanup())

it('says what waits and why the writer cannot confirm it', async () => {
  render(<ReadinessChangePanel vessel={vessel} kind="EQUIPMENT" id={id} version={2} language="en"/>); const panel = within(await screen.findByTestId('readiness-change'))
  expect(panel.getByRole('status')).toHaveTextContent(/go on counting what was there before/); expect(panel.getByText('Critical')).toBeInTheDocument(); expect(panel.getByText('Standard')).toBeInTheDocument()
  expect(panel.getByText(/You wrote this change/)).toHaveTextContent('ashore'); expect(panel.queryByRole('button')).toBeNull(); cleanup()
  page = answer({ blocked: 'permission_denied' }); render(<ReadinessChangePanel vessel={vessel} kind="EQUIPMENT" id={id} language="en"/>); expect(await screen.findByText(/do not have the right/)).toBeInTheDocument(); cleanup()
  // NP-02 QA4: an account without a person link is told that HR links it, and gets no form.
  page = answer({ blocked: 'person_link_required_to_decide' }); render(<ReadinessChangePanel vessel={vessel} kind="EQUIPMENT" id={id} language="tr"/>)
  expect(await screen.findByText(/Hesapları kişilere İK bağlar/)).toBeInTheDocument(); expect(screen.queryByRole('button', { name: 'Kaydet' })).toBeNull()
  cleanup()
  // NP-01/02 QA5: a writer account without a person link: HR links it first, and there is no form until then.
  page = answer({ blocked: 'writer_person_link_required' }); render(<ReadinessChangePanel vessel={vessel} kind="EQUIPMENT" id={id} language="en"/>)
  expect(await screen.findByText('The account that wrote this is not linked to a person; HR links it first.')).toBeInTheDocument(); expect(screen.queryByRole('button')).toBeNull()
})

// NP-01 QA5 (dead end): the attested fact that waits is reachable where the evaluation says ATTESTATION_WAITS_FOR_SECOND_PERSON, and confirmed in its panel.
it('places the confirmation of a waiting attested fact on the evaluation and links to it', async () => {
  const fact = '55555555-5555-4555-8555-555555555555'
  expect(attestedIds({ qualifications: [{ attestationId: fact }, { attestationId: null }, { attestationId: fact }, { attestationId: 'bad' }] })).toEqual([fact]); expect(attestedIds({})).toEqual([])
  page = answer({ kind: 'REGULATORY_FACT', recordId: fact, canConfirm: true, blocked: null, changes: [{ sequence: 3, recordedAt: '2026-12-16T09:00:00Z', actorId: writer, facts: [{ code: 'RULE', before: null, now: fact }] }] })
  const view = render(<AttestedFacts vessel={vessel} snapshot={{ qualifications: [{ attestationId: fact }] }} waiting language="en"/>)
  const link = screen.getByRole('link', { name: 'Open the attested fact that waits for a second person' }); expect(link).toHaveAttribute('href', `#attested-facts-${vessel}`)
  expect(view.container.querySelector(`#attested-facts-${vessel}`)).not.toBeNull(); expect(await screen.findByTestId('readiness-change')).toBeInTheDocument()
  expect(mocked.mock.calls.some(call => String(call[0]).startsWith(`readiness-changes/${vessel}/REGULATORY_FACT/${fact}`))).toBe(true); cleanup()
  render(<AttestedFacts vessel={vessel} snapshot={{ qualifications: [{ attestationId: fact }] }} waiting={false} language="en"/>); expect(screen.queryByRole('link')).toBeNull()
})

it('confirms with a reason and shows nothing that waits afterwards', async () => {
  page = answer({ canConfirm: true, blocked: null }); const changed = vi.fn(); render(<ReadinessChangePanel vessel={vessel} kind="EQUIPMENT" id={id} language="tr" onChanged={changed}/>); const save = await screen.findByRole('button', { name: 'Kaydet' })
  // UXF-10: Save stays open; without a reason of 10 characters it names the field and sends nothing.
  expect(save).toBeEnabled(); expect(screen.getByRole('button', { name: 'Vazgeç' })).toBeDisabled(); const reason = screen.getByRole('textbox')
  fireEvent.click(save); expect(await screen.findByText(/En az 10 karakter yazın/)).toBeInTheDocument(); expect(posts()).toHaveLength(0); expect(reason).toHaveAttribute('aria-invalid', 'true')
  fireEvent.change(reason, { target: { value: 'FICTIONAL looked at it' } }); fireEvent.click(screen.getByRole('button', { name: 'Vazgeç' })); expect(reason).toHaveValue('')
  fireEvent.change(reason, { target: { value: 'FICTIONAL looked at it' } }); fireEvent.click(save); await waitFor(() => expect(changed).toHaveBeenCalled())
  expect(posts()[0][0]).toBe(`readiness-changes/${vessel}/EQUIPMENT/${id}/confirm`); expect(JSON.parse(posts()[0][2]!.body as string)).toEqual({ expectedSequence: 3, reason: 'FICTIONAL looked at it' })
  await waitFor(() => expect(screen.queryByTestId('readiness-change')).toBeNull()); expect(screen.getByRole('status')).toHaveTextContent('onaylandı')
})

it('shows nothing when nothing waits or the reader has no access, and never takes an unclear answer for that', async () => {
  page = answer({ waiting: false, blocked: null, changes: [] }); const view = render(<ReadinessChangePanel vessel={vessel} kind="EQUIPMENT" id={id} language="en"/>); await waitFor(() => expect(mocked).toHaveBeenCalled()); expect(view.container).toBeEmptyDOMElement(); cleanup()
  page = answer({ waiting: 'no' }); render(<ReadinessChangePanel vessel={vessel} kind="EQUIPMENT" id={id} language="en"/>); expect(await screen.findByRole('alert')).toHaveTextContent('It is not known')
  for (const bad of [{ kind: 'CRITICAL_SPARE' }, { recordId: writer }, { waiting: false, canConfirm: true }, { changes: [] }, { changes: [{ ...answer().changes[0], facts: [{ code: 1 }] }] }]) expect(() => decodeChanges(answer(bad), vessel, 'EQUIPMENT', id)).toThrow(expect.objectContaining({ code: 'invalid_readiness_change_contract' }))
})

it('marks a waiting plan and waiting equipment in the lists, never as confirmed', () => {
  const plan = (key: string, waiting: Plan['waiting']) => ({ id: key, assetId: id, jobId: null, waiting, due: { state: 'Due', reason: 'ChangeWaitsForSecondPerson', nextDueDate: null, nextDueMeter: null }, revision: 1 }) as unknown as Plan
  render(<><TechnicalPlanList plans={[plan(id, [{ kind: 'MAINTENANCE_PLAN', recordId: id }]), plan(writer, null)]} assets={[]} references={null} filter="" selectedId={null} en onSelect={() => {}}/>
    <EquipmentHierarchyTree scopeKey="a" language="en" selectedId={null} onSelect={() => {}} nodes={[{ id, parentId: null, label: 'A pump', criticality: 'STANDARD', status: 'Active', waiting: true }, { id: writer, parentId: null, label: 'B pump', criticality: 'STANDARD', status: 'Active' }]}/></>)
  const plans = [...document.querySelectorAll('.technical-plan-item')]; expect(plans[0]).toHaveTextContent('Waits for a second person'); expect(plans[1]).not.toHaveTextContent('Waits for a second person')
  const tree = screen.getAllByRole('treeitem'); expect(tree[0]).toHaveTextContent('Waits for a second person'); expect(tree[1]).not.toHaveTextContent('Waits for a second person')
})
