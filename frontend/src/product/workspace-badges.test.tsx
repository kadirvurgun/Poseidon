import { cleanup, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { EnterpriseSidebarNav } from './EnterpriseSidebarNav'
import { visibleMenu } from './menu-v2'
import { badgeText, combineBadges, decodeWorkspaceBadges, hideWhenEmpty, sectionBadge, type BadgeMap } from './workspace-badges'

// UAT4 (menu v2 PO sheet "Sayı rozetleri"; "Senkron çakışmaları – yalnız çakışma olduğunda rozetle görünür").
afterEach(() => { cleanup(); window.localStorage.clear() })
const items = ['today', 'offline-conflict-center', 'workflow-engine', 'notification-escalation', 'defects'].map(key => ({ key, href: '/app/' + key }))
const known = (count: number) => ({ state: 'KNOWN' as const, count })
const badges = (entries: [string, { state: 'KNOWN'; count: number } | { state: 'UNKNOWN' }][]): BadgeMap => new Map(entries)

describe('badge contract', () => {
  it('reads the closed server shape and refuses anything else', () => {
    const map = decodeWorkspaceBadges({ asOf: '2026-12-07T08:00:00Z', badges: [{ key: 'offline-conflict-center', state: 'KNOWN', count: 2 }, { key: 'workflow-engine', state: 'UNKNOWN', count: null }] })
    expect(map.get('offline-conflict-center')).toEqual(known(2))
    expect(map.get('workflow-engine')).toEqual({ state: 'UNKNOWN' })
    for (const bad of [null, [], { asOf: 'x', badges: [], extra: 1 }, { asOf: 'x', badges: [{ key: 'a', state: 'UNKNOWN', count: 0 }] },
      { asOf: 'x', badges: [{ key: 'a', state: 'KNOWN', count: null }] }, { asOf: 'x', badges: [{ key: 'a', state: 'KNOWN', count: -1 }] },
      { asOf: 'x', badges: [{ key: 'a', state: 'KNOWN', count: 1 }, { key: 'a', state: 'KNOWN', count: 1 }] }])
      expect(() => decodeWorkspaceBadges(bad)).toThrow()
  })
  it('never turns UNKNOWN into a number: a sum with an unknown part is unknown', () => {
    expect(combineBadges([known(2), { state: 'UNKNOWN' }])).toEqual({ state: 'UNKNOWN' })
    expect(combineBadges([known(2), undefined, known(3)])).toEqual(known(5))
    expect(combineBadges([undefined])).toBeNull()
    expect([badgeText(known(0)), badgeText(known(7)), badgeText(known(100)), badgeText({ state: 'UNKNOWN' }), badgeText(null)]).toEqual([null, '7', '99+', '?', null])
  })
  it('hides sync conflicts only on a confirmed zero and never while it is open or unread', () => {
    const sections = visibleMenu(items, null)
    const pages = (list: ReturnType<typeof visibleMenu>) => list.flatMap(section => section.pages.map(page => page.page.id))
    expect(pages(sections)).toContain('sync-conflicts')
    expect(pages(hideWhenEmpty(sections, badges([['offline-conflict-center', known(0)]]), null))).not.toContain('sync-conflicts')
    expect(pages(hideWhenEmpty(sections, badges([['offline-conflict-center', known(0)]]), 'sync-conflicts'))).toContain('sync-conflicts')
    expect(pages(hideWhenEmpty(sections, badges([['offline-conflict-center', { state: 'UNKNOWN' }]]), null))).toContain('sync-conflicts')
    expect(pages(hideWhenEmpty(sections, null, null))).toContain('sync-conflicts')
    expect(pages(hideWhenEmpty(sections, badges([]), null))).toContain('sync-conflicts')
    const today = sections.find(section => section.section.key === 'today')!
    expect(sectionBadge(today, badges([['offline-conflict-center', known(3)]]))).toEqual(known(3))
  })
})

describe('rail and panel badges', () => {
  it('shows the section total on the rail icon and the page count in the panel, with words for assistive technology', async () => {
    const user = userEvent.setup()
    render(<EnterpriseSidebarNav items={items} currentKey="defects" language="en" onNavigate={vi.fn()} badges={badges([['offline-conflict-center', known(3)], ['workflow-engine', { state: 'UNKNOWN' }]])}/>)
    const today = screen.getByRole('button', { name: 'Today area, 3 open items' })
    expect(today.querySelector('.enterprise-count-badge')?.textContent).toBe('3')
    const settings = screen.getByRole('button', { name: 'Infrastructure area, Number of open items could not be read' })
    expect(settings.querySelector('.enterprise-count-badge')).toHaveAttribute('data-state', 'UNKNOWN')
    expect(settings.querySelector('.enterprise-count-badge')?.textContent).toBe('?')
    expect(screen.getByRole('button', { name: 'Technical area' }).querySelector('.enterprise-count-badge')).toBeNull()
    await user.click(today)
    const page = document.querySelector('[data-page="sync-conflicts"]')!
    expect(within(page as HTMLElement).getByText('3')).toHaveClass('enterprise-count-badge')
    expect(page).toHaveAttribute('aria-description', '3 open items')
  })
  it('a failed read shows no badges and hides nothing; a confirmed zero hides sync conflicts in Turkish too', async () => {
    const user = userEvent.setup()
    const { unmount } = render(<EnterpriseSidebarNav items={items} currentKey="defects" language="en" onNavigate={vi.fn()} badges={null}/>)
    expect(document.querySelector('.enterprise-count-badge')).toBeNull()
    await user.click(screen.getByRole('button', { name: 'Today area' }))
    expect(document.querySelector('[data-page="sync-conflicts"]')).not.toBeNull()
    unmount()
    render(<EnterpriseSidebarNav items={items} currentKey="defects" language="tr" onNavigate={vi.fn()} badges={badges([['offline-conflict-center', known(0)], ['workflow-engine', known(4)]])}/>)
    expect(document.querySelector('.enterprise-rail-item .enterprise-count-badge')?.textContent).toBe('4')
    expect(screen.getByRole('button', { name: /4 bekleyen iş$/ })).toBeInTheDocument()
    await user.click(screen.getAllByRole('button').find(button => button.getAttribute('aria-label')?.startsWith('Bugün'))!)
    expect(document.querySelector('[data-page="sync-conflicts"]')).toBeNull()
  })
})
