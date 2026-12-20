import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { defaultGridQuery } from '../components/patterns'
import { ClassificationWorkspace } from './ClassificationWorkspace'
import { classificationBody, classificationPath, decodeClassificationPage } from './classification-api'
import { registryPath } from './vessel-registry-api'
import { menuPlace } from './menu-v2'

// MD-02: Tanımlamalar › Filo grupları / Gemi tipleri. Mocked API only; synthetic ids and names, no credential exists.
const groupId = '66666666-6666-4666-8666-666666666666', usedId = '77777777-7777-4777-8777-777777777777'
const typeId = '88888888-8888-4888-8888-888888888888'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const group = (patch: Record<string, unknown> = {}) => ({ id: groupId, code: 'SYN-NORTH', name: 'Sentetik Kuzey', description: 'Kurgusal grup', status: 'Active',
  statusChangedAt: null, statusReason: null, version: 2, vesselCount: 0, canManage: true, canDelete: true, ...patch })
const used = group({ id: usedId, code: 'SYN-SOUTH', name: 'Sentetik Güney', vesselCount: 3, canDelete: false })
const type = (patch: Record<string, unknown> = {}) => ({ id: typeId, code: 'SYN-BULK', name: 'Sentetik dökme', kind: 'Ship', description: null, status: 'Active',
  statusChangedAt: null, statusReason: null, version: 1, vesselCount: 0, canManage: true, canDelete: true, ...patch })
const fetcher = vi.fn()
let calls: { url: string; method: string; body: unknown; headers: Record<string, string> }[] = []
let deleteStatus = 204
beforeEach(async () => {
  await changeAppLanguage('tr', false)
  calls = []; deleteStatus = 204
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, canReadCompanies: true, canCreate: true, canSearch: false,
      actorId: '44444444-4444-4444-8444-444444444444', tenantId: '55555555-5555-4555-8555-555555555555', csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    const method = init?.method ?? 'GET'
    if (method !== 'GET') {
      calls.push({ url, method, body: init?.body ? JSON.parse(String(init.body)) : null, headers: init?.headers as Record<string, string> })
      if (method === 'DELETE') return deleteStatus === 204 ? new Response(null, { status: 204 }) : json({ code: 'resource_in_use' }, deleteStatus)
      return json(url.includes('vessel-types') ? type() : group({ version: 3 }))
    }
    if (url.includes('/fleet-groups?')) return json({ items: [group(), used], offset: 0, limit: 25, total: 2 })
    if (url.includes('/vessel-types?')) return json({ items: [type()], offset: 0, limit: 25, total: 1 })
    if (url.endsWith(`/fleet-groups/${groupId}`)) return json(group())
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })

describe('classification contract', () => {
  it('maps the grid query per resource and decodes strictly', () => {
    const path = classificationPath('vessel-types', { ...defaultGridQuery, q: ' bulk ', sort: 'kind', dir: 'desc', filters: { kind: 'Tug', status: 'Retired' } })
    expect(Object.fromEntries(new URLSearchParams(path.split('?')[1]))).toEqual({ q: 'bulk', status: 'Retired', kind: 'Tug', sort: 'kind', dir: 'desc', offset: '0', limit: '25' })
    // Fleet groups have no kind; an unknown sort is dropped; no status filter asks for every status.
    expect(classificationPath('fleet-groups', { ...defaultGridQuery, sort: 'kind', filters: { kind: 'Tug' } })).toBe('fleet-groups?status=all&offset=0&limit=25')
    expect(decodeClassificationPage('fleet-groups', { items: [group()], offset: 0, limit: 25, total: 1 }).items[0].kind).toBeNull()
    expect(() => decodeClassificationPage('vessel-types', { items: [type({ kind: null })], offset: 0, limit: 25, total: 1 })).toThrow()
    expect(() => decodeClassificationPage('fleet-groups', { items: [group({ vesselCount: -1 })], offset: 0, limit: 25, total: 1 })).toThrow()
  })
  it('sends kind only when creating a vessel type and the version on every update', () => {
    const draft = { code: 'SYN-ASD', name: ' ASD ', description: '', kind: 'Tug' as const }
    expect(classificationBody('vessel-types', draft, null)).toEqual({ code: 'SYN-ASD', name: 'ASD', kind: 'Tug' })
    expect(classificationBody('vessel-types', draft, 4)).toEqual({ code: 'SYN-ASD', name: 'ASD', expectedVersion: 4 })
    expect(classificationBody('fleet-groups', draft, null)).toEqual({ code: 'SYN-ASD', name: 'ASD', description: null })
  })
  it('filters the vessel registry by fleet group and vessel type id or none, nothing else', () => {
    const params = (filters: Record<string, string>) => Object.fromEntries(new URLSearchParams(registryPath({ ...defaultGridQuery, filters }).split('?')[1]))
    expect(params({ fleetGroup: groupId, vesselType: 'none' })).toMatchObject({ fleetGroup: groupId, vesselType: 'none' })
    expect(params({ fleetGroup: 'x; drop' })).not.toHaveProperty('fleetGroup')
  })
  it('has menu places under Tanımlamalar', () => {
    expect(menuPlace('fleet-groups')?.page).toMatchObject({ section: 'settings', group: 'definitions' })
    expect(menuPlace('vessel-types')?.page).toMatchObject({ section: 'settings', group: 'definitions' })
  })
})

describe('fleet groups page', () => {
  it('opens on the grid; Delete is offered only for an unused group and is confirmed before the DELETE', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', '/app/fleet-groups')
    render(<ClassificationWorkspace resource="fleet-groups"/>)
    const grid = await screen.findByRole('table')
    expect(await within(grid).findByText('SYN-SOUTH')).toBeInTheDocument()
    await user.click(within(grid).getByRole('radio', { name: /SYN-SOUTH/ }))
    expect(screen.getByRole('button', { name: 'Sil' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Sil' })).toHaveAttribute('title', 'Bu kayıt kullanılıyor; silinemez. Pasife alabilirsiniz.')
    await user.click(within(grid).getByRole('radio', { name: /SYN-NORTH/ }))
    await user.click(screen.getByRole('button', { name: 'Sil' }))
    await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Onayla' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0]).toMatchObject({ method: 'DELETE', body: { expectedVersion: 2 } })
    expect(calls[0].url).toContain(`/fleet-groups/${groupId}`)
    expect(calls[0].headers['X-CSRF-TOKEN']).toBe('synthetic-only')
    expect(calls[0].headers['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
    expect(await screen.findByText('SYN-NORTH silindi.')).toBeInTheDocument()
  })

  it('shows the server refusal when a group became used meanwhile', async () => {
    const user = userEvent.setup()
    deleteStatus = 409
    history.replaceState(null, '', '/app/fleet-groups')
    render(<ClassificationWorkspace resource="fleet-groups"/>)
    const grid = await screen.findByRole('table')
    await user.click(await within(grid).findByRole('radio', { name: /SYN-NORTH/ }))
    await user.click(screen.getByRole('button', { name: 'Sil' }))
    await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Onayla' }))
    expect(await screen.findByText('Bu kayıt kullanılıyor; silinemez. Pasife alabilirsiniz.', { selector: 'p[role="alert"]' })).toBeInTheDocument()
  })

  it('creates a group: the code is upper-cased and checked before anything is sent', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', '/app/fleet-groups/new')
    render(<ClassificationWorkspace resource="fleet-groups"/>)
    const code = await screen.findByLabelText(/^Kod \(zorunlu\)/)
    await user.type(code, '-bad')
    await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    expect(screen.getByText(/Kod büyük harf veya rakamla başlamalı/)).toBeInTheDocument()
    expect(screen.getByText('Zorunlu alan.')).toBeInTheDocument()
    expect(calls).toHaveLength(0)
    await user.clear(code); await user.type(code, 'syn-west')
    await user.type(screen.getByLabelText(/^Ad \(zorunlu\)/), 'Sentetik Batı')
    await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0]).toMatchObject({ method: 'POST', body: { code: 'SYN-WEST', name: 'Sentetik Batı', description: null } })
    await waitFor(() => expect(window.location.pathname).toBe(`/app/fleet-groups/${groupId}`))
  })
})

describe('vessel types page', () => {
  it('asks for the kind when creating and lists types with their kind', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', '/app/vessel-types')
    render(<ClassificationWorkspace resource="vessel-types"/>)
    const grid = await screen.findByRole('table')
    expect(await within(grid).findByText('SYN-BULK')).toBeInTheDocument()
    expect(within(grid).getAllByText('Gemi').length).toBeGreaterThan(0)
    await user.click(screen.getByRole('button', { name: 'Yeni' }))
    await user.type(await screen.findByLabelText(/^Kod \(zorunlu\)/), 'SYN-ASD')
    await user.type(screen.getByLabelText(/^Ad \(zorunlu\)/), 'Sentetik ASD')
    await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    expect(screen.getByText('Zorunlu alan.')).toBeInTheDocument()
    await user.selectOptions(screen.getByLabelText(/^Tür \(zorunlu\)/), 'Tug')
    await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0].body).toEqual({ code: 'SYN-ASD', name: 'Sentetik ASD', kind: 'Tug' })
  })
})
