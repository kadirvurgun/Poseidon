import { act, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import type { IdentitySession } from './identity-http'
import { ImpersonationBanner } from './ImpersonationBanner'

// IDN-06: banner while viewing as another user; a write refused with 403 impersonation_read_only raises a toast.
const session = { authenticated: true, csrfToken: 'c', displayName: 'Deniz Kaya', tenantName: 'FICTIONAL', impersonation: { impersonatorId: 'x', expiresAt: '2026-12-10T10:30:00Z' } } as unknown as IdentitySession
const json = (status: number, body?: unknown) => new Response(body === undefined ? null : JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })
const assign = vi.fn()

beforeEach(async () => {
  await changeAppLanguage('tr', false)
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json(200, { authenticated: true, csrfToken: 'c' })
    if (url.endsWith('auth/impersonation/end')) return json(204)
    if (init?.method === 'POST') return json(403, { code: 'impersonation_read_only' })
    return json(200, {})
  }))
  Object.defineProperty(window, 'location', { configurable: true, value: { ...window.location, assign } })
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); assign.mockReset() })

describe('impersonation banner', () => {
  it('says whose view this is, that it is read-only and when it ends', () => {
    render(<ImpersonationBanner session={session}/>)
    const banner = screen.getByTestId('impersonation-banner')
    expect(banner).toHaveTextContent('Deniz Kaya olarak görüntülüyorsunuz')
    expect(banner).toHaveTextContent('salt okunur')
    expect(banner).toHaveTextContent(/bitiş \d{2}[.:]\d{2}/)
  })

  it('shows a toast when a write is refused as read-only and ends the impersonation on request', async () => {
    const user = userEvent.setup()
    render(<ImpersonationBanner session={session}/>)
    await act(async () => { await window.fetch('/api/v1/defects', { method: 'POST' }) })
    expect(await screen.findByTestId('impersonation-toast')).toHaveTextContent('Bu oturum salt okunurdur')
    await user.click(screen.getByRole('button', { name: 'Sonlandır' }))
    await waitFor(() => expect(assign).toHaveBeenCalledWith('/app'))
  })

  it('does not raise the toast for reads', async () => {
    render(<ImpersonationBanner session={session}/>)
    await act(async () => { await window.fetch('/api/v1/defects') })
    expect(screen.queryByTestId('impersonation-toast')).toBeNull()
  })
})
