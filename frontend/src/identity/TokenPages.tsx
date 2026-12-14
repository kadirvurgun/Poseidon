import { useEffect, useRef, useState } from 'react'
import { Button } from '../components/ui/button'
import { useAppLanguage } from '../i18n'
import { ApiError } from '../product/api'
import { defaultPasswordRules, takeFragmentToken } from './identity-http'
import { identitySharedCopy, PasswordChecklist, PasswordField, passwordProblemLines } from './identity-ui'
import { signInApi } from './sign-in-api'
import { signInCopy, SignInShell, StepHeading } from './SignInPage'

// IDENTITY-LOCAL-01 WP-E: pages opened from e-mailed links. The token is in the URL fragment (never sent to a server, a log
// or a Referer); it is read once and the fragment is cleared with history.replaceState before any request (IDN-04).

type ResetState = 'form' | 'done' | 'invalid' | 'no-token'
export function ResetPasswordPage() {
  const [language] = useAppLanguage(), t = signInCopy[language], shared = identitySharedCopy[language]
  const [token] = useState(() => takeFragmentToken('/app/reset-password'))
  const [state, setState] = useState<ResetState>(token ? 'form' : 'no-token')
  const [next, setNext] = useState(''), [confirm, setConfirm] = useState('')
  const [busy, setBusy] = useState(false), [error, setError] = useState<string | null>(null), [refused, setRefused] = useState<string[]>([])
  const lock = useRef(false)
  const mismatch = confirm !== '' && next !== confirm
  const submit = async () => {
    if (!token || lock.current || !next || next !== confirm) return
    lock.current = true; setBusy(true); setError(null); setRefused([])
    try {
      await signInApi.reset(token, next, new AbortController().signal)
      setNext(''); setConfirm(''); setState('done')
    } catch (e) {
      const lines = passwordProblemLines(e, shared, defaultPasswordRules)
      if (lines.length) setRefused(lines)
      else if (e instanceof ApiError && e.code === 'token_invalid') setState('invalid')
      else setError(e instanceof ApiError && e.status === 429 ? shared.requestLimit : e instanceof ApiError && e.status !== 0 ? shared.error : shared.network)
    } finally { lock.current = false; setBusy(false) }
  }
  return <SignInShell title={t.resetTitle}>
    <div data-state={state} data-testid="reset-password">
      {state === 'form' && <>
        <StepHeading lead={t.resetLead}>{t.resetTitle}</StepHeading>
        <div aria-live="assertive">{error && <p role="alert" className="signin-alert">{error}</p>}</div>
        <form className="identity-form" noValidate onSubmit={e => { e.preventDefault(); void submit() }}>
          <PasswordField id="reset-new" label={t.newPasswordLabel} value={next} onValueChange={setNext} shared={shared} autoComplete="new-password" required/>
          <PasswordField id="reset-confirm" label={t.confirm} value={confirm} onValueChange={setConfirm} shared={shared} autoComplete="new-password" required aria-invalid={mismatch || undefined}/>
          {mismatch && <p role="alert" className="identity-alert">{t.mismatch}</p>}
          <PasswordChecklist value={next} rules={defaultPasswordRules} shared={shared} refused={refused}/>
          <Button type="submit" size="lg" className="signin-button" disabled={busy || !next || next !== confirm}>{busy ? shared.saving : t.resetSave}</Button>
        </form>
      </>}
      {state === 'done' && <><StepHeading>{t.resetTitle}</StepHeading><p role="status" className="identity-success">{t.resetDone}</p>
        <Button asChild size="lg" className="signin-button"><a href="/app/sign-in">{t.backToSignIn}</a></Button></>}
      {(state === 'invalid' || state === 'no-token') && <><StepHeading>{t.resetTitle}</StepHeading>
        <p role="alert" className="signin-alert">{state === 'invalid' ? t.tokenInvalid : t.noToken}</p>
        <Button asChild variant="outline"><a href="/app/sign-in">{t.backToSignIn}</a></Button></>}
    </div>
  </SignInShell>
}

type VerifyState = 'verifying' | 'verified' | 'invalid' | 'no-token' | 'error'
export function VerifyEmailPage() {
  const [language] = useAppLanguage(), t = signInCopy[language], shared = identitySharedCopy[language]
  const [token] = useState(() => takeFragmentToken('/app/verify-email'))
  const [state, setState] = useState<VerifyState>(token ? 'verifying' : 'no-token')
  const [attempt, setAttempt] = useState(0)
  useEffect(() => {
    if (!token) return
    const c = new AbortController()
    ;(async () => {
      await Promise.resolve()
      if (c.signal.aborted) return
      setState('verifying')
      try { await signInApi.verifyEmail(token, c.signal); if (!c.signal.aborted) setState('verified') }
      catch (e) { if (!c.signal.aborted) setState(e instanceof ApiError && (e.code === 'token_invalid' || e.status === 400) ? 'invalid' : 'error') }
    })()
    return () => c.abort()
  }, [token, attempt])
  return <SignInShell title={t.verifyTitle}>
    <div data-state={state} data-testid="verify-email">
      <StepHeading>{t.verifyTitle}</StepHeading>
      {state === 'verifying' && <p role="status">{t.verifyingEmail}</p>}
      {state === 'verified' && <><p role="status" className="identity-success">{t.verified}</p>
        <Button asChild size="lg" className="signin-button"><a href="/app">{t.continue}</a></Button></>}
      {(state === 'invalid' || state === 'no-token') && <><p role="alert" className="signin-alert">{state === 'invalid' ? t.tokenInvalid : t.noToken}</p>
        <Button asChild variant="outline"><a href="/app/account?tab=security">{t.requestNew}</a></Button></>}
      {state === 'error' && <div role="alert"><p className="signin-alert">{shared.error}</p>
        <Button type="button" variant="outline" onClick={() => setAttempt(x => x + 1)}>{shared.retry}</Button></div>}
    </div>
  </SignInShell>
}
