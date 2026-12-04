import { fireEvent, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { ManagementReviewWorkspace, readReviewRoute } from './ManagementReviewWorkspace'
import { decodeReview, decodeReviewOptions, decodeReviewPage, emptyDecision, emptyPlan, nextKey } from './management-review-api'
import { techActor, techTenant, techVessel } from './technical-records-test-fixtures'

// 13.05 management-review and management-governance; 63.04 §4-14. Synthetic FICTIONAL data only.
const id = (n: number) => `66666666-6666-4666-8666-${String(n).padStart(12, '0')}`
const review = id(1), session = id(2), chair = id(3), at = '2026-11-20T08:00:00Z', company = { id: id(4), code: 'FICTIONAL-C1', name: 'Synthetic Company' }
const people = [{ id: chair, roles: ['master'] }, { id: id(5), roles: ['dpa-hseq'] }], policy = 'governance_policy'
const saved = (missing: string[] = []) => ({ revision: 1, missing: [...missing, policy], savedAt: at, actorId: chair })
const input = { kind: 'RISK', id: id(6), vesselId: techVessel, label: 'FICTIONAL-RA-1', title: 'FICTIONAL mooring risk', state: 'APPROVED', revision: 3, href: `/app/risk-assessment/${techVessel}?id=${id(6)}` }
const plan = (over = {}) => ({ ...saved(['meeting_window']), inputsComplete: true, content: { ...emptyPlan(), chairId: chair, agenda: [{ key: 'A-1', title: 'FICTIONAL resources', ownerId: chair, expectedOutput: null, inputs: [{ kind: 'RISK', id: id(6) }] }] }, ...over })
const fact = (n: number, kind: string, over = {}) => ({ id: id(100 + n), sessionId: session, kind, disposition: null, agendaKey: null, occurredAt: at, personId: null, personName: null, text: 'FICTIONAL explanation', supersedesId: null, correctionReason: null, current: true, recordedAt: at, actorId: chair, ...over })
const record = (over = {}) => ({ id: review, company, reviewNo: 'FICTIONAL-MR-1', kind: 'PERIODIC', title: 'FICTIONAL yearly review', periodFrom: '2026-01-01', periodTo: '2026-12-31', state: 'DRAFT', revision: 2, version: 7, plan: plan(), minutes: null, decisions: [],
  facts: [], attendanceState: 'AVAILABLE', openSessionId: null, inputs: [input], people, history: [{ revision: 1, state: 'DRAFT', reasonCode: 'CREATE', reason: null, savedAt: at, actorId: chair }], approvalState: 'POLICY_UNAVAILABLE',
  currentUse: 'UNASSESSED', canSavePlan: true, canSaveMinutes: false, canSaveDecision: true, canRecordFact: false, canStartSession: true, canRecordAttendance: false, canCancel: true, provenance: 'UserDeclaredUnverified', savedAt: at, sourceVersion: '63.04-1.0:s4-s10', ...over })
const held = (over = {}) => record({ state: 'IN_PROGRESS', openSessionId: session, facts: [fact(1, 'SESSION_START')], canRecordFact: true, canStartSession: false, canRecordAttendance: true, canCancel: false, ...over })
const commitment = { key: 'C-1', category: 'RESOURCE_REVIEW', deliverable: 'FICTIONAL crew plan', ownerId: chair, dueDate: '2027-03-31', criterion: 'FICTIONAL criterion', evaluatorId: id(5), effectiveFrom: '2027-04-01', effectiveTo: '2027-06-30' }
const decision = { key: 'D-1', ...saved(), content: { kind: 'GOVERNANCE_DIRECTIVE', agendaKey: 'A-1', statement: 'FICTIONAL decision', commitments: [commitment] } }
const page = (over = {}) => ({ items: [{ id: review, reviewNo: 'FICTIONAL-MR-1', kind: 'PERIODIC', title: 'FICTIONAL yearly review', company, periodFrom: '2026-01-01', periodTo: '2026-12-31', state: 'DRAFT', meetings: 1, decisions: 2, commitments: 3, earliestDue: '2027-03-31', savedAt: at }],
  offset: 0, limit: 25, hasMore: false, canWrite: true, ...over })
const options = { companies: [company], people, inputs: [input], inputsTruncated: false }

const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status })
function open(value: unknown, { path = 'management-review', write = () => json(value), canWrite = true }: { path?: string; write?: () => Response; canWrite?: boolean } = {}) {
  window.history.replaceState(null, '', `/app/${path}?id=${review}`)
  const fetch = vi.fn(async (url: string, init?: RequestInit) => {
    const route = new URL(url, 'https://synthetic.invalid').pathname.replace('/api/v1/', '')
    if (route === 'auth/session') return json({ authenticated: true, canRead: true, actorId: techActor, tenantId: techTenant, csrfToken: 'synthetic-csrf' })
    if (init?.method === 'POST' || init?.method === 'PUT') return write()
    return route === 'governance/reviews' ? json(page({ canWrite })) : route === 'governance/review-options' && canWrite ? json(options) : route === `governance/reviews/${review}` ? json(value) : json({ code: 'permission_denied' }, 403)
  })
  vi.stubGlobal('fetch', fetch)
  render(<ManagementReviewWorkspace/>)
  return () => fetch.mock.calls.filter(([, init]) => init?.method === 'POST' || init?.method === 'PUT').map(([url, init]) => ({ url: String(url), init: init!, body: JSON.parse(String(init!.body)) as Record<string, unknown> }))
}
beforeEach(async () => { vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true); await changeAppLanguage('en', false) })
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })

describe('routes and contracts', () => {
  it('accepts both screens with one review and refuses everything else', () => {
    expect(readReviewRoute({ pathname: '/app/management-governance', search: `?id=${review}` })).toEqual({ screen: 'management-governance', id: review, invalid: false })
    expect(readReviewRoute({ pathname: '/app/management-review/', search: '' })).toEqual({ screen: 'management-review', id: null, invalid: false })
    for (const [pathname, search] of [['/app/management-review', '?id=x'], ['/app/management-review', '?vessel=' + techVessel], [`/app/management-review/${review}`, ''], ['/app/management-review', `?id=${review}&id=${review}`]])
      expect(readReviewRoute({ pathname, search }).invalid).toBe(true)
  })
  it('refuses an approved, closed or effective review and a text that claims to need nothing', () => {
    expect(decodeReview(record({ decisions: [decision] }), review).decisions).toHaveLength(1)
    for (const over of [{ approvalState: 'APPROVED' }, { currentUse: 'EFFECTIVE' }, { state: 'APPROVED' }, { plan: plan({ missing: [] }) }, { decisions: [{ ...decision, missing: ['statement'] }] }]) expect(() => decodeReview(record(over))).toThrow()
    expect(() => decodeReview(record(), techTenant)).toThrow()
  })
  it('refuses safety records as input and people who may not be shown', () => {
    expect(() => decodeReview(record({ inputs: [{ ...input, kind: 'SAFETY_EVENT' }] }))).toThrow(); expect(() => decodeReviewOptions({ ...options, inputs: [{ ...input, kind: 'SAFETY_ACTION' }] })).toThrow()
    expect(() => decodeReview(record({ inputs: [{ ...input, href: 'https://elsewhere.invalid' }] }))).toThrow()
    const present = fact(2, 'ATTENDANCE', { disposition: 'PRESENT_REPORTED', personName: 'FICTIONAL guest' })
    expect(decodeReview(held({ facts: [present] })).facts).toHaveLength(1); expect(() => decodeReview(held({ facts: [present], attendanceState: 'ACCESS_REQUIRED', canRecordAttendance: false }))).toThrow()
    expect(decodeReviewPage(page()).items).toHaveLength(1)
  })
  it('presets no answer and finds a free short code', () => {
    expect(emptyPlan()).toEqual({ meetingFrom: null, meetingTo: null, chairId: null, participantIds: [], agenda: [] }); expect(emptyDecision()).toEqual({ kind: null, agendaKey: null, statement: null, commitments: [] })
    expect(nextKey('A', ['A-1', 'A-3'])).toBe('A-2')
  })
})

describe('workspace', () => {
  it('says why approval is closed on both screens and offers no approval', async () => {
    open(record({ decisions: [decision] }), { path: 'management-governance' })
    expect(await screen.findByText(/Approval, closing and follow-up are closed because no approved governance policy is available/)).toBeInTheDocument()
    expect(await screen.findByText('Proposal, not in force')).toBeInTheDocument(); expect(document.querySelector(`[data-missing="${policy}"]`)).toHaveTextContent('No approved governance policy is available')
    expect(screen.getByText('2027-03-31')).toBeInTheDocument(); expect(screen.getByText('FICTIONAL crew plan')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /approve|close|submit/i })).toBeNull()
  })
  it('shows plan, agenda and the linked record, and leads to the second view of the same review', async () => {
    open(record()); const user = userEvent.setup()
    expect(await screen.findByRole('button', { name: 'FICTIONAL-RA-1 · FICTIONAL mooring risk' })).toBeInTheDocument(); expect(screen.getByText(/Safety reports, investigations and their actions cannot be linked here/)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Management decisions and follow-up' })); expect(window.location.pathname + window.location.search).toBe(`/app/management-governance?id=${review}`)
    expect(await screen.findByRole('heading', { name: 'Decisions' })).toBeInTheDocument()
  })
  it('names hidden links and hidden attendance without a number', async () => {
    open(held({ plan: plan({ inputsComplete: false, content: { ...plan().content, agenda: [] } }), inputs: [], attendanceState: 'ACCESS_REQUIRED', canRecordAttendance: false }))
    expect(await screen.findByText(/Some linked records are outside your access/)).toBeInTheDocument(); expect(screen.getByText('You do not have permission to see who was present.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Add attendance' })).toBeNull()
  })
  it('saves the plan with the exact version and only the plan', async () => {
    const writes = open(record()), user = userEvent.setup()
    await user.click(await screen.findByRole('button', { name: 'Edit draft: Plan and agenda' })); await user.selectOptions(screen.getByLabelText('Chair'), id(5))
    await user.click(screen.getByRole('button', { name: 'Add agenda item' })); await user.click(screen.getByRole('button', { name: 'Save draft' }))
    const [sent] = writes(); expect(sent.url).toContain(`governance/reviews/${review}/draft`); expect(sent.init.method).toBe('PUT')
    expect(sent.body).toMatchObject({ expectedVersion: 7, minutes: null, decision: null, decisionKey: null, plan: { chairId: id(5), agenda: [{ key: 'A-1', inputs: [{ kind: 'RISK', id: id(6) }] }, { key: 'A-2', title: null, ownerId: null }] } })
    const headers = sent.init.headers as Record<string, string>; expect(headers['X-CSRF-TOKEN']).toBe('synthetic-csrf'); expect(headers['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
  })
  it('records attendance only with a result, a person and a time or the reason why it is unknown', async () => {
    const writes = open(held()), user = userEvent.setup()
    await user.click(await screen.findByRole('button', { name: 'Add attendance' })); const save = screen.getByRole('button', { name: 'Save draft' }); expect(save).toBeDisabled()
    await user.selectOptions(screen.getByLabelText('Result'), 'PRESENT_REPORTED'); await user.type(screen.getByLabelText('Name of a guest'), 'FICTIONAL guest'); expect(screen.getByLabelText('Person')).toBeDisabled(); expect(save).toBeDisabled()
    await user.click(screen.getByLabelText('The exact time is not known')); expect(save).toBeDisabled(); await user.type(screen.getByLabelText(/^Explanation/), 'FICTIONAL reason'); await user.click(save)
    expect(writes()[0].body).toMatchObject({ expectedVersion: 7, sessionId: session, kind: 'ATTENDANCE', occurredAt: null, disposition: 'PRESENT_REPORTED', personId: null, personName: 'FICTIONAL guest', supersedesId: null, correctionReason: null })
  })
  it('corrects a fact with a reason and keeps the original visible', async () => {
    const wrong = fact(2, 'GENERAL', { current: false }), right = fact(3, 'GENERAL', { supersedesId: wrong.id, correctionReason: 'FICTIONAL correction', text: 'FICTIONAL right text' })
    const writes = open(held({ facts: [fact(1, 'SESSION_START'), wrong, right] })), user = userEvent.setup()
    expect(await screen.findByText('Corrected, original kept')).toBeInTheDocument(); expect(document.querySelector('[data-current="false"] button')).toBeNull()
    await user.click(within(document.querySelector<HTMLElement>('[data-fact="GENERAL"][data-current="true"]')!).getByRole('button', { name: 'Correct' })); const save = screen.getByRole('button', { name: 'Save draft' }); expect(save).toBeDisabled()
    await user.type(screen.getByLabelText('Reason (at least 10 characters)'), 'FICTIONAL second correction'); await user.click(save)
    expect(writes()[0].body).toMatchObject({ supersedesId: right.id, correctionReason: 'FICTIONAL second correction', occurredAt: at, kind: 'GENERAL' })
  })
  it('never offers the owner of a commitment as the evaluator of its effect', async () => {
    const writes = open(record(), { path: 'management-governance' }), user = userEvent.setup()
    await user.click(await screen.findByRole('button', { name: 'New decision' })); expect(screen.queryByRole('button', { name: 'Add commitment' })).toBeNull()
    await user.selectOptions(screen.getByLabelText('Type'), 'GOVERNANCE_DIRECTIVE'); await user.click(screen.getByRole('button', { name: 'Add commitment' }))
    await user.selectOptions(screen.getByLabelText('Owner'), chair); const evaluator = within(screen.getByLabelText('Evaluator of the effect')); expect(evaluator.queryByRole('option', { name: /Master/ })).toBeNull(); expect(evaluator.getByRole('option', { name: /DPA/ })).toBeInTheDocument()
    fireEvent.change(screen.getByLabelText('Due'), { target: { value: '2027-03-31' } }); await user.click(screen.getByRole('button', { name: 'Save draft' }))
    expect(writes()[0].body).toMatchObject({ decisionKey: 'D-1', plan: null, decision: { kind: 'GOVERNANCE_DIRECTIVE', commitments: [{ key: 'C-1', ownerId: chair, evaluatorId: null, dueDate: '2027-03-31' }] } })
  })
  it('needs a reason for an extraordinary review', async () => {
    const writes = open(record()), user = userEvent.setup()
    await user.click(await screen.findByRole('button', { name: 'New review' })); const save = screen.getByRole('button', { name: 'Save draft' })
    await user.type(screen.getByLabelText('Review number'), 'FICTIONAL-MR-2'); await user.type(screen.getByLabelText('Title'), 'FICTIONAL extra review'); await user.selectOptions(screen.getByLabelText('Type'), 'EXTRAORDINARY')
    fireEvent.change(screen.getByLabelText('From'), { target: { value: '2026-01-01' } }); fireEvent.change(screen.getByLabelText('To'), { target: { value: '2026-12-31' } }); expect(save).toBeDisabled()
    await user.type(screen.getByLabelText('Reason (at least 10 characters)'), 'FICTIONAL reason for it'); await user.click(save)
    const [sent] = writes(); expect(sent.url).toMatch(/governance\/reviews$/); expect(sent.body).toMatchObject({ companyId: company.id, kind: 'EXTRAORDINARY', reviewNo: 'FICTIONAL-MR-2', reason: 'FICTIONAL reason for it' })
  })
  it('explains a refusal by name', async () => {
    open(record(), { write: () => json({ code: 'scope_incomplete' }, 422) }); const user = userEvent.setup()
    await user.click(await screen.findByRole('button', { name: 'Edit draft: Plan and agenda' })); await user.click(screen.getByRole('button', { name: 'Save draft' }))
    expect(await screen.findByText('An agenda item with linked records outside your access cannot be removed.')).toBeInTheDocument()
  })
  it('shows a reader the record without any action', async () => {
    open(record({ canSavePlan: false, canSaveDecision: false, canStartSession: false, canCancel: false }), { canWrite: false })
    expect(await screen.findByRole('heading', { name: 'Plan and agenda' })).toBeInTheDocument()
    for (const label of [/^Edit draft/, 'New review', 'Start meeting', 'Cancel review']) expect(screen.queryByRole('button', { name: label })).toBeNull()
  })
})
