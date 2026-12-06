import { describe, expect, it, vi } from 'vitest'
import { fireEvent, render, screen } from '@testing-library/react'
import { clearParkedCommand, outcomeUnknownStatus, parkCommand, readParkedCommand } from './command-outcome'
import { UncertainOutcomePanel } from './UncertainOutcomePanel'

// U-07 (PO UAT 05.12.2026, B-15): an unknown save result is parked, not locked; same command, same key, no duplicate.
type Cmd = { key: string; body: string }
const isCmd = (v: unknown): v is Cmd => !!v && typeof (v as Cmd).key === 'string' && typeof (v as Cmd).body === 'string'
describe('uncertain command outcome', () => {
  it('parks the identical command for its owner only', () => {
    parkCommand('defect/v1', 'tenant/actor', { key: 'k-1', body: '{"id":"r1"}' })
    expect(readParkedCommand('defect/v1', 'tenant/actor', isCmd)).toEqual({ key: 'k-1', body: '{"id":"r1"}' })
    expect(readParkedCommand('defect/v1', 'tenant/other', isCmd)).toBeNull()
    clearParkedCommand('defect/v1')
    expect(readParkedCommand('defect/v1', 'tenant/actor', isCmd)).toBeNull()
  })
  it('treats timeouts, gateway errors and lost connections as unknown', () => {
    expect([0, 408, 502, 503, 504].every(outcomeUnknownStatus)).toBe(true)
    expect([400, 401, 403, 404, 409, 422].some(outcomeUnknownStatus)).toBe(false)
  })
  it('offers check, edit and leave; all enabled when idle', () => {
    const check = vi.fn(), edit = vi.fn(), leave = vi.fn()
    render(<UncertainOutcomePanel busy={false} language="tr" onCheck={check} onEdit={edit} onLeave={leave}/>)
    fireEvent.click(screen.getByRole('button', { name: 'Sonucu sorgula' }))
    fireEvent.click(screen.getByRole('button', { name: 'Sorgulamayı bırak, taslağı düzenle' }))
    fireEvent.click(screen.getByRole('button', { name: 'Taslağı koru ve ayrıl' }))
    expect([check, edit, leave].map(f => f.mock.calls.length)).toEqual([1, 1, 1])
    expect(screen.getByText(/çift kayıt oluşmaz/)).toBeInTheDocument()
  })
})
