import { cleanup, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { EnterpriseSidebarNav, MenuPageBar, foldMenuText } from './EnterpriseSidebarNav'
import { enterpriseSections, footerSectionKeys, sectionOf } from './enterprise-sections'
import { menuOwner, navCollapsedStorageKey, readFavorites, readRecentPages, rememberRecentPage, toggleFavorite } from './menu-prefs'
import { menuViews } from './menu-v2'
import { menuPaletteScreens, screenLabel } from './EnterpriseChrome'
import { WorkspaceSearch } from './WorkspaceSearch'

// UAT2 menu v2 (PO 07.12.2026) as redrawn by DESIGN-01, DESIGN-02 and DESIGN-04 (15.12.2026): one sidebar, an accordion of areas that can
// collapse to icons with flyouts, favorites and recents, the views of the open page listed under it, a one-line location
// and Ctrl+K by former names. Presentation only: the items are the server-projected destinations.
afterEach(() => { cleanup(); window.localStorage.clear() })
beforeEach(() => window.localStorage.clear())
const items = ['ptw-center', 'high-risk-work', 'safety-events', 'confidential-reporting', 'defects', 'work-order-center', 'job-pool', 'maintenance-history', 'user-admin', 'tug-job-board', 'noon-report']
  .map(key => ({ key, href: '/app/' + key }))
const props = { items, currentKey: 'defects', language: 'en' as const, onNavigate: vi.fn() }

describe('sections (data for help and the manual)', () => {
  it('derives ten sections with one group per page and places every key once; Settings sits at the foot', () => {
    expect(enterpriseSections.map(section => section.key)).toEqual(['today', 'fleet', 'operations', 'tug', 'safety', 'technical', 'people', 'compliance', 'analysis', 'settings'])
    const placed = enterpriseSections.flatMap(section => section.keys)
    expect(new Set(placed).size).toBe(placed.length)
    expect(enterpriseSections.flatMap(section => section.groups)).toHaveLength(71)
    expect(footerSectionKeys).toEqual(['settings'])
    expect(sectionOf('high-risk-work')?.group.key).toBe('permits')
    expect(sectionOf('role-uat')?.section.key).toBe('settings')
    expect(sectionOf('unknown-key')).toBeNull()
  })
})

describe('sidebar', () => {
  it('shows only areas with an authorized page, one row each; only the area of the open page is unfolded', () => {
    render(<nav aria-label="Test"><EnterpriseSidebarNav {...props} /></nav>)
    const areas = screen.getByRole('list', { name: 'Work areas' })
    expect(within(areas).getAllByRole('button').filter(button => button.hasAttribute('aria-expanded')).map(button => button.getAttribute('aria-label') ?? button.textContent))
      .toEqual(['Operations area', 'Tug area', 'Safety area', 'Technical area', 'Favorites'])
    expect(screen.getByRole('button', { name: 'Settings area' })).toHaveAttribute('aria-expanded', 'false')
    expect(screen.queryByRole('button', { name: 'Today area' })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Technical area' })).toHaveAttribute('data-current', 'true')
    expect(screen.getByRole('button', { name: 'Technical area' })).toHaveAttribute('aria-expanded', 'true')
    expect(screen.getByRole('button', { name: 'Defects and actions' })).toHaveAttribute('aria-current', 'page')
    // DESIGN-04: every other area is a folded row.
    for (const name of ['Operations area', 'Tug area', 'Safety area']) expect(screen.getByRole('button', { name })).toHaveAttribute('aria-expanded', 'false')
    expect(screen.getByRole('button', { name: 'Favorites' })).toHaveAttribute('aria-expanded', 'false')
    expect(document.querySelector('[role="menu"], [role="menubar"], [role="tree"], [role="tablist"]')).toBeNull()
  })

  it('lists the Today pages first without an area caption (DESIGN-02 Main artboard)', () => {
    render(<EnterpriseSidebarNav {...props} items={[{ key: 'today', href: '/app/today' }, ...items]} currentKey="today" />)
    expect(screen.queryByRole('button', { name: 'Today area' })).not.toBeInTheDocument()
    const today = screen.getByRole('button', { name: 'Today' })
    expect(today).toHaveAttribute('aria-current', 'page')
    expect(today.compareDocumentPosition(screen.getByRole('button', { name: 'Operations area' })) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
  })

  it('is an accordion: unfolding an area folds the others, and nothing of it is remembered', async () => {
    const user = userEvent.setup(), open = () => screen.getAllByRole('button').filter(button => button.getAttribute('aria-expanded') === 'true').map(button => button.getAttribute('aria-label') ?? button.textContent)
    const { rerender, unmount } = render(<EnterpriseSidebarNav {...props} />)
    expect(open()).toEqual(['Technical area'])
    for (const name of ['Safety area', 'Settings area']) { await user.click(screen.getByRole('button', { name })); expect(open()).toEqual([name]) }
    await user.click(screen.getByRole('button', { name: 'Favorites' })); expect(open()).toEqual(['Favorites'])
    // Opening a page unfolds its own area again.
    rerender(<EnterpriseSidebarNav {...props} currentKey="noon-report" />)
    expect(open()).toEqual(['Operations area'])
    await user.click(screen.getByRole('button', { name: 'Safety area' }))
    unmount(); render(<EnterpriseSidebarNav {...props} />)
    expect(open()).toEqual(['Technical area'])
    expect(Object.keys(window.localStorage)).toEqual([])
  })

  it('leads with Today, the inbox and sync conflicts only: dashboards and inbox views are no sidebar rows, Today stays marked on them', () => {
    const keys = ['today', 'command-center', 'master-dashboard', 'dpa-bridge', 'mobile-task-center', 'safety-inbox', 'my-safety-impact', 'recommendation-inbox', 'offline-conflict-center']
    render(<EnterpriseSidebarNav {...props} items={[...keys.map(key => ({ key, href: '/app/' + key })), ...items]} currentKey="dpa-bridge" labelOf={key => screenLabel(key, 'en')} />)
    const leading = document.querySelector<HTMLElement>('.app-nav__leading')!
    expect(within(leading).getAllByRole('button').map(button => button.textContent)).toEqual(['Today', 'My inbox', 'Sync conflicts'])
    expect(within(leading).queryAllByRole('link')).toEqual([])
    expect(within(leading).getByRole('button', { name: 'Today' })).toHaveAttribute('aria-current', 'page')
    expect(document.querySelectorAll('.app-nav__trigger[aria-expanded="true"]')).toHaveLength(0)
  })

  it('unfolds Settings to its groups, one at a time, and shows no caption over a single page', async () => {
    const user = userEvent.setup(), all = menuViews.map(view => ({ key: view.key, href: '/app/' + view.key }))
    const { unmount } = render(<EnterpriseSidebarNav {...props} items={all} currentKey="ports" />)
    const groups = () => [...document.querySelectorAll<HTMLButtonElement>('.app-nav__group')].map(button => [button.textContent, button.getAttribute('aria-expanded')])
    expect(groups()).toEqual([['Definitions', 'true'], ['Organisation', 'false'], ['System', 'false']])
    expect(screen.getByRole('button', { name: 'Ports' })).toHaveAttribute('aria-current', 'page')
    await user.click(screen.getByRole('button', { name: 'System' }))
    expect(groups()).toEqual([['Definitions', 'false'], ['Organisation', 'false'], ['System', 'true']])
    expect(within(screen.getByRole('list', { name: 'System' })).getByRole('button', { name: 'Project and pilot' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Ports' })).not.toBeInTheDocument()
    unmount()
    // One visible page of Permits and risk, one of Culture: two plain rows, no captions.
    render(<EnterpriseSidebarNav {...props} items={['ptw-center', 'emergency-readiness'].map(key => ({ key, href: '/app/' + key }))} currentKey="ptw-center" />)
    expect(document.querySelectorAll('.enterprise-nav-subgroup-title')).toHaveLength(0)
    expect(within(screen.getByRole('group', { name: 'Safety' })).getAllByRole('button').map(button => button.textContent)).toEqual(['Permits to work', 'Emergency preparedness'])
  })

  it('lists the views of the open page (former tabs, filters, role views, actions) under it as links', async () => {
    const user = userEvent.setup(), onNavigate = vi.fn(), labelOf = (key: string) => screenLabel(key, 'en')
    const { rerender } = render(<EnterpriseSidebarNav {...props} currentKey="maintenance-history" onNavigate={onNavigate} labelOf={labelOf} />)
    const views = screen.getByRole('list', { name: 'Page tabs: Maintenance jobs' })
    expect(within(views).getAllByRole('link').map(link => link.getAttribute('href'))).toEqual(['/app/job-pool', '/app/maintenance-history', '/app/work-order-center'])
    expect(within(views).getByRole('link', { name: labelOf('maintenance-history')! })).toHaveAttribute('aria-current', 'page')
    await user.click(within(views).getByRole('link', { name: labelOf('work-order-center')! }))
    expect(onNavigate).toHaveBeenCalledWith('/app/work-order-center')
    // Only the open page lists its views; a page with a single view lists none.
    rerender(<EnterpriseSidebarNav {...props} currentKey="defects" onNavigate={onNavigate} labelOf={labelOf} />)
    expect(screen.queryByRole('list', { name: 'Page tabs: Maintenance jobs' })).not.toBeInTheDocument()
    // The certificate families are chips of the page (PageViews.test.tsx); their one row stays marked, the action keeps its own.
    const list = ['certificate-command-center', 'ism-certification', 'mlc-certification', 'renewal-workflow'].map(key => ({ key, href: '/app/' + key }))
    rerender(<EnterpriseSidebarNav {...props} items={list} currentKey="ism-certification" onNavigate={onNavigate} labelOf={labelOf} />)
    const certificate = document.querySelector('.app-nav__views')!
    expect(within(certificate as HTMLElement).getAllByRole('link')).toHaveLength(2)
    expect(certificate.querySelector('[data-navigation-key="certificate-command-center"]')).toHaveAttribute('aria-current', 'page')
    expect(within(certificate as HTMLElement).getByRole('link', { name: labelOf('renewal-workflow')! })).toHaveAttribute('data-placement', 'action')
  })

  it('does not list a view that carries the name of its page a second time; the page row stays marked', () => {
    const labelOf = (key: string) => screenLabel(key, 'tr'), open = (keys: string[], currentKey: string) => {
      cleanup(); render(<EnterpriseSidebarNav {...props} language="tr" items={keys.map(key => ({ key, href: '/app/' + key }))} currentKey={currentKey} labelOf={labelOf} />)
      return [...document.querySelectorAll('.app-nav__view')].map(link => link.getAttribute('data-navigation-key'))
    }
    // Two views: both are chips of the page, the menu has the page row only.
    for (const current of ['voyage-live', 'operations-workspace']) {
      expect(open(['operations-workspace', 'voyage-live'], current)).toEqual([])
      const row = screen.getByRole('button', { name: 'Sefer merkezi' })
      expect(row).toHaveAttribute('aria-current', 'page'); expect(row).toHaveAttribute('data-navigation-key', 'voyage-live')
    }
    // More views: the others stay under the page row, the open one marked.
    const emergency = ['emergency-readiness', 'dangerous-goods-response', 'emergency-role-readiness']
    expect(open(emergency, 'emergency-readiness')).toEqual(emergency.slice(1))
    expect(screen.getByRole('button', { name: 'Acil durum hazırlığı' })).toHaveAttribute('aria-current', 'page')
    open(emergency, 'emergency-role-readiness')
    expect(document.querySelector('.app-nav__view[aria-current="page"]')).toHaveAttribute('data-navigation-key', 'emergency-role-readiness')
  })

  it('expands and collapses an area in place with its groups and pages, and navigates to the landing view of a page', async () => {
    const user = userEvent.setup(), onNavigate = vi.fn()
    render(<EnterpriseSidebarNav {...props} onNavigate={onNavigate} />)
    const technical = screen.getByRole('button', { name: 'Technical area' })
    const group = screen.getByRole('list', { name: 'Maintenance' })
    expect(within(group).getAllByRole('button').map(button => button.textContent)).toEqual(['Maintenance jobs', 'Defects and actions'])
    await user.click(screen.getByRole('button', { name: 'Maintenance jobs' }))
    // The page opens on its landing view (the first authorized tab: the job pool).
    expect(onNavigate).toHaveBeenCalledWith('/app/job-pool')
    await user.click(technical)
    expect(technical).toHaveAttribute('aria-expanded', 'false')
    expect(screen.queryByRole('button', { name: 'Maintenance jobs' })).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Safety area' }))
    expect(screen.getByRole('button', { name: 'Events and reports' })).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Safety area' }))
    expect(screen.getByRole('button', { name: 'Safety area' })).toHaveAttribute('aria-expanded', 'false')
    expect(screen.queryByRole('button', { name: 'Events and reports' })).not.toBeInTheDocument()
  })

  it('collapses to icons on this device; an area then opens its pages in a flyout that Escape and an outside click close', async () => {
    const user = userEvent.setup(), onNavigate = vi.fn()
    const view = render(<><EnterpriseSidebarNav {...props} onNavigate={onNavigate} /><button>Outside</button></>)
    await user.click(screen.getByRole('button', { name: 'Collapse menu' }))
    expect(window.localStorage.getItem(navCollapsedStorageKey)).toBe('1')
    expect(view.container.querySelector('.app-nav')).toHaveAttribute('data-collapsed', 'true')
    const safety = screen.getByRole('button', { name: 'Safety area' })
    expect(screen.getByRole('button', { name: 'Technical area' })).toHaveAttribute('aria-expanded', 'false')
    await user.click(safety)
    expect(safety).toHaveAttribute('aria-expanded', 'true')
    await user.keyboard('{Escape}')
    expect(safety).toHaveAttribute('aria-expanded', 'false')
    expect(safety).toHaveFocus()
    await user.click(safety)
    await user.click(screen.getByRole('button', { name: 'Outside' }))
    expect(safety).toHaveAttribute('aria-expanded', 'false')
    await user.click(safety)
    await user.click(screen.getByRole('button', { name: 'Events and reports' }))
    expect(onNavigate).toHaveBeenCalled()
    expect(safety).toHaveAttribute('aria-expanded', 'false')
    await user.click(screen.getByRole('button', { name: 'Expand menu' }))
    expect(window.localStorage.getItem(navCollapsedStorageKey)).toBeNull()
  })

  it('hides tug pages while a ship is selected and ship pages while a tug is selected', () => {
    const { rerender } = render(<EnterpriseSidebarNav {...props} vesselKind="Ship" />)
    expect(screen.queryByRole('button', { name: 'Tug area' })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Operations area' })).toBeInTheDocument()
    rerender(<EnterpriseSidebarNav {...props} vesselKind="Tug" />)
    expect(screen.getByRole('button', { name: 'Tug area' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Operations area' })).not.toBeInTheDocument()
  })

  it('moves between area buttons with the arrow keys, Home and End without navigating', async () => {
    const user = userEvent.setup(), onNavigate = vi.fn()
    render(<EnterpriseSidebarNav {...props} onNavigate={onNavigate} />)
    screen.getByRole('button', { name: 'Operations area' }).focus()
    await user.keyboard('{ArrowDown}'); expect(screen.getByRole('button', { name: 'Tug area' })).toHaveFocus()
    await user.keyboard('{End}'); expect(screen.getByRole('button', { name: 'Settings area' })).toHaveFocus()
    await user.keyboard('{Home}'); expect(screen.getByRole('button', { name: 'Operations area' })).toHaveFocus()
    expect(onNavigate).not.toHaveBeenCalled()
  })

  it('lists favorites and recent pages of this user only while they are still authorized', async () => {
    const user = userEvent.setup(), owner = menuOwner({ tenantId: '10000000-0000-0000-0000-000000000001', actorId: '20000000-0000-0000-0000-000000000001' })!
    expect(owner).toMatch(/^[0-9a-f]{8}$/)
    expect(toggleFavorite(owner, 'permits')).toEqual(['permits'])
    toggleFavorite(owner, 'regulatory-center')
    rememberRecentPage(owner, 'defect-actions'); rememberRecentPage(owner, 'permits')
    expect(readRecentPages(owner)).toEqual(['permits', 'defect-actions'])
    // Another user on the same device sees nothing of it; no identifier is stored in clear.
    expect(readFavorites(menuOwner({ tenantId: '10000000-0000-0000-0000-000000000001', actorId: '20000000-0000-0000-0000-000000000002' }))).toEqual([])
    expect(JSON.stringify({ ...window.localStorage })).not.toContain('20000000-0000-0000-0000-000000000001')
    render(<EnterpriseSidebarNav {...props} owner={owner} favorites={readFavorites(owner)} />)
    await user.click(screen.getByRole('button', { name: 'Favorites' }))
    expect(within(screen.getByRole('list', { name: 'Favorites' })).getAllByRole('button').map(button => button.textContent)).toEqual(['Permits to work'])
    expect(within(screen.getByRole('list', { name: 'Recently opened' })).getAllByRole('button').map(button => button.textContent)).toEqual(['Permits to work', 'Defects and actions'])
    expect(toggleFavorite(owner, 'permits')).toEqual(['regulatory-center'])
  })
})

describe('page bar', () => {
  const labelOf = (key: string) => screenLabel(key, 'en')
  const bar = (currentKey: string, list = items, extra: Partial<Parameters<typeof MenuPageBar>[0]> = {}) =>
    <MenuPageBar items={list} currentKey={currentKey} language="en" onNavigate={vi.fn()} labelOf={labelOf} title="Fallback" favorite={false} {...extra} />

  it('shows section › group › page (and the open view) in one line with the favorite star, never a tab bar', async () => {
    const user = userEvent.setup(), onNavigate = vi.fn(), onToggleFavorite = vi.fn()
    render(bar('maintenance-history', items, { onNavigate, onToggleFavorite }))
    const location = screen.getByRole('navigation', { name: 'Location' })
    expect(within(location).getAllByRole('listitem').map(item => item.textContent)).toEqual(['Technical', 'Maintenance', 'Maintenance jobs', labelOf('maintenance-history')])
    // DESIGN-02: the views of the page are sidebar entries; the location row holds no tabs, filters or actions.
    expect(screen.queryByRole('navigation', { name: 'Page tabs: Maintenance jobs' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'More' })).not.toBeInTheDocument()
    await user.click(within(location).getByRole('link', { name: 'Maintenance jobs' }))
    expect(onNavigate).toHaveBeenCalledWith('/app/job-pool')
    await user.click(screen.getByRole('button', { name: 'Add to favorites: Maintenance jobs' }))
    expect(onToggleFavorite).toHaveBeenCalledWith('maintenance-jobs')
  })

  it('names a role view of Today as the open view', () => {
    const list = ['today', 'master-dashboard', 'command-center'].map(key => ({ key, href: '/app/' + key }))
    render(bar('master-dashboard', list))
    expect(within(screen.getByRole('navigation', { name: 'Location' })).getAllByRole('listitem').map(item => item.textContent)).toEqual(['Today', labelOf('master-dashboard')])
    expect(screen.queryByRole('group', { name: 'Role view' })).not.toBeInTheDocument()
  })

  it('falls back to POSEIDON › title for a page outside the menu or one the caller cannot open', () => {
    const { container, rerender } = render(bar('help'))
    expect(container).toHaveTextContent('POSEIDONFallback')
    rerender(bar('defects', items.filter(item => item.key !== 'defects')))
    expect(screen.queryByRole('navigation', { name: 'Location' })).not.toBeInTheDocument()
  })

  it('uses the Turkish names', () => {
    render(<MenuPageBar items={items} currentKey="high-risk-work" language="tr" onNavigate={vi.fn()} labelOf={key => screenLabel(key, 'tr')} title="x" favorite={false} />)
    expect(within(screen.getByRole('navigation', { name: 'Konum' })).getAllByRole('listitem').map(item => item.textContent)).toEqual(['Emniyet', 'İş izni ve risk', 'İş izinleri', screenLabel('high-risk-work', 'tr')])
  })
})

describe('Ctrl+K over pages, tabs and former names', () => {
  it('builds entries only from authorized views and tells where a former screen moved', () => {
    const list = [...items, { key: 'poseidon-copilot', href: '/app/poseidon-copilot' }, { key: 'mobile-operations', href: '/app/mobile-operations' }]
    const screens = menuPaletteScreens(list, 'tr')
    expect(screens.find(entry => entry.key === 'page:permits')).toMatchObject({ label: 'İş izinleri', href: '/app/ptw-center', hint: 'Emniyet › İş izni ve risk › İş izinleri' })
    expect(screens.find(entry => entry.key === 'confidential-reporting')).toMatchObject({ hint: 'Yeni yeri: Emniyet › Olaylar ve bildirimler · İşlem', terms: ['Gizli bildirim'] })
    expect(screens.find(entry => entry.key === 'poseidon-copilot')?.hint).toBe('Üst çubukta')
    expect(screens.find(entry => entry.key === 'mobile-operations')?.hint).toBe('Yalnız mobil uygulamada')
    expect(screens.some(entry => entry.key === 'today' || entry.key === 'fleet')).toBe(false)
  })

  it('finds the new place by a former Turkish menu name with Turkish folding', async () => {
    const user = userEvent.setup(), onNavigate = vi.fn()
    render(<WorkspaceSearch language="tr" screens={menuPaletteScreens(items, 'tr')} authorization="allowed" grant={{}} onRetryAuthorization={vi.fn()} onClose={vi.fn()} onNavigate={onNavigate} />)
    await user.type(screen.getByRole('searchbox'), 'gizli BILDIRIM')
    const option = screen.getByRole('option', { name: /Gizli bildirim|Yeni yeri/ })
    expect(option).toHaveTextContent('Yeni yeri: Emniyet › Olaylar ve bildirimler · İşlem')
    await user.click(option)
    expect(onNavigate).toHaveBeenCalledWith('/app/confidential-reporting')
    expect(foldMenuText('İŞ EMİRLERİ', 'tr')).toBe(foldMenuText('is emirleri', 'tr'))
  })
})
