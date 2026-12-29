import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ApiError } from './api'
import { OfflineRefusedError } from './offline-refusal'
import { OfflineApplicationPanel } from './OfflineApplicationPanel'
import { formatInstant } from '../lib/datetime'

const mock = vi.hoisted(() => ({ authorize: vi.fn(), inventory: vi.fn(), cleanup: vi.fn(), shell: vi.fn() }))
vi.mock('./offline-application', () => ({ OfflineApplication: { authorize: mock.authorize }, inventory: mock.inventory,
  discardLostCaptures: mock.cleanup, prepareOfflineShell: mock.shell }))
const vessel = '11111111-1111-4111-8111-111111111111', assignment = '22222222-2222-4222-8222-222222222222'
const enrollment = '33333333-3333-4333-8333-333333333333', command = '44444444-4444-4444-8444-444444444444'
const props = { vessel, assignment, language: 'en' as const, onDirty: vi.fn() }
const pending = { commandId: command, revision: 1, body: '{"frozen":"synthetic"}' }
let app: ReturnType<typeof application>
function application() {
  return { context: { id: enrollment, watchGroups: ['SYNTHETIC-A', 'SYNTHETIC-B'], authority: { grants: ['crew.read', 'crew.write', 'read', 'vessel.edit', 'write.attribution'], vesselId: '11111111-1111-4111-8111-111111111111', issuedAt: '2026-11-04T12:00:00Z', notAfter: '2026-11-04T13:00:00Z', policyVersion: 'synthetic', digest: 'A'.repeat(64) } }, leaseState: vi.fn(() => 'active'), active: vi.fn(() => true), remaining: vi.fn(() => 3600000), close: vi.fn(), onWithdraw: vi.fn(),
    captures: vi.fn().mockResolvedValue([]), snapshot: vi.fn().mockResolvedValue({ watchGroup: null, baseVersion: 7, revision: 1 }),
    capture: vi.fn().mockResolvedValue(command), replay: vi.fn().mockResolvedValue({ result: 'Committed' }),
    history: vi.fn().mockResolvedValue({ items: [], offset: 0, hasMore: false }), conflict: vi.fn(), discard: vi.fn().mockResolvedValue(undefined), revoke: vi.fn().mockResolvedValue(undefined) }
}
beforeEach(() => {
  vi.clearAllMocks(); app = application(); mock.authorize.mockResolvedValue(app); mock.inventory.mockResolvedValue({ items: [] }); mock.shell.mockResolvedValue(undefined)
  Object.defineProperty(navigator, 'onLine', { configurable: true, value: true })
  Object.defineProperty(document, 'hidden', { configurable: true, value: false })
})
async function authorize() { await userEvent.click(screen.getByRole('button', { name: 'Authorize / renew / recover' })); await screen.findByText('Encrypted capture available for this authorization.') }
describe('OFFLINE-APPLICATION-01 real workspace consumer (AUTHORED / NOT RUN)', () => {
  it('DEV-033/038 keeps restart metadata locked until explicit recovery and never manufactures another command', async () => {
    const capturedAt = '2026-11-04T12:00:00Z'
    const retained = { ...pending, body: JSON.stringify({ commandId: command, baseVersion: 7, capturedAt }) }
    app.captures.mockResolvedValue([retained])
    const first = render(<OfflineApplicationPanel {...props} />); await authorize()
    expect(screen.getByText(command)).toBeVisible()
    expect(screen.getByText(formatInstant(capturedAt))).toHaveAttribute('datetime', capturedAt)
    first.unmount()
    Object.defineProperty(navigator, 'onLine', { configurable: true, value: false })
    render(<OfflineApplicationPanel {...props} />)
    expect(screen.queryByText(command)).not.toBeInTheDocument()
    expect(screen.queryByRole('region', { name: 'Unlocked local queue overview' })).not.toBeInTheDocument()
    expect(app.capture).not.toHaveBeenCalled(); expect(app.replay).not.toHaveBeenCalled()
    Object.defineProperty(navigator, 'onLine', { configurable: true, value: true }); fireEvent(window, new Event('online'))
    expect(mock.authorize).toHaveBeenCalledTimes(1)
    await authorize()
    expect(screen.getByText(command)).toBeVisible()
    expect(app.capture).not.toHaveBeenCalled(); expect(app.replay).not.toHaveBeenCalled()
    expect(app.captures).toHaveBeenCalledTimes(2)
  })
  it('requires explicit enrollment and preserves incomplete unknown draft without producing readiness', async () => {
    render(<OfflineApplicationPanel {...props} />)
    expect(mock.authorize).not.toHaveBeenCalled(); expect(screen.queryByRole('button', { name: 'Capture encrypted draft' })).not.toBeInTheDocument()
    await authorize(); await userEvent.click(screen.getByRole('button', { name: 'Capture encrypted draft' }))
    expect(app.capture).toHaveBeenCalledWith(null); expect(mock.shell).toHaveBeenCalledOnce()
    expect(screen.getByText(/Drafts remain unverified/)).toBeVisible()
  })
  it('captures offline under the explicit active lease and requires online reauthorization on reconnect', async () => {
    app.captures.mockResolvedValue([pending]); render(<OfflineApplicationPanel {...props} />); await authorize()
    Object.defineProperty(navigator, 'onLine', { configurable: true, value: false }); fireEvent(window, new Event('offline'))
    await userEvent.selectOptions(screen.getByLabelText('Offline draft watch group'), 'SYNTHETIC-A')
    await userEvent.click(screen.getByRole('button', { name: 'Capture encrypted draft' })); expect(app.capture).toHaveBeenCalledWith('SYNTHETIC-A')
    expect(screen.getByRole('button', { name: 'Replay / check original outcome' })).toBeDisabled()
    Object.defineProperty(navigator, 'onLine', { configurable: true, value: true }); fireEvent(window, new Event('online'))
    expect(app.close).toHaveBeenCalled(); expect(screen.queryByLabelText('Offline draft watch group')).not.toBeInTheDocument()
    expect(mock.authorize).toHaveBeenCalledOnce()
  })
  it('finds retained contexts and renews the selected context without a replacement enrollment', async () => {
    mock.inventory.mockResolvedValue({ items: [{ id: enrollment, revokedAt: null, expiresAt: '2026-11-02T00:00:00Z', policyVersion: 'synthetic' }] })
    render(<OfflineApplicationPanel {...props} />)
    await userEvent.click(screen.getByRole('button', { name: 'Find retained contexts' }))
    await screen.findByRole('option', { name: 'Retained context 1' }); await userEvent.selectOptions(screen.getByLabelText('Offline context'), enrollment)
    await authorize(); expect(mock.authorize).toHaveBeenCalledWith(vessel, assignment, enrollment, expect.any(AbortSignal))
  })
  it('enables explicit recovery after offline bootstrap when the native hint changes without an event', async () => {
    // Only the native-hint observer is advanced manually. RTL/userEvent drain
    // asynchronous work with real timeouts, independently of this interval.
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] })
    let view: ReturnType<typeof render> | undefined
    try {
      Object.defineProperty(navigator, 'onLine', { configurable: true, value: false })
      mock.inventory.mockResolvedValue({ items: [{ id: enrollment, revokedAt: null, expiresAt: '2026-11-02T00:00:00Z', policyVersion: 'synthetic' }] })
      const user = userEvent.setup()
      view = render(<OfflineApplicationPanel {...props} />)
      const find = screen.getByRole('button', { name: 'Find retained contexts' })
      const recover = screen.getByRole('button', { name: 'Authorize / renew / recover' })
      expect(find).toBeDisabled(); expect(recover).toBeDisabled()
      Object.defineProperty(navigator, 'onLine', { configurable: true, value: true })
      // Deliberately no online event: this reproduces the real restarted document.
      act(() => { vi.advanceTimersByTime(1000) })
      expect(find).toBeEnabled(); expect(recover).toBeEnabled()
      expect(mock.inventory).not.toHaveBeenCalled(); expect(mock.authorize).not.toHaveBeenCalled()
      expect(mock.shell).not.toHaveBeenCalled(); expect(app.snapshot).not.toHaveBeenCalled()
      expect(screen.queryByRole('button', { name: 'Capture encrypted draft' })).not.toBeInTheDocument()
      await user.click(find)
      await screen.findByRole('option', { name: 'Retained context 1' })
      expect(mock.inventory).toHaveBeenCalledWith(vessel, assignment, expect.any(AbortSignal))
      expect(mock.authorize).not.toHaveBeenCalled(); expect(app.snapshot).not.toHaveBeenCalled()
      await user.selectOptions(screen.getByRole('combobox', { name: 'Offline context' }), enrollment)
      await user.click(recover)
      await screen.findByText('Encrypted capture available for this authorization.')
      expect(mock.authorize).toHaveBeenCalledWith(vessel, assignment, enrollment, expect.any(AbortSignal))
      expect(mock.authorize).toHaveBeenCalledOnce()
      view.unmount(); view = undefined
      expect(vi.getTimerCount()).toBe(0)
    } finally { view?.unmount(); vi.useRealTimers() }
  })
  it('withdraws once on an eventless reconnect and preserves online handles between native events', async () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] })
    let view: ReturnType<typeof render> | undefined
    try {
      app.captures.mockResolvedValue([pending])
      const user = userEvent.setup()
      view = render(<OfflineApplicationPanel {...props} />)
      const recover = screen.getByRole('button', { name: 'Authorize / renew / recover' })
      await user.click(recover)
      await screen.findByText('Encrypted capture available for this authorization.')
      const reads = app.snapshot.mock.calls.length
      act(() => { vi.advanceTimersByTime(3000) })
      expect(app.close).not.toHaveBeenCalled(); expect(app.snapshot).toHaveBeenCalledTimes(reads)
      expect(mock.authorize).toHaveBeenCalledOnce(); expect(mock.inventory).not.toHaveBeenCalled()
      Object.defineProperty(navigator, 'onLine', { configurable: true, value: false })
      act(() => { vi.advanceTimersByTime(1000) })
      expect(app.close).not.toHaveBeenCalled()
      expect(screen.getByRole('button', { name: 'Capture encrypted draft' })).toBeEnabled()
      expect(screen.getByRole('button', { name: 'Replay / check original outcome' })).toBeDisabled()
      await user.click(screen.getByRole('button', { name: 'Capture encrypted draft' }))
      expect(app.capture).toHaveBeenCalledWith(null)
      Object.defineProperty(navigator, 'onLine', { configurable: true, value: true })
      act(() => { vi.advanceTimersByTime(1000) })
      expect(app.close).toHaveBeenCalledOnce()
      expect(screen.queryByRole('button', { name: 'Capture encrypted draft' })).not.toBeInTheDocument()
      expect(mock.authorize).toHaveBeenCalledOnce(); expect(mock.inventory).not.toHaveBeenCalled()
      expect(app.snapshot).toHaveBeenCalledTimes(reads)
      act(() => { vi.advanceTimersByTime(3000) })
      expect(app.close).toHaveBeenCalledOnce(); expect(mock.authorize).toHaveBeenCalledOnce()
      await user.click(recover)
      await screen.findByText('Encrypted capture available for this authorization.')
      expect(mock.authorize).toHaveBeenCalledTimes(2)
      act(() => { vi.advanceTimersByTime(3000) })
      expect(app.close).toHaveBeenCalledOnce()
      // Unlike local same-value polling, an explicit online event still locks.
      act(() => { fireEvent(window, new Event('online')) })
      expect(app.close).toHaveBeenCalledTimes(2)
      expect(screen.queryByRole('button', { name: 'Capture encrypted draft' })).not.toBeInTheDocument()
      expect(mock.authorize).toHaveBeenCalledTimes(2); expect(app.discard).not.toHaveBeenCalled()
      view.unmount(); view = undefined
      expect(vi.getTimerCount()).toBe(0)
    } finally { view?.unmount(); vi.useRealTimers() }
  })
  it('retains the exact uncertain command and retries it without creating another capture', async () => {
    app.captures.mockResolvedValue([pending]); app.replay.mockRejectedValueOnce(new Error('network')).mockResolvedValueOnce({ result: 'Committed' })
    render(<OfflineApplicationPanel {...props} />); await authorize()
    await userEvent.click(screen.getByRole('button', { name: 'Replay / check original outcome' })); await screen.findByText(/Request failed or outcome unknown/)
    await userEvent.click(screen.getByRole('button', { name: 'Replay / check original outcome' }))
    await waitFor(() => expect(app.replay).toHaveBeenCalledTimes(2))
    expect(app.replay.mock.calls[0][0]).toBe(pending); expect(app.replay.mock.calls[1][0]).toBe(pending); expect(app.capture).not.toHaveBeenCalled()
  })
  it('withdraws private projections after current rights denial without deleting the store', async () => {
    app.captures.mockResolvedValue([pending]); app.replay.mockRejectedValue(new ApiError(403))
    render(<OfflineApplicationPanel {...props} />); await authorize()
    await userEvent.click(screen.getByRole('button', { name: 'Replay / check original outcome' }))
    await screen.findByText('Current access denied. Local encrypted data retained.')
    expect(app.close).toHaveBeenCalled(); expect(app.discard).not.toHaveBeenCalled(); expect(screen.queryByLabelText('Stored capture status')).not.toBeInTheDocument()
  })
  it('rejects a late authorized response after the page is hidden', async () => {
    let finish!: (value: typeof app) => void
    mock.authorize.mockReturnValue(new Promise(resolve => { finish = resolve }))
    render(<OfflineApplicationPanel {...props} />); await userEvent.click(screen.getByRole('button', { name: 'Authorize / renew / recover' }))
    Object.defineProperty(document, 'hidden', { configurable: true, value: true }); fireEvent(document, new Event('visibilitychange'))
    await act(async () => { finish(app) })
    expect(app.close).toHaveBeenCalled(); expect(screen.queryByLabelText('Offline draft watch group')).not.toBeInTheDocument()
  })
  it('uses the material conflict reviewer and stores a new explicit reasoned resolution before replay', async () => {
    app.captures.mockResolvedValue([pending, { ...pending, commandId: '55555555-5555-4555-8555-555555555555', outcome: { result: 'MaterialConflict' } }])
    app.conflict.mockResolvedValue({ id: command, revision: '9', contextKey: enrollment, currentVersion: 9, resolved: null, base: { kind: 'unknown' },
      fields: [{ key: 'watch_group', label: 'Watch group', captured: { kind: 'known', text: 'SYNTHETIC-A' }, server: { kind: 'known', text: 'SYNTHETIC-B' }, choices: ['keepServer', 'useCaptured'] }] })
    render(<OfflineApplicationPanel {...props} />); await authorize()
    await userEvent.click(screen.getByRole('button', { name: 'Review material conflict' })); await screen.findByText('Resolve synchronization conflict')
    expect(screen.getByRole('button', { name: 'Submit resolution' })).toBeDisabled()
    await userEvent.click(screen.getByRole('radio', { name: 'Use captured value' })); await userEvent.type(screen.getByLabelText('Resolution reason (required)'), 'Fictional explicit reconciliation')
    await userEvent.click(screen.getByRole('button', { name: 'Submit resolution' }))
    expect(app.capture).toHaveBeenCalledWith(null, { conflictId: command, expectedRevision: '9', reason: 'Fictional explicit reconciliation', decisions: [{ field: 'watch_group', choice: 'useCaptured' }] })
    await waitFor(() => expect(app.replay).toHaveBeenCalled())
  })
  it('requires confirmation before discard and never evicts stored data on failure', async () => {
    app.captures.mockResolvedValue([pending]); render(<OfflineApplicationPanel {...props} />); await authorize()
    expect(screen.getByRole('button', { name: 'Discard this stored capture' })).toBeDisabled()
    await userEvent.click(screen.getByRole('checkbox')); await userEvent.click(screen.getByRole('button', { name: 'Discard this stored capture' }))
    expect(app.discard).toHaveBeenCalledWith(pending, true)
    expect(within(screen.getByRole('region', { name: 'Durable offline drafts' })).getByRole('checkbox')).not.toBeChecked()
  })
  it('withdraws the expired lease without timer-based reauthorization or deletion', async () => {
    vi.useFakeTimers(); app.remaining.mockReturnValue(100)
    try {
      render(<OfflineApplicationPanel {...props} />)
      await act(async () => { fireEvent.click(screen.getByRole('button', { name: 'Authorize / renew / recover' })) })
      expect(screen.getByLabelText('Offline draft watch group')).toBeVisible()
      act(() => { vi.advanceTimersByTime(100) })
      expect(screen.queryByLabelText('Offline draft watch group')).not.toBeInTheDocument()
      expect(mock.authorize).toHaveBeenCalledOnce(); expect(app.close).toHaveBeenCalled(); expect(app.discard).not.toHaveBeenCalled()
    } finally { vi.useRealTimers() }
  })
  it('withdraws locally observed superseded context notices without exposing old headers', async () => {
    app.captures.mockResolvedValue([pending]); render(<OfflineApplicationPanel {...props} />); await authorize()
    act(() => { app.onWithdraw.mock.calls[0][0]() })
    expect(screen.queryByLabelText('Stored capture status')).not.toBeInTheDocument(); expect(app.close).toHaveBeenCalled()
    expect(mock.authorize).toHaveBeenCalledOnce(); expect(app.discard).not.toHaveBeenCalled()
  })
  it('pages current-context history without requesting a foreign inventory or inferring an empty full history', async () => {
    app.history.mockResolvedValueOnce({ items: [{ commandId: command, result: 'Committed', revision: 2, receivedAt: '2026-11-01T00:00:00Z', parentCommandId: null }], offset: 0, hasMore: true })
      .mockResolvedValueOnce({ items: [], offset: 25, hasMore: false })
    render(<OfflineApplicationPanel {...props} />); await authorize()
    await userEvent.click(screen.getByRole('button', { name: 'Load synchronization history' }))
    await userEvent.click(screen.getByRole('button', { name: 'Next synchronization history' }))
    expect(app.history).toHaveBeenLastCalledWith(expect.any(AbortSignal), 25)
    await waitFor(() => expect(screen.getByRole('button', { name: 'Next synchronization history' })).toBeDisabled())
    expect(screen.getByRole('button', { name: 'Previous synchronization history' })).toBeEnabled()
  })
})

describe('OFF-01 offline authority copy and clock sanity in the crew panel', () => {
  it('shows the last synchronized copy and keeps capture closed when the copy lacks the write grant', async () => {
    app.context.authority = { ...app.context.authority, grants: ['crew.read', 'read', 'vessel.edit', 'write.attribution'] }
    render(<OfflineApplicationPanel {...props} />)
    await userEvent.click(screen.getByRole('button', { name: 'Authorize / renew / recover' }))
    const alert = await screen.findByText(/You are not authorized for this action \(last synchronized authority copy:/)
    expect(alert).toHaveAttribute('role', 'alert')
    expect(screen.getByRole('button', { name: 'Capture encrypted draft' })).toBeDisabled()
    expect(screen.queryByText('Encrypted capture available for this authorization.')).not.toBeInTheDocument()
    expect(app.capture).not.toHaveBeenCalled()
  })
  it('OFF-02 sync strip: unknown before any server context, then the server time of the authorized context', async () => {
    Object.assign(app.context, { serverTime: '2026-11-04T12:00:05Z' })
    render(<OfflineApplicationPanel {...props} />)
    const strip = screen.getByRole('region', { name: 'Synchronization status' })
    expect(strip).toHaveAttribute('data-state', 'unknown')
    await authorize()
    expect(strip).toHaveAttribute('data-state', 'synced')
    expect(within(strip).getByText(formatInstant('2026-11-04T12:00:05Z', { locale: 'en' }))).toHaveAttribute('data-known', 'true')
  })
  it('OFF-02 sync strip: a queued capture is pending, never synced', async () => {
    app.captures.mockResolvedValue([pending])
    render(<OfflineApplicationPanel {...props} />); await authorize()
    await waitFor(() => expect(screen.getByRole('region', { name: 'Synchronization status' })).toHaveAttribute('data-state', 'pending'))
  })
  it('an entitled active copy shows open writes with the last synchronized time', async () => {
    render(<OfflineApplicationPanel {...props} />); await authorize()
    expect(screen.getByText(/Offline writes open until/)).toHaveAttribute('role', 'status')
    expect(screen.getByText(/Last synchronized authority copy:/)).toBeVisible()
    expect(screen.getByRole('button', { name: 'Capture encrypted draft' })).toBeEnabled()
  })
  it('a monotonic/wall clock disagreement withdraws writes and explains why until online refresh', async () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] })
    try {
      render(<OfflineApplicationPanel {...props} />); await authorize()
      app.leaseState.mockReturnValue('clock_mismatch')
      act(() => { vi.advanceTimersByTime(1000) })
      expect(screen.queryByLabelText('Offline draft watch group')).not.toBeInTheDocument()
      expect(screen.getByText(/Device clock changed or the device slept/)).toHaveAttribute('role', 'alert')
      expect(app.close).toHaveBeenCalled(); expect(app.discard).not.toHaveBeenCalled(); expect(mock.authorize).toHaveBeenCalledOnce()
    } finally { vi.useRealTimers() }
  })
  it('an expired lease shows the read-only expired state, never ready', async () => {
    vi.useFakeTimers(); app.remaining.mockReturnValue(100)
    try {
      render(<OfflineApplicationPanel {...props} />)
      await act(async () => { fireEvent.click(screen.getByRole('button', { name: 'Authorize / renew / recover' })) })
      app.leaseState.mockReturnValue('expired')
      act(() => { vi.advanceTimersByTime(100) })
      expect(screen.getByText(/Offline lease expired: read only/)).toHaveAttribute('role', 'alert')
      expect(screen.queryByText('Encrypted capture available for this authorization.')).not.toBeInTheDocument()
    } finally { vi.useRealTimers() }
  })
  it('before any authorization no copy is shown as ready', () => {
    render(<OfflineApplicationPanel {...props} />)
    expect(screen.getByText('No offline authority copy on this device: offline writes are closed.')).toHaveAttribute('role', 'alert')
  })
})

describe('OFF-01 QA: terminal server refusal and lease-gated capture in the crew panel', () => {
  it('a refused replay is a terminal refused state with keep/discard, never "outcome unknown", and is not re-sent', async () => {
    const refused = { ...pending, revision: 2, refusal: 'offline_capture_outside_lease' as const }
    app.captures.mockResolvedValueOnce([pending]).mockResolvedValue([refused])
    app.replay.mockRejectedValue(new OfflineRefusedError('offline_capture_outside_lease'))
    render(<OfflineApplicationPanel {...props} />); await authorize()
    await userEvent.click(screen.getByRole('button', { name: 'Replay / check original outcome' }))
    await screen.findByText(/The server refused a record: nothing was applied and it is kept on this device/)
    expect(screen.queryByText(/Request failed or outcome unknown/)).not.toBeInTheDocument()
    expect(screen.getByText(/Refused: this record was captured outside any offline lease that was valid at that time/)).toHaveAttribute('role', 'alert')
    expect(app.close).not.toHaveBeenCalled(); expect(app.discard).not.toHaveBeenCalled()
    // Replay is closed for the refused record: no retry loop from the UI either.
    expect(screen.getByRole('button', { name: 'Replay / check original outcome' })).toBeDisabled()
    expect(app.replay).toHaveBeenCalledOnce()
    const section = screen.getByTestId('offline-refused-records')
    await userEvent.click(within(section).getByRole('button', { name: 'Keep on device' }))
    expect(within(section).getByText('Kept on this device. It will not be sent again automatically.')).toBeVisible()
    expect(app.discard).not.toHaveBeenCalled()
    const discard = within(section).getByRole('button', { name: 'Discard from device' })
    expect(discard).toBeDisabled()
    await userEvent.click(within(section).getByRole('checkbox', { name: /discarding permanently deletes this record/ }))
    await userEvent.click(discard)
    await waitFor(() => expect(app.discard).toHaveBeenCalledWith(refused, true))
  })
  it('an authority-withdrawn refusal explains the withdrawn authority and keeps the local store', async () => {
    const refused = { ...pending, revision: 2, refusal: 'offline_authority_withdrawn' as const }
    app.captures.mockResolvedValueOnce([pending]).mockResolvedValue([refused])
    app.replay.mockRejectedValue(new OfflineRefusedError('offline_authority_withdrawn'))
    render(<OfflineApplicationPanel {...props} />); await authorize()
    await userEvent.click(screen.getByRole('button', { name: 'Replay / check original outcome' }))
    await screen.findByText(/Refused: your authority for this action was withdrawn/)
    expect(screen.queryByText('Current access denied. Local encrypted data retained.')).not.toBeInTheDocument()
    expect(app.close).not.toHaveBeenCalled(); expect(app.discard).not.toHaveBeenCalled()
  })
  it('capture stays closed when the copy is entitled but the lease is not active', async () => {
    app.leaseState.mockReturnValue('clock_mismatch')
    render(<OfflineApplicationPanel {...props} />)
    await userEvent.click(screen.getByRole('button', { name: 'Authorize / renew / recover' }))
    const capture = await screen.findByRole('button', { name: 'Capture encrypted draft' })
    expect(capture).toBeDisabled()
    expect(screen.queryByText('Encrypted capture available for this authorization.')).not.toBeInTheDocument()
  })
})
