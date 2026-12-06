import { useEffect, useMemo, useState, type MouseEvent, type ReactNode } from 'react'
import { Bell, GitBranch, Plug, Server, ShieldCheck, SlidersHorizontal, Sparkles, Upload, Users, type LucideIcon } from 'lucide-react'
import { localizedText } from '../i18n/messages'
import type { Locale } from '../i18n'
import { StateMessage } from '../components/ui/state-message'
import { fillText, useManageCopy, type ManageCopy } from '../components/manage/manage-copy'
import '../components/manage/manage.css'
import { session as readSession, type Session } from './api'
import { useEnterpriseNavigation } from './enterprise-navigation'

/**
 * DESIGN-D6-20261206 (Ayarlar.dc.html): the settings centre. Categories group existing administration screens; an item is listed
 * only when the server's navigation grants its screen (or the screen that hosts it). Nothing here counts settings, invents a
 * pending change or opens a screen that has no route: every target re-checks access on the server.
 */
type Title = { pair: string } | { copy: keyof ManageCopy }
export type SettingsItem = Readonly<{ id: string; href: string; requires: string; title: Title }>
export type SettingsCategory = Readonly<{ id: 'access' | 'params' | 'process' | 'notify' | 'integration' | 'ai' | 'import' | 'system' | 'security'; icon: LucideIcon; items: readonly SettingsItem[] }>
const item = (id: string, href: string, title: Title, requires = id): SettingsItem => ({ id, href, requires, title })
export const settingsCatalog: readonly SettingsCategory[] = [
  { id: 'access', icon: Users, items: [item('user-admin', '/app/user-admin', { pair: 'pairs.m_7c3d9a1e5b2f4a68' }), item('permission-matrix', '/app/permission-matrix', { pair: 'pairs.m_c0f1a2b3c4d5e604' }),
    item('user-groups', '/app/user-groups', { copy: 'itemGroups' }, 'permission-matrix'), item('users-mfa', '/app/users-mfa', { copy: 'itemMfa' }, 'permission-matrix')] },
  { id: 'params', icon: SlidersHorizontal, items: [item('tenant-configuration', '/app/tenant-configuration', { pair: 'pairs.m_54010c24e7a1b301' }),
    item('parameter-changes', '/app/tenant-configuration/changes', { copy: 'itemChanges' }, 'tenant-configuration'),
    item('company-rules', '/app/tenant-configuration/rules', { copy: 'itemRules' }, 'tenant-configuration'),
    item('system-lookups', '/app/system-lookups', { pair: 'pairs.m_c0f1a2b3c4d5e601' }), item('dynamic-fields', '/app/dynamic-fields', { copy: 'itemFields' }, 'system-lookups')] },
  { id: 'process', icon: GitBranch, items: [item('workflow-engine', '/app/workflow-engine', { pair: 'pairs.m_1305000000000171' })] },
  { id: 'notify', icon: Bell, items: [item('notification-escalation', '/app/notification-escalation', { pair: 'pairs.m_11fcfe7e5ea66ca5' })] },
  { id: 'integration', icon: Plug, items: [item('integration-hub', '/app/integration-hub', { pair: 'pairs.m_5c0a1d3e7b9f2603' }), item('connector-catalog', '/app/connector-catalog', { pair: 'pairs.m_1305000000000161' }),
    item('integration-mapping', '/app/integration-mapping', { pair: 'pairs.m_1305000000000162' }), item('integration-events', '/app/integration-events', { pair: 'pairs.m_1305000000000163' })] },
  { id: 'ai', icon: Sparkles, items: [item('regulatory-ai-governance', '/app/regulatory-ai-governance', { pair: 'pairs.m_13b0000000000004' }), item('poseidon-copilot', '/app/poseidon-copilot', { pair: 'pairs.m_13b0000000000008' })] },
  // The controlled import is opened per vessel (excel-migration/:vessel): the fleet list is the way in.
  { id: 'import', icon: Upload, items: [item('excel-migration', '/app/fleet', { copy: 'itemImport' }, 'fleet')] },
  { id: 'system', icon: Server, items: [item('system-health', '/app/system-health', { pair: 'pairs.m_4e40e458d82d0a06' }), item('offline-conflict-center', '/app/offline-conflict-center', { pair: 'pairs.m_494839deca172186' }),
    item('system-branding', '/app/system-branding', { pair: 'pairs.m_c0f1a2b3c4d5e602' }), item('role-uat', '/app/role-uat', { pair: 'pairs.m_5b1e7c9d3a2f4e60' }), item('pilot-gate', '/app/pilot-gate', { pair: 'pairs.m_5b1e7c9d3a2f4e61' })] },
  { id: 'security', icon: ShieldCheck, items: [item('audit', '/app/audit', { pair: 'pairs.m_9f8662ba28b5b4fc' })] },
]
const catName = (c: ManageCopy, id: SettingsCategory['id']) => c[`cat_${id}` as keyof ManageCopy]
const catDescription = (c: ManageCopy, id: SettingsCategory['id']) => c[`cat_${id}_d` as keyof ManageCopy]
export const itemTitle = (c: ManageCopy, language: Locale, i: SettingsItem) => 'pair' in i.title ? localizedText(language, i.title.pair) : c[i.title.copy]

/** The categories and items the granted navigation keys open; empty categories are dropped. */
export function visibleSettings(granted: ReadonlySet<string>): SettingsCategory[] {
  return settingsCatalog.map(cat => ({ ...cat, items: cat.items.filter(i => granted.has(i.requires)) })).filter(cat => cat.items.length > 0)
}

function useSettingsAccess(given: Session | null | undefined) {
  const [own, setOwn] = useState<Session | null>(null)
  useEffect(() => {
    if (given !== undefined) return
    const controller = new AbortController()
    readSession(controller.signal).then(setOwn, () => setOwn(null))
    return () => controller.abort()
  }, [given])
  const current = given === undefined ? own : given
  const navigation = useEnterpriseNavigation(current)
  const granted = useMemo(() => new Set(navigation.destinations.map(d => d.key)), [navigation.destinations])
  // No session yet reads as loading, never as "nothing granted".
  return { granted, loading: !current || navigation.loading, failed: navigation.failed }
}

const go = (onNavigate: (href: string) => void) => (event: MouseEvent<HTMLAnchorElement>) => {
  if (event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return
  event.preventDefault(); onNavigate(event.currentTarget.getAttribute('href')!)
}

/** The settings sub-menu on the left of each administration screen. Below 900 px it folds behind one button. */
export function SettingsNav({ session, current, language, onNavigate }: { session?: Session | null; current: string; language: Locale; onNavigate: (href: string) => void }) {
  const c = useManageCopy(language), access = useSettingsAccess(session), [query, setQuery] = useState(''), [open, setOpen] = useState(false)
  const needle = query.trim().toLocaleLowerCase(language)
  const categories = visibleSettings(access.granted).map(cat => ({ ...cat, items: cat.items.filter(i => !needle
    || itemTitle(c, language, i).toLocaleLowerCase(language).includes(needle) || String(catName(c, cat.id)).toLocaleLowerCase(language).includes(needle)) })).filter(cat => cat.items.length > 0)
  const onClick = go(onNavigate)
  return <nav className="settings-nav" aria-label={c.settingsNavLabel} data-open={open || undefined}>
    <button type="button" className="settings-nav__toggle" aria-expanded={open} onClick={() => setOpen(o => !o)}>{c.settingsNavLabel}</button>
    <div className="settings-nav__panel">
      <p className="settings-nav__eyebrow">{c.settingsEyebrow}</p>
      {access.granted.has('admin-dashboard') && <a className="settings-nav__home" href="/app/admin-dashboard" aria-current={current === 'admin-dashboard' ? 'page' : undefined} onClick={onClick}>{c.settingsOverview}</a>}
      <label className="settings-nav__search"><span className="sr-only">{c.settingsSearch}</span>
        <input type="search" placeholder={c.settingsSearch} value={query} maxLength={80} onChange={e => setQuery(e.target.value)}/></label>
      {access.loading ? <p className="settings-nav__note">{c.settingsLoading}</p>
        : access.failed ? <p className="settings-nav__note">{c.settingsFailed}</p>
        : categories.length === 0 ? <p className="settings-nav__note">{needle ? c.settingsNoMatch : c.settingsEmpty}</p>
        : categories.map(cat => { const Icon = cat.icon
          return <div key={cat.id} className="settings-nav__group" role="group" aria-labelledby={`settings-cat-${cat.id}`}>
            <p id={`settings-cat-${cat.id}`} className="settings-nav__group-title"><Icon aria-hidden="true" size={16}/>{catName(c, cat.id)}</p>
            <ul>{cat.items.map(i => <li key={i.id}><a href={i.href} aria-current={i.id === current ? 'page' : undefined} onClick={onClick} data-settings-item={i.id}>{itemTitle(c, language, i)}</a></li>)}</ul>
          </div> })}
    </div>
  </nav>
}

/** Settings sub-menu + the screen content. */
export function SettingsLayout({ session, current, language, onNavigate, children }: { session?: Session | null; current: string; language: Locale; onNavigate: (href: string) => void; children: ReactNode }) {
  return <div className="settings-layout">
    <SettingsNav session={session} current={current} language={language} onNavigate={onNavigate}/>
    <div className="settings-layout__content">{children}</div>
  </div>
}

/** The settings centre card grid (admin-dashboard). */
export function SettingsHub({ session, language, onNavigate }: { session?: Session | null; language: Locale; onNavigate: (href: string) => void }) {
  const c = useManageCopy(language), access = useSettingsAccess(session), onClick = go(onNavigate)
  const categories = visibleSettings(access.granted)
  return <section className="settings-hub" aria-labelledby="settings-hub-title" data-testid="settings-hub">
    <h2 id="settings-hub-title" className="settings-hub__title">{c.settingsHubTitle}</h2>
    <p className="settings-hub__intro">{c.settingsHubIntro}</p>
    {access.loading ? <StateMessage kind="loading" title={c.settingsLoading}/>
      : access.failed ? <StateMessage kind="unknown" title={c.settingsFailed}/>
      : categories.length === 0 ? <StateMessage kind="empty" title={c.settingsEmpty}/>
      : <ul className="settings-hub__grid">{categories.map(cat => { const Icon = cat.icon
        return <li key={cat.id} className="settings-card" data-settings-category={cat.id}>
          <span className="settings-card__icon" aria-hidden="true"><Icon size={20}/></span>
          <h3 className="settings-card__title">{catName(c, cat.id)}</h3>
          <p className="settings-card__description">{catDescription(c, cat.id)}</p>
          <ul className="settings-card__items">{cat.items.map(i => <li key={i.id}><a href={i.href} onClick={onClick}>{itemTitle(c, language, i)} <span aria-hidden="true">→</span></a></li>)}</ul>
          <p className="settings-card__count">{fillText(c.screenCount, { count: cat.items.length })}</p>
        </li> })}</ul>}
  </section>
}
