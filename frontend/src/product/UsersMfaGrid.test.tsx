import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { AccessMatrixWorkspace } from './AccessMatrixWorkspace'
import { decodeSignInSecurity, secondFactor } from './sign-in-security-api'

// UXF-07 users-mfa: a grid of the active users with their sign-in method and second factor. Mocked API only; synthetic ids, FICTIONAL names.
const me = '11111111-1111-4111-8111-111111111111', tenant = '22222222-2222-4222-8222-222222222222'
const a1 = 'a1a1a1a1-a1a1-4a1a-8a1a-a1a1a1a1a1a1', a2 = 'a2a2a2a2-a2a2-4a2a-8a2a-a2a2a2a2a2a2', a3 = 'a3a3a3a3-a3a3-4a3a-8a3a-a3a3a3a3a3a3'
const m1 = 'b1b1b1b1-b1b1-4b1b-8b1b-b1b1b1b1b1b1', m2 = 'b2b2b2b2-b2b2-4b2b-8b2b-b2b2b2b2b2b2', m3 = 'b3b3b3b3-b3b3-4b3b-8b3b-b3b3b3b3b3b3'
const at = '2026-12-20T08:00:00Z'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const member = (id: string, accountId: string, displayName: string) => ({ id, accountId, status: 'Active', statusReason: 'AdminProvisioning', source: 'AdminProvisioned',
  managedBy: 'Database', bundles: ['read-only'], permissionCount: 2, tenantWideRead: false, tenantWideManage: false, vesselGrantCount: 0, administrator: false, self: false,
  statusChangedAt: at, version: 1, accessRevision: 0, grantRevision: 1, invitationState: null, invitationExpiresAt: null, invitationSubjectExpected: false,
  invitationDeliveryState: null, displayName, nameState: 'Visible', loginEmail: null })
const catalog = { bundles: [], permissions: [], canManage: false, canSecuritySuspend: false, grantorTenantWideRead: true, grantorTenantWideManage: false, vessels: [], companies: [],
  delegationReasons: [], trustedIssuer: null, actorId: me }
const security = (accountId: string, patch: Record<string, unknown> = {}) => ({ accountId, status: 'Active', locked: false, totpEnabled: false, emailOtpEnabled: false, lastSignInAt: at, ...patch })
let securityReply: () => Response
beforeEach(async () => {
  await changeAppLanguage('tr', false)
  securityReply = () => json([security(a1, { totpEnabled: true }), security(a2, { locked: true })])
  vi.stubGlobal('fetch', vi.fn(async (input: string) => {
    const path = String(input)
    if (path.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId: me, tenantId: tenant, csrfToken: 'synthetic-only' })
    if (path.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (path.includes('memberships/catalog')) return json(catalog)
    if (path.includes('identity/accounts/sign-in-security')) return securityReply()
    if (path.includes('memberships/access?')) return json({ items: [member(m1, a1, 'FICTIONAL Ayşe'), member(m2, a2, 'FICTIONAL Mehmet'), member(m3, a3, 'FICTIONAL Deniz')], offset: 0, limit: 25, hasMore: false, total: 3 })
    return json({}, 404)
  }))
})
afterEach(() => { vi.unstubAllGlobals(); history.replaceState(null, '', '/') })

const rowOf = (key: string) => waitFor(() => { const found = document.querySelector(`tr[data-row-key="${key}"]`); if (!found) throw new Error('row not yet rendered'); return found as HTMLElement })

describe('users-mfa grid', () => {
  it('reads the closed shape and never calls an unseen factor "off"', () => {
    expect(() => decodeSignInSecurity([{ ...security(a1), email: 'x@example.invalid' }])).toThrow()
    expect(() => decodeSignInSecurity([security('not-a-guid')])).toThrow()
    expect(secondFactor(null)).toBe('EXTERNAL')
    expect(secondFactor(decodeSignInSecurity([security(a1)])[0])).toBe('NONE')
    expect(secondFactor(decodeSignInSecurity([security(a1, { totpEnabled: true, emailOtpEnabled: true })])[0])).toBe('APP_AND_EMAIL')
  })

  it('opens on a grid of the active users with their second factor, and a row opens its detail', async () => {
    const user = userEvent.setup()
    history.replaceState(null, '', '/app/users-mfa')
    render(<AccessMatrixWorkspace/>)
    const ayse = await rowOf(m1)
    expect(within(ayse).getByText('Doğrulama uygulaması')).toBeInTheDocument()
    expect(within(ayse).getByText('POSEIDON parolası')).toBeInTheDocument()
    expect(within(await rowOf(m2)).getByText('Kilitli')).toBeInTheDocument()
    expect(within(await rowOf(m2)).getByText('Kurulmamış')).toBeInTheDocument()
    // No local credential: the company provider manages the factor; it is never shown as "not set up".
    const deniz = await rowOf(m3)
    expect(within(deniz).getByText('Sağlayıcıda yönetilir')).toBeInTheDocument()
    expect(within(deniz).queryByText('Kurulmamış')).toBeNull()
    await user.click(within(deniz).getByRole('button', { name: 'FICTIONAL Deniz' }))
    const detail = screen.getByTestId('users-mfa-detail')
    expect(detail).toHaveTextContent('Şirket kimlik sağlayıcısı')
    expect(within(detail).getByRole('button', { name: 'Kullanıcı kaydını aç' })).toBeInTheDocument()
  }, 20000)

  it('keeps the page and says so when the reader may not see second factors', async () => {
    securityReply = () => json({ code: 'permission_denied' }, 403)
    history.replaceState(null, '', '/app/users-mfa')
    render(<AccessMatrixWorkspace/>)
    expect(await screen.findByText(/ikinci adım durumunu görme yetkiniz yok/)).toBeInTheDocument()
    expect(screen.queryByRole('table')).toBeNull()
    expect(screen.getByRole('heading', { name: 'Oturum güvenliği' })).toBeInTheDocument()
  })
})
