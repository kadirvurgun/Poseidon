import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { defaultGridQuery } from '../components/patterns'
import { TrainingTypeWorkspace } from './TrainingTypeWorkspace'
import { decodeTrainingTypePage, trainingTypeBody, trainingTypesPath } from './training-types-api'
import { menuPlace } from './menu-v2'

// MD-03: Tanımlamalar › Eğitim tipleri. Mocked API only; synthetic ids and FICTIONAL names, no credential exists.
const typeId = '66666666-6666-4666-8666-666666666661', usedId = '77777777-7777-4777-8777-777777777771'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const type = (patch: Record<string, unknown> = {}) => ({ id: typeId, code: 'SYN-TRN', name: 'Kurgusal eğitim', category: 'Company', validityMonths: null, notes: null,
  status: 'Active', statusChangedAt: null, statusReason: null, revision: 1, version: 2, canManage: true, canDelete: true, ...patch })
const used = type({ id: usedId, code: 'SYN-FAM', name: 'Kurgusal tanıtım', category: 'Familiarization', validityMonths: 60, canDelete: false })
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
    if (url.includes('/training-types?')) return json({ items: [type(), used], offset: 0, limit: 25, total: 2 })
    if (url.endsWith(`/training-types/${typeId}`)) return json(type())
    if (url.endsWith(`/training-types/${usedId}`)) return json(used)
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })

describe('training type contract', () => {
  it('maps the grid query, decodes strictly and sends an unknown validity as null', () => {
    const path = trainingTypesPath({ ...defaultGridQuery, q: ' trn ', sort: 'validityMonths', dir: 'desc', filters: { status: 'Inactive', category: 'Stcw' } })
    expect(Object.fromEntries(new URLSearchParams(path.split('?')[1]))).toEqual({ q: 'trn', category: 'Stcw', status: 'Inactive', sort: 'validityMonths', dir: 'desc', offset: '0', limit: '25' })
    expect(trainingTypesPath({ ...defaultGridQuery, sort: 'tenantId', filters: { category: 'STCW' } })).toBe('training-types?status=all&offset=0&limit=25')
    expect(decodeTrainingTypePage({ items: [type()], offset: 0, limit: 25, total: 1 }).items[0].validityMonths).toBeNull()
    expect(() => decodeTrainingTypePage({ items: [type({ status: 'Retired' })], offset: 0, limit: 25, total: 1 })).toThrow()
    expect(() => decodeTrainingTypePage({ items: [type({ category: 'STCW' })], offset: 0, limit: 25, total: 1 })).toThrow()
    expect(() => decodeTrainingTypePage({ items: [type({ validityMonths: 0 })], offset: 0, limit: 25, total: 1 })).toThrow()
    const draft = { code: 'SYN-X', name: ' X ', category: 'Other', validityMonths: ' ', notes: '' }
    expect(trainingTypeBody(draft, null)).toEqual({ code: 'SYN-X', name: 'X', category: 'Other', validityMonths: null, notes: null })
    expect(trainingTypeBody({ ...draft, validityMonths: '36' }, 7)).toMatchObject({ validityMonths: 36, expectedVersion: 7 })
  })
  it('has a menu place under Tanımlamalar', () => {
    expect(menuPlace('training-types')?.page).toMatchObject({ section: 'settings', group: 'definitions' })
  })
})

describe('training type page', () => {
  it('opens on the grid, shows an unknown validity as not recorded, and offers Delete only for an unused type', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', '/app/training-types')
    render(<TrainingTypeWorkspace/>)
    const grid = await screen.findByRole('table')
    expect(await within(grid).findByText('SYN-FAM')).toBeInTheDocument()
    expect(within(grid).getByText('Kayıtlı değil')).toBeInTheDocument()
    expect(within(grid).getByText('60 ay')).toBeInTheDocument()
    await user.click(within(grid).getByRole('radio', { name: /SYN-FAM/ }))
    expect(screen.getByRole('button', { name: 'Sil' })).toBeDisabled()
    await user.click(within(grid).getByRole('radio', { name: /SYN-TRN/ }))
    await user.click(screen.getByRole('button', { name: 'Sil' }))
    await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Onayla' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0]).toMatchObject({ method: 'DELETE', body: { expectedVersion: 2 } })
    expect(calls[0].headers['X-CSRF-TOKEN']).toBe('synthetic-only')
    expect(calls[0].headers['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
  })

  it('creates a type: code, name and category are required, validity is checked and an empty one is sent as null', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', '/app/training-types/new')
    render(<TrainingTypeWorkspace/>)
    const code = await screen.findByLabelText('Kod')
    // UXF-09: the shared RecordFormActions row, Vazgeç first and Kaydet last.
    const bar = screen.getByRole('button', { name: 'Kaydet' }).closest('[role="group"]') as HTMLElement
    expect(bar).toHaveClass('record-form-actions')
    expect(within(bar).getAllByRole('button').map(b => b.textContent)).toEqual(['Vazgeç', 'Kaydet'])
    await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    expect(screen.getAllByText('Zorunlu alan.')).toHaveLength(3)
    expect(calls).toHaveLength(0)
    await user.type(code, 'syn-bst')
    await user.type(screen.getByLabelText('Ad'), 'Kurgusal eğitim')
    await user.selectOptions(screen.getByLabelText('Kategori'), 'Stcw')
    await user.type(screen.getByLabelText('Geçerlilik'), '0')
    await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    expect(screen.getByText('1 ile 240 arasında tam ay girin veya boş bırakın.')).toBeInTheDocument()
    expect(calls).toHaveLength(0)
    await user.clear(screen.getByLabelText('Geçerlilik'))
    await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0]).toMatchObject({ method: 'POST', body: { code: 'SYN-BST', name: 'Kurgusal eğitim', category: 'Stcw', validityMonths: null, notes: null } })
    await waitFor(() => expect(window.location.pathname).toBe(`/app/training-types/${typeId}`))
  })

  it('tells that a used type keeps its code when the server refuses the change', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', `/app/training-types/${usedId}/edit`)
    render(<TrainingTypeWorkspace/>)
    const code = await screen.findByLabelText('Kod')
    saveFailure = json({ code: 'code_in_use', errors: { code: ['code_in_use'] } }, 409)
    // QA 13.12.2026: a referenced type (canDelete false) shows its code read-only with the reason before any request.
    expect(code).toHaveAttribute('readonly')
    expect(screen.getAllByText('Bu eğitim tipi kullanımda; kodu değiştirilemez.')).not.toHaveLength(0)
    // The server stays authoritative (a reference saved meanwhile): its 409 is still explained.
    await user.click(screen.getByRole('button', { name: 'Kaydet' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0]).toMatchObject({ method: 'PUT', body: { validityMonths: 60, expectedVersion: 2 } })
    expect(await screen.findAllByText('Bu eğitim tipi kullanımda; kodu değiştirilemez.')).not.toHaveLength(0)
  })

  it('deactivates only with a reason of at least three characters', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', `/app/training-types/${typeId}?action=retire`)
    render(<TrainingTypeWorkspace/>)
    const reason = await screen.findByLabelText('Gerekçe')
    await user.type(reason, 'ab')
    const section = reason.closest('section')!
    expect(within(within(section).getByRole('group', { name: 'Pasife al' })).getAllByRole('button').map(b => b.textContent)).toEqual(['Vazgeç', 'Pasife al'])
    await user.click(within(section).getByRole('button', { name: 'Pasife al' }))
    expect(within(section).getByRole('alert')).toHaveTextContent('3 ile 500 karakter')
    expect(calls).toHaveLength(0)
    await user.type(reason, 'c')
    await user.click(within(section).getByRole('button', { name: 'Pasife al' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0].body).toEqual({ status: 'Inactive', reason: 'abc', expectedVersion: 2 })
  })
})
