import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { SignInPage, signInNavigation } from './SignInPage'
import { syntheticSecret } from '../test-secrets'

// IDENTITY-LOCAL-01 WP-E sign-in. Mocked API only (UI behaviour); the server flow is covered by the WP-B API tests.
type Reply = { status: number; body?: unknown }
const reply = ({ status, body }: Reply) => new Response(body === undefined ? null : JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })
let routes: Record<string, (init?: RequestInit) => Reply>
let calls: { url: string; init?: RequestInit }[]
const single = { tenancyMode: 'SingleTenant', organizationRequired: false, passwordEnabled: true,
  providers: [{ id: 'g1', kind: 'Google', displayName: 'Google' }, { id: 'm1', kind: 'Microsoft', displayName: 'Microsoft' }, { id: 'l1', kind: 'Ldap', displayName: 'Merkez AD' }] }

beforeEach(async () => {
  await changeAppLanguage('tr', false)
  calls = []
  routes = {
    'auth/session': () => ({ status: 200, body: { authenticated: false, csrfToken: 'anon-csrf' } }),
    'auth/sign-in-options': () => ({ status: 200, body: single }),
  }
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    calls.push({ url, init })
    const path = url.replace('/api/v1/', '').split('?')[0]
    const handler = routes[path]
    return reply(handler ? handler(init) : { status: 404, body: { code: 'not_found' } })
  }))
  vi.spyOn(signInNavigation, 'go').mockImplementation(() => undefined)
  history.replaceState(null, '', '/app/sign-in?returnUrl=%2Fapp%2Fdefects')
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); sessionStorage.clear(); history.replaceState(null, '', '/') })

const posted = (path: string) => calls.filter(c => c.url.startsWith(`/api/v1/${path}`) && c.init?.method === 'POST')

describe('built-in sign-in', () => {
  it('signs in with password, asks for the authenticator code and returns to the page', async () => {
    routes['auth/password'] = () => ({ status: 200, body: { next: 'mfa', methods: ['Totp', 'RecoveryCode'] } })
    routes['auth/mfa/verify'] = () => ({ status: 200, body: { next: 'done' } })
    const user = userEvent.setup()
    render(<SignInPage/>)
    await user.type(await screen.findByLabelText('E-posta'), 'kaptan@example.test')
    const typed = syntheticSecret()
    await user.type(screen.getByLabelText('Şifre'), typed)
    await user.click(screen.getByRole('button', { name: 'Oturum aç' }))
    const heading = await screen.findByRole('heading', { level: 1, name: 'İki adımlı doğrulama' })
    await waitFor(() => expect(heading).toHaveFocus())
    const login = posted('auth/password')[0]
    expect(JSON.parse(String(login.init!.body))).toEqual({ login: 'kaptan@example.test', password: typed })
    expect((login.init!.headers as Record<string, string>)['X-CSRF-TOKEN']).toBe('anon-csrf')
    await user.type(screen.getByLabelText('Uygulamadaki 6 haneli kod'), '123 456')
    await user.click(screen.getByRole('button', { name: 'Doğrula' }))
    await waitFor(() => expect(signInNavigation.go).toHaveBeenCalledWith('/app/defects'))
    expect(JSON.parse(String(posted('auth/mfa/verify')[0].init!.body))).toEqual({ method: 'Totp', code: '123456' })
    expect(sessionStorage.getItem('poseidon.signin-gate.session')).toBe('1')
    expect(localStorage.length === 0 || !JSON.stringify({ ...localStorage }).includes('guvenli')).toBe(true)
  })

  it('shows one neutral message for a wrong password or an unknown account', async () => {
    routes['auth/password'] = () => ({ status: 401, body: { code: 'sign_in_failed' } })
    const user = userEvent.setup()
    render(<SignInPage/>)
    await user.type(await screen.findByLabelText('E-posta'), 'nobody@example.test')
    await user.type(screen.getByLabelText('Şifre'), 'x')
    await user.click(screen.getByRole('button', { name: 'Oturum aç' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('E-posta veya şifre hatalı.')
    expect(screen.getByLabelText('Şifre')).toHaveValue('x')
  })

  it('explains lockout / rate limiting on 429', async () => {
    routes['auth/password'] = () => ({ status: 429, body: { code: 'request_limit' } })
    const user = userEvent.setup()
    render(<SignInPage/>)
    await user.type(await screen.findByLabelText('E-posta'), 'a@example.test')
    await user.type(screen.getByLabelText('Şifre'), 'y')
    await user.click(screen.getByRole('button', { name: 'Oturum aç' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('Çok fazla başarısız deneme')
  })

  it('hides the organisation field in single-tenant (on-premises) mode', async () => {
    render(<SignInPage/>)
    expect(await screen.findByLabelText('E-posta')).toBeVisible()
    await waitFor(() => expect(calls.some(c => c.url.includes('sign-in-options'))).toBe(true))
    expect(screen.queryByLabelText('Kuruluş kodu')).toBeNull()
  })

  it('shows the organisation field in multi-tenant (SaaS) mode and sends it with the sign-in', async () => {
    routes['auth/sign-in-options'] = () => ({ status: 200, body: { ...single, tenancyMode: 'MultiTenant', organizationRequired: true, providers: [] } })
    routes['auth/password'] = () => ({ status: 200, body: { next: 'done' } })
    const user = userEvent.setup()
    render(<SignInPage/>)
    const org = await screen.findByLabelText('Kuruluş kodu')
    await user.type(screen.getByLabelText('E-posta'), 'a@example.test')
    await user.type(screen.getByLabelText('Şifre'), 'z')
    await user.click(screen.getByRole('button', { name: 'Oturum aç' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('Kuruluş kodunu girin.')
    await user.type(org, 'acme')
    await user.click(screen.getByRole('button', { name: 'Oturum aç' }))
    await waitFor(() => expect(posted('auth/password')).toHaveLength(1))
    expect(JSON.parse(String(posted('auth/password')[0].init!.body)).org).toBe('acme')
  })

  it('maps an external sign-in error code to its sentence and removes it from the address', async () => {
    history.replaceState(null, '', '/app/sign-in?error=external_unlinked')
    render(<SignInPage/>)
    expect(await screen.findByRole('alert')).toHaveTextContent('Bu dış hesap henüz bir POSEIDON hesabına bağlı değil')
    expect(window.location.search).toBe('')
  })

  it('maps an unknown external error code to the generic sentence (never the raw code)', async () => {
    history.replaceState(null, '', '/app/sign-in?error=weird_code')
    render(<SignInPage/>)
    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent('Oturum açılamadı. Lütfen tekrar deneyin.')
    expect(alert).not.toHaveTextContent('weird_code')
  })

  it('starts Google sign-in as a full-page navigation and opens a directory form for LDAP', async () => {
    const user = userEvent.setup()
    render(<SignInPage/>)
    await user.click(await screen.findByRole('button', { name: 'Google ile devam et' }))
    expect(signInNavigation.go).toHaveBeenCalledWith('/api/v1/auth/external/g1/start?returnUrl=%2Fapp%2Fdefects')
    routes['auth/ldap'] = () => ({ status: 200, body: { next: 'done' } })
    await user.click(screen.getByRole('button', { name: 'Merkez AD dizin hesabıyla' }))
    await user.type(await screen.findByLabelText('Kullanıcı adı'), 'kaptan')
    const typed = syntheticSecret()
    await user.type(screen.getByLabelText('Şifre'), typed)
    await user.click(screen.getByRole('button', { name: 'Oturum aç' }))
    await waitFor(() => expect(posted('auth/ldap')).toHaveLength(1))
    expect(JSON.parse(String(posted('auth/ldap')[0].init!.body))).toEqual({ providerId: 'l1', username: 'kaptan', password: typed })
  })

  it('opens directly at the second factor after an external sign-in and strips the step from the address', async () => {
    history.replaceState(null, '', '/app/sign-in?step=mfa&methods=EmailOtp,RecoveryCode&returnUrl=%2Fapp%2Ftoday')
    routes['auth/mfa/verify'] = () => ({ status: 200, body: { next: 'done' } })
    const user = userEvent.setup()
    render(<SignInPage/>)
    expect(await screen.findByRole('heading', { level: 1, name: 'İki adımlı doğrulama' })).toBeVisible()
    expect(window.location.search).toBe('?returnUrl=%2Fapp%2Ftoday')
    expect(screen.getByRole('button', { name: 'Kod gönder' })).toBeVisible()
    await user.type(screen.getByLabelText('E-postanıza gelen 6 haneli kod'), '654321')
    await user.click(screen.getByRole('button', { name: 'Doğrula' }))
    await waitFor(() => expect(signInNavigation.go).toHaveBeenCalledWith('/app/today'))
    expect(JSON.parse(String(posted('auth/mfa/verify')[0].init!.body))).toEqual({ method: 'EmailOtp', code: '654321' })
  })

  it('always shows the same confirmation for a forgotten password', async () => {
    routes['auth/password/forgot'] = () => ({ status: 429, body: { code: 'request_limit' } })
    const user = userEvent.setup()
    render(<SignInPage/>)
    await user.click(await screen.findByRole('button', { name: 'Şifremi unuttum' }))
    await user.type(screen.getByLabelText('E-posta'), 'who@example.test')
    await user.click(screen.getByRole('button', { name: 'Bağlantı gönder' }))
    expect(await screen.findByRole('status')).toHaveTextContent('Bu e-posta adresiyle bir hesap varsa')
  })

  it('sends an e-mail code with a resend cooldown', async () => {
    routes['auth/password'] = () => ({ status: 200, body: { next: 'mfa', methods: ['EmailOtp'] } })
    routes['auth/mfa/email-code'] = () => ({ status: 202 })
    const user = userEvent.setup()
    render(<SignInPage/>)
    await user.type(await screen.findByLabelText('E-posta'), 'a@example.test')
    await user.type(screen.getByLabelText('Şifre'), 'q')
    await user.click(screen.getByRole('button', { name: 'Oturum aç' }))
    await user.click(await screen.findByRole('button', { name: 'Kod gönder' }))
    expect(await screen.findByText('Kod e-posta adresinize gönderildi. 10 dakika geçerlidir.')).toBeVisible()
    expect(screen.getByRole('button', { name: 'Kodu yeniden gönder' })).toBeDisabled()
    expect(screen.getByText(/sn sonra yeniden gönderebilirsiniz/)).toBeVisible()
  })

  it('requires a password change before finishing when the server asks for it', async () => {
    routes['auth/password'] = () => ({ status: 200, body: { next: 'change_password' } })
    routes['auth/password/change'] = () => ({ status: 400, body: { code: 'password_policy', errors: ['password_common'] } })
    const user = userEvent.setup()
    render(<SignInPage/>)
    await user.type(await screen.findByLabelText('E-posta'), 'a@example.test')
    await user.type(screen.getByLabelText('Şifre'), 'eski')
    await user.click(screen.getByRole('button', { name: 'Oturum aç' }))
    await screen.findByRole('heading', { level: 1, name: 'Şifrenizi değiştirin' })
    await user.type(screen.getByLabelText('Mevcut şifre'), 'eski')
    await user.type(screen.getByLabelText('Yeni şifre'), 'parola123456')
    await user.type(screen.getByLabelText('Yeni şifre (tekrar)'), 'parola123456')
    await user.click(screen.getByRole('button', { name: 'Şifreyi değiştir' }))
    expect(await screen.findByText('Çok yaygın veya tahmin edilebilir bir şifre olmamalı')).toBeVisible()
    expect(signInNavigation.go).not.toHaveBeenCalled()
  })
})
