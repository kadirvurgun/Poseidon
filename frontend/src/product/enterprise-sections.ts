// Menu areas of the enterprise navigation (presentation grouping only; it grants nothing).
// UAT2 menu v2 (PO 07.12.2026): the ten sections of menu-v2.ts. Each group here is one of the 59 pages and lists the route
// keys it hosts (landing views, tabs, filters, role views, actions, plus the top-bar and mobile-only keys), so the offline user
// manual generator (USER-GUIDE-01 UG-4) and the help center group page guides exactly as the menu does.
// `label` is the i18n message key of the section or page title. Route keys, addresses and authorization are unchanged.
import { footerSectionKeys as footer, menuPlace, menuSections } from './menu-v2.ts'

export type EnterpriseSectionGroup = { key: string; label: string; keys: readonly string[] }
export type EnterpriseSection = { key: string; label: string; keys: readonly string[]; groups: readonly EnterpriseSectionGroup[] }

export const enterpriseSections: readonly EnterpriseSection[] = Object.freeze(menuSections.map(section => {
  const groups = Object.freeze(section.pages.map(page => Object.freeze({ key: page.id, label: page.label, keys: Object.freeze(page.views.map(view => view.key)) })))
  return Object.freeze({ key: section.key, label: section.label, groups, keys: Object.freeze(groups.flatMap(group => group.keys)) })
}))

/** Area keys pinned to the foot of the rail. */
export const footerSectionKeys: readonly string[] = footer

/** The section and page (as its group) of a destination key, or null when the key is not placed in the menu. */
export function sectionOf(key: string): { section: EnterpriseSection; group: EnterpriseSectionGroup } | null {
  const place = menuPlace(key)
  const section = place && enterpriseSections.find(candidate => candidate.key === place.section.key)
  const group = section?.groups.find(candidate => candidate.key === place?.page.id)
  return section && group ? { section, group } : null
}
