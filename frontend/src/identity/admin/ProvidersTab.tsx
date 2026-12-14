import { useState } from 'react'
import { Button } from '../../components/ui/button'
import { Badge } from '../../components/ui/badge'
import type { Locale } from '../../i18n'
import { defaultAuthority, identityAdminApi, providerKinds, type Provider, type ProviderCommand, type ProviderKind } from '../identity-admin-api'
import { copyText, identitySharedCopy, word } from '../identity-ui'
import { CommandNotice, ReadState, identityAdminCopy, useCommand, useRead, type AdminCopy } from './admin-shared'

// IDENTITY-LOCAL-01 IDN-07 "Giriş sağlayıcıları": Google, Microsoft Entra, generic OIDC and LDAP directories of this tenant.
// The client secret / bind password is write-only: never read back (the server only says whether one is stored), sent only
// when typed, removed only with the explicit "clear" choice. An edit resends every field with the row version (If-Match).
export const callbackUrl = () => `${window.location.origin}/api/v1/auth/external/callback`
const microsoftTenant = (authority: string | null) => /^https:\/\/login\.microsoftonline\.com\/([^/]+)\/v2\.0\/?$/.exec(authority ?? '')?.[1] ?? ''

export function ProvidersTab({ language }: { language: Locale }) {
  const t = identityAdminCopy[language], shared = identitySharedCopy[language]
  const list = useRead(signal => identityAdminApi.providers(signal), [])
  const [editing, setEditing] = useState<Provider | 'new' | null>(null)
  const cmd = useCommand()
  const [tests, setTests] = useState<Record<string, string>>({})
  const [copied, setCopied] = useState<'' | 'ok' | 'failed'>('')
  const test = async (p: Provider) => {
    const result = await cmd.run(signal => identityAdminApi.testProvider(p.id, signal), 'tested')
    if (result !== undefined) setTests(x => ({ ...x, [p.id]: result }))
  }
  return <div className="identity-section" data-testid="identity-providers">
    <p>{t.providersIntro}</p>
    <div className="identity-note">
      <p><strong>{t.redirectUri}</strong></p>
      <p><code data-testid="redirect-uri">{callbackUrl()}</code></p>
      <p className="identity-hint">{t.redirectUriHint}</p>
      <Button type="button" size="sm" variant="outline" onClick={() => void copyText(callbackUrl()).then(ok => setCopied(ok ? 'ok' : 'failed'))}>{shared.copy}</Button>
      {copied && <span role="status"> {copied === 'ok' ? shared.copied : shared.copyFailed}</span>}
    </div>
    <CommandNotice state={cmd} language={language} t={t} onReload={list.reload}/>
    <ReadState loading={list.loading} error={list.error} language={language} onRetry={list.reload}/>
    {list.value && <>
      {list.value.length === 0 ? <p data-state="empty">{t.providersEmpty}</p> : <table className="identity-table">
        <thead><tr><th scope="col">{t.name}</th><th scope="col">{t.providerKind}</th><th scope="col">{t.status}</th><th scope="col">{t.providerLinks}</th><th scope="col"><span className="sr-only">{t.actions}</span></th></tr></thead>
        <tbody>{list.value.map(p => <tr key={p.id} data-provider={p.id}>
          <th scope="row">{p.displayName} <code>{p.code}</code></th>
          <td>{word(t, 'kind_' + p.kind) ?? p.kind}</td>
          <td><Badge tone={p.enabled ? 'success' : 'neutral'}>{p.enabled ? t.enabled : t.disabled}</Badge></td>
          <td>{p.linkCount}</td>
          <td><span className="identity-actions">
            <Button type="button" size="sm" variant="outline" onClick={() => setEditing(p)}>{t.edit}</Button>
            <Button type="button" size="sm" variant="outline" disabled={cmd.busy} onClick={() => void test(p)}>{t.test}</Button>
            {tests[p.id] && <span role="status" data-test-result={tests[p.id]}>{word(t, 'test_' + tests[p.id]) ?? tests[p.id]}</span>}</span></td>
        </tr>)}</tbody></table>}
      {editing === null && <Button type="button" onClick={() => setEditing('new')}>{t.providerCreate}</Button>}
    </>}
    {editing !== null && <ProviderForm key={editing === 'new' ? 'new' : `${editing.id}-${editing.version}`} provider={editing === 'new' ? null : editing} t={t} language={language}
      onClose={() => setEditing(null)} onSaved={() => { setEditing(null); list.reload() }}/>}
  </div>
}

export function ProviderForm({ provider, t, language, onClose, onSaved }: { provider: Provider | null; t: AdminCopy; language: Locale; onClose: () => void; onSaved: () => void }) {
  const shared = identitySharedCopy[language]
  const cmd = useCommand()
  const [kind, setKind] = useState<ProviderKind>(provider?.kind ?? 'Google')
  const [code, setCode] = useState(provider?.code ?? ''), [displayName, setDisplayName] = useState(provider?.displayName ?? '')
  const [enabled, setEnabled] = useState(provider?.enabled ?? false)
  const [directoryTenant, setDirectoryTenant] = useState(microsoftTenant(provider?.authority ?? null))
  const [authority, setAuthority] = useState(provider?.authority ?? defaultAuthority('Google'))
  const [clientId, setClientId] = useState(provider?.clientId ?? '')
  // Write-only: always starts empty, whatever is stored.
  const [secret, setSecret] = useState(''), [clearSecret, setClearSecret] = useState(false)
  const [scopes, setScopes] = useState(provider?.scopes ?? ''), [domains, setDomains] = useState(provider?.allowedDomains ?? '')
  const [ldapHost, setLdapHost] = useState(provider?.ldapHost ?? ''), [ldapPort, setLdapPort] = useState(String(provider?.ldapPort ?? 636))
  const [ldapUseSsl, setLdapUseSsl] = useState(provider?.ldapUseSsl ?? true), [ldapBaseDn, setLdapBaseDn] = useState(provider?.ldapBaseDn ?? '')
  const [ldapBindDn, setLdapBindDn] = useState(provider?.ldapBindDn ?? ''), [ldapUserFilter, setLdapUserFilter] = useState(provider?.ldapUserFilter ?? '')
  const [ldapEmailAttribute, setLdapEmailAttribute] = useState(provider?.ldapEmailAttribute ?? '')
  const ldap = kind === 'Ldap'
  const changeKind = (next: ProviderKind) => { setKind(next); setAuthority(defaultAuthority(next, directoryTenant)) }
  const changeTenant = (value: string) => { setDirectoryTenant(value); if (kind === 'Microsoft') setAuthority(defaultAuthority('Microsoft', value)) }
  const opt = (v: string) => v.trim() || null
  const codeOk = !!provider || /^[A-Z][A-Z0-9_-]{1,39}$/.test(code)
  const submit = async () => {
    if (!codeOk || !displayName.trim()) return
    const body: ProviderCommand = { displayName: displayName.trim(), enabled, authority: ldap ? null : opt(authority), directoryTenant: kind === 'Microsoft' ? opt(directoryTenant) : null,
      clientId: ldap ? null : opt(clientId), scopes: ldap ? null : opt(scopes), allowedDomains: opt(domains),
      ldapHost: ldap ? opt(ldapHost) : null, ldapPort: ldap && ldapPort.trim() ? Number(ldapPort) : null, ldapUseSsl: ldap ? ldapUseSsl : true,
      ldapBaseDn: ldap ? opt(ldapBaseDn) : null, ldapBindDn: ldap ? opt(ldapBindDn) : null, ldapUserFilter: ldap ? opt(ldapUserFilter) : null,
      ldapEmailAttribute: ldap ? opt(ldapEmailAttribute) : null,
      ...(!provider ? { kind, code } : {}),
      ...(secret ? (ldap ? { ldapBindPassword: secret } : { clientSecret: secret }) : {}),
      ...(clearSecret && !secret ? { clearSecret: true } : {}) }
    const result = await cmd.run(signal => provider ? identityAdminApi.updateProvider(provider.id, provider.version, body, signal) : identityAdminApi.createProvider(body, signal))
    setSecret('')
    if (result !== undefined) onSaved()
  }
  const field = (id: string, label: string, value: string, set: (v: string) => void, hint?: string, extra: Record<string, unknown> = {}) =>
    <div className="identity-field"><label htmlFor={id}>{label}</label><input id={id} value={value} onChange={e => set(e.target.value)} aria-describedby={hint ? `${id}-hint` : undefined} {...extra}/>
      {hint && <small id={`${id}-hint`} className="identity-hint">{hint}</small>}</div>
  return <form className="identity-form identity-section" aria-label={provider ? t.providerEdit : t.providerCreate} data-testid="provider-form" onSubmit={e => { e.preventDefault(); void submit() }}>
    <h3>{provider ? t.providerEdit : t.providerCreate}</h3>
    <CommandNotice state={cmd} language={language} t={t}/>
    <div className="identity-field"><label htmlFor="prov-kind">{t.providerKind}</label>
      <select id="prov-kind" value={kind} disabled={!!provider} onChange={e => changeKind(e.target.value as ProviderKind)} aria-describedby="prov-kind-hint">
        {providerKinds.map(k => <option key={k} value={k}>{word(t, 'kind_' + k)}</option>)}</select>
      <small id="prov-kind-hint" className="identity-hint">{provider ? t.kindImmutable : word(t, 'kindh_' + kind)}</small></div>
    {field('prov-code', t.code, code, v => setCode(v.toUpperCase()), provider ? t.kindImmutable : t.codeHint, { disabled: !!provider, maxLength: 40 })}
    {field('prov-name', t.providerDisplayName, displayName, setDisplayName, t.providerDisplayNameHint, { maxLength: 100, required: true })}
    <div className="identity-field"><label><input type="checkbox" checked={enabled} onChange={e => setEnabled(e.target.checked)}/> {t.providerEnabled}</label>
      <small className="identity-hint">{t.providerEnabledHint}</small></div>
    {kind === 'Microsoft' && field('prov-tenant', t.directoryTenant, directoryTenant, changeTenant, t.directoryTenantHint)}
    {!ldap && <>
      {field('prov-authority', t.authority, authority, setAuthority, t.authorityHint, { type: 'url', readOnly: kind === 'Google' || kind === 'Microsoft' })}
      {field('prov-client', t.clientId, clientId, setClientId)}
      {field('prov-scopes', t.scopes, scopes, setScopes, t.scopesHint)}
    </>}
    {ldap && <>
      {field('prov-ldap-host', t.ldapHost, ldapHost, setLdapHost)}
      {field('prov-ldap-port', t.ldapPort, ldapPort, setLdapPort, undefined, { type: 'number', min: 1, max: 65535 })}
      <div className="identity-field"><label><input type="checkbox" checked={ldapUseSsl} onChange={e => setLdapUseSsl(e.target.checked)}/> {t.ldapUseSsl}</label>
        <small className="identity-hint">{t.ldapUseSslHint}</small></div>
      {field('prov-ldap-base', t.ldapBaseDn, ldapBaseDn, setLdapBaseDn)}
      {field('prov-ldap-bind', t.ldapBindDn, ldapBindDn, setLdapBindDn, t.ldapBindDnHint)}
      {field('prov-ldap-filter', t.ldapUserFilter, ldapUserFilter, setLdapUserFilter, t.ldapUserFilterHint)}
      {field('prov-ldap-mail', t.ldapEmailAttribute, ldapEmailAttribute, setLdapEmailAttribute)}
    </>}
    <div className="identity-field"><label htmlFor="prov-secret">{ldap ? t.ldapBindPasswordLabel : t.clientSecretLabel}</label>
      <input id="prov-secret" type="password" autoComplete="new-password" value={secret} onChange={e => setSecret(e.target.value)} disabled={clearSecret}
        placeholder={provider?.secretSet ? t.secretStoredPlaceholder : ''} aria-describedby="prov-secret-hint"/>
      <small id="prov-secret-hint" className="identity-hint" data-secret-set={provider?.secretSet ?? false}>{provider?.secretSet ? t.secretStored : t.secretNone} {t.secretWriteOnly}</small></div>
    {provider?.secretSet && <div className="identity-field"><label><input type="checkbox" checked={clearSecret} onChange={e => { setClearSecret(e.target.checked); if (e.target.checked) setSecret('') }}/> {t.clearSecret}</label></div>}
    {field('prov-domains', t.allowedDomains, domains, setDomains, t.allowedDomainsHint)}
    <div className="identity-actions"><Button type="submit" disabled={cmd.busy || !codeOk || !displayName.trim()}>{shared.save}</Button>
      <Button type="button" variant="outline" onClick={onClose}>{shared.cancel}</Button></div>
  </form>
}
