import { requestWorkspaceRevalidation } from './use-workspace-revalidation'
import { act, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { DailyReportWorkspace } from './DailyReportWorkspace'
import { dailyActor, dailyCapsFixture, dailyId, dailyPageFixture, dailyRecordFixture, dailyVessel } from './daily-test-fixtures'
import { dailyRoutes, dailySourceVersion, type DailyCapabilities, type DailyRecord } from './daily-operations-api'
import type { DailyKind } from './daily-report-fields'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const identity = (actor = dailyActor) => ({ authenticated: true, setupRequired: false, canRead: true, canReadCompanies: false, canCreate: false, canSearch: false, csrfToken: 'synthetic-daily-csrf', actorId: actor, tenantId: dailyVessel, tenantName: 'Synthetic workspace' })
function transport(kind: DailyKind, options: { writable?: boolean; row?: boolean; user?: () => Promise<Response>; write?: (init: RequestInit) => Promise<Response>; caps?: DailyCapabilities; references?: (url: string) => Response } = {}) {
  const route = dailyRoutes[kind].api, saved = new Map<string, DailyRecord>()
  const fetch = vi.fn(async (url: string, init?: RequestInit) => {
    if (url.endsWith('/auth/session')) return options.user ? options.user() : json(identity())
    if (init?.method === 'POST' || init?.method === 'PUT') {
      if (options.write) { const result = await options.write(init); if (result.ok) { const row = await result.clone().json() as DailyRecord; saved.set(row.id, row) } return result }
      const body = JSON.parse(init.body as string), row = dailyRecordFixture(kind)
      const written = { ...row, id: body.id, revision: 2, version: 18, fields: { ...row.fields, ...body.fields } }; saved.set(written.id, written); return json(written)
    }
    const selected = [...saved.values()].find(row => url.includes(`/${route}/${row.id}`))
    if (selected && url.includes('/history?')) return json({ items: [selected], offset: 0, limit: 25, hasMore: false })
    if (selected && url.includes('/review-capabilities?')) return json({ recordId: selected.id, vesselId: dailyVessel, kind, recordRevision: selected.revision, recordVersion: selected.version, reviewVersion: 0, canRecord: false, authorities: [], blockers: ['HUMAN_REVIEW_AUTHORITY_UNAVAILABLE'], sourceVersion: dailySourceVersion })
    if (selected && url.includes('/reviews?')) return json({ items: [], offset: 0, limit: 25, hasMore: false })
    if (selected && !url.includes('/offline')) return json(selected)
    if (url.includes('/record-references/options?')) return options.references ? options.references(url) : json({}, 403)
    if (url.includes(`/${route}/fleet`)) return json({ items: [], truncated: false, canWrite: options.writable !== false, fleet: [{ id: dailyVessel, code: 'FICT-A', name: 'FICTIONAL SHIP A', kind: 'Ship', canWrite: options.writable !== false, status: 'Active' }], coverage: [] })
    if (url.includes(`/${route}/capabilities?`)) return json(options.caps ?? dailyCapsFixture(kind, options.writable !== false))
    if (url.includes(`/${route}/${dailyId}/review-capabilities?`)) return json({ recordId: dailyId, vesselId: dailyVessel, kind, recordRevision: 1, recordVersion: 17, reviewVersion: 0, canRecord: false, authorities: [], blockers: ['HUMAN_REVIEW_AUTHORITY_UNAVAILABLE'], sourceVersion: dailySourceVersion })
    if (url.includes(`/${route}/${dailyId}/reviews?`)) return json({ items: [], offset: 0, limit: 25, hasMore: false })
    if (url.includes(`/${route}/${dailyId}/history?`)) return json({ items: [dailyRecordFixture(kind)], offset: 0, limit: 25, hasMore: false })
    if (url.includes(`/${route}/${dailyId}?`)) return json(dailyRecordFixture(kind))
    if (url.includes(`/${route}?`)) return json({ ...dailyPageFixture(kind, options.row ? [dailyRecordFixture(kind)] : []), canWrite: options.writable !== false })
    if (url.endsWith('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    return json({}, 403)
  })
  vi.stubGlobal('fetch', fetch); return fetch
}
async function english() { await userEvent.setup().selectOptions(screen.getByRole('combobox', { name: /^(Dil seçin|Choose language)$/ }), 'en'); await waitFor(() => expect(screen.getByRole('combobox', { name: 'Choose language' })).toHaveValue('en')) }
async function newDraft() { await waitFor(() => expect(screen.getByRole('button', { name: 'New' })).toBeEnabled()); await userEvent.setup().click(screen.getByRole('button', { name: 'New' })); return screen.findByRole('form', { name: 'Daily declaration form' }) }
beforeEach(() => { window.history.replaceState(null, '', `/app/noon-report/${dailyVessel}`); vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true) })
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })
describe('T-OPS2 daily source interactions (authored; execution deferred)', () => {
  it('opens the vessel list with its safety statement and reads it again on Refresh', async () => {
    const fetch = transport('Noon'); render(<DailyReportWorkspace />); await english()
    // UAT-QA-031: the statement is in the closed About note of the list, not a visible note.
    expect((await screen.findByText(/never shows a report as approved or ready/)).closest('[data-slot="about-note"]')).not.toBeNull()
    const lists = () => fetch.mock.calls.filter(([url]) => String(url).includes('/noon-reports/fleet')).length
    await waitFor(() => expect(lists()).toBeGreaterThan(0)); const before = lists()
    await userEvent.setup().click(screen.getByRole('button', { name: 'Refresh' })); await waitFor(() => expect(lists()).toBeGreaterThan(before))
  })
  it('saves incomplete declarations with lexical zero/precision and no source-owned review payload', async () => {
    const fetch = transport('Noon'), user = userEvent.setup(); render(<DailyReportWorkspace />); await english(); const form = await newDraft()
    expect(fetch.mock.calls.filter(([, init]) => init?.method)).toHaveLength(0)
        await user.type(within(form).getByLabelText('Average speed (kn)'), '0')
        await user.type(within(form).getByLabelText('Latitude'), '-12.123456789012345678901234567890123456')
    await user.click(within(form).getByLabelText('ROB summary — Unknown'))
    expect(within(form).getByLabelText('Voyage reference')).toBeDisabled()
    await user.click(within(form).getByRole('button', { name: 'Save draft' }))
    await screen.findByText('Draft saved. Human review and operational approval remain separate.')
    const call = fetch.mock.calls.find(([, init]) => init?.method === 'POST')!, body = JSON.parse(call[1]!.body as string)
    expect(body.fields.avg_speed_kn).toEqual({ state: 'Known', value: '0' })
    expect(body.fields.position_lat.value).toBe('-12.123456789012345678901234567890123456')
    expect(body.fields.rob_summary).toEqual({ state: 'Unknown', value: null }); expect(body.fields.fuel_summary).toEqual({ state: 'Missing', value: null })
    expect(body.fields).not.toHaveProperty('master_review'); expect(body.fields).not.toHaveProperty('vessel_id')
    expect(call[1]).toMatchObject({ credentials: 'same-origin', headers: { 'X-CSRF-TOKEN': 'synthetic-daily-csrf', 'Idempotency-Key': expect.any(String) } })
  })
  it('retains an uncertain command and freezes fields until exact retry confirms the original attempt', async () => {
    let writes = 0
    const fetch = transport('Noon', { write: async init => { if (++writes === 1) throw new TypeError('lost response'); const body = JSON.parse(init.body as string), row = dailyRecordFixture('Noon'); return json({ ...row, id: body.id, fields: { ...row.fields, ...body.fields } }) } })
    const user = userEvent.setup(); render(<DailyReportWorkspace />); await english(); const form = await newDraft()
    await user.type(within(form).getByLabelText('Weather / sea summary'), 'Synthetic retained weather')
    await user.click(within(form).getByRole('button', { name: 'Save draft' }))
    await screen.findByText(/Save outcome unknown/)
    expect(within(form).getByLabelText('Weather / sea summary')).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Back to list' })).toBeDisabled()
    await user.click(within(form).getByRole('button', { name: 'Retry exact saved command' }))
    await screen.findByText('Draft saved. Human review and operational approval remain separate.')
    const calls = fetch.mock.calls.filter(([, init]) => init?.method === 'POST')
    expect(calls).toHaveLength(2); expect(calls[0][1]?.body).toBe(calls[1][1]?.body); expect(calls[0][1]?.headers).toEqual(calls[1][1]?.headers)
  })
  it('keeps the original unknown receipt identity/key/body after a later permission denial', async () => {
    let writes = 0
    const fetch = transport('Noon', { write: async init => {
      writes++
      if (writes === 1) return json({ code: 'command_outcome_withheld' }, 503)
      if (writes === 2) return json({ code: 'permission_denied' }, 403)
      const body = JSON.parse(init.body as string), row = dailyRecordFixture('Noon')
      return json({ ...row, id: body.id, fields: { ...row.fields, ...body.fields } })
    } })
    const user = userEvent.setup(); render(<DailyReportWorkspace />); await english(); await newDraft()
    await user.click(screen.getByRole('button', { name: 'Save draft' })); await screen.findByText(/Save outcome unknown/)
    await user.click(screen.getByRole('button', { name: 'Retry exact saved command' }))
    await waitFor(() => expect(fetch.mock.calls.filter(([, init]) => init?.method === 'POST')).toHaveLength(2))
    const retry = await screen.findByRole('button', { name: 'Retry exact saved command' }); await waitFor(() => expect(retry).toBeEnabled())
    expect(screen.getByRole('button', { name: 'Back to list' })).toBeDisabled()
    await user.click(retry); await screen.findByText('Draft saved. Human review and operational approval remain separate.')
    const calls = fetch.mock.calls.filter(([, init]) => init?.method === 'POST')
    expect(calls).toHaveLength(3)
    expect(calls.every(call => call[1]?.body === calls[0][1]?.body)).toBe(true)
    expect(calls.every(call => JSON.stringify(call[1]?.headers) === JSON.stringify(calls[0][1]?.headers))).toBe(true)
  })
  it('confirms keep/discard exactly once for an internal back action and retains beforeunload protection', async () => {
    transport('Noon'); const user = userEvent.setup(); render(<DailyReportWorkspace />); await english(); const form = await newDraft()
    await user.selectOptions(within(form).getByLabelText('Current activity'), 'At Sea')
    await user.click(screen.getByRole('button', { name: 'Back to list' }))
    await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Keep editing' }))
    expect(within(form).getByLabelText('Current activity')).toHaveValue('At Sea')
    const unload = new Event('beforeunload', { cancelable: true }); window.dispatchEvent(unload); expect(unload.defaultPrevented).toBe(true)
    await user.click(screen.getByRole('button', { name: 'Back to list' }))
    await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Discard draft' }))
    await waitFor(() => expect(screen.getByRole('button', { name: 'New' })).toBeEnabled())
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument(); expect(screen.queryByRole('form')).not.toBeInTheDocument()
  })
  it.each(['Deck', 'Engine'] as const)('uses the server-gated %s schema, readonly state and immutable history', async kind => {
    history.replaceState(null, '', `/app/${dailyRoutes[kind].app}/${dailyVessel}?id=${dailyId}&edit=1`)
    transport(kind, { writable: false }); render(<DailyReportWorkspace />); await english()
    await screen.findByText('Read-only access. Editing and saving are not granted.')
    expect(screen.getByLabelText('Log date')).toBeDisabled(); expect(screen.queryByRole('button', { name: 'Save draft' })).not.toBeInTheDocument()
    expect(screen.getByRole('region', { name: 'Daily immutable history' })).toBeVisible()
    expect(await screen.findByText('No current source-authorized human appointment is available for this record.')).toBeVisible()
    expect(screen.queryByRole('button', { name: 'Record review entry' })).not.toBeInTheDocument()
    expect(screen.getByRole('region', { name: 'Encrypted daily capture' })).toHaveTextContent('Only explicitly classified fields can be captured')
    expect(screen.queryByText('Ready', { exact: true })).not.toBeInTheDocument()
  })
  it('withdraws private inputs during a delayed identity change and never transfers an uncertain body to the new actor', async () => {
    let actor = dailyActor, deferredSession: ((value: Response) => void) | undefined, delay = false
    const fetch = transport('Noon', { user: async () => delay ? new Promise<Response>(resolve => { deferredSession = resolve }) : json(identity(actor)), write: async () => { throw new TypeError('unknown original result') } })
    const user = userEvent.setup(); render(<DailyReportWorkspace />); await english(); const form = await newDraft()
    await user.type(within(form).getByLabelText('Weather / sea summary'), 'PRIVATE original identity draft')
    await user.click(within(form).getByRole('button', { name: 'Save draft' })); await screen.findByText(/Save outcome unknown/)
    delay = true; act(() => { requestWorkspaceRevalidation() })
    await waitFor(() => expect(deferredSession).toBeDefined())
    expect(screen.queryByDisplayValue('PRIVATE original identity draft')).not.toBeInTheDocument()
    actor = dailyId; delay = false; await act(async () => { deferredSession!(json(identity(actor))) })
    expect(await screen.findByText(/Retained inputs belong to another verified identity/)).toBeVisible()
    expect(screen.queryByRole('button', { name: 'Retry exact saved command' })).not.toBeInTheDocument()
    expect(fetch.mock.calls.filter(([, init]) => init?.method === 'POST')).toHaveLength(1)
    actor = dailyActor; act(() => { requestWorkspaceRevalidation() })
    expect(await screen.findByDisplayValue('PRIVATE original identity draft')).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Retry exact saved command' })).toBeEnabled()
    expect(fetch.mock.calls.filter(([, init]) => init?.method === 'POST')).toHaveLength(1)
  })
  it('DEV-098: picks the officer of watch only from server-issued owning assignment pins, never typed text', async () => {
    window.history.replaceState(null, '', `/app/deck-daily-log/${dailyVessel}`)
    const caps = dailyCapsFixture('Deck'), token = `crew-assignment:${dailyActor}@4`
    caps.schema = caps.schema.map(field => field.key === 'officer_of_watch' ? { ...field, referenceUnavailable: false } : field)
    const fetch = transport('Deck', { caps, references: url => json({ vesselId: dailyVessel, kind: 'Deck', field: new URL(url, 'http://x').searchParams.get('field'), state: 'AVAILABLE', companyList: null, items: [{ token, source: 'crew-assignment', id: dailyActor, revision: 4, label: 'FICTIONAL-2O · Second Officer', qualification: 'DECLARED_ASSIGNMENT_NO_QUALIFICATION_DECISION' }], hasMore: false }) })
    const user = userEvent.setup(); render(<DailyReportWorkspace />); await english(); const form = await newDraft()
        await user.type(within(form).getByLabelText('Log date'), '2026-10-30')
    expect(within(form).getByLabelText('Evidence reference')).toBeDisabled()
    expect(fetch.mock.calls.some(([url]) => String(url).includes('field=officer_of_watch'))).toBe(false)
    await user.click(within(form).getByLabelText('Officer of watch reference'))
    // Candidates are requested for the back-dated log's own date, not today.
    await waitFor(() => expect(fetch.mock.calls.some(([url]) => String(url).includes('field=officer_of_watch&date=2026-10-30'))).toBe(true))
    const picker = within(form).getByLabelText('Officer of watch reference')
    await within(form).findByRole('option', { name: 'FICTIONAL-2O · Second Officer' })
    expect(picker.tagName).toBe('SELECT')
    await user.selectOptions(picker, token)
    await user.click(within(form).getByRole('button', { name: 'Save draft' }))
    await screen.findByText('Draft saved. Human review and operational approval remain separate.')
    const body = JSON.parse(fetch.mock.calls.find(([, init]) => init?.method === 'POST')![1]!.body as string)
    expect(body.fields.officer_of_watch).toEqual({ state: 'Known', value: token })
    expect(body.fields.log_date).toEqual({ state: 'Known', value: '2026-10-30' })
  })
  it('DEV-098: offers nothing and says why when the person may not read the owning source', async () => {
    window.history.replaceState(null, '', `/app/deck-daily-log/${dailyVessel}`)
    const caps = dailyCapsFixture('Deck')
    caps.schema = caps.schema.map(field => field.key === 'officer_of_watch' ? { ...field, referenceUnavailable: false } : field)
    const fetch = transport('Deck', { caps, references: () => json({ vesselId: dailyVessel, kind: 'Deck', field: 'officer_of_watch', state: 'ACCESS_REQUIRED', companyList: null, items: [], hasMore: false }) })
    render(<DailyReportWorkspace />); await english(); const form = await newDraft()
        await userEvent.click(within(form).getByLabelText('Officer of watch reference'))
    expect(await within(form).findByText('You may not read the records this field links to.')).toBeInTheDocument()
    expect(within(within(form).getByLabelText('Officer of watch reference')).getAllByRole('option')).toHaveLength(1); expect(fetch.mock.calls.filter(([, init]) => init?.method)).toHaveLength(0)
  })
  it('does not convert failure or offline state into an empty healthy record set', async () => {
    const fetch = transport('Noon'); render(<DailyReportWorkspace />); await english(); await newDraft()
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(false); act(() => { window.dispatchEvent(new Event('offline')) })
    await screen.findByText(/Current daily sources unavailable while offline or hidden/)
    expect(screen.queryByRole('form')).not.toBeInTheDocument()
    expect(fetch.mock.calls.filter(([, init]) => init?.method)).toHaveLength(0)
    expect(screen.queryByText(/No authorized daily drafts/)).not.toBeInTheDocument()
  })
})
it('names the linked record that the server refused and keeps the draft', async () => {
  transport('Noon', { write: async () => json({ code: 'linked_resource_unavailable', errors: { voyage_id: ['linked_resource_unavailable'] } }, 400) }); const user = userEvent.setup(); render(<DailyReportWorkspace />); await english(); const form = await newDraft()
  await user.click(within(form).getByLabelText('ROB summary — Unknown')); await user.click(within(form).getByRole('button', { name: 'Save draft' }))
  expect(await screen.findByText(/^Voyage reference: The linked record is not available to you/)).toBeInTheDocument(); expect(within(form).getByLabelText('ROB summary — Unknown')).toBeChecked()
})
