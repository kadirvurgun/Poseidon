import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { LoginAsDialog, loginAs } from './LoginAsDialog'
import { AccountIdentityPanel } from './AccountIdentityPanel'
import { identityAdminCopy } from './admin/admin-shared'

// IDENTITY-LOCAL-01 IDN-06 login-as dialog and the account identity panel. Mocked API, synthetic ids only.
const actorId = '44444444-4444-4444-8444-444444444444', accountId = '22222222-2222-4222-8222-222222222222'
const at = '2026-12-09T08:00:00Z'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const t = identityAdminCopy.en
const fetcher = vi.fn()
let posts: { url: string; body: unknown }[] = []
let postReply: (url: string) => Response = () => json({})
let routes: Record<string, () => Response> = {}
beforeEach(async () => {
  await changeAppLanguage('en', false)
  Object.defineProperty(navigator, 'onLine', { value: true, configurable: true })
  posts = []; postReply = () => json({}); routes = {}
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId, csrfToken: 'synthetic-only' })
    if (init?.method && init.method !== 'GET') { posts.push({ url, body: init.body ? JSON.parse(String(init.body)) : null }); return postReply(url) }
    const hit = Object.keys(routes).find(k => url.endsWith(k))
    return hit ? routes[hit]() : json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks() })

it('sends the reason, reference and minutes, then opens the read-only session', async () => {
  const go = vi.spyOn(loginAs, 'go').mockImplementation(() => undefined)
  postReply = () => json({ impersonationId: '33333333-3333-4333-8333-333333333333', targetAccountId: accountId, expiresAt: at })
  render(<LoginAsDialog accountId={accountId} targetName="Synthetic Officer" language="en" maxMinutes={20} onClose={() => undefined}/>)
  const dialog = screen.getByRole('dialog', { name: 'View as Synthetic Officer' })
  expect(dialog).toHaveTextContent('READ-ONLY')
  expect(within(dialog).getByLabelText(t.loginAsReason)).toHaveFocus()
  expect(within(dialog).getByRole('button', { name: t.loginAsStart })).toBeDisabled()
  await userEvent.selectOptions(within(dialog).getByLabelText(t.loginAsReason), 'Troubleshooting')
  await userEvent.type(within(dialog).getByLabelText(t.loginAsReference), 'SUP-1')
  const minutes = within(dialog).getByLabelText(t.loginAsMinutes)
  expect(minutes).toHaveValue(20)
  await userEvent.clear(minutes); await userEvent.type(minutes, '45')
  expect(within(dialog).getByRole('button', { name: t.loginAsStart })).toBeDisabled()
  await userEvent.clear(minutes); await userEvent.type(minutes, '15')
  await userEvent.click(within(dialog).getByRole('button', { name: t.loginAsStart }))
  await waitFor(() => expect(go).toHaveBeenCalledWith('/app'))
  expect(posts).toEqual([{ url: '/api/v1/identity/impersonation', body: { targetAccountId: accountId, reasonCode: 'Troubleshooting', reference: 'SUP-1', minutes: 15 } }])
})

it.each([
  ['impersonation_target_privileged', 'You cannot view as an account that holds identity administration permissions.'],
  ['impersonation_exceeds_authority', "This user's permissions exceed yours; you cannot view as them."],
  ['impersonation_disabled', '"View as user" is turned off in the identity policy.'],
])('shows the refusal %s in words and stays on the page', async (code, sentence) => {
  const go = vi.spyOn(loginAs, 'go').mockImplementation(() => undefined)
  postReply = () => json({ code }, 403)
  render(<LoginAsDialog accountId={accountId} targetName="Synthetic Officer" language="en" onClose={() => undefined}/>)
  await userEvent.selectOptions(screen.getByLabelText(t.loginAsReason), 'SupportRequest')
  await userEvent.click(screen.getByRole('button', { name: t.loginAsStart }))
  expect(await screen.findByRole('alert')).toHaveTextContent(sentence)
  expect(go).not.toHaveBeenCalled()
})

it('the account panel stays closed until opened, then shows the login and its actions', async () => {
  routes = {
    [`identity/accounts/${accountId}/credential`]: () => json({ accountId, exists: true, email: 'officer@example.invalid', status: 'Active', emailVerified: true, passwordSet: true,
      locked: true, lockoutEndsAt: at, failedAttempts: 5, totpEnabled: true, emailOtpEnabled: false, recoveryCodesRemaining: 8, mustChangePassword: false, passwordChangedAt: at, lastSignInAt: null }),
    [`identity/accounts/${accountId}/sessions`]: () => json([]),
    [`identity/accounts/${accountId}/profile`]: () => json({ accountId, displayName: 'Synthetic Officer', hasAvatar: false, avatarUrl: null, position: null, jobTitle: null, company: null,
      loginEmailMasked: 'o***@example.invalid', languages: [], version: 1 }),
    [`identity/accounts/${accountId}/access`]: () => json({ accountId, membershipId: null, source: 'AdminProvisioned', status: 'Active', bundles: [], individualPermissions: ['crew.read'],
      grantPermissions: ['crew.read'], roles: [], groups: [], effective: ['crew.read'], decisionAuthorities: [] }),
    [`identity/accounts/${accountId}/external-logins`]: () => json([]),
    'identity/policy': () => json({}, 403),
  }
  render(<AccountIdentityPanel accountId={accountId} displayName="Synthetic Officer" self={false} canManage companies={[]} language="en"/>)
  expect(fetcher).not.toHaveBeenCalled()
  await userEvent.click(screen.getByRole('button', { name: t.panelShow }))
  expect(await screen.findByText('officer@example.invalid')).toBeInTheDocument()
  expect(screen.getByText(t.locked)).toBeInTheDocument()
  await userEvent.click(screen.getByRole('button', { name: t.unlock }))
  await waitFor(() => expect(posts.map(p => p.url)).toEqual([`/api/v1/identity/accounts/${accountId}/unlock`]))
  await userEvent.click(screen.getByRole('button', { name: t.loginAs }))
  expect(screen.getByRole('dialog')).toBeInTheDocument()
})
