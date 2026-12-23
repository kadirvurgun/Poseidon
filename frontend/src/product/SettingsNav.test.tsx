import { render, screen } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import type { Session } from './api'

// DESIGN-D6-20261206 (Ayarlar): the settings centre lists only screens the server navigation grants. Synthetic session only.
const granted = vi.hoisted(() => ({ keys: [] as string[], loading: false, failed: false }))
vi.mock('./enterprise-navigation', () => ({
  useEnterpriseNavigation: () => ({ destinations: granted.keys.map(key => ({ key, href: '/app/' + key })), loading: granted.loading, failed: granted.failed, canSearch: false, searchGrant: null, epoch: 0, retry: () => undefined }),
}))
const { SettingsHub, visibleSettings } = await import('./SettingsNav')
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

describe('SettingsHub index (UAT2-DEFS, PO 020)', () => {
  it('lists the categories with their screen counts and filters cards by the search text', async () => {
    granted.keys = ['user-admin', 'permission-matrix', 'workflow-engine', 'system-lookups']
    const { default: userEvent } = await import('@testing-library/user-event')
    render(<SettingsHub session={session} language="en" onNavigate={vi.fn()}/>)
    const nav = screen.getByRole('navigation')
    expect(nav).toHaveTextContent('4')
    await userEvent.type(screen.getByRole('searchbox'), 'workflow')
    const hub = screen.getByTestId('settings-hub')
    expect([...hub.querySelectorAll('[data-settings-category]')].map(e => e.getAttribute('data-settings-category'))).toEqual(['process'])
    await userEvent.clear(screen.getByRole('searchbox')); await userEvent.type(screen.getByRole('searchbox'), 'zzz-none')
    expect(hub.querySelectorAll('[data-settings-category]')).toHaveLength(0)
    expect(hub).not.toHaveTextContent(/pending|waiting/i)
  })
})
