import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { TrainingTypeLink, TrainingTypeSelect, useTrainingTypeOptions } from './TrainingTypeSelect'
import { loadAllTrainingTypes } from './training-types-api'

// MD-03 remainder: the shared catalog select of the competence matrix and the HR training plan. Synthetic FICTIONAL data only.
const id = (n: number) => `88888888-8888-4888-8888-${String(n).padStart(12, '0')}`
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const type = (n: number, status = 'Active') => ({ id: id(n), code: `FIC-${n}`, name: `FICTIONAL course ${n}`, category: 'Other', validityMonths: null, notes: null, status,
  statusChangedAt: status === 'Inactive' ? '2026-12-01T00:00:00Z' : null, statusReason: status === 'Inactive' ? 'FICTIONAL' : null, revision: 1, version: 1, canManage: false, canDelete: false })
function Harness() {
  const options = useTrainingTypeOptions()
  return <TrainingTypeSelect id="tt" value="" current={null} options={options} onChange={() => {}}/>
}
beforeEach(async () => { await changeAppLanguage('en', false) })
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })

describe('training type select', () => {
  it('reads every page of the catalog in code order, all statuses, and refuses a silent cut', async () => {
    const seen: string[] = []
    vi.stubGlobal('fetch', vi.fn(async (url: string) => {
      seen.push(url); const page = Number(new URL(url, 'https://synthetic.invalid').searchParams.get('offset')) / 100
      return json({ items: page === 0 ? Array.from({ length: 100 }, (_, i) => type(i + 1)) : [type(101)], offset: page * 100, limit: 100, total: 101 })
    }))
    expect(await loadAllTrainingTypes(new AbortController().signal)).toHaveLength(101)
    expect(seen).toHaveLength(2)
    expect(seen[0]).toContain('status=all'); expect(seen[0]).toContain('sort=code')
    vi.stubGlobal('fetch', vi.fn(async () => json({ items: [type(1)], offset: 0, limit: 100, total: 5000 })))
    await expect(loadAllTrainingTypes(new AbortController().signal)).rejects.toMatchObject({ code: 'option_limit_exceeded' })
  })

  it('shows a read failure with a retry and the empty catalog with a link to define types', async () => {
    let fail = true
    vi.stubGlobal('fetch', vi.fn(async () => fail ? json({ code: 'service_unavailable' }, 503) : json({ items: [type(1, 'Inactive')], offset: 0, limit: 100, total: 1 })))
    render(<Harness/>)
    expect(screen.getByRole('status')).toHaveTextContent('Loading training types')
    expect(await screen.findByRole('alert')).toHaveTextContent('Training types could not be loaded.')
    expect(screen.getByLabelText('Training type')).toBeDisabled()
    fail = false
    await userEvent.setup().click(screen.getByRole('button', { name: 'Try again' }))
    // Only an inactive type exists: nothing can be chosen anew, and the page says where types are defined.
    expect(await screen.findByRole('link', { name: 'Define training types' })).toHaveAttribute('href', '/app/training-types')
    expect(screen.getByLabelText('Training type')).toBeEnabled()
    expect(screen.getAllByRole('option')).toHaveLength(1)
  })

  it('names a linked type with its state and never shows free text as linked', () => {
    const { rerender } = render(<TrainingTypeLink type={{ id: id(1), code: 'FIC-1', name: 'FICTIONAL course 1', status: 'Inactive' }} state="Linked" text="FIC-1"/>)
    expect(screen.getByText('FIC-1 · FICTIONAL course 1 (Inactive)')).toBeVisible()
    rerender(<TrainingTypeLink type={null} state="ReviewRequired" text="typed text"/>)
    expect(screen.getByText(/Review required/)).toBeVisible()
    expect(screen.getByText('typed text')).toBeVisible()
  })
})
