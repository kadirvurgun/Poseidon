import { useCallback, useEffect, useState } from 'react'
import { Button } from '../components/ui/button'
import { localizedText } from '../i18n/messages'
import { useAppLanguage } from '../i18n'
import { EnterpriseChrome } from '../product/EnterpriseChrome'
import { EnterprisePageHeader } from '../product/EnterprisePatterns'
import { navigateTo } from '../product/app-navigation'
import { readIdentitySession, type IdentitySession } from './identity-http'
import { identityAdminCopy } from './admin/admin-shared'
import { PolicyTab } from './admin/PolicyTab'
import { GroupsTab } from './admin/GroupsTab'
import { TitlesTab } from './admin/TitlesTab'
import { ProvidersTab } from './admin/ProvidersTab'
import './identity.css'

// IDENTITY-LOCAL-01 WP-E "Kimlik yönetimi" (/app/identity-admin?tab=…). Users stay on /app/user-admin (one list, the member
// panel shows the login side); this page holds groups, job titles, the identity policy (maker-checker) and sign-in
// providers. Every tab reads and writes through the server, which re-checks identity.* permissions on each request.
// UXF-07 (PO 21.12.2026 "every screen opens on a grid"): the page opens on the groups grid (New / View / Edit / Retire); users keep their own list.
export const identityAdminTabs = ['groups', 'users', 'titles', 'roles', 'policy', 'providers'] as const
export type IdentityAdminTab = typeof identityAdminTabs[number]
export function readIdentityAdminTab(href: string): IdentityAdminTab {
  const tab = new URL(href, 'http://local').searchParams.get('tab')
  return (identityAdminTabs as readonly string[]).includes(tab ?? '') ? tab as IdentityAdminTab : 'groups'
}

function identityAdminHref(tab: IdentityAdminTab) { return tab === 'groups' ? '/app/identity-admin' : `/app/identity-admin?tab=${tab}` }

export function IdentityAdminWorkspace() {
  const [lang, setLanguage] = useAppLanguage(), t = identityAdminCopy[lang]
  const title = localizedText(lang, 'pairs.m_1d0c1a0000000002')
  const [tab, setTab] = useState<IdentityAdminTab>(() => readIdentityAdminTab(window.location.href))
  const [session, setSession] = useState<IdentitySession | null>(null)
  useEffect(() => { document.title = `POSEIDON · ${title}` }, [title])
  useEffect(() => {
    const c = new AbortController()
    readIdentitySession(c.signal).then(s => { if (!c.signal.aborted) setSession(s) }).catch(() => { /* Tabs show their own read errors. */ })
    return () => c.abort()
  }, [])
  useEffect(() => {
    const pop = () => setTab(readIdentityAdminTab(window.location.href))
    addEventListener('popstate', pop); return () => removeEventListener('popstate', pop)
  }, [])
  const select = useCallback((next: IdentityAdminTab) => {
    setTab(next)
    history.pushState(null, '', identityAdminHref(next))
    document.getElementById('identity-admin-main')?.focus()
  }, [])
  // DESIGN-02 (PO 14.12.2026, no nested tab rows): the former tabs are sub-pages with their own addresses, listed under this
  // screen in the sidebar; the open one is the last breadcrumb and the heading of the section below.
  const views = identityAdminTabs.map(k => ({ key: k, label: t[`tab_${k}`], href: identityAdminHref(k), current: tab === k }))
  const move = (href: string) => { if (/^\/app\/identity-admin(?:[/?]|$)/.test(href)) select(readIdentityAdminTab(href)); else navigateTo(href) }
  return <div className="product-shell enterprise-shell identity-admin-workspace">
    <EnterpriseChrome session={session} language={lang} onLanguageChange={setLanguage} onNavigate={move} title={title} mainId="identity-admin-main" localViews={views} record={tab === 'groups' ? null : t[`tab_${tab}`]}/>
    <main id="identity-admin-main" tabIndex={-1} data-testid="identity-admin">
      <EnterprisePageHeader eyebrow={t.eyebrow} title={title} description={<span>{t.intro}</span>}/>
      <section className="erp-section-card identity-admin-section" id={`ia-panel-${tab}`} aria-labelledby={`ia-heading-${tab}`} data-tab={tab}>
        <h2 id={`ia-heading-${tab}`}>{t[`tab_${tab}`]}</h2>
        {tab === 'users' && <div className="identity-section">
          <p>{t.usersIntro}</p>
          <ul>{[t.usersPoint1, t.usersPoint2, t.usersPoint3].map(x => <li key={x}>{x}</li>)}</ul>
          <div className="identity-actions"><Button type="button" onClick={() => navigateTo('/app/user-admin')}>{t.openUsers}</Button></div>
        </div>}
        {tab === 'groups' && <GroupsTab language={lang} session={session}/>}
        {tab === 'titles' && <TitlesTab language={lang}/>}
        {tab === 'roles' && <div className="identity-section">
          <p>{t.rolesIntro}</p>
          <p className="identity-hint">{t.rolesDecisionNote}</p>
          <div className="identity-actions"><Button type="button" onClick={() => navigateTo('/app/permission-matrix')}>{t.openRoles}</Button></div>
        </div>}
        {tab === 'policy' && <PolicyTab language={lang} session={session}/>}
        {tab === 'providers' && <ProvidersTab language={lang}/>}
      </section>
    </main>
  </div>
}
