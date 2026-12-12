import { cleanup, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { EnterpriseSidebarNav, MenuPageBar, foldMenuText } from './EnterpriseSidebarNav'
import { enterpriseSections, footerSectionKeys, sectionOf } from './enterprise-sections'
import { menuOwner, panelPinnedStorageKey, readFavorites, readRecentPages, rememberRecentPage, toggleFavorite } from './menu-prefs'
import { menuPaletteScreens, screenLabel } from './EnterpriseChrome'
import { WorkspaceSearch } from './WorkspaceSearch'

// UAT2 menu v2 (PO 07.12.2026, "Menü v2 · açılır panel"): rail of ten sections, a panel over the content that closes after a
// page is chosen and can be pinned, favorites and recents, the location row, at most five tabs plus "More", filters, role
// views, actions and Ctrl+K by former names. Presentation only: the items are the server-projected destinations.
afterEach(() => { cleanup(); window.localStorage.clear() })
beforeEach(() => window.localStorage.clear())
const items = ['ptw-center', 'high-risk-work', 'safety-events', 'confidential-reporting', 'defects', 'work-order-center', 'job-pool', 'maintenance-history', 'user-admin', 'tug-job-board', 'noon-report']
  .map(key => ({ key, href: '/app/' + key }))
const props = { items, currentKey: 'defects', language: 'en' as const, onNavigate: vi.fn() }

describe('sections (data for help and the manual)', () => {
  it('derives ten sections with one group per page and places every key once; Definitions and Infrastructure sit at the foot', () => {
    expect(enterpriseSections.map(section => section.key)).toEqual(['today', 'fleet', 'operations', 'tug', 'safety', 'technical', 'people', 'compliance', 'analysis', 'definitions', 'settings'])
    const placed = enterpriseSections.flatMap(section => section.keys)
    expect(new Set(placed).size).toBe(placed.length)
    expect(enterpriseSections.flatMap(section => section.groups)).toHaveLength(68)
    expect(footerSectionKeys).toEqual(['definitions', 'settings'])
    expect(sectionOf('high-risk-work')?.group.key).toBe('permits')
    expect(sectionOf('role-uat')?.section.key).toBe('settings')
    expect(sectionOf('unknown-key')).toBeNull()
  })
})

describe('rail and panel', () => {
  it('shows only sections with an authorized page; the panel is closed until a section is chosen', () => {
    render(<nav aria-label="Test"><EnterpriseSidebarNav {...props} /></nav>)
    const rail = screen.getByRole('list', { name: 'Work areas' })
    expect(within(rail).getAllByRole('button').map(button => button.getAttribute('aria-label') ?? button.textContent))
      .toEqual(['Favorites', 'Operations area', 'Tug area', 'Safety area', 'Technical area'])
    expect(screen.getByRole('button', { name: 'Infrastructure area' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Today area' })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Technical area' })).toHaveAttribute('data-current', 'true')
    expect(screen.getByRole('button', { name: 'Technical area' })).toHaveAttribute('aria-expanded', 'false')
    expect(screen.queryByRole('button', { name: 'Maintenance jobs' })).not.toBeInTheDocument()
    expect(document.querySelector('[role="menu"], [role="menubar"], [role="tree"], [role="tablist"]')).toBeNull()
  })

  it('opens a section over the content with its groups and pages, closes it after a page is chosen, on Escape and outside', async () => {
    const user = userEvent.setup(), onNavigate = vi.fn()
    render(<><EnterpriseSidebarNav {...props} onNavigate={onNavigate} /><button>Outside</button></>)
    const technical = screen.getByRole('button', { name: 'Technical area' })
    await user.click(technical)
    expect(technical).toHaveAttribute('aria-expanded', 'true')
    expect(document.querySelector('.enterprise-rail-nav')).toHaveAttribute('data-flyout', 'true')
    const group = screen.getByRole('list', { name: 'Maintenance' })
    expect(within(group).getAllByRole('button').map(button => button.textContent)).toEqual(['Maintenance jobs', 'Defects and actions'])
    expect(screen.getByRole('button', { name: 'Defects and actions' })).toHaveAttribute('aria-current', 'page')
    await user.click(screen.getByRole('button', { name: 'Maintenance jobs' }))
    // The page opens on its landing view (the first authorized tab: the job pool).
    expect(onNavigate).toHaveBeenCalledWith('/app/job-pool')
    expect(technical).toHaveAttribute('aria-expanded', 'false')
    await user.click(screen.getByRole('button', { name: 'Safety area' }))
    expect(screen.getByRole('button', { name: 'Events and reports' })).toBeVisible()
    await user.keyboard('{Escape}')
    expect(screen.getByRole('button', { name: 'Safety area' })).toHaveAttribute('aria-expanded', 'false')
    expect(screen.getByRole('button', { name: 'Safety area' })).toHaveFocus()
    await user.click(screen.getByRole('button', { name: 'Safety area' }))
    await user.click(screen.getByRole('button', { name: 'Outside' }))
    expect(screen.getByRole('button', { name: 'Safety area' })).toHaveAttribute('aria-expanded', 'false')
    await user.click(screen.getByRole('button', { name: 'Safety area' }))
    await user.click(screen.getByRole('button', { name: 'Close the panel' }))
    expect(screen.getByRole('button', { name: 'Safety area' })).toHaveAttribute('aria-expanded', 'false')
  })

  it('pins the panel on this device: it stays open on the current section, survives a new page and gives the content room', async () => {
    const user = userEvent.setup(), onNavigate = vi.fn()
    const view = render(<EnterpriseSidebarNav {...props} onNavigate={onNavigate} />)
    await user.click(screen.getByRole('button', { name: 'Technical area' }))
    await user.click(screen.getByRole('button', { name: 'Pin the panel' }))
    expect(window.localStorage.getItem(panelPinnedStorageKey)).toBe('1')
    expect(view.container.querySelector('.enterprise-rail-nav')).toHaveAttribute('data-pinned', 'true')
    await user.click(screen.getByRole('button', { name: 'Maintenance jobs' }))
    expect(screen.getByRole('button', { name: 'Technical area' })).toHaveAttribute('aria-expanded', 'true')
    expect(screen.queryByRole('button', { name: 'Close the panel' })).not.toBeInTheDocument()
    view.unmount()
    render(<EnterpriseSidebarNav {...props} currentKey="safety-events" />)
    expect(screen.getByRole('button', { name: 'Safety area' })).toHaveAttribute('aria-expanded', 'true')
    await user.click(screen.getByRole('button', { name: 'Unpin the panel' }))
    expect(window.localStorage.getItem(panelPinnedStorageKey)).toBeNull()
  })

  it('hides tug pages while a ship is selected and ship pages while a tug is selected', () => {
    const { rerender } = render(<EnterpriseSidebarNav {...props} vesselKind="Ship" />)
    expect(screen.queryByRole('button', { name: 'Tug area' })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Operations area' })).toBeInTheDocument()
    rerender(<EnterpriseSidebarNav {...props} vesselKind="Tug" />)
    expect(screen.getByRole('button', { name: 'Tug area' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Operations area' })).not.toBeInTheDocument()
  })

  it('moves between rail buttons with the arrow keys, Home and End without navigating', async () => {
    const user = userEvent.setup(), onNavigate = vi.fn()
    render(<EnterpriseSidebarNav {...props} onNavigate={onNavigate} onSearch={vi.fn()} />)
    screen.getByRole('button', { name: 'Search pages, former screen names or records' }).focus()
    await user.keyboard('{ArrowDown}'); expect(screen.getByRole('button', { name: 'Favorites' })).toHaveFocus()
    await user.keyboard('{End}'); expect(screen.getByRole('button', { name: 'Infrastructure area' })).toHaveFocus()
    await user.keyboard('{Home}'); expect(screen.getByRole('button', { name: 'Search pages, former screen names or records' })).toHaveFocus()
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

  it('shows section › group › page and the authorized tabs of the page as links', async () => {
    const user = userEvent.setup(), onNavigate = vi.fn(), onToggleFavorite = vi.fn()
    render(bar('maintenance-history', items, { onNavigate, onToggleFavorite }))
    const location = screen.getByRole('navigation', { name: 'Location' })
    expect(within(location).getAllByRole('listitem').map(item => item.textContent)).toEqual(['Technical', 'Maintenance', 'Maintenance jobs'])
    const tabs = screen.getByRole('navigation', { name: 'Page tabs: Maintenance jobs' })
    expect(within(tabs).getAllByRole('link').map(link => link.getAttribute('href'))).toEqual(['/app/job-pool', '/app/maintenance-history', '/app/work-order-center'])
    expect(within(tabs).getByRole('link', { name: labelOf('maintenance-history')! })).toHaveAttribute('aria-current', 'page')
    await user.click(within(tabs).getByRole('link', { name: labelOf('work-order-center')! }))
    expect(onNavigate).toHaveBeenCalledWith('/app/work-order-center')
    await user.click(screen.getByRole('button', { name: 'Add to favorites: Maintenance jobs' }))
    expect(onToggleFavorite).toHaveBeenCalledWith('maintenance-jobs')
  })

  it('keeps at most five tabs in the bar and the rest under More, with the open tab always visible', async () => {
    const user = userEvent.setup()
    const keys = ['regulatory-library', 'compliance-workspace', 'regulatory-control', 'unified-regulatory', 'regulatory-coverage-matrix', 'sources', 'regulatory-corpus']
    render(bar('regulatory-corpus', keys.map(key => ({ key, href: '/app/' + key }))))
    const tabs = screen.getByRole('navigation', { name: 'Page tabs: Regulation centre' })
    const more = within(tabs).getByRole('button', { name: 'More' })
    expect(more).toHaveAttribute('aria-expanded', 'false')
    const inline = [...tabs.querySelectorAll(':scope > ul > li > a')].map(link => link.getAttribute('data-navigation-key'))
    expect(inline).toEqual(['regulatory-library', 'compliance-workspace', 'regulatory-control', 'unified-regulatory', 'regulatory-corpus'])
    await user.click(more)
    expect(more).toHaveAttribute('aria-expanded', 'true')
    expect([...document.getElementById(more.getAttribute('aria-controls')!)!.querySelectorAll('a')].map(link => link.getAttribute('data-navigation-key'))).toEqual(['regulatory-coverage-matrix', 'sources'])
    await user.keyboard('{Escape}')
    expect(more).toHaveAttribute('aria-expanded', 'false')
  })

  it('shows filters, role views and actions of the page as their own links', () => {
    const list = ['certificate-command-center', 'ism-certification', 'mlc-certification', 'renewal-workflow', 'today', 'master-dashboard', 'command-center'].map(key => ({ key, href: '/app/' + key }))
    const { rerender } = render(bar('ism-certification', list))
    expect(within(screen.getByRole('group', { name: 'Filter' })).getByRole('link', { name: labelOf('ism-certification')! })).toHaveAttribute('aria-current', 'page')
    expect(within(screen.getByRole('group', { name: 'Actions' })).getByRole('link', { name: labelOf('renewal-workflow')! })).toHaveAttribute('href', '/app/renewal-workflow')
    rerender(bar('master-dashboard', list))
    expect(within(screen.getByRole('navigation', { name: 'Location' })).getAllByRole('listitem').map(item => item.textContent)).toEqual(['Today', 'Today'])
    expect(within(screen.getByRole('group', { name: 'Role view' })).getByRole('link', { name: labelOf('master-dashboard')! })).toHaveAttribute('aria-current', 'page')
  })

  it('falls back to POSEIDON › title for a page outside the menu or one the caller cannot open', () => {
    const { container, rerender } = render(bar('help'))
    expect(container).toHaveTextContent('POSEIDONFallback')
    rerender(bar('defects', items.filter(item => item.key !== 'defects')))
    expect(screen.queryByRole('navigation', { name: 'Location' })).not.toBeInTheDocument()
  })

  it('uses the Turkish names', () => {
    render(<MenuPageBar items={items} currentKey="high-risk-work" language="tr" onNavigate={vi.fn()} labelOf={key => screenLabel(key, 'tr')} title="x" favorite={false} />)
    expect(within(screen.getByRole('navigation', { name: 'Konum' })).getAllByRole('listitem').map(item => item.textContent)).toEqual(['Emniyet', 'İş izni ve risk', 'İş izinleri'])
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
