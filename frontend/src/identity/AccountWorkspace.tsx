import { useCallback, useEffect, useMemo, useRef, useState, type ChangeEvent, type ReactNode } from 'react'
import { Button } from '../components/ui/button'
import { Badge } from '../components/ui/badge'
import { DateTimeText } from '../components/DateTimeText'
import { ConfirmAction } from '../components/patterns/DefinitionGrid'
import { localizedCopy, localizedText } from '../i18n/messages'
import { isLocale, locales, nativeLocaleNames, useAppLanguage, type Locale } from '../i18n'
import { ApiError } from '../product/api'
import { EnterpriseChrome } from '../product/EnterpriseChrome'
import { EnterprisePageHeader } from '../product/EnterprisePatterns'
import { navigateTo } from '../product/app-navigation'
import { NoticePreferences } from '../product/NoticePreferences'
import { DevicesAndApp } from '../product/PushDevices'
import { mobileCopy } from '../product/MobileInbox'
import { dueNoticeCopy } from '../product/due-notice-shared'
import { useOnline } from '../product/UatWorkspace'
import { accountApi, accountNavigation, avatarProblem, type AccountProfile, type AccountSecurity, type AccountSession, type ExternalLogin, type SignInProvider } from './account-api'
import { readIdentitySession, type IdentitySession } from './identity-http'
import { PasswordChecklist, PasswordField, identitySharedCopy, passwordProblemLines, problemMessage, word, type SharedCopy } from './identity-ui'
import { RecoveryCodes, TotpEnrollment } from './TotpEnrollment'

// IDENTITY-LOCAL-01 WP-E "Hesabım" (/app/account): the signed-in user's profile, security, sessions and linked sign-in
// accounts (§7 preferences and sessions; IDN-03/05/07/09). The server decides everything; the page never stores a password,
// code, TOTP secret or recovery code outside component state. Security policy is shown, never edited here.
export const accountCopy = localizedCopy('IdentityAccount_tsx_copy')
type Copy = (typeof accountCopy)[Locale]
export const accountTabs = ['profile', 'security', 'sessions', 'linked', 'notices', 'devices'] as const
export type AccountTab = typeof accountTabs[number]
const base = '/app/account'

export function readAccountTab(href: string): AccountTab {
  const tab = new URL(href, 'http://local').searchParams.get('tab')
  return (accountTabs as readonly string[]).includes(tab ?? '') ? tab as AccountTab : 'profile'
}

type Load<T> = { state: 'loading' } | { state: 'ready'; data: T } | { state: 'error'; error: unknown }
function useLoad<T>(load: (signal: AbortSignal) => Promise<T>, key: number): [Load<T>, (data: T) => void] {
  const [value, setValue] = useState<Load<T>>({ state: 'loading' })
  useEffect(() => {
    const c = new AbortController()
    ;(async () => {
      await Promise.resolve()
      if (c.signal.aborted) return
      setValue({ state: 'loading' })
      try { const data = await load(c.signal); if (!c.signal.aborted) setValue({ state: 'ready', data }) }
      catch (error) { if (!c.signal.aborted) setValue({ state: 'error', error }) }
    })()
    return () => c.abort()
  }, [load, key])
  return [value, useCallback((data: T) => setValue({ state: 'ready', data }), [])]
}

function LoadFailure({ error, shared, retry }: { error: unknown; shared: SharedCopy; retry: () => void }) {
  const forbidden = error instanceof ApiError && (error.status === 403 || error.status === 401)
  return <div role="alert" data-state={forbidden ? 'forbidden' : 'error'} className="identity-section">
    <p className="identity-alert">{problemMessage(error, shared)}</p>
    {!forbidden && <div className="identity-actions"><Button type="button" variant="outline" onClick={retry}>{shared.retry}</Button></div>}
  </div>
}

/** Runs one command at a time with a timeout; returns the error (or null) so the caller shows its own sentence. */
function useCommand() {
  const [busy, setBusy] = useState(false), lock = useRef(false)
  const run = useCallback(async (action: (signal: AbortSignal) => Promise<unknown>): Promise<{ ok: true; value: unknown } | { ok: false; error: unknown }> => {
    if (lock.current) return { ok: false, error: new ApiError(0, 'busy') }
    lock.current = true; setBusy(true)
    const c = new AbortController(), timer = setTimeout(() => c.abort(), 15000)
    try { return { ok: true, value: await action(c.signal) } } catch (error) { return { ok: false, error } } finally { clearTimeout(timer); lock.current = false; setBusy(false) }
  }, [])
  return { run, busy }
}

type Notice = { tone: 'success' | 'error'; text: string; lines?: string[] } | null
function NoticeLine({ notice }: { notice: Notice }) {
  if (!notice) return null
  return <div role={notice.tone === 'error' ? 'alert' : 'status'} className={notice.tone === 'error' ? 'identity-alert' : 'identity-success'} data-notice={notice.tone}>
    <p style={{ margin: 0 }}>{notice.text}</p>
    {notice.lines && notice.lines.length > 0 && <ul>{notice.lines.map(l => <li key={l}>{l}</li>)}</ul>}
  </div>
}

export function AccountWorkspace() {
  const [lang, setLanguage] = useAppLanguage(), t = accountCopy[lang], shared = identitySharedCopy[lang]
  const title = localizedText(lang, 'pairs.m_1d0c1a0000000001')
  const [user, setUser] = useState<IdentitySession | null>(null)
  // Return from linking an external account: ?external=linked or ?error=<code>. Read once, then removed from the address.
  const [linkNotice] = useState<Notice>(() => {
    const p = new URL(window.location.href).searchParams, error = p.get('error'), external = p.get('external')
    if (!error && !external) return null
    if (error) return { tone: 'error', text: word(t, 'error_' + error) ?? t.error_external_failed }
    return external === 'linked' ? { tone: 'success', text: t.linkedDone } : null
  })
  const [tab, setTab] = useState<AccountTab>(() => linkNotice ? 'linked' : readAccountTab(window.location.href))
  const [initialTab] = useState(tab)
  useEffect(() => {
    const url = new URL(window.location.href)
    if (url.searchParams.has('external') || url.searchParams.has('error'))
      history.replaceState(null, '', initialTab === 'profile' ? base : `${base}?tab=${initialTab}`)
  }, [initialTab])
  useEffect(() => { document.title = `POSEIDON · ${title}` }, [title])
  useEffect(() => {
    const c = new AbortController()
    readIdentitySession(c.signal).then(s => { if (!c.signal.aborted) setUser(s) }).catch(() => { /* The chrome shows its own state. */ })
    return () => c.abort()
  }, [])
  const choose = (next: AccountTab) => {
    setTab(next)
    history.replaceState(null, '', next === 'profile' ? base : `${base}?tab=${next}`)
    document.getElementById('account-main')?.focus()
  }
  const tabLabel: Record<AccountTab, string> = { profile: t.tabProfile, security: t.tabSecurity, sessions: t.tabSessions, linked: t.tabLinked, notices: dueNoticeCopy(lang).preferencesTitle, devices: mobileCopy[lang].devicesTab }
  // DESIGN-02 (no in-page tab rows): the account's parts are sub-pages with their own addresses, listed under this screen in
  // the sidebar; the open one is the last breadcrumb and the heading of the section below.
  const views = accountTabs.map(k => ({ key: k, label: tabLabel[k], href: k === 'profile' ? base : `${base}?tab=${k}`, current: tab === k }))
  const move = (href: string) => { if (/^\/app\/account(?:\?|$)/.test(href)) choose(readAccountTab(href)); else navigateTo(href) }
  return <div className="product-shell enterprise-shell account-workspace">
    <EnterpriseChrome session={user} language={lang} onLanguageChange={setLanguage} onNavigate={move} title={title} mainId="account-main" localViews={views} record={tab === 'profile' ? null : tabLabel[tab]}/>
    <main id="account-main" tabIndex={-1} data-testid="account">
      <EnterprisePageHeader eyebrow={t.eyebrow} title={title} description={t.intro}/>
      <section className="erp-section-card identity-admin-section" id={`account-panel-${tab}`} aria-labelledby={`account-heading-${tab}`} data-tab={tab}>
        <h2 id={`account-heading-${tab}`}>{tabLabel[tab]}</h2>
        {tab === 'profile' && <ProfileTab t={t} shared={shared} language={lang} setLanguage={setLanguage}/>}
        {tab === 'security' && <SecurityTab t={t} shared={shared} language={lang}/>}
        {tab === 'sessions' && <SessionsTab t={t} shared={shared} language={lang}/>}
        {tab === 'notices' && <NoticePreferences language={lang}/>}
        {tab === 'devices' && <DevicesAndApp language={lang}/>}
        {tab === 'linked' && <LinkedTab t={t} shared={shared} language={lang} initial={linkNotice}/>}
      </section>
    </main>
  </div>
}

const fallbackZones = ['UTC', 'Europe/Istanbul', 'Europe/London', 'Europe/Berlin', 'Europe/Athens', 'Asia/Dubai', 'Asia/Singapore', 'Asia/Kolkata', 'America/New_York', 'America/Houston']
export function timeZones(): string[] {
  try {
    const list = (Intl as unknown as { supportedValuesOf?: (key: string) => string[] }).supportedValuesOf?.('timeZone')
    if (list && list.length > 0) return list.includes('UTC') ? list : ['UTC', ...list]
  } catch { /* Older runtime: the short list below. */ }
  return fallbackZones
}

function ProfileTab({ t, shared, language, setLanguage }: { t: Copy; shared: SharedCopy; language: Locale; setLanguage: (l: Locale) => void }) {
  const [key, setKey] = useState(0)
  const [load, setProfile] = useLoad(accountApi.profile, key)
  const offline = useOnline(), cmd = useCommand()
  const [edit, setEdit] = useState<{ version: number | null; displayName: string; language: string; timeZone: string } | null>(null)
  const [notice, setNotice] = useState<Notice>(null), [conflict, setConflict] = useState(false)
  const [avatarVersion, setAvatarVersion] = useState(() => Date.now())
  const [preview, setPreview] = useState<{ file: File; url: string } | null>(null)
  const zones = useMemo(() => timeZones(), [])
  const profile = load.state === 'ready' ? load.data : null
  // The form follows each loaded profile version: edits of an older version are dropped when a newer one arrives.
  const form = !profile ? null : edit && edit.version === profile.version ? edit : { version: profile.version, displayName: profile.displayName,
    language: profile.language && isLocale(profile.language) ? profile.language : language, timeZone: profile.timeZone ?? Intl.DateTimeFormat().resolvedOptions().timeZone ?? 'UTC' }
  const setForm = setEdit
  useEffect(() => () => { if (preview) URL.revokeObjectURL(preview.url) }, [preview])
  if (load.state === 'loading') return <p role="status">{shared.loading}</p>
  if (load.state === 'error') return <LoadFailure error={load.error} shared={shared} retry={() => setKey(k => k + 1)}/>
  if (!form || !profile) return <p role="status">{shared.loading}</p>
  const reload = () => { setConflict(false); setNotice(null); setKey(k => k + 1) }
  const save = async () => {
    if (!form.displayName.trim()) { setNotice({ tone: 'error', text: t.displayNameRequired }); return }
    setNotice(null); setConflict(false)
    const result = await cmd.run(signal => accountApi.saveProfile({ displayName: form.displayName.trim(), language: form.language, timeZone: form.timeZone,
      expectedVersion: profile.version }, signal))
    if (result.ok) {
      setProfile(result.value as AccountProfile)
      // The chosen language applies to this screen at once.
      const next = isLocale(form.language) ? form.language : language
      if (next !== language) setLanguage(next)
      setNotice({ tone: 'success', text: identitySharedCopy[next].saved })
    } else if (result.error instanceof ApiError && (result.error.status === 409 || result.error.status === 412)) setConflict(true)
    else setNotice({ tone: 'error', text: problemMessage(result.error, shared, t) })
  }
  const pick = (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0]
    e.target.value = ''
    if (!file) return
    const problem = avatarProblem(file)
    if (problem) { setNotice({ tone: 'error', text: t[problem] }); return }
    setNotice(null)
    setPreview({ file, url: URL.createObjectURL(file) })
  }
  const upload = async () => {
    if (!preview) return
    const result = await cmd.run(signal => accountApi.uploadAvatar(preview.file, signal))
    if (result.ok) { setPreview(null); setAvatarVersion(Date.now()); setProfile({ ...profile, avatar: true }); setNotice({ tone: 'success', text: t.avatarSaved }) }
    else setNotice({ tone: 'error', text: problemMessage(result.error, shared, t) })
  }
  const remove = async () => {
    const result = await cmd.run(signal => accountApi.removeAvatar(signal))
    if (result.ok) { setAvatarVersion(Date.now()); setProfile({ ...profile, avatar: false }); setNotice({ tone: 'success', text: t.avatarRemoved }) }
    else setNotice({ tone: 'error', text: problemMessage(result.error, shared, t) })
  }
  const disabled = cmd.busy || offline
  return <div className="identity-section" data-testid="account-profile">
    {offline && <p role="status" className="identity-note">{shared.offline}</p>}
    <NoticeLine notice={notice}/>
    {conflict && <div role="alert" data-state="conflict" className="identity-alert"><p style={{ margin: 0 }}>{shared.conflict}</p>
      <Button type="button" variant="outline" onClick={reload}>{shared.reload}</Button></div>}
    <h2>{t.avatarTitle}</h2>
    <div className="identity-actions" style={{ alignItems: 'center' }}>
      {preview ? <img src={preview.url} alt={t.avatarPreview} width={72} height={72} style={{ borderRadius: '50%', objectFit: 'cover' }}/>
        : profile.avatar ? <img src={accountApi.avatarSrc(avatarVersion)} alt={t.avatarCurrent} width={72} height={72} style={{ borderRadius: '50%', objectFit: 'cover' }}/>
        : <span aria-hidden="true" style={{ display: 'inline-grid', placeItems: 'center', inlineSize: 72, blockSize: 72, borderRadius: '50%', background: 'var(--muted)', fontWeight: 600 }}>
            {(profile.displayName || '?').slice(0, 2).toLocaleUpperCase(language)}</span>}
      <div className="identity-field">
        <label htmlFor="account-avatar">{t.avatarChoose}</label>
        <input id="account-avatar" type="file" accept="image/png,image/jpeg,image/webp" onChange={pick} disabled={disabled} aria-describedby="account-avatar-hint"/>
        <small id="account-avatar-hint" className="identity-hint">{t.avatarHint}</small>
      </div>
    </div>
    <div className="identity-actions">
      {preview && <><Button type="button" disabled={disabled} onClick={() => void upload()}>{t.avatarUpload}</Button>
        <Button type="button" variant="outline" disabled={cmd.busy} onClick={() => setPreview(null)}>{shared.cancel}</Button></>}
      {!preview && profile.avatar && <Button type="button" variant="outline" disabled={disabled} onClick={() => void remove()}>{t.avatarRemove}</Button>}
    </div>
    <h2>{t.profileTitle}</h2>
    <form className="form-sheet identity-form" aria-label={t.profileTitle} onSubmit={e => { e.preventDefault(); void save() }}>
      <div className="form-grid"><div className="form-field identity-field"><label htmlFor="account-name">{t.displayName}</label>
        <input id="account-name" value={form.displayName} maxLength={200} autoComplete="name" onChange={e => setForm({ ...form, displayName: e.target.value })}/></div>
      <div className="form-field identity-field"><label htmlFor="account-language">{t.language}</label>
        <select id="account-language" value={form.language} onChange={e => setForm({ ...form, language: e.target.value })}>
          {locales.map(l => <option key={l} value={l} lang={l}>{nativeLocaleNames[l]}</option>)}</select>
        <small className="identity-hint">{t.languageHint}</small></div>
      <div className="form-field identity-field"><label htmlFor="account-zone">{t.timeZone}</label>
        <select id="account-zone" value={form.timeZone} onChange={e => setForm({ ...form, timeZone: e.target.value })}>
          {(zones.includes(form.timeZone) ? zones : [form.timeZone, ...zones]).map(z => <option key={z} value={z}>{z}</option>)}</select></div></div>
      <div className="identity-actions"><Button type="submit" disabled={disabled}>{cmd.busy ? shared.saving : shared.save}</Button></div>
    </form>
    <h2>{t.orgTitle}</h2>
    <p className="identity-hint">{t.orgHint}</p>
    <dl className="user-admin-facts">
      <dt>{t.loginEmail}</dt><dd>{profile.loginEmailMasked ? <bdi dir="ltr">{profile.loginEmailMasked}</bdi> : t.notSet}</dd>
      <dt>{t.position}</dt><dd>{profile.position?.label ?? t.notSet}</dd>
      <dt>{t.jobTitle}</dt><dd>{profile.jobTitle?.label ?? t.notSet}</dd>
      <dt>{t.company}</dt><dd>{profile.company?.label ?? t.notSet}</dd>
    </dl>
  </div>
}

const mfaModes = ['Off', 'Optional', 'Required', 'RequiredForAdmins'] as const
function mfaHint(t: Copy, mode: string) { return (mfaModes as readonly string[]).includes(mode) ? word(t, 'mfaMode_' + mode)! : t.mfaMode_Unknown }

function SecurityTab({ t, shared, language }: { t: Copy; shared: SharedCopy; language: Locale }) {
  const [key, setKey] = useState(0)
  const [load] = useLoad(accountApi.security, key)
  const offline = useOnline(), cmd = useCommand()
  const [notice, setNotice] = useState<Notice>(null)
  const [pw, setPw] = useState({ current: '', next: '', confirm: '' }), [refused, setRefused] = useState<string[]>([])
  const [mode, setMode] = useState<'' | 'enroll' | 'disable' | 'regenerate' | 'emailoff'>(''), [confirmPassword, setConfirmPassword] = useState('')
  const [codes, setCodes] = useState<string[] | null>(null)
  if (load.state === 'loading') return <p role="status">{shared.loading}</p>
  if (load.state === 'error') return <LoadFailure error={load.error} shared={shared} retry={() => setKey(k => k + 1)}/>
  const s: AccountSecurity = load.data, rules = s.policy
  const refresh = () => setKey(k => k + 1)
  const disabled = cmd.busy || offline
  const changePassword = async () => {
    setNotice(null); setRefused([])
    if (pw.next !== pw.confirm) { setNotice({ tone: 'error', text: t.passwordMismatch }); return }
    if (!pw.next) { setNotice({ tone: 'error', text: shared.password_required }); return }
    const result = await cmd.run(signal => accountApi.changePassword(pw.current, pw.next, signal))
    if (result.ok) { setPw({ current: '', next: '', confirm: '' }); setNotice({ tone: 'success', text: t.passwordChanged }); refresh(); return }
    const lines = passwordProblemLines(result.error, shared, rules)
    if (lines.length) { setRefused(lines); setNotice({ tone: 'error', text: shared.password_other }) }
    else setNotice({ tone: 'error', text: problemMessage(result.error, shared, t) })
  }
  const simple = async (action: (signal: AbortSignal) => Promise<unknown>, done: string) => {
    setNotice(null)
    const result = await cmd.run(action)
    if (result.ok) { setNotice({ tone: 'success', text: done }); refresh() } else setNotice({ tone: 'error', text: problemMessage(result.error, shared, t) })
  }
  const withPassword = async () => {
    if (!confirmPassword) { setNotice({ tone: 'error', text: shared.password_required }); return }
    setNotice(null)
    if (mode === 'disable') {
      const result = await cmd.run(signal => accountApi.totpDisable(confirmPassword, signal))
      setConfirmPassword('')
      if (result.ok) { setMode(''); setNotice({ tone: 'success', text: t.totpDisabled }); refresh() } else setNotice({ tone: 'error', text: problemMessage(result.error, shared, t) })
    } else if (mode === 'emailoff') {
      const result = await cmd.run(signal => accountApi.emailOtp(false, signal, confirmPassword))
      setConfirmPassword('')
      if (result.ok) { setMode(''); setNotice({ tone: 'success', text: t.emailOtpOff }); refresh() } else setNotice({ tone: 'error', text: problemMessage(result.error, shared, t) })
    } else if (mode === 'regenerate') {
      const result = await cmd.run(signal => accountApi.regenerateRecoveryCodes(confirmPassword, signal))
      setConfirmPassword('')
      if (result.ok) { setMode(''); setCodes(result.value as string[]) } else setNotice({ tone: 'error', text: problemMessage(result.error, shared, t) })
    }
  }
  if (mode === 'enroll') return <TotpEnrollment language={language} onCancel={() => setMode('')} onDone={() => { setMode(''); setNotice({ tone: 'success', text: t.totpEnabled }); refresh() }}/>
  if (codes) return <RecoveryCodes codes={codes} language={language} onDone={() => { setCodes(null); refresh() }}/>
  return <div data-testid="account-security">
    {offline && <p role="status" className="identity-note">{shared.offline}</p>}
    <NoticeLine notice={notice}/>
    <section className="identity-section" aria-labelledby="sec-password">
      <h2 id="sec-password">{t.passwordTitle}</h2>
      <p className="identity-hint">{s.passwordChangedAt ? <>{t.passwordChangedAt} <DateTimeText value={s.passwordChangedAt} language={language}/></> : s.passwordSet ? t.passwordSet : t.passwordNotSet}</p>
      <form className="form-sheet identity-form" aria-label={t.passwordTitle} onSubmit={e => { e.preventDefault(); void changePassword() }}>
        {s.passwordSet && <PasswordField label={t.currentPasswordLabel} value={pw.current} onValueChange={v => setPw({ ...pw, current: v })} shared={shared} autoComplete="current-password"/>}
        <div className="form-grid"><PasswordField label={t.newPasswordLabel} value={pw.next} onValueChange={v => { setPw({ ...pw, next: v }); setRefused([]) }} shared={shared} autoComplete="new-password"/>
        <PasswordField label={t.confirmPasswordLabel} value={pw.confirm} onValueChange={v => setPw({ ...pw, confirm: v })} shared={shared} autoComplete="new-password"/></div>
        <PasswordChecklist value={pw.next} rules={rules} shared={shared} refused={refused}/>
        <div className="identity-actions"><Button type="submit" disabled={disabled}>{t.changePasswordAction}</Button></div>
      </form>
    </section>
    <section className="identity-section" aria-labelledby="sec-email">
      <h2 id="sec-email">{t.emailTitle}</h2>
      <p>{s.emailVerified ? <Badge tone="success">{t.emailVerified}</Badge> : <Badge tone="warning">{t.emailNotVerified}</Badge>}</p>
      {!s.emailVerified && <><p className="identity-hint">{t.emailVerifyHint}</p>
        <div className="identity-actions"><Button type="button" variant="outline" disabled={disabled} onClick={() => void simple(accountApi.resendVerification, t.emailSent)}>{t.emailResend}</Button></div></>}
    </section>
    <section className="identity-section" aria-labelledby="sec-mfa">
      <h2 id="sec-mfa">{t.mfaTitle}</h2>
      <p className="identity-note" data-mode={rules.mfaMode}>{mfaHint(t, rules.mfaMode)}</p>
      <h3>{t.totpTitle}</h3>
      <p>{s.totpEnabled ? <Badge tone="success">{t.on}</Badge> : <Badge tone="neutral">{t.off}</Badge>} <span className="identity-hint">{t.totpHint}</span></p>
      {!rules.allowTotp && !s.totpEnabled && <p className="identity-hint">{t.totpNotAllowed}</p>}
      <div className="identity-actions">
        {!s.totpEnabled && rules.allowTotp && <Button type="button" disabled={disabled} onClick={() => setMode('enroll')}>{t.totpSetup}</Button>}
        {s.totpEnabled && <Button type="button" variant="outline" disabled={disabled} onClick={() => { setMode('disable'); setConfirmPassword('') }}>{t.totpDisable}</Button>}
      </div>
      <h3>{t.emailOtpTitle}</h3>
      <p>{s.emailOtpEnabled ? <Badge tone="success">{t.on}</Badge> : <Badge tone="neutral">{t.off}</Badge>} <span className="identity-hint">{t.emailOtpHint}</span></p>
      {(rules.allowEmailOtp || s.emailOtpEnabled) && <div className="identity-actions">
        <Button type="button" variant="outline" disabled={disabled || !s.emailOtpEnabled && !s.emailVerified}
          onClick={() => s.emailOtpEnabled && s.passwordSet ? (setMode('emailoff'), setConfirmPassword(''))
            : void simple(signal => accountApi.emailOtp(!s.emailOtpEnabled, signal), s.emailOtpEnabled ? t.emailOtpOff : t.emailOtpOn)}>
          {s.emailOtpEnabled ? t.emailOtpDisable : t.emailOtpEnable}</Button></div>}
      {!s.emailOtpEnabled && !s.emailVerified && rules.allowEmailOtp && <p className="identity-hint">{t.emailOtpNeedsVerified}</p>}
      <h3>{t.recoveryTitle}</h3>
      <p className="identity-hint">{t.recoveryRemaining.replace('{{count}}', String(s.recoveryCodesRemaining))}</p>
      {(s.totpEnabled || s.emailOtpEnabled) && <div className="identity-actions">
        <Button type="button" variant="outline" disabled={disabled} onClick={() => { setMode('regenerate'); setConfirmPassword('') }}>{t.recoveryRegenerate}</Button></div>}
      {(mode === 'disable' || mode === 'regenerate' || mode === 'emailoff') && <form className="form-sheet identity-form"
        aria-label={mode === 'disable' ? t.totpDisable : mode === 'emailoff' ? t.emailOtpDisable : t.recoveryRegenerate}
        onSubmit={e => { e.preventDefault(); void withPassword() }}>
        {mode !== 'emailoff' && <p className="identity-note">{mode === 'disable' ? t.totpDisableNote : t.recoveryRegenerateNote}</p>}
        <div className="form-grid"><PasswordField label={t.currentPasswordLabel} value={confirmPassword} onValueChange={setConfirmPassword} shared={shared} autoComplete="current-password"/></div>
        <div className="identity-actions"><Button type="button" variant="outline" disabled={cmd.busy} onClick={() => { setMode(''); setConfirmPassword('') }}>{shared.cancel}</Button>
          <Button type="submit" variant={mode === 'regenerate' ? 'default' : 'destructive'} disabled={disabled}>
            {mode === 'disable' ? t.totpDisable : mode === 'emailoff' ? t.emailOtpDisable : t.recoveryRegenerate}</Button></div>
      </form>}
    </section>
  </div>
}

function SessionsTab({ t, shared, language }: { t: Copy; shared: SharedCopy; language: Locale }) {
  const [key, setKey] = useState(0)
  const [load] = useLoad(accountApi.sessions, key)
  const offline = useOnline(), cmd = useCommand()
  const [notice, setNotice] = useState<Notice>(null)
  if (load.state === 'loading') return <p role="status">{shared.loading}</p>
  if (load.state === 'error') return <LoadFailure error={load.error} shared={shared} retry={() => setKey(k => k + 1)}/>
  const sessions: AccountSession[] = load.data
  const act = async (action: (signal: AbortSignal) => Promise<unknown>, done: string) => {
    setNotice(null)
    const result = await cmd.run(action)
    if (result.ok) { setNotice({ tone: 'success', text: done }); setKey(k => k + 1) } else setNotice({ tone: 'error', text: problemMessage(result.error, shared, t) })
  }
  const disabled = cmd.busy || offline
  const others = sessions.filter(s => !s.current).length
  return <div className="identity-section" data-testid="account-sessions">
    <h2>{t.sessionsTitle}</h2>
    <p className="identity-hint">{t.sessionsHint}</p>
    {offline && <p role="status" className="identity-note">{shared.offline}</p>}
    <NoticeLine notice={notice}/>
    {sessions.length === 0 ? <p>{shared.empty}</p> : <table className="identity-table">
      <thead><tr><th scope="col">{t.sessionClient}</th><th scope="col">{t.sessionMethod}</th><th scope="col">{t.sessionCreated}</th><th scope="col">{t.sessionLastSeen}</th>
        <th scope="col">{t.sessionExpires}</th><th scope="col"><span className="sr-only">{t.sessionActions}</span></th></tr></thead>
      <tbody>{sessions.map(s => <tr key={s.id} data-current={s.current}>
        <th scope="row">{s.clientLabel ?? t.unknownClient} {s.current && <Badge tone="info">{t.currentSession}</Badge>} {s.impersonated && <Badge tone="warning">{t.impersonatedSession}</Badge>}</th>
        <td>{word(t, 'method_' + s.method) ?? s.method}{s.mfaMethod ? ` · ${word(t, 'mfa_' + s.mfaMethod) ?? s.mfaMethod}` : ''}</td>
        <td><DateTimeText value={s.createdAt} language={language}/></td>
        <td><DateTimeText value={s.lastSeenAt} language={language}/></td>
        <td><DateTimeText value={s.expiresAt} language={language}/></td>
        <td>{!s.current && <ConfirmAction label={t.revoke} title={t.revokeTitle} description={t.revokeBody} variant="outline" size="sm" disabled={disabled} language={language}
          onConfirm={() => void act(signal => accountApi.revokeSession(s.id, signal), t.revoked)}/>}</td>
      </tr>)}</tbody>
    </table>}
    {others > 0 && <div className="identity-actions"><ConfirmAction label={t.revokeOthers} title={t.revokeOthersTitle} description={t.revokeOthersBody} variant="destructive"
      disabled={disabled} language={language} onConfirm={() => void act(accountApi.revokeOtherSessions, t.revokedOthers)}/></div>}
  </div>
}

type LinkedData = { links: ExternalLogin[]; providers: SignInProvider[] }
const loadLinked = async (signal: AbortSignal): Promise<LinkedData> => {
  const [links, providers] = await Promise.all([accountApi.externalLogins(signal), accountApi.signInProviders(signal).catch(() => [] as SignInProvider[])])
  return { links, providers }
}

export function ProviderMark({ kind }: { kind: SignInProvider['kind'] }): ReactNode {
  if (kind === 'Google') return <svg aria-hidden="true" viewBox="0 0 18 18" width="18" height="18"><path style={{ fill: 'var(--brand-google-blue)' }} d="M17.64 9.2c0-.64-.06-1.25-.16-1.84H9v3.48h4.84a4.14 4.14 0 0 1-1.8 2.72v2.26h2.92c1.7-1.57 2.68-3.88 2.68-6.62z"/><path style={{ fill: 'var(--brand-google-green)' }} d="M9 18c2.43 0 4.47-.8 5.96-2.18l-2.92-2.26c-.8.54-1.84.86-3.04.86-2.34 0-4.33-1.58-5.04-3.7H.96v2.33A9 9 0 0 0 9 18z"/><path style={{ fill: 'var(--brand-google-yellow)' }} d="M3.96 10.72A5.4 5.4 0 0 1 3.68 9c0-.6.1-1.18.28-1.72V4.95H.96A9 9 0 0 0 0 9c0 1.45.35 2.83.96 4.05l3-2.33z"/><path style={{ fill: 'var(--brand-google-red)' }} d="M9 3.58c1.32 0 2.5.45 3.44 1.35l2.58-2.58A9 9 0 0 0 .96 4.95l3 2.33C4.67 5.16 6.66 3.58 9 3.58z"/></svg>
  if (kind === 'Microsoft') return <svg aria-hidden="true" viewBox="0 0 18 18" width="18" height="18"><path style={{ fill: 'var(--brand-microsoft-red)' }} d="M0 0h8.5v8.5H0z"/><path style={{ fill: 'var(--brand-microsoft-green)' }} d="M9.5 0H18v8.5H9.5z"/><path style={{ fill: 'var(--brand-microsoft-blue)' }} d="M0 9.5h8.5V18H0z"/><path style={{ fill: 'var(--brand-microsoft-yellow)' }} d="M9.5 9.5H18V18H9.5z"/></svg>
  return null
}

function LinkedTab({ t, shared, language, initial }: { t: Copy; shared: SharedCopy; language: Locale; initial: Notice }) {
  const [key, setKey] = useState(0)
  const [load] = useLoad(loadLinked, key)
  const offline = useOnline(), cmd = useCommand()
  const [notice, setNotice] = useState<Notice>(initial)
  const [ldap, setLdap] = useState<{ providerId: string; username: string; password: string } | null>(null)
  if (load.state === 'loading') return <p role="status">{shared.loading}</p>
  if (load.state === 'error') return <LoadFailure error={load.error} shared={shared} retry={() => setKey(k => k + 1)}/>
  const { links, providers } = load.data
  const disabled = cmd.busy || offline
  const linked = new Set(links.map(l => l.providerId))
  const start = async (p: SignInProvider) => {
    setNotice(null)
    if (p.kind === 'Ldap') { setLdap({ providerId: p.id, username: '', password: '' }); return }
    // The server returns the provider URL; success comes back to ?external=linked, a refusal to ?error=<code> (handled on load).
    const result = await cmd.run(signal => accountApi.startLink(p.id, signal))
    if (result.ok) accountNavigation.go(result.value as string)
    else setNotice({ tone: 'error', text: problemMessage(result.error, shared, t) })
  }
  const linkLdap = async () => {
    if (!ldap || !ldap.username.trim() || !ldap.password) { setNotice({ tone: 'error', text: t.ldapRequired }); return }
    const result = await cmd.run(signal => accountApi.linkLdap(ldap.providerId, ldap.username.trim(), ldap.password, signal))
    if (result.ok) { setLdap(null); setNotice({ tone: 'success', text: t.linkedDone }); setKey(k => k + 1) }
    else { setLdap({ ...ldap, password: '' }); setNotice({ tone: 'error', text: problemMessage(result.error, shared, t) }) }
  }
  const unlink = async (id: string) => {
    setNotice(null)
    const result = await cmd.run(signal => accountApi.unlink(id, signal))
    if (result.ok) { setNotice({ tone: 'success', text: t.unlinked }); setKey(k => k + 1) } else setNotice({ tone: 'error', text: problemMessage(result.error, shared, t) })
  }
  const available = providers.filter(p => !linked.has(p.id))
  return <div className="identity-section" data-testid="account-linked">
    <h2>{t.linkedTitle}</h2>
    <p className="identity-hint">{t.linkedHint}</p>
    {offline && <p role="status" className="identity-note">{shared.offline}</p>}
    <NoticeLine notice={notice}/>
    {links.length === 0 ? <p>{t.noLinks}</p> : <table className="identity-table">
      <thead><tr><th scope="col">{t.provider}</th><th scope="col">{t.linkedAt}</th><th scope="col">{t.lastUsed}</th><th scope="col"><span className="sr-only">{t.sessionActions}</span></th></tr></thead>
      <tbody>{links.map(l => <tr key={l.id}>
        <th scope="row"><span style={{ display: 'inline-flex', gap: 8, alignItems: 'center' }}><ProviderMark kind={l.kind}/>{l.displayName}</span></th>
        <td><DateTimeText value={l.linkedAt} language={language}/></td>
        <td><DateTimeText value={l.lastUsedAt} language={language} empty={shared.never}/></td>
        <td><ConfirmAction label={t.unlink} title={t.unlinkTitle} description={t.unlinkBody} variant="outline" size="sm" disabled={disabled} language={language}
          onConfirm={() => void unlink(l.id)}/></td>
      </tr>)}</tbody>
    </table>}
    {available.length > 0 && <><h3>{t.linkNew}</h3>
      <div className="identity-actions">{available.map(p => <Button key={p.id} type="button" variant="outline" disabled={disabled} onClick={() => void start(p)}>
        <ProviderMark kind={p.kind}/>{t.linkWith.replace('{{provider}}', p.displayName)}</Button>)}</div></>}
    {ldap && <form className="form-sheet identity-form" aria-label={t.ldapTitle} onSubmit={e => { e.preventDefault(); void linkLdap() }}>
      <h3>{t.ldapTitle}</h3>
      <div className="form-grid"><div className="form-field identity-field"><label htmlFor="ldap-username">{t.ldapUsername}</label>
        <input id="ldap-username" autoComplete="username" value={ldap.username} onChange={e => setLdap({ ...ldap, username: e.target.value })}/></div>
      <PasswordField label={t.ldapPasswordLabel} value={ldap.password} onValueChange={v => setLdap({ ...ldap, password: v })} shared={shared} autoComplete="current-password"/></div>
      <div className="identity-actions"><Button type="button" variant="outline" disabled={cmd.busy} onClick={() => setLdap(null)}>{shared.cancel}</Button>
        <Button type="submit" disabled={disabled}>{t.link}</Button></div>
    </form>}
  </div>
}
