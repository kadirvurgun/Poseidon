import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { ApiKeysWorkspace } from './ApiKeysWorkspace'
import { apiKeysPath, createBody, decodeApiKeys } from './api-keys-api'
import { menuPlace } from './menu-v2'
import { syntheticSecret } from '../test-secrets'

// NP-08: Entegrasyonlar › API anahtarları. Mocked API only; synthetic ids and FICTIONAL names. The key value is generated at run time (test-secrets.ts).
const keyId = '88888888-8888-4888-8888-888888888801', revokedId = '88888888-8888-4888-8888-888888888802'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const apiKey = (patch: Record<string, unknown> = {}) => ({ id: keyId, name: 'Kurgusal ERP okuyucu', companyId: null, companyName: null, keyPrefix: 'psk_syn1', scopes: ['vessels.read'],
  state: 'ACTIVE', createdBy: '44444444-4444-4444-8444-444444444444', createdAt: '2026-12-20T08:00:00Z', expiresAt: '2027-03-20T08:00:00Z', revokedBy: null, revokedAt: null,
  revokeReason: null, revision: 1, version: 3, canRevoke: true, secret: null, ...patch })
const revoked = apiKey({ id: revokedId, name: 'Kurgusal eski anahtar', state: 'REVOKED', canRevoke: false, keyPrefix: 'psk_syn2', revokedAt: '2026-12-21T08:00:00Z', revokeReason: 'Kurgusal gerekçe' })
const page = (items: unknown[]) => ({ schemaVersion: 'api-keys.v1', items, total: items.length, page: 1, pageSize: 25, canManage: true, scopes: ['vessels.read', 'purchase-orders.read'], maxDays: 365, rateLimitPerMinute: 60 })
const placeholderSecret = syntheticSecret()
const fetcher = vi.fn()
let calls: { url: string; body: unknown; headers: Record<string, string> }[] = []
beforeEach(async () => {
  await changeAppLanguage('tr', false)
  calls = []
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, canReadCompanies: true, canCreate: true, canSearch: false,
      actorId: '44444444-4444-4444-8444-444444444444', tenantId: '55555555-5555-4555-8555-555555555555', csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if ((init?.method ?? 'GET') !== 'GET') {
      calls.push({ url, body: JSON.parse(String(init!.body)), headers: init!.headers as Record<string, string> })
      if (url.endsWith('/revoke')) return json(apiKey({ state: 'REVOKED', canRevoke: false, version: 4 }))
      return json(apiKey({ name: 'Kurgusal rapor aracı', secret: placeholderSecret }))
    }
    if (url.includes('/integration/api-keys?')) return json(page([apiKey(), revoked]))
    if (url.endsWith('/integration/profiles/options')) return json({ companies: [{ id: '11111111-1111-4111-8111-111111111111', code: 'SYN', name: 'Kurgusal Denizcilik' }], connectors: [], events: [], allowPrivateAddresses: false })
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })

describe('API key contract', () => {
  it('maps only the known query, refuses a secret in a list and sends the chosen scopes sorted', () => {
    expect(apiKeysPath('page=2&pageSize=50&q=+erp+&state=REVOKED&sort=expiresAt&dir=asc&tenant=x')).toBe('integration/api-keys?page=2&pageSize=50&q=erp&state=REVOKED&sort=expiresAt&dir=asc')
    expect(apiKeysPath('page=1&pageSize=25&state=DELETED&sort=keyHash')).toBe('integration/api-keys?page=1&pageSize=25')
    expect(decodeApiKeys(page([apiKey()])).items[0].secret).toBeNull()
    expect(() => decodeApiKeys(page([apiKey({ secret: placeholderSecret })]))).toThrow()
    expect(() => decodeApiKeys(page([apiKey({ keyHash: 'x' })]))).toThrow()
    expect(createBody(keyId, ' Ad ', '', ['vessels.read', 'purchase-orders.read'], 30)).toEqual({ id: keyId, name: 'Ad', companyId: null, scopes: ['purchase-orders.read', 'vessels.read'], days: 30 })
  })
  it('is a tab of Entegrasyonlar in the menu', () => { expect(menuPlace('api-keys')?.page.id).toBe('integrations') })
})

describe('API keys page', () => {
  it('lists the keys with hint, scopes and state, explains the use and revokes one with a required reason', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', '/app/api-keys')
    render(<ApiKeysWorkspace/>)
    const grid = await screen.findByRole('table')
    expect(await within(grid).findByText('Kurgusal ERP okuyucu')).toBeInTheDocument()
    expect(within(grid).getByText('psk_syn1…')).toBeInTheDocument()
    expect(within(grid).getAllByText('Gemiler (salt okuma)').length).toBeGreaterThan(0)
    expect(within(grid).getByText('İptal edildi')).toBeInTheDocument()
    expect(within(grid).queryByText(/Son kullanım/i)).toBeNull()
    const usage = screen.getByTestId('api-key-usage')
    expect(usage).toHaveTextContent('Authorization: Bearer <anahtar>')
    expect(usage).toHaveTextContent('GET /api/v1/public/vessels')
    expect(usage).toHaveTextContent('GET /api/v1/public/purchase-orders')
    expect(usage).toHaveTextContent('Dakikada en çok 60 istek kabul edilir.')
    await user.click(within(grid).getByRole('radio', { name: /Kurgusal eski anahtar/ }))
    expect(screen.getByRole('button', { name: 'İptal et' })).toBeDisabled()
    await user.click(within(grid).getByRole('radio', { name: /Kurgusal ERP okuyucu/ }))
    await user.click(screen.getByRole('button', { name: 'İptal et' }))
    const form = screen.getByRole('form', { name: 'İptal et' })
    await user.click(within(form).getByRole('button', { name: 'İptal et' }))
    expect(within(form).getByText('Gerekçe yazın.')).toBeInTheDocument()
    expect(calls).toHaveLength(0)
    await user.type(within(form).getByLabelText(/Gerekçe/), 'Kurgusal sistem kapatıldı')
    await user.click(within(form).getByRole('button', { name: 'İptal et' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0].url).toMatch(new RegExp(`/integration/api-keys/${keyId}/revoke$`))
    expect(calls[0].body).toEqual({ expectedVersion: 3, reason: 'Kurgusal sistem kapatıldı' })
    expect(calls[0].headers['X-CSRF-TOKEN']).toBe('synthetic-only')
    expect(calls[0].headers['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
  })

  it('creates a key and shows it once, without keeping it in the browser', async () => {
    const user = userEvent.setup()
    const stored = vi.spyOn(Storage.prototype, 'setItem')
    history.replaceState(null, '', '/app/api-keys/new')
    render(<ApiKeysWorkspace/>)
    const name = await screen.findByLabelText(/^Ad/)
    await user.click(screen.getByRole('button', { name: 'Anahtar oluştur' }))
    expect(screen.getByText('Ad yazın.')).toBeInTheDocument()
    expect(screen.getByText('En az bir kapsam seçin.')).toBeInTheDocument()
    expect(calls).toHaveLength(0)
    await user.type(name, 'Kurgusal rapor aracı')
    await user.click(screen.getByRole('checkbox', { name: 'Gemiler (salt okuma)' }))
    await user.clear(screen.getByLabelText(/Geçerlilik/))
    await user.type(screen.getByLabelText(/Geçerlilik/), '400')
    await user.click(screen.getByRole('button', { name: 'Anahtar oluştur' }))
    expect(screen.getByText('Gün sayısı 1 ile 365 arasında olmalı.')).toBeInTheDocument()
    await user.clear(screen.getByLabelText(/Geçerlilik/))
    await user.type(screen.getByLabelText(/Geçerlilik/), '30')
    await user.click(screen.getByRole('button', { name: 'Anahtar oluştur' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0].body).toMatchObject({ name: 'Kurgusal rapor aracı', companyId: null, scopes: ['vessels.read'], days: 30 })
    expect((calls[0].body as { id: string }).id).toMatch(/^[0-9a-f-]{36}$/)
    expect(await screen.findByText(/bir daha gösterilmez; sayfadan çıkınca kaybolur/)).toBeInTheDocument()
    expect(screen.getByLabelText('API anahtarı')).toHaveValue(placeholderSecret)
    expect(screen.getByRole('button', { name: 'Kopyala' })).toBeEnabled()
    for (const [, value] of stored.mock.calls) expect(String(value)).not.toContain(placeholderSecret)
  })
})
