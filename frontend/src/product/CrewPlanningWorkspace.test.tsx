import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { CrewPlanningWorkspace, readPlanningRoute } from './CrewPlanningWorkspace'
import { crewPlanningApi, crewPlanningKeys } from './crew-planning-api'
import { isSeparateWorkspaceDestination } from './workspace-search-api'
import { changeAppLanguage } from '../i18n'
import { standardBar } from '../test/form-action-bar'

// SCREENS-CREW. Fictional people, vessel and records only.
const id = '11111111-1111-4111-8111-111111111111', ref = '22222222-2222-4222-8222-222222222222', vessel = '33333333-3333-4333-8333-333333333333'
const actorId = '44444444-4444-4444-8444-444444444444', tenantId = '55555555-5555-4555-8555-555555555555', other = '66666666-6666-4666-8666-666666666666'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const window7 = { from: '2026-11-20', to: '2026-11-26', valid: true }
const member = { assignmentId: id, personId: ref, displayName: null, nameState: 'Restricted', positionCode: 'DEMO-2O', rank: null, from: '2026-11-01', to: null, presence: 'Unknown' }
const content = { title: 'FICTIONAL pump room entry', family: 'CARGO', statement: 'Carries out a FICTIONAL pump room entry.', critical: true, vesselTypeScope: 'TANKER', evidenceType: 'DRILL', sourceReference: 'DEMO-1', regulatoryReference: null, validityMonths: null, scale: 'DEMO' }
const definition = (patch: object = {}) => ({ id, code: 'DEMO.PUMP', state: 'DRAFT', revision: 1, publishedRevision: null, version: 7, content, missingFields: [], provenance: 'UserDeclaredUnverified', savedAt: '2026-12-01T08:00:00Z', ...patch })
const view = (patch: object = {}, own: object = {}) => ({ definition: definition(patch), history: [{ revision: 1, state: 'DRAFT', action: 'SAVE', reason: null, actorIsYou: true, savedAt: '2026-12-01T08:00:00Z', content }], usage: [], preparedByYou: true, canEdit: true, canPublish: true, ...own })
const measurement = (state: string, patch: object = {}) => ({ code: 'REST_24H', windowSeconds: 86400, minimumRestSeconds: 36000, state, lowestRestSeconds: null, lowestWindowEndUtc: null, completeCoverage: false, source: '90.01 paragraph:371', ...patch })
const rest = (state: string, measurements: object[]) => ({ vesselId: vessel, periodStart: '2026-11-20T00:00:00Z', periodEnd: '2026-11-27T00:00:00Z', assessedAt: '2026-12-01T08:00:00Z',
  rows: [{ member, coverage: 'INCOMPLETE', verdict: null, result: { state, measurements, workSeconds: 3600, restSeconds: 7200, unknownSeconds: 594000 } }],
  ledgers: [{ id: other, assignmentId: id, coverageStart: '2026-11-20T00:00:00Z', coverageEnd: '2026-11-21T00:00:00Z', state: 'SUBMITTED', revision: 2, version: 9 }], truncated: false,
  statedMinimums: [{ code: 'REST_24H', windowSeconds: 86400, minimumRestSeconds: 36000, source: '90.01 paragraph:371' }], ruleState: 'REVIEW', workCategories: ['WATCH'], canWrite: true, canVerify: true, qualifications: [] })
const signal = () => new AbortController().signal
const fetcher = vi.fn()
let routes: Record<string, unknown> = {}, writes: { url: string; init: RequestInit }[] = []
beforeEach(async () => {
  await changeAppLanguage('en', false)
  Object.defineProperty(navigator, 'onLine', { value: true, configurable: true })
  routes = {}; writes = []; fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId, tenantId, csrfToken: 'synthetic-only' })
    if (init?.method === 'POST') { writes.push({ url, init }); return json({ id, revision: 2, version: 8, replayed: false }) }
    const found = Object.keys(routes).find(k => url.endsWith(k))
    if (found) return json(routes[found])
    if (url.endsWith('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })
const open = (screenKey: typeof crewPlanningKeys[number], rest0 = `/${vessel}`) => { history.replaceState(null, '', `/app/${screenKey}${rest0}`); return render(<CrewPlanningWorkspace screen={screenKey}/>) }

it('accepts only its own address shape and opens every screen from search', () => {
  expect(readPlanningRoute('watchkeeping', `/app/watchkeeping/${vessel}?from=2026-11-20&to=2026-11-26`)).toEqual({ id: vessel, from: '2026-11-20', to: '2026-11-26', invalid: false })
  for (const bad of [`/app/watchkeeping/x`, `/app/watchkeeping/${vessel}?from=2026-11-20`, `/app/watchkeeping/${vessel}?from=2026-11-26&to=2026-11-20`, `/app/watchkeeping/${vessel}?name=x`, '/app/watchkeeping?from=2026-11-20&to=2026-11-20'])
    expect(readPlanningRoute('watchkeeping', bad).invalid, bad).toBe(true)
  expect(readPlanningRoute('competency-pool', '/app/competency-pool/new')).toMatchObject({ id: 'new', invalid: false })
  for (const key of crewPlanningKeys) { expect(isSeparateWorkspaceDestination(`/app/${key}`), key).toBe(true); expect(isSeparateWorkspaceDestination(`/app/${key}/${vessel}`), key).toBe(true) }
})

it('refuses contradictory answers and answers for another vessel', async () => {
  const base = { vesselId: vessel, window: window7, requirements: [], truncated: false, authority: 'ADVISORY_ONLY_NOT_A_DECISION', qualifications: [] }
  const blocked = { code: 'CREDENTIAL_EXPIRED', dimension: 'CREDENTIAL', severity: 'NOT_ELIGIBLE', requirementId: null, sourceId: null }
  routes = { '/crew/eligibility': { ...base, rows: [{ member, state: 'ELIGIBLE', reasons: [blocked], gaps: [] }] } }
  await expect(crewPlanningApi.eligibility(vessel, null, signal())).rejects.toMatchObject({ status: 502 })
  routes = { '/crew/eligibility': { ...base, vesselId: other, rows: [] } }
  await expect(crewPlanningApi.eligibility(vessel, null, signal())).rejects.toMatchObject({ status: 502 })
  routes = { '/crew/work-rest': rest('STATED_MINIMUM_MET_RULE_NOT_APPROVED', [measurement('STATED_MINIMUM_MET_RULE_NOT_APPROVED', { lowestRestSeconds: 40000 })]) }
  await expect(crewPlanningApi.workRest(vessel, null, signal())).rejects.toMatchObject({ status: 502 })
})

it('submits a complete definition with its version and keeps publishing for another person', async () => {
  const user = userEvent.setup()
  routes = { [`competency-pool/${id}`]: view() }
  const first = open('competency-pool', `/${id}`)
  await user.click(await screen.findByRole('button', { name: 'Submit' }))
  await vi.waitFor(() => expect(writes).toHaveLength(1))
  expect(writes[0].url).toContain(`competency-pool/${id}/state`)
  expect(JSON.parse(String(writes[0].init.body))).toEqual({ expectedVersion: 7, action: 'SUBMIT', reason: null })
  expect(new Headers(writes[0].init.headers).get('Idempotency-Key')).toBeTruthy()
  expect(new Headers(writes[0].init.headers).get('X-CSRF-TOKEN')).toBe('synthetic-only')
  first.unmount()
  routes = { [`competency-pool/${id}`]: view({ state: 'IN_REVIEW' }) }
  const second = open('competency-pool', `/${id}`)
  expect(await screen.findByText('Someone other than the person who prepared the record must do this.')).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'Publish' })).toBeNull()
  second.unmount()
  routes = { [`competency-pool/${id}`]: view({ state: 'IN_REVIEW' }, { preparedByYou: false }) }
  open('competency-pool', `/${id}`)
  const publish = await screen.findByRole('button', { name: 'Publish' })
  expect((publish as HTMLButtonElement).disabled).toBe(true)
  await user.click(screen.getByLabelText('I have checked this record.'))
  expect((publish as HTMLButtonElement).disabled).toBe(false)
})

it('offers no submission while required fields are missing', async () => {
  routes = { [`competency-pool/${id}`]: view({ missingFields: ['statement', 'scale'] }) }
  open('competency-pool', `/${id}`)
  expect(await screen.findByText('Missing before submission')).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'Submit' })).toBeNull()
})

it('shows missing time as missing and never as rest or compliance', async () => {
  routes = { '/crew/work-rest': rest('INCOMPLETE_RECORD', [measurement('UNKNOWN')]) }
  const { container } = open('watchkeeping')
  const row = within(await screen.findByRole('region', { name: 'Crew members' }))
  expect((await row.findAllByText('Record incomplete')).length).toBeGreaterThan(0)
  expect(screen.getByText(/Missing time was not counted as rest\./)).toBeTruthy()
  expect(screen.getByText(/These limits are still under review/)).toBeTruthy()
  expect(container.querySelector('[data-rest][data-tone="info"]')).toBeNull()
})

it('shows the judgement of the approved rest rule in words and refuses one without an approved rule', async () => {
  const measured = rest('INCOMPLETE_RECORD', [measurement('UNKNOWN')]), verdict = { state: 'NON_COMPLIANT', reason: 'WORK_REST_GAP_TOO_LONG' }, judged = { ...measured, rows: [{ ...measured.rows[0], verdict }] }
  routes = { '/crew/work-rest': judged }; await expect(crewPlanningApi.workRest(vessel, null, signal())).rejects.toThrow()
  routes = { '/crew/work-rest': { ...judged, ruleState: 'APPROVED' } }; expect((await crewPlanningApi.workRest(vessel, null, signal())).rows[0].verdict).toEqual(verdict)
  // An older approved rule without a counting method: the rule needs review again and every row says exactly why.
  const noMethod = { state: 'UNKNOWN', reason: 'WORK_REST_COUNT_METHOD_NOT_SET' }
  for (const verdict of [noMethod, { state: 'UNKNOWN', reason: 'WORK_REST_SHORTEST_PERIOD_NOT_SET' }]) { routes = { '/crew/work-rest': { ...measured, rows: [{ ...measured.rows[0], verdict }] } }; expect((await crewPlanningApi.workRest(vessel, null, signal())).rows[0].verdict).toEqual(verdict) }
  routes = { '/crew/work-rest': { ...measured, rows: [{ ...measured.rows[0], verdict: { ...noMethod, state: 'COMPLIANT' } }] } }; await expect(crewPlanningApi.workRest(vessel, null, signal())).rejects.toThrow()
})
it('sends a work and rest record in UTC and stops overlapping periods before sending', async () => {
  const user = userEvent.setup()
  routes = { '/crew/work-rest': rest('INCOMPLETE_RECORD', [measurement('UNKNOWN')]) }
  open('watchkeeping')
  const form = within(await screen.findByRole('form', { name: 'Add work and rest record', hidden: true }))
  fireEvent.change(form.getByLabelText('Crew member *'), { target: { value: id } })
  fireEvent.change(form.getByLabelText('Record start *'), { target: { value: '2026-11-20T00:00' } })
  fireEvent.change(form.getByLabelText('Record end *'), { target: { value: '2026-11-21T00:00' } })
  await user.click(form.getByText('Add period'))
  fireEvent.change(form.getByLabelText('To'), { target: { value: '2026-11-22T00:00' } })
  fireEvent.change(form.getByLabelText('Kind of time'), { target: { value: 'WORK' } })
  await user.click(form.getByText('Save draft'))
  expect(form.getByRole('alert', { hidden: true })).toBeTruthy()
  expect(writes).toHaveLength(0)
  fireEvent.change(form.getByLabelText('To'), { target: { value: '2026-11-20T04:00' } })
  fireEvent.change(form.getByLabelText('Kind of work'), { target: { value: 'WATCH' } })
  await user.click(form.getByText('Save draft'))
  await vi.waitFor(() => expect(writes).toHaveLength(1))
  expect(JSON.parse(String(writes[0].init.body))).toMatchObject({ expectedVersion: null, assignmentId: id, coverageStart: '2026-11-20T00:00:00Z', coverageEnd: '2026-11-21T00:00:00Z',
    segments: [{ startUtc: '2026-11-20T00:00:00Z', endUtc: '2026-11-20T04:00:00Z', classification: 'WORK', workCategory: 'WATCH' }], sourceReference: null })
})

it('gives no fatigue score and does not list duty periods on the fatigue screen', async () => {
  routes = { '/crew/work-rest': rest('BELOW_STATED_MINIMUM', [measurement('BELOW_STATED_MINIMUM', { lowestRestSeconds: 32400, lowestWindowEndUtc: '2026-11-21T00:00:00Z' })]) }
  const { container } = open('fatigue-intelligence')
  expect((await screen.findAllByText('Below the stated minimum')).length).toBeGreaterThan(0)
  expect(screen.getByText(/Lowest recorded rest: 9 h 0 min/)).toBeTruthy()
  expect(screen.getByText(/tiredness itself is not assessed/)).toBeTruthy()
  expect(container.querySelector('[data-ledger]')).toBeNull()
})

it('keeps a duty without known gaps unconfirmed, never ready', async () => {
  routes = { '/crew/emergency-roles': { vesselId: vessel, window: window7, members: [member], requirements: [], truncated: false, canWrite: false, qualifications: [], duties: [{ id, scenario: 'FIRE', dutyCode: 'DEMO-1', duty: null, assemblyPoint: null,
    primaryAssignmentId: id, substituteAssignmentId: null, requirementId: null, vacancyReason: null, status: 'ACTIVE', revision: 1, version: 3, result: 'UNKNOWN', checks: [{ code: 'DRILL_RECORD', state: 'UNKNOWN' }, { code: 'PRIMARY_ASSIGNED', state: 'PASS' }] }] } }
  const { container } = open('emergency-role-readiness')
  expect(await screen.findByText('Not confirmed')).toBeTruthy()
  expect(screen.getByText(/Responsible person: assigned/)).toBeTruthy()
  expect(container.querySelector('[data-result][data-tone="warning"]')).toBeTruthy()
  expect(screen.queryByText('Add emergency duty')).toBeNull()
})

const rotationPlan = (patch: object = {}) => ({ id, personId: ref, displayName: null, nameState: 'Restricted', currentAssignmentId: null, outgoingAssignmentId: null, positionId: null, planningReason: 'RELIEF', plannedReliefOn: null, proposedFrom: null, proposedTo: null,
  travelLeadDays: null, notes: null, state: 'SUBMITTED', stateReason: null, missingFields: [], preparedByYou: false, revision: 2, version: 4, savedAt: '2026-12-01T08:00:00Z', ...patch })
const handover = { id: ref, kind: 'CREW_HANDOVER_RULE', revision: 3, state: 'APPROVED', title: 'FICTIONAL handover', basis: 'FICTIONAL basis', items: [{ key: 'H1', text: 'FICTIONAL handover question', area: null, required: true, allowNotApplicable: false }], acceptableAreas: ['TRAVEL'], validityMinutes: 60,
  requireDeparture: null, approvedAt: '2026-12-01T08:00:00Z' }
const rotationView = (patch: object = {}) => ({ vesselId: vessel, assignments: [], positions: [], truncated: false, canWrite: false, canReview: true, planningReasons: ['RELIEF'], qualifications: [], handoverRule: handover, plans: [rotationPlan()], ...patch })
const rotationDetail = (patch: object = {}) => ({ vesselId: vessel, plan: rotationPlan(), sources: [{ code: 'SUITABILITY', state: 'SUITABLE', reasons: [] }, { code: 'TRAVEL', state: 'UNKNOWN', reasons: ['NO_TRAVEL_SOURCE'] }], handoverRule: handover, approvalValidUntil: null, assignmentId: null,
  steps: [{ action: 'APPROVE', refusal: null }], history: [], ...patch })

it('approves a rotation plan only with every answer and every unknown source accepted', async () => {
  routes = { [`/crew/rotation-plans/${id}`]: rotationDetail(), '/crew/rotation-plans': rotationView() }
  open('crew-rotation-planner'); fireEvent.click(await screen.findByRole('button', { name: 'Decision and history' }))
  const form = await screen.findByRole('form', { name: 'Approve', hidden: true }), button = within(form).getByRole('button', { name: 'Approve', hidden: true })
  fireEvent.change(within(form).getByLabelText(/Answer: FICTIONAL/), { target: { value: 'YES' } }); expect(button).toHaveProperty('disabled', true)
  fireEvent.click(within(form).getByRole('checkbox', { name: /stays unknown: Travel and visa/, hidden: true })); fireEvent.change(within(form).getByLabelText(/Reason/), { target: { value: 'FICTIONAL travel is arranged elsewhere' } })
  await waitFor(() => expect(button).toHaveProperty('disabled', false)); fireEvent.submit(form)
  await waitFor(() => expect(writes.map(w => [w.url.endsWith(`/rotation-plans/${id}/approval`), JSON.parse(String(w.init.body))])).toEqual([[true, { expectedVersion: 4, ruleId: ref, answers: [{ key: 'H1', answer: 'YES', note: null }], acceptedUnknown: ['TRAVEL'], reason: 'FICTIONAL travel is arranged elsewhere' }]]))
})

it.each([rotationDetail({ sources: [{ code: 'TRAVEL', state: 'SUITABLE', reasons: [] }] }), rotationDetail({ plan: rotationPlan({ state: 'APPLIED' }), steps: [] }), rotationDetail({ plan: rotationPlan({ state: 'APPROVED' }), steps: [] })])('refuses an impossible rotation detail %#', async detail => {
  routes = { [`/crew/rotation-plans/${id}`]: detail, '/crew/rotation-plans': rotationView() }
  open('crew-rotation-planner'); fireEvent.click(await screen.findByRole('button', { name: 'Decision and history' })); expect((await screen.findAllByRole('alert')).length).toBeGreaterThan(0); expect(screen.queryByRole('form', { name: 'Approve', hidden: true })).toBeNull()
})

it('names the missing handover rule and offers no approval without it', async () => {
  routes = { [`/crew/rotation-plans/${id}`]: rotationDetail({ handoverRule: null, steps: [{ action: 'APPROVE', refusal: 'handover_rule_missing' }] }), '/crew/rotation-plans': { vesselId: vessel, assignments: [], positions: [], truncated: false, canWrite: false, canReview: true, planningReasons: ['RELIEF'], qualifications: [],
    handoverRule: null, plans: [{ id, personId: ref, displayName: null, nameState: 'Restricted', currentAssignmentId: null, outgoingAssignmentId: null, positionId: null,
      planningReason: 'RELIEF', plannedReliefOn: null, proposedFrom: null, proposedTo: null, travelLeadDays: null, notes: null, state: 'SUBMITTED', stateReason: null, missingFields: [], preparedByYou: false, revision: 2, version: 4, savedAt: '2026-12-01T08:00:00Z' }] } }
  open('crew-rotation-planner')
  expect(await screen.findByText(/Not configured: Handover rule for crew changes/)).toBeTruthy()
  expect(screen.getAllByText('Reject').length).toBeGreaterThan(0)
  fireEvent.click(screen.getByRole('button', { name: 'Decision and history' })); expect(await screen.findByText(/The company has no approved handover rule/)).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'Approve', hidden: true })).toBeNull()
  // The hidden name stays hidden in the plan and on its time lane.
  expect(screen.getAllByText('Name hidden').length).toBeGreaterThan(0)
})

it('shows withheld and unknown experience as such, never as zero', async () => {
  routes = { '/crew/ocimf-matrix?date=2026-11-26': { vesselId: vessel, vesselName: 'FICTIONAL ship', matrixDate: '2026-11-26', truncated: false, ruleState: 'NOT_CONFIGURED', unavailableFields: ['RULE_RESULT'], qualifications: [],
    rows: [{ member, declaredDaysOnVessel: null, declaredDaysInScope: 26, experienceState: 'WITHHELD', declaredSeaServiceMonths: null, declaredTankerMonths: null, declaredCompanyMonths: null, certificateState: 'WITHHELD', certificates: [] }] } }
  open('ocimf-crew-matrix', `/${vessel}?date=2026-11-26`)
  expect(await screen.findByText(/No OCIMF or charterer limit is configured/)).toBeTruthy()
  expect(screen.getAllByText('Not visible with your permissions.')).toHaveLength(4)
  expect(screen.getByText('26')).toBeTruthy()
  expect(screen.queryByText('0')).toBeNull()
})

it('asks for a vessel when none is in the address', async () => {
  open('crew-eligibility', '')
  expect(await screen.findByRole('button', { name: 'Try again' })).toBeTruthy()
  expect(fetcher.mock.calls.some(([url]) => String(url).includes('vessels?offset=0'))).toBe(true)
  expect(fetcher.mock.calls.some(([url]) => String(url).includes('/crew/'))).toBe(false)
})

it('shows each competence source on its own, and a source without permission as not permitted', async () => {
  const gap = { assignmentId: id, requirementId: other, requirementType: 'COMPETENCE', reference: 'DEMO.PUMP', mandatory: true, gapState: 'GAP', reason: 'COMPETENCE_RECORD_MISSING', completedOn: null, validUntil: null, signOffOutcome: null,
    definitionId: ref, definitionTitle: 'DEMO pump work', critical: null, publishedRevision: 2, recordId: ref, requiredLevel: 'DEMO level 3', currentLevel: 'DEMO level 2', assessmentMethod: 'ORAL', recordReference: null, objectiveEvidence: 'DEMO seen',
    developmentAction: 'DEMO course', notes: null, evidenceLabel: null, assessorDuty: null, assessorName: null, signedOffAt: null, renewalRule: null, requirementRegulatoryReference: null, companyStandardReference: null }
  const standard = { id: ref, statement: 'DEMO statement', knowledge: 'DEMO knowledge', evaluationCriteria: null, evidenceType: 'ORAL', scale: null, vesselTypeScope: null, validityMonths: null, sourceReference: null, regulatoryReference: null }
  routes = { '/crew/competency-management': { vesselId: vessel, window: window7, members: [member], standards: [standard], rows: [gap], truncated: false, qualifications: [] }, '/crew/work-rest': rest('INCOMPLETE_RECORD', [measurement('UNKNOWN')]),
    '/crew/certificates': { vesselId: vessel, referenceDate: '2026-12-04', truncated: false, qualifications: [], items: [{ credentialId: ref, assignmentId: id, positionId: null, certificateTypeReference: 'DEMO COC', expiryDate: null, endorsementRequired: null,
      endorsementExpiry: null, revision: 1, assertionState: null, assertionCurrent: false, status: 'UNVERIFIED',
      personId: other, displayName: null, nameState: 'Restricted', positionCode: null, rank: null, issueDate: '2024-01-05', vesselTypeScope: null, syncState: 'Unknown', assertionDuty: null, assertionAt: null }] } }
  const known = fetcher.getMockImplementation()!
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => url.endsWith('/crew/eligibility') ? json({ code: 'permission_denied' }, 403) : known(url, init))
  const { container, unmount } = open('crew-competence')
  const eligibility = within(await screen.findByRole('region', { name: 'Reasons' }))
  await vi.waitFor(() => expect(eligibility.getByRole('alert').getAttribute('data-state')).toBe('forbidden'))
  expect(within(screen.getByRole('region', { name: 'Open requirements' })).getByText('Gap')).toBeTruthy()
  expect((await screen.findByText('DEMO COC')).closest('li')!.textContent).toContain('Issue date: 05 Jan 2024')
  expect((await screen.findAllByText('Record incomplete')).length).toBeGreaterThan(0)
  expect(screen.getByText(/Fitness for duty decision/).textContent).toContain('Unknown')
  expect(screen.getByText('Name hidden')).toBeTruthy()
  expect(screen.getByRole('link', { name: 'Open crew profile' }).getAttribute('href')).toBe(`/app/crew-roster/${vessel}/crew-profile/${id}`)
  expect(container.querySelector('[data-eligibility]')).toBeNull()
  // The management page shows requirement, record and standard side by side; a missing value is "not recorded", never met.
  unmount(); open('competency-management')
  const detail = within((await screen.findByText('Required level')).closest('details')!)
  expect(detail.getByText('DEMO level 3')).toBeTruthy(); expect(detail.getByText('DEMO level 2')).toBeTruthy(); expect(detail.getByText('DEMO knowledge')).toBeTruthy()
  expect(detail.getByText('No sign-off')).toBeTruthy(); expect(detail.getAllByText('Not recorded').length).toBeGreaterThan(2)
})

// DESIGN-D5-20261206 (Matris.dc.html): the OCIMF matrix keeps withheld and unknown cells as words with their own state.
it('puts the declared experience in a person × field matrix with withheld and unknown cells, never zero', async () => {
  routes = { '/crew/ocimf-matrix?date=2026-11-26': { vesselId: vessel, vesselName: 'FICTIONAL ship', matrixDate: '2026-11-26', truncated: false, ruleState: 'NOT_CONFIGURED', unavailableFields: ['RULE_RESULT'], qualifications: [],
    rows: [{ member, declaredDaysOnVessel: null, declaredDaysInScope: 26, experienceState: 'WITHHELD', declaredSeaServiceMonths: null, declaredTankerMonths: null, declaredCompanyMonths: null, certificateState: 'WITHHELD', certificates: [] }] } }
  open('ocimf-crew-matrix', `/${vessel}?date=2026-11-26`)
  const matrix = await screen.findByTestId('ocimf-matrix')
  const cells = [...matrix.querySelectorAll('tbody td')].map(td => td.getAttribute('data-cell'))
  expect(cells).toEqual(['unknown', 'value', 'withheld', 'withheld', 'withheld'])
  expect(within(matrix).getByRole('table')).not.toHaveTextContent(/\b0\b/)
  expect(matrix.querySelector('thead th')).toHaveClass('matrix-corner')
})

// DESIGN-D5-20261206 (Takvim.dc.html): the rotation lane draws only recorded dates.
it('shows assignments and plans on one time axis: an open assignment is open-ended and an undated plan is date unknown', async () => {
  const today = new Date().toISOString().slice(0, 10)
  routes = { '/crew/rotation-plans': { vesselId: vessel, assignments: [{ assignmentId: id, personId: ref, vesselId: vessel, vesselName: 'FICTIONAL ship', displayName: 'FICTIONAL Person', nameState: 'Visible', positionCode: 'DEMO-2O', from: today, to: null, contractEndDate: null }],
    positions: [], truncated: false, canWrite: false, canReview: false, planningReasons: ['RELIEF'], qualifications: [], handoverRule: null,
    plans: [{ id, personId: ref, displayName: 'FICTIONAL Person', nameState: 'Visible', currentAssignmentId: null, outgoingAssignmentId: null, positionId: null, planningReason: 'RELIEF', plannedReliefOn: null, proposedFrom: null, proposedTo: null,
      travelLeadDays: null, notes: null, state: 'DRAFT', stateReason: null, missingFields: [], preparedByYou: true, revision: 1, version: 1, savedAt: '2026-12-01T08:00:00Z' }] } }
  open('crew-rotation-planner')
  const lane = await screen.findByTestId('rotation-lane')
  expect(lane.querySelector('.time-lane-open')).not.toBeNull()
  expect(lane).toHaveTextContent('Open-ended')
  expect(lane.querySelector('.time-lane-chip[data-tone="unknown"]')).toHaveTextContent('Date unknown')
  fireEvent.click(screen.getByRole('radio', { name: '6 months' }))
  expect(screen.getByRole('radio', { name: '6 months' })).toHaveAttribute('aria-checked', 'true')
})

it('offers the vessel step as a grid with the vessel kind, and a row opens that vessel (OP-03)', async () => {
  // The vessels read carries a query string, so it is answered here rather than by an exact route suffix.
  fetcher.mockImplementation(async (url: string) => url.endsWith('auth/session') ? json({ authenticated: true, canRead: true, actorId, tenantId, csrfToken: 'synthetic-only' })
    : url.includes('/api/v1/vessels?') ? json({ items: [{ id: vessel, companyId: tenantId, code: 'DEMO-TUG', name: 'FICTIONAL tug', kind: 'Tug', status: 'Active', version: 1, canEdit: false }], offset: 0, limit: 25, hasMore: false })
    : json({}, 404))
  open('crew-eligibility', '')
  // QA-009: the fleet summary, one row per readable vessel with its kind; the state of the page stays unknown until the vessel is opened.
  const name = await screen.findByText('DEMO-TUG · FICTIONAL tug'), row = name.closest('tr')!
  expect(within(row).getByText('Tug')).toBeTruthy()
  expect(row.querySelector('[data-state="UNKNOWN"]')).not.toBeNull()
  await userEvent.setup().dblClick(name)
  await waitFor(() => expect(location.pathname).toBe(`/app/crew-eligibility/${vessel}`))
})

it('PO6-D: ends the draft edit of a definition with Cancel · Save fixed to the bottom; Cancel drops the change and closes the form', async () => {
  const user = userEvent.setup()
  routes = { [`competency-pool/${id}`]: view() }
  open('competency-pool', `/${id}`)
  const title = await waitFor(() => { const e = document.getElementById('definition-title'); if (!e) throw new Error('definition-title'); return e as HTMLInputElement })
  const form = title.closest('form')!, box = form.closest('details')!
  const shown = standardBar(form); expect(shown.order).toEqual(['Cancel', 'Save']); expect(shown.inForm).toBe(true)
  box.open = true
  await user.clear(title); await user.type(title, 'FICTIONAL unsaved title')
  await user.click(within(shown.bar).getByRole('button', { name: 'Cancel', hidden: true }))
  expect(title.value).toBe('FICTIONAL pump room entry'); expect(box.open).toBe(false); expect(writes).toHaveLength(0)
})
