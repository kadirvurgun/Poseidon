import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { defaultGridQuery } from '../components/patterns'
import { IntegrationProfileWorkspace } from './IntegrationProfileWorkspace'
import { decodeProfile, decodeProfilePage, emptyDraft, profileBody, profilesPath } from './integration-profiles-api'

// UXF-05: Entegrasyonlar › Entegrasyon profilleri. Mocked API only; synthetic ids, FICTIONAL names and an .invalid address; no secret value exists.
const draftId = '66666666-6666-4666-8666-666666666601', liveId = '66666666-6666-4666-8666-666666666602'
const companyId = '11111111-1111-4111-8111-111111111111'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const profile = (patch: Record<string, unknown> = {}) => ({
  id: draftId, companyId, companyName: 'Kurgusal Denizcilik', name: 'Kurgusal web kancası', connectorType: 'WEBHOOK_OUT', direction: 'OUTBOUND',
  endpointUrl: 'https://hooks.fictional-partner.invalid/poseidon', authType: 'HMAC_SIGNATURE', secretId: 'fictional/webhook', secretVersion: 'v1', secretAvailable: false,
  events: ['INTEGRATION_RUN_FINISHED'], schedule: 'ON_EVENT', catalogConnectorId: null, catalogConnectorCode: null, notes: null, status: 'DRAFT', statusChangedAt: null,
  revision: 1, version: 2, lastTest: null, missing: [], deliveries: 0, canManage: true, canEdit: true, canDelete: true, canTest: true,
  provenance: 'UserDeclaredUnverified', createdAt: '2026-12-21T08:00:00Z', updatedAt: '2026-12-21T08:00:00Z', ...patch })
const live = profile({ id: liveId, name: 'Kurgusal ERP', status: 'ENABLED', canEdit: false, canDelete: false, version: 5,
  lastTest: { at: '2026-12-21T09:00:00Z', outcome: 'OK', statusCode: 204, durationMs: 120, errorCode: null, current: true } })
const options = { companies: [{ id: companyId, code: 'SYN', name: 'Kurgusal Denizcilik' }], connectors: [],
  events: [{ code: 'INTEGRATION_RUN_FINISHED', delivered: true }, { code: 'CERTIFICATE_EXPIRING', delivered: false }], allowPrivateAddresses: false }
const fetcher = vi.fn()
let calls: { url: string; method: string; body: unknown; headers: Record<string, string> }[] = []
let failure: Response | null = null
let testAnswer: unknown = null
beforeEach(async () => {
  await changeAppLanguage('tr', false)
  calls = []; failure = null; testAnswer = null
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, canReadCompanies: true, canCreate: true, canSearch: false,
      actorId: '44444444-4444-4444-8444-444444444444', tenantId: '55555555-5555-4555-8555-555555555555', csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    const method = init?.method ?? 'GET'
    if (method !== 'GET') {
      calls.push({ url, method, body: init?.body ? JSON.parse(String(init.body)) : null, headers: init?.headers as Record<string, string> })
      if (failure) return failure
      if (method === 'DELETE') return new Response(null, { status: 204 })
      if (url.endsWith('/test')) return json(testAnswer)
      if (url.endsWith('/status')) return json(profile({ status: 'DISABLED', version: 6 }))
      return json(profile({ version: 3 }))
    }
    if (url.includes('/integration/profiles?')) return json({ items: [profile(), live], offset: 0, limit: 25, total: 2, canManage: true })
    if (url.endsWith('/integration/profiles/options')) return json(options)
    if (url.includes(`/integration/profiles/${draftId}/deliveries`)) return json({ items: [], offset: 0, limit: 25, total: 0 })
    if (url.endsWith(`/integration/profiles/${draftId}`)) return json(profile())
    if (url.endsWith(`/integration/profiles/${liveId}`)) return json(live)
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })

describe('integration profile contract', () => {
  it('maps the grid query and decodes strictly', () => {
    const path = profilesPath({ ...defaultGridQuery, q: ' erp ', sort: 'lastTestAt', dir: 'desc', filters: { status: 'ENABLED', connectorType: 'ERP', direction: 'INBOUND' } })
    expect(Object.fromEntries(new URLSearchParams(path.split('?')[1]))).toEqual({ q: 'erp', status: 'ENABLED', connectorType: 'ERP', direction: 'INBOUND',
      sort: 'lastTestAt', dir: 'desc', offset: '0', limit: '25' })
    expect(profilesPath({ ...defaultGridQuery, sort: 'tenantId', filters: { connectorType: 'FTP' } })).toBe('integration/profiles?status=all&offset=0&limit=25')
    expect(decodeProfilePage({ items: [profile()], offset: 0, limit: 25, total: 1, canManage: true }).items[0].lastTest).toBeNull()
    expect(() => decodeProfile(profile({ status: 'ACTIVE' }))).toThrow()
    expect(() => decodeProfile(profile({ connectorType: 'FTP' }))).toThrow()
    // A secret value in an answer is a broken contract, never displayed.
    expect(() => decodeProfile(profile({ secret: 'x' }))).toThrow()
  })
  it('sends empty optional fields as null, no secret entry without authentication and no events for inbound', () => {
    const draft = { ...emptyDraft(companyId), name: ' Kurgusal ', connectorType: 'ERP', direction: 'INBOUND', secretId: 'x', events: ['INTEGRATION_RUN_FINISHED'] }
    expect(profileBody(draft, null)).toEqual({ name: 'Kurgusal', companyId, connectorType: 'ERP', direction: 'INBOUND', endpointUrl: null, authType: 'NONE',
      secretId: null, secretVersion: null, events: [], schedule: null, catalogConnectorId: null, notes: null, erpSystem: null })
    expect(profileBody({ ...draft, authType: 'BEARER_TOKEN', secretVersion: 'v1' }, 4)).toMatchObject({ secretId: 'x', secretVersion: 'v1', expectedVersion: 4 })
  })
})

describe('integration profile page', () => {
  it('opens on the grid; an enabled profile must be disabled before Edit or Delete', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', '/app/integration-hub')
    render(<IntegrationProfileWorkspace/>)
    const grid = await screen.findByRole('table')
    expect(await within(grid).findByText('Kurgusal ERP')).toBeInTheDocument()
    expect(within(grid).getByText('Test edilmedi')).toBeInTheDocument()
    expect(within(grid).getAllByText('Etkin').length).toBeGreaterThan(0)
    await user.click(within(grid).getByRole('radio', { name: /Kurgusal ERP/ }))
    expect(screen.getByRole('button', { name: 'Sil' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Düzenle' })).toBeDisabled()
    await user.click(within(grid).getByRole('radio', { name: /Kurgusal web kancası/ }))
    await user.click(screen.getByRole('button', { name: 'Sil' }))
    await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Onayla' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0]).toMatchObject({ method: 'DELETE', body: { expectedVersion: 2 } })
    expect(calls[0].headers['X-CSRF-TOKEN']).toBe('synthetic-only')
    expect(calls[0].headers['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
    expect(screen.getByText('Gelişmiş entegrasyon araçları')).toBeInTheDocument()
  })

  it('creates a draft: name, company and type are required, a non-https address is refused and no secret value is asked', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', '/app/integration-hub/new')
    render(<IntegrationProfileWorkspace/>)
    const name = await screen.findByLabelText('Ad')
    await waitFor(() => expect(screen.getByLabelText('Şirket')).toHaveValue(companyId))
    await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    expect(screen.getAllByText('Zorunlu alan.')).toHaveLength(2)
    expect(calls).toHaveLength(0)
    await user.type(name, 'Kurgusal web kancası')
    await user.selectOptions(screen.getByLabelText('Bağlantı türü'), 'WEBHOOK_OUT')
    expect(screen.getByLabelText('Yön')).toBeDisabled()
    await user.type(screen.getByLabelText('Adres'), 'http://hooks.fictional-partner.invalid')
    await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    expect(screen.getByText('Adres https:// ile başlamalı.')).toBeInTheDocument()
    expect(calls).toHaveLength(0)
    await user.clear(screen.getByLabelText('Adres'))
    await user.type(screen.getByLabelText('Adres'), 'https://hooks.fictional-partner.invalid/poseidon')
    await user.selectOptions(screen.getByLabelText('Kimlik doğrulama'), 'HMAC_SIGNATURE')
    expect(screen.queryByLabelText(/parola|token/i)).toBeNull()
    await user.type(screen.getByLabelText('Gizli anahtar kaydının adı'), 'fictional/webhook')
    await user.type(screen.getByLabelText('Kayıt sürümü'), 'v1')
    expect(screen.getByText('henüz gönderilmiyor', { exact: false })).toBeInTheDocument()
    await user.click(screen.getByRole('checkbox', { name: /Aktarım çalıştırması bitti/ }))
    await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0]).toMatchObject({ method: 'POST', body: { name: 'Kurgusal web kancası', companyId, connectorType: 'WEBHOOK_OUT', direction: 'OUTBOUND',
      endpointUrl: 'https://hooks.fictional-partner.invalid/poseidon', authType: 'HMAC_SIGNATURE', secretId: 'fictional/webhook', secretVersion: 'v1',
      events: ['INTEGRATION_RUN_FINISHED'], schedule: null } })
    await waitFor(() => expect(window.location.pathname).toBe(`/app/integration-hub/${draftId}`))
  }, 15000)

  it('explains a pasted secret refused by the server', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', `/app/integration-hub/${draftId}/edit`)
    render(<IntegrationProfileWorkspace/>)
    await screen.findByLabelText('Ad')
    failure = json({ code: 'secret_material_not_allowed', errors: { notes: ['secret_material_not_allowed'] } }, 422)
    await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0]).toMatchObject({ method: 'PUT', body: { expectedVersion: 2 } })
    expect((await screen.findAllByText(/parola, belirteç veya anahtar yazılamaz/)).length).toBeGreaterThan(0)
  })

  it('tests the connection from the server and shows a failed result with its closed reason', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', `/app/integration-hub/${draftId}`)
    render(<IntegrationProfileWorkspace/>)
    expect(await screen.findByRole('tab', { name: 'Genel' })).toHaveAttribute('aria-selected', 'true')
    testAnswer = profile({ lastTest: { at: '2026-12-21T10:00:00Z', outcome: 'FAILED', statusCode: null, durationMs: 15, errorCode: 'ADDRESS_NOT_RESOLVED', current: true } })
    await user.click(screen.getByRole('button', { name: 'Bağlantıyı test et' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0]).toMatchObject({ method: 'POST', body: null })
    expect(calls[0].url).toMatch(new RegExp(`/integration/profiles/${draftId}/test$`))
    expect(calls[0].headers['X-CSRF-TOKEN']).toBe('synthetic-only')
    expect(await screen.findByRole('tab', { name: 'Bağlantı' })).toHaveAttribute('aria-selected', 'true')
    expect((await screen.findAllByText(/Başarısız: adres çözümlenemedi/)).length).toBeGreaterThan(0)
  })

  it('an enabled profile offers Pasifleştir and keeps Edit closed', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', `/app/integration-hub/${liveId}`)
    render(<IntegrationProfileWorkspace/>)
    expect(await screen.findByRole('button', { name: 'Düzenle' })).toBeDisabled()
    await user.click(screen.getByRole('button', { name: 'Pasifleştir' }))
    await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Onayla' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0].body).toEqual({ status: 'DISABLED', expectedVersion: 5 })
  })

  // QA PR #82 (63.02 §5): a signed-in test or switching on needs an operator allow-list address; the refusal and the list state are in Turkish.
  it('explains an address that is not on the allowed list and shows the list state of the address', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', `/app/integration-hub/${draftId}`)
    render(<IntegrationProfileWorkspace/>)
    await user.click(await screen.findByRole('tab', { name: 'Bağlantı' }))
    expect(await screen.findByText('Listede değil: oturum açan test ve etkinleştirme yapılamaz')).toBeInTheDocument()
    failure = json({ code: 'endpoint_not_allowed', errors: {} }, 422)
    await user.click(screen.getByRole('button', { name: 'Bağlantıyı test et' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect((await screen.findAllByText(/sunucu yöneticisinin izin verdiği adresler listesinde değil/)).length).toBeGreaterThan(0)
  })

  it('names the allowed list in the address hint of the form', async () => {
    history.replaceState(null, '', `/app/integration-hub/${draftId}/edit`)
    render(<IntegrationProfileWorkspace/>)
    expect(await screen.findByText(/Adres, sunucu yöneticisinin izin verdiği adresler listesinde olmalı\./)).toBeInTheDocument()
  })
})

// NP-08: ERP system of an ERP profile and its mapping template, always shown as NOT verified.
const erpId = '66666666-6666-4666-8666-666666666603'
const templates = { schemaVersion: 'erp-templates.v1', templates: [{ code: 'SAP_S4HANA_PO', system: 'SAP_S4HANA', product: 'SAP S/4HANA Cloud', apiFamily: 'OData V2',
  documentation: 'SAP Business Accelerator Hub: API_PURCHASEORDER_PROCESS_SRV', verification: 'NOT_VERIFIED', entities: [
    { entity: 'PURCHASE_ORDER', erpObject: 'A_PurchaseOrder', direction: 'OUTBOUND', fields: [{ poseidonField: 'orderNumber', erpField: 'PurchaseOrder', required: true, note: null }] }] }] }
describe('NP-08 ERP mapping template', () => {
  const erp = (patch: Record<string, unknown> = {}) => profile({ id: erpId, name: 'Kurgusal SAP', connectorType: 'ERP', authType: 'NONE', secretId: null, secretVersion: null, events: [],
    erpSystem: 'SAP_S4HANA', lastTest: { at: '2026-12-21T09:00:00Z', outcome: 'OK', statusCode: 200, durationMs: 80, errorCode: null, current: true }, ...patch })
  const serve = (record: unknown) => {
    const base = fetcher.getMockImplementation()!
    fetcher.mockImplementation(async (url: string, init?: RequestInit) => url.endsWith('/integration/erp-templates') ? json(templates)
      : url.endsWith(`/integration/profiles/${erpId}`) ? json(record) : base(url, init))
  }
  it('decodes the ERP system and sends it only for an ERP profile', () => {
    expect(decodeProfile(erp()).erpSystem).toBe('SAP_S4HANA')
    expect(() => decodeProfile(erp({ erpSystem: 'ORACLE' }))).toThrow()
    const draft = { ...emptyDraft(companyId), name: 'Kurgusal', connectorType: 'ERP', erpSystem: 'LOGO' }
    expect(profileBody(draft, null).erpSystem).toBe('LOGO')
    expect(profileBody({ ...draft, connectorType: 'REST_API' }, null).erpSystem).toBeNull()
  })
  it('shows the template as not verified even after a successful connection test', async () => {
    const user = userEvent.setup()
    serve(erp())
    history.replaceState(null, '', `/app/integration-hub/${erpId}`)
    render(<IntegrationProfileWorkspace/>)
    await user.click(await screen.findByRole('tab', { name: 'Eşleştirme' }))
    const template = await screen.findByTestId('erp-template')
    expect(within(template).getByText('Doğrulanmadı')).toHaveAttribute('data-tone', 'warning')
    expect(template).toHaveTextContent('Gerçek müşteri sistemiyle bağlantı test edilmedi. Alan adları müşterinin sürümünde doğrulanmalı.')
    expect(within(template).getByText('A_PurchaseOrder')).toBeInTheDocument()
    expect(within(template).getByText('PurchaseOrder')).toBeInTheDocument()
    expect(template.querySelector('[data-tone="success"]')).toBeNull()
  })
  it('asks for the ERP system when none is chosen and offers it in the form only for ERP', async () => {
    const user = userEvent.setup()
    serve(erp({ erpSystem: null, missing: ['erpSystem'] }))
    history.replaceState(null, '', `/app/integration-hub/${erpId}`)
    render(<IntegrationProfileWorkspace/>)
    expect(await screen.findByTestId('ip-missing')).toHaveTextContent('ERP sistemi')
    await user.click(screen.getByRole('tab', { name: 'Eşleştirme' }))
    expect(screen.getByTestId('erp-template-choose')).toBeInTheDocument()
    expect(fetcher.mock.calls.some(([url]) => String(url).endsWith('/integration/erp-templates'))).toBe(false)
  })
  it('shows the ERP system choice in the form only for the ERP type', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', '/app/integration-hub/new')
    render(<IntegrationProfileWorkspace/>)
    await screen.findByLabelText('Ad')
    expect(screen.queryByLabelText('ERP sistemi')).toBeNull()
    await user.selectOptions(screen.getByLabelText('Bağlantı türü'), 'ERP')
    await user.selectOptions(screen.getByLabelText('ERP sistemi'), 'D365_BC')
    await user.type(screen.getByLabelText('Ad'), 'Kurgusal BC')
    await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0].body).toMatchObject({ connectorType: 'ERP', erpSystem: 'D365_BC' })
  })
})

// UXF-09: the deliveries of a profile are the standard grid (server pages, page size, CSV); the profile form ends in the shared action bar.
describe('UXF-09 grid and form bar', () => {
  it('shows the deliveries in the grid and asks the server for another page size', async () => {
    const user = userEvent.setup()
    const base = fetcher.getMockImplementation()!
    fetcher.mockImplementation(async (url: string, init?: RequestInit) => url.includes(`/integration/profiles/${draftId}/deliveries`)
      ? json({ items: [{ id: '77777777-7777-4777-8777-777777777701', eventType: 'INTEGRATION_RUN_FINISHED', sourceId: 'run-1', occurredAt: '2026-12-21T09:00:00Z',
        state: 'FAILED', attempts: 3, lastAttemptAt: null, nextAttemptAt: null, statusCode: 500, durationMs: 40, errorCode: null }], offset: 0, limit: 25, total: 1 })
      : base(url, init))
    history.replaceState(null, '', `/app/integration-hub/${draftId}`)
    render(<IntegrationProfileWorkspace/>)
    await user.click(await screen.findByRole('tab', { name: 'Olaylar' }))
    const panel = screen.getByRole('tabpanel')
    const row = await waitFor(() => { const found = panel.querySelector('tr[data-row-key]'); if (!found) throw new Error('no row'); return found as HTMLElement })
    expect(row).toHaveTextContent('HTTP 500')
    expect(within(panel).getByRole('button', { name: /Dışa aktar|Export/ })).toBeEnabled()
    await user.selectOptions(within(panel).getByRole('combobox', { name: /sayfa|page/i }), '50')
    await waitFor(() => expect(fetcher.mock.calls.some(([url]) => String(url).endsWith(`/integration/profiles/${draftId}/deliveries?offset=0&limit=50`))).toBe(true))
  })

  it('puts Cancel first and Save last in the action bar of the profile form', async () => {
    history.replaceState(null, '', `/app/integration-hub/${draftId}/edit`)
    render(<IntegrationProfileWorkspace/>)
    await screen.findByLabelText('Ad')
    const bar = screen.getByRole('group', { name: 'Profili düzenle' })
    expect(within(bar).getAllByRole('button').map(b => b.textContent)).toEqual(['Vazgeç', 'Kaydet'])
    // PO6-D form action standard: the two buttons stand together at the end of a bar fixed to the window, a direct child of the form.
    expect(bar).toHaveClass('record-form-actions--sticky'); expect(bar.parentElement?.tagName).toBe('FORM')
    expect(bar.querySelector('.record-form-actions__spacer')?.nextElementSibling?.textContent).toBe('Vazgeç')
  })
})
