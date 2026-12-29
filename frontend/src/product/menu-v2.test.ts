import { describe, expect, it } from 'vitest'
import { readFileSync, existsSync } from 'node:fs'
import { resolve } from 'node:path'
import { footerSectionKeys, menuGroups, menuPage, menuPages, menuPlace, menuSections, menuViewGroups, menuViews, pageFitsVessel, pageNamedViews, screenMenuKey, sheetKeys, sidebarChildren, sidebarViews, visibleMenu, visibleViewGroup } from './menu-v2'
import { analysisScreens } from './route-catalog'
import { settleAppRoute } from './route-registry'
import { enterpriseDestinationKeys } from './enterprise-navigation'
import { screenLabel } from './EnterpriseChrome'
import { localizedText } from '../i18n/messages'

// UAT2 menu v2 (PO 07.12.2026, .runtime/po-uat-20261207/menu-tree.txt sheets "Yeni menü" and "Eşleme").
const counts = (placement: string) => menuViews.filter(view => view.source === 'sheet' && view.placement === placement).length

describe('menu v2 data (Yeni menü)', () => {
  it('has the 10 sections of the PO order, 13 groups and 83 pages; Ayarlar sits at the foot (DESIGN-04: one section for definitions and settings)', () => {
    expect(menuSections.map(section => section.key)).toEqual(['today', 'fleet', 'operations', 'tug', 'safety', 'technical', 'people', 'compliance', 'analysis', 'settings'])
    expect(menuGroups).toHaveLength(13)
    expect(menuPages).toHaveLength(83)
    expect(menuSections.map(section => section.pages.length)).toEqual([3, 2, 8, 5, 7, 10, 7, 10, 3, 28])
    expect(footerSectionKeys).toEqual(['settings'])
    expect(menuGroups.filter(group => group.section === 'settings').map(group => localizedText('tr', group.label))).toEqual(['Tanımlar', 'Organizasyon', 'Sistem'])
    // No one-item groups anywhere, and the pages of a group stand together.
    for (const group of menuGroups) {
      const at = menuPages.flatMap((page, index) => page.group === group.key ? [index] : [])
      expect(at.length, group.key).toBeGreaterThanOrEqual(2)
      expect(at.at(-1)! - at[0], group.key).toBe(at.length - 1)
    }
    for (const page of menuPages) if (page.group) expect(menuGroups.find(group => group.key === page.group)?.section, page.id).toBe(page.section)
    // Small sections have no group (Bugün, Filo, Römorkör, Personel, Raporlar).
    for (const section of ['today', 'fleet', 'tug', 'people', 'analysis']) expect(menuPages.filter(page => page.section === section && page.group)).toEqual([])
  })

  it('names every section, group and page in all 17 catalogs', () => {
    const catalogs = import.meta.glob<{ pairs: Record<string, string> }>('../i18n/messages/*.json', { eager: true, import: 'default' })
    expect(Object.keys(catalogs)).toHaveLength(17)
    for (const [file, catalog] of Object.entries(catalogs)) for (const label of [...menuSections.map(s => s.label), ...menuGroups.map(g => g.label), ...menuPages.map(p => p.label)])
      expect(catalog.pairs[label.replace(/^pairs\./, '')]?.trim(), `${file}:${label}`).toBeTruthy()
    expect(localizedText('tr', menuSections[3].label)).toBe('Römorkör')
    expect(localizedText('tr', menuPage('project-pilot')!.label)).toBe('Proje ve pilot')
    expect(localizedText('en', menuSections[8].label)).toBe('Reports') // RPT-01: former Analysis
  })
})

describe('Eşleme mapping (199 old menu items)', () => {
  it('maps every sheet key exactly once with the sheet placement counts', () => {
    expect(sheetKeys).toHaveLength(199)
    expect(new Set(sheetKeys).size).toBe(199)
    const all = menuViews.map(view => view.key)
    expect(new Set(all).size).toBe(all.length)
    expect({ page: counts('page'), tab: counts('tab'), filter: counts('filter'), action: counts('action'), role: counts('role'), topbar: counts('topbar'), mobile: counts('mobile') })
      .toEqual({ page: 60, tab: 103, filter: 12, action: 8, role: 13, topbar: 2, mobile: 1 })
    for (const view of menuViews) expect(menuPage(view.page), view.key).not.toBeNull()
    // Every page hosts at least one view that can land it.
    for (const page of menuPages) expect(page.views.some(view => ['page', 'tab', 'filter', 'role'].includes(view.placement)), page.id).toBe(true)
  })

  it('matches the PO export (docs/menu-v2/menu-tree-20261207.txt) row by row', () => {
    const file = resolve(__dirname, '../../../docs/menu-v2/menu-tree-20261207.txt')
    expect(existsSync(file)).toBe(true)
    const lines = readFileSync(file, 'utf8').split(/\r?\n/)
    const start = lines.indexOf('## Eşleme None None') + 2
    const rows = lines.slice(start).filter(line => line && !line.startsWith('## ')).slice(0, 199).map(line => line.split(' | ').map(cell => cell.trim()))
    expect(rows).toHaveLength(199)
    const placement: Record<string, string> = { Sayfa: 'page', Sekme: 'tab', Filtre: 'filter', Buton: 'action', 'Rol görünümü': 'role', 'Üst çubuk': 'topbar', 'Yalnız mobil': 'mobile' }
    // The deliberate departures from the sheet. UX-03 (11.12.2026, docs/analysis/product-ux-gap-20261211.md §2): master data has its
    // own pages. RPT-01: Analiz is the Raporlar area and its former Raporlar page the report library. DESIGN-04 (PO 15.12.2026,
    // "sol menü hâlâ çok karışık"): Mevzuat değişiklikleri is a view group of Mevzuat merkezi.
    const sections: Record<string, string> = { Analiz: 'Raporlar' }
    const pages: Record<string, string> = { Raporlar: 'Rapor kütüphanesi', 'Şirketler ve kullanıcılar': 'Kullanıcılar ve yetkiler', 'Sistem tanımları': 'Parametreler ve sistem tanımları', 'Mevzuat değişiklikleri': 'Mevzuat merkezi' }
    const moved: Record<string, { page?: string; placement: string }> = {
      companies: { page: 'Şirketler', placement: 'page' }, 'system-lookups': { page: 'Kod listeleri ve ek alanlar', placement: 'page' },
      'regulatory-change-register': { placement: 'tab' },
      // UXF-10: the notification page with the company's escalation rules is a company definition (Tanımlar) of its own.
      'notification-escalation': { page: 'Bildirim yükseltme kuralları', placement: 'page' },
      // QA-030 (UAT 29.12.2026): the assistant limits page is not listed in the menu; Settings › Parameters opens it.
      'regulatory-ai-governance': { placement: 'topbar' },
    }
    for (const row of rows) {
      const key = row[10], place = menuPlace(key)!
      expect(place, key).not.toBeNull()
      expect(localizedText('tr', place.section.label), key).toBe(sections[row[2]] ?? row[2])
      expect(localizedText('tr', place.page.label), key).toBe(moved[key]?.page ?? pages[row[3]] ?? row[3])
      expect(place.view.placement, key).toBe(moved[key]?.placement ?? placement[row[4]])
      expect(place.view.formerName, key).toBe(row[1])
    }
  })

  it('places every server destination key and every lens-only key once, each with a localized label', () => {
    for (const key of [...enterpriseDestinationKeys, 'crew', 'crew-certificates', 'training-position-matrix', 'safe-manning', 'equipment', 'maintenance', 'import', 'data-reconciliation']) {
      expect(menuPlace(key), key).not.toBeNull()
    }
    for (const view of menuViews) { expect(screenLabel(view.key, 'tr'), view.key).toBeTruthy(); expect(screenLabel(view.key, 'en'), view.key).toBeTruthy() }
  })

  it('opens every one of the 241 route catalog IDs on a page that has a place in the new menu', () => {
    const unplaced: string[] = []
    for (const [id] of analysisScreens) {
      const { href, result } = settleAppRoute(`/app/${id}`)
      const screen = result.kind === 'screen' || result.kind === 'pick-vessel' ? result.id : null
      expect(screen, id).not.toBeNull()
      const key = screenMenuKey(screen!) ?? screenMenuKey(/^\/app\/([a-z0-9-]+)/.exec(href)?.[1] ?? '')
      if (!key || !menuPlace(key)) unplaced.push(id)
    }
    expect(unplaced).toEqual([])
  })

  it('puts the PO placement changes where the sheet says', () => {
    // Proje → Ayarlar › Proje ve pilot (server shows it only to the project team).
    for (const key of ['role-uat', 'pilot-gate', 'pilot-program', 'pilot-mode', 'customer-value', 'tug-demo-journey']) expect(menuPlace(key)?.page.id, key).toBe('project-pilot')
    expect(menuPlace('pilot-mode')?.section.key).toBe('settings')
    // Mobil operasyon leaves the desktop menu; Copilot moves to the top bar; role dashboards become role views of Bugün.
    expect(menuPlace('mobile-operations')?.view.placement).toBe('mobile')
    expect(menuPlace('poseidon-copilot')?.view.placement).toBe('topbar')
    for (const key of ['master-dashboard', 'dpa-dashboard', 'chief-engineer-dashboard', 'crew-dashboard', 'auditor-dashboard', 'admin-dashboard', 'executive-dashboard'])
      expect([menuPlace(key)?.page.id, menuPlace(key)?.view.placement], key).toEqual(['today', 'role'])
    expect(menuPlace('ism-certification')?.view.placement).toBe('filter')
    expect(menuPlace('tug-job-intake')?.view.placement).toBe('action')
    expect(menuPlace('emergency-role-readiness')?.section.key).toBe('safety')
    expect(screenMenuKey('help')).toBeNull()
    // UXF-10: the notification escalation rules open from Ayarlar › Tanımlar.
    expect(menuPlace('notification-escalation')?.page).toMatchObject({ id: 'notification-escalation-page', section: 'settings', group: 'definitions' })
    expect(menuPlace('notification-escalation')?.view.placement).toBe('page')
  })
})

describe('one visible place for every view (DESIGN-04)', () => {
  const everything = menuViews.map(view => ({ key: view.key, href: `/app/${view.key}` }))
  it('reaches every desktop view from a sidebar row, or from a row or chip of the same page', () => {
    const reached = new Set<string>()
    for (const { pages } of visibleMenu(everything, null)) for (const page of pages) {
      reached.add(page.landing.view.key) // the page row
      const rows = sidebarViews(page)
      // A page with one row lists none: that row is the page itself. The same holds for the one view that carries the page's name.
      const listed = sidebarChildren(page)
      for (const row of listed) reached.add(row.view.view.key)
      for (const row of rows) if (!listed.includes(row) && !listed.some(entry => entry.view === row.view)) expect(row.view, page.page.id).toBe(page.landing)
      for (const row of rows) for (const member of visibleViewGroup(page, row.view.view.key)?.views ?? []) reached.add(member.view.key)
    }
    expect(menuViews.filter(view => !['topbar', 'mobile'].includes(view.placement) && !reached.has(view.key)).map(view => view.key)).toEqual([])
  })
  it('keeps the same promise for any single authorized view', () => {
    for (const view of menuViews.filter(entry => !['topbar', 'mobile', 'action'].includes(entry.placement))) {
      const page = visibleMenu([{ key: view.key, href: `/app/${view.key}` }], null)[0].pages[0]
      expect([page.href, sidebarViews(page).map(row => row.view.view.key)], view.key).toEqual([`/app/${view.key}`, [view.key]])
    }
  })
  it('never repeats the name of a page under it (PO 16.12.2026), for all views and for any one page with a missing view', () => {
    for (const language of ['tr', 'en'] as const) for (const missing of [null, ...menuViews.map(view => view.key)])
      for (const { pages } of visibleMenu(everything.filter(item => item.key !== missing), null)) for (const page of pages)
        expect(sidebarChildren(page).map(row => screenLabel(row.view.view.key, language)), `${language}:${page.page.id} without ${missing}`).not.toContain(localizedText(language, page.page.label))
    // The page row opens the view that carries its name, and that view belongs to the page it names.
    const pages = new Map(visibleMenu(everything, null).flatMap(section => section.pages).map(page => [page.page.id, page]))
    for (const key of pageNamedViews) expect(pages.get(menuPlace(key)!.page.id)!.landing.view.key, key).toBe(key)
    // Two views of one page stand in the page as chips, not as one lone row under the page row.
    for (const id of ['voyage-center', 'tug-center', 'permits', 'fitness', 'watch-rest']) {
      expect(sidebarChildren(pages.get(id)!), id).toEqual([])
      expect(visibleViewGroup(pages.get(id)!, pages.get(id)!.landing.view.key), id).toMatchObject({ kind: 'chips', views: [{}, {}] })
    }
    expect(sidebarChildren(pages.get('management-review-page')!)).toEqual([])
    expect(visibleViewGroup(pages.get('management-review-page')!, 'management-review')).toMatchObject({ kind: 'chips', views: [{}, {}, {}] }) // NP-11 adds the Master's review.
    // One menu per (language, missing view): quadratic in the view count; ~3.5 s alone, so the default 5 s fails under parallel load.
  }, 30_000)
  it('groups only views of one page, each once, and shows the dashboards and the inbox as one sidebar row each', () => {
    const members = menuViewGroups.flatMap(group => group.keys.map(key => [key, group.page]))
    expect(new Set(members.map(([key]) => key)).size).toBe(members.length)
    for (const [key, page] of members) expect(menuPlace(key)?.page.id, key).toBe(page)
    const pages = new Map(visibleMenu(everything, null).flatMap(section => section.pages).map(page => [page.page.id, page]))
    expect(sidebarViews(pages.get('today')!).map(row => row.view.view.key)).toEqual(['today'])
    expect(visibleViewGroup(pages.get('today')!, 'dpa-bridge')).toMatchObject({ kind: 'tabs' })
    expect(sidebarViews(pages.get('inbox')!)).toHaveLength(1)
    // No open page floods the sidebar with its views.
    for (const [id, page] of pages) expect(sidebarViews(page).length, id).toBeLessThanOrEqual(9)
  })
})

describe('visible menu', () => {
  const items = ['today', 'command-center', 'mobile-operations', 'poseidon-copilot', 'noon-report', 'tug-job-board', 'tug-job-intake', 'cargo-applicability', 'user-admin'].map(key => ({ key, href: `/app/${key}` }))
  it('shows only pages with an authorized landing view, never mobile-only or top-bar keys, and no section without a page', () => {
    const menu = visibleMenu(items, null)
    expect(menu.map(entry => entry.section.key)).toEqual(['today', 'operations', 'tug', 'settings'])
    const today = menu[0].pages.find(page => page.page.id === 'today')!
    expect(today.views.map(view => view.view.key)).toEqual(['today', 'command-center'])
    expect(menu.flatMap(entry => entry.pages.flatMap(page => page.views.map(view => view.view.key)))).not.toContain('mobile-operations')
    // An action alone does not make a page: tug-job-intake rides on the authorized job board page.
    expect(visibleMenu([{ key: 'tug-job-intake', href: '/app/tug-job-intake' }], null)).toEqual([])
  })

  it('hides pages of the other vehicle kind and keeps every page while no vehicle is selected', () => {
    const sections = (kind: 'Ship' | 'Tug' | null) => visibleMenu(items, kind).map(entry => entry.section.key)
    expect(sections('Tug')).toEqual(['today', 'tug', 'settings'])
    expect(sections('Ship')).toEqual(['today', 'operations', 'settings'])
    expect(pageFitsVessel(menuPage('cargo-readiness')!, 'Ship')).toBe(true)
    expect(pageFitsVessel(menuPage('statutory-records')!, 'Tug')).toBe(false)
  })
})
