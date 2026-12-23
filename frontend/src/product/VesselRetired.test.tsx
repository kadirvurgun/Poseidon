import { afterEach, describe, expect, it, vi } from 'vitest'
import { fireEvent, render, screen, within } from '@testing-library/react'
import { ApiError, vessel, vessels } from './api'
import { OperationGrid, newRecordVessels, operationVesselLabel, type OperationVessel } from './OperationGrid'
import { isVersionConflict, readProblem } from './request-problem'
import { decodeDailyFleetPage } from './daily-operations-api'

// B1 (QA finding, MD-01): a retired ("Pasif") vessel keeps its history readable but takes no new operational record.
const active = { id: '10000000-0000-4000-8000-000000000001', code: 'FIC-A', name: 'FICTIONAL active ship', canWrite: true, status: 'Active' } as const
const retired = { id: '10000000-0000-4000-8000-000000000002', code: 'FIC-R', name: 'FICTIONAL sold ship', canWrite: true, status: 'Retired' } as const
const rows = [{ id: '20000000-0000-4000-8000-000000000001', vesselId: retired.id, vesselCode: retired.code, vesselName: retired.name, title: 'FICTIONAL old record' }]
const response = (body: unknown) => ({ ok: true, status: 200, json: async () => body }) as Response
afterEach(() => vi.unstubAllGlobals())

describe('retired vessel in vessel pickers', () => {
  it('never offers a retired vessel for New, whatever the write predicate says', () => {
    const list: OperationVessel[] = [active, retired, { ...active, id: '10000000-0000-4000-8000-000000000003', canWrite: false }]
    expect(newRecordVessels(list).map(v => v.id)).toEqual([active.id])
    // An unknown status is not Active: fail closed.
    expect(newRecordVessels([{ ...active, status: 'Unknown' }])).toEqual([])
  })

  it('marks a retired vessel Pasif (TR) / Inactive (EN) in its label', () => {
    expect(operationVesselLabel(retired, 'tr')).toBe('FIC-R · FICTIONAL sold ship (Pasif)')
    expect(operationVesselLabel(retired, 'en')).toBe('FIC-R · FICTIONAL sold ship (Inactive)')
    expect(operationVesselLabel(active, 'tr')).toBe('FIC-A · FICTIONAL active ship')
  })

  it('keeps the retired vessel in the list and filter, but New goes straight to the active vessel', () => {
    const onNew = vi.fn()
    render(<OperationGrid id="b1-grid" label="FICTIONAL records" language="en" rows={rows} vessels={[active, retired]} truncated={false}
      columns={[{ key: 'title', header: 'Title', value: r => r.title }]} rowLabel={r => r.title} onOpen={vi.fn()} onNew={onNew}/>)
    // The history row of the retired vessel stays listed and is marked.
    expect(screen.getByText('FIC-R · FICTIONAL sold ship (Inactive)')).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: /new/i }))
    // Only one vessel may take a new record, so no chooser opens and the active vessel is the target.
    expect(onNew).toHaveBeenCalledWith(active.id)
    expect(screen.queryByRole('dialog')).toBeNull()
  })

  it('disables New when every writable vessel is retired', () => {
    const onNew = vi.fn()
    render(<OperationGrid id="b1-grid-2" label="FICTIONAL records" language="tr" rows={rows} vessels={[retired]} truncated={false}
      columns={[{ key: 'title', header: 'Başlık', value: r => r.title }]} rowLabel={r => r.title} onOpen={vi.fn()} onNew={onNew}/>)
    const button = screen.getAllByRole('button').find(b => /yeni/i.test(b.textContent ?? ''))
    expect(button).toBeTruthy()
    fireEvent.click(button!)
    expect(onNew).not.toHaveBeenCalled()
    expect(within(document.body).queryByRole('dialog')).toBeNull()
  })
})

describe('vessel status in contracts', () => {
  const ship = { id: active.id, companyId: '30000000-0000-4000-8000-000000000001', code: 'FIC-A', name: 'FICTIONAL ship', kind: 'Ship', status: 'Retired', version: 1, canEdit: true }

  it('decodes the status of a vessel and rejects a missing or unknown one', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValueOnce(response(ship)).mockResolvedValueOnce(response({ items: [{ ...ship, status: 'Sold' }], offset: 0, limit: 25, hasMore: false }))
      .mockResolvedValueOnce(response({ ...ship, status: undefined })))
    const signal = new AbortController().signal
    expect((await vessel(active.id, signal)).status).toBe('Retired')
    await expect(vessels(0, '', signal)).rejects.toMatchObject({ status: 502 })
    await expect(vessel(active.id, signal)).rejects.toMatchObject({ status: 502 })
  })

  it('requires the status on an operation vessel (strict keys)', () => {
    const page = (fleet: unknown[]) => ({ items: [], truncated: false, canWrite: true, fleet, coverage: [] })
    const operation = { id: active.id, code: 'FIC-A', name: 'FICTIONAL ship', kind: 'Ship', canWrite: true }
    expect(decodeDailyFleetPage(page([{ ...operation, status: 'Retired' }]), 'Noon').fleet[0].status).toBe('Retired')
    expect(() => decodeDailyFleetPage(page([operation]), 'Noon')).toThrow(ApiError)
    expect(() => decodeDailyFleetPage(page([{ ...operation, status: 'Pasif' }]), 'Noon')).toThrow(ApiError)
  })
})

describe('409 vessel_retired wording', () => {
  it('is a business refusal with its own sentence, never the reload text', () => {
    expect(isVersionConflict(409, 'vessel_retired')).toBe(false)
    const tr = readProblem(new ApiError(409, 'vessel_retired'), 'tr'), en = readProblem(new ApiError(409, 'vessel_retired'), 'en')
    expect(tr.kind).toBe('rule')
    expect(tr.message).toMatch(/pasif/i)
    expect(tr.message).toMatch(/yeni kayıt açılamaz/)
    expect(en.message).toMatch(/inactive/i)
    expect(en.message).not.toMatch(/vessel_retired/)
  })
})

// ISM Code 9: a safety event may be reported on a retired vessel; only the safety events grid opts in.
it('offers a retired vessel for New only when the grid allows incident reporting', () => {
  const vessels = [{ id: 'a', code: 'A', name: 'A', kind: 'Ship' as const, canWrite: true, status: 'Retired' as const }, { id: 'b', code: 'B', name: 'B', kind: 'Ship' as const, canWrite: true, status: 'Active' as const }]
  expect(newRecordVessels(vessels).map(v => v.id)).toEqual(['b'])
  expect(newRecordVessels(vessels, true).map(v => v.id)).toEqual(['a', 'b'])
})
