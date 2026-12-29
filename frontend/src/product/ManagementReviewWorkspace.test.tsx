import { gridRow, rowAction, rowActions } from './list-grid.test-helper'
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
const hash = 'A'.repeat(64), people = [{ id: chair, roles: ['master'] }, { id: id(5), roles: ['dpa-hseq'] }], policy = 'governance_policy'
const saved = (missing: string[] = []) => ({ revision: 1, missing: [...missing, policy], savedAt: at, actorId: chair, status: 'DRAFT', hash, actions: [] as unknown[] })
const input = { kind: 'RISK', id: id(6), vesselId: techVessel, label: 'FICTIONAL-RA-1', title: 'FICTIONAL mooring risk', state: 'APPROVED', revision: 3, href: `/app/risk-assessment/${techVessel}?id=${id(6)}` }
const plan = (over = {}) => ({ ...saved(['meeting_window']), inputsComplete: true, content: { ...emptyPlan(), chairId: chair, agenda: [{ key: 'A-1', title: 'FICTIONAL resources', ownerId: chair, expectedOutput: null, inputs: [{ kind: 'RISK', id: id(6) }] }] }, ...over })
const fact = (n: number, kind: string, over = {}) => ({ id: id(100 + n), sessionId: session, kind, disposition: null, agendaKey: null, occurredAt: at, personId: null, personName: null, text: 'FICTIONAL explanation', supersedesId: null, correctionReason: null, current: true, recordedAt: at, actorId: chair, ...over })
const record = (over = {}) => ({ id: review, company, reviewNo: 'FICTIONAL-MR-1', kind: 'PERIODIC', title: 'FICTIONAL yearly review', periodFrom: '2026-01-01', periodTo: '2026-12-31', state: 'DRAFT', revision: 2, version: 7, plan: plan(), minutes: null, decisions: [],
  facts: [], attendanceState: 'AVAILABLE', openSessionId: null, inputs: [input], people, history: [{ revision: 1, state: 'DRAFT', reasonCode: 'CREATE', reason: null, savedAt: at, actorId: chair }], approvalState: 'POLICY_UNAVAILABLE',
  currentUse: 'UNASSESSED', canSavePlan: true, canSaveMinutes: false, canSaveDecision: true, canRecordFact: false, canStartSession: true, canRecordAttendance: false, canCancel: true, provenance: 'UserDeclaredUnverified', savedAt: at, sourceVersion: '63.04-1.0:s4-s10', cycleNo: 1, rules: [] as unknown[], commitments: [] as unknown[], steps: [] as unknown[], actions: [] as unknown[], ...over })
const rule = (n: number, kind: string, items: unknown[] = []) => ({ id: id(20 + n), kind, revision: n, state: 'APPROVED', title: 'FICTIONAL rule ' + n, basis: 'FICTIONAL basis', items, acceptableAreas: [], validityMinutes: null, requireDeparture: null, approvedAt: at })
const agendaRule = [{ key: 'R-1', text: 'FICTIONAL required item', area: null, required: null, allowNotApplicable: null }], rules = [rule(1, 'GOVERNANCE_REVIEW_POLICY', agendaRule), rule(2, 'GOVERNANCE_MANDATE_POLICY'), rule(3, 'GOVERNANCE_INDEPENDENCE_POLICY')]
const ready = (over = {}) => record({ approvalState: 'READY', rules, plan: plan({ missing: [] }), ...over })
const step = (over = {}) => ({ revision: 3, cycleNo: 1, target: 'DECISION', itemKey: 'D-1', itemRevision: 1, commitmentKey: '', action: 'REVIEW', outcome: 'APPROVED', evidence: null, reason: 'FICTIONAL approval reason', actorId: id(5), recordedAt: at, ...over })
const held = (over = {}) => record({ state: 'IN_PROGRESS', openSessionId: session, facts: [fact(1, 'SESSION_START')], canRecordFact: true, canStartSession: false, canRecordAttendance: true, canCancel: false, ...over })
const commitment = { key: 'C-1', category: 'RESOURCE_REVIEW', deliverable: 'FICTIONAL crew plan', ownerId: chair, dueDate: '2027-03-31', criterion: 'FICTIONAL criterion', evaluatorId: id(5), effectiveFrom: '2027-04-01', effectiveTo: '2027-06-30' }
const decision = { key: 'D-1', ...saved(), content: { kind: 'GOVERNANCE_DIRECTIVE', agendaKey: 'A-1', statement: 'FICTIONAL decision', commitments: [commitment] } }
const page = (over = {}) => ({ items: [{ id: review, reviewNo: 'FICTIONAL-MR-1', kind: 'PERIODIC', title: 'FICTIONAL yearly review', company, periodFrom: '2026-01-01', periodTo: '2026-12-31', state: 'DRAFT', meetings: 1, decisions: 2, commitments: 3, earliestDue: '2027-03-31', savedAt: at }],
  offset: 0, limit: 25, hasMore: false, canWrite: true, ...over })
const options = { companies: [company], people, inputs: [input], inputsTruncated: false }

const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status })
function open(value: unknown, { path = 'management-review', write = () => json(value), canWrite = true, list }: { path?: string; write?: () => Response; canWrite?: boolean; /** Opens the list without a chosen review. */ list?: unknown } = {}) {
  window.history.replaceState(null, '', `/app/${path}${list ? '' : `?id=${review}`}`)
  const fetch = vi.fn(async (url: string, init?: RequestInit) => {
    const route = new URL(url, 'https://synthetic.invalid').pathname.replace('/api/v1/', '')
    if (route === 'auth/session') return json({ authenticated: true, canRead: true, actorId: techActor, tenantId: techTenant, csrfToken: 'synthetic-csrf' })
    if (init?.method === 'POST' || init?.method === 'PUT') return write()
    return route === 'governance/reviews' ? json(list ?? page({ canWrite })) : route === 'governance/review-options' && canWrite ? json(options) : route === `governance/reviews/${review}` ? json(value) : json({ code: 'permission_denied' }, 403)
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
  it('refuses an approval without its step of another person and a text that claims to need nothing without the company rules', () => {
    expect(decodeReview(record({ decisions: [decision] }), review).decisions).toHaveLength(1)
    for (const over of [{ approvalState: 'APPROVED' }, { currentUse: 'EFFECTIVE' }, { state: 'APPROVED' }, { approvalState: 'READY' }, { rules }, { actions: [{ action: 'CLOSE', outcomes: [] }] }, { plan: plan({ missing: [] }) }, { decisions: [{ ...decision, missing: ['statement'] }] }]) expect(() => decodeReview(record(over))).toThrow()
    const decided = { ...decision, missing: [], status: 'APPROVED' }; expect(() => decodeReview(ready({ decisions: [decided] }))).toThrow(); expect(() => decodeReview(ready({ decisions: [decided], steps: [step({ actorId: chair })] }))).toThrow()
    expect(decodeReview(ready({ decisions: [decided], steps: [step()] })).decisions[0].status).toBe('APPROVED'); expect(() => decodeReview(ready({ state: 'FOLLOW_UP', currentUse: 'APPROVED_RECORD' }))).toThrow()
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
  it('says why approval is closed, leads to the company rules and offers no approval', async () => {
    open(record({ decisions: [decision] }), { path: 'management-governance' })
    expect(await screen.findByText(/at least one of the three company rules for management reviews is not approved/)).toBeInTheDocument()
    expect(await screen.findByText('Proposal, not in force')).toBeInTheDocument(); expect(document.querySelector(`[data-missing="${policy}"]`)).toHaveTextContent('A company rule for management reviews is not approved'); expect(screen.getAllByRole('button', { name: 'Open company rules' })).toHaveLength(3)
    expect(screen.getByText('31 Mar 2027')).toBeInTheDocument(); expect(screen.getByText('FICTIONAL crew plan')).toBeInTheDocument()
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
  it('decides an exact text with a named outcome and a reason', async () => {
    const writes = open(ready({ decisions: [{ ...decision, missing: [], status: 'SUBMITTED', actions: [{ action: 'REVIEW', outcomes: ['APPROVED', 'REJECTED', 'DEFERRED'] }] }] }), { path: 'management-governance' }), user = userEvent.setup()
    await screen.findByText(/Defined by the company: FICTIONAL rule 1, version 1/); expect(document.querySelector('[data-state="POLICY_UNAVAILABLE"]')).toBeNull()
    const save = screen.getByRole('button', { name: 'Record' }); await user.type(screen.getByLabelText('Reason (at least 10 characters)'), 'FICTIONAL approval reason'); expect(save).toBeDisabled()
    await user.selectOptions(screen.getByLabelText('Next step'), 'REVIEW:APPROVED'); await user.click(save)
    expect(writes()[0].url).toMatch(new RegExp(`governance/reviews/${review}/steps$`))
    expect(writes()[0].body).toEqual({ expectedVersion: 7, target: 'DECISION', itemKey: 'D-1', commitmentKey: null, action: 'REVIEW', outcome: 'APPROVED', contentHash: hash, evidence: null, reason: 'FICTIONAL approval reason' })
  })
  it('completes a commitment only with evidence and shows the approved decision with its step', async () => {
    const writes = open(ready({ decisions: [{ ...decision, missing: [], status: 'APPROVED' }], steps: [step()], commitments: [{ decisionKey: 'D-1', decisionRevision: 1, spec: commitment, state: 'IN_PROGRESS', actions: [{ action: 'COMPLETE', outcomes: [] }] }] }), { path: 'management-governance' }), user = userEvent.setup()
    expect(await screen.findByText('FICTIONAL approval reason')).toBeInTheDocument(); expect(screen.queryByText('Proposal, not in force')).toBeNull()
    await user.selectOptions(screen.getByLabelText('Next step'), 'COMPLETE'); await user.type(screen.getByLabelText('Reason (at least 10 characters)'), 'FICTIONAL work finished'); const save = screen.getByRole('button', { name: 'Record' }); expect(save).toBeDisabled()
    await user.type(screen.getByLabelText('Evidence references'), 'FICTIONAL-E1'); await user.click(save)
    expect(writes()[0].body).toMatchObject({ target: 'COMMITMENT', itemKey: 'D-1', commitmentKey: 'C-1', action: 'COMPLETE', outcome: null, contentHash: null, evidence: 'FICTIONAL-E1' })
  })
  it('adds the agenda item of the company rule with its own code', async () => {
    const writes = open(ready()), user = userEvent.setup()
    await user.click(await screen.findByRole('button', { name: 'Edit draft: Plan and agenda' })); await user.click(screen.getByRole('button', { name: 'Required agenda item: FICTIONAL required item' })); expect(screen.queryByRole('button', { name: /^Required agenda item:/ })).toBeNull()
    await user.click(screen.getByRole('button', { name: 'Save draft' })); expect(writes()[0].body).toMatchObject({ plan: { agenda: [{ key: 'A-1' }, { key: 'R-1', title: 'FICTIONAL required item' }] } })
  })
  it('opens on the grid: Edit opens the plan of a draft, a closed review is viewed only', async () => {
    const row = page().items[0] as Record<string, unknown>, writes = open(record(), { list: page({ items: [{ ...row, meetings: 0 }, { ...row, id: id(77), reviewNo: 'FICTIONAL-MR-9', state: 'CLOSED' }] }) })
    expect(await rowActions(await gridRow('FICTIONAL-MR-9'))).toEqual(['View'])
    const draft = await gridRow('FICTIONAL-MR-1'); expect(await rowActions(draft)).toEqual(['View', 'Edit', 'Cancel review'])
    await rowAction(draft, 'Edit'); expect(await screen.findByLabelText('Chair')).toBeInTheDocument(); expect(window.location.hash).toBe(''); expect(writes()).toHaveLength(0)
  })
  it('shows a reader the record without any action', async () => {
    open(record({ canSavePlan: false, canSaveDecision: false, canStartSession: false, canCancel: false }), { canWrite: false })
    expect(await screen.findByRole('heading', { name: 'Plan and agenda' })).toBeInTheDocument()
    for (const label of [/^Edit draft/, 'New review', 'Start meeting', 'Cancel review']) expect(screen.queryByRole('button', { name: label })).toBeNull()
  })
})
