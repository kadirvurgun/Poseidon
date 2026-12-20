import { gridRow, rowAction, rowActions } from './list-grid.test-helper'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { changeAppLanguage } from '../i18n'
import { CommandDashboardWorkspace, rowStateText } from './CommandDashboardWorkspace'
import type { CommandRow } from './command-dashboard-api'
import { CyberRecordsPanel, cyberSections } from './CyberRecordsPanel'

// SCREENS-CYBER UI. Synthetic values only.
const ship = '11111111-1111-4111-8111-111111111111', actor = '22222222-2222-4222-8222-222222222222', record = '33333333-3333-4333-8333-333333333333', system = '44444444-4444-4444-8444-444444444444', proof = '55555555-5555-4555-8555-555555555555', rule = '66666666-6666-4666-8666-666666666666'
const at = '2026-12-04T08:00:00+00:00'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const assetContent = { code: 'FICTIONAL-NAV', name: 'FICTIONAL navigation', function: null, itOt: 'OT', criticality: 'UNKNOWN', zoneName: null, responsibleRole: null, equipmentId: null, notes: null,
  deviceClass: 'NAVIGATION', manufacturer: 'FICTIONAL maker', model: null, softwareVersion: null, typeApproval: null, connectionState: null, lastVerifiedOn: null }
const asset = (patch: object = {}) => ({ id: system, companyId: null, state: 'DECLARED', revision: 1, version: 4, content: assetContent, equipmentState: 'WITHHELD', equipmentLabel: null, savedAt: at,
  inventoryReview: 'REVIEW_REQUIRED', inventoryGaps: ['criticality', 'softwareVersion', 'connectionState', 'lastVerifiedOn'], ...patch })
const assets = (patch: object = {}) => ({ vesselId: ship, items: [asset()], truncated: false, equipmentState: 'WITHHELD', equipment: [], canWrite: true, ...patch })
const systems = [{ id: system, code: 'FICTIONAL-NAV', name: 'FICTIONAL navigation', itOt: 'OT', state: 'DECLARED' }]
const controlContent = { code: 'FICTIONAL-C1', title: 'FICTIONAL update control', scope: 'FICTIONAL scope', responsibleRole: null, procedureRef: null, backupRequired: 'UNKNOWN', threatCategory: 'MALWARE', threatStatement: null, likelihood: 'UNKNOWN', exposure: 'UNKNOWN',
  safetyImpact: 'UNKNOWN', consequence: null, proposedRestriction: 'HOLD', implementationState: 'UNKNOWN', observation: null, observedAt: null, notes: null, assetIds: [system], evidenceIds: [proof] }
const control = (patch: object = {}) => ({ id: record, state: 'IN_REVIEW', revision: 3, reviewedRevision: null, version: 7, content: controlContent, missingFields: [], preparedByYou: false,
  evidence: [{ id: proof, revision: 1, title: 'FICTIONAL evidence', verification: 'UNVERIFIED', current: false }], evidenceWithheld: true, savedAt: at, ...patch })
const controls = (item: object = control(), patch: object = {}) => ({ vesselId: ship, items: [item], truncated: false, assets: systems, evidenceState: 'AVAILABLE', evidence: [{ id: proof, label: 'FICTIONAL evidence r1' }], canWrite: true, canReview: true,
  required: null, ...patch })
const ruleRef = (kind: string, items: object[], patch: object = {}) => ({ id: rule, kind, revision: 2, state: 'APPROVED', title: 'FICTIONAL rule', basis: 'FICTIONAL basis', items, acceptableAreas: [], validityMinutes: null, requireDeparture: null, approvedAt: at, ...patch })
const ask = (key: string, area: string | null, patch: object = {}) => ({ key, text: `FICTIONAL question ${key}`, area, required: true, allowNotApplicable: false, ...patch })
const scale = ruleRef('CYBER_SEVERITY_SCALE', ['LOW', 'MEDIUM', 'HIGH', 'CRITICAL'].map(a => ask(a, a, { required: null, allowNotApplicable: null })))
const method = ruleRef('CYBER_RESPONSE_METHOD', [ask('C1', 'CONTAINMENT'), ask('O1', 'OT_AUTHORISATION'), ask('N1', 'NO_CONTAINMENT')], { validityMinutes: 60 })
const closure = ruleRef('CYBER_CLOSURE_RULE', [ask('I1', 'IMPACT'), ask('R1', 'RESTORATION'), ask('M1', 'MONITORING'), ask('P1', 'PERSONAL_DATA'), ask('K1', 'RETENTION')], { validityMinutes: 60 })
const required = { rule: ruleRef('CYBER_REQUIRED_CONTROLS', [ask('FICTIONAL-C1', 'CONTROL', { required: null, allowNotApplicable: null })], { acceptableAreas: ['HIGH'] }), recoveryMinutes: 240, dataLossMinutes: 60, periodMonths: 12 }
const restored = (patch: object = {}) => ({ id: record, assetId: system, state: 'RECORDED', outcome: 'UNKNOWN', content: { summary: 'FICTIONAL restore', backupCapturedAt: at, failureAt: at, startedAt: at, completedAt: at, dataRestoredThrough: null, dataUnknownReason: 'FICTIONAL log lost', integrity: 'PASS', coverage: 'COMPLETE' },
  recoveryMinutes: 90.5, dataLossMinutes: null, recordedByYou: false, recordedAt: at, verifyReason: null, verifiedAt: null, version: 6, ...patch })
const restores = (item: object = restored(), patch: object = {}) => ({ vesselId: ship, items: [item], truncated: false, assets: systems, required, canWrite: true, canReview: true, ...patch })
const step = (content: object, patch: object = {}) => ({ revision: 3, state: 'IN_REVIEW', action: 'SUBMIT', reason: null, actorId: actor, actorIsYou: false, savedAt: at, content, ...patch })
const caseContent = { summary: 'FICTIONAL unusual message', initialObservation: 'FICTIONAL first observation', timePrecision: 'UNKNOWN', observedAt: null, uncertaintyReason: 'FICTIONAL time not noted', threatCategory: null, notes: null, assetIds: [], evidenceIds: [] }
const hiddenLink = { state: 'WITHHELD', id: null, eventNo: null, eventState: null }
const incident = (patch: object = {}) => ({ id: record, caseNo: 'CYB-FICTIONAL', state: 'TRIAGED', severity: 'UNASSESSED', safetyImpact: 'ACTUAL', privacyImpact: 'UNKNOWN', revision: 2, version: 9, content: caseContent, preparedByYou: false, safetyEvent: hiddenLink,
  evidence: [], evidenceWithheld: false, savedAt: at, severityRule: null, ...patch })
const cases = (item: object = incident(), patch: object = {}) => ({ vesselId: ship, items: [item], truncated: false, assets: systems, evidenceState: 'WITHHELD', evidence: [], safetyEventState: 'WITHHELD', safetyEvents: [], canWrite: true, canDecide: true,
  severityScale: null, responseMethod: null, closureRule: null, ...patch })
const proposal = (patch: object = {}) => ({ id: proof, assetId: system, targetKind: 'MANUAL_OT_TASK', effect: 'ISOLATE_MANUALLY', rationale: 'FICTIONAL rationale', state: 'SUBMITTED', delivery: 'NOT_SENT', effectState: 'NOT_OBSERVED',
  needsOt: true, proposedByYou: false, proposedAt: at, decisionReason: null, decidedAt: null, version: 5, steps: [{ action: 'AUTHORIZE', refusal: 'operational_authorization_missing' }], caseCorrected: false, rule: null, answers: null, validUntil: null, expired: false,
  otAuthorizedAt: null, otReason: null, otRule: null, otAnswers: null, performedAt: null, effectNote: null, endedAt: null, endReason: null, ...patch })
const past = (patch: object = {}) => step(caseContent, { state: 'TRIAGED', action: 'TRIAGE', reason: 'FICTIONAL reason', rule: null, answers: null, detail: null, ...patch })
const view = (item: object = incident(), containments: object[] = [proposal()], steps: object[] = [{ action: 'TRIAGE', refusal: null }], rows: object[] = [past()]) => ({ incident: item, containments, history: rows, historyTruncated: false, canWrite: true, canDecide: true, steps })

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
const addNew = async (name: string) => { fireEvent.click(await screen.findByRole('button', { name })) }
const base = `vessels/${ship}/`
const type = (form: HTMLElement, label: RegExp, value: string) => fireEvent.change(within(form).getByLabelText(label), { target: { value } })

it('offers the review only to a person who wrote no version, and each decision needs a reason', async () => {
  replies[base + 'cyber-controls'] = controls(); replies[`${base}cyber-controls/${record}`] = { control: control(), history: [step(controlContent)], historyTruncated: false, canWrite: true, canReview: true }
  const shown = render(<CyberRecordsPanel onNavigate={() => undefined} sections={['cyber_controls']} vessel={ship} language="en"/>)
  fireEvent.click(await gridRow(/FICTIONAL-C1/))
  expect(screen.getByText(/A newer version of this evidence exists/)).toBeTruthy(); expect(screen.getByText(/evidence may exist that you cannot see/)).toBeTruthy()
  expect(screen.getByText(/Not configured: Required cyber controls and recovery targets/)).toBeTruthy()
  const form = screen.getByRole('form', { name: 'Approve', hidden: true }); await waitFor(() => expect(within(form).getByRole('button', { name: 'Approve', hidden: true })).toHaveProperty('disabled', false))
  fireEvent.submit(form); expect(sent).toEqual([])
  type(form, /Reason/, 'FICTIONAL review reason'); fireEvent.submit(form)
  await waitFor(() => expect(sent).toEqual([{ path: `${base}cyber-controls/${record}/review`, body: { expectedVersion: 7, action: 'APPROVE', reason: 'FICTIONAL review reason' } }]))
  shown.unmount(); replies[base + 'cyber-controls'] = controls(control({ preparedByYou: true })); render(<CyberRecordsPanel onNavigate={() => undefined} sections={['cyber_controls']} vessel={ship} language="en"/>)
  fireEvent.click(await gridRow(/FICTIONAL-C1/)); expect(screen.getByText(/another person has to decide/)).toBeTruthy(); expect(screen.queryByRole('form', { name: 'Approve', hidden: true })).toBeNull()
})

it('locks a submitted control and opens the edit form of a draft from the row menu', async () => {
  replies[base + 'cyber-controls'] = controls(); replies[`${base}cyber-controls/${record}`] = { control: control(), history: [step(controlContent)], historyTruncated: false, canWrite: true, canReview: true }
  const shown = render(<CyberRecordsPanel onNavigate={() => undefined} sections={['cyber_controls']} vessel={ship} language="en"/>)
  expect(await rowActions(await gridRow('FICTIONAL-C1'))).toEqual(['View']); shown.unmount()
  const draft = control({ state: 'DRAFT', preparedByYou: true }); replies[base + 'cyber-controls'] = controls(draft); replies[`${base}cyber-controls/${record}`] = { control: draft, history: [step(controlContent)], historyTruncated: false, canWrite: true, canReview: true }
  render(<CyberRecordsPanel onNavigate={() => undefined} sections={['cyber_controls']} vessel={ship} language="en"/>)
  expect(await rowActions(await gridRow('FICTIONAL-C1'))).toEqual(['View', 'Edit', 'Retire'])
  await rowAction(await gridRow('FICTIONAL-C1'), 'View'); expect((await screen.findAllByRole('button', { name: /^Submit/, hidden: true })).length).toBeGreaterThan(0)
  await rowAction(await gridRow('FICTIONAL-C1'), 'Edit'); expect(await screen.findByRole('form', { name: 'Edit' })).toBeVisible(); expect(window.location.hash).toBe('')
  // No step on the saved version is offered while its form is open.
  expect(screen.queryAllByRole('button', { name: /^Submit/, hidden: true })).toHaveLength(0)
})

it('sends a new vessel system and names the refusal of a secret without showing it', async () => {
  replies[base + 'cyber-assets'] = assets(); refusal = 'secret_material_not_allowed'
  render(<CyberRecordsPanel onNavigate={() => undefined} sections={['cyber_assets']} vessel={ship} language="en"/>)
  await addNew('New system'); const form = await screen.findByRole('form', { name: 'New system', hidden: true }); expect(within(form).queryByLabelText(/Linked equipment/)).toBeNull()
  type(form, /^Code/, 'FICTIONAL-A'); type(form, /^Name/, 'FICTIONAL system')
  await waitFor(() => expect(within(form).getByRole('button', { name: 'Save', hidden: true })).toHaveProperty('disabled', false)); fireEvent.submit(form)
  expect(await screen.findByText(/The text contains a password, a key or another secret/)).toBeTruthy()
  expect(sent[0]).toMatchObject({ path: base + 'cyber-assets', body: { expectedVersion: null, content: { code: 'FICTIONAL-A', itOt: null, criticality: 'UNKNOWN', equipmentId: null } } }); expect(sent[0].body).not.toHaveProperty('companyId')
})

// RAD-005: the panel form edits the CYP-004 fields only; the digital inventory fields of the same system are sent back unchanged.
it('keeps the digital inventory fields of a system when the panel edits it', async () => {
  replies[base + 'cyber-assets'] = assets(); replies[`${base}cyber-assets/${system}`] = { id: system, history: [], historyTruncated: false }
  render(<CyberRecordsPanel onNavigate={() => undefined} sections={['cyber_assets']} vessel={ship} language="en"/>)
  fireEvent.click(await gridRow(/FICTIONAL-NAV/)); fireEvent.click(await screen.findByRole('button', { name: 'Edit' })); const form = screen.getByRole('form', { name: 'Edit', hidden: true })
  type(form, /^Name/, 'FICTIONAL navigation renamed')
  await waitFor(() => expect(within(form).getByRole('button', { name: 'Save', hidden: true })).toHaveProperty('disabled', false)); fireEvent.submit(form)
  await waitFor(() => expect(sent[0]).toMatchObject({ path: base + 'cyber-assets', body: { expectedVersion: 4, content: { name: 'FICTIONAL navigation renamed', deviceClass: 'NAVIGATION', manufacturer: 'FICTIONAL maker', softwareVersion: null } } }))
})

it('keeps the company inventory on its own address', async () => {
  replies['cyber-company-assets'] = { companies: [{ id: actor, label: 'FIC · FICTIONAL company' }], items: [asset({ companyId: actor, equipmentState: 'NOT_LINKED' })], truncated: false, canWrite: true }
  replies[`cyber-company-assets/${system}`] = { id: system, history: [], historyTruncated: false }
  render(<CyberRecordsPanel onNavigate={() => undefined} sections={['cyber_company_assets']} vessel={null} language="en"/>)
  fireEvent.click(await gridRow(/FICTIONAL company/)); const form = screen.getByRole('form', { name: 'Retire', hidden: true })
  type(form, /Reason/, 'FICTIONAL no longer used'); await waitFor(() => expect(within(form).getByRole('button', { name: 'Retire', hidden: true })).toHaveProperty('disabled', false)); fireEvent.submit(form)
  await waitFor(() => expect(sent[0]).toEqual({ path: `cyber-company-assets/${system}/state`, body: { expectedVersion: 4, action: 'RETIRE', reason: 'FICTIONAL no longer used' } }))
})

it('without company rules names the missing rules and offers no closing, no severity and no authorization', async () => {
  replies[base + 'cyber-incidents'] = cases(); replies[`${base}cyber-incidents/${record}`] = view()
  render(<CyberRecordsPanel onNavigate={() => undefined} sections={['cyber_case']} vessel={ship} language="en"/>)
  expect(await screen.findByTestId('cyber-emergency')).toBeTruthy(); expect(screen.getByTestId('cyber-emergency')).toBeVisible()
  // One line names every missing rule and leads to the page where they are entered.
  const missing = screen.getByText(/^Not configured: /); for (const name of ['Severity scale for cyber cases', 'Response method for cyber cases', 'Rule for restoring and closing a cyber case']) expect(missing).toHaveTextContent(name)
  expect(document.querySelectorAll('[data-rule-missing]')).toHaveLength(3); expect(screen.getByRole('button', { name: 'Open company rules' })).toBeVisible()
  fireEvent.click(await gridRow(/CYB-FICTIONAL/)); expect(await screen.findByText(/responsible person on board has not authorized/)).toBeTruthy()
  expect(screen.getByText(/Not sent to any system/)).toBeTruthy(); expect(screen.getByText('Not visible with your permissions.')).toBeTruthy()
  for (const name of [/authori[sz]e/i, /^close/i]) expect(within(document.querySelector<HTMLElement>(`[data-record="${record}"]`)!).queryByRole('button', { name, hidden: true })).toBeNull()
  const form = screen.getByRole('form', { name: 'Assess the case', hidden: true }); expect(within(form).queryByLabelText(/Severity/)).toBeNull(); type(form, /Reason/, 'FICTIONAL triage reason'); fireEvent.submit(form)
  await waitFor(() => expect(sent[0]).toEqual({ path: `${base}cyber-incidents/${record}/decision`, body: { expectedVersion: 9, action: 'TRIAGE', severity: 'UNASSESSED', safetyImpact: 'ACTUAL', privacyImpact: 'UNKNOWN', ruleId: null, reason: 'FICTIONAL triage reason' } }))
})

const enabled = (form: HTMLElement) => waitFor(() => expect(within(form).getAllByRole('button', { hidden: true }).at(-1)).toHaveProperty('disabled', false))
const openCase = async (list: object, detail: object) => { replies[base + 'cyber-incidents'] = list; replies[`${base}cyber-incidents/${record}`] = detail
  render(<CyberRecordsPanel onNavigate={() => undefined} sections={['cyber_case']} vessel={ship} language="en"/>); fireEvent.click(await gridRow(/CYB-FICTIONAL/)) }
const formOf = async (name: string) => screen.findByRole('form', { name, hidden: true })
const rules = { severityScale: scale, responseMethod: method, closureRule: closure }

it('assesses the severity with the scale version that was shown', async () => {
  await openCase(cases(incident(), rules), view()); const form = await formOf('Assess the case'); expect(within(form).getByText('FICTIONAL question HIGH')).toBeTruthy()
  type(form, /^Severity/, 'HIGH'); type(form, /Reason/, 'FICTIONAL triage reason'); await enabled(form); fireEvent.submit(form)
  await waitFor(() => expect(sent[0]?.body).toMatchObject({ action: 'TRIAGE', severity: 'HIGH', ruleId: rule }))
})

it('asks only the questions of the step and sends the rule, the answers and the personal data decision', async () => {
  const assessed = { state: 'MONITORING', severity: 'LOW', severityRule: scale }
  await openCase(cases(incident(assessed), rules), view(incident(assessed), [], [{ action: 'REQUEST_CLOSURE', refusal: null }, { action: 'CLOSE', refusal: 'monitoring_period_open' }], [past({ action: 'ACCEPT_RESTORATION', state: 'MONITORING', rule: closure }),
    past({ revision: 2, action: 'RECORD_RESTORATION', state: 'RECOVERY_REVIEW', rule: closure, answers: [{ key: 'I1', answer: 'YES', note: 'FICTIONAL impact note' }], detail: { severity: 'LOW', safetyImpact: 'ACTUAL', privacyImpact: 'UNKNOWN', cause: null } })]))
  const form = await formOf('Request the closure'); expect(within(form).queryByText('FICTIONAL question R1')).toBeNull(); expect(screen.getByText(/The monitoring time is not over yet/)).toBeTruthy(); expect(screen.getByText('FICTIONAL impact note')).toBeTruthy()
  expect(within(form).getByLabelText(/Effect on personal data/).querySelectorAll('option')).toHaveLength(3)
  type(form, /Reason/, 'FICTIONAL closing reason'); fireEvent.submit(form); expect(sent).toEqual([])
  for (const key of ['M1', 'P1', 'K1']) type(form, new RegExp(`Answer: FICTIONAL question ${key}`), 'YES')
  type(form, /Effect on personal data/, 'NONE_IDENTIFIED'); await enabled(form); fireEvent.submit(form)
  await waitFor(() => expect(sent[0]).toEqual({ path: `${base}cyber-incidents/${record}/step`, body: { expectedVersion: 9, action: 'REQUEST_CLOSURE', ruleId: rule, privacyImpact: 'NONE_IDENTIFIED', reason: 'FICTIONAL closing reason',
    answers: ['M1', 'P1', 'K1'].map(key => ({ key, answer: 'YES', note: null })) } }))
})

it('keeps authorization, the measure and its effect apart', async () => {
  const granted = { state: 'AUTHORIZED', rule: method, answers: [{ key: 'C1', answer: 'YES', note: null }], validUntil: at, expired: true, otAuthorizedAt: at, otReason: 'FICTIONAL on board', otRule: method, otAnswers: [{ key: 'O1', answer: 'YES', note: null }], steps: [{ action: 'CARRY_OUT', refusal: null }, { action: 'CANCEL', refusal: null }] }
  await openCase(cases(incident(), rules), view(incident(), [proposal({ steps: [{ action: 'AUTHORIZE_OT', refusal: null }] }), proposal({ id: actor, ...granted })], []))
  const ot = await formOf('Authorize on board for an OT system'); expect(screen.getByText(/The authorization has expired/)).toBeTruthy(); const done = await formOf('Record that it was carried out'); expect((within(done).getByLabelText(/What was seen/) as HTMLSelectElement).value).toBe('UNKNOWN')
  type(ot, /Answer: FICTIONAL question O1/, 'YES'); type(ot, /Reason/, 'FICTIONAL master agrees'); await enabled(ot); fireEvent.submit(ot)
  await waitFor(() => expect(sent[0]).toEqual({ path: `${base}cyber-incidents/${record}/containment/${proof}/ot-authorization`, body: { expectedVersion: 5, ruleId: rule, answers: [{ key: 'O1', answer: 'YES', note: null }], reason: 'FICTIONAL master agrees' } }))
})

it('records a restore test with unknown data and lets only another person confirm it', async () => {
  replies[base + 'cyber-controls'] = controls(control(), { required }); replies[base + 'cyber-restore-tests'] = restores()
  render(<CyberRecordsPanel onNavigate={() => undefined} sections={['cyber_controls']} vessel={ship} language="en"/>)
  fireEvent.click(await gridRow(/FICTIONAL navigation/)); expect(screen.getByText('1 h 30 min')).toBeTruthy(); expect(screen.getByText('FICTIONAL log lost')).toBeTruthy()
  const verify = await formOf('Verify'); type(verify, /Reason/, 'FICTIONAL checked log'); await enabled(verify); fireEvent.submit(verify)
  await waitFor(() => expect(sent[0]).toEqual({ path: `${base}cyber-restore-tests/${record}/review`, body: { expectedVersion: 6, action: 'VERIFY', reason: 'FICTIONAL checked log' } }))
  await addNew('New restore test'); const form = await formOf('New restore test'); type(form, /Systems? concerned|Linked|System/i, system); type(form, /Summary/, 'FICTIONAL second test')
  for (const name of [/Time of the backup/, /Start of the outage/, /Start of the restore/, /End of the restore/]) type(form, name, '2026-12-01T08:00')
  type(form, /Why this time/, 'FICTIONAL not logged'); await enabled(form); fireEvent.submit(form)
  await waitFor(() => expect(sent[1]).toMatchObject({ path: base + 'cyber-restore-tests', body: { assetId: system, content: { dataRestoredThrough: null, dataUnknownReason: 'FICTIONAL not logged', integrity: 'UNKNOWN', coverage: 'UNKNOWN' } } }))
})

it('reports a case without a known time as unknown, never as an exact time', async () => {
  replies[base + 'cyber-incidents'] = cases(incident(), { safetyEventState: 'AVAILABLE', safetyEvents: [{ id: proof, label: 'FICTIONAL-EVENT' }] })
  render(<CyberRecordsPanel onNavigate={() => undefined} sections={['cyber_case']} vessel={ship} language="en"/>)
  await addNew('New case'); const form = await screen.findByRole('form', { name: 'New case', hidden: true }); type(form, /^Summary/, 'FICTIONAL summary'); type(form, /First observation/, 'FICTIONAL observation'); type(form, /Why the time/, 'FICTIONAL not noted'); type(form, /Safety event/, proof)
  fireEvent.click(within(form).getByRole('checkbox', { name: /FICTIONAL navigation/, hidden: true })); await waitFor(() => expect(within(form).getByRole('button', { name: 'Save', hidden: true })).toHaveProperty('disabled', false)); fireEvent.submit(form)
  await waitFor(() => expect(sent[0]).toMatchObject({ path: base + 'cyber-incidents', body: { expectedVersion: null, safetyEventId: proof, reason: null, content: { timePrecision: 'UNKNOWN', observedAt: null, assetIds: [system], evidenceIds: [] } } }))
})

it.each([
  ['cyber_case', 'cyber-incidents', cases(incident({ state: 'CLOSED' }))], ['cyber_case', 'cyber-incidents', cases(incident({ severity: 'LOW' }))], ['cyber_case', 'cyber-incidents', cases(incident({ safetyEvent: { ...hiddenLink, eventNo: 'FICTIONAL' } }))],
  ['cyber_case', 'cyber-incidents', cases(incident({ state: 'CLOSED', severity: 'LOW', severityRule: scale, privacyImpact: 'POSSIBLE' }))], ['cyber_case', 'cyber-incidents', cases(incident(), { severityScale: method })], ['cyber_controls', 'cyber-controls', controls(control({ state: 'APPROVED' }))], ['cyber_controls', 'cyber-controls', controls(control({ readiness: 'PASS' }))],
  ['cyber_assets', 'cyber-assets', assets({ vesselId: actor })], ['cyber_assets', 'cyber-assets', assets({ items: [asset({ companyId: actor })] })]])('refuses an answer outside the contract: %s %#', async (section, path, reply) => {
  replies[base + path] = reply; render(<CyberRecordsPanel onNavigate={() => undefined} sections={[section]} vessel={ship} language="en"/>)
  expect(await screen.findByRole('alert')).toBeTruthy(); expect(screen.queryByText(/FICTIONAL/)).toBeNull()
})

it('places each panel only where its records belong and names the readiness result', () => {
  expect(cyberSections('cyber-control', ship)).toEqual(['cyber_controls', 'cyber_assets']); expect(cyberSections('cyber-incident', null)).toEqual([]); expect(cyberSections('cyber-incident', ship)).toEqual(['cyber_case'])
  expect(cyberSections('cyber-readiness-dashboard', null)).toEqual(['cyber_company_assets']); expect(cyberSections('cyber-readiness-dashboard', ship)).toEqual([]); expect(cyberSections('cyber-readiness', ship)).toEqual([]); expect(cyberSections('constructor', ship)).toEqual([])
  const row = (kind: string, state: string) => rowStateText('en', { kind, state } as CommandRow)
  expect([row('CyberReadiness', 'FAIL'), row('CyberReadiness', 'UNKNOWN'), row('CyberReadiness', 'PASS'), row('CyberIncident', 'CLOSED'), row('RequiredControl', 'ACCESS_REVIEW_OLD'), row('RequiredCertificate', 'CERTIFICATE_NOT_VERIFIED'), row('RequiredEvidence', 'NOT_RECORDED'), row('CyberIncident', 'TRIAGED'), row('CyberControl', 'IN_REVIEW'), row('CyberAsset', 'DECLARED')]).toEqual(['Not met', 'Unknown', 'Met', 'Closed', 'The access review is too old', 'Not verified', 'Not recorded', 'Assessed', 'In review', 'Declared'])
})

it('shows the readiness reasons as text and offers no form on the readiness screen', async () => {
  history.replaceState(null, '', `/app/cyber-readiness?vessel=${ship}`)
  const section = (key: string, patch: object) => ({ key, group: 'ASSURANCE', kind: 'RECORD', state: 'AVAILABLE', total: 1, partial: false, expectedVessels: 1, readVessels: 1, rows: [], reason: null, coverage: null, ...patch })
  replies[`command-dashboards/cyber-readiness?vesselId=${ship}`] = { contractVersion: 'command-dashboard.v1', screenId: 'cyber-readiness', scope: 'VESSEL_REQUIRED', asOf: at, vesselId: ship, vessels: [{ id: ship, code: 'FIC', name: 'FICTIONAL ship', kind: 'Ship' }], context: [],
    canSearch: false, openTasks: { value: 0, partial: false }, indicators: [], queue: [], links: [], sections: [section('cyber_readiness', { rows: [{ section: 'cyber_readiness', kind: 'CyberReadiness', sourceId: ship, vesselId: ship, reference: null, title: null, state: 'UNKNOWN',
      severity: null, dueDate: null, at: null, reasons: ['NO_ASSETS_RECORDED', 'RESTORE_TEST_MISSING', 'EVIDENCE_WITHHELD'], href: `/app/cyber-readiness?vessel=${ship}`, facts: [] }] })] }
  render(<CommandDashboardWorkspace/>)
  expect(await screen.findByText('No system is recorded')).toBeTruthy(); expect(screen.getByText('No record of a restore test')).toBeTruthy(); expect(screen.getByText('You may not read the evidence')).toBeTruthy()
  expect(screen.queryByTestId('cyber-records')).toBeNull()
})
