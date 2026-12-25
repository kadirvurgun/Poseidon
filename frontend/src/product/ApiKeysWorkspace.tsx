import { useMemo, useState } from 'react'
import { type GridColumn, type GridCommand } from '../components/patterns'
import { Badge, type BadgeTone } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { DateTimeText } from '../components/DateTimeText'
import { type Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import type { Session } from './api'
import { EntityWorkspace } from './EntityWorkspace'
import { PersonRef } from './person-directory'
import { apiKeyStates, apiKeysApi, createBody, decodeApiKey, type ApiKey, type ApiKeyCompany, type ApiKeys } from './api-keys-api'
import { SupplyGrid, useSupplyPage } from './purchasing-list'
import { Check, CommandNote, Facts, forbiddenText, FormActions, PageTop, ReadGate, SelectField, TextField, useSupplyCommand, useSupplyList, usePurchasingLanguage, type PurchasingCopy } from './purchasing-view'

// NP-08 (Nozzle parity): API keys for outside systems. Read-only scopes chosen from the server's list, an optional company, a lifetime of 1..maxDays days.
// The full key is in the create answer only: it is shown once, never stored by the browser, and lost when the page is left. Revoking needs a reason.
const copy = localizedCopy('ApiKeys_tsx_copy')
type Copy = (typeof copy)[Locale]
const base = '/app/api-keys'
type Go = (href: string) => void
const tones: Readonly<Record<string, BadgeTone>> = { ACTIVE: 'success', EXPIRED: 'neutral', REVOKED: 'neutral' }
const stateText = (c: Copy, state: string) => (c as Record<string, string>)['s_' + state] ?? state
export const scopeText = (c: Copy, scope: string) => (c as Record<string, string>)['scope_' + scope.replace(/[^a-z0-9]/gi, '_')] ?? scope
const StateBadge = ({ c, state }: { c: Copy; state: string }) => <Badge tone={tones[state] ?? 'unknown'} data-state={state}>{stateText(c, state)}</Badge>
function useWords() { const { language, c: p } = usePurchasingLanguage(); return { language, p, c: copy[language] } }

export function ApiKeysWorkspace() {
  const { c } = useWords()
  return <EntityWorkspace base={base} title={c.title} testId="api-keys" notFound={c.notFound}>{({ route, session, go }) => route.view === 'new'
    ? <NewKey session={session} go={go}/> : <KeyList session={session} go={go}/>}</EntityWorkspace>
}

function KeyList({ session, go }: { session: Session | null; go: Go }) {
  const { language, p, c } = useWords(), list = useSupplyPage(apiKeysApi.list), [revoking, setRevoking] = useState<ApiKey | null>(null), [open, setOpen] = useState<ApiKey | null>(null)
  const columns = useMemo<GridColumn<ApiKey>[]>(() => [
    { key: 'name', header: c.colName, value: r => r.name, sortable: true },
    { key: 'company', header: c.colCompany, value: r => r.companyName ?? c.anyCompany },
    { key: 'keyPrefix', header: c.colPrefix, value: r => r.keyPrefix, cell: r => <code dir="ltr">{r.keyPrefix}…</code> },
    { key: 'scopes', header: c.colScopes, value: r => r.scopes.map(s => scopeText(c, s)).join(', ') },
    { key: 'createdAt', header: c.colCreated, value: r => r.createdAt, sortable: true, cell: r => <DateTimeText value={r.createdAt}/> },
    { key: 'expiresAt', header: c.colExpires, value: r => r.expiresAt, sortable: true, cell: r => <DateTimeText value={r.expiresAt}/> },
    { key: 'state', header: c.colState, value: r => r.state, cell: r => <StateBadge c={c} state={r.state}/>, filter: { kind: 'select', options: apiKeyStates.map(value => ({ value, label: stateText(c, value) })) } },
  ], [c])
  return <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data => {
    const commands: GridCommand<ApiKey>[] = data.canManage ? [{ key: 'revoke', kind: 'retire', label: c.revoke, selection: 'one',
      disabledReason: rows => rows[0]?.canRevoke ? null : stateText(c, rows[0]?.state ?? ''), run: rows => { setOpen(null); setRevoking(rows[0]) } }] : []
    return <>
      <PageTop title={c.title} intro={c.intro} c={p} go={go}/>
      <Usage c={c} data={data}/>
      {revoking && <Revoke key={revoking.id} apiKey={revoking} session={session} done={changed => { setRevoking(null); if (changed) list.retry() }}/>}
      {open && !revoking && <Details apiKey={open} c={c} close={() => setOpen(null)}/>}
      <SupplyGrid id="api-keys" label={c.title} source={list} columns={columns} rowKey={r => r.id} rowLabel={r => r.name} onOpen={r => { setRevoking(null); setOpen(r) }}
        onNew={data.canManage ? () => go(`${base}/new`) : null} commands={commands}/>
    </>
  }}</ReadGate>
}

/** How an outside system uses a key: the header, the two read addresses, read only, the rate limit and the audit. */
function Usage({ c, data }: { c: Copy; data: Pick<ApiKeys, 'rateLimitPerMinute'> }) {
  return <section className="vessel-registry__section" aria-labelledby="ak-usage" data-testid="api-key-usage">
    <h2 id="ak-usage">{c.usageTitle}</h2>
    <p>{c.usageHeader} <code dir="ltr">Authorization: Bearer {c.keyPlaceholder}</code></p>
    <p>{c.usageEndpoints}</p>
    <ul><li><code dir="ltr">GET /api/v1/public/vessels</code></li><li><code dir="ltr">GET /api/v1/public/purchase-orders</code></li></ul>
    <p className="vessel-registry__hint">{c.usageReadOnly} {c.usageRate.replace('{{count}}', String(data.rateLimitPerMinute))} {c.usageAudit}</p>
  </section>
}

function Details({ apiKey, c, close }: { apiKey: ApiKey; c: Copy; close: () => void }) {
  return <section className="vessel-registry__section" aria-labelledby="ak-details">
    <h2 id="ak-details">{apiKey.name} <StateBadge c={c} state={apiKey.state}/></h2>
    <Facts rows={[[c.colCompany, apiKey.companyName ?? c.anyCompany], [c.colPrefix, <code key="p" dir="ltr">{apiKey.keyPrefix}…</code>],
      [c.colScopes, apiKey.scopes.map(s => scopeText(c, s)).join(', ')], [c.createdBy, <span key="c"><PersonRef id={apiKey.createdBy}/> · <DateTimeText value={apiKey.createdAt}/></span>],
      [c.colExpires, <DateTimeText key="e" value={apiKey.expiresAt}/>],
      ...(apiKey.revokedAt ? [[c.revokedBy, <span key="r">{apiKey.revokedBy ? <PersonRef id={apiKey.revokedBy}/> : '—'} · <DateTimeText value={apiKey.revokedAt}/></span>] as const, [c.reason, apiKey.revokeReason ?? '—'] as const] : [])]}/>
    <div className="vessel-registry__actions"><Button variant="outline" onClick={close}>{c.close}</Button></div>
  </section>
}

function Revoke({ apiKey, session, done }: { apiKey: ApiKey; session: Session | null; done: (changed: boolean) => void }) {
  const { language, p, c } = useWords(), command = useSupplyCommand(session), [reason, setReason] = useState(''), [missing, setMissing] = useState(false)
  return <form className="vessel-registry__section purchasing-form" aria-label={c.revoke} noValidate onSubmit={e => {
    e.preventDefault()
    if (!reason.trim()) { setMissing(true); return }
    void command.send('POST', `integration/api-keys/${encodeURIComponent(apiKey.id)}/revoke`, { expectedVersion: apiKey.version, reason: reason.trim() }, () => done(true))
  }}>
    <h2>{c.revoke}: {apiKey.name}</h2><CommandNote command={command} c={p} language={language}/><p className="vessel-registry__hint">{c.revokeNote}</p>
    <TextField id="ak-revoke-reason" label={c.reason} value={reason} max={2000} multiline required onChange={value => { setReason(value); setMissing(false) }}/>
    {missing && <p role="alert">{c.reasonRequired}</p>}
    <FormActions c={p} language={language} busy={command.busy} label={c.revoke} onCancel={() => done(false)}/>
  </form>
}

const frame = (signal: AbortSignal) => apiKeysApi.list('page=1&pageSize=1', signal)
function NewKey({ session, go }: { session: Session | null; go: Go }) {
  const { language, p, c } = useWords(), list = useSupplyList(frame)
  return <><PageTop title={c.newKey} back={base} c={p} go={go}/>
    <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data => !data.canManage ? <p role="alert">{forbiddenText(language)}</p>
      : <NewKeyForm data={data} session={session} c={c} p={p} language={language}/>}</ReadGate></>
}
const loadCompanies = (signal: AbortSignal) => apiKeysApi.companies(signal)
function NewKeyForm({ data, session, c, p, language }: { data: ApiKeys; session: Session | null; c: Copy; p: PurchasingCopy; language: Locale }) {
  const command = useSupplyCommand(session), companies = useSupplyList<ApiKeyCompany[]>(loadCompanies), [id] = useState(() => crypto.randomUUID())
  const [name, setName] = useState(''), [company, setCompany] = useState(''), [scopes, setScopes] = useState<string[]>([]), [days, setDays] = useState(String(Math.min(90, data.maxDays)))
  const [errors, setErrors] = useState<Record<string, string>>({}), [created, setCreated] = useState<ApiKey | null>(null)
  if (created) return <OneTimeKey apiKey={created} c={c} rate={data.rateLimitPerMinute}/>
  const submit = () => {
    const next: Record<string, string> = {}, n = Number(days)
    if (!name.trim()) next.name = c.nameRequired
    if (scopes.length === 0) next.scopes = c.scopeRequired
    if (!Number.isInteger(n) || n < 1 || n > data.maxDays) next.days = c.daysInvalid.replace('{{max}}', String(data.maxDays))
    setErrors(next)
    if (Object.keys(next).length) return
    void command.send<unknown>('POST', 'integration/api-keys', createBody(id, name, company, scopes, n), answer => setCreated(decodeCreated(answer)))
  }
  return <form className="vessel-registry__section purchasing-form" noValidate onSubmit={e => { e.preventDefault(); submit() }}>
    <CommandNote command={command} c={p} language={language}/><p className="vessel-registry__hint">{c.newNote}</p>
    <TextField id="ak-name" label={c.colName} hint={c.nameHint} value={name} max={120} required onChange={setName}/>{errors.name && <p role="alert">{errors.name}</p>}
    <SelectField id="ak-company" label={c.colCompany} hint={companies.error ? c.companiesError : c.companyHint} value={company} empty={c.anyCompany} onChange={setCompany}
      options={(companies.data ?? []).map(x => [x.id, `${x.code} · ${x.name}`] as const)}/>
    <fieldset className="purchasing-form__line"><legend>{c.colScopes}</legend>
      {data.scopes.map(scope => <Check key={scope} label={scopeText(c, scope)} checked={scopes.includes(scope)} onChange={on => { setScopes(s => on ? [...s, scope] : s.filter(x => x !== scope)); setErrors(e => ({ ...e, scopes: '' })) }}/>)}
      <p className="vessel-registry__hint">{c.scopesHint}</p>{errors.scopes && <p role="alert">{errors.scopes}</p>}
    </fieldset>
    <TextField id="ak-days" label={c.days} hint={c.daysHint.replace('{{max}}', String(data.maxDays))} value={days} type="number" required onChange={setDays}/>{errors.days && <p role="alert">{errors.days}</p>}
    <FormActions c={p} language={language} busy={command.busy} label={c.create}/>
  </form>
}
/** The create answer is the only one allowed to carry the secret. */
const decodeCreated = (answer: unknown): ApiKey => decodeApiKey(answer)

/** The key is in this answer only. It is not kept by the browser either; leaving the page loses it, and a new key has to be created. */
function OneTimeKey({ apiKey, c, rate }: { apiKey: ApiKey; c: Copy; rate: number }) {
  const [copied, setCopied] = useState<'copied' | 'failed' | null>(null), secret = apiKey.secret
  return <section className="vessel-registry__section purchasing-form" aria-labelledby="ak-created"><h2 id="ak-created">{c.created}: {apiKey.name}</h2>
    {secret ? <><p role="alert" data-state="shown-once">{c.shownOnce}</p><label htmlFor="ak-secret">{c.keyLabel}</label>
      <input id="ak-secret" readOnly value={secret} dir="ltr" autoComplete="off" spellCheck={false} onFocus={e => e.currentTarget.select()}/>
      <div className="vessel-registry__actions"><Button type="button" onClick={async () => { try { await navigator.clipboard.writeText(secret); setCopied('copied') } catch { setCopied('failed') } }}>{c.copy}</Button></div>
      {copied && <p role="status">{copied === 'copied' ? c.copied : c.copyFailed}</p>}</> : <p role="alert">{c.secretGone}</p>}
    <Facts rows={[[c.colPrefix, <code key="p" dir="ltr">{apiKey.keyPrefix}…</code>], [c.colScopes, apiKey.scopes.map(s => scopeText(c, s)).join(', ')], [c.colExpires, <DateTimeText key="e" value={apiKey.expiresAt}/>]]}/>
    <Usage c={c} data={{ rateLimitPerMinute: rate }}/>
  </section>
}
