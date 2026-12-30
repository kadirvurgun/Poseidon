import { fireEvent, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { PermitToWorkWorkspace, authorizationTone, checkTone, readPermitRoute } from './PermitToWorkWorkspace'
import { decodePermit, decodePermitPage, emptyPermit, hazardsFromRisk, parseReading, permitFieldErrors } from './permit-api'
import { techActor, techTenant, techVessel } from './technical-records-test-fixtures'

// PTW (50.01 Rev3 N19-N39, PF01-PF05). Synthetic FICTIONAL data only.
const id = (n: number) => `66666666-6666-4666-8666-${String(n).padStart(12, '0')}`
const permitId = id(1), at = '2026-12-05T08:00:00Z', hash = 'B'.repeat(64)
const ok = (key: string) => ({ key, state: 'OK', reasons: [] })
const gateOpen = ['application', 'work_type', 'risk_assessment', 'hazards', 'isolation', 'gas', 'window', 'simops', 'independence'].map(ok)
const noSimops = { conflicts: [], hash: 'C'.repeat(64), reviewed: false, stale: false, review: null, history: [], canCreate: false }
const content = { ...emptyPermit(), workType: 'HOT_WORK', title: 'FICTIONAL welding', location: 'FICTIONAL engine room', workScope: 'FICTIONAL bracket', plannedFrom: '2026-12-05T07:00:00Z',
  plannedTo: '2026-12-05T18:00:00Z', riskAssessmentId: id(50), team: [{ actorId: id(60), role: 'PERFORMER' }, { actorId: id(61), role: 'SUPERVISOR' }], isolationRequired: 'YES', gasTestRequired: 'YES',
  hazards: [{ id: id(70), description: 'FICTIONAL fire', sourceHazardId: null, controls: [{ id: id(71), description: 'FICTIONAL fire watch', required: true, confirmation: 'YES' }] }] }
const permit = (over: Record<string, unknown> = {}) => ({ id: permitId, vesselId: techVessel, vesselCode: 'FICTIONAL-V1', vesselName: 'Synthetic Ship', permitNo: 'FICTIONAL-PTW-1', revision: 4, version: 9,
  state: 'SUBMITTED', stage: 'APPROVAL', authorization: 'UNCONFIRMED', authorizationReasons: ['permit_not_issued'], expired: false, content, hash, team: [], risk: null, isolations: [], gasReadings: [],
  gasLimits: { o2Min: 19.5, o2Max: 23.5, lelMax: 1, h2sMax: 1, coMax: 25, retestMinutes: 120, ruleRevision: 2 }, gate: gateOpen, simops: noSimops, missing: [], handback: null, submittedByYou: false, approvedByYou: false,
  handbackByYou: false, events: [{ revision: 4, action: 'SUBMIT', state: 'SUBMITTED', reason: null, actorIsYou: false, recordedAt: at }], canEdit: false, canIsolate: false, canVerifyIsolation: false,
  canRecordGas: true, actions: ['APPROVE', 'RETURN', 'REJECT'], provenance: 'UserDeclaredUnverified', savedAt: at, evaluatedAt: at, sourceVersion: '50.01-Rev3', equipment: [], ...over })
const options = { vesselId: techVessel, canWrite: true, canApprove: true, canVerifyIsolation: true, canRecordGas: true, canClose: true, workTypeRule: 'APPROVED',
  workTypes: [{ code: 'HOT_WORK', label: 'FICTIONAL hot work' }], riskAssessments: [{ id: id(50), assessmentNo: 'FICTIONAL-RA-1', title: 'FICTIONAL RA', state: 'APPROVED',
    hazards: [{ id: id(80), description: 'FICTIONAL sparks', controls: [{ id: id(81), description: 'FICTIONAL screen', required: true }] }] }], people: [], gasLimits: null, sourceVersion: '50.01-Rev3',
  equipment: [{ id: id(90), code: 'FICTIONAL-PUMP-2', name: 'FICTIONAL pump 2', level: 'Equipment', available: true }], equipmentReadable: true, simopsRights: [] }
const page = { items: [{ id: permitId, vesselId: techVessel, vesselCode: 'FICTIONAL-V1', vesselName: 'Synthetic Ship', permitNo: 'FICTIONAL-PTW-1', title: 'FICTIONAL welding', workType: 'HOT_WORK',
  location: 'FICTIONAL engine room', plannedFrom: at, plannedTo: at, state: 'SUBMITTED', stage: 'APPROVAL', authorization: 'UNCONFIRMED', expired: false, savedAt: at,
  simopsConflicts: 0, simopsState: 'OK', canEdit: true, canCancel: true }],
  offset: 0, limit: 25, hasMore: false, stages: ['APPLICATION', 'APPROVAL'], workTypes: [{ code: 'HOT_WORK', label: 'FICTIONAL hot work' }], vessels: [{ id: techVessel, code: 'FICTIONAL-V1', name: 'Synthetic Ship', canWrite: true, status: 'Active' }],
  coverage: ['GasLimitsRuleNotApproved'], evaluatedAt: at }

const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status })
function open(path: string, record: unknown, write: (body: Record<string, unknown>) => Response = () => json(record), register: unknown = page) {
  window.history.replaceState(null, '', path)
  const fetch = vi.fn(async (url: string, init?: RequestInit) => {
    const route = new URL(url, 'https://synthetic.invalid').pathname.replace('/api/v1/', '')
    if (route === 'auth/session') return json({ authenticated: true, canRead: true, actorId: techActor, tenantId: techTenant, csrfToken: 'synthetic-csrf' })
    if (init?.method === 'POST' || init?.method === 'PUT') return write(JSON.parse(String(init.body)) as Record<string, unknown>)
    return route === 'hse/permits' ? json(register) : route === 'hse/permits/options' ? json(options) : route === 'hse/permits/' + permitId ? json(record) : json({ code: 'permission_denied' }, 403)
  })
  vi.stubGlobal('fetch', fetch)
  render(<PermitToWorkWorkspace/>)
  return () => fetch.mock.calls.filter(([, init]) => init?.method === 'POST' || init?.method === 'PUT').map(([url, init]) => ({ url: String(url), body: JSON.parse(String(init!.body)) as Record<string, unknown> }))
}
beforeEach(async () => { vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true); await changeAppLanguage('en', false) })
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })

describe('contract and helpers', () => {
  it('reads the seven routes and refuses foreign parameters', () => {
    expect(readPermitRoute({ pathname: '/app/ptw-gas-check', search: `?vessel=${techVessel}&permit=${permitId}` })).toMatchObject({ screen: 'ptw-gas-check', vessel: techVessel, permit: permitId, invalid: false })
    expect(readPermitRoute({ pathname: '/app/ptw-center', search: '?stage=APPROVAL&workType=HOT_WORK' })).toMatchObject({ stage: 'APPROVAL', workType: 'HOT_WORK', invalid: false })
    expect(readPermitRoute({ pathname: '/app/ptw-approval', search: `?permit=${permitId}` }).invalid).toBe(true)
    expect(readPermitRoute({ pathname: '/app/ptw-approval', search: '?tenant=x' }).invalid).toBe(true)
    expect(readPermitRoute({ pathname: '/app/ptw-isolation', search: '?stage=ACTIVE' }).invalid).toBe(true)
  })
  it('never accepts a VALID authorization outside ACTIVE or an approval step on another state', () => {
    expect(decodePermit(permit(), techVessel, permitId).state).toBe('SUBMITTED')
    expect(() => decodePermit(permit({ authorization: 'VALID' }), techVessel)).toThrow()
    expect(decodePermit(permit({ state: 'ACTIVE', stage: 'ACTIVE', authorization: 'VALID', actions: [] }), techVessel).authorization).toBe('VALID')
    expect(() => decodePermit(permit({ state: 'DRAFT', actions: ['APPROVE'] }), techVessel)).toThrow()
    expect(() => decodePermit(permit({ gate: [{ key: 'gas', state: 'READY', reasons: [] }] }), techVessel)).toThrow()
    expect(() => decodePermit(permit(), techTenant)).toThrow()
    expect(() => decodePermitPage({ ...page, items: [{ ...page.items[0], authorization: 'VALID' }] })).toThrow()
  })
  it('keeps unknown apart from success in every tone', () => {
    expect(authorizationTone('UNCONFIRMED')).toBe('unknown'); expect(checkTone('UNKNOWN')).toBe('unknown'); expect(authorizationTone('VALID')).toBe('success'); expect(checkTone('BLOCKED')).toBe('danger')
  })
  it('takes hazards over unconfirmed, names field errors and keeps an empty reading unmeasured', () => {
    const [h] = hazardsFromRisk(options.riskAssessments[0])
    expect(h.sourceHazardId).toBe(id(80)); expect(h.controls[0].confirmation).toBeNull()
    expect(permitFieldErrors({ ...emptyPermit(), plannedFrom: '2026-12-05T10:00:00Z', plannedTo: '2026-12-05T09:00:00Z' })).toEqual({ planned_to: ['window_order'] })
    expect(parseReading('')).toBeNull(); expect(parseReading('20,9')).toBe(20.9); expect(parseReading('1.234')).toBe('invalid')
  })
})

describe('screens', () => {
  it('register lists permits with stage and authorization, and names the missing company rule', async () => {
    open('/app/ptw-center', permit())
    // UAT-QA-031: the standing explanation is in the list header's closed About note: in the document, not in sight until opened.
    const about = await screen.findByText('People decide every permit. This page grants no legal permit and activates none by itself.')
    expect(about.closest('details')).not.toBeNull(); expect(about.closest('details')).not.toHaveAttribute('open')
    expect(await screen.findByText('FICTIONAL-PTW-1')).toBeInTheDocument()
    expect(screen.getByText('FICTIONAL-V1 · Synthetic Ship', { selector: 'td *, td' })).toBeInTheDocument()
    expect(screen.getByText('The company has not approved gas limits yet.')).toBeInTheDocument()
    expect(document.querySelector('[data-authorization="UNCONFIRMED"]')).toHaveTextContent('Not in force')
  })
  it('approval opens only with every prerequisite and sends the human decision with its reason', async () => {
    const writes = open(`/app/ptw-approval?vessel=${techVessel}&permit=${permitId}`, permit()), user = userEvent.setup()
    const approve = await screen.findByRole('button', { name: 'Approve the permit' })
    expect(approve).toBeDisabled()
    await user.type(screen.getByLabelText(/^Reason and measures/), 'FICTIONAL all checks seen on site')
    expect(approve).toBeEnabled(); await user.click(approve)
    expect(writes()[0].url).toContain(`hse/permits/${permitId}/steps?vesselId=${techVessel}`)
    expect(writes()[0].body).toEqual({ expectedVersion: 9, contentHash: hash, action: 'APPROVE', reason: 'FICTIONAL all checks seen on site', handback: null })
  })
  it('keeps the approval closed and lists why when a prerequisite is unknown', async () => {
    const gate = gateOpen.map(g => g.key === 'gas' ? { key: 'gas', state: 'UNKNOWN', reasons: ['gas_limits_rule_missing'] } : g)
    open(`/app/ptw-approval?vessel=${techVessel}&permit=${permitId}`, permit({ gate })); const user = userEvent.setup()
    const approve = await screen.findByRole('button', { name: 'Approve the permit' })
    await user.type(screen.getByLabelText(/^Reason and measures/), 'FICTIONAL reason for approval')
    expect(approve).toBeDisabled()
    expect(within(screen.getByTestId('approve-blocked')).getByText(/No approved company gas limits/)).toBeInTheDocument()
    expect(document.querySelector('[data-check="gas"][data-state="UNKNOWN"]')).toHaveTextContent('Unknown')
  })
  it('gas test sends the values, keeps an empty value unmeasured and warns outside the company limit', async () => {
    const writes = open(`/app/ptw-gas-check?vessel=${techVessel}&permit=${permitId}`, permit({ actions: [] })), user = userEvent.setup()
    await user.type(await screen.findByLabelText('O₂'), '18')
    expect(screen.getByText(/Outside the company limit/)).toBeInTheDocument()
    await user.type(screen.getByLabelText('LEL'), '0'); await user.type(screen.getByLabelText(/^Measuring point/), 'FICTIONAL tank top'); await user.type(screen.getByLabelText(/^Device/), 'FICTIONAL meter')
    await user.click(screen.getByRole('button', { name: 'Save reading' }))
    const body = writes()[0].body
    expect(writes()[0].url).toContain(`hse/permits/${permitId}/gas-readings?vesselId=${techVessel}`)
    expect(body).toMatchObject({ expectedVersion: 9, o2: 18, lel: 0, h2s: null, co: null, location: 'FICTIONAL tank top', device: 'FICTIONAL meter', calibrationDueOn: null })
  })
  it('DESIGN-D6 tablet gas layout: inside the limit is information, never green; unmeasured and unknown limits stay unknown', async () => {
    open(`/app/ptw-gas-check?vessel=${techVessel}&permit=${permitId}`, permit({ actions: [] })); const user = userEvent.setup()
    await user.type(await screen.findByLabelText('O₂'), '20.9'); await user.type(screen.getByLabelText('CO'), '40')
    const tile = (key: string) => document.querySelector(`[data-gas="${key}"]`)!
    expect(document.querySelector('.ptw-gas')).toHaveAttribute('data-layout', 'tablet')
    expect(tile('o2').querySelector('[data-reading]')).toHaveAttribute('data-reading', 'inside')
    expect(tile('o2').querySelector('[data-reading]')).toHaveAttribute('data-tone', 'info')
    expect(tile('co').querySelector('[data-reading]')).toHaveAttribute('data-reading', 'outside')
    expect(tile('h2s').querySelector('[data-reading]')).toHaveAttribute('data-reading', 'missing')
    expect(document.querySelector('.ptw-gas-grid [data-tone="success"]')).toBeNull()
    expect(tile('o2').querySelector('.range-meter')).not.toBeNull()
  })
  it('isolation offers only the server actions and says another person verifies', async () => {
    const writes = open(`/app/ptw-isolation?vessel=${techVessel}&permit=${permitId}`, permit({ actions: [],
      isolations: [{ id: id(90), description: 'FICTIONAL breaker 3', method: 'FICTIONAL lock 12', state: 'APPLIED', appliedByYou: true, appliedAt: at, verifiedByYou: false, verifiedAt: null, removedAt: null, actions: [] },
        { id: id(91), description: 'FICTIONAL valve 7', method: 'FICTIONAL tag 4', state: 'APPLIED', appliedByYou: false, appliedAt: at, verifiedByYou: false, verifiedAt: null, removedAt: null, actions: ['VERIFY'] }] })), user = userEvent.setup()
    expect(await screen.findByText('Another person verifies')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Verify' }))
    expect(writes()[0].body).toEqual({ expectedVersion: 9, pointId: id(91), action: 'VERIFY', description: null, method: null })
  })
  it('application names the server refusal on its field and blocks submission until required data exists', async () => {
    open(`/app/ptw-application?vessel=${techVessel}&permit=${permitId}`, permit({ state: 'DRAFT', stage: 'APPLICATION', canEdit: true, actions: ['CANCEL'], missing: ['location', 'team_supervisor'] }))
    expect(await screen.findByText('Submission is blocked until these are entered:')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Submit' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Save draft' })).toBeEnabled()
  })
})

// DESIGN-06: the submission works on the saved application, so it waits for the save and says so.
describe('unsaved edits and an untouched application', () => {
  it('holds Submit while the application has unsaved edits and sends nothing', async () => {
    const writes = open(`/app/ptw-application?vessel=${techVessel}&permit=${permitId}`, permit({ state: 'DRAFT', stage: 'APPLICATION', canEdit: true, actions: ['SUBMIT', 'CANCEL'] })), user = userEvent.setup()
    const submit = await screen.findByRole('button', { name: 'Submit' }); expect(submit).toBeEnabled(); expect(submit).not.toHaveAttribute('aria-disabled')
    await user.type(document.getElementById('ptw-title')!, ' changed')
    expect(submit).toHaveAttribute('aria-disabled', 'true'); expect(submit).toHaveAccessibleDescription('Save the draft first')
    await user.click(submit); expect(writes()).toHaveLength(0)
  })
  it('greets an untouched application without an error and names the fields only after a refused save', async () => {
    const writes = open(`/app/ptw-application?vessel=${techVessel}`, permit()), user = userEvent.setup()
    const save = await screen.findByRole('button', { name: 'Save draft' }); expect(save).toBeEnabled(); expect(document.querySelector('.field-error, [aria-invalid="true"]')).toBeNull()
    const from = document.getElementById('ptw-planned_from')!, to = document.getElementById('ptw-planned_to')!
    fireEvent.change(from, { target: { value: '2026-12-05T10:00' } }); fireEvent.change(to, { target: { value: '2026-12-05T09:00' } }); expect(document.querySelector('.field-error')).toBeNull()
    await user.click(save); expect(writes()).toHaveLength(0); expect(document.querySelector('.field-error')).not.toBeNull()
  })
})

// DESIGN-D2-20261206: register in the shared DataTable; step progress keeps the open screen and the server stage apart.
describe('design patterns (D2)', () => {
  // UX-OPS-GRID: the register is the standard grid of every vessel; a row opens the record page, edit and cancel have their own address.
  it('opens a permit from the grid to read, with edit and cancel in the title row, and goes back to the same list', async () => {
    const writes = open('/app/ptw-center?stage=APPLICATION&sort=permitNo&dir=asc', permit({ state: 'DRAFT', stage: 'APPLICATION', canEdit: true, actions: ['CANCEL'] })), user = userEvent.setup()
    await user.dblClick(await screen.findByText('FICTIONAL-PTW-1'))
    expect(await screen.findByRole('button', { name: 'Edit' })).toBeEnabled()
    expect(screen.queryByRole('textbox')).toBeNull()
    expect(window.location.search).toContain(`permit=${permitId}`)
    await user.click(screen.getByRole('button', { name: 'Cancel the permit' }))
    const cancel = within(screen.getByRole('region', { name: 'Cancel the permit' })).getByRole('button', { name: 'Cancel the permit' })
    expect(cancel).toBeDisabled()
    await user.type(screen.getByLabelText(/^Reason and measures/), 'FICTIONAL entered twice'); await user.click(cancel)
    expect(writes()[0].body).toEqual({ expectedVersion: 9, contentHash: hash, action: 'CANCEL', reason: 'FICTIONAL entered twice', handback: null })
  })
  it('goes from the record back to the list it was opened from', async () => {
    open('/app/ptw-center?stage=APPROVAL&sort=permitNo&dir=asc', permit()); const user = userEvent.setup()
    await user.dblClick(await screen.findByText('FICTIONAL-PTW-1'))
    await user.click(await screen.findByRole('link', { name: /Back to list/ }))
    expect(await screen.findByRole('button', { name: 'New' })).toBeEnabled()
    expect(window.location.search).toBe('?stage=APPROVAL&sort=permitNo&dir=asc')
  })
  it.each(['ISSUED', 'ACTIVE', 'CLOSED'])('locks a permit in state %s on its record page, even when a step could end it', async state => {
    open(`/app/ptw-center?vessel=${techVessel}&permit=${permitId}`, permit({ state, stage: state === 'ISSUED' ? 'ISSUED' : state, actions: ['CANCEL', 'SUSPEND'] }))
    expect(await screen.findByRole('button', { name: 'Open the current step' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Edit' })).toBeNull()
    expect(screen.queryByRole('button', { name: 'Cancel the permit' })).toBeNull()
  })
  it('lists the permits in the same grid on a step screen without a permit', async () => {
    open(`/app/ptw-gas-check?vessel=${techVessel}`, permit()); const user = userEvent.setup()
    await user.dblClick(await screen.findByText('FICTIONAL-PTW-1'))
    expect(window.location.pathname + window.location.search).toBe(`/app/ptw-gas-check?vessel=${techVessel}&permit=${permitId}`)
  })
  it('marks the record stage as the current step and the open screen as the page, never a later step as done', async () => {
    open(`/app/ptw-gas-check?vessel=${techVessel}&permit=${permitId}`, permit())
    const nav = await screen.findByRole('navigation', { name: /steps/i })
    const items = within(nav).getAllByRole('listitem')
    expect(items.map(i => i.getAttribute('data-state'))).toEqual(['done', 'done', 'done', 'done', 'current', 'todo'])
    expect(items[4]).toHaveAttribute('aria-current', 'step')
    expect(within(items[3]).getByRole('button')).toHaveAttribute('aria-current', 'page')
  })
  // UAT2 T06: a draft that lacks hazards names where they are entered, before submission.
  it('points a draft with no hazards to the hazard step instead of leaving submission circular', async () => {
    open(`/app/ptw-application?vessel=${techVessel}&permit=${permitId}`, permit({ state: 'DRAFT', stage: 'HAZARDS', canEdit: true, actions: ['SUBMIT'], events: [],
      missing: ['hazards'], content: { ...content, hazards: [] } }))
    const go = await screen.findByRole('button', { name: 'Add hazards and controls' })
    expect(screen.getByText(/added before submission, while the permit is a draft/)).toBeInTheDocument()
    await userEvent.setup().click(go)
    expect(window.location.pathname).toBe('/app/ptw-hazard-controls')
    expect(await screen.findByRole('button', { name: 'Add hazard' })).toBeEnabled()
  })
})

// UAT3 B-03 (SIMOPS) and B-04 (work type only from the approved list). Synthetic FICTIONAL data only.
describe('overlapping permits and the work type lookup (UAT3)', () => {
  const conflict = { permitId: id(2), permitNo: 'FICTIONAL-PTW-2', workType: 'HOT_WORK', state: 'ACTIVE', plannedFrom: '2026-12-05T09:00:00Z', plannedTo: '2026-12-05T12:00:00Z',
    location: 'FICTIONAL engine room', matches: ['SAME_LOCATION'] }
  const pending = { ...noSimops, conflicts: [conflict], canCreate: true }
  const unknownSimops = gateOpen.map(g => g.key === 'simops' ? { key: 'simops', state: 'UNKNOWN', reasons: ['simops_review_required'] } : g)
  const reviewId = id(30)
  const review = (over: Record<string, unknown> = {}) => ({ id: reviewId, permitId, revision: 3, version: 5, state: 'IN_REVIEW', use: 'NOT_APPROVED',
    content: { coordinator: 'FICTIONAL chief officer', communication: 'FICTIONAL UHF 3', controls: 'FICTIONAL stop on alarm', measures: [{ permitId: id(2), controls: 'FICTIONAL barrier' }] },
    contentHash: 'D'.repeat(64), membershipFrozen: true, participants: [conflict], membershipHash: 'C'.repeat(64), submittedByYou: false, submittedAt: at, decision: null, decisionReason: null,
    decidedByYou: false, deciderRoles: [], decidedAt: null, missing: [], actions: ['APPROVE', 'RETURN', 'REJECT'], independence: 'OK',
    events: [{ revision: 3, action: 'SUBMIT', state: 'IN_REVIEW', reason: 'FICTIONAL submitted for review', actorIsYou: false, recordedAt: at },
      { revision: 1, action: 'CREATE', state: 'DRAFT', reason: null, actorIsYou: false, recordedAt: at }], provenance: 'UserDeclaredUnverified', savedAt: at, sourceVersion: '50.01-Rev3', ...over })
  const withReview = (over: Record<string, unknown> = {}, simops: Record<string, unknown> = {}) => permit({ simops: { ...pending, canCreate: false, review: review(over), ...simops }, gate: unknownSimops })
  it('decodes the SIMOPS block closed and never accepts a review credit without a current approved review', () => {
    expect(decodePermit(permit({ simops: pending, gate: unknownSimops }), techVessel).simops.conflicts).toHaveLength(1)
    expect(decodePermit(withReview(), techVessel).simops.review?.state).toBe('IN_REVIEW')
    expect(() => decodePermit(permit({ simops: undefined }), techVessel)).toThrow()
    expect(() => decodePermit(permit({ simops: { ...pending, conflicts: [{ ...conflict, matches: ['SAFE'] }] } }), techVessel)).toThrow()
    expect(() => decodePermit(permit({ simops: { ...noSimops, reviewed: true } }), techVessel)).toThrow()
    expect(() => decodePermit(withReview({}, { reviewed: true }), techVessel)).toThrow()
    expect(() => decodePermit(withReview({ use: 'CURRENT' }), techVessel)).toThrow()
    expect(() => decodePermit(withReview({ state: 'APPROVED', use: 'CURRENT' }), techVessel)).toThrow()
    expect(() => decodePermit(withReview({}, { canCreate: true }), techVessel)).toThrow()
    expect(() => decodePermit(withReview({ state: 'WITHDRAWN', use: 'WITHDRAWN', actions: [] }), techVessel)).toThrow()
    expect(decodePermit(withReview({ state: 'APPROVED', use: 'CURRENT', actions: [], decision: 'APPROVE' }, { reviewed: true }), techVessel).simops.reviewed).toBe(true)
    expect(() => decodePermitPage({ ...page, items: [{ ...page.items[0], simopsState: 'READY' }] })).toThrow()
  })
  it('lists the overlapping permits, keeps the approval closed and opens a SIMOPS review record', async () => {
    const writes = open(`/app/ptw-approval?vessel=${techVessel}&permit=${permitId}`, permit({ simops: pending, gate: unknownSimops })), user = userEvent.setup()
    const table = await screen.findByTestId('simops-conflicts')
    expect(within(table).getByRole('button', { name: 'FICTIONAL-PTW-2' })).toBeInTheDocument()
    expect(within(table).getByText('Same location')).toBeInTheDocument()
    expect(screen.getByText('1 overlapping permit(s) on this vessel')).toBeInTheDocument()
    expect(document.querySelector('[data-check="simops"][data-state="UNKNOWN"]')).toHaveTextContent('Overlapping permits need an approved SIMOPS review by an independent coordinator')
    await user.type(screen.getByLabelText(/^Reason and measures/, { selector: '#ptw-reason' }), 'FICTIONAL all checks seen on site')
    expect(screen.getByRole('button', { name: 'Approve the permit' })).toBeDisabled()
    await user.click(screen.getByRole('button', { name: 'Open a SIMOPS review' }))
    expect(writes()[0].url).toContain(`hse/simops-reviews?vesselId=${techVessel}`)
    expect(writes()[0].body).toMatchObject({ permitId, content: { coordinator: null, communication: null, controls: null, measures: [] } })
  })
  it('lets the preparer fill the draft with a measure per overlapping permit', async () => {
    const writes = open(`/app/ptw-approval?vessel=${techVessel}&permit=${permitId}`, withReview({ state: 'DRAFT', membershipFrozen: false, membershipHash: null, submittedAt: null,
      content: { coordinator: null, communication: null, controls: null, measures: [] }, missing: ['simops_coordinator', 'simops_communication', 'simops_controls', 'simops_measures'], actions: ['EDIT', 'WITHDRAW'], independence: null })), user = userEvent.setup()
    expect(await screen.findByText(/Before submitting, complete/)).toBeInTheDocument()
    await user.type(document.querySelector('#ptw-simops_coordinator')!, 'FICTIONAL chief officer')
    await user.type(document.querySelector('#ptw-simops_communication')!, 'FICTIONAL UHF 3')
    await user.type(document.querySelector('#ptw-simops_controls')!, 'FICTIONAL stop on alarm')
    await user.type(document.querySelector(`[id="ptw-simops_measure_${id(2)}"]`)!, 'FICTIONAL barrier')
    await user.click(screen.getByRole('button', { name: 'Save draft' }))
    expect(writes()[0].url).toContain(`hse/simops-reviews/${reviewId}/draft?vesselId=${techVessel}`)
    expect(writes()[0].body).toEqual({ expectedVersion: 5, content: { coordinator: 'FICTIONAL chief officer', communication: 'FICTIONAL UHF 3', controls: 'FICTIONAL stop on alarm',
      measures: [{ permitId: id(2), controls: 'FICTIONAL barrier' }] } })
    expect(screen.getByRole('button', { name: 'Withdraw' })).toHaveAttribute('aria-disabled', 'true')
  })
  it('sends the independent coordinator decision with the content hash and reason, and shows the record history', async () => {
    const writes = open(`/app/ptw-approval?vessel=${techVessel}&permit=${permitId}`, withReview()), user = userEvent.setup()
    const record = await screen.findByTestId('simops-review')
    expect(within(record).getByText('FICTIONAL barrier')).toBeInTheDocument()
    expect(within(record).getByText('Submitted for review · In review', { exact: false })).toBeInTheDocument()
    const approve = within(record).getByRole('button', { name: 'Approve' })
    expect(approve).toBeDisabled()
    await user.type(document.querySelector('#ptw-simops-reason')!, 'FICTIONAL both jobs separated by barrier and radio')
    await user.click(approve)
    expect(writes()[0].url).toContain(`hse/simops-reviews/${reviewId}/review?vesselId=${techVessel}`)
    expect(writes()[0].body).toEqual({ expectedVersion: 5, decision: 'APPROVE', contentHash: 'D'.repeat(64), reason: 'FICTIONAL both jobs separated by barrier and radio' })
  })
  it('offers no decision without the right or to a person who is not independent', async () => {
    open(`/app/ptw-approval?vessel=${techVessel}&permit=${permitId}`, withReview({ actions: [], independence: 'decider_in_work' }))
    expect(await screen.findByText('You wrote or work under one of the reviewed permits, so you cannot decide this review.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Approve' })).toBeNull()
    expect(document.querySelector('[data-state="simops-no-decision"]')).not.toBeNull()
  })
  it('shows an approval for another set as review required and offers the revision', async () => {
    open(`/app/ptw-approval?vessel=${techVessel}&permit=${permitId}`, withReview({ state: 'APPROVED', use: 'REVIEW_REQUIRED', decision: 'APPROVE', decisionReason: 'FICTIONAL approved earlier',
      decidedAt: at, actions: ['REVISE', 'WITHDRAW'] }, { stale: true }))
    expect(await screen.findByText('The overlapping permits changed after this approval. It no longer counts.')).toBeInTheDocument()
    expect(screen.getByText('The overlapping permits changed after the last SIMOPS review. Review them again.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Revise' })).toBeInTheDocument()
    expect(screen.getByText('FICTIONAL approved earlier')).toBeInTheDocument()
  })
  it('warns on the other record screens and shows the review record there', async () => {
    open(`/app/ptw-gas-check?vessel=${techVessel}&permit=${permitId}`, { ...withReview(), actions: [] })
    expect(await screen.findByTestId('simops-head')).toHaveTextContent('1 overlapping permit(s) on this vessel')
    expect(document.querySelector(`[data-review="${reviewId}"][data-review-state="IN_REVIEW"]`)).not.toBeNull()
  })
  it('lets the applicant reference equipment from the register and names an exact match as stronger', async () => {
    open(`/app/ptw-application?vessel=${techVessel}&permit=${permitId}`, permit({ state: 'DRAFT', stage: 'APPLICATION', canEdit: true, actions: ['CANCEL'], equipment: [], content: { ...content, equipmentIds: null } }))
    const select = await screen.findByLabelText('Equipment from the register')
    expect(within(select as HTMLElement).getByRole('option', { name: 'FICTIONAL-PUMP-2 · FICTIONAL pump 2' })).toBeInTheDocument()
    const user = userEvent.setup()
    await user.selectOptions(select, id(90))
    expect(within(screen.getByTestId('equipment-refs')).getByText('FICTIONAL-PUMP-2 · FICTIONAL pump 2')).toBeInTheDocument()
  })
  it('marks overlaps in the register row and on the record page', async () => {
    const register = { ...page, items: [{ ...page.items[0], simopsConflicts: 2, simopsState: 'UNKNOWN' }] }
    open(`/app/ptw-center?vessel=${techVessel}`, permit({ simops: { ...noSimops, conflicts: [{ permitId: id(3), permitNo: 'FICTIONAL-PTW-3', title: null, workType: 'HOT_WORK', location: null, plannedFrom: at, plannedTo: at, state: 'ACTIVE', matches: ['SAME_LOCATION'] }] } }), undefined, register); const user = userEvent.setup()
    const row = await screen.findByText('FICTIONAL-PTW-1')
    expect(document.querySelector('[data-simops="UNKNOWN"]')).toHaveTextContent('2 overlapping permit(s) on this vessel')
    await user.dblClick(row)
    expect(await screen.findByRole('button', { name: 'Review overlaps' })).toBeInTheDocument()
  })
  it('shows no overlap mark for a permit without overlaps', async () => {
    open('/app/ptw-center', permit())
    await screen.findByText('FICTIONAL-PTW-1')
    expect(document.querySelector('[data-simops]')).toBeNull()
  })
  it('names a work type refused by the lookup on its field and shows a stored invalid code as invalid', async () => {
    open(`/app/ptw-application?vessel=${techVessel}&permit=${permitId}`, permit({ state: 'DRAFT', stage: 'APPLICATION', canEdit: true, actions: ['CANCEL'],
      missing: ['work_type_invalid'], content: { ...content, workType: 'HOT_WORK_FAKE' } }))
    expect(await screen.findByText('! Choose a work type from the approved company list')).toBeInTheDocument()
    expect(screen.getByText('The work type is not in the approved company list')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Submit' })).toBeDisabled()
  })
  it('translates the lookup refusal in Turkish', async () => {
    await changeAppLanguage('tr', false)
    open(`/app/ptw-application?vessel=${techVessel}&permit=${permitId}`, permit({ state: 'DRAFT', stage: 'APPLICATION', canEdit: true, actions: ['CANCEL'],
      missing: ['work_type_invalid'], content: { ...content, workType: 'HOT_WORK_FAKE' } }))
    expect(await screen.findByText('! Onaylı şirket listesinden bir iş türü seçin')).toBeInTheDocument()
  })
})
