import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { ResetPasswordPage, VerifyEmailPage } from './TokenPages'
import { syntheticSecret } from '../test-secrets'

// IDN-04: the token is read from the fragment and the fragment is cleared before the first request.
const json = (status: number, body?: unknown) => new Response(body === undefined ? null : JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })
let seen: { url: string; href: string; body?: string }[]
let answer: (path: string) => Response

beforeEach(async () => {
  await changeAppLanguage('tr', false)
  seen = []
  answer = () => json(204)
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    seen.push({ url, href: window.location.href, body: init?.body ? String(init.body) : undefined })
    if (url.endsWith('auth/session')) return json(200, { authenticated: false, csrfToken: 'anon-csrf' })
    return answer(url)
  }))
})
afterEach(() => { vi.unstubAllGlobals(); history.replaceState(null, '', '/') })

describe('reset password page', () => {
  it('clears the token from the address before any request and sets the new password', async () => {
    history.replaceState(null, '', '/app/reset-password#token=abc.DEF-123_x')
    const user = userEvent.setup()
    render(<ResetPasswordPage/>)
    expect(window.location.hash).toBe('')
    const newPassword = syntheticSecret()
    await user.type(screen.getByLabelText('Yeni şifre'), newPassword)
    expect(screen.getByTestId('password-checklist').querySelector('[data-code="password_too_short"]')).toHaveAttribute('data-met', 'true')
    await user.type(screen.getByLabelText('Yeni şifre (tekrar)'), newPassword)
    await user.click(screen.getByRole('button', { name: 'Şifreyi kaydet' }))
    expect(await screen.findByText('Şifreniz değişti. Yeni şifrenizle oturum açabilirsiniz.')).toBeVisible()
    const reset = seen.find(s => s.url.endsWith('auth/password/reset'))!
    expect(JSON.parse(reset.body!)).toEqual({ token: 'abc.DEF-123_x', newPassword })
    expect(seen.every(s => !s.href.includes('token'))).toBe(true)
    expect(screen.getByRole('link', { name: 'Oturum açmaya dön' })).toHaveAttribute('href', '/app/sign-in')
  })

  it('lists the policy refusals and shows an invalid link as invalid', async () => {
    history.replaceState(null, '', '/app/reset-password#token=tok')
    answer = () => json(400, { code: 'password_policy', errors: ['password_reused'] })
    const user = userEvent.setup()
    render(<ResetPasswordPage/>)
    await user.type(screen.getByLabelText('Yeni şifre'), 'aaaaaaaaaaaaaa')
    await user.type(screen.getByLabelText('Yeni şifre (tekrar)'), 'aaaaaaaaaaaaaa')
    await user.click(screen.getByRole('button', { name: 'Şifreyi kaydet' }))
    expect(await screen.findByText('Son kullandığınız şifrelerden biri olmamalı')).toBeVisible()
    answer = () => json(400, { code: 'token_invalid' })
    await user.click(screen.getByRole('button', { name: 'Şifreyi kaydet' }))
    expect(await screen.findByText('Bu bağlantı geçersiz, kullanılmış ya da süresi dolmuş. Yeni bir bağlantı isteyin.')).toBeVisible()
  })

  it('says the link is incomplete without a token and sends nothing', () => {
    history.replaceState(null, '', '/app/reset-password')
    render(<ResetPasswordPage/>)
    expect(screen.getByRole('alert')).toHaveTextContent('Bağlantıda gerekli bilgi yok')
    expect(seen).toHaveLength(0)
  })
})

describe('verify e-mail page', () => {
  it('verifies the token from the fragment after clearing it', async () => {
    history.replaceState(null, '', '/app/verify-email#token=verify-1')
    render(<VerifyEmailPage/>)
    expect(window.location.hash).toBe('')
    expect(await screen.findByText('E-posta adresiniz doğrulandı.')).toBeVisible()
    const call = seen.find(s => s.url.endsWith('auth/email/verify'))!
    expect(JSON.parse(call.body!)).toEqual({ token: 'verify-1' })
    expect(call.href).not.toContain('verify-1')
  })

  it('shows an invalid token neutrally', async () => {
    history.replaceState(null, '', '/app/verify-email#token=used')
    answer = () => json(400, { code: 'token_invalid' })
    render(<VerifyEmailPage/>)
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Bu bağlantı geçersiz'))
  })
})
