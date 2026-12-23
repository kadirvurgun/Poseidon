import { useCallback, useEffect, useState } from 'react'
import { Button } from '../components/ui/button'
import { Badge } from '../components/ui/badge'
import { DefinitionFacts, DefinitionGrid, DefinitionPanel } from '../components/patterns/DefinitionGrid'
import { usePatternText } from '../components/patterns/text'
import { RecordFormActions, RecordFormSection } from '../components/patterns/RecordForm'
import { localizedCopy, localizedText } from '../i18n/messages'
import { useAppLanguage, type Locale } from '../i18n'
import { ApiError } from '../product/api'
import { EnterpriseChrome } from '../product/EnterpriseChrome'
import { EnterprisePageHeader, RefreshButton } from '../product/EnterprisePatterns'
import { navigateTo } from '../product/app-navigation'
import { useOnline } from '../product/UatWorkspace'
import { readIdentitySession, type IdentitySession, type TenancyMode } from './identity-http'
import { identitySharedCopy, problemMessage, type SharedCopy } from './identity-ui'
import { platformApi, validTenantCode, type PlatformSettings, type PlatformTenant } from './platform-api'

// IDENTITY-LOCAL-01 WP-E "Kiracı ve platform yönetimi" (/app/platform-admin; IDN-11). The platform operator chooses SaaS
// (MultiTenant: organisation code at sign-in, many tenants) or on-prem (SingleTenant: one tenant, no organisation field).
// The server enforces isolation in both modes and refuses impossible switches; the page explains and asks for confirmation.
export const platformCopy = localizedCopy('PlatformAdmin_tsx_copy')
type Copy = (typeof platformCopy)[Locale]
type Data = { settings: PlatformSettings; tenants: PlatformTenant[] }
type Notice = { tone: 'success' | 'error'; text: string } | null

export function PlatformAdminWorkspace() {
  const [lang, setLanguage] = useAppLanguage(), t = platformCopy[lang], shared = identitySharedCopy[lang]
  const title = localizedText(lang, 'pairs.m_1d0c1a0000000003')
  const [user, setUser] = useState<IdentitySession | null>(null)
  const [key, setKey] = useState(0)
  const [load, setLoad] = useState<{ state: 'loading' } | { state: 'ready'; data: Data } | { state: 'error'; error: unknown }>({ state: 'loading' })
  const [busy, setBusy] = useState(false), [notice, setNotice] = useState<Notice>(null), [conflict, setConflict] = useState(false)
  const offline = useOnline()
  useEffect(() => { document.title = `POSEIDON · ${title}` }, [title])
  useEffect(() => {
    const c = new AbortController()
    readIdentitySession(c.signal).then(s => { if (!c.signal.aborted) setUser(s) }).catch(() => { /* The chrome shows its own state. */ })
    return () => c.abort()
  }, [])
  useEffect(() => {
    const c = new AbortController()
    ;(async () => {
      await Promise.resolve()
      if (c.signal.aborted) return
      setLoad({ state: 'loading' })
      try {
        const [settings, tenants] = await Promise.all([platformApi.settings(c.signal), platformApi.tenants(c.signal)])
        if (!c.signal.aborted) setLoad({ state: 'ready', data: { settings, tenants } })
      } catch (error) { if (!c.signal.aborted) setLoad({ state: 'error', error }) }
    })()
    return () => c.abort()
  }, [key])
  const reload = useCallback(() => { setConflict(false); setKey(k => k + 1) }, [])
  const run = useCallback(async (action: (signal: AbortSignal) => Promise<unknown>, done: string) => {
    if (busy) return false
    setBusy(true); setNotice(null); setConflict(false)
    const c = new AbortController(), timer = setTimeout(() => c.abort(), 15000)
    try { await action(c.signal); setNotice({ tone: 'success', text: done }); setKey(k => k + 1); return true }
    catch (e) {
      if (e instanceof ApiError && (e.status === 412 || e.status === 409 && /version|changed|stale/.test(e.code))) setConflict(true)
      else setNotice({ tone: 'error', text: problemMessage(e, shared, t) })
      return false
    } finally { clearTimeout(timer); setBusy(false) }
  }, [busy, shared, t])
  const forbidden = load.state === 'error' && load.error instanceof ApiError && (load.error.status === 403 || load.error.status === 401)
  return <div className="product-shell enterprise-shell platform-admin-workspace">
    <EnterpriseChrome session={user} language={lang} onLanguageChange={setLanguage} onNavigate={href => navigateTo(href)} title={title} mainId="platform-main"/>
    <main id="platform-main" tabIndex={-1} aria-busy={load.state === 'loading' || busy} data-testid="platform-admin">
      <EnterprisePageHeader eyebrow={t.eyebrow} title={title} description={t.intro}
        actions={<RefreshButton disabled={busy || offline} onClick={reload} label={t.refresh}/>}/>
      {offline && <p role="status" className="identity-note">{shared.offline}</p>}
      {notice && <p role={notice.tone === 'error' ? 'alert' : 'status'} className={notice.tone === 'error' ? 'identity-alert' : 'identity-success'}>{notice.text}</p>}
      {conflict && <div role="alert" data-state="conflict" className="identity-alert"><p style={{ margin: 0 }}>{shared.conflict}</p>
        <Button type="button" variant="outline" onClick={reload}>{shared.reload}</Button></div>}
      {load.state === 'loading' && <p role="status">{shared.loading}</p>}
      {load.state === 'error' && <div role="alert" data-state={forbidden ? 'forbidden' : 'error'}>
        <p className="identity-alert">{forbidden ? t.forbidden : problemMessage(load.error, shared, t)}</p>
        {!forbidden && <Button type="button" variant="outline" onClick={reload}>{shared.retry}</Button>}</div>}
      {load.state === 'ready' && <>
        <ModeSection key={`${load.data.settings.tenancyMode}-${load.data.settings.version}-${load.data.settings.defaultTenantId}`} t={t} shared={shared}
          data={load.data} disabled={busy || offline} run={run}/>
        <TenantsSection t={t} shared={shared} data={load.data} disabled={busy || offline} run={run}/>
      </>}
    </main>
  </div>
}

type Run = (action: (signal: AbortSignal) => Promise<unknown>, done: string) => Promise<boolean>

function ModeSection({ t, shared, data, disabled, run }: { t: Copy; shared: SharedCopy; data: Data; disabled: boolean; run: Run }) {
  const { settings, tenants } = data
  const [mode, setMode] = useState<TenancyMode>(settings.tenancyMode)
  const [defaultTenant, setDefaultTenant] = useState(settings.defaultTenantId ?? '')
  const [confirming, setConfirming] = useState(false)
  const active = tenants.filter(x => x.status === null || x.status === 'Active')
  const changed = mode !== settings.tenancyMode || (defaultTenant || null) !== settings.defaultTenantId
  // Switching to on-prem needs exactly one active tenant (server-enforced; shown here before the request).
  const blocked = mode === 'SingleTenant' && settings.tenancyMode !== 'SingleTenant' && active.length !== 1
  const save = () => run(signal => platformApi.saveSettings({ tenancyMode: mode, defaultTenantId: defaultTenant || null, expectedVersion: settings.version }, signal), t.modeSaved)
    .then(() => setConfirming(false))
  return <section className="identity-section" aria-labelledby="platform-mode">
    <h2 id="platform-mode">{t.modeTitle}</h2>
    <p>{t.currentMode} <Badge tone="info" data-mode={settings.tenancyMode}>{settings.tenancyMode === 'MultiTenant' ? t.multi : t.single}</Badge></p>
    <div className="form-sheet identity-form"><RecordFormSection fieldset columns disabled={disabled} title={t.modeLegend}>
      {(['MultiTenant', 'SingleTenant'] as const).map(m => <label key={m} className="identity-choice" style={{ display: 'grid', gridTemplateColumns: 'auto 1fr', gap: '4px 10px', alignItems: 'start' }}>
        <input type="radio" name="tenancy-mode" value={m} checked={mode === m} onChange={() => { setMode(m); setConfirming(false) }}/>
        <span><strong>{m === 'MultiTenant' ? t.multi : t.single}</strong><br/><small className="identity-hint">{m === 'MultiTenant' ? t.multiExplain : t.singleExplain}</small></span>
      </label>)}
      <div className="form-field identity-field">
        <label htmlFor="platform-default">{t.defaultTenant}</label>
        <select id="platform-default" value={defaultTenant} onChange={e => { setDefaultTenant(e.target.value); setConfirming(false) }}>
          <option value="">{t.noDefault}</option>
          {active.map(x => <option key={x.id} value={x.id}>{x.name} ({x.code})</option>)}
        </select>
        <small className="identity-hint">{t.defaultHint}</small>
      </div>
    </RecordFormSection></div>
    {blocked && <p role="alert" className="identity-alert" data-code="tenancy_multiple_tenants">{t.code_tenancy_multiple_tenants}</p>}
    {changed && !confirming && <RecordFormActions label={t.modeTitle} submit={<Button type="button" disabled={disabled || blocked} onClick={() => setConfirming(true)}>{t.reviewChange}</Button>}/>}
    {changed && confirming && <div role="alertdialog" aria-labelledby="platform-confirm-title" aria-describedby="platform-confirm-body" className="identity-note">
      <p id="platform-confirm-title"><strong>{t.confirmTitle}</strong></p>
      <p id="platform-confirm-body">{mode !== settings.tenancyMode ? mode === 'MultiTenant' ? t.confirmToMulti : t.confirmToSingle : t.confirmDefault}</p>
      <RecordFormActions label={t.confirmTitle} start={<Button type="button" variant="outline" onClick={() => setConfirming(false)}>{shared.cancel}</Button>}
        submit={<Button type="button" disabled={disabled} onClick={() => void save()}>{t.confirm}</Button>}/>
    </div>}
  </section>
}

// DEF-GRID-20261215: the tenants on the standard definition grid (New / View / Edit). A tenant owns every record of an organisation, so
// the page offers no delete; suspending or erasing one is an operator procedure, not a button here.
function TenantsSection({ t, shared, data, disabled, run }: { t: Copy; shared: SharedCopy; data: Data; disabled: boolean; run: Run }) {
  const { settings, tenants } = data, pt = usePatternText()
  const [code, setCode] = useState(''), [name, setName] = useState(''), [problem, setProblem] = useState('')
  const [selected, setSelected] = useState<string | null>(null), [mode, setMode] = useState<'view' | 'edit' | 'new'>('view')
  const single = settings.tenancyMode === 'SingleTenant', row = tenants.find(x => x.id === selected) ?? null
  const open = (next: typeof mode, tenant: PlatformTenant | null) => { setProblem(''); setCode(''); setName(tenant?.name ?? ''); setSelected(tenant?.id ?? null); setMode(next) }
  const close = () => open('view', null)
  const create = async () => {
    const c = code.trim().toLowerCase(), n = name.trim()
    if (!validTenantCode(c)) { setProblem(t.codeInvalid); return }
    if (!n) { setProblem(t.nameRequired); return }
    setProblem('')
    if (await run(signal => platformApi.createTenant({ code: c, name: n }, signal), t.tenantCreated)) close()
  }
  const rename = async (tenant: PlatformTenant) => {
    if (!name.trim()) { setProblem(t.nameRequired); return }
    setProblem('')
    if (await run(signal => platformApi.renameTenant(tenant.id, { name: name.trim(), expectedVersion: tenant.version }, signal), t.tenantRenamed)) setMode('view')
  }
  const isDefault = (x: PlatformTenant) => settings.defaultTenantId === x.id ? <Badge tone="info">{t.defaultBadge}</Badge> : null
  const failure = problem && <p role="alert" className="identity-alert">{problem}</p>
  const buttons = (submit: string, cancel: () => void) => <RecordFormActions label={submit} start={<Button type="button" variant="outline" onClick={cancel}>{shared.cancel}</Button>}
    submit={<Button type="submit" disabled={disabled}>{submit}</Button>}/>
  const nameField = <div className="form-field identity-field"><label htmlFor="tenant-name">{t.tenantName}</label>
    <input id="tenant-name" value={name} maxLength={200} onChange={e => setName(e.target.value)}/></div>
  const panel = mode === 'new' ? <DefinitionPanel title={t.createTitle} eyebrow={t.tenantsTitle} onClose={close}>{failure}
      <form className="form-sheet identity-form" aria-label={t.createTitle} onSubmit={e => { e.preventDefault(); void create() }}>
        <div className="form-grid"><div className="form-field identity-field"><label htmlFor="tenant-code">{t.tenantCode}</label>
          <input id="tenant-code" value={code} maxLength={40} autoCapitalize="none" spellCheck={false} onChange={e => setCode(e.target.value)} aria-describedby="tenant-code-hint"/>
          <small id="tenant-code-hint" className="identity-hint">{t.codeHint}</small></div>
        {nameField}</div>{buttons(t.create, close)}
      </form></DefinitionPanel>
    : row && mode === 'edit' ? <DefinitionPanel key={row.id + 'edit'} title={row.name} eyebrow={t.tenantsTitle} code={row.code} onClose={close}>{failure}
      <form className="form-sheet identity-form" aria-label={t.rename} onSubmit={e => { e.preventDefault(); void rename(row) }}><div className="form-grid">{nameField}</div>{buttons(shared.save, () => open('view', row))}</form></DefinitionPanel>
    : row ? <DefinitionPanel key={row.id} title={row.name} eyebrow={t.tenantsTitle} code={row.code} onClose={close} testId="tenant-detail"
        actions={<Button type="button" variant="outline" disabled={disabled} onClick={() => open('edit', row)}>{pt('entity.command.edit')}</Button>}>
        <DefinitionFacts items={[{ key: 'code', label: t.tenantCode, value: row.code }, { key: 'status', label: t.tenantStatus, value: row.status ?? '—' }]}/>{isDefault(row)}</DefinitionPanel>
    : undefined
  return <section className="identity-section identity-section--grid" aria-labelledby="platform-tenants">
    <h2 id="platform-tenants">{t.tenantsTitle}</h2>
    <p className="identity-hint">{single ? t.tenantsSingleHint : t.tenantsMultiHint}</p>
    {single && <p className="identity-note" data-code="single_tenant_mode">{t.code_single_tenant_mode}</p>}
    <DefinitionGrid id="platform-tenants" label={t.tenantsTitle} rows={tenants} rowKey={x => x.id} rowTitle={x => x.name} titleHeader={t.tenantName}
      columns={[{ key: 'code', header: t.tenantCode, cell: x => <bdi dir="ltr">{x.code}</bdi>, value: x => x.code }, { key: 'status', header: t.tenantStatus, cell: x => x.status ?? '—', value: x => x.status },
        { key: 'default', header: t.defaultTenant, value: x => settings.defaultTenantId === x.id, cell: x => isDefault(x) ?? '—' }]}
      selected={selected} onSelect={id => open('view', tenants.find(x => x.id === id) ?? null)} empty={shared.empty} exportName="kiracilar" panel={panel}
      commands={[{ key: 'new', kind: 'new', disabledReason: () => single ? t.code_single_tenant_mode : disabled ? shared.loading : null, run: () => open('new', null) },
        { key: 'edit', kind: 'edit', disabledReason: () => disabled ? shared.loading : null, run: rows => open('edit', rows[0]) }]}/>
  </section>
}
