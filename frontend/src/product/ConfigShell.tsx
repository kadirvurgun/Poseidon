import { useCallback, useEffect, useState, type ReactNode } from 'react'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { localizedCopy, localizedText } from '../i18n/messages'
import { useAppLanguage, type Locale } from '../i18n'
import { EnterpriseChrome } from './EnterpriseChrome'
import { EnterprisePageHeader } from './EnterprisePatterns'
import { ApiError, session as readSession, type Session } from './api'
import './config-reports.css'
import { navigateTo } from './app-navigation';
import { formatDay, formatInstant } from '../lib/datetime'
import { knownCodeOr } from '../lib/code-label'
import { businessProblemMessage, isVersionConflict } from './request-problem'

// v6 configuration screens (Parametreler, Ayarlar, Raporlar, Kullanicilar designs): one frame with a header block, the tab row of the
// screen family and the shared loading / error / offline / denied states.
export const configCopy = localizedCopy('ConfigReports_tsx_copy')
export type ConfigCopy = (typeof configCopy)['en']
// UAT3 B-09: the exact key first ("bundle_dpa-hseq"), then the key with separators folded, then the shared code dictionary
// (UNSAFE_ACT → "Emniyetsiz davranış"); only a code nobody knows stays as it is.
export const word = (t: ConfigCopy, prefix: string, code: string) => (t as Record<string, string>)[prefix + code] ?? (t as Record<string, string>)[prefix + code.replace(/[^A-Za-z0-9]/g, '_')] ?? knownCodeOr(code)
export const fill = (template: string, values: Record<string, string | number>) =>
  Object.entries(values).reduce((s, [key, value]) => s.replace(`{{${key}}}`, () => String(value)), template)
/** UAT2-DEFS-20261207: the shared U-04 formatter (local time with its zone, e.g. "05.12.2026 20:36 TSİ"); never the raw ISO text. */
export const when = (value: string | null, language: Locale) => value === null ? null : formatInstant(value, { locale: language })
export const day = (value: string | null, language: Locale) => value === null ? null : formatDay(value.length === 10 ? value : value.slice(0, 10), { locale: language })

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
export function ConfigShell<T>({ titleKey, description, tabs, load, onNavigate, actions, children }: {
  titleKey: string; description: (t: ConfigCopy) => ReactNode; tabs: (t: ConfigCopy) => ConfigTab[]; load: (signal: AbortSignal) => Promise<T>; onNavigate: (href: string) => void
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
  return <div className="product-shell enterprise-shell config-workspace">
    {/* DESIGN-02 (no in-page tab rows): the sections of this configuration screen are sub-pages listed under it in the sidebar;
        the open one is the last breadcrumb. */}
    <EnterpriseChrome session={user} vessel={null} language={language} onLanguageChange={setLanguage} onNavigate={onNavigate} title={title} mainId="config-main"
      localViews={tabList.length > 1 ? tabList.map(tab => ({ key: tab.href, label: tab.label, href: tab.href, current: tab.current, badge: tab.badge })) : undefined}
      record={tabList.length > 1 && !tabList[0].current ? tabList.find(tab => tab.current)?.label ?? null : null}/>
    <main id="config-main" tabIndex={-1}><>
      <EnterprisePageHeader eyebrow={t.eyebrow} title={title} description={description(t)}
        actions={current?.data !== undefined && view && actions ? actions(current.data as T, view) : undefined}/>
      {offline && <StateMessage kind="offline" title={t.offline}/>}
      {!current ? <StateMessage kind="loading" title={t.loading}/>
        : current.error ? <StateMessage kind={current.error.status === 403 ? 'denied' : current.error.status === 404 ? 'not-found' : 'error'}
            title={current.error.status === 403 ? t.denied : current.error.status === 404 ? t.notFound : t.error} supportCode={current.error.correlationId}
            actions={<Button variant="outline" onClick={reload}>{t.retry}</Button>}/>
        : view && children(current.data as T, view)}
    </></main>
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
  if (isVersionConflict(error.status, error.code)) return t.err_version_conflict
  // A refusal code without its own sentence reads as the shared business sentence, never as the raw code (UAT3 B-08/B-09).
  return (t as Record<string, string>)['err_' + error.code] ?? (t as Record<string, string>)['err_' + error.code.replace(/[^A-Za-z0-9]/g, '_')] ?? businessProblemMessage(error.code)
}
