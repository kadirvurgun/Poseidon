import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { changeAppLanguage } from '../i18n'
import { CommandDashboardWorkspace, factText, rowStateText } from './CommandDashboardWorkspace'
import type { CommandRow } from './command-dashboard-api'
import { VoyageRecordsPanel } from './VoyageRecordsPanel'
import { formatInstant } from '../lib/datetime'

// SCREENS-VOYAGE UI. Synthetic values only.
const ship = '11111111-1111-4111-8111-111111111111', actor = '22222222-2222-4222-8222-222222222222', record = '33333333-3333-4333-8333-333333333333', role = '44444444-4444-4444-8444-444444444444'
const at = '2026-12-04T08:00:00+00:00', later = '2026-12-04T12:00:00+00:00'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const content = { department: 'DECK', watchStart: at, watchEnd: later, outgoingAssignmentId: null, incomingAssignmentId: null, navigationState: 'MOORED', traffic: null, visibility: null, machinery: 'FICTIONAL machinery', openOperations: 'none', standingOrders: 'FICTIONAL orders', notes: null }
const handover = (patch: Record<string, unknown> = {}) => ({ id: record, state: 'OFFERED', revision: 2, acceptedRevision: null, version: 7, content, missingFields: [], preparedByYou: false, savedAt: at, ...patch })
const handovers = (item: unknown, patch: Record<string, unknown> = {}) => ({ vesselId: ship, items: [item], truncated: false, crewState: 'WITHHELD', crew: [], canPrepare: true, canSign: true, canAccept: true, departments: ['DECK', 'ENGINE'],
  navigationStates: ['UNDERWAY', 'OTHER'], unprovenSources: ['WATCH_FITNESS_NOT_ASSESSED'], ...patch })
const step = (patch: Record<string, unknown> = {}) => ({ revision: 2, state: 'OFFERED', action: 'OFFER', reason: null, standingOrdersAcknowledged: false, takenOverAt: null, actorId: actor, actorIsYou: false, savedAt: at, content, ...patch })
const plan = { code: 'FIC-V1', fromPort: 'FICTIONAL port A', toPort: 'FICTIONAL port B', plannedDepartureAt: at, plannedArrivalAt: later, notes: null }
const voyage = (patch: Record<string, unknown> = {}) => ({ id: record, state: 'PLANNED', phase: 'UNDERWAY', revision: 3, version: 9, content: plan, actualDepartureAt: at, actualArrivalAt: null, missingFields: [], savedAt: at, closedRevision: null, ...patch })
const point = (component: string, reason: string, patch: Record<string, unknown> = {}) => ({ component, accessRequired: false, result: 'UNKNOWN', reason, count: 1, ...patch })
const withheld = (component: string) => ({ component, accessRequired: true, result: null, reason: null, count: null })
const checklist = point('checklist', 'ARRIVAL_CHECKLIST_NOT_APPROVED'), confidential = point('safety', 'CONFIDENTIAL_REPORTS_NOT_INCLUDED')
const assessment = (patch: Record<string, unknown> = {}) => ({ id: role, voyageId: record, voyageRevision: 3, sequence: 1, mode: 'CURRENT', state: 'REVIEW_REQUIRED', items: [confidential, checklist], current: true, actorId: actor, actorIsYou: true, recordedAt: at, rule: null, answers: [], validUntil: null, ...patch })
const question = { key: 'Q-1', text: 'FICTIONAL question', area: 'port', required: true, allowNotApplicable: true }
const rule = (kind: string, patch: Record<string, unknown> = {}) => ({ id: actor, kind, revision: 4, state: 'APPROVED', title: 'FICTIONAL rule', basis: 'FICTIONAL basis', items: [question], acceptableAreas: ['crew'], validityMinutes: 60, requireDeparture: false, approvedAt: at, ...patch })
const answer = { key: 'Q-1', answer: 'YES', note: null }
const arrival = (patch: Record<string, unknown> = {}, assessed: unknown[] = [assessment()], row: Record<string, unknown> = {}) => ({ vesselId: ship, voyages: [{ voyage: voyage(), refusal: null, assessments: assessed, decisions: [], decisionSequence: 0, releaseRefusal: 'arrival_release_closed', releaseConditions: [], ...row }], truncated: false, canAssess: true, canDecide: true,
  authorities: [{ id: role, roleId: actor, duty: 'Master' }], checklist: null, ...patch })

let replies: Record<string, unknown>, sent: { path: string; body: Record<string, unknown>; headers: Record<string, string> }[]
beforeEach(async () => {
  await changeAppLanguage('en', false); sent = []; replies = {}
  vi.stubGlobal('fetch', vi.fn(async (input: string, init?: RequestInit) => {
    const path = String(input).replace(/^.*\/api\/v1\//, '')
    if (path === 'auth/session') return json({ authenticated: true, canRead: true, actorId: actor, tenantId: ship, csrfToken: 'synthetic-only' })
    if (init?.method === 'POST') { sent.push({ path, body: JSON.parse(String(init.body)), headers: init.headers as Record<string, string> }); return json({ id: record, revision: 3, version: 8, replayed: false }) }
    return Object.hasOwn(replies, path) ? json(replies[path]) : json({ code: 'resource_not_found' }, 404)
  }))
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })
const watches = `vessels/${ship}/watch-handovers`, voyages = `vessels/${ship}/voyages`, arrivals = `vessels/${ship}/arrival-assessments`

it('lets the relieving officer accept only after the standing orders are acknowledged', async () => {
  replies[watches] = handovers(handover()); replies[`${watches}/${record}`] = { handover: handover(), history: [step()], historyTruncated: false, canPrepare: true, canSign: true, canAccept: true }
  render(<VoyageRecordsPanel screen="watch-handover" vessel={ship} language="en"/>)
  fireEvent.click(await screen.findByRole('button', { name: /^Deck/ }))
  const form = await screen.findByRole('form', { name: 'Accept the handover', hidden: true }), submit = within(form).getByRole('button', { hidden: true })
  expect(submit).toBeDisabled()
  fireEvent.click(within(form).getByRole('checkbox', { hidden: true }))
  await waitFor(() => expect(submit).toBeEnabled()); fireEvent.submit(form)
  await waitFor(() => expect(sent).toHaveLength(1))
  expect(sent[0]).toMatchObject({ path: `${watches}/${record}/state`, body: { expectedVersion: 7, action: 'ACCEPT', standingOrdersAcknowledged: true, takenOverAt: null }, headers: { 'X-CSRF-TOKEN': 'synthetic-only' } })
  expect(sent[0].headers['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
})

it('offers no signature to the preparer and no edit of an accepted handover', async () => {
  replies[watches] = handovers(handover({ preparedByYou: true }))
  const { unmount } = render(<VoyageRecordsPanel screen="watch-handover" vessel={ship} language="en"/>)
  fireEvent.click(await screen.findByRole('button', { name: /^Deck/ }))
  expect(screen.getByText(/You worked on this handover/)).toBeInTheDocument(); expect(screen.queryByRole('form', { name: 'Accept the handover', hidden: true })).toBeNull(); unmount()
  replies[watches] = handovers(handover({ state: 'ACCEPTED', acceptedRevision: 2 }))
  render(<VoyageRecordsPanel screen="watch-handover" vessel={ship} language="en"/>)
  fireEvent.click(await screen.findByRole('button', { name: /^Deck/ }))
  expect(screen.getByRole('form', { name: 'Start a correction', hidden: true })).toBeInTheDocument(); expect(screen.queryByRole('form', { name: 'Edit draft', hidden: true })).toBeNull()
})

it('offers no offer and no correction to an account that cannot sign', async () => {
  for (const item of [handover({ state: 'DRAFT' }), handover({ state: 'ACCEPTED', acceptedRevision: 2 })]) {
    for (const canSign of [true, false]) {
      replies[watches] = handovers(item, { canSign, canAccept: canSign })
      const { unmount } = render(<VoyageRecordsPanel screen="watch-handover" vessel={ship} language="en"/>)
      fireEvent.click(await screen.findByRole('button', { name: /^Deck/ }))
      expect(screen.queryAllByRole('button', { name: /Offer the handover/, hidden: true }).length + screen.queryAllByRole('form', { name: 'Start a correction', hidden: true }).length > 0).toBe(canSign); unmount()
    }
  }
  replies[watches] = handovers(handover(), { canPrepare: false }); render(<VoyageRecordsPanel screen="watch-handover" vessel={ship} language="en"/>)
  expect(await screen.findByRole('alert')).toBeInTheDocument()
})

it('refuses a handover shown as accepted without its accepted version', async () => {
  replies[watches] = handovers(handover({ state: 'ACCEPTED', acceptedRevision: null }))
  render(<VoyageRecordsPanel screen="watch-handover" vessel={ship} language="en"/>)
  expect(await screen.findByRole('alert')).toBeInTheDocument(); expect(screen.queryByText('Accepted')).toBeNull()
})

it('records an actual time apart from the plan and refuses a phase without its time', async () => {
  const item = voyage({ phase: 'NOT_OBSERVED', actualDepartureAt: null })
  replies[voyages] = { vesselId: ship, items: [item], truncated: false, canWrite: true, livePosition: 'NOT_CONFIGURED', closureRule: null }
  replies[`${voyages}/${record}`] = { voyage: item, history: [], historyTruncated: false, canWrite: true, closures: [], canClose: false, portCalls: [], portList: null }
  const { unmount } = render(<VoyageRecordsPanel screen="voyage-live" vessel={ship} language="en"/>)
  fireEvent.click(await screen.findByRole('button', { name: /FIC-V1/ }))
  const form = screen.getByRole('form', { name: 'Record the actual departure', hidden: true })
  fireEvent.change(within(form).getByLabelText(/Actual time/), { target: { value: '2026-12-04T09:30' } }); fireEvent.submit(form)
  await waitFor(() => expect(sent).toHaveLength(1))
  expect(sent[0]).toMatchObject({ path: `${voyages}/${record}/actuals`, body: { expectedVersion: 9, event: 'DEPARTURE', occurredAt: '2026-12-04T09:30:00.000Z', reason: null } }); unmount()
  replies[voyages] = { vesselId: ship, items: [voyage({ phase: 'ARRIVED' })], truncated: false, canWrite: true, livePosition: 'NOT_CONFIGURED', closureRule: null }
  render(<VoyageRecordsPanel screen="voyage-live" vessel={ship} language="en"/>)
  expect(await screen.findByRole('alert')).toBeInTheDocument()
})

it('keeps the arrival release closed without a company checklist and offers only hold and deny', async () => {
  replies[arrivals] = arrival()
  render(<VoyageRecordsPanel screen="arrival-readiness" vessel={ship} language="en"/>)
  expect(await screen.findByText(/The Master can record only Hold or Deny/)).toBeInTheDocument(); expect(screen.getByText(/The company has no approved arrival checklist/)).toBeInTheDocument()
  expect(screen.getByRole('button', { name: 'Open company rules' })).toBeEnabled(); expect(screen.queryByRole('form', { name: 'Release', hidden: true })).toBeNull()
  const form = screen.getByRole('form', { name: 'Record Master decision', hidden: true }), select = within(form).getByLabelText(/Record Master decision/, { selector: 'select' })
  expect([...select.querySelectorAll('option')].map(o => o.getAttribute('value'))).toEqual(['', 'HOLD', 'DENY'])
  fireEvent.click(screen.getByRole('button', { name: 'Assess the arrival now' }))
  await waitFor(() => expect(sent[0]).toMatchObject({ path: `${voyages}/${record}/arrival-assessments`, body: { expectedVersion: 9, ruleId: null, answers: null } }))
})

it('names a component without its source right and says that confidential reports are not included', async () => {
  replies[arrivals] = arrival({}, [assessment({ state: 'BLOCKED', items: [confidential, checklist, withheld('crew'), withheld('technical')] })])
  const { container } = render(<VoyageRecordsPanel screen="arrival-readiness" vessel={ship} language="en"/>)
  expect(await screen.findByText(/Confidential reports are not part of this assessment/)).toBeInTheDocument()
  expect([...container.querySelectorAll('[data-result="ACCESS_REQUIRED"]')].map(x => x.textContent)).toEqual([expect.stringMatching(/Access required: not shown$/), expect.stringMatching(/Access required: not shown$/)])
})

it('refuses a withheld component that still carries a fact, and a positive safety result', async () => {
  const pass = point('safety', 'NO_OPEN_HIGH_SEVERITY_EVENT', { result: 'PASS' })
  for (const items of [[confidential, checklist, { ...withheld('crew'), count: 2 }], [confidential, checklist, withheld('port')], [confidential, checklist, withheld('crew'), point('crew', 'FICTIONAL')], [confidential, pass, checklist], [checklist],
    [confidential, checklist, point('crew', 'FICTIONAL', { result: 'FAIL' })]]) {
    replies[arrivals] = arrival({}, [assessment({ items })])
    const { unmount } = render(<VoyageRecordsPanel screen="arrival-readiness" vessel={ship} language="en"/>)
    expect(await screen.findByRole('alert')).toBeInTheDocument(); unmount()
  }
})

it('refuses a ready or releasable assessment without the company checklist and a list without the missing checklist', async () => {
  for (const bad of [arrival({}, [assessment({ state: 'READY' })]), arrival({}, [assessment()], { releaseRefusal: null }), arrival({}, [assessment({ state: 'READY', rule: rule('ARRIVAL_CHECKLIST'), answers: [answer], validUntil: later })]), arrival({}, [assessment({ rule: rule('ARRIVAL_CHECKLIST'), answers: [], validUntil: later })]), arrival({}, [assessment({ items: [] })]), arrival({}, [assessment({ voyageRevision: 2 })])]) {
    replies[arrivals] = bad
    const { unmount } = render(<VoyageRecordsPanel screen="arrival-readiness" vessel={ship} language="en"/>)
    expect(await screen.findByRole('alert')).toBeInTheDocument(); unmount()
  }
})

it('answers the company checklist and releases only with a safeguard of the Master for each open point', async () => {
  const checklistRule = rule('ARRIVAL_CHECKLIST'), open = [confidential, point('crew', 'FICTIONAL_OPEN'), point('port', 'CHECKLIST:Q-1', { result: 'PASS' })]
  replies[arrivals] = arrival({ checklist: checklistRule }, [assessment({ items: open, rule: checklistRule, answers: [answer], validUntil: later })], { releaseRefusal: null, releaseConditions: ['crew'] })
  render(<VoyageRecordsPanel screen="arrival-readiness" vessel={ship} language="en"/>)
  const assess = await screen.findByRole('form', { name: 'Assess the arrival now', hidden: true }); expect(screen.getAllByText(/Defined by the company: FICTIONAL rule, version 4/).length).toBeGreaterThan(0)
  fireEvent.change(within(assess).getByLabelText('Answer: FICTIONAL question'), { target: { value: 'UNKNOWN' } }); fireEvent.submit(assess)
  await waitFor(() => expect(sent).toHaveLength(1)); expect(sent[0].body).toEqual({ expectedVersion: 9, ruleId: actor, answers: [{ key: 'Q-1', answer: 'UNKNOWN', note: null }] })
  const release = await screen.findByRole('form', { name: 'Release', hidden: true }); await waitFor(() => expect(within(release).getByRole('button', { name: 'Release', hidden: true })).toBeEnabled())
  const reason = (label: RegExp, value: string) => fireEvent.change(within(release).getByLabelText(label), { target: { value } })
  fireEvent.change(release.querySelector('select')!, { target: { value: role } }); reason(/^Reason/, 'FICTIONAL release reason'); fireEvent.submit(release); expect(sent).toHaveLength(1)
  reason(/^Safeguard: /, 'FICTIONAL safeguard text'); fireEvent.submit(release)
  await waitFor(() => expect(sent).toHaveLength(2))
  expect(sent[1]).toMatchObject({ path: `vessels/${ship}/arrival-assessments/${role}/decisions`, body: { decision: 'RELEASE', authorityId: role, reason: 'FICTIONAL release reason', conditions: [{ component: 'crew', safeguard: 'FICTIONAL safeguard text' }] } })
})

it('closes a voyage with the company rule and shows the rule version of an earlier closing', async () => {
  const item = voyage({ phase: 'ARRIVED', actualArrivalAt: later }), closing = rule('VOYAGE_CLOSURE_RULE')
  replies[voyages] = { vesselId: ship, items: [item], truncated: false, canWrite: true, livePosition: 'NOT_CONFIGURED', closureRule: closing }
  replies[`${voyages}/${record}`] = { voyage: item, history: [], historyTruncated: false, canWrite: true, canClose: true, portCalls: [], portList: null, closures: [{ revision: 2, rule: { ...closing, revision: 1, state: 'SUPERSEDED' }, answers: [answer], actorId: actor, actorIsYou: false, recordedAt: at }] }
  const { container } = render(<VoyageRecordsPanel screen="voyage-live" vessel={ship} language="en"/>)
  fireEvent.click(await screen.findByRole('button', { name: /FIC-V1/ }))
  const form = await screen.findByRole('form', { name: 'Close the voyage', hidden: true }), submit = within(form).getByRole('button', { name: 'Close the voyage', hidden: true }); expect(submit).toBeDisabled()
  expect(container.querySelector('[data-closure="2"] [data-rule-revision="1"]')).toHaveTextContent('Superseded')
  fireEvent.change(within(form).getByLabelText('Answer: FICTIONAL question'), { target: { value: 'YES' } }); fireEvent.change(within(form).getByLabelText(/^Reason/), { target: { value: 'FICTIONAL closing reason' } })
  await waitFor(() => expect(submit).toBeEnabled()); fireEvent.submit(form); await waitFor(() => expect(sent).toHaveLength(1))
  expect(sent[0]).toMatchObject({ path: `${voyages}/${record}/closure`, body: { expectedVersion: 9, ruleId: actor, answers: [answer], reason: 'FICTIONAL closing reason' } })
})

it('replaces the own list of the screen by the panel and names the same records on other screens', async () => {
  const row: CommandRow = { section: 'voyage', kind: 'Voyage', sourceId: record, vesselId: ship, reference: 'FIC-V1', title: 'A - B', state: 'PLANNED', severity: null, dueDate: null, at: '2026-12-04T08:00:00Z', reasons: ['PHASE_UNDERWAY'],
    href: `/app/voyage-live?vessel=${ship}`, facts: [{ key: 'planned_departure', value: '2026-12-04 08:00Z' }] }
  const dashboard = { contractVersion: 'command-dashboard.v1', screenId: 'voyage-live', scope: 'VESSEL_REQUIRED', asOf: '2026-12-04T08:00:00Z', vesselId: ship, vessels: [{ id: ship, code: 'FIC-1', name: 'FICTIONAL ship', kind: 'Ship' }], context: [],
    openTasks: { value: null, partial: false }, indicators: [], queue: [], links: [], canSearch: false, sections: [{ key: 'voyage', group: 'OPERATIONS', kind: 'RECORD', state: 'AVAILABLE', reason: null, readVessels: 1, expectedVessels: 1, total: 1, partial: false, coverage: null, rows: [row] }] }
  replies[`command-dashboards/voyage-live?vesselId=${ship}`] = dashboard
  replies[voyages] = { vesselId: ship, items: [voyage()], truncated: false, canWrite: false, livePosition: 'NOT_CONFIGURED', closureRule: null }
  history.replaceState(null, '', `/app/voyage-live?vessel=${ship}`)
  const { container } = render(<CommandDashboardWorkspace/>)
  expect(await screen.findByTestId('voyage-records')).toBeInTheDocument(); expect(container.querySelector('[data-section="voyage"]')).toBeNull(); expect(screen.queryByText(/This page only reads/)).toBeNull()
  expect(rowStateText('en', row)).toBe('Planned'); expect(factText('en', 'Voyage', row.facts[0])).toEqual({ label: 'Planned departure', value: formatInstant('2026-12-04T08:00:00Z') })
  expect(rowStateText('en', { ...row, kind: 'WatchHandover', state: 'OFFERED' })).toBe('Offered')
})

it('plans the port calls of a voyage from the approved port list of the company', async () => {
  const item = voyage(), ports = rule('PORT_LIST', { items: [{ key: 'FIC-NORTH', text: 'FICTIONAL port North', area: null, required: null, allowNotApplicable: null }], acceptableAreas: [], validityMinutes: null, requireDeparture: null })
  const call = { id: role, revision: 2, version: 5, content: { sequence: 1, portCode: 'FIC-OLD', terminal: null, plannedArrivalAt: at, plannedDepartureAt: null, notes: null }, portName: 'FICTIONAL port Old', portInList: false, withdrawn: false, savedAt: at }
  const view = { voyage: item, history: [], historyTruncated: false, canWrite: true, closures: [], canClose: false, portCalls: [call], portList: ports }
  replies[voyages] = { vesselId: ship, items: [item], truncated: false, canWrite: true, livePosition: 'NOT_CONFIGURED', closureRule: null }; replies[`${voyages}/${record}`] = view
  const { unmount } = render(<VoyageRecordsPanel screen="voyage-live" vessel={ship} language="en"/>)
  fireEvent.click(await screen.findByRole('button', { name: /FIC-V1/ }))
  expect(await screen.findByText('No longer in the approved port list')).toBeInTheDocument()
  const form = screen.getByRole('form', { name: 'Add a port call', hidden: true })
  expect(within(form).getByLabelText(/Order in the voyage/)).toHaveValue(2)
  fireEvent.change(within(form).getByLabelText(/^Port/), { target: { value: 'FIC-NORTH' } }); fireEvent.submit(form)
  await waitFor(() => expect(sent).toHaveLength(1))
  expect(sent[0]).toMatchObject({ path: `${voyages}/${record}/port-calls`, body: { expectedVersion: null, withdraw: false, reason: null, content: { sequence: 2, portCode: 'FIC-NORTH', terminal: null, plannedArrivalAt: null, plannedDepartureAt: null, notes: null } } }); unmount()
  replies[`${voyages}/${record}`] = { ...view, portCalls: [], portList: null }
  const { container } = render(<VoyageRecordsPanel screen="voyage-live" vessel={ship} language="en"/>)
  fireEvent.click(await screen.findByRole('button', { name: /FIC-V1/ }))
  await waitFor(() => expect(container.querySelector('[data-rule-missing="PORT_LIST"]')).not.toBeNull()); expect(screen.queryByRole('form', { name: 'Add a port call', hidden: true })).toBeNull()
})
