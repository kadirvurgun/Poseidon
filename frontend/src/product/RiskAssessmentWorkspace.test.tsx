import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { RiskAssessmentWorkspace, readRiskRoute } from './RiskAssessmentWorkspace'
import { riskActor, riskAssessmentFixture, riskId, riskTenant, riskVessel } from './risk-test-fixtures'

const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status })
function transport(reviewStatus = 200) {
  const fetch = vi.fn(async (url: string, init?: RequestInit) => {
    const path = new URL(url, 'https://synthetic.invalid').pathname
    if (path === '/api/v1/auth/session') return json({ authenticated: true, canRead: true, actorId: riskActor, tenantId: riskTenant, csrfToken: 'synthetic-risk-csrf' })
    if (path === '/api/v1/hse/risk-assessments/capabilities') return json({ vesselId: riskVessel, canRead: true, canWrite: true, canApprove: true, canAcknowledge: false,
      methodConfigured: false, publishedMethods: [], linkKinds: [], workTypes: [], sourceVersion: 'synthetic' })
    if (path === '/api/v1/hse/risk-methods') return json({ items: [], canWrite: false, canPublish: false })
    if (path === '/api/v1/hse/risk-assessments' && !init?.method) return json({ items: [{ id: riskId, assessmentNo: 'FICTIONAL-RA-1', title: 'FICTIONAL mast work', state: 'IN_REVIEW',
      revision: 2, stopWorkRequired: null, approvedRevision: null, savedAt: '2026-11-20T00:00:00Z', provenance: 'UserDeclaredUnverified', vesselId: riskVessel, vesselCode: 'FICTIONAL-T1', vesselName: 'Synthetic Tug' }], offset: 0, limit: 25, hasMore: false, canWrite: true,
      vessels: [{ id: riskVessel, code: 'FICTIONAL-T1', name: 'Synthetic Tug', kind: 'Tug', status: 'Active', canWrite: true }], coverage: [] })
    if (path === '/api/v1/hse/risk-assessments/' + riskId && !init?.method) return json(riskAssessmentFixture())
    if (path.endsWith('/review')) return reviewStatus === 200 ? json(riskAssessmentFixture({ state: 'RETURNED', canReview: false, revision: 3, version: 8 }))
      : json({ code: 'version_conflict', correlationId: 'x' }, reviewStatus)
    return json({ code: 'permission_denied' }, 403)
  })
  vi.stubGlobal('fetch', fetch)
  return fetch
}
beforeEach(() => { history.replaceState(null, '', `/app/risk-assessment/${riskVessel}?id=${riskId}`); vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true) })
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })
async function open() {
  render(<RiskAssessmentWorkspace />); const user = userEvent.setup()
  await user.selectOptions(screen.getByRole('combobox', { name: /^(Dil seçin|Choose language)$/ }), 'en')
  await screen.findByRole('heading', { name: /FICTIONAL-RA-1/ })
  return user
}

describe('DEV-105 risk assessment workspace', () => {
  it('keeps the canonical vessel/id route and rejects malformed identifiers', () => {
    expect(readRiskRoute({ pathname: `/app/risk-assessment/${riskVessel}`, search: `?id=${riskId}` })).toEqual({ vessel: riskVessel, id: riskId, create: false })
    expect(readRiskRoute({ pathname: '/app/risk-assessment/not-a-guid', search: '?id=x' })).toEqual({ vessel: null, id: null, create: false })
    expect(readRiskRoute({ pathname: `/app/risk-assessment/${riskVessel}`, search: '?new=1' })).toEqual({ vessel: riskVessel, id: null, create: true })
    expect(readRiskRoute({ pathname: '/app/risk-assessment', search: '?new=1' })).toEqual({ vessel: null, id: null, create: false })
  })
  it('opens on the records of all vessels with a vessel column; New opens the only writable vessel form (OP-01)', async () => {
    history.replaceState(null, '', '/app/risk-assessment'); const fetch = transport()
    render(<RiskAssessmentWorkspace />); const user = userEvent.setup()
    const grid = await screen.findByRole('table')
    expect(within(grid).getByText(/FICTIONAL-T1 · Synthetic Tug/)).toBeInTheDocument()
    expect(fetch.mock.calls.some(([url]) => String(url).endsWith('/api/v1/hse/risk-assessments?offset=0'))).toBe(true)
    await user.click(screen.getByRole('button', { name: /^(Yeni|New)$/ }))
    await waitFor(() => expect(location.pathname + location.search).toBe(`/app/risk-assessment/${riskVessel}?new=1&list=all`))
  })
  it('shows an unconfigured method as not assessed, never as an approved or rated state', async () => {
    transport(); await open()
    expect(screen.getAllByText('Method not configured').length).toBeGreaterThan(0)
    expect(screen.queryByText(/Approved \(human record\)/)).toBeNull()
    expect(screen.getByText('It is not stated when the work must stop')).toBeTruthy()
  })
  it('sends a human return decision with reason, CSRF and an Idempotency-Key only after a valid reason', async () => {
    const fetch = transport(), user = await open()
    const approve = screen.getByRole('button', { name: 'Approve (human review record)' })
    expect((approve as HTMLButtonElement).disabled).toBe(true)
    await user.type(screen.getByLabelText('Reason (at least 10 characters)'), 'FICTIONAL residual rationale missing')
    await user.click(screen.getByRole('button', { name: 'Return' }))
    // The POST is sent after the click resolves: wait for it, or a late request lands in the next test's transport (seen in CI).
    const call = await waitFor(() => { const c = fetch.mock.calls.find(([u, i]) => String(u).includes('/review') && i?.method === 'POST'); expect(c).toBeTruthy(); return c! })
    const headers = call[1]!.headers as Record<string, string>
    expect(headers['X-CSRF-TOKEN']).toBe('synthetic-risk-csrf'); expect(headers['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
    expect(JSON.parse(call[1]!.body as string)).toMatchObject({ decision: 'RETURN', expectedVersion: 7, contentHash: 'A'.repeat(64) })
  })
  it('surfaces a version conflict with a reload action instead of retrying silently', async () => {
    const fetch = transport(409), user = await open()
    await user.type(screen.getByLabelText('Reason (at least 10 characters)'), 'FICTIONAL review against SMS')
    await user.click(screen.getByRole('button', { name: 'Approve (human review record)' }))
    expect(await screen.findByText(/changed elsewhere/)).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Reload' })).toBeTruthy()
    expect(fetch.mock.calls.filter(([u, i]) => String(u).includes('/review') && i?.method === 'POST')).toHaveLength(1)
  })
  it('chooses people by role and records by name, and names the refused link without losing the form', async () => {
    const crew = '00000000-0000-4000-8000-00000000c106', job = '00000000-0000-4000-8000-00000000c107', token = `tug-job:${job}@4`, sent: Record<string, unknown>[] = []
    const base = transport(), draft = riskAssessmentFixture({ state: 'DRAFT', canEdit: true, canReview: false, links: [{ kind: 'TugJob', id: job, revision: 4, currency: 'STALE' }], blockers: ['link_tug_job'],
      content: { ...riskAssessmentFixture().content, participants: [{ actorId: riskActor, role: 'PREPARER' }] } })
    vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
      const at = new URL(url, 'https://synthetic.invalid')
      if (init?.method === 'PUT') { sent.push(JSON.parse(String(init.body)) as Record<string, unknown>); return json({ code: 'linked_resource_unavailable', missing: ['tug_job'], correlationId: 'x' }, 400) }
      if (at.pathname.endsWith('/people')) return json([{ id: riskActor, roles: ['master'], canOwn: true }, { id: crew, roles: ['dpa-hseq'], canOwn: true }, { id: job, roles: ['finance'], canOwn: false }])
      if (at.pathname.endsWith('record-references/labels')) return json({ vesselId: riskVessel, kind: 'Risk', items: [{ field: 'tug_job', token, state: 'CHANGED', label: 'FICTIONAL-JOB-1' }] })
      if (at.pathname.endsWith('record-references/options')) return json({ vesselId: riskVessel, kind: 'Risk', field: at.searchParams.get('field'), state: 'AVAILABLE', companyList: null, items: [], hasMore: false })
      return at.pathname.endsWith('/' + riskId) && !init?.method ? json(draft) : base(url, init)
    }))
    const user = await open(), main = screen.getByRole('main')
    await waitFor(() => expect(main).toHaveTextContent('FICTIONAL-JOB-1')); expect(main).not.toHaveTextContent(job); expect(main).not.toHaveTextContent(riskActor)
    expect(screen.getByTestId('risk-participants')).toHaveTextContent('Preparer: Master'); expect(main).toHaveTextContent('Tug job: This record can no longer be used')
    await user.click(screen.getByRole('button', { name: 'Edit' })); await user.click(await screen.findByRole('button', { name: 'Add: Participants' }))
    const row = screen.getByRole('group', { name: 'Participants 2' }), person = within(row).getByLabelText(/^Person/)
    expect(person).not.toHaveAttribute('aria-invalid', 'true'); await user.click(screen.getByRole('button', { name: 'Save draft' }))
    expect(sent).toHaveLength(0); expect(person).toHaveAttribute('aria-invalid', 'true'); expect(within(person).getAllByRole('option')).toHaveLength(3) // nobody who cannot acknowledge
    await user.selectOptions(person, crew); await user.click(screen.getByRole('button', { name: 'Save draft' }))
    expect(await screen.findByText(/^Tug job: /)).toBeInTheDocument(); expect(screen.getByRole('group', { name: 'Participants 2' })).toBeInTheDocument()
    expect(sent[0]).toMatchObject({ expectedVersion: 7, links: [{ kind: 'TugJob', id: job }], content: { participants: [{ actorId: riskActor, role: 'PREPARER' }, { actorId: crew, role: 'PARTICIPANT' }] } })
  })
  it('sends a new assessment from a template although the hidden stop-work fields would be refused without one (DESIGN-06 QA L2)', async () => {
    history.replaceState(null, '', `/app/risk-assessment/${riskVessel}?new=1`)
    const template = '00000000-0000-4000-8000-00000000c201', posts: Record<string, unknown>[] = [], base = transport()
    vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
      const at = new URL(url, 'https://synthetic.invalid')
      if (at.pathname.endsWith('/risk-templates/applicable')) return json({ vesselId: riskVessel, items: [{ templateId: template, templateCode: 'FICTIONAL-TPL', revision: 2, title: 'FICTIONAL mooring',
        workType: null, effectiveFrom: '2026-11-01T00:00:00Z', hash: 'synthetic', hazardCount: 1, qualification: 'UserDeclaredUnverified' }] })
      if (init?.method === 'POST' && at.pathname === '/api/v1/hse/risk-assessments') { posts.push(JSON.parse(String(init.body)) as Record<string, unknown>); return json({ code: 'permission_denied', correlationId: 'x' }, 403) }
      return base(url, init)
    }))
    render(<RiskAssessmentWorkspace />); const user = userEvent.setup()
    await user.selectOptions(screen.getByRole('combobox', { name: /^(Dil seçin|Choose language)$/ }), 'en')
    await user.type(await screen.findByLabelText(/^Assessment number/), 'FICTIONAL-RA-9')
    // No stop-work but conditions: refused on a form without a template.
    await user.selectOptions(screen.getByLabelText('Stop-work required'), 'no'); await user.type(screen.getByLabelText(/^Stop-work conditions/), 'FICTIONAL wind above limit')
    await user.click(screen.getByRole('button', { name: 'Start from a published template (copy only)' }))
    await user.selectOptions(await screen.findByRole('combobox', { name: 'Start from a published template (copy only)' }), `${template}:2`)
    expect(screen.queryByLabelText('Stop-work required')).toBeNull()
    await user.click(screen.getByRole('button', { name: /^(Save draft|Save)$/ }))
    await waitFor(() => expect(posts).toHaveLength(1))
    expect(posts[0]).toMatchObject({ assessmentNo: 'FICTIONAL-RA-9', content: null, templateId: template, templateRevision: 2 })
  })
  it('shows the answer of every participant of an approved assessment', async () => {
    const other = '00000000-0000-4000-8000-00000000c106'; const base = transport()
    vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => new URL(url, 'https://synthetic.invalid').pathname.endsWith('/' + riskId) ? json(riskAssessmentFixture({ state: 'APPROVED', canReview: false, approvedRevision: 2, acknowledgementState: 'PENDING', blockers: [],
      content: { ...riskAssessmentFixture().content, participants: [{ actorId: riskActor, role: 'ASSESSOR' }, { actorId: other, role: 'PARTICIPANT' }] }, acknowledgements: [{ actorId: riskActor, revision: 2, choice: 'ACK', reason: null, recordedAt: '2026-11-20T00:00:00Z' }, { actorId: other, revision: 1, choice: 'ACK', reason: null, recordedAt: '2026-11-19T00:00:00Z' }] })) : base(url, init)))
    await open(); const rows = within(screen.getByTestId('risk-participants')).getAllByRole('listitem')
    expect(rows[0]).toHaveTextContent(/^Assessor: .* · Acknowledged$/); expect(rows[1]).toHaveTextContent(/Not yet acknowledged$/) // an answer on an older revision does not count
  })
})
