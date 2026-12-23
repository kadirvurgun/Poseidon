import { describe, expect, it, vi } from 'vitest'
import { fireEvent, render, screen } from '@testing-library/react'
import { ApiError } from './api'
import { businessProblemMessage, fieldErrorsByName, isVersionConflict, problemText, readProblem } from './request-problem'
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
  // UAT3 B-08 (PO UAT 07.12.2026): "an active assignment exists" is a business refusal, not "the record changed, reload".
  it('keeps the reload text for real version conflicts only and words a business 409 by its code', () => {
    expect(isVersionConflict(409, 'version_conflict')).toBe(true)
    expect(isVersionConflict(409, 'assessment_stale')).toBe(true)
    expect(isVersionConflict(409, 'rule_changed')).toBe(true)
    expect(isVersionConflict(412, 'anything')).toBe(true)
    expect(isVersionConflict(409, 'tug_assignment_active_exists')).toBe(false)
    expect(isVersionConflict(409, 'invalid_state')).toBe(false)
    for (const code of ['decision_not_current', 'meter_sequence_conflict', 'lineage_conflict', 'control_revision_conflict']) expect(isVersionConflict(409, code), code).toBe(true)
    for (const code of ['hr_event_conflict', 'rw_review_conflict', 'command_reuse_conflict', 'hr_rule_period_overlap']) expect(isVersionConflict(409, code), code).toBe(false)
    const business = readProblem(new ApiError(409, 'tug_assignment_active_exists'), 'tr')
    expect(business.kind).toBe('rule')
    expect(business.message).toMatch(/zaten etkin bir römorkör atama önerisi var/)
    expect(business.message).not.toMatch(/Kayıt .*değişti|tug_assignment_active_exists/)
    expect(readProblem(new ApiError(409, 'version_conflict'), 'tr').kind).toBe('conflict')
    expect(businessProblemMessage('some_new_rule', 'tr')).toBe('Bu işlem kaydın şu anki durumunda yapılamaz.')
    expect(businessProblemMessage('tug_assignment_active_exists', 'en')).toMatch(/already has an active tug assignment proposal/)
  })
  it('words a time-zone refusal as an invalid value, not as an empty field', () => {
    const problem = readProblem(new ApiError(400, 'validation_failed', { 'inputs.requestedStart': ['utc_offset_required'] }), 'tr')
    expect(problem.fields[0].message).toBe('Geçersiz değer.')
  })
})
