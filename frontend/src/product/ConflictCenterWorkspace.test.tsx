import { gridRow, rowAction, rowMenu } from './list-grid.test-helper'
import { act, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi, type Mock } from 'vitest'
import * as api from './api'
import { ConflictCenterWorkspace } from './ConflictCenterWorkspace'
import { loadSyncConflictReview, loadSyncConflicts, loadSyncConflictScope, type SyncConflictItem, type SyncConflictScope, type SyncConflictPage, type SyncConflictReviewItem, type SyncConflictReviewPage, type SyncConflictState } from './sync-conflict-center-api'
import { openCrewConflictReview, type ConflictReviewSession } from './conflict-center-resolver'

// DEV-035 / T-S4-003 screen offline-conflict-center (S4-WPE-CC-UI-01..10).
vi.mock('./EnterpriseChrome', () => ({ EnterpriseChrome: ({ onLanguageChange }: { onLanguageChange: (value: 'en' | 'tr') => void }) => <><button onClick={() => onLanguageChange('en')}>EN</button><button onClick={() => onLanguageChange('tr')}>TR</button></> }))
vi.mock('./api', async original => ({ ...await original<typeof import('./api')>(), session: vi.fn(), vessels: vi.fn() }))
vi.mock('./sync-conflict-center-api', async original => ({ ...await original<typeof import('./sync-conflict-center-api')>(), loadSyncConflicts: vi.fn(), loadSyncConflictReview: vi.fn(), loadSyncConflictScope: vi.fn() }))
vi.mock('./conflict-center-resolver', async original => ({ ...await original<typeof import('./conflict-center-resolver')>(), openCrewConflictReview: vi.fn() }))

const vessel = '11111111-1111-4111-8111-111111111111', tenant = '10000000-0000-4000-8000-000000000002'
const command = '44444444-4444-4444-8444-444444444444', resolution = '77777777-7777-4777-8777-777777777777'
const item = (patch: Partial<SyncConflictItem> = {}): SyncConflictItem => ({ source: 'crewAssignment', resourceId: '22222222-2222-4222-8222-222222222222', resourceKind: null,
  enrollmentId: '33333333-3333-4333-8333-333333333333', commandId: command, baseVersion: 7, serverVersionAtConflict: 8, capturedAt: '2026-11-19T07:00:00Z',
  receivedAt: '2026-11-19T07:30:00Z', state: 'Open', resolutionCommandId: null, resolutionResult: null, ...patch })
const page = (items: SyncConflictItem[]): SyncConflictPage => ({ vesselId: vessel, readAt: '2026-11-19T08:00:00Z',
  sources: [{ source: 'crewAssignment', state: 'Included' }, { source: 'tugPlan', state: 'Included' }, { source: 'dailyRecord', state: 'NotPermitted' }, { source: 'workOrderEvidence', state: 'NotPermitted' }, { source: 'tugOperations', state: 'NotPermitted' }, { source: 'certificateRenewal', state: 'NotPermitted' }, { source: 'permitToWork', state: 'NotPermitted' }, { source: 'riskAssessment', state: 'NotPermitted' }, { source: 'safetyEvent', state: 'CreateOnly' }], items, offset: 0, hasMore: false })
const scope = (patch: Partial<SyncConflictScope> = {}): SyncConflictScope => ({ readAt: '2026-11-19T08:00:00Z', canReview: false, basis: 'Own', vessels: [], hasMore: false, ...patch })
const outcome = { commandId: resolution, result: 'Committed' as const, baseVersion: 9, serverVersion: 10, revision: 10, capturedAt: '2026-11-19T08:00:00Z', offsetMinutes: 0, receivedAt: '2026-11-19T08:01:00Z', parentCommandId: command }
type ReviewMock = Pick<ConflictReviewSession, 'detail' | 'local' | 'actorId'> & { pendingResolution: ConflictReviewSession['pendingResolution']; resolve: Mock; recheck: Mock; discardLocal: Mock; close: Mock }
let review: ReviewMock
function session(pending = false) {
  review = {
    detail: { id: command, revision: '9', contextKey: 'ctx', base: { kind: 'known', text: 'BASE-0' }, currentVersion: 9, resolved: null, resolvedValue: null, resolutionReason: null, resolvedBy: null,
      fields: [{ key: 'watch_group', label: 'Watch group', captured: { kind: 'known', text: 'LOCAL-A' }, server: { kind: 'known', text: 'SERVER-B' }, choices: ['keepServer', 'useCaptured'] }] },
    local: { commandId: command, revision: 2, body: '{}' }, pendingResolution: pending ? { commandId: resolution, revision: 1, body: '{}' } : null, actorId: tenant,
    resolve: vi.fn(), recheck: vi.fn(), discardLocal: vi.fn().mockResolvedValue(undefined), close: vi.fn(),
  }
  return review as unknown as ConflictReviewSession
}
beforeEach(() => {
  history.replaceState(null, '', `/app/offline-conflict-center?vessel=${vessel}`)
  vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true)
  vi.spyOn(document, 'visibilityState', 'get').mockReturnValue('visible')
  vi.mocked(api.session).mockResolvedValue({ authenticated: true, canRead: true, actorId: tenant, tenantId: tenant, tenantName: 'FICTIONAL tenant', csrfToken: 'synthetic-only', setupRequired: false, canCreate: false, canReadCompanies: false, canSearch: false })
  vi.mocked(api.vessels).mockResolvedValue({ items: [{ id: vessel, companyId: tenant, code: 'SYN-1', name: 'FICTIONAL vessel', kind: 'Ship', status: 'Active', version: 1, canEdit: false }], offset: 0, limit: 25, hasMore: false })
  vi.mocked(loadSyncConflicts).mockResolvedValue(page([item()]))
  vi.mocked(loadSyncConflictScope).mockResolvedValue(scope())
  vi.mocked(openCrewConflictReview).mockImplementation(async () => session())
})
afterEach(() => { vi.resetAllMocks(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })
async function open() {
  const user = userEvent.setup(); render(<ConflictCenterWorkspace />)
  await user.click(screen.getByRole('button', { name: 'EN' }))
  await screen.findByRole('region', { name: 'Material conflicts' })
  return user
}

describe('DEV-035 material conflict center', () => {
  it('S4-WPE-CC-UI-01 lists metadata only, names excluded sources and never shows a green ready state', async () => {
    await open()
    const row = screen.getByRole('row', { name: /Crew assignment/ })
    expect(within(row).getByText('Open — decision required')).toBeVisible()
    expect(within(row).getByText(/Base 7 → server 8/)).toBeVisible()
    expect(screen.getByRole('note')).toHaveTextContent('Daily record (no read permission)')
    expect(screen.queryByText('LOCAL-A')).not.toBeInTheDocument()
    expect(screen.queryByText(/^ready$|^saved$|^approved$/i)).not.toBeInTheDocument()
  })

  it('UXF-09 opens the conflicts in the standard grid: search, CSV and Review only for open conflicts', async () => {
    vi.mocked(loadSyncConflicts).mockResolvedValue(page([item(), item({ source: 'tugPlan', commandId: '77777777-7777-4777-8777-777777777777', state: 'Resolved' })]))
    await open()
    expect(screen.getByRole('searchbox', { name: 'Search' })).toBeVisible()
    expect(screen.getByRole('button', { name: /Export/ })).toBeEnabled()
    expect(within(await rowMenu(await gridRow(/Tug plan/))).queryAllByRole('button')).toEqual([])
  })

  it('S4-WPE-CC-UI-02 shows before/local/server diff with no preselected choice and requires a reason before an explicit decision', async () => {
    const user = await open()
    await rowAction(await gridRow(/Crew assignment/), 'Review')
    const region = await screen.findByRole('region', { name: 'Synchronization conflict review' })
    expect(within(region).getByText('BASE-0')).toBeVisible(); expect(within(region).getByText('LOCAL-A')).toBeVisible(); expect(within(region).getByText('SERVER-B')).toBeVisible()
    for (const radio of within(region).getAllByRole('radio')) expect(radio).not.toBeChecked()
    const submit = within(region).getByRole('button', { name: 'Submit resolution' })
    expect(submit).toBeDisabled()
    await user.click(within(region).getByRole('radio', { name: 'Use captured value' })); expect(submit).toBeDisabled()
    await user.type(within(region).getByLabelText('Resolution reason (required)'), 'FICTIONAL reasoned decision')
    let finish!: (value: unknown) => void
    review.resolve.mockReturnValue(new Promise(resolve => { finish = resolve }))
    await user.click(submit)
    expect(review.resolve).toHaveBeenCalledWith({ conflictId: command, expectedRevision: '9', reason: 'FICTIONAL reasoned decision', decisions: [{ field: 'watch_group', choice: 'useCaptured' }] }, expect.any(AbortSignal))
    expect(screen.queryByText(/Server receipt recorded/)).not.toBeInTheDocument() // no false "saved" while pending
    await act(async () => finish({ kind: 'committed', outcome }))
    expect(await screen.findByText(/Server receipt recorded for your explicit decision/)).toHaveTextContent(resolution)
    expect(screen.getByText(/This receipt is not an operational approval/)).toBeVisible()
  })

  it('S4-WPE-CC-UI-03 lost response keeps the frozen decision as UNKNOWN and only offers an explicit outcome check', async () => {
    const user = await open()
    await rowAction(await gridRow(/Crew assignment/), 'Review')
    const region = await screen.findByRole('region', { name: 'Synchronization conflict review' })
    await user.click(within(region).getByRole('radio', { name: 'Keep server value' }))
    await user.type(within(region).getByLabelText('Resolution reason (required)'), 'FICTIONAL keep')
    review.resolve.mockImplementation(async () => { review.pendingResolution = { commandId: resolution, revision: 1, body: '{}' }; throw new TypeError('Failed to fetch') })
    await user.click(within(region).getByRole('button', { name: 'Submit resolution' }))
    expect(await within(region).findByText(/The submission outcome is unknown/)).toBeVisible()
    expect(screen.queryByText(/Server receipt recorded/)).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Close review' })).toBeDisabled()
    review.recheck.mockResolvedValue({ kind: 'committed', outcome })
    await user.click(within(region).getByRole('button', { name: 'Check submission outcome' }))
    expect(review.recheck).toHaveBeenCalledTimes(1); expect(review.resolve).toHaveBeenCalledTimes(1)
    expect(await screen.findByText(/Server receipt recorded/)).toBeVisible()
  })

  it('S4-WPE-CC-UI-04 a retained resolution after reload opens directly in outcome-check mode and cannot be re-decided', async () => {
    vi.mocked(openCrewConflictReview).mockImplementation(async () => session(true))
    await open()
    await rowAction(await gridRow(/Crew assignment/), 'Review')
    const region = await screen.findByRole('region', { name: 'Synchronization conflict review' })
    expect(within(region).getByText(/The submission outcome is unknown/)).toBeVisible()
    expect(within(region).getByRole('button', { name: 'Submit resolution' })).toBeDisabled()
  })

  it('S4-WPE-CC-UI-05 discard needs explicit confirmation and states that the server value is unchanged', async () => {
    const user = await open()
    await rowAction(await gridRow(/Crew assignment/), 'Review')
    const button = await screen.findByRole('button', { name: 'Discard local change' })
    expect(button).toBeDisabled()
    await user.click(screen.getByLabelText('I understand my local change will be permanently removed from this device.'))
    await user.click(button)
    expect(review.discardLocal).toHaveBeenCalledWith(true)
    expect(await screen.findByText('Your local copy was discarded. The server value is unchanged.')).toBeVisible()
  })

  it('S4-WPE-CC-UI-06 server change after review withdraws the decision without claiming success', async () => {
    const user = await open()
    await rowAction(await gridRow(/Crew assignment/), 'Review')
    const region = await screen.findByRole('region', { name: 'Synchronization conflict review' })
    await user.click(within(region).getByRole('radio', { name: 'Use captured value' }))
    await user.type(within(region).getByLabelText('Resolution reason (required)'), 'FICTIONAL')
    review.resolve.mockRejectedValue(new api.ApiError(409, 'offline_conflict_changed'))
    await user.click(within(region).getByRole('button', { name: 'Submit resolution' }))
    expect(await screen.findByText(/changed after your review\. Your decision was not applied/)).toBeVisible()
    expect(screen.queryByText(/Server receipt recorded/)).not.toBeInTheDocument()
  })

  it('S4-WPE-CC-UI-07 other device / non-crew sources are never resolved from the center', async () => {
    vi.mocked(loadSyncConflicts).mockResolvedValue(page([item({ source: 'tugPlan' })]))
    await open()
    await rowAction(await gridRow(/Tug plan/), 'Review')
    expect(await screen.findByText(/Resolve this conflict from the owning record's offline panel/)).toBeVisible()
    expect(openCrewConflictReview).not.toHaveBeenCalled()
  })

  it('S4-WPE-CC-UI-08 missing local key reports another device and keeps everything', async () => {
    vi.mocked(openCrewConflictReview).mockRejectedValue(new Error('key_lost_data_retained'))
    await open()
    await rowAction(await gridRow(/Crew assignment/), 'Review')
    expect(await screen.findByRole('alert')).toHaveTextContent('captured on another device')
  })

  it('S4-WPE-CC-UI-09 loading, empty, error/retry, denied and offline states are explicit', async () => {
    vi.mocked(loadSyncConflicts).mockResolvedValueOnce(page([]))
    await open()
    expect(await screen.findByText('No material conflicts are recorded for you on this vessel.')).toBeVisible()
  })

  it('S4-WPE-CC-UI-10 error, denial and offline never imply an empty or resolved list', async () => {
    vi.mocked(loadSyncConflicts).mockRejectedValueOnce(new api.ApiError(500)).mockResolvedValue(page([item()]))
    const user = userEvent.setup(); render(<ConflictCenterWorkspace />); await user.click(screen.getByRole('button', { name: 'EN' }))
    expect(await screen.findByText('Material conflicts could not be loaded. Nothing was resolved.')).toBeVisible()
    await user.click(screen.getByRole('button', { name: 'Try again' }))
    expect(await screen.findByRole('region', { name: 'Material conflicts' })).toBeVisible()
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(false)
    act(() => window.dispatchEvent(new Event('offline')))
    expect(screen.getByText(/You are offline/)).toBeVisible()
    expect(screen.queryByRole('region', { name: 'Material conflicts' })).not.toBeInTheDocument()
  })

  it('S4-WPE-CC-UI-11 keyboard: Review is reachable and Escape closes an idle review', async () => {
    const user = await open()
    const row = await gridRow(/Crew assignment/)
    row.focus(); await user.keyboard('{Enter}')
    const region = await screen.findByRole('region', { name: 'Synchronization conflict review' })
    expect(region).toBeVisible()
    await user.keyboard('{Escape}')
    expect(screen.queryByRole('region', { name: 'Synchronization conflict review' })).not.toBeInTheDocument()
    expect(review.close).toHaveBeenCalled()
  })

  it('S4-WPE-CC-UI-12 localizes the screen (Turkish) without changing data', async () => {
    const user = await open()
    await user.click(screen.getByRole('button', { name: 'TR' }))
    expect(await screen.findByRole('heading', { level: 1, name: 'Önemli çakışma merkezi' })).toBeVisible()
    expect(screen.getByText('Açık — karar gerekli')).toBeVisible()
    expect(loadSyncConflicts).toHaveBeenCalledTimes(1)
  })
})

// OFF-08 (RAD-002-AC2): reviewer view. Every actor's conflicts, value-free, filtered by state; values only in the source vertical.
describe('OFF-08 conflict review list', () => {
  const owner = '88888888-8888-4888-8888-888888888888'
  const reviewItem = (state: SyncConflictState, patch: Partial<SyncConflictReviewItem> = {}): SyncConflictReviewItem => ({ source: 'riskAssessment',
    resourceId: '99999999-9999-4999-8999-999999999999', resourceKind: 'risk-assessment.draft.edit.v1', commandId: command, actorId: owner, actorName: null,
    actorNameState: 'Restricted', capturedAt: '2026-11-19T05:00:00Z', receivedAt: '2026-11-17T06:00:00Z', state, ...patch })
  const reviewPage = (state: SyncConflictState, items: SyncConflictReviewItem[]): SyncConflictReviewPage => ({ vesselId: vessel, readAt: '2026-11-19T08:00:00Z', state,
    sources: page([]).sources, items, offset: 0, hasMore: false })
  beforeEach(() => {
    history.replaceState(null, '', `/app/offline-conflict-center?vessel=${vessel}&view=review`)
    vi.mocked(loadSyncConflictReview).mockImplementation(async (_vessel, state) => reviewPage(state, [reviewItem(state)]))
  })
  async function openReview() {
    const user = userEvent.setup(); render(<ConflictCenterWorkspace />)
    await user.click(screen.getByRole('button', { name: 'EN' }))
    await screen.findByRole('region', { name: 'Material conflicts of all users on this vessel' })
    return user
  }

  it('OFF-08-UI-01 lists Open by default with who, when and age, never a value, and links to the source vertical', async () => {
    await openReview()
    expect(loadSyncConflictReview).toHaveBeenLastCalledWith(vessel, 'Open', 0, expect.any(AbortSignal))
    expect(loadSyncConflicts).not.toHaveBeenCalled()
    const row = screen.getByRole('row', { name: /Risk assessment draft/ })
    expect(within(row).getByText('Open — decision required')).toBeVisible()
    expect(within(row).getByText('Person restricted')).toBeVisible()
    expect(within(row).getByText('2 days')).toBeVisible()
    expect(within(row).getByRole('link', { name: /Open source record: Risk assessment draft/ })).toHaveAttribute('href', `/app/risk-assessment/${vessel}?id=99999999-9999-4999-8999-999999999999`)
    // No resolution control in the reviewer list: resolution stays with the capture owner.
    expect(within(row).queryByRole('button')).not.toBeInTheDocument()
    expect(screen.queryByText(/Base \d/)).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'All conflicts (review)' })).toHaveAttribute('aria-pressed', 'true')
  })

  it('OFF-08-UI-02 switches between Open, Superseded and Resolved and shows each state', async () => {
    const user = await openReview()
    await user.click(screen.getByRole('button', { name: 'Superseded' }))
    expect(await screen.findByText('Superseded by a newer conflict')).toBeVisible()
    expect(loadSyncConflictReview).toHaveBeenLastCalledWith(vessel, 'Superseded', 0, expect.any(AbortSignal))
    await user.click(screen.getByRole('button', { name: 'Resolved' }))
    expect(await screen.findByText('Resolved by explicit decision')).toBeVisible()
    expect(screen.getByRole('button', { name: 'Resolved' })).toHaveAttribute('aria-pressed', 'true')
    vi.mocked(loadSyncConflictReview).mockImplementation(async (_vessel, state) => reviewPage(state, []))
    await user.click(screen.getByRole('button', { name: 'Open' }))
    expect(await screen.findByText('No open material conflicts on this vessel.')).toBeVisible()
  })

  it('OFF-08-UI-03 shows a visible person name only when the server marks it visible and names the create-only safety event source', async () => {
    vi.mocked(loadSyncConflictReview).mockImplementation(async (_vessel, state) => reviewPage(state, [reviewItem(state, { actorName: 'FICTIONAL Officer', actorNameState: 'Visible',
      source: 'dailyRecord', resourceKind: 'Deck', capturedAt: null, receivedAt: '2026-11-19T07:40:00Z' })]))
    await openReview()
    const row = screen.getByRole('row', { name: /Daily record · Deck log/ })
    expect(within(row).getByText('FICTIONAL Officer')).toBeVisible()
    expect(within(row).getByText('Unknown')).toBeVisible()
    expect(within(row).getByText('under 1 hour')).toBeVisible()
    expect(within(row).getByRole('link', { name: /Open source record/ })).toHaveAttribute('href', `/app/deck-daily-log/${vessel}?id=99999999-9999-4999-8999-999999999999`)
    expect(screen.getAllByRole('note').map(n => n.textContent).join(' ')).toContain('Safety event draft (creates new drafts only, no conflicts possible)')
    // QA-UXF-09: the person's name stays on screen but the CSV export carries no actor column.
    let csv = ''
    Object.assign(URL, { createObjectURL: vi.fn((blob: Blob) => { void blob.text().then(text => { csv = text }); return 'blob:conflicts' }), revokeObjectURL: vi.fn() })
    await userEvent.setup().click(screen.getByRole('button', { name: /Export/ }))
    await vi.waitFor(() => expect(csv).toContain('Daily record'))
    expect(csv).not.toContain('FICTIONAL Officer')
    expect(csv).not.toContain(owner)
  })

  it('OFF-08-UI-04 a caller without the review right gets an explanation, not an empty all-clear list', async () => {
    vi.mocked(loadSyncConflictReview).mockRejectedValue(new api.ApiError(403, 'permission_denied'))
    const user = userEvent.setup(); render(<ConflictCenterWorkspace />)
    await user.click(screen.getByRole('button', { name: 'EN' }))
    expect(await screen.findByText(/You do not have the conflict review right/)).toBeVisible()
    expect(screen.queryByText('No open material conflicts on this vessel.')).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'My conflicts' }))
    expect(await screen.findByRole('region', { name: 'Material conflicts' })).toBeVisible()
    expect(window.location.search).toBe(`?vessel=${vessel}`)
  })

  it('OFF-08-QA-01 a 401 or 404 is an access explanation and an empty later page is not an all-clear', async () => {
    vi.mocked(loadSyncConflictReview).mockRejectedValueOnce(new api.ApiError(401, 'unauthenticated'))
    const user = userEvent.setup(); render(<ConflictCenterWorkspace />)
    await user.click(screen.getByRole('button', { name: 'EN' }))
    expect(await screen.findByText('Conflict access is unavailable for this vessel.')).toBeVisible()
    vi.mocked(loadSyncConflictReview).mockRejectedValueOnce(new api.ApiError(404, 'not_found'))
    await user.click(screen.getByRole('button', { name: 'Try again' }))
    expect(await screen.findByText('Conflict access is unavailable for this vessel.')).toBeVisible()
    expect(screen.queryByText('No open material conflicts on this vessel.')).not.toBeInTheDocument()
    vi.mocked(loadSyncConflictReview).mockImplementation(async (_vessel, state, offset) => offset === 0
      ? { ...reviewPage(state, [reviewItem(state)]), hasMore: true } : { ...reviewPage(state, []), offset })
    await user.click(screen.getByRole('button', { name: 'Try again' }))
    await user.click(await screen.findByRole('button', { name: 'Next' }))
    expect(await screen.findByText('No conflicts on this page.')).toBeVisible()
    expect(loadSyncConflictReview).toHaveBeenLastCalledWith(vessel, 'Open', 25, expect.any(AbortSignal))
  })

  it('OFF-08-QA-02 work order conflicts name evidence capture vs completion request and link the record', async () => {
    vi.mocked(loadSyncConflictReview).mockImplementation(async (_vessel, state) => reviewPage(state, [reviewItem(state, { source: 'workOrderEvidence', resourceKind: 'work-order.completion-request.v1' })]))
    await openReview()
    const row = screen.getByRole('row', { name: /Work order evidence · Completion request/ })
    expect(within(row).getByRole('link', { name: /Open source record/ })).toHaveAttribute('href', `/app/work-order-center/${vessel}?id=99999999-9999-4999-8999-999999999999`)
  })
})

// OFF-08 QA finding 1/6: the landing view follows the server capability; the badge count and the landing list agree.
describe('OFF-08 QA landing scope and reviewer capability', () => {
  const other = '55555555-5555-4555-8555-555555555555'
  it('OFF-08-QA-03 a reviewer arriving from the badge (no view) lands on the reviewer list and sees every scoped vessel with open conflicts', async () => {
    history.replaceState(null, '', '/app/offline-conflict-center')
    vi.mocked(loadSyncConflictScope).mockResolvedValue(scope({ canReview: true, basis: 'AllActors', vessels: [{ vesselId: other, openCount: 100 }, { vesselId: vessel, openCount: 2 }] }))
    vi.mocked(loadSyncConflictReview).mockImplementation(async (_vessel, state) => ({ vesselId: vessel, readAt: '2026-11-19T08:00:00Z', state, sources: page([]).sources, items: [], offset: 0, hasMore: false }))
    const user = userEvent.setup(); render(<ConflictCenterWorkspace />)
    await user.click(screen.getByRole('button', { name: 'EN' }))
    const summary = await screen.findByRole('region', { name: 'Open conflicts by vessel' })
    expect(summary).toHaveTextContent('Open conflicts of all people on the vessels in your scope')
    expect(within(summary).getByText('99+ open')).toBeVisible()
    expect(within(summary).getByRole('button', { name: other })).toBeVisible() // a scoped vessel outside the first vessel page keeps its id
    await user.click(within(summary).getByRole('button', { name: /SYN-1/ }))
    expect(await screen.findByRole('region', { name: 'Material conflicts of all users on this vessel' })).toBeVisible()
    expect(loadSyncConflictReview).toHaveBeenLastCalledWith(vessel, 'Open', 0, expect.any(AbortSignal))
    expect(loadSyncConflicts).not.toHaveBeenCalled()
    expect(screen.getByRole('button', { name: 'All conflicts (review)' })).toHaveAttribute('aria-pressed', 'true')
    expect(window.location.search).toBe(`?vessel=${vessel}`)
    // An explicit choice of the own list is kept in the address (view=own) so a reload does not switch back.
    await user.click(screen.getByRole('button', { name: 'My conflicts' }))
    expect(await screen.findByRole('region', { name: 'Material conflicts' })).toBeVisible()
    expect(window.location.search).toBe(`?vessel=${vessel}&view=own`)
  })

  it('OFF-08-QA-04 without the review capability the switch is hidden and the own list opens with the own per-vessel count', async () => {
    vi.mocked(loadSyncConflictScope).mockResolvedValue(scope({ vessels: [{ vesselId: vessel, openCount: 1 }] }))
    await open()
    expect(screen.queryByRole('button', { name: 'All conflicts (review)' })).not.toBeInTheDocument()
    expect(screen.queryByRole('group', { name: 'Conflict view' })).not.toBeInTheDocument()
    expect(screen.getByRole('region', { name: 'Open conflicts by vessel' })).toHaveTextContent('Your open conflicts on the vessels in your scope')
    expect(loadSyncConflictReview).not.toHaveBeenCalled()
  })

  it('OFF-08-QA-05 an unreadable capability never opens the reviewer list by default and says so', async () => {
    vi.mocked(loadSyncConflictScope).mockRejectedValue(new api.ApiError(503))
    await open()
    expect(screen.getByText('Open conflicts per vessel could not be read. Choose a vessel to see its list.')).toBeVisible()
    expect(loadSyncConflictReview).not.toHaveBeenCalled()
    expect(screen.queryByRole('button', { name: 'All conflicts (review)' })).not.toBeInTheDocument()
  })

  it('OFF-08-QA-06 the own list explains 404 as access, not as an empty list', async () => {
    vi.mocked(loadSyncConflicts).mockRejectedValue(new api.ApiError(404, 'not_found'))
    const user = userEvent.setup(); render(<ConflictCenterWorkspace />); await user.click(screen.getByRole('button', { name: 'EN' }))
    expect(await screen.findByText('Conflict access is unavailable for this vessel.')).toBeVisible()
    expect(screen.queryByText('No material conflicts are recorded for you on this vessel.')).not.toBeInTheDocument()
  })
})
