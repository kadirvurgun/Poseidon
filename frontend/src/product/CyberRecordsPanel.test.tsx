import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { changeAppLanguage } from '../i18n'
import { CommandDashboardWorkspace, rowStateText } from './CommandDashboardWorkspace'
import type { CommandRow } from './command-dashboard-api'
import { CyberRecordsPanel, cyberSections } from './CyberRecordsPanel'

// SCREENS-CYBER UI. Synthetic values only.
const ship = '11111111-1111-4111-8111-111111111111', actor = '22222222-2222-4222-8222-222222222222', record = '33333333-3333-4333-8333-333333333333', system = '44444444-4444-4444-8444-444444444444', proof = '55555555-5555-4555-8555-555555555555'
const at = '2026-12-04T08:00:00+00:00'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const assetContent = { code: 'FICTIONAL-NAV', name: 'FICTIONAL navigation', function: null, itOt: 'OT', criticality: 'UNKNOWN', zoneName: null, responsibleRole: null, equipmentId: null, notes: null }
const asset = (patch: object = {}) => ({ id: system, companyId: null, state: 'DECLARED', revision: 1, version: 4, content: assetContent, equipmentState: 'WITHHELD', equipmentLabel: null, savedAt: at, ...patch })
const assets = (patch: object = {}) => ({ vesselId: ship, items: [asset()], truncated: false, equipmentState: 'WITHHELD', equipment: [], canWrite: true, ...patch })
const systems = [{ id: system, code: 'FICTIONAL-NAV', name: 'FICTIONAL navigation', itOt: 'OT', state: 'DECLARED' }]
const controlContent = { code: 'FICTIONAL-C1', title: 'FICTIONAL update control', scope: 'FICTIONAL scope', responsibleRole: null, procedureRef: null, backupRequired: 'UNKNOWN', threatCategory: 'MALWARE', threatStatement: null, likelihood: 'UNKNOWN', exposure: 'UNKNOWN',
  safetyImpact: 'UNKNOWN', consequence: null, proposedRestriction: 'HOLD', implementationState: 'UNKNOWN', observation: null, observedAt: null, notes: null, assetIds: [system], evidenceIds: [proof] }
const control = (patch: object = {}) => ({ id: record, state: 'IN_REVIEW', revision: 3, reviewedRevision: null, version: 7, content: controlContent, missingFields: [], preparedByYou: false,
  evidence: [{ id: proof, revision: 1, title: 'FICTIONAL evidence', verification: 'UNVERIFIED', current: false }], evidenceWithheld: true, savedAt: at, ...patch })
const controls = (item: object = control(), patch: object = {}) => ({ vesselId: ship, items: [item], truncated: false, assets: systems, evidenceState: 'AVAILABLE', evidence: [{ id: proof, label: 'FICTIONAL evidence r1' }], canWrite: true, canReview: true,
  publicationMissing: ['REQUIRED_CONTROLS_NOT_DEFINED'], ...patch })
const step = (content: object, patch: object = {}) => ({ revision: 3, state: 'IN_REVIEW', action: 'SUBMIT', reason: null, actorId: actor, actorIsYou: false, savedAt: at, content, ...patch })
const caseContent = { summary: 'FICTIONAL unusual message', initialObservation: 'FICTIONAL first observation', timePrecision: 'UNKNOWN', observedAt: null, uncertaintyReason: 'FICTIONAL time not noted', threatCategory: null, notes: null, assetIds: [], evidenceIds: [] }
const hiddenLink = { state: 'WITHHELD', id: null, eventNo: null, eventState: null }
const incident = (patch: object = {}) => ({ id: record, caseNo: 'CYB-FICTIONAL', state: 'TRIAGED', severity: 'UNASSESSED', safetyImpact: 'ACTUAL', privacyImpact: 'UNKNOWN', revision: 2, version: 9, content: caseContent, preparedByYou: false, safetyEvent: hiddenLink,
  evidence: [], evidenceWithheld: false, savedAt: at, ...patch })
const cases = (item: object = incident(), patch: object = {}) => ({ vesselId: ship, items: [item], truncated: false, assets: systems, evidenceState: 'WITHHELD', evidence: [], safetyEventState: 'WITHHELD', safetyEvents: [], canWrite: true, canDecide: true,
  closureMissing: ['RESTORATION_NOT_VERIFIED'], ...patch })
const proposal = (patch: object = {}) => ({ id: proof, assetId: system, targetKind: 'MANUAL_OT_TASK', effect: 'ISOLATE_MANUALLY', rationale: 'FICTIONAL rationale', state: 'SUBMITTED', delivery: 'NOT_SENT', effectState: 'NOT_OBSERVED',
  authorizationMissing: 'operational_authorization_missing', proposedByYou: false, proposedAt: at, decisionReason: null, decidedAt: null, version: 5, ...patch })
const view = (item: object = incident(), containments: object[] = [proposal()]) => ({ incident: item, containments, history: [step(caseContent, { state: 'TRIAGED', action: 'TRIAGE', reason: 'FICTIONAL reason' })], historyTruncated: false, canWrite: true, canDecide: true, closureMissing: ['RESTORATION_NOT_VERIFIED'] })

let replies: Record<string, unknown>, sent: { path: string; body: Record<string, unknown> }[], refusal: string | null
beforeEach(async () => {
  await changeAppLanguage('en', false); sent = []; replies = {}; refusal = null
  vi.stubGlobal('fetch', vi.fn(async (input: string, init?: RequestInit) => {
    const path = String(input).replace(/^.*\/api\/v1\//, '')
    if (path === 'auth/session') return json({ authenticated: true, canRead: true, actorId: actor, tenantId: ship, csrfToken: 'synthetic-only' })
    if (init?.method === 'POST') { sent.push({ path, body: JSON.parse(String(init.body)) }); return refusal ? json({ code: refusal }, 422) : json({ id: record, revision: 3, version: 8, replayed: false }) }
    return Object.hasOwn(replies, path) ? json(replies[path]) : json({ code: 'resource_not_found' }, 404)
  }))
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })
const base = `vessels/${ship}/`
const type = (form: HTMLElement, label: RegExp, value: string) => fireEvent.change(within(form).getByLabelText(label), { target: { value } })

it('offers the review only to a person who wrote no version, and each decision needs a reason', async () => {
  replies[base + 'cyber-controls'] = controls(); replies[`${base}cyber-controls/${record}`] = { control: control(), history: [step(controlContent)], historyTruncated: false, canWrite: true, canReview: true }
  const shown = render(<CyberRecordsPanel sections={['cyber_controls']} vessel={ship} language="en"/>)
  fireEvent.click(await screen.findByRole('button', { name: /FICTIONAL-C1/ }))
  expect(screen.getByText(/A newer version of this evidence exists/)).toBeTruthy(); expect(screen.getByText(/evidence may exist that you cannot see/)).toBeTruthy()
  expect(screen.getByText('The controls this ship needs are not defined')).toBeTruthy()
  const form = screen.getByRole('form', { name: 'Approve', hidden: true }); await waitFor(() => expect(within(form).getByRole('button', { name: 'Approve', hidden: true })).toHaveProperty('disabled', false))
  fireEvent.submit(form); expect(sent).toEqual([])
  type(form, /Reason/, 'FICTIONAL review reason'); fireEvent.submit(form)
  await waitFor(() => expect(sent).toEqual([{ path: `${base}cyber-controls/${record}/review`, body: { expectedVersion: 7, action: 'APPROVE', reason: 'FICTIONAL review reason' } }]))
  shown.unmount(); replies[base + 'cyber-controls'] = controls(control({ preparedByYou: true })); render(<CyberRecordsPanel sections={['cyber_controls']} vessel={ship} language="en"/>)
  fireEvent.click(await screen.findByRole('button', { name: /FICTIONAL-C1/ })); expect(screen.getByText(/another person has to decide/)).toBeTruthy(); expect(screen.queryByRole('form', { name: 'Approve', hidden: true })).toBeNull()
})

it('sends a new vessel system and names the refusal of a secret without showing it', async () => {
  replies[base + 'cyber-assets'] = assets(); refusal = 'secret_material_not_allowed'
  render(<CyberRecordsPanel sections={['cyber_assets']} vessel={ship} language="en"/>)
  const form = await screen.findByRole('form', { name: 'New system', hidden: true }); expect(within(form).queryByLabelText(/Linked equipment/)).toBeNull()
  type(form, /^Code/, 'FICTIONAL-A'); type(form, /^Name/, 'FICTIONAL system')
  await waitFor(() => expect(within(form).getByRole('button', { name: 'Save', hidden: true })).toHaveProperty('disabled', false)); fireEvent.submit(form)
  expect(await screen.findByText(/The text contains a password, a key or another secret/)).toBeTruthy()
  expect(sent[0]).toMatchObject({ path: base + 'cyber-assets', body: { expectedVersion: null, content: { code: 'FICTIONAL-A', itOt: null, criticality: 'UNKNOWN', equipmentId: null } } }); expect(sent[0].body).not.toHaveProperty('companyId')
})

it('keeps the company inventory on its own address', async () => {
  replies['cyber-company-assets'] = { companies: [{ id: actor, label: 'FIC · FICTIONAL company' }], items: [asset({ companyId: actor, equipmentState: 'NOT_LINKED' })], truncated: false, canWrite: true }
  replies[`cyber-company-assets/${system}`] = { id: system, history: [], historyTruncated: false }
  render(<CyberRecordsPanel sections={['cyber_company_assets']} vessel={null} language="en"/>)
  fireEvent.click(await screen.findByRole('button', { name: /FICTIONAL company/ })); const form = screen.getByRole('form', { name: 'Retire', hidden: true })
  type(form, /Reason/, 'FICTIONAL no longer used'); await waitFor(() => expect(within(form).getByRole('button', { name: 'Retire', hidden: true })).toHaveProperty('disabled', false)); fireEvent.submit(form)
  await waitFor(() => expect(sent[0]).toEqual({ path: `cyber-company-assets/${system}/state`, body: { expectedVersion: 4, action: 'RETIRE', reason: 'FICTIONAL no longer used' } }))
})

it('shows why a case stays open and offers no closing, no severity and no authorization', async () => {
  replies[base + 'cyber-incidents'] = cases(); replies[`${base}cyber-incidents/${record}`] = view()
  render(<CyberRecordsPanel sections={['cyber_case']} vessel={ship} language="en"/>)
  expect(await screen.findByTestId('cyber-emergency')).toBeTruthy(); expect(screen.getByText('Proof that the system was restored')).toBeTruthy()
  fireEvent.click(screen.getByRole('button', { name: /CYB-FICTIONAL/ })); expect(await screen.findByText(/no operational authorization for this system/)).toBeTruthy()
  expect(screen.getByText(/Not sent to any system/)).toBeTruthy(); expect(screen.getByText('Not visible with your permissions.')).toBeTruthy()
  for (const name of [/authori[sz]e/i, /^close/i]) expect(screen.queryByRole('button', { name, hidden: true })).toBeNull()
  const form = screen.getByRole('form', { name: 'Assess the case', hidden: true }); expect(within(form).queryByLabelText(/Severity/)).toBeNull(); type(form, /Reason/, 'FICTIONAL triage reason'); fireEvent.submit(form)
  await waitFor(() => expect(sent[0]).toEqual({ path: `${base}cyber-incidents/${record}/decision`, body: { expectedVersion: 9, action: 'TRIAGE', severity: 'UNASSESSED', safetyImpact: 'ACTUAL', privacyImpact: 'UNKNOWN', reason: 'FICTIONAL triage reason' } }))
})

it('reports a case without a known time as unknown, never as an exact time', async () => {
  replies[base + 'cyber-incidents'] = cases(incident(), { safetyEventState: 'AVAILABLE', safetyEvents: [{ id: proof, label: 'FICTIONAL-EVENT' }] })
  render(<CyberRecordsPanel sections={['cyber_case']} vessel={ship} language="en"/>)
  const form = await screen.findByRole('form', { name: 'New case', hidden: true }); type(form, /^Summary/, 'FICTIONAL summary'); type(form, /First observation/, 'FICTIONAL observation'); type(form, /Why the time/, 'FICTIONAL not noted'); type(form, /Safety event/, proof)
  fireEvent.click(within(form).getByRole('checkbox', { name: /FICTIONAL navigation/, hidden: true })); await waitFor(() => expect(within(form).getByRole('button', { name: 'Save', hidden: true })).toHaveProperty('disabled', false)); fireEvent.submit(form)
  await waitFor(() => expect(sent[0]).toMatchObject({ path: base + 'cyber-incidents', body: { expectedVersion: null, safetyEventId: proof, reason: null, content: { timePrecision: 'UNKNOWN', observedAt: null, assetIds: [system], evidenceIds: [] } } }))
})

it.each([
  ['cyber_case', 'cyber-incidents', cases(incident({ state: 'CLOSED' }))], ['cyber_case', 'cyber-incidents', cases(incident({ severity: 'LOW' }))], ['cyber_case', 'cyber-incidents', cases(incident({ safetyEvent: { ...hiddenLink, eventNo: 'FICTIONAL' } }))],
  ['cyber_case', 'cyber-incidents', cases(incident(), { closureMissing: [] })], ['cyber_controls', 'cyber-controls', controls(control({ state: 'APPROVED' }))], ['cyber_controls', 'cyber-controls', controls(control({ readiness: 'PASS' }))],
  ['cyber_assets', 'cyber-assets', assets({ vesselId: actor })], ['cyber_assets', 'cyber-assets', assets({ items: [asset({ companyId: actor })] })]])('refuses an answer outside the contract: %s %#', async (section, path, reply) => {
  replies[base + path] = reply; render(<CyberRecordsPanel sections={[section]} vessel={ship} language="en"/>)
  expect(await screen.findByRole('alert')).toBeTruthy(); expect(screen.queryByText(/FICTIONAL/)).toBeNull()
})

it('places each panel only where its records belong and names the readiness result', () => {
  expect(cyberSections('cyber-control', ship)).toEqual(['cyber_controls', 'cyber_assets']); expect(cyberSections('cyber-incident', null)).toEqual([]); expect(cyberSections('cyber-incident', ship)).toEqual(['cyber_case'])
  expect(cyberSections('cyber-readiness-dashboard', null)).toEqual(['cyber_company_assets']); expect(cyberSections('cyber-readiness-dashboard', ship)).toEqual([]); expect(cyberSections('cyber-readiness', ship)).toEqual([]); expect(cyberSections('constructor', ship)).toEqual([])
  const row = (kind: string, state: string) => rowStateText('en', { kind, state } as CommandRow)
  expect([row('CyberReadiness', 'FAIL'), row('CyberReadiness', 'UNKNOWN'), row('CyberIncident', 'TRIAGED'), row('CyberControl', 'IN_REVIEW'), row('CyberAsset', 'DECLARED')]).toEqual(['Not met', 'Unknown', 'Assessed', 'In review', 'Declared'])
})

it('shows the readiness reasons as text and offers no form on the readiness screen', async () => {
  history.replaceState(null, '', `/app/cyber-readiness?vessel=${ship}`)
  const section = (key: string, patch: object) => ({ key, group: 'ASSURANCE', kind: 'RECORD', state: 'AVAILABLE', total: 1, partial: false, expectedVessels: 1, readVessels: 1, rows: [], reason: null, ...patch })
  replies[`command-dashboards/cyber-readiness?vesselId=${ship}`] = { contractVersion: 'command-dashboard.v1', screenId: 'cyber-readiness', scope: 'VESSEL_REQUIRED', asOf: at, vesselId: ship, vessels: [{ id: ship, code: 'FIC', name: 'FICTIONAL ship', kind: 'Ship' }], context: [],
    canSearch: false, openTasks: { value: 0, partial: false }, indicators: [], queue: [], links: [], sections: [section('cyber_readiness', { rows: [{ section: 'cyber_readiness', kind: 'CyberReadiness', sourceId: ship, vesselId: ship, reference: null, title: null, state: 'UNKNOWN',
      severity: null, dueDate: null, at: null, reasons: ['NO_ASSETS_RECORDED', 'RESTORE_TEST_MISSING', 'EVIDENCE_WITHHELD'], href: `/app/cyber-readiness?vessel=${ship}`, facts: [] }] })] }
  render(<CommandDashboardWorkspace/>)
  expect(await screen.findByText('No system is recorded')).toBeTruthy(); expect(screen.getByText('No record of a restore test')).toBeTruthy(); expect(screen.getByText('You may not read the evidence')).toBeTruthy()
  expect(screen.queryByTestId('cyber-records')).toBeNull()
})
