import { useEffect, useState, type MouseEvent, type ReactNode } from 'react'
import { ConfirmAction, FourEyesNote } from '../components/patterns'
import { personLabel } from '../lib/person-label'
import type { Locale as AppLocale } from '../i18n'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { EnterpriseActions, EnterpriseField } from './EnterprisePatterns'
import { DecisionForm, RequiredMark, openField, useDecisionForm, type DecisionFormState } from './decision-form'
import { ApiError, companies, vessels } from './api'
import { localToIso, type AdminCommand } from './user-admin-api'
import { EffectiveView, RevisionBadge, RiskBadge, ScopeView, StatusBadge, ValueView, When, localZone, word, type Copy } from './parameter-view'
import { inheritAllowed, parameterApi, parseInteger, reasonValid, revisionRefValid, selectorValue, type Change, type ChangePage, type ChangeSummary, type Context, type Definition,
  type Effective, type Inventory, type InventoryItem, type ParameterValue, type Revision, type RevisionRef, type Scope, type ValueMode } from './parameter-api'
import { SystemValue } from '../components/CodeLabel'
import { TechnicalDetails } from '../components/TechnicalDetails'

const base = '/app/tenant-configuration'
type Move = (href: string) => void
type Run = (command: AdminCommand) => Promise<void>
type ContextForm = { scopeKind: Scope; scopeId: string; selectors: Record<string, string> }
const code = (e: unknown) => e instanceof ApiError ? e.code : 'request_failed'

function readContext(item: InventoryItem, form: ContextForm): Context | null {
  // A non-writable definition resolves from its owner or canonical record and takes no selector here.
  const names = item.writable ? item.requiredSelectors : []
  if (form.scopeKind !== 'TENANT' && !form.scopeId || names.some(n => !selectorValue(form.selectors[n] ?? ''))) return null
  return { key: item.key, scopeKind: form.scopeKind, scopeId: form.scopeKind === 'TENANT' ? null : form.scopeId, applicability: Object.fromEntries(names.map(n => [n, form.selectors[n]])) }
}

// Company/vessel choices come from the authorized directory reads; the server re-checks the chosen scope.
function ScopeTarget({ t, kind, value, onChange, prefix, disabled, form }: { t: Copy; kind: 'COMPANY' | 'VESSEL'; value: string; onChange: (id: string) => void; prefix: string; disabled: boolean; form?: DecisionFormState }) {
  const [search, setSearch] = useState(''), [options, setOptions] = useState<{ id: string; label: string }[] | null>([])
  useEffect(() => {
    const c = new AbortController()
    const timer = setTimeout(() => {
      const read: Promise<{ items: { id: string; code: string; name: string }[] }> = kind === 'COMPANY' ? companies(0, c.signal, search.trim()) : vessels(0, '', c.signal, search.trim())
      read.then(page => { if (!c.signal.aborted) setOptions(page.items.map(x => ({ id: x.id, label: `${x.code} · ${x.name}` }))) })
        .catch(() => { if (!c.signal.aborted) setOptions(null) })
    }, 250)
    return () => { clearTimeout(timer); c.abort() }
  }, [kind, search])
  const listed = !value || (options ?? []).some(o => o.id === value)
  // DESIGN-07: each label stands with its control (EnterpriseField), so that the shared column grid keeps them together.
  return <>
    <EnterpriseField label={t.search} htmlFor={prefix + '-target-q'}><input id={prefix + '-target-q'} type="search" maxLength={100} value={search} disabled={disabled} onChange={e => setSearch(e.target.value)}/></EnterpriseField>
    <EnterpriseField required label={word(t, 'scope_' + kind)} htmlFor={prefix + '-target'}><select {...form ? form.input(prefix + '-target') : { id: prefix + '-target' }} value={value} disabled={disabled} onChange={e => onChange(e.target.value)}><option value="">—</option>
      {!listed && <option value={value}>{value}</option>}{(options ?? []).map(o => <option key={o.id} value={o.id}>{o.label}</option>)}</select>{form?.error(prefix + '-target')}
      {options === null && <p role="alert">{t.error}</p>}</EnterpriseField>
  </>
}

function ContextFields({ t, item, form, onChange, offered, prefix, disabled = false, check }: { t: Copy; item: InventoryItem; form: ContextForm; onChange: (f: ContextForm) => void
  offered: Scope[]; prefix: string; disabled?: boolean; check?: DecisionFormState }) {
  return <>
    <EnterpriseField size="short" label={t.scope} htmlFor={prefix + '-scope'}><select id={prefix + '-scope'} value={form.scopeKind} disabled={disabled} onChange={e => onChange({ ...form, scopeKind: e.target.value as Scope, scopeId: '' })}>
      {offered.map(s => <option key={s} value={s}>{word(t, 'scope_' + s)}</option>)}</select></EnterpriseField>
    {(form.scopeKind === 'COMPANY' || form.scopeKind === 'VESSEL') &&
      <ScopeTarget key={form.scopeKind} t={t} kind={form.scopeKind} value={form.scopeId} onChange={scopeId => onChange({ ...form, scopeId })} prefix={prefix} disabled={disabled} form={check}/>}
    {item.writable && item.requiredSelectors.map(name => { const value = form.selectors[name] ?? '', id = `${prefix}-s-${name}`, wrong = check?.of(id)
      return <EnterpriseField key={name} required label={<>{t.selector}: <SystemValue value={name}/></>} htmlFor={id}>
        <input id={id} maxLength={128} autoComplete="off" value={value} disabled={disabled} aria-invalid={value !== '' && !selectorValue(value) || !!wrong || undefined} aria-describedby={[id + '-hint', wrong && id + '-error'].filter(Boolean).join(' ')}
          onChange={e => onChange({ ...form, selectors: { ...form.selectors, [name]: e.target.value } })}/>
        <small id={id + '-hint'}>{t.selectorHint}</small>{check?.error(id)}</EnterpriseField> })}
  </>
}
/** The open points of a context (scope target, selectors), in the order of the form. */
function contextProblems(t: Copy, item: InventoryItem, form: ContextForm, prefix: string) {
  const names = item.writable ? item.requiredSelectors : []
  return [form.scopeKind !== 'TENANT' && !form.scopeId && openField(prefix + '-target', word(t, 'scope_' + form.scopeKind)),
    ...names.map(n => { const v = form.selectors[n] ?? ''; return !selectorValue(v) && openField(`${prefix}-s-${n}`, `${t.selector}: ${n}`, v ? 'invalid' : 'required') })]
}

function Facts({ t, item }: { t: Copy; item: InventoryItem }) {
  const rows: [string, ReactNode][] = [
    [t.owner, item.ownerDomain],
    [t.kind, word(t, 'kind_' + item.classification)],
    [t.valueType, <><SystemValue value={item.valueType ?? t.notDeclared}/>{item.unit && <> · {word(t, 'unit_' + item.unit)}</>}</>],
    [t.range, item.minimum !== null || item.maximum !== null ? `${item.minimum ?? '…'} – ${item.maximum ?? '…'}` : t.notDeclared],
    [t.risk, <RiskBadge t={t} risk={item.risk}/>],
    [t.scope, item.allowedScopes.map(s => word(t, 'scope_' + s)).join(', ') || t.notDeclared],
    [t.selector, item.requiredSelectors.length ? <SystemValue value={item.requiredSelectors.join(', ')}/> : t.none],
    [t.fallback, word(t, 'fallback_' + item.fallback)],
    [t.sourceDefault, item.sourceDefault === null ? t.none : <><SystemValue value={item.sourceDefault}/> <small>{t.defaultNotActive}</small></>]]
  return <><dl className="parameter-facts">{rows.map(([label, value]) => <div key={label}><dt>{label}</dt><dd>{value}</dd></div>)}</dl>
    <TechnicalDetails>{t.sourceDocument}: {item.ownerDocument ?? t.notDeclared} · {t.locator}: <code>54.01 {item.sourceLocator}</code></TechnicalDetails></>
}

// Effective value of one exact context, now or as it was known at a past instant (effectiveAt and knownAt are separate).
function Resolver({ t, lang, item, disabled }: { t: Copy; lang: AppLocale; item: InventoryItem; disabled: boolean }) {
  const [form, setForm] = useState<ContextForm>({ scopeKind: item.writable && !item.allowedScopes.includes('TENANT') ? 'VESSEL' : 'TENANT', scopeId: '', selectors: {} })
  const [historical, setHistorical] = useState(false), [effectiveAt, setEffectiveAt] = useState(''), [knownAt, setKnownAt] = useState('')
  const [result, setResult] = useState<Effective | null>(null), [problem, setProblem] = useState(''), [busy, setBusy] = useState(false)
  const context = readContext(item, form), effectiveIso = localToIso(effectiveAt), knownIso = localToIso(knownAt)
  const ready = context !== null && (!historical || effectiveIso !== null && knownIso !== null)
  const reset = () => { setResult(null); setProblem('') }
  const read = async () => {
    if (context === null || !ready || busy) return
    setBusy(true); reset()
    try { setResult(await parameterApi.effective(context, historical && effectiveIso && knownIso ? { effectiveAt: effectiveIso, knownAt: knownIso } : null, AbortSignal.timeout(15000))) }
    catch (e) { setProblem(code(e)) } finally { setBusy(false) }
  }
  return <section aria-label={t.resolve}>
    <h3>{t.resolve}</h3>
    <form className="form-sheet parameter-form" aria-label={t.resolve} onSubmit={e => { e.preventDefault(); void read() }}>
      <div className="form-grid"><ContextFields t={t} item={item} form={form} onChange={f => { setForm(f); reset() }} offered={['TENANT', 'COMPANY', 'VESSEL']} prefix="pm-r" disabled={busy}/><div className="form-field parameter-check"><input id="pm-r-hist" type="checkbox" checked={historical} disabled={busy} onChange={e => { setHistorical(e.target.checked); reset() }}/><label htmlFor="pm-r-hist">{t.asOf}</label></div>
      {historical && <>
        <div className="form-field"><label htmlFor="pm-r-eff">{t.effectiveAt} ({localZone()})</label>
        <input id="pm-r-eff" type="datetime-local" required disabled={busy} value={effectiveAt} onChange={e => { setEffectiveAt(e.target.value); reset() }}/></div>
        <div className="form-field"><label htmlFor="pm-r-known">{t.knownAt} ({localZone()})</label>
        <input id="pm-r-known" type="datetime-local" required disabled={busy} value={knownAt} onChange={e => { setKnownAt(e.target.value); reset() }}/></div></>}</div>
      <EnterpriseActions layout="form"><Button type="submit" variant="outline" disabled={disabled || busy || !ready}>{t.resolve}</Button></EnterpriseActions>
    </form>
    {problem && <p role="alert" data-code={problem}>{word(t, 'code_' + problem)}</p>}
    {result && <div role="status" data-mode={result.mode}>
      {result.mode === 'HISTORICAL' && <Badge tone="warning" data-historical="true">{t.historical}</Badge>}
      {result.aliasOf && <p>{t.aliasOf}: <a href={`${base}/definitions/${result.aliasOf}`}>{result.aliasOf}</a></p>}
      <EffectiveView t={t} lang={lang} effective={result} unit={item.unit}/></div>}
  </section>
}

export function DefinitionDetail({ t, lang, item, inventory, definition, page, disabled, move }: { t: Copy; lang: AppLocale; item: InventoryItem; inventory: Inventory
  definition: Definition | null; page: ChangePage | null; disabled: boolean; move: Move }) {
  return <section aria-label={item.key} data-definition={item.key}>
    <h2 className="parameter-wrap"><bdi dir="ltr">{item.key}</bdi> <StatusBadge t={t} item={item}/></h2>
    {item.status === 'NOT_IMPLEMENTED' && <p role="note" data-state="not-implemented">{t.notImplementedNote}</p>}
    {item.managedAt && <p role="note">{t.ownerScreenNote} <Button type="button" variant="link" onClick={() => move(item.managedAt!)}>{t.openOwner}</Button></p>}
    {item.status === 'IMPLEMENTED' && !item.writable && <p role="note" data-state="not-editable">{t.notEditable}</p>}
    <Facts t={t} item={item}/>
    {definition && <p><small>{t.definitionVersion}: {definition.definitionVersion} · {t.adapter}: {word(t, 'adapter_' + definition.ownerVerification)}</small></p>}
    {item.writable && (inventory.canDraft
      ? <EnterpriseActions align="start"><Button type="button" disabled={disabled} onClick={() => move(`${base}/new/${item.key}`)}>{t.newDraft}</Button></EnterpriseActions>
      : <p data-state="cannot-draft">{t.cannotDraft}</p>)}
    {item.status === 'IMPLEMENTED' && (inventory.canResolve ? <Resolver t={t} lang={lang} item={item} disabled={disabled}/> : <p data-state="cannot-resolve">{t.cannotResolve}</p>)}
    {page && <section aria-label={t.storedValues}><h3>{t.storedValues}</h3>
      {page.items.length === 0 ? <p data-state="empty">{t.noChanges}</p> : <ul className="parameter-cards">{page.items.map(c => <li key={c.id} data-change={c.id}>
        <p><ScopeView t={t} root={c} label={c.scopeLabel}/></p>
        <div>{t.selectedValue}: {c.current ? <ValueView t={t} value={c.current.value} unit={item.unit} inherit={c.current.valueMode === 'INHERIT'}/> : t.noValue}
          {c.pending && <> <RevisionBadge t={t} state="IN_REVIEW"/></>}</div>
        <Button type="button" variant="outline" size="sm" onClick={() => move(`${base}/changes/${c.id}`)}>{t.openHistory}</Button></li>)}</ul>}
      {page.hasMore && <p><Button type="button" variant="link" onClick={() => move(`${base}/changes?all=1`)}>{t.allChanges}</Button></p>}
    </section>}
  </section>
}

const refFields = ['objectType', 'objectId', 'revisionId', 'contentHash'] as const
// Valid placeholders so that one reference field can be judged alone; never sent.
const validRef: RevisionRef = { ownerDomain: 'x', objectType: 'X', objectId: '11111111-1111-4111-8111-111111111111', revisionId: '11111111-1111-4111-8111-111111111111', contentHash: '0'.repeat(64) }
function refOf(value: ParameterValue, ownerDomain: string): RevisionRef {
  const source: Record<string, ParameterValue> = value && typeof value === 'object' && !Array.isArray(value) ? value : {}
  const field = (k: string) => { const v = source[k]; return typeof v === 'string' ? v : '' }
  return { ownerDomain, objectType: field('objectType'), objectId: field('objectId'), revisionId: field('revisionId'), contentHash: field('contentHash') }
}
function typedValue(item: InventoryItem, raw: string, ref: RevisionRef): ParameterValue {
  if (item.valueType === 'INTEGER') return parseInteger(raw, item.minimum, item.maximum)
  if (item.valueType === 'BOOLEAN') return raw === 'true' ? true : raw === 'false' ? false : null
  return item.valueType === 'REVISION_REF' && revisionRefValid(ref) ? { ...ref } : null
}

// CFG-S02: typed proposal. "Check" reads the current value and the exact record version; only a checked, unchanged form can be sent.
export function DraftForm({ t, lang, item, definitionVersion, canResolve, change, revision, disabled, run, move }: { t: Copy; lang: AppLocale; item: InventoryItem
  definitionVersion: number; canResolve: boolean; change: Change | null; revision: Revision | null; disabled: boolean; run: Run; move: Move }) {
  const offered = item.allowedScopes.filter(s => s !== 'GLOBAL')
  const [form, setForm] = useState<ContextForm>(change ? { scopeKind: change.scopeKind, scopeId: change.scopeId, selectors: change.applicability }
    : { scopeKind: offered[0] ?? 'TENANT', scopeId: '', selectors: {} })
  const [mode, setMode] = useState<ValueMode>(revision?.valueMode ?? 'VALUE')
  const [raw, setRaw] = useState(typeof revision?.value === 'number' || typeof revision?.value === 'boolean' ? String(revision.value) : '')
  const [ref, setRef] = useState<RevisionRef>(() => refOf(revision?.value ?? null, item.ownerDomain))
  const [from, setFrom] = useState(''), [to, setTo] = useState(''), [reason, setReason] = useState('')
  const [preview, setPreview] = useState<{ effective: Effective | null; existing: ChangeSummary | null } | null>(null)
  const [problem, setProblem] = useState(''), [busy, setBusy] = useState(false)
  const edited = () => { setPreview(null); setProblem('') }
  const context = readContext(item, form), canInherit = inheritAllowed(item, form.scopeKind), value = typedValue(item, raw, ref)
  const effectiveFrom = from ? localToIso(from) : null, effectiveTo = to ? localToIso(to) : null
  const datesValid = (!from || effectiveFrom !== null) && (!to || effectiveTo !== null && (effectiveFrom === null || Date.parse(effectiveTo) > Date.parse(effectiveFrom)))
  const ready = context !== null && (mode === 'INHERIT' ? canInherit : value !== null) && datesValid && reasonValid(reason)
  // DESIGN-07: the same rules as `ready`, each with the field that answers it; "Check" with open points names them and reads nothing.
  const badRef = refFields.find(f => !revisionRefValid({ ...validRef, [f]: ref[f] }))
  const draft = useDecisionForm({ form, mode, raw, ref, from, to, reason }, [...contextProblems(t, item, form, 'pm-d'),
    mode === 'INHERIT' && !canInherit && openField('pm-d-mode', t.valueMode, 'invalid'),
    mode === 'VALUE' && value === null && (item.valueType === 'REVISION_REF' ? openField('pm-d-' + (badRef ?? refFields[0]), word(t, 'ref_' + (badRef ?? refFields[0])), ref[badRef ?? refFields[0]] ? 'invalid' : 'required')
      : openField('pm-d-value', t.newValue, raw ? 'invalid' : 'required')),
    !datesValid && (from && effectiveFrom === null ? openField('pm-d-from', t.effectiveFrom, 'invalid') : openField('pm-d-to', t.effectiveTo, 'invalid')),
    !reasonValid(reason) && openField('pm-d-reason', t.reason, reason.trim() ? 10 : 'required')])
  const check = async () => {
    if (context === null || !ready || busy) return
    setBusy(true); edited()
    try {
      const signal = AbortSignal.timeout(15000)
      const [effective, existing] = await Promise.all([canResolve ? parameterApi.effective(context, null, signal) : null, parameterApi.exactChange(context, signal)])
      setPreview({ effective, existing })
    } catch (e) { setProblem(code(e)) } finally { setBusy(false) }
  }
  const send = () => {
    if (context === null || !ready || !preview || preview.existing?.pending || disabled) return
    void run(parameterApi.propose({ ...context, definitionVersion, expectedVersion: preview.existing?.version ?? 0, valueMode: mode, value: mode === 'VALUE' ? value : null,
      effectiveFrom, effectiveTo, reason }))
  }
  return <section aria-label={t.newDraft} data-draft={item.key}>
    <h2 className="parameter-wrap">{t.newDraft}: <bdi dir="ltr">{item.key}</bdi></h2>
    <Facts t={t} item={item}/>
    {revision && <p role="note" data-state="rollback">{t.rollbackNote} {t.revision} {revision.sequence}</p>}
    <DecisionForm label={t.newDraft} form={draft} onSubmit={() => void check()} submit={<Button type="submit" disabled={disabled || busy}>{t.check}</Button>}>
      <ContextFields t={t} item={item} form={form} onChange={f => { setForm(f); edited() }} offered={offered} prefix="pm-d" disabled={busy || change !== null} check={draft}/>
      <EnterpriseField size="short" rowStart label={t.valueMode} htmlFor="pm-d-mode"><select {...draft.input('pm-d-mode')} value={mode} disabled={busy} onChange={e => { setMode(e.target.value as ValueMode); edited() }}><option value="VALUE">{t.mode_VALUE}</option>
        {(canInherit || mode === 'INHERIT') && <option value="INHERIT">{t.mode_INHERIT}</option>}</select>{draft.error('pm-d-mode')}</EnterpriseField>
      {mode === 'VALUE' && item.valueType === 'INTEGER' &&
        <EnterpriseField size="short" required label={<>{t.newValue}{item.unit && <> ({word(t, 'unit_' + item.unit)})</>}</>} htmlFor="pm-d-value">
        <input {...draft.input('pm-d-value', 'pm-d-value-hint')} inputMode="numeric" maxLength={17} autoComplete="off" value={raw} disabled={busy} aria-invalid={raw !== '' && value === null || !!draft.of('pm-d-value') || undefined}
          onChange={e => { setRaw(e.target.value); edited() }}/>
        <small id="pm-d-value-hint">{t.range}: {item.minimum ?? '…'} – {item.maximum ?? '…'}</small>{draft.error('pm-d-value')}</EnterpriseField>}
      {mode === 'VALUE' && item.valueType === 'BOOLEAN' &&
        <EnterpriseField size="short" required label={t.newValue} htmlFor="pm-d-value">
        <select {...draft.input('pm-d-value')} value={raw} disabled={busy} onChange={e => { setRaw(e.target.value); edited() }}><option value="">—</option><option value="true">{t.yes}</option>
          <option value="false">{t.no}</option></select>{draft.error('pm-d-value')}</EnterpriseField>}
      {mode === 'VALUE' && item.valueType === 'REVISION_REF' && <fieldset><legend>{t.refLegend}<RequiredMark/></legend>
        <p><small>{t.refHint}</small></p>
        <p>{t.ref_ownerDomain}: <SystemValue value={item.ownerDomain}/></p>
        {refFields.map(f => <EnterpriseField key={f} className="parameter-field" required label={word(t, 'ref_' + f)} htmlFor={'pm-d-' + f}>
          <input {...draft.input('pm-d-' + f)} maxLength={64} autoComplete="off" spellCheck={false} value={ref[f]} disabled={busy}
            aria-invalid={ref[f] !== '' && !revisionRefValid({ ...validRef, [f]: ref[f] }) || !!draft.of('pm-d-' + f) || undefined} onChange={e => { setRef({ ...ref, [f]: e.target.value.trim() }); edited() }}/>{draft.error('pm-d-' + f)}</EnterpriseField>)}</fieldset>}
      <EnterpriseField size="short" rowStart label={`${t.effectiveFrom} (${localZone()})`} htmlFor="pm-d-from">
      <input {...draft.input('pm-d-from', 'pm-d-from-hint')} type="datetime-local" value={from} disabled={busy} onChange={e => { setFrom(e.target.value); edited() }}/>
      <small id="pm-d-from-hint">{effectiveFrom ? <When lang={lang} value={effectiveFrom}/> : t.fromHint}</small>{draft.error('pm-d-from')}</EnterpriseField>
      <EnterpriseField size="short" label={`${t.effectiveTo} (${localZone()})`} htmlFor="pm-d-to">
      <input {...draft.input('pm-d-to')} type="datetime-local" value={to} disabled={busy} aria-invalid={!datesValid || undefined} onChange={e => { setTo(e.target.value); edited() }}/>{draft.error('pm-d-to')}</EnterpriseField>
      <EnterpriseField size="full" required label={t.reason} htmlFor="pm-d-reason">
      <textarea {...draft.input('pm-d-reason', 'pm-d-reason-hint')} minLength={10} maxLength={2000} rows={3} value={reason} disabled={busy} onChange={e => { setReason(e.target.value); edited() }}/>
      <small id="pm-d-reason-hint">{t.reasonHint}</small>{draft.error('pm-d-reason')}</EnterpriseField>
    </DecisionForm>
    {problem && <p role="alert" data-code={problem}>{word(t, 'code_' + problem)}</p>}
    {preview && <section aria-label={t.preview} data-preview="ready"><h3>{t.preview}</h3>
      <div className="parameter-diff">
        <div><h4>{t.effective}</h4>{preview.effective ? <EffectiveView t={t} lang={lang} effective={preview.effective} unit={item.unit}/> : <p>{t.cannotResolve}</p>}</div>
        <div><h4>{t.newValue}</h4><ValueView t={t} value={mode === 'VALUE' ? value : null} unit={item.unit} inherit={mode === 'INHERIT'}/></div></div>
      <p role="note" data-state="not-configured">{t.impactMissing}</p>
      {preview.existing?.pending
        ? <p role="alert" data-state="pending-exists">{t.code_pending_change_exists} <Button type="button" variant="link" onClick={() => move(`${base}/changes/${preview.existing!.id}`)}>{t.openHistory}</Button></p>
        : <EnterpriseActions align="start"><Button type="button" disabled={disabled} onClick={send}>{t.propose}</Button></EnterpriseActions>}
      <p><small>{t.proposeNote}</small></p></section>}
  </section>
}

// CFG-S03 decision and CFG-S05 immutable history of one key + scope + selector record.
export function ChangeDetail({ t, lang, change, summary, item, inventory, actorId, disabled, run, move }: { t: Copy; lang: AppLocale; change: Change; summary: ChangeSummary | null
  item: InventoryItem | null; inventory: Inventory; actorId: string | null; disabled: boolean; run: Run; move: Move }) {
  const [reason, setReason] = useState('')
  const pending = change.revisions.find(r => r.id === change.pendingRevisionId) ?? null, current = summary?.current ?? null, unit = item?.unit
  // The server enforces separation of duties; the page only says why the buttons are closed.
  const own = pending !== null && actorId !== null && pending.authorId.toLowerCase() === actorId.toLowerCase()
  const synthetic = pending !== null && pending.provenance !== 'DeclaredUnverified'
  const closed = disabled || own || actorId === null
  // DESIGN-07: the decision reason is asked on the press: Approve or Reject with a short reason names it and opens no confirmation.
  const decision = useDecisionForm({ reason }, [!reasonValid(reason) && openField('pm-decision', t.decisionReason, reason.trim() ? 10 : 'required')])
  const gate = (event: MouseEvent) => { if (event.target instanceof Element && event.target.closest('[aria-haspopup="dialog"]') && !decision.pass()) { event.stopPropagation(); event.preventDefault() } }
  const history = [...change.revisions].sort((a, b) => b.sequence - a.sequence)
  return <section aria-label={change.key} data-change-detail={change.id}>
    <h2 className="parameter-wrap"><Button type="button" variant="link" onClick={() => move(`${base}/definitions/${change.key}`)}><bdi dir="ltr">{change.key}</bdi></Button>
      {item && <> <RiskBadge t={t} risk={item.risk}/></>}</h2>
    <p><ScopeView t={t} root={change} label={summary?.scopeLabel}/></p>
    {pending && <section aria-label={t.decision} data-pending={pending.id}><h3>{t.decision} <RevisionBadge t={t} state="IN_REVIEW"/></h3>
      <div className="parameter-diff">
        <div><h4>{t.selectedValue}</h4>{current ? <ValueView t={t} value={current.value} unit={unit} inherit={current.valueMode === 'INHERIT'}/> : <p>{t.noValue}</p>}</div>
        <div><h4>{t.newValue}</h4><ValueView t={t} value={pending.value} unit={unit} inherit={pending.valueMode === 'INHERIT'}/></div></div>
      <p>{t.effectiveFrom}: <When lang={lang} value={pending.effectiveFrom}/>{pending.effectiveTo && <> · {t.effectiveTo}: <When lang={lang} value={pending.effectiveTo}/></>}</p>
      <p>{t.author}: {personLabel(pending.authorId, { self: actorId, locale: lang })} · {t.reason}: <span className="parameter-wrap">{pending.reason}</span></p>
      <p role="note" data-state="not-configured">{t.impactMissing}</p>
      {/* UAT2-DEFS-20261207: the proposer gets no decision controls at all (never shown and then refused); the server still enforces it. */}
      {own && <FourEyesNote language={lang}><span data-state="own-proposal">{t.ownProposal}</span></FourEyesNote>}
      {synthetic && <p role="note" data-state="synthetic">{t.code_synthetic_not_approvable}</p>}
      {own ? null : !inventory.canApprove && !inventory.canReject ? <p data-state="cannot-decide">{t.cannotDecide}</p>
        : <DecisionForm label={t.decision} form={decision} onSubmit={() => undefined} after={<p><small>{t.approveNote}</small></p>}
          submit={<span className="parameter-decision-actions" style={{ display: 'contents' }} onClickCapture={gate}>
            {inventory.canApprove && !synthetic && <ConfirmAction label={t.approve} language={lang} disabled={closed} onConfirm={() => { if (reasonValid(reason)) void run(parameterApi.decide(change, pending.id, 'approve', reason)) }}/>}
            {inventory.canReject && <ConfirmAction variant="destructive" label={t.reject} language={lang} disabled={closed} onConfirm={() => { if (reasonValid(reason)) void run(parameterApi.decide(change, pending.id, 'reject', reason)) }}/>}
          </span>}>
          <EnterpriseField size="full" required label={t.decisionReason} htmlFor="pm-decision">
          <textarea {...decision.input('pm-decision', 'pm-decision-hint')} minLength={10} maxLength={2000} rows={3} value={reason} onChange={e => setReason(e.target.value)}/>
          <small id="pm-decision-hint">{t.reasonHint}</small>{decision.error('pm-decision')}</EnterpriseField>
        </DecisionForm>}
    </section>}
    <section aria-label={t.history}><h3>{t.history}</h3><p><small>{t.historyNote}</small></p>
      <ol className="parameter-cards">{history.map(r => <li key={r.id} data-revision={r.id}>
        <p><strong>{t.revision} {r.sequence}</strong> <RevisionBadge t={t} state={r.state}/>{' '}
          {r.id === current?.id ? <Badge tone="info" data-current="true">{t.selectedValue}</Badge>
            : summary?.scheduled.some(s => s.id === r.id) ? <Badge tone="neutral" data-scheduled="true">{t.scheduled}</Badge>
              : r.state !== 'IN_REVIEW' && <Badge tone="neutral" data-historical="true">{t.historical}</Badge>}</p>
        <div><ValueView t={t} value={r.value} unit={unit} inherit={r.valueMode === 'INHERIT'}/></div>
        <dl className="parameter-facts">
          <div><dt>{t.recordedAt}</dt><dd><When lang={lang} value={r.authoredAt}/></dd></div>
          <div><dt>{t.effectiveFrom}</dt><dd><When lang={lang} value={r.decision?.selectedFrom ?? r.effectiveFrom}/></dd></div>
          {r.effectiveTo && <div><dt>{t.effectiveTo}</dt><dd><When lang={lang} value={r.effectiveTo}/></dd></div>}
          <div><dt>{t.author}</dt><dd>{personLabel(r.authorId, { self: actorId, locale: lang })}</dd></div>
          <div><dt>{t.reason}</dt><dd className="parameter-wrap">{r.reason}</dd></div>
          {r.decision && <>
            <div><dt>{t.approver}</dt><dd>{personLabel(r.decision.deciderId, { self: actorId, locale: lang })} · <When lang={lang} value={r.decision.decidedAt}/></dd></div>
            <div><dt>{t.decisionReason}</dt><dd className="parameter-wrap">{r.decision.reason}</dd></div></>}
          <div><dt>SHA-256</dt><dd><SystemValue value={r.contentHash}/></dd></div>
        </dl>
        {inventory.canDraft && item?.writable && r.state !== 'IN_REVIEW' && !pending &&
          <Button type="button" variant="outline" size="sm" disabled={disabled} onClick={() => move(`${base}/new/${change.key}?change=${change.id}&revision=${r.id}`)}>{t.rollback}</Button>}
      </li>)}</ol></section>
  </section>
}
