import { Fragment, useCallback, useMemo, useState } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { EnterpriseActions } from './EnterprisePatterns'
import { ConfirmAction, DefinitionGrid, DefinitionPanel, FormField, FourEyesNote, RecordFormActions, fieldProps, matchesSearch, patternText, useSuccessToast, type GridCommand } from '../components/patterns'
import { configApi, type Definition, type DefinitionContent, type DefinitionKind, type DefinitionList, type FieldDefinition, type LookupItem } from './config-reports-api'
import { DynamicFieldConditionEditor, type ListOption } from './DynamicFieldConditionEditor'
import { SeverityPolicyPanel } from './SeverityPolicyPanel'
import { ApiError } from './api'
import { BilingualTextField, EnglishWordingInput } from './BilingualTextField'
import { localizedText } from './bilingual-display'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { ConfigShell, failureText, fieldError, fill, when, word, useConfigLocation, type ConfigCopy, type ConfigView } from './ConfigShell'

// v6 system-lookups and dynamic-fields (Parametreler design, "sistem tanımları" and "Formlara kod yazmadan alan ekleyin"). One person prepares a
// revision, another one publishes it; a published revision is never edited. A code or field that a record uses is only made inactive.
const paths = ['/app/system-lookups', '/app/dynamic-fields'] as const
export const definitionRoute = (pathname: string) => {
  const match = /^\/app\/(system-lookups|dynamic-fields)\/?$/.exec(pathname)
  return match ? { kind: (match[1] === 'system-lookups' ? 'LOOKUP_LIST' : 'FIELD_SET') as DefinitionKind } : null
}
type Loaded = { lists: DefinitionList; fields?: DefinitionList; severity?: DefinitionList | ApiError }
/** `system`: the values of a list that comes with the product; it is shown in the same grid and is never changed here. */
type Group = { code: string; inForce: Definition | null; published: Definition | null; draft: Definition | null; history: Definition[]; system?: readonly string[] }

export function groupDefinitions(items: Definition[]): Group[] {
  const codes = [...new Set(items.map(i => i.code))].sort()
  return codes.map(code => {
    const rows = items.filter(i => i.code === code).sort((a, b) => b.revision - a.revision)
    return { code, inForce: rows.find(r => r.inForce) ?? null, published: rows.find(r => r.state === 'PUBLISHED') ?? null, draft: rows.find(r => r.state === 'DRAFT') ?? null, history: rows }
  })
}

type Selection = { kind: DefinitionKind; code: string | null; creating: boolean; editing?: boolean; addField?: boolean }
type Notify = (message: string) => void

export function TenantDefinitionsWorkspace() {
  const [href, navigate] = useConfigLocation(paths)
  const route = definitionRoute(href.split('?')[0]) ?? { kind: 'LOOKUP_LIST' as const }
  // UAT2-DEFS-20261207: selection and the success toast live above the shell, so they survive the reload after a command.
  const [selection, setSelection] = useState<Selection | null>(null), toast = useSuccessToast()
  const load = useCallback(async (signal: AbortSignal): Promise<Loaded> => {
    const lists = await configApi.definitions('LOOKUP_LIST', signal)
    // The field editor offers the published lists; the list screen needs no field sets.
    // UAT4-SEVERITY-POLICY-20261207: the severity policy is shown on the list screen (company definitions), with the same four-eyes flow.
    return route.kind === 'FIELD_SET' ? { lists, fields: await configApi.definitions('FIELD_SET', signal) } : { lists, severity: await configApi.definitions('SEVERITY_POLICY', signal).catch((error: unknown) => error instanceof ApiError ? error : new ApiError(0, 'network')) }
  }, [route.kind])
  const current = selection?.kind === route.kind ? selection : null
  return <>
    <ConfigShell titleKey="pairs.m_c0f1a2b3c4d5e601" description={t => route.kind === 'LOOKUP_LIST' ? t.lookupsDescription : t.fieldsDescription} load={load} onNavigate={navigate}
      tabs={t => [{ href: '/app/system-lookups', label: t.tabLookups, current: route.kind === 'LOOKUP_LIST' }, { href: '/app/dynamic-fields', label: t.tabFields, current: route.kind === 'FIELD_SET' }]}>
      {(data, view) => <><Definitions key={route.kind} kind={route.kind} list={route.kind === 'LOOKUP_LIST' ? data.lists : data.fields!} lookups={data.lists} view={view}
        selection={current} onSelect={next => setSelection(next && { ...next, kind: route.kind })} notify={toast.show}/>
        {route.kind === 'LOOKUP_LIST' && data.severity && (data.severity instanceof ApiError || data.severity.kind === 'SEVERITY_POLICY') && <SeverityPolicyPanel policy={data.severity} view={view} notify={toast.show}/>}</>}
    </ConfigShell>
    {toast.node}
  </>
}

/**
 * UXF-07 (PO 21.12.2026 "Pasifleştir / Etkinleştir"): a list (or the added fields of a form) is passive when the revision in use keeps its values
 * but none of them is active. Records keep the codes they hold; nothing new can be chosen. Passive/active is one new draft revision that
 * another person publishes, as every other change here.
 */
export function isPassive(kind: DefinitionKind, content: DefinitionContent | null | undefined): boolean {
  const values = kind === 'LOOKUP_LIST' ? content?.items : content?.fields
  return !!values && values.length > 0 && values.every(v => !v.active)
}
export function withAllActive(kind: DefinitionKind, content: DefinitionContent, active: boolean): DefinitionContent {
  return kind === 'LOOKUP_LIST' ? { ...content, items: content.items.map(i => ({ ...i, active })) } : { ...content, fields: content.fields.map(f => ({ ...f, active })) }
}
const gridCopy = localizedCopy('TenantDefinitionsGrid_copy')

function stateBadge(t: ConfigCopy, g: Group, kind: DefinitionKind, passive: string) {
  if (g.system) return <Badge tone="neutral">{t.readOnly}</Badge>
  if (isPassive(kind, (g.inForce ?? g.published)?.content)) return <Badge tone="neutral" data-state="passive">{passive}</Badge>
  if (g.inForce && g.published && g.published.id !== g.inForce.id) return <Badge tone="info">{t.stateScheduled}</Badge>
  if (g.inForce) return <Badge tone="success">{fill(t.stateInForce, { revision: g.inForce.revision })}</Badge>
  if (g.published) return <Badge tone="info">{t.stateScheduled}</Badge>
  return <Badge tone="unknown">{t.stateNotPublished}</Badge>
}
const emptyGroup = (code: string): Group => ({ code, inForce: null, published: null, draft: null, history: [] })
type Filter = 'all' | 'inForce' | 'draft' | 'unpublished' | 'system'
const filterOf = (g: Group): Filter[] => g.system ? ['all', 'system'] : ['all', ...(g.inForce || g.published ? ['inForce' as const] : ['unpublished' as const]), ...(g.draft ? ['draft' as const] : [])]
export const validListCode = (code: string, taken: readonly string[]) => /^[A-Z][A-Z0-9_]{1,39}$/.test(code) && !code.startsWith('SYS_') && !taken.includes(code)

// PO 022 "Kod listeleri / Parametrik alanlar": one compact grid with chips and search. DEF-GRID-20261215: the screen opens on the grid; a row
// opens its read-only view, "Edit" the draft editor. There is no delete: records keep the version they used, a value is made inactive, a draft
// is withdrawn in the view. The form list of the added fields is closed (one per record type): there "New" adds one field to a form's draft
// (UXF-07). "Pasife al" / "Etkinleştir" make a whole list or a form's added fields passive or active again in a new draft revision.
function Definitions({ kind, list, lookups, view, selection, onSelect, notify }: { kind: DefinitionKind; list: DefinitionList; lookups: DefinitionList; view: ConfigView
  selection: Selection | null; onSelect: (next: { code: string | null; creating: boolean; editing?: boolean; addField?: boolean } | null) => void; notify: Notify }) {
  const { t, language } = view
  const groups = useMemo(() => groupDefinitions(list.items), [list.items])
  const codes = kind === 'LOOKUP_LIST' ? groups.map(g => g.code) : list.recordTypes
  const [query, setQuery] = useState(''), [filter, setFilter] = useState<Filter>('all'), [newCode, setNewCode] = useState('')
  const rows: Group[] = [...codes.map(code => groups.find(g => g.code === code) ?? emptyGroup(code)),
    ...(kind === 'LOOKUP_LIST' ? list.systemLists.map(l => ({ ...emptyGroup(l.code), system: l.codes })) : [])]
  const nameOf = (g: Group) => g.system ? word(t, 'sys_', g.code) : kind === 'LOOKUP_LIST' ? listName(language, (g.draft ?? g.published ?? g.inForce)?.content) ?? t.unnamed : word(t, 'record_', g.code)
  const shown = rows.filter(g => filterOf(g).includes(filter) && matchesSearch(query, nameOf(g), g.code))
  const selected = selection?.code ?? null
  const creating = selection?.creating === true, editing = selection?.editing === true
  const canEdit = (g: Group) => !g.system && list.canDraft && (!g.draft || g.draft.canEdit) && !view.offline
  const g7 = gridCopy[language], [problem, setProblem] = useState<string | null>(null)
  // UXF-07: "New" on the added fields adds one field to a form's draft (the form list is closed, one per record type).
  const startNew = () => { setNewCode(''); if (kind === 'FIELD_SET' && codes.length === 1) onSelect({ code: codes[0], creating: false, editing: true, addField: true }); else onSelect({ code: null, creating: true }) }
  const headOf = (g: Group) => g.inForce ?? g.published
  const passive = (g: Group) => isPassive(kind, headOf(g)?.content)
  // Passive / active is a new draft revision of the whole list (or form); an open draft is finished first, a never published list is withdrawn instead.
  const statusBlocked = (g: Group | undefined) => !g ? null : view.offline ? t.offline : g.draft ? g7.draftOpen : !headOf(g) ? g7.notPublished : !canEdit(g) ? patternText('entity.draftLocked', undefined, language) : null
  const setAll = async (g: Group, active: boolean) => {
    const head = headOf(g)
    if (!head || !view.user.csrfToken) return
    try {
      await configApi.saveDefinition({ id: crypto.randomUUID(), kind, code: g.code, expectedVersion: null, content: withAllActive(kind, head.content, active) }, view.user.csrfToken, crypto.randomUUID())
      setProblem(null); notify(active ? g7.activateSaved : g7.retireSaved); view.reload()
    } catch (error) { setProblem(failureText(t, error)) }
  }
  const confirmText = (g: Group | undefined, active: boolean) => !g ? '' : fill(kind === 'LOOKUP_LIST' ? (active ? g7.activateListConfirm : g7.retireListConfirm) : (active ? g7.activateFormConfirm : g7.retireFormConfirm), { name: nameOf(g) })
  const commands: GridCommand<Group>[] = list.canDraft ? [
    { key: 'new', kind: 'new', label: kind === 'FIELD_SET' ? g7.newField : undefined, disabledReason: () => view.offline ? t.offline : null, run: startNew },
    { key: 'edit', kind: 'edit', disabledReason: picked => picked[0]?.system ? patternText('entity.systemLocked', undefined, language) : view.offline ? t.offline
      : picked[0] && !canEdit(picked[0]) ? patternText('entity.draftLocked', undefined, language) : null, run: picked => onSelect({ code: picked[0].code, creating: false, editing: true }) },
    { key: 'retire', kind: 'retire', selection: 'one', hidden: g => !!g.system || passive(g) || !headOf(g), disabledReason: picked => statusBlocked(picked[0]),
      confirm: picked => confirmText(picked[0], false), run: picked => setAll(picked[0], false) },
    { key: 'activate', kind: 'activate', hidden: g => !!g.system || !passive(g), disabledReason: picked => statusBlocked(picked[0]),
      confirm: picked => confirmText(picked[0], true), run: picked => setAll(picked[0], true) },
  ] : []
  const group = selected ? rows.find(g => g.code === selected) ?? emptyGroup(selected) : null
  const codeProblem = newCode === '' ? null : !/^[A-Z][A-Z0-9_]{1,39}$/.test(newCode) || newCode.startsWith('SYS_') ? t.listCodeHint : codes.includes(newCode) ? t.err_duplicate_code : null
  const chip = (key: Filter, label: string) => ({ key, label, count: rows.filter(g => filterOf(g).includes(key)).length })
  return <>
    {problem && <p role="alert" className="config-error">{problem}</p>}
    <DefinitionGrid id={`definitions-${kind}`} label={kind === 'LOOKUP_LIST' ? t.tabLookups : t.tabFields} language={language}
      rows={shown} total={rows.length} rowKey={g => g.code} rowTitle={nameOf} rowMeta={g => kind === 'LOOKUP_LIST' && !g.system ? g.code : undefined}
      titleHeader={kind === 'LOOKUP_LIST' ? t.list : t.form} selected={creating ? null : selected} onSelect={code => onSelect({ code, creating: false })}
      categories={[chip('all', patternText('grid.all', undefined, language)), chip('inForce', t.state_PUBLISHED), chip('draft', t.draftOpen), chip('unpublished', t.stateNotPublished), ...(rows.some(g => g.system) ? [chip('system', t.systemLists)] : [])]}
      category={filter} onCategory={key => setFilter(key as Filter)} search={query} onSearch={setQuery}
      commands={commands} exportName={kind === 'LOOKUP_LIST' ? 'kod-listeleri' : 'ek-alanlar'}
      empty={!rows.length ? (kind === 'LOOKUP_LIST' ? t.noLists : t.noRecordTypes) : undefined}
      columns={[
        { key: 'state', header: t.status, cell: g => <>{stateBadge(t, g, kind, g7.statePassive)}{g.draft && <> <Badge tone="warning">{t.draftOpen}</Badge></>}</> },
        { key: 'size', header: kind === 'LOOKUP_LIST' ? t.code : t.fieldKey, cell: g => { const head = g.draft ?? g.published ?? g.inForce
          return g.system ? String(g.system.length) : head ? String(kind === 'LOOKUP_LIST' ? head.content.items.length : head.content.fields.length) : '—' } },
        { key: 'usage', header: t.usage, cell: g => { const head = g.draft ?? g.published ?? g.inForce
          return g.system ? '—' : (head?.inUse.length ?? 0) > 0 ? fill(t.inUseCount, { count: head!.inUse.length }) : t.notUsed } },
      ]}
      panel={creating && kind === 'FIELD_SET' ? <DefinitionPanel title={g7.newField} onClose={() => onSelect(null)} language={language} testId="definition-new-field">
          <form className="form-sheet config-form" onSubmit={e => { e.preventDefault(); if (codes.includes(newCode)) onSelect({ code: newCode, creating: false, editing: true, addField: true }) }}>
            <div className="form-grid"><FormField id="new-field-form" label={g7.chooseForm} required language={language}>
              <select {...fieldProps('new-field-form')} value={newCode} onChange={e => setNewCode(e.target.value)}><option value="">{t.choose}</option>
                {codes.map(code => <option key={code} value={code}>{word(t, 'record_', code)}</option>)}</select>
            </FormField></div>
            <RecordFormActions label={g7.newField} language={language} start={<Button type="button" variant="outline" onClick={() => onSelect(null)}>{t.cancel}</Button>}
              submit={<Button type="submit" disabled={!codes.includes(newCode)}>{t.continue}</Button>}/>
          </form></DefinitionPanel>
        : creating ? <DefinitionPanel title={t.newList} onClose={() => onSelect(null)} language={language} testId="definition-new">
          <form className="form-sheet config-form" onSubmit={e => { e.preventDefault(); if (validListCode(newCode, codes)) { onSelect({ code: newCode, creating: false, editing: true }); setNewCode('') } }}>
            <div className="form-grid"><FormField id="new-list-code" label={t.listCode} required hint={t.listCodeHint} error={codeProblem} language={language}>
              <input {...fieldProps('new-list-code', codeProblem, true)} value={newCode} maxLength={40} onChange={e => setNewCode(e.target.value.toUpperCase())}/>
            </FormField></div>
            <RecordFormActions label={t.newList} language={language} start={<Button type="button" variant="outline" onClick={() => onSelect(null)}>{t.cancel}</Button>}
              submit={<Button type="submit" disabled={!validListCode(newCode, codes)}>{t.continue}</Button>}/>
          </form></DefinitionPanel>
        : group?.system ? <DefinitionPanel key={group.code} title={nameOf(group)} onClose={() => onSelect(null)} language={language} testId="definition-system">
            <p><Badge tone="neutral">{t.readOnly}</Badge></p><p className="config-hint">{t.systemListsHint}</p>
            <ul>{group.system.map(c => <li key={c}>{word(t, 'sysv_', c)}</li>)}</ul></DefinitionPanel>
        : group && <DefinitionEditor addField={selection?.addField === true && editing && canEdit(group)} editing={editing && canEdit(group)} onEditing={on => onSelect({ code: group.code, creating: false, editing: on })} key={`${kind}:${group.code}:${group.draft?.version ?? 0}:${group.published?.id ?? ''}:${selection?.addField ? 'add' : ''}`} kind={kind} group={group} list={list} lookups={lookups} view={view}
            onClose={() => onSelect(null)} notify={notify}/>}/>
  </>
}

/** The read-only view of the current content: what the version in use (or the open draft) holds. */
function DefinitionContentView({ kind, content, used, optionLabel, t }: { kind: DefinitionKind; content: DefinitionContent; used: ReadonlySet<string>; optionLabel: (code: string | null) => string; t: ConfigCopy }) {
  const size = kind === 'LOOKUP_LIST' ? content.items.length : content.fields.length
  if (!size) return <p className="config-hint" data-state="empty">{patternText('entity.empty')}</p>
  const flags = (active: boolean, key: string) => <>{!active && <> <Badge tone="neutral">{t.inactive}</Badge></>}{used.has(key) && <> <Badge tone="info" title={t.inUseHint}>{t.inUse}</Badge></>}</>
  return <ul className="config-values" data-testid="definition-view">{kind === 'LOOKUP_LIST'
    ? [...content.items].sort((a, b) => a.order - b.order).map(i => <li key={i.code} data-code={i.code}><strong>{i.label}</strong> <span className="config-secondary">{i.code}</span>{flags(i.active, i.code)}</li>)
    : [...content.fields].sort((a, b) => a.order - b.order).map(f => <li key={f.key} data-key={f.key}><strong>{f.label}</strong> <span className="config-secondary">{f.key} · {word(t, 'type_', f.type)}{f.type === 'LOOKUP' && <> · {optionLabel(f.listCode)}</>}
        {f.required && <> · {t.required}</>}{(f.visibleWhen || f.requiredWhen) && <> · {fill(t.conditionsCount, { count: (f.visibleWhen ? 1 : 0) + (f.requiredWhen ? 1 : 0) })}</>}</span>{flags(f.active, f.key)}</li>)}</ul>
}

// UXF-08: the list name in the screen language (English when recorded and the screen is not Turkish).
const listName = (language: Locale, content: DefinitionContent | undefined) => content?.name ? localizedText(language, content.name, content.nameEn) : null
const emptyContent = (kind: DefinitionKind): DefinitionContent => kind === 'LOOKUP_LIST' ? { name: null, items: [], fields: [] } : { name: null, items: [], fields: [] }
const blankField = (count: number): FieldDefinition => ({ key: '', label: '', type: 'TEXT', required: false, listCode: null, order: (count + 1) * 10, active: true, help: null, visibleWhen: null, requiredWhen: null })
const toLocal = (iso: string | null) => iso === null ? '' : new Date(new Date(iso).getTime() - new Date(iso).getTimezoneOffset() * 60000).toISOString().slice(0, 16)

function DefinitionEditor({ addField = false, editing, onEditing, kind, group, list, lookups, view, onClose, notify }: { addField?: boolean; editing: boolean; onEditing: (on: boolean) => void; kind: DefinitionKind; group: Group; list: DefinitionList; lookups: DefinitionList; view: ConfigView; onClose: () => void; notify: Notify }) {
  const { t, language, user } = view, csrf = user.csrfToken ?? ''
  const base = group.draft?.content ?? group.published?.content ?? emptyContent(kind)
  const [content, setContent] = useState<DefinitionContent>(() => addField ? { ...structuredClone(base), fields: [...base.fields, blankField(base.fields.length)] } : structuredClone(base))
  const [errors, setErrors] = useState<Record<string, string[]>>({}), [problem, setProblem] = useState<string | null>(null), [busy, setBusy] = useState(false)
  const [reason, setReason] = useState(''), [from, setFrom] = useState(''), [conditionRow, setConditionRow] = useState<number | null>(null)
  const used = new Set([...(group.published?.inUse ?? []), ...(group.draft?.inUse ?? [])])
  const published = new Set(kind === 'LOOKUP_LIST' ? (group.published?.content.items.map(i => i.code) ?? []) : (group.published?.content.fields.map(f => f.key) ?? []))
  const editable = list.canDraft && (!group.draft || group.draft.canEdit) && !view.offline
  const listOptions = [...groupDefinitions(lookups.items).filter(g => g.published).map(g => ({ code: g.code, label: g.published!.content.name ?? g.code })),
    ...lookups.systemLists.map(s => ({ code: s.code, label: word(t, 'sys_', s.code) }))]
  // UAT3-DYNFIELD-CONDITIONS-20261207: the values a condition may compare a lookup field with (published tenant list or product list).
  const optionsOf = (code: string | null): ListOption[] => {
    const system = lookups.systemLists.find(s => s.code === code)
    if (system) return system.codes.map(c => ({ code: c, label: word(t, 'sysv_', c) }))
    return groupDefinitions(lookups.items).find(g => g.code === code)?.published?.content.items.map(i => ({ code: i.code, label: i.label })) ?? []
  }
  const optionLabel = (code: string | null) => listOptions.find(o => o.code === code)?.label ?? code ?? '—'
  const run = async (action: () => Promise<unknown>, done: string) => {
    if (!user.csrfToken) return
    setBusy(true); setErrors({}); setProblem(null)
    // Success: a toast (the panel is read again); refusal: the message stays in the panel, next to the form.
    try { await action(); notify(done); onEditing(false); view.reload() }
    catch (error) { setErrors((error as { errors?: Record<string, string[]> }).errors ?? {}); setProblem(failureText(t, error)) }
    finally { setBusy(false) }
  }
  const save = () => run(() => configApi.saveDefinition({ id: group.draft?.id ?? crypto.randomUUID(), kind, code: group.code, expectedVersion: group.draft?.version ?? null, content }, user.csrfToken!, crypto.randomUUID()), t.savedDraft)
  const decide = (decision: 'PUBLISH' | 'WITHDRAW') => run(() => configApi.decide(group.draft!.id, { expectedVersion: group.draft!.version, contentHash: group.draft!.hash, decision, reason: reason.trim(),
    effectiveFrom: from ? new Date(from).toISOString() : null }, user.csrfToken!, crypto.randomUUID()), decision === 'PUBLISH' ? t.published : t.withdrawn)
  const setItem = (i: number, patch: Partial<LookupItem>) => setContent(c => ({ ...c, items: c.items.map((x, j) => j === i ? { ...x, ...patch } : x) }))
  const setField = (i: number, patch: Partial<FieldDefinition>) => setContent(c => ({ ...c, fields: c.fields.map((x, j) => j === i ? { ...x, ...patch } : x) }))
  const err = (path: string) => fieldError(t, errors, path)
  const title = kind === 'LOOKUP_LIST' ? listName(language, content) ?? group.code : word(t, 'record_', group.code)
  const stage = group.draft ? (group.draft.missing.length === 0 ? 'review' : 'draft') : group.published && group.inForce?.id !== group.published.id ? 'scheduled' : group.inForce ? 'published' : 'none'
  const ownDraft = !!group.draft && !group.draft.canPublish && list.canApprove && group.draft.missing.length === 0
  return <DefinitionPanel title={title} code={kind === 'LOOKUP_LIST' ? group.code : undefined} stage={stage} onClose={onClose} language={language} testId="definition-editor">
    <p className="config-meta">{group.inForce ? fill(t.inForceSince, { revision: group.inForce.revision, date: when(group.inForce.effectiveFrom, language)! }) : t.noneInForce}
      {group.published && group.inForce?.id !== group.published.id && <> · {fill(t.scheduledFrom, { revision: group.published.revision, date: when(group.published.effectiveFrom, language)! })}</>}</p>
    {group.draft && <p className="config-meta">{fill(t.draftRevision, { revision: group.draft.revision, date: when(group.draft.savedAt, language)! })}
      {group.draft.provenance === 'SyntheticUnverified' && <> · <Badge tone="unknown">{t.fictional}</Badge></>}</p>}
    {problem && <p role="alert" className="config-error">{problem}</p>}
    {err('code') && <p role="alert" className="config-error">{err('code')}</p>}
    {!editing && <DefinitionContentView kind={kind} content={base} used={used} optionLabel={optionLabel} t={t}/>}
    {!editing && editable && <EnterpriseActions align="start"><Button type="button" variant="outline" onClick={() => onEditing(true)}>{patternText('entity.command.edit', undefined, language)}</Button></EnterpriseActions>}
    {editing && <fieldset disabled={!editable || busy} className="form-sheet config-form">
      <legend>{group.draft ? t.editDraft : t.newRevision}</legend>
      {kind === 'LOOKUP_LIST' && <div className="form-grid"><BilingualTextField label={t.listName} language={language} csrf={csrf}
        tr={{ id: 'list-name', value: content.name ?? '', onChange: v => setContent(c => ({ ...c, name: v || null })), maxLength: 120, error: err('name') ?? undefined }}
        en={{ id: 'list-nameEn', value: content.nameEn ?? '', onChange: v => setContent(c => ({ ...c, nameEn: v || null })), maxLength: 120, error: err('nameEn') ?? undefined }}/></div>}
      <table className="config-table config-rows">
        <thead><tr>{kind === 'LOOKUP_LIST'
          ? <><th scope="col">{t.code}</th><th scope="col">{t.label}</th><th scope="col">{t.order}</th><th scope="col">{t.active}</th><th scope="col"><span className="sr-only">{t.actions}</span></th></>
          : <><th scope="col">{t.fieldKey}</th><th scope="col">{t.label}</th><th scope="col">{t.type}</th><th scope="col">{t.list}</th><th scope="col">{t.required}</th><th scope="col">{t.conditions}</th><th scope="col">{t.order}</th><th scope="col">{t.active}</th><th scope="col"><span className="sr-only">{t.actions}</span></th></>}</tr></thead>
        <tbody>{kind === 'LOOKUP_LIST' ? content.items.map((item, i) => { const locked = published.has(item.code); const inUse = used.has(item.code)
          return <tr key={i} data-code={item.code}>
            <td data-label={t.code}><input aria-label={`${t.code} ${i + 1}`} value={item.code} readOnly={locked} maxLength={40} aria-invalid={!!err(`items[${i}].code`) || undefined} onChange={e => setItem(i, { code: e.target.value.toUpperCase() })}/>
              {err(`items[${i}].code`) && <span className="config-error">{err(`items[${i}].code`)}</span>}</td>
            <td data-label={t.label}><input aria-label={`${t.label} ${i + 1}`} value={item.label} maxLength={120} aria-invalid={!!err(`items[${i}].label`) || undefined} onChange={e => setItem(i, { label: e.target.value })}/>
              {err(`items[${i}].label`) && <span className="config-error">{err(`items[${i}].label`)}</span>}
              <EnglishWordingInput id={`item-${i}-labelEn`} label={`${t.label} ${i + 1}`} source={item.label} value={item.labelEn ?? ''} maxLength={120} csrf={csrf} language={language}
                invalid={!!err(`items[${i}].labelEn`)} onChange={v => setItem(i, { labelEn: v || null })}/>
              {err(`items[${i}].labelEn`) && <span className="config-error">{err(`items[${i}].labelEn`)}</span>}</td>
            <td data-label={t.order}><input aria-label={`${t.order} ${i + 1}`} type="number" min={0} max={9999} value={item.order} onChange={e => setItem(i, { order: Number(e.target.value) || 0 })}/></td>
            <td><label className="config-check"><input aria-label={`${t.active} ${i + 1}`} type="checkbox" checked={item.active} onChange={e => setItem(i, { active: e.target.checked })}/><span aria-hidden="true">{t.active}</span></label></td>
            <td>{inUse ? <Badge tone="info" title={t.inUseHint}>{t.inUse}</Badge>
              : <Button type="button" variant="outline" size="sm" onClick={() => setContent(c => ({ ...c, items: c.items.filter((_, j) => j !== i) }))}>{t.remove}</Button>}
              {err(`items.${item.code}`) && <span className="config-error">{err(`items.${item.code}`)}</span>}</td></tr> })
          : content.fields.map((f, i) => { const locked = published.has(f.key); const inUse = used.has(f.key)
            const count = (f.visibleWhen ? 1 : 0) + (f.requiredWhen ? 1 : 0), conditionErrors = Object.keys(errors).some(k => k.startsWith(`fields[${i}].visibleWhen`) || k.startsWith(`fields[${i}].requiredWhen`))
            return <Fragment key={i}><tr data-key={f.key}>
              <td data-label={t.fieldKey}><input aria-label={`${t.fieldKey} ${i + 1}`} value={f.key} readOnly={locked} maxLength={40} aria-invalid={!!err(`fields[${i}].key`) || undefined} onChange={e => setField(i, { key: e.target.value.toLowerCase() })}/>
                {err(`fields[${i}].key`) && <span className="config-error">{err(`fields[${i}].key`)}</span>}</td>
              <td data-label={t.label}><input aria-label={`${t.label} ${i + 1}`} value={f.label} maxLength={120} aria-invalid={!!err(`fields[${i}].label`) || undefined} onChange={e => setField(i, { label: e.target.value })}/>
                <EnglishWordingInput id={`field-${i}-labelEn`} label={`${t.label} ${i + 1}`} source={f.label} value={f.labelEn ?? ''} maxLength={120} csrf={csrf} language={language}
                  invalid={!!err(`fields[${i}].labelEn`)} onChange={v => setField(i, { labelEn: v || null })}/>
                <input aria-label={`${t.help} ${i + 1}`} placeholder={t.help} value={f.help ?? ''} maxLength={300} onChange={e => setField(i, { help: e.target.value || null })}/>
                <EnglishWordingInput id={`field-${i}-helpEn`} label={`${t.help} ${i + 1}`} source={f.help ?? ''} value={f.helpEn ?? ''} maxLength={300} csrf={csrf} language={language}
                  invalid={!!err(`fields[${i}].helpEn`)} onChange={v => setField(i, { helpEn: v || null })}/>
                {[`fields[${i}].labelEn`, `fields[${i}].helpEn`].map(path => err(path) && <span key={path} className="config-error">{err(path)}</span>)}</td>
              <td data-label={t.type}><select aria-label={`${t.type} ${i + 1}`} value={f.type} disabled={locked} onChange={e => setField(i, { type: e.target.value as FieldDefinition['type'], listCode: e.target.value === 'LOOKUP' ? f.listCode : null })}>
                {list.fieldTypes.map(type => <option key={type} value={type}>{word(t, 'type_', type)}</option>)}</select></td>
              <td data-label={t.list}>{f.type === 'LOOKUP' ? <select aria-label={`${t.list} ${i + 1}`} value={f.listCode ?? ''} disabled={locked} aria-invalid={!!err(`fields[${i}].listCode`) || undefined}
                  onChange={e => setField(i, { listCode: e.target.value || null })}><option value="">{t.choose}</option>{listOptions.map(o => <option key={o.code} value={o.code}>{o.label}</option>)}</select> : '—'}
                {err(`fields[${i}].listCode`) && <span className="config-error">{err(`fields[${i}].listCode`)}</span>}</td>
              <td><label className="config-check"><input aria-label={`${t.required} ${i + 1}`} type="checkbox" checked={f.required} onChange={e => setField(i, { required: e.target.checked, requiredWhen: e.target.checked ? null : f.requiredWhen })}/><span aria-hidden="true">{t.required}</span></label></td>
              <td data-label={t.conditions}><Button type="button" variant="outline" size="sm" aria-expanded={conditionRow === i} aria-controls={`conditions-row-${i}`} aria-invalid={conditionErrors || undefined}
                onClick={() => setConditionRow(r => r === i ? null : i)}>{count ? fill(t.conditionsCount, { count }) : t.conditions}</Button></td>
              <td data-label={t.order}><input aria-label={`${t.order} ${i + 1}`} type="number" min={0} max={9999} value={f.order} onChange={e => setField(i, { order: Number(e.target.value) || 0 })}/></td>
              <td><label className="config-check"><input aria-label={`${t.active} ${i + 1}`} type="checkbox" checked={f.active} onChange={e => setField(i, { active: e.target.checked })}/><span aria-hidden="true">{t.active}</span></label></td>
              <td>{inUse ? <Badge tone="info" title={t.inUseHint}>{t.inUse}</Badge>
                : <Button type="button" variant="outline" size="sm" onClick={() => setContent(c => ({ ...c, fields: c.fields.filter((_, j) => j !== i) }))}>{t.remove}</Button>}
                {err(`fields.${f.key}`) && <span className="config-error">{err(`fields.${f.key}`)}</span>}</td></tr>
              {(conditionRow === i || conditionErrors) && <tr id={`conditions-row-${i}`} className="config-condition-row"><td colSpan={9}>
                <DynamicFieldConditionEditor t={t} index={i} fields={content.fields} recordType={group.code} attributes={list.recordAttributes[group.code] ?? []} optionsOf={optionsOf} errors={errors} onChange={patch => setField(i, patch)}/></td></tr>}</Fragment> })}</tbody>
      </table>
      {err('items') && <p className="config-error">{err('items')}</p>}{err('fields') && <p className="config-error">{err('fields')}</p>}
      <p className="config-hint">{kind === 'LOOKUP_LIST' ? t.removeHint : t.fieldHint}</p>
      <EnterpriseActions align="start">
        <Button type="button" variant="outline" onClick={() => setContent(c => kind === 'LOOKUP_LIST'
          ? { ...c, items: [...c.items, { code: '', label: '', active: true, order: (c.items.length + 1) * 10 }] }
          : { ...c, fields: [...c.fields, blankField(c.fields.length)] })}>{kind === 'LOOKUP_LIST' ? t.addValue : t.addField}</Button>
      </EnterpriseActions>
      {/* UXF-09: the shared form action bar: Cancel first, Save draft last (publishing is the other person's decision below). */}
      <RecordFormActions sticky label={t.saveDraft} language={language}
        start={<Button type="button" variant="outline" onClick={() => { setContent(structuredClone(base)); setErrors({}); setProblem(null); onEditing(false) }}>{t.cancel}</Button>}
        draft={<Button type="button" onClick={() => void save()}>{t.saveDraft}</Button>}/>
    </fieldset>}
    {group.draft && group.draft.missing.length > 0 && <><h3>{t.missingTitle}</h3><ul>{group.draft.missing.map(m => <li key={m} data-missing={m}>
      {m.startsWith('list:') ? fill(t.missingList, { code: m.slice(5) }) : m.startsWith('field:') ? fill(gridCopy[language].missingField, { form: word(t, 'record_', m.slice(6).split('.')[0]), field: m.slice(6).split('.').slice(1).join('.') }) : m.startsWith('condition:') ? fill(t.missingCondition, { field: m.slice(10) }) : word(t, 'missing_', m)}</li>)}</ul></>}
    {!editing && group.draft && (group.draft.canPublish || group.draft.canWithdraw) && <fieldset className="form-sheet config-form config-decision" disabled={busy || view.offline}>
      <legend>{t.decision}</legend>
      <div className="form-grid"><div className="form-field"><label htmlFor="decision-reason">{t.reason}</label>
      <textarea id="decision-reason" rows={2} value={reason} maxLength={2000} onChange={e => setReason(e.target.value)} aria-describedby="decision-reason-hint"/>
      <p id="decision-reason-hint" className="config-hint">{t.reasonHint}</p></div>
      <div className="form-field"><label htmlFor="decision-from">{t.effectiveFrom}</label>
      <input id="decision-from" type="datetime-local" value={from} min={toLocal(new Date().toISOString())} onChange={e => setFrom(e.target.value)}/>
      <p className="config-hint">{t.effectiveHint}</p></div></div>
      <RecordFormActions label={t.decision} language={language}
        start={group.draft.canWithdraw && <ConfirmAction variant="outline" label={t.withdraw} language={language} disabled={reason.trim().length < 10} onConfirm={() => void decide('WITHDRAW')}/>}
        submit={group.draft.canPublish && <ConfirmAction label={t.publish} language={language} disabled={reason.trim().length < 10} onConfirm={() => void decide('PUBLISH')}/>}/>
    </fieldset>}
    {ownDraft && <FourEyesNote language={language}>{t.ownDraftHint}</FourEyesNote>}
    {group.history.length > 0 && <details><summary>{t.history}</summary><ul>{group.history.map(r => <li key={r.id}>
      {fill(t.revisionLine, { revision: r.revision, state: word(t, 'state_', r.state) })}{r.effectiveFrom && <> · {when(r.effectiveFrom, language)}</>}{r.effectiveTo && <> → {when(r.effectiveTo, language)}</>}
      {/* UAT-DYN-04 rollback: an earlier version (with its conditions) becomes the editor content; saving makes a new draft that another person publishes. */}
      {r.state === 'SUPERSEDED' && !group.draft && editable && <> <Button type="button" variant="outline" size="sm" onClick={() => { setContent(structuredClone(r.content)); setErrors({}); onEditing(true) }}>{t.useRevision}</Button></>}</li>)}</ul></details>}
  </DefinitionPanel>
}
