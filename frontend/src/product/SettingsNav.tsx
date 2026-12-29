import { useEffect, useMemo, useState, type MouseEvent } from 'react'
import { Bell, Database, GitBranch, MessageCircleQuestion, Plug, Server, ShieldCheck, SlidersHorizontal, Upload, Users, type LucideIcon } from 'lucide-react'
import { localizedText } from '../i18n/messages'
import type { Locale } from '../i18n'
import { StateMessage } from '../components/ui/state-message'
import { fillText, useManageCopy, type ManageCopy } from '../components/manage/manage-copy'
import '../components/manage/manage.css'
import { session as readSession, type Session } from './api'
import { useEnterpriseNavigation } from './enterprise-navigation'
import { matchesSearch } from '../components/patterns/DefinitionGrid'
import { SettingsPublication } from './SettingsPublication'
import { AiTranslationSettingCard } from './AiTranslationSettingCard'

/**
 * DESIGN-D6-20261206 (Ayarlar.dc.html): the settings centre. Categories group existing administration screens; an item is listed
 * only when the server's navigation grants its screen (or the screen that hosts it). Nothing here counts settings, invents a
 * pending change or opens a screen that has no route: every target re-checks access on the server.
 */
type Title = { pair: string } | { copy: keyof ManageCopy }
export type SettingsItem = Readonly<{ id: string; href: string; requires: string; title: Title }>
export type SettingsCategory = Readonly<{ id: 'definitions' | 'access' | 'params' | 'process' | 'notify' | 'integration' | 'ai' | 'import' | 'system' | 'security'; icon: LucideIcon; items: readonly SettingsItem[] }>
const item = (id: string, href: string, title: Title, requires = id): SettingsItem => ({ id, href, requires, title })
export const settingsCatalog: readonly SettingsCategory[] = [
  // UX-03 (docs/analysis/product-ux-gap-20261211.md §2): the customer's own master data comes first.
  { id: 'definitions', icon: Database, items: [item('vessel-registry', '/app/vessel-registry', { pair: 'pairs.m_d3f1000000000001' }),
    item('fleet-groups', '/app/fleet-groups', { pair: 'pairs.m_d3f1000000000004' }), item('vessel-types', '/app/vessel-types', { pair: 'pairs.m_d3f1000000000005' }), item('part-catalog', '/app/part-catalog', { pair: 'pairs.m_d3f100000000000a' }), item('training-types', '/app/training-types', { pair: 'pairs.m_d3f100000000000c' }), item('credential-types', '/app/credential-types', { pair: 'pairs.m_c7ed000000000001' }), item('equipment-types', '/app/equipment-types', { pair: 'pairs.m_d3f10000000000e7' }),
    item('ports', '/app/ports', { pair: 'pairs.m_d3f1000000000006' }), item('suppliers', '/app/suppliers', { pair: 'pairs.m_d3f1000000000007' }), item('ptw-work-types', '/app/ptw-work-types', { pair: 'pairs.m_d3f1000000000008' }), item('required-certificates', '/app/required-certificates', { pair: 'pairs.m_d3f1000000000009' }),
    item('companies', '/app/companies', { pair: 'pairs.m_3ff4996c5348b429' }), item('competency-pool', '/app/competency-pool', { pair: 'pairs.m_5300a0b000000001' }), item('system-lookups', '/app/system-lookups', { pair: 'pairs.m_c0f1a2b3c4d5e601' })] },
  { id: 'access', icon: Users, items: [item('setup-checklist', '/app/setup-checklist', { pair: 'pairs.m_d3f100000000000b' }), item('user-admin', '/app/user-admin', { pair: 'pairs.m_7c3d9a1e5b2f4a68' }), item('permission-matrix', '/app/permission-matrix', { pair: 'pairs.m_c0f1a2b3c4d5e604' }),
    item('user-groups', '/app/user-groups', { copy: 'itemGroups' }, 'permission-matrix'), item('users-mfa', '/app/users-mfa', { copy: 'itemMfa' }, 'permission-matrix'),
    item('identity-admin', '/app/identity-admin', { pair: 'pairs.m_1d0c1a0000000002' }), item('platform-admin', '/app/platform-admin', { pair: 'pairs.m_1d0c1a0000000003' })] },
  { id: 'params', icon: SlidersHorizontal, items: [item('tenant-configuration', '/app/tenant-configuration', { pair: 'pairs.m_54010c24e7a1b301' }),
    item('parameter-changes', '/app/tenant-configuration/changes', { copy: 'itemChanges' }, 'tenant-configuration'),
    item('company-rules', '/app/tenant-configuration/rules', { copy: 'itemRules' }, 'tenant-configuration'),
    item('dynamic-fields', '/app/dynamic-fields', { copy: 'itemFields' }, 'system-lookups'),
    // QA-030 (UAT 29.12.2026): the assistant limits page left the main menu; administrators open it here, under the parameters.
    item('regulatory-ai-governance', '/app/regulatory-ai-governance', { pair: 'pairs.m_13b0000000000004' })] },
  { id: 'process', icon: GitBranch, items: [item('workflow-engine', '/app/workflow-engine', { pair: 'pairs.m_1305000000000171' })] },
  { id: 'notify', icon: Bell, items: [item('notification-escalation', '/app/notification-escalation', { pair: 'pairs.m_11fcfe7e5ea66ca5' })] },
  { id: 'integration', icon: Plug, items: [item('integration-hub', '/app/integration-hub', { pair: 'pairs.m_5c0a1d3e7b9f2603' }), item('connector-catalog', '/app/connector-catalog', { pair: 'pairs.m_1305000000000161' }),
    item('integration-mapping', '/app/integration-mapping', { pair: 'pairs.m_1305000000000162' }), item('integration-events', '/app/integration-events', { pair: 'pairs.m_1305000000000163' }),
    item('api-keys', '/app/api-keys', { pair: 'pairs.m_a080000000000001' })] },
  { id: 'ai', icon: MessageCircleQuestion, items: [item('poseidon-copilot', '/app/poseidon-copilot', { pair: 'pairs.m_13b0000000000008' })] },
  // The controlled import is opened per vessel (excel-migration/:vessel): the fleet list is the way in.
  { id: 'import', icon: Upload, items: [item('excel-migration', '/app/fleet', { copy: 'itemImport' }, 'fleet')] },
  { id: 'system', icon: Server, items: [item('system-health', '/app/system-health', { pair: 'pairs.m_4e40e458d82d0a06' }), item('offline-conflict-center', '/app/offline-conflict-center', { pair: 'pairs.m_494839deca172186' }), item('offline-policy-settings', '/app/offline-policy-settings', { pair: 'pairs.m_0ff0900000000001' }),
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
  return { granted, actorId: current?.actorId ?? null, csrf: current?.csrfToken ?? null, loading: !current || navigation.loading, failed: navigation.failed }
}

const go = (onNavigate: (href: string) => void) => (event: MouseEvent<HTMLAnchorElement>) => {
  if (event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return
  event.preventDefault(); onNavigate(event.currentTarget.getAttribute('href')!)
}

/** Categories and items whose names match a search text (category name, description or item title). */
export function searchSettings(categories: readonly SettingsCategory[], query: string, c: ManageCopy, language: Locale): SettingsCategory[] {
  if (!query.trim()) return [...categories]
  return categories.map(cat => matchesSearch(query, catName(c, cat.id), catDescription(c, cat.id)) ? cat
    : { ...cat, items: cat.items.filter(i => matchesSearch(query, itemTitle(c, language, i))) }).filter(cat => cat.items.length > 0)
}

/**
 * The settings centre (admin-dashboard, PO 020): a settings index on the start side (search, overview, one entry per category
 * with its number of screens) and the card grid. UAT5: "Yayın bekleyen" and "Son değişiklikler" (SettingsPublication) are drawn from
 * the existing reads of parameter changes and company rules, only when the navigation grants the parameter screen that hosts both.
 */
export function SettingsHub({ session, language, onNavigate }: { session?: Session | null; language: Locale; onNavigate: (href: string) => void }) {
  const c = useManageCopy(language), access = useSettingsAccess(session), onClick = go(onNavigate), [query, setQuery] = useState('')
  const all = visibleSettings(access.granted), categories = searchSettings(all, query, c, language)
  const jump = (id: string) => (event: MouseEvent<HTMLAnchorElement>) => { event.preventDefault(); document.getElementById(`settings-card-${id}`)?.focus() }
  return <section className="settings-hub" aria-labelledby="settings-hub-title" data-testid="settings-hub">
    <div className="settings-hub__layout">
      {!access.loading && !access.failed && all.length > 0 && <nav className="settings-hub__nav" aria-label={c.settingsNavLabel}>
        <p className="settings-hub__eyebrow">{c.settingsEyebrow}</p>
        <label className="sr-only" htmlFor="settings-hub-search">{c.settingsSearch}</label>
        <input id="settings-hub-search" type="search" className="settings-hub__search" placeholder={c.settingsSearch} value={query} onChange={e => setQuery(e.target.value)}/>
        <ul>
          <li><a href="#settings-hub-title" aria-current={query ? undefined : 'true'} onClick={event => { event.preventDefault(); setQuery('') }}>{c.settingsOverview}</a></li>
          {all.map(cat => <li key={cat.id}><a href={`#settings-card-${cat.id}`} onClick={jump(cat.id)}><span>{catName(c, cat.id)}</span><span className="settings-hub__count">{cat.items.length}</span></a></li>)}
        </ul>
      </nav>}
      <div className="settings-hub__main">
        <h2 id="settings-hub-title" className="settings-hub__title">{c.settingsHubTitle}</h2>
        <p className="settings-hub__intro">{c.settingsHubIntro}</p>
        {access.loading ? <StateMessage kind="loading" title={c.settingsLoading}/>
          : access.failed ? <StateMessage kind="unknown" title={c.settingsFailed}/>
          : all.length === 0 ? <StateMessage kind="empty" title={c.settingsEmpty}/>
          : categories.length === 0 ? <StateMessage kind="empty" title={c.settingsNoMatch}/>
          : <ul className="settings-hub__grid">{categories.map(cat => { const Icon = cat.icon
            return <li key={cat.id} id={`settings-card-${cat.id}`} tabIndex={-1} className="settings-card" data-settings-category={cat.id}>
              <span className="settings-card__icon" aria-hidden="true"><Icon size={20}/></span>
              <h3 className="settings-card__title">{catName(c, cat.id)}</h3>
              <p className="settings-card__description">{catDescription(c, cat.id)}</p>
              <ul className="settings-card__items">{cat.items.map(i => <li key={i.id}><a href={i.href} onClick={onClick}>{itemTitle(c, language, i)} <span aria-hidden="true">→</span></a></li>)}</ul>
              <p className="settings-card__count">{fillText(c.screenCount, { count: cat.items.length })}</p>
            </li> })}</ul>}
        {!access.loading && !access.failed && access.granted.has('tenant-configuration') &&
          <SettingsPublication actorId={access.actorId} language={language} onNavigate={onNavigate} canOpenAudit={access.granted.has('audit')}/>}
        {/* UXF-02: the company switch ai.translation.enabled ("Yapay zekâ ile çeviri"). */}
        {!access.loading && !access.failed && access.granted.has('tenant-configuration') && <AiTranslationSettingCard language={language} csrf={access.csrf}/>}
      </div>
    </div>
  </section>
}
