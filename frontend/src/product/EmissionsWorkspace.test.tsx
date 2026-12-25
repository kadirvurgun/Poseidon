import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { EmissionsWorkspace } from './EmissionsWorkspace'
import { EmissionFactorsWorkspace } from './EmissionFactorsWorkspace'

// NP-05. Mocked API only; synthetic ids and FICTIONAL names.
const ship = '11111111-1111-4111-8111-111111111111', id = '22222222-2222-4222-8222-222222222222', me = '44444444-4444-4444-8444-444444444444', set = '77777777-7777-4777-8777-777777777777'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const named = { vesselId: ship, vesselCode: 'SYN-1', vesselName: 'Fictional ship' }, at = '2026-12-14T08:00:00Z'
const fleet = (items: unknown[]) => ({ items, truncated: false, canWrite: true, fleet: [{ id: ship, code: 'SYN-1', name: 'Fictional ship', kind: 'Ship', canWrite: true, status: 'Active' }], coverage: [] })
const unknown = (...reasons: string[]) => ({ state: 'UNKNOWN', value: null, reasons })
const known = (value: number) => ({ state: 'KNOWN', value, reasons: [] })
const na = { applicability: 'NOT_APPLICABLE', applicabilityReasons: ['TUG_NOT_CII_SHIP_TYPE'] }
const summary = (patch = {}) => ({ ...named, year: 2026, asOf: at, facts: { kind: 'TUG', shipType: null, shipTypeKnowledge: 'Unknown', grossTonnage: 480, grossTonnageKnowledge: 'Known', deadweight: null },
  coverage: { from: '2026-01-01T00:00:00Z', coveredUntil: null, fullYear: false, gaps: [{ from: '2026-01-01T00:00:00Z', to: at }], reports: 0, unverified: 0, open: 1, finished: false, tail: null },
  sets: ['FUEL_FACTORS', 'CII_REFERENCE', 'CII_REDUCTION', 'EU_ETS', 'FUELEU'].map(kind => ({ kind, id: null, number: null, approvedAt: null })),
  totals: { fuels: [{ fuel: 'MDO_MGO', mass: known(1.5) }], co2: unknown('NO_APPROVED_FUEL_FACTORS', 'COVERAGE_GAP'), distance: known(12), transportWork: known(0) },
  cii: { ...na, attained: unknown(), reference: unknown(), reductionFactor: unknown(), required: unknown(), rating: null, boundaries: null, capacity: null, metric: null, reasons: [] },
  eeoi: unknown('NO_TRANSPORT_WORK'), ets: { ...na, applicabilityReasons: ['NOT_CARGO_OR_PASSENGER_SHIP'], emissions: unknown(), surrenderShare: unknown(), surrender: unknown(), nonCo2Included: false },
  fuelEu: { ...na, applicabilityReasons: ['NOT_CARGO_OR_PASSENGER_SHIP'], energy: unknown(), intensity: unknown(), target: unknown(), balance: unknown(), penalty: unknown() }, limits: ['NOT_A_VERIFIED_REPORT'], finality: 'UNKNOWN', finalityReasons: ['COVERAGE_GAP'], ...patch })
const content = { startAt: '2026-12-01T00:00:00Z', endAt: null, scope: null, scopeReason: null, fromPort: null, toPort: null, distance: null, cargo: null, fuels: [], records: [], note: null }
const report = (patch = {}) => ({ id, ...named, state: 'DRAFT', version: 3, revision: 1, content, missing: ['endAt', 'scope', 'distance', 'cargo', 'fuels'], steps: ['SUBMIT', 'WITHDRAW'], canSave: true,
  createdBy: me, createdAt: at, savedAt: at, verifiedBy: null, verifiedAt: null, records: [], history: [], ...patch })
const sent: { url: string; method: string; body: Record<string, unknown> }[] = []
// RAD-013: the scenario echoes what the query asked for; without a price the ETS cost is unknown, without a share the split is unknown.
const asked: string[] = []
const cost = (url: string) => {
  const q = new URL(url, 'http://x').searchParams, price = q.get('euaPrice'), share = q.get('chartererEts')
  const etsCost = price ? known(2179.8 * Number(price)) : unknown('EUA_PRICE_NOT_GIVEN')
  const c = (penalty: number) => ({ etsSurrender: known(2179.8), etsCost, fuelEuIntensity: known(91.7442), fuelEuBalance: known(penalty ? -97499700 : 1000), fuelEuPenalty: known(penalty),
    total: price ? known(2179.8 * Number(price) + penalty) : unknown('EUA_PRICE_NOT_GIVEN'), co2: known(3114), ciiAttained: known(3.5), ciiRating: 'C' })
  const split = share ? { ownerEts: known(0), chartererEts: etsCost, ownerFuelEu: unknown('CONTRACT_SHARE_NOT_GIVEN'), chartererFuelEu: unknown('CONTRACT_SHARE_NOT_GIVEN'), ownerTotal: unknown('CONTRACT_SHARE_NOT_GIVEN'), chartererTotal: unknown('CONTRACT_SHARE_NOT_GIVEN') }
    : { ownerEts: unknown('EUA_PRICE_NOT_GIVEN', 'CONTRACT_SHARE_NOT_GIVEN'), chartererEts: unknown('EUA_PRICE_NOT_GIVEN', 'CONTRACT_SHARE_NOT_GIVEN'), ownerFuelEu: unknown('CONTRACT_SHARE_NOT_GIVEN'),
      chartererFuelEu: unknown('CONTRACT_SHARE_NOT_GIVEN'), ownerTotal: unknown('CONTRACT_SHARE_NOT_GIVEN'), chartererTotal: unknown('CONTRACT_SHARE_NOT_GIVEN') }
  const switched = q.get('switches')
  return { ...named, year: Number(q.get('year')), asOf: at, input: { switches: switched ? [{ from: 'HFO', to: 'LNG', percent: 10 }] : [], euaPriceEur: price ? Number(price) : null, chartererEtsPct: share ? Number(share) : null, chartererFuelEuPct: null },
    baseline: c(62208.83), scenario: switched ? c(0) : c(62208.83), delta: { etsCost: price ? known(0) : unknown('EUA_PRICE_NOT_GIVEN'), fuelEuPenalty: switched ? known(-62208.83) : known(0), total: price ? known(switched ? -62208.83 : 0) : unknown('EUA_PRICE_NOT_GIVEN'), co2: known(0), fuelEuBalance: known(0) },
    baselineAllocation: split, scenarioAllocation: split, hints: [...(switched ? ['SCENARIO_LOWERS_COST'] : []), 'FUELEU_DEFICIT_POOLING_OR_BORROWING_MAY_APPLY', ...(share ? [] : ['NO_CONTRACT_SHARE_GIVEN'])],
    assumptions: ['FUEL_COST_NOT_INCLUDED', ...(price ? ['EUA_PRICE_ASSUMED'] : []), switched ? 'FUEL_SWITCH_ENERGY_EQUIVALENT' : 'NO_FUEL_SWITCH'], limits: ['NOT_A_VERIFIED_REPORT', 'NOT_A_SURRENDER_OR_POOLING_DECISION'], finality: 'FINAL', finalityReasons: [] }
}
let shown: unknown, record: unknown
beforeEach(async () => {
  await changeAppLanguage('en', false)
  shown = summary(); record = report(); sent.length = 0; asked.length = 0
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, canReadCompanies: true, canCreate: false, canSearch: false, actorId: me, tenantId: '55555555-5555-4555-8555-555555555555', csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (init?.method && init.method !== 'GET') { sent.push({ url, method: init.method, body: JSON.parse(String(init.body)) as Record<string, unknown> }); return json(record) }
    if (url.includes('/summary')) return json(shown)
    if (url.includes('/cost-scenario')) { asked.push(url); return json(cost(url)) }
    if (url.includes('/waste-balance')) return json({ ...named, from: '2026-01-01T00:00:00Z', to: at, tanks: [], pending: 2, records: [], soundingGaps: [{ tankId: 'T-1', label: 'Sludge tank 1', missing: ['OPENING', 'CLOSING'] }],
      epi: [{ stream: 'OIL_RESIDUE', measure: 'GENERATED', quantity: { state: 'UNKNOWN', quantity: null, unit: null, reasons: ['NO_RETENTION_RECORD'] }, verified: true, records: [] }] })
    if (url.includes(`/emissions/reports/${id}`)) return json(record)
    if (url.includes('/emissions/reports')) return json(fleet([{ id, ...named, state: 'DRAFT', version: 3, startAt: at, endAt: null, scope: null, fromPort: null, toPort: null, missingCount: 5, canEdit: true, savedAt: at }]))
    if (url.includes('/factor-sets/proposals')) return json([])
    if (url.includes(`/factor-sets/${set}`)) return json({ id: set, kind: 'EU_ETS', number: 1, state: 'DRAFT', version: 2, revision: 1, invalid: [], missing: ['parameters'], steps: ['APPROVE', 'WITHDRAW'], canSave: true,
      content: { title: 'FICTIONAL title', note: null, sources: [], fuels: [], bands: [], years: [{ year: 2026, value: 70, source: 'S1' }], parameters: [{ key: 'GWP_CH4', value: null, source: 'S1' }] },
      createdBy: me, createdAt: at, savedAt: at, approvedBy: null, approvedAt: null, history: [] })
    if (url.includes('/factor-sets')) return json({ items: [{ id: set, kind: 'EU_ETS', number: 1, state: 'DRAFT', version: 2, title: 'FICTIONAL title', missingCount: 1, approvedAt: null, savedAt: at, canEdit: true }], canDraft: true, canApprove: true })
    return json({}, 404)
  }))
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })
const open = (address: string) => { history.replaceState(null, '', address); return render(<EmissionsWorkspace/>) }

describe('energy and emissions', () => {
  it('shows a tug as not rated with the reason and every missing figure as unknown, never zero', async () => {
    open(`/app/emissions?vessel=${ship}`)
    const cii = await screen.findByTestId('emission-cii')
    expect(cii).toHaveAttribute('data-applicability', 'NOT_APPLICABLE')
    expect(within(cii).getByText(/A tug is not a ship type/)).toBeInTheDocument()
    expect(cii.querySelector('[data-status="A"], [data-status="B"], [data-status="C"], [data-status="D"], [data-status="E"]')).toBeNull()
    const totals = screen.getByTestId('emission-totals')
    expect(totals.querySelector('[data-reasons="NO_APPROVED_FUEL_FACTORS COVERAGE_GAP"]')).not.toBeNull()
    expect(within(totals).queryByText(/^0 t$/)).toBeNull()
    expect(document.querySelector('[data-state="NO_APPROVED_SET"]')).not.toBeNull()
    expect(document.querySelector('[data-state="COVERAGE_GAP"]')).not.toBeNull()
  })
  it('refuses a rating for a ship that is not rated', async () => {
    shown = summary({ cii: { ...(summary().cii), rating: 'A' } }); open(`/app/emissions?vessel=${ship}`)
    await waitFor(() => expect(screen.queryByTestId('emission-cii')).toBeNull())
    expect(await screen.findByRole('button', { name: /try again|retry/i })).toBeInTheDocument()
  })
  it('lists the fuel reports of every vessel without a vessel chosen', async () => {
    open('/app/emissions')
    expect(await screen.findByText('Choose a vessel in the list to see its year figures and its waste balance.')).toBeInTheDocument()
    expect((await screen.findAllByText('Draft')).length).toBeGreaterThan(0)
  })
  it('shows the sludge generated as unknown without a sounding and counts the unsent records apart', async () => {
    open(`/app/emissions?vessel=${ship}`); await screen.findByTestId('emission-cii')
    await userEvent.click(screen.getByRole('radio', { name: 'Sludge and waste' }))
    const epi = await screen.findByTestId('emission-epi')
    expect(epi.querySelector('[data-measure="GENERATED"] [data-state="UNKNOWN"]')).not.toBeNull()
    expect(document.querySelector('[data-state="PENDING"]')).toHaveTextContent('2')
    // QA: the view names the tank that lacks a sounding and which one.
    const gaps = screen.getByTestId('emission-sounding-gaps')
    expect(gaps.querySelector('[data-tank="T-1"]')).toHaveTextContent('Sludge tank 1: at the start of the period, at the end of the period')
  })
  it('shows year-to-date figures of a ship as provisional, never green and never rated', async () => {
    const provisional = (value: number) => ({ state: 'PROVISIONAL', value, reasons: ['YEAR_TO_DATE', 'UNVERIFIED_REPORTS'] })
    const base = summary()
    shown = summary({ facts: { ...base.facts, kind: 'SHIP', shipType: 'BULK_CARRIER', grossTonnage: 43000, deadweight: 81000 },
      coverage: { ...base.coverage, gaps: [], coveredUntil: at, finished: false, tail: { from: at, to: at }, reports: 2, unverified: 1 },
      totals: { fuels: [{ fuel: 'HFO', mass: provisional(5500) }], co2: provisional(17127), distance: provisional(60000), transportWork: provisional(1) },
      cii: { applicability: 'APPLICABLE', applicabilityReasons: [], attained: provisional(3.5241), reference: known(4.1991), reductionFactor: known(11), required: known(3.7372), rating: null, boundaries: [3.2, 3.5, 3.9, 4.4], capacity: 81000, metric: 'DWT', reasons: ['RATING_NEEDS_FINAL_YEAR'] },
      finality: 'PROVISIONAL', finalityReasons: ['YEAR_TO_DATE', 'UNVERIFIED_REPORTS'] })
    open(`/app/emissions?vessel=${ship}`)
    const cii = await screen.findByTestId('emission-cii')
    expect(cii.querySelector('[data-status="A"], [data-status="B"], [data-status="C"], [data-status="D"], [data-status="E"]')).toBeNull()
    expect(within(cii).getByText(/only for a finished year/)).toBeInTheDocument()
    expect(within(cii).getByText(/3\.5241.*\(Provisional\)/)).toBeInTheDocument()
    const finality = screen.getByTestId('emission-finality')
    expect(finality).toHaveAttribute('data-finality', 'PROVISIONAL')
    expect(finality.querySelector('[data-status="PROVISIONAL"]')).not.toBeNull()
    expect(document.querySelector('[data-state="YEAR_TO_DATE"]')).not.toBeNull()
    expect(screen.getByTestId('emission-totals')).toHaveTextContent('(Provisional)')
  })
  it('refuses a rating on a provisional attained value', async () => {
    const base = summary()
    shown = summary({ cii: { ...base.cii, applicability: 'APPLICABLE', applicabilityReasons: [], attained: { state: 'PROVISIONAL', value: 3, reasons: ['YEAR_TO_DATE'] }, rating: 'A' } }); open(`/app/emissions?vessel=${ship}`)
    expect(await screen.findByRole('button', { name: /try again|retry/i })).toBeInTheDocument()
  })
  it('names what is missing and keeps Submit closed', async () => {
    open(`/app/emissions?vessel=${ship}&record=${id}`)
    const missing = await screen.findByTestId('emission-report-missing')
    expect(within(missing).getByText('Cargo carried (or why it is not known)')).toBeInTheDocument()
    await userEvent.click(screen.getByText('Submit', { selector: 'summary' }))
    expect(screen.getByRole('button', { name: 'Submit' })).toBeDisabled()
  })
  it('sends a step with the expected version', async () => {
    record = report({ missing: [] }); open(`/app/emissions?vessel=${ship}&record=${id}`)
    await userEvent.click(await screen.findByText('Submit', { selector: 'summary' }))
    await userEvent.click(screen.getByRole('button', { name: 'Submit' }))
    await waitFor(() => expect(sent).toHaveLength(1))
    expect(sent[0]).toMatchObject({ method: 'POST', body: { action: 'SUBMIT', expectedVersion: 3, reason: null } })
    expect(sent[0].url).toContain(`/emissions/reports/${id}/steps?vesselId=${ship}`)
  })
  it('PO UAT 23.12.2026: the report form ends with the standard bar "Cancel · Save", fixed at the bottom right as a direct child of the form', async () => {
    open(`/app/emissions?vessel=${ship}&record=${id}&mode=edit`)
    const form = await screen.findByRole('form', { name: 'Fuel report' })
    const bar = form.querySelector(':scope > .record-form-actions') as HTMLElement
    expect(bar).toHaveClass('record-form-actions--sticky')
    expect(within(bar).getAllByRole('button').map(b => b.textContent)).toEqual(['Cancel', 'Save'])
    expect(within(bar).getByRole('button', { name: 'Save' })).toHaveAttribute('type', 'submit')
  })
})

describe('emission factors', () => {
  it('shows a draft with its missing values and keeps Approve closed', async () => {
    history.replaceState(null, '', `/app/emission-factors?set=${set}`); render(<EmissionFactorsWorkspace/>)
    const missing = await screen.findByTestId('emission-factor-missing')
    expect(within(missing).getByText('Every parameter')).toBeInTheDocument()
    expect(document.querySelector('[data-state="MISSING"]')).not.toBeNull()
    await userEvent.click(screen.getByText('Approve', { selector: 'summary' }))
    expect(screen.getByRole('button', { name: 'Approve' })).toBeDisabled()
  })
  it('says which kinds have no approved set', async () => {
    history.replaceState(null, '', '/app/emission-factors'); render(<EmissionFactorsWorkspace/>)
    expect((await screen.findAllByText('No approved set of this kind: the figures that need it stay unknown.')).length).toBe(5)
  })
  it('lists each kind on the standard grid, with New only for a kind without an open draft', async () => {
    history.replaceState(null, '', '/app/emission-factors'); render(<EmissionFactorsWorkspace/>)
    expect(await screen.findByText('FICTIONAL title')).toBeInTheDocument()
    expect(screen.getAllByRole('button', { name: 'New draft from the proposal' }).length).toBe(4)
  })

  it('shows the cost scenario with unknown ETS cost and split until a price and a share are given (RAD-013)', async () => {
    open(`/app/emissions?vessel=${ship}`)
    await userEvent.click(await screen.findByRole('radio', { name: 'Cost scenario' }))
    const table = await screen.findByTestId('emission-cost-table')
    const etsCost = table.querySelector('[data-row="rowEtsCost"] td') as HTMLElement
    expect(etsCost.querySelector('[data-state="UNKNOWN"]')).not.toBeNull()
    expect(within(etsCost).getByText(/no EUA price given/)).toBeInTheDocument()
    expect(within(table.querySelector('[data-row="rowEtsCost"]') as HTMLElement).queryByText(/^0 EUR$/)).toBeNull()
    expect(screen.getByTestId('emission-cost-hints').querySelector('[data-hint="NO_CONTRACT_SHARE_GIVEN"]')).not.toBeNull()
    expect(screen.getByText('Hints are decision support for a person; they are no surrender, pooling or contract decision.')).toBeInTheDocument()
    expect(document.querySelector('[data-assumption="NO_FUEL_SWITCH"]')).not.toBeNull()
    expect(document.querySelector('[data-limit="NOT_A_SURRENDER_OR_POOLING_DECISION"]')).toHaveTextContent('Not a surrender, banking, borrowing or pooling decision.')
    expect(asked[0]).toContain('/cost-scenario?year=')
    expect(asked[0]).not.toContain('euaPrice')
  })

  it('sends the assumed price, the share and the fuel switch, and never as zero when left empty (RAD-013)', async () => {
    open(`/app/emissions?vessel=${ship}`)
    await userEvent.click(await screen.findByRole('radio', { name: 'Cost scenario' }))
    await screen.findByTestId('emission-cost-table')
    await userEvent.type(screen.getByLabelText('EUA price (EUR per t, assumed)'), '80')
    await userEvent.type(screen.getByLabelText('Charterer share of the ETS cost (%)'), '100')
    await userEvent.click(screen.getByRole('button', { name: 'Add switch' }))
    const row = screen.getByTestId('emission-switch')
    await userEvent.clear(within(row).getByLabelText('Share switched (%)')); await userEvent.type(within(row).getByLabelText('Share switched (%)'), '10')
    await userEvent.click(screen.getByRole('button', { name: 'Calculate' }))
    await waitFor(() => expect(asked).toHaveLength(2))
    const q = new URL(asked[1], 'http://x').searchParams
    expect(q.get('euaPrice')).toBe('80'); expect(q.get('chartererEts')).toBe('100'); expect(q.get('switches')).toBe('HFO>LNG:10'); expect(q.has('chartererFuelEu')).toBe(false)
    expect(await screen.findByText('The scenario lowers the regulatory cost (fuel prices not included).')).toBeInTheDocument()
    const split = screen.getByTestId('emission-cost-split')
    expect(split.querySelectorAll('[data-reasons="CONTRACT_SHARE_NOT_GIVEN"]').length).toBeGreaterThan(0)
  })
})
