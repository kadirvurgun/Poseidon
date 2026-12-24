import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import { changeAppLanguage } from '../i18n'
import { menuPlace } from './menu-v2'

// NP-15: AIS konumu ve harita. Leaflet is mocked (jsdom has no layout); mocked API only, synthetic ids, FICTIONAL vessels and MMSI-like numbers.
const leaflet = vi.hoisted(() => {
  const added = (..._args: unknown[]) => ({ addTo: vi.fn(), _args })
  const map = { setView: vi.fn(), fitBounds: vi.fn(), remove: vi.fn(), attributionControl: { setPrefix: vi.fn() } }
  return { map, api: { map: vi.fn<(...args: unknown[]) => typeof map>(() => map), tileLayer: vi.fn(added), polyline: vi.fn(added),
    circleMarker: vi.fn<(...args: unknown[]) => { bindTooltip: () => unknown }>(() => ({ bindTooltip: vi.fn(() => added()) })), latLngBounds: vi.fn<(...args: unknown[]) => object>(() => ({})) } }
})
vi.mock('leaflet', () => ({ default: leaflet.api }))
vi.mock('leaflet/dist/leaflet.css', () => ({}))

import { AisMapWorkspace } from './AisMapWorkspace'
import { escapeHtml } from './AisMap'
import { decodeAisPositions, decodeAisStatus } from './ais-api'

const ship = '22222222-2222-4222-8222-222222222201', other = '22222222-2222-4222-8222-222222222202'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const status = (state: string, map: Record<string, unknown> = {}) => ({ schemaVersion: 'ais-status.v1', state, provider: state === 'NOT_CONFIGURED' ? null : 'Kurgusal AIS',
  map: { tilesEnabled: false, tileUrlTemplate: null, attribution: null, maxZoom: 12, ...map } })
let observedAt = ''
let positions: { schemaVersion: string; state: string; provider: string; retrievedAt: string; items: Record<string, unknown>[] }
const freshPositions = () => ({ schemaVersion: 'ais-positions.v1', state: 'OK', provider: 'Kurgusal AIS', retrievedAt: new Date().toISOString(), items: [
  { vesselId: ship, vesselCode: 'SYN-1', vesselName: 'Kurgusal Yıldız', mmsi: '000000001', state: 'OBSERVED', latitude: 40.98, longitude: 28.95, speedKnots: 11.2, courseDegrees: 84,
    headingDegrees: 85, navigationalStatus: 'UNDER_WAY_USING_ENGINE', observedAt, source: 'AIS_OBSERVATION' },
  { vesselId: other, vesselCode: 'SYN-2', vesselName: 'Kurgusal Römorkör', mmsi: null, state: 'NO_MMSI', latitude: null, longitude: null, speedKnots: null, courseDegrees: null,
    headingDegrees: null, navigationalStatus: null, observedAt: null, source: 'AIS_OBSERVATION' }] })
const fetcher = vi.fn()
let answer: { status: unknown; positions: unknown }
beforeEach(async () => {
  await changeAppLanguage('tr', false)
  // The observation is 12 minutes old when the test starts (a module-level time would age while the files are transformed).
  observedAt = new Date(Date.now() - 12 * 60000).toISOString(); positions = freshPositions()
  answer = { status: status('NOT_CONFIGURED'), positions }
  Object.values(leaflet.api).forEach(f => f.mockClear())
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, canReadCompanies: true, canCreate: true, canSearch: false,
      actorId: '44444444-4444-4444-8444-444444444444', tenantId: '55555555-5555-4555-8555-555555555555', csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (url.endsWith('/ais/status')) return json(answer.status)
    if (url.includes('/ais/positions')) return json(answer.positions)
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); history.replaceState(null, '', '/') })
const requested = () => fetcher.mock.calls.map(([url]) => String(url))

describe('AIS contract', () => {
  it('drops a position outside the globe or without a time, and any position when the provider is not OK', () => {
    const odd = decodeAisPositions({ ...positions, items: [{ ...positions.items[0], latitude: 95 }] })
    expect(odd.items[0]).toMatchObject({ state: 'NO_OBSERVATION', latitude: null, longitude: null })
    const down = decodeAisPositions({ ...positions, state: 'UNAVAILABLE' })
    expect(down.items.every(i => i.latitude === null && i.state !== 'OBSERVED')).toBe(true)
    expect(() => decodeAisPositions({ ...positions, items: [{ ...positions.items[0], source: 'NOON_REPORT' }] })).toThrow()
  })
  it('accepts only an https tile template with z/x/y and otherwise keeps tiles off', () => {
    expect(decodeAisStatus(status('CONFIGURED', { tilesEnabled: true, tileUrlTemplate: 'http://tiles.fictional.invalid/{z}/{x}/{y}.png' })).map.tilesEnabled).toBe(false)
    expect(decodeAisStatus(status('CONFIGURED', { tilesEnabled: true, tileUrlTemplate: 'https://tiles.fictional.invalid/{z}/{x}/{y}.png' })).map.tilesEnabled).toBe(true)
  })
  it('is a view of Filo genel bakış in the menu', () => { expect(menuPlace('ais-map')?.page.id).toBe('fleet-overview') })
})

describe('AIS map page', () => {
  it('says NOT_CONFIGURED and draws no map, no marker and asks for no position or tile', async () => {
    history.replaceState(null, '', '/app/ais-map')
    render(<AisMapWorkspace/>)
    expect(await screen.findByText(/AIS sağlayıcısı yapılandırılmadı \(NOT_CONFIGURED\)/)).toBeInTheDocument()
    expect(screen.getByTestId('ais-human-record-note')).toHaveTextContent('AIS gözlemi öğle raporu veya seyir defteri gibi insan kaydının yerine geçmez.')
    expect(screen.queryByTestId('ais-map-canvas')).toBeNull()
    expect(screen.queryByRole('table')).toBeNull()
    expect(leaflet.api.map).not.toHaveBeenCalled()
    expect(leaflet.api.circleMarker).not.toHaveBeenCalled()
    expect(requested().some(url => url.includes('/ais/positions'))).toBe(false)
    expect(requested().every(url => url.startsWith('/api/'))).toBe(true)
  })

  it('shows each position as an AIS observation with its time, on a map without external tiles', async () => {
    answer = { status: status('CONFIGURED'), positions }
    history.replaceState(null, '', `/app/ais-map?vessel=${ship}`)
    render(<AisMapWorkspace/>)
    const grid = await screen.findByRole('table')
    const row = await within(grid).findByText('SYN-1 · Kurgusal Yıldız')
    expect(row.closest('tr')).toHaveTextContent('AIS gözlemi')
    expect(row.closest('tr')).toHaveTextContent('12 dakika önce')
    expect(within(grid).getByText('MMSI kayıtlı değil')).toBeInTheDocument()
    expect(screen.getByTestId('ais-tiles-note')).toHaveTextContent('Dış harita karoları kapalı (gizlilik). Operatör Ais:Map ayarıyla açabilir.')
    expect(await screen.findByTestId('ais-map-canvas')).toBeInTheDocument()
    await waitFor(() => expect(leaflet.api.circleMarker).toHaveBeenCalled())
    // One marker per observed vessel (a re-render may draw the map again, never a marker for the vessel without MMSI).
    expect(new Set(leaflet.api.circleMarker.mock.calls.map(call => JSON.stringify(call[0])))).toEqual(new Set([JSON.stringify([40.98, 28.95])]))
    expect(leaflet.api.tileLayer).not.toHaveBeenCalled()
    expect(requested().some(url => url.endsWith(`/ais/positions?vesselId=${ship}`))).toBe(true)
    expect(requested().every(url => url.startsWith('/api/'))).toBe(true)
  })

  it('uses only the tile template of the server when the operator switched tiles on', async () => {
    const template = 'https://tiles.fictional.invalid/{z}/{x}/{y}.png'
    answer = { status: status('CONFIGURED', { tilesEnabled: true, tileUrlTemplate: template, attribution: 'Kurgusal harita' }), positions }
    history.replaceState(null, '', '/app/ais-map')
    render(<AisMapWorkspace/>)
    await screen.findByTestId('ais-map-canvas')
    await waitFor(() => expect(leaflet.api.tileLayer).toHaveBeenCalledTimes(1))
    expect(leaflet.api.tileLayer.mock.calls[0][0]).toBe(template)
    // Leaflet writes the attribution as HTML: the operator text goes in escaped.
    expect(escapeHtml('<img src=x onerror=alert(1)> & "Kurgusal"')).toBe('&lt;img src=x onerror=alert(1)&gt; &amp; &quot;Kurgusal&quot;')
    expect(leaflet.api.polyline).not.toHaveBeenCalled()
  })

  it('shows no position while the provider cannot be reached', async () => {
    answer = { status: status('CONFIGURED'), positions: { ...positions, state: 'UNAVAILABLE' } }
    history.replaceState(null, '', '/app/ais-map')
    render(<AisMapWorkspace/>)
    expect(await screen.findByText(/\(UNAVAILABLE\)/)).toBeInTheDocument()
    expect(screen.queryByTestId('ais-map-canvas')).toBeNull()
  })
})
