import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { UserMenu, signedInName } from './UserMenu'
import { signOutNavigation, signOutTarget } from './sign-out'
import type { Session } from './directory-contract'
import { openNavigationTestUserMenu } from './workspace-navigation.test-fixture'

// DESIGN-01: sign-out moved from the page body into the user menu. A page with an unsaved draft still asks first.
const session = { authenticated: true, csrfToken: 'csrf-synthetic', displayName: 'FICTIONAL Operator', tenantName: 'FICTIONAL Shipping', canRead: true } as unknown as Session

describe('UserMenu sign-out', () => {
  afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })
  // SEC-HARDENING-20261225 QA M1: sign-out is a same-origin fetch with the CSRF header; the browser then navigates to the address the API names.
  const logout = () => {
    const fetch = vi.fn(async () => new Response(JSON.stringify({ next: '/app' }), { status: 200, headers: { 'Content-Type': 'application/json' } }))
    vi.stubGlobal('fetch', fetch)
    return fetch
  }

  it('signs out only after the page guard lets it leave', async () => {
    const fetch = logout()
    const submit = vi.spyOn(signOutNavigation, 'assign').mockImplementation(() => {})
    let pending: (() => void) | null = null
    const user = userEvent.setup()
    render(<UserMenu session={session} language="tr" onNavigate={() => {}} guardSignOut={action => { pending = action }} />)
    await openNavigationTestUserMenu(user)
    await user.click(await screen.findByRole('button', { name: 'Çıkış yap' }))
    expect(submit).not.toHaveBeenCalled()
    expect(fetch).not.toHaveBeenCalled()
    expect(pending).not.toBeNull()
    pending!()
    await waitFor(() => expect(submit).toHaveBeenCalledTimes(1))
    expect(submit).toHaveBeenCalledWith('/app')
    const [url, init] = fetch.mock.calls[0] as unknown as [string, RequestInit]
    expect(url).toBe('/api/v1/auth/logout')
    expect(init.method).toBe('POST')
    expect((init.headers as Record<string, string>)['X-CSRF-TOKEN']).toBe('csrf-synthetic')
  })

  it('signs out at once without a guard', async () => {
    logout()
    const submit = vi.spyOn(signOutNavigation, 'assign').mockImplementation(() => {})
    const user = userEvent.setup()
    render(<UserMenu session={session} language="tr" onNavigate={() => {}} />)
    await openNavigationTestUserMenu(user)
    await user.click(await screen.findByRole('button', { name: 'Çıkış yap' }))
    await waitFor(() => expect(submit).toHaveBeenCalledTimes(1))
  })

  it('reports a failed sign-out and never navigates to an address the API did not vouch for', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify({ next: 'javascript:alert(1)' }), { status: 200 })))
    const submit = vi.spyOn(signOutNavigation, 'assign').mockImplementation(() => {})
    const user = userEvent.setup()
    render(<UserMenu session={session} language="en" onNavigate={() => {}} />)
    await openNavigationTestUserMenu(user)
    await user.click(await screen.findByRole('button', { name: 'Sign out' }))
    await waitFor(() => expect(screen.getByRole('alert')).toBeTruthy())
    expect(submit).not.toHaveBeenCalled()
  })
})

describe('signOutTarget', () => {
  it('accepts the app and an https end-session address only', () => {
    expect(signOutTarget('/app')).toBe('/app')
    expect(signOutTarget('https://idp.example.invalid/logout?id_token_hint=a.b.c')).toBe('https://idp.example.invalid/logout?id_token_hint=a.b.c')
    for (const bad of ['//evil.example', 'http://idp.example.invalid/logout', 'javascript:alert(1)', '/app/../x', '', 'https://u:p@idp.example.invalid/', null, 5])
      expect(signOutTarget(bad)).toBeNull()
  })
})

// DESIGN-03 (PO 15.12.2026): the top bar names the signed-in PERSON; the tenant ("Synthetic Fleet A") is only a secondary line.
describe('UserMenu signed-in person', () => {
  const trigger = () => document.querySelector<HTMLButtonElement>('.user-menu__trigger')!
  const who = () => screen.getByTestId('user-menu-who')

  it('shows the display name on the trigger and the tenant inside the panel', async () => {
    render(<UserMenu session={session} language="en" onNavigate={() => {}} />)
    expect(screen.getByTestId('user-menu-name').textContent).toBe('FICTIONAL Operator')
    expect(trigger().textContent).not.toContain('FICTIONAL Shipping')
    await openNavigationTestUserMenu(userEvent.setup())
    expect(who().textContent).toContain('FICTIONAL Operator')
    expect(who().querySelector('.user-menu__tenant')!.textContent).toBe('FICTIONAL Shipping')
  })

  // UAT QA-047 (29.12.2026): /account/avatar was asked for on every page and answered 404 for a person without a picture.
  it('asks for the picture only when the session says one is saved', () => {
    const { unmount } = render(<UserMenu session={{ ...session, avatar: undefined } as unknown as Session} language="en" onNavigate={() => {}} />)
    expect(document.querySelector('img.enterprise-account-avatar')).toBeNull(); unmount()
    render(<UserMenu session={{ ...session, avatar: true } as unknown as Session} language="en" onNavigate={() => {}} />)
    expect(document.querySelectorAll('img.enterprise-account-avatar')[0]).toHaveAttribute('src', '/api/v1/account/avatar')
  })

  it('falls back to the own sign-in name, never to the tenant name', async () => {
    const plain = { ...session, displayName: null, accountName: 'fictional.master@example.invalid', avatar: false } as unknown as Session
    expect(signedInName(plain)).toBe('fictional.master')
    render(<UserMenu session={plain} language="en" onNavigate={() => {}} />)
    expect(screen.getByTestId('user-menu-name').textContent).toBe('fictional.master')
    expect(trigger().textContent).toContain('FM')
    expect(trigger().textContent).not.toContain('FICTIONAL Shipping')
    await openNavigationTestUserMenu(userEvent.setup())
    expect(who().querySelector('.user-menu__account')!.textContent).toBe('fictional.master@example.invalid')
    expect(who().querySelector('.user-menu__tenant')!.textContent).toBe('FICTIONAL Shipping')
  })

  it('says "Signed-in user" when the server names nobody', () => {
    const nameless = { ...session, displayName: null } as unknown as Session
    expect(signedInName(nameless)).toBeNull()
    render(<UserMenu session={nameless} language="tr" onNavigate={() => {}} />)
    expect(screen.getByTestId('user-menu-name').textContent).toBe('Oturum açan kullanıcı')
    expect(trigger().textContent).not.toContain('FICTIONAL Shipping')
  })
})
