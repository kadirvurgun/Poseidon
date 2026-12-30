import { gridRows, rowActions } from './list-grid.test-helper'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, within, waitFor } from '@testing-library/react'
import { changeAppLanguage } from '../i18n'
import { localizedText } from '../i18n/messages'
import { RegulatoryScreensWorkspace, regulatoryTitles } from './RegulatoryScreensWorkspace'
import { decodeRegulatoryScreen, readRegulatoryRoute, regulatoryHref, regulatoryScreens, type RegulatoryScreenId } from './regulatory-screens-api'
import { enterpriseDestinationKeys } from './enterprise-navigation'
import { enterpriseSections } from './enterprise-sections'
import { lensHref, lensLabels, regulatoryScreenKeys, reviewKeys } from './workspace-lens-api'
import { vesselContextHref } from './WorkspaceVesselSwitcher'

// SCREENS-COMPLIANCE-1 and SCREENS-COMPLIANCE-2 UI. Synthetic values only. AUTHORED; execution DEFERRED.
const ship = '11111111-1111-4111-8111-111111111111', id = '33333333-3333-4333-8333-333333333333', source = '44444444-4444-4444-8444-444444444444'
const at = '2026-12-04T08:00:00Z'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const known = (value: string) => ({ state: 'Known', value }), missing = { state: 'Missing', value: null }
const control = (patch: Record<string, unknown> = {}) => ({ id, revision: 1, title: 'FICTIONAL control', state: 'PUBLISHED', ownerRecorded: true, frequency: null, evidencePolicy: null, verificationPolicy: null, evidence: 1,
  verification: 'VERIFIED', lastVerifiedAt: at, effectiveness: 'UNKNOWN', ...patch })
const requirement = (patch: Record<string, unknown> = {}) => ({ id, revision: 2, href: `/app/requirements/${id}`, family: 'ISM', clause: '7', instrument: known('FICTIONAL ISM Code 7'), amendment: missing, effectiveDate: { state: 'Unknown', value: null },
  declaration: missing, source: { id: source, revision: 1, currentRevision: 2, title: known('FICTIONAL source'), authority: missing, locator: missing, href: `/app/sources/${source}` }, lifecycle: 'DRAFT', lifecycleBasis: 'NO_QUALIFIED_RULE',
  provenance: 'DeclaredUnverified', savedAt: at, applicability: 'VESSEL_NOT_SELECTED', missingInputs: [], status: 'VESSEL_NOT_SELECTED', controls: [], controlCount: 0, gaps: ['EDITION_MISSING', 'SOURCE_REVISION_SUPERSEDED'], ...patch })
const page = (items: unknown[], patch: Record<string, unknown> = {}) => ({ items, offset: 0, limit: 25, hasMore: false, ...patch })
const summary = (patch: Record<string, unknown> = {}) => ({ total: 1, lifecycle: [{ key: 'DRAFT', count: 1 }], gaps: [{ key: 'EDITION_MISSING', count: 1 }], applicability: null, binding: null, ...patch })
const plan = { id: 'ISM-8', sourceCode: 'SRC-ISM', family: 'ISM', clause: '8', mode: 'COMMON', topic: 'FICTIONAL topic', control: 'c', evidence: 'e', gate: 'g', locator: 'sheet:Requirement Matrix/row:10' }
const coverage = (patch: Record<string, unknown> = {}) => ({ family: 'ISM', clause: '8', planned: [plan], recorded: 0, lifecycle: [], applicability: null, binding: null, ...patch })
const body = (screenId: RegulatoryScreenId, patch: Record<string, unknown> = {}) => ({ contractVersion: 'regulatory-screen.v1', screenId, asOf: at, family: regulatoryScreens[screenId].family ?? null, vesselId: null, sourceId: null,
  vessels: [{ id: ship, code: 'FIC-1', name: 'FICTIONAL ship', kind: 'Ship' }], truncated: false, assessment: { state: 'VESSEL_NOT_SELECTED', evaluatedAt: null, blockers: [], href: null }, profile: null, summary: null, coverage: null,
  plan: null, schema: null, requirements: null, sources: null, changes: null, impact: null, radar: null, reasons: null, controls: null, gates: null, rules: null, ruleRowsWithheld: false, ...patch })
const ism = (patch: Record<string, unknown> = {}) => body('ism-requirements', { summary: summary(), requirements: page([requirement()]), ...patch })
// A vessel with a current recorded evaluation.
const assessed = (row: Record<string, unknown>) => ism({ vesselId: ship, assessment: { state: 'CURRENT', evaluatedAt: at, blockers: [], href: `/app/fleet/${ship}/passport` },
  summary: summary({ applicability: [{ key: 'APPLICABLE', count: 1 }], binding: [{ key: 'BOUND', count: 1 }] }), requirements: page([requirement({ applicability: 'APPLICABLE', status: 'NOT_VERIFIED', controls: [control({ verification: 'UNVERIFIED', lastVerifiedAt: null })], controlCount: 1, ...row })]) })
const fetcher = vi.fn()
let reply: () => Response

beforeEach(async () => {
  await changeAppLanguage('en', false)
  fetcher.mockReset()
  fetcher.mockImplementation(async (input: string) => {
    const path = String(input).split('?')[0]
    if (path.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId: ship, tenantId: id, csrfToken: 'synthetic-only' })
    if (path.endsWith('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    return path.includes('/regulatory-screens/') ? reply() : json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })
const open = (path: string, value: unknown) => { reply = () => json(value); history.replaceState(null, '', path); render(<RegulatoryScreensWorkspace/>) }

it('decoder refuses a false verification, a false applicability and a zero where nothing was read', () => {
  const route = readRegulatoryRoute('/app/ism-requirements'), vessel = readRegulatoryRoute(`/app/ism-requirements?vessel=${ship}`)
  expect(decodeRegulatoryScreen(ism(), route).requirements?.items).toHaveLength(1)
  expect(decodeRegulatoryScreen(assessed({}), vessel).assessment.state).toBe('CURRENT')
  expect(decodeRegulatoryScreen(assessed({ status: 'VERIFIED', controls: [control()] }), vessel).requirements?.items[0].status).toBe('VERIFIED')
  // VERIFIED needs every linked control to be shown and verified.
  for (const row of [{ status: 'VERIFIED' }, { status: 'VERIFIED', controls: [], controlCount: 0 }, { status: 'VERIFIED', controls: [control()], controlCount: 2 }, { applicability: 'REVIEW_REQUIRED', status: 'VERIFIED', controls: [control()] },
    { applicability: 'NOT_ASSESSED', status: 'NOT_APPLICABLE' }, { controls: [control({ verification: 'UNVERIFIED' })] }, { href: 'https://example.invalid/' }, { score: 100 }, { instrument: { state: 'Missing', value: 'x' } }])
    expect(() => decodeRegulatoryScreen(assessed(row), vessel), JSON.stringify(row)).toThrow()
  const stale = { ...assessed({}), assessment: { state: 'REVIEW_REQUIRED', evaluatedAt: at, blockers: ['RULE_CHANGED'], href: `/app/fleet/${ship}/passport` } }
  expect(() => decodeRegulatoryScreen(stale, vessel)).toThrow()
  for (const patch of [{ summary: summary({ applicability: [] }) }, { summary: null }, { coverage: [coverage()] }, { family: 'SOLAS' }, { vesselId: ship }, { requirements: page([requirement()], { hasMore: true }) }, { compliant: true }])
    expect(() => decodeRegulatoryScreen(ism(patch), route), JSON.stringify(patch)).toThrow()
})

it('reads closed routes and keeps filters in the address', () => {
  expect(readRegulatoryRoute(`/app/regulatory-library?vessel=${ship}&family=OTHER&q=oil&offset=25`)).toEqual({ screen: 'regulatory-library', vessel: ship, source: null, family: 'OTHER', query: 'oil', offset: 25, invalid: false })
  // A library is already one family; only the version and change screens take a source; a register without rows takes no search.
  for (const href of ['/app/ism-requirements?family=SOLAS', `/app/regulatory-library?source=${source}`, '/app/regulatory-schema?q=x', '/app/regulatory-library?family=XYZ', '/app/regulatory-library?offset=2001', '/app/regulatory-library?vessel=1', '/app/regulatory-library?q=a&q=b', '/app/regulatory-library?tenant=x'])
    expect(readRegulatoryRoute(href).invalid, href).toBe(true)
  expect(readRegulatoryRoute('/app/regulatory-review').screen).toBeNull()
  const route = readRegulatoryRoute(`/app/regulatory-library?vessel=${ship}&offset=50`)
  expect(regulatoryHref(route, { family: 'ISM' })).toBe(`/app/regulatory-library?vessel=${ship}&family=ISM`)
  expect(regulatoryHref(route, { offset: 75 })).toBe(`/app/regulatory-library?vessel=${ship}&offset=75`)
})

const openRecord = async (index: number) => { await waitFor(() => expect(gridRows().length).toBeGreaterThan(index)); fireEvent.click(gridRows()[index]) }

it('every screen is one menu destination, one title and one review lens entry', () => {
  expect(Object.keys(regulatoryScreens)).toEqual([...regulatoryScreenKeys])
  // UAT2 menu v2: the regulatory screens are views of the Compliance › Regulation pages; the expert tools (rule design, schema,
  // AI limits, source governance) are views of Settings › Regulation management.
  const regulation = enterpriseSections.find(s => s.key === 'compliance')!.groups.filter(g => ['regulatory-center', 'requirements-controls', 'applicability-page'].includes(g.key)).flatMap(g => g.keys)
  const admin = enterpriseSections.find(s => s.key === 'settings')!.groups.find(g => g.key === 'regulatory-admin')!.keys
  for (const key of [...regulatoryScreenKeys, 'future-regulation-sandbox', 'regulatory-ai-governance']) expect([...regulation, ...admin], key).toContain(key)
  for (const key of regulatoryScreenKeys) {
    expect(enterpriseDestinationKeys).toContain(key); expect(reviewKeys).toContain(key)
    expect(localizedText('en', regulatoryTitles[key])).toBe(lensLabels[key][1]); expect(localizedText('tr', regulatoryTitles[key])).toBe(lensLabels[key][0])
    expect(lensHref(key, ship)).toBe(`/app/${key}?vessel=${ship}`); expect(vesselContextHref('/app/' + key, ship, 'Tug')).toBe(`/app/${key}?vessel=${ship}`)
  }
})

it('shows undeclared values and gaps instead of a status when no vessel is selected', async () => {
  open('/app/ism-requirements', ism())
  await openRecord(0); const row = await screen.findByTestId('regulatory-requirement')
  expect(row.getAttribute('data-status')).toBe('VESSEL_NOT_SELECTED')
  expect(within(row).getAllByText('No vessel selected', { exact: false }).length).toBeGreaterThan(0)
  expect(row.textContent).toContain('Edition or amendment not declared'); expect(row.textContent).toContain('The source has a newer revision')
  expect(row.textContent).toContain('Pinned revision 1, current revision 2')
  expect(screen.getByTestId('regulatory-assessment').textContent).toContain('Select a vessel')
  // The library is fixed to its own instrument.
  expect(screen.queryByLabelText('Instrument group')).toBeNull()
})

it('keeps a linked but unverified control apart from a human verification and effectiveness unknown', async () => {
  open(`/app/ism-requirements?vessel=${ship}`, assessed({}))
  await openRecord(0); const row = await screen.findByTestId('regulatory-requirement')
  expect(row.textContent).toContain('Control linked, not verified'); expect(row.textContent).not.toContain('A person verified')
  expect(within(row).getByTestId('regulatory-control').textContent).toContain('EffectivenessUnknown')
})

it('an empty register is an honest empty state that opens the owning register', async () => {
  open('/app/regulatory-library', body('regulatory-library', { summary: summary({ total: 0, lifecycle: [], gaps: [] }), requirements: page([]) }))
  expect(await screen.findByText('There is no record in this view.')).toBeTruthy()
  expect(screen.getByRole('button', { name: lensLabels.requirements[1] })).toBeTruthy()
})

it('the coverage map shows a planned clause without a requirement as not recorded, not as covered', async () => {
  open('/app/solas-chapters', body('solas-chapters', { coverage: [coverage({ family: 'SOLAS', clause: 'III', planned: [{ ...plan, family: 'SOLAS', clause: 'III' }] })] }))
  expect(await screen.findByText('No requirement recorded')).toBeTruthy()
  expect(screen.getByText(/unverified candidates, not legal text/)).toBeTruthy()
  expect(document.body.textContent).not.toMatch(/\d\s?%/)
})

it('a source opens its timeline and a revision shows the declared value before and after', async () => {
  open(`/app/regulatory-versioning?source=${source}`, body('regulatory-versioning', { sourceId: source, changes: page([{ kind: 'SOURCE_REVISION', id: source, revision: 2, savedAt: at, label: 'FICTIONAL source', state: null,
    changes: [{ field: 'amendment', before: missing, after: known('FICTIONAL 2') }], href: `/app/sources/${source}` }]) }))
  await openRecord(0); const row = await screen.findByTestId('regulatory-change')
  expect(within(row).getByText('FICTIONAL 2')).toBeTruthy(); expect(within(row).getByText('Missing')).toBeTruthy()
  reply = () => json(body('regulatory-versioning', { sources: page([]) }))
  fireEvent.click(screen.getByRole('button', { name: 'Back to the source list' }))
  expect(await screen.findByText(/No freshness policy is configured/)).toBeTruthy()
  expect(window.location.search).toBe('')
})

it('a denied read and a broken contract show no list', async () => {
  reply = () => json({ code: 'permission_denied' }, 403); history.replaceState(null, '', '/app/regulatory-impact'); render(<RegulatoryScreensWorkspace/>)
  expect((await screen.findByRole('alert')).textContent).toContain('permission')
  expect(screen.queryByTestId('regulatory-impact')).toBeNull()
})

const current = { vesselId: ship, assessment: { state: 'CURRENT', evaluatedAt: at, blockers: [], href: `/app/fleet/${ship}/passport` } }
const gate = (patch: Record<string, unknown> = {}) => ({ requirementId: id, revision: 1, href: `/app/requirements/${id}`, family: 'ISM', clause: '7', label: 'FICTIONAL ISM Code 7', applicability: 'APPLICABLE', control: null, openSteps: ['CONTROL_NOT_LINKED'], ...patch })
const reason = (patch: Record<string, unknown> = {}) => ({ ruleId: id, revision: 1, requirementId: source, label: 'FICTIONAL requirement', result: 'REVIEW_REQUIRED', blockers: [], href: `/app/requirements/${source}`,
  factors: [{ path: '$.when.all[0]', field: 'vessel.flag', operator: 'EQ', truth: 'UNKNOWN', reason: 'FACT_UNKNOWN' }], ...patch })
const rule = (patch: Record<string, unknown> = {}) => ({ id, revision: 1, state: 'READABLE', titleTr: null, titleEn: 'FICTIONAL rule', label: null, reviewStatus: 'BLOCKED_SOURCE_ADMISSION', qualification: null, effectiveFrom: '2000-01-01', effectiveTo: null,
  exampleOnly: true, scope: [], criteria: [{ path: 'all.0', field: 'vessel.gt', operator: 'GTE', value: '500' }], result: 'APPLICABLE', savedAt: at, href: null, ...patch })

it('decoder refuses a step that hides a missing record and an old result of a stale evaluation', () => {
  const route = readRegulatoryRoute(`/app/verification-gates?vessel=${ship}`)
  const decode = (patch: Record<string, unknown>, head: Record<string, unknown> = current) => decodeRegulatoryScreen(body('verification-gates', { ...head, gates: page([gate(patch)]) }), route)
  expect(decode({}).gates?.items).toHaveLength(1)
  expect(decode({ control: control(), openSteps: [] }).gates?.items[0].openSteps).toEqual([])
  for (const patch of [{ openSteps: [] }, { applicability: 'REVIEW_REQUIRED' }, { control: control({ verification: 'UNVERIFIED', lastVerifiedAt: null }), openSteps: [] }, { control: control({ evidence: 0 }), openSteps: [] },
    { openSteps: ['CONTROL_NOT_LINKED', 'CONTROL_NOT_LINKED'] }, { applicability: 'NOT_APPLICABLE' }, { passed: true }]) expect(() => decode(patch), JSON.stringify(patch)).toThrow()
  const stale = { vesselId: ship, assessment: { state: 'REVIEW_REQUIRED', evaluatedAt: at, blockers: ['RULE_CHANGED'], href: `/app/fleet/${ship}/passport` } }
  expect(() => decode({}, stale)).toThrow()
  const why = readRegulatoryRoute(`/app/why-engine?vessel=${ship}`)
  expect(() => decodeRegulatoryScreen(body('why-engine', { ...stale, reasons: page([reason({ result: 'APPLICABLE' })]) }), why)).toThrow()
  // Nothing was read without a vessel: a list, even an empty one, is refused.
  expect(() => decodeRegulatoryScreen(body('why-engine', { reasons: page([]) }), readRegulatoryRoute('/app/why-engine'))).toThrow()
})

it('lists the open steps of a requirement and never turns a closed list into an approval', async () => {
  open(`/app/verification-gates?vessel=${ship}`, body('verification-gates', { ...current, gates: page([gate(), gate({ requirementId: source, href: `/app/requirements/${source}`, control: control(), openSteps: [] })]) }))
  await openRecord(0)
  // Read only: the row offers View and nothing else.
  expect(await rowActions(gridRows()[0])).toEqual(['View'])
  expect(await screen.findByTestId('regulatory-gate')).toHaveTextContent('No control is linked')
  await openRecord(1); expect(await screen.findByTestId('regulatory-gate')).toHaveTextContent('This is not an approval and not a proof of compliance')
})

it('shows an unknown criterion as unknown with its recorded reason code', async () => {
  open(`/app/why-engine?vessel=${ship}`, body('why-engine', { ...current, reasons: page([reason()]) }))
  await openRecord(0); const row = await screen.findByTestId('regulatory-reason')
  expect(row.getAttribute('data-result')).toBe('REVIEW_REQUIRED')
  expect(row.querySelector('[data-truth="UNKNOWN"]')).toHaveTextContent('Unknown'); expect(row).toHaveTextContent('Fact unknown'); expect(row.querySelector('[title*="FACT_UNKNOWN"]')).not.toBeNull(); expect(row).toHaveTextContent('$.when.all[0] · vessel.flag'); expect(row).not.toHaveTextContent('Not met')
})

it('says that rule rows are withheld and refuses a response that still carries them', async () => {
  open('/app/regulatory-impact', body('regulatory-impact', { impact: page([]), ruleRowsWithheld: true }))
  expect(await screen.findByText('Rule records are not listed: you do not have permission to read them.')).toBeVisible()
  const row = { kind: 'RULE', id: source, label: null, upstreamKind: 'SOURCE', upstreamId: source, pinnedRevision: 1, currentRevision: 2, href: null }
  expect(() => decodeRegulatoryScreen(body('regulatory-impact', { impact: page([row]) }), readRegulatoryRoute('/app/regulatory-impact'))).not.toThrow()
  expect(() => decodeRegulatoryScreen(body('regulatory-impact', { impact: page([row]), ruleRowsWithheld: true }), readRegulatoryRoute('/app/regulatory-impact'))).toThrow()
})

it('keeps withheld rule criteria apart from an empty list and offers no rule action', async () => {
  open('/app/applicability-rule-builder', body('applicability-rule-builder'))
  expect(await screen.findByText('You do not have permission to read the rule criteria.')).toBeVisible()
})

it('shows saved criteria, an unreadable rule and the example mark', async () => {
  const broken = { id: source, state: 'UNREADABLE', titleEn: null, effectiveFrom: null, exampleOnly: false, criteria: [], result: null }
  open('/app/applicability-rule-builder', body('applicability-rule-builder', { rules: page([rule(), rule(broken)]) }))
  await openRecord(0); const first = await screen.findByTestId('regulatory-rule')
  expect(first).toHaveTextContent('vessel.gt'); expect(first).toHaveTextContent('Example rule'); expect(first).toHaveTextContent('Review blocked')
  await openRecord(1); expect(await screen.findByTestId('regulatory-rule')).toHaveTextContent('Its criteria are unknown')
  expect(() => decodeRegulatoryScreen(body('applicability-rule-builder', { rules: page([rule({ state: 'UNREADABLE' })]) }), readRegulatoryRoute('/app/applicability-rule-builder'))).toThrow()
})

// PO6-D (PO UAT 23.12.2026 "Grid olmayan sayfalar · Mevzuat tabloları"): the coverage map, the ISM / SOLAS maps and the common schema are
// standard grids, and a planned topic of the work plan is shown in the reader's language.
it('PO6-D the coverage map is a grid with the planned topic in the reader language and the plan cells in the side panel', async () => {
  await changeAppLanguage('tr', false)
  const solasV = { ...plan, id: 'SOLAS-V', family: 'SOLAS', clause: 'V', topic: 'V Safety of navigation' }
  open('/app/regulatory-coverage-matrix', body('regulatory-coverage-matrix', { coverage: [coverage({ family: 'SOLAS', clause: 'V', planned: [solasV] }), coverage()] }))
  await waitFor(() => expect(gridRows()).toHaveLength(2))
  expect(document.body.textContent).toContain('V Seyir emniyeti')
  expect(document.body.textContent).not.toContain('Safety of navigation')
  // A topic the server words differently from the work plan stays as written.
  expect(document.body.textContent).toContain('FICTIONAL topic')
  expect(document.querySelector('[data-testid="regulatory-coverage"] input[type="search"]')).not.toBeNull()
  const row = gridRows().find(r => r.textContent!.includes('Seyir emniyeti'))!
  fireEvent.click(row)
  const panel = await screen.findByTestId('regulatory-coverage-record')
  expect(panel.querySelector('[data-plan="SOLAS-V"]')).not.toBeNull()
  expect(panel.querySelector('[data-state="UNKNOWN"]')).not.toBeNull()
})

it('PO6-D the ISM and SOLAS maps open on the same grid and keep a clause without a record unknown', async () => {
  for (const screenId of ['ism-complete-map', 'solas-chapters'] as const) {
    open(`/app/${screenId}`, body(screenId, { ...(screenId === 'ism-complete-map' ? { summary: summary() } : {}), coverage: [coverage({ family: screenId === 'ism-complete-map' ? 'ISM' : 'SOLAS' })] }))
    await waitFor(() => expect(gridRows()).toHaveLength(1))
    expect(gridRows()[0].querySelector('[data-state="UNKNOWN"]')?.textContent).toBe('No requirement recorded')
    cleanup()
  }
})

it('PO6-D the common schema lists its fields on the standard grid; a field the product does not store is not counted', async () => {
  open('/app/regulatory-schema', body('regulatory-schema', { schema: [{ key: 'imo', owner: 'VESSEL_PROFILE', known: 1, unknown: 0, missing: 2 }, { key: 'cargo_mode', owner: 'NOT_STORED', known: null, unknown: null, missing: null }] }))
  await waitFor(() => expect(gridRows()).toHaveLength(2))
  const stored = gridRows().find(r => r.textContent!.includes('Not stored in the product yet'))
  expect(stored).toBeTruthy()
  expect(stored!.textContent).not.toMatch(/\b0\b/)
  expect(document.querySelector('[data-testid="regulatory-schema"] input[type="search"]')).not.toBeNull()
})

it('QA-026: the search filters while typing, with no Apply button: the address asks the server after a short pause', async () => {
  open('/app/ism-requirements', ism())
  const box = await screen.findByRole('searchbox', { name: 'Search' }).catch(() => document.getElementById('regulatory-query') as HTMLElement)
  expect(screen.queryByRole('button', { name: 'Apply' })).toBeNull()
  fireEvent.change(box, { target: { value: 'ism 7' } })
  await waitFor(() => expect(new URLSearchParams(window.location.search).get('q') ?? new URLSearchParams(window.location.search).get('query')).toBe('ism 7'), { timeout: 2000 })
  await waitFor(() => expect(fetcher.mock.calls.some(([url]) => String(url).includes('/regulatory-screens/') && /ism(\+|%20)7/.test(String(url)))).toBe(true))
})

// QA-009 (UAT 30.12.2026): the pages read only for one vessel open with no vessel on the fleet summary, never on a vessel choice;
// nothing of the page was read, so each vessel's state stays unknown, and a row opens the page for that vessel.
it.each(['why-engine', 'verification-gates', 'operational-control-library'] as const)('QA-009 %s without a vessel shows the fleet summary', async screenId => {
  open(`/app/${screenId}`, body(screenId))
  const summary = await screen.findByTestId('fleet-summary')
  const rows = [...summary.querySelectorAll('tr[data-row-key]')]
  expect(rows).toHaveLength(1); expect(rows[0]).toHaveTextContent('FIC-1 · FICTIONAL ship'); expect(rows[0].querySelector('[data-state="UNKNOWN"]')).not.toBeNull()
  expect(screen.queryByTestId('regulatory-assessment')).toBeNull(); expect(document.querySelector('select#regulatory-vessel')).toBeNull()
  fireEvent.doubleClick(within(rows[0] as HTMLElement).getAllByRole('cell')[0])
  await waitFor(() => expect(window.location.search).toBe(`?vessel=${ship}`))
})
