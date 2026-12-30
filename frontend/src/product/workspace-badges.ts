import { useEffect, useState } from 'react'
import { ApiError, request } from './api'
import { readCommandDashboard, type CommandDashboard } from './command-dashboard-api'
import type { Session } from './directory-contract'
import { menuPlace, type VisiblePage, type VisibleSection } from './menu-v2'
import { useWorkspaceRevalidation } from './use-workspace-revalidation'

// UAT4 (menu v2 PO sheet "Sayı rozetleri": pending-work counts on the rail icons). The server returns a badge only for a
// destination the caller's own menu projection grants; a source it could not read is UNKNOWN with no count. The client
// never turns UNKNOWN or a failed read into 0: an UNKNOWN badge reads "?", a failed read shows no badges and hides nothing.
export type BadgeState = { state: 'KNOWN'; count: number } | { state: 'UNKNOWN' }
export type BadgeMap = ReadonlyMap<string, BadgeState>
/** At or above this the server stops counting; shown as "99+". */
export const badgeCap = 100

export function decodeWorkspaceBadges(value: unknown): BadgeMap {
  if (!value || typeof value !== 'object' || Array.isArray(value)) throw new ApiError(502, 'invalid_badges')
  const v = value as Record<string, unknown>
  if (Object.keys(v).length !== 2 || typeof v.asOf !== 'string' || !Array.isArray(v.badges) || v.badges.length > 16) throw new ApiError(502, 'invalid_badges')
  const result = new Map<string, BadgeState>()
  for (const item of v.badges) {
    if (!item || typeof item !== 'object' || Array.isArray(item)) throw new ApiError(502, 'invalid_badges')
    const b = item as Record<string, unknown>
    if (Object.keys(b).length !== 3 || typeof b.key !== 'string' || !/^[a-z][a-z0-9-]{0,63}$/.test(b.key) || result.has(b.key)) throw new ApiError(502, 'invalid_badges')
    if (b.state === 'UNKNOWN' && b.count === null) result.set(b.key, { state: 'UNKNOWN' })
    else if (b.state === 'KNOWN' && typeof b.count === 'number' && Number.isInteger(b.count) && b.count >= 0 && b.count <= badgeCap) result.set(b.key, { state: 'KNOWN', count: b.count })
    else throw new ApiError(502, 'invalid_badges')
  }
  return result
}

/** Sum of badges; UNKNOWN when any part is UNKNOWN (a partial sum would pass for the full one). null: no badge source. */
export function combineBadges(parts: readonly (BadgeState | undefined)[]): BadgeState | null {
  const present = parts.filter((part): part is BadgeState => !!part)
  if (present.length === 0) return null
  if (present.some(part => part.state === 'UNKNOWN')) return { state: 'UNKNOWN' }
  return { state: 'KNOWN', count: Math.min(badgeCap, present.reduce((sum, part) => sum + (part.state === 'KNOWN' ? part.count : 0), 0)) }
}
export function pageBadge(page: VisiblePage, badges: BadgeMap | null): BadgeState | null {
  return badges ? combineBadges(page.views.map(view => badges.get(view.view.key))) : null
}
// The conflict page counts conflicts the inbox already lists (the caller's own); its badge stays on its own row and is not added again.
const notSummed = new Set(['sync-conflicts'])
export function sectionBadge(section: VisibleSection, badges: BadgeMap | null): BadgeState | null {
  return badges ? combineBadges(section.pages.filter(page => !notSummed.has(page.page.id)).map(page => pageBadge(page, badges) ?? undefined)) : null
}
/** Text of a badge: nothing for a known zero, "?" for UNKNOWN, "99+" at the cap. */
export function badgeText(badge: BadgeState | null): string | null {
  if (!badge) return null
  if (badge.state === 'UNKNOWN') return '?'
  return badge.count <= 0 ? null : badge.count >= badgeCap ? '99+' : String(badge.count)
}

// PO sheet: "Senkron çakışmaları – yalnız çakışma olduğunda rozetle görünür". Hidden only on a confirmed zero; while the count
// is unknown, unread or the page is open, it stays. Presentation only: the address still opens and the server still authorizes.
const onlyWithItems = new Set(['sync-conflicts'])
export function hideWhenEmpty(sections: readonly VisibleSection[], badges: BadgeMap | null, currentPage: string | null): VisibleSection[] {
  if (!badges) return [...sections]
  return sections.map(entry => ({ ...entry, pages: entry.pages.filter(page => {
    if (!onlyWithItems.has(page.page.id) || page.page.id === currentPage) return true
    const badge = pageBadge(page, badges)
    return !(badge?.state === 'KNOWN' && badge.count === 0)
  }) })).filter(entry => entry.pages.length > 0)
}
/** Page id of a route key (the open page is never hidden). */
export function pageOfKey(key: string | null | undefined): string | null { return menuPlace(key)?.page.id ?? null }

// QA-032 (UAT 29.12.2026): "Bugün 3" and "Emniyet 1" counted decisions and untriaged events that the inbox (Gelen kutum) never
// listed. A menu badge now only counts what the list it opens shows:
//   mobile-task-center      – derived in the browser from the inbox answer itself (inboxCount), the same list the page shows;
//   offline-conflict-center – the server count, whose landing list applies the same rule (WorkspaceBadgeEndpoints.OpenConflicts).
// The server's decision-center, safety-events and workflow-engine counts have no list that shows exactly them, so no badge shows them.
export const inboxKey = 'mobile-task-center'
const listedServerKeys = new Set(['offline-conflict-center'])

/**
 * The count of the inbox list: the entries of its work lists (task and exception lists) the server read in full. UNKNOWN when one of
 * them could not be read, was read on part of the vessels or only in part: the list may then miss work, so no precise number is
 * given (never 0). A list whose module collects nothing or is not set up adds no entry to the inbox and no number to the count.
 */
export function inboxCount(data: CommandDashboard): BadgeState {
  let count = 0
  for (const s of data.sections) {
    if (s.kind === 'RECORD' || s.state === 'NOT_COLLECTED' || s.state === 'NOT_CONFIGURED') continue
    if (s.state !== 'AVAILABLE' || s.total === null || s.partial || s.readVessels < s.expectedVessels) return { state: 'UNKNOWN' }
    count += s.total
  }
  return { state: 'KNOWN', count: Math.min(badgeCap, count) }
}

/** The badges of the menu: the inbox count and the server counts whose list shows the same entries. null: nothing was read. */
export function menuBadges(server: BadgeMap | null, inbox: BadgeState | null): BadgeMap | null {
  if (!server && !inbox) return null
  const result = new Map<string, BadgeState>()
  for (const [key, badge] of server ?? []) if (listedServerKeys.has(key)) result.set(key, badge)
  if (inbox) result.set(inboxKey, inbox)
  return result
}

/**
 * The inbox count of the signed-in caller, from the same read as the inbox page (GET command-dashboards/mobile-task-center). A
 * failed or refused read gives no badge, never 0. Read again on revalidation and when the inbox is opened or left.
 */
export function useInboxBadge(session: Session | null, currentKey: string | undefined): BadgeState | null {
  const epoch = useWorkspaceRevalidation(), onInbox = currentKey === inboxKey
  const [state, setState] = useState<{ owner: Session; badge: BadgeState | null } | null>(null)
  const allowed = !!session?.authenticated && !!session.canRead
  useEffect(() => {
    if (!allowed || !session) return
    const controller = new AbortController(); let active = true
    const timer = setTimeout(() => controller.abort(), 10000)
    readCommandDashboard(inboxKey, controller.signal).then(inboxCount)
      .then(badge => { if (active) setState({ owner: session, badge }) })
      .catch(() => { if (active) setState({ owner: session, badge: null }) })
    return () => { active = false; controller.abort(); clearTimeout(timer) }
  }, [allowed, session, epoch, onInbox])
  return allowed && state?.owner === session ? state.badge : null
}

/**
 * Badge counts of the signed-in caller, read apart from the session and the menu: a failed read leaves the navigation as it
 * is (no badges, nothing hidden). Read again on revalidation and when the open page changes (a conflict may have been resolved).
 */
export function useWorkspaceBadges(session: Session | null, currentKey: string | undefined): BadgeMap | null {
  const epoch = useWorkspaceRevalidation()
  const [state, setState] = useState<{ owner: Session; badges: BadgeMap | null } | null>(null)
  const allowed = !!session?.authenticated && !!session.canRead
  useEffect(() => {
    if (!allowed || !session) return
    const controller = new AbortController(); let active = true
    const timer = setTimeout(() => controller.abort(), 10000)
    request<unknown>('workspace/badges', controller.signal).then(decodeWorkspaceBadges)
      .then(badges => { if (active) setState({ owner: session, badges }) })
      .catch(() => { if (active) setState({ owner: session, badges: null }) })
    return () => { active = false; controller.abort(); clearTimeout(timer) }
  }, [allowed, session, epoch, currentKey])
  return allowed && state?.owner === session ? state.badges : null
}
