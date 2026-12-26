import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { AccountWorkspace, readAccountTab } from './AccountWorkspace'
import { avatarProblem } from './account-api'
import { changeAppLanguage, i18n } from '../i18n'

// IDENTITY-LOCAL-01 WP-E account page. Mocked API only (UI behavior); synthetic data, no real account or credential.
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const fetcher = vi.fn()
let calls: { url: string; init?: RequestInit }[] = []
let profile: Record<string, unknown>, sessions: unknown[], replies: Record<string, () => Response>

beforeEach(async () => {
  await changeAppLanguage('en', false)
  Object.defineProperty(navigator, 'onLine', { value: true, configurable: true })
  calls = []
  profile = { displayName: 'FICTIONAL User', language: 'en', timeZone: 'UTC', avatar: false, position: null, jobTitle: null, company: { id: 'c1', name: 'FICTIONAL Co' },
    loginEmailMasked: 'f***@example.invalid', version: 3 }
  sessions = [
    { id: 's-current', current: true, method: 'Password', mfaMethod: 'Totp', clientLabel: 'Firefox on Windows', createdAt: '2026-12-09T08:00:00Z', lastSeenAt: '2026-12-10T08:00:00Z', expiresAt: '2026-12-10T20:00:00Z', impersonated: false },
    { id: 's-other', current: false, method: 'External', mfaMethod: null, clientLabel: 'Safari on iPhone', createdAt: '2026-12-08T08:00:00Z', lastSeenAt: '2026-12-08T09:00:00Z', expiresAt: '2026-12-08T20:00:00Z', impersonated: false }]
  replies = {}
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    calls.push({ url, init })
    const method = init?.method ?? 'GET', path = url.replace(/^\/api\/v1\//, '').replace(/\?.*$/, '')
    const reply = replies[`${method} ${path}`]
    if (reply) return reply()
    if (path === 'auth/session') return json({ authenticated: true, canRead: true, actorId: 'a', tenantId: 't', csrfToken: 'synthetic-csrf' })
    if (path === 'workspace') return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (path === 'account/profile' && method === 'GET') return json(profile)
    if (path === 'account/sessions') return json(sessions)
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
  history.replaceState(null, '', '/app/account')
})
afterEach(async () => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/'); await changeAppLanguage('en', false) })

it('reads the tab from the address and falls back to the profile', () => {
  expect(readAccountTab('/app/account?tab=sessions')).toBe('sessions')
  expect(readAccountTab('/app/account?tab=unknown')).toBe('profile')
  expect(readAccountTab('/app/account')).toBe('profile')
})

it('saves the profile with its version and switches the UI language at once', async () => {
  const user = userEvent.setup()
  replies['PUT account/profile'] = () => json({ ...profile, language: 'tr', version: 4 })
  render(<AccountWorkspace/>)
  const language = await screen.findByLabelText('Language')
  expect(screen.getByText('f***@example.invalid')).toBeTruthy()
  await user.selectOptions(language, 'tr')
  await user.click(screen.getByRole('button', { name: 'Save' }))
  await waitFor(() => expect(i18n.language).toBe('tr'))
  const put = calls.find(c => c.init?.method === 'PUT')!
  expect(JSON.parse(String(put.init!.body))).toEqual({ displayName: 'FICTIONAL User', language: 'tr', timeZone: 'UTC', expectedVersion: 3 })
  expect((put.init!.headers as Record<string, string>)['X-CSRF-TOKEN']).toBe('synthetic-csrf')
  expect(await screen.findByText('Kaydedildi.')).toBeTruthy()
})

// DESIGN-03 (PO 15.12.2026): a seeded or new account has no profile row yet; the server answers version null and no display
// name. The page used to refuse that reply as a broken contract ("The request could not be completed"); it now opens the
// empty profile and the first save creates it without an expected version.
it('opens an account that has no saved profile yet and creates it on the first save', async () => {
  const user = userEvent.setup()
  profile = { ...profile, displayName: null, version: null }
  replies['PUT account/profile'] = () => json({ ...profile, displayName: 'FICTIONAL Person', version: 0 })
  render(<AccountWorkspace/>)
  const name = await screen.findByLabelText('Display name')
  expect(screen.queryByRole('alert')).toBeNull()
  await user.type(name, 'FICTIONAL Person')
  await user.click(screen.getByRole('button', { name: 'Save' }))
  await waitFor(() => expect(calls.some(c => c.init?.method === 'PUT')).toBe(true))
  const put = calls.find(c => c.init?.method === 'PUT')!
  expect(JSON.parse(String(put.init!.body))).toEqual({ displayName: 'FICTIONAL Person', language: 'en', timeZone: 'UTC', expectedVersion: null })
})

it('shows the conflict state with a reload when the profile changed meanwhile', async () => {
  const user = userEvent.setup()
  replies['PUT account/profile'] = () => json({ code: 'version_conflict' }, 409)
  render(<AccountWorkspace/>)
  await screen.findByLabelText('Display name')
  await user.click(screen.getByRole('button', { name: 'Save' }))
  const alert = await screen.findByText('The record changed in the meantime. Load the current state and try again.')
  expect(alert.closest('[data-state="conflict"]')).toBeTruthy()
  expect(screen.getByRole('button', { name: 'Load current state' })).toBeTruthy()
})

it('checks the avatar type and size in the browser before any upload', () => {
  expect(avatarProblem(new File(['x'], 'a.gif', { type: 'image/gif' }))).toBe('avatar_type')
  expect(avatarProblem(new File([new Uint8Array(512 * 1024 + 1)], 'a.png', { type: 'image/png' }))).toBe('avatar_size')
  expect(avatarProblem(new File(['x'], 'a.webp', { type: 'image/webp' }))).toBeNull()
})

it('lists sessions with the current marker and revokes another session after confirmation', async () => {
  const user = userEvent.setup()
  history.replaceState(null, '', '/app/account?tab=sessions')
  replies['POST account/sessions/s-other/revoke'] = () => new Response(null, { status: 204 })
  render(<AccountWorkspace/>)
  const table = await screen.findByRole('table')
  const current = within(table).getByText('Firefox on Windows').closest('tr')!
  expect(within(current).getByText('This session')).toBeTruthy()
  expect(within(current).queryByRole('button', { name: 'Close session' })).toBeNull()
  const other = within(table).getByText('Safari on iPhone').closest('tr')!
  await user.click(within(other).getByRole('button', { name: 'Close session' }))
  const dialog = await screen.findByRole('alertdialog')
  await user.click(within(dialog).getByRole('button', { name: 'Close session' }))
  await waitFor(() => expect(calls.some(c => c.url.endsWith('account/sessions/s-other/revoke') && c.init?.method === 'POST')).toBe(true))
  expect(await screen.findByText('Session closed.')).toBeTruthy()
})

it('reports a refused external link from the return address and removes the code from it', async () => {
  history.replaceState(null, '', '/app/account?error=external_already_linked')
  replies['GET account/external-logins'] = () => json([])
  replies['GET auth/sign-in-options'] = () => json({ tenancyMode: 'SingleTenant', organizationRequired: false, passwordEnabled: true, providers: [{ id: 'p1', kind: 'Google', displayName: 'Google' }] })
  render(<AccountWorkspace/>)
  expect(await screen.findByText('This external account is already linked to another POSEIDON account.')).toBeTruthy()
  expect(window.location.search).toBe('?tab=linked')
  // DESIGN-02: the open account part is a sidebar sub-page (aria-current) and the section heading, not a selected tab.
  expect(screen.getByRole('heading', { level: 2, name: 'Linked accounts' })).toBeTruthy()
  expect(within(screen.getByRole('navigation', { name: 'POSEIDON' })).getByRole('link', { name: 'Linked accounts' }).getAttribute('aria-current')).toBe('page')
  expect(await screen.findByRole('button', { name: 'Link Google account' })).toBeTruthy()
})

// SEC-HARDENING-20261225: turning the e-mail code off removes a second factor, so the page asks for the current password and
// sends it; the server refuses the change without it (403 current_password_invalid).
it('asks for the current password before turning the e-mail code off', async () => {
  const user = userEvent.setup()
  const typed = 'Synthetic-Password-2026'
  history.replaceState(null, '', '/app/account?tab=security')
  replies['GET account/security'] = () => json({ passwordSet: true, passwordChangedAt: null, emailVerified: true, totpEnabled: false, emailOtpEnabled: true,
    recoveryCodesRemaining: 0, policy: { minLength: 12, mfaMode: 'Optional', allowTotp: true, allowEmailOtp: true } })
  replies['POST account/mfa/email'] = () => json({ emailOtpEnabled: false })
  render(<AccountWorkspace/>)
  await user.click(await screen.findByRole('button', { name: 'Turn off code by e-mail' }))
  expect(calls.some(c => c.url.includes('account/mfa/email'))).toBe(false)
  const form = screen.getByRole('form', { name: 'Turn off code by e-mail' })
  await user.type(within(form).getByLabelText('Current password'), typed)
  await user.click(within(form).getByRole('button', { name: 'Turn off code by e-mail' }))
  await waitFor(() => expect(calls.some(c => c.url.includes('account/mfa/email'))).toBe(true))
  const post = calls.find(c => c.url.includes('account/mfa/email'))!
  expect(JSON.parse(String(post.init!.body))).toEqual({ enabled: false, password: typed })
})
