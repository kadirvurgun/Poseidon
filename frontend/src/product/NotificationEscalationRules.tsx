import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react'
import { BackButton } from '../components/BackLink'
import { formatInstant } from '../lib/datetime'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { DeleteRecord, EntityGrid, RecordForm, RecordFormActions, RecordFormSection, defaultGridQuery, fieldProps, FormField, useFormAttempt, usePatternText,
  type GridColumn, type GridCommand, type GridQuery } from '../components/patterns'
import type { FormErrorItem } from '../components/a11y/FormErrorSummary'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import * as api from './api'
import { word, type ConfigCopy } from './ConfigShell'
import { failureKind, useCommandKey, useServerList } from './EntityWorkspace'
import { useLeaveGuard } from './use-leave-guard'
import {
  deleteEscalationRule, emptyEscalationDraft, escalationBody, escalationDraftOf, escalationOptions, escalationSeverities, escalationSourceKinds, listEscalationRules,
  readEscalationRule, saveEscalationRule, type EscalationDraft, type EscalationOptions, type EscalationRule,
} from './notification-escalation-rules-api'

// UXF-10 "Bildirim yükseltme kuralları" (Settings › Bildirim kuralları, /app/notification-escalation): the standard grid (search, kind / state filters, sort,
// paging; New / View / Edit / Delete) and the record form (RecordForm sections, Save always open: pressing it names what is missing, POL-DEFAULT-01).
// REST-BACKEND-20261224: in-force rules of every kind are applied (maintenance notices by the notification engine, due reminders by the due-date check);
// the page states which, and that an unavailable target is shown instead of escalating to nobody.
export const escalationCopy = localizedCopy('Uxf10BeEscalationRules')
type Copy = typeof escalationCopy['tr']
const admin = localizedCopy('UserAdmin_tsx_copy')
const fill = (text: string, values: Record<string, string | number>) => text.replace(/\{\{(\w+)\}\}/g, (_, k: string) => String(values[k] ?? ''))
const code = (c: Copy, prefix: 'src_' | 'sev_' | 'tk_', value: string) => (c as Record<string, string>)[prefix + value] ?? value
const bundle = (language: Locale, value: string) => word(admin[language] as unknown as ConfigCopy, 'bundle_', value)
const date = (value: string, language: Locale) => formatInstant(new Date(value), { locale: language })
const ids = { name: 'esc-name', sourceKind: 'esc-source', minSeverity: 'esc-severity', waitMinutes: 'esc-wait', targetKind: 'esc-target-kind', targetRoleId: 'esc-target-role',
  targetMembershipId: 'esc-target-person', notes: 'esc-notes' } as const
type Field = keyof typeof ids
type Mode = { kind: 'list' } | { kind: 'new' } | { kind: 'view'; id: string } | { kind: 'edit'; id: string }

export function escalationFailureText(c: Copy, error: api.ApiError | null) {
  const value = error?.code
  if (value === 'duplicate_name') return c.duplicateName
  if (value === 'escalation_target_unavailable') return c.targetUnavailable
  if (value === 'record_limit_reached') return c.recordLimit
  if (error?.status === 400 || error?.status === 422) return c.invalid
  return ({ conflict: c.versionConflict, forbidden: c.forbidden, notFound: c.notFound, error: c.loadError })[failureKind(error)]
}
export function targetText(c: Copy, language: Locale, r: EscalationRule) {
  if (!r.targetAvailable) return c.targetMissing
  if (r.targetKind === 'ROLE') return r.targetName ?? (r.targetCode ? bundle(language, r.targetCode) : c.targetMissing)
  // A reader without manage gets no person (no name, no membership id): only the kind is shown.
  if (!r.canManage && r.targetMembershipId === null) return code(c, 'tk_', r.targetKind)
  return r.targetName ?? r.targetMembershipId?.slice(0, 8) ?? c.targetMissing
}
const stateBadge = (c: Copy, r: EscalationRule) => <>
  <Badge tone={r.active ? 'info' : 'neutral'}>{r.active ? c.active : c.inactive}</Badge>
  {r.provenance === 'SyntheticUnverified' && <> <Badge tone="unknown">{c.synthetic}</Badge></>}
</>

export function NotificationEscalationRules({ session, language }: { session: api.Session | null; language: Locale }) {
  const c = escalationCopy[language]
  const [mode, setMode] = useState<Mode>({ kind: 'list' })
  const [notice, setNotice] = useState<{ tone: 'status' | 'alert'; text: string } | null>(null)
  const [query, setQuery] = useState<GridQuery>(() => ({ ...defaultGridQuery, sort: 'name' }))
  const load = useCallback((q: GridQuery, signal: AbortSignal) => listEscalationRules(q, signal), [])
  const list = useServerList(query, load)
  const toList = (text?: string) => { setMode({ kind: 'list' }); if (text) setNotice({ tone: 'status', text }); list.retry() }
  return <section className="vessel-registry__section" aria-labelledby="esc-rules-title" data-testid="escalation-rules">
    <h2 id="esc-rules-title">{c.title}</h2>
    <p className="vessel-registry__hint">{c.intro}</p>
    {/* Shown whatever the server answers: which engine applies which kind of rule (FINAL-CLEANUP-20261223, REST-BACKEND-20261224). */}
    <p className="config-note" role="note" data-testid="escalation-engine-note">{c.engineNote}</p>
    {notice && <p role={notice.tone} data-notice={notice.tone === 'status' ? 'success' : undefined}>{notice.text}</p>}
    {mode.kind === 'list' ? <RuleList c={c} language={language} session={session} list={list} query={query} setQuery={setQuery} setMode={m => { setNotice(null); setMode(m) }}
        onNotice={setNotice}/>
      : mode.kind === 'new' ? session && <RuleForm record={null} csrf={session.csrfToken} language={language} onCancel={() => toList()} onSaved={r => toList(fill(c.saved, { name: r.name }))}/>
      : <RuleRecord key={mode.id + mode.kind} id={mode.id} edit={mode.kind === 'edit'} session={session} language={language} onMode={setMode}
          onDone={text => toList(text)}/>}
  </section>
}

function RuleList({ c, language, session, list, query, setQuery, setMode, onNotice }: { c: Copy; language: Locale; session: api.Session | null
  list: ReturnType<typeof useServerList<Awaited<ReturnType<typeof listEscalationRules>>>>; query: GridQuery; setQuery: (q: GridQuery) => void
  setMode: (m: Mode) => void; onNotice: (n: { tone: 'status' | 'alert'; text: string } | null) => void }) {
  const command = useCommandKey()
  const columns = useMemo<GridColumn<EscalationRule>[]>(() => [
    { key: 'name', header: c.colName, value: r => r.name, sortable: true },
    { key: 'sourceKind', header: c.colSource, value: r => code(c, 'src_', r.sourceKind), sortable: true,
      filter: { kind: 'select', options: escalationSourceKinds.map(value => ({ value, label: code(c, 'src_', value) })) } },
    { key: 'minSeverity', header: c.colSeverity, value: r => code(c, 'sev_', r.minSeverity), sortable: true },
    { key: 'waitMinutes', header: c.colWait, value: r => r.waitMinutes, sortable: true, align: 'end' },
    // The target kind is exported; the named target (a role or a person's name) is not written to the CSV export.
    { key: 'targetKind', header: c.targetKind, value: r => code(c, 'tk_', r.targetKind), defaultHidden: true }, // QA-027: the Target column names it; the kind waits in the column chooser,
    { key: 'target', header: c.colTarget, value: r => targetText(c, language, r), exported: false },
    { key: 'active', header: c.colActive, status: true, value: r => r.active ? c.active : c.inactive, sortable: true, cell: r => stateBadge(c, r), // QA-027: the state stays in sight, last
      filter: { kind: 'select', options: [{ value: 'true', label: c.active }, { value: 'false', label: c.inactive }] } },
    { key: 'updatedAt', header: c.colUpdated, value: r => r.updatedAt, cell: r => date(r.updatedAt, language), sortable: true },
  ], [c, language])
  const remove = async (row: EscalationRule) => {
    if (!session) return
    onNotice(null)
    try {
      await deleteEscalationRule(row.id, row.version, session.csrfToken, command.keyFor(`${row.id}:${row.version}`), new AbortController().signal)
      command.done(); onNotice({ tone: 'status', text: fill(c.deleted, { name: row.name }) }); list.retry()
    } catch (error) {
      const failure = error instanceof api.ApiError ? error : null
      onNotice({ tone: 'alert', text: escalationFailureText(c, failure) })
      if (failure?.status === 409) list.retry()
    }
  }
  const manage = list.data?.canManage ?? false
  const commands: GridCommand<EscalationRule>[] = [
    ...(manage ? [{ key: 'new', kind: 'new' as const, run: () => setMode({ kind: 'new' }) }] : []),
    { key: 'view', kind: 'view', run: rows => setMode({ kind: 'view', id: rows[0].id }) },
    ...(manage ? [
      { key: 'edit', kind: 'edit' as const, run: (rows: readonly EscalationRule[]) => setMode({ kind: 'edit', id: rows[0].id }) },
      { key: 'delete', kind: 'delete' as const, selection: 'one' as const, confirm: (rows: readonly EscalationRule[]) => fill(c.deleteConfirm, { name: rows[0]?.name ?? '' }),
        run: (rows: readonly EscalationRule[]) => remove(rows[0]) },
    ] : []),
  ]
  return <EntityGrid id="notification-escalation-rules" label={c.title} mode="server" columns={columns} rows={list.data?.items ?? []} total={list.data?.total ?? 0}
    rowKey={r => r.id} rowLabel={r => r.name} query={query} onQueryChange={setQuery} commands={commands} selection="single"
    onOpen={r => setMode({ kind: 'view', id: r.id })} loading={list.loading} exportName="notification-escalation-rules"
    error={list.failed ? escalationFailureText(c, list.error) : null} onRetry={list.retry} emptyText={c.empty} language={language}/>
}

function useOptions() {
  const [options, setOptions] = useState<EscalationOptions | null>(null), [failed, setFailed] = useState(false)
  useEffect(() => {
    const controller = new AbortController()
    escalationOptions(controller.signal).then(setOptions).catch(() => { if (!controller.signal.aborted) setFailed(true) })
    return () => controller.abort()
  }, [])
  return { options, failed }
}

/** What is missing or out of range before anything is sent; the server checks the same and names its own codes. */
export function draftProblems(c: Copy, d: EscalationDraft, min: number, max: number): Partial<Record<Field, string>> {
  const out: Partial<Record<Field, string>> = {}
  const name = d.name.trim()
  if (!name) out.name = c.required; else if (name.length < 2 || name.length > 120) out.name = c.nameLength
  if (!d.sourceKind) out.sourceKind = c.required
  if (!d.minSeverity) out.minSeverity = c.required
  const wait = d.waitMinutes.trim()
  if (!wait) out.waitMinutes = c.required
  else if (!/^\d{1,6}$/.test(wait) || Number(wait) < min || Number(wait) > max) out.waitMinutes = fill(c.outOfRange, { min, max })
  if (!d.targetKind) out.targetKind = c.required
  else if (d.targetKind === 'ROLE' && !d.targetRoleId) out.targetRoleId = c.required
  else if (d.targetKind === 'PERSON' && !d.targetMembershipId) out.targetMembershipId = c.required
  return out
}

function RuleForm({ record, csrf, language, onCancel, onSaved }: { record: EscalationRule | null; csrf: string; language: Locale; onCancel: () => void
  onSaved: (r: EscalationRule) => void }) {
  const c = escalationCopy[language], pt = usePatternText(language)
  const { options, failed } = useOptions()
  const [draft, setDraft] = useState<EscalationDraft>(() => record ? escalationDraftOf(record) : emptyEscalationDraft())
  const [server, setServer] = useState<Partial<Record<Field, string>>>({})
  const [busy, setBusy] = useState(false), [failure, setFailure] = useState<string | null>(null), [dirty, setDirty] = useState(false)
  const command = useCommandKey()
  const guard = useLeaveGuard(dirty && !busy)
  const min = options?.minimumWaitMinutes ?? 5, max = options?.maximumWaitMinutes ?? 43200
  const local = draftProblems(c, draft, min, max)
  const labels: Record<Field, string> = { name: c.name, sourceKind: c.source, minSeverity: c.severity, waitMinutes: c.wait, targetKind: c.targetKind, targetRoleId: c.targetRole,
    targetMembershipId: c.targetPerson, notes: c.notes }
  const problems: FormErrorItem[] = (Object.keys(ids) as Field[]).flatMap(f => local[f] ?? server[f] ? [{ fieldId: ids[f], label: labels[f], message: (local[f] ?? server[f])! }] : [])
  const attempt = useFormAttempt(problems)
  const set = <K extends keyof EscalationDraft>(field: K, value: EscalationDraft[K]) => {
    setDraft(d => ({ ...d, [field]: value })); setServer(s => ({ ...s, [field]: undefined })); setDirty(true)
  }
  const fieldText = (value: string | undefined) => value === 'required' ? c.required : value === 'out_of_range' ? fill(c.outOfRange, { min, max }) : value === 'not_allowed' ? c.invalid
    : value === 'escalation_target_unavailable' ? c.targetUnavailable : value === 'duplicate_name' ? c.duplicateName : c.invalid
  const submit = async () => {
    if (!attempt.pass()) return
    const body = escalationBody(draft, record?.version ?? null)
    setBusy(true); setFailure(null)
    try {
      const saved = await saveEscalationRule(record?.id ?? null, body, csrf, command.keyFor(JSON.stringify(body)), new AbortController().signal)
      command.done(); setDirty(false); onSaved(saved)
    } catch (error) {
      const apiError = error instanceof api.ApiError ? error : null
      const fields = apiError?.errors ?? {}
      const named = Object.fromEntries(Object.entries(fields).map(([k, v]) => [k.split('.').pop()!, fieldText(v[0])]).filter(([k]) => k in ids)) as Partial<Record<Field, string>>
      if (apiError?.code === 'escalation_target_unavailable') named[draft.targetKind === 'PERSON' ? 'targetMembershipId' : 'targetRoleId'] = c.targetUnavailable
      if (apiError?.code === 'duplicate_name') named.name = c.duplicateName
      setServer(named)
      setFailure(escalationFailureText(c, apiError))
    } finally { setBusy(false) }
  }
  const shown = (f: Field) => attempt.of(ids[f])
  const field = (f: Field, input: ReactNode, required = true, hint?: string) => <FormField id={ids[f]} label={labels[f]} required={required} hint={hint} error={shown(f)} language={language}>{input}</FormField>
  const select = (f: Field, choices: readonly { value: string; text: string }[], empty: string | null, disabled = false) =>
    <select {...fieldProps(ids[f], shown(f))} value={draft[f as keyof EscalationDraft] as string} disabled={disabled || busy} onChange={e => set(f as keyof EscalationDraft, e.target.value as never)}>
      {empty !== null && <option value="">{empty}</option>}
      {choices.map(o => <option key={o.value} value={o.value}>{o.text}</option>)}
    </select>
  const roles = (options?.roles ?? []).map(r => ({ value: r.id, text: r.system ? bundle(language, r.code) : `${r.name ?? r.code} (${r.code})` }))
  const people = (options?.people ?? []).map(p => ({ value: p.membershipId, text: p.displayName ?? p.membershipId.slice(0, 8) }))
  return <form className="form-sheet form-sheet--card" noValidate aria-label={record ? c.editRule : c.newRule} onSubmit={e => { e.preventDefault(); void submit() }}>
    <RecordForm label={record ? c.editRule : c.newRule} title={record ? c.editRule : c.newRule} errors={attempt.shown} errorAttempt={attempt.attempt} language={language} columns>
      {failure && <p role="alert">{failure}</p>}
      {failed && <p role="alert">{c.optionsError}</p>}
      <p className="config-note" role="note">{c.engineNote}</p>
      <RecordFormSection title={c.title} columns>
        {field('name', <input {...fieldProps(ids.name, shown('name'))} value={draft.name} maxLength={120} autoComplete="off" disabled={busy} onChange={e => set('name', e.target.value)}/>)}
        {field('sourceKind', select('sourceKind', (options?.sourceKinds ?? escalationSourceKinds).map(v => ({ value: v, text: code(c, 'src_', v) })), c.choose))}
        {field('minSeverity', select('minSeverity', (options?.severities ?? escalationSeverities).map(v => ({ value: v, text: code(c, 'sev_', v) })), c.choose))}
        {field('waitMinutes', <input {...fieldProps(ids.waitMinutes, shown('waitMinutes'), true)} type="number" inputMode="numeric" min={min} max={max} step={1} value={draft.waitMinutes}
          disabled={busy} onChange={e => set('waitMinutes', e.target.value)}/>, true, fill(c.waitHint, { min, max }))}
      </RecordFormSection>
      <RecordFormSection title={c.colTarget} columns>
        {field('targetKind', select('targetKind', (options?.targetKinds ?? ['ROLE', 'PERSON']).map(v => ({ value: v, text: code(c, 'tk_', v) })), null))}
        {draft.targetKind === 'PERSON'
          ? field('targetMembershipId', select('targetMembershipId', people, people.length ? c.choose : c.noPeople))
          : field('targetRoleId', select('targetRoleId', roles, c.choose))}
        <label className="config-check"><input type="checkbox" checked={draft.active} disabled={busy} onChange={e => set('active', e.target.checked)}/>{c.activeLabel}</label>
        {field('notes', <textarea {...fieldProps(ids.notes, shown('notes'))} value={draft.notes} maxLength={1000} disabled={busy} onChange={e => set('notes', e.target.value)}/>, false)}
      </RecordFormSection>
      <RecordFormActions sticky label={record ? c.editRule : c.newRule} language={language} problems={attempt.shown}
        start={<Button type="button" variant="outline" disabled={busy} onClick={onCancel}>{pt('entity.cancel')}</Button>}
        submit={<Button type="submit" disabled={busy}>{c.save}</Button>}/>
    </RecordForm>
    {guard}
  </form>
}

function RuleRecord({ id, edit, session, language, onMode, onDone }: { id: string; edit: boolean; session: api.Session | null; language: Locale
  onMode: (m: Mode) => void; onDone: (text?: string) => void }) {
  const c = escalationCopy[language], pt = usePatternText(language)
  const [record, setRecord] = useState<{ state: 'loading' } | { state: 'ready'; data: EscalationRule } | { state: 'error'; error: api.ApiError | null }>({ state: 'loading' })
  const [attempt, setAttempt] = useState(0), [busy, setBusy] = useState(false), [failure, setFailure] = useState<string | null>(null)
  const command = useCommandKey()
  useEffect(() => {
    const controller = new AbortController()
    readEscalationRule(id, controller.signal).then(data => { if (!controller.signal.aborted) setRecord({ state: 'ready', data }) })
      .catch(error => { if (!controller.signal.aborted) setRecord({ state: 'error', error: error instanceof api.ApiError ? error : null }) })
    return () => controller.abort()
  }, [id, attempt])
  const back = <BackButton onClick={() => onDone()}/>
  if (record.state === 'loading') return <>{back}<p role="status">…</p></>
  if (record.state === 'error') return <>{back}<div role="alert"><p>{escalationFailureText(c, record.error)}</p>
    <Button variant="outline" size="sm" onClick={() => { setRecord({ state: 'loading' }); setAttempt(n => n + 1) }}>{pt('entity.retry')}</Button></div></>
  const r = record.data
  if (edit) return <>{back}{session && r.canManage ? <RuleForm record={r} csrf={session.csrfToken} language={language} onCancel={() => onMode({ kind: 'view', id: r.id })}
    onSaved={saved => onDone(fill(c.saved, { name: saved.name }))}/> : <p role="alert">{c.forbidden}</p>}</>
  const remove = async () => {
    if (!session) return
    setBusy(true); setFailure(null)
    try {
      await deleteEscalationRule(r.id, r.version, session.csrfToken, command.keyFor(`delete:${r.id}:${r.version}`), new AbortController().signal)
      command.done(); onDone(fill(c.deleted, { name: r.name }))
    } catch (error) {
      const failed = error instanceof api.ApiError ? error : null
      setFailure(escalationFailureText(c, failed))
      if (failed?.status === 409) { setRecord({ state: 'loading' }); setAttempt(n => n + 1) }
    } finally { setBusy(false) }
  }
  const fact = (term: string, value: ReactNode) => <div><dt>{term}</dt><dd>{value}</dd></div>
  return <>
    {back}
    <h3>{r.name}</h3>
    {failure && <p role="alert">{failure}</p>}
    <dl className="vessel-registry__facts" data-testid="escalation-rule-view">
      {fact(c.source, code(c, 'src_', r.sourceKind))}{fact(c.severity, code(c, 'sev_', r.minSeverity))}{fact(c.wait, String(r.waitMinutes))}
      {fact(c.colTarget, r.targetKind === 'PERSON' && !r.canManage && r.targetMembershipId === null ? code(c, 'tk_', r.targetKind)
        : `${code(c, 'tk_', r.targetKind)} · ${targetText(c, language, r)}`)}{fact(c.colActive, stateBadge(c, r))}
      {fact(c.notes, r.notes ?? '—')}{fact(c.colUpdated, date(r.updatedAt, language))}
    </dl>
    {r.canManage && <div className="record-form-actions" role="group" aria-label={r.name}>
      <Button variant="outline" disabled={busy} onClick={() => onMode({ kind: 'edit', id: r.id })}>{pt('entity.command.edit')}</Button>
      <DeleteRecord confirm={fill(c.deleteConfirm, { name: r.name })} blocked={null} busy={busy} onDelete={() => void remove()} language={language}/>
    </div>}
  </>
}
