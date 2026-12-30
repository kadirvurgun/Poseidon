import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { decodeInbox, decodeNomination, decodeRecommendation, decodeRecognition } from './follow-up-api'
import { day } from './FollowUpPageParts'
import { readRecognitionRoute, RecognitionWorkspace } from './RecognitionWorkspace'
import { rowCommands } from './grid-test-helpers'
import { readListState } from './operation-record-route'
import { readRecommendationRoute, RecommendationInboxWorkspace } from './RecommendationInboxWorkspace'
import { regulatoryScreens } from './regulatory-screens-api'
import { readTrialRoute, RuleTrialWorkspace } from './RuleTrialWorkspace'
import { techActor, techTenant, techVessel as vessel } from './technical-records-test-fixtures'

// SCREENS-REMAINING-B. Synthetic FICTIONAL data only.
const id = (n: number) => `88888888-8888-4888-8888-${String(n).padStart(12, '0')}`, at = '2026-12-04T08:00:00Z', owner = id(1), why = 'FICTIONAL recorded reason'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
type Sent = { method: string; path: string; key: string | null; body: Record<string, unknown> }
function serve(path: string, read: (route: string) => unknown, write: (sent: Sent) => Response) {
  window.history.replaceState(null, '', path); const sent: Sent[] = []
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const target = new URL(url, 'https://synthetic.invalid'), route = target.pathname.replace('/api/v1/', '')
    if (route === 'auth/session') return json({ authenticated: true, canRead: true, actorId: techActor, tenantId: techTenant, csrfToken: 'synthetic-csrf' })
    if (init?.method === 'POST' || init?.method === 'PUT') { const one = { method: init.method, path: route + target.search, key: new Headers(init.headers).get('Idempotency-Key'), body: JSON.parse(String(init.body)) }; sent.push(one); return write(one) }
    const value = read(route); return value === undefined ? json({ code: 'permission_denied' }, 403) : json(value)
  })); return sent
}
beforeEach(async () => { vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true); await changeAppLanguage('en', false) })
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })

const people = [{ id: owner, roles: ['master'] }]
const row = (over = {}) => ({ id: id(10), origin: 'PERSON', title: 'FICTIONAL deck lights', source: null, domain: 'SAFETY', priority: 'NORMAL', state: 'OPEN', disposition: 'NONE', ownerId: null, dueDate: null, resumeOn: null, overdue: false, savedAt: at, vesselId: vessel, vesselCode: 'FIC-1', vesselName: 'FICTIONAL ship', canPlan: true, canCancel: true, ...over })
const source = (state = 'CURRENT') => ({ kind: 'SERVICE_REPORT', id: id(11), revision: 3, reference: 'FICTIONAL-SR-1', state })
const detail = (over = {}, r = {}) => ({ vesselId: vessel, row: row(r), text: 'FICTIONAL check the lights', version: 7, revision: 2, history: [{ revision: 1, state: 'OPEN', reasonCode: 'CREATE', reason: null, disposition: 'NONE', priority: 'NORMAL', ownerId: null, dueDate: null, resumeOn: null, actorId: owner, savedAt: at }],
  people, owners: people, steps: ['BEGIN', 'CANCEL'], canPlan: true, sourceVersion: '17.01:s34', ...over })
const report = { id: id(11), revision: 3, reference: 'FICTIONAL-SR-1', serviceProvider: 'FICTIONAL yard', text: 'FICTIONAL replace the seal' }
const inbox = (over = {}) => ({ schemaVersion: 'recommendation-inbox.v1', vesselId: vessel, asOf: at, items: [row()], offset: 0, limit: 50, hasMore: false, canWrite: true, reportsReadable: true, reports: [report], people, aiOrigin: 'NOT_CONFIGURED',
  vessels: [{ id: vessel, code: 'FIC-1', name: 'FICTIONAL ship', kind: 'Ship', status: 'Active', canWrite: true }], coverage: [], ...over })
const otherVessel = id(40), fleetVessels = [{ id: vessel, code: 'FIC-1', name: 'FICTIONAL ship', kind: 'Ship', status: 'Active', canWrite: true }, { id: otherVessel, code: 'FIC-2', name: 'FICTIONAL tug', kind: 'Tug', status: 'Active', canWrite: true }]

describe('recommendation-inbox', () => {
  const show = (record: unknown, list = inbox(), write: (s: Sent) => Response = () => json(record), path = `/app/recommendation-inbox/${vessel}?id=${id(10)}`) => {
    const sent = serve(path, route => route === 'recommendation-inbox' ? list : route.startsWith('recommendation-reviews/') ? record : undefined, write); render(<RecommendationInboxWorkspace/>); return sent }

  it('refuses another address and an answer that hides its source or claims a machine origin', () => {
    expect(readRecommendationRoute({ pathname: `/app/recommendation-inbox/${vessel}`, search: `?id=${id(10)}` })).toEqual({ vessel, id: id(10), invalid: false })
    for (const [pathname, search] of [['/app/recommendation-inbox/x', ''], ['/app/recommendation-inbox', `?id=${id(10)}`], [`/app/recommendation-inbox/${vessel}`, '?token=1'], [`/app/recommendation-inbox/${vessel}`, '?mode=edit']]) expect(readRecommendationRoute({ pathname, search }).invalid).toBe(true)
    expect(decodeInbox(inbox(), vessel).items).toHaveLength(1)
    for (const over of [{ aiOrigin: 'ENABLED' }, { vesselId: id(2) }, { reportsReadable: false }, { items: [row({ origin: 'AI' })] }, { items: [row({ source: source() })] }, { items: [row({ disposition: 'ACKNOWLEDGED' })] }, { score: 1 }]) expect(() => decodeInbox(inbox(over), vessel)).toThrow()
    const stale = { origin: 'SERVICE_REPORT', title: null, source: source('STALE') }
    expect(decodeRecommendation(detail({ text: null, canPlan: false, steps: ['CANCEL'] }, stale), vessel).row.source?.state).toBe('STALE')
    for (const over of [{}, { text: null }, { text: null, canPlan: false }]) expect(() => decodeRecommendation(detail(over, stale), vessel)).toThrow()
    expect(() => decodeRecommendation(detail({}, { vesselId: otherVessel }), vessel)).toThrow()
  })

  it('OP-06: decodes the all-vessel inbox and refuses a row of a vessel it does not name or reports without a vessel', () => {
    const all = (over = {}) => inbox({ vesselId: null, reports: [], vessels: fleetVessels, items: [row(), row({ id: id(12), vesselId: otherVessel, vesselCode: 'FIC-2', vesselName: 'FICTIONAL tug' })], ...over })
    expect(decodeInbox(all(), null).items.map(i => i.vesselId)).toEqual([vessel, otherVessel])
    expect(() => decodeInbox(all({ vessels: fleetVessels.slice(0, 1) }), null)).toThrow()
    expect(() => decodeInbox(all({ reports: [report] }), null)).toThrow()
    expect(() => decodeInbox(all(), vessel)).toThrow()
    expect(() => decodeInbox(inbox({ items: [row({ vesselId: otherVessel })] }), vessel)).toThrow()
    expect(readRecommendationRoute({ pathname: '/app/recommendation-inbox', search: '?sort=due&dir=asc' })).toEqual({ vessel: null, id: null, invalid: false, list: readListState(new URLSearchParams('sort=due&dir=asc')) })
    expect(readRecommendationRoute({ pathname: `/app/recommendation-inbox/${vessel}`, search: '?new=1' })).toEqual({ vessel, id: null, invalid: false, create: true })
    expect(readRecommendationRoute({ pathname: '/app/recommendation-inbox', search: '?new=1' }).invalid).toBe(true)
  })

  it('OP-06: opens on the follow-ups of every vessel with a vessel column, and a row opens its vessel record', async () => {
    const reads: string[] = [], user = userEvent.setup()
    const all = inbox({ vesselId: null, reports: [], vessels: fleetVessels, items: [row(), row({ id: id(12), title: 'FICTIONAL tug fender', vesselId: otherVessel, vesselCode: 'FIC-2', vesselName: 'FICTIONAL tug' })] })
    serve('/app/recommendation-inbox', route => { reads.push(route); return route === 'recommendation-inbox' ? all : route.startsWith('recommendation-reviews/') ? detail({}, { id: id(12), vesselId: otherVessel, vesselCode: 'FIC-2', vesselName: 'FICTIONAL tug' }) : undefined }, () => json({}))
    render(<RecommendationInboxWorkspace/>)
    expect(await screen.findByRole('cell', { name: /FIC-2 · FICTIONAL tug/ })).toBeVisible(); expect(screen.getByRole('cell', { name: /FIC-1 · FICTIONAL ship/ })).toBeVisible()
    expect(screen.getByRole('columnheader', { name: /Vessel/ })).toBeVisible()
    expect(reads).not.toContain('vessels')
    await user.dblClick(screen.getByText('FICTIONAL tug fender'))
    await waitFor(() => expect(window.location.pathname + window.location.search).toBe(`/app/recommendation-inbox/${otherVessel}?id=${id(12)}&list=all`))
  })

  it('follows a report recommendation only with an area and a priority that a person chose, and copies no text', async () => {
    const sent = show(detail(), inbox(), () => json(detail({}, { origin: 'SERVICE_REPORT', title: null, source: source() })), `/app/recommendation-inbox/${vessel}`), user = userEvent.setup()
    const item = (await screen.findByText('FICTIONAL replace the seal')).closest('li')!
    // UAT-QA-031: the standing statement is in the About note of the page, not a visible note or warning.
    expect(document.querySelector('[data-slot="about-note"]')).toHaveTextContent('Following up approves nothing and starts no work. No AI model is approved.')
    await user.click(within(item).getByRole('button', { name: /Follow up/ })); expect(within(item).getByRole('button', { name: 'Follow up' })).toBeDisabled()
    await user.selectOptions(within(item).getByLabelText('Area'), 'TECHNICAL'); await user.selectOptions(within(item).getByLabelText('Priority'), 'HIGH'); await user.click(within(item).getByRole('button', { name: 'Follow up' }))
    expect(sent).toHaveLength(1); expect(sent[0]).toMatchObject({ method: 'POST', path: `recommendation-reviews?vesselId=${vessel}`, body: { origin: 'SERVICE_REPORT', sourceId: id(11), sourceRevision: 3, title: null, text: null, domain: 'TECHNICAL', priority: 'HIGH' } }); expect(sent[0].key).toBeTruthy()
  })

  it('plans with a reason and closes only with a result and a reason', async () => {
    const sent = show(detail({ steps: ['CLOSE', 'DEFER'] }, { state: 'IN_REVIEW', ownerId: owner }), inbox(), undefined, `/app/recommendation-inbox/${vessel}?id=${id(10)}&mode=edit`), user = userEvent.setup()
    const plan = await screen.findByRole('group', { name: 'Owner, priority and date' })
    expect(within(plan).getByRole('button', { name: 'Save' })).toBeDisabled()
    await user.type(within(plan).getByRole('textbox'), why); await user.click(within(plan).getByRole('button', { name: 'Save' }))
    expect(sent[0]).toMatchObject({ path: `recommendation-reviews/${id(10)}/plan?vesselId=${vessel}`, body: { expectedVersion: 7, ownerId: owner, priority: 'NORMAL', dueDate: null, reason: why } })
    // A saved plan returns to the read-only record; its next steps stay there.
    await waitFor(() => expect(window.location.search).toBe(`?id=${id(10)}`)); expect(screen.queryByRole('group', { name: 'Owner, priority and date' })).toBeNull()
    const next = await screen.findByRole('group', { name: 'Next step' })
    await user.click(within(next).getByRole('button', { name: 'Close' })); await user.type(within(next).getByRole('textbox'), why); const close = within(next).getByRole('button', { name: 'Save: Close' }); expect(close).toBeDisabled()
    await user.selectOptions(within(next).getByLabelText('Result'), 'DISMISSED'); await user.click(close)
    expect(sent[1].body).toEqual({ expectedVersion: 7, step: 'CLOSE', reason: why, disposition: 'DISMISSED', resumeOn: null })
  })

  it('says in words who must act and repeats the same command after a lost answer', async () => {
    let lost = true
    const sent = show(detail({ steps: ['BEGIN'] }, { ownerId: owner }), inbox(), () => { if (lost) { lost = false; throw new TypeError('network') } return json({ code: 'recommendation_owner_only' }, 403) }), user = userEvent.setup()
    await user.click(await screen.findByRole('button', { name: 'Start the review' })); await user.click(screen.getByRole('button', { name: 'Save: Start the review' }))
    await user.click(await screen.findByRole('button', { name: 'Retry' })); expect(await screen.findByText('Only the owner can take this step.')).toBeVisible()
    expect(sent).toHaveLength(2); expect(sent[1].key).toBe(sent[0].key); expect(sent[1].body).toEqual(sent[0].body); expect(screen.queryByRole('button', { name: 'Retry' })).toBeNull()
  })

  it('names the withheld report list and offers nothing without the write right', async () => {
    show(detail({ text: null, canPlan: false, steps: [], owners: [] }, { origin: 'SERVICE_REPORT', title: null, source: source('STALE') }), inbox({ canWrite: false, reportsReadable: false, reports: [] }))
    expect(await screen.findByText(/The service report has changed/)).toBeVisible()
    expect(screen.queryByRole('button', { name: 'Record a recommendation' })).toBeNull(); expect(document.querySelector('fieldset')).toBeNull(); expect(screen.queryByRole('button', { name: 'Edit' })).toBeNull()
  })

  it('shows the same grid for the chosen vessel with the row actions the server allows', async () => {
    show(detail(), inbox({ items: [row(), row({ id: id(13), title: 'FICTIONAL finished', state: 'CLOSED', disposition: 'ACKNOWLEDGED', canPlan: false, canCancel: false })], reportsReadable: false, reports: [] }), undefined, `/app/recommendation-inbox/${vessel}`)
    expect(await screen.findByText(/You do not have permission to read service reports/)).toBeVisible()
    expect(await rowCommands(document, 'FICTIONAL finished')).toEqual(['View']); expect(await rowCommands(document, 'FICTIONAL deck lights')).toEqual(['View', 'Edit', 'Cancel the follow-up'])
  })
})

const company = { id: id(20), code: 'FICTIONAL-C1', name: 'Synthetic Company' }, entries = [{ revision: 1, state: 'DRAFT', reasonCode: 'CREATE', reason: null, actorId: owner, savedAt: at }]
const program = (over = {}) => ({ id: id(21), company, code: 'FICTIONAL-P1', content: { name: 'FICTIONAL programme', periodStart: '2026-01-01', periodEnd: '2026-12-31', criteria: ['FICTIONAL one', 'FICTIONAL two'] }, state: 'PUBLISHED', revision: 3, version: 5, missing: [], history: entries, canEdit: false, canSubmit: false, canDecide: false, canClose: false, ...over })
const nomination = (over = {}) => ({ id: id(22), programId: id(21), programCode: 'FICTIONAL-P1', criteria: ['FICTIONAL one', 'FICTIONAL two'], nomineeId: owner, nominatorId: id(3), content: { contributionType: 'MENTORING', impactCategory: 'MENTOR', title: 'FICTIONAL title', description: 'FICTIONAL text', occurredOn: '2026-06-01', evidenceReference: 'FICTIONAL-DOC' },
  state: 'IN_REVIEW', revision: 2, version: 9, missing: [], aiImpact: 'NOT_AVAILABLE', suggestedPoints: 'NOT_AVAILABLE', assessment: [], history: entries, canEdit: false, canSubmit: false, canDecide: true, canWithdraw: false, ...over })
const recognition = (over = {}) => ({ schemaVersion: 'recognition.v1', mode: 'RECOGNITION_ONLY', programs: [program()], nominations: [nomination()], moreNominations: false, companies: [company], people: [...people, { id: techActor, roles: ['dpa'] }], canNominate: true, canReview: true, canManage: false, canPublish: false, ...over })

describe('recognition-review', () => {
  const show = (data: unknown, write: (s: Sent) => Response = () => json(nomination()), path = '/app/recognition-review?id=' + id(22)) => { const sent = serve(path, route => route === 'recognition' ? data : undefined, write); render(<RecognitionWorkspace/>); return sent }

  it('refuses points, a machine assessment, a count and an undecided answer', () => {
    expect(readRecognitionRoute({ pathname: '/app/recognition-review', search: '?vessel=' + vessel }).invalid).toBe(true); expect(decodeRecognition(recognition()).nominations).toHaveLength(1)
    for (const over of [{ mode: 'POINTS' }, { total: 3 }, { nominations: [nomination({ suggestedPoints: '10' })] }, { nominations: [nomination({ aiImpact: 'HIGH' })] }]) expect(() => decodeRecognition(recognition(over))).toThrow()
    expect(() => decodeNomination(nomination({ state: 'APPROVED' }))).toThrow(); expect(() => decodeNomination(nomination({ assessment: ['MET', 'MET'] }))).toThrow(); expect(() => decodeNomination(nomination({ nominatorId: owner }))).toThrow()
    expect(decodeNomination(nomination({ state: 'APPROVED', assessment: ['MET', 'NOT_MET'] })).state).toBe('APPROVED')
  })

  it('decides only after every criterion, a reason and the conflict statement', async () => {
    const sent = show(recognition()), user = userEvent.setup(), approve = await screen.findByRole('button', { name: 'Approve' })
    await user.type(screen.getByLabelText(/^Reason/), why); await user.selectOptions(screen.getByLabelText('FICTIONAL one'), 'MET'); await user.click(screen.getByRole('checkbox')); expect(approve).toBeDisabled()
    await user.selectOptions(screen.getByLabelText('FICTIONAL two'), 'NOT_MET'); await user.click(approve)
    expect(sent[0]).toMatchObject({ method: 'POST', path: `recognition/nominations/${id(22)}/decision`, body: { expectedVersion: 9, decision: 'APPROVE', reason: why, assessment: ['MET', 'NOT_MET'], noConflict: true } })
    expect(document.querySelector('[data-state="NOT_AVAILABLE"]')).toHaveTextContent('Not available')
  })

  it('never offers the writer as the nominated person and sends an incomplete draft without invented values', async () => {
    const sent = show(recognition({ nominations: [], canReview: false }), () => json(nomination()), '/app/recognition-review'), user = userEvent.setup()
    await user.click(await screen.findByRole('button', { name: 'New nomination' })); const nominee = screen.getByLabelText(/Nominated person/)
    expect([...nominee.querySelectorAll('option')].map(o => o.value)).toEqual(['', owner])
    await user.selectOptions(nominee, owner); await user.click(screen.getByRole('button', { name: 'Save draft' }))
    expect(sent[0]).toMatchObject({ method: 'PUT', body: { expectedVersion: 0, programId: id(21), nomineeId: owner, content: { contributionType: null, impactCategory: null, title: null, description: null, occurredOn: null, evidenceReference: null } } })
  })

  it('shows no number of nominations and no action that the server did not allow', async () => {
    show(recognition({ nominations: [], canNominate: false, canReview: false }), undefined, '/app/recognition-review')
    expect(await screen.findByText('There is no nomination that you may see.')).toBeVisible(); expect(screen.getByRole('heading', { name: 'Nominations' })).toBeVisible()
    for (const name of ['New nomination', 'New programme', 'Approve']) expect(screen.queryByRole('button', { name })).toBeNull()
  })
})

const ruleId = id(30), screenId = 'applicability-rule-builder' as const, hash = 'A'.repeat(64)
const rule = (over = {}) => ({ id: ruleId, revision: 1, state: 'READABLE', titleTr: null, titleEn: 'FICTIONAL rule', label: null, reviewStatus: 'BLOCKED_SOURCE_ADMISSION', qualification: null, effectiveFrom: '2027-06-01', effectiveTo: null, exampleOnly: true, scope: [], criteria: [{ path: 'all.0', field: 'vessel.gt', operator: 'GTE', value: '500' }], result: 'APPLICABLE', savedAt: at, href: null, ...over })
const rules = { contractVersion: 'regulatory-screen.v1', screenId, asOf: at, family: regulatoryScreens[screenId].family ?? null, vesselId: null, sourceId: null, vessels: [{ id: vessel, code: 'FIC-1', name: 'FICTIONAL ship', kind: 'Ship' }], truncated: false, assessment: { state: 'VESSEL_NOT_SELECTED', evaluatedAt: null, blockers: [], href: null },
  profile: null, summary: null, coverage: null, plan: null, schema: null, requirements: null, sources: null, changes: null, impact: null, radar: null, reasons: null, controls: null, gates: null, ruleRowsWithheld: false, rules: { items: [rule()], offset: 0, limit: 25, hasMore: false } }
const factTypes: Record<string, number> = { 'context.mode': 0, evaluationDate: 2, 'vessel.flag': 0, 'vessel.type': 0, 'vessel.gt': 1, 'vessel.mainPropulsionKw': 1, 'vessel.buildDate': 2, 'vessel.contractForConstructionDate': 2, 'vessel.classSociety': 0, 'vessel.tradingArea': 0, 'vessel.operatingArea': 0, 'operation.jobType': 0, 'operation.profile': 0,
  'operation.serviceContext': 0, 'cargo.packagedDangerousGoods': 3, 'cargo.type': 0, 'equipment.towingWinchFitted': 3, 'class.rulePack.IACS_M79': 3, 'regulatory.ismApplicable': 3, 'regulatory.msmdVerified': 3, 'crew.requiredRoleEligible': 3, 'evidence.sourceVerified': 3, 'source.lifecycle': 0, 'voyage.euPortCall': 3 }
const facts = Object.fromEntries(Object.entries(factTypes).map(([key, type]) => [key, { type, knowledge: 'Missing', value: null, provenance: 'FICTIONAL', revision: '1', observedAt: null, freshUntil: null, authoritativeEmpty: false }]))
const evaluation = (result: string, asOf: string, over = {}) => ({ id: id(31), vesselId: vessel, savedAt: at, asOf, adapterVersion: 'controlled-input-catalog-v2', profileRevision: null, snapshotHash: hash, snapshot: { adapterVersion: 'controlled-input-catalog-v2', vesselId: vessel, vesselVersion: 1, profileRevision: null, asOf, facts }, ruleSetHash: hash,
  results: [{ ruleId, revision: 1, hash, sourceId: null, sourceRevision: null, requirementId: null, requirementRevision: null, prediction: { result, currentResult: 'REVIEW_REQUIRED', authoritative: false, lifecycle: 'DRAFT', predictedActivations: [], blockers: [],
    reason: { path: '$', truth: 0, reason: 'FACT_UNKNOWN', field: 'vessel.gt', operator: 'GTE', children: [], reviewRequired: true } } }], conflicts: [], preview: true, authoritative: false, currentResult: 'REVIEW_REQUIRED', simulation: true, ...over })

describe('future-regulation-sandbox', () => {
  const show = (write: (s: Sent) => Response) => { const sent = serve(`/app/future-regulation-sandbox/${vessel}`, route => route === 'regulatory-screens/' + screenId ? rules : undefined, write); render(<RuleTrialWorkspace/>); return sent }
  const ask = async (user: ReturnType<typeof userEvent.setup>) => { await user.click(await screen.findByRole('checkbox', { name: 'FICTIONAL rule' })); const run = screen.getByRole('button', { name: /Compare today/ }); expect(run).toBeDisabled(); await user.type(screen.getByLabelText('Later date'), day(365)); await user.click(run) }

  it('compares today with the later date, only through the simulation, and names the missing fact', async () => {
    const sent = show(s => json(evaluation(s.body.asOf === null ? 'NOT_CURRENT' : 'REVIEW_REQUIRED', s.body.asOf === null ? at : String(s.body.asOf)))), user = userEvent.setup(); await ask(user)
    const result = await screen.findByTestId('trial-result'); expect(result.querySelector('[data-differs="true"]')).toHaveTextContent('Different from today'); expect(result).toHaveTextContent('Not in force on this date'); expect(result).toHaveTextContent('vessel.gt')
    expect(sent.map(s => [s.path, s.body.asOf])).toEqual([['applicability/simulate', null], ['applicability/simulate', `${day(365)}T00:00:00Z`]]); expect(sent[0].key).not.toBe(sent[1].key)
    // Another question removes the old answer.
    await user.click(screen.getByRole('checkbox', { name: 'FICTIONAL rule' })); expect(screen.queryByTestId('trial-result')).toBeNull()
  })

  it('shows no result for another vessel or other rules', async () => {
    show(s => json(evaluation('APPLICABLE', s.body.asOf === null ? at : String(s.body.asOf), { results: [] }))); await ask(userEvent.setup())
    await waitFor(() => expect(document.querySelector('[data-issue="error"]')).toBeVisible()); expect(screen.queryByTestId('trial-result')).toBeNull()
    expect(readTrialRoute({ pathname: '/app/future-regulation-sandbox/x', search: '' }).invalid).toBe(true); expect(readTrialRoute({ pathname: '/app/future-regulation-sandbox', search: '?date=2027-01-01' }).invalid).toBe(true)
  })
})
