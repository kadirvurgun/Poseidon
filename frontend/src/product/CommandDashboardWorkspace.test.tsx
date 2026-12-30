import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { gridRow, gridRows } from './list-grid.test-helper'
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

// QA-009: a role home that needs a vessel (Kaptan panosu) opened with no vessel shows the fleet summary and selects none.
it('a vessel screen without a vessel shows the fleet summary and selects none', async () => {
  open('/app/master-dashboard', dashboard('master-dashboard', { vesselId: null, vessels, sections: [] }))
  expect(await screen.findByRole('row', { name: 'FIC-1 · FICTIONAL ship' })).toBeVisible()
  expect(screen.getByRole('row', { name: 'FIC-2 · FICTIONAL tug' })).toBeVisible()
  expect(document.querySelector('[data-section]')).toBeNull()
})

it('keeps unread sources unknown, an empty list without a verdict and a release without a success colour', async () => {
  open(`/app/master-dashboard?vessel=${ship}`, dashboard('master-dashboard', { sections: [decision(), missing('handover', 'NOT_CONFIGURED', { group: 'OPERATIONS', kind: 'RECORD' }),
    missing('certificates', 'NOT_COLLECTED'), section({ key: 'risk_reviews', kind: 'TASK', total: 0, rows: [] })] }))
  const of = (key: string) => document.querySelector<HTMLElement>(`[data-section="${key}"]`)!
  await screen.findByRole('heading', { name: /Departure decisions of the Master/ })
  expect(of('handover')).toHaveTextContent('not configured. The state is unknown'); expect(of('handover')).not.toHaveTextContent('0')
  expect(of('certificates')).toHaveTextContent('The state is unknown, not zero')
  expect(of('risk_reviews')).toHaveTextContent('There is no open record in this list.')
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
  // PO6-C / QA-035 (UAT 29.12.2026): an unknown code is read as its words, never shown raw (the code stays in the label's title).
  expect(rowStateText('en', row({ kind: 'DepartureDecision', state: 'FICTIONAL_STATE' }))).toBe('Fictional state')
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

// PO 23.12.2026 "grid olmayan sayfalar": the work queue, the vessel choice and the fleet table are the standard grid.
const at2 = at, scope2 = { kind: 'TENANT_VISIBLE', vesselId: null, expectedSources: 2, readSources: 1, withheldSources: 0, unreadableSources: 0, notCollectedSources: 1 }
const metric2 = (metricId: string) => ({ metricId, definitionVersion: 1, ownerModule: 'FICTIONAL owner', state: 'VALUE', value: '3', unitCode: 'defect', quality: 'PARTIAL', asOf: at2, sourceProjectionId: 'projection.fictional.v1',
  sourceWatermark: at2, scope: scope2, unknownCount: 1, reasons: ['PARTIAL_SOURCE_COVERAGE', 'SOURCE_NOT_COLLECTED'], basis: 'DECLARED_UNVERIFIED', freshnessRule: 'LIVE_READ', source: '55.01' })

it.each(['command-center', 'tug-workspace', 'decision-center', 'mobile-task-center'] as const)('shows the work queue of %s as a sortable, searchable grid', async id => {
  const tasks = section({ kind: 'TASK', total: 2, rows: [row(), row({ sourceId: ship, reference: 'FIC-EV-2', title: 'FICTIONAL second', reasons: [], dueDate: '2026-12-09' })] })
  const scoped = commandScopes[id] === 'SELF'
  open(scoped ? '/app/' + id : `/app/${id}?vessel=${ship}`, dashboard(id, { vesselId: scoped ? null : ship, vessels: scoped ? vessels : [vessels[0]], sections: [tasks], queue: tasks.rows, openTasks: { value: 2, partial: false } }))
  const queue = await screen.findByTestId('command-queue')
  expect(within(queue).getByRole('table')).toBeInTheDocument()
  expect(within(queue).getByRole('searchbox')).toBeInTheDocument()
  const sort = within(queue).getByRole('button', { name: 'Record' })
  expect(within(queue).getByRole('button', { name: 'FIC-EV-1 · FICTIONAL action' })).toBeVisible()
  expect(queue).toHaveTextContent('Overdue')
  sort.click()
  await waitFor(() => expect(sort.closest('th')).toHaveAttribute('aria-sort', 'ascending'))
  const names = within(queue).getAllByRole('button', { name: /^FIC-EV-/ }).map(b => b.textContent)
  expect(names).toEqual(['FIC-EV-1 · FICTIONAL action', 'FIC-EV-2 · FICTIONAL second'])
})

// QA-032 (UAT 29.12.2026): the inbox is one list (task, vessel, due date, owner) with the standard empty state and never says "at least 0";
// no section card repeats its entries and only a work list that could not be read keeps its card.
it('keeps the inbox to its one work list without empty cards', async () => {
  const empty = section({ key: 'safety_actions', total: 0, rows: [] }), notCollected = section({ key: 'crew_documents', state: 'NOT_COLLECTED', total: null, rows: [], reason: 'SOURCE_NOT_COLLECTED' })
  const unread = section({ key: 'open_defects', state: 'UNAVAILABLE', total: null, rows: [], reason: 'SOURCE_UNAVAILABLE' })
  open('/app/mobile-task-center', dashboard('mobile-task-center', { vesselId: null, vessels, sections: [empty, notCollected, unread], queue: [], openTasks: { value: 0, partial: true } }))
  const queue = await screen.findByTestId('command-queue')
  expect(screen.queryByTestId('command-open-tasks')).toBeNull()
  expect(document.body).not.toHaveTextContent(/at least/i)
  expect(queue.querySelector('.entity-grid__empty [role="status"]')).not.toBeNull()
  expect(within(queue).getByTestId('inbox-incomplete')).toBeVisible()
  expect(document.querySelector('[data-section="open_defects"]')).not.toBeNull()
  expect(document.querySelector('[data-section="safety_actions"]')).toBeNull()
  expect(document.querySelector('[data-section="crew_documents"]')).toBeNull()
})

it('lists every inbox entry once with its vessel, due date and owner', async () => {
  const actions = section({ key: 'own_actions', group: 'OWN', kind: 'TASK', total: 1, rows: [row({ section: 'own_actions' })] })
  const reports = section({ key: 'own_reports', group: 'OWN', kind: 'TASK', total: 1, rows: [row({ section: 'own_reports', sourceId: ship, reference: 'FIC-EV-2', vesselId: null, reasons: [] })] })
  open('/app/mobile-task-center', dashboard('mobile-task-center', { vesselId: null, vessels, sections: [actions, reports], queue: [...actions.rows, ...reports.rows], openTasks: { value: 2, partial: false } }))
  const queue = await screen.findByTestId('command-queue')
  for (const name of ['Vessel', 'Due', 'Owner']) expect(within(queue).getByRole('button', { name: new RegExp('^' + name) })).toBeInTheDocument()
  const first = within(queue).getByRole('button', { name: 'FIC-EV-1 · FICTIONAL action' }).closest('tr')!, second = within(queue).getByRole('button', { name: 'FIC-EV-2 · FICTIONAL action' }).closest('tr')!
  expect(first).toHaveTextContent('FIC-1 · FICTIONAL ship'); expect(first).toHaveTextContent('You')
  expect(second).toHaveTextContent('—'); expect(second).toHaveTextContent(/Your draft.*You/)
  expect(document.querySelector('[data-section="own_actions"]')).toBeNull()
  expect(screen.queryByTestId('inbox-incomplete')).toBeNull()
})

it('names the inbox page like its menu entry', async () => {
  open('/app/mobile-task-center', dashboard('mobile-task-center', { vesselId: null, vessels, sections: [] }))
  expect(await screen.findByRole('heading', { level: 1, name: 'My inbox' })).toBeVisible()
  expect(commandTitles['mobile-task-center']).toBe('pairs.m_a2e0002000000002')
})

it('offers the fleet summary of a vessel screen as a grid that opens the chosen vessel', async () => {
  open('/app/my-vessel', dashboard('my-vessel', { vesselId: null, vessels, sections: [] }))
  const row1 = await screen.findByRole('row', { name: 'FIC-1 · FICTIONAL ship' })
  const grid = row1.closest('[data-slot="entity-grid"]') as HTMLElement
  expect(grid).not.toBeNull(); expect(within(grid).getByRole('searchbox')).toBeInTheDocument()
  fireEvent.keyDown(row1, { key: 'Enter' })
  await waitFor(() => expect(window.location.search).toBe('?vessel=' + ship))
})

it('shows the fleet as a grid and a figure without records as unknown, never as a coloured link', async () => {
  const value = (vesselId: string, patch: Record<string, unknown> = {}) => ({ vesselId, state: 'VALUE', value: '3', quality: 'COMPLETE', unknownCount: 0, reasons: [], ...patch })
  const indicators = [{ metric: metric2('technical.defects.open'), byVessel: [value(ship), value(tug, { state: 'UNKNOWN', value: null, quality: 'UNKNOWN', unknownCount: 1, reasons: ['SOURCE_NOT_COLLECTED'] })] }]
  open('/app/fleet-dashboard', dashboard('fleet-dashboard', { vesselId: null, vessels, sections: [], indicators }))
  const fleet = await screen.findByTestId('fleet-grid')
  expect(within(fleet).getByRole('table')).toBeInTheDocument()
  expect(within(fleet).getByRole('searchbox')).toBeInTheDocument()
  const none = within(fleet).getByText(/No data/)
  expect(none.closest('button')).toBeNull(); expect(none.closest('[data-tone]')).toHaveAttribute('data-tone', 'unknown')
  expect(within(fleet).getByRole('button', { name: /FIC-1 · .*: 3/ })).toBeVisible()
})


// PO UAT 23.12.2026 ("Grid olmayan sayfalar"): the certificate, survey, PSC and statutory record lists are on the standard grid.
const certificateRow = (patch: Partial<CommandRow> = {}) => row({ section: 'certificates', kind: 'Certificate', reference: null, title: 'FICTIONAL Load Line certificate', state: 'UNKNOWN', dueDate: '2027-03-01',
  reasons: ['CRITICALITY_UNKNOWN', 'CERTIFICATE_FILE_NOT_LINKED'], href: `/app/certificate-command-center/${ship}?id=${source}`, facts: [{ key: 'issuer', value: 'FICTIONAL issuer' }, { key: 'verification', value: 'NOT_RECORDED' }], ...patch })
const gridOf = (key: string) => document.querySelector<HTMLElement>(`[data-section="${key}"] [data-grid-id="command-${key}"]`)

it('shows the PSC preparation lists on the grid without raw codes and without a green unknown', async () => {
  open(`/app/psc-readiness-2026?vessel=${ship}`, dashboard('psc-readiness-2026', { sections: [section({ key: 'certificates', group: 'ASSURANCE', kind: 'RECORD', rows: [certificateRow()] }),
    missing('authority_inspections', 'UNAVAILABLE', { reason: 'SOURCE_WITHHELD' })] }))
  await waitFor(() => expect(gridOf('certificates')).not.toBeNull())
  const grid = gridOf('certificates')!
  expect(within(grid).getByRole('button', { name: 'FICTIONAL Load Line certificate' })).toBeVisible()
  // Search, sortable columns and the column filters of the shared grid.
  expect(within(grid).getByRole('searchbox')).toBeInTheDocument(); expect(grid.querySelectorAll('.entity-grid__sort').length).toBeGreaterThan(2)
  expect(within(grid).getByRole('columnheader', { name: /Notes/ })).toBeInTheDocument(); expect(grid).toHaveTextContent('FICTIONAL issuer')
  expect(grid).toHaveTextContent('Criticality unknown'); expect(grid).toHaveTextContent('No certificate file is linked')
  const cells = [...grid.querySelectorAll('tbody td, tbody th')].map(c => c.textContent ?? '').join(' ')
  expect(cells).not.toMatch(/CRITICALITY_UNKNOWN|CERTIFICATE_FILE_NOT_LINKED|NOT_RECORDED/)
  // UNKNOWN is never green: the state badge stays neutral and no cell carries a success tone.
  expect(grid.querySelector('[data-state="UNKNOWN"]')).toHaveAttribute('data-tone', 'neutral'); expect(grid.querySelector('[data-tone="success"]')).toBeNull()
  const withheld = document.querySelector<HTMLElement>('[data-section="authority_inspections"]')!
  expect(withheld).toHaveTextContent('You do not have the right to see the records of this list'); expect(withheld).not.toHaveTextContent('SOURCE_WITHHELD')
})

it('opens the statutory page without a vessel on the fleet summary', async () => {
  open('/app/statutory-readiness', dashboard('statutory-readiness', { vesselId: null, vessels, sections: [] }))
  const summary = await screen.findByTestId('fleet-summary'); expect(summary.querySelector('[data-grid-id="statutory-readiness-fleet"]')).not.toBeNull()
  expect(summary).toHaveTextContent('FIC-2 · FICTIONAL tug'); expect(document.querySelector('[data-grid-id="command-vessel-choice"]')).toBeNull()
})

// QA-009 (UAT 30.12.2026): an overview or readiness page opened with no vessel shows the fleet summary, not a "choose a vessel" list.
// Without a vessel the server reads no figure of these pages, so each vessel's state stays unknown (never ready); a row opens the vessel.
it.each(['my-vessel', 'vessel-dashboard', 'safety-digital-twin', 'dangerous-goods-response', 'seafarer-welfare', 'psc-readiness-2026', 'evidence-quality', 'auditor-mode', 'cyber-readiness'] as const)(
  'QA-009 %s without a vessel shows the fleet summary with an unknown state per vessel', async id => {
    open(`/app/${id}`, dashboard(id, { vesselId: null, vessels, sections: [], indicators: [], queue: [] }))
    const summary = await screen.findByTestId('fleet-summary')
    const rows = [...summary.querySelectorAll('tr[data-row-key]')]
    expect(rows).toHaveLength(2)
    for (const r of rows) expect(r.querySelector('[data-state="UNKNOWN"]')).not.toBeNull()
    expect(summary).toHaveTextContent('FIC-1 · FICTIONAL ship'); expect(summary.textContent).not.toMatch(/\bready\b/i)
    expect(document.querySelector('[data-grid-id="command-vessel-choice"]')).toBeNull()
    fireEvent.doubleClick(within(rows.find(r => r.textContent?.includes('FIC-1'))! as HTMLElement).getAllByRole('cell')[0])
    await waitFor(() => expect(window.location.search).toBe(`?vessel=${ship}`))
  })

it('lists the survey certificates of one vessel on the grid', async () => {
  open(`/app/statutory-readiness?vessel=${ship}`, dashboard('statutory-readiness', { sections: [section({ key: 'survey_certificates', group: 'ASSURANCE', kind: 'RECORD', rows: [certificateRow({ section: 'survey_certificates' })] })] }))
  await waitFor(() => expect(gridOf('survey_certificates')).not.toBeNull())
  expect(gridOf('survey_certificates')!.querySelectorAll('tr[data-row-key]')).toHaveLength(1)
})

it('lists the certificate and document register of every vessel with a vessel filter', async () => {
  open('/app/cert-document-register', dashboard('cert-document-register', { vesselId: null, vessels, sections: [section({ key: 'certificate_register', group: 'ASSURANCE', kind: 'RECORD',
    rows: [certificateRow({ section: 'certificate_register' }), certificateRow({ section: 'certificate_register', sourceId: ship, vesselId: tug, title: 'FICTIONAL tug certificate' })], total: 2 })] }))
  await waitFor(() => expect(gridOf('certificate_register')).not.toBeNull())
  const grid = gridOf('certificate_register')!
  expect(grid.querySelectorAll('tr[data-row-key]')).toHaveLength(2); expect(within(grid).getByRole('columnheader', { name: /Vessel/ })).toBeInTheDocument()
  expect(grid).toHaveTextContent('FIC-2 · FICTIONAL tug')
})

it.each([['ism-certification', 'ism_certificates'], ['mlc-certification', 'mlc_certificates'], ['isps-security', 'security_certificates'],
  ['bwm-compliance', 'ballast_certificates'], ['loadline-control', 'loadline_certificates'], ['environmental-records', 'marpol_certificates']] as const)('lists the certificates of %s on the grid', async (id, key) => {
  open(`/app/${id}?vessel=${ship}`, dashboard(id, { sections: [section({ key, group: 'ASSURANCE', kind: 'RECORD', rows: [certificateRow({ section: key })] })] }))
  await waitFor(() => expect(gridOf(key)).not.toBeNull())
  expect(gridOf(key)!.querySelector('[data-state="UNKNOWN"]')).toHaveAttribute('data-tone', 'neutral')
  expect(document.querySelector(`[data-section="${key}"] .analytics-table`)).toBeNull()
})

it.each([['bwm-compliance', 'ballast_records', 'bwm-compliance-bwm'], ['loadline-control', 'loadline_measurement', 'loadline-control'], ['environmental-records', 'environmental_record_book', 'environmental-records-oil_part_i']] as const)(
  'opens the record books of %s on the record grid instead of a plain list', async (id, own, grid) => {
    expect(readCommandRoute(`/app/${id}?vessel=${ship}&record=${source}`)).toMatchObject({ screen: id, invalid: false, record: { record: source } })
    open(`/app/${id}?vessel=${ship}`, dashboard(id, { sections: [section({ key: own, group: 'ASSURANCE', kind: 'RECORD', total: 0, rows: [] })] }))
    await waitFor(() => expect(document.querySelector(`[data-record-grid="${grid}"]`)).not.toBeNull())
    expect(document.querySelector('[data-testid="ship-records"] .hr-list')).toBeNull()
  })

it('names the ballast record book in the address and opens the vessel grid when the fleet list is refused', async () => {
  expect(readCommandRoute(`/app/bwm-compliance?vessel=${ship}&kind=BWM_CONTEXT`)).toMatchObject({ invalid: false, record: { kind: 'BWM_CONTEXT' } })
  expect(readCommandRoute(`/app/loadline-control?vessel=${ship}&kind=LOADLINE`).invalid).toBe(true)
  open('/app/loadline-control', dashboard('loadline-control', { vesselId: null, vessels, sections: [] }))
  expect(await screen.findByTestId('fleet-summary')).toHaveTextContent('FIC-1 · FICTIONAL ship')
})

// PO6-D (PO UAT 23.12.2026 "Grid olmayan sayfalar · Personel ve denetim, Ayarlar"): the inspection history, the audit and finding review,
// the auditor view, the data exchange records and the seafarer welfare lists are standard grids; a position code is a readable name.
it('PO6-D the audit, inspection and data exchange lists are standard grids with search and View', async () => {
  for (const screenId of ['inspection-memory', 'assurance-review', 'auditor-mode', 'integration-events'] as const) {
    open(`/app/${screenId}?vessel=${ship}`, dashboard(screenId, { sections: [section(), section({ key: 'safety_events', rows: [row({ section: 'safety_events', reference: 'FIC-EV-2', title: 'FICTIONAL event', href: null, reasons: [] })] })] }))
    await waitFor(() => expect(gridRows()).toHaveLength(2))
    const own = document.querySelector<HTMLElement>('[data-section="safety_actions"]')!
    expect(own.querySelector('input[type="search"]')).not.toBeNull()
    // Each list has its own query: a search in one list leaves the other one whole, and the address keeps no grid key.
    fireEvent.change(own.querySelector('input[type="search"]')!, { target: { value: 'nothing-matches' } })
    await waitFor(() => expect(gridRows()).toHaveLength(1))
    expect(window.location.search).toBe(`?vessel=${ship}`)
    // OVERDUE stays red, no state is green.
    expect(document.querySelector('.badge-success, [data-tone="success"]')).toBeNull()
    cleanup()
  }
})

it('PO6-D the welfare page lists crew terms on a grid and names the position, never its code', async () => {
  const terms = row({ section: 'crew_terms', kind: 'CrewAssignment', reference: null, title: 'ABLE_SEAFARER_DECK', state: 'DECLARED', dueDate: '2027-01-31', reasons: [], href: `/app/crew-roster/${ship}`, facts: [{ key: 'assignment_start', value: '2026-11-01' }] })
  open(`/app/seafarer-welfare?vessel=${ship}`, dashboard('seafarer-welfare', { sections: [section({ key: 'crew_terms', group: 'CREW', kind: 'RECORD', rows: [terms] })] }))
  const crew = await gridRow('Able Seafarer Deck')
  expect(crew.textContent).not.toContain('ABLE_SEAFARER_DECK')
  cleanup()
  await changeAppLanguage('tr', false)
  open(`/app/seafarer-welfare?vessel=${ship}`, dashboard('seafarer-welfare', { sections: [section({ key: 'crew_terms', group: 'CREW', kind: 'RECORD', rows: [terms] })] }))
  expect((await gridRow('Usta gemici (güverte)')).textContent).not.toContain('ABLE_SEAFARER_DECK')
})
