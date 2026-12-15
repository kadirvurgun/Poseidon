import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { UserMenu } from './UserMenu'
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
