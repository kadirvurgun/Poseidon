import { useCallback, useMemo, useState } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { EnterpriseActions } from './EnterprisePatterns'
import { PublishFlow } from '../components/manage'
import { configApi, type Definition, type DefinitionContent, type DefinitionKind, type DefinitionList, type FieldDefinition, type LookupItem } from './config-reports-api'
import { ConfigShell, failureText, fieldError, fill, when, word, useConfigLocation, type ConfigCopy, type ConfigView } from './ConfigShell'

// v6 system-lookups and dynamic-fields (Parametreler design, "sistem tanımları" and "Formlara kod yazmadan alan ekleyin"). One person prepares a
// revision, another one publishes it; a published revision is never edited. A code or field that a record uses is only made inactive.
const paths = ['/app/system-lookups', '/app/dynamic-fields'] as const
export const definitionRoute = (pathname: string) => {
  const match = /^\/app\/(system-lookups|dynamic-fields)\/?$/.exec(pathname)
  return match ? { kind: (match[1] === 'system-lookups' ? 'LOOKUP_LIST' : 'FIELD_SET') as DefinitionKind } : null
}
type Loaded = { lists: DefinitionList; fields?: DefinitionList }
type Group = { code: string; inForce: Definition | null; published: Definition | null; draft: Definition | null; history: Definition[] }

export function groupDefinitions(items: Definition[]): Group[] {
  const codes = [...new Set(items.map(i => i.code))].sort()
  return codes.map(code => {
    const rows = items.filter(i => i.code === code).sort((a, b) => b.revision - a.revision)
    return { code, inForce: rows.find(r => r.inForce) ?? null, published: rows.find(r => r.state === 'PUBLISHED') ?? null, draft: rows.find(r => r.state === 'DRAFT') ?? null, history: rows }
  })
}

export function TenantDefinitionsWorkspace() {
  const [href, navigate] = useConfigLocation(paths)
  const route = definitionRoute(href.split('?')[0]) ?? { kind: 'LOOKUP_LIST' as const }
  const load = useCallback(async (signal: AbortSignal): Promise<Loaded> => {
    const lists = await configApi.definitions('LOOKUP_LIST', signal)
    // The field editor offers the published lists; the list screen needs no field sets.
    return route.kind === 'FIELD_SET' ? { lists, fields: await configApi.definitions('FIELD_SET', signal) } : { lists }
  }, [route.kind])
  return <ConfigShell settings={route.kind === 'LOOKUP_LIST' ? 'system-lookups' : 'dynamic-fields'} titleKey="pairs.m_c0f1a2b3c4d5e601" description={t => route.kind === 'LOOKUP_LIST' ? t.lookupsDescription : t.fieldsDescription} load={load} onNavigate={navigate}
    tabs={t => [{ href: '/app/system-lookups', label: t.tabLookups, current: route.kind === 'LOOKUP_LIST' }, { href: '/app/dynamic-fields', label: t.tabFields, current: route.kind === 'FIELD_SET' }]}>
    {(data, view) => <>
      <Definitions key={route.kind} kind={route.kind} list={route.kind === 'LOOKUP_LIST' ? data.lists : data.fields!} lookups={data.lists} view={view}/>
    </>}
  </ConfigShell>
}

function stateBadge(t: ConfigCopy, g: Group) {
  if (g.inForce && g.published && g.published.id !== g.inForce.id) return <Badge tone="info">{t.stateScheduled}</Badge>
  if (g.inForce) return <Badge tone="success">{fill(t.stateInForce, { revision: g.inForce.revision })}</Badge>
  if (g.published) return <Badge tone="info">{t.stateScheduled}</Badge>
  return <Badge tone="unknown">{t.stateNotPublished}</Badge>
}

function Definitions({ kind, list, lookups, view }: { kind: DefinitionKind; list: DefinitionList; lookups: DefinitionList; view: ConfigView }) {
  const { t } = view
  const groups = useMemo(() => groupDefinitions(list.items), [list.items])
  const codes = kind === 'LOOKUP_LIST' ? groups.map(g => g.code) : list.recordTypes
  const [selected, setSelected] = useState<string | null>(codes[0] ?? null)
  const [creating, setCreating] = useState(false), [newCode, setNewCode] = useState('')
  const group = groups.find(g => g.code === selected) ?? (selected ? { code: selected, inForce: null, published: null, draft: null, history: [] } : null)
  const validNew = /^[A-Z][A-Z0-9_]{1,39}$/.test(newCode) && !newCode.startsWith('SYS_') && !codes.includes(newCode)
  return <div className="config-layout">
    <section className="config-panel" aria-label={kind === 'LOOKUP_LIST' ? t.tabLookups : t.tabFields}>
      {kind === 'LOOKUP_LIST' && list.canDraft && !creating && <EnterpriseActions><Button variant="outline" disabled={view.offline} onClick={() => setCreating(true)}>{t.newList}</Button></EnterpriseActions>}
      {creating && <form className="config-form" onSubmit={e => { e.preventDefault(); if (validNew) { setSelected(newCode); setCreating(false); setNewCode('') } }}>
        <label htmlFor="new-list-code">{t.listCode}</label>
        <input id="new-list-code" value={newCode} maxLength={40} aria-invalid={newCode !== '' && !validNew || undefined} aria-describedby="new-list-hint" onChange={e => setNewCode(e.target.value.toUpperCase())}/>
        <p id="new-list-hint" className="config-hint">{t.listCodeHint}</p>
        <EnterpriseActions><Button type="button" variant="outline" onClick={() => setCreating(false)}>{t.cancel}</Button><Button type="submit" disabled={!validNew}>{t.continue}</Button></EnterpriseActions>
      </form>}
      {!codes.length && !creating ? <StateMessage kind="empty" title={kind === 'LOOKUP_LIST' ? t.noLists : t.noRecordTypes}/> :
        <table className="config-table"><thead><tr><th scope="col">{kind === 'LOOKUP_LIST' ? t.list : t.form}</th><th scope="col">{t.status}</th><th scope="col">{t.usage}</th></tr></thead>
          <tbody>{codes.map(code => { const g = groups.find(x => x.code === code) ?? { code, inForce: null, published: null, draft: null, history: [] }; const head = g.draft ?? g.published ?? g.inForce
            return <tr key={code} aria-selected={code === selected} data-code={code}>
              <th scope="row"><Button variant="link" onClick={() => setSelected(code)}>{kind === 'LOOKUP_LIST' ? head?.content.name ?? t.unnamed : word(t, 'record_', code)}</Button>
                {kind === 'LOOKUP_LIST' && <span className="config-secondary">{code}</span>}</th>
              <td>{stateBadge(t, g)}{g.draft && <> <Badge tone="warning">{t.draftOpen}</Badge></>}</td>
              <td>{(head?.inUse.length ?? 0) > 0 ? fill(t.inUseCount, { count: head!.inUse.length }) : t.notUsed}</td></tr> })}</tbody></table>}
      {kind === 'LOOKUP_LIST' && <SystemLists t={t} lists={list.systemLists}/>}
    </section>
    {group && <DefinitionEditor key={`${kind}:${group.code}:${group.draft?.version ?? 0}:${group.published?.id ?? ''}`} kind={kind} group={group} list={list} lookups={lookups} view={view}/>}
  </div>
}

function SystemLists({ t, lists }: { t: ConfigCopy; lists: DefinitionList['systemLists'] }) {
  return <section aria-labelledby="system-lists-title" className="config-system">
    <h2 id="system-lists-title">{t.systemLists}</h2><p className="config-hint">{t.systemListsHint}</p>
    <ul>{lists.map(l => <li key={l.code}><strong>{word(t, 'sys_', l.code)}</strong> <Badge tone="neutral">{t.readOnly}</Badge>
      <span className="config-secondary">{l.codes.map(c => word(t, 'sysv_', c)).join(' · ')}</span></li>)}</ul>
  </section>
}

const emptyContent = (kind: DefinitionKind): DefinitionContent => kind === 'LOOKUP_LIST' ? { name: null, items: [], fields: [] } : { name: null, items: [], fields: [] }
const toLocal = (iso: string | null) => iso === null ? '' : new Date(new Date(iso).getTime() - new Date(iso).getTimezoneOffset() * 60000).toISOString().slice(0, 16)

function DefinitionEditor({ kind, group, list, lookups, view }: { kind: DefinitionKind; group: Group; list: DefinitionList; lookups: DefinitionList; view: ConfigView }) {
  const { t, language, user } = view
  const base = group.draft?.content ?? group.published?.content ?? emptyContent(kind)
  const [content, setContent] = useState<DefinitionContent>(() => structuredClone(base))
  const [errors, setErrors] = useState<Record<string, string[]>>({}), [message, setMessage] = useState<string | null>(null), [busy, setBusy] = useState(false)
  const [reason, setReason] = useState(''), [from, setFrom] = useState('')
  const used = new Set([...(group.published?.inUse ?? []), ...(group.draft?.inUse ?? [])])
  const published = new Set(kind === 'LOOKUP_LIST' ? (group.published?.content.items.map(i => i.code) ?? []) : (group.published?.content.fields.map(f => f.key) ?? []))
  const editable = list.canDraft && (!group.draft || group.draft.canEdit) && !view.offline
  const listOptions = [...groupDefinitions(lookups.items).filter(g => g.published).map(g => ({ code: g.code, label: g.published!.content.name ?? g.code })),
    ...lookups.systemLists.map(s => ({ code: s.code, label: word(t, 'sys_', s.code) }))]
  const run = async (action: () => Promise<unknown>, done: string) => {
    if (!user.csrfToken) return
    setBusy(true); setErrors({}); setMessage(null)
    try { await action(); setMessage(done); view.reload() }
    catch (error) { setErrors((error as { errors?: Record<string, string[]> }).errors ?? {}); setMessage(failureText(t, error)) }
    finally { setBusy(false) }
  }
  const save = () => run(() => configApi.saveDefinition({ id: group.draft?.id ?? crypto.randomUUID(), kind, code: group.code, expectedVersion: group.draft?.version ?? null, content }, user.csrfToken!, crypto.randomUUID()), t.savedDraft)
  const decide = (decision: 'PUBLISH' | 'WITHDRAW') => run(() => configApi.decide(group.draft!.id, { expectedVersion: group.draft!.version, contentHash: group.draft!.hash, decision, reason: reason.trim(),
    effectiveFrom: from ? new Date(from).toISOString() : null }, user.csrfToken!, crypto.randomUUID()), decision === 'PUBLISH' ? t.published : t.withdrawn)
  const setItem = (i: number, patch: Partial<LookupItem>) => setContent(c => ({ ...c, items: c.items.map((x, j) => j === i ? { ...x, ...patch } : x) }))
  const setField = (i: number, patch: Partial<FieldDefinition>) => setContent(c => ({ ...c, fields: c.fields.map((x, j) => j === i ? { ...x, ...patch } : x) }))
  const err = (path: string) => fieldError(t, errors, path)
  const title = kind === 'LOOKUP_LIST' ? content.name ?? group.code : word(t, 'record_', group.code)
  return <section className="config-panel config-editor" aria-labelledby="definition-title">
    <h2 id="definition-title">{title}</h2>
    <PublishFlow language={language} stage={group.draft ? (group.draft.missing.length === 0 ? 'review' : 'draft')
      : group.published && group.inForce?.id !== group.published.id ? 'scheduled' : group.inForce ? 'published' : 'none'}/>
    <p className="config-meta">{group.inForce ? fill(t.inForceSince, { revision: group.inForce.revision, date: when(group.inForce.effectiveFrom, language)! }) : t.noneInForce}
      {group.published && group.inForce?.id !== group.published.id && <> · {fill(t.scheduledFrom, { revision: group.published.revision, date: when(group.published.effectiveFrom, language)! })}</>}</p>
    {group.draft && <p className="config-meta">{fill(t.draftRevision, { revision: group.draft.revision, date: when(group.draft.savedAt, language)! })}
      {group.draft.provenance === 'SyntheticUnverified' && <> · <Badge tone="unknown">{t.fictional}</Badge></>}</p>}
    {message && <p role={Object.keys(errors).length || message !== t.savedDraft && message !== t.published && message !== t.withdrawn ? 'alert' : 'status'}>{message}</p>}
    {err('code') && <p role="alert">{err('code')}</p>}
    <fieldset disabled={!editable || busy} className="config-form">
      <legend>{group.draft ? t.editDraft : t.newRevision}</legend>
      {kind === 'LOOKUP_LIST' && <><label htmlFor="list-name">{t.listName}</label>
        <input id="list-name" value={content.name ?? ''} maxLength={120} aria-invalid={!!err('name') || undefined} onChange={e => setContent(c => ({ ...c, name: e.target.value || null }))}/>
        {err('name') && <p className="config-error">{err('name')}</p>}</>}
      <table className="config-table config-rows">
        <thead><tr>{kind === 'LOOKUP_LIST'
          ? <><th scope="col">{t.code}</th><th scope="col">{t.label}</th><th scope="col">{t.order}</th><th scope="col">{t.active}</th><th scope="col"><span className="sr-only">{t.actions}</span></th></>
          : <><th scope="col">{t.fieldKey}</th><th scope="col">{t.label}</th><th scope="col">{t.type}</th><th scope="col">{t.list}</th><th scope="col">{t.required}</th><th scope="col">{t.order}</th><th scope="col">{t.active}</th><th scope="col"><span className="sr-only">{t.actions}</span></th></>}</tr></thead>
        <tbody>{kind === 'LOOKUP_LIST' ? content.items.map((item, i) => { const locked = published.has(item.code); const inUse = used.has(item.code)
          return <tr key={i} data-code={item.code}>
            <td><input aria-label={`${t.code} ${i + 1}`} value={item.code} readOnly={locked} maxLength={40} aria-invalid={!!err(`items[${i}].code`) || undefined} onChange={e => setItem(i, { code: e.target.value.toUpperCase() })}/>
              {err(`items[${i}].code`) && <span className="config-error">{err(`items[${i}].code`)}</span>}</td>
            <td><input aria-label={`${t.label} ${i + 1}`} value={item.label} maxLength={120} aria-invalid={!!err(`items[${i}].label`) || undefined} onChange={e => setItem(i, { label: e.target.value })}/>
              {err(`items[${i}].label`) && <span className="config-error">{err(`items[${i}].label`)}</span>}</td>
            <td><input aria-label={`${t.order} ${i + 1}`} type="number" min={0} max={9999} value={item.order} onChange={e => setItem(i, { order: Number(e.target.value) || 0 })}/></td>
            <td><input aria-label={`${t.active} ${i + 1}`} type="checkbox" checked={item.active} onChange={e => setItem(i, { active: e.target.checked })}/></td>
            <td>{inUse ? <Badge tone="info" title={t.inUseHint}>{t.inUse}</Badge>
              : <Button type="button" variant="outline" size="sm" onClick={() => setContent(c => ({ ...c, items: c.items.filter((_, j) => j !== i) }))}>{t.remove}</Button>}
              {err(`items.${item.code}`) && <span className="config-error">{err(`items.${item.code}`)}</span>}</td></tr> })
          : content.fields.map((f, i) => { const locked = published.has(f.key); const inUse = used.has(f.key)
            return <tr key={i} data-key={f.key}>
              <td><input aria-label={`${t.fieldKey} ${i + 1}`} value={f.key} readOnly={locked} maxLength={40} aria-invalid={!!err(`fields[${i}].key`) || undefined} onChange={e => setField(i, { key: e.target.value.toLowerCase() })}/>
                {err(`fields[${i}].key`) && <span className="config-error">{err(`fields[${i}].key`)}</span>}</td>
              <td><input aria-label={`${t.label} ${i + 1}`} value={f.label} maxLength={120} aria-invalid={!!err(`fields[${i}].label`) || undefined} onChange={e => setField(i, { label: e.target.value })}/>
                <input aria-label={`${t.help} ${i + 1}`} placeholder={t.help} value={f.help ?? ''} maxLength={300} onChange={e => setField(i, { help: e.target.value || null })}/></td>
              <td><select aria-label={`${t.type} ${i + 1}`} value={f.type} disabled={locked} onChange={e => setField(i, { type: e.target.value as FieldDefinition['type'], listCode: e.target.value === 'LOOKUP' ? f.listCode : null })}>
                {list.fieldTypes.map(type => <option key={type} value={type}>{word(t, 'type_', type)}</option>)}</select></td>
              <td>{f.type === 'LOOKUP' ? <select aria-label={`${t.list} ${i + 1}`} value={f.listCode ?? ''} disabled={locked} aria-invalid={!!err(`fields[${i}].listCode`) || undefined}
                  onChange={e => setField(i, { listCode: e.target.value || null })}><option value="">{t.choose}</option>{listOptions.map(o => <option key={o.code} value={o.code}>{o.label}</option>)}</select> : '—'}
                {err(`fields[${i}].listCode`) && <span className="config-error">{err(`fields[${i}].listCode`)}</span>}</td>
              <td><input aria-label={`${t.required} ${i + 1}`} type="checkbox" checked={f.required} onChange={e => setField(i, { required: e.target.checked })}/></td>
              <td><input aria-label={`${t.order} ${i + 1}`} type="number" min={0} max={9999} value={f.order} onChange={e => setField(i, { order: Number(e.target.value) || 0 })}/></td>
              <td><input aria-label={`${t.active} ${i + 1}`} type="checkbox" checked={f.active} onChange={e => setField(i, { active: e.target.checked })}/></td>
              <td>{inUse ? <Badge tone="info" title={t.inUseHint}>{t.inUse}</Badge>
                : <Button type="button" variant="outline" size="sm" onClick={() => setContent(c => ({ ...c, fields: c.fields.filter((_, j) => j !== i) }))}>{t.remove}</Button>}
                {err(`fields.${f.key}`) && <span className="config-error">{err(`fields.${f.key}`)}</span>}</td></tr> })}</tbody>
      </table>
      {err('items') && <p className="config-error">{err('items')}</p>}{err('fields') && <p className="config-error">{err('fields')}</p>}
      <p className="config-hint">{kind === 'LOOKUP_LIST' ? t.removeHint : t.fieldHint}</p>
      <EnterpriseActions align="between">
        <Button type="button" variant="outline" onClick={() => setContent(c => kind === 'LOOKUP_LIST'
          ? { ...c, items: [...c.items, { code: '', label: '', active: true, order: (c.items.length + 1) * 10 }] }
          : { ...c, fields: [...c.fields, { key: '', label: '', type: 'TEXT', required: false, listCode: null, order: (c.fields.length + 1) * 10, active: true, help: null }] })}>{kind === 'LOOKUP_LIST' ? t.addValue : t.addField}</Button>
        <Button type="button" onClick={() => void save()}>{t.saveDraft}</Button>
      </EnterpriseActions>
    </fieldset>
    {group.draft && group.draft.missing.length > 0 && <><h3>{t.missingTitle}</h3><ul>{group.draft.missing.map(m => <li key={m} data-missing={m}>
      {m.startsWith('list:') ? fill(t.missingList, { code: m.slice(5) }) : word(t, 'missing_', m)}</li>)}</ul></>}
    {group.draft && (group.draft.canPublish || group.draft.canWithdraw) && <fieldset className="config-form config-decision" disabled={busy || view.offline}>
      <legend>{t.decision}</legend>
      <label htmlFor="decision-reason">{t.reason}</label>
      <textarea id="decision-reason" rows={2} value={reason} maxLength={2000} onChange={e => setReason(e.target.value)} aria-describedby="decision-reason-hint"/>
      <p id="decision-reason-hint" className="config-hint">{t.reasonHint}</p>
      <label htmlFor="decision-from">{t.effectiveFrom}</label>
      <input id="decision-from" type="datetime-local" value={from} min={toLocal(new Date().toISOString())} onChange={e => setFrom(e.target.value)}/>
      <p className="config-hint">{t.effectiveHint}</p>
      <EnterpriseActions>{group.draft.canWithdraw && <Button variant="outline" disabled={reason.trim().length < 10} onClick={() => void decide('WITHDRAW')}>{t.withdraw}</Button>}
        {group.draft.canPublish && <Button disabled={reason.trim().length < 10} onClick={() => void decide('PUBLISH')}>{t.publish}</Button>}</EnterpriseActions>
    </fieldset>}
    {group.draft && !group.draft.canPublish && list.canApprove && group.draft.missing.length === 0 && <p className="config-hint">{t.ownDraftHint}</p>}
    {group.history.length > 0 && <details><summary>{t.history}</summary><ul>{group.history.map(r => <li key={r.id}>
      {fill(t.revisionLine, { revision: r.revision, state: word(t, 'state_', r.state) })}{r.effectiveFrom && <> · {when(r.effectiveFrom, language)}</>}{r.effectiveTo && <> → {when(r.effectiveTo, language)}</>}</li>)}</ul></details>}
  </section>
}
