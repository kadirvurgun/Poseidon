import { act, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { WorkspaceContextBar } from './WorkspaceContextBar'
import { ApiError } from './api'
import { loadWorkspaceContext } from './workspace-context-api'
import type { WorkspaceContext } from './workspace-context-api'
import type { Session } from './directory-contract'
import { forgetVessel, rememberVessel, rememberedVessel } from './vessel-context-store'

vi.mock('./workspace-context-api', () => ({ loadWorkspaceContext: vi.fn() }))
const tenant = '10000000-0000-0000-0000-000000000001'
const actor = '10000000-0000-0000-0000-000000000002'
const vessel = '10000000-0000-0000-0000-000000000003'
const second = '10000000-0000-0000-0000-000000000004'
const company = '10000000-0000-0000-0000-000000000005'
const session: Session = { authenticated: true, canRead: true, actorId: actor, tenantId: tenant,
  tenantName: 'FICTIONAL workspace', csrfToken: 'synthetic-only', setupRequired: false,
  canReadCompanies: false, canCreate: false, canSearch: false }
function context(selected = vessel, who = actor): WorkspaceContext {
  return { tenantId: tenant, actorId: who, roleContext: { state: 'Configured', catalogVersion: 'synthetic-v1',
    roles: [{ reference: second, tr: 'KURGUSAL yerel rol', en: 'FICTIONAL local role' }] },
    company: { id: company, code: 'SYN-CO', name: selected === vessel ? 'FICTIONAL old company' : 'FICTIONAL new company' },
    vessel: { id: selected, companyId: tenant, code: selected === vessel ? 'FICTIONAL-OLD' : 'FICTIONAL-NEW', name: 'Synthetic vessel', kind: 'Ship', status: 'Active' } }
}
function deferred<T>() {
  let resolve!: (value: T) => void
  const promise = new Promise<T>(yes => { resolve = yes })
  return { resolve, promise }
}
describe('shared current workspace context', () => {
  beforeEach(() => { vi.mocked(loadWorkspaceContext).mockResolvedValue(context()) })
  afterEach(() => { vi.resetAllMocks(); vi.restoreAllMocks(); forgetVessel(); window.sessionStorage.clear() })
  it('DEV-021 shows a deterministic initial offline state without starting a context read', () => {
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(false)
    render(<WorkspaceContextBar session={session} vessel={vessel} language="en" />)
    expect(screen.getByRole('status')).toHaveTextContent('Offline · reconnect to load context.')
    expect(screen.queryByText('Loading context…')).not.toBeInTheDocument()
    expect(loadWorkspaceContext).not.toHaveBeenCalled()
  })
  it('QA-063 keeps a hidden window paused silently, without a status text', () => {
    vi.spyOn(document, 'visibilityState', 'get').mockReturnValue('hidden')
    render(<WorkspaceContextBar session={session} vessel={vessel} language="en" />)
    expect(screen.queryByRole('status')).toBeNull()
    expect(screen.queryByText('Context paused while this window is hidden.')).not.toBeInTheDocument()
    expect(loadWorkspaceContext).not.toHaveBeenCalled()
  })
  it('QA-063 loads the context silently, without a loading text', async () => {
    const pending = deferred<WorkspaceContext>()
    vi.mocked(loadWorkspaceContext).mockReturnValue(pending.promise)
    render(<WorkspaceContextBar session={session} vessel={vessel} language="tr" />)
    expect(screen.queryByRole('status')).toBeNull()
    expect(screen.queryByText('Bağlam yükleniyor…')).not.toBeInTheDocument()
    await act(async () => { pending.resolve(context()); await pending.promise })
    expect(await screen.findByText(/KURGUSAL yerel rol/)).toBeVisible()
  })
  it('QA-006 keeps a vessel the server granted as the working vessel of this tab, for this tenant and actor only', async () => {
    render(<WorkspaceContextBar session={session} vessel={vessel} language="en" />)
    await screen.findByText(/FICTIONAL local role/)
    expect(rememberedVessel(tenant, actor)).toEqual({ vessel, kind: 'Ship' })
    expect(rememberedVessel(tenant, second)).toBeNull()
  })
  it('QA-006 forgets a kept vessel the server refuses and shows no denial for it', async () => {
    rememberVessel(tenant, actor, vessel, 'Ship')
    vi.mocked(loadWorkspaceContext).mockRejectedValueOnce(new ApiError(403))
    render(<WorkspaceContextBar session={session} vessel={vessel} remembered language="en" onNavigate={vi.fn()} />)
    await vi.waitFor(() => expect(rememberedVessel(tenant, actor)).toBeNull())
    expect(screen.queryByText(/The selected vessel is not in your current authorized scope/)).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Choose another vessel' })).not.toBeInTheDocument()
  })
  it('shows actual company, vessel, mode and configured role labels in TR/EN without exposing IDs or credentials', async () => {
    const view = render(<WorkspaceContextBar session={session} vessel={vessel} language="en" />)
    expect(await screen.findByText(/FICTIONAL local role/)).toBeVisible()
    expect(screen.getByText(/FICTIONAL-OLD · Synthetic vessel/)).toBeVisible()
    expect(screen.getByText(/FICTIONAL old company/)).toBeVisible()
    expect(screen.getByText('Vessel mode: Ship')).toBeVisible()
    expect(screen.getByText('FICTIONAL workspace')).toBeVisible()
    expect(view.container).not.toHaveTextContent(second); expect(view.container).not.toHaveTextContent(session.csrfToken)
    view.rerender(<WorkspaceContextBar session={session} vessel={vessel} language="tr" />)
    expect(screen.getByText(/KURGUSAL yerel rol/)).toBeVisible(); expect(loadWorkspaceContext).toHaveBeenCalledTimes(1)
  })
  it('removes old vessel synchronously and ignores a late previous-context response', async () => {
    const old = deferred<WorkspaceContext>(), next = deferred<WorkspaceContext>()
    vi.mocked(loadWorkspaceContext).mockImplementation((_, __, id) => id === vessel ? old.promise : next.promise)
    const view = render(<WorkspaceContextBar session={session} vessel={vessel} language="en" />)
    view.rerender(<WorkspaceContextBar session={session} vessel={second} language="en" />)
    await act(async () => { next.resolve(context(second)); await next.promise })
    expect(await screen.findByText(/FICTIONAL-NEW · Synthetic vessel/)).toBeVisible()
    expect(screen.getByText(/FICTIONAL new company/)).toBeVisible()
    await act(async () => { old.resolve(context()); await old.promise })
    expect(screen.queryByText(/FICTIONAL-OLD/)).not.toBeInTheDocument()
    expect(screen.queryByText(/FICTIONAL old company/)).not.toBeInTheDocument()
    expect(screen.getByText(/FICTIONAL-NEW · Synthetic vessel/)).toBeVisible()
  })
  it('hides previous role data immediately when actor changes within the same tenant', async () => {
    const next = deferred<WorkspaceContext>(); const view = render(<WorkspaceContextBar session={session} vessel={vessel} language="en" />)
    await screen.findByText(/FICTIONAL local role/); vi.mocked(loadWorkspaceContext).mockReturnValue(next.promise)
    view.rerender(<WorkspaceContextBar session={{ ...session, actorId: second }} vessel={vessel} language="en" />)
    expect(screen.queryByText(/FICTIONAL local role/)).not.toBeInTheDocument()
    expect(screen.queryByText(/FICTIONAL old company/)).not.toBeInTheDocument()
    expect(screen.queryByText('FICTIONAL workspace')).not.toBeInTheDocument()
    await act(async () => { next.resolve({ ...context(vessel, second), roleContext: { state: 'Missing', catalogVersion: null, roles: [] } }); await next.promise })
    expect(await screen.findByText('Role context: Not assigned')).toBeVisible()
  })
  it('clears the entire context on logout without requesting data for an anonymous identity', async () => {
    const view = render(<WorkspaceContextBar session={session} vessel={vessel} language="en" />)
    await screen.findByText(/FICTIONAL local role/)
    view.rerender(<WorkspaceContextBar session={null} vessel={vessel} language="en" />)
    expect(screen.queryByRole('region')).not.toBeInTheDocument(); expect(loadWorkspaceContext).toHaveBeenCalledTimes(1)
  })
  it('does not restore cached roles after logout and re-login with the same actor/tenant/vessel', async () => {
    const pending = deferred<WorkspaceContext>()
    const view = render(<WorkspaceContextBar session={session} vessel={vessel} language="en" />)
    await screen.findByText(/FICTIONAL local role/)
    view.rerender(<WorkspaceContextBar session={null} vessel={vessel} language="en" />)
    vi.mocked(loadWorkspaceContext).mockReturnValue(pending.promise)
    view.rerender(<WorkspaceContextBar session={session} vessel={vessel} language="en" />)
    expect(screen.queryByText(/FICTIONAL local role/)).not.toBeInTheDocument()
    expect(screen.queryByText('FICTIONAL workspace')).not.toBeInTheDocument()
    await act(async () => { pending.resolve({ ...context(), roleContext: { state: 'Unavailable', catalogVersion: null, roles: [] } }); await pending.promise })
    expect(await screen.findByText('Role context: Unavailable')).toBeVisible()
    expect(screen.queryByText(/FICTIONAL local role/)).not.toBeInTheDocument()
  })
  it('revalidates a refreshed session object even when actor/tenant/vessel identifiers are unchanged', async () => {
    const pending = deferred<WorkspaceContext>()
    const view = render(<WorkspaceContextBar session={session} vessel={vessel} language="en" />)
    await screen.findByText(/FICTIONAL local role/)
    vi.mocked(loadWorkspaceContext).mockReturnValue(pending.promise)
    view.rerender(<WorkspaceContextBar session={{ ...session }} vessel={vessel} language="en" />)
    expect(screen.queryByText(/FICTIONAL local role/)).not.toBeInTheDocument()
    await act(async () => { pending.resolve({ ...context(), roleContext: { state: 'Missing', catalogVersion: null, roles: [] } }); await pending.promise })
    expect(await screen.findByText('Role context: Not assigned')).toBeVisible()
    expect(loadWorkspaceContext).toHaveBeenCalledTimes(2)
  })
  it('shows safe access denial and retries explicitly without displaying stale role/workspace data', async () => {
    vi.mocked(loadWorkspaceContext).mockRejectedValueOnce(new ApiError(403))
    const user = userEvent.setup(); render(<WorkspaceContextBar session={session} vessel={null} language="en" />)
    expect(await screen.findByRole('alert')).toHaveTextContent('Context access unavailable.')
    expect(screen.queryByText('FICTIONAL workspace')).not.toBeInTheDocument()
    // One warning button in the bar, named by the message; its steps open beneath it and Escape closes them again.
    const problem = screen.getByRole('button', { name: 'Context access unavailable.' })
    expect(problem).toHaveAttribute('aria-expanded', 'false'); expect(screen.queryByRole('button', { name: 'Retry context' })).not.toBeInTheDocument()
    await user.click(problem); expect(problem).toHaveAttribute('aria-expanded', 'true'); expect(screen.getByRole('button', { name: 'Retry context' })).toBeVisible()
    await user.keyboard('{Escape}'); expect(problem).toHaveAttribute('aria-expanded', 'false'); expect(problem).toHaveFocus()
    await user.click(problem); await user.click(screen.getByRole('button', { name: 'Retry context' }))
    expect(await screen.findByText(/FICTIONAL local role/)).toBeVisible()
    expect(screen.queryByRole('button', { name: 'Context access unavailable.' })).not.toBeInTheDocument(); expect(screen.getByRole('button', { name: /^Current workspace context/ })).toHaveAttribute('aria-expanded', 'false')
  })
  it.each([403, 404])('DEV021-AC-05 explains a denied/stale vessel %s, never falls back and offers a safe chooser', async status => {
    vi.mocked(loadWorkspaceContext).mockRejectedValueOnce(new ApiError(status))
    const onNavigate = vi.fn()
    render(<WorkspaceContextBar session={session} vessel={vessel} language="en" onNavigate={onNavigate} />)
    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent('The selected vessel is not in your current authorized scope. No other vessel was selected automatically.')
    expect(alert.closest('[aria-live]')).toBeNull()
    expect(screen.queryByText(/FICTIONAL-OLD|FICTIONAL local role|FICTIONAL workspace/)).not.toBeInTheDocument()
    await userEvent.setup().click(screen.getByRole('button', { name: /^The selected vessel is not in your current authorized scope/ }))
    expect(screen.getByRole('button', { name: 'Choose another vessel' })).toBeVisible()
    expect(onNavigate).not.toHaveBeenCalled(); expect(loadWorkspaceContext).toHaveBeenCalledTimes(1)
  })
  it('DEV021-AC-05 tells an ended session apart from a scope denial in Turkish too', async () => {
    vi.mocked(loadWorkspaceContext).mockRejectedValueOnce(new ApiError(401))
    render(<WorkspaceContextBar session={session} vessel={vessel} language="tr" onNavigate={vi.fn()} />)
    expect(await screen.findByRole('alert')).toHaveTextContent('Oturumunuz sona erdi veya değişti.')
    expect(screen.queryByRole('button', { name: 'Başka gemi seç' })).not.toBeInTheDocument()
  })
  it('DEV021-AC-01 keeps active vessel, mode and role visible with one dedicated polite live summary', async () => {
    render(<WorkspaceContextBar session={session} vessel={vessel} language="en" onNavigate={vi.fn()} />)
    await screen.findByText(/FICTIONAL local role/)
    const region = screen.getByRole('region', { name: 'Current workspace context' })
    expect(region).not.toHaveAttribute('aria-live')
    expect(region).toHaveTextContent(/FICTIONAL-OLD · Synthetic vessel.*Vessel mode: Ship.*FICTIONAL local role/)
    const live = region.querySelectorAll('[aria-live]')
    expect(live).toHaveLength(1)
    expect(live[0]).toHaveAttribute('aria-live', 'polite')
    expect(live[0]).toHaveTextContent(/FICTIONAL-OLD · Synthetic vessel.*Vessel mode: Ship.*Role context: .*FICTIONAL local role/)
    // No live region wraps the status/alert children (no nested live regions).
    expect(live[0].querySelector('[role="status"], [role="alert"]')).toBeNull()
    expect(screen.getByRole('button', { name: 'Change vessel context' })).toBeVisible()
  })
  it.each(['Missing', 'Unavailable'] as const)('keeps %s role context explicit rather than inventing admin/master', async state => {
    vi.mocked(loadWorkspaceContext).mockResolvedValue({ ...context(), roleContext: { state, catalogVersion: null, roles: [] } })
    render(<WorkspaceContextBar session={session} vessel={vessel} language="en" />)
    expect(await screen.findByText(state === 'Missing' ? 'Role context: Not assigned' : 'Role context: Unavailable')).toBeVisible()
    expect(screen.queryByText(/admin|master/i)).not.toBeInTheDocument()
  })
  it('shows an unavailable active company without deriving it from the selected vessel company', async () => {
    vi.mocked(loadWorkspaceContext).mockResolvedValue({ ...context(), company: null })
    render(<WorkspaceContextBar session={session} vessel={vessel} language="en" />)
    expect((await screen.findByText('Unavailable')).parentElement).toHaveTextContent('Company context: Unavailable')
    expect(screen.getByText(/FICTIONAL-OLD · Synthetic vessel/)).toBeVisible()
    expect(screen.queryByText(/FICTIONAL old company/)).not.toBeInTheDocument()
  })
  it('marks disconnected context as potentially stale without claiming sync completion or readiness', async () => {
    render(<WorkspaceContextBar session={session} vessel={vessel} language="en" />)
    await screen.findByText(/FICTIONAL local role/)
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(false)
    act(() => { window.dispatchEvent(new Event('offline')) })
    expect(screen.getByText('Offline · context may be stale')).toBeVisible()
    expect(screen.queryByText(/synced|ready|verified/i)).not.toBeInTheDocument()
  })
})
