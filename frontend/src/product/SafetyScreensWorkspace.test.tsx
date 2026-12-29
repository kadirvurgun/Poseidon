import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { decodeEnterpriseNavigation, enterpriseDestinationKeys } from './enterprise-navigation'
import { decodeControlStatus, decodeFleetSafety, decodeSafetyControls, decodeSafetyImpact, decodeSafetyWork, decodeSafetyWorkFleet, workOwners, workSteps, type FleetEvent } from './safety-screens-api'
import { rowCommands } from './grid-test-helpers'
import { patterns } from './SafetyInsightScreens'
import { readSafetyScreenRoute, SafetyScreensWorkspace } from './SafetyScreensWorkspace'
import { onboardSteps, shoreSteps } from './SafetyWorkScreens'
import { ownerHref } from './safety-screens-view'
import { techActor, techTenant, techVessel } from './technical-records-test-fixtures'
import { vesselContextHref } from './WorkspaceVesselSwitcher'
import { lensHref } from './workspace-lens-api'
import { isSeparateWorkspaceDestination } from './workspace-search-api'

// 13.05 "Emniyet, Risk ve Acil Durum" screens. Synthetic FICTIONAL data only.
const vesselScreens = ['safety-inbox', 'safety-workspace', 'safety-command', 'dpa-bridge', 'masters-command', 'emergency-readiness', 'safety-barrier-health', 'safety-intelligence']
const fleetScreens = ['safety-performance', 'fleet-control-tower', 'fleet-risk-clusters', 'fleet-learning', 'my-safety-impact']
const id = (n: number) => `44444444-4444-4444-8444-${String(n).padStart(12, '0')}`
const at = '2026-11-20T08:00:00Z', otherVessel = id(900)

const row = (n: number, over = {}) => ({ owner: 'SAFETY_EVENT', key: id(n), id: id(n), vesselId: techVessel, reference: `FICTIONAL-${n}`, title: 'FICTIONAL line parted', state: 'SUBMITTED', severity: null, dueDate: null, overdue: false, nextAction: 'TRIAGE', mine: false, recordedAt: at, ownerRoles: [], verifierRoles: [], requirement: null, hasEvidence: null, ...over })
const sources = (over: Record<string, { state: string; reason?: string }> = {}) => [...workOwners, 'DEPARTURE_DECISION'].map(owner => ({ owner, state: over[owner]?.state ?? 'AVAILABLE', reason: over[owner]?.reason ?? null }))
const work = (over = {}) => ({ vesselId: techVessel, vesselCode: 'FICTIONAL-V1', vesselName: 'Synthetic Tug', asOf: at, sources: sources(), masterDuty: 'UNCONFIRMED', notRecorded: ['VOYAGE'],
  items: [row(1), row(2, { owner: 'DEFECT', state: 'DETECT', nextAction: 'CONTINUE_DEFECT' }), row(3, { owner: 'SAFETY_ACTION', key: id(33), state: 'OPEN', nextAction: 'COMPLETE_ACTION', mine: true, dueDate: '2026-11-01', overdue: true })],
  masterDecisions: [{ id: id(50), decision: 'HOLD', assessedState: 'REVIEW_REQUIRED', windowFrom: '2026-11-20', windowTo: '2026-11-21', recordedAt: at }], ...over })
const vessels = [{ id: techVessel, code: 'FICTIONAL-V1', name: 'Synthetic Tug', kind: 'Tug', canWrite: false, status: 'Active' }, { id: otherVessel, code: 'FICTIONAL-V2', name: 'Synthetic Ship', kind: 'Ship', canWrite: false, status: 'Active' }]
const workFleet = (over: { items?: unknown[]; sources?: { owner: string }[] } = {}) => ({ asOf: at, items: over.items ?? work().items, sources: (over.sources ?? sources()).filter(s => s.owner !== 'DEPARTURE_DECISION'), fleet: vessels, coverage: [] })
const observation = { eventId: id(1), eventNo: 'FICTIONAL-1', name: 'FICTIONAL mooring inspection', function: 'PREVENTIVE', performance: 'FAILED', approvedAt: at }
const controls = (over = {}) => ({ vesselId: techVessel, asOf: at, riskState: 'AVAILABLE', eventState: 'AVAILABLE', defectState: 'ACCESS_REQUIRED', unlinked: [], notRecorded: ['BARRIER_TEST'],
  barriers: [{ reference: 'BAR-1', condition: 'UNKNOWN', assessments: [{ id: id(5), assessmentNo: 'FICTIONAL-RA', title: null, state: 'APPROVED' }], controls: [], observations: [observation] }],
  effectiveness: [{ owner: 'SAFETY_ACTION', key: id(33), id: id(1), reference: 'FICTIONAL-1', title: 'FICTIONAL inspect', state: 'VERIFIED', effectiveness: 'PENDING', reviewedAt: null, followedUp: false }], ...over })
const controlsFleet = () => { const { vesselId, barriers, effectiveness, unlinked, ...rest } = controls(), on = { vesselId, vesselCode: 'FICTIONAL-V1', vesselName: 'Synthetic Tug' }; void unlinked
  return { ...rest, barriers: barriers.map(barrier => ({ ...on, barrier })), unlinked: [], effectiveness: effectiveness.map(record => ({ ...on, record })), fleet: vessels, coverage: [] } }
const event = (n: number, over: Partial<FleetEvent> = {}): FleetEvent => ({ vesselId: techVessel, vesselCode: 'FICTIONAL-V1', vesselName: 'Synthetic Tug', eventId: id(n), eventNo: `FICTIONAL-${n}`, category: 'NEAR_MISS', summary: 'FICTIONAL summary',
  operationContext: 'MOORING', state: 'CLOSED', severity: null, submittedAt: at, closedAt: at, investigationApproved: false, causes: [], uncertainties: [], barriers: [], actions: [], occurredAt: at, occurredOn: null, immediateAction: null, hasEvidence: false, requirement: null, fleetChange: null, notes: null, ...over })
const learned: Partial<FleetEvent> = { investigationApproved: true, causes: [{ statement: 'FICTIONAL interval not followed', verification: 'SUPPORTED' }], uncertainties: ['FICTIONAL load unknown'], barriers: [{ name: 'FICTIONAL inspection', performance: 'FAILED', reference: 'BAR-1' }] }
const fleet = (items: FleetEvent[], over = {}) => ({ state: 'AVAILABLE', reason: null, periodFrom: at, periodTo: '2026-11-25T00:00:00Z', asOf: at, items, metricState: 'PRIVACY_POLICY_UNCONFIGURED', notRecorded: ['EXPOSURE_HOURS'], ...over })
const status = (vesselId: string | null, over = {}) => ({ vesselId, asOf: at, offset: 0, limit: 25, hasMore: false, notRecorded: ['APPLICABILITY'], items: [{ vesselId: techVessel, vesselCode: 'FICTIONAL-V1', vesselName: 'Synthetic Tug', controlId: id(7), revision: 1,
  title: 'FICTIONAL control', definitionState: 'DRAFT', critical: null, ownerAssigned: false, frequency: null, evidencePolicy: null, verificationPolicy: null, verificationState: 'UNVERIFIED', timeState: 'UNKNOWN', effectiveness: 'UNKNOWN',
  requirements: [], missing: ['VERIFICATION_NOT_PERFORMED', 'FICTIONAL_NEW_REASON'], recordedAt: at, ownerRoles: [], verifierRoles: [], lastVerifiedAt: null, ...over }] })
const impact = (over = {}) => ({ periodFrom: at, periodTo: '2026-11-25T00:00:00Z', asOf: at, eventState: 'AVAILABLE', riskState: 'ACCESS_REQUIRED', notRecorded: ['RECOGNITION'],
  items: [{ kind: 'REPORT', vesselId: techVessel, vesselCode: 'FICTIONAL-V1', id: id(1), reference: 'FICTIONAL-1', title: 'FICTIONAL line parted', state: 'TRIAGED', recordedAt: at }], ...over })

const json = (value: unknown, code = 200) => new Response(JSON.stringify(value), { status: code })
function open(path: string, routes: Record<string, unknown>) {
  window.history.replaceState(null, '', path)
  const fetch = vi.fn(async (url: string) => {
    const route = new URL(url, 'https://synthetic.invalid').pathname.replace('/api/v1/', '')
    if (route === 'auth/session') return json({ authenticated: true, canRead: true, actorId: techActor, tenantId: techTenant, csrfToken: 'synthetic-csrf' })
    return Object.hasOwn(routes, route) ? json(routes[route]) : json({ code: 'permission_denied' }, 403)
  })
  vi.stubGlobal('fetch', fetch)
  render(<SafetyScreensWorkspace/>)
  return fetch
}
beforeEach(async () => { vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true); await changeAppLanguage('en', false) })
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })

describe('navigation and routes', () => {
  it.each([...vesselScreens, ...fleetScreens, 'management-of-change'])('%s opens at its 13.05 screen id in every navigation list', key => {
    expect(enterpriseDestinationKeys).toContain(key)
    expect(decodeEnterpriseNavigation({ destinations: [{ key, href: '/app/' + key }], canSearch: false, canWriteRegulatory: false }).destinations).toHaveLength(1)
    expect(isSeparateWorkspaceDestination('/app/' + key)).toBe(true)
  })
  it.each(vesselScreens)('%s keeps its vessel in the address', key => {
    expect(lensHref(key, techVessel)).toBe(`/app/${key}/${techVessel}`)
    expect(vesselContextHref(`/app/${key}/${techVessel}`, techTenant, 'Ship')).toBe(`/app/${key}/${techTenant}`)
    expect(readSafetyScreenRoute(`/app/${key}/${techVessel}`)).toEqual({ screen: key, vessel: techVessel, invalid: false })
  })
  it.each(fleetScreens)('%s refuses a vessel in the address instead of ignoring it', key => {
    expect(lensHref(key, techVessel)).toBe('/app/' + key)
    expect(readSafetyScreenRoute('/app/' + key)).toEqual({ screen: key, vessel: null, invalid: false })
    expect(readSafetyScreenRoute(`/app/${key}/${techVessel}`)?.invalid).toBe(true)
  })
  it('keeps the detail screen out of the menu and refuses unknown parameters', () => {
    expect(enterpriseDestinationKeys).not.toContain('control-effectiveness')
    expect(readSafetyScreenRoute(`/app/control-effectiveness/${techVessel}`)?.invalid).toBe(false)
    expect(readSafetyScreenRoute(`/app/safety-inbox/${techVessel}`, '?actorId=x')?.invalid).toBe(true)
    expect(readSafetyScreenRoute('/app/safety-inbox/not-a-guid')?.invalid).toBe(true)
    expect(readSafetyScreenRoute('/app/safety-events')).toBeNull()
  })
})

describe('strict contracts', () => {
  it('refuses a safety list with a person, an unread source or a missing source', () => {
    expect(decodeSafetyWork(work(), techVessel).items).toHaveLength(3)
    expect(() => decodeSafetyWork(work({ items: [row(1, { reportedBy: techActor })] }), techVessel)).toThrow()
    expect(() => decodeSafetyWork(work({ sources: sources({ DEFECT: { state: 'UNKNOWN' } }) }), techVessel)).toThrow()
    expect(() => decodeSafetyWork(work({ sources: sources().slice(1), items: [] }), techVessel)).toThrow()
    expect(() => decodeSafetyWork(work({ sources: sources({ DEPARTURE_DECISION: { state: 'ACCESS_REQUIRED' } }) }), techVessel)).toThrow()
    expect(() => decodeSafetyWork(work(), techTenant)).toThrow()
  })
  it('refuses a barrier condition, an undated effect, a metric and a score', () => {
    const [barrier] = controls().barriers, [effect] = controls().effectiveness
    expect(decodeSafetyControls(controls(), techVessel).barriers).toHaveLength(1)
    expect(() => decodeSafetyControls(controls({ barriers: [{ ...barrier, condition: 'HEALTHY' }] }), techVessel)).toThrow()
    expect(() => decodeSafetyControls(controls({ effectiveness: [{ ...effect, effectiveness: 'EFFECTIVE' }] }), techVessel)).toThrow()
    expect(decodeFleetSafety(fleet([event(1, learned)])).items).toHaveLength(1)
    expect(() => decodeFleetSafety(fleet([], { metricState: 'AVAILABLE' }))).toThrow()
    expect(() => decodeFleetSafety({ ...fleet([]), count: 1 })).toThrow()
    expect(() => decodeFleetSafety(fleet([event(1, { ...learned, investigationApproved: false })]))).toThrow()
    expect(() => decodeFleetSafety(fleet([event(1)], { state: 'UNKNOWN', reason: 'X' }))).toThrow()
    expect(() => decodeControlStatus(status(techVessel, { effectiveness: 'EFFECTIVE' }), techVessel)).toThrow()
    expect(() => decodeControlStatus(status(null), techVessel)).toThrow()
    expect(() => decodeSafetyImpact({ ...impact(), points: 10 })).toThrow()
  })
})

describe('shared rows', () => {
  it('places every step either on board or with an independent person, never in both', () => {
    expect([...shoreSteps, ...onboardSteps].sort()).toEqual([...workSteps].sort())
  })
  it('groups only records that at least two vessels share and orders the groups by name', () => {
    const elsewhere = { vesselId: otherVessel, vesselCode: 'FICTIONAL-V2' }
    expect(patterns([event(1), event(2)])).toEqual([]) // twice on one vessel is not a fleet pattern
    const found = patterns([event(1, { ...learned, category: 'SPILL' }), event(2, { ...learned, ...elsewhere, category: 'NEAR_MISS' }), event(3), event(4), event(5, { category: 'SPILL', ...elsewhere }), event(6, { category: null, ...elsewhere })])
    expect(found.map(g => [g.kind, g.value])).toEqual([['CATEGORY', 'NEAR_MISS'], ['CATEGORY', 'SPILL'], ['BARRIER', 'BAR-1']])
  })
})

describe('screens', () => {
  it('shows only the own steps in the inbox and never reads an empty inbox as a safe ship', async () => {
    open(`/app/safety-inbox/${techVessel}`, { 'hse/safety-work/fleet': workFleet() })
    const table = await screen.findByRole('table')
    expect(table).toHaveTextContent('FICTIONAL-3'); expect(table).toHaveTextContent('Overdue'); expect(table).not.toHaveTextContent('FICTIONAL-1'); expect(table).not.toHaveTextContent('FICTIONAL-2')
    expect(screen.getByRole('note')).toHaveTextContent('Confidential reports are never shown or counted here.')
  })
  it('opens the inbox on every vessel with a vessel column, opens the record at its owner and shows no record count', async () => {
    const fetch = open('/app/safety-inbox', { 'hse/safety-work/fleet': workFleet({ items: [row(3, { owner: 'DEFECT', state: 'DETECT', nextAction: 'CONTINUE_DEFECT', mine: true, vesselId: otherVessel })] }) })
    const main = await screen.findByTestId('safety-inbox'), line = (await screen.findByText('FICTIONAL-3')).closest('tr')!
    expect(line).toHaveTextContent('FICTIONAL-V2 · Synthetic Ship'); expect(await rowCommands(main, 'FICTIONAL-3')).toEqual(['View']); expect(main).not.toHaveTextContent(/1.1 of 1/)
    expect(fetch.mock.calls.filter(([url]) => url.includes('safety-work')).map(([url]) => url)).toEqual(['/api/v1/hse/safety-work/fleet'])
    expect(() => decodeSafetyWorkFleet(workFleet({ items: [row(1, { vesselId: id(77) })] }), null)).toThrow()
    expect(() => decodeSafetyWorkFleet(workFleet({ items: [row(1, { vesselId: otherVessel })] }), techVessel)).toThrow()
  })
  it('says what an inbox without own steps does not mean and names the sources that were not read', async () => {
    open(`/app/safety-inbox/${techVessel}`, { 'hse/safety-work/fleet': workFleet({ items: [row(1)], sources: sources({ DEFECT: { state: 'UNKNOWN', reason: 'PROJECTION_UNAVAILABLE' }, CHANGE: { state: 'ACCESS_REQUIRED' } }) }) })
    expect(await screen.findByText(/This does not mean the ship has no open safety matter/)).toBeInTheDocument()
    expect(screen.getByText(/Management of change: Access required/)).toBeInTheDocument(); expect(screen.getByText(/Source unavailable: unknown, not zero/)).toBeInTheDocument()
  })
  it('shows a finished change as waiting for the impact assessment and never as an own step', async () => {
    open(`/app/safety-command/${techVessel}`, { 'hse/safety-work': work({ items: [row(8, { owner: 'CHANGE', state: 'DRAFT', nextAction: 'AWAIT_IMPACT' })] }) })
    expect(await screen.findByText('The impact assessment is missing or not complete')).toBeInTheDocument(); expect(screen.queryByText('Your step')).toBeNull()
    expect(() => decodeSafetyWork(work({ items: [row(8, { owner: 'CHANGE', nextAction: 'AWAIT_IMPACT', mine: true })] }), techVessel)).toThrow()
  })
  it('shows a change with its next step and opens it on its lead vessel', async () => {
    const lead = id(90), change = row(7, { owner: 'CHANGE', vesselId: lead, state: 'IN_REVIEW', nextAction: 'APPROVE_CHANGE' })
    open(`/app/dpa-bridge/${techVessel}`, { 'hse/safety-work': work({ items: [change] }) })
    expect(await rowCommands(await screen.findByTestId('dpa-bridge'), 'FICTIONAL-7')).toEqual(['View']); expect(ownerHref('CHANGE', lead, id(7))).toBe(`/app/management-of-change/${lead}?id=${id(7)}`); expect(screen.getByText('Final approval')).toBeInTheDocument()
    expect(screen.queryByText(/Management of change: Unknown/)).toBeNull()
    expect(() => decodeSafetyWork(work({ items: [row(1, { vesselId: lead })] }), techVessel)).toThrow()
  })
  it('lists every open record in safety command without a record counter', async () => {
    open(`/app/safety-command/${techVessel}`, { 'hse/safety-work': work() })
    const main = await screen.findByTestId('safety-command'), table = await within(main).findByRole('table')
    expect(within(table).getAllByRole('row')).toHaveLength(4); expect(main).not.toHaveTextContent('3 / 3')
    expect(await rowCommands(main, 'FICTIONAL-2')).toEqual(['View'])
  })
  it.each([['safety-command', ['FICTIONAL-1', 'FICTIONAL-3']], ['dpa-bridge', ['FICTIONAL-1']], ['masters-command', ['FICTIONAL-3']]] as const)('opens %s on every vessel with a vessel column and its own steps only', async (path, shown) => {
    open(`/app/${path}`, { 'hse/safety-work/fleet': workFleet({ items: [row(1, { vesselId: otherVessel }), row(3, { owner: 'SAFETY_ACTION', key: id(33), state: 'OPEN', nextAction: 'COMPLETE_ACTION', vesselId: otherVessel })] }) })
    const table = await within(await screen.findByTestId(path)).findByRole('table')
    expect(table).toHaveTextContent('FICTIONAL-V2 · Synthetic Ship')
    for (const n of ['FICTIONAL-1', 'FICTIONAL-3']) if ((shown as readonly string[]).includes(n)) expect(table).toHaveTextContent(n); else expect(table).not.toHaveTextContent(n)
    // The vessel choice opens the page of that vessel, with its decisions and duty.
    expect(screen.getByRole('option', { name: 'FICTIONAL-V2 · Synthetic Ship' })).toHaveValue(otherVessel); expect(screen.queryByRole('region', { name: 'Master decisions' })).toBeNull()
  })
  it('splits the open steps between the DPA bridge and the Master without an invented acknowledgement', async () => {
    open(`/app/dpa-bridge/${techVessel}`, { 'hse/safety-work': work() })
    const table = await screen.findByRole('table')
    expect(table).toHaveTextContent('FICTIONAL-1'); expect(table).not.toHaveTextContent('FICTIONAL-3')
    expect(screen.getByRole('region', { name: 'Master decisions' })).toHaveTextContent('20 Nov 2026 – 21 Nov 2026'); // Without an answer of the emergency records nothing claims an acknowledgement.
    expect(await screen.findByTestId('shore-support')).toBeInTheDocument(); expect(screen.queryByText('Acknowledged')).toBeNull()
  })
  it('does not confirm a Master duty without a recorded appointment', async () => {
    open(`/app/masters-command/${techVessel}`, { 'hse/safety-work': work() })
    expect(await screen.findByText(/No current Master appointment is recorded/)).toBeInTheDocument()
    const table = screen.getByRole('table'); expect(table).toHaveTextContent('FICTIONAL-3'); expect(table).not.toHaveTextContent('FICTIONAL-1')
  })
  it('keeps a barrier with a failed observation at unknown', async () => {
    open(`/app/safety-barrier-health/${techVessel}`, { 'hse/safety-controls/fleet': controlsFleet() })
    const barrier = (await screen.findByText('BAR-1')).closest('tr')!
    expect(barrier.querySelector('[data-state="UNKNOWN"]')).toHaveTextContent('Unknown'); expect(barrier).toHaveTextContent('FICTIONAL mooring inspection'); expect(barrier).toHaveTextContent('FICTIONAL-V1')
    await userEvent.dblClick(screen.getByText('BAR-1')); expect(await screen.findByTestId('barrier-record')).toHaveTextContent('FICTIONAL-RA')
  })
  it('shows a verified action as pending until a person reviewed its effect', async () => {
    open(`/app/control-effectiveness/${techVessel}`, { 'hse/safety-controls/fleet': controlsFleet() })
    const action = (await screen.findByText('FICTIONAL inspect')).closest('tr')!
    expect(action.querySelector('[data-state="PENDING"]')).toHaveTextContent('Pending'); expect(screen.getByText(/Access required: not shown/)).toBeInTheDocument()
  })
  it('opens the control effectiveness on every vessel with a vessel column', async () => {
    open('/app/control-effectiveness', { 'hse/safety-controls/fleet': controlsFleet() })
    const action = (await screen.findByText('FICTIONAL inspect')).closest('tr')!
    expect(action).toHaveTextContent('FICTIONAL-V1'); expect(screen.getByRole('combobox', { name: 'Vessel' })).toBeInTheDocument()
  })
  it('reads the fleet only for a chosen period and shows records instead of numbers', async () => {
    const fetch = open('/app/safety-performance', { 'hse/fleet-safety': fleet([event(1)]) })
    const show = await screen.findByRole('button', { name: 'Show' })
    expect(fetch.mock.calls.some(([url]) => String(url).includes('fleet-safety'))).toBe(false)
    await userEvent.setup().click(show)
    expect(await screen.findByRole('table')).toHaveTextContent('FICTIONAL-1'); expect(screen.getByTestId('safety-performance')).not.toHaveTextContent('1 / 1')
    expect(screen.getByText(/No number, rate, trend or comparison is shown/)).toBeInTheDocument()
  })
  it('shares only independently approved investigations as learning', async () => {
    open('/app/fleet-learning', { 'hse/fleet-safety': fleet([event(1), event(2, learned)]) })
    await userEvent.setup().click(await screen.findByRole('button', { name: 'Show' }))
    const panel = await screen.findByRole('region', { name: 'FICTIONAL-2 · FICTIONAL summary' })
    expect(panel).toHaveTextContent('FICTIONAL interval not followed'); expect(panel).toHaveTextContent('FICTIONAL load unknown')
    expect(screen.queryByRole('region', { name: 'FICTIONAL-1 · FICTIONAL summary' })).toBeNull()
  })
  it('shows requirement, fleet change, evidence and the people of an action by role', async () => {
    const action = { id: id(60), title: 'FICTIONAL inspect', kind: 'CORRECTIVE', state: 'VERIFIED', effectiveness: 'EFFECTIVE', dueDate: '2026-11-22', overdue: false, ownerRoles: ['master'], verifierRoles: ['dpa-hseq'], verifiedAt: at, reviewedAt: at, review: 'FICTIONAL no repeat seen' }
    const one = event(2, { ...learned, immediateAction: 'FICTIONAL area closed', hasEvidence: true, requirement: 'FICTIONAL SMS 7', fleetChange: 'FICTIONAL new interval', notes: 'FICTIONAL note', actions: [action] })
    open('/app/fleet-learning', { 'hse/fleet-safety': fleet([one]) }); await userEvent.setup().click(await screen.findByRole('button', { name: 'Show' }))
    const panel = await screen.findByRole('region', { name: 'FICTIONAL-2 · FICTIONAL summary' })
    for (const text of ['FICTIONAL area closed', 'FICTIONAL SMS 7', 'FICTIONAL new interval', 'FICTIONAL note', 'A file is attached.', 'Owner: Master', 'FICTIONAL no repeat seen']) expect(panel).toHaveTextContent(text)
    // A person, a text of an unapproved investigation and a verification of an open action are refused.
    for (const bad of [{ ...one, actions: [{ ...action, ownerRoles: [techActor.toUpperCase()] }] }, event(3, { notes: 'FICTIONAL draft' }), { ...one, actions: [{ ...action, state: 'OPEN' }] }]) expect(() => decodeFleetSafety(fleet([bad]))).toThrow()
  })
  it('shows who is responsible for an action and who verified a control, by role', async () => {
    // QA-027: who acts and who verifies stay in sight; requirement and evidence are chosen in the column chooser (kept for this tab).
    window.sessionStorage.setItem('poseidon.grid.columns.safety-command', JSON.stringify({ requirement: true, evidence: true }))
    open(`/app/safety-command/${techVessel}`, { 'hse/safety-work': work({ items: [row(3, { owner: 'SAFETY_ACTION', key: id(33), state: 'COMPLETED', nextAction: 'VERIFY_ACTION', ownerRoles: ['master'], requirement: 'FICTIONAL SMS 7', hasEvidence: true })] }) })
    try {
      const table = await screen.findByRole('table'); expect(table).toHaveTextContent('Master'); expect(table).toHaveTextContent('FICTIONAL SMS 7'); expect(table).toHaveTextContent('A file is attached.')
    } finally { window.sessionStorage.removeItem('poseidon.grid.columns.safety-command') }
  })
  it('does not read a missing fleet pattern as a missing risk', async () => {
    open('/app/fleet-risk-clusters', { 'hse/fleet-safety': fleet([event(1)]) })
    await userEvent.setup().click(await screen.findByRole('button', { name: 'Show' }))
    expect(await screen.findByText(/No event type or barrier reference is shared by two or more vessels/)).toBeInTheDocument()
    expect(screen.getByText(/not a finding, a cause or a risk score/)).toBeInTheDocument()
  })
  it('shows an unverified control with unknown criticality on the fleet and the vessel screen', async () => {
    open('/app/fleet-control-tower', { 'hse/control-status': status(null) })
    const control = (await screen.findByText(/FICTIONAL control/)).closest('tr')!
    expect(control).toHaveTextContent('FICTIONAL-V1'); expect(control.querySelector('[data-state="UNVERIFIED"]')).toBeInTheDocument(); expect(control).toHaveTextContent('No person has verified it')
    // QA-017: a code without a label never gets a guessed sentence: its own words, with the technical code on the label.
    expect(control.querySelector('[data-code="FICTIONAL_NEW_REASON"]')).toHaveTextContent('Fictional new reason'); expect(control.querySelector('[data-code="VERIFICATION_NOT_PERFORMED"]')).not.toHaveTextContent('VERIFICATION_NOT_PERFORMED')
  })
  it('opens the control status on all vessels without asking for a vessel (OP-01)', async () => {
    open('/app/safety-intelligence', { 'hse/control-status': status(null) })
    const control = (await screen.findByText(/FICTIONAL control/)).closest('tr')!
    expect(control).toHaveTextContent('FICTIONAL-V1')
  })
  it('shows the own contribution without points, rank or the own confidential reports', async () => {
    open('/app/my-safety-impact', { 'hse/my-safety-impact': impact() })
    await userEvent.setup().click(await screen.findByRole('button', { name: 'Show' }))
    expect(await screen.findByRole('table')).toHaveTextContent('Report submitted'); expect(screen.getByText(/Your confidential reports are not shown here/)).toBeInTheDocument()
    expect(screen.getByText(/Recognition:/)).toHaveTextContent('Unknown')
  })
  it('reads a refused source as refused, not as an empty list', async () => {
    open(`/app/safety-command/${techVessel}`, {})
    expect(await screen.findByText('You do not have the server permission for this action or record.')).toBeInTheDocument(); expect(screen.queryByText('No records.')).toBeNull()
  })
})

// PO6-D (PO UAT 23.12.2026 "Sayfalama yok"): every safety list shows the standard page size choice and page navigator, never a record count.
describe('PO6-D paging', () => {
  it.each([
    ['safety-command', { 'hse/safety-work/fleet': workFleet() }],
    ['dpa-bridge', { 'hse/safety-work/fleet': workFleet() }],
    ['masters-command', { 'hse/safety-work/fleet': workFleet() }],
    ['safety-inbox', { 'hse/safety-work/fleet': workFleet() }],
    ['fleet-control-tower', { 'hse/control-status': status(null) }],
    ['control-effectiveness', { 'hse/safety-controls/fleet': controlsFleet() }],
    ['safety-barrier-health', { 'hse/safety-controls/fleet': controlsFleet() }],
  ] as const)('shows the page navigator on %s', async (path, routes) => {
    open(`/app/${path}`, routes)
    const main = await screen.findByTestId(path)
    await within(main).findByRole('table')
    const pager = await within(main).findByTestId('grid-pager')
    expect(within(pager).getByRole('navigation')).toBeInTheDocument()
    expect(within(pager).getByLabelText('Per page')).toHaveValue('25')
    expect(within(pager).getByRole('button', { name: 'Next' })).toBeDisabled()
    expect(main).not.toHaveTextContent(/\d+–\d+ \/ \d+/)
  })
  it('moves to the next page of a long list', async () => {
    open('/app/safety-command', { 'hse/safety-work/fleet': workFleet({ items: Array.from({ length: 30 }, (_, n) => row(100 + n, { vesselId: otherVessel })) }) })
    const main = await screen.findByTestId('safety-command'), pager = await within(main).findByTestId('grid-pager')
    expect(within(main).getAllByRole('row').filter(r => r.hasAttribute('data-row-key'))).toHaveLength(25)
    await userEvent.setup().click(within(pager).getByRole('button', { name: 'Next' }))
    expect(within(main).getAllByRole('row').filter(r => r.hasAttribute('data-row-key'))).toHaveLength(5)
    expect(pager).toHaveTextContent('Page 2')
    // 64.01: neither the record count nor the number of pages is shown.
    expect(pager).not.toHaveTextContent(/of 2|\/ 2/)
    expect(within(pager).queryByRole('button', { name: 'Last' })).toBeNull()
  })
})
