import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { EquipmentLifecyclePanel, EquipmentStateBadge } from './EquipmentLifecyclePanel'
import type { Asset } from './technical-api'

// MD-04 equipment lifecycle panel. Mocked API only; synthetic ids and FICTIONAL names, no credential exists.
const vessel = '11111111-1111-4111-8111-111111111111', id = '22222222-2222-4222-8222-222222222222'
const asset = (patch: Partial<Asset> = {}): Asset => ({ id, vesselId: vessel, parentId: null, code: 'SYN-ME-01', name: 'Kurgusal ana makine', level: 'Equipment',
  systemFamily: null, equipmentType: null, criticality: null, maker: null, model: null, serialNumber: null, location: null, commissionDate: null,
  responsibleRoleId: null, notes: null, status: 'Draft', provenance: 'UserDeclaredUnverified', revision: 1, version: 5, statusChangedAt: null, statusReason: null, ...patch })
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const fetcher = vi.fn()
let calls: { url: string; body: unknown; headers: Record<string, string> }[] = []
let reply: () => Response = () => json(asset({ status: 'Active', version: 6, revision: 2, statusChangedAt: '2026-12-12T10:00:00Z' }))
beforeEach(async () => {
  await changeAppLanguage('tr', false)
  calls = []; fetcher.mockReset()
  reply = () => json(asset({ status: 'Active', version: 6, revision: 2, statusChangedAt: '2026-12-12T10:00:00Z' }))
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, actorId: '44444444-4444-4444-8444-444444444444', tenantId: '55555555-5555-4555-8555-555555555555', csrfToken: 'synthetic-only' })
    calls.push({ url, body: init?.body ? JSON.parse(String(init.body)) : null, headers: (init?.headers ?? {}) as Record<string, string> })
    return reply()
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => vi.unstubAllGlobals())

describe('EquipmentLifecyclePanel (MD-04)', () => {
  it('never shows a draft or an unknown state as active', () => {
    const { container } = render(<><EquipmentStateBadge status="Draft" language="tr"/><EquipmentStateBadge status="Retired" language="tr"/><EquipmentStateBadge status="Active" language="tr"/></>)
    const tones = [...container.querySelectorAll('[data-slot="badge"]')].map(b => [b.textContent, b.getAttribute('data-tone')])
    expect(tones).toEqual([['Taslak', 'warning'], ['Bilinmiyor', 'unknown'], ['Aktif', 'success']])
  })

  it('activates a draft with CSRF, an idempotency key and the record version', async () => {
    const changed = vi.fn()
    render(<EquipmentLifecyclePanel vessel={vessel} asset={asset()} canWrite disabled={false} language="tr" onChanged={changed}/>)
    await userEvent.click(screen.getByRole('button', { name: 'Aktif et' }))
    await waitFor(() => expect(changed).toHaveBeenCalled())
    expect(calls[0].url).toBe(`/api/v1/equipment-hierarchy/${vessel}/${id}/status`)
    expect(calls[0].body).toEqual({ targetStatus: 'Active', reason: null, expectedVersion: 5 })
    expect(calls[0].headers['X-CSRF-TOKEN']).toBe('synthetic-only')
    expect(calls[0].headers['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
  })

  it('waits for the unsaved entries of the page and says so', async () => {
    render(<EquipmentLifecyclePanel vessel={vessel} asset={asset()} canWrite disabled={false} unsaved language="tr" onChanged={vi.fn()}/>)
    const step = screen.getByRole('button', { name: 'Aktif et' }); expect(step).toHaveAttribute('aria-disabled', 'true'); expect(step).toHaveAccessibleDescription('Önce taslağı kaydedin')
    await userEvent.click(step); expect(calls).toHaveLength(0)
  })

  it('names the missing identity fields when the server refuses activation', async () => {
    reply = () => json({ code: 'required_fields_missing', errors: { code: ['required'] } }, 422)
    render(<EquipmentLifecyclePanel vessel={vessel} asset={asset({ code: null })} canWrite disabled={false} language="tr" onChanged={vi.fn()}/>)
    await userEvent.click(screen.getByRole('button', { name: 'Aktif et' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('Aktif etmeden önce şu alanları girin: Kod.')
  })

  it('deactivates only with a reason of at least three characters', async () => {
    reply = () => json(asset({ status: 'Inactive', version: 7, statusReason: 'Kurgusal sökme' }))
    const changed = vi.fn()
    render(<EquipmentLifecyclePanel vessel={vessel} asset={asset({ status: 'Active', version: 6, statusChangedAt: '2026-12-12T10:00:00Z' })} canWrite disabled={false} language="tr" onChanged={changed}/>)
    await userEvent.click(screen.getByRole('button', { name: 'Pasife al' }))
    await userEvent.type(screen.getByLabelText('Gerekçe'), 'ab')
    await userEvent.click(screen.getByRole('button', { name: 'Pasife al' }))
    expect(screen.getByRole('alert')).toHaveTextContent('3 ile 500 karakter')
    expect(calls).toHaveLength(0)
    await userEvent.type(screen.getByLabelText('Gerekçe'), 'c sökme')
    await userEvent.click(screen.getByRole('button', { name: 'Pasife al' }))
    await waitFor(() => expect(changed).toHaveBeenCalled())
    expect(calls[0].body).toEqual({ targetStatus: 'Inactive', reason: 'abc sökme', expectedVersion: 6 })
  })

  it('offers no command without the write right or for an unknown state', () => {
    const { unmount } = render(<EquipmentLifecyclePanel vessel={vessel} asset={asset()} canWrite={false} disabled={false} language="tr" onChanged={vi.fn()}/>)
    expect(screen.queryByRole('button')).toBeNull(); unmount()
    render(<EquipmentLifecyclePanel vessel={vessel} asset={asset({ status: 'Retired' })} canWrite disabled={false} language="tr" onChanged={vi.fn()}/>)
    expect(screen.queryByRole('button')).toBeNull()
  })
})
