import { useCallback, useEffect, useState, type ReactNode } from 'react'
import { Button } from '../components/ui/button'
import { localizedCopy, localizedText } from '../i18n/messages'
import { useAppLanguage } from '../i18n'
import { EnterpriseChrome } from './EnterpriseChrome'
import { EnterprisePageHeader, RefreshButton } from './EnterprisePatterns'
import { ApiError, session as readSession, type Session } from './api'
import './technical-records.css'
import './analytics.css'
import { navigateTo } from './app-navigation';
import { leaveThen } from './leave-guard'
import { knownCodeOr } from '../lib/code-label'

// SCREENS-REPORTS: shared frame of the executive dashboard, report library and metric catalog (all read-only).
export const analyticsCopy = localizedCopy('Analytics_tsx_copy')
export type AnalyticsCopy = (typeof analyticsCopy)['en']
export const word = (t: AnalyticsCopy, prefix: string, code: string) => (t as Record<string, string>)[prefix + code] ?? (t as Record<string, string>)[prefix + code.replace(/[^A-Za-z0-9]/g, '_')] ?? knownCodeOr(code)
export const fill = (template: string, values: Record<string, string | number>) =>
  Object.entries(values).reduce((s, [key, value]) => s.replace(`{{${key}}}`, () => String(value)), template)
// U-18: "no data" (no vessel has any record in the owning module) is not "unknown" (a record exists but could not be read,
// or is withheld) and neither is a zero. Only UNKNOWN whose every cause is SOURCE_NOT_COLLECTED reads as no data.
export const noRecords = (m: { state: string; reasons?: readonly string[] }) =>
  m.state === 'UNKNOWN' && !!m.reasons?.length && m.reasons.every(r => r === 'SOURCE_NOT_COLLECTED')
// UNKNOWN and UNAVAILABLE never render a number; a PARTIAL count is only a lower bound.
export const metricText = (t: AnalyticsCopy, m: { state: string; value: string | null; quality: string; reasons?: readonly string[] }) =>
  m.state !== 'VALUE' || m.value === null ? (m.state === 'SUPPRESSED' ? t.suppressed : noRecords(m) ? t.noData : t.unknown) : m.quality === 'COMPLETE' ? m.value : fill(t.atLeast, { value: m.value })

export function useAnalyticsLocation(path: string): [string, (href: string) => void] {
  const [href, setHref] = useState(() => window.location.pathname + window.location.search)
  useEffect(() => {
    const pop = () => setHref(window.location.pathname + window.location.search)
    window.addEventListener('popstate', pop)
    return () => window.removeEventListener('popstate', pop)
  }, [])
  const navigate = useCallback((target: string) => {
    if (target !== '/app' && !target.startsWith('/app/') || /[\\\p{Cc}]/u.test(target)) return
    if (target === path || target.startsWith(path + '/') || target.startsWith(path + '?')) leaveThen(() => { window.history.pushState(null, '', target); setHref(target) })
    else navigateTo(target)
  }, [path])
  return [href, navigate]
}

// `load` must be stable for the same request (useCallback); a changed loader discards the previous result.
export function AnalyticsShell<T>({ titleKey, description, invalid, load, vessel, onNavigate, children }: {
  titleKey: string; description: (t: AnalyticsCopy) => string; invalid: boolean; load: (signal: AbortSignal) => Promise<T>; vessel: string | null
  onNavigate: (href: string) => void; children: (data: T, t: AnalyticsCopy) => ReactNode
}) {
  const [language, setLanguage] = useAppLanguage()
  const t = analyticsCopy[language], title = localizedText(language, titleKey)
  const [user, setUser] = useState<Session | null>(null), [attempt, setAttempt] = useState(0)
  const [result, setResult] = useState<{ load: unknown; attempt: number; data?: T; error?: ApiError } | null>(null)
  const [offline, setOffline] = useState(() => navigator.onLine === false)
  useEffect(() => {
    const on = () => setOffline(false), off = () => setOffline(true)
    window.addEventListener('online', on); window.addEventListener('offline', off)
    return () => { window.removeEventListener('online', on); window.removeEventListener('offline', off) }
  }, [])
  useEffect(() => {
    if (invalid) return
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
  }, [load, attempt, invalid])
  const current = result?.load === load && result.attempt === attempt ? result : null
  return <div className="product-shell enterprise-shell technical-workspace analytics-workspace">
    <EnterpriseChrome session={user} vessel={vessel} language={language} onLanguageChange={setLanguage} onNavigate={onNavigate} title={title} mainId="analytics-main"/>
    <main id="analytics-main" tabIndex={-1}>
      <EnterprisePageHeader title={title} description={description(t)}
        actions={invalid ? undefined : <RefreshButton disabled={offline || !current} onClick={() => setAttempt(n => n + 1)} label={t.refresh}/>}/>
      {offline && <p className="technical-banner" role="status">{t.offline}</p>}
      {invalid ? <p role="alert">{t.invalidRoute}</p>
        : !current ? <p role="status">{t.loading}</p>
        : current.error ? <div role="alert" className="technical-banner">
            <p>{current.error.status === 403 ? t.denied : current.error.status === 404 ? t.notFound : current.error.code === 'report_row_limit_exceeded' ? t.limitExceeded : t.error}</p>
            <Button variant="outline" onClick={() => setAttempt(n => n + 1)}>{t.reload}</Button></div>
        : children(current.data as T, t)}
    </main>
  </div>
}
