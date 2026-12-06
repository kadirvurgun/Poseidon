import { useCallback, useEffect, useState, type ReactNode } from 'react'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { localizedCopy, localizedText } from '../i18n/messages'
import { useAppLanguage, type Locale } from '../i18n'
import { EnterpriseChrome } from './EnterpriseChrome'
import { EnterprisePageHeader } from './EnterprisePatterns'
import { ApiError, session as readSession, type Session } from './api'
import './config-reports.css'
import { SettingsLayout } from './SettingsNav'
import { navigateTo } from './app-navigation';

// v6 configuration screens (Parametreler, Ayarlar, Raporlar, Kullanicilar designs): one frame with a header block, the tab row of the
// screen family and the shared loading / error / offline / denied states.
export const configCopy = localizedCopy('ConfigReports_tsx_copy')
export type ConfigCopy = (typeof configCopy)['en']
export const word = (t: ConfigCopy, prefix: string, code: string) => (t as Record<string, string>)[prefix + code.replace(/[^A-Za-z0-9]/g, '_')] ?? code
export const fill = (template: string, values: Record<string, string | number>) =>
  Object.entries(values).reduce((s, [key, value]) => s.replace(`{{${key}}}`, () => String(value)), template)
/** Day, month, year and minute in the reader's own language and time zone; never the raw ISO text. */
export const when = (value: string | null, language: Locale) => value === null ? null
  : new Intl.DateTimeFormat(language, { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(value))
export const day = (value: string | null, language: Locale) => value === null ? null
  : new Intl.DateTimeFormat(language, { dateStyle: 'medium', timeZone: 'UTC' }).format(new Date(value + (value.length === 10 ? 'T00:00:00Z' : '')))

export function useConfigLocation(prefixes: readonly string[]): [string, (href: string) => void] {
  const [href, setHref] = useState(() => window.location.pathname + window.location.search)
  useEffect(() => {
    const pop = () => setHref(window.location.pathname + window.location.search)
    window.addEventListener('popstate', pop)
    return () => window.removeEventListener('popstate', pop)
  }, [])
  const navigate = useCallback((target: string) => {
    if (target !== '/app' && !target.startsWith('/app/') || /[\\\p{Cc}]/u.test(target)) return
    if (prefixes.some(p => target === p || target.startsWith(p + '/') || target.startsWith(p + '?'))) { window.history.pushState(null, '', target); setHref(target) }
    else navigateTo(target)
  }, [prefixes])
  return [href, navigate]
}

export type ConfigTab = { href: string; label: string; current: boolean; badge?: number }
export type ConfigView = { user: Session; t: ConfigCopy; language: Locale; offline: boolean; reload: () => void }

// `load` must be stable for the same request (useCallback); a changed loader discards the previous result.
// `settings` (DESIGN-D6-20261206, Ayarlar): the settings item of this screen; the settings sub-menu is then shown on the left.
export function ConfigShell<T>({ titleKey, description, tabs, load, onNavigate, actions, children, settings }: {
  titleKey: string; description: (t: ConfigCopy) => ReactNode; tabs: (t: ConfigCopy) => ConfigTab[]; load: (signal: AbortSignal) => Promise<T>; onNavigate: (href: string) => void
  settings?: string
  actions?: (data: T, view: ConfigView) => ReactNode; children: (data: T, view: ConfigView) => ReactNode
}) {
  const [language, setLanguage] = useAppLanguage()
  const t = configCopy[language], title = localizedText(language, titleKey)
  const [user, setUser] = useState<Session | null>(null), [attempt, setAttempt] = useState(0)
  const [result, setResult] = useState<{ load: unknown; attempt: number; data?: T; error?: ApiError } | null>(null)
  const [offline, setOffline] = useState(() => navigator.onLine === false)
  useEffect(() => { document.title = `POSEIDON · ${title}` }, [title])
  useEffect(() => {
    const on = () => setOffline(false), off = () => setOffline(true)
    window.addEventListener('online', on); window.addEventListener('offline', off)
    return () => { window.removeEventListener('online', on); window.removeEventListener('offline', off) }
  }, [])
  useEffect(() => {
    const controller = new AbortController()
    readSession(controller.signal).then(async session => {
      if (controller.signal.aborted) return
      setUser(session)
      const data = await load(controller.signal)
      if (!controller.signal.aborted) setResult({ load, attempt, data })
    }).catch((error: unknown) => {
      if (!controller.signal.aborted) setResult({ load, attempt, error: error instanceof ApiError ? error : new ApiError(0, 'network') })
    })
    return () => controller.abort()
  }, [load, attempt])
  const current = result?.load === load && result.attempt === attempt ? result : null
  const reload = () => setAttempt(n => n + 1)
  const view = user ? { user, t, language, offline, reload } : null
  const tabList = tabs(t)
  const framed = (content: ReactNode) => settings ? <SettingsLayout session={user} current={settings} language={language} onNavigate={onNavigate}>{content}</SettingsLayout> : content
  return <div className="product-shell enterprise-shell config-workspace">
    <EnterpriseChrome session={user} vessel={null} language={language} onLanguageChange={setLanguage} onNavigate={onNavigate} title={title} mainId="config-main"/>
    <main id="config-main" tabIndex={-1}>{framed(<>
      <EnterprisePageHeader eyebrow={t.eyebrow} title={title} description={description(t)}
        actions={current?.data !== undefined && view && actions ? actions(current.data as T, view) : undefined}/>
      {tabList.length > 1 && <nav className="config-tabs" aria-label={t.sections}>{tabList.map(tab => <a key={tab.href} href={tab.href} aria-current={tab.current ? 'page' : undefined}
        onClick={event => { event.preventDefault(); onNavigate(tab.href) }}>{tab.label}{tab.badge ? <span className="config-tab-badge">{tab.badge}</span> : null}</a>)}</nav>}
      {offline && <StateMessage kind="offline" title={t.offline}/>}
      {!current ? <StateMessage kind="loading" title={t.loading}/>
        : current.error ? <StateMessage kind={current.error.status === 403 ? 'denied' : current.error.status === 404 ? 'not-found' : 'error'}
            title={current.error.status === 403 ? t.denied : current.error.status === 404 ? t.notFound : t.error} supportCode={current.error.correlationId}
            actions={<Button variant="outline" onClick={reload}>{t.retry}</Button>}/>
        : view && children(current.data as T, view)}
    </>)}</main>
  </div>
}

/** Field-path refusal text: the server's code in the reader's language, never the raw code. */
export function fieldError(t: ConfigCopy, errors: Record<string, string[]>, path: string): string | null {
  const codes = errors[path]
  return codes?.length ? codes.map(code => word(t, 'err_', code)).join(' · ') : null
}
export function failureText(t: ConfigCopy, error: unknown): string {
  if (!(error instanceof ApiError)) return t.error
  if (error.status === 0) return t.offline
  if (error.status === 403) return error.code === 'separation_of_duties' ? t.err_separation_of_duties : t.denied
  if (error.status === 409 && error.code === 'version_conflict') return t.err_version_conflict
  return word(t, 'err_', error.code)
}
