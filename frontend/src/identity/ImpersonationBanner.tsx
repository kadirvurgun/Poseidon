import { useCallback, useEffect, useState } from 'react'
import { Eye, X } from 'lucide-react'
import { Button } from '../components/ui/button'
import { useAppLanguage } from '../i18n'
import { IMPERSONATION_READ_ONLY, type IdentitySession } from './identity-http'
import { identitySharedCopy } from './identity-ui'
import { signInApi } from './sign-in-api'

// IDENTITY-LOCAL-01 IDN-06: while an administrator views the app as another user the session is read-only and time-boxed.
// The banner says so on every page and offers "End"; any write the server refuses with 403 impersonation_read_only raises a
// toast. Display only: the server enforces read-only on every mutating route.

const READ_ONLY_EVENT = 'poseidon:impersonation-read-only'
let restore: (() => void) | null = null

/**
 * Watches responses of state-changing requests while impersonating and announces 403 impersonation_read_only.
 * Pages keep their own error handling; this only adds the explanation. Returns the uninstall function.
 */
export function watchReadOnlyRefusals(): () => void {
  if (restore) return restore
  const original = window.fetch
  const watched: typeof fetch = async (input, init) => {
    const response = await original(input, init)
    const method = (init?.method ?? (input instanceof Request ? input.method : 'GET')).toUpperCase()
    if (response.status === 403 && method !== 'GET' && method !== 'HEAD') {
      response.clone().json().then((body: unknown) => {
        if (body && typeof body === 'object' && (body as { code?: unknown }).code === IMPERSONATION_READ_ONLY) window.dispatchEvent(new Event(READ_ONLY_EVENT))
      }).catch(() => undefined)
    }
    return response
  }
  window.fetch = watched
  restore = () => { if (window.fetch === watched) window.fetch = original; restore = null }
  return restore
}

function clock(value: string, language: string): string {
  const date = new Date(value)
  return Number.isNaN(date.getTime()) ? '' : new Intl.DateTimeFormat(language, { hour: '2-digit', minute: '2-digit' }).format(date)
}

export function ImpersonationBanner({ session }: { session: IdentitySession }) {
  const [language] = useAppLanguage(), t = identitySharedCopy[language]
  const info = session.impersonation
  const [busy, setBusy] = useState(false), [failed, setFailed] = useState(false), [toast, setToast] = useState(false)
  useEffect(() => {
    if (!info) return
    const uninstall = watchReadOnlyRefusals()
    const show = () => setToast(true)
    window.addEventListener(READ_ONLY_EVENT, show)
    return () => { window.removeEventListener(READ_ONLY_EVENT, show); uninstall() }
  }, [info])
  useEffect(() => {
    if (!toast) return
    const timer = setTimeout(() => setToast(false), 8000)
    return () => clearTimeout(timer)
  }, [toast])
  const end = useCallback(async () => {
    setBusy(true); setFailed(false)
    try {
      await signInApi.endImpersonation(new AbortController().signal)
      // The administrator's own session returns; reload so every page reads it fresh.
      window.location.assign('/app')
    } catch { setFailed(true); setBusy(false) }
  }, [])
  if (!info) return null
  const name = info.targetDisplayName ?? session.displayName ?? null
  const ends = clock(info.expiresAt, language)
  return <>
    <div className="impersonation-banner" role="region" aria-label={t.readOnly} data-testid="impersonation-banner">
      <Eye aria-hidden="true" size={16}/>
      <span><strong>{name ? t.impersonating.replace('{{name}}', name) : t.impersonatingUnknown}</strong> — {t.readOnly}{ends && <> — {t.endsAt.replace('{{time}}', ends)}</>}</span>
      <Button type="button" size="sm" variant="outline" disabled={busy} onClick={() => void end()}>{busy ? t.ending : t.endImpersonation}</Button>
      {failed && <span role="alert">{t.endFailed}</span>}
    </div>
    {toast && <div className="impersonation-toast" role="alert" data-testid="impersonation-toast">
      <span>{t.readOnlyToast}</span>
      <button type="button" className="identity-reveal" style={{ position: 'static', inlineSize: 28 }} aria-label={t.dismiss} onClick={() => setToast(false)}><X aria-hidden="true"/></button>
    </div>}
  </>
}
