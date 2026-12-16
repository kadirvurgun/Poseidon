import { cleanup, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { fittingTabs, PageViews } from './PageViews'
import { menuPaletteScreens, screenLabel } from './EnterpriseChrome'
import { menuPlace, menuViews, visibleMenu, visibleViewGroup } from './menu-v2'
import { readHomeChoice } from './menu-prefs'
import type { BadgeMap } from './workspace-badges'

// DESIGN-04 (PO 15.12.2026): the dashboards of Bugün are one compact row with an overflow list; grouped views of other pages
// are toggle chips. Only server-projected views appear; every entry is a link with its own address.
afterEach(() => { cleanup(); vi.unstubAllGlobals(); window.localStorage.clear() })
const of = (...keys: string[]) => keys.map(key => ({ key, href: '/app/' + key }))
const dashboards = menuViews.filter(view => view.page === 'today' && view.placement !== 'topbar').map(view => view.key)
const labelOf = (key: string) => screenLabel(key, 'en')
const base = { language: 'en' as const, onNavigate: vi.fn(), labelOf }
const row = () => screen.getByRole('navigation', { name: 'Dashboards' })
const hrefs = (root: HTMLElement) => within(root).getAllByRole('link').map(link => link.getAttribute('href'))

describe('dashboards of Bugün', () => {
  it('shows only the authorized dashboards, Today first, and nothing when there is no choice', () => {
    const { rerender, container } = render(<PageViews {...base} items={of('today', 'command-center', 'master-dashboard', 'audit')} currentKey="master-dashboard"/>)
    expect(hrefs(row())).toEqual(['/app/today', '/app/command-center', '/app/master-dashboard'])
    expect(within(row()).getByRole('link', { name: labelOf('master-dashboard')! })).toHaveAttribute('aria-current', 'page')
    expect(screen.queryByRole('button', { name: 'Other dashboards' })).not.toBeInTheDocument()
    rerender(<PageViews {...base} items={of('today', 'audit')} currentKey="today"/>); expect(container).toBeEmptyDOMElement()
    rerender(<PageViews {...base} items={of('audit')} currentKey="audit"/>); expect(container).toBeEmptyDOMElement()
  })

  it('keeps five in the row, the rest in the overflow list, and the open dashboard always in the row', async () => {
    const user = userEvent.setup(), onNavigate = vi.fn()
    expect(dashboards.length).toBeGreaterThan(10)
    const { rerender } = render(<PageViews {...base} onNavigate={onNavigate} owner="0000abcd" items={of(...dashboards)} currentKey="today" roleHome="/app/dpa-dashboard"/>)
    // The role's own dashboard stands directly after Today.
    expect(hrefs(row()).slice(0, 2)).toEqual(['/app/today', '/app/dpa-dashboard'])
    expect(hrefs(row())).toHaveLength(5)
    const more = screen.getByRole('button', { name: 'Other dashboards' })
    await user.click(more)
    expect(more).toHaveAttribute('aria-expanded', 'true')
    expect(new Set(hrefs(row()))).toEqual(new Set(dashboards.map(key => '/app/' + key)))
    await user.keyboard('{Escape}')
    expect(more).toHaveAttribute('aria-expanded', 'false'); expect(more).toHaveFocus()
    await user.click(more)
    await user.click(within(screen.getByRole('list', { name: 'Other dashboards' })).getByRole('link', { name: labelOf('masters-command')! }))
    expect(onNavigate).toHaveBeenCalledWith('/app/masters-command')
    expect(readHomeChoice('0000abcd')).toBe('masters-command')
    rerender(<PageViews {...base} owner="0000abcd" items={of(...dashboards)} currentKey="masters-command" roleHome="/app/dpa-dashboard"/>)
    expect(hrefs(row())).toHaveLength(5)
    expect(within(row()).getByRole('link', { name: labelOf('masters-command')! })).toHaveAttribute('aria-current', 'page')
  })

  it('keeps every dashboard an entry of the workspace search', () => {
    const found = menuPaletteScreens(of(...dashboards), 'tr').map(entry => entry.key)
    for (const key of dashboards) expect(found, key).toContain(key)
  })
})

it('shows as many dashboards as fit on one line beside the overflow button, at least one and at most five', () => {
  const widths = [60, 200, 120, 120, 110, 130, 140]
  expect(fittingTabs(widths, 120, 1200, 5)).toBe(5)
  expect(fittingTabs(widths, 120, 712, 5)).toBe(4)
  expect(fittingTabs(widths, 120, 358, 5)).toBe(1)
  expect(fittingTabs(widths, 120, 40, 5)).toBe(1)
  // Without a rest there is no overflow button to reserve room for.
  expect(fittingTabs([60, 100, 100], 120, 268, 5)).toBe(3)
})

describe('grouped views of other pages', () => {
  it('switches the inbox views by chips, with the pending count on its own view', async () => {
    const user = userEvent.setup(), onNavigate = vi.fn(), badges: BadgeMap = new Map([['safety-inbox', { state: 'KNOWN' as const, count: 3 }]])
    render(<PageViews {...base} onNavigate={onNavigate} badges={badges} items={of('mobile-task-center', 'safety-inbox', 'recommendation-inbox')} currentKey="mobile-task-center"/>)
    const chips = screen.getByRole('navigation', { name: 'Page views' })
    expect(hrefs(chips)).toEqual(['/app/mobile-task-center', '/app/safety-inbox', '/app/recommendation-inbox'])
    expect(chips.querySelector('[data-navigation-key="safety-inbox"]')).toHaveAttribute('aria-description', '3 open items')
    await user.click(chips.querySelector('[data-navigation-key="safety-inbox"]')!)
    expect(onNavigate).toHaveBeenCalledWith('/app/safety-inbox')
  })

  it('keeps the chips on one line: the open view among them, the rest behind one button that carries their pending counts', async () => {
    // 100 px for every label and for the button, 420 px for the line.
    vi.spyOn(HTMLElement.prototype, 'clientWidth', 'get').mockReturnValue(420)
    vi.spyOn(HTMLElement.prototype, 'getBoundingClientRect').mockReturnValue({ width: 100 } as DOMRect)
    const user = userEvent.setup(), onNavigate = vi.fn(), keys = ['requirement-master', 'ism-requirements', 'ism-atomic', 'solas-control', 'stcw-control', 'marpol-control']
    const badges: BadgeMap = new Map([['solas-control', { state: 'KNOWN' as const, count: 2 }], ['marpol-control', { state: 'KNOWN' as const, count: 3 }]])
    const { rerender } = render(<PageViews {...base} onNavigate={onNavigate} badges={badges} items={of(...keys)} currentKey="requirement-master"/>)
    const chips = screen.getByRole('navigation', { name: 'Page views' })
    expect(hrefs(chips)).toEqual(keys.slice(0, 3).map(key => '/app/' + key))
    const more = within(chips).getByRole('button', { name: 'Other views' })
    expect(more).toHaveAttribute('aria-description', '5 open items')
    more.focus(); await user.keyboard('{Enter}')
    expect(more).toHaveAttribute('aria-expanded', 'true')
    expect(hrefs(within(chips).getByRole('list', { name: 'Other views' }))).toEqual(keys.slice(3).map(key => '/app/' + key))
    await user.keyboard('{Escape}'); expect(more).toHaveFocus(); expect(more).toHaveAttribute('aria-expanded', 'false')
    await user.click(more); await user.click(within(chips).getByRole('link', { name: labelOf('marpol-control')! }))
    expect(onNavigate).toHaveBeenCalledWith('/app/marpol-control')
    // The open view takes the last place of the line.
    rerender(<PageViews {...base} items={of(...keys)} currentKey="marpol-control"/>)
    expect(hrefs(screen.getByRole('navigation', { name: 'Page views' }))).toEqual(['/app/requirement-master', '/app/ism-requirements', '/app/marpol-control'])
    vi.restoreAllMocks()
  })

  it('offers every member of every chip group on each of its members, and no chips on an ungrouped view', () => {
    const all = menuViews.map(view => ({ key: view.key, href: '/app/' + view.key }))
    const pages = new Map(visibleMenu(all, null).flatMap(section => section.pages).map(page => [page.page.id, page]))
    for (const view of menuViews) {
      const group = visibleViewGroup(pages.get(view.page)!, view.key)
      const { container } = render(<PageViews {...base} items={all} currentKey={view.key}/>)
      if (group?.kind === 'chips') expect([...container.querySelectorAll('.page-chips a')].map(link => link.getAttribute('href')), view.key).toEqual(group.views.map(member => member.href))
      else if (menuPlace(view.key)?.page.id !== 'today') expect(container, view.key).toBeEmptyDOMElement()
      cleanup()
    }
  })
})
