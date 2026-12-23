import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { EmissionApplicabilityWorkspace, readEmissionRoute } from './EmissionApplicabilityWorkspace'
import { decodeEmissionFleet, decodeEmissionVessel } from './emission-applicability-api'
import { menuPlace } from './menu-v2'

// RAD-012: Uyum › Mevzuat › Emisyon mevzuatı uygulanabilirliği. Mocked API only; synthetic ids and FICTIONAL names.
const ship = '11111111-1111-4111-8111-111111111111', tug = '22222222-2222-4222-8222-222222222222'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const regime = (code: string) => ({ code, ruleId: 'RAD012-' + code, ruleVersion: 1, titleTr: code, titleEn: code, status: 'CANDIDATE', lifecycle: 'DRAFT', sourceId: 'S',
  sourceLocator: 'UNVERIFIED', sourceVerificationStatus: 'PENDING', exampleOnly: true, criteria: [{ field: 'vessel.gt', operator: 'GTE', value: 5000, verification: 'UNVERIFIED' }],
  blockers: ['CANDIDATE_NOT_IN_FORCE', 'SOURCE_UNVERIFIED', 'EXAMPLE_ONLY'] })
const regimes = ['FUELEU_MARITIME', 'EU_ETS', 'EU_MRV', 'IMO_DCS', 'IMO_CII'].map(regime)
const row = (patch: Record<string, unknown>) => ({ vesselId: ship, vesselCode: 'SYN-1', vesselName: 'Kurgusal gemi', kind: 'SHIP', vesselStatus: 'Active', regime: 'IMO_DCS',
  outcome: 'UNKNOWN', status: 'CANDIDATE', reviewRequired: true, mandatoryControl: false, unknownInputs: ['vessel.gt'], unverifiedInputs: [], blockers: ['CANDIDATE_NOT_IN_FORCE', 'INPUT_UNKNOWN'], ...patch })
const fleet = (patch: Record<string, unknown> = {}) => ({ asOf: '2026-12-14T08:00:00Z', regimes,
  vessels: [{ id: ship, code: 'SYN-1', name: 'Kurgusal gemi', kind: 'SHIP', status: 'Active' }, { id: tug, code: 'SYN-T', name: 'Kurgusal römorkör', kind: 'TUG', status: 'Active' }],
  items: [row({}), row({ regime: 'FUELEU_MARITIME', outcome: 'APPLIES', unknownInputs: [] }),
    row({ vesselId: tug, vesselCode: 'SYN-T', vesselName: 'Kurgusal römorkör', kind: 'TUG', regime: 'FUELEU_MARITIME', outcome: 'DOES_NOT_APPLY', unknownInputs: [] })],
  offset: 0, limit: 25, hasMore: false, computed: false, ...patch })
const leaf = (truth: number, field: string) => ({ path: 'when', truth, reason: truth === 0 ? 'Unknown' : 'compared', field, operator: 'GTE', children: [], reviewRequired: truth === 0 })
const detail = () => ({ asOf: '2026-12-14T08:00:00Z', vessel: { id: ship, code: 'SYN-1', name: 'Kurgusal gemi', kind: 'SHIP', status: 'Active' }, profileRevision: null,
  inputs: [{ field: 'context.mode', knowledge: 'Known', value: 'SHIP', provenance: 'ServerVessel' }, { field: 'vessel.gt', knowledge: 'Unknown', value: null, provenance: 'AdapterUnavailable' },
    { field: 'voyage.euPortCall', knowledge: 'Unknown', value: null, provenance: 'AdapterUnavailable' }],
  regimes, results: regimes.map(r => ({ regime: r.code, ruleId: r.ruleId, ruleVersion: 1, outcome: 'UNKNOWN', status: 'CANDIDATE', lifecycle: 'DRAFT', reviewRequired: true, mandatoryControl: false,
    unknownInputs: ['vessel.gt'], unverifiedInputs: [], blockers: ['CANDIDATE_NOT_IN_FORCE', 'SOURCE_UNVERIFIED', 'INPUT_UNKNOWN'],
    reason: { path: 'rule', truth: 0, reason: 'scope_and_predicate', field: null, operator: 'all', children: [leaf(0, 'vessel.gt')], reviewRequired: true },
    criteria: r.criteria, sourceId: 'S', sourceLocator: 'UNVERIFIED', sourceVerificationStatus: 'PENDING', exampleOnly: true })), computed: false })
const fetcher = vi.fn()
let answer: () => Response = () => json(fleet())
beforeEach(async () => {
  await changeAppLanguage('tr', false)
  answer = () => json(fleet())
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, canReadCompanies: true, canCreate: false, canSearch: false,
      actorId: '44444444-4444-4444-8444-444444444444', tenantId: '55555555-5555-4555-8555-555555555555', csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (url.includes(`/emission-applicability/vessels/${ship}`)) return json(detail())
    if (url.includes('/emission-applicability')) return answer()
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })

describe('emission applicability contract', () => {
  it('decodes strictly and refuses a candidate that claims a mandatory control or a computed figure', () => {
    expect(decodeEmissionFleet(fleet()).items.map(r => r.id)).toContain(`${ship}:IMO_DCS`)
    expect(() => decodeEmissionFleet(fleet({ items: [row({ mandatoryControl: true })] }))).toThrow()
    expect(() => decodeEmissionFleet(fleet({ items: [row({ outcome: 'NOT_APPLICABLE' })] }))).toThrow()
    expect(() => decodeEmissionFleet(fleet({ computed: true }))).toThrow()
    expect(decodeEmissionVessel(detail()).results[0].reason.children[0].truth).toBe('Unknown')
    expect(() => decodeEmissionVessel({ ...detail(), results: [{ ...detail().results[0], reason: { ...detail().results[0].reason, truth: 3 } }] })).toThrow()
  })
  it('is a closed contract: extra keys, a review-free candidate and a fractional rule version are refused (m6)', () => {
    expect(() => decodeEmissionFleet(fleet({ items: [row({ co2Tonnes: 12.5 })] }))).toThrow()
    expect(() => decodeEmissionFleet({ ...fleet(), co2Tonnes: 1 })).toThrow()
    expect(() => decodeEmissionFleet(fleet({ regimes: [{ ...regimes[0], costEur: 1 }, ...regimes.slice(1)] }))).toThrow()
    expect(() => decodeEmissionFleet(fleet({ vessels: [{ id: ship, code: 'SYN-1', name: 'x', kind: 'SHIP', status: 'Active', gt: 1 }] }))).toThrow()
    const result = detail().results[0]
    expect(() => decodeEmissionVessel({ ...detail(), results: [{ ...result, co2Tonnes: 3 }, ...detail().results.slice(1)] })).toThrow()
    expect(() => decodeEmissionVessel({ ...detail(), results: [{ ...result, reason: { ...result.reason, extra: 1 } }, ...detail().results.slice(1)] })).toThrow()
    expect(() => decodeEmissionVessel({ ...detail(), inputs: [{ ...detail().inputs[0], verifiedBy: 'x' }] })).toThrow()
    expect(() => decodeEmissionVessel({ ...detail(), results: [{ ...result, criteria: [{ ...result.criteria[0], extra: true }] }, ...detail().results.slice(1)] })).toThrow()
    // A candidate is always review-required; an UNKNOWN is never review-free.
    expect(() => decodeEmissionFleet(fleet({ items: [row({ reviewRequired: false, outcome: 'APPLIES', unknownInputs: [] })] }))).toThrow()
    expect(() => decodeEmissionVessel({ ...detail(), results: [{ ...result, reviewRequired: false }, ...detail().results.slice(1)] })).toThrow()
    // Rule versions are positive integers.
    expect(() => decodeEmissionVessel({ ...detail(), results: [{ ...result, ruleVersion: 1.5 }, ...detail().results.slice(1)] })).toThrow()
    expect(() => decodeEmissionFleet(fleet({ regimes: [{ ...regimes[0], ruleVersion: 0 }, ...regimes.slice(1)] }))).toThrow()
    // A row's status is its regime's status in the same response; an in-force mandatory control never rests on a declared input.
    expect(() => decodeEmissionFleet(fleet({ items: [row({ status: 'IN_FORCE' })] }))).toThrow()
    const inForce = regimes.map(r => r.code === 'IMO_DCS' ? { ...r, status: 'IN_FORCE', blockers: [] } : r)
    expect(decodeEmissionFleet(fleet({ regimes: inForce, items: [row({ status: 'IN_FORCE', outcome: 'APPLIES', reviewRequired: false, mandatoryControl: true, unknownInputs: [], blockers: [] })] })).items[0].mandatoryControl).toBe(true)
    expect(() => decodeEmissionFleet(fleet({ regimes: inForce, items: [row({ status: 'IN_FORCE', outcome: 'APPLIES', reviewRequired: false, mandatoryControl: true, unknownInputs: [], unverifiedInputs: ['vessel.gt'], blockers: [] })] }))).toThrow()
    expect(() => decodeEmissionFleet(fleet({ regimes: regimes.map(r => ({ ...r, blockers: [] })) }))).toThrow()
  })
  it('reads only its own addresses and has a menu place under Uyum › Mevzuat', () => {
    expect(readEmissionRoute({ pathname: '/app/emission-applicability', search: '?f.regime=EU_ETS&page=2' })).toEqual({ vessel: null, invalid: false })
    expect(readEmissionRoute({ pathname: `/app/emission-applicability/${ship}`, search: '' })).toEqual({ vessel: ship, invalid: false })
    expect(readEmissionRoute({ pathname: '/app/emission-applicability/not-a-guid', search: '' }).invalid).toBe(true)
    expect(readEmissionRoute({ pathname: `/app/emission-applicability/${ship}`, search: '?page=2' }).invalid).toBe(true)
    expect(menuPlace('emission-applicability')?.page.section).toBe('compliance')
    expect(menuPlace('emission-applicability')?.page.group).toBe('regulation')
  })
})

describe('EmissionApplicabilityWorkspace', () => {
  it('lists vessel x regime rows with candidate and unknown badges, never the success tone', async () => {
    history.replaceState(null, '', '/app/emission-applicability')
    render(<EmissionApplicabilityWorkspace/>)
    await waitFor(() => expect(document.querySelector('[data-outcome]')).not.toBeNull())
    const grid = screen.getByRole('table')
    expect(within(grid).getAllByText('Bilinmiyor').length).toBeGreaterThan(0)
    expect(within(grid).getAllByText('Aday (bilgi)').length).toBeGreaterThanOrEqual(3)
    expect(within(grid).getAllByText('Uygulanmaz').length).toBeGreaterThan(0)
    expect(within(grid).getAllByText('Römorkör').length).toBeGreaterThan(0)
    expect(document.querySelector('[data-tone="success"]')).toBeNull()
    expect(document.querySelector('[data-outcome="UNKNOWN"]')).toHaveAttribute('data-tone', 'unknown')
    expect(screen.getByText(/emisyon miktarı, maliyet veya izin hesaplanmaz/)).toBeInTheDocument()
  })

  it('names a source conflict between two in-force rules instead of a silent candidate (m2)', async () => {
    answer = () => json(fleet({ regimes: regimes.map(r => r.code === 'EU_ETS' ? { ...r, blockers: ['SOURCE_CONFLICT', ...r.blockers] } : r) }))
    history.replaceState(null, '', '/app/emission-applicability')
    render(<EmissionApplicabilityWorkspace/>)
    await waitFor(() => expect(document.querySelector('[data-state="SOURCE_CONFLICT"]')).not.toBeNull())
    expect(document.querySelector('[data-state="SOURCE_CONFLICT"]')).toHaveAttribute('data-regime', 'EU_ETS')
    expect(screen.getByText(/iki yürürlükte kural var \(kaynak çelişkisi\)/)).toBeInTheDocument()
  })

  it('opens a vessel with its inputs and the reason tree, unknown inputs shown as unknown', async () => {
    history.replaceState(null, '', '/app/emission-applicability')
    render(<EmissionApplicabilityWorkspace/>)
    await waitFor(() => expect(document.querySelector('[data-outcome]')).not.toBeNull())
    const grid = screen.getByRole('table')
    await userEvent.dblClick(within(grid).getAllByRole('row').find(r => r.textContent?.includes('IMO DCS') && r.textContent.includes('SYN-1'))!)
    await waitFor(() => expect(window.location.pathname).toBe(`/app/emission-applicability/${ship}`))
    expect(await screen.findByText('Kullanılan girdiler')).toBeInTheDocument()
    expect(document.querySelector('[data-field="voyage.euPortCall"]')).toHaveAttribute('data-knowledge', 'Unknown')
    expect(screen.getByText('Bu gemi için mevzuat profili kaydedilmemiş.')).toBeInTheDocument()
    expect(document.querySelectorAll('article[data-regime]')).toHaveLength(5)
    expect(screen.getAllByText(/Aday kural, yürürlükte değil/).length).toBe(5)
    expect(document.querySelector('[data-tone="success"]')).toBeNull()
  })

  it('shows the error with retry, the denied state and the offline state', async () => {
    answer = () => json({ code: 'service_unavailable' }, 503)
    history.replaceState(null, '', '/app/emission-applicability')
    const { unmount } = render(<EmissionApplicabilityWorkspace/>)
    expect(await screen.findByText('Uygulanabilirlik yüklenemedi.')).toBeInTheDocument()
    answer = () => json(fleet())
    await userEvent.click(screen.getByRole('button', { name: 'Yeniden dene' }))
    await waitFor(() => expect(document.querySelector('[data-outcome]')).not.toBeNull())
    unmount()
    answer = () => json({ code: 'permission_denied' }, 403)
    const denied = render(<EmissionApplicabilityWorkspace/>)
    expect(await screen.findByText('Emisyon uygulanabilirliğini okuma yetkiniz yok.')).toBeInTheDocument()
    denied.unmount()
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(false)
    answer = () => { throw new TypeError('offline') }
    render(<EmissionApplicabilityWorkspace/>)
    expect(await screen.findByText('Çevrimdışısınız; uygulanabilirlik şu anda okunamıyor.')).toBeInTheDocument()
  })
})
