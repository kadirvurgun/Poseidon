import { useCallback, useState, type ReactNode } from 'react'
import { Button } from '../components/ui/button'
import { Badge } from '../components/ui/badge'
import { DateTimeText } from '../components/DateTimeText'
import { ConfirmAction } from '../components/patterns/DefinitionGrid'
import type { Locale } from '../i18n'
import { talentApi } from '../product/hr-talent-api'
import { identityAdminApi, type AccountAccess, type AdminProfile, type Credential, type Ref } from './identity-admin-api'
import { CommandNotice, ReadState, identityAdminCopy, useCommand, useRead, type AdminCopy } from './admin/admin-shared'
import { LoginAsDialog } from './LoginAsDialog'
import { identitySharedCopy, word, type SharedCopy } from './identity-ui'

// IDENTITY-LOCAL-01 WP-E: the login, profile and access side of one account, shown in the member detail of
// /app/user-admin. Collapsed until opened, so the membership screen reads nothing extra until asked. Every action is a
// server command (identity.account.manage); the browser never sees a password, token or secret.
export function AccountIdentityPanel({ accountId, displayName, self, canManage, companies, language }: {
  accountId: string; displayName: string; self: boolean; canManage: boolean; companies: readonly { id: string; code: string; name: string }[]; language: Locale
}) {
  const t = identityAdminCopy[language]
  const [open, setOpen] = useState(false)
  return <section aria-label={t.panelTitle} className="identity-section" data-testid="account-identity-panel">
    <Button type="button" variant="outline" aria-expanded={open} onClick={() => setOpen(v => !v)}>{open ? t.panelHide : t.panelShow}</Button>
    {open && <PanelBody accountId={accountId} displayName={displayName} self={self} canManage={canManage} companies={companies} language={language} t={t}/>}
  </section>
}

function Block({ title, children }: { title: string; children: ReactNode }) {
  return <div className="identity-section"><h3>{title}</h3>{children}</div>
}

function PanelBody({ accountId, displayName, self, canManage, companies, language, t }: {
  accountId: string; displayName: string; self: boolean; canManage: boolean; companies: readonly { id: string; code: string; name: string }[]; language: Locale; t: AdminCopy
}) {
  const shared = identitySharedCopy[language]
  const credential = useRead(signal => identityAdminApi.credential(accountId, signal), [accountId])
  const sessions = useRead(signal => identityAdminApi.sessions(accountId, signal), [accountId])
  const profile = useRead(signal => identityAdminApi.profile(accountId, signal), [accountId])
  const access = useRead(signal => identityAdminApi.access(accountId, signal), [accountId])
  const links = useRead(signal => identityAdminApi.externalLogins(accountId, signal), [accountId])
  // The policy tells the Login-as maximum; a 403 (no policy permission) leaves the server default and its refusal.
  const policy = useRead(signal => identityAdminApi.policy(signal).catch(() => null), [])
  const cmd = useCommand()
  const [loginAs, setLoginAs] = useState(false)
  const reloadAll = useCallback(() => { credential.reload(); sessions.reload(); profile.reload(); links.reload() }, [credential, sessions, profile, links])
  const act = async (command: (signal: AbortSignal) => Promise<unknown>, done: string) => {
    if (await cmd.run(command, done) !== undefined) reloadAll()
  }
  const disabled = cmd.busy || !canManage
  return <>
    <CommandNotice state={cmd} language={language} t={t} onReload={reloadAll}/>
    {profile.value?.hasAvatar && <img className="identity-avatar" src={identityAdminApi.avatarUrl(accountId)} alt={t.avatarAlt} width={64} height={64}/>}
    <Block title={t.credentialTitle}>
      <ReadState loading={credential.loading} error={credential.error} language={language} onRetry={credential.reload}/>
      {credential.value && <CredentialView c={credential.value} t={t} shared={shared} language={language} canManage={canManage} self={self} disabled={disabled}
        act={act} accountId={accountId} onLoginAs={() => setLoginAs(true)}/>}
    </Block>
    {loginAs && <LoginAsDialog accountId={accountId} targetName={displayName} language={language} onClose={() => setLoginAs(false)}
      maxMinutes={policy.value?.effective.impersonationMaxMinutes ?? 30} enabled={policy.value ? policy.value.effective.impersonationEnabled : undefined}/>}
    <Block title={t.sessionsTitle}>
      <ReadState loading={sessions.loading} error={sessions.error} language={language} onRetry={sessions.reload}/>
      {sessions.value && (sessions.value.length === 0 ? <p data-state="empty">{t.sessionsEmpty}</p> : <table className="identity-table">
        <thead><tr><th scope="col">{t.sessionMethod}</th><th scope="col">{t.sessionClient}</th><th scope="col">{t.sessionStarted}</th><th scope="col">{t.sessionLastSeen}</th><th scope="col">{t.sessionExpires}</th></tr></thead>
        <tbody>{sessions.value.map(s => <tr key={s.id} data-session={s.id}>
          <td>{word(t, 'method_' + s.method) ?? s.method}{s.mfaMethod && <> · {word(t, 'method_' + s.mfaMethod) ?? s.mfaMethod}</>}{s.impersonation && <> <Badge tone="warning">{t.sessionImpersonated}</Badge></>}</td>
          <td>{s.clientLabel ?? '—'}</td><td><DateTimeText value={s.createdAt}/></td><td><DateTimeText value={s.lastSeenAt}/></td><td><DateTimeText value={s.expiresAt}/></td>
        </tr>)}</tbody></table>)}
      {canManage && sessions.value && sessions.value.length > 0 && <ConfirmAction variant="destructive" language={language} disabled={disabled} label={t.revokeAll}
        description={t.revokeAllConfirm} onConfirm={() => void act(signal => identityAdminApi.accountAction(accountId, 'sessions/revoke-all', signal), 'sessionsRevoked')}/>}
    </Block>
    <Block title={t.profileTitle}>
      <ReadState loading={profile.loading} error={profile.error} language={language} onRetry={profile.reload}/>
      {profile.value && <ProfileEditor key={`${profile.value.version}`} p={profile.value} t={t} shared={shared} canManage={canManage}
        companies={companies} disabled={disabled} save={body => act(signal => identityAdminApi.saveProfile(accountId, body, signal), 'saved')}/>}
    </Block>
    <Block title={t.accessTitle}>
      <ReadState loading={access.loading} error={access.error} language={language} onRetry={access.reload}/>
      {access.value && <AccessBySource a={access.value} t={t}/>}
    </Block>
    <Block title={t.linksTitle}>
      <ReadState loading={links.loading} error={links.error} language={language} onRetry={links.reload}/>
      {links.value && (links.value.length === 0 ? <p data-state="empty">{t.linksEmpty}</p> : <ul>{links.value.map(l => <li key={l.id} data-link={l.id}>
        <strong>{l.providerDisplayName}</strong> ({word(t, 'kind_' + l.providerKind) ?? l.providerKind}) · {t.linkedAt} <DateTimeText value={l.linkedAt}/>
        {l.lastUsedAt && <> · {t.lastUsed} <DateTimeText value={l.lastUsedAt}/></>}
        {canManage && <> <ConfirmAction size="sm" variant="destructive" language={language} disabled={disabled} label={t.unlink} description={t.unlinkConfirm}
          onConfirm={() => void act(signal => identityAdminApi.unlinkExternal(accountId, l.id, signal), 'unlinked')}/></>}
      </li>)}</ul>)}
    </Block>
    <p className="identity-hint">{t.delegationHint}</p>
  </>
}

function CredentialView({ c, t, shared, language, canManage, self, disabled, act, accountId, onLoginAs }: {
  c: Credential; t: AdminCopy; shared: SharedCopy; language: Locale; canManage: boolean; self: boolean; disabled: boolean
  act: (command: (signal: AbortSignal) => Promise<unknown>, done: string) => Promise<void>; accountId: string; onLoginAs: () => void
}) {
  const [email, setEmail] = useState('')
  const yes = (v: boolean) => v ? shared.yes : shared.no
  if (!c.exists) return <>
    <p data-state="no-login">{t.noLogin}</p>
    {canManage && <form className="form-sheet identity-form" onSubmit={e => { e.preventDefault(); if (email.trim()) void act(signal => identityAdminApi.createCredential(accountId, email.trim(), signal), 'loginCreated') }}>
      <div className="form-grid"><div className="form-field identity-field"><label htmlFor={`cred-email-${accountId}`}>{t.loginEmail}</label>
        <input id={`cred-email-${accountId}`} type="email" autoComplete="off" value={email} onChange={e => setEmail(e.target.value)} required aria-describedby={`cred-email-hint-${accountId}`}/>
        <small id={`cred-email-hint-${accountId}`} className="identity-hint">{t.loginEmailHint}</small></div></div>
      <div className="identity-actions"><Button type="submit" disabled={disabled || !email.trim()}>{t.createLogin}</Button></div>
    </form>}
  </>
  return <>
    <dl className="user-admin-facts">
      <dt>{t.loginEmail}</dt><dd><bdi dir="ltr">{c.email ?? '—'}</bdi></dd>
      <dt>{t.loginStatus}</dt><dd><Badge tone={c.status === 'Active' ? 'success' : 'warning'}>{word(t, 'status_' + c.status) ?? c.status ?? '—'}</Badge>
        {c.locked && <> <Badge tone="danger" data-state="locked">{t.locked}</Badge>{c.lockoutEndsAt && <> · {t.lockedUntil} <DateTimeText value={c.lockoutEndsAt}/></>}</>}</dd>
      <dt>{t.emailVerified}</dt><dd>{yes(c.emailVerified)}</dd>
      <dt>{t.passwordSet}</dt><dd>{yes(c.passwordSet)}{c.mustChangePassword && <> · {t.mustChange}</>}</dd>
      <dt>{t.failedAttempts}</dt><dd>{c.failedAttempts}</dd>
      <dt>{t.totp}</dt><dd>{yes(c.totpEnabled)}</dd>
      <dt>{t.emailOtp}</dt><dd>{yes(c.emailOtpEnabled)}</dd>
      <dt>{t.recoveryRemaining}</dt><dd>{c.recoveryCodesRemaining}</dd>
      <dt>{t.passwordChanged}</dt><dd>{c.passwordChangedAt ? <DateTimeText value={c.passwordChangedAt}/> : shared.never}</dd>
      <dt>{t.lastSignIn}</dt><dd>{c.lastSignInAt ? <DateTimeText value={c.lastSignInAt}/> : shared.never}</dd>
    </dl>
    {canManage && <div className="identity-actions" aria-label={t.credentialTitle} role="group">
      {c.locked && <Button type="button" variant="outline" disabled={disabled} onClick={() => void act(signal => identityAdminApi.accountAction(accountId, 'unlock', signal), 'unlocked')}>{t.unlock}</Button>}
      <Button type="button" variant="outline" disabled={disabled} onClick={() => void act(signal => identityAdminApi.accountAction(accountId, 'send-password-reset', signal), 'resetSent')}>{t.sendReset}</Button>
      {(c.totpEnabled || c.emailOtpEnabled) && <ConfirmAction variant="outline" language={language} disabled={disabled} label={t.resetMfa} description={t.resetMfaConfirm}
        onConfirm={() => void act(signal => identityAdminApi.accountAction(accountId, 'reset-mfa', signal), 'mfaReset')}/>}
      {!self && (c.status === 'Disabled'
        ? <Button type="button" variant="outline" disabled={disabled} onClick={() => void act(signal => identityAdminApi.setCredentialStatus(accountId, 'Active', signal), 'enabled')}>{t.enableLogin}</Button>
        : <ConfirmAction variant="destructive" language={language} disabled={disabled} label={t.disableLogin} description={t.disableConfirm}
            onConfirm={() => void act(signal => identityAdminApi.setCredentialStatus(accountId, 'Disabled', signal), 'disabled')}/>)}
      {!self && <Button type="button" variant="outline" disabled={disabled} onClick={onLoginAs}>{t.loginAs}</Button>}
    </div>}
  </>
}

function ProfileEditor({ p, t, shared, canManage, companies, disabled, save }: {
  p: AdminProfile; t: AdminCopy; shared: SharedCopy; canManage: boolean; companies: readonly { id: string; code: string; name: string }[]
  disabled: boolean; save: (body: { displayName: string | null; positionId: string | null; jobTitleId: string | null; companyId: string | null; expectedVersion: number | null }) => Promise<void>
}) {
  const [editing, setEditing] = useState(false)
  const [name, setName] = useState(p.displayName ?? ''), [position, setPosition] = useState(p.position?.id ?? '')
  const [title, setTitle] = useState(p.jobTitle?.id ?? ''), [company, setCompany] = useState(p.company?.id ?? '')
  const options = useRead(async signal => {
    if (!editing) return null
    const [positions, titles] = await Promise.all([talentApi.catalog('Active', signal).then(x => x.items.map(i => ({ id: i.id, name: i.title }))).catch(() => [] as Ref[]),
      identityAdminApi.jobTitles(signal).then(x => x.items.filter(i => i.status === 'Active').map(i => ({ id: i.id, name: i.name }))).catch(() => [] as Ref[])])
    return { positions, titles }
  }, [editing])
  const facts = <dl className="user-admin-facts">
    <dt>{t.displayName}</dt><dd>{p.displayName ?? '—'}</dd>
    <dt>{t.position}</dt><dd>{p.position?.name ?? '—'}</dd>
    <dt>{t.jobTitle}</dt><dd>{p.jobTitle?.name ?? '—'}</dd>
    <dt>{t.company}</dt><dd>{p.company?.name ?? '—'}</dd>
    <dt>{t.loginEmail}</dt><dd><bdi dir="ltr">{p.loginEmailMasked ?? '—'}</bdi></dd>
  </dl>
  if (!editing) return <>{facts}{canManage && <Button type="button" variant="outline" disabled={disabled} onClick={() => setEditing(true)}>{t.editProfile}</Button>}</>
  // Keep the current reference selectable even when it is no longer in the active catalog.
  const withCurrent = (list: Ref[], current: Ref | null) => current && !list.some(x => x.id === current.id) ? [current, ...list] : list
  const pid = `prof-${p.accountId}`
  return <form className="form-sheet identity-form" aria-label={t.editProfile} onSubmit={e => { e.preventDefault()
    void save({ displayName: name.trim() || null, positionId: position || null, jobTitleId: title || null, companyId: company || null, expectedVersion: p.version }) }}>
    <div className="form-grid"><div className="form-field identity-field"><label htmlFor={`${pid}-name`}>{t.displayName}</label><input id={`${pid}-name`} value={name} maxLength={200} onChange={e => setName(e.target.value)}/></div>
    <div className="form-field identity-field"><label htmlFor={`${pid}-pos`}>{t.position}</label>
      <select id={`${pid}-pos`} value={position} onChange={e => setPosition(e.target.value)}><option value="">—</option>
        {withCurrent(options.value?.positions ?? [], p.position).map(o => <option key={o.id} value={o.id}>{o.name}</option>)}</select>
      <small className="identity-hint">{t.positionHint}</small></div>
    <div className="form-field identity-field"><label htmlFor={`${pid}-title`}>{t.jobTitle}</label>
      <select id={`${pid}-title`} value={title} onChange={e => setTitle(e.target.value)}><option value="">—</option>
        {withCurrent(options.value?.titles ?? [], p.jobTitle).map(o => <option key={o.id} value={o.id}>{o.name}</option>)}</select></div>
    <div className="form-field identity-field"><label htmlFor={`${pid}-company`}>{t.company}</label>
      <select id={`${pid}-company`} value={company} onChange={e => setCompany(e.target.value)}><option value="">—</option>
        {withCurrent(companies.map(c => ({ id: c.id, name: `${c.code} · ${c.name}` })), p.company).map(o => <option key={o.id} value={o.id}>{o.name}</option>)}</select></div></div>
    {options.loading && <p role="status">{shared.loading}</p>}
    <div className="identity-actions"><Button type="button" variant="outline" onClick={() => setEditing(false)}>{shared.cancel}</Button>
      <Button type="submit" disabled={disabled}>{shared.save}</Button></div>
  </form>
}

function AccessBySource({ a, t }: { a: AccountAccess; t: AdminCopy }) {
  const list = (codes: string[]) => codes.length ? <ul className="identity-codes">{codes.map(c => <li key={c}><code>{c}</code></li>)}</ul> : <p data-state="empty">—</p>
  return <div data-source={a.source}>
    <p className="identity-hint">{word(t, 'source_' + a.source) ?? a.source}</p>
    {a.bundles.length > 0 && <><h4>{t.accessBundles}</h4><ul>{a.bundles.map(b => <li key={b.code}><strong>{b.code}</strong> · {b.permissions.length}</li>)}</ul></>}
    <h4>{t.accessIndividual}</h4>{list(a.individualPermissions)}
    <h4>{t.accessRoles}</h4>{a.roles.length ? <ul>{a.roles.map(r => <li key={r.roleId}><strong>{r.name}</strong> · {r.permissions.length}</li>)}</ul> : <p>—</p>}
    <h4>{t.accessGroups}</h4>{a.groups.length ? <ul>{a.groups.map(g => <li key={g.groupId} data-group={g.groupId}><strong>{g.name}</strong>
      {g.roles.length > 0 && <> · {t.accessRoles}: {g.roles.map(r => r.name).join(', ')}</>}{g.permissions.length > 0 && <> · {t.groupPermissions}: {g.permissions.join(', ')}</>}</li>)}</ul> : <p>—</p>}
    <h4>{t.accessEffective} ({a.effective.length})</h4>{list(a.effective)}
    <h4>{t.accessDecision}</h4><p className="identity-hint">{t.accessDecisionHint}</p>{list(a.decisionAuthorities)}
  </div>
}
