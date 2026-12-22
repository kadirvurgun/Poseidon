import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { ManagementOfChangeWorkspace, readMocRoute } from './ManagementOfChangeWorkspace'
import { decodeMoc, decodeMocPage, emptyMoc, mocReviewTypes } from './moc-api'
import { rowCommands } from './grid-test-helpers'
import { techActor, techTenant, techVessel } from './technical-records-test-fixtures'

// 13.05 management-of-change; 50.01 Rev3 §14-15. Synthetic FICTIONAL data only.
const id = (n: number) => `55555555-5555-4555-8555-${String(n).padStart(12, '0')}`
const change = id(1), at = '2026-11-20T08:00:00Z', hash = 'A'.repeat(64), vessels = [{ id: techVessel, code: 'FICTIONAL-V1', name: 'Synthetic Tug' }]
const decision = (n: number, reviewType: string, over = {}) => ({ id: id(100 + n), submittedRevision: 3, reviewType, decision: 'APPROVE', reason: 'FICTIONAL recorded reason', actorId: id(200 + n), decidedAt: at, current: true, ...over })
const reviews = mocReviewTypes.map((type, n) => decision(n, type))
const moc = (over = {}) => ({ id: change, vesselId: techVessel, mocNo: 'FICTIONAL-MOC-1', revision: 1, version: 7, state: 'DRAFT', content: emptyMoc(techVessel), hash, vessels, scopeState: 'COMPLETE', risk: null, missing: ['type', 'temporary'],
  pendingReviews: [], impactState: 'UNKNOWN', currentUse: 'NOT_APPROVED', decisions: [], revisions: [{ revision: 1, state: 'DRAFT', reasonCode: 'CREATE', reason: null, savedAt: at }], reviewTypes: [], canEdit: true, canSubmit: false,
  canReview: false, canApprove: false, canCancel: true, canRevise: false, provenance: 'UserDeclaredUnverified', savedAt: at, sourceVersion: '50.01-Rev3:s14-s15', method: null, impact: null, rollbackImpact: null, canAssessImpact: false, steps: [], stepActions: [], ...over })
const method = { id: id(40), kind: 'MOC_IMPACT_METHOD', revision: 2, state: 'APPROVED', title: 'FICTIONAL method', basis: 'FICTIONAL basis', items: [{ key: 'Q-1', text: 'FICTIONAL question', area: 'PERMITS', required: true, allowNotApplicable: null }], acceptableAreas: [], validityMinutes: null, requireDeparture: null, approvedAt: at }
const impact = (over = {}) => ({ id: id(41), purpose: 'CHANGE', rule: method, answers: [{ key: 'Q-1', answer: 'NOT_AFFECTED', note: null }], state: 'COMPLETE', actorId: id(300), recordedAt: at, ...over })
const noDetail = { planRef: null, observedAt: null, targets: [], deviations: null, evidenceRefs: [], criteria: [], communication: null, trainingDone: [], temporaryResolution: null }
const approved = (over = {}) => moc({ state: 'APPROVED', currentUse: 'APPROVED_NOT_APPLIED', missing: [], canEdit: false, canRevise: true, decisions: [...reviews, decision(9, 'APPROVAL')], ...over })
const inReview = (over = {}) => moc({ state: 'IN_REVIEW', missing: [], pendingReviews: ['SAFETY'], canEdit: false, canCancel: false, ...over })
const page = (over = {}) => ({ items: [{ id: change, vesselId: techVessel, mocNo: 'FICTIONAL-MOC-1', title: null, type: null, state: 'DRAFT', temporary: null, expiryAt: null, currentUse: 'NOT_APPROVED', savedAt: at,
  vesselCode: 'FICTIONAL-V1', vesselName: 'Synthetic Tug', canEdit: true, canCancel: true }], offset: 0, limit: 25, hasMore: false,
  canWrite: true, types: ['EQUIPMENT', 'PROCEDURE', 'REGULATION', 'SOFTWARE', 'CREW_ORGANIZATION'], approvedRisks: [], vessels,
  fleet: [{ ...vessels[0], kind: 'Tug', status: 'Active', canWrite: true }], coverage: [], ...over })

const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status })
function open(record: unknown, write: (body: Record<string, unknown>) => Response = () => json(record), search = `?id=${change}`, list: unknown = page()) {
  window.history.replaceState(null, '', `/app/management-of-change/${techVessel}${search}`)
  const fetch = vi.fn(async (url: string, init?: RequestInit) => {
    const route = new URL(url, 'https://synthetic.invalid').pathname.replace('/api/v1/', '')
    if (route === 'auth/session') return json({ authenticated: true, canRead: true, actorId: techActor, tenantId: techTenant, csrfToken: 'synthetic-csrf' })
    if (init?.method === 'POST' || init?.method === 'PUT') return write(JSON.parse(String(init.body)) as Record<string, unknown>)
    return route === 'hse/mocs' ? json(list) : route === 'hse/mocs/' + change ? json(record) : json({ code: 'permission_denied' }, 403)
  })
  vi.stubGlobal('fetch', fetch)
  render(<ManagementOfChangeWorkspace/>)
  return () => fetch.mock.calls.filter(([, init]) => init?.method === 'POST' || init?.method === 'PUT').map(([url, init]) => ({ url: String(url), init: init!, body: JSON.parse(String(init!.body)) as Record<string, unknown> }))
}
beforeEach(async () => { vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true); await changeAppLanguage('en', false) })
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })

describe('all vessels (OP-01)', () => {
  it('opens on the changes of all vessels with a vessel column; New opens the only writable vessel form', async () => {
    window.history.replaceState(null, '', '/app/management-of-change')
    const fetch = vi.fn(async (url: string) => {
      const route = new URL(url, 'https://synthetic.invalid'), path = route.pathname.replace('/api/v1/', '')
      if (path === 'auth/session') return json({ authenticated: true, canRead: true, actorId: techActor, tenantId: techTenant, csrfToken: 'synthetic-csrf' })
      return path === 'hse/mocs' && !route.searchParams.has('vesselId') ? json(page({ approvedRisks: [] })) : path === 'hse/mocs' ? json(page()) : json({ code: 'permission_denied' }, 403)
    })
    vi.stubGlobal('fetch', fetch)
    render(<ManagementOfChangeWorkspace/>); const user = userEvent.setup()
    const grid = await screen.findByRole('table')
    expect(within(grid).getByText(/FICTIONAL-V1 · Synthetic Tug/)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /^(Yeni|New)$/ }))
    await waitFor(() => expect(window.location.pathname + window.location.search).toBe(`/app/management-of-change/${techVessel}?new=1&list=all`))
    expect(await screen.findByRole('button', { name: /save|kaydet/i })).toBeInTheDocument()
  })
  it('refuses a row of a vessel without code', () => {
    expect(() => decodeMocPage({ ...page(), items: page().items.map(i => ({ ...i, vesselCode: '' })) })).toThrow()
    expect(() => decodeMocPage({ ...page(), fleet: [{ id: techVessel }] })).toThrow()
  })
})

describe('routes and contracts', () => {
  it('accepts a vessel and a change and refuses everything else', () => {
    expect(readMocRoute({ pathname: `/app/management-of-change/${techVessel}`, search: `?id=${change}` })).toEqual({ vessel: techVessel, id: change, invalid: false })
    expect(readMocRoute({ pathname: '/app/management-of-change', search: '' })).toEqual({ vessel: null, id: null, invalid: false })
    expect(readMocRoute({ pathname: '/app/management-of-change', search: `?id=${change}` }).invalid).toBe(true)
    // OP-01: New from the all-vessel list opens a vessel's empty form; it needs a vessel and no record.
    expect(readMocRoute({ pathname: `/app/management-of-change/${techVessel}`, search: '?new=1' })).toEqual({ vessel: techVessel, id: null, invalid: false, create: true })
    for (const search of ['?new=1', '?new=2', `?new=1&id=${change}`]) expect(readMocRoute({ pathname: search === '?new=1' ? '/app/management-of-change' : `/app/management-of-change/${techVessel}`, search }).invalid).toBe(true)
    expect(readMocRoute({ pathname: `/app/management-of-change/${techVessel}`, search: '?tenant=x' }).invalid).toBe(true)
    expect(readMocRoute({ pathname: '/app/management-of-change/not-a-guid', search: '' }).invalid).toBe(true)
  })
  it('presets no answer in a new change', () => {
    expect(emptyMoc(techVessel)).toMatchObject({ type: null, temporary: null, riskAssessmentId: null, vesselIds: [techVessel] })
  })
  it('refuses an approval without three reviewers and a separate approval record', () => {
    expect(decodeMoc(approved(), techVessel, change).state).toBe('APPROVED')
    expect(() => decodeMoc(approved({ decisions: reviews }), techVessel)).toThrow()
    expect(() => decodeMoc(approved({ decisions: [...reviews.slice(1), decision(9, 'APPROVAL')] }), techVessel)).toThrow()
    expect(() => decodeMoc(approved({ decisions: [...reviews.map(d => ({ ...d, actorId: id(200) })), decision(9, 'APPROVAL')] }), techVessel)).toThrow()
  })
  it('refuses a claim that a change was applied or its effect was calculated', () => {
    expect(() => decodeMoc(approved({ currentUse: 'APPLIED' }), techVessel)).toThrow()
    expect(() => decodeMoc(approved({ impactState: 'NO_IMPACT' }), techVessel)).toThrow()
    expect(() => decodeMoc(moc({ currentUse: 'APPROVED_NOT_APPLIED' }), techVessel)).toThrow()
    expect(() => decodeMoc(moc({ canApprove: true }), techVessel)).toThrow()
    expect(() => decodeMoc(moc({ canSubmit: true }), techVessel)).toThrow(); expect(decodeMoc(moc({ impactState: 'COMPLETE', impact: impact(), canSubmit: true }), techVessel).canSubmit).toBe(true)
    for (const given of [null, impact({ state: 'INCOMPLETE' }), impact({ answers: [] }), impact({ purpose: 'ROLLBACK' })]) expect(() => decodeMoc(moc({ impactState: 'COMPLETE', impact: given, canSubmit: true }), techVessel)).toThrow()
    expect(() => decodeMoc(moc({ stepActions: ['APPLY'] }), techVessel)).toThrow(); expect(() => decodeMoc(moc({ canAssessImpact: true }), techVessel)).toThrow()
    expect(() => decodeMoc(inReview({ canApprove: true }), techVessel)).toThrow()
    expect(() => decodeMoc(moc(), techTenant)).toThrow()
    expect(decodeMocPage(page()).items).toHaveLength(1)
  })
})

describe('workspace', () => {
  it('names the open answers of a draft and offers no submission', async () => {
    open(moc())
    expect(await screen.findByRole('heading', { name: 'Blocking items' })).toBeInTheDocument()
    expect(document.querySelector('[data-missing="temporary"]')).toHaveTextContent('Temporary change')
    expect(screen.queryByRole('button', { name: 'Submit for review' })).toBeNull(); expect(screen.queryByRole('button', { name: 'Final approval' })).toBeNull()
  })
  it('names the missing company method, leads to it and still offers editing and cancelling', async () => {
    open(moc({ missing: ['impact_snapshot'] }))
    await screen.findByRole('heading', { name: 'Impact assessment' }); expect(document.querySelector('[data-rule-missing="MOC_IMPACT_METHOD"]')).toHaveTextContent(/Not configured: Method for the impact assessment of a change/)
    expect(screen.getByRole('button', { name: 'Open company rules' })).toBeEnabled(); expect(document.querySelector('[data-missing="impact_snapshot"]')).toHaveTextContent('The impact assessment is missing or not complete')
    expect(screen.queryByRole('button', { name: 'Submit for review' })).toBeNull()
    expect(screen.getByRole('button', { name: 'Edit' })).toBeEnabled(); expect(screen.getByRole('button', { name: 'Cancel change' })).toBeInTheDocument()
  })
  it('assesses the impact with the approved method and keeps an unanswered question closed', async () => {
    const writes = open(moc({ missing: ['impact_snapshot'], method, canAssessImpact: true })), user = userEvent.setup()
    await user.click(await screen.findByText('Record the impact assessment', { selector: 'summary' })); const save = screen.getByRole('button', { name: 'Record the impact assessment' }); expect(save).toBeDisabled()
    expect(screen.getByText(/Defined by the company: FICTIONAL method, version 2/)).toBeInTheDocument()
    await user.selectOptions(screen.getByLabelText('Answer: FICTIONAL question'), 'AFFECTED'); expect(save).toBeDisabled()
    await user.type(screen.getByLabelText('Explanation: FICTIONAL question'), 'FICTIONAL effect'); await user.click(save)
    expect(writes()[0].url).toContain(`hse/mocs/${change}/impact?vesselId=${techVessel}`)
    expect(writes()[0].body).toEqual({ expectedVersion: 7, contentHash: hash, ruleId: method.id, answers: [{ key: 'Q-1', answer: 'AFFECTED', note: 'FICTIONAL effect' }] })
  })
  it('records work on board only with a target, a time and evidence, and shows the earlier steps', async () => {
    const content = { ...emptyMoc(techVessel), targetRefs: ['FICTIONAL-T1'], baselineRefs: ['FICTIONAL-B1'] }
    const writes = open(approved({ state: 'IMPLEMENTING', currentUse: 'APPLIED_NOT_VERIFIED', canRevise: false, canCancel: false, content, stepActions: ['FACT', 'ROLLBACK_REQUEST'], steps: [{ revision: 5, action: 'APPLY', detail: { ...noDetail, planRef: 'FICTIONAL-WO-1' }, reason: 'FICTIONAL start reason', actorId: id(301), recordedAt: at }] })), user = userEvent.setup()
    expect(await screen.findByText('FICTIONAL-WO-1')).toBeInTheDocument(); expect(document.querySelector('[data-use="APPLIED_NOT_VERIFIED"]')).toHaveTextContent('Applied, not verified')
    await user.selectOptions(screen.getByLabelText('Next step'), 'FACT'); const save = screen.getByRole('button', { name: 'Record' }); await user.type(screen.getByLabelText('Reason (at least 10 characters)'), 'FICTIONAL work record'); expect(save).toBeDisabled()
    fireEvent.change(screen.getByLabelText(/^Done at/), { target: { value: '2026-11-21T09:00' } }); await user.click(screen.getByLabelText('FICTIONAL-T1')); expect(save).toBeDisabled()
    await user.type(screen.getByLabelText(/^Evidence references/), 'FICTIONAL-E1'); await user.click(save)
    expect(writes()[0].url).toContain(`hse/mocs/${change}/steps?vesselId=${techVessel}`)
    expect(writes()[0].body).toEqual({ expectedVersion: 7, contentHash: hash, action: 'FACT', reason: 'FICTIONAL work record', detail: { ...noDetail, observedAt: '2026-11-21T09:00:00Z', targets: ['FICTIONAL-T1'], evidenceRefs: ['FICTIONAL-E1'] } })
  })
  it('verifies nothing that was not recorded and names the way back when the time of a change is over', async () => {
    const apply = { revision: 5, action: 'APPLY', detail: { ...noDetail, planRef: 'FICTIONAL-WO-1' }, reason: 'FICTIONAL start reason', actorId: id(301), recordedAt: at }, fact = { ...apply, revision: 6, action: 'FACT', detail: { ...noDetail, observedAt: at, targets: ['FICTIONAL-T1'], evidenceRefs: ['FICTIONAL-E1'] } }
    const verifying = (steps: unknown[]) => approved({ state: 'VERIFYING', currentUse: 'APPLIED_NOT_VERIFIED', canRevise: false, canCancel: false, content: { ...emptyMoc(techVessel), targetRefs: ['FICTIONAL-T1'] }, stepActions: ['VERIFY_PASS', 'VERIFY_FAIL'], steps })
    const choose = async () => { const user = userEvent.setup(); await user.selectOptions(await screen.findByLabelText('Next step'), 'VERIFY_PASS'); await user.type(screen.getByLabelText('Reason (at least 10 characters)'), 'FICTIONAL second look'); return user }
    open(verifying([apply])); await choose(); expect(screen.getByRole('button', { name: 'Record' })).toBeDisabled(); expect(screen.getByText('No completed work was recorded for this change. It cannot be verified.')).toBeInTheDocument(); cleanup()
    open(verifying([apply, fact]), () => json({ code: 'temporary_change_expired' }, 409)); const user = await choose(); await user.click(screen.getByRole('button', { name: 'Record' }))
    expect(await screen.findByText(/The approved period of this temporary change is over/)).toBeInTheDocument(); expect(screen.getByText(/Request going back to the earlier state/)).toBeInTheDocument()
  })
  it('sends a review with its reason, exact version and content hash', async () => {
    const writes = open(inReview({ canReview: true, reviewTypes: ['SAFETY'] })), user = userEvent.setup()
    const approve = await screen.findByRole('button', { name: 'Approve' }); expect(approve).toBeDisabled()
    await user.type(screen.getByLabelText('Reason (at least 10 characters)'), 'FICTIONAL review reason'); await user.click(approve)
    const [sent] = writes()
    expect(sent.url).toContain(`hse/mocs/${change}/reviews?vesselId=${techVessel}`)
    expect(sent.body).toEqual({ expectedVersion: 7, contentHash: hash, reviewType: 'SAFETY', decision: 'APPROVE', reason: 'FICTIONAL review reason' })
    const headers = sent.init.headers as Record<string, string>; expect(headers['X-CSRF-TOKEN']).toBe('synthetic-csrf'); expect(headers['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
  })
  it('explains a refused approval by name when the risk assessment changed', async () => {
    open(inReview({ impactState: 'COMPLETE', impact: impact(), pendingReviews: [], canApprove: true, decisions: reviews }), () => json({ code: 'risk_assessment_changed' }, 409)); const user = userEvent.setup()
    await user.type(await screen.findByLabelText('Reason (at least 10 characters)'), 'FICTIONAL approval reason'); await user.click(screen.getByRole('button', { name: 'Final approval' }))
    expect(await screen.findByText(/The linked risk assessment changed after submission/)).toBeInTheDocument()
  })
  it('shows an approved change as not applied and an expired one as needing a review', async () => {
    open(approved({ currentUse: 'REVIEW_REQUIRED' }))
    expect(await screen.findByText(/An approval is not a work permit, and the product changes nothing on board/)).toBeInTheDocument()
    expect(document.querySelector('[data-use="REVIEW_REQUIRED"]')).toHaveTextContent('Review required')
  })
  it('creates a draft with unanswered fields left empty', async () => {
    const writes = open(moc(), undefined, ''), user = userEvent.setup()
    await user.click(await screen.findByRole('button', { name: 'New' }))
    const save = await screen.findByRole('button', { name: 'Save draft' }); expect(save).toBeEnabled(); expect(screen.queryByText(/^Fix /)).toBeNull()
    await user.click(save); expect(writes()).toHaveLength(0); expect(screen.getByRole('group', { name: 'Fix 1 field' })).toHaveFocus(); expect(screen.getByRole('button', { name: 'Fix 1 field' })).toBeVisible()
    expect(screen.getByLabelText(/^Change number/)).toHaveAccessibleDescription('This field is required.')
    await user.type(screen.getByLabelText(/^Change number/), 'FICTIONAL-MOC-2'); await user.click(save)
    const [sent] = writes()
    expect(sent.url).toContain(`hse/mocs?vesselId=${techVessel}`); expect(sent.body).toMatchObject({ mocNo: 'FICTIONAL-MOC-2', content: { type: null, temporary: null, vesselIds: [techVessel] } })
  })
})

// DESIGN-D2-20261206: change list in the shared DataTable and the record flow as StepProgress (a draft is the current step).
describe('design patterns (D2)', () => {
  it('opens a change on its own page and shows the draft as the current step of the record flow', async () => {
    open(moc())
    await screen.findByRole('heading', { name: 'Blocking items' })
    expect(screen.queryByRole('table')).toBeNull()
    const items = within(screen.getByRole('group', { name: 'Record flow' })).getAllByRole('listitem')
    expect(items[0]).toHaveAttribute('aria-current', 'step')
    expect(items.slice(1).every(i => i.getAttribute('data-state') === 'todo')).toBe(true)
  })
})

describe('one vessel (UX-SAFETY-GRID)', () => {
  it('shows the same grid with the row actions the server allows, and the cancel step at its own address', async () => {
    const closed = { ...page().items[0], id: id(2), mocNo: 'FICTIONAL-MOC-9', state: 'CANCELLED', canEdit: false, canCancel: false }
    open(moc(), undefined, '', page({ items: [page().items[0], closed] })); const user = userEvent.setup()
    expect(await screen.findByRole('columnheader', { name: /Vessel/ })).toBeInTheDocument()
    expect(await rowCommands(document, 'FICTIONAL-MOC-9')).toEqual(['View']); expect(await rowCommands(document, 'FICTIONAL-MOC-1')).toEqual(['View', 'Edit', 'Cancel change'])
    cleanup(); const writes = open(moc(), undefined, `?id=${change}&mode=remove`)
    const form = await screen.findByRole('form', { name: 'Cancel change' }), send = within(form).getByRole('button', { name: 'Cancel change' }); expect(send).toBeDisabled()
    await user.type(within(form).getByRole('textbox'), 'FICTIONAL cancel reason'); await user.click(send)
    await waitFor(() => expect(window.location.search).toBe(`?id=${change}`))
    expect(writes()[0].url).toContain(`hse/mocs/${change}/cancel?vesselId=${techVessel}`); expect(writes()[0].body).toEqual({ expectedVersion: 7, reason: 'FICTIONAL cancel reason' })
  })
  it('opens no form of a record that the server locks', async () => {
    open(inReview(), undefined, `?id=${change}&mode=edit`)
    expect(await screen.findByRole('group', { name: 'Record flow' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Save draft' })).toBeNull(); expect(screen.queryByRole('button', { name: 'Edit' })).toBeNull()
  })
})

// DESIGN-07: added field values typed but not saved are unsaved edits of the change page. The steps on the saved change wait and say so; cancel never waits.
describe('steps on the saved change (DESIGN-07)', () => {
  const extra = (values: Record<string, string | null> = {}) => ({ recordType: 'MOC', recordId: change, vesselId: techVessel, fieldSetRevision: 1, values, missing: [], version: 2, revision: 1, editable: true,
    fields: [{ key: 'fic_note', label: 'FICTIONAL note', type: 'TEXT', required: false, active: true, help: null, order: 1, listCode: null, systemList: false, options: [],
      visibleWhen: null, requiredWhen: null, state: { visible: true, required: false, review: false, hiddenValue: false } }] })
  function openWithExtra(record: unknown, search = `?id=${change}`) {
    window.history.replaceState(null, '', `/app/management-of-change/${techVessel}${search}`)
    const fetch = vi.fn(async (url: string, init?: RequestInit) => {
      const route = new URL(url, 'https://synthetic.invalid').pathname.replace('/api/v1/', '')
      if (route === 'auth/session') return json({ authenticated: true, canRead: true, actorId: techActor, tenantId: techTenant, csrfToken: 'synthetic-csrf' })
      if (route.startsWith('dynamic-field-values/')) return init?.method === 'PUT' ? json(extra((JSON.parse(String(init.body)) as { values: Record<string, string | null> }).values)) : json(extra())
      if (init?.method === 'POST' || init?.method === 'PUT') return json(record)
      return route === 'hse/mocs' ? json(page()) : route === 'hse/mocs/' + change ? json(record) : json({ code: 'permission_denied' }, 403)
    })
    vi.stubGlobal('fetch', fetch)
    render(<ManagementOfChangeWorkspace/>)
    return {
      steps: () => fetch.mock.calls.filter(([url, init]) => init?.method === 'POST' && String(url).includes('hse/mocs')).map(([url, init]) => ({ url: String(url), body: JSON.parse(String(init!.body)) as Record<string, unknown> })),
      saves: () => fetch.mock.calls.filter(([url, init]) => init?.method === 'PUT' && String(url).includes('dynamic-field-values')),
    }
  }
  it('holds a review while added values are unsaved, names the reason, and sends it after the save', async () => {
    const sent = openWithExtra(inReview({ canReview: true, reviewTypes: ['SAFETY'] })), user = userEvent.setup()
    await user.type(await screen.findByRole('textbox', { name: /FICTIONAL note/ }), 'FICTIONAL value')
    await user.type(screen.getByLabelText('Reason (at least 10 characters)'), 'FICTIONAL review reason')
    const approve = screen.getByRole('button', { name: 'Approve' })
    expect(approve).toHaveAttribute('aria-disabled', 'true'); expect(approve).toHaveAccessibleDescription('Save the draft first')
    expect(screen.getByRole('button', { name: 'Return' })).toHaveAttribute('aria-disabled', 'true')
    await user.click(approve); expect(sent.steps()).toHaveLength(0)
    await user.click(screen.getByRole('button', { name: 'Save added fields' }))
    await waitFor(() => expect(screen.getByRole('button', { name: 'Approve' })).not.toHaveAttribute('aria-disabled'))
    expect(sent.saves()).toHaveLength(1); expect(screen.queryByText('Save the draft first')).toBeNull()
    await user.click(screen.getByRole('button', { name: 'Approve' }))
    await waitFor(() => expect(sent.steps()).toHaveLength(1))
    expect(sent.steps()[0].url).toContain(`hse/mocs/${change}/reviews`); expect(sent.steps()[0].body).toMatchObject({ reviewType: 'SAFETY', decision: 'APPROVE' })
  })
  it('cancels the change while added values are unsaved', async () => {
    const sent = openWithExtra(moc(), `?id=${change}&mode=remove`), user = userEvent.setup()
    await user.type(await screen.findByRole('textbox', { name: /FICTIONAL note/ }), 'FICTIONAL value')
    const form = screen.getByRole('form', { name: 'Cancel change' })
    await user.type(within(form).getByRole('textbox'), 'FICTIONAL cancel reason'); await user.click(within(form).getByRole('button', { name: 'Cancel change' }))
    await waitFor(() => expect(sent.steps()).toHaveLength(1))
    expect(sent.steps()[0].url).toContain(`hse/mocs/${change}/cancel`); expect(sent.saves()).toHaveLength(0)
  })
  it('asks before leaving the change with unsaved added values', async () => {
    openWithExtra(inReview({ canReview: true, reviewTypes: ['SAFETY'] })); const user = userEvent.setup()
    await user.type(await screen.findByRole('textbox', { name: /FICTIONAL note/ }), 'FICTIONAL value')
    await user.click(screen.getByRole('link', { name: /Back to list/ }))
    expect(await screen.findByRole('dialog')).toBeInTheDocument(); expect(window.location.search).toBe(`?id=${change}`)
  })
})
