import { requestWorkspaceRevalidation } from './use-workspace-revalidation'
import { act, configure, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { CertificateWorkspace } from './CertificateWorkspace'
import { certificateActor, certificateAssignment, certificateCapsFixture, certificateFixture, certificatePageFixture, certificateRowFixture, certificateVessel, renewalCapsFixture } from './certificate-test-fixtures'
import type { CertificateDto } from './certificates-api'
import { rowCommands } from './grid-test-helpers'
// Measured alone on 20.12.2026 with --maxWorkers=2: the slowest test takes 2.0 s (6.3 s for the file); a first findBy waits up to about 1.5 s for its record.
// Under the full suite both run two to three times slower, so the waits and the test limit get room here. Nothing is skipped.
configure({ asyncUtilTimeout: 5000 }); vi.setConfig({ testTimeout: 15000 })
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status })
function transport() {
  const state = { actor: certificateActor, writable: true, writeStatus: 200, crew: false, readBarrier: null as Promise<void> | null, loseReceiptSession: false, sessionDenied: false, renewal: false }
  const records = new Map<string, CertificateDto>([[certificateFixture().id, certificateFixture()]])
  const fetch = vi.fn(async (url: string, init?: RequestInit) => {
    if (url.endsWith('/auth/session')) return state.sessionDenied ? json({}, 403) : json({ authenticated: true, canRead: true, canReadCompanies: false, canCreate: false, canSearch: false, actorId: state.actor, tenantId: certificateVessel, csrfToken: 'synthetic-certificate-csrf' })
    if (init?.method === 'POST' || init?.method === 'PUT') {
      if (state.writeStatus !== 200) return json({ code: 'command_outcome_withheld' }, state.writeStatus)
      const body = JSON.parse(init.body as string), actual = { ...certificateFixture(), id: body.id, content: body.content, version: 20, revision: 2, href: '/app/certificate-command-center/' + certificateVessel + '?id=' + body.id }
      records.set(actual.id, actual)
      if (state.loseReceiptSession) state.sessionDenied = true
      return json({ ...actual, currentRevision: false, canEdit: false })
    }
    if (url.includes('renewal-workflow/capabilities?')) return state.renewal ? json(renewalCapsFixture()) : json({}, 403)
    if (url.includes('/certificate-command-center/capabilities?')) return json({ ...certificateCapsFixture(), canWriteVessel: state.writable, canReadCrew: state.crew, crewPurpose: state.crew ? 'synthetic-certificate-purpose' : null, scopes: state.crew ? ['Vessel', 'Crew', 'All'] : ['Vessel'] })
    if (url.includes('/certificate-command-center/fleet')) return json({ items: [certificateRowFixture(), { ...certificateRowFixture(), id: certificateAssignment, documentName: 'Replaced declaration', state: 'SUPERSEDED', canEdit: false, canRenew: false }], truncated: false, canWrite: state.writable, coverage: [],
      fleet: [{ id: certificateVessel, code: 'SYN-1', name: 'Synthetic vessel', kind: 'Ship', canWrite: state.writable, status: 'Active' }] })
    if (url.includes('/certificate-command-center?')) {
      const query = new URL(url, 'https://synthetic.invalid').searchParams
      if (query.get('scope') === 'Crew') {
        const row = certificateFixture()
        const crew = { ...row, scope: 'Crew', assignmentId: certificateAssignment, personId: '10000000-0000-4000-8000-000000000077', content: { ...row.content, documentName: null, metadata: { ...row.content.metadata, declaration: { ...row.content.metadata.declaration, certificateNumber: 'SYN-CREW-DECL' } } }, savedAt: null, hash: null, canEdit: false, href: '/app/crew-roster/' + certificateVessel + '/crew-profile/' + certificateAssignment }
        return json({ ...certificatePageFixture(), items: [crew], scope: 'Crew', crewCoverage: 'AVAILABLE' })
      }
      return json(certificatePageFixture([...records.values()]))
    }
    if (url.endsWith('/files?offset=0')) return json({ items: [], offset: 0, hasMore: false, available: true, canWrite: false, maxBytes: 1048576, allowedTypes: ['application/pdf'] })
    const row = [...records.values()].find(record => url.includes('/certificates/' + record.id))
    if (row && url.includes('/history?')) return json({ items: [{ ...row, canEdit: false }], offset: 0, limit: 25, hasMore: false })
    if (row) { await state.readBarrier; return json({ ...row, canEdit: state.writable }) }
    if (url.endsWith('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    return json({}, 403)
  })
  vi.stubGlobal('fetch', fetch); return { state, fetch }
}
beforeEach(() => { history.replaceState(null, '', '/app/certificate-command-center/' + certificateVessel); vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true) })
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })
async function english() { await userEvent.setup().selectOptions(screen.getByRole('combobox', { name: /^(Dil seçin|Choose language)$/ }), 'en'); await waitFor(() => expect(screen.getByRole('combobox', { name: 'Choose language' })).toHaveValue('en')) }
describe('T-S6-001 source-owned center interactions (authored; not executed)', () => {
  it('saves an incomplete owning declaration with exact planning text and rereads current head after immutable receipt', async () => {
    const { fetch } = transport(), user = userEvent.setup(); render(<CertificateWorkspace />); await english()
    await user.click(await screen.findByRole('button', { name: 'New' }))
    await user.type(screen.getByLabelText('Declared issuer'), 'Synthetic unverified issuer')
    await user.type(screen.getByLabelText('Declared renewal lead days'), '9007199254740993.123456789')
    expect(fetch.mock.calls.filter(([, init]) => init?.method)).toHaveLength(0)
    await user.click(screen.getByRole('button', { name: 'Save draft' }))
    await screen.findByText(/Draft outcome recorded/)
    const call = fetch.mock.calls.find(([, init]) => init?.method === 'POST')!, body = JSON.parse(call[1]!.body as string)
    expect(body).toMatchObject({ expectedVersion: 0, reasonCode: 'INITIAL_AUTHORING', content: { metadata: { renewalLeadDaysNumeric: '9007199254740993.123456789', stcwReference: null, declaration: { issuer: 'Synthetic unverified issuer', issueDate: null, expiryDate: null } }, document: null } })
    await waitFor(() => expect(fetch.mock.calls.some(([url]) => url.endsWith('/certificates/' + body.id))).toBe(true))
    expect(call[1]).toMatchObject({ credentials: 'same-origin', headers: { 'X-CSRF-TOKEN': 'synthetic-certificate-csrf', 'Idempotency-Key': expect.any(String) } })
  })
  it('keeps an ordinary command protected when its receipt arrives before session access is denied', async () => {
    const { state, fetch } = transport(); state.loseReceiptSession = true
    const user = userEvent.setup(); render(<CertificateWorkspace />); await english()
    await user.click(await screen.findByRole('button', { name: 'New' }))
    await user.type(screen.getByLabelText('Certificate number'), 'PRIVATE confirmed transport')
    await user.click(screen.getByRole('button', { name: 'Save draft' }))
    await screen.findByText(/Certificate source or access unavailable/)
    // A command whose outcome is unknown is never left: the way back stays closed until the same command is answered.
    expect(screen.queryByRole('link', { name: /Back to list/ })).not.toBeInTheDocument()
    const unload = new Event('beforeunload', { cancelable: true }); window.dispatchEvent(unload)
    expect(unload.defaultPrevented).toBe(true)
    const first = fetch.mock.calls.find(([, init]) => init?.method === 'POST')![1]!
    state.loseReceiptSession = false; state.sessionDenied = false
    await user.click(screen.getByRole('button', { name: 'Retry source read' }))
    await user.click(await screen.findByRole('button', { name: 'Retry exact certificate command' }))
    await screen.findByText(/Draft outcome recorded/)
    const writes = fetch.mock.calls.filter(([, init]) => init?.method === 'POST')
    expect(writes).toHaveLength(2)
    expect(writes[1][1]!.body).toBe(first.body); expect(writes[1][1]!.headers).toEqual(first.headers)
  })
  it('protects dirty cancel/keep navigation and beforeunload without clearing a declaration', async () => {
    transport(); const user = userEvent.setup(); render(<CertificateWorkspace />); await english()
    await user.click(await screen.findByRole('button', { name: 'New' }))
    await user.type(screen.getByLabelText('Certificate number'), 'PRIVATE local declaration')
    await user.click(screen.getByRole('link', { name: /Back to list/ }))
    await user.click(screen.getByRole('button', { name: 'Keep editing' }))
    expect(screen.getByLabelText('Certificate number')).toHaveValue('PRIVATE local declaration')
    const unload = new Event('beforeunload', { cancelable: true }); window.dispatchEvent(unload); expect(unload.defaultPrevented).toBe(true)
  })
  it('hides private retained fields and prevents unknown command transfer after a live identity change', async () => {
    const { state, fetch } = transport(); state.writeStatus = 503
    const user = userEvent.setup(); render(<CertificateWorkspace />); await english()
    await user.click(await screen.findByRole('button', { name: 'New' }))
    await user.type(screen.getByLabelText('Certificate number'), 'PRIVATE retained unknown body')
    await user.click(screen.getByRole('button', { name: 'Save draft' }))
    await screen.findByText(/Outcome unknown/)
    expect(screen.getByLabelText('Certificate number')).toBeDisabled()
    state.actor = certificateAssignment; act(() => { requestWorkspaceRevalidation() })
    await screen.findByText(/Retained inputs belong to another verified identity/)
    expect(screen.queryByDisplayValue('PRIVATE retained unknown body')).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Retry exact certificate command' })).not.toBeInTheDocument()
    expect(fetch.mock.calls.filter(([, init]) => init?.method === 'POST')).toHaveLength(1)
  })
  it('rejects a delayed source response when the identity changes before the projection is published', async () => {
    history.replaceState(null, '', '/app/certificate-command-center/' + certificateVessel + '?id=' + certificateFixture().id + '&mode=edit')
    const { state, fetch } = transport()
    let release = () => {}
    state.readBarrier = new Promise<void>(resolve => { release = resolve })
    render(<CertificateWorkspace />); await english()
    await waitFor(() => expect(fetch.mock.calls.some(([url]) => url.endsWith('/certificates/' + certificateFixture().id))).toBe(true))
    state.actor = certificateAssignment
    await act(async () => release())
    await screen.findByText(/Certificate source or access unavailable/)
    expect(screen.queryByLabelText('Certificate number')).not.toBeInTheDocument()
    expect(screen.queryByDisplayValue('Synthetic certificate declaration')).not.toBeInTheDocument()
  })
  it('uses only current purpose capability for protected crew scope and never fetches a broad person record', async () => {
    const { state, fetch } = transport(); state.crew = true
    const user = userEvent.setup(); render(<CertificateWorkspace />); await english()
    await user.selectOptions(await screen.findByLabelText('Certificate scope'), 'Crew')
    expect((await screen.findAllByText('SYN-CREW-DECL'))[0]).toBeVisible()
    expect(fetch.mock.calls.some(([url]) => url.includes('scope=Crew') && url.includes('purpose=synthetic-certificate-purpose'))).toBe(true)
    expect(fetch.mock.calls.some(([url]) => /\/people|\/persons|personId=/.test(url))).toBe(false)
    expect(screen.queryByText('10000000-0000-4000-8000-000000000077')).not.toBeInTheDocument()
  })
  it('opens on the standard grid, keeps a superseded certificate read only and shows a record without its form', async () => {
    const { fetch } = transport(), user = userEvent.setup(); history.replaceState(null, '', '/app/certificate-command-center'); render(<CertificateWorkspace />); await english()
    const grid = await screen.findByRole('region', { name: 'Certificate command center' })
    expect((await within(grid).findAllByText('SYN-1 · Synthetic vessel')).length).toBeGreaterThan(0)
    expect(fetch.mock.calls.some(([url]) => url.endsWith('/certificate-command-center/fleet'))).toBe(true)
    expect(await rowCommands(grid, 'Replaced declaration · SYN-1')).toEqual(['View'])
    expect(await rowCommands(grid, 'Synthetic certificate declaration · SYN-1')).toEqual(['View', 'Edit', 'Prepare renewal'])
    await user.dblClick(within(grid).getAllByText('Synthetic certificate declaration')[0])
    await waitFor(() => expect(window.location.search).toBe(`?id=${certificateFixture().id}&list=all`))
    await screen.findByRole('heading', { name: 'Synthetic certificate declaration' })
    expect(screen.queryByLabelText('Certificate number')).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Edit' }))
    await waitFor(() => expect(window.location.search).toBe(`?id=${certificateFixture().id}&mode=edit&list=all`))
    expect(await screen.findByLabelText('Certificate number')).toBeEnabled()
    await user.click(screen.getByRole('link', { name: /Back to list/ }))
    await waitFor(() => expect(window.location.pathname + window.location.search).toBe('/app/certificate-command-center'))
  })
  // UAT2 T19: "Prepare renewal" opens a renewal draft for the certificate (regression guard; the UAT report was not reproduced here).
  it('opens a renewal draft from the certificate with Prepare renewal', async () => {
    const { state } = transport(); state.renewal = true
    history.replaceState(null, '', '/app/certificate-command-center/' + certificateVessel + '?id=' + certificateFixture().id)
    const user = userEvent.setup(); render(<CertificateWorkspace />); await english()
    const prepare = await screen.findByRole('button', { name: 'Prepare renewal' })
    await waitFor(() => expect(prepare).toBeEnabled())
    await user.click(prepare)
    await waitFor(() => expect(window.location.pathname).toBe('/app/renewal-workflow/' + certificateVessel))
    expect(window.location.search).toBe('?certificateId=' + certificateFixture().id)
    expect(await screen.findByText('Renewal preparation draft')).toBeInTheDocument()
    expect(screen.getByText('Declared renewal due date')).toBeInTheDocument()
  })
})
