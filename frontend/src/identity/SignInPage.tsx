import { useCallback, useEffect, useRef, useState, type FormEvent, type ReactNode } from 'react'
import { Anchor, ArrowLeft, BookOpen, FileCheck2, KeyRound, Network, ShieldCheck, Ship } from 'lucide-react'
import { LanguageSelector } from '../components/LanguageSelector'
import { Button } from '../components/ui/button'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { AppearanceControls } from '../theme/AppearanceControls'
import { PoseidonMark } from '../product/PoseidonMark'
import { ApiError } from '../product/api'
import { rememberSessionHint } from '../product/session-hint'
import { defaultPasswordRules, readIdentitySession, safeReturnUrl } from './identity-http'
import { identitySharedCopy, PasswordChecklist, PasswordField, passwordProblemLines, type SharedCopy } from './identity-ui'
import { externalStartHref, signInApi, type MfaMethod, type SignInOptions, type SignInProvider } from './sign-in-api'
import { TotpEnrollment } from './TotpEnrollment'
import heroMap from './assets/hero-map-20261209.svg?url'
import '../product/sign-in.css'
import './identity.css'

// IDENTITY-LOCAL-01 WP-E: the built-in sign-in (POSEIDON is the identity provider; Keycloak removed). One screen in the
// "live sea chart" design: navy hero with the animated chart on the left, the form on the light surface on the right.
// Steps: password (or a directory/LDAP form) -> second factor / factor enrolment / forced password change -> done.
// The browser decides nothing: every step is the server's answer; errors stay neutral (no account enumeration).
const heroCopy = localizedCopy('SignIn_tsx_copy')
export const signInCopy = localizedCopy('IdentitySignIn_tsx_copy')
type Copy = (typeof signInCopy)[Locale]

/** Test seam for full-page navigation (external providers and the return after sign-in). */
export const signInNavigation = { go: (href: string) => window.location.assign(href) }

const externalErrors = ['external_unlinked', 'external_failed', 'provider_disabled', 'provider_unavailable', 'mfa_required', 'external_domain_not_allowed', 'request_limit'] as const
/** The sentence for a `?error=` (or legacy `?auth=`) code from an external sign-in round trip; unknown codes stay generic. */
export function externalErrorText(t: Copy, code: string | null): string | null {
  if (!code) return null
  return (externalErrors as readonly string[]).includes(code) ? (t as Record<string, string>)[`error_${code}`] : t.error_generic
}

/** The sign-in hero + panel frame, shared with the reset, verify and invitation pages. */
export function SignInShell({ children, title }: { children: ReactNode; title: string }) {
  const [language, setLanguage] = useAppLanguage()
  const h = heroCopy[language]
  useEffect(() => { document.title = `POSEIDON · ${title}` }, [title])
  const points: [typeof Ship, string][] = [[Ship, h.pointOps], [FileCheck2, h.pointCompliance], [ShieldCheck, h.pointAccess]]
  return <div className="signin-page" data-state="signed-out">
    <section className="signin-hero">
      {/* PO 09.12: the whole navy hero is one live sea chart (decorative SVG, SMIL motion, still under reduced motion). */}
      <img className="signin-map" src={heroMap} alt="" aria-hidden="true" draggable={false}/>
      <div className="signin-brand">
        <span className="signin-mark" aria-hidden="true"><PoseidonMark/></span>
        <span><strong>POSEIDON</strong><small>{h.eyebrow}</small></span>
      </div>
      <div className="signin-hero-body">
        <p className="signin-headline">{h.headline}</p>
        <ul>{points.map(([Icon, label]) => <li key={label}><span aria-hidden="true"><Icon/></span>{label}</li>)}</ul>
      </div>
    </section>
    <main className="signin-panel" id="main" tabIndex={-1}>
      <div className="signin-tools"><AppearanceControls language={language}/><LanguageSelector locale={language} onChange={setLanguage}/></div>
      <div className="signin-card">{children}</div>
      <footer className="signin-footer"><span>{h.footer}</span><a href="/app/help"><BookOpen aria-hidden="true"/>{h.help}</a></footer>
    </main>
  </div>
}

/** Heading that takes focus when a step opens, so screen readers and keyboards land on the new step. */
export function StepHeading({ children, lead }: { children: ReactNode; lead?: ReactNode }) {
  const ref = useRef<HTMLHeadingElement>(null)
  useEffect(() => { ref.current?.focus() }, [])
  return <>
    <span className="signin-card-mark" aria-hidden="true"><Anchor/></span>
    <h1 ref={ref} tabIndex={-1} className="signin-step-title">{children}</h1>
    {lead && <p className="signin-lead">{lead}</p>}
  </>
}

function GoogleMark() {
  return <svg viewBox="0 0 24 24" aria-hidden="true" className="signin-provider-mark">
    <path style={{ fill: 'var(--brand-google-blue)' }} d="M23.5 12.3c0-.8-.1-1.6-.2-2.3H12v4.5h6.5a5.6 5.6 0 0 1-2.4 3.6v3h3.9c2.3-2.1 3.5-5.2 3.5-8.8z"/>
    <path style={{ fill: 'var(--brand-google-green)' }} d="M12 24c3.2 0 6-1.1 8-2.9l-3.9-3c-1.1.7-2.5 1.2-4.1 1.2-3.1 0-5.8-2.1-6.7-5H1.3v3.1A12 12 0 0 0 12 24z"/>
    <path style={{ fill: 'var(--brand-google-yellow)' }} d="M5.3 14.3a7.2 7.2 0 0 1 0-4.6V6.6h-4a12 12 0 0 0 0 10.8z"/>
    <path style={{ fill: 'var(--brand-google-red)' }} d="M12 4.8c1.8 0 3.3.6 4.6 1.8l3.4-3.4A12 12 0 0 0 1.3 6.6l4 3.1c.9-2.9 3.6-4.9 6.7-4.9z"/>
  </svg>
}
function MicrosoftMark() {
  return <svg viewBox="0 0 24 24" aria-hidden="true" className="signin-provider-mark">
    <rect x="1" y="1" width="10.5" height="10.5" style={{ fill: 'var(--brand-microsoft-red)' }}/><rect x="12.5" y="1" width="10.5" height="10.5" style={{ fill: 'var(--brand-microsoft-green)' }}/>
    <rect x="1" y="12.5" width="10.5" height="10.5" style={{ fill: 'var(--brand-microsoft-blue)' }}/><rect x="12.5" y="12.5" width="10.5" height="10.5" style={{ fill: 'var(--brand-microsoft-yellow)' }}/>
  </svg>
}
function ProviderMark({ kind }: { kind: SignInProvider['kind'] }) {
  if (kind === 'Google') return <GoogleMark/>
  if (kind === 'Microsoft') return <MicrosoftMark/>
  if (kind === 'Ldap') return <Network aria-hidden="true" className="signin-provider-mark"/>
  return <KeyRound aria-hidden="true" className="signin-provider-mark"/>
}

type Step = { kind: 'password' } | { kind: 'ldap'; provider: SignInProvider } | { kind: 'mfa'; methods: MfaMethod[] } | { kind: 'mfa_enroll' }
  | { kind: 'change_password' } | { kind: 'forgot' } | { kind: 'forgot_sent' } | { kind: 'done' }

function readQuery() {
  const p = new URLSearchParams(window.location.search)
  // An external (OIDC) sign-in that needs a second factor lands here with ?step=mfa|mfa_enroll&methods=… (pending cookie set).
  const step = p.get('step')
  const methods = (p.get('methods') ?? '').split(',').filter((m): m is MfaMethod => m === 'Totp' || m === 'EmailOtp' || m === 'RecoveryCode')
  const initial: Step = step === 'mfa' ? { kind: 'mfa', methods: methods.length ? methods : ['Totp', 'RecoveryCode'] } : step === 'mfa_enroll' ? { kind: 'mfa_enroll' } : { kind: 'password' }
  return { returnUrl: safeReturnUrl(p.get('returnUrl')), org: (p.get('org') ?? '').slice(0, 64), error: p.get('error') ?? p.get('auth'), initial, stepped: step !== null }
}

function withoutErrors(address: string) {
  const url = new URL(address, 'http://local')
  for (const name of ['error', 'auth', 'step', 'methods']) url.searchParams.delete(name)
  return url.pathname + url.search
}

/** `/app/sign-in` and the signed-out state of every /app page (SignInGate). */
export function SignInPage() {
  return <SignInScreen/>
}

export function SignInScreen({ returnUrl: given }: { returnUrl?: string }) {
  const [language] = useAppLanguage()
  const t = signInCopy[language], shared = identitySharedCopy[language]
  const [query] = useState(readQuery)
  const returnUrl = given ? safeReturnUrl(withoutErrors(given)) : query.returnUrl
  const [step, setStep] = useState<Step>(given === undefined ? query.initial : { kind: 'password' })
  const [organization, setOrganization] = useState(query.org)
  const [options, setOptions] = useState<SignInOptions | null>(null)
  const [optionsState, setOptionsState] = useState<'loading' | 'ready' | 'failed'>('loading')
  const [optionsAttempt, setOptionsAttempt] = useState(0)
  const [error, setError] = useState<string | null>(() => externalErrorText(signInCopy[language], query.error))
  const [notice, setNotice] = useState<string | null>(null)
  const [login, setLogin] = useState('')
  const [busy, setBusy] = useState(false)
  const lock = useRef(false)

  // The ?error= / ?step= of an external round trip is read once and removed from the address (no repeat after reload).
  useEffect(() => {
    if (!query.error && !query.stepped) return
    const url = new URL(window.location.href)
    for (const name of ['error', 'auth', 'step', 'methods']) url.searchParams.delete(name)
    history.replaceState(history.state, '', url.pathname + url.search)
  }, [query.error, query.stepped])

  // Already signed in at /app/sign-in: go straight to the return address.
  useEffect(() => {
    if (given !== undefined) return
    const c = new AbortController()
    readIdentitySession(c.signal).then(s => { if (s.authenticated && !s.invitationSession) signInNavigation.go(returnUrl) }).catch(() => undefined)
    return () => c.abort()
  }, [given, returnUrl])

  const [optionsOrg, setOptionsOrg] = useState(query.org)
  useEffect(() => {
    const c = new AbortController()
    signInApi.options(optionsOrg, c.signal).then(o => { setOptions(o); setOptionsState('ready') })
      .catch(() => { if (!c.signal.aborted) setOptionsState('failed') })
    return () => c.abort()
  }, [optionsOrg, optionsAttempt])

  const finish = useCallback(() => {
    rememberSessionHint(true)
    setStep({ kind: 'done' })
    signInNavigation.go(returnUrl)
  }, [returnUrl])

  const advance = useCallback((next: Awaited<ReturnType<typeof signInApi.password>>) => {
    setError(null); setNotice(null)
    if (next.next === 'done') finish()
    else if (next.next === 'mfa') setStep({ kind: 'mfa', methods: next.methods.length ? next.methods : ['Totp', 'RecoveryCode'] })
    else setStep({ kind: next.next })
  }, [finish])

  const run = useCallback(async (work: (signal: AbortSignal) => Promise<void>, onError: (e: unknown) => void) => {
    if (lock.current) return
    lock.current = true; setBusy(true); setError(null)
    const c = new AbortController(), timer = setTimeout(() => c.abort(), 20000)
    try { await work(c.signal) } catch (e) { onError(e) } finally { clearTimeout(timer); lock.current = false; setBusy(false) }
  }, [])

  const signInError = useCallback((e: unknown) => {
    if (e instanceof ApiError && e.code === 'email_unverified') setError(t.emailUnverified)
    else if (e instanceof ApiError && (e.status === 429 || e.status === 423 || e.code === 'account_locked' || e.code === 'request_limit')) setError(t.locked)
    else if (e instanceof ApiError && (e.code === 'organization_required' || e.code === 'organization_unknown')) setError(e.code === 'organization_required' ? t.organizationNeeded : t.organizationUnknown)
    else if (e instanceof ApiError && (e.status === 401 || e.status === 400)) setError(t.failed)
    else if (e instanceof ApiError && e.status === 0 || !(e instanceof ApiError)) setError(shared.network)
    else setError(t.error_generic)
  }, [t, shared])

  const showOrganization = !!options?.organizationRequired
  const commitOrganization = () => { if (organization.trim() !== optionsOrg.trim()) { setOptionsState('loading'); setOptionsOrg(organization.trim()) } }
  const backToPassword = (message: string | null = null) => { setError(null); setNotice(message); setStep({ kind: 'password' }) }

  const body = (() => {
    switch (step.kind) {
      case 'done': return <><StepHeading>{t.title}</StepHeading><p role="status" className="identity-note">{t.done}</p></>
      case 'mfa': return <MfaStep t={t} shared={shared} methods={step.methods} busy={busy} run={run} error={error} setError={setError} onNext={advance}
        onRestart={() => backToPassword(t.mfaExpired)}/>
      case 'mfa_enroll': return <><StepHeading lead={t.enrollLead}>{t.enrollTitle}</StepHeading>
        <TotpEnrollment language={language} flow="sign-in" onDone={finish} onCancel={() => backToPassword()}/></>
      case 'change_password': return <ChangePasswordStep t={t} shared={shared} busy={busy} run={run} error={error} setError={setError}
        onChanged={async () => {
          // Some servers finish the sign-in with the change; otherwise the user signs in again with the new password.
          const s = await readIdentitySession(new AbortController().signal).catch(() => null)
          if (s?.authenticated) finish(); else backToPassword(t.changed)
        }}/>
      case 'forgot': return <ForgotStep t={t} login={login} setLogin={setLogin} organization={showOrganization ? organization : ''} busy={busy} run={run}
        onSent={() => setStep({ kind: 'forgot_sent' })} onBack={() => backToPassword()}/>
      case 'forgot_sent': return <><StepHeading>{t.forgotTitle}</StepHeading><p role="status" className="identity-note" data-state="forgot-sent">{t.forgotSent}</p>
        <Button type="button" variant="outline" onClick={() => backToPassword()}><ArrowLeft aria-hidden="true"/>{t.backToSignIn}</Button></>
      case 'ldap': return <LdapStep t={t} shared={shared} provider={step.provider} busy={busy} error={error}
        onSubmit={(username, password) => void run(async signal => advance(await signInApi.ldap(step.provider.id, username, password, signal)), signInError)}
        onBack={() => backToPassword()}/>
      default: return <PasswordStep t={t} shared={shared} options={options} optionsState={optionsState} retryOptions={() => { setOptionsState('loading'); setOptionsAttempt(x => x + 1) }}
        organization={organization} setOrganization={setOrganization} commitOrganization={commitOrganization} showOrganization={showOrganization}
        login={login} setLogin={setLogin} busy={busy} error={error} notice={notice} returnUrl={returnUrl}
        onSubmit={password => {
          if (showOrganization && !organization.trim()) { setError(t.organizationNeeded); return }
          void run(async signal => advance(await signInApi.password(login.trim(), password, showOrganization ? organization : '', signal)), signInError)
        }}
        onProvider={provider => {
          if (provider.kind === 'Ldap') { setError(null); setNotice(null); setStep({ kind: 'ldap', provider }) }
          else signInNavigation.go(externalStartHref(provider.id, returnUrl))
        }}
        onForgot={() => { setError(null); setNotice(null); setStep({ kind: 'forgot' }) }}/>
    }
  })()
  return <SignInShell title={t.title}><div data-step={step.kind} className="signin-step">{body}</div></SignInShell>
}

type RunFn = (work: (signal: AbortSignal) => Promise<void>, onError: (e: unknown) => void) => Promise<void>

function PasswordStep({ t, shared, options, optionsState, retryOptions, organization, setOrganization, commitOrganization, showOrganization, login, setLogin, busy, error, notice,
  onSubmit, onProvider, onForgot }: {
  t: Copy; shared: SharedCopy; options: SignInOptions | null; optionsState: 'loading' | 'ready' | 'failed'; retryOptions: () => void
  organization: string; setOrganization: (v: string) => void; commitOrganization: () => void; showOrganization: boolean
  login: string; setLogin: (v: string) => void; busy: boolean; error: string | null; notice: string | null; returnUrl: string
  onSubmit: (password: string) => void; onProvider: (p: SignInProvider) => void; onForgot: () => void
}) {
  const [password, setPassword] = useState('')
  const passwordEnabled = options?.passwordEnabled !== false
  const providers = options?.providers ?? []
  const submit = (e: FormEvent) => { e.preventDefault(); if (!busy) onSubmit(password) }
  return <>
    <StepHeading lead={options?.organizationName ? `${t.lead} · ${options.organizationName}` : t.lead}>{t.title}</StepHeading>
    <div aria-live="assertive" aria-atomic="true">{error && <p role="alert" className="signin-alert" data-testid="signin-error">{error}</p>}</div>
    {notice && <p role="status" className="identity-note">{notice}</p>}
    {optionsState === 'failed' && <div role="alert" className="signin-alert">{t.optionsFailed} <Button type="button" variant="link" onClick={retryOptions}>{shared.retry}</Button></div>}
    {showOrganization && <div className="identity-field">
      <label htmlFor="signin-org">{t.organization}</label>
      <input id="signin-org" name="organization" value={organization} autoComplete="organization" maxLength={64} required aria-describedby="signin-org-hint"
        onChange={e => setOrganization(e.target.value)} onBlur={commitOrganization}/>
      <small id="signin-org-hint" className="identity-hint">{t.organizationHint}</small>
    </div>}
    {passwordEnabled ? <form className="identity-form" onSubmit={submit} aria-label={t.title} noValidate>
      <div className="identity-field">
        <label htmlFor="signin-login">{t.email}</label>
        <input id="signin-login" name="username" type="email" inputMode="email" autoComplete="username" value={login} onChange={e => setLogin(e.target.value)}
          required maxLength={254} spellCheck={false} autoCapitalize="none"/>
      </div>
      <PasswordField id="signin-password" name="password" label={t.password} value={password} onValueChange={setPassword} shared={shared} autoComplete="current-password" required maxLength={256}/>
      <div className="signin-row"><Button type="button" variant="link" className="signin-link" onClick={onForgot}>{t.forgot}</Button></div>
      <Button type="submit" size="lg" className="signin-button" disabled={busy || !login.trim() || !password}>{busy ? t.submitting : t.submit}</Button>
    </form> : options && <p className="identity-note">{t.passwordDisabled}</p>}
    {providers.length > 0 && <>
      {passwordEnabled && <p className="signin-divider"><span>{t.or}</span></p>}
      <ul className="signin-providers" aria-label={t.or}>
        {providers.map(p => <li key={p.id}><Button type="button" variant="outline" className="signin-provider" data-kind={p.kind} disabled={busy} onClick={() => onProvider(p)}>
          <ProviderMark kind={p.kind}/>{p.kind === 'Ldap' ? t.ldapWith.replace('{{name}}', p.displayName) : t.continueWith.replace('{{name}}', p.displayName)}</Button></li>)}
      </ul>
    </>}
    {options && !passwordEnabled && providers.length === 0 && <p role="alert" className="signin-alert">{t.noMethods}</p>}
    <p className="signin-secure"><ShieldCheck aria-hidden="true"/><span>{t.secure}</span></p>
  </>
}

function LdapStep({ t, shared, provider, busy, error, onSubmit, onBack }: {
  t: Copy; shared: SharedCopy; provider: SignInProvider; busy: boolean; error: string | null; onSubmit: (u: string, p: string) => void; onBack: () => void
}) {
  const [username, setUsername] = useState(''), [password, setPassword] = useState('')
  return <>
    <StepHeading lead={t.ldapWith.replace('{{name}}', provider.displayName)}>{t.title}</StepHeading>
    <div aria-live="assertive">{error && <p role="alert" className="signin-alert" data-testid="signin-error">{error}</p>}</div>
    <form className="identity-form" noValidate onSubmit={e => { e.preventDefault(); if (!busy) onSubmit(username.trim(), password) }}>
      <div className="identity-field">
        <label htmlFor="signin-ldap-user">{t.username}</label>
        <input id="signin-ldap-user" autoComplete="username" value={username} onChange={e => setUsername(e.target.value)} maxLength={256} required spellCheck={false} autoCapitalize="none"/>
      </div>
      <PasswordField id="signin-ldap-password" label={t.password} value={password} onValueChange={setPassword} shared={shared} autoComplete="current-password" required/>
      <Button type="submit" size="lg" className="signin-button" disabled={busy || !username.trim() || !password}>{busy ? t.submitting : t.submit}</Button>
      <Button type="button" variant="ghost" onClick={onBack}><ArrowLeft aria-hidden="true"/>{t.back}</Button>
    </form>
  </>
}

const RESEND_SECONDS = 60
function MfaStep({ t, shared, methods, busy, run, error, setError, onNext, onRestart }: {
  t: Copy; shared: SharedCopy; methods: MfaMethod[]; busy: boolean; run: RunFn; error: string | null; setError: (v: string | null) => void
  onNext: (n: Awaited<ReturnType<typeof signInApi.verify>>) => void; onRestart: () => void
}) {
  const primary = methods.filter(m => m !== 'RecoveryCode')
  const [method, setMethod] = useState<MfaMethod>(primary[0] ?? 'RecoveryCode')
  const [code, setCode] = useState(''), [sent, setSent] = useState(false), [cooldown, setCooldown] = useState(0)
  const input = useRef<HTMLInputElement>(null)
  useEffect(() => {
    if (cooldown <= 0) return
    const timer = setTimeout(() => setCooldown(s => s - 1), 1000)
    return () => clearTimeout(timer)
  }, [cooldown])
  const choose = (m: MfaMethod) => { setMethod(m); setCode(''); setError(null); setTimeout(() => input.current?.focus(), 0) }
  const fail = (e: unknown) => {
    if (e instanceof ApiError && e.status === 401 && e.code !== 'mfa_failed') onRestart()
    else if (e instanceof ApiError && e.status === 429) setError(t.locked)
    else if (e instanceof ApiError && e.status !== 0) setError(t.mfaFailed)
    else setError(shared.network)
  }
  const send = () => void run(async signal => { await signInApi.emailCode(signal); setSent(true); setCooldown(RESEND_SECONDS) }, fail)
  const label = method === 'Totp' ? t.totpLabel : method === 'EmailOtp' ? t.emailLabel : t.recoveryLabel
  const numeric = method !== 'RecoveryCode'
  return <>
    <StepHeading lead={t.mfaLead}>{t.mfaTitle}</StepHeading>
    <div aria-live="assertive">{error && <p role="alert" className="signin-alert" data-testid="signin-error">{error}</p>}</div>
    {primary.length > 1 && <div role="radiogroup" aria-label={t.useOther} className="signin-methods">
      {primary.map(m => <Button key={m} type="button" role="radio" aria-checked={method === m} variant={method === m ? 'default' : 'outline'} onClick={() => choose(m)}>
        {(t as Record<string, string>)[`method_${m}`]}</Button>)}
    </div>}
    {method === 'EmailOtp' && <div className="identity-actions">
      <Button type="button" variant="outline" disabled={busy || cooldown > 0} onClick={send}>{sent ? t.resend : t.sendCode}</Button>
      {cooldown > 0 && <small className="identity-hint" aria-live="polite">{t.resendIn.replace('{{seconds}}', String(cooldown))}</small>}
    </div>}
    {method === 'EmailOtp' && sent && <p role="status" className="identity-note">{t.codeSent}</p>}
    <form className="identity-form" noValidate onSubmit={e => {
      e.preventDefault()
      if (busy || !code.trim()) return
      void run(async signal => onNext(await signInApi.verify(method, code.replace(/\s+/g, ''), signal)), fail)
    }}>
      <div className="identity-field">
        <label htmlFor="signin-mfa-code">{label}</label>
        <input ref={input} id="signin-mfa-code" name="code" value={code} onChange={e => setCode(e.target.value)} autoComplete="one-time-code"
          inputMode={numeric ? 'numeric' : 'text'} pattern={numeric ? '[0-9 ]*' : undefined} maxLength={numeric ? 8 : 32} required spellCheck={false} autoCapitalize="none"/>
      </div>
      <Button type="submit" size="lg" className="signin-button" disabled={busy || !code.trim()}>{busy ? t.verifying : t.verify}</Button>
    </form>
    <div className="identity-actions">
      {method !== 'RecoveryCode' && methods.includes('RecoveryCode') && <Button type="button" variant="link" onClick={() => choose('RecoveryCode')}>{t.useRecovery}</Button>}
      {method === 'RecoveryCode' && primary.length > 0 && <Button type="button" variant="link" onClick={() => choose(primary[0])}>{t.useOther}</Button>}
      <Button type="button" variant="ghost" onClick={onRestart}><ArrowLeft aria-hidden="true"/>{t.backToSignIn}</Button>
    </div>
  </>
}

function ChangePasswordStep({ t, shared, busy, run, error, setError, onChanged }: {
  t: Copy; shared: SharedCopy; busy: boolean; run: RunFn; error: string | null; setError: (v: string | null) => void; onChanged: () => Promise<void>
}) {
  const [current, setCurrent] = useState(''), [next, setNext] = useState(''), [confirm, setConfirm] = useState('')
  const [refused, setRefused] = useState<string[]>([])
  const mismatch = confirm !== '' && next !== confirm
  return <>
    <StepHeading lead={t.changeLead}>{t.changeTitle}</StepHeading>
    <div aria-live="assertive">{error && <p role="alert" className="signin-alert" data-testid="signin-error">{error}</p>}</div>
    <form className="identity-form" noValidate onSubmit={e => {
      e.preventDefault()
      if (busy || !current || !next || next !== confirm) return
      setRefused([])
      void run(async signal => { await signInApi.changePassword(current, next, signal); await onChanged() }, e2 => {
        const lines = passwordProblemLines(e2, shared, defaultPasswordRules)
        if (lines.length) { setRefused(lines); setError(null) }
        else if (e2 instanceof ApiError && (e2.code === 'current_password_invalid' || e2.code === 'sign_in_failed')) setError(t.currentWrong)
        else setError(e2 instanceof ApiError && e2.status !== 0 ? t.error_generic : shared.network)
      })
    }}>
      <PasswordField id="signin-current" label={t.current} value={current} onValueChange={setCurrent} shared={shared} autoComplete="current-password" required/>
      <PasswordField id="signin-new" label={t.newPassword} value={next} onValueChange={setNext} shared={shared} autoComplete="new-password" required/>
      <PasswordField id="signin-confirm" label={t.confirm} value={confirm} onValueChange={setConfirm} shared={shared} autoComplete="new-password" required
        aria-invalid={mismatch || undefined}/>
      {mismatch && <p role="alert" className="identity-alert">{t.mismatch}</p>}
      <PasswordChecklist value={next} rules={defaultPasswordRules} shared={shared} refused={refused}/>
      <Button type="submit" size="lg" className="signin-button" disabled={busy || !current || !next || next !== confirm}>{t.change}</Button>
    </form>
  </>
}

function ForgotStep({ t, login, setLogin, organization, busy, run, onSent, onBack }: {
  t: Copy; login: string; setLogin: (v: string) => void; organization: string; busy: boolean; run: RunFn; onSent: () => void; onBack: () => void
}) {
  return <>
    <StepHeading lead={t.forgotLead}>{t.forgotTitle}</StepHeading>
    <form className="identity-form" noValidate onSubmit={e => {
      e.preventDefault()
      if (busy || !login.trim()) return
      // Always the same confirmation: the answer never tells whether an account exists (refusals included).
      void run(async signal => { await signInApi.forgot(login.trim(), organization, signal); onSent() }, () => onSent())
    }}>
      <div className="identity-field">
        <label htmlFor="signin-forgot-login">{t.email}</label>
        <input id="signin-forgot-login" type="email" inputMode="email" autoComplete="username" value={login} onChange={e => setLogin(e.target.value)} maxLength={254} required/>
      </div>
      <Button type="submit" size="lg" className="signin-button" disabled={busy || !login.trim()}>{t.sendLink}</Button>
      <Button type="button" variant="ghost" onClick={onBack}><ArrowLeft aria-hidden="true"/>{t.backToSignIn}</Button>
    </form>
  </>
}
