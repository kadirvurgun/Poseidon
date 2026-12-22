import { useState } from 'react'
import { Button } from '../../components/ui/button'
import { Badge } from '../../components/ui/badge'
import { DefinitionFacts, DefinitionGrid, DefinitionPanel, DeleteRecord } from '../../components/patterns/DefinitionGrid'
import type { GridCommand } from '../../components/patterns/EntityGrid'
import { usePatternText } from '../../components/patterns/text'
import { RecordFormActions } from '../../components/patterns/RecordForm'
import type { Locale } from '../../i18n'
import { defaultAuthority, identityAdminApi, providerKinds, type Provider, type ProviderCommand, type ProviderKind } from '../identity-admin-api'
import { copyText, identitySharedCopy, word } from '../identity-ui'
import { CommandNotice, ReadState, identityAdminCopy, useCommand, useRead, type AdminCopy } from './admin-shared'

// IDENTITY-LOCAL-01 IDN-07 "Giriş sağlayıcıları": Google, Microsoft Entra, generic OIDC and LDAP directories of this tenant.
// The client secret / bind password is write-only: never read back (the server only says whether one is stored), sent only
// when typed, removed only with the explicit "clear" choice. DEF-GRID-20261215: the standard definition grid; a provider that an
// account is linked to cannot be deleted (the server refuses), it is switched off in Edit. An edit resends every field with the row version (If-Match).
export const callbackUrl = () => `${window.location.origin}/api/v1/auth/external/callback`
const microsoftTenant = (authority: string | null) => /^https:\/\/login\.microsoftonline\.com\/([^/]+)\/v2\.0\/?$/.exec(authority ?? '')?.[1] ?? ''

export function ProvidersTab({ language }: { language: Locale }) {
  const t = identityAdminCopy[language], shared = identitySharedCopy[language], pt = usePatternText(language)
  const list = useRead(signal => identityAdminApi.providers(signal), [])
  const [editing, setEditing] = useState<Provider | 'new' | null>(null), [selected, setSelected] = useState<string | null>(null)
  const cmd = useCommand()
  const [tests, setTests] = useState<Record<string, string>>({})
  const [copied, setCopied] = useState<'' | 'ok' | 'failed'>('')
  const test = async (p: Provider) => {
    const result = await cmd.run(signal => identityAdminApi.testProvider(p.id, signal), 'tested')
    if (result !== undefined) setTests(x => ({ ...x, [p.id]: result }))
  }
  const remove = async (p: Provider) => {
    if (await cmd.run(signal => identityAdminApi.deleteProvider(p.id, p.version, signal), 'deleted', pt('entity.deleted', { name: p.displayName })) !== undefined) { setSelected(null); setEditing(null); list.reload() }
  }
  const named = (p: Provider | undefined) => ({ name: p ? `${p.displayName} (${p.code})` : '' })
  const used = (p: Provider) => p.linkCount > 0 ? pt('entity.inUse') : null
  const edit = (p: Provider) => { cmd.clear(); setSelected(p.id); setEditing(p) }
  const commands: GridCommand<Provider>[] = [
    { key: 'new', kind: 'new', run: () => { cmd.clear(); setSelected(null); setEditing('new') } },
    { key: 'edit', kind: 'edit', run: rows => edit(rows[0]) },
    { key: 'test', kind: 'custom', label: t.test, selection: 'one', run: rows => { setEditing(null); setSelected(rows[0].id); return test(rows[0]) } },
    { key: 'delete', kind: 'delete', selection: 'one', disabledReason: rows => rows[0] ? used(rows[0]) : null, confirm: rows => pt('entity.deleteConfirm', named(rows[0])), run: rows => remove(rows[0]) },
  ]
  const row = list.value?.find(p => p.id === selected) ?? null
  const status = (p: Provider) => <Badge tone={p.enabled ? 'success' : 'neutral'}>{p.enabled ? t.enabled : t.disabled}</Badge>
  const fact = (key: string, label: string, value: string | number | null) => value === null || value === '' ? [] : [{ key, label, value }]
  const panel = editing !== null
    ? <DefinitionPanel key="form" title={editing === 'new' ? t.providerCreate : editing.displayName} eyebrow={t.tab_providers} code={editing === 'new' ? undefined : editing.code} language={language} onClose={() => setEditing(null)}>
      <ProviderForm key={editing === 'new' ? 'new' : `${editing.id}-${editing.version}`} provider={editing === 'new' ? null : editing} t={t} language={language}
        onClose={() => setEditing(null)} onSaved={() => { setEditing(null); list.reload() }}/></DefinitionPanel>
    : row ? <DefinitionPanel key={row.id} title={row.displayName} eyebrow={t.tab_providers} code={row.code} language={language} onClose={() => setSelected(null)} testId="provider-detail"
        actions={<>
          <Button type="button" variant="outline" onClick={() => edit(row)}>{pt('entity.command.edit')}</Button>
          <Button type="button" variant="outline" disabled={cmd.busy} onClick={() => void test(row)}>{t.test}</Button>
          <DeleteRecord confirm={pt('entity.deleteConfirm', named(row))} blocked={used(row)} busy={cmd.busy} onDelete={() => void remove(row)} language={language}/></>}>
        {tests[row.id] && <p role="status" data-test-result={tests[row.id]}>{word(t, 'test_' + tests[row.id]) ?? tests[row.id]}</p>}
        <DefinitionFacts items={[{ key: 'kind', label: t.providerKind, value: word(t, 'kind_' + row.kind) ?? row.kind }, { key: 'status', label: t.status, value: status(row) }, { key: 'links', label: t.providerLinks, value: row.linkCount },
          ...fact('authority', t.authority, row.authority), ...fact('client', t.clientId, row.clientId), ...fact('scopes', t.scopes, row.scopes), ...fact('host', t.ldapHost, row.ldapHost),
          ...fact('port', t.ldapPort, row.ldapHost ? row.ldapPort : null), ...fact('base', t.ldapBaseDn, row.ldapBaseDn), ...fact('domains', t.allowedDomains, row.allowedDomains)]}/>
        <p className="identity-hint">{row.secretSet ? t.secretStored : t.secretNone}</p>
      </DefinitionPanel>
    : undefined
  return <div className="identity-section identity-section--grid" data-testid="identity-providers">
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
    {list.value && <DefinitionGrid id="identity-providers" label={t.tab_providers} language={language} rows={list.value} rowKey={p => p.id} rowTitle={p => p.displayName} rowMeta={p => p.code} titleHeader={t.name}
      columns={[{ key: 'kind', header: t.providerKind, value: p => p.kind, cell: p => word(t, 'kind_' + p.kind) ?? p.kind, filter: { kind: 'select', options: providerKinds.map(k => ({ value: k, label: word(t, 'kind_' + k) ?? k })) } },
        { key: 'status', header: t.status, value: p => p.enabled, cell: status }, { key: 'links', header: t.providerLinks, value: p => p.linkCount, cell: p => p.linkCount, align: 'end' }]}
      selected={selected} onSelect={id => { cmd.clear(); setEditing(null); setSelected(id) }} commands={commands} empty={t.providersEmpty} exportName="giris-saglayicilari" panel={panel}/>}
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
    <div className="form-field identity-field"><label htmlFor={id}>{label}</label><input id={id} value={value} onChange={e => set(e.target.value)} aria-describedby={hint ? `${id}-hint` : undefined} {...extra}/>
      {hint && <small id={`${id}-hint`} className="identity-hint">{hint}</small>}</div>
  return <form className="form-sheet identity-form identity-section" aria-label={provider ? t.providerEdit : t.providerCreate} data-testid="provider-form" onSubmit={e => { e.preventDefault(); void submit() }}>
    <CommandNotice state={cmd} language={language} t={t}/>
    <div className="form-grid"><div className="form-field identity-field"><label htmlFor="prov-kind">{t.providerKind}</label>
      <select id="prov-kind" value={kind} disabled={!!provider} onChange={e => changeKind(e.target.value as ProviderKind)} aria-describedby="prov-kind-hint">
        {providerKinds.map(k => <option key={k} value={k}>{word(t, 'kind_' + k)}</option>)}</select>
      <small id="prov-kind-hint" className="identity-hint">{provider ? t.kindImmutable : word(t, 'kindh_' + kind)}</small></div>
    {field('prov-code', t.code, code, v => setCode(v.toUpperCase()), provider ? t.kindImmutable : t.codeHint, { disabled: !!provider, maxLength: 40 })}
    {field('prov-name', t.providerDisplayName, displayName, setDisplayName, t.providerDisplayNameHint, { maxLength: 100, required: true })}
    <div className="form-field identity-field"><label><input type="checkbox" checked={enabled} onChange={e => setEnabled(e.target.checked)}/> {t.providerEnabled}</label>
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
      <div className="form-field identity-field"><label><input type="checkbox" checked={ldapUseSsl} onChange={e => setLdapUseSsl(e.target.checked)}/> {t.ldapUseSsl}</label>
        <small className="identity-hint">{t.ldapUseSslHint}</small></div>
      {field('prov-ldap-base', t.ldapBaseDn, ldapBaseDn, setLdapBaseDn)}
      {field('prov-ldap-bind', t.ldapBindDn, ldapBindDn, setLdapBindDn, t.ldapBindDnHint)}
      {field('prov-ldap-filter', t.ldapUserFilter, ldapUserFilter, setLdapUserFilter, t.ldapUserFilterHint)}
      {field('prov-ldap-mail', t.ldapEmailAttribute, ldapEmailAttribute, setLdapEmailAttribute)}
    </>}
    <div className="form-field identity-field"><label htmlFor="prov-secret">{ldap ? t.ldapBindPasswordLabel : t.clientSecretLabel}</label>
      <input id="prov-secret" type="password" autoComplete="new-password" value={secret} onChange={e => setSecret(e.target.value)} disabled={clearSecret}
        placeholder={provider?.secretSet ? t.secretStoredPlaceholder : ''} aria-describedby="prov-secret-hint"/>
      <small id="prov-secret-hint" className="identity-hint" data-secret-set={provider?.secretSet ?? false}>{provider?.secretSet ? t.secretStored : t.secretNone} {t.secretWriteOnly}</small></div>
    {provider?.secretSet && <div className="form-field identity-field"><label><input type="checkbox" checked={clearSecret} onChange={e => { setClearSecret(e.target.checked); if (e.target.checked) setSecret('') }}/> {t.clearSecret}</label></div>}
    {field('prov-domains', t.allowedDomains, domains, setDomains, t.allowedDomainsHint)}</div>
    <RecordFormActions label={provider ? t.providerEdit : t.providerCreate} start={<Button type="button" variant="outline" onClick={onClose}>{shared.cancel}</Button>}
      submit={<Button type="submit" disabled={cmd.busy || !codeOk || !displayName.trim()}>{shared.save}</Button>}/>
  </form>
}
