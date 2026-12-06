import { cleanup, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { Wrench } from 'lucide-react'
import { EnterpriseAreaTabs, EnterpriseSidebarNav, railCollapsedStorageKey, type SidebarDestination } from './EnterpriseSidebarNav'
import { enterpriseSections, footerSectionKeys, sectionOf } from './enterprise-sections'
import { enterpriseDestinationKeys } from './enterprise-navigation'
import { localizedText } from '../i18n/messages'

// DESIGN-D4 (Claude Design 05.12.2026, Main + EkranEslemesi): rail of work areas, area panel with tab groups,
// folded rail with tooltips, and area tabs. Presentation only: the items are the server-projected destinations.
afterEach(() => { cleanup(); window.localStorage.clear() })
beforeEach(() => window.localStorage.clear())
const items: SidebarDestination[] = [
  ['ptw-center', 'Permit to work'], ['high-risk-work', 'High-risk work'], ['safety-events', 'Events and near misses'], ['defects', 'Defects'],
  ['work-order-center', 'Work orders'], ['user-admin', 'Users and permissions'],
].map(([key, label]) => ({ key, label, href: '/app/' + key, icon: Wrench }))

describe('menu areas (data)', () => {
  it('places every server destination key in exactly one area tab group, keeps settings and the project area at the foot', () => {
    const placed = enterpriseSections.flatMap(section => section.groups.flatMap(group => group.keys))
    expect(new Set(placed).size).toBe(placed.length)
    for (const key of enterpriseDestinationKeys) expect(placed, key).toContain(key)
    for (const section of enterpriseSections) expect(section.keys).toEqual(section.groups.flatMap(group => group.keys))
    expect(enterpriseSections.map(section => section.key)).toEqual(['today', 'fleet', 'operations', 'safety', 'technical', 'people', 'compliance', 'dashboards', 'reports', 'settings', 'project'])
    expect(footerSectionKeys).toEqual(['settings', 'project'])
    // The design split of the old assurance group: safety records to Safety, audit and evidence to Compliance and audit.
    expect(sectionOf('safety-events')?.section.key).toBe('safety')
    expect(sectionOf('management-of-change')?.section.key).toBe('safety')
    expect(sectionOf('audit-ready')?.section.key).toBe('compliance')
    expect(sectionOf('evidence-quality')?.section.key).toBe('compliance')
    expect(sectionOf('tenant-configuration')?.section.key).toBe('settings')
    expect(sectionOf('unknown-key')).toBeNull()
  })

  it('has a localized title for every area and tab group in the 17 catalogs (no raw key shown)', () => {
    const catalogs = import.meta.glob<{ pairs: Record<string, string> }>('../i18n/messages/*.json', { eager: true, import: 'default' })
    expect(Object.keys(catalogs)).toHaveLength(17)
    for (const [file, catalog] of Object.entries(catalogs)) for (const section of enterpriseSections) for (const label of [section.label, ...section.groups.map(group => group.label)]) {
      const text = catalog.pairs[label.replace(/^pairs\./, '')]
      expect(typeof text === 'string' && text.trim().length > 0, `${file}:${label}`).toBe(true)
    }
    expect(localizedText('tr', enterpriseSections[6].label)).toBe('Uyum ve Denetim')
  })
})

describe('rail and area panel', () => {
  it('shows only areas with an authorized screen, lists the open area by tab group and marks the current page', () => {
    render(<nav aria-label="Test"><EnterpriseSidebarNav items={items} currentKey="defects" language="en" onNavigate={vi.fn()} /></nav>)
    const areas = screen.getByRole('list', { name: 'Work areas' })
    expect(within(areas).getAllByRole('button').map(button => button.getAttribute('aria-label'))).toEqual(['Safety area', 'Technical area'])
    expect(screen.getByRole('button', { name: 'Settings area' })).toHaveAttribute('aria-expanded', 'false')
    expect(screen.queryByRole('button', { name: 'Today area' })).not.toBeInTheDocument()
    const technical = screen.getByRole('button', { name: 'Technical area' })
    expect(technical).toHaveAttribute('aria-expanded', 'true')
    expect(technical).toHaveAttribute('data-current', 'true')
    const panel = document.getElementById(technical.getAttribute('aria-controls')!)!
    const maintenance = within(panel).getByRole('list', { name: 'Maintenance' })
    expect(within(maintenance).getAllByRole('listitem')).toHaveLength(2)
    expect(within(maintenance).getByRole('button', { name: 'Defects' })).toHaveAttribute('aria-current', 'page')
    // nav + lists, never an ARIA menu or tree.
    expect(within(panel).getByText('Technical', { selector: 'p' })).toBeVisible()
    expect(document.querySelector('[role="menu"], [role="menubar"], [role="tree"], [role="tablist"]')).toBeNull()
  })

  it('moves between area buttons with the arrow keys, Home and End without navigating', async () => {
    const user = userEvent.setup(), onNavigate = vi.fn()
    render(<EnterpriseSidebarNav items={items} currentKey="defects" language="en" onNavigate={onNavigate} />)
    screen.getByRole('button', { name: 'Safety area' }).focus()
    await user.keyboard('{ArrowDown}'); expect(screen.getByRole('button', { name: 'Technical area' })).toHaveFocus()
    await user.keyboard('{ArrowDown}'); expect(screen.getByRole('button', { name: 'Settings area' })).toHaveFocus()
    await user.keyboard('{End}'); expect(screen.getByRole('button', { name: 'Collapse menu' })).toHaveFocus()
    await user.keyboard('{Home}'); expect(screen.getByRole('button', { name: 'Safety area' })).toHaveFocus()
    await user.keyboard('{Enter}')
    expect(screen.getByRole('button', { name: 'Safety area' })).toHaveAttribute('aria-expanded', 'true')
    expect(screen.getByRole('button', { name: 'Technical area' })).toHaveAttribute('aria-expanded', 'false')
    expect(screen.getByRole('button', { name: 'Permit to work' })).toBeVisible()
    expect(onNavigate).not.toHaveBeenCalled()
  })

  it('folds the panel away on this device only, opens the chosen area as a flyout and closes it on Escape or navigation', async () => {
    const user = userEvent.setup(), onNavigate = vi.fn()
    const view = render(<EnterpriseSidebarNav items={items} currentKey="defects" language="en" onNavigate={onNavigate} />)
    await user.click(screen.getByRole('button', { name: 'Collapse menu' }))
    expect(window.localStorage.getItem(railCollapsedStorageKey)).toBe('1')
    expect(view.container.querySelector('.enterprise-rail-nav')).toHaveAttribute('data-collapsed', 'true')
    expect(screen.queryByRole('searchbox')).toBeNull()
    expect(screen.getByRole('button', { name: 'Defects', hidden: true })).not.toBeVisible()
    // Folded: the area keeps its full accessible name; the tooltip text is decorative (aria-hidden).
    const safety = screen.getByRole('button', { name: 'Safety area' })
    expect(safety.querySelector('.enterprise-rail-tooltip')).toHaveAttribute('aria-hidden', 'true')
    expect(safety).toHaveAttribute('aria-expanded', 'false')
    await user.click(safety)
    expect(safety).toHaveAttribute('aria-expanded', 'true')
    expect(view.container.querySelector('.enterprise-rail-nav')).toHaveAttribute('data-flyout', 'true')
    expect(screen.getByRole('button', { name: 'Permit to work' })).toBeVisible()
    await user.keyboard('{Escape}')
    expect(safety).toHaveAttribute('aria-expanded', 'false')
    expect(safety).toHaveFocus()
    await user.click(safety)
    await user.click(screen.getByRole('button', { name: 'High-risk work' }))
    expect(onNavigate).toHaveBeenCalledWith('/app/high-risk-work')
    expect(safety).toHaveAttribute('aria-expanded', 'false')
    // The choice survives a new page.
    view.unmount()
    render(<EnterpriseSidebarNav items={items} currentKey="defects" language="en" onNavigate={onNavigate} />)
    expect(screen.getByRole('button', { name: 'Expand menu' })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Expand menu' }))
    expect(window.localStorage.getItem(railCollapsedStorageKey)).toBeNull()
    expect(screen.getByRole('button', { name: 'Defects' })).toBeVisible()
  })

  it('keeps the panel open in the narrow-screen drawer even when folded on the desktop', () => {
    window.localStorage.setItem(railCollapsedStorageKey, '1')
    const original = window.matchMedia
    window.matchMedia = ((query: string) => ({ matches: query === '(max-width: 900px)', media: query, addEventListener() {}, removeEventListener() {} })) as unknown as typeof window.matchMedia
    try {
      const view = render(<EnterpriseSidebarNav items={items} currentKey="defects" language="en" onNavigate={vi.fn()} />)
      expect(view.container.querySelector('.enterprise-rail-nav')).not.toHaveAttribute('data-collapsed')
      expect(screen.getByRole('button', { name: 'Defects' })).toBeVisible()
    } finally { window.matchMedia = original }
  })
})

describe('area tabs', () => {
  const tabItems = items.map(({ key, href, label }) => ({ key, href, label }))
  it('lists the authorized sibling screens of the current tab group as page links', async () => {
    const user = userEvent.setup(), onNavigate = vi.fn()
    render(<EnterpriseAreaTabs items={tabItems} currentKey="high-risk-work" language="en" onNavigate={onNavigate} />)
    const nav = screen.getByRole('navigation', { name: 'Area tabs: Safety · Permits and risk' })
    expect(within(nav).getAllByRole('link').map(link => link.textContent)).toEqual(['Permit to work', 'High-risk work'])
    expect(within(nav).getByRole('link', { name: 'High-risk work' })).toHaveAttribute('aria-current', 'page')
    expect(within(nav).getByRole('link', { name: 'Permit to work' })).toHaveAttribute('href', '/app/ptw-center')
    await user.click(within(nav).getByRole('link', { name: 'Permit to work' }))
    expect(onNavigate).toHaveBeenCalledWith('/app/ptw-center')
  })

  it('draws nothing for a single visible screen, an unplaced page or a page the caller cannot open', () => {
    const { container, rerender } = render(<EnterpriseAreaTabs items={tabItems} currentKey="safety-events" language="en" onNavigate={vi.fn()} />)
    expect(container).toBeEmptyDOMElement()
    rerender(<EnterpriseAreaTabs items={tabItems} currentKey="help" language="en" onNavigate={vi.fn()} />)
    expect(container).toBeEmptyDOMElement()
    rerender(<EnterpriseAreaTabs items={tabItems.filter(item => item.key !== 'high-risk-work')} currentKey="high-risk-work" language="en" onNavigate={vi.fn()} />)
    expect(container).toBeEmptyDOMElement()
  })

  it('uses the Turkish area and group names', () => {
    render(<EnterpriseAreaTabs items={tabItems} currentKey="defects" language="tr" onNavigate={vi.fn()} />)
    expect(screen.getByRole('navigation', { name: 'Alan sekmeleri: Teknik · Bakım' })).toBeInTheDocument()
  })
})
