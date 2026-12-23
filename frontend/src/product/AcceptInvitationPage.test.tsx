import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { AcceptInvitationPage } from './AcceptInvitationPage'
import { changeAppLanguage } from '../i18n'
import { signInNavigation } from '../identity/SignInPage'
import { syntheticSecret } from '../test-secrets'

// USER-ADMIN-02 + IDENTITY-LOCAL-01 accept page: anonymous preview -> set e-mail, password and name -> accept (signs in).
// Mocked API only (UI behaviour); the real binding is proven by the API tests.
const token = 'pi1.55555555555545558555555555555555.' + 'B'.repeat(43)
const grant = { tenantName: 'FICTIONAL Tenant', bundles: ['read-only'], permissionCount: 11, tenantWideRead: true, tenantWideManage: false, vesselGrantCount: 0,
  companyScoped: false, expiresAt: '2026-11-28T08:00:00Z' }
const json = (value: unknown, status = 200) => new Response(value === null ? null : JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const fetcher = vi.fn()
let previewReply: () => Response, acceptReply: () => Response
let posts: { url: string; init: RequestInit }[] = []
let seenLocations: string[] = []

beforeEach(async () => {
  await changeAppLanguage('en', false)
  Object.defineProperty(navigator, 'onLine', { value: true, configurable: true })
  sessionStorage.clear(); posts = []; seenLocations = []
  previewReply = () => json(grant); acceptReply = () => json({ next: 'done' })
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    seenLocations.push(window.location.href)
    if (url.endsWith('auth/session')) return json({ authenticated: false, csrfToken: 'anon-csrf' })
    if (init?.method === 'POST') posts.push({ url, init })
    if (url.endsWith('invitations/preview')) return previewReply()
    if (url.endsWith('auth/invitation/accept')) return acceptReply()
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
  vi.spyOn(signInNavigation, 'go').mockImplementation(() => undefined)
  history.replaceState(null, '', `/app/accept-invitation#token=${encodeURIComponent(token)}`)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })

it('previews anonymously, then creates the login with e-mail, password and name and signs in', async () => {
  const user = userEvent.setup()
  render(<AcceptInvitationPage/>)
  expect(window.location.hash).toBe('')
  expect(window.location.pathname).toBe('/app/accept-invitation')
  const grants = await screen.findByRole('region', { name: 'This invitation grants' })
  expect(grants.textContent).toContain('FICTIONAL Tenant')
  expect(JSON.parse(String(posts[0].init.body))).toEqual({ token })
  expect((posts[0].init.headers as Record<string, string>)['X-CSRF-TOKEN']).toBe('anon-csrf')
  const submit = screen.getByRole('button', { name: 'Create account and sign in' })
  expect(submit).toBeDisabled()
  await user.type(screen.getByLabelText('E-mail'), 'new.user@example.test')
  await user.type(screen.getByLabelText('Your full name'), 'Deniz Kaya')
  const typed = syntheticSecret()
  await user.type(screen.getByLabelText('New password'), typed)
  await user.type(screen.getByLabelText('New password (again)'), typed)
  await user.click(submit)
  await waitFor(() => expect(signInNavigation.go).toHaveBeenCalledWith('/app'))
  const accept = posts.find(p => p.url.endsWith('auth/invitation/accept'))!
  expect(JSON.parse(String(accept.init.body))).toEqual({ token, email: 'new.user@example.test', password: typed, displayName: 'Deniz Kaya' })
  expect(sessionStorage.getItem('poseidon.invitation')).toBeNull()
})

it('shows password policy refusals next to the form', async () => {
  acceptReply = () => json({ code: 'password_policy', errors: ['password_contains_personal'] }, 400)
  const user = userEvent.setup()
  render(<AcceptInvitationPage/>)
  await screen.findByRole('region', { name: 'This invitation grants' })
  await user.type(screen.getByLabelText('E-mail'), 'new.user@example.test')
  const refused = syntheticSecret()
  await user.type(screen.getByLabelText('New password'), refused)
  await user.type(screen.getByLabelText('New password (again)'), refused)
  await user.click(screen.getByRole('button', { name: 'Create account and sign in' }))
  expect(await screen.findByText('Does not contain your name or e-mail address')).toBeVisible()
  expect(signInNavigation.go).not.toHaveBeenCalled()
})

it('shows one neutral message for any refusal', async () => {
  previewReply = () => json({ code: 'invitation_unavailable' }, 409)
  render(<AcceptInvitationPage/>)
  expect(await screen.findByText(/This invitation cannot be accepted\./)).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'Create account and sign in' })).toBeNull()
  expect(document.body.textContent).not.toContain('FICTIONAL Tenant')
})

it('reports rate limiting and a missing link without calling the server', async () => {
  previewReply = () => json({ code: 'request_limit' }, 429)
  const { unmount } = render(<AcceptInvitationPage/>)
  expect(await screen.findByText('Too many attempts. Wait a few minutes and try again.')).toBeTruthy()
  unmount()
  sessionStorage.clear(); fetcher.mockClear()
  history.replaceState(null, '', '/app/accept-invitation#token=not-a-token')
  render(<AcceptInvitationPage/>)
  expect(await screen.findByText(/This page needs an invitation link\./)).toBeTruthy()
  expect(fetcher).not.toHaveBeenCalled()
})

// QA N1: the fragment is read and cleared before the first request; no request URL ever carries the token.
it('clears the token fragment before any request and never puts the token in a request URL', async () => {
  render(<AcceptInvitationPage/>)
  await screen.findByRole('region', { name: 'This invitation grants' })
  expect(fetcher).toHaveBeenCalled()
  expect(seenLocations.every(href => !href.includes('#') && !href.includes(token))).toBe(true)
  expect(fetcher.mock.calls.every(([url]) => !String(url).includes(token))).toBe(true)
})

it('strips and ignores a legacy query-string token', async () => {
  history.replaceState(null, '', `/app/accept-invitation?token=${encodeURIComponent(token)}`)
  render(<AcceptInvitationPage/>)
  expect(await screen.findByText(/This page needs an invitation link\./)).toBeTruthy()
  expect(window.location.search).toBe('')
  expect(fetcher).not.toHaveBeenCalled()
})
