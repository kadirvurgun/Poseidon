import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { defaultGridQuery } from '../components/patterns'
import { PartCatalogWorkspace } from './PartCatalogWorkspace'
import { decodePartPage, partBody, partCatalogPath } from './part-catalog-api'
import { menuPlace } from './menu-v2'

// MD-04: Tanımlamalar › Parça kataloğu. Mocked API only; synthetic ids and FICTIONAL names, no credential exists.
const partId = '66666666-6666-4666-8666-666666666666', usedId = '77777777-7777-4777-8777-777777777777'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const part = (patch: Record<string, unknown> = {}) => ({ id: partId, code: 'SYN-FLT', name: 'Kurgusal filtre', maker: 'Kurgusal Ltd', makerPartNumber: 'FICT-1',
  unit: 'adet', equipmentType: null, notes: null, status: 'Active', statusChangedAt: null, statusReason: null, revision: 1, version: 2,
  canManage: true, canDelete: true, equipmentTypeId: null, equipmentTypeLinkState: 'None', ...patch })
const used = part({ id: usedId, code: 'SYN-GSK', name: 'Kurgusal conta', canDelete: false, equipmentType: 'Eski pompa metni', equipmentTypeLinkState: 'ReviewRequired' })
const pumpId = '88888888-8888-4888-8888-888888888888', winchId = '99999999-9999-4999-8999-999999999999'
const equipmentType = (id: string, code: string, name: string, status = 'Active') => ({ id, code, name, category: null, description: null, status,
  statusChangedAt: status === 'Inactive' ? '2026-12-01T00:00:00Z' : null, statusReason: status === 'Inactive' ? 'KURGUSAL' : null, revision: 1, version: 1, canManage: true, canDelete: false })
let mutate: ((url: string) => Response | null) | null = null
const fetcher = vi.fn()
let calls: { url: string; method: string; body: unknown; headers: Record<string, string> }[] = []
beforeEach(async () => {
  await changeAppLanguage('tr', false)
  calls = []
  mutate = null
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, canReadCompanies: true, canCreate: true, canSearch: false,
      actorId: '44444444-4444-4444-8444-444444444444', tenantId: '55555555-5555-4555-8555-555555555555', csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    const method = init?.method ?? 'GET'
    if (method !== 'GET') {
      calls.push({ url, method, body: init?.body ? JSON.parse(String(init.body)) : null, headers: init?.headers as Record<string, string> })
      const refused = mutate?.(url); if (refused) return refused
      if (method === 'DELETE') return new Response(null, { status: 204 })
      return json(url.endsWith('/status') ? part({ status: 'Inactive', statusReason: 'Kurgusal gerekçe', statusChangedAt: '2026-12-12T10:00:00Z', version: 4 }) : part({ version: 3 }))
    }
    if (url.includes('/equipment-types?')) return json({ items: [equipmentType(pumpId, 'KRG-PUMP', 'Kurgusal pompa'),
      equipmentType(winchId, 'KRG-WINCH', 'Kurgusal vinç', 'Inactive')], offset: 0, limit: 100, total: 2 })
    if (url.includes('/part-catalog?')) return json({ items: [part(), used], offset: 0, limit: 25, total: 2 })
    if (url.endsWith(`/part-catalog/${usedId}`)) return json(used)
    if (url.endsWith(`/part-catalog/${partId}`)) return json(part())
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })

describe('part catalog contract', () => {
  it('maps the grid query, decodes strictly and sends optional texts as null', () => {
    const path = partCatalogPath({ ...defaultGridQuery, q: ' flt ', sort: 'makerPartNumber', dir: 'desc', filters: { status: 'Inactive' } })
    expect(Object.fromEntries(new URLSearchParams(path.split('?')[1]))).toEqual({ q: 'flt', status: 'Inactive', sort: 'makerPartNumber', dir: 'desc', offset: '0', limit: '25' })
    expect(partCatalogPath({ ...defaultGridQuery, sort: 'tenantId' })).toBe('part-catalog?status=all&offset=0&limit=25')
    expect(decodePartPage({ items: [part()], offset: 0, limit: 25, total: 1 }).items[0].code).toBe('SYN-FLT')
    expect(() => decodePartPage({ items: [part({ status: 'Retired' })], offset: 0, limit: 25, total: 1 })).toThrow()
    expect(() => decodePartPage({ items: [part({ unit: null })], offset: 0, limit: 25, total: 1 })).toThrow()
    const draft = { code: 'SYN-X', name: ' X ', maker: ' ', makerPartNumber: '', unit: ' adet ', equipmentType: '', equipmentTypeId: null, notes: '' }
    expect(partBody(draft, null)).toEqual({ code: 'SYN-X', name: 'X', maker: null, makerPartNumber: null, unit: 'adet', equipmentType: null, equipmentTypeId: null, notes: null })
    expect(partBody(draft, 7)).toMatchObject({ expectedVersion: 7 })
  })
  it('decodes the equipment type link strictly: a closed link state that agrees with the type id', () => {
    const page = (patch: Record<string, unknown>) => ({ items: [part(patch)], offset: 0, limit: 25, total: 1 })
    expect(decodePartPage(page({ equipmentTypeId: pumpId, equipmentType: 'Kurgusal pompa', equipmentTypeLinkState: 'Linked' })).items[0].equipmentTypeId).toBe(pumpId)
    expect(() => decodePartPage(page({ equipmentTypeLinkState: 'Linked' }))).toThrow()
    expect(() => decodePartPage(page({ equipmentTypeId: pumpId, equipmentTypeLinkState: 'ReviewRequired' }))).toThrow()
    expect(() => decodePartPage(page({ equipmentTypeLinkState: 'NotApplicable' }))).toThrow()
    expect(() => decodePartPage(page({ equipmentTypeLinkState: undefined }))).toThrow()
  })
  it('has a menu place under Tanımlamalar', () => {
    expect(menuPlace('part-catalog')?.page).toMatchObject({ section: 'settings', group: 'definitions' })
  })
})

describe('part catalog page', () => {
  it('opens on the grid; Delete is offered only for an unused part and is confirmed before the DELETE', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', '/app/part-catalog')
    render(<PartCatalogWorkspace/>)
    const grid = await screen.findByRole('table')
    expect(await within(grid).findByText('SYN-GSK')).toBeInTheDocument()
    await user.click(within(grid).getByRole('radio', { name: /SYN-GSK/ }))
    expect(screen.getByRole('button', { name: 'Sil' })).toBeDisabled()
    await user.click(within(grid).getByRole('radio', { name: /SYN-FLT/ }))
    await user.click(screen.getByRole('button', { name: 'Sil' }))
    await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Onayla' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0]).toMatchObject({ method: 'DELETE', body: { expectedVersion: 2 } })
    expect(calls[0].headers['X-CSRF-TOKEN']).toBe('synthetic-only')
    expect(calls[0].headers['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
  })

  it('creates a part: code, name and unit are checked before anything is sent', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', '/app/part-catalog/new')
    render(<PartCatalogWorkspace/>)
    const code = await screen.findByLabelText(/^Kod \(/)
    // PO6-D form action standard: Vazgeç · Kaydet side by side in a bar fixed to the window, a direct child of the form.
    const bar = screen.getByRole('button', { name: 'Kaydet' }).closest('[role="group"]') as HTMLElement
    expect(bar).toHaveClass('record-form-actions--sticky'); expect(bar.parentElement?.tagName).toBe('FORM')
    expect(within(bar).getAllByRole('button').map(b => b.textContent)).toEqual(['Vazgeç', 'Kaydet'])
    await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    expect(screen.getAllByText('! Zorunlu alan.')).toHaveLength(3)
    expect(calls).toHaveLength(0)
    await user.type(code, 'syn-imp')
    await user.type(screen.getByLabelText(/^Ad \(/), 'Kurgusal çark')
    await user.type(screen.getByLabelText(/^Birim \(/), 'adet')
    await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0]).toMatchObject({ method: 'POST', body: { code: 'SYN-IMP', name: 'Kurgusal çark', unit: 'adet', maker: null } })
    await waitFor(() => expect(window.location.pathname).toBe(`/app/part-catalog/${partId}`))
  })

  it('deactivates only with a reason of at least three characters', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', `/app/part-catalog/${partId}?action=retire`)
    render(<PartCatalogWorkspace/>)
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

  it('shows unlinked free text as review required in the grid, never as a type', async () => {
    history.replaceState(null, '', '/app/part-catalog')
    render(<PartCatalogWorkspace/>)
    const grid = await screen.findByRole('table')
    const row = (await within(grid).findByText('SYN-GSK')).closest('tr')!
    expect(within(row).getByText('Eski pompa metni')).toBeInTheDocument()
    expect(within(row).getByText('İnceleme gerekli')).toHaveAttribute('data-equipment-type', 'review')
    const plain = within(grid).getByText('SYN-FLT').closest('tr')!
    expect(within(plain).queryByText('İnceleme gerekli')).toBeNull()
  })

  it('chooses an active catalog type (never an inactive one) and clearing it restores the recorded free text', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', `/app/part-catalog/${usedId}/edit`)
    render(<PartCatalogWorkspace/>)
    const select = await screen.findByLabelText('Ekipman tipi')
    await waitFor(() => expect(select).toBeEnabled())
    expect(screen.getByText('Eski pompa metni')).toBeInTheDocument()
    expect(within(select).getAllByRole('option').map(o => o.getAttribute('value'))).toEqual(['', pumpId])
    await user.selectOptions(select, pumpId)
    expect(screen.queryByText('Eski pompa metni')).toBeNull()
    await user.selectOptions(select, '')
    expect(screen.getByText('Eski pompa metni')).toBeInTheDocument()
    await user.selectOptions(select, pumpId)
    await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0]).toMatchObject({ method: 'PUT', body: { equipmentTypeId: pumpId, equipmentType: 'Kurgusal pompa', expectedVersion: 2 } })
  })

  it('reports a type that was deactivated meanwhile (409 equipment_type_inactive) and stays on the form', async () => {
    const user = userEvent.setup()
    mutate = () => json({ code: 'equipment_type_inactive', errors: { equipmentTypeId: ['equipment_type_inactive'] } }, 409)
    history.replaceState(null, '', `/app/part-catalog/${partId}/edit`)
    render(<PartCatalogWorkspace/>)
    const select = await screen.findByLabelText('Ekipman tipi')
    await waitFor(() => expect(select).toBeEnabled())
    await user.selectOptions(select, pumpId)
    await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    expect((await screen.findAllByText('Bu ekipman tipi pasif; yeniden seçilemez. Aktif bir tip seçin.')).length).toBeGreaterThan(0)
    expect(window.location.pathname).toBe(`/app/part-catalog/${partId}/edit`)
  })
})
