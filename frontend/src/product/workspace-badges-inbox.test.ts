import { describe, expect, it } from 'vitest'
import type { CommandDashboard, CommandSection } from './command-dashboard-api'
import { menuSections, type VisibleSection } from './menu-v2'
import { badgeText, inboxCount, menuBadges, pageBadge, sectionBadge } from './workspace-badges'

// QA-032 (UAT 29.12.2026): a menu badge counts only what the list it opens shows. The inbox badge comes from the inbox answer itself.
const s = (patch: Partial<CommandSection>): CommandSection => ({ key: 'own_actions', group: 'OWN', kind: 'TASK', state: 'AVAILABLE', reason: null, readVessels: 1, expectedVessels: 1, total: 0, partial: false, rows: [], coverage: null, ...patch })
const inbox = (sections: CommandSection[]) => ({ sections }) as unknown as CommandDashboard
const today = (): VisibleSection => {
  const section = menuSections.find(entry => entry.key === 'today')!
  return { section, pages: section.pages.map(page => ({ page, href: '/app/' + page.views[0].key, landing: { view: page.views[0], href: '/app/' + page.views[0].key }, views: page.views.map(view => ({ view, href: '/app/' + view.key })) })) } as unknown as VisibleSection
}

describe('inbox badge (QA-032)', () => {
  it('counts the entries of the work lists the inbox shows, and nothing a module does not collect', () => {
    expect(inboxCount(inbox([s({ total: 2 }), s({ key: 'offline_conflicts', kind: 'EXCEPTION', total: 1 }), s({ key: 'offline_permissions', kind: 'RECORD', total: 7 }),
      s({ key: 'crew_training', state: 'NOT_CONFIGURED', total: null, reason: 'NOT_CONFIGURED' }), s({ key: 'device_queue', state: 'NOT_COLLECTED', total: null, reason: 'SOURCE_NOT_COLLECTED' })]))).toEqual({ state: 'KNOWN', count: 3 })
    expect(inboxCount(inbox([]))).toEqual({ state: 'KNOWN', count: 0 })
  })

  it('gives no number when a work list was not read, read in part or on part of the vessels', () => {
    for (const broken of [s({ state: 'UNAVAILABLE', total: null, reason: 'SOURCE_UNAVAILABLE' }), s({ partial: true, total: 0 }), s({ readVessels: 1, expectedVessels: 2, total: 4 })]) {
      const badge = inboxCount(inbox([s({ key: 'own_documents', total: 3 }), broken]))
      expect(badge).toEqual({ state: 'UNKNOWN' })
      expect(badgeText(badge)).toBe('?')
    }
  })

  it('keeps only badges whose list shows the same entries and puts the inbox count on the inbox', () => {
    const server = new Map([['decision-center', { state: 'KNOWN' as const, count: 3 }], ['safety-events', { state: 'KNOWN' as const, count: 1 }], ['workflow-engine', { state: 'KNOWN' as const, count: 2 }],
      ['offline-conflict-center', { state: 'KNOWN' as const, count: 1 }]])
    const badges = menuBadges(server, { state: 'KNOWN', count: 2 })!
    expect([...badges.keys()].sort()).toEqual(['mobile-task-center', 'offline-conflict-center'])
    expect(menuBadges(null, null)).toBeNull()
    expect([...menuBadges(server, null)!.keys()]).toEqual(['offline-conflict-center'])
    // "Bugün" counts the inbox once: the conflict page keeps its own badge and is not added again.
    const section = today(), inboxPage = section.pages.find(page => page.page.id === 'inbox')!
    expect(pageBadge(inboxPage, badges)).toEqual({ state: 'KNOWN', count: 2 })
    expect(sectionBadge(section, badges)).toEqual({ state: 'KNOWN', count: 2 })
    expect(sectionBadge(section, menuBadges(server, { state: 'UNKNOWN' }))).toEqual({ state: 'UNKNOWN' })
  })
})
