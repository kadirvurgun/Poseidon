import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { InvitationLifetimeSetting, UserAdminWorkspace, readUserAdminRoute } from './UserAdminWorkspace'
import { decodeAccess, decodeCatalog, decodeInvitationIssue, decodeInvitationSettings, decodePage, decodeSummary, listPath, plausibleEmail } from './user-admin-api'
import { changeAppLanguage } from '../i18n'

// USER-ADMIN-01 UI. Synthetic identities only; no IdP account, credential or verified grant is fabricated.
const actorId = '44444444-4444-4444-8444-444444444444', tenantId = '55555555-5555-4555-8555-555555555555'
const memberId = '11111111-1111-4111-8111-111111111111', accountId = '22222222-2222-4222-8222-222222222222'
const vesselId = '33333333-3333-4333-8333-333333333333', companyId = '66666666-6666-4666-8666-666666666666'
const at = '2026-11-21T08:00:00Z'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const catalog = (patch: Record<string, unknown> = {}) => ({
  bundles: [
    { code: 'read-only', roleId: '77777777-7777-4777-8777-777777777777', locator: '13.03 paragraph:11 (least privilege)', permissions: ['directory.read', 'crew.read'], grantable: true },
    { code: 'master', roleId: '88888888-8888-4888-8888-888888888888', locator: '13.03 §2 paragraph:25-48', permissions: ['directory.read', 'departure.readiness.read'], grantable: false }],
  permissions: [
    { code: 'crew.read', module: 'crew', decisionAuthority: false, delegable: true, grantable: true },
    { code: 'departure.decide', module: 'departure', decisionAuthority: true, delegable: true, grantable: false },
    { code: 'departure.readiness.read', module: 'departure', decisionAuthority: false, delegable: true, grantable: false },
    { code: 'directory.read', module: 'directory', decisionAuthority: false, delegable: false, grantable: true }],
  canManage: true, canSecuritySuspend: false, grantorTenantWideRead: false, grantorTenantWideManage: true,
  vessels: [{ id: vesselId, code: 'DEMO-SHIP', name: 'FICTIONAL ship', kind: 'Ship' }], companies: [{ id: companyId, code: 'DEMO', name: 'FICTIONAL company' }],
  delegationReasons: ['PlannedAbsence', 'Handover'], trustedIssuer: 'https://idp.example.invalid', actorId, ...patch })
const summary = (patch: Record<string, unknown> = {}) => ({ id: memberId, accountId, status: 'Active', statusReason: 'AdminProvisioning', source: 'AdminProvisioned',
  managedBy: 'Database', bundles: ['read-only'], permissionCount: 2, tenantWideRead: false, tenantWideManage: false, vesselGrantCount: 1, administrator: false, self: false,
  statusChangedAt: at, version: 7, accessRevision: 0, grantRevision: 1, invitationState: null, invitationExpiresAt: null, invitationSubjectExpected: false,
  invitationDeliveryState: null, displayName: null, nameState: 'Restricted', loginEmail: null, ...patch })
const access = (patch: Record<string, unknown> = {}, member: Record<string, unknown> = {}) => ({ membership: summary(member), individualPermissions: [],
  permissions: ['crew.read', 'directory.read'], activeCompanyId: null, vesselGrants: [{ vesselId, canEdit: false }], editable: true, editBlockedReason: null,
  history: [{ revision: 1, bundles: ['read-only'], individualPermissions: [], permissionCount: 2, tenantWideRead: false, tenantWideManage: false, activeCompanyId: null,
    vesselGrantCount: 1, grantedBy: actorId, createdAt: at }], people: null, ...patch })
const fetcher = vi.fn()
let posts: { url: string; init: RequestInit }[] = []
// USER-ADMIN-03: tenant invitation settings (source default, no transport configured unless a test says so).
const invitationSettings = (patch: Record<string, unknown> = {}) => ({ lifetimeHours: 24, minHours: 1, maxHours: 168, defaultHours: 24, tenantValue: false, version: 0,
  deliveryConfigured: false, canManage: true, ...patch })
let settingsReply: unknown = invitationSettings()
let catalogStatus = 200, detail: unknown = access(), postReply: () => Response = () => json(access())
beforeEach(async () => {
  await changeAppLanguage('en', false)
  Object.defineProperty(navigator, 'onLine', { value: true, configurable: true })
  posts = []; catalogStatus = 200; detail = access(); postReply = () => json(access()); settingsReply = invitationSettings()
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId, tenantId, csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (init?.method === 'POST') { posts.push({ url, init }); return postReply() }
    if (url.endsWith('memberships/invitation-settings')) return json(settingsReply)
    if (url.endsWith('memberships/catalog')) return catalogStatus === 200 ? json(catalog()) : json({ code: 'permission_denied' }, catalogStatus)
    if (url.includes('memberships/access?')) return json({ items: [summary()], offset: 0, limit: 25, hasMore: false, total: 1 })
    if (url.endsWith(`memberships/${memberId}/access`)) return json(detail)
    if (url.endsWith(`memberships/${memberId}/delegations`)) return json([])
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
  history.replaceState(null, '', '/app/user-admin')
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })

it('rejects unknown enum values, extra members and impossible combinations', () => {
  expect(() => decodeSummary(summary({ status: 'Dormant' }))).toThrow()
  expect(() => decodeSummary({ ...summary(), issuer: 'https://idp.example.invalid' })).toThrow()
  expect(() => decodeSummary(summary({ managedBy: 'Configuration' }))).toThrow() // configuration grants carry no grant revision
  expect(() => decodeSummary(summary({ administrator: true, status: 'Suspended' }))).toThrow()
  expect(() => decodeCatalog(catalog({ bundles: [{ ...catalog().bundles[0], code: 'superuser' }] }))).toThrow()
  expect(() => decodeCatalog(catalog({ bundles: [{ ...catalog().bundles[0], permissions: ['hidden.permission'] }] }))).toThrow()
  expect(() => decodeAccess(access({ editable: true, editBlockedReason: 'self_modification' }))).toThrow()
  expect(() => decodeAccess(access({}, { id: '99999999-9999-4999-8999-999999999999' }), memberId)).toThrow()
  expect(decodeAccess(access(), memberId).membership.bundles).toEqual(['read-only'])
})

it('reads closed routes and builds the list query', () => {
  expect(readUserAdminRoute('/app/user-admin?status=Suspended&bundle=master').invalid).toBe(false)
  expect(readUserAdminRoute('/app/user-admin?status=Dormant').invalid).toBe(true)
  expect(readUserAdminRoute('/app/user-admin?extra=1').invalid).toBe(true)
  expect(readUserAdminRoute(`/app/user-admin/${memberId}`)).toEqual({ view: 'detail', id: memberId, invalid: false })
  expect(readUserAdminRoute('/app/user-admin/new').view).toBe('new')
  expect(readUserAdminRoute('/app/user-admin/not-a-guid').invalid).toBe(true)
  expect(listPath({ status: 'Active', bundle: 'master', q: ' abc ', offset: 25 })).toBe('memberships/access?status=Active&bundle=master&q=abc&offset=25&limit=25')
  // UXF-09: the grid page size travels as limit (10/25/50/100 only).
  expect(readUserAdminRoute('/app/user-admin?limit=50')).toEqual({ view: 'list', query: { status: '', bundle: '', q: '', offset: 0, limit: 50 }, invalid: false })
  expect(readUserAdminRoute('/app/user-admin?limit=7').invalid).toBe(true)
  expect(listPath({ status: '', bundle: '', q: '', offset: 0, limit: 50 })).toBe('memberships/access?offset=0&limit=50')
})

// UXF-09: the member list is the standard grid in server mode: server count, page size and pager. QA-UXF-09: no CSV export (no export
// permission and no server export audit record for the member list yet).
it('pages the member grid on the server, changes the page size and offers no export', async () => {
  const user = userEvent.setup()
  render(<UserAdminWorkspace/>)
  const list = await screen.findByRole('region', { name: 'Members' })
  expect(list.querySelector('[data-slot=entity-grid]')).not.toBeNull()
  await user.selectOptions(within(list).getByLabelText('Per page'), '50')
  await waitFor(() => expect(fetcher.mock.calls.some(([url]) => String(url).endsWith('memberships/access?offset=0&limit=50'))).toBe(true))
  expect(window.location.search).toBe('?limit=50')
  expect(within(await screen.findByRole('region', { name: 'Members' })).queryByRole('button', { name: /export/i })).toBeNull()
  expect(fetcher.mock.calls.some(([url]) => String(url).endsWith('limit=100'))).toBe(false)
})

it('puts Cancel first and Create last in the action bar of the invitation form', async () => {
  const user = userEvent.setup()
  history.replaceState(null, '', '/app/user-admin/new')
  render(<UserAdminWorkspace/>)
  const form = await screen.findByRole('form', { name: 'Create membership' })
  const bar = within(form).getByRole('group', { name: 'Create membership' })
  expect(within(bar).getAllByRole('button').map(b => b.textContent)).toEqual(['Cancel', 'Save'])
  await user.click(within(bar).getByRole('button', { name: 'Cancel' }))
  await waitFor(() => expect(window.location.pathname).toBe('/app/user-admin'))
  expect(posts).toHaveLength(0)
})

it('shows only a forbidden message to a non-administrator and no permission names', async () => {
  catalogStatus = 403
  render(<UserAdminWorkspace/>)
  expect(await screen.findByText('You are not authorized to administer memberships.')).toBeTruthy()
  expect(document.body.textContent).not.toContain('crew.read')
  expect(document.body.textContent).not.toContain('directory.read')
  expect(fetcher.mock.calls.some(([url]) => String(url).includes('memberships/access'))).toBe(false)
})

it('lists members and sends the selected filters as the server query', async () => {
  const user = userEvent.setup()
  render(<UserAdminWorkspace/>)
  const list = await screen.findByRole('region', { name: 'Members' })
  // QA-014: no account reference, grant-source badge or permission count on the row; one status badge.
  expect(within(list).queryByText('22222222')).toBeNull()
  expect(within(list).queryByText('Managed here')).toBeNull()
  expect(list.querySelectorAll('tr[data-row-key] [data-status]')).toHaveLength(1)
  // QA-010: one toolbar line; a choice applies at once (no Apply button), the search applies on Enter, Clear resets all three.
  const filters = async () => { await waitFor(() => expect(screen.getByTestId('user-admin').getAttribute('aria-busy')).toBe('false')); return screen.getByRole('search', { name: 'Search' }) }
  expect(within(await filters()).queryByRole('button', { name: 'Apply' })).toBeNull()
  await user.selectOptions(within(await filters()).getByLabelText('Status'), 'Suspended')
  await waitFor(() => expect(window.location.search).toBe('?status=Suspended'))
  await user.selectOptions(within(await filters()).getByLabelText('Role bundle'), 'master')
  await waitFor(() => expect(window.location.search).toBe('?status=Suspended&bundle=master'))
  await user.type(within(await filters()).getByRole('searchbox'), 'abc{Enter}')
  await waitFor(() => expect(fetcher.mock.calls.some(([url]) => String(url).endsWith('memberships/access?status=Suspended&bundle=master&q=abc&offset=0&limit=25'))).toBe(true))
  expect(window.location.search).toBe('?status=Suspended&bundle=master&q=abc')
  await user.click(within(await filters()).getByRole('button', { name: 'Clear' }))
  await waitFor(() => expect(window.location.search).toBe(''))
})

// UAT QA-003 review: the server searches from 2 characters and tells when the name search read only part of the person links.
it('decodes searchIncomplete strictly and keeps a one-character search off the server with a short note', async () => {
  const base = { items: [summary()], offset: 0, limit: 25, hasMore: false, total: 1 }
  expect(decodePage(base).searchIncomplete).toBe(false)
  expect(decodePage({ ...base, searchIncomplete: true }).searchIncomplete).toBe(true)
  expect(() => decodePage({ ...base, searchIncomplete: 'yes' })).toThrow()
  const user = userEvent.setup()
  render(<UserAdminWorkspace/>)
  await screen.findByRole('region', { name: 'Members' })
  await waitFor(() => expect(screen.getByTestId('user-admin').getAttribute('aria-busy')).toBe('false'))
  await user.type(within(screen.getByRole('search', { name: 'Search' })).getByRole('searchbox'), 'a{Enter}')
  expect(await screen.findByTestId('user-admin-search-short')).toHaveTextContent('at least 2 characters')
  expect(fetcher.mock.calls.some(([url]) => String(url).includes('q=a&'))).toBe(false)
})

it('creates a membership with only grantable bundles, CSRF and an idempotency key, then shows field errors', async () => {
  const user = userEvent.setup()
  history.replaceState(null, '', '/app/user-admin/new')
  postReply = () => json({ code: 'validation_failed', errors: { permissions: ['exceeds_grantor_authority'] } }, 400)
  render(<UserAdminWorkspace/>)
  const form = await screen.findByRole('form', { name: 'Create membership' })
  // The account belongs to the product's own sign-in: no issuer and no subject is asked for, and no source locator is shown.
  expect(within(form).queryByLabelText(/IdP|issuer|subject/i)).toBeNull()
  expect(form.textContent).not.toMatch(/paragraph|§|13\.03/)
  expect((within(form).getByLabelText(/^Master/) as HTMLInputElement).disabled).toBe(true)
  // PO6-B: a permission is named and described in the reader's language; its code is under the technical details only.
  expect((within(form).getByLabelText(/^Decide departure/) as HTMLInputElement).disabled).toBe(true)
  expect(form.querySelector('[data-permission="departure.decide"] .user-admin-perm-desc')!.textContent!.length).toBeGreaterThan(10)
  expect(within(form).queryByLabelText(/departure\.decide/)).toBeNull()
  expect(form).not.toHaveTextContent('No explanation is available for this code')
  const edit = () => within(form).getAllByLabelText('Can edit')[0] as HTMLInputElement
  expect(edit()).toBeDisabled(); expect(edit()).toHaveAccessibleDescription(/DEMO-SHIP/)
  // Save is open from the start; without a bundle it names the gap, takes the focus there and sends nothing.
  expect(within(form).queryByText(/^Fix /)).toBeNull(); await user.click(within(form).getByRole('button', { name: 'Save' }))
  expect(posts).toHaveLength(0); expect(within(form).getByRole('group', { name: 'Fix 1 field' })).toHaveFocus()
  await user.click(within(form).getByRole('link', { name: /Role bundles/ })); expect(within(form).getByLabelText(/^Read-only/)).toHaveFocus()
  await user.click(within(form).getByLabelText(/^Read-only/)); expect(within(form).queryByText(/^Fix /)).toBeNull()
  await user.click(within(form).getByLabelText(/DEMO-SHIP/))
  await user.click(within(form).getByRole('button', { name: 'Save' }))
  await waitFor(() => expect(posts).toHaveLength(1))
  const sent = posts[0]
  expect(sent.url).toBe('/api/v1/memberships')
  const headers = sent.init.headers as Record<string, string>
  expect(headers['X-CSRF-TOKEN']).toBe('synthetic-only')
  expect(headers['Idempotency-Key'].length).toBeGreaterThanOrEqual(16)
  expect(JSON.parse(String(sent.init.body))).toEqual({ issuer: 'https://idp.example.invalid', subject: null, bundles: ['read-only'], permissions: [],
    tenantWideRead: false, tenantWideManage: false, activeCompanyId: null, vesselGrants: [{ vesselId, canEdit: false }] })
  await waitFor(() => expect(document.querySelector('[data-notice=refused]')).not.toBeNull())
  expect(document.querySelector('[data-notice]')!.textContent).toContain('Permissions: Exceeds your own authority')
})

it('hides the grant editor for the own membership and explains why', async () => {
  history.replaceState(null, '', `/app/user-admin/${memberId}`)
  detail = access({ editable: false, editBlockedReason: 'self_modification' }, { self: true })
  render(<UserAdminWorkspace/>)
  expect(await screen.findByText('This is your own membership. Another administrator must change it.')).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'Edit grant' })).toBeNull()
  expect(screen.queryByRole('button', { name: 'Suspend' })).toBeNull()
})

it('shows a conflict with a reload action when the grant revision is stale', async () => {
  const user = userEvent.setup()
  history.replaceState(null, '', `/app/user-admin/${memberId}`)
  postReply = () => json({ code: 'version_conflict' }, 409)
  render(<UserAdminWorkspace/>)
  await user.click(await screen.findByRole('button', { name: 'Edit grant' }))
  await user.click(screen.getByRole('button', { name: 'Save' }))
  await waitFor(() => expect(posts).toHaveLength(1))
  expect(posts[0].url).toBe(`/api/v1/memberships/${memberId}/grant`)
  expect(JSON.parse(String(posts[0].init.body)).expectedVersion).toBe(1)
  await waitFor(() => expect(document.querySelector('[data-notice=conflict]')).not.toBeNull())
  expect(document.querySelector('[data-code]')?.getAttribute('data-code')).toBe('version_conflict')
  expect(screen.getByRole('button', { name: 'Reload current state' })).toBeTruthy()
})

// UAT4 item 1: a business 409 reads its own sentence; only a version conflict offers the reload action. The raw code is never shown.
it('shows a business 409 as its own sentence without the reload action', async () => {
  const user = userEvent.setup()
  history.replaceState(null, '', `/app/user-admin/${memberId}`)
  postReply = () => json({ code: 'invalid_state' }, 409)
  render(<UserAdminWorkspace/>)
  await user.click(await screen.findByRole('button', { name: 'Edit grant' }))
  await user.click(screen.getByRole('button', { name: 'Save' }))
  await waitFor(() => expect(document.querySelector('[data-notice=business]')).not.toBeNull())
  const notice = document.querySelector('[data-notice=business]') as HTMLElement
  expect(notice.textContent).toContain("This action is not possible in the record's current state.")
  expect(notice.textContent).not.toContain('invalid_state')
  expect(notice.textContent).not.toContain('The record changed meanwhile')
  expect(screen.queryByRole('button', { name: 'Reload current state' })).toBeNull()
})

// USER-ADMIN-02: invitation state, one-time link and reissue. The token below is synthetic and grants nothing.
const token = 'pi1.55555555555545558555555555555555.' + 'A'.repeat(43)
const invited = (patch: Record<string, unknown> = {}) => summary({ status: 'Invited', statusReason: 'AdminInvitation', invitationState: 'Pending',
  invitationExpiresAt: '2026-11-28T08:00:00Z', ...patch })

it('decodes invitation states and the one-time token strictly', () => {
  expect(decodeSummary(invited()).invitationState).toBe('Pending')
  expect(() => decodeSummary(invited({ invitationState: null, invitationExpiresAt: null }))).toThrow() // an invited membership has its invitation
  expect(() => decodeSummary(invited({ invitationState: 'Lost' }))).toThrow()
  expect(() => decodeSummary(invited({ source: 'ConfigurationImport', managedBy: 'Configuration', grantRevision: null, bundles: [] }))).toThrow()
  expect(() => decodeSummary(summary({ invitationSubjectExpected: true }))).toThrow()
  const issue = decodeInvitationIssue({ membership: access({}, invited()), invitationToken: token, expiresAt: '2026-11-28T08:00:00Z' })
  expect(issue.token).toBe(token)
  expect(decodeInvitationIssue({ membership: access({}, invited()), invitationToken: null, expiresAt: null }).token).toBeNull()
  expect(() => decodeInvitationIssue({ membership: access({}, invited()), invitationToken: 'pi1.short', expiresAt: '2026-11-28T08:00:00Z' })).toThrow()
  expect(() => decodeInvitationIssue({ membership: access({}, invited()), invitationToken: token, expiresAt: null })).toThrow()
})

it('invites without a subject, then shows the one-time link with copy and never grants before acceptance', async () => {
  const user = userEvent.setup()
  const writeText = vi.fn(async () => undefined)
  Object.defineProperty(navigator, 'clipboard', { value: { writeText }, configurable: true })
  history.replaceState(null, '', '/app/user-admin/new')
  detail = access({}, invited())
  postReply = () => json({ membership: access({}, invited()), invitationToken: token, expiresAt: '2026-11-28T08:00:00Z' })
  render(<UserAdminWorkspace/>)
  const form = await screen.findByRole('form', { name: 'Create membership' })
  await user.click(within(form).getByLabelText(/^Read-only/))
  await user.click(within(form).getByLabelText('Tenant-wide manage'))
  await user.click(within(form).getByRole('button', { name: 'Save' }))
  await waitFor(() => expect(posts).toHaveLength(1))
  expect(JSON.parse(String(posts[0].init.body)).subject).toBeNull()
  await waitFor(() => expect(window.location.pathname).toBe(`/app/user-admin/${memberId}`))
  const link = await screen.findByRole('textbox', { name: 'Invitation link' }) as HTMLInputElement
  expect(link.value).toBe(`${window.location.origin}/app/accept-invitation#token=${encodeURIComponent(token)}`)
  expect(new URL(link.value).search).toBe('') // QA N1: the token is never in the query string
  expect(document.querySelector('[data-invitation-state=Pending]')?.textContent).toContain('Invitation pending')
  expect(document.querySelector('[data-status=Invited]')).not.toBeNull()
  await user.click(screen.getByRole('button', { name: 'Copy invitation link' }))
  expect(writeText).toHaveBeenCalledWith(link.value)
  expect(await screen.findByText('Invitation link copied.')).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'Suspend' })).toBeNull()
  expect(screen.getByRole('button', { name: 'Revoke invitation' })).toBeTruthy()
})

it('reissues an expired invitation with the membership version and hides the old link', async () => {
  const user = userEvent.setup()
  history.replaceState(null, '', `/app/user-admin/${memberId}`)
  detail = access({}, invited({ invitationState: 'Expired' }))
  postReply = () => json({ membership: access({}, invited()), invitationToken: token, expiresAt: '2026-11-28T08:00:00Z' })
  render(<UserAdminWorkspace/>)
  expect(await screen.findByText('Invitation expired')).toBeTruthy()
  expect(screen.queryByRole('textbox', { name: 'Invitation link' })).toBeNull() // the server keeps only a hash; nothing to show
  await user.click(screen.getByRole('button', { name: 'Create a new invitation link' }))
  await waitFor(() => expect(posts).toHaveLength(1))
  expect(posts[0].url).toBe(`/api/v1/memberships/${memberId}/invitation`)
  expect(JSON.parse(String(posts[0].init.body))).toEqual({ expectedVersion: 7 })
  expect(((await screen.findByRole('textbox', { name: 'Invitation link' })) as HTMLInputElement).value).toContain(encodeURIComponent(token))
})

// INVITE-RATELIMIT-FOLLOWUPS: a 429 is a definite refusal (nothing was changed), never an uncertain outcome.
it('shows a rate-limited reissue as refused with the request_limit message and no link', async () => {
  const user = userEvent.setup()
  history.replaceState(null, '', `/app/user-admin/${memberId}`)
  detail = access({}, invited({ invitationState: 'Expired' }))
  postReply = () => new Response(JSON.stringify({ code: 'request_limit' }), { status: 429, headers: { 'Content-Type': 'application/problem+json', 'Retry-After': '120' } })
  render(<UserAdminWorkspace/>)
  await user.click(await screen.findByRole('button', { name: 'Create a new invitation link' }))
  await waitFor(() => expect(document.querySelector('[data-notice=refused]')).not.toBeNull())
  expect(document.querySelector('[data-code]')?.getAttribute('data-code')).toBe('request_limit')
  expect(screen.getByText('Too many requests in a short time. Wait a few minutes and try again.')).toBeTruthy()
  expect(document.querySelector('[data-notice=uncertain]')).toBeNull()
  expect(screen.queryByRole('textbox', { name: 'Invitation link' })).toBeNull()
})

// Invite QA N2 (followups-20261123): a 429 answering the retry of an uncertain reissue keeps the outcome uncertain and the
// same Idempotency-Key, so the next retry replays instead of issuing a second invitation.
it('keeps an uncertain reissue retryable with the same key when the retry is rate limited', async () => {
  const user = userEvent.setup()
  history.replaceState(null, '', `/app/user-admin/${memberId}`)
  detail = access({}, invited({ invitationState: 'Expired' }))
  postReply = () => json({ code: 'unexpected' }, 500)
  render(<UserAdminWorkspace/>)
  await user.click(await screen.findByRole('button', { name: 'Create a new invitation link' }))
  await waitFor(() => expect(document.querySelector('[data-notice=uncertain]')).not.toBeNull())
  postReply = () => new Response(JSON.stringify({ code: 'request_limit' }), { status: 429, headers: { 'Content-Type': 'application/problem+json', 'Retry-After': '120' } })
  await user.click(screen.getByRole('button', { name: 'Retry' }))
  await waitFor(() => expect(document.querySelector('[data-code=request_limit]')).not.toBeNull())
  expect(document.querySelector('[data-notice=uncertain]')).not.toBeNull()
  expect(screen.getByRole('button', { name: 'Retry' })).toBeTruthy()
  const keys = posts.map(p => (p.init.headers as Record<string, string>)['Idempotency-Key'])
  expect(keys).toHaveLength(2)
  expect(keys[1]).toBe(keys[0])
})

// USER-ADMIN-03: e-mail delivery status (outbox) and the tenant invitation lifetime. Synthetic .invalid address only.
it('decodes delivery states and invitation settings strictly', () => {
  expect(decodeSummary(invited({ invitationDeliveryState: 'SENT' })).invitationDeliveryState).toBe('SENT')
  expect(() => decodeSummary(invited({ invitationDeliveryState: 'DELIVERED' }))).toThrow() // no invented "delivered" state
  expect(() => decodeSummary(summary({ invitationDeliveryState: 'QUEUED' }))).toThrow() // delivery without an invitation
  expect(decodeInvitationSettings(invitationSettings()).lifetimeHours).toBe(24)
  expect(decodeInvitationSettings(invitationSettings({ lifetimeHours: 48, tenantValue: true, version: 9 })).lifetimeHours).toBe(48)
  expect(() => decodeInvitationSettings(invitationSettings({ lifetimeHours: 169, tenantValue: true, version: 9 }))).toThrow()
  expect(() => decodeInvitationSettings(invitationSettings({ lifetimeHours: 48 }))).toThrow() // a non-default value needs a tenant row
  expect(() => decodeInvitationSettings({ ...invitationSettings(), smtpHost: 'mail.example.invalid' })).toThrow()
  expect(plausibleEmail('invitee@example.invalid')).toBe(true)
  expect(plausibleEmail('Invitee <invitee@example.invalid>')).toBe(false)
  expect(plausibleEmail('invitee@example.invalid\r\nBcc: x@example.invalid')).toBe(false)
  // QA L3: the same refusals as the server's ValidEmail.
  for (const bad of ['.lead@example.invalid', 'trail.@example.invalid', 'dou..ble@example.invalid', 'a@example.123', 'a@-bad.example.invalid',
    'a@[127.0.0.1]', 'ünï@example.invalid', 'a@b', ' a@example.invalid', 'x'.repeat(65) + '@example.invalid']) expect(plausibleEmail(bad)).toBe(false)
  expect(plausibleEmail('first.last+tag@sub.example.invalid')).toBe(true)
})

it('shows e-mail delivery status on the list and never presents SENT as accepted', async () => {
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId, tenantId, csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (init?.method === 'POST') { posts.push({ url, init }); return postReply() }
    if (url.endsWith('memberships/invitation-settings')) return json(settingsReply)
    if (url.endsWith('memberships/catalog')) return json(catalog())
    if (url.includes('memberships/access?')) return json({ items: [invited({ invitationDeliveryState: 'SENT' }),
      invited({ id: '99999999-9999-4999-8999-999999999999', invitationDeliveryState: 'NOT_CONFIGURED' })], offset: 0, limit: 25, hasMore: false, total: 2 })
    return json({}, 404)
  })
  render(<UserAdminWorkspace/>)
  expect(await screen.findByText('E-mail accepted by the mail server')).toBeTruthy()
  expect(screen.getByText('E-mail not configured')).toBeTruthy()
  expect(document.querySelectorAll('[data-invitation=Pending]')).toHaveLength(2) // still pending until the person accepts
  expect(document.querySelector('[data-delivery=SENT]')).not.toBeNull()
})

it('sends the optional e-mail recipient with create and keeps the copy link when delivery is not configured', async () => {
  const user = userEvent.setup()
  history.replaceState(null, '', '/app/user-admin/new')
  detail = access({}, invited({ invitationDeliveryState: 'NOT_CONFIGURED' }))
  postReply = () => json({ membership: access({}, invited({ invitationDeliveryState: 'NOT_CONFIGURED' })), invitationToken: token, expiresAt: '2026-11-28T08:00:00Z' })
  render(<UserAdminWorkspace/>)
  const form = await screen.findByRole('form', { name: 'Create membership' })
  expect(within(form).getByText('E-mail delivery is not configured for this installation. Copy the link and hand it over yourself.')).toBeTruthy()
  const email = within(form).getByLabelText('Send the invitation by e-mail to (optional)')
  await user.type(email, 'not an address')
  await user.click(within(form).getByLabelText(/^Read-only/))
  await user.click(within(form).getByLabelText('Tenant-wide manage'))
  await user.click(within(form).getByRole('button', { name: 'Save' })); expect(posts).toHaveLength(0)
  expect(email).toHaveAttribute('aria-invalid', 'true'); expect(email).toHaveAccessibleDescription(/Invalid/i)
  await user.clear(email); await user.type(email, 'invitee@example.invalid')
  await user.click(within(form).getByRole('button', { name: 'Save' }))
  await waitFor(() => expect(posts).toHaveLength(1))
  expect(JSON.parse(String(posts[0].init.body)).deliveryEmail).toBe('invitee@example.invalid')
  expect(await screen.findByRole('textbox', { name: 'Invitation link' })).toBeTruthy()
  expect(document.querySelector('[data-delivery-state=NOT_CONFIGURED]')).not.toBeNull()
  expect(window.sessionStorage.length + window.localStorage.length).toBe(0) // the address is never stored client-side
})

it('reissues with an e-mail recipient only when one is entered', async () => {
  const user = userEvent.setup()
  settingsReply = invitationSettings({ deliveryConfigured: true })
  history.replaceState(null, '', `/app/user-admin/${memberId}`)
  detail = access({}, invited({ invitationState: 'Expired', invitationDeliveryState: 'FAILED' }))
  postReply = () => json({ membership: access({}, invited({ invitationDeliveryState: 'QUEUED' })), invitationToken: token, expiresAt: '2026-11-28T08:00:00Z' })
  render(<UserAdminWorkspace/>)
  await waitFor(() => expect(document.querySelector('[data-delivery-state=FAILED]')?.textContent).toContain('E-mail failed'))
  await user.type(screen.getByLabelText('Send the invitation by e-mail to (optional)'), 'invitee@example.invalid')
  await user.click(screen.getByRole('button', { name: 'Create a new invitation link' }))
  await waitFor(() => expect(posts).toHaveLength(1))
  expect(JSON.parse(String(posts[0].init.body))).toEqual({ expectedVersion: 7, deliveryEmail: 'invitee@example.invalid' })
})

it('changes the tenant invitation lifetime within 1-168 hours with the settings version', async () => {
  const user = userEvent.setup()
  settingsReply = invitationSettings({ lifetimeHours: 48, tenantValue: true, version: 9 })
  postReply = () => json(invitationSettings({ lifetimeHours: 72, tenantValue: true, version: 10 }))
  // QA-013: the lifetime is a system parameter (Settings › System › Parameters), changed there and not on the member list.
  render(<InvitationLifetimeSetting user={{ authenticated: true, canRead: true, actorId, tenantId, csrfToken: 'synthetic-only' } as never} offline={false}/>)
  const input = await screen.findByLabelText('Lifetime (hours)') as HTMLInputElement
  expect(input.value).toBe('48')
  const save = screen.getByRole('button', { name: 'Save lifetime' }) as HTMLButtonElement
  await user.clear(input); await user.type(input, '169')
  expect(save.disabled).toBe(true)
  await user.clear(input); await user.type(input, '0')
  expect(save.disabled).toBe(true)
  await user.clear(input); await user.type(input, '72')
  await user.click(save)
  await waitFor(() => expect(posts).toHaveLength(1))
  expect(posts[0].url).toBe('/api/v1/memberships/invitation-settings')
  expect(JSON.parse(String(posts[0].init.body))).toEqual({ expectedVersion: 9, lifetimeHours: 72 })
})

it('shows the lifetime read-only to a reader without manage authority', async () => {
  settingsReply = invitationSettings({ canManage: false })
  render(<InvitationLifetimeSetting user={null} offline={false}/>)
  expect(await screen.findByText(/source default \(24 h\)/)).toBeTruthy()
  expect(screen.queryByLabelText('Lifetime (hours)')).toBeNull()
})

it('keeps the lifetime off the member list and shows it read-only in the invitation form (QA-013)', async () => {
  settingsReply = invitationSettings({ lifetimeHours: 48, tenantValue: true, version: 9 })
  const first = render(<UserAdminWorkspace/>)
  await screen.findByRole('region', { name: 'Members' })
  expect(screen.queryByLabelText('Lifetime (hours)')).toBeNull()
  expect(screen.queryByRole('button', { name: 'Save lifetime' })).toBeNull()
  first.unmount()
  history.replaceState(null, '', '/app/user-admin/new')
  const { unmount } = render(<UserAdminWorkspace/>)
  const form = await screen.findByRole('form', { name: 'Create membership' })
  expect(form.querySelector('[data-lifetime="48"]')?.textContent).toContain('valid for 48 hours')
  expect(within(form).queryByLabelText('Lifetime (hours)')).toBeNull()
  unmount()
})

it('names a pending invitation as an invited person and folds the technical facts of a member (QA-014)', async () => {
  detail = access({}, invited({ nameState: 'NotLinked' }))
  history.replaceState(null, '', `/app/user-admin/${memberId}`)
  render(<UserAdminWorkspace/>)
  const panel = await screen.findByTestId('user-admin-panel')
  expect(within(panel).getByRole('heading', { name: 'Invited person (not accepted yet)' })).toBeTruthy()
  const summaryRegion = within(panel).getByRole('region', { name: 'Membership' })
  expect(summaryRegion.querySelectorAll('[data-slot="badge"], [data-status]').length).toBeLessThanOrEqual(1)
  const support = summaryRegion.querySelector('[data-state="support-facts"]')!
  expect(support.closest('details')).not.toBeNull()
  expect(support.textContent).toContain(accountId)
  expect(support.textContent).toContain('AdminInvitation')
  expect(summaryRegion.textContent).not.toContain('audit.read')
  expect(summaryRegion.textContent).not.toContain('No description for this code')
  expect(within(panel).getByRole('button', { name: /Back to list/ })).toBeTruthy()
})

// UAT5-SCREENS-20261207 (PO 021): members by person name in a grid with a side panel; an unnamed account is never shown by its id.
it('decodes person labels strictly: a name only with Visible', () => {
  expect(decodeSummary(summary({ displayName: 'Synthetic Person', nameState: 'Visible' })).displayName).toBe('Synthetic Person')
  expect(() => decodeSummary(summary({ displayName: 'Synthetic Person', nameState: 'Restricted' }))).toThrow()
  expect(() => decodeSummary(summary({ displayName: null, nameState: 'Visible' }))).toThrow()
  expect(() => decodeSummary(summary({ nameState: 'Guessed' }))).toThrow()
  expect(decodeAccess(access({ people: [{ accountId: actorId, displayName: null, nameState: 'NotLinked' }] })).people).toHaveLength(1)
})

it('shows members by name in the grid and opens one in the side panel with named grantors', async () => {
  const user = userEvent.setup()
  const other = '99999999-9999-4999-8999-999999999999', grantorAccount = '77777777-1111-4111-8111-777777777777'
  fetcher.mockImplementation(async (url: string) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId, tenantId, csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (url.endsWith('memberships/invitation-settings')) return json(settingsReply)
    if (url.endsWith('memberships/catalog')) return json(catalog())
    if (url.includes('memberships/access?')) return json({ items: [summary({ displayName: 'Synthetic Person', nameState: 'Visible' }),
      summary({ id: other, accountId: '88888888-8888-4888-8888-888888888888', nameState: 'NotLinked' })], offset: 0, limit: 25, hasMore: false, total: 2 })
    if (url.endsWith(`memberships/${memberId}/access`)) return json(access({ history: [{ revision: 1, bundles: ['read-only'], individualPermissions: [], permissionCount: 2,
      tenantWideRead: false, tenantWideManage: false, activeCompanyId: null, vesselGrantCount: 1, grantedBy: grantorAccount, createdAt: at }],
      people: [{ accountId: grantorAccount, displayName: null, nameState: 'Restricted' }] }, { displayName: 'Synthetic Person', nameState: 'Visible' }))
    if (url.endsWith(`memberships/${memberId}/delegations`)) return json([])
    return json({}, 404)
  })
  render(<UserAdminWorkspace/>)
  const list = await screen.findByRole('region', { name: 'Members' })
  expect(within(list).getByRole('button', { name: 'Synthetic Person' })).toBeTruthy()
  expect(within(list).getByRole('button', { name: 'No linked person record' })).toBeTruthy()
  expect(within(list).queryByRole('button', { name: /88888888/ })).toBeNull()
  await user.click(within(list).getByRole('button', { name: 'Synthetic Person' }))
  await waitFor(() => expect(window.location.pathname).toBe(`/app/user-admin/${memberId}`))
  const panel = await screen.findByTestId('user-admin-panel')
  expect(within(panel).getByRole('heading', { name: 'Synthetic Person' })).toBeTruthy()
  expect(panel.querySelector(`[data-granted-by="${grantorAccount}"]`)?.textContent).toBe('Person with hidden name')
  expect(screen.getByRole('region', { name: 'Members' })).toBeTruthy() // the grid stays beside the panel
})

// IDENTITY-ADOPT (PO 13.12.2026): nobody is invisible. A configuration-managed member is listed with the operator badge, an
// account without a linked person reads by its sign-in e-mail, and a grant written by the operator command names no account.
it('lists configuration-managed members with the operator badge and names accounts by their sign-in e-mail', async () => {
  const user = userEvent.setup()
  const configured = '99999999-9999-4999-8999-999999999999'
  fetcher.mockImplementation(async (url: string) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId, tenantId, csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (url.endsWith('memberships/invitation-settings')) return json(settingsReply)
    if (url.endsWith('memberships/catalog')) return json(catalog())
    if (url.includes('memberships/access?')) return json({ items: [summary({ nameState: 'NotLinked', loginEmail: 'adopted.admin@uat.invalid' }),
      summary({ id: configured, accountId: '88888888-8888-4888-8888-888888888888', source: 'ConfigurationImport', statusReason: 'ConfigurationImport',
        managedBy: 'Configuration', bundles: [], grantRevision: null, nameState: 'NotLinked', loginEmail: 'approver.onay@uat.invalid' })],
      offset: 0, limit: 25, hasMore: false, total: 2 })
    if (url.endsWith(`memberships/${memberId}/access`)) return json(access({ history: [{ revision: 1, bundles: ['read-only'], individualPermissions: [], permissionCount: 2,
      tenantWideRead: false, tenantWideManage: false, activeCompanyId: null, vesselGrantCount: 1, grantedBy: null, createdAt: at }] },
      { nameState: 'NotLinked', loginEmail: 'adopted.admin@uat.invalid' }))
    if (url.endsWith(`memberships/${memberId}/delegations`)) return json([])
    return json({}, 404)
  })
  render(<UserAdminWorkspace/>)
  const list = await screen.findByRole('region', { name: 'Members' })
  expect(within(list).getByRole('button', { name: 'adopted.admin@uat.invalid' })).toBeTruthy()
  expect(within(list).getByRole('button', { name: 'approver.onay@uat.invalid' })).toBeTruthy()
  expect(within(list).queryByRole('button', { name: 'No linked person record' })).toBeNull()
  // QA-014: the grant source is a fact of the record, not a badge on the row.
  expect(list.querySelector('[data-managed]')).toBeNull()
  // QA-UXF-09: the member list offers no CSV export, so no sign-in e-mail can leave through one.
  expect(within(list).queryByRole('button', { name: /export/i })).toBeNull()
  await user.click(within(list).getByRole('button', { name: 'adopted.admin@uat.invalid' }))
  const panel = await screen.findByTestId('user-admin-panel')
  expect(panel.querySelector('[data-granted-by="operator"]')?.textContent).toBe('Operator command (adopted from configuration)')
})

it('decodes the sign-in e-mail strictly and a grant revision without a granting account', () => {
  expect(decodeSummary(summary({ loginEmail: 'person@example.invalid' })).loginEmail).toBe('person@example.invalid')
  expect(() => decodeSummary(summary({ loginEmail: '' }))).toThrow()
  expect(() => decodeSummary(summary({ loginEmail: 'no-at-sign' }))).toThrow()
  const withoutEmail: Record<string, unknown> = summary(); delete withoutEmail.loginEmail
  expect(() => decodeSummary(withoutEmail)).toThrow()
  expect(decodeAccess(access({ history: [{ ...access().history[0], grantedBy: null }] })).history[0].grantedBy).toBeNull()
  expect(() => decodeAccess(access({ history: [{ ...access().history[0], grantedBy: 'system:operator-cli' }] }))).toThrow()
})

it('gives every member the standard row commands and never a delete; Edit opens the grant editor of the record', async () => {
  const user = userEvent.setup()
  render(<UserAdminWorkspace/>)
  const list = await screen.findByRole('region', { name: 'Members' })
  expect(within(list).getByRole('button', { name: 'New' })).toBeEnabled()
  const line = within(list.querySelector(`tr[data-row-key="${memberId}"]`) as HTMLElement)
  await user.click(line.getByRole('button', { name: /Actions for/ }))
  expect(line.getAllByRole('listitem').map(i => i.querySelector('button')!.dataset.command)).toEqual(['view', 'edit', 'retire'])
  await user.click(line.getByRole('button', { name: 'Edit' }))
  expect(await screen.findByRole('form', { name: 'Edit grant' })).toBeInTheDocument()
})

// PO6-B (PO UAT 23.12.2026): the individual permission picker is grouped, searchable and folded; the codes sit under "Technical details".
it('searches the individual permissions by translated name and shows only the selected ones on request', async () => {
  const user = userEvent.setup()
  history.replaceState(null, '', '/app/user-admin/new')
  render(<UserAdminWorkspace/>)
  const form = await screen.findByRole('form', { name: 'Create membership' })
  const picker = form.querySelector('.user-admin-perm-picker') as HTMLElement
  expect(picker.querySelectorAll('details[open]')).toHaveLength(0)
  await user.type(within(picker).getByRole('searchbox', { name: 'Search permissions' }), 'decide departure')
  const shown = [...picker.querySelectorAll('[data-permission]')].map(li => li.getAttribute('data-permission'))
  expect(shown).toEqual(['departure.decide'])
  expect(picker.querySelector('details[data-module="departure"]')).toHaveAttribute('open')
  await user.clear(within(picker).getByRole('searchbox', { name: 'Search permissions' }))
  await user.click(within(picker).getByLabelText('Only selected'))
  expect(within(picker).getByText('No permission matches the search.')).toBeVisible()
  await user.click(within(picker).getByLabelText('Only selected'))
  await user.click(within(picker).getByRole('button', { name: 'Expand all' }))
  expect(picker.querySelectorAll('details[open]').length).toBeGreaterThan(0)
  await user.click(within(picker).getByRole('button', { name: 'Collapse all' }))
  expect(picker.querySelectorAll('details[open]')).toHaveLength(0)
  expect(picker).not.toHaveTextContent('No explanation is available for this code')
})

// PO6-D (PO UAT 23.12.2026 "Sıralama yok"): the member columns sort the page in view; the server query does not change.
it('PO6-D: offers sortable member columns and sorts the page without a new server read', async () => {
  fetcher.mockImplementation(async (url: string) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId, tenantId, csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (url.endsWith('memberships/invitation-settings')) return json(settingsReply)
    if (url.endsWith('memberships/catalog')) return json(catalog())
    if (url.includes('memberships/access?')) return json({ items: [summary({ permissionCount: 2 }), summary({ id: '99999999-9999-4999-8999-999999999999', accountId: '99999999-9999-4999-8999-999999999998', permissionCount: 9 })], offset: 0, limit: 25, hasMore: false, total: 2 })
    return json({}, 404)
  })
  const user = userEvent.setup()
  render(<UserAdminWorkspace/>)
  const list = await screen.findByRole('region', { name: 'Members' })
  await waitFor(() => expect(list.querySelectorAll('tr[data-row-key]')).toHaveLength(2))
  const sorts = [...list.querySelectorAll<HTMLButtonElement>('.entity-grid__sort')]
  expect(sorts.length).toBeGreaterThanOrEqual(5)
  const reads = fetcher.mock.calls.filter(([url]) => String(url).includes('memberships/access?')).length
  const count = sorts.find(b => b.closest('th')!.textContent!.includes('Permission'))!
  await user.click(count); await user.click(count)
  expect(count.closest('th')).toHaveAttribute('aria-sort', 'descending')
  expect([...list.querySelectorAll('tr[data-row-key]')].map(r => r.getAttribute('data-row-key'))[0]).toBe('99999999-9999-4999-8999-999999999999')
  expect(fetcher.mock.calls.filter(([url]) => String(url).includes('memberships/access?')).length).toBe(reads)
})
