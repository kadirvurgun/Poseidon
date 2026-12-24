import { useEffect, useMemo, useRef, useState } from 'react'
import { localizedCopy } from '../i18n/messages'
import type { Locale as AppLocale } from '../i18n'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { ApiError, session as readSession, type Session } from './api'
import { EnterpriseSearchField } from './EnterprisePatterns'
import { CurrentValue, editable, filterGrid, uxCopy, type GridQuery } from './ParameterGrid'
import { parameterApi, parseInteger, reasonValid, sendParameter, type Definition, type Inventory, type InventoryItem, type ParameterValue } from './parameter-api'
import { formatDefault, groupLabel, groupOf, parameterDescription, parameterName, unitLabel } from './parameter-catalog'
import { RiskBadge, When, type Copy } from './parameter-view'
import type { AdminCommand } from './user-admin-api'

// PO6-B (PO UAT 23.12.2026, "Parametreler ekranı ... yeniden tasarlanmalı"): groups on the left, the settings of the chosen group on
// the right. A row is the business name, one sentence and the control that fits the type (switch, number with unit and allowed
// range); one state badge (Default / Changed / Awaiting approval, or an honest non-positive state); the technical key, source,
// SHA-256 and history fold under "Technical details". A changed value opens one sticky bar (Cancel · Send for approval); the reason
// is asked in that step. Each change is the same audited maker-checker proposal as before (POST parameter-changes, idempotency
// key, exact record version): nothing applies until another authorized person approves it on "Proposals and decisions".
export const settingsCopy = localizedCopy('ParameterSettings_tsx_copy')
export type SettingsCopy = (typeof settingsCopy)[AppLocale]
const base = '/app/tenant-configuration'
type Move = (href: string) => void
const fill = (text: string, values: Record<string, string | number>) => text.replace(/\{\{\s*(\w+)\s*\}\}/g, (_, k: string) => String(values[k] ?? ''))

/** The one state a row shows. Only an approved company value is "Changed"; UNKNOWN, BLOCKED or AMBIGUOUS never read as a value. */
export type SettingState = 'PENDING' | 'CHANGED' | 'DEFAULT' | 'NOT_SET' | 'UNRESOLVED' | 'PER_CONTEXT' | 'ELSEWHERE' | 'NOT_CONNECTED' | 'READ_ONLY' | 'HIDDEN'
export function settingState(item: InventoryItem): SettingState {
  if (item.pendingChangeId) return 'PENDING'
  if (item.status === 'OWNER_SCREEN') return 'ELSEWHERE'
  if (item.status === 'NOT_IMPLEMENTED') return 'NOT_CONNECTED'
  if (!item.writable) return 'READ_ONLY'
  if (item.effectiveState === 'SELECTOR_REQUIRED' || item.effectiveState === 'SCOPE_REQUIRED') return 'PER_CONTEXT'
  const e = item.effective
  if (!e) return 'HIDDEN'
  if (e.status === 'RESOLVED') return e.fallbackUsed ? 'DEFAULT' : 'CHANGED'
  return e.status === 'UNCONFIGURED' ? 'NOT_SET' : 'UNRESOLVED'
}
const tone = (s: SettingState) => s === 'CHANGED' ? 'info' : s === 'PENDING' || s === 'NOT_SET' || s === 'UNRESOLVED' ? 'warning' : 'neutral'
export function SettingBadge({ item, c }: { item: InventoryItem; c: SettingsCopy }) {
  const s = settingState(item)
  return <Badge tone={tone(s)} data-setting-state={s}>{(c as Record<string, string>)['state_' + s]}</Badge>
}

/** A row the list can change in place: a tenant-wide whole number or switch without selector, open for this person, nothing pending. */
export const inlineEditable = (item: InventoryItem, inventory: Pick<Inventory, 'canDraft'>) => editable(item, inventory) && !item.pendingChangeId &&
  item.allowedScopes.includes('TENANT') && item.requiredSelectors.length === 0 &&
  // A switch has no empty position: it is offered in place only for a value in effect, so an unset or unknown value never reads as on or off.
  (item.valueType === 'INTEGER' || item.valueType === 'BOOLEAN' && item.effective?.status === 'RESOLVED' && typeof item.effective.value === 'boolean')
/** The value the control opens with: the value in effect, else empty (a switch is in place only for a value in effect). */
export function startValue(item: InventoryItem): string {
  const e = item.effective
  if (e?.status === 'RESOLVED' && (typeof e.value === 'number' || typeof e.value === 'boolean')) return String(e.value)
  return ''
}
export function draftValue(item: InventoryItem, raw: string): ParameterValue {
  if (item.valueType === 'INTEGER') return parseInteger(raw, item.minimum, item.maximum)
  return raw === 'true' ? true : raw === 'false' ? false : null
}

export type SettingsQuery = { q: string; owner: string; all: boolean }
export function settingsHref(q: SettingsQuery) {
  const p = new URLSearchParams()
  if (q.q.trim()) p.set('q', q.q.trim())
  if (q.owner) p.set('owner', q.owner)
  if (q.all) p.set('all', '1')
  const s = p.toString()
  return s ? `${base}?${s}` : base
}
// The list address the detail panel returns to (search, group and "show all" kept), and the scroll position of the list.
let lastHref = base
export const lastSettingsHref = () => lastHref
const scrollKey = 'poseidon.parameters.scroll'
const scroller = () => document.scrollingElement ?? document.documentElement

type Outcome = { state: 'sent' } | { state: 'refused' | 'uncertain'; code: string; command?: AdminCommand }

export function ParameterSettings({ t, lang, inventory: initial, definitions, query, user, offline, move }: { t: Copy; lang: AppLocale; inventory: Inventory
  definitions: Definition[]; query: GridQuery & { all?: boolean }; user: Session | null; offline: boolean; move: Move }) {
  const c = settingsCopy[lang], u = uxCopy[lang]
  const [inventory, setInventory] = useState(initial)
  const [q, setQ] = useState(query.q), [owner, setOwner] = useState(query.owner), [all, setAll] = useState(!!query.all)
  const [drafts, setDrafts] = useState<Record<string, string>>({})
  const [step, setStep] = useState<'edit' | 'reason'>('edit'), [reason, setReason] = useState(''), [busy, setBusy] = useState(false)
  const [outcomes, setOutcomes] = useState<Record<string, Outcome>>({}), [sentCount, setSentCount] = useState(0)
  const mounted = useRef(true)
  useEffect(() => { mounted.current = true; return () => { mounted.current = false } }, [])
  // Search, group and "show all" stay in the address without reloading the page, so the list keeps its place.
  useEffect(() => {
    const href = settingsHref({ q, owner, all })
    lastHref = href
    if (window.location.pathname + window.location.search !== href) history.replaceState(null, '', href)
  }, [q, owner, all])
  useEffect(() => {
    const saved = Number(sessionStorage.getItem(scrollKey))
    sessionStorage.removeItem(scrollKey)
    if (saved > 0) requestAnimationFrame(() => { scroller().scrollTop = saved })
  }, [])
  const openDetail = (href: string) => { sessionStorage.setItem(scrollKey, String(scroller().scrollTop)); move(href) }

  const changeable = (i: InventoryItem) => i.writable
  const scoped = filterGrid(inventory.items, { ...query, q, owner: '', offset: 0 }, lang)
  const pool = all ? scoped : scoped.filter(changeable)
  const groups = useMemo(() => {
    const counts = new Map<string, number>()
    for (const i of pool) counts.set(groupOf(i), (counts.get(groupOf(i)) ?? 0) + 1)
    return [...counts].map(([id, count]) => ({ id, label: groupLabel(id, lang), count })).sort((a, b) => a.label.localeCompare(b.label, lang))
  }, [pool, lang])
  const shown = owner ? pool.filter(i => groupOf(i) === owner || i.ownerDomain === owner) : pool
  const hidden = (owner ? scoped.filter(i => groupOf(i) === owner || i.ownerDomain === owner) : scoped).length - shown.length

  const changed = Object.entries(drafts).flatMap(([key, raw]) => {
    const item = inventory.items.find(i => i.key === key)
    return item && raw !== startValue(item) ? [{ item, raw, value: draftValue(item, raw) }] : []
  })
  const invalid = changed.filter(x => x.value === null)
  const setDraft = (item: InventoryItem, raw: string) => {
    setDrafts(d => ({ ...d, [item.key]: raw }))
    setOutcomes(o => { const rest = { ...o }; delete rest[item.key]; return rest })
  }
  const cancel = () => { setDrafts({}); setOutcomes({}); setStep('edit'); setReason('') }

  // Each change is one proposal command; a command whose outcome was uncertain keeps its idempotency key for the retry.
  const submit = async () => {
    if (busy || offline || invalid.length > 0 || !reasonValid(reason) || changed.length === 0) return
    setBusy(true); setSentCount(0)
    const next: Record<string, Outcome> = {}
    let sent = 0
    try {
      const signal = AbortSignal.timeout(30000)
      const s = await readSession(signal)
      if (!s.authenticated || !s.csrfToken || user && `${s.tenantId}/${s.actorId}` !== `${user.tenantId}/${user.actorId}`) throw new ApiError(403, 'identity_boundary_changed')
      for (const { item, value } of changed) {
        const previous = outcomes[item.key]
        let command = previous && previous.state === 'uncertain' ? previous.command : undefined
        try {
          if (!command) {
            const definition = definitions.find(d => d.key === item.key)
            if (!definition) throw new ApiError(404, 'resource_not_found')
            const context = { key: item.key, scopeKind: 'TENANT' as const, scopeId: null, applicability: {} }
            const existing = await parameterApi.exactChange(context, signal)
            if (existing?.pending) throw new ApiError(409, 'pending_change_exists')
            command = parameterApi.propose({ ...context, definitionVersion: definition.definitionVersion, expectedVersion: existing?.version ?? 0, valueMode: 'VALUE', value,
              effectiveFrom: null, effectiveTo: null, reason })
          }
          await sendParameter(command, s.csrfToken, signal)
          next[item.key] = { state: 'sent' }; sent++
        } catch (e) {
          const definite = e instanceof ApiError && e.status >= 400 && e.status < 500
          next[item.key] = definite ? { state: 'refused', code: (e as ApiError).code } : { state: 'uncertain', code: e instanceof ApiError ? e.code : 'network', command }
        }
      }
    } catch (e) {
      // The session read failed before any command: a definite refusal (identity changed) refuses the new rows; a network or server
      // failure leaves them uncertain. A command already uncertain keeps its idempotency key either way.
      const definite = e instanceof ApiError && e.status >= 400 && e.status < 500, code = e instanceof ApiError ? e.code : 'network'
      for (const { item } of changed) { const previous = outcomes[item.key]
        next[item.key] ??= previous?.state === 'uncertain' ? previous : definite ? { state: 'refused', code } : { state: 'uncertain', code, command: undefined } }
    }
    if (!mounted.current) return
    setOutcomes(next); setSentCount(sent)
    const left = Object.fromEntries(Object.entries(drafts).filter(([key]) => next[key]?.state !== 'sent'))
    setDrafts(left)
    if (Object.keys(left).length === 0) { setStep('edit'); setReason('') }
    // The list is read again so that every sent row shows "Awaiting approval" (the server is the only source of that state).
    if (sent > 0) try { const fresh = await parameterApi.inventory(AbortSignal.timeout(15000)); if (mounted.current) setInventory(fresh) } catch { /* the next visit reads it */ }
    if (mounted.current) setBusy(false)
  }
  const refused = Object.values(outcomes).filter(o => o.state === 'refused').length, uncertain = Object.values(outcomes).filter(o => o.state === 'uncertain').length

  return <div className="parameter-settings" data-testid="parameter-settings">
    <nav className="parameter-settings__groups" aria-label={c.groups}>
      <ul>
        <li><button type="button" aria-current={owner === '' ? 'true' : undefined} onClick={() => setOwner('')}><span className="parameter-settings__label">{u.allGroups}</span> <span className="parameter-settings__count">{pool.length}</span></button></li>
        {groups.map(g => <li key={g.id}><button type="button" data-group={g.id} aria-current={owner === g.id ? 'true' : undefined} title={g.label} onClick={() => setOwner(g.id)}><span className="parameter-settings__label">{g.label}</span> <span className="parameter-settings__count">{g.count}</span></button></li>)}
      </ul>
    </nav>
    <section className="parameter-settings__main" aria-labelledby="pm-settings-title">
      <div className="parameter-settings__bar">
        <h2 id="pm-settings-title">{owner ? groupLabel(owner, lang) : u.allGroups}</h2>
        <form role="search" aria-label={t.search} onSubmit={e => e.preventDefault()}>
          <EnterpriseSearchField id="pm-q" label={c.search} maxLength={128} value={q} onChange={e => setQ(e.target.value)}/>
        </form>
        <Button type="button" variant="outline" aria-pressed={all} onClick={() => setAll(x => !x)}>{all ? c.showChangeable : fill(c.showAll, { count: scoped.length })}</Button>
      </div>
      {!inventory.canDraft && <p role="note" data-state="cannot-draft">{t.cannotDraft}</p>}
      {inventory.unreadable.length > 0 && <div role="alert" data-state="unreadable"><p>{t.unreadable} <span data-count="unreadable">{inventory.unreadable.length}</span></p></div>}
      {!all && hidden > 0 && <p className="parameter-settings__hidden" data-state="hidden-read-only">{fill(c.hiddenNote, { count: hidden })}</p>}
      {shown.length === 0 ? <p data-state="empty">{c.noSettings}</p>
        : <ul className="parameter-settings__list">{shown.map(item => <SettingRow key={item.key} item={item} inventory={inventory} c={c} u={u} t={t} lang={lang}
            raw={drafts[item.key]} outcome={outcomes[item.key]} disabled={busy || offline || step === 'reason'} onChange={raw => setDraft(item, raw)} move={move} open={openDetail}/>)}</ul>}
      {(changed.length > 0 || sentCount > 0 || refused > 0 || uncertain > 0) && <div className="parameter-settings__commit" role="region" aria-label={c.commitBar} data-step={step}>
        {sentCount > 0 && <p role="status" data-state="sent">{fill(c.sent, { count: sentCount })}</p>}
        {refused > 0 && <p role="alert" data-state="refused">{fill(c.refused, { count: refused })}</p>}
        {uncertain > 0 && <p role="alert" data-state="uncertain">{fill(c.uncertain, { count: uncertain })}</p>}
        {changed.length > 0 && <>
          {step === 'reason' && <div className="parameter-settings__reason">
            <label htmlFor="pm-reason">{c.reason}</label>
            <textarea id="pm-reason" rows={2} minLength={10} maxLength={2000} value={reason} disabled={busy} aria-describedby="pm-reason-hint" aria-invalid={reason !== '' && !reasonValid(reason) || undefined}
              onChange={e => setReason(e.target.value)}/>
            <small id="pm-reason-hint">{c.reasonHint}</small>
          </div>}
          <div className="parameter-settings__actions">
            <span data-count="changes">{fill(c.changes, { count: changed.length })}</span>
            {invalid.length > 0 && <span role="alert" data-state="invalid">{c.fixInvalid}</span>}
            <Button type="button" variant="outline" disabled={busy} onClick={step === 'reason' ? () => setStep('edit') : cancel}>{step === 'reason' ? c.back : c.cancel}</Button>
            {step === 'edit'
              ? <Button type="button" disabled={busy || offline || invalid.length > 0 || !inventory.canDraft} onClick={() => setStep('reason')}>{c.submit}</Button>
              : <Button type="button" disabled={busy || offline || invalid.length > 0 || !reasonValid(reason)} onClick={() => void submit()}>{busy ? c.sending : uncertain > 0 ? c.retry : c.submit}</Button>}
          </div>
        </>}
      </div>}
    </section>
  </div>
}

function SettingRow({ item, inventory, c, u, t, lang, raw, outcome, disabled, onChange, move, open }: { item: InventoryItem; inventory: Inventory; c: SettingsCopy
  u: typeof uxCopy[AppLocale]; t: Copy; lang: AppLocale; raw: string | undefined; outcome: Outcome | undefined; disabled: boolean; onChange: (raw: string) => void; move: Move
  open: (href: string) => void }) {
  const id = `pm-v-${item.key.replace(/[^A-Za-z0-9]/g, '-')}`
  const name = parameterName(item.key, lang), description = parameterDescription(item.key, lang)
  const inline = inlineEditable(item, inventory), value = raw ?? startValue(item), dirty = raw !== undefined && raw !== startValue(item)
  const wrong = dirty && draftValue(item, value) === null
  const unit = unitLabel(item.unit, lang), words = { on: u.switchOn, off: u.switchOff }
  const range = item.minimum !== null || item.maximum !== null ? fill(c.range, { min: item.minimum ?? '…', max: item.maximum ?? '…', unit }) : ''
  return <li className="parameter-setting" data-parameter={item.key} data-dirty={dirty || undefined}>
    <div className="parameter-setting__text">
      {inline && item.valueType === 'INTEGER' ? <label htmlFor={id} className="parameter-setting__name">{name}</label> : <span className="parameter-setting__name" id={id + '-name'}>{name}</span>}
      {item.risk === 'SAFETY' && <> <RiskBadge t={t} risk={item.risk}/></>}
      {description && <p>{description}</p>}
    </div>
    <div className="parameter-setting__control">
      {/* PO UAT 24.12.2026: the switch is inline at the height of a number field (no card); the default is the same small hint as a range. */}
      {inline && item.valueType === 'BOOLEAN' && <>
        <span className="parameter-setting__field">
          <button type="button" role="switch" className="parameter-setting__switch" aria-checked={value === 'true'} aria-describedby={`${id}-range`} disabled={disabled}
            onClick={() => onChange(value === 'true' ? 'false' : 'true')}>
            <span className="parameter-setting__track" aria-hidden="true"><span className="parameter-setting__knob"/></span>
            <span><span className="sr-only">{name}: </span>{value === 'true' ? u.switchOn : u.switchOff}</span>
          </button>
        </span>
        <small id={`${id}-range`}>{item.sourceDefault !== null ? `${u.default}: ${formatDefault(item.sourceDefault, null, lang, words)}` : u.noDefault}</small>
      </>}
      {inline && item.valueType === 'INTEGER' && <>
        <span className="parameter-setting__field parameter-setting__number">
          <input id={id} inputMode="numeric" autoComplete="off" maxLength={17} value={value} disabled={disabled} aria-invalid={wrong || undefined}
            aria-describedby={`${id}-range${wrong ? ` ${id}-error` : ''}`} placeholder={item.sourceDefault ?? undefined} onChange={e => onChange(e.target.value.trim())}/>
          {unit && <span aria-hidden="true">{unit}</span>}
        </span>
        <small id={`${id}-range`}>{range}{item.sourceDefault !== null && settingState(item) !== 'DEFAULT' && <> · {fill(c.suggested, { value: formatDefault(item.sourceDefault, item.unit, lang, words) })}</>}</small>
        {wrong && <small id={`${id}-error`} role="alert" className="parameter-setting__error">{c.invalid}</small>}
      </>}
      {!inline && <span className="parameter-setting__value"><CurrentValue item={item} u={u} t={t} lang={lang} move={move}/></span>}
      {!inline && item.pendingChangeId && <Button type="button" size="sm" variant="outline" onClick={() => open(`${base}/changes/${item.pendingChangeId}`)}>{u.openPending}</Button>}
      {!inline && !item.pendingChangeId && editable(item, inventory) && <Button type="button" size="sm" variant="outline" onClick={() => open(`${base}/new/${item.key}`)}>{c.detailedEdit}</Button>}
      {outcome && outcome.state !== 'sent' && <small role="alert" className="parameter-setting__error" data-outcome={outcome.state}>
        {outcome.code === 'pending_change_exists' ? t.code_pending_change_exists : outcome.state === 'uncertain' ? c.rowUncertain : c.rowRefused}</small>}
    </div>
    <div className="parameter-setting__state">{dirty ? <Badge tone="warning" data-setting-state="DIRTY">{c.state_DIRTY}</Badge> : <SettingBadge item={item} c={c}/>}
      {/* An approved company value is not yet allowed for positive (safety) use until its owner verifies it; the row says so. */}
      {!dirty && settingState(item) === 'CHANGED' && item.effective?.positiveUseAllowed === false && <small data-state="not-active">{c.notActiveYet}</small>}</div>
    <details className="parameter-setting__technical">
      <summary>{c.technical}</summary>
      <dl className="parameter-facts">
        <div><dt>{u.technicalKey}</dt><dd><bdi dir="ltr"><code>{item.key}</code></bdi></dd></div>
        <div><dt>{c.sourceDocument}</dt><dd>{item.ownerDocument ?? '—'} · <code>54.01 {item.sourceLocator}</code></dd></div>
        <div><dt>SHA-256</dt><dd><code>{inventory.source.sha256}</code></dd></div>
        <div><dt>{u.lastChange}</dt><dd>{item.lastChangedAt ? <When lang={lang} value={item.lastChangedAt}/> : u.never}</dd></div>
      </dl>
      <Button type="button" size="sm" variant="link" onClick={() => open(`${base}/definitions/${item.key}`)}>{c.history}</Button>
    </details>
  </li>
}
