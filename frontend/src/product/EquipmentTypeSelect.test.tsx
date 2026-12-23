import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { EquipmentTypeSelect, useEquipmentTypeOptions } from './EquipmentTypeSelect'
import { loadAllEquipmentTypes, type EquipmentTypeRow } from './equipment-types-api'

// MD-03: the catalog select of the equipment form. Synthetic FICTIONAL data only.
const id = (n: number) => `99999999-9999-4999-8999-${String(n).padStart(12, '0')}`
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const type = (n: number, status = 'Active') => ({ id: id(n), code: `FIC-EQ-${n}`, name: `FICTIONAL type ${n}`, category: null, description: null, status,
  statusChangedAt: status === 'Inactive' ? '2026-12-01T00:00:00Z' : null, statusReason: status === 'Inactive' ? 'FICTIONAL' : null, revision: 1, version: 1, canManage: false, canDelete: false })
function Harness({ value = null, currentId = null, recordedText = null, onChange = () => {} }: {
  value?: string | null; currentId?: string | null; recordedText?: string | null; onChange?: (type: EquipmentTypeRow | null) => void
}) {
  const options = useEquipmentTypeOptions()
  return <EquipmentTypeSelect id="eq" value={value} currentId={currentId} recordedText={recordedText} options={options} onChange={onChange}/>
}
beforeEach(async () => { await changeAppLanguage('en', false) })
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })

describe('equipment type select', () => {
  it('reads every page of the catalog in code order, all statuses, and refuses a silent cut', async () => {
    const seen: string[] = []
    vi.stubGlobal('fetch', vi.fn(async (url: string) => {
      seen.push(url); const page = Number(new URL(url, 'https://synthetic.invalid').searchParams.get('offset')) / 100
      return json({ items: page === 0 ? Array.from({ length: 100 }, (_, i) => type(i + 1)) : [type(101)], offset: page * 100, limit: 100, total: 101 })
    }))
    expect(await loadAllEquipmentTypes(new AbortController().signal)).toHaveLength(101)
    expect(seen).toHaveLength(2)
    expect(seen[0]).toContain('/equipment-types?'); expect(seen[0]).toContain('status=all'); expect(seen[0]).toContain('sort=code')
    vi.stubGlobal('fetch', vi.fn(async () => json({ items: [type(1)], offset: 0, limit: 100, total: 5000 })))
    await expect(loadAllEquipmentTypes(new AbortController().signal)).rejects.toMatchObject({ code: 'option_limit_exceeded' })
  })

  it('offers only active types for a new choice and keeps the record\'s deactivated type, marked inactive', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => json({ items: [type(1), type(2, 'Inactive'), type(3, 'Inactive')], offset: 0, limit: 100, total: 3 })))
    const chosen = vi.fn()
    render(<Harness value={id(2)} currentId={id(2)} onChange={chosen}/>)
    const select = await screen.findByLabelText('Equipment type')
    await vi.waitFor(() => expect(select).toBeEnabled())
    const options = screen.getAllByRole('option').map(o => o.textContent)
    expect(options).toEqual(['Choose an equipment type', 'FIC-EQ-1 · FICTIONAL type 1', 'FIC-EQ-2 · FICTIONAL type 2 (Inactive)'])
    await userEvent.setup().selectOptions(select, id(1))
    expect(chosen).toHaveBeenCalledWith(expect.objectContaining({ id: id(1), name: 'FICTIONAL type 1' }))
  })

  it('shows unlinked free text as review required, a read failure with a retry and the empty catalog with a link', async () => {
    let fail = true
    vi.stubGlobal('fetch', vi.fn(async () => fail ? json({ code: 'service_unavailable' }, 503) : json({ items: [type(1, 'Inactive')], offset: 0, limit: 100, total: 1 })))
    render(<Harness recordedText="Old pump text"/>)
    expect(screen.getByText(/Review required: free text/)).toBeVisible()
    expect(screen.getByText('Old pump text')).toBeVisible()
    expect(screen.getByRole('status')).toHaveTextContent('Loading equipment types')
    expect(await screen.findByRole('alert')).toHaveTextContent('Equipment types could not be loaded.')
    expect(screen.getByLabelText('Equipment type')).toBeDisabled()
    fail = false
    await userEvent.setup().click(screen.getByRole('button', { name: 'Try again' }))
    expect(await screen.findByRole('link', { name: 'Define equipment types' })).toHaveAttribute('href', '/app/equipment-types')
    expect(screen.getAllByRole('option')).toHaveLength(1)
  })
})
