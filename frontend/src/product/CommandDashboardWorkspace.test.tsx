import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import { changeAppLanguage } from '../i18n'
import { CommandDashboardWorkspace, commandTitles, factText, rowStateText } from './CommandDashboardWorkspace'
import { commandScopes, decodeCommandDashboard, readCommandRoute, type CommandRow } from './command-dashboard-api'
import { enterpriseDestinationKeys } from './enterprise-navigation'
import { enterpriseSections } from './enterprise-sections'
import { vesselContextHref } from './WorkspaceVesselSwitcher'

// SCREENS-COMMAND UI. Synthetic values only. AUTHORED; execution DEFERRED.
const ship = '11111111-1111-4111-8111-111111111111', tug = '22222222-2222-4222-8222-222222222222', source = '33333333-3333-4333-8333-333333333333'
const at = '2026-12-04T08:00:00Z'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const vessels = [{ id: ship, code: 'FIC-1', name: 'FICTIONAL ship', kind: 'Ship' }, { id: tug, code: 'FIC-2', name: 'FICTIONAL tug', kind: 'Tug' }]
const row = (patch: Partial<CommandRow> = {}): CommandRow => ({ section: 'safety_actions', kind: 'SafetyAction', sourceId: source, vesselId: ship, reference: 'FIC-EV-1', title: 'FICTIONAL action', state: 'OPEN',
  severity: null, dueDate: '2026-12-01', at, reasons: ['OVERDUE'], href: `/app/safety-events?vessel=${ship}&event=${source}`, facts: [], ...patch })
const section = (patch: Record<string, unknown> = {}) => ({ key: 'safety_actions', group: 'ASSURANCE', kind: 'EXCEPTION', state: 'AVAILABLE', reason: null, readVessels: 1, expectedVessels: 1, total: 1, partial: false, rows: [row()], coverage: null, ...patch })
const list = { id: source, kind: 'REQUIRED_CERTIFICATES', revision: 4, state: 'APPROVED', title: 'FICTIONAL certificate list', basis: 'FICTIONAL basis', items: [], acceptableAreas: [], validityMinutes: null, requireDeparture: null, approvedAt: at }
const missing = (key: string, state: string, patch: Record<string, unknown> = {}) => section({ key, state, reason: 'SOURCE_' + state, readVessels: 0, total: null, rows: [], ...patch })
const decision = () => section({ key: 'departure_decisions', group: 'OPERATIONS', kind: 'RECORD', rows: [row({ section: 'departure_decisions', kind: 'DepartureDecision', reference: null, title: null, state: 'RELEASE', dueDate: null,
  reasons: ['CURRENT_USE_NOT_CHECKED'], href: `/app/departure-signoff/${ship}?from=2026-12-04&to=2026-12-05` })] })
const dashboard = (screenId: keyof typeof commandScopes, patch: Record<string, unknown> = {}) => ({ contractVersion: 'command-dashboard.v1', screenId, scope: commandScopes[screenId], asOf: at, vesselId: ship, vessels: [vessels[0]],
  context: [], openTasks: { value: null, partial: false }, indicators: [], sections: [section()], queue: [], links: [], canSearch: false, ...patch })
const fetcher = vi.fn()
let reply: () => Response

beforeEach(async () => {
  await changeAppLanguage('en', false)
  fetcher.mockReset()
  fetcher.mockImplementation(async (input: string) => {
    const path = String(input).split('?')[0]
    if (path.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId: ship, tenantId: tug, csrfToken: 'synthetic-only' })
    if (path.endsWith('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    return path.includes('/command-dashboards/') ? reply() : json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })
const open = (path: string, body: unknown) => { reply = () => json(body); history.replaceState(null, '', path); render(<CommandDashboardWorkspace/>) }

it('decoder fails closed on a false zero, hidden rows, a foreign vessel, an outside link or a prefilled vessel screen', () => {
  const decode = (patch: Record<string, unknown>) => decodeCommandDashboard(dashboard('master-dashboard', patch), 'master-dashboard', ship)
  expect(decode({}).sections).toHaveLength(1)
  for (const bad of [missing('voyage', 'NOT_CONFIGURED', { total: 0 }), missing('voyage', 'NOT_CONFIGURED', { reason: null }), section({ total: 2 }), section({ total: null }), section({ readVessels: 2 }),
    section({ rows: [row({ vesselId: tug })] }), section({ rows: [row({ href: 'https://example.invalid/' })] }), section({ rows: [row({ href: '/app/../x' })] }), section({ rows: [row({ section: 'other_list' })] }),
    section({ rows: [row({ dueDate: '2026-13-01' })] }), section({ verdict: 'READY' }),
    section({ coverage: { covered: 2, required: 1, rule: list } }), section({ coverage: { covered: 0, required: 0, rule: list } }), section({ coverage: { covered: 1, required: 1, rule: null } }), missing('evidence_set', 'NOT_CONFIGURED', { coverage: { covered: 1, required: 1, rule: list } })]) expect(() => decode({ sections: [bad] })).toThrow()
  expect(() => decode({ score: 90 })).toThrow()
  expect(() => decode({ sections: [section(), section()] })).toThrow()
  // A recorded decision is not work and never enters the queue.
  expect(() => decode({ sections: [decision()], queue: decision().rows })).toThrow()
  expect(() => decode({ context: [{ key: 'imo', state: 'WITHHELD', value: '1234567' }] })).toThrow()
  expect(() => decode({ links: [{ key: 'departure-signoff', href: '/app/admin-dashboard', group: 'daily' }] })).toThrow()
  expect(decode({ links: [{ key: 'departure-signoff', href: `/app/departure-signoff/${ship}`, group: 'daily' }, { key: 'dpa-dashboard', href: `/app/dpa-dashboard?vessel=${ship}`, group: 'daily' }] }).links).toHaveLength(2)
  expect(() => decodeCommandDashboard(dashboard('master-dashboard'), 'master-dashboard')).toThrow()
  expect(() => decodeCommandDashboard(dashboard('master-dashboard', { vesselId: null, vessels }), 'master-dashboard')).toThrow()
})

it('reads closed routes: own and tenant screens take no vessel', () => {
  expect(readCommandRoute(`/app/vessel-dashboard?vessel=${ship}`)).toEqual({ screen: 'vessel-dashboard', vessel: ship, invalid: false })
  expect(readCommandRoute('/app/crew-dashboard').invalid).toBe(false)
  for (const href of [`/app/crew-dashboard?vessel=${ship}`, `/app/admin-dashboard?vessel=${ship}`, '/app/vessel-dashboard?vessel=x', '/app/vessel-dashboard?tenant=x', `/app/vessel-dashboard?vessel=${ship}&vessel=${tug}`])
    expect(readCommandRoute(href).invalid, href).toBe(true)
  for (const [id, scope] of Object.entries(commandScopes)) if (scope.startsWith('VESSEL')) expect(vesselContextHref('/app/' + id, ship, id === 'tug-workspace' ? 'Tug' : 'Ship')).toBe(`/app/${id}?vessel=${ship}`)
  // A ship or tug screen does not open for the other kind.
  for (const id of ['operations-workspace', 'tanker-workspace', 'watch-handover']) expect(vesselContextHref('/app/' + id, tug, 'Tug')).toBe('/app/fleet/' + tug)
  expect(vesselContextHref('/app/tug-workspace', ship, 'Ship')).toBe('/app/fleet/' + ship)
  expect(vesselContextHref('/app/my-vessel', tug, 'Tug')).toBe('/app/my-vessel?vessel=' + tug)
  expect(readCommandRoute('/app/cyber-score').screen).toBeNull()
  expect(readCommandRoute('/app/constructor').screen).toBeNull()
})

it('every screen is a menu destination with a title', () => {
  const ids = Object.keys(commandScopes)
  expect(Object.keys(commandTitles).sort()).toEqual([...ids].sort())
  expect(enterpriseSections.flatMap(s => s.keys)).toEqual(expect.arrayContaining(ids))
  expect(enterpriseDestinationKeys).toEqual(expect.arrayContaining(ids))
})

it('a vessel screen asks for a vessel and selects none', async () => {
  open('/app/master-dashboard', dashboard('master-dashboard', { vesselId: null, vessels, sections: [] }))
  expect(await screen.findByRole('button', { name: 'FIC-1 · FICTIONAL ship' })).toBeVisible()
  expect(screen.getByRole('button', { name: 'FIC-2 · FICTIONAL tug' })).toBeVisible()
  expect(document.querySelector('[data-section]')).toBeNull()
})

it('keeps unread sources unknown, an empty list without a verdict and a release without a success colour', async () => {
  open(`/app/master-dashboard?vessel=${ship}`, dashboard('master-dashboard', { sections: [decision(), missing('handover', 'NOT_CONFIGURED', { group: 'OPERATIONS', kind: 'RECORD' }),
    missing('certificates', 'NOT_COLLECTED'), section({ key: 'risk_reviews', kind: 'TASK', total: 0, rows: [] })] }))
  const of = (key: string) => document.querySelector<HTMLElement>(`[data-section="${key}"]`)!
  await screen.findByRole('heading', { name: /Departure decisions of the Master/ })
  expect(of('handover')).toHaveTextContent('not configured. The state is unknown'); expect(of('handover')).not.toHaveTextContent('0')
  expect(of('certificates')).toHaveTextContent('The state is unknown, not zero')
  expect(of('risk_reviews')).toHaveTextContent('This does not prove that there is no work to do')
  expect(of('departure_decisions')).toHaveTextContent('Current validity is not checked here')
  expect(of('departure_decisions').querySelector('[data-state="RELEASE"]')).toHaveAttribute('data-tone', 'neutral')
  expect(screen.queryByTestId('command-queue')).toBeNull()
})

it('shows a ratio only with the approved list it was counted from, and two open entries of one vessel', async () => {
  const entry = (reference: string, state: string) => row({ section: 'required_certificates', kind: 'RequiredCertificate', sourceId: ship, reference, title: `FICTIONAL ${reference}`, state, dueDate: null, at: null, reasons: [], href: null })
  open(`/app/statutory-readiness?vessel=${ship}`, dashboard('statutory-readiness', { sections: [section({ key: 'required_certificates', total: 2, rows: [entry('FIC-A', 'NOT_RECORDED'), entry('FIC-B', 'CERTIFICATE_NOT_VERIFIED')], coverage: { covered: 3, required: 5, rule: list } }),
    missing('evidence_set', 'NOT_CONFIGURED', { reason: 'LIST_NOT_APPROVED' })] }))
  expect(await screen.findByTestId('coverage')).toHaveTextContent('3 of 5 required entries'); const of = (key: string) => document.querySelector<HTMLElement>(`[data-section="${key}"]`)!
  expect(of('required_certificates')).toHaveTextContent('FICTIONAL certificate list, version 4'); expect(of('required_certificates').querySelectorAll('tbody tr')).toHaveLength(2)
  expect(of('evidence_set')).toHaveTextContent('no list is approved'); expect(of('evidence_set')).not.toHaveTextContent('100'); expect(within(of('evidence_set')).getByRole('button', { name: 'Open company rules' })).toBeVisible()
})

it('shows the merged queue on the command center and the open task count as a lower bound', async () => {
  const tasks = section({ kind: 'TASK' })
  open(`/app/command-center?vessel=${ship}`, dashboard('command-center', { sections: [tasks], queue: tasks.rows, openTasks: { value: 1, partial: true } }))
  const queue = await screen.findByTestId('command-queue')
  expect(within(queue).getByRole('button', { name: 'FIC-EV-1 · FICTIONAL action' })).toBeVisible()
  expect(queue).toHaveTextContent('Overdue')
  expect(screen.getByTestId('command-open-tasks')).toHaveTextContent('At least 1')
})

it('shows an unknown open task count as unknown', async () => {
  open(`/app/command-center?vessel=${ship}`, dashboard('command-center', { sections: [missing('certificates', 'NOT_COLLECTED', { kind: 'TASK' })] }))
  expect(await screen.findByTestId('command-open-tasks')).toHaveTextContent('Unknown')
})

it('shows a refused screen as refused and a malformed answer as an error', async () => {
  reply = () => json({ code: 'permission_denied' }, 403); history.replaceState(null, '', '/app/admin-dashboard')
  const view = render(<CommandDashboardWorkspace/>)
  expect(await screen.findByRole('alert')).toBeVisible()
  view.unmount()
  open('/app/admin-dashboard', { ok: true })
  expect(await screen.findByRole('alert')).toBeVisible()
})

it('shows declared log values with the field names of the log and says that they are not live', async () => {
  const log = row({ section: 'deck_navigation', kind: 'DeckDailyLog', reference: '2026-12-04 0400-0800', title: null, state: 'DECLARED', dueDate: null, reasons: [], href: `/app/deck-daily-log/${ship}?id=${source}`,
    facts: [{ key: 'position', value: 'FICTIONAL position' }] })
  open(`/app/colreg-navigation?vessel=${ship}`, dashboard('colreg-navigation', { sections: [section({ key: 'deck_navigation', group: 'OPERATIONS', kind: 'RECORD', rows: [log] }),
    missing('vessel_position', 'NOT_CONFIGURED', { group: 'OPERATIONS', kind: 'RECORD' })] }))
  expect(await screen.findByText('FICTIONAL position')).toBeVisible()
  expect(document.querySelector('[data-section="deck_navigation"]')).toHaveTextContent('They are not the current position or weather')
  expect(document.querySelector('[data-section="vessel_position"]')).toHaveTextContent('not configured. The state is unknown')
})

it('lists a ship by its recorded type and shows an unresolved type as a lower bound', async () => {
  const type = row({ section: 'vessel_types', kind: 'VesselType', sourceId: ship, reference: null, title: 'Oil tanker', state: 'DECLARED', dueDate: null, reasons: ['TYPE_TANKER', 'TYPE_OIL_TANKER'], href: `/app/fleet/${ship}` })
  const unknown = { ...type, section: 'vessel_types_missing', title: null, state: 'UNKNOWN', reasons: [] }
  open('/app/tanker-workspace', dashboard('tanker-workspace', { vesselId: null, vessels: [vessels[0]], sections: [section({ key: 'vessel_types', group: 'FLEET', kind: 'RECORD', partial: true, rows: [type] }),
    section({ key: 'vessel_types_missing', group: 'FLEET', rows: [unknown] })] }))
  expect(await screen.findByRole('button', { name: 'Oil tanker' })).toBeVisible()
  const list = document.querySelector<HTMLElement>('[data-section="vessel_types"]')!
  expect(list).toHaveTextContent('At least 1'); expect(list).toHaveTextContent('Oil tankers'); expect(list).toHaveTextContent('is not verified')
  expect(document.querySelector('[data-section="vessel_types_missing"]')).toHaveTextContent('Unknown')
})

it('keeps a recorded value unchanged and refuses a fact that is not a closed pair', () => {
  expect(factText('en', 'DeckDailyLog', { key: 'fictional_field', value: '0' })).toEqual({ label: 'fictional_field', value: '0' })
  // Free text that equals a code of another field is not translated.
  expect(factText('tr', 'DeckDailyLog', { key: 'weather', value: 'Other' }).value).toBe('Other')
  for (const facts of [[{ key: 'speed', value: 12 }], [{ key: 'speed', value: '' }], [{ key: 'speed', value: '1', safe: true }], [{ key: 'speed', value: '1' }, { key: 'speed', value: '2' }]])
    expect(() => decodeCommandDashboard(dashboard('master-dashboard', { sections: [section({ rows: [{ ...row(), facts }] })] }), 'master-dashboard', ship)).toThrow()
})

it('names the rows of the document, decision, pilot and offline screens with the words of their modules', () => {
  expect(rowStateText('en', row({ kind: 'ControlledDocument', state: 'QUARANTINED' }))).toBe('Quarantined')
  expect(rowStateText('en', row({ kind: 'ControlEvidence', state: 'UNVERIFIED' }))).toBe('Not verified')
  expect(rowStateText('en', row({ kind: 'ManningDecision', state: 'MANNING_NOT_ACCEPTED' }))).toBe('Manning not accepted')
  expect(rowStateText('en', row({ kind: 'PilotGateDecision', state: 'NO_GO' }))).toBe('NO-GO')
  expect(rowStateText('en', row({ kind: 'PilotDecision', state: 'STOP' }))).toBe('Stop')
  for (const kind of ['RiskDecision', 'TowageDecision', 'ReconciliationReport', 'AssuranceImport', 'SupportCheck', 'UatRun'])
    expect(rowStateText('en', row({ kind, state: ({ ReconciliationReport: 'AWAITING_SIGN_OFF', AssuranceImport: 'PENDING_REVIEW', SupportCheck: 'NOT_READY', UatRun: 'SUBMITTED' } as Record<string, string>)[kind] ?? 'RETURN' })), kind).not.toMatch(/^[A-Z_]+$/)
})

it('shows own offline permissions by their source and says that the device is not visible', async () => {
  const permission = row({ section: 'offline_permissions', kind: 'OfflinePermission', reference: null, title: 'crewAssignment', state: 'NOT_EXPIRED', dueDate: '2026-12-20', reasons: [], href: null })
  open('/app/mobile-operations', dashboard('mobile-operations', { vesselId: null, vessels, sections: [section({ key: 'offline_permissions', group: 'OWN', kind: 'RECORD', rows: [permission] }),
    missing('device_queue', 'NOT_CONFIGURED', { group: 'OWN', kind: 'RECORD' })] }))
  const list = await waitFor(() => { const found = document.querySelector<HTMLElement>('[data-section="offline_permissions"]'); expect(found).not.toBeNull(); return found! })
  expect(list).toHaveTextContent('Crew assignment'); expect(list).toHaveTextContent('Not expired'); expect(list).toHaveTextContent('It does not show whether the data is still on a device')
  expect(document.querySelector('[data-section="device_queue"]')).toHaveTextContent('not configured. The state is unknown')
})

it('keeps a company screen without a vessel and a decision without a success colour', async () => {
  for (const id of ['pilot-mode', 'production-readiness', 'mobile-operations']) expect(readCommandRoute(`/app/${id}?vessel=${ship}`).invalid, id).toBe(true)
  const gate = row({ section: 'pilot_gate_decisions', kind: 'PilotGateDecision', vesselId: null, reference: '#1', title: null, state: 'GO', dueDate: null, reasons: ['CURRENT_USE_NOT_CHECKED'], href: '/app/pilot-gate' })
  open('/app/production-readiness', dashboard('production-readiness', { vesselId: null, vessels, sections: [section({ key: 'pilot_gate_decisions', group: 'ADMINISTRATION', kind: 'RECORD', readVessels: 0, expectedVessels: 0, rows: [gate] })] }))
  expect(await screen.findByRole('button', { name: '#1' })).toBeVisible()
  expect(document.querySelector('[data-state="GO"]')).toHaveAttribute('data-tone', 'neutral')
  expect(document.querySelector('[data-section="pilot_gate_decisions"]')).toHaveTextContent('Current validity is not checked here')
})

it('names states with the words of the owning module and keeps an unknown code visible', () => {
  expect(rowStateText('en', row({ kind: 'SafetyInvestigation', state: 'SUBMITTED' }))).not.toBe('SUBMITTED')
  expect(rowStateText('en', row({ kind: 'MembershipInvitation', state: 'PENDING' }))).toBe('Waiting')
  // PO6-C: an unknown code is said to have no explanation and stays visible in the words.
  expect(rowStateText('en', row({ kind: 'DepartureDecision', state: 'FICTIONAL_STATE' }))).toContain('FICTIONAL_STATE')
  expect(rowStateText('en', row({ kind: 'DepartureDecision', state: 'FICTIONAL_STATE' }))).not.toBe('FICTIONAL_STATE')
})

it('opens the numbered route and shows a certificate by declared values, without a validity word', async () => {
  expect(readCommandRoute(`/app/psc-readiness-2026?vessel=${ship}`)).toEqual({ screen: 'psc-readiness-2026', vessel: ship, invalid: false })
  const certificate = row({ section: 'security_certificates', kind: 'Certificate', reference: null, title: 'FICTIONAL Ship Security certificate', state: 'VALID', dueDate: '2027-12-01', reasons: ['CERTIFICATE_FILE_NOT_LINKED'],
    href: `/app/certificate-command-center/${ship}?id=${source}`, facts: [{ key: 'verification', value: 'NOT_RECORDED' }, { key: 'issuer', value: 'FICTIONAL issuer' }] })
  open(`/app/isps-security?vessel=${ship}`, dashboard('isps-security', { sections: [section({ key: 'security_certificates', kind: 'RECORD', rows: [certificate] })] }))
  expect(await screen.findByRole('button', { name: 'FICTIONAL Ship Security certificate' })).toBeVisible()
  const list = document.querySelector<HTMLElement>('[data-section="security_certificates"]')!
  expect(list).toHaveTextContent('No certificate file is linked'); expect(list).toHaveTextContent('FICTIONAL issuer'); expect(list).toHaveTextContent('uses only the words of the declared certificate fields')
  expect(list).not.toHaveTextContent(/\bvalid\b/i)
  // Without the security document right the server leaves the security records out: no list, no panel and no count.
  expect(document.querySelector('[data-section="security_records"]')).toBeNull(); expect(document.querySelector('[data-testid="ship-records"]')).toBeNull()
})

it('names renewal, checklist and audit pack rows with the words of their modules', () => {
  expect(rowStateText('en', row({ kind: 'AuditPack', state: 'COMPILED' }))).toBe('Compiled by the system')
  expect(rowStateText('en', row({ kind: 'PreSurveyChecklist', state: 'PREPARED_PENDING_HUMAN_CONFIRMATION' }))).toBe('Prepared, pending human confirmation')
  expect(rowStateText('en', row({ kind: 'CertificateRenewal', state: 'DRAFT' }))).not.toBe('DRAFT')
  expect(factText('en', 'AuditPack', { key: 'item_count', value: '2' })).toEqual({ label: 'Number of records', value: '2' })
})

it('shows crew terms and duty records without a person and the MLC records that the product does not hold', async () => {
  const terms = row({ section: 'crew_terms', kind: 'CrewAssignment', reference: null, title: 'FICTIONAL second officer', state: 'DECLARED', dueDate: '2027-01-31', reasons: [], href: `/app/crew-roster/${ship}`, facts: [{ key: 'assignment_start', value: '2026-11-01' }] })
  const duty = row({ section: 'rest_records', kind: 'DutyLedger', reference: null, title: null, state: 'SUBMITTED', dueDate: null, reasons: [], href: `/app/watchkeeping/${ship}`, facts: [{ key: 'coverage_start', value: '2026-11-20' }] })
  open(`/app/seafarer-welfare?vessel=${ship}`, dashboard('seafarer-welfare', { sections: [section({ key: 'crew_terms', group: 'CREW', kind: 'RECORD', rows: [terms] }), section({ key: 'rest_records', group: 'CREW', kind: 'RECORD', rows: [duty] }),
    missing('onboard_complaints', 'NOT_CONFIGURED', { group: 'CREW', kind: 'RECORD' })] }))
  const list = await waitFor(() => { const found = document.querySelector<HTMLElement>('[data-section="crew_terms"]'); expect(found).not.toBeNull(); return found! })
  expect(list).toHaveTextContent('Assignment start'); expect(list).toHaveTextContent('No person is named')
  const ledger = document.querySelector('[data-section="rest_records"]'); expect(ledger).toHaveTextContent('Submitted'); expect(ledger).toHaveTextContent('Record start')
  expect(document.querySelector('[data-section="onboard_complaints"]')).toHaveTextContent('not configured. The state is unknown')
})

it('shows the limits of the assistant with its settings on the AI governance page and no question form', async () => {
  open('/app/regulatory-ai-governance', dashboard('regulatory-ai-governance', { vesselId: null, vessels, sections: [] }))
  const limits = await screen.findByTestId('machine-limits'); expect(limits).toHaveTextContent('A machine never approves'); expect(limits.querySelector('button, textarea')).toBeNull(); expect(screen.getByTestId('copilot')).toBeInTheDocument()
  expect(screen.queryByLabelText('Question')).toBeNull()
})

// UXF-01: /app/poseidon-copilot is the conversation itself (the side panel of every page shows the same one); the one-shot form is gone.
it('opens the assistant page as the full-width conversation of the signed-in person', async () => {
  const base = fetcher.getMockImplementation()!
  fetcher.mockImplementation(async (input: string) => String(input).split('?')[0].endsWith('/workspace') ? json({ destinations: [{ key: 'poseidon-copilot', href: '/app/poseidon-copilot' }], canSearch: false, canWriteRegulatory: false }) : base(input))
  open('/app/poseidon-copilot', dashboard('poseidon-copilot', { vesselId: null, vessels, sections: [] }))
  expect(await screen.findByTestId('copilot-chat-page')).toBeInTheDocument(); expect(screen.queryByTestId('machine-limits')).toBeNull(); expect(screen.queryByLabelText('Question')).toBeNull()
})

it.each([['safety-culture-pulse', 'culture-measures'], ['customer-value', 'customer-value']] as const)('opens %s without a number of its own', async (id, panel) => {
  open('/app/' + id, dashboard(id, { vesselId: null, vessels, sections: [] })); expect(await screen.findByTestId(panel)).toBeInTheDocument(); expect(screen.queryByTestId('machine-limits')).toBeNull()
})
