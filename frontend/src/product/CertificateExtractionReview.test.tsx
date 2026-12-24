import { requestWorkspaceRevalidation } from './use-workspace-revalidation'
import { act, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { CertificateExtractionReview, type CertificateExtractionReviewProps } from './CertificateExtractionReview'
import { extractionActor, extractionFixture, extractionId, extractionSavedFixture, extractionVessel } from './certificate-extraction-test-fixtures'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
function transport() {
  const state = { actor: extractionActor, configured: true, confirm: undefined as ((init: RequestInit) => Promise<Response>) | undefined, session: undefined as (() => Promise<Response>) | undefined }
  const fetch = vi.fn(async (url: string, init?: RequestInit) => {
    if (url.endsWith('/auth/session')) return state.session ? state.session() : json({ authenticated: true, canRead: true, actorId: state.actor, tenantId: extractionVessel, csrfToken: 'synthetic-csrf-only' })
    if (url.endsWith(`/certificates/${extractionId}`)) return json({ ...extractionSavedFixture(), currentRevision: true, canEdit: true })
    if (url.endsWith('/confirm')) return state.confirm ? state.confirm(init!) : json(extractionSavedFixture())
    return state.configured ? json(extractionFixture()) : json({ code: 'source_contract_changed' }, 503)
  }); vi.stubGlobal('fetch', fetch); return { state, fetch }
}
function props(): CertificateExtractionReviewProps { return { vessel: extractionVessel, certificateId: extractionId, expectedVersion: 17, enabled: true, language: 'en', onDirty: vi.fn(), onSaving: vi.fn(), onApplied: vi.fn() } }
async function preview() { const user = userEvent.setup(); await waitFor(() => expect(screen.getByRole('button', { name: 'Extract from linked document' })).toBeEnabled()); await user.click(screen.getByRole('button', { name: 'Extract from linked document' })); await screen.findByLabelText('Reviewed value · Certificate number'); return user }
async function selectFact() { const user = await preview(); await user.clear(screen.getByLabelText('Reviewed value · Certificate number')); await user.type(screen.getByLabelText('Reviewed value · Certificate number'), 'MASKED-CORRECTED'); await user.click(screen.getByLabelText('I checked this fact against the source · Certificate number')); await user.click(screen.getByLabelText('I checked that this document belongs to this vessel and certificate')); return user }
beforeEach(() => { vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true) })
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })
describe('DEV045 human confirmation interaction source, not executed', () => {
  it('never extracts automatically, shows missing/low confidence, and does not save without explicit per-fact selection', async () => {
    const { fetch } = transport(), p = props(); render(<CertificateExtractionReview {...p} />)
    await waitFor(() => expect(screen.getByRole('button', { name: 'Extract from linked document' })).toBeEnabled()); expect(fetch.mock.calls.filter(([, init]) => init?.method)).toHaveLength(0)
    const user = await preview(); expect(screen.getAllByText('Low confidence · review').length).toBeGreaterThan(0); expect(screen.getAllByText('Confidence unavailable').length).toBeGreaterThan(0)
    await user.click(screen.getByRole('button', { name: 'Confirm selected facts and save draft' })); expect(await screen.findByRole('alert')).toHaveTextContent('Confirm vessel context')
    expect(fetch.mock.calls.filter(([url]) => url.endsWith('/confirm'))).toHaveLength(0); expect(p.onApplied).not.toHaveBeenCalled(); expect(p.onDirty).toHaveBeenLastCalledWith(true)
  })
  it('waits with the reading of the document while the certificate form has unsaved edits', async () => {
    const { fetch } = transport(); render(<CertificateExtractionReview {...props()} enabled={false} unsaved />); const step = screen.getByRole('button', { name: 'Extract from linked document' })
    expect(step).toBeEnabled(); expect(step).toHaveAttribute('aria-disabled', 'true'); expect(step).toHaveAccessibleDescription('Save the draft first')
    await userEvent.setup().click(step); expect(fetch.mock.calls.filter(([, init]) => init?.method)).toHaveLength(0)
  })
  it('sends only selected corrected facts and treats success as immutable receipt', async () => {
    const { fetch } = transport(), p = props(); render(<CertificateExtractionReview {...p} />); const user = await selectFact()
    await user.click(screen.getByRole('button', { name: 'Confirm selected facts and save draft' })); await waitFor(() => expect(p.onApplied).toHaveBeenCalledWith(extractionSavedFixture()))
    const call = fetch.mock.calls.find(([url]) => url.endsWith('/confirm'))!; expect(JSON.parse(call[1]!.body as string)).toEqual({ expectedVersion: 17, reviewContext: extractionFixture().reviewContext, facts: [{ key: 'certificate_no', value: 'MASKED-CORRECTED', confirmed: true }], vesselContextConfirmed: true })
    expect(p.onDirty).toHaveBeenLastCalledWith(false); expect(p.onSaving).toHaveBeenLastCalledWith(false)
  })
  it('freezes unknown commands across later denial and retries exact original key/body without automatic writes', async () => {
    const { state, fetch } = transport(), p = props(); let attempts = 0
    state.confirm = async () => ++attempts === 1 ? json({ code: 'command_outcome_withheld' }, 503) : attempts === 2 ? json({ code: 'permission_denied' }, 403) : json(extractionSavedFixture())
    render(<CertificateExtractionReview {...p} />); const user = await selectFact(); await user.click(screen.getByRole('button', { name: 'Confirm selected facts and save draft' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('Save outcome unknown'); expect(p.onSaving).toHaveBeenLastCalledWith(true); expect(screen.getByLabelText('Reviewed value · Certificate number')).toBeDisabled()
    await user.click(screen.getByRole('button', { name: 'Retry exact confirmation' })); await waitFor(() => expect(attempts).toBe(2)); await user.click(await screen.findByRole('button', { name: 'Reauthorize original context' })); await waitFor(() => expect(screen.getByRole('button', { name: 'Retry exact confirmation' })).toBeEnabled())
    expect(p.onSaving).toHaveBeenLastCalledWith(true); await user.click(screen.getByRole('button', { name: 'Retry exact confirmation' })); await waitFor(() => expect(p.onApplied).toHaveBeenCalledTimes(1))
    const calls = fetch.mock.calls.filter(([url]) => url.endsWith('/confirm')); expect(calls).toHaveLength(3); expect(new Set(calls.map(([, init]) => init?.body)).size).toBe(1); expect(new Set(calls.map(([, init]) => JSON.stringify(init?.headers))).size).toBe(1)
  })
  it('hides retained private suggestions after identity/visibility changes and suppresses late applied callbacks', async () => {
    const { state } = transport(), p = props(); let complete: ((response: Response) => void) | undefined
    state.confirm = async () => new Promise<Response>(resolve => { complete = resolve })
    const view = render(<CertificateExtractionReview {...p} />), user = await selectFact(); await user.click(screen.getByRole('button', { name: 'Confirm selected facts and save draft' })); await waitFor(() => expect(complete).toBeDefined())
    state.actor = extractionId; view.rerender(<CertificateExtractionReview {...p} enabled={false} />)
    expect(screen.queryByDisplayValue('MASKED-CORRECTED')).not.toBeInTheDocument(); await act(async () => { complete!(json(extractionSavedFixture())) }); expect(p.onApplied).not.toHaveBeenCalled()
    view.rerender(<CertificateExtractionReview {...p} />); act(() => { requestWorkspaceRevalidation() }); await waitFor(() => expect(screen.getByRole('status')).toHaveTextContent('original identity'))
    expect(screen.queryByDisplayValue('MASKED-CORRECTED')).not.toBeInTheDocument(); expect(p.onDirty).toHaveBeenLastCalledWith(true)
    state.actor = extractionActor; act(() => { requestWorkspaceRevalidation() }); expect(await screen.findByDisplayValue('MASKED-CORRECTED')).toBeDisabled(); expect(p.onSaving).toHaveBeenLastCalledWith(true)
  })
  it.each([401, 403, 'network'] as const)('retains a received owning receipt when its subsequent session fence fails with %s', async fault => {
    const { state, fetch } = transport(), p = props(); let receiptDelivered = false, fenceFailed = false
    state.confirm = async () => { receiptDelivered = true; return json(extractionSavedFixture()) }
    state.session = async () => {
      if (receiptDelivered && !fenceFailed) {
        fenceFailed = true
        if (fault === 'network') throw new TypeError('Synthetic session transport loss after real-shaped receipt')
        return json({ code: 'permission_denied' }, fault)
      }
      return json({ authenticated: true, canRead: true, actorId: state.actor, tenantId: extractionVessel, csrfToken: 'synthetic-csrf-only' })
    }
    render(<CertificateExtractionReview {...p} />); const user = await selectFact()
    await user.click(screen.getByRole('button', { name: 'Confirm selected facts and save draft' }))
    await waitFor(() => expect(fenceFailed).toBe(true))
    if (fault === 'network') {
      await waitFor(() => expect(screen.getByRole('button', { name: 'Retry exact confirmation' })).toBeEnabled())
      expect(screen.getByLabelText('Reviewed value · Certificate number')).toBeDisabled()
    } else {
      await waitFor(() => expect(screen.getByRole('button', { name: 'Reauthorize original context' })).toBeEnabled())
      expect(screen.queryByDisplayValue('MASKED-CORRECTED')).not.toBeInTheDocument()
    }
    expect(p.onApplied).not.toHaveBeenCalled(); expect(p.onDirty).toHaveBeenLastCalledWith(true); expect(p.onSaving).toHaveBeenLastCalledWith(true)
    expect(fetch.mock.calls.filter(([url]) => url.endsWith('/confirm'))).toHaveLength(1)
    // A later different authenticated owner may not acquire the committed
    // command or its private values. Only the original owner may retry it.
    state.actor = extractionId; act(() => { requestWorkspaceRevalidation() })
    await waitFor(() => expect(screen.getByRole('button', { name: 'Reauthorize original context' })).toBeEnabled())
    expect(screen.queryByDisplayValue('MASKED-CORRECTED')).not.toBeInTheDocument(); expect(screen.queryByRole('button', { name: 'Retry exact confirmation' })).not.toBeInTheDocument()
    state.actor = extractionActor; await user.click(screen.getByRole('button', { name: 'Reauthorize original context' }))
    await waitFor(() => expect(screen.getByRole('button', { name: 'Retry exact confirmation' })).toBeEnabled())
    expect(screen.getByLabelText('Reviewed value · Certificate number')).toBeDisabled(); expect(screen.getByRole('button', { name: 'Discard suggestions' })).toBeDisabled()
    expect(p.onApplied).not.toHaveBeenCalled(); expect(p.onSaving).toHaveBeenLastCalledWith(true)
    await user.click(screen.getByRole('button', { name: 'Retry exact confirmation' })); await waitFor(() => expect(p.onApplied).toHaveBeenCalledTimes(1))
    const calls = fetch.mock.calls.filter(([url]) => url.endsWith('/confirm')); expect(calls).toHaveLength(2)
    expect(calls[1][1]?.body).toBe(calls[0][1]?.body)
    expect((calls[1][1]?.headers as Record<string, string>)['Idempotency-Key']).toBe((calls[0][1]?.headers as Record<string, string>)['Idempotency-Key'])
    expect(p.onDirty).toHaveBeenLastCalledWith(false); expect(p.onSaving).toHaveBeenLastCalledWith(false)
  })
  it('keeps missing processing configuration unavailable with no invented candidates', async () => {
    const { state, fetch } = transport(); state.configured = false; render(<CertificateExtractionReview {...props()} />)
    const user = userEvent.setup(); await waitFor(() => expect(screen.getByRole('button', { name: 'Extract from linked document' })).toBeEnabled()); await user.click(screen.getByRole('button', { name: 'Extract from linked document' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('Processing policy'); expect(screen.queryByLabelText('Reviewed value · Certificate number')).not.toBeInTheDocument(); expect(fetch.mock.calls.filter(([url]) => url.endsWith('/confirm'))).toHaveLength(0)
  })
})
describe('DEV045 OCR assist source region, ambiguity and capability gap', () => {
  it('shows the source region and an ambiguous badge, keeping ambiguous candidates low-confidence review', async () => {
    const { fetch } = transport(); const ambiguous = extractionFixture()
    ambiguous.candidates = ambiguous.candidates.map(c => c.key === 'expiry_date' ? { ...c, value: '2031-04-03', confidence: 0.4, page: 1, lowConfidence: true, region: { x: 0.12, y: 0.15, width: 0.3, height: 0.02 }, ambiguous: true, reasons: ['LOW_CONFIDENCE_REVIEW', 'AMBIGUOUS_CANDIDATE_REVIEW', 'PROVIDER_CANDIDATE_NOT_VERIFICATION'] } : c)
    fetch.mockImplementation(async (url: string) => url.endsWith('/auth/session') ? json({ authenticated: true, canRead: true, actorId: extractionActor, tenantId: extractionVessel, csrfToken: 'synthetic-csrf-only' }) : url.endsWith(`/certificates/${extractionId}`) ? json({ ...extractionSavedFixture(), currentRevision: true, canEdit: true }) : json(ambiguous))
    render(<CertificateExtractionReview {...props()} />); await preview()
    expect(screen.getByText('Ambiguous · review')).toBeInTheDocument(); expect(screen.getAllByText(/Source region 12%, 15%/).length).toBe(1)
    expect(screen.getByLabelText('I checked this fact against the source · Expiry date')).not.toBeChecked()
  })
  it('reports image or scanned documents as an OCR capability gap without inventing candidates', async () => {
    const { fetch } = transport()
    fetch.mockImplementation(async (url: string) => url.endsWith('/auth/session') ? json({ authenticated: true, canRead: true, actorId: extractionActor, tenantId: extractionVessel, csrfToken: 'synthetic-csrf-only' }) : url.endsWith(`/certificates/${extractionId}`) ? json({ ...extractionSavedFixture(), currentRevision: true, canEdit: true }) : json({ code: 'ocr_capability_unavailable' }, 503))
    render(<CertificateExtractionReview {...props()} />); const user = userEvent.setup()
    await waitFor(() => expect(screen.getByRole('button', { name: 'Extract from linked document' })).toBeEnabled()); await user.click(screen.getByRole('button', { name: 'Extract from linked document' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('Automatic reading is not available'); expect(screen.queryByLabelText('Reviewed value · Certificate number')).not.toBeInTheDocument()
  })
})

describe('UXF-10 shared action row of the extraction review', () => {
  it('puts discard first and Confirm last; Confirm stays open and names the open review points without sending', async () => {
    const { fetch } = transport(), p = props(); render(<CertificateExtractionReview {...p} />); const user = await preview()
    const form = screen.getByRole('form', { name: /./ }), bar = form.querySelector<HTMLElement>('.record-form-actions')!
    expect(within(bar).getAllByRole('button').map(b => b.textContent)).toEqual(['Discard suggestions', 'Confirm selected facts and save draft'])
    await user.click(within(bar).getByRole('button', { name: 'Confirm selected facts and save draft' }))
    const summary = await screen.findByRole('group', { name: 'Fix 2 fields' })
    expect(within(summary).getByRole('link', { name: /I checked that this document belongs to this vessel and certificate/ })).toBeVisible()
    expect(within(summary).getByRole('link', { name: /I checked this fact against the source/ })).toBeVisible()
    expect(fetch.mock.calls.filter(([url]) => url.endsWith('/confirm'))).toHaveLength(0)
  })
})
