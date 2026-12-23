import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { defaultGridQuery } from '../components/patterns'
import { EquipmentTypeWorkspace } from './EquipmentTypeWorkspace'
import { decodeEquipmentTypePage, equipmentTypeBody, equipmentTypeLinkState, equipmentTypesPath } from './equipment-types-api'
import { menuPlace } from './menu-v2'

// MD-03: Tanımlamalar › Ekipman tipleri. Mocked API only; synthetic ids and FICTIONAL names, no credential exists.
const typeId = '66666666-6666-4666-8666-666666666671', usedId = '77777777-7777-4777-8777-777777777781'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const type = (patch: Record<string, unknown> = {}) => ({ id: typeId, code: 'SYN-PUMP', name: 'Kurgusal pompa', category: null, description: null,
  status: 'Active', statusChangedAt: null, statusReason: null, revision: 1, version: 2, canManage: true, canDelete: true, ...patch })
const used = type({ id: usedId, code: 'SYN-WINCH', name: 'Kurgusal çekme vinci', category: 'Çekme', canDelete: false })
const fetcher = vi.fn()
let calls: { url: string; method: string; body: unknown; headers: Record<string, string> }[] = []
let saveFailure: Response | null = null
beforeEach(async () => {
  await changeAppLanguage('tr', false)
  calls = []; saveFailure = null
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, canReadCompanies: true, canCreate: true, canSearch: false,
      actorId: '44444444-4444-4444-8444-444444444444', tenantId: '55555555-5555-4555-8555-555555555555', csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    const method = init?.method ?? 'GET'
    if (method !== 'GET') {
      calls.push({ url, method, body: init?.body ? JSON.parse(String(init.body)) : null, headers: init?.headers as Record<string, string> })
      if (saveFailure) return saveFailure
      if (method === 'DELETE') return new Response(null, { status: 204 })
      return json(url.endsWith('/status') ? type({ status: 'Inactive', statusReason: 'Kurgusal gerekçe', statusChangedAt: '2026-12-12T10:00:00Z', version: 4 }) : type({ version: 3 }))
    }
    if (url.includes('/equipment-types?')) return json({ items: [type(), used], offset: 0, limit: 25, total: 2 })
    if (url.endsWith(`/equipment-types/${typeId}`)) return json(type())
    if (url.endsWith(`/equipment-types/${usedId}`)) return json(used)
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })

describe('equipment type contract', () => {
  it('maps the grid query to the closed key set, decodes strictly and never sends a code on update', () => {
    const path = equipmentTypesPath({ ...defaultGridQuery, q: ' pump ', sort: 'category', dir: 'desc', filters: { status: 'Inactive', category: 'Deck' } })
    expect(Object.fromEntries(new URLSearchParams(path.split('?')[1]))).toEqual({ q: 'pump', status: 'Inactive', sort: 'category', dir: 'desc', offset: '0', limit: '25' })
    expect(equipmentTypesPath({ ...defaultGridQuery, sort: 'tenantId' })).toBe('equipment-types?status=all&offset=0&limit=25')
    expect(decodeEquipmentTypePage({ items: [type()], offset: 0, limit: 25, total: 1 }).items[0].category).toBeNull()
    expect(() => decodeEquipmentTypePage({ items: [type({ status: 'Passive' })], offset: 0, limit: 25, total: 1 })).toThrow()
    expect(() => decodeEquipmentTypePage({ items: [type({ category: 7 })], offset: 0, limit: 25, total: 1 })).toThrow()
    const draft = { code: 'SYN-X', name: ' X ', category: ' ', description: '' }
    expect(equipmentTypeBody(draft, null)).toEqual({ code: 'SYN-X', name: 'X', category: null, description: null })
    expect(equipmentTypeBody({ ...draft, category: 'Deck' }, 7)).toEqual({ name: 'X', category: 'Deck', description: null, expectedVersion: 7 })
  })
  it('keeps free text without a link as review required and nothing as not recorded', () => {
    expect(equipmentTypeLinkState(typeId, 'Pump')).toBe('Linked')
    expect(equipmentTypeLinkState(null, 'Pump')).toBe('ReviewRequired')
    expect(equipmentTypeLinkState(undefined, ' ')).toBe('None')
  })
  it('has a menu place under Tanımlamalar', () => {
    expect(menuPlace('equipment-types')?.page).toMatchObject({ section: 'settings', group: 'definitions' })
  })
})

describe('equipment type page', () => {
  it('opens on the grid, shows an empty category as not recorded, and offers Delete only for an unused type', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', '/app/equipment-types')
    render(<EquipmentTypeWorkspace/>)
    const grid = await screen.findByRole('table')
    expect(await within(grid).findByText('SYN-WINCH')).toBeInTheDocument()
    expect(within(grid).getByText('Kayıtlı değil')).toBeInTheDocument()
    await user.click(within(grid).getByRole('radio', { name: /SYN-WINCH/ }))
    expect(screen.getByRole('button', { name: 'Sil' })).toBeDisabled()
    await user.click(within(grid).getByRole('radio', { name: /SYN-PUMP/ }))
    await user.click(screen.getByRole('button', { name: 'Sil' }))
    await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Onayla' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0]).toMatchObject({ method: 'DELETE', body: { expectedVersion: 2 } })
    expect(calls[0].url).toContain(`/api/v1/equipment-types/${typeId}`)
    expect(calls[0].headers['X-CSRF-TOKEN']).toBe('synthetic-only')
    expect(calls[0].headers['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
  })

  it('explains a 409 in-use refusal of a delete and refreshes the grid', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', '/app/equipment-types')
    render(<EquipmentTypeWorkspace/>)
    const grid = await screen.findByRole('table')
    await user.click(await within(grid).findByRole('radio', { name: /SYN-PUMP/ }))
    saveFailure = json({ code: 'resource_in_use', errors: {} }, 409)
    const listReads = () => fetcher.mock.calls.filter(([url]) => String(url).includes('/equipment-types?')).length
    const before = listReads()
    await user.click(screen.getByRole('button', { name: 'Sil' }))
    await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Onayla' }))
    expect(await screen.findByText('Bu ekipman tipi kullanımda olduğu için silinemez. Pasife alabilirsiniz.')).toBeInTheDocument()
    await waitFor(() => expect(listReads()).toBeGreaterThan(before))
  })

  it('creates a type: code and name are required, category is optional and a blank one is sent as null', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', '/app/equipment-types/new')
    render(<EquipmentTypeWorkspace/>)
    const code = await screen.findByLabelText(/^Kod \(/)
    await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    expect(screen.getAllByText('! Zorunlu alan.')).toHaveLength(2)
    expect(calls).toHaveLength(0)
    await user.type(code, 'has space')
    await user.type(screen.getByLabelText(/^Ad \(/), 'Kurgusal pompa')
    await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    expect(calls).toHaveLength(0)
    await user.clear(code); await user.type(code, 'syn-pump')
    await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0]).toMatchObject({ method: 'POST', body: { code: 'SYN-PUMP', name: 'Kurgusal pompa', category: null, description: null } })
    await waitFor(() => expect(window.location.pathname).toBe(`/app/equipment-types/${typeId}`))
  })

  it('edits without the code: the code is read-only and the update body has no code member', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', `/app/equipment-types/${usedId}/edit`)
    render(<EquipmentTypeWorkspace/>)
    const code = await screen.findByLabelText('Kod')
    expect(code).toHaveAttribute('readonly')
    expect(screen.getByText('Kod, ekipman tipi oluşturulduktan sonra değiştirilemez.')).toBeInTheDocument()
    await user.clear(screen.getByLabelText('Kategori'))
    await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0]).toMatchObject({ method: 'PUT', body: { name: 'Kurgusal çekme vinci', category: null, expectedVersion: 2 } })
    expect(calls[0].body).not.toHaveProperty('code')
  })

  it('deactivates only with a reason of at least three characters', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', `/app/equipment-types/${typeId}?action=retire`)
    render(<EquipmentTypeWorkspace/>)
    const reason = await screen.findByLabelText(/^Gerekçe \(/)
    await user.type(reason, 'ab')
    const section = reason.closest('section')!
    await user.click(within(section).getByRole('button', { name: 'Pasife al' }))
    expect(within(section).getByRole('alert')).toHaveTextContent('3 ile 500 karakter')
    expect(calls).toHaveLength(0)
    await user.type(reason, 'c')
    await user.click(within(section).getByRole('button', { name: 'Pasife al' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0].body).toEqual({ status: 'Inactive', reason: 'abc', expectedVersion: 2 })
  })
})
