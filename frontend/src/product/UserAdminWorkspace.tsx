import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { localizedCopy, localizedText } from '../i18n/messages'
import { useAppLanguage, type Locale as AppLocale } from '../i18n'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { fillText, useManageCopy } from '../components/manage'
import { ConfirmAction, DefinitionPanel } from '../components/patterns/DefinitionGrid'
import { EntityGrid, defaultGridQuery, gridPageSizes, type GridColumn, type GridCommand, type GridQuery } from '../components/patterns/EntityGrid'
import { DrawerLayout } from '../components/manage/drawer'
import { presentationText } from '../i18n/presentation'
import { personLabel } from '../lib/person-label'
import { StepProgress, type StepState } from '../components/patterns/StepProgress'
import { EnterpriseChrome } from './EnterpriseChrome'
import { EnterpriseActions, EnterprisePageHeader, EnterpriseSearchField, RefreshButton } from './EnterprisePatterns'
import { ApiError, session as readSession, type Session } from './api'
import { isGuid } from './identifiers'
import { useOnline } from './UatWorkspace'
import { usePageSort } from './page-sort'
import './user-admin.css'
import { bundleCodes, decodeInvitationIssue, invitationLink, localToIso, plausibleEmail, sendAdmin, shortId, statuses, userAdminApi, type AdminCommand, type Catalog,
  type Delegation, type GrantInput, type InvitationSettings, type ListQuery, type MemberAccess, type MemberPage, type MemberSummary, type NameState, type VesselGrant } from './user-admin-api'
import { DateTimeText } from '../components/DateTimeText'
import { SystemValue } from '../components/CodeLabel'
import { FormErrorSummary } from '../components/a11y/FormErrorSummary'
import { FieldError, fieldErrorText, fixFieldsText, invalidProps, patternText, RecordForm, RecordFormActions, useFormAttempt, usePatternText } from '../components/patterns'
import { businessProblemMessage, isVersionConflict, problemText } from './request-problem'
import { navigateTo } from './app-navigation';
import { AccountIdentityPanel } from '../identity/AccountIdentityPanel';
import { TechnicalDetails } from '../components/TechnicalDetails'
import { permissionDescription, permissionModuleName, permissionName } from './permission-text'

// USER-ADMIN-01 "Kullanıcılar ve yetkiler" (13.03 §9 paragraph:102-106). Server authority only: the page renders
// nothing about permissions until the membership catalog read succeeds, never grants in the browser, and keeps the
// IdP account (credentials, MFA) outside POSEIDON. Membership changes take effect on the member's next request.
export const userAdminCopy = localizedCopy('UserAdmin_tsx_copy')
type Copy = (typeof userAdminCopy)[AppLocale]
const word = (t: Copy, key: string) => (t as Record<string, string>)[key] ?? key
const base = '/app/user-admin'
const emptyQuery: ListQuery = { status: '', bundle: '', q: '', offset: 0 }
// UAT5-SCREENS-20261207 (PO 021): a member is shown by the person's name from the server. Without a visible name the text says
// why (hidden, no linked person, no recorded name); the account id is only a support reference next to it, never the name.
export function memberName(t: Copy, m: { displayName: string | null; nameState: NameState; loginEmail?: string | null; status?: string }, language: AppLocale): string {
  if (m.nameState === 'Visible' && m.displayName) return m.displayName
  // IDENTITY-ADOPT (PO 13.12.2026): without a linked person the sign-in e-mail names the account (credential readers only).
  if (m.loginEmail) return m.loginEmail
  // QA-014 (UAT 29.12.2026): an invitation not accepted yet has no account and no person; it reads as an invited person, not as
  // "no linked person record". The server keeps no copy of the invitation e-mail address (USER-ADMIN-03), so none can be shown.
  if (m.nameState === 'NotLinked' && m.status === 'Invited') return t.nameInvited
  if (m.nameState === 'NotLinked') return t.nameNotLinked
  return presentationText(m.nameState === 'NotRecorded' ? 'person.unnamed' : 'person.hidden', undefined, language)
}
// USER-ADMIN-02: a freshly issued invitation link, kept only in this page's memory (never stored or logged).
type IssuedLink = { membershipId: string; link: string; expiresAt: string }

export type UserAdminRoute = { view: 'list'; query: ListQuery; invalid: boolean } | { view: 'new'; invalid: boolean } | { view: 'detail'; id: string; invalid: boolean }
export function readUserAdminRoute(href: string): UserAdminRoute {
  const url = new URL(href, 'http://local'), p = url.searchParams
  const m = /^\/app\/user-admin(?:\/([^/]+))?\/?$/.exec(url.pathname)
  const empty: ListQuery = { status: '', bundle: '', q: '', offset: 0 }
  if (!m) return { view: 'list', query: empty, invalid: true }
  if (m[1] === 'new') return { view: 'new', invalid: url.search !== '' }
  if (m[1] !== undefined) return isGuid(m[1]) ? { view: 'detail', id: m[1].toLowerCase(), invalid: url.search !== '' } : { view: 'list', query: empty, invalid: true }
  const status = p.get('status') ?? '', bundle = p.get('bundle') ?? '', q = p.get('q') ?? '', offsetText = p.get('offset') ?? '0', limitText = p.get('limit')
  const invalid = [...p.keys()].some(k => !['status', 'bundle', 'q', 'offset', 'limit'].includes(k) || p.getAll(k).length !== 1) ||
    limitText !== null && !(gridPageSizes as readonly number[]).map(String).includes(limitText) ||
    status !== '' && !(statuses as readonly string[]).includes(status) || bundle !== '' && !(bundleCodes as readonly string[]).includes(bundle) ||
    !/^\d{1,6}$/.test(offsetText) || q.length > 255
  return { view: 'list', query: invalid ? empty : { status, bundle, q, offset: Number(offsetText), ...limitText !== null && Number(limitText) !== 25 ? { limit: Number(limitText) } : {} }, invalid }
}
export function listHref(q: ListQuery) {
  const p = new URLSearchParams()
  if (q.status) p.set('status', q.status)
  if (q.bundle) p.set('bundle', q.bundle)
  if (q.q.trim()) p.set('q', q.q.trim())
  if (q.offset) p.set('offset', String(q.offset))
  if (q.limit && q.limit !== 25) p.set('limit', String(q.limit))
  const s = p.toString()
  return s ? `${base}?${s}` : base
}

type Notice = '' | 'done' | 'conflict' | 'business' | 'refused' | 'denied' | 'failed' | 'uncertain'
// `send` lets another administration screen reuse the same retained-command rules with its own transport (54.01 parameters).
export function useAdminCommand(user: Session | null, offline: boolean, onDone: (body: unknown) => void, send: typeof sendAdmin = sendAdmin) {
  const [busy, setBusy] = useState(false), [notice, setNotice] = useState<Notice>(''), [code, setCode] = useState('')
  const [errors, setErrors] = useState<Record<string, string[]>>({}), [retained, setRetained] = useState<AdminCommand | null>(null)
  const lock = useRef(false), mounted = useRef(true), lastRetained = useRef<AdminCommand | null>(null)
  useEffect(() => { mounted.current = true; return () => { mounted.current = false } }, [])
  const run = useCallback(async (command: AdminCommand) => {
    if (lock.current || offline || !navigator.onLine) return
    // Retry of a command whose earlier outcome was uncertain (same object, same Idempotency-Key).
    const replay = lastRetained.current === command
    lock.current = true; setBusy(true); setNotice(''); setCode(''); setErrors({}); setRetained(command); lastRetained.current = command
    const c = new AbortController(), timeout = setTimeout(() => c.abort(), 15000)
    let sent = false
    try {
      const s = await readSession(c.signal)
      if (!s.authenticated || !s.csrfToken || user && `${s.tenantId}/${s.actorId}` !== `${user.tenantId}/${user.actorId}`) throw new ApiError(403, 'identity_boundary_changed')
      sent = true
      const body = await send(command, s.csrfToken, c.signal)
      if (!mounted.current) return
      setRetained(null); lastRetained.current = null; setNotice('done'); onDone(body)
    } catch (e) {
      if (!mounted.current) return
      // 429 request_limit: refused before any change (INVITE-RATELIMIT-FOLLOWUPS), so the outcome is definite.
      // Invite QA N2 (followups-20261123): a 429 on the retry of an uncertain command does not settle the first attempt,
      // so the command and its idempotency key stay retained and the outcome stays uncertain (no second invitation).
      const definite = e instanceof ApiError && [400, 401, 403, 404, 409, 422, 429].includes(e.status) && !(replay && e.status === 429)
      if (!sent || definite) { setRetained(null); lastRetained.current = null }
      setCode(e instanceof ApiError ? e.code : ''); setErrors(e instanceof ApiError ? e.errors : {})
      setNotice(sent && !definite ? 'uncertain' : e instanceof ApiError && e.status === 409 && (isVersionConflict(e.status, e.code) || e.code === 'lineage_conflict') ? 'conflict'
        // UAT4 item 1: any other 409 is a business rule with its own sentence, never the reload text or the raw code.
        : e instanceof ApiError && e.status === 409 ? 'business'
        : e instanceof ApiError && [400, 409, 422, 429].includes(e.status) ? 'refused' : e instanceof ApiError && [401, 403, 404].includes(e.status) ? 'denied' : 'failed')
    } finally { clearTimeout(timeout); lock.current = false; if (mounted.current) setBusy(false) }
  }, [offline, user, onDone, send])
  return { run, busy, notice, code, errors, retained, clear: useCallback(() => { setNotice(''); setCode(''); setErrors({}) }, []) }
}
type Cmd = ReturnType<typeof useAdminCommand>

function Notice({ t, cmd, offline, reload }: { t: Copy; cmd: Cmd; offline: boolean; reload: () => void }) {
  if (!cmd.notice) return null
  const fields = Object.entries(cmd.errors)
  return <div role={cmd.notice === 'done' ? 'status' : 'alert'} data-notice={cmd.notice}>
    {cmd.notice === 'business' ? <p data-code={cmd.code}>{Object.hasOwn(t, 'code_' + cmd.code) ? word(t, 'code_' + cmd.code) : businessProblemMessage(cmd.code)}</p>
      : <p>{word(t, 'notice_' + cmd.notice)}{cmd.code && cmd.notice !== 'done' && Object.hasOwn(t, 'code_' + cmd.code) && <> · <span data-code={cmd.code}>{word(t, 'code_' + cmd.code)}</span></>}</p>}
    {fields.length > 0 && <ul aria-label={t.code_validation_failed}>{fields.map(([field, codes]) =>
      <li key={field} data-field={field}>{word(t, 'field_' + field)}: {codes.map(c => word(t, 'err_' + c)).join(', ')}</li>)}</ul>}
    {cmd.notice === 'uncertain' && cmd.retained && <Button type="button" disabled={cmd.busy || offline} onClick={() => void cmd.run(cmd.retained!)}>{t.retry}</Button>}
    {cmd.notice === 'conflict' && <Button type="button" variant="outline" onClick={reload}>{t.reload}</Button>}
  </div>
}

export function UserAdminWorkspace() {
  const [lang, setLanguage] = useAppLanguage(), t = userAdminCopy[lang]
  const title = localizedText(lang, 'pairs.m_7c3d9a1e5b2f4a68')
  const [route, setRoute] = useState(() => readUserAdminRoute(window.location.href))
  // The grid beside an open member keeps the filters of the list it was opened from.
  const [lastQuery, setLastQuery] = useState<ListQuery>(() => route.view === 'list' ? route.query : emptyQuery)
  const follow = useCallback(() => {
    const next = readUserAdminRoute(window.location.href)
    setRoute(next); if (next.view === 'list' && !next.invalid) setLastQuery(next.query)
  }, [])
  const [user, setUser] = useState<Session | null>(null), [reload, setReload] = useState(0)
  const [loading, setLoading] = useState(true), [error, setError] = useState<ApiError | null>(null)
  const [catalog, setCatalog] = useState<Catalog | null>(null), [page, setPage] = useState<MemberPage | null>(null)
  const [access, setAccess] = useState<MemberAccess | null>(null), [delegations, setDelegations] = useState<Delegation[]>([])
  const [active, setActive] = useState<MemberSummary[]>([])
  const [issued, setIssued] = useState<IssuedLink | null>(null)
  const [settings, setSettings] = useState<InvitationSettings | null>(null)
  const offline = useOnline()
  const refresh = useCallback(() => setReload(x => x + 1), [])
  const go = useCallback((href: string) => { history.pushState(null, '', href); follow(); refresh() }, [follow, refresh])
  const onDone = useCallback((body: unknown) => {
    // USER-ADMIN-02: create and reissue return the membership plus a one-time invitation token.
    let id: unknown = null
    if (body && typeof body === 'object' && 'invitationToken' in body) {
      try {
        const issue = decodeInvitationIssue(body)
        id = issue.access.membership.id
        setIssued(issue.token && issue.expiresAt ? { membershipId: issue.access.membership.id, link: invitationLink(window.location.origin, issue.token), expiresAt: issue.expiresAt } : null)
      } catch { setIssued(null) }
    } else id = body && typeof body === 'object' && 'membership' in body && body.membership && typeof body.membership === 'object' && 'id' in body.membership ? body.membership.id : null
    // Receipt confirmed: keep the canonical resource identity in the URL before the optional current read.
    if (route.view === 'new' && isGuid(id)) go(`${base}/${id}`)
    else refresh()
  }, [route.view, go, refresh])
  const cmd = useAdminCommand(user, offline, onDone)
  const { clear } = cmd
  useEffect(() => {
    const pop = () => { follow(); refresh() }
    addEventListener('popstate', pop); return () => removeEventListener('popstate', pop)
  }, [follow, refresh])
  const move = useCallback((href: string) => {
    if (cmd.busy) return
    if (!/^\/app\/user-admin(?:\/|\?|$)/.test(href)) { navigateTo(href); return }
    clear(); go(href)
  }, [cmd.busy, clear, go])
  useEffect(() => {
    const c = new AbortController()
    ;(async () => {
      await Promise.resolve()
      if (c.signal.aborted) return
      setLoading(true); setError(null); setPage(null); setAccess(null); setDelegations([]); setActive([]); setSettings(null)
      if (route.invalid) throw new ApiError(400, 'invalid_route')
      setUser(await readSession(c.signal))
      // The catalog gates everything: a 403 here leaves no permission name on the page.
      const cat = await userAdminApi.catalog(c.signal)
      setCatalog(cat)
      if (route.view === 'list') {
        const [p, s] = await Promise.all([userAdminApi.list(route.query, c.signal), userAdminApi.invitationSettings(c.signal)])
        setPage(p); setSettings(s)
      }
      // USER-ADMIN-03: whether e-mail delivery exists decides the create/reissue hint (never a delivered claim).
      // UAT5: the member grid stays beside the side panel, with the filters it was opened from.
      if (route.view !== 'list') {
        const [p, s] = await Promise.all([userAdminApi.list(lastQuery, c.signal), userAdminApi.invitationSettings(c.signal)])
        setPage(p); setSettings(s)
      }
      if (route.view === 'detail') {
        const [a, d, members] = await Promise.all([userAdminApi.access(route.id, c.signal), userAdminApi.delegations(route.id, c.signal),
          userAdminApi.list({ status: 'Active', bundle: '', q: '', offset: 0 }, c.signal)])
        setAccess(a); setDelegations(d); setActive(members.items)
      }
    })().then(() => { if (!c.signal.aborted) setLoading(false) })
      .catch(e => { if (c.signal.aborted) return; setCatalog(null); setError(e instanceof ApiError ? e : new ApiError(0, 'network')); setLoading(false) })
    return () => c.abort()
  }, [route, reload, lastQuery])
  const disabled = cmd.busy || offline || !!cmd.retained && cmd.notice !== 'uncertain'
  // DEF-GRID-20261215: an account is suspended or its membership revoked, never deleted: records, approvals and the audit trail name the person.
  // "Edit" opens the grant editor of the record; the server decides there whether this membership may be edited.
  const [edit, setEdit] = useState<string | null>(null), off = () => disabled ? offline ? t.offline : t.loading : null
  const memberCommands: GridCommand<MemberSummary>[] = catalog?.canManage ? [
    { key: 'new', kind: 'new', disabledReason: off, run: () => move(`${base}/new`) },
    { key: 'edit', kind: 'edit', hidden: m => m.grantRevision === null, disabledReason: off, run: picked => { setEdit(grantKey(picked[0])); move(`${base}/${picked[0].id}`) } },
    { key: 'retire', kind: 'retire', selection: 'one', label: t.suspend, hidden: m => m.status !== 'Active' || m.self, disabledReason: off, confirm: picked => picked[0] ? `${t.suspend}: ${memberName(t, picked[0], lang)}. ${t.lifecycleNote}` : '',
      run: picked => cmd.run(userAdminApi.transition(picked[0].id, 'suspend', picked[0].version)) },
    { key: 'activate', kind: 'activate', label: t.resume, hidden: m => m.status !== 'Suspended', disabledReason: off, confirm: picked => picked[0] ? `${t.resume}: ${memberName(t, picked[0], lang)}` : '',
      run: picked => cmd.run(userAdminApi.transition(picked[0].id, 'resume', picked[0].version)) },
  ] : []
  return <div className="product-shell enterprise-shell user-admin-workspace">
    <EnterpriseChrome session={user} language={lang} onLanguageChange={setLanguage} onNavigate={move} title={title} mainId="user-admin-main"/>
    <main id="user-admin-main" tabIndex={-1} aria-busy={loading || cmd.busy} data-testid="user-admin">
      <>
      <EnterprisePageHeader eyebrow={t.eyebrow} title={title} description={<span>{t.boundary}</span>}
        actions={<EnterpriseActions>
          {route.view !== 'list' && <Button variant="outline" disabled={cmd.busy} onClick={() => move(base)}>{t.back}</Button>}
          <RefreshButton disabled={offline || cmd.busy} onClick={refresh} label={t.refresh}/></EnterpriseActions>}/>
      {offline && <p role="alert" data-state="offline">{t.offline}</p>}
      <Notice t={t} cmd={cmd} offline={offline} reload={refresh}/>
      {loading && <p role="status">{t.loading}</p>}
      {!loading && error && <div role="alert" data-state={error.status === 403 ? 'forbidden' : 'error'}>
        <p>{error.code === 'invalid_route' ? t.invalidRoute : error.status === 403 ? t.forbidden : error.status === 404 ? t.notFound : error.status === 0 ? t.offline : problemText(error, t.error)}</p>
        {error.code !== 'invalid_route' && error.status !== 403 && <Button type="button" variant="outline" onClick={refresh}>{t.retry}</Button>}</div>}
      {!loading && !error && catalog && page &&
        <MemberList t={t} language={lang} catalog={catalog} page={page} query={route.view === 'list' ? route.query : lastQuery}
          commands={memberCommands} selected={route.view === 'detail' ? route.id : null} open={id => { setEdit(null); move(`${base}/${id}`) }} filter={q => move(listHref(q))}
          panel={route.view === 'new' ? <DefinitionPanel title={t.create} eyebrow={t.members} onClose={() => move(listHref(lastQuery))} language={lang} testId="user-admin-panel">
              {catalog.canManage ? <CreateForm t={t} language={lang} catalog={catalog} disabled={disabled} run={cmd.run} deliveryConfigured={settings?.deliveryConfigured ?? false}
                lifetimeHours={settings?.lifetimeHours ?? null} onCancel={() => move(listHref(lastQuery))}/>
                : <p role="alert" data-state="forbidden">{t.blocked_not_manager}</p>}</DefinitionPanel>
            : route.view === 'detail' && access ? <DefinitionPanel title={memberName(t, access.membership, lang)} eyebrow={t.summary} onClose={() => move(listHref(lastQuery))}
              language={lang} testId="user-admin-panel">
              <MemberDetail t={t} language={lang} catalog={catalog} access={access} delegations={delegations} active={active} known={page.items} disabled={disabled} run={cmd.run}
                startEditing={edit === grantKey(access.membership)} open={id => move(`${base}/${id}`)} issued={issued?.membershipId === access.membership.id ? issued : null}
                deliveryConfigured={settings?.deliveryConfigured ?? false}/></DefinitionPanel> : null}/>}
      {/* QA-013 (UAT 29.12.2026): the invitation lifetime is a system parameter; it is changed under Settings › System › Parameters
          (InvitationLifetimeSetting) and only shown, read-only, in the invitation form. */}
      </>
    </main>
  </div>
}

const bundleLabel = (t: Copy, code: string) => word(t, 'bundle_' + code)
function StatusBadge({ t, status, invitation }: { t: Copy; status: string; invitation?: string | null }) {
  return <Badge tone={status === 'Active' ? 'info' : status === 'Suspended' || status === 'Invited' ? 'warning' : 'danger'} data-status={status} data-invitation={invitation ?? undefined}>{word(t, 'status_' + status)}</Badge>
}
/**
 * QA-013 (UAT 29.12.2026): "Davet süresi" on the parameters page (Ayarlar › Sistem › Parametreler). It reads the tenant's invitation
 * settings itself and renders nothing for a reader without membership authority (the server answers 403); a manager changes it here.
 */
export function InvitationLifetimeSetting({ user, offline }: { user: Session | null; offline: boolean }) {
  const [lang] = useAppLanguage(), t = userAdminCopy[lang]
  const [settings, setSettings] = useState<InvitationSettings | null>(null), [reload, setReload] = useState(0)
  const cmd = useAdminCommand(user, offline, useCallback(() => setReload(x => x + 1), []))
  useEffect(() => {
    const c = new AbortController()
    userAdminApi.invitationSettings(c.signal).then(s => { if (!c.signal.aborted) setSettings(s) }).catch(() => { if (!c.signal.aborted) setSettings(null) })
    return () => c.abort()
  }, [reload])
  if (!settings) return null
  const disabled = cmd.busy || offline || !!cmd.retained && cmd.notice !== 'uncertain'
  return <div className="parameter-invitation" data-testid="invitation-lifetime-setting">
    <Notice t={t} cmd={cmd} offline={offline} reload={() => setReload(x => x + 1)}/>
    <InvitationSettingsPanel key={`${settings.version}-${settings.lifetimeHours}`} t={t} settings={settings} disabled={disabled} run={cmd.run}/>
  </div>
}

// USER-ADMIN-03: 54.01 account.invite_hours (1-168, default 24) for this tenant; applies to invitations issued afterwards.
function InvitationSettingsPanel({ t, settings, disabled, run }: { t: Copy; settings: InvitationSettings; disabled: boolean; run: (c: AdminCommand) => Promise<void> }) {
  const [hours, setHours] = useState(String(settings.lifetimeHours))
  const value = /^\d{1,3}$/.test(hours) ? Number(hours) : NaN
  const valid = Number.isInteger(value) && value >= settings.minHours && value <= settings.maxHours
  return <section aria-label={t.lifetime} data-state="invitation-settings">
    <h2>{t.lifetime}</h2>
    <p data-lifetime={settings.lifetimeHours}>{settings.lifetimeHours} h{!settings.tenantValue && <> · {t.lifetimeDefault}</>}
      {' · '}<span data-delivery-configured={settings.deliveryConfigured}>{settings.deliveryConfigured ? t.deliveryConfigured : t.deliveryNotConfigured}</span></p>
    {settings.canManage && <form aria-label={t.lifetime} className="user-admin-filters" onSubmit={e => { e.preventDefault()
      if (valid && !disabled && value !== settings.lifetimeHours) void run(userAdminApi.updateInvitationSettings(settings.version, value)) }}>
      <label htmlFor="ua-lifetime">{t.lifetimeHours}</label>
      <input id="ua-lifetime" type="number" inputMode="numeric" min={settings.minHours} max={settings.maxHours} step={1} required value={hours}
        aria-invalid={!valid} aria-describedby="ua-lifetime-hint" onChange={e => setHours(e.target.value)}/>
      <small id="ua-lifetime-hint">{t.lifetimeHint}</small>
      <RecordFormActions label={t.lifetime} start={<Button type="button" variant="outline" disabled={hours === String(settings.lifetimeHours)} onClick={() => setHours(String(settings.lifetimeHours))}>{patternText('entity.cancel')}</Button>}
        submit={<Button type="submit" disabled={disabled || !valid || value === settings.lifetimeHours}>{t.lifetimeSave}</Button>}/>
    </form>}
  </section>
}

// Optional invitation e-mail recipient (create and reissue). An empty value means copy link only.
function DeliveryEmailField({ t, id, value, onChange, configured }: { t: Copy; id: string; value: string; onChange: (v: string) => void; configured: boolean }) {
  const invalid = value.trim() !== '' && !plausibleEmail(value.trim())
  return <div className="form-field">
    <label htmlFor={id}>{t.deliveryEmail}</label>
    <input id={id} type="email" maxLength={254} autoComplete="off" value={value} aria-invalid={invalid} aria-describedby={invalid ? `${id}-error ${id}-hint` : id + '-hint'} onChange={e => onChange(e.target.value)}/>
    <FieldError id={id + '-error'} message={invalid ? fieldErrorText({ x: ['invalid'] }, 'x') : null}/>
    <small id={id + '-hint'}>{configured ? t.deliveryEmailHint : t.deliveryNotConfiguredNote}</small>
  </div>
}
// QA-014 (UAT 29.12.2026: "üç durum rozeti"): one status badge. An invitation that is no longer pending (expired, revoked, superseded)
// is the status itself; the grant source, administrator and "you" are plain facts of the record, not badges.
function MemberBadges({ t, m }: { t: Copy; m: MemberSummary }) {
  const invited = m.status === 'Invited', stopped = invited && !!m.invitationState && m.invitationState !== 'Pending'
  return <>{stopped ? <Badge tone="warning" data-status={m.status} data-invitation={m.invitationState}>{word(t, 'invitation_' + m.invitationState)}</Badge>
      : <StatusBadge t={t} status={m.status} invitation={invited ? m.invitationState : null}/>}
    {/* USER-ADMIN-03: the e-mail state of a pending invitation is a caption under the badge (SENT = accepted by the mail server, never "accepted"). */}
    {invited && m.invitationDeliveryState && <small className="user-admin-delivery" data-delivery={m.invitationDeliveryState}>{word(t, 'delivery_' + m.invitationDeliveryState)}</small>}</>
}

const grantKey = (m: MemberSummary) => `${m.id}:${m.grantRevision}`
function MemberList({ t, language, catalog, page, query, selected, open, filter, panel, commands }: { commands: readonly GridCommand<MemberSummary>[]; t: Copy; language: AppLocale; catalog: Catalog; page: MemberPage
  query: ListQuery; selected: string | null; open: (id: string) => void; filter: (q: ListQuery) => void; panel: ReactNode }) {
  const [q, setQ] = useState(query.q), [status, setStatus] = useState(query.status), [bundle, setBundle] = useState(query.bundle), mc = useManageCopy()
  // UAT QA-003 review: the server searches from 2 characters; a single character is not sent, a short note asks for more.
  const [tooShort, setTooShort] = useState(false)
  const apply = (patch: Partial<ListQuery>) => {
    const next = { q, status, bundle, ...patch }
    if (next.q.trim().length === 1) { setTooShort(true); return }
    setTooShort(false)
    if (next.q.trim() === query.q.trim() && next.status === query.status && next.bundle === query.bundle) return
    filter({ q: next.q, status: next.status, bundle: next.bundle, offset: 0, limit: query.limit })
  }  // DESIGN-D6-20261206 / UAT5 (PO 021 Kullanıcılar): the member grid with the side panel. Only server facts: the person's name as
  // the server allows it, never an e-mail, last sign-in or MFA state.
  // UXF-09: the standard grid in server mode. The server pages (offset/limit, page size 10-100) and searches (the filter form);
  // the grid shows the server count, the pager and the page size. No CSV export (QA-UXF-09): there is no export permission and no
  // server-side export audit record for the member list yet (docs/security-baseline.md), so the list offers none, as before.
  const scopeText = (m: MemberSummary) => m.tenantWideManage ? t.tenantWideManage : m.tenantWideRead ? t.tenantWideRead : m.vesselGrantCount > 0 ? fillText(mc.scopeVessels, { count: m.vesselGrantCount }) : mc.scopeNone
  const bundleText = (m: MemberSummary) => m.bundles.length > 0 ? m.bundles.map(b => bundleLabel(t, b)).join(', ') : t.none
  const columns: GridColumn<MemberSummary>[] = [
    { key: 'person', header: t.person, className: 'definition-grid__name', keep: true, sortable: true, value: m => memberName(t, m, language),
      // QA-014: the name only; the account reference is a support fact of the record (Support details), not a second line of every row.
      cell: m => <button type="button" className="definition-grid__open" aria-expanded={m.id === selected} onClick={event => { event.stopPropagation(); open(m.id) }}>
        <span data-member={m.id} data-name-state={m.nameState}>{memberName(t, m, language)}</span></button> },
    { key: 'bundle', header: t.bundle, value: bundleText, sortable: true },
    { key: 'scope', header: mc.colScope, value: scopeText, sortable: true, cell: m => <>{scopeText(m)}
      {(m.tenantWideRead || m.tenantWideManage) && m.vesselGrantCount > 0 && <><br/><small>{t.vesselCount}: {m.vesselGrantCount}</small></>}</> },
    { key: 'status', header: t.status, value: m => word(t, 'status_' + m.status), cell: m => <MemberBadges t={t} m={m}/>, sortable: true },
    { key: 'count', header: t.permissionCount, value: m => m.permissionCount, align: 'end', sortable: true }]
  // PO6-D (UAT 23.12.2026 "Sıralama yok"): the server has no member sort order; the column headers sort the page in view.
  const order = usePageSort(page.items, columns, language)
  const size = page.limit, gridQuery: GridQuery = { ...defaultGridQuery, q: query.q, sort: order.sort, dir: order.dir, page: Math.floor(page.offset / size) + 1, pageSize: size }
  const change = (next: GridQuery) => order.take(next) ? undefined : next.pageSize !== size ? filter({ ...query, offset: 0, limit: next.pageSize })
    : next.page !== gridQuery.page ? filter({ ...query, offset: (next.page - 1) * size, limit: size }) : undefined
  const list = <div className="definition-grid" data-slot="definition-grid" data-grid-id="user-admin-members">
    <EntityGrid id="user-admin-members" label={t.members} language={language} columns={columns} rows={order.rows} rowKey={m => m.id} rowLabel={m => memberName(t, m, language)}
      mode="server" total={page.total} query={gridQuery} onQueryChange={change} searchable={false} selection="none"
      commands={[{ key: 'view', kind: 'view', run: picked => open(picked[0].id) }, ...commands]} onOpen={m => open(m.id)} openOnClick activeKey={selected}
      emptyText={<span data-state="empty">{t.empty}</span>}
      // QA-010 (UAT 29.12.2026): one toolbar line Search / Status / Role bundle / Clear. A choice applies at once; the search applies
      // on Enter (the server reads the list again, so it does not run on every key press). The labels stay as small captions above their field (never drawn like an input).
      toolbar={<form role="search" aria-label={t.search} className="user-admin-filters" data-layout="toolbar" onSubmit={e => { e.preventDefault(); apply({ q }) }}>
        <span className="user-admin-filter user-admin-filter--search"><label htmlFor="ua-q">{t.search}</label>
          <input id="ua-q" type="search" maxLength={255} value={q} placeholder={t.searchHint} aria-describedby="ua-q-hint" onChange={e => { setQ(e.target.value); setTooShort(false) }}/>
          <small id="ua-q-hint" className="sr-only">{t.searchHint}</small></span>
        <span className="user-admin-filter"><label htmlFor="ua-status">{t.status}</label>
          <select id="ua-status" value={status} onChange={e => { setStatus(e.target.value); apply({ status: e.target.value }) }}><option value="">{t.all}</option>
            {statuses.map(s => <option key={s} value={s}>{word(t, 'status_' + s)}</option>)}</select></span>
        <span className="user-admin-filter"><label htmlFor="ua-bundle">{t.bundle}</label>
          <select id="ua-bundle" value={bundle} onChange={e => { setBundle(e.target.value); apply({ bundle: e.target.value }) }}><option value="">{t.all}</option>
            {catalog.bundles.map(b => <option key={b.code} value={b.code}>{bundleLabel(t, b.code)}</option>)}</select></span>
        <Button type="button" size="sm" variant="outline" disabled={!q && !status && !bundle}
          onClick={() => { setQ(''); setStatus(''); setBundle(''); apply({ q: '', status: '', bundle: '' }) }}>{t.clearFilters}</Button>
      </form>}/>
  </div>
  return <section aria-label={t.members} className="user-admin-members">
    <h2>{t.members} <small>· {t.total}: <span data-count="total">{page.total}</span></small></h2>
    <DrawerLayout list={list} drawer={panel ?? null} listLabel={t.members}/>
    {order.sort && page.total > page.items.length && <p className="user-admin-sort-note"><small>{t.permSortNote}</small></p>}
    {tooShort && <p className="user-admin-sort-note" role="status" data-testid="user-admin-search-short"><small>{t.searchTooShort}</small></p>}
    {page.searchIncomplete && query.q.trim() !== '' && <p className="user-admin-sort-note" role="status" data-testid="user-admin-search-incomplete"><small>{t.searchIncomplete}</small></p>}
  </section>
}

function groupByModule(catalog: Catalog, codes: string[]) {
  const module = new Map(catalog.permissions.map(p => [p.code, p.module]))
  const groups = new Map<string, string[]>()
  for (const code of [...codes].sort()) { const m = module.get(code) ?? code.split('.')[0]; groups.set(m, [...groups.get(m) ?? [], code]) }
  return [...groups.entries()].sort(([a], [b]) => a.localeCompare(b))
}

// PO6-B (PO UAT 23.12.2026: the permission panel was ~41,000 px of raw codes): permissions are grouped by translated module,
// folded per group, named and described in the reader's language; the codes of a group sit under its technical details.
function PermissionGroups({ t, catalog, codes }: { t: Copy; catalog: Catalog; codes: string[] }) {
  const [language] = useAppLanguage()
  const decision = new Set(catalog.permissions.filter(p => p.decisionAuthority).map(p => p.code))
  if (codes.length === 0) return <p data-state="empty">{t.noPermissions}</p>
  return <div className="user-admin-permission-groups">{sortedModules(groupByModule(catalog, codes), language).map(([module, list]) => <details key={module} data-module={module}>
    <summary>{permissionModuleName(module, language)} <span className="user-admin-perm-count">({list.length})</span></summary>
    <ul className="user-admin-perm-list">{list.map(p => <li key={p} data-permission={p}><span className="user-admin-perm-name">{permissionName(p, language)}</span>
      {decision.has(p) && <> <Badge tone="warning">{t.decisionAuthority}</Badge></>}
      {permissionDescription(p, language) && <small className="user-admin-perm-desc">{permissionDescription(p, language)}</small>}</li>)}</ul>
    <TechnicalDetails language={language}><span className="user-admin-perm-codes">{t.permCodes}: {list.map(p => <code key={p}>{p}</code>)}</span></TechnicalDetails>
  </details>)}</div>
}
/** Groups in the order of their translated names (the reader's language), permissions inside by translated name. */
function sortedModules(groups: [string, string[]][], language: AppLocale): [string, string[]][] {
  return groups.map(([module, list]) => [module, [...list].sort((a, b) => permissionName(a, language).localeCompare(permissionName(b, language), language))] as [string, string[]])
    .sort(([a], [b]) => permissionModuleName(a, language).localeCompare(permissionModuleName(b, language), language))
}
const permissionText = (code: string, language: AppLocale) => foldText([code, permissionName(code, language), permissionDescription(code, language) ?? ''].join(' '), language)
const foldText = (value: string, language: AppLocale) => value.toLocaleLowerCase(language).normalize('NFD').replace(/\p{M}/gu, '')

const requiredText = () => fieldErrorText({ x: ['required'] }, 'x') ?? ''
const bundleProblem = (t: Copy, catalog: Catalog, grant: GrantInput, prefix: string) => grant.bundles.length > 0 ? []
  : [{ fieldId: `${prefix}-b-${(catalog.bundles.find(b => b.grantable) ?? catalog.bundles[0])?.code}`, label: t.bundles, message: requiredText() }]
const Summary = ({ check }: { check: ReturnType<typeof useFormAttempt> }) => <FormErrorSummary title={fixFieldsText(patternText, check.shown.length)} errors={check.shown} attempt={check.attempt}/>

function GrantFields({ t, catalog, value, onChange, prefix, missing = false }: { t: Copy; catalog: Catalog; value: GrantInput; onChange: (g: GrantInput) => void; prefix: string; missing?: boolean }) {
  const toggle = (list: string[], item: string, on: boolean) => on ? [...new Set([...list, item])].sort() : list.filter(x => x !== item)
  const [language] = useAppLanguage()
  const modules = useMemo(() => sortedModules(groupByModule(catalog, catalog.permissions.map(p => p.code)), language), [catalog, language])
  const [permQuery, setPermQuery] = useState(''), [selectedOnly, setSelectedOnly] = useState(false), [openModules, setOpenModules] = useState<Set<string>>(() => new Set())
  const needle = foldText(permQuery.trim(), language)
  const shownModules = modules.map(([module, list]) => [module, list.filter(p => (!selectedOnly || value.permissions.includes(p)) &&
    (!needle || permissionText(p, language).includes(needle) || foldText(permissionModuleName(module, language), language).includes(needle)))] as [string, string[]]).filter(([, list]) => list.length > 0)
  const option = new Map(catalog.permissions.map(p => [p.code, p]))
  const fromBundles = new Set(value.bundles.flatMap(b => catalog.bundles.find(x => x.code === b)?.permissions ?? []))
  return <>
    <fieldset aria-describedby={missing ? `${prefix}-bundles-error` : undefined}><legend>{t.bundles}<span className="form-field__required"> ({patternText('field.required')})</span></legend>
      <FieldError id={`${prefix}-bundles-error`} message={missing ? requiredText() : null}/>
      {catalog.bundles.map(b => { const checked = value.bundles.includes(b.code), id = `${prefix}-b-${b.code}`
        return <div key={b.code} data-bundle={b.code}>
          <input id={id} type="checkbox" checked={checked} disabled={!b.grantable && !checked}
            onChange={e => onChange({ ...value, bundles: toggle(value.bundles, b.code, e.target.checked) })}/>
          <label htmlFor={id}>{bundleLabel(t, b.code)}</label>
          {!b.grantable && <small data-state="not-grantable"> · {t.notGrantable}</small>}
        </div> })}
    </fieldset>
    <fieldset className="user-admin-perm-picker"><legend>{t.individualPermissions}</legend>
      <p><small>{t.decisionHint}</small></p>
      {/* PO6-B: searchable, foldable permission groups; a search opens the matching groups. */}
      <div className="user-admin-perm-toolbar">
        <EnterpriseSearchField id={`${prefix}-perm-q`} label={t.permSearch} maxLength={80} value={permQuery} onChange={e => setPermQuery(e.target.value)}/>
        <span className="form-inline-check"><input id={`${prefix}-perm-only`} type="checkbox" checked={selectedOnly} onChange={e => setSelectedOnly(e.target.checked)}/>
          <label htmlFor={`${prefix}-perm-only`}>{t.permSelectedOnly}</label></span>
        <Button type="button" size="sm" variant="ghost" onClick={() => setOpenModules(new Set(shownModules.map(([m]) => m)))}>{t.permExpandAll}</Button>
        <Button type="button" size="sm" variant="ghost" onClick={() => setOpenModules(new Set())}>{t.permCollapseAll}</Button>
        <span className="user-admin-perm-count" data-count="selected-permissions">{fillText(t.permSelected, { selected: value.permissions.length, total: catalog.permissions.length })}</span>
      </div>
      {shownModules.length === 0 && <p data-state="empty">{t.permNoMatch}</p>}
      {shownModules.map(([module, list]) => <details key={module} data-module={module} open={needle !== '' || openModules.has(module)}
        onToggle={e => { const open = (e.currentTarget as HTMLDetailsElement).open; if (needle === '') setOpenModules(s => { const n = new Set(s); if (open) n.add(module); else n.delete(module); return n }) }}>
        <summary>{permissionModuleName(module, language)} <span className="user-admin-perm-count">({list.filter(p => value.permissions.includes(p)).length}/{list.length})</span></summary>
        <ul className="user-admin-perm-list">{list.map(p => { const o = option.get(p)!, checked = value.permissions.includes(p), id = `${prefix}-p-${p}`, about = permissionDescription(p, language)
          return <li key={p} data-permission={p}>
            <input id={id} type="checkbox" checked={checked} disabled={!o.grantable && !checked} aria-describedby={about ? id + '-d' : undefined}
              onChange={e => onChange({ ...value, permissions: toggle(value.permissions, p, e.target.checked) })}/>
            <label htmlFor={id}><span className="user-admin-perm-name">{permissionName(p, language)}</span>{o.decisionAuthority && <> <Badge tone="warning">{t.decisionAuthority}</Badge></>}
              {fromBundles.has(p) && <small> · {t.permFromBundle}</small>}{!o.grantable && <small> · {t.notGrantablePermission}</small>}</label>
            {about && <small id={id + '-d'} className="user-admin-perm-desc">{about}</small>}
          </li> })}</ul>
        <TechnicalDetails language={language}><span className="user-admin-perm-codes">{t.permCodes}: {list.map(p => <code key={p}>{p}</code>)}</span></TechnicalDetails>
      </details>)}
    </fieldset>
    <fieldset><legend>{t.vesselGrants}</legend>
      <div><input id={`${prefix}-twr`} type="checkbox" checked={value.tenantWideRead} disabled={!catalog.grantorTenantWideRead && !catalog.grantorTenantWideManage && !value.tenantWideRead}
        onChange={e => onChange({ ...value, tenantWideRead: e.target.checked })}/><label htmlFor={`${prefix}-twr`}>{t.tenantWideRead}</label></div>
      <div><input id={`${prefix}-twm`} type="checkbox" checked={value.tenantWideManage} disabled={!catalog.grantorTenantWideManage && !value.tenantWideManage}
        onChange={e => onChange({ ...value, tenantWideManage: e.target.checked })}/><label htmlFor={`${prefix}-twm`}>{t.tenantWideManage}</label></div>
      <div className="form-field"><label htmlFor={`${prefix}-company`}>{t.company}</label>
      <select id={`${prefix}-company`} value={value.activeCompanyId ?? ''} onChange={e => onChange({ ...value, activeCompanyId: e.target.value || null })}>
        <option value="">{t.none}</option>{catalog.companies.map(c => <option key={c.id} value={c.id}>{c.code} · {c.name}</option>)}</select></div>
      <ul className="user-admin-vessels">{catalog.vessels.map(v => { const grant = value.vesselGrants.find(g => g.vesselId === v.id), id = `${prefix}-v-${v.id}`
        const set = (next: VesselGrant | null) => onChange({ ...value, vesselGrants: [...value.vesselGrants.filter(g => g.vesselId !== v.id), ...next ? [next] : []] })
        return <li key={v.id} data-vessel={v.id}>
          <span className="form-inline-check"><input id={id} type="checkbox" checked={!!grant} onChange={e => set(e.target.checked ? { vesselId: v.id, canEdit: false } : null)}/>
            <label id={id + '-l'} htmlFor={id}>{v.code} · {v.name} <small>(<SystemValue value={v.kind}/>)</small></label></span>
          {/* The second choice of the vessel stands in its row from the start; it opens with the first one. */}
          <span className="form-inline-check"><input id={id + '-e'} type="checkbox" checked={!!grant?.canEdit} disabled={!grant} aria-describedby={id + '-l'} onChange={e => set({ vesselId: v.id, canEdit: e.target.checked })}/>
            <label htmlFor={id + '-e'}>{t.canEdit}</label></span>
        </li> })}</ul>
    </fieldset>
  </>
}

const emptyGrant: GrantInput = { bundles: [], permissions: [], tenantWideRead: false, tenantWideManage: false, activeCompanyId: null, vesselGrants: [] }
const sortedGrants = (g: VesselGrant[]) => [...g].sort((a, b) => a.vesselId.localeCompare(b.vesselId))

function CreateForm({ t, language, catalog, disabled, run, deliveryConfigured, lifetimeHours, onCancel }: { t: Copy; language: AppLocale; catalog: Catalog; disabled: boolean; run: (c: AdminCommand) => Promise<void>
  deliveryConfigured: boolean; lifetimeHours: number | null; onCancel: () => void }) {
  const pt = usePatternText(language)
  const [grant, setGrant] = useState<GrantInput>(emptyGrant)
  const [email, setEmail] = useState('')
  // IDENTITY-LOCAL-01: every account belongs to POSEIDON's own sign-in. The server takes only that issuer (the catalog names it) and
  // refuses an expected subject, so the person is asked for neither.
  const check = useFormAttempt([...email.trim() === '' || plausibleEmail(email.trim()) ? [] : [{ fieldId: 'ua-delivery-email', label: t.deliveryEmail, message: fieldErrorText({ x: ['invalid'] }, 'x') ?? '' }], ...bundleProblem(t, catalog, grant, 'ua-new')])
  return <RecordForm label={t.create} language={language}><form aria-label={t.create} noValidate className="form-sheet form-sheet--card" onSubmit={e => { e.preventDefault()
    if (!disabled && check.pass()) void run(userAdminApi.create(catalog.trustedIssuer, null, { ...grant, vesselGrants: sortedGrants(grant.vesselGrants) }, email.trim() || null)) }}>
    <InviteFlow stage="details"/>
    <Summary check={check}/>
    <p role="note">{t.idpNote}</p>
    <p role="note">{t.invitationNote}</p>
    {/* QA-013: the lifetime is read-only here; it is a system parameter. */}
    {lifetimeHours !== null && <p role="note" data-lifetime={lifetimeHours}>{fillText(t.lifetimeInfo, { hours: lifetimeHours })}{' '}
      <a href="/app/tenant-configuration/definitions/account.invite_hours" onClick={e => { e.preventDefault(); navigateTo('/app/tenant-configuration/definitions/account.invite_hours') }}>{t.lifetimeOpen}</a></p>}
    <div className="form-grid"><DeliveryEmailField t={t} id="ua-delivery-email" value={email} onChange={setEmail} configured={deliveryConfigured}/></div>
    <GrantFields t={t} catalog={catalog} value={grant} onChange={setGrant} prefix="ua-new" missing={check.shown.length > 0 && grant.bundles.length === 0}/>
    <RecordFormActions sticky label={t.create} problems={check.shown} language={language} start={<Button type="button" variant="outline" onClick={onCancel}>{pt('entity.cancel')}</Button>}
      submit={<Button type="submit" disabled={disabled}>{pt('form.save')}</Button>}/>
  </form></RecordForm>
}

// DESIGN-D6-20261206 (Kullanicilar "davet akışı"): account and roles → one-time link → the person accepts with their own identity provider.
// Expired, revoked or superseded invitations stop at the link step (blocked); acceptance is never assumed.
function InviteFlow({ stage }: { stage: 'details' | 'link' | 'accepted' | 'stopped' }) {
  const mc = useManageCopy()
  const state = (step: number): StepState => stage === 'accepted' ? 'done' : stage === 'details' ? (step === 0 ? 'current' : 'todo')
    : step === 0 ? 'done' : step === 1 ? (stage === 'stopped' ? 'blocked' : 'current') : 'todo'
  return <StepProgress label={mc.inviteFlow} showBar={false} steps={[{ key: 'details', label: mc.inviteDetails, state: state(0) }, { key: 'link', label: mc.inviteLink, state: state(1) },
    { key: 'accept', label: mc.inviteAccept, state: state(2) }]}/>
}

function Section({ label, children }: { label: string; children: ReactNode }) { return <section aria-label={label}><h3>{label}</h3>{children}</section> }

// USER-ADMIN-02: invitation state, the one-time link (copy) and a reissue. The link is shown only right after it was
// issued; afterwards the server holds only a hash, so a new link means a reissue that invalidates the previous one.
function InvitationPanel({ t, m, issued, canManage, disabled, run, deliveryConfigured }: { t: Copy; m: MemberSummary; issued: IssuedLink | null; canManage: boolean
  disabled: boolean; run: (c: AdminCommand) => Promise<void>; deliveryConfigured: boolean }) {
  const [copied, setCopied] = useState<'' | 'copied' | 'failed'>(''), [email, setEmail] = useState('')
  const emailOk = email.trim() === '' || plausibleEmail(email.trim())
  if (!m.invitationState) return null
  const copy = async () => {
    if (!issued) return
    try { await navigator.clipboard.writeText(issued.link); setCopied('copied') } catch { setCopied('failed') }
  }
  return <Section label={t.invitation}>
    <InviteFlow stage={m.invitationState === 'Accepted' ? 'accepted' : m.invitationState === 'Pending' ? 'link' : 'stopped'}/>
    <p data-invitation-state={m.invitationState}>{word(t, 'invitation_' + m.invitationState)}
      {m.invitationExpiresAt && m.status === 'Invited' && <> · {t.invitationExpires} <DateTimeText value={m.invitationExpiresAt}/></>}
      {m.invitationSubjectExpected && <> · {t.invitationSubjectBound}</>}</p>
    {m.invitationDeliveryState && <p data-delivery-state={m.invitationDeliveryState}>{t.delivery}: {word(t, 'delivery_' + m.invitationDeliveryState)}
      {m.invitationDeliveryState === 'SENT' && <> · <small>{t.deliverySentNote}</small></>}
      {(m.invitationDeliveryState === 'FAILED' || m.invitationDeliveryState === 'NOT_CONFIGURED') && m.status === 'Invited' && <> · <small>{t.deliveryFallbackNote}</small></>}</p>}
    {m.status === 'Invited' && <p><small>{t.invitationPendingNote}</small></p>}
    {issued && m.status === 'Invited' && <div data-state="invitation-link">
      <label htmlFor="ua-invitation-link">{t.invitationLink}</label>
      <input id="ua-invitation-link" readOnly value={issued.link} aria-describedby="ua-invitation-link-hint" onFocus={e => e.currentTarget.select()}/>
      <small id="ua-invitation-link-hint">{t.invitationLinkHint}</small>
      <EnterpriseActions align="start" aria-label={t.invitationLink}>
        <Button type="button" onClick={() => void copy()}>{t.copyInvitationLink}</Button>
      </EnterpriseActions>
      {copied && <p role="status" data-copy={copied}>{copied === 'copied' ? t.invitationCopied : t.invitationCopyFailed}</p>}
    </div>}
    {canManage && m.status === 'Invited' && <>
      <div className="form-sheet"><div className="form-grid"><DeliveryEmailField t={t} id="ua-reissue-email" value={email} onChange={setEmail} configured={deliveryConfigured}/></div></div>
      <EnterpriseActions align="start" aria-label={t.invitation}>
        <Button type="button" variant="outline" disabled={disabled || !emailOk}
          onClick={() => void run(userAdminApi.reissueInvitation(m.id, m.version, email.trim() || null))}>{t.reissueInvitation}</Button>
      </EnterpriseActions></>}
  </Section>
}

function MemberDetail({ t, language, catalog, access, delegations, active, known, disabled, run, open, issued, deliveryConfigured, startEditing }: { startEditing: boolean; t: Copy; language: AppLocale
  catalog: Catalog; access: MemberAccess; delegations: Delegation[]; active: MemberSummary[]; known: MemberSummary[]; disabled: boolean
  run: (c: AdminCommand) => Promise<void>; open: (id: string) => void; issued: IssuedLink | null; deliveryConfigured: boolean }) {
  const m = access.membership
  // Grantors and delegation parties by name; an account the server did not label reads "no name" with a short reference.
  const grantor = (account: string | null) => { if (account === null) return t.grantedByOperator
    if (account.toLowerCase() === catalog.actorId.toLowerCase()) return t.you
    const p = access.people?.find(x => x.accountId === account)
    return p ? memberName(t, p, language) : personLabel(account, { locale: language }) }
  const member = (membership: string) => { const x = [m, ...active, ...known].find(y => y.id === membership)
    return x ? memberName(t, x, language) : personLabel(membership, { locale: language }) }
  const vessel = (id: string) => catalog.vessels.find(v => v.id === id)
  const company = access.activeCompanyId ? catalog.companies.find(c => c.id === access.activeCompanyId) : null
  const [editing, setEditing] = useState(startEditing && access.editable), editor = useRef<HTMLDivElement>(null)
  useEffect(() => { if (startEditing) editor.current?.scrollIntoView?.({ block: 'start' }) }, [startEditing])
  const [grant, setGrant] = useState<GrantInput>(() => ({ bundles: [...m.bundles], permissions: [...access.individualPermissions], tenantWideRead: m.tenantWideRead,
    tenantWideManage: m.tenantWideManage, activeCompanyId: access.activeCompanyId, vesselGrants: access.vesselGrants.map(v => ({ ...v })) }))
  const check = useFormAttempt(bundleProblem(t, catalog, grant, 'ua-edit')), pt = usePatternText(language)
  const transition = (action: 'suspend' | 'resume' | 'revoke' | 'security-suspend') => void run(userAdminApi.transition(m.id, action, m.version))
  return <>
    <section aria-label={t.summary} data-member={m.id}>
      {/* QA-014 (UAT 29.12.2026): name, e-mail, role, scope and status; one status badge. The account id, record source, status
          reason code and the revisions are support facts, folded under "Support details". */}
      <p><MemberBadges t={t} m={m}/>{m.administrator && <> · {t.admin}</>}{m.self && <> · {t.you}</>}</p>
      <dl className="user-admin-facts">
        {m.loginEmail && <><dt>{t.field_deliveryEmail}</dt><dd><bdi dir="ltr">{m.loginEmail}</bdi></dd></>}
        <dt>{t.statusSince}</dt><dd><DateTimeText value={m.statusChangedAt}/></dd>
        <dt>{t.managedBy}</dt><dd>{word(t, 'managed_' + m.managedBy)}</dd>
        <dt>{t.bundles}</dt><dd>{m.bundles.length ? m.bundles.map(b => bundleLabel(t, b)).join(', ') : t.none}</dd>
        <dt>{t.tenantWideRead}</dt><dd>{m.tenantWideRead ? '✓' : '—'}</dd>
        <dt>{t.tenantWideManage}</dt><dd>{m.tenantWideManage ? '✓' : '—'}</dd>
        <dt>{t.company}</dt><dd>{company ? `${company.code} · ${company.name}` : access.activeCompanyId ? <SystemValue value={access.activeCompanyId}/> : t.none}</dd>
      </dl>
      <TechnicalDetails language={language} summary={t.supportFacts}><dl className="user-admin-facts" data-state="support-facts">
        <dt>{t.account}</dt><dd><bdi dir="ltr"><SystemValue value={m.accountId}/></bdi></dd>
        <dt>{t.source}</dt><dd><bdi dir="ltr">{m.source}</bdi></dd>
        <dt>{t.statusReason}</dt><dd><bdi dir="ltr">{m.statusReason}</bdi></dd>
        <dt>{t.accessRevision}</dt><dd>{m.accessRevision}</dd>
        {m.grantRevision !== null && <><dt>{t.grantRevision}</dt><dd>{m.grantRevision}</dd></>}
      </dl></TechnicalDetails>
      <p><a href={`/app/audit?resourceId=${m.id}`}>{t.auditOpen}</a></p>
    </section>
    <InvitationPanel t={t} m={m} issued={issued} canManage={catalog.canManage} disabled={disabled} run={run} deliveryConfigured={deliveryConfigured}/>
    {/* IDENTITY-LOCAL-01: the login, profile, access-by-source and login-as side of this member's account (collapsed until opened). */}
    <AccountIdentityPanel key={m.accountId} accountId={m.accountId} displayName={memberName(t, m, language)} self={m.self} canManage={catalog.canManage}
      companies={catalog.companies} language={language}/>
    <Section label={t.vesselGrants}>
      {access.vesselGrants.length === 0 ? <p data-state="empty">{t.none}</p> : <ul>{access.vesselGrants.map(g => { const v = vessel(g.vesselId)
        return <li key={g.vesselId} data-vessel={g.vesselId}>{v ? `${v.code} · ${v.name}` : <SystemValue value={g.vesselId}/>} · {g.canEdit ? t.canEdit : t.readOnly}</li> })}</ul>}
    </Section>
    <Section label={t.effectivePermissions}><PermissionGroups t={t} catalog={catalog} codes={access.permissions}/></Section>
    {access.individualPermissions.length > 0 && <Section label={t.individualPermissions}><PermissionGroups t={t} catalog={catalog} codes={access.individualPermissions}/></Section>}
    {catalog.canManage && <Section label={t.lifecycle}>
      <p><small>{t.lifecycleNote}</small></p>
      <EnterpriseActions align="start" aria-label={t.lifecycle}>
        {m.status === 'Active' && !m.self && <Button type="button" variant="outline" disabled={disabled} onClick={() => transition('suspend')}>{t.suspend}</Button>}
        {m.status === 'Suspended' && <Button type="button" variant="outline" disabled={disabled} onClick={() => transition('resume')}>{t.resume}</Button>}
        {m.status !== 'Revoked' && !m.self && <ConfirmAction variant="destructive" disabled={disabled} language={language} onConfirm={() => transition('revoke')}
          label={m.status === 'Invited' ? t.revokeInvitation : t.revokeMembership} description={t.revokeConfirm}/>}
        {m.status === 'Active' && catalog.canSecuritySuspend && <Button type="button" variant="destructive" disabled={disabled} onClick={() => transition('security-suspend')}>{t.securitySuspend}</Button>}
      </EnterpriseActions>
    </Section>}
    <div ref={editor}><Section label={t.editGrant}>
      {!access.editable ? <p role="note" data-state="edit-blocked" data-reason={access.editBlockedReason ?? ''}>{word(t, 'blocked_' + access.editBlockedReason)}</p>
        : !editing ? <Button type="button" disabled={disabled} onClick={() => setEditing(true)}>{t.editGrant}</Button>
        : <RecordForm label={t.editGrant} language={language}><form aria-label={t.editGrant} noValidate className="form-sheet form-sheet--card" onSubmit={e => { e.preventDefault()
            if (!disabled && m.grantRevision !== null && check.pass()) void run(userAdminApi.updateGrant(m.id, m.grantRevision, { ...grant, vesselGrants: sortedGrants(grant.vesselGrants) })) }}>
          <Summary check={check}/>
          <GrantFields t={t} catalog={catalog} value={grant} onChange={setGrant} prefix="ua-edit" missing={check.shown.length > 0}/>
          <RecordFormActions sticky label={t.editGrant} problems={check.shown} language={language} start={<Button type="button" variant="outline" onClick={() => setEditing(false)}>{pt('entity.cancel')}</Button>}
            submit={<Button type="submit" disabled={disabled}>{pt('form.save')}</Button>}/>
        </form></RecordForm>}
    </Section></div>
    <Section label={t.history}>
      {access.history.length === 0 ? <p data-state="empty">{t.noHistory}</p> : <ol reversed>{access.history.map(h => <li key={h.revision} data-revision={h.revision}>
        {t.revision} {h.revision} · <DateTimeText value={h.createdAt}/> · {t.grantedBy} <span data-granted-by={h.grantedBy ?? 'operator'}>{grantor(h.grantedBy)}</span> ·{' '}
        {h.bundles.map(b => bundleLabel(t, b)).join(', ')} · {t.permissionCount}: {h.permissionCount} · {t.vesselCount}: {h.vesselGrantCount}
        {h.tenantWideRead && <> · {t.tenantWideRead}</>}{h.tenantWideManage && <> · {t.tenantWideManage}</>}</li>)}</ol>}
    </Section>
    <Section label={t.delegations}>
      <p><small>{t.delegationNote}</small></p>
      {delegations.length === 0 ? <p data-state="empty">{t.noDelegations}</p> : <ul>{delegations.map(d => <li key={d.id} data-delegation={d.id} data-state={d.state}>
        {t.delegator} <Button type="button" variant="link" onClick={() => open(d.delegatorMembershipId)}>{member(d.delegatorMembershipId)}</Button> →{' '}
        {t.delegate} <Button type="button" variant="link" onClick={() => open(d.delegateMembershipId)}>{member(d.delegateMembershipId)}</Button>{' '}
        <Badge tone={d.state === 'Effective' ? 'info' : d.state === 'Pending' ? 'neutral' : 'warning'}>{d.state}</Badge>
        <p>{word(t, 'reason_' + d.reasonCode)} · <DateTimeText value={d.validFrom}/> – <DateTimeText value={d.validUntil}/> · {d.permissions.map(p => permissionName(p, language)).join(', ')}</p>
        {catalog.canManage && d.status === 'Active' && <Button type="button" variant="outline" disabled={disabled} onClick={() => void run(userAdminApi.revokeDelegation(d.id, d.version))}>{t.revoke}</Button>}
      </li>)}</ul>}
      {catalog.canManage && m.status === 'Active' && !m.self && <DelegationForm t={t} language={language} catalog={catalog} access={access} active={active} disabled={disabled} run={run}/>}
    </Section>
  </>
}

function DelegationForm({ t, language, catalog, access, active, disabled, run }: { t: Copy; language: AppLocale; catalog: Catalog; access: MemberAccess; active: MemberSummary[]
  disabled: boolean; run: (c: AdminCommand) => Promise<void> }) {
  const source = access.membership
  const delegable = new Set(catalog.permissions.filter(p => p.delegable).map(p => p.code))
  const offered = access.permissions.filter(p => delegable.has(p))
  const candidates = active.filter(x => x.id !== source.id && !x.self)
  const [delegate, setDelegate] = useState(''), [permissions, setPermissions] = useState<string[]>([]), [from, setFrom] = useState(''), [until, setUntil] = useState('')
  const [reason, setReason] = useState(''), [useCompany, setUseCompany] = useState(false), [vessels, setVessels] = useState<VesselGrant[]>([])
  const validFrom = localToIso(from), validUntil = localToIso(until)
  const need = (missing: boolean, fieldId: string, label: string) => missing ? [{ fieldId, label, message: requiredText() }] : []
  const check = useFormAttempt([...need(!delegate, 'ua-d-delegate', t.delegate), ...need(permissions.length === 0, `ua-d-p-${offered[0]}`, t.delegationPermissions), ...need(!validFrom, 'ua-d-from', t.validFrom), ...need(!validUntil, 'ua-d-until', t.validUntil),
    ...need(!reason, 'ua-d-reason', t.reason), ...need(!useCompany && vessels.length === 0, access.vesselGrants[0] ? `ua-d-v-${access.vesselGrants[0].vesselId}` : 'ua-d-company', t.vesselGrants)])
  const wrong = (id: string) => invalidProps(check.of(id), id + '-error'), note = (id: string) => <FieldError id={id + '-error'} message={check.of(id)}/>
  const pt = usePatternText(language)
  const reset = () => { setDelegate(''); setPermissions([]); setFrom(''); setUntil(''); setReason(''); setUseCompany(false); setVessels([]) }
  return <RecordForm label={t.createDelegation} language={language}><form aria-label={t.createDelegation} noValidate className="form-sheet form-sheet--card" onSubmit={e => { e.preventDefault()
    if (!disabled && check.pass()) void run(userAdminApi.delegate(source.id, { delegateMembershipId: delegate, permissions: [...permissions].sort(), validFrom: validFrom!, validUntil: validUntil!,
      reasonCode: reason, companyId: useCompany ? access.activeCompanyId : null, vesselScope: sortedGrants(vessels) })) }}>
    <h4>{t.createDelegation}</h4>
    <Summary check={check}/>
    <div className="form-grid"><div className="form-field"><label htmlFor="ua-d-delegate">{t.delegate}</label>
    <select id="ua-d-delegate" {...wrong('ua-d-delegate')} required value={delegate} onChange={e => setDelegate(e.target.value)}><option value="">—</option>
      {candidates.map(c => <option key={c.id} value={c.id}>{memberName(t, c, language)} ({shortId(c.accountId)}) · {c.bundles.map(b => bundleLabel(t, b)).join(', ') || word(t, 'managed_' + c.managedBy)}</option>)}</select>{note('ua-d-delegate')}</div>
    <fieldset className="form-choices"><legend>{t.delegationPermissions}</legend>{note(`ua-d-p-${offered[0]}`)}
      {offered.length === 0 ? <p data-state="empty">{t.noPermissions}</p> : offered.map(p => <div key={p}>
        <input id={`ua-d-p-${p}`} type="checkbox" checked={permissions.includes(p)}
          onChange={e => setPermissions(list => e.target.checked ? [...list, p] : list.filter(x => x !== p))}/><label htmlFor={`ua-d-p-${p}`}>{permissionName(p, language)}</label></div>)}
    </fieldset>
    <div className="form-field"><label htmlFor="ua-d-from">{t.validFrom}</label><input id="ua-d-from" type="datetime-local" required {...wrong('ua-d-from')} value={from} onChange={e => setFrom(e.target.value)}/>{note('ua-d-from')}</div>
    <div className="form-field"><label htmlFor="ua-d-until">{t.validUntil}</label><input id="ua-d-until" type="datetime-local" required {...wrong('ua-d-until')} value={until} onChange={e => setUntil(e.target.value)}/>{note('ua-d-until')}</div>
    <div className="form-field"><label htmlFor="ua-d-reason">{t.reason}</label>
    <select id="ua-d-reason" {...wrong('ua-d-reason')} required value={reason} onChange={e => setReason(e.target.value)}><option value="">—</option>
      {catalog.delegationReasons.map(r => <option key={r} value={r}>{word(t, 'reason_' + r)}</option>)}</select>{note('ua-d-reason')}</div>
    {access.activeCompanyId && <div className="form-field"><input id="ua-d-company" type="checkbox" checked={useCompany} onChange={e => setUseCompany(e.target.checked)}/>
      <label htmlFor="ua-d-company">{t.company}</label></div>}
    {access.vesselGrants.length > 0 && <fieldset className="form-choices"><legend>{t.vesselGrants}</legend>{note(`ua-d-v-${access.vesselGrants[0].vesselId}`)}{access.vesselGrants.map(g => { const v = catalog.vessels.find(x => x.id === g.vesselId)
      const chosen = vessels.find(x => x.vesselId === g.vesselId)
      return <div key={g.vesselId}>
        <input id={`ua-d-v-${g.vesselId}`} type="checkbox" checked={!!chosen}
          onChange={e => setVessels(list => e.target.checked ? [...list, { vesselId: g.vesselId, canEdit: false }] : list.filter(x => x.vesselId !== g.vesselId))}/>
        <label htmlFor={`ua-d-v-${g.vesselId}`}>{v ? `${v.code} · ${v.name}` : g.vesselId}</label>
        {chosen && g.canEdit && <> <input id={`ua-d-ve-${g.vesselId}`} type="checkbox" checked={chosen.canEdit}
          onChange={e => setVessels(list => list.map(x => x.vesselId === g.vesselId ? { ...x, canEdit: e.target.checked } : x))}/>
          <label htmlFor={`ua-d-ve-${g.vesselId}`}>{t.canEdit}</label></>}
      </div> })}</fieldset>}</div>
    <RecordFormActions label={t.createDelegation} language={language} start={<Button type="button" variant="outline" disabled={disabled} onClick={reset}>{pt('entity.cancel')}</Button>}
      submit={<Button type="submit" disabled={disabled}>{t.createDelegation}</Button>}/>
  </form></RecordForm>
}
