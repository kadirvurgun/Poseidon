import { describe, expect, it, vi } from 'vitest'
import { fireEvent, render, screen } from '@testing-library/react'
import { ApiError } from './api'
import { fieldErrorsByName, problemText, readProblem } from './request-problem'
import { RequestProblemNotice } from './RequestProblemNotice'

// U-14 (PO UAT 05.12.2026, B-16): one message per status; 503 is temporary, never "not available with your access".
describe('request problems', () => {
  it('separates 400/401/403/404/409/422/503 and network', () => {
    const kinds = [400, 401, 403, 404, 409, 422, 503, 0].map(status => readProblem(new ApiError(status), 'tr').kind)
    expect(kinds).toEqual(['validation', 'session', 'forbidden', 'notFound', 'conflict', 'rule', 'unavailable', 'network'])
    expect(readProblem(new ApiError(503), 'tr').message).toMatch(/geçici olarak kullanılamıyor/)
    expect(readProblem(new ApiError(503), 'tr').message).not.toMatch(/erişim/)
  })
  it('keeps the server field list and words its codes', () => {
    const problem = readProblem(new ApiError(400, 'validation_failed', { 'fields.requestedEnd': ['end_before_start'], quantity: ['negative'] }), 'tr')
    expect(problem.fields.map(f => f.path)).toEqual(['fields.requestedEnd', 'quantity'])
    expect(fieldErrorsByName(problem).requestedEnd).toEqual(['Bitiş zamanı başlangıçtan önce olamaz.'])
    expect(fieldErrorsByName(problem).quantity).toEqual(['Negatif değer girilemez.'])
  })
  it('lets a screen keep its own words only for kinds it already names', () => {
    expect(problemText(new ApiError(503), 'Risk çalışma alanı mevcut erişiminizle kullanılamıyor.', 'tr')).toMatch(/geçici/)
    expect(problemText(new ApiError(403), 'Erişim yok', 'tr')).toBe('Erişim yok')
  })
  it('offers reload-and-reapply on a conflict and keeps retry enabled for 503', () => {
    const reload = vi.fn(), retry = vi.fn()
    const { unmount } = render(<RequestProblemNotice error={new ApiError(409, 'version_conflict')} language="tr" onReloadLatest={reload}/>)
    fireEvent.click(screen.getByRole('button', { name: 'Sunucudaki son hali yükle ve değişikliklerimi yeniden uygula' }))
    expect(reload).toHaveBeenCalledOnce()
    unmount()
    render(<RequestProblemNotice error={new ApiError(503, 'unavailable', {}, 'abc123')} language="tr" onRetry={retry}/>)
    const button = screen.getByRole('button', { name: 'Tekrar dene' })
    expect(button).toBeEnabled(); fireEvent.click(button); expect(retry).toHaveBeenCalledOnce()
    expect(screen.getByText('Teknik ayrıntı').closest('details')).toBeInTheDocument()
  })
  it('links each field error to its field', () => {
    render(<RequestProblemNotice error={new ApiError(400, 'validation_failed', { endAt: ['order'] })} language="tr" fieldLabel={() => 'Bitiş'} fieldId={() => 'end-field'}/>)
    expect(screen.getByRole('link', { name: /Bitiş: Bitiş zamanı başlangıçtan önce olamaz/ })).toHaveAttribute('href', '#end-field')
  })
})
