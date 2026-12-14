import { useCallback, useEffect, useRef, useState, type KeyboardEvent } from 'react'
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
export const identityAdminTabs = ['users', 'groups', 'titles', 'roles', 'policy', 'providers'] as const
export type IdentityAdminTab = typeof identityAdminTabs[number]
export function readIdentityAdminTab(href: string): IdentityAdminTab {
  const tab = new URL(href, 'http://local').searchParams.get('tab')
  return (identityAdminTabs as readonly string[]).includes(tab ?? '') ? tab as IdentityAdminTab : 'users'
}

export function IdentityAdminWorkspace() {
  const [lang, setLanguage] = useAppLanguage(), t = identityAdminCopy[lang]
  const title = localizedText(lang, 'pairs.m_1d0c1a0000000002')
  const [tab, setTab] = useState<IdentityAdminTab>(() => readIdentityAdminTab(window.location.href))
  const [session, setSession] = useState<IdentitySession | null>(null)
  const tabRefs = useRef<Record<string, HTMLButtonElement | null>>({})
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
  const select = useCallback((next: IdentityAdminTab, focus = false) => {
    setTab(next)
    history.pushState(null, '', next === 'users' ? '/app/identity-admin' : `/app/identity-admin?tab=${next}`)
    if (focus) tabRefs.current[next]?.focus()
  }, [])
  const keys = (e: KeyboardEvent) => {
    const i = identityAdminTabs.indexOf(tab)
    const next = e.key === 'ArrowRight' ? (i + 1) % identityAdminTabs.length : e.key === 'ArrowLeft' ? (i - 1 + identityAdminTabs.length) % identityAdminTabs.length
      : e.key === 'Home' ? 0 : e.key === 'End' ? identityAdminTabs.length - 1 : -1
    if (next >= 0) { e.preventDefault(); select(identityAdminTabs[next], true) }
  }
  const move = (href: string) => { if (/^\/app\/identity-admin(?:[/?]|$)/.test(href)) select(readIdentityAdminTab(href)); else navigateTo(href) }
  return <div className="product-shell enterprise-shell identity-admin-workspace">
    <EnterpriseChrome session={session} language={lang} onLanguageChange={setLanguage} onNavigate={move} title={title} mainId="identity-admin-main"/>
    <main id="identity-admin-main" tabIndex={-1} data-testid="identity-admin">
      <EnterprisePageHeader eyebrow={t.eyebrow} title={title} description={<span>{t.intro}</span>}/>
      <div role="tablist" aria-label={title} className="identity-tabs" onKeyDown={keys}>
        {identityAdminTabs.map(k => <button key={k} id={`ia-tab-${k}`} ref={el => { tabRefs.current[k] = el }} type="button" role="tab" aria-selected={tab === k}
          aria-controls={`ia-panel-${k}`} tabIndex={tab === k ? 0 : -1} onClick={() => select(k)}>{t[`tab_${k}`]}</button>)}
      </div>
      <section role="tabpanel" id={`ia-panel-${tab}`} aria-labelledby={`ia-tab-${tab}`} data-tab={tab}>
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
