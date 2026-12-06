import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import type { Session } from './api'

// DESIGN-D6-20261206 (Ayarlar): the settings centre lists only screens the server navigation grants. Synthetic session only.
const granted = vi.hoisted(() => ({ keys: [] as string[], loading: false, failed: false }))
vi.mock('./enterprise-navigation', () => ({
  useEnterpriseNavigation: () => ({ destinations: granted.keys.map(key => ({ key, href: '/app/' + key })), loading: granted.loading, failed: granted.failed, canSearch: false, searchGrant: null, epoch: 0, retry: () => undefined }),
}))
const { SettingsHub, SettingsNav, visibleSettings } = await import('./SettingsNav')
const session = { authenticated: true, canRead: true } as unknown as Session
beforeEach(async () => { await changeAppLanguage('en', false); granted.keys = []; granted.loading = false; granted.failed = false })

describe('settings catalogue', () => {
  it('drops ungranted items and empty categories; hosted items follow their host screen', () => {
    const cats = visibleSettings(new Set(['permission-matrix', 'system-health']))
    expect(cats.map(c => c.id)).toEqual(['access', 'system'])
    expect(cats[0].items.map(i => i.id)).toEqual(['permission-matrix', 'user-groups', 'users-mfa'])
    expect(visibleSettings(new Set())).toEqual([])
  })
})

describe('SettingsNav', () => {
  it('marks the open screen, filters by words and navigates through the screen router', async () => {
    granted.keys = ['user-admin', 'permission-matrix', 'tenant-configuration', 'system-lookups', 'admin-dashboard']
    const go = vi.fn(), user = userEvent.setup()
    render(<SettingsNav session={session} current="system-lookups" language="en" onNavigate={go}/>)
    const nav = screen.getByRole('navigation', { name: 'Settings categories' })
    expect(within(nav).getByRole('link', { name: 'Overview' })).toHaveAttribute('href', '/app/admin-dashboard')
    const current = nav.querySelector('[aria-current="page"]')!
    expect(current).toHaveAttribute('data-settings-item', 'system-lookups')
    expect(nav.querySelector('[data-settings-item="dynamic-fields"]')).not.toBeNull()
    expect(nav.querySelector('[data-settings-item="audit"]')).toBeNull()
    await user.type(within(nav).getByRole('searchbox'), 'company rules')
    expect(nav.querySelectorAll('[data-settings-item]')).toHaveLength(1)
    await user.click(within(nav).getByRole('link', { name: 'Company rules' }))
    expect(go).toHaveBeenCalledWith('/app/tenant-configuration/rules')
  })
  it('reads a missing session or a failed menu as loading / unavailable, never as an empty grant', () => {
    render(<SettingsNav session={null} current="user-admin" language="en" onNavigate={vi.fn()}/>)
    expect(screen.getByText('Loading the settings you can open…')).toBeInTheDocument()
  })
})

describe('SettingsHub', () => {
  it('shows one card per granted category without inventing counts of settings or pending changes', () => {
    granted.keys = ['user-admin', 'workflow-engine']
    render(<SettingsHub session={session} language="en" onNavigate={vi.fn()}/>)
    const hub = screen.getByTestId('settings-hub')
    expect([...hub.querySelectorAll('[data-settings-category]')].map(e => e.getAttribute('data-settings-category'))).toEqual(['access', 'process'])
    expect(hub).toHaveTextContent('1 screens')
    expect(hub).not.toHaveTextContent(/pending|waiting/i)
  })
  it('says the menu could not be read instead of claiming nothing is available', () => {
    granted.failed = true
    render(<SettingsHub session={session} language="en" onNavigate={vi.fn()}/>)
    expect(screen.getByTestId('settings-hub')).toHaveTextContent('The settings menu could not be loaded')
  })
})
