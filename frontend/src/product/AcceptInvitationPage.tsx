import { useCallback, useEffect, useRef, useState } from 'react'
import { localizedCopy } from '../i18n/messages'
import { useAppLanguage, type Locale as AppLocale } from '../i18n'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { ApiError } from './api'
import { useOnline } from './UatWorkspace'
import { decodeInvitationGrant, isInvitationToken, plausibleEmail, type InvitationGrant } from './user-admin-api'
import './user-admin.css'
import { DateTimeText } from '../components/DateTimeText'
import { defaultPasswordRules, signInPath } from '../identity/identity-http'
import { identitySharedCopy, PasswordChecklist, PasswordField, passwordProblemLines } from '../identity/identity-ui'
import { signInApi } from '../identity/sign-in-api'
import { signInCopy, signInNavigation, SignInShell, StepHeading } from '../identity/SignInPage'
import { rememberSessionHint } from './session-hint'

// USER-ADMIN-02 + IDENTITY-LOCAL-01 invitation acceptance (/app/accept-invitation#token=…). Reached only through the link an
// administrator hands out (or the invitation e-mail). The token is in the URL fragment (never sent to the server or in a
// Referer); on the first render, before any request, it moves into this tab's session storage and the fragment is cleared.
// A legacy ?token= query is stripped and never used. Flow: preview what the invitation grants -> set the login e-mail,
// password and name -> accept, which creates the POSEIDON login and signs in. The server decides everything; every refusal
// is one neutral message that reveals nothing about other organisations or existing accounts.
export const acceptInvitationCopy = localizedCopy('AcceptInvitation_tsx_copy')
type Copy = (typeof acceptInvitationCopy)[AppLocale]
const word = (t: Copy, key: string) => (t as Record<string, string>)[key] ?? key
const page = '/app/accept-invitation'
const storageKey = 'poseidon.invitation'
/** The in-app sign-in address that returns to `returnUrl` (kept for callers of the former IdP login link). */
export const loginHref = (returnUrl: string) => signInPath(returnUrl)

function storage(): Storage | null { try { return window.sessionStorage } catch { return null } }

// Reads the token once: from the fragment (then removed from the address bar) or from this tab's session storage.
export function takeInvitationToken(): string | null {
  const url = new URL(window.location.href)
  const fromFragment = new URLSearchParams(url.hash.replace(/^#/, '')).get('token')
  if (url.hash !== '' || url.search !== '') history.replaceState(null, '', page)
  if (url.searchParams.has('token') && fromFragment === null) { forgetInvitationToken(); return null }
  if (fromFragment !== null) {
    if (!isInvitationToken(fromFragment)) { forgetInvitationToken(); return null }
    try { storage()?.setItem(storageKey, fromFragment) } catch { /* The token then lives in memory only. */ }
    return fromFragment
  }
  let stored: string | null
  try { stored = storage()?.getItem(storageKey) ?? null } catch { stored = null }
  return stored && isInvitationToken(stored) ? stored : null
}
function forgetInvitationToken() { try { storage()?.removeItem(storageKey) } catch { /* Storage unavailable. */ } }

type State = { kind: 'loading' } | { kind: 'no-token' } | { kind: 'preview'; grant: InvitationGrant | null } | { kind: 'accepted' }
  | { kind: 'unavailable' } | { kind: 'rate-limited' } | { kind: 'error' } | { kind: 'offline' }

const failure = (e: unknown): State => !(e instanceof ApiError) ? { kind: navigator.onLine ? 'error' : 'offline' }
  : e.status === 409 || e.status === 404 || e.code === 'token_invalid' || e.code === 'invitation_unavailable' ? { kind: 'unavailable' }
  : e.status === 429 ? { kind: 'rate-limited' } : e.status === 0 ? { kind: 'offline' } : { kind: 'error' }

/** The grant summary is shown when the server sends it in the known shape; otherwise the form still works without it. */
function grantOf(value: unknown): InvitationGrant | null {
  try { return decodeInvitationGrant(value && typeof value === 'object' && 'grant' in value ? (value as { grant: unknown }).grant : value) } catch { return null }
}

export function AcceptInvitationPage() {
  const [lang] = useAppLanguage(), t = acceptInvitationCopy[lang], s = signInCopy[lang], shared = identitySharedCopy[lang]
  const [token] = useState(takeInvitationToken)
  const [state, setState] = useState<State>(() => token ? { kind: 'loading' } : { kind: 'no-token' }), [attempt, setAttempt] = useState(0), [busy, setBusy] = useState(false)
  const [email, setEmail] = useState(''), [displayName, setDisplayName] = useState(''), [password, setPassword] = useState(''), [confirm, setConfirm] = useState('')
  const [formError, setFormError] = useState<string | null>(null), [refused, setRefused] = useState<string[]>([])
  const offline = useOnline()
  const lock = useRef(false)
  useEffect(() => {
    if (!token) return
    const c = new AbortController()
    ;(async () => {
      await Promise.resolve()
      if (c.signal.aborted) return
      setState({ kind: 'loading' })
      const preview = await signInApi.invitationPreview(token, c.signal)
      if (!c.signal.aborted) setState({ kind: 'preview', grant: grantOf(preview) })
    })().catch(e => { if (!c.signal.aborted) setState(failure(e)) })
    return () => c.abort()
  }, [token, attempt])
  const emailOk = plausibleEmail(email.trim())
  const mismatch = confirm !== '' && password !== confirm
  const ready = emailOk && !!password && password === confirm
  const accept = useCallback(async () => {
    if (state.kind !== 'preview' || !token || lock.current || offline || !ready) return
    lock.current = true; setBusy(true); setFormError(null); setRefused([])
    const c = new AbortController(), timeout = setTimeout(() => c.abort(), 20000)
    try {
      await signInApi.invitationAccept({ token, email: email.trim(), password, ...displayName.trim() ? { displayName: displayName.trim() } : {} }, c.signal)
      forgetInvitationToken()
      setPassword(''); setConfirm('')
      setState({ kind: 'accepted' })
      rememberSessionHint(true)
      signInNavigation.go('/app')
    } catch (e) {
      const lines = passwordProblemLines(e, shared, defaultPasswordRules)
      if (lines.length) setRefused(lines)
      else if (e instanceof ApiError && (e.code === 'email_invalid' || e.code === 'validation_failed')) setFormError(s.emailInvalid)
      else if (e instanceof ApiError && (e.code === 'login_unavailable' || e.code === 'login_taken')) setFormError(s.loginTaken)
      else {
        if (e instanceof ApiError && e.status === 409) forgetInvitationToken()
        setState(failure(e))
      }
    } finally { clearTimeout(timeout); lock.current = false; setBusy(false) }
  }, [state, token, offline, ready, email, password, displayName, shared, s])
  const grant = state.kind === 'preview' ? state.grant : null
  return <SignInShell title={t.title}>
    <div data-testid="accept-invitation" data-state={state.kind} aria-busy={state.kind === 'loading' || busy}>
      <StepHeading lead={s.inviteLead}>{s.inviteTitle}</StepHeading>
      {offline && state.kind !== 'accepted' && <p role="alert" data-state="offline" className="signin-alert">{t.offline}</p>}
      {state.kind === 'loading' && <p role="status">{t.loading}</p>}
      {state.kind === 'no-token' && <p role="alert" className="signin-alert">{t.noToken}</p>}
      {state.kind === 'unavailable' && <p role="alert" className="signin-alert" data-code="invitation_unavailable">{s.inviteUnavailable}</p>}
      {state.kind === 'rate-limited' && <p role="alert" className="signin-alert">{t.rateLimited}</p>}
      {(state.kind === 'error' || state.kind === 'offline') && <div role="alert"><p className="signin-alert">{state.kind === 'offline' ? t.offline : t.error}</p>
        <Button type="button" variant="outline" disabled={offline} onClick={() => setAttempt(x => x + 1)}>{t.retry}</Button></div>}
      {grant && <section aria-label={t.grants} className="identity-section">
        <h2>{t.grants}</h2>
        <dl className="user-admin-facts">
          {grant.tenantName && <><dt>{t.organisation}</dt><dd>{grant.tenantName}</dd></>}
          <dt>{t.bundles}</dt><dd>{grant.bundles.map(b => <Badge key={b} tone="neutral" data-bundle={b}>{word(t, 'bundle_' + b)}</Badge>)}</dd>
          <dt>{t.permissionCount}</dt><dd>{grant.permissionCount}</dd>
          <dt>{t.vesselCount}</dt><dd>{grant.vesselGrantCount}</dd>
          <dt>{t.expires}</dt><dd><DateTimeText value={grant.expiresAt}/></dd>
        </dl>
      </section>}
      {state.kind === 'preview' && <form className="identity-form" noValidate aria-label={s.inviteTitle} onSubmit={e => { e.preventDefault(); void accept() }}>
        <div aria-live="assertive">{formError && <p role="alert" className="signin-alert">{formError}</p>}</div>
        <div className="identity-field">
          <label htmlFor="invite-email">{s.email}</label>
          <input id="invite-email" type="email" inputMode="email" autoComplete="username" value={email} onChange={e => setEmail(e.target.value)} maxLength={254} required
            aria-invalid={email !== '' && !emailOk || undefined}/>
        </div>
        <div className="identity-field">
          <label htmlFor="invite-name">{s.displayName}</label>
          <input id="invite-name" autoComplete="name" value={displayName} onChange={e => setDisplayName(e.target.value)} maxLength={200}/>
        </div>
        <PasswordField id="invite-password" label={s.newPasswordLabel} value={password} onValueChange={setPassword} shared={shared} autoComplete="new-password" required/>
        <PasswordField id="invite-confirm" label={s.confirm} value={confirm} onValueChange={setConfirm} shared={shared} autoComplete="new-password" required aria-invalid={mismatch || undefined}/>
        {mismatch && <p role="alert" className="identity-alert">{s.mismatch}</p>}
        <PasswordChecklist value={password} rules={defaultPasswordRules} shared={shared} refused={refused}/>
        <Button type="submit" size="lg" className="signin-button" disabled={busy || offline || !ready}>{busy ? s.accepting : s.accept}</Button>
      </form>}
      {state.kind === 'accepted' && <p role="status" data-state="accepted" className="identity-success">{s.done}</p>}
    </div>
  </SignInShell>
}
