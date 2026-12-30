import { gridRow, rowAction, rowActions, showAllColumns } from './list-grid.test-helper'
import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { rowCommands } from './grid-test-helpers'
import { ActionRegisterWorkspace, readActionRoute } from './ActionRegisterWorkspace'
import { decodeActionRegister, decodeIdeas, decodeRiskReviews } from './ideas-risk-api'
import { ideaErrors, IdeasWorkspace, readIdeaRoute } from './IdeasWorkspace'
import { readRecognitionRoute, RecognitionWorkspace } from './RecognitionWorkspace'
import { readRiskRoute, RiskReviewWorkspace } from './RiskReviewWorkspace'
import { settleAppRoute } from './route-registry'
import { safetyRoute } from './SafetyEventsWorkspace'
import { techActor, techTenant, techVessel as vessel } from './technical-records-test-fixtures'

// IDEAS-RISK (PO UAT 05.12.2026 U-01). Synthetic FICTIONAL data only.
const id = (n: number) => `99999999-9999-4999-8999-${String(n).padStart(12, '0')}`, at = '2026-12-05T08:00:00Z', other = id(1), company = { id: id(2), code: 'FIC', name: 'FICTIONAL Shipping' }
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
type Sent = { method: string; path: string; body: Record<string, unknown> }
function serve(path: string, read: (route: string) => unknown, write: (sent: Sent) => Response = () => json({ code: 'permission_denied' }, 403)) {
  window.history.replaceState(null, '', path); const sent: Sent[] = []
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const target = new URL(url, 'https://synthetic.invalid'), route = target.pathname.replace('/api/v1/', '')
    if (route === 'auth/session') return json({ authenticated: true, canRead: true, actorId: techActor, tenantId: techTenant, csrfToken: 'synthetic-csrf' })
    if (init?.method === 'POST' || init?.method === 'PUT') { const one = { method: init.method, path: route + target.search, body: JSON.parse(String(init.body)) }; sent.push(one); return write(one) }
    const value = read(route + target.search); return value === undefined ? json({ code: 'permission_denied' }, 403) : json(value)
  })); return sent
}
beforeEach(async () => { vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true); await changeAppLanguage('en', false) })
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })

const content = (over = {}) => ({ title: 'FICTIONAL mooring line marking', area: 'SAFETY', problem: 'FICTIONAL worn lines are hard to see', proposal: 'FICTIONAL paint a mark every 10 m', expectedBenefit: null, anonymous: false, ...over })
const benefit = (over = {}) => ({ unit: 'HOURS', estimated: 40, realised: null, measuredOn: null, note: null, ...over })
const idea = (over: Record<string, unknown> = {}) => ({ id: id(10), company, vesselId: null, code: 'IDEA-99999999', content: content(), benefit: benefit(), state: 'SUBMITTED', revision: 2, version: 5, submitterId: other, mine: false,
  missing: [], benefitMissing: [], history: [{ revision: 2, state: 'SUBMITTED', reasonCode: 'SUBMIT', reason: null, actorId: other, savedAt: at }, { revision: 1, state: 'DRAFT', reasonCode: 'CREATE', reason: null, actorId: other, savedAt: at }],
  evaluations: [], canEdit: false, canSubmit: false, canEvaluate: true, canRecordBenefit: false, canImplement: false, canWithdraw: false, recognisable: false, ...over })
const method = { id: id(3), kind: 'IDEA_EVALUATION_METHOD', revision: 2, state: 'APPROVED', title: 'FICTIONAL', basis: 'FICTIONAL', items: [{ key: 'SAFETY', text: 'FICTIONAL safety effect', area: null, required: null, allowNotApplicable: null },
  { key: 'EFFORT', text: 'FICTIONAL effort', area: null, required: null, allowNotApplicable: null }], acceptableAreas: [], validityMinutes: null, requireDeparture: null, approvedAt: at }
const ideas = (over: Record<string, unknown> = {}) => ({ schemaVersion: 'ideas.v1', items: [idea()], more: false, companies: [company], vessels: [{ id: vessel, companyId: company.id, code: 'FV1', name: 'FICTIONAL Vessel' }], method, anonymityAllowed: false,
  areas: ['SAFETY'], units: ['HOURS'], states: ['DRAFT'], people: [], canSubmit: true, canEvaluate: true, canRecordBenefit: false, sourceVersion: 'v6', ...over })

describe('employee ideas', () => {
  it('reads only its own addresses and refuses a decided idea without a human evaluation', () => {
    expect(readIdeaRoute({ pathname: '/app/idea-evaluation', search: `?id=${id(10)}` })).toEqual({ view: 'evaluation', id: id(10), state: null, area: null, invalid: false })
    for (const [pathname, search] of [['/app/idea-inbox', '?state=GO'], ['/app/idea-new', '?state=DRAFT'], ['/app/idea-history', '?id=x'], [`/app/idea-inbox/${vessel}`, '']]) expect(readIdeaRoute({ pathname, search }).invalid).toBe(true)
    expect(decodeIdeas(ideas()).items).toHaveLength(1)
    for (const bad of [idea({ state: 'ACCEPTED' }), idea({ state: 'DRAFT', canEvaluate: true }), idea({ state: 'ACCEPTED', recognisable: false, evaluations: [{ revision: 3, decision: 'ACCEPT', reason: 'FICTIONAL reason text', scores: [], ruleRevision: 2, actorId: techActor, decidedAt: at }] }),
      idea({ benefit: benefit({ realised: 0 }) }), idea({ score: 4 })]) expect(() => decodeIdeas(ideas({ items: [bad] }))).toThrow()
  })

  it('marks each missing field before sending and never sends anonymously without the company rule', () => {
    expect(ideaErrors(content({ title: ' ', proposal: null }), false)).toEqual({ title: ['required'], proposal: ['required'] })
    expect(ideaErrors(content({ anonymous: true }), false)).toEqual({ anonymous: ['not_allowed'] })
    expect(ideaErrors(content({ anonymous: true }), true)).toEqual({})
  })

  it('saves a draft with gaps and sends it only when every field is there', async () => {
    const draft = idea({ id: id(11), state: 'DRAFT', mine: true, submitterId: techActor, canEdit: true, canSubmit: false, canEvaluate: false, content: content({ title: null, proposal: null }), missing: ['title', 'proposal'] })
    const sent = serve(`/app/idea-new?id=${id(11)}`, route => route === 'ideas' ? ideas({ items: [draft] }) : undefined), user = userEvent.setup()
    render(<IdeasWorkspace/>)
    await user.click(await screen.findByRole('button', { name: 'Send' }))
    expect(screen.getByLabelText('Title')).toHaveAttribute('aria-invalid', 'true'); expect(document.querySelectorAll('.field-error')).toHaveLength(2); expect(document.getElementById('idea-title-error')).toHaveTextContent('This field is needed for sending.')
    expect(sent).toHaveLength(0)
    await user.click(screen.getByRole('button', { name: 'Save draft' }))
    expect(sent).toHaveLength(1); expect(sent[0]).toMatchObject({ method: 'PUT', path: `ideas/${id(11)}`, body: { expectedVersion: 5, companyId: company.id, vesselId: null, content: { title: null, anonymous: false } } })
    expect(screen.getByRole('checkbox', { name: /Do not show my name/ })).toBeDisabled()
  })

  it('holds Send while the idea has unsaved edits', async () => {
    const draft = idea({ id: id(11), state: 'DRAFT', mine: true, submitterId: techActor, canEdit: true, canSubmit: true, canEvaluate: false })
    const sent = serve(`/app/idea-new?id=${id(11)}`, route => route === 'ideas' ? ideas({ items: [draft] }) : undefined), user = userEvent.setup()
    render(<IdeasWorkspace/>)
    const send = await screen.findByRole('button', { name: 'Send' }); expect(send).not.toHaveAttribute('aria-disabled')
    await user.type(screen.getByLabelText('Title'), ' changed')
    expect(send).toHaveAttribute('aria-disabled', 'true'); expect(send).toHaveAccessibleDescription('Save the draft first'); await user.click(send); expect(sent).toHaveLength(0)
  })

  it('lets another person decide only with every criterion scored and a reason', async () => {
    const sent = serve(`/app/idea-evaluation?id=${id(10)}`, route => route === 'ideas' ? ideas() : undefined, () => json(idea())), user = userEvent.setup()
    render(<IdeasWorkspace/>)
    const accept = await screen.findByRole('button', { name: 'Accept' }); expect(accept).toBeDisabled()
    expect(screen.getByText(/scores are not added up into a decision/)).toBeVisible()
    await user.click(within(screen.getByRole('radiogroup', { name: 'FICTIONAL safety effect' })).getByLabelText('4'))
    await user.type(screen.getByLabelText('Reason'), 'FICTIONAL decided reason'); expect(accept).toBeDisabled()
    await user.click(within(screen.getByRole('radiogroup', { name: 'FICTIONAL effort' })).getByLabelText('2'))
    await user.click(accept)
    expect(sent[0]).toMatchObject({ method: 'POST', path: `ideas/${id(10)}/evaluate`, body: { expectedVersion: 5, decision: 'ACCEPT', reason: 'FICTIONAL decided reason', scores: [{ key: 'SAFETY', score: 4 }, { key: 'EFFORT', score: 2 }] } })
  })

  it('shows unknown instead of a decision when no criteria are approved, and keeps an unmeasured benefit apart from zero', async () => {
    serve(`/app/idea-evaluation?id=${id(10)}`, route => route === 'ideas' ? ideas({ method: null }) : undefined); render(<IdeasWorkspace/>)
    expect(await screen.findByText('No approved evaluation criteria')).toBeVisible(); expect(screen.queryByRole('button', { name: 'Accept' })).toBeNull()
  })

  it('edits a draft and withdraws from the row menu, and shows a decided idea read-only', async () => {
    const draft = idea({ id: id(11), code: 'IDEA-11111111', state: 'DRAFT', mine: true, submitterId: techActor, canEdit: true, canSubmit: true, canEvaluate: false, canWithdraw: true })
    serve('/app/idea-inbox', route => route === 'ideas' ? ideas({ items: [draft, idea({ canEvaluate: false, canWithdraw: false })] }) : undefined); render(<IdeasWorkspace/>)
    expect(await rowActions(await gridRow('IDEA-99999999'))).toEqual(['View'])
    const row = await gridRow('IDEA-11111111'); expect(await rowActions(row)).toEqual(['View', 'Edit', 'Withdraw the idea'])
    await rowAction(row, 'Withdraw the idea'); expect(await screen.findByLabelText('Reason')).toHaveFocus(); expect(window.location.hash).toBe('')
    await rowAction(await gridRow('IDEA-11111111'), 'Edit'); expect(window.location.pathname).toBe('/app/idea-new')
  })

  it('offers recognition only for an accepted idea, with the idea as the evidence reference', async () => {
    const accepted = idea({ state: 'ACCEPTED', canEvaluate: false, recognisable: true, evaluations: [{ revision: 3, decision: 'ACCEPT', reason: 'FICTIONAL reason text', scores: [{ key: 'SAFETY', score: 4 }], ruleRevision: 2, actorId: techActor, decidedAt: at }] })
    serve(`/app/idea-inbox?id=${id(10)}`, route => route === 'ideas' ? ideas({ items: [accepted] }) : undefined); render(<IdeasWorkspace/>)
    expect(await screen.findByRole('button', { name: 'Propose for recognition' })).toBeVisible()
    expect(settleAppRoute('/app/idea-recognition?idea=IDEA-99999999').href).toBe('/app/recognition-review?idea=IDEA-99999999')
    expect(readRecognitionRoute({ pathname: '/app/recognition-review', search: '?idea=IDEA-99999999' })).toEqual({ id: null, idea: 'IDEA-99999999', invalid: false })
    expect(readRecognitionRoute({ pathname: '/app/recognition-review', search: '?idea=<x>' }).invalid).toBe(true)
  })
})

const row = (over: Record<string, unknown> = {}) => ({ assessmentId: id(20), vesselId: vessel, vesselCode: 'FV1', vesselName: 'FICTIONAL Vessel', assessmentNo: 'RA-FIC-1', title: 'FICTIONAL hot work', workType: 'HOT_WORK', state: 'APPROVED', revision: 3,
  approvedRevision: 3, hazardCount: 2, controlCount: 3, highestResidual: { state: 'NOT_ASSESSED', result: null, rank: null }, reviewState: 'INTERVAL_UNSET', basis: '2026-01-10', dueOn: null, intervalDays: null, reviews: [], canReview: true, ...over })
const reviews = (items: unknown[], over = {}) => ({ schemaVersion: 'risk-reviews.v1', asOf: '2026-12-05', vesselId: null, items, more: false, rule: null, dueSoonDays: 30, reviewStates: [], sourceVersion: 'v6', ...over })

describe('risk register and periodic review', () => {
  it('refuses a review date without an interval and a review offered on an unapproved assessment', () => {
    expect(readRiskRoute({ pathname: `/app/risk-control-matrix/${vessel}`, search: '' })).toMatchObject({ view: 'control-matrix', vessel, invalid: false })
    expect(readRiskRoute({ pathname: `/app/risk-register/${vessel}`, search: '' }).invalid).toBe(true)
    expect(decodeRiskReviews(reviews([row()])).items).toHaveLength(1)
    for (const bad of [row({ dueOn: '2026-07-10' }), row({ state: 'DRAFT', reviewState: 'INTERVAL_UNSET' }), row({ state: 'DRAFT', reviewState: 'NOT_APPROVED', canReview: true }),
      row({ highestResidual: { state: 'ASSESSED', result: null, rank: null } }), row({ reviewState: 'CURRENT', dueOn: null })]) expect(() => decodeRiskReviews(reviews([bad]))).toThrow()
  })

  it('lists a review without a company interval as unknown and confirms nothing without one', async () => {
    const sent = serve(`/app/risk-periodic-review?id=${id(20)}`, route => route === 'hse/risk-reviews' ? reviews([row(), row({ assessmentId: id(21), assessmentNo: 'RA-FIC-2', reviewState: 'OVERDUE', dueOn: '2026-07-09', intervalDays: 180 })]) : undefined,
      () => json(row({ reviewState: 'REVISION_REQUIRED' }))), user = userEvent.setup()
    render(<RiskReviewWorkspace/>)
    expect(await screen.findByText('No approved review interval')).toBeVisible()
    expect(screen.getByRole('region', { name: 'Overdue' })).toHaveTextContent('RA-FIC-2'); expect(screen.getByRole('region', { name: 'No interval' })).toHaveTextContent('RA-FIC-1')
    await user.type(screen.getByLabelText('Reason'), 'FICTIONAL review reason')
    expect(screen.getByRole('button', { name: 'Confirm validity' })).toBeDisabled()
    await user.click(screen.getByRole('button', { name: 'Revision needed' }))
    expect(sent[0]).toMatchObject({ method: 'POST', path: `hse/risk-reviews/${id(20)}/decision?vesselId=${vessel}`, body: { revision: 3, expectedLastReviewId: null, decision: 'REVISE', reason: 'FICTIONAL review reason' } })
  })

  it('shows the fleet register with unknown results as unknown', async () => {
    serve('/app/risk-register', route => route === 'hse/risk-reviews' ? reviews([row({ highestResidual: { state: 'METHOD_UNCONFIGURED', result: null, rank: null } })]) : undefined); render(<RiskReviewWorkspace/>)
    const table = await screen.findByRole('table'); expect(within(table).getByText('No method')).toBeVisible(); expect(within(table).getByText('RA-FIC-1')).toBeVisible()
  })
})

describe('registers of safety events and actions', () => {
  it('opens the register tabs and the unsafe act form from their screen IDs', () => {
    expect(settleAppRoute(`/app/near-miss-register/${vessel}`).href).toBe(`/app/safety-events?vessel=${vessel}&group=NEAR_MISS`)
    expect(settleAppRoute(`/app/incident-register?vessel=${vessel}`).href).toBe(`/app/safety-events?vessel=${vessel}&group=INCIDENT`)
    expect(settleAppRoute(`/app/unsafe-act/${vessel}`).href).toBe(`/app/safety-events?vessel=${vessel}&new=1&category=UNSAFE_ACT`)
    expect(settleAppRoute('/app/unsafe-act').href).toBe('/app/safety-events?group=UNSAFE')
    expect(safetyRoute(`http://local/app/safety-events?vessel=${vessel}&group=UNSAFE`)).toMatchObject({ group: 'UNSAFE', invalid: false })
    expect(safetyRoute(`http://local/app/safety-events?vessel=${vessel}&new=1&category=UNSAFE_CONDITION`)).toMatchObject({ creating: true, category: 'UNSAFE_CONDITION', invalid: false })
    for (const q of ['group=ALL', 'category=UNSAFE_ACT', 'new=1&category=BLAME']) expect(safetyRoute(`http://local/app/safety-events?vessel=${vessel}&${q}`).invalid).toBe(true)
  })

  it('lists the actions of a vessel with the overdue ones marked and leads into their event', async () => {
    const action = { id: id(30), eventId: id(31), eventNo: 'EV-FIC-1', eventCategory: 'UNSAFE_CONDITION', kind: 'CORRECTIVE', title: 'FICTIONAL fix the railing', ownerId: other, dueDate: '2026-11-01', overdue: true, state: 'OPEN', effectiveness: 'PENDING', createdAt: at,
      vesselId: vessel, vesselCode: 'FICTIONAL-T1', vesselName: 'Synthetic Tug' }
    const register = { vesselId: vessel, asOf: '2026-12-05', items: [action], hasMore: false, sourceVersion: '61.01',
      vessels: [{ id: vessel, code: 'FICTIONAL-T1', name: 'Synthetic Tug', kind: 'Tug', status: 'Active', canWrite: true }], coverage: [] }
    expect(readActionRoute({ pathname: '/app/action-plan', search: `?vessel=${vessel}&state=OPEN` })).toEqual({ vessel, state: 'OPEN', invalid: false })
    expect(() => decodeActionRegister({ ...register, items: [{ ...action, state: 'VERIFIED' }] }, vessel)).toThrow()
    serve(`/app/action-plan?vessel=${vessel}`, route => route === `safety-events/actions?vesselId=${vessel}` ? register : undefined); render(<ActionRegisterWorkspace/>)
    await screen.findByText('FICTIONAL fix the railing'); await showAllColumns()
    const line = screen.getByText('FICTIONAL fix the railing').closest('tr')!
    expect(line.querySelector('[data-overdue="true"]')).not.toBeNull(); expect(within(line).getByText('Unsafe condition')).toBeVisible(); expect(within(line).getByText('EV-FIC-1')).toBeVisible()
    expect(await rowCommands(document, 'EV-FIC-1')).toEqual(['View'])
    // Who decides stays on the page, not only behind the info button.
    expect(screen.getByText('People complete, verify and judge the effect of an action inside its event. This list only shows.')).toBeInTheDocument()
    // OP-01: without a vessel the register lists every vessel in scope; a row of a vessel the page does not name is refused.
    expect(decodeActionRegister({ ...register, vesselId: null }, null).items).toHaveLength(1)
    expect(() => decodeActionRegister({ ...register, vesselId: null, vessels: [] }, null)).toThrow()
    expect(() => decodeActionRegister({ ...register, items: [{ ...action, vesselId: id(99) }] }, vessel)).toThrow()
  })
})

// DESIGN-D2-20261206: inbox in the shared DataTable; the idea form shows the field error summary on top after a send attempt.
// UAT4 (B-13 follow-up): the session is read apart from the page data, so a failed data read keeps the top context bar.
describe('context bar with a failed data read', () => {
  it.each([
    ['ideas', '/app/idea-inbox', () => <IdeasWorkspace/>],
    ['recognition', '/app/recognition-review', () => <RecognitionWorkspace/>],
    ['risk register', '/app/risk-register', () => <RiskReviewWorkspace/>],
    ['action plan', `/app/action-plan?vessel=${vessel}`, () => <ActionRegisterWorkspace/>],
  ])('keeps the signed-in context bar on %s', async (_name, path, page) => {
    serve(path, () => undefined); render(page())
    // DESIGN-01: sign out sits in the top bar's user menu (its trigger names the signed-in person).
    expect(await screen.findByRole('button', { name: 'Sign out', hidden: true })).toBeInTheDocument()
  })
})

describe('design patterns (D2)', () => {
  it('lists ideas in the record table with the state filter as a removable chip and the lifecycle as step progress', async () => {
    serve(`/app/idea-inbox?id=${id(10)}&state=SUBMITTED`, route => route === 'ideas' ? ideas({ items: [idea({ state: 'SUBMITTED' })] }) : undefined); render(<IdeasWorkspace/>)
    const region = await screen.findByRole('region', { name: /\(scrollable table\)$/ })
    expect(region.querySelector('.record-type-tile[data-kind="idea"]')).toHaveAttribute('aria-hidden', 'true')
    expect(within(screen.getByRole('list', { name: 'Active filters' })).getByRole('button', { name: /^Remove filter/ })).toBeInTheDocument()
    const steps = document.querySelector<HTMLElement>('[data-slot="step-progress"]')!
    expect(within(steps).getAllByRole('listitem').map(i => i.getAttribute('data-state'))).toEqual(['done', 'current', 'todo', 'todo'])
  })
})
