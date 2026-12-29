import { act, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { navigableUrl, navigateTo, useAppLocation } from './app-navigation'

const route = (path: string) => path.startsWith('/app/users') ? 'users' : path.startsWith('/app/') ? 'other' : null
let mounts = 0
function Page({ path }: { path: string }) { mounts++; return <p>{path}</p> }
function Router() {
  const { generation } = useAppLocation(route)
  return <Page key={generation} path={window.location.pathname}/>
}

describe('PO 06.12 in-place /app navigation', () => {
  afterEach(() => { window.history.replaceState(null, '', '/'); mounts = 0; vi.restoreAllMocks() })

  it('opens another /app page in place: the address changes and the page mounts fresh without a browser load', () => {
    window.history.replaceState(null, '', '/app/companies')
    const reload = vi.fn()
    render(<Router/>)
    const before = mounts
    window.addEventListener('beforeunload', reload)
    act(() => navigateTo('/app/users?tab=roles'))
    window.removeEventListener('beforeunload', reload)
    expect(window.location.pathname + window.location.search).toBe('/app/users?tab=roles')
    expect(screen.getByText('/app/users')).toBeVisible()
    expect(mounts).toBe(before + 1)
  })

  it('remounts the page on Back across an in-place entry', () => {
    window.history.replaceState(null, '', '/app/companies')
    render(<Router/>)
    act(() => navigateTo('/app/users'))
    const before = mounts
    act(() => { window.history.replaceState(null, '', '/app/companies'); window.dispatchEvent(new PopStateEvent('popstate', { state: null })) })
    expect(screen.getByText('/app/companies')).toBeVisible()
    expect(mounts).toBe(before + 1)
  })

  it('opens a plain /app link in place', () => {
    window.history.replaceState(null, '', '/app/companies')
    render(<><Router/><a href="/app/users">users</a></>)
    act(() => { screen.getByText('users').click() })
    expect(window.location.pathname).toBe('/app/users')
  })

  it('keeps unsaved work protected: a page that asks to confirm leaving is left with a normal browser load', () => {
    window.history.replaceState(null, '', '/app/companies')
    render(<Router/>)
    const guard = (event: Event) => { event.preventDefault() }
    window.addEventListener('beforeunload', guard)
    const before = mounts
    // jsdom does not implement navigation; the in-place path must not have been taken.
    vi.spyOn(console, 'error').mockImplementation(() => { })
    act(() => navigateTo('/app/users'))
    window.removeEventListener('beforeunload', guard)
    expect(window.location.pathname).toBe('/app/companies')
    expect(mounts).toBe(before)
  })
})

describe('hardening FE-XSS-02: only http(s) addresses are opened', () => {
  afterEach(() => { window.history.replaceState(null, '', '/'); vi.restoreAllMocks() })

  it.each(['javascript:alert(1)', ' JavaScript:alert(1)', 'data:text/html,<script>alert(1)</script>', 'vbscript:msgbox(1)', 'blob:https://evil.example/x', 'http://[bad'])(
    'drops %s', href => { expect(navigableUrl(href)).toBeNull() })

  it('keeps same-origin /app addresses and plain https addresses', () => {
    expect(navigableUrl('/app/users?tab=roles')?.pathname).toBe('/app/users')
    expect(navigableUrl('https://login.example.test/authorize')?.host).toBe('login.example.test')
  })

  it('a javascript: address neither runs nor changes the page, also with the router mounted', () => {
    window.history.replaceState(null, '', '/app/companies')
    render(<Router/>)
    const before = mounts
    const ran = vi.fn(); (window as unknown as { __ran: () => void }).__ran = ran
    vi.spyOn(console, 'error').mockImplementation(() => { })
    act(() => navigateTo('javascript:window.__ran()'))
    expect(ran).not.toHaveBeenCalled()
    expect(window.location.pathname).toBe('/app/companies')
    expect(mounts).toBe(before)
  })
})
