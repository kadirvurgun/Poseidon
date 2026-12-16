import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { CyberResilienceWorkspace, readResilienceRoute } from './CyberResilienceWorkspace'
import { readFleetRestoreTests, readResilienceOverview } from './cyber-resilience-api'
import { menuPlace } from './menu-v2'

const navigated: string[] = []
vi.mock('./app-navigation', async original => ({ ...(await original<typeof import('./app-navigation')>()), navigateTo: (href: string) => { navigated.push(href) } }))

// RAD-003-B: Uyum › Siber güvenlik › Siber dayanıklılık. Mocked API only; synthetic ids and FICTIONAL names.
const ship = '11111111-1111-4111-8111-111111111111', tug = '22222222-2222-4222-8222-222222222222'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const vessels = [{ id: ship, code: 'SYN-1', name: 'Kurgusal gemi', kind: 'Ship', canWrite: true, status: 'Active' }, { id: tug, code: 'SYN-T', name: 'Kurgusal römorkör', kind: 'Tug', canWrite: false, status: 'Active' }]
const required = { rule: { id: '33333333-3333-4333-8333-333333333333', kind: 'CYBER_REQUIRED_CONTROLS', revision: 2, state: 'APPROVED', title: 'FICTIONAL required controls', basis: 'FICTIONAL basis',
  items: [], acceptableAreas: ['HIGH'], validityMinutes: null, requireDeparture: null, approvedAt: '2026-11-01T00:00:00Z' }, recoveryMinutes: 240, dataLossMinutes: 60, periodMonths: 6 }
const vesselRow = (patch: Record<string, unknown> = {}) => ({ vesselId: ship, vesselCode: 'SYN-1', vesselName: 'Kurgusal gemi', kind: 'Ship', vesselStatus: 'Active', status: 'REVIEW_REQUIRED', reviewRequired: true,
  requiredSystems: 2, passing: 1, failed: 0, overdue: 1, missing: 0, notConfirmed: 0, unknown: 0, unclassified: 0, newestTestAt: '2026-12-01T10:00:00Z', nextDueAt: '2026-06-01T10:00:00Z', openIncidents: 0, ...patch })
const overview = (patch: Record<string, unknown> = {}) => ({ asOf: '2026-12-14T08:00:00Z', vessels, coverage: [], required, incidentsState: 'AVAILABLE',
  items: [vesselRow(), vesselRow({ vesselId: tug, vesselCode: 'SYN-T', vesselName: 'Kurgusal römorkör', kind: 'Tug', status: 'TARGETS_MET', reviewRequired: false, passing: 2, overdue: 0, openIncidents: 1 })], ...patch })
const test = (patch: Record<string, unknown> = {}) => ({ id: '66666666-6666-4666-8666-666666666666', vesselId: ship, vesselCode: 'SYN-1', vesselName: 'Kurgusal gemi', assetId: '77777777-7777-4777-8777-777777777777',
  assetCode: 'FIC-NAV', assetName: 'FICTIONAL navigation', state: 'RECORDED', outcome: 'UNKNOWN', recoveryMinutes: 120, dataLossMinutes: null, targetRecoveryMinutes: 240, targetDataLossMinutes: 60,
  newest: true, required: true, overdue: false, completedAt: '2026-12-01T10:00:00Z', dueAt: '2027-06-01T10:00:00Z', recordedAt: '2026-12-01T11:00:00Z', verifiedAt: null, ...patch })
const tests = (patch: Record<string, unknown> = {}) => ({ items: [test(), test({ id: '88888888-8888-4888-8888-888888888888', state: 'VERIFIED', outcome: 'FAIL', recoveryMinutes: 300, dataLossMinutes: 10,
  verifiedAt: '2026-12-02T10:00:00Z', vesselId: tug, vesselCode: 'SYN-T', vesselName: 'Kurgusal römorkör' })], total: 2, page: 1, pageSize: 500, truncated: false, vessels, coverage: [], required, ...patch })

const fetcher = vi.fn()
let overviewAnswer: () => Response = () => json(overview()), testsAnswer: () => Response = () => json(tests())
beforeEach(async () => {
  await changeAppLanguage('tr', false)
  overviewAnswer = () => json(overview()); testsAnswer = () => json(tests())
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, canReadCompanies: true, canCreate: false, canSearch: false,
      actorId: '44444444-4444-4444-8444-444444444444', tenantId: '55555555-5555-4555-8555-555555555555', csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (url.includes('/cyber-resilience')) return overviewAnswer()
    if (url.includes('/cyber-restore-tests')) return testsAnswer()
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })
const signal = () => new AbortController().signal

describe('cyber resilience contract', () => {
  it('decodes strictly: unknown never reads as ok and nothing passes without the approved list', async () => {
    expect((await readResilienceOverview(signal())).items).toHaveLength(2)
    for (const bad of [
      overview({ items: [vesselRow({ status: 'TARGETS_MET', reviewRequired: false })] }), // a met target with an overdue system
      overview({ items: [vesselRow({ reviewRequired: false })] }), // review-required status claimed review-free
      overview({ items: [vesselRow({ status: 'OK' })] }),
      overview({ required: null }), // a configured status without the approved list
      overview({ incidentsState: 'WITHHELD' }), // a withheld source reported as a number
      overview({ items: [vesselRow({ passing: 5 })] }), // counts that do not add up
      { ...overview(), extra: 1 },
    ]) { overviewAnswer = () => json(bad); await expect(readResilienceOverview(signal())).rejects.toThrow() }
    overviewAnswer = () => json(overview({ required: null, items: [vesselRow({ status: 'NOT_CONFIGURED', requiredSystems: 0, passing: 0, overdue: 0, nextDueAt: null })] }))
    expect((await readResilienceOverview(signal())).items[0].status).toBe('NOT_CONFIGURED')
    expect((await readFleetRestoreTests(signal())).items).toHaveLength(2)
    for (const bad of [
      tests({ required: null }), // targets without the list
      tests({ required: null, items: [test({ outcome: 'PASS', targetRecoveryMinutes: null, targetDataLossMinutes: null, dueAt: null, required: null })] }),
      tests({ items: [test({ vesselId: '99999999-9999-4999-8999-999999999999' })] }), // a row of a vessel outside the list
      tests({ items: [test({ outcome: 'OK' })] }),
    ]) { testsAnswer = () => json(bad); await expect(readFleetRestoreTests(signal())).rejects.toThrow() }
    expect(fetcher.mock.calls.some(([url]) => String(url).includes('cyber-restore-tests?pageSize=500'))).toBe(true)
  })

  it('reads only its own addresses and has a menu place under the cyber security page', () => {
    expect(readResilienceRoute({ pathname: '/app/cyber-resilience', search: '?f.status=FAILED&page=2' })).toEqual({ view: 'overview', invalid: false })
    expect(readResilienceRoute({ pathname: '/app/cyber-resilience/tests', search: '?sort=completedAt' })).toEqual({ view: 'tests', invalid: false })
    expect(readResilienceRoute({ pathname: '/app/cyber-resilience/other', search: '' }).invalid).toBe(true)
    expect(readResilienceRoute({ pathname: '/app/cyber-resilience', search: '?vessel=x' }).invalid).toBe(true)
    expect(menuPlace('cyber-resilience')?.page.id).toBe('cyber')
  })
})

describe('CyberResilienceWorkspace', () => {
  it('lists one row per vessel with the approved targets and no success tone', async () => {
    history.replaceState(null, '', '/app/cyber-resilience')
    render(<CyberResilienceWorkspace/>)
    await waitFor(() => expect(document.querySelector('[data-status]')).not.toBeNull())
    const grid = screen.getByRole('table')
    expect(within(grid).getAllByText('İnceleme gerekli').length).toBeGreaterThan(0)
    expect(within(grid).getByText('Hedefler karşılandı')).toBeInTheDocument()
    expect(document.querySelector('[data-status="REVIEW_REQUIRED"]')).toHaveAttribute('data-tone', 'warning')
    expect(document.querySelector('[data-tone="success"]')).toBeNull()
    expect(screen.getByTestId('resilience-targets')).toHaveAttribute('data-configured', 'true')
    expect(screen.getByText(/240 dk içinde kurtarma, en fazla 60 dk veri kaybı, her 6 ayda bir/)).toBeInTheDocument()
  })

  it('says not configured without the approved list and shows a withheld incident count as withheld', async () => {
    overviewAnswer = () => json(overview({ required: null, incidentsState: 'WITHHELD',
      items: [vesselRow({ status: 'NOT_CONFIGURED', requiredSystems: 0, passing: 0, overdue: 0, nextDueAt: null, openIncidents: null })] }))
    history.replaceState(null, '', '/app/cyber-resilience')
    render(<CyberResilienceWorkspace/>)
    await waitFor(() => expect(document.querySelector('[data-status="NOT_CONFIGURED"]')).not.toBeNull())
    expect(document.querySelector('[data-status="NOT_CONFIGURED"]')).toHaveAttribute('data-tone', 'warning')
    expect(screen.getByTestId('resilience-targets')).toHaveAttribute('data-configured', 'false')
    expect(document.querySelector('[data-rule-missing="CYBER_REQUIRED_CONTROLS"]')).not.toBeNull()
    expect(screen.getByText(/hiçbir test başarılı sayılmaz/)).toBeInTheDocument()
    expect(within(screen.getByRole('table')).getByText('Size görünmüyor')).toBeInTheDocument()
    expect(screen.getByText(/Bu sayı sıfır demek değildir/)).toBeInTheDocument()
  })

  it('switches to the restore tests of all vessels and opens the vessel screen of a row', async () => {
    history.replaceState(null, '', '/app/cyber-resilience')
    render(<CyberResilienceWorkspace/>)
    await waitFor(() => expect(document.querySelector('[data-status]')).not.toBeNull())
    // DESIGN-02: the view is a sidebar sub-page link, not an in-page tab button.
    await userEvent.click(within(screen.getByRole('navigation', { name: 'POSEIDON' })).getByRole('link', { name: 'Geri dönüş testleri' }))
    await waitFor(() => expect(document.querySelector('[data-outcome]')).not.toBeNull())
    expect(window.location.pathname).toBe('/app/cyber-resilience/tests')
    const grid = screen.getByRole('table')
    expect(document.querySelector('[data-outcome="UNKNOWN"]')).toHaveAttribute('data-tone', 'unknown')
    expect(document.querySelector('[data-outcome="FAIL"]')).toHaveAttribute('data-tone', 'danger')
    expect(within(grid).getByText('Kontrol bekliyor')).toBeInTheDocument()
    // Unknown data loss is shown as unknown, never as zero minutes.
    expect(within(grid).getAllByText('Bilinmiyor').length).toBeGreaterThan(0)
    navigated.length = 0
    await userEvent.dblClick(within(grid).getAllByRole('row').find(r => r.textContent?.includes('SYN-T'))!)
    await waitFor(() => expect(navigated).toEqual([`/app/cyber-control?vessel=${tug}`]))
    // New leads to the restore-test form of the only vessel the reader may write on.
    navigated.length = 0; await userEvent.click(screen.getByRole('button', { name: 'Yeni' }))
    await waitFor(() => expect(navigated).toEqual([`/app/cyber-control?vessel=${ship}#restore-new`]))
  })

  it('shows the error with retry, the denied state and the offline state', async () => {
    overviewAnswer = () => json({ code: 'service_unavailable' }, 503)
    history.replaceState(null, '', '/app/cyber-resilience')
    const { unmount } = render(<CyberResilienceWorkspace/>)
    expect(await screen.findByText('Geri dönüş testleri okunamadı.')).toBeInTheDocument()
    overviewAnswer = () => json(overview())
    await userEvent.click(screen.getByRole('button', { name: 'Yeniden dene' }))
    await waitFor(() => expect(document.querySelector('[data-status]')).not.toBeNull())
    unmount()
    overviewAnswer = () => json({ code: 'permission_denied' }, 403)
    const denied = render(<CyberResilienceWorkspace/>)
    expect(await screen.findByText('Geri dönüş testlerini okuma yetkiniz yok.')).toBeInTheDocument()
    denied.unmount()
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(false)
    overviewAnswer = () => { throw new TypeError('offline') }
    render(<CyberResilienceWorkspace/>)
    expect(await screen.findByText('Çevrimdışısınız. Bağlanıp yeniden deneyin.')).toBeInTheDocument()
  })
})
