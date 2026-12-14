import { describe, expect, it } from 'vitest'
import { readFileSync, existsSync } from 'node:fs'
import { resolve } from 'node:path'
import { footerSectionKeys, menuGroups, menuPage, menuPages, menuPlace, menuSections, menuViews, pageFitsVessel, screenMenuKey, sheetKeys, visibleMenu } from './menu-v2'
import { analysisScreens } from './route-catalog'
import { settleAppRoute } from './route-registry'
import { enterpriseDestinationKeys } from './enterprise-navigation'
import { screenLabel } from './EnterpriseChrome'
import { localizedText } from '../i18n/messages'

// UAT2 menu v2 (PO 07.12.2026, .runtime/po-uat-20261207/menu-tree.txt sheets "Yeni menü" and "Eşleme").
const counts = (placement: string) => menuViews.filter(view => view.source === 'sheet' && view.placement === placement).length

describe('menu v2 data (Yeni menü)', () => {
  it('has 11 sections (PO order + MD-01 Tanımlamalar), 14 groups and 73 pages (RAD-012 +1); Tanımlamalar and Altyapı sit at the foot', () => {
    expect(menuSections.map(section => section.key)).toEqual(['today', 'fleet', 'operations', 'tug', 'safety', 'technical', 'people', 'compliance', 'analysis', 'definitions', 'settings'])
    expect(menuGroups).toHaveLength(14)
    expect(menuPages).toHaveLength(73)
    expect(menuSections.map(section => section.pages.length)).toEqual([3, 2, 7, 5, 7, 9, 5, 12, 3, 12, 8])
    expect(footerSectionKeys).toEqual(['definitions', 'settings'])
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
      .toEqual({ page: 60, tab: 104, filter: 12, action: 8, role: 13, topbar: 1, mobile: 1 })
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
    // UX-03 (user decision 11.12.2026, docs/analysis/product-ux-gap-20261211.md §2): master data leaves the settings
    // tabs for its own Tanımlamalar pages and Ayarlar becomes Altyapı. These are the only deliberate departures.
    // RPT-01: Analiz becomes the Raporlar area and its former Raporlar page is the report library.
    const ux03Section: Record<string, string> = { Ayarlar: 'Altyapı', Analiz: 'Raporlar' }
    const ux03Page: Record<string, string> = { Raporlar: 'Rapor kütüphanesi', 'Şirketler ve kullanıcılar': 'Kullanıcılar ve yetkiler', 'Sistem tanımları': 'Parametreler ve sistem tanımları' }
    const ux03Moved: Record<string, [section: string, page: string, placement: string]> = {
      companies: ['Tanımlamalar', 'Şirketler', 'page'],
      'system-lookups': ['Tanımlamalar', 'Kod listeleri ve ek alanlar', 'page'],
    }
    for (const row of rows) {
      const key = row[10], place = menuPlace(key)!
      expect(place, key).not.toBeNull()
      const moved = ux03Moved[key]
      expect(localizedText('tr', place.section.label), key).toBe(moved?.[0] ?? ux03Section[row[2]] ?? row[2])
      expect(localizedText('tr', place.page.label), key).toBe(moved?.[1] ?? ux03Page[row[3]] ?? row[3])
      expect(place.view.placement, key).toBe(moved?.[2] ?? placement[row[4]])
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
