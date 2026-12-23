import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { TotpEnrollment, groupSecret } from './TotpEnrollment'
import { changeAppLanguage } from '../i18n'

// IDENTITY-LOCAL-01 WP-E TOTP enrolment. Synthetic secret and codes only.
const secret = 'JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP'
const codes = ['aaaa-bbbb-cccc', 'dddd-eeee-ffff']
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const fetcher = vi.fn()
let paths: string[] = []

beforeEach(async () => {
  await changeAppLanguage('en', false)
  localStorage.clear(); sessionStorage.clear(); paths = []
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    const path = url.replace(/^\/api\/v1\//, '')
    paths.push(`${init?.method ?? 'GET'} ${path}`)
    if (path === 'auth/session') return json({ authenticated: false, csrfToken: 'synthetic-csrf' })
    if (path.endsWith('totp/setup') || path === 'auth/mfa/enroll/totp') return json({ otpauthUri: `otpauth://totp/POSEIDON:fictional?secret=${secret}&issuer=POSEIDON`, secret })
    if (path.endsWith('totp/confirm')) {
      const body = JSON.parse(String(init?.body))
      return body.code === '123456' ? json({ recoveryCodes: codes }) : json({ code: 'mfa_failed' }, 401)
    }
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks() })

function Host({ flow }: { flow?: 'account' | 'sign-in' }) {
  const [done, setDone] = useState(false)
  return done ? <p>enrolment finished</p> : <TotpEnrollment language="en" flow={flow} onDone={() => setDone(true)}/>
}

it('groups the manual secret in fours', () => {
  expect(groupSecret('ABCDEFGHIJ')).toBe('ABCD EFGH IJ')
})

it('shows the QR and secret, refuses a wrong code and shows the recovery codes once', async () => {
  const user = userEvent.setup()
  render(<Host/>)
  expect(await screen.findByTestId('totp-qr')).toBeTruthy()
  expect(screen.getByTestId('totp-secret').textContent).toBe(groupSecret(secret))
  await user.type(screen.getByLabelText('6-digit code'), '000000')
  await user.click(screen.getByRole('button', { name: 'Confirm' }))
  expect(await screen.findByText(/The code could not be verified/)).toBeTruthy()
  await user.clear(screen.getByLabelText('6-digit code'))
  await user.type(screen.getByLabelText('6-digit code'), '123456')
  await user.click(screen.getByRole('button', { name: 'Confirm' }))
  const list = await screen.findByTestId('recovery-codes')
  for (const code of codes) expect(list.textContent).toContain(code)
  // The secret left the screen with the codes; nothing is kept in browser storage.
  expect(screen.queryByTestId('totp-secret')).toBeNull()
  expect(JSON.stringify({ ...localStorage })).not.toContain(codes[0])
  expect(JSON.stringify({ ...sessionStorage })).not.toContain(codes[0])
  await user.click(screen.getByRole('button', { name: 'I saved the codes' }))
  expect(await screen.findByText('enrolment finished')).toBeTruthy()
  expect(screen.queryByText(codes[0])).toBeNull()
  expect(paths).toContain('POST account/mfa/totp/setup')
  expect(paths).toContain('POST account/mfa/totp/confirm')
})

it('uses the pending sign-in enrolment routes in the sign-in flow', async () => {
  const user = userEvent.setup()
  render(<Host flow="sign-in"/>)
  await screen.findByTestId('totp-qr')
  await user.type(screen.getByLabelText('6-digit code'), '123456')
  await user.click(screen.getByRole('button', { name: 'Confirm' }))
  await screen.findByTestId('recovery-codes')
  await waitFor(() => expect(paths).toContain('POST auth/mfa/enroll/totp/confirm'))
  expect(paths).toContain('POST auth/mfa/enroll/totp')
  expect(paths.some(p => p.startsWith('POST account/'))).toBe(false)
})
