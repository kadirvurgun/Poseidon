import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { ControlEvidence } from './ControlEvidence'
import { blank } from './control-evidence-api'
import { reviewAnchor, reviewRow, reviewSession, reviewTrace } from './human-review.test-fixtures'
import { qualifiedFixture } from './qualification.test-fixtures'
import * as service from './control-evidence-api'
import { loadedVesselContext } from './control-evidence-recovery.test-fixtures'

const vessel = '10000000-0000-4000-8000-000000000001', id = '10000000-0000-4000-8000-000000000002'
const row = () => ({ id, vesselId: vessel, kind: 'Control', revision: 1, version: 5, content: blank(), hash: 'A'.repeat(64), lifecycle: 'DRAFT', completion: 'UNKNOWN', verification: 'UNVERIFIED', effectiveness: 'UNKNOWN', timeState: 'UNKNOWN', evidenceExists: false, file: null, requirements: [], links: [], blockers: ['SOURCE_ADMISSION_UNAVAILABLE', 'VERIFICATION_NOT_PERFORMED', 'TITLE_MISSING', 'OWNER_MISSING', 'REQUIREMENT_LINK_MISSING', 'FREQUENCY_UNSPECIFIED', 'EVIDENCE_POLICY_MISSING', 'VERIFICATION_POLICY_MISSING', 'CRITICALITY_UNKNOWN'], savedAt: '2026-11-02T00:00:00Z', asOf: '2026-11-02T00:00:00Z' })
const response = (value: unknown, status = 200) => ({ ok: status < 300, status, json: async () => value }) as Response
const props = () => ({ language: 'en' as const, csrf: 'synthetic-csrf', offline: false, onDirty: vi.fn(), onSaving: vi.fn() })
const saved = (init: RequestInit) => { const command = JSON.parse(init.body as string); return { ...row(), content: command.content, requirements: command.requirements, links: command.links, file: command.file } }
beforeEach(() => vi.spyOn(service, 'loadSession').mockImplementation(async () => ({ owner: `${reviewSession().tenantId}/${reviewSession().actorId}`, csrf: crypto.randomUUID() })))
function transport(write: (init: RequestInit) => Promise<Response> = async init => response(saved(init)), denied = false) {
  let current: ReturnType<typeof row> | null = null
  const fetch = vi.fn(async (url: string, init?: RequestInit) => {
    if (init?.method) { const result = await write(init); if (result.ok) current = await result.json(); return result }
    if (url.includes('/vessels?')) return response({ items: [{ id: vessel, name: 'FICTIONAL vessel', companyId: id, code: 'F1', kind: 'Ship', status: 'Active', version: 1, canEdit: true }], offset: 0, limit: 25, hasMore: false })
    if (denied) return response({}, 403)
    if (url.includes('/owners?')) return response({ items: [] })
    if (url.includes('/orphans?')) return response({ available: false, reason: 'AUTHORITATIVE_APPLICABILITY_UNAVAILABLE', draftCriticalOrphans: [], uncontrolledObligations: [], offset: 0, hasMore: false })
    if (url.includes('/rules') || url.includes('/requirement-drafts')) return response({ items: [], offset: 0, limit: 25, hasMore: false })
    if (url.includes('/files')) return response({ items: [], offset: 0, hasMore: false, canWrite: false, available: false, maxBytes: 0, allowedTypes: ['image/png'] })
    return response({ items: current ? [current] : [], offset: 0, hasMore: false, canWrite: true })
  }); vi.stubGlobal('fetch', fetch); return fetch
}
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })
describe('CE TR/EN accessible draft behavior authored / NOT RUN', () => {
  it('retains same frozen command through ambiguous response and TR language change', async () => {
    let count = 0; const fetch = transport(async init => ++count === 1 ? Promise.reject(new TypeError('network')) : response(saved(init)))
    const p = props(); const { rerender } = render(<ControlEvidence {...p} />); const user = userEvent.setup()
    await user.selectOptions(await loadedVesselContext(vessel), vessel)
    await screen.findByText('Draft authoring available'); await user.type(screen.getByLabelText('Title'), 'retained declaration')
    await user.click(screen.getByRole('button', { name: 'Save incomplete draft' })); await screen.findByRole('button', { name: 'Retry same command' })
    expect(screen.queryByLabelText('Title')).toBeNull(); rerender(<ControlEvidence {...p} language="tr" />)
    await user.click(screen.getByRole('button', { name: 'Kaynak okumayı tekrar dene' }))
    await screen.findByLabelText('Başlık')
    expect(screen.getByLabelText('Başlık')).toHaveValue('retained declaration')
    await user.click(screen.getByRole('button', { name: 'Aynı komutu tekrar dene' }))
    await screen.findByText('Taslak kaydedildi; doğrulama ve etkinlik koşulları karşılanmadı.')
    const calls = fetch.mock.calls.filter(([, init]) => init?.method); expect(calls).toHaveLength(2); expect(calls[0][1]?.body).toBe(calls[1][1]?.body)
    expect((calls[0][1]?.headers as Record<string, string>)['Idempotency-Key']).toBe((calls[1][1]?.headers as Record<string, string>)['Idempotency-Key'])
  })
  it('keeps UNKNOWN and incomplete owner/frequency instead of inventing a catalog or allclear', async () => {
    const fetch = transport(); render(<ControlEvidence {...props()} />); const user = userEvent.setup(); await user.selectOptions(await loadedVesselContext(vessel), vessel)
    await screen.findByText('Draft authoring available'); expect(screen.getByLabelText('Criticality')).toHaveValue('UNKNOWN')
    await user.click(screen.getByRole('button', { name: 'Save incomplete draft' })); await screen.findByText('Draft saved; verification and effectiveness remain unmet.')
    const call = fetch.mock.calls.find(([, init]) => init?.method)!; expect(JSON.parse(call[1]!.body as string).content).toMatchObject({ critical: null, ownerId: null, frequency: null })
    expect(await screen.findByText(/Authoritative applicability report unavailable/)).toBeVisible()
  })
  it('retains a dirty draft across offline transition and asks before register change', async () => {
    transport(); const p = props(); const { rerender } = render(<ControlEvidence {...p} />); const user = userEvent.setup(); await user.selectOptions(await loadedVesselContext(vessel), vessel)
    await screen.findByText('Draft authoring available'); await user.type(screen.getByLabelText('Title'), 'keep me')
    rerender(<ControlEvidence {...p} offline />); expect(screen.getByRole('button', { name: 'Save incomplete draft' })).toBeDisabled(); expect(screen.queryByLabelText('Title')).toBeNull()
    rerender(<ControlEvidence {...p} />); expect(await screen.findByLabelText('Title')).toHaveValue('keep me')
    await user.selectOptions(screen.getByLabelText('Register'), 'Evidence'); await screen.findByRole('dialog'); await user.click(screen.getByRole('button', { name: 'Keep editing' }))
    expect(screen.getByLabelText('Register')).toHaveValue('Control'); expect(screen.getByLabelText('Title')).toHaveValue('keep me')
  })
  it('shows permission failure without querying scoped files owners or reports', async () => {
    const fetch = transport(undefined, true); render(<ControlEvidence {...props()} />); const user = userEvent.setup(); await user.selectOptions(await loadedVesselContext(vessel), vessel)
    await screen.findByText('Current context or permission unavailable.'); await waitFor(() => expect(screen.getByRole('button', { name: 'Save incomplete draft' })).toBeDisabled())
    expect(fetch.mock.calls.some(([url]) => url.includes('/owners') || url.includes('/files') || url.includes('/orphans'))).toBe(false)
  })
  it('keeps local values after conflict and offers explicit discard', async () => {
    transport(async () => response({ code: 'version_conflict' }, 409)); render(<ControlEvidence {...props()} />); const user = userEvent.setup(); await user.selectOptions(await loadedVesselContext(vessel), vessel)
    await screen.findByText('Draft authoring available'); await user.type(screen.getByLabelText('Title'), 'conflicted draft'); await user.click(screen.getByRole('button', { name: 'Save incomplete draft' }))
    await screen.findByText('Version conflict. Draft retained; inspect history before discarding.'); expect(screen.queryByLabelText('Title')).toBeNull()
    await user.click(screen.getByRole('button', { name: 'Retry source read' }))
    expect(await screen.findByLabelText('Title')).toHaveValue('conflicted draft'); expect(screen.getByLabelText('Title')).toBeDisabled()
  })
  it.each([false, true])('protects actual human UNKNOWN from parent Save/Enter and late acknowledgment=%s, then retries the exact human command', async lateAcknowledgment => {
    let posts = 0, parentWrites = 0, acknowledgmentReads = 0;
    const attempts: { body: string; key: string }[] = [];
    let finishAcknowledgment!: (value: Response) => void;
    const acknowledgment = new Promise<Response>(resolve => { finishAcknowledgment = resolve; });
    const requirement = { requirementId: crypto.randomUUID(), requirementRevision: 1, sourceId: crypto.randomUUID(), sourceRevision: 1, ruleId: qualifiedFixture().ruleId, ruleRevision: 1 };
    const evidence = { ...row(), kind: 'Evidence', content: { ...blank(), title: 'FICTIONAL human recovery evidence' },
      requirements: lateAcknowledgment ? [requirement] : [], links: [{ kind: 'Control', id: reviewAnchor.controlId, revision: 1, expectedVersion: 3 }] }
    const fetch = vi.fn(async (url: string, init?: RequestInit) => {
      if (url.endsWith('/auth/session')) return response(reviewSession())
      if (url.includes('/regulatory-trace?')) return response(reviewTrace())
      if (init?.method === 'POST' && url.includes('/verifications?')) {
        attempts.push({ body: init.body as string, key: (init.headers as Record<string, string>)['Idempotency-Key'] });
        if (++posts === 1) throw new TypeError('controlled response loss');
        return response({ ...reviewRow(), rationale: JSON.parse(init.body as string).rationale });
      }
      if (init?.method) { parentWrites++; return response({ ...evidence, revision: 2, version: 6 }); }
      if (url.includes('/regulatory-source-governance/')) { acknowledgmentReads++; return acknowledgment; }
      if (url.includes('/vessels?')) return response({ items: [{ id: vessel, name: 'FICTIONAL vessel', companyId: id, code: 'F1', kind: 'Ship', status: 'Active', version: 1, canEdit: true }], offset: 0, limit: 25, hasMore: false })
      if (url.includes('/owners?')) return response({ items: [] })
      if (url.includes('/orphans?')) return response({ available: false, reason: 'AUTHORITATIVE_APPLICABILITY_UNAVAILABLE', draftCriticalOrphans: [], uncontrolledObligations: [], offset: 0, hasMore: false })
      if (url.includes('/rules') || url.includes('/requirement-drafts')) return response({ items: [], offset: 0, limit: 25, hasMore: false })
      if (url.includes('/files')) return response({ items: [], offset: 0, hasMore: false, canWrite: false, available: false, maxBytes: 0, allowedTypes: ['image/png'] })
      return response({ items: url.includes('/evidence') ? [evidence] : [], offset: 0, hasMore: false, canWrite: true })
    }); vi.stubGlobal('fetch', fetch)
    const p = props(); render(<ControlEvidence {...p} owner={`${reviewSession().tenantId}/${reviewSession().actorId}`} />); const user = userEvent.setup()
    await user.selectOptions(await loadedVesselContext(vessel), vessel)
    await user.selectOptions(screen.getByLabelText('Register'), 'Evidence')
    await user.click(await screen.findByRole('button', { name: /(FICTIONAL|KURGUSAL) human recovery evidence · 1/ }))
    if (lateAcknowledgment) {
      await user.click(await screen.findByRole('button', { name: /Acknowledge exact source revision/ }));
      await waitFor(() => expect(acknowledgmentReads).toBe(1));
    }
    await user.selectOptions(await screen.findByLabelText('Provisioned authority'), reviewTrace().authorities[0].id)
    await user.type(screen.getByLabelText('Bound review reason'), 'FICTIONAL parent guarded review')
    await user.click(screen.getByRole('button', { name: 'Record pending request' }))
    await screen.findByText('Outcome uncertain. The exact original attempt is locked until retry.')
    await waitFor(() => expect(screen.getByLabelText('Register')).toBeDisabled())
    expect(screen.getByLabelText('Vessel context')).toBeDisabled()
    expect(document.querySelector('.vessel-files')?.parentElement).toHaveAttribute('inert')
    expect(p.onSaving).toHaveBeenLastCalledWith(true)
    expect(screen.queryByRole('button', { name: 'Discard local review draft' })).toBeNull()
    expect(posts).toBe(1)
    const parentSave = screen.getByRole('button', { name: 'Save incomplete draft' });
    expect(parentSave).toBeDisabled();
    await user.click(parentSave);
    // Exercise the actual form submit handler too (implicit Enter submission),
    // rather than relying only on the disabled button's native behavior.
    fireEvent.submit(parentSave.closest('form')!);
    expect(parentWrites).toBe(0);
    if (lateAcknowledgment) await act(async () => {
      finishAcknowledgment(response({ items: [qualifiedFixture()], hasMore: false, actions: [], authorities: [], owners: [] }));
      await acknowledgment;
    });
    expect(screen.getByText('Outcome uncertain. The exact original attempt is locked until retry.')).toBeVisible();
    expect(screen.queryByText(/: A{64}$/)).toBeNull();
    const human = screen.getByRole('region', { name: 'Human review and decision trace' });
    await user.click(within(human).getByRole('button', { name: 'Retry source read' }));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Retry exact human command' })).toBeEnabled());
    await user.click(screen.getByRole('button', { name: 'Retry exact human command' }));
    await screen.findByText('Draft saved.');
    expect(posts).toBe(2); expect(parentWrites).toBe(0);
    expect(attempts[0].body === attempts[1].body && attempts[0].key === attempts[1].key).toBe(true);
  })
})

// DESIGN-07: recording completion acts on the saved submitted revision. With unsaved edits it waits, names the reason and sends nothing;
// discarding the local changes (the cancel-type step) never waits. Saving a correction reopens the control as a draft (server receipt), so
// completion goes out for the saved submitted revision once the edits are gone.
describe('record completion with unsaved edits (DESIGN-07)', () => {
  const submitted = () => ({ ...row(), lifecycle: 'SUBMITTED' })
  function submittedTransport() {
    const current = submitted(), writes: { reasonCode: string; url: string }[] = []
    const fetch = vi.fn(async (url: string, init?: RequestInit) => {
      if (init?.method) { writes.push({ ...JSON.parse(init.body as string), url }); return response({ ...saved(init), lifecycle: url.includes('/complete') ? 'COMPLETED' : 'DRAFT', revision: 2, version: 6 }) }
      if (url.includes('/vessels?')) return response({ items: [{ id: vessel, name: 'FICTIONAL vessel', companyId: id, code: 'F1', kind: 'Ship', status: 'Active', version: 1, canEdit: true }], offset: 0, limit: 25, hasMore: false })
      if (url.includes('/owners?')) return response({ items: [] })
      if (url.includes('/orphans?')) return response({ available: false, reason: 'AUTHORITATIVE_APPLICABILITY_UNAVAILABLE', draftCriticalOrphans: [], uncontrolledObligations: [], offset: 0, hasMore: false })
      if (url.includes('/rules') || url.includes('/requirement-drafts')) return response({ items: [], offset: 0, limit: 25, hasMore: false })
      if (url.includes('/files')) return response({ items: [], offset: 0, hasMore: false, canWrite: false, available: false, maxBytes: 0, allowedTypes: ['image/png'] })
      return response({ items: [current], offset: 0, hasMore: false, canWrite: true })
    }); vi.stubGlobal('fetch', fetch)
    return writes
  }
  async function openSubmitted() {
    render(<ControlEvidence {...props()} />); const user = userEvent.setup()
    await user.selectOptions(await loadedVesselContext(vessel), vessel)
    await user.click(await screen.findByRole('button', { name: `${id} · 1` }))
    await waitFor(() => expect(screen.getByRole('button', { name: 'Record completion' })).toBeEnabled())
    await user.type(screen.getByLabelText('Title'), 'FICTIONAL edited control')
    return user
  }
  it('holds completion with the visible reason while edits are unsaved and sends nothing', async () => {
    const writes = submittedTransport(), user = await openSubmitted()
    const complete = screen.getByRole('button', { name: 'Record completion' })
    expect(complete).toHaveAttribute('aria-disabled', 'true'); expect(complete).toHaveAccessibleDescription('Discard the local changes first')
    await user.click(complete); expect(writes).toHaveLength(0)
  })
  it('discards the unsaved edits without waiting, then records completion of the saved submitted revision', async () => {
    const writes = submittedTransport(), user = await openSubmitted()
    const discard = screen.getByRole('button', { name: 'Discard local changes' })
    expect(discard).toBeEnabled(); expect(discard).not.toHaveAttribute('aria-disabled')
    await user.click(discard); await screen.findByRole('dialog'); await user.click(screen.getByRole('button', { name: 'Discard draft' }))
    await waitFor(() => expect(screen.getByLabelText('Title')).toHaveValue('')); expect(writes).toHaveLength(0)
    expect(screen.queryByText('Discard the local changes first')).toBeNull()
    await waitFor(() => expect(screen.getByRole('button', { name: 'Record completion' })).toBeEnabled())
    await user.click(screen.getByRole('button', { name: 'Record completion' }))
    await waitFor(() => expect(writes).toHaveLength(1)); expect(writes[0]).toMatchObject({ reasonCode: 'COMPLETE' }); expect(writes[0].url).toContain('/complete')
  })
  it('saving the edits sends the correction, and the reason goes away', async () => {
    const writes = submittedTransport(), user = await openSubmitted()
    await user.click(screen.getByRole('button', { name: 'Save incomplete draft' }))
    await waitFor(() => expect(writes).toHaveLength(1)); expect(writes[0]).toMatchObject({ reasonCode: 'AUTHORING_CORRECTION', content: { title: 'FICTIONAL edited control' } })
    await waitFor(() => expect(screen.queryByText('Save the draft first')).toBeNull()); expect(screen.queryByText('Discard the local changes first')).toBeNull()
  })
})
