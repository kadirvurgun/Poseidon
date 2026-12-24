import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { blockerDisplayState, eventSteps, safetyCopy, SafetyEventsWorkspace, safetyRoute } from './SafetyEventsWorkspace'
import { decodeEvent, emptyDraft, missingFields } from './safety-events-api'
import { changeAppLanguage } from '../i18n'
import { rowCommands } from './grid-test-helpers'

// S9 WP-B DEV-060/061 UI. Synthetic identities and FICTIONAL content only; no fixture is presented as a real incident,
// an approved investigation by a real person or a verified/effective action.
const vessel = '11111111-1111-4111-8111-111111111111', eventId = '22222222-2222-4222-8222-222222222222'
const actorId = '44444444-4444-4444-8444-444444444444', tenantId = '55555555-5555-4555-8555-555555555555'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const can = (patch: Record<string, boolean> = {}) => ({ edit: false, submit: false, withdraw: false, triage: false, readIdentity: false, message: false, investigate: false,
  reviewInvestigation: false, createAction: false, close: false, ...patch })
const event = (patch: Record<string, unknown> = {}) => ({ id: eventId, vesselId: vessel, eventNo: 'SE-20261120-22222222', revision: 1, version: 7, state: 'DRAFT', reportingMode: 'NAMED',
  fields: { ...emptyDraft(), category: 'NEAR_MISS' }, hash: 'A'.repeat(64), missing: ['narrative'], reporter: { mode: 'NAMED', actorId, isCurrentActor: true }, severity: null, severityClaim: null,
  investigationRequired: null, severityPolicy: 'UNCONFIGURED', origin: 'ONLINE', createdAt: '2026-11-20T08:00:00+00:00', savedAt: '2026-11-20T08:00:00+00:00', submittedAt: null,
  closedBy: null, closedAt: null, closureReason: null, triages: [], investigation: null, actions: [], effectiveness: 'NO_ACTIONS', closureBlockers: [], messages: [],
  can: can({ edit: true, withdraw: true }), followUpSecret: null, provenance: 'UserDeclaredUnverified', sourceVersion: 'synthetic', ...patch })
const page = (patch: Record<string, unknown> = {}) => ({ items: [{ id: eventId, eventNo: 'SE-20261120-22222222', state: 'SUBMITTED', reportingMode: 'CONFIDENTIAL', category: 'NEAR_MISS',
  summary: 'FICTIONAL line parted', occurrencePrecision: 'EXACT', occurredAt: '2026-11-20T06:00:00+00:00', occurrenceDate: null, severity: 'HIGH', mine: false, origin: 'ONLINE',
  savedAt: '2026-11-20T08:00:00+00:00', vesselId: vessel, vesselCode: 'FICTIONAL-T1', vesselName: 'Synthetic Tug', canEdit: false, canWithdraw: false }], offset: 0, limit: 25, hasMore: false,
  blockers: { vesselId: vessel, state: 'BLOCKERS_PRESENT', items: [{ eventId, eventNo: 'SE-20261120-22222222', category: 'NEAR_MISS', severity: 'HIGH', state: 'TRIAGED', reason: 'HIGH_SEVERITY_OPEN', blocking: true }],
    coverage: ['SeverityPolicyUnconfigured'], evaluatedAt: '2026-11-20T08:00:00+00:00' },
  capabilities: { vesselId: vessel, canRead: true, canReport: true, canTriage: false, canInvestigate: false, canReview: false, canWriteActions: false, canVerifyActions: false,
    canReviewEffectiveness: false, canReadIdentity: false, anonymousChannel: 'UNAVAILABLE_GATEWAY_UNCONFIGURED', offline: { available: false, state: 'UNAVAILABLE_POLICY' } }, ...patch })

// OP-01: the list without a vessel names the vessels and has no per-vessel blockers or capabilities.
const fleetPage = () => ({ ...page(), items: page().items, blockers: null, capabilities: null,
  vessels: [{ id: vessel, code: 'FICTIONAL-T1', name: 'Synthetic Tug', kind: 'Tug', status: 'Active', canWrite: true }], coverage: [] })
const fetcher = vi.fn()
let commands: { url: string; init: RequestInit }[] = []
let detailBody: unknown = event(), commandResponse: () => Response = () => json(event())
beforeEach(async () => {
  await changeAppLanguage('en', false)
  Object.defineProperty(navigator, 'onLine', { value: true, configurable: true })
  commands = []; detailBody = event(); commandResponse = () => json(event())
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId, tenantId, csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (init?.method === 'POST' || init?.method === 'PUT') { commands.push({ url, init }); return commandResponse() }
    if (url.includes(`safety-events/${eventId}?`)) return json(detailBody)
    if (url.includes('safety-events?offset=')) return json(fleetPage())
    if (url.includes('safety-events?')) return json(page())
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })

it('parses the closed safety-event route and refuses unknown or malformed parameters', () => {
  expect(safetyRoute(`/app/safety-events?vessel=${vessel}&event=${eventId}`)).toMatchObject({ vessel, event: eventId, creating: false, invalid: false })
  expect(safetyRoute(`/app/safety-events?vessel=${vessel}&new=1`).creating).toBe(true)
  expect(safetyRoute(`/app/safety-events?vessel=${vessel}&event=${eventId}&new=1`).invalid).toBe(true)
  expect(safetyRoute('/app/safety-events?vessel=not-a-guid').invalid).toBe(true)
  expect(safetyRoute(`/app/safety-events?vessel=${vessel}&token=x`).invalid).toBe(true)
})

it('mirrors the submission requirements without converting UNKNOWN to No', () => {
  expect(missingFields(emptyDraft())).toEqual(['category', 'occurrence_precision', 'operation_context', 'summary', 'narrative', 'immediate_action_taken'])
  expect(missingFields({ ...emptyDraft(), occurrencePrecision: 'UNKNOWN', immediateActionTaken: 'UNKNOWN' })).toContain('occurrence_unknown_reason')
  expect(missingFields({ ...emptyDraft(), immediateActionTaken: 'UNKNOWN' })).not.toContain('immediate_action_text')
  // A general read that names a confidential reporter is a contract failure.
  expect(() => decodeEvent(event({ reportingMode: 'CONFIDENTIAL' }), vessel)).toThrow()
})

it('lists events with the blocker summary and never shows a confidential reporter', async () => {
  history.replaceState(null, '', `/app/safety-events?vessel=${vessel}`)
  render(<SafetyEventsWorkspace/>)
  const blockers = await screen.findByRole('region', { name: 'Open safety events' })
  expect(within(blockers).getByText('High-severity events open')).toBeTruthy()
  expect(within(blockers).getByText(/High severity, open/)).toBeTruthy()
  expect(screen.getByText('FICTIONAL line parted')).toBeTruthy()
  expect(screen.getAllByText('Confidential').length).toBeGreaterThan(0)
  expect(screen.getByTestId('offline-unavailable')).toBeTruthy()
})

// N6 honesty: with SeverityPolicyUnconfigured the server's "no open high-severity event" is not an all-clear.
const emptyBlockers = (coverage: string[]) => ({ vesselId: vessel, state: 'NO_OPEN_HIGH_SEVERITY_EVENT', items: [], coverage, evaluatedAt: '2026-11-20T08:00:00+00:00' })
const withBlockers = (blockers: unknown) => {
  const base = fetcher.getMockImplementation()!
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => url.includes('safety-events?') && !init?.method ? json(page({ items: [], blockers })) : base(url, init))
}

it('never shows an all-clear while the severity policy is unconfigured', async () => {
  expect(blockerDisplayState(emptyBlockers(['SeverityPolicyUnconfigured']) as never)).toEqual({ state: 'POLICY_UNCONFIGURED', unconfigured: true })
  expect(blockerDisplayState(emptyBlockers([]) as never)).toEqual({ state: 'NO_OPEN_HIGH_SEVERITY_EVENT', unconfigured: false })
  expect(blockerDisplayState(emptyBlockers(['SafetyEventSourceLimitExceeded']) as never)).toEqual({ state: 'REVIEW_REQUIRED', unconfigured: false })
  expect(blockerDisplayState(emptyBlockers(['SomethingNew']) as never)).toEqual({ state: 'REVIEW_REQUIRED', unconfigured: false })
  withBlockers(emptyBlockers(['SeverityPolicyUnconfigured']))
  history.replaceState(null, '', `/app/safety-events?vessel=${vessel}`)
  render(<SafetyEventsWorkspace/>)
  const blockers = await screen.findByRole('region', { name: 'Open safety events' })
  expect(within(blockers).queryByText('No open high-severity event')).toBeNull()
  const badge = within(blockers).getByText('Severity policy not configured – review required')
  expect(badge.getAttribute('data-state')).toBe('POLICY_UNCONFIGURED')
  expect(badge.getAttribute('data-tone')).toBe('warning')
  expect(within(blockers).getByTestId('severity-policy-unconfigured').textContent).toMatch(/cannot be ruled out/)
})

it('shows the Turkish honest unconfigured-policy message', async () => {
  await changeAppLanguage('tr', false)
  withBlockers(emptyBlockers(['SeverityPolicyUnconfigured']))
  history.replaceState(null, '', `/app/safety-events?vessel=${vessel}`)
  render(<SafetyEventsWorkspace/>)
  // The short state above the grid and the blocker summary below it.
  expect(await screen.findAllByText('Şiddet politikası yapılandırılmadı – inceleme gerekli')).toHaveLength(2)
  expect(screen.queryByText('Açık yüksek şiddetli olay yok')).toBeNull()
})

it('keeps the server state and note when blockers are present under an unconfigured policy, and the plain state once configured', async () => {
  history.replaceState(null, '', `/app/safety-events?vessel=${vessel}`)
  const { unmount } = render(<SafetyEventsWorkspace/>)
  const blockers = await screen.findByRole('region', { name: 'Open safety events' })
  expect(within(blockers).getByText('High-severity events open')).toBeTruthy()
  expect(within(blockers).getByTestId('severity-policy-unconfigured')).toBeTruthy()
  unmount()
  withBlockers(emptyBlockers([]))
  render(<SafetyEventsWorkspace/>)
  const configured = await screen.findByRole('region', { name: 'Open safety events' })
  expect(within(configured).getByText('No open high-severity event')).toBeTruthy()
  expect(within(configured).queryByTestId('severity-policy-unconfigured')).toBeNull()
})

it('captures a confidential draft with an explicit follow-up preference and keeps the receipt id in the URL', async () => {
  history.replaceState(null, '', `/app/safety-events?vessel=${vessel}&new=1`)
  commandResponse = () => json(event({ reportingMode: 'CONFIDENTIAL', reporter: { mode: 'CONFIDENTIAL', actorId: null, isCurrentActor: true } }))
  detailBody = event({ reportingMode: 'CONFIDENTIAL', reporter: { mode: 'CONFIDENTIAL', actorId: null, isCurrentActor: true } })
  render(<SafetyEventsWorkspace/>)
  const user = userEvent.setup()
  await user.click(await screen.findByLabelText('Confidential'))
  expect(screen.getByText(/restricted vault/)).toBeTruthy()
  expect(screen.getByText(/Anonymous reporting needs the public intake channel/)).toBeTruthy()
  await user.selectOptions(screen.getByLabelText('Event type'), 'NEAR_MISS')
  await user.click(screen.getByRole('button', { name: 'Save draft' }))
  await waitFor(() => expect(commands).toHaveLength(1))
  const body = JSON.parse(String(commands[0].init.body))
  expect(body).toMatchObject({ reportingMode: 'CONFIDENTIAL', contactPreference: 'IN_APP_FOLLOW_UP', fields: { category: 'NEAR_MISS', narrative: null } })
  expect(new Headers(commands[0].init.headers).get('Idempotency-Key')).toMatch(/^[0-9a-f-]{36}$/)
  await waitFor(() => expect(window.location.search).toContain(`event=${eventId}`))
  expect(await screen.findByText('You (kept confidential)')).toBeTruthy()
})

it('shows the one-time follow-up code after a confidential submission', async () => {
  history.replaceState(null, '', `/app/safety-events?vessel=${vessel}&event=${eventId}`)
  const ready = event({ reportingMode: 'CONFIDENTIAL', reporter: { mode: 'CONFIDENTIAL', actorId: null, isCurrentActor: true }, missing: [], can: can({ edit: true, submit: true }) })
  detailBody = ready
  commandResponse = () => json({ ...ready, state: 'SUBMITTED', can: can(), followUpSecret: 'AAAAAAAAAAAAAAAAAAAAAA.' + 'B'.repeat(43) })
  render(<SafetyEventsWorkspace/>)
  await userEvent.setup().click(await screen.findByRole('button', { name: 'Submit report' }))
  expect((await screen.findByTestId('follow-up-secret')).textContent).toContain('AAAAAAAAAAAAAAAAAAAAAA.')
  expect(JSON.parse(String(commands[0].init.body))).toEqual({ expectedVersion: 7, contentHash: 'A'.repeat(64) })
})

it('lists the server missing items on 422 and retries an uncertain command with the same key and body', async () => {
  history.replaceState(null, '', `/app/safety-events?vessel=${vessel}&event=${eventId}`)
  detailBody = event({ missing: [], can: can({ edit: true, submit: true }) })
  commandResponse = () => json({ code: 'safety_event_incomplete', missing: ['narrative', 'operation_context'], correlationId: 'c' }, 422)
  render(<SafetyEventsWorkspace/>)
  const user = userEvent.setup()
  await user.click(await screen.findByRole('button', { name: 'Submit report' }))
  const list = await screen.findByRole('list', { name: 'Missing or blocking items' })
  expect(within(list).getByText('What happened')).toBeTruthy(); expect(within(list).getByText('Operation')).toBeTruthy()
  let calls = 0
  commandResponse = () => { calls++; if (calls === 1) throw new TypeError('network'); return json(event({ state: 'SUBMITTED', can: can() })) }
  await user.click(screen.getByRole('button', { name: 'Submit report' }))
  await user.click(await screen.findByRole('button', { name: 'Retry the same command' }))
  await waitFor(() => expect(commands).toHaveLength(3))
  expect(new Headers(commands[2].init.headers).get('Idempotency-Key')).toBe(new Headers(commands[1].init.headers).get('Idempotency-Key'))
  expect(commands[2].init.body).toBe(commands[1].init.body)
})

it('shows closure and effectiveness as separate records with closure blockers', async () => {
  history.replaceState(null, '', `/app/safety-events?vessel=${vessel}&event=${eventId}`)
  detailBody = event({ state: 'ACTION_TRACKING', can: can(), severity: 'HIGH', investigationRequired: 'YES', effectiveness: 'PENDING',
    closureBlockers: ['EFFECTIVENESS_NOT_REVIEWED:33333333-3333-4333-8333-333333333333'],
    actions: [{ id: '33333333-3333-4333-8333-333333333333', kind: 'CORRECTIVE', title: 'FICTIONAL inspect lines', description: 'FICTIONAL replace the chafed mooring line and record the inspection', ownerId: actorId, dueDate: '2026-12-01',
      overdue: false, rootCauseIds: [], barrierIds: [], followUpOf: null, revision: 3, version: 2, state: 'VERIFIED', effectiveness: 'PENDING', steps: [], allowedSteps: [] }] })
  render(<SafetyEventsWorkspace/>)
  expect(await screen.findByText('Effectiveness not reviewed')).toBeTruthy()
  expect(screen.getByText('Closure and effectiveness are separate records.')).toBeTruthy()
  // T31: the measure's description is shown in the list, not only its title.
  expect(screen.getByText('FICTIONAL replace the chafed mooring line and record the inspection')).toBeTruthy()
  expect(screen.getAllByText('Pending').length).toBeGreaterThan(0)
  expect(screen.queryByRole('button', { name: 'Close event' })).toBeNull()
})

// DESIGN-D2-20261206: list in the shared DataTable, new report in the RecordForm frame, record flow as StepProgress.
it('shows the standard grid for the chosen vessel with the register chips and the row actions the server allows', async () => {
  const base = fetcher.getMockImplementation()!, draft = { ...page().items[0], id: actorId, eventNo: 'SE-DRAFT', state: 'DRAFT', mine: true, canEdit: true, canWithdraw: true }
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => url.includes('safety-events?') && !init?.method ? json(page({ items: [...page().items, draft] })) : base(url, init))
  history.replaceState(null, '', `/app/safety-events?vessel=${vessel}&group=NEAR_MISS`)
  const { container } = render(<SafetyEventsWorkspace/>), table = await screen.findByRole('table')
  expect(table.querySelector('.record-type-tile[data-kind="nearMiss"]')).toHaveAttribute('aria-hidden', 'true')
  expect(await rowCommands(container, 'SE-20261120-22222222')).toEqual(['View'])
  expect(await rowCommands(container, 'SE-DRAFT')).toEqual(['View', 'Edit', 'Withdraw draft'])
  const chips = screen.getByRole('group', { name: safetyCopy.en.registerTabs })
  expect(within(chips).getByRole('button', { pressed: true })).toHaveAttribute('data-group', 'NEAR_MISS')
  await userEvent.click(within(chips).getAllByRole('button')[0])
  await waitFor(() => expect(window.location.search).not.toContain('group='))
})
it('opens a draft read only, keeps its form and its withdrawal at their own address and returns to the list with its query', async () => {
  history.replaceState(null, '', `/app/safety-events?vessel=${vessel}&event=${eventId}&group=NEAR_MISS&q=line&list=all`)
  render(<SafetyEventsWorkspace/>)
  const user = userEvent.setup(); await screen.findByRole('article', { name: 'SE-20261120-22222222' })
  expect(screen.queryByRole('button', { name: 'Save draft' })).toBeNull(); expect(document.getElementById('se-withdraw')).toBeNull()
  await user.click(screen.getByRole('button', { name: 'Edit' })); expect(location.search).toContain('mode=edit')
  expect(await screen.findByRole('button', { name: 'Save draft' })).toBeEnabled()
  await user.click(screen.getByRole('button', { name: 'Withdraw draft' })); expect(location.search).toContain('mode=remove')
  await screen.findByRole('region', { name: 'Withdraw draft' }); expect(document.getElementById('se-withdraw')).not.toBeNull(); expect(screen.queryByRole('button', { name: 'Save draft' })).toBeNull()
  await user.click(screen.getByRole('link', { name: /Back to list/ }))
  await waitFor(() => expect(location.search).toBe('?group=NEAR_MISS&q=line'))
})

it('frames the new report as a draft form: the draft is savable with gaps and the missing count is named', async () => {
  history.replaceState(null, '', `/app/safety-events?vessel=${vessel}&new=1`)
  render(<SafetyEventsWorkspace/>)
  await screen.findByRole('button', { name: 'Save draft' })
  expect(screen.getByText(/A draft can be saved with missing fields/)).toBeInTheDocument()
  expect(within(screen.getByRole('complementary', { name: 'Summary and checks' })).getByText('6 required fields missing')).toBeInTheDocument()
  expect(screen.getByRole('button', { name: 'Save draft' })).toBeEnabled()
})

it('shows the record flow with the server state as the current step and never a later step as done', async () => {
  history.replaceState(null, '', `/app/safety-events?vessel=${vessel}&event=${eventId}`)
  detailBody = event({ state: 'TRIAGED', investigationRequired: 'UNKNOWN', can: can() })
  render(<SafetyEventsWorkspace/>)
  const flow = await screen.findByRole('group', { name: 'Record flow' })
  expect(within(flow).getAllByRole('listitem').map(i => i.getAttribute('data-state'))).toEqual(['done', 'done', 'current', 'todo', 'todo', 'todo'])
  expect(eventSteps({ state: 'ACTION_TRACKING', investigationRequired: 'NO' }, {} as never).map(s => s.key)).not.toContain('INVESTIGATING')
  expect(eventSteps({ state: 'RETURNED', investigationRequired: null }, {} as never).find(s => s.state === 'current')?.key).toBe('DRAFT')
})

// UAT2 T40: the reporter's view of an investigation under review is read only and names who can decide on it.
it('shows a submitted investigation read only to its reporter and says who reviews it', async () => {
  history.replaceState(null, '', `/app/safety-events?vessel=${vessel}&event=${eventId}`)
  const otherAuthor = '66666666-6666-4666-8666-666666666666'
  detailBody = event({ state: 'INVESTIGATING', can: can(), severity: 'HIGH', investigationRequired: 'YES', investigation: { revision: 2, version: 4, state: 'SUBMITTED',
    content: { scope: 'FICTIONAL scope', factors: [], rootCauses: [], barriers: [], uncertainties: [], evidence: [] }, hash: 'C'.repeat(64), approvedRevision: null, missing: [],
    authors: [otherAuthor], decisions: [{ id: '66666666-6666-4666-8666-666666666667', revision: 1, decision: 'RETURN', reason: 'FICTIONAL return reason', actorId: otherAuthor, decidedAt: '2026-12-01T08:00:00Z' }], canEdit: false, canSubmit: false, canReview: false } })
  render(<SafetyEventsWorkspace/>)
  // PO6-A: the view page reads the investigation; no form (and no step button: this reader may change nothing).
  expect(await screen.findByText('FICTIONAL scope')).toBeTruthy()
  expect(screen.getByText(/neither reported the event nor wrote the investigation/)).toHaveTextContent('You reported this event')
  expect(document.getElementById('si-scope')).toBeNull(); expect(screen.queryByTestId('safety-steps')).toBeNull()
  expect(screen.getByText(/FICTIONAL return reason/)).toBeInTheDocument()
  expect(screen.queryByRole('button', { name: 'Approve' })).toBeNull()
})

// UAT4 item 1: only a version conflict says "the record changed, reload"; a business 409 reads its own sentence and never the raw code.
it('tells a business 409 apart from a version conflict', async () => {
  history.replaceState(null, '', `/app/safety-events?vessel=${vessel}&event=${eventId}`)
  detailBody = event({ missing: [], can: can({ edit: true, submit: true }) })
  commandResponse = () => json({ code: 'invalid_state' }, 409)
  render(<SafetyEventsWorkspace/>)
  const user = userEvent.setup()
  await user.click(await screen.findByRole('button', { name: 'Submit report' }))
  const business = await screen.findByText("This action is not possible in the record's current state. Check the record state.")
  expect(business.closest('[role=alert]')?.textContent).not.toContain('invalid_state')
  expect(screen.queryByText('The record changed meanwhile. Reload and review before trying again.')).toBeNull()
  expect(screen.queryByRole('button', { name: 'Reload' })).toBeNull()
  commandResponse = () => json({ code: 'version_conflict' }, 409)
  await user.click(screen.getByRole('button', { name: 'Submit report' }))
  expect(await screen.findByText(/The record changed meanwhile\. Reload and review before trying again\./)).toBeTruthy()
  expect(screen.getByRole('button', { name: 'Reload' })).toBeTruthy()
})

it('opens on the events of all vessels with a vessel column and no all-clear; a row opens its vessel record (OP-01)', async () => {
  history.replaceState(null, '', '/app/safety-events')
  render(<SafetyEventsWorkspace/>)
  const grid = await screen.findByRole('table')
  expect(within(grid).getByText(/FICTIONAL-T1 · Synthetic Tug/)).toBeInTheDocument()
  expect(within(grid).getByText('FICTIONAL line parted')).toBeInTheDocument()
  expect(screen.queryByText(/no open high-severity/i)).toBeNull()
  await userEvent.setup().dblClick(within(grid).getByText('SE-20261120-22222222'))
  await waitFor(() => expect(location.search).toBe(`?vessel=${vessel}&event=${eventId}&list=all`))
})
it('refuses an all-vessel row of a vessel the page does not name', async () => {
  const { decodeFleetPage } = await import('./safety-events-api')
  expect(() => decodeFleetPage({ ...fleetPage(), vessels: [] })).toThrow()
  expect(() => decodeFleetPage({ ...fleetPage(), blockers: page().blockers })).toThrow()
})

// DESIGN-06: a step works on the saved report, so it never runs over unsaved edits of the page, and it says why.
it('holds Submit while the draft has unsaved edits and never saves by itself', async () => {
  history.replaceState(null, '', `/app/safety-events?vessel=${vessel}&event=${eventId}&mode=edit`)
  detailBody = event({ can: can({ edit: true, submit: true, withdraw: true }), missing: [] })
  render(<SafetyEventsWorkspace/>)
  const user = userEvent.setup(), submit = await screen.findByRole('button', { name: 'Submit report' })
  expect(submit).toBeEnabled(); expect(submit).not.toHaveAttribute('aria-disabled')
  await user.type(document.getElementById('se-narrative')!, 'FICTIONAL line parted')
  expect(submit).toHaveAttribute('aria-disabled', 'true'); expect(submit).toHaveAccessibleDescription('Save the draft first'); submit.focus(); expect(submit).toHaveFocus()
  await user.click(submit); await user.keyboard('{Enter}'); expect(commands).toHaveLength(0)
})
it('holds the steps of the report while the investigation has unsaved edits', async () => {
  history.replaceState(null, '', `/app/safety-events?vessel=${vessel}&event=${eventId}`)
  detailBody = event({ state: 'INVESTIGATING', severity: 'HIGH', investigationRequired: 'YES', can: can({ investigate: true, createAction: true, close: true }), investigation: { revision: 2, version: 4, state: 'DRAFT',
    content: { scope: 'FICTIONAL scope', factors: [], rootCauses: [], barriers: [], uncertainties: [], evidence: [] }, hash: 'C'.repeat(64), approvedRevision: null, missing: [], authors: [actorId], decisions: [], canEdit: true, canSubmit: true, canReview: false } })
  render(<SafetyEventsWorkspace/>)
  const user = userEvent.setup()
  // PO6-A: the view page opens the investigation form from its step button.
  await user.click(await screen.findByRole('button', { name: 'Open the investigation' }))
  const send = await screen.findByRole('button', { name: 'Submit for review' })
  expect(send).not.toHaveAttribute('aria-disabled')
  await user.type(document.getElementById('si-scope')!, ' more')
  for (const step of [send]) { expect(step).toHaveAttribute('aria-disabled', 'true'); expect(step).toHaveAccessibleDescription('Save the draft first'); await user.click(step) }
  expect(commands).toHaveLength(0)
  // PO6-A QA: closing the step and opening it again keeps the typed, unsaved text.
  await user.click(screen.getByRole('button', { name: 'Open the investigation' })); await user.click(screen.getByRole('button', { name: 'Open the investigation' }))
  expect(document.getElementById('si-scope')).toHaveValue('FICTIONAL scope more')
})
// The action form opens on an approved investigation (its root causes and barriers are what an action is linked to).
it('greets an untouched action form without an error and names its missing fields only after a refused add', async () => {
  history.replaceState(null, '', `/app/safety-events?vessel=${vessel}&event=${eventId}`)
  detailBody = event({ state: 'ACTION_TRACKING', severity: 'HIGH', investigationRequired: 'YES', can: can({ createAction: true }), investigation: { revision: 3, version: 5, state: 'APPROVED',
    content: { scope: 'FICTIONAL scope', factors: [], rootCauses: [{ id: '77777777-7777-4777-8777-777777777771', statement: 'FICTIONAL cause', factorIds: [], verification: 'UNVERIFIED' }], barriers: [], uncertainties: [], evidence: [] }, hash: 'C'.repeat(64), approvedRevision: 3, missing: [], authors: [actorId], decisions: [], canEdit: false, canSubmit: false, canReview: false } })
  render(<SafetyEventsWorkspace/>)
  const user = userEvent.setup(), add = await screen.findByRole('button', { name: 'Add action' })
  expect(add).toBeEnabled(); expect(document.querySelector('.field-error')).toBeNull()
  await user.click(add); expect(commands).toHaveLength(0)
  expect(document.getElementById('sa-title')).toHaveAttribute('aria-invalid', 'true'); expect(document.getElementById('sa-owner-error')).not.toBeNull()
})
