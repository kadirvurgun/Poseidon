import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { UserMenu, signedInName } from './UserMenu'
import type { Session } from './directory-contract'
import { openNavigationTestUserMenu } from './workspace-navigation.test-fixture'

// DESIGN-01: sign-out moved from the page body into the user menu. A page with an unsaved draft still asks first.
const session = { authenticated: true, csrfToken: 'csrf-synthetic', displayName: 'FICTIONAL Operator', tenantName: 'FICTIONAL Shipping', canRead: true } as unknown as Session

describe('UserMenu sign-out', () => {
  afterEach(() => vi.restoreAllMocks())

  it('signs out only after the page guard lets it leave', async () => {
    const submit = vi.spyOn(HTMLFormElement.prototype, 'submit').mockImplementation(() => {})
    let pending: (() => void) | null = null
    const user = userEvent.setup()
    render(<UserMenu session={session} language="tr" onNavigate={() => {}} guardSignOut={action => { pending = action }} />)
    await openNavigationTestUserMenu(user)
    await user.click(await screen.findByRole('button', { name: 'Çıkış yap' }))
    expect(submit).not.toHaveBeenCalled()
    expect(pending).not.toBeNull()
    pending!()
    expect(submit).toHaveBeenCalledTimes(1)
  })

  it('signs out at once without a guard', async () => {
    const submit = vi.spyOn(HTMLFormElement.prototype, 'submit').mockImplementation(() => {})
    const user = userEvent.setup()
    render(<UserMenu session={session} language="tr" onNavigate={() => {}} />)
    await openNavigationTestUserMenu(user)
    await user.click(await screen.findByRole('button', { name: 'Çıkış yap' }))
    expect(submit).toHaveBeenCalledTimes(1)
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
