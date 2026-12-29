import { beforeEach, describe, expect, it, vi } from 'vitest'
import { currentOfflineReader, forgetOfflineReader, reconcileOfflineReader, rememberOfflineReader } from './offline-reader-binding'

// QA finding 1 (OFF-03): on a shared terminal the previous user's offline read binding must not survive
// sign-out or another user's session in the same tab.
const tenant = '11111111-1111-4111-8111-111111111111', userA = '22222222-2222-4222-8222-222222222222', userB = '33333333-3333-4333-8333-333333333333'

describe('offline reader binding', () => {
  beforeEach(() => sessionStorage.clear())
  it('stores only an opaque hash, never the tenant or actor id', async () => {
    const owner = await rememberOfflineReader(tenant, userA)
    expect(owner).toMatch(/^[a-f0-9]{64}$/)
    expect(currentOfflineReader()).toBe(owner)
    expect(JSON.stringify({ ...sessionStorage })).not.toContain(userA)
  })
  it('keeps the binding for the same tenant and actor', async () => {
    const owner = await rememberOfflineReader(tenant, userA)
    await reconcileOfflineReader({ authenticated: true, tenantId: tenant, actorId: userA.toUpperCase() })
    expect(currentOfflineReader()).toBe(owner)
  })
  it.each([
    ['another user in the same tab', { authenticated: true, tenantId: tenant, actorId: userB }],
    ['a signed-out answer', { authenticated: false }],
    ['an unidentified session', { authenticated: true, tenantId: null, actorId: null }],
    ['no session answer', null],
  ])('drops the binding for %s', async (_, session) => {
    await rememberOfflineReader(tenant, userA)
    await reconcileOfflineReader(session)
    expect(currentOfflineReader()).toBeNull()
  })
  it('sign-out removes the binding before the logout navigation', async () => {
    vi.resetModules()
    vi.doMock('./use-qualification-recovery', () => ({ purgeQualificationRecovery: vi.fn() }))
    await rememberOfflineReader(tenant, userA)
    const { signOutNavigation, submitSignOut } = await import('./sign-out')
    vi.spyOn(signOutNavigation, 'assign').mockImplementation(() => {})
    vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify({ next: '/app' }), { status: 200 })))
    const signedOut = submitSignOut('synthetic-token')
    // The binding is gone before the logout request is even answered.
    expect(currentOfflineReader()).toBeNull()
    expect(await signedOut).toBe(true)
    vi.unstubAllGlobals()
    forgetOfflineReader()
  })
})
