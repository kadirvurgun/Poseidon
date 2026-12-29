import { useMemo, useState, type ReactNode } from 'react'
import { EntityGrid, FormActionBar, usePatternText, useGridQueryState, type GridColumn, type GridCommand } from '../components/patterns'
import { Button } from '../components/ui/button'
import { localizedText } from '../i18n/messages'
import { useAppLanguage } from '../i18n'
import * as api from './api'
import { navigateTo } from './app-navigation'
import { EntityBackLink, EntityWorkspace, useCommandKey, useRecord } from './EntityWorkspace'
import { EnterprisePageHeader } from './EnterprisePatterns'
import { PersonRef } from './person-directory'
import { currentRules, dueNoticeApi, dueSources, noticeChannels, readThresholds, ruleStates, type DueRule, type DueRuleContent, type DueRules } from './due-notice-api'
import { businessProblemMessage } from './request-problem'
import { asApiError, dueNoticeCopy, dueNoticeFailure, fill, roleName, when, word, type DueNoticeCopy } from './due-notice-shared'

// NP-03: "reminder rules". The company says which records are watched, how many days before, who is told and through which channel;
// a second person approves. Nothing is preset: a suggestion is offered as a button and an unanswered question stays unanswered.
const base = '/app/due-notices', deliveriesHref = `${base}/deliveries`
const stateBadge = (c: DueNoticeCopy, r: DueRule) => <span data-slot="badge" data-tone={r.state === 'APPROVED' ? r.content.active ? 'success' : 'neutral' : r.state === 'DRAFT' ? 'warning' : 'neutral'}>
  {word(c, 'st_' + r.state)}{r.state === 'APPROVED' && !r.content.active ? ` · ${c.switchedOff}` : ''}</span>
const ruleName = (c: DueNoticeCopy, r: DueRule) => r.content.name ?? (r.unreadable ? c.unreadableRecord : c.noName)
const timing = (c: DueNoticeCopy, x: DueRuleContent) => [x.thresholdDays.length ? fill(c.daysBefore, { days: x.thresholdDays.join(' / ') }) : null, x.notifyOverdue ? c.overdue : null].filter(Boolean).join(' · ') || '—'
const escalation = (c: DueNoticeCopy, x: DueRuleContent) => x.escalationRole && x.escalateAfterDays ? fill(c.escalatesTo, { role: roleName(c, x.escalationRole), days: x.escalateAfterDays }) : '—'
const channelNames = (c: DueNoticeCopy, x: DueRuleContent) => x.channels.map(k => word(c, 'ch_' + k)).join(', ') || '—'
const answer = (c: DueNoticeCopy, v: boolean | null) => v === null ? c.notAnswered : v ? c.yes : c.no
const loadRules = (_: string, signal: AbortSignal) => dueNoticeApi.rules(signal)

export function DueNoticeWorkspace() {
  const [language] = useAppLanguage(), c = dueNoticeCopy(language), title = localizedText(language, 'pairs.m_d3f10000000000f3')
  return <EntityWorkspace base={base} title={title} testId="due-notices" className="classification-workspace" notFound={c.notFound}>
    {({ route, session, go, setDirty }) => <RuleViews key={route.view === 'record' ? route.id + (route.edit ? ':edit' : '') : route.view} title={title} id={route.view === 'record' ? route.id : null}
      mode={route.view === 'record' ? route.edit ? 'edit' : 'record' : route.view} session={session} go={go} setDirty={setDirty}/>}
  </EntityWorkspace>
}

function RuleViews({ title, id, mode, session, go, setDirty }: { title: string; id: string | null; mode: 'list' | 'new' | 'edit' | 'record'; session: api.Session | null; go: (href: string) => void; setDirty: (dirty: boolean) => void }) {
  const [language] = useAppLanguage(), c = dueNoticeCopy(language), pt = usePatternText(language)
  const { record, reload } = useRecord('rules', loadRules)
  // Kept outside the record, so that the confirmation survives reading the rules again after a decision.
  const [note, setNote] = useState<string | null>(null)
  const data = record.state === 'ready' ? record.data : null
  const row = id === null ? null : data?.items.find(r => r.id === id) ?? null
  if (mode === 'list') return <>
    <EnterprisePageHeader eyebrow={c.eyebrow} title={title} description={<span>{c.intro}</span>}
      actions={<Button type="button" variant="outline" onClick={() => navigateTo(deliveriesHref)}>{c.openDeliveries}</Button>}/>
    {data && <ServerState c={c} data={data}/>}
    <RuleList c={c} title={title} data={data} loading={record.state === 'loading'} failed={record.state === 'error' ? dueNoticeFailure(c, record.error) : null} retry={reload} go={go}/>
  </>
  const back = <EntityBackLink href={base} label={c.backToList} go={go}/>
  const head = (text: string, description?: ReactNode) => <><EnterprisePageHeader eyebrow={c.eyebrow} title={text} description={description}/>{back}</>
  if (record.state === 'loading') return <>{head(title)}<p role="status">{c.loading}</p></>
  if (record.state === 'error') return <>{head(title)}<div role="alert"><p>{dueNoticeFailure(c, record.error)}</p><Button variant="outline" size="sm" onClick={reload}>{pt('entity.retry')}</Button></div></>
  if (!data || id !== null && !row) return <>{head(title)}<p role="alert">{c.notFound}</p></>
  if (mode !== 'record' || !row) {
    const refused = !data.canDraft ? c.forbidden : row ? editRefusal(c, data, row) : null
    return <>{head(row ? c.editTitle : c.newRule, row ? <span>{ruleName(c, row)}</span> : undefined)}
      {refused ? <p role="alert">{refused}</p> : session && <RuleForm c={c} rules={data} row={row} csrf={session.csrfToken} onDirty={setDirty}
        onCancel={() => { setDirty(false); go(row ? `${base}/${row.id}` : base) }} onSaved={saved => { setDirty(false); go(`${base}/${saved.id}`) }}/>}
    </>
  }
  return <RuleRecord c={c} data={data} row={row} csrf={session?.csrfToken ?? null} go={go} back={back} note={note} onDecided={text => { setNote(text); reload() }} reload={reload}/>
}

// An approved rule must not look as if it reached anybody when this server cannot send, or does not check at all.
function ServerState({ c, data }: { c: DueNoticeCopy; data: DueRules }) {
  return <>{!data.checkRunning && <p role="status" data-state="check-stopped" className="vessel-registry__hint">{c.checkStopped}</p>}
    {data.emailState === 'NOT_CONFIGURED' && <p role="status" data-state="email-not-configured" className="vessel-registry__hint">{c.emailNotConfigured}</p>}
    {data.lastCheck && data.lastCheck.failed > 0 && <p role="status" data-state="check-failed">{fill(c.checkFailed, { date: when(data.lastCheck.at), n: data.lastCheck.failed })}
      {data.lastCheck.failedSources.length > 0 && ` ${data.lastCheck.failedSources.map(s => word(c, 'src_' + s)).join(', ')}`}</p>}
    <p className="vessel-registry__hint" data-calendar={data.calendarBasis}>{data.calendarBasis === 'COMPANY_CALENDAR' ? fill(c.dayCalendar, { zone: data.calendarZone }) : data.calendarBasis === 'UTC_NO_CALENDAR' ? c.dayUtcNone : c.dayUtcSeveral}</p></>
}
// Editing an approved rule opens a new draft; the approved version works on until the draft is approved.
function editRefusal(c: DueNoticeCopy, data: DueRules, row: DueRule | undefined) {
  if (!data.canDraft) return c.forbidden
  if (!row || row.state === 'DRAFT') return null
  if (row.state === 'SUPERSEDED') return c.endedVersion
  return data.items.some(r => r.ruleKey === row.ruleKey && r.state === 'DRAFT') ? c.draftExists : null
}

function RuleList({ c, title, data, loading, failed, retry, go }: { c: DueNoticeCopy; title: string; data: DueRules | null; loading: boolean; failed: string | null; retry: () => void; go: (href: string) => void }) {
  const [language] = useAppLanguage()
  const [query, setQuery] = useGridQueryState({ initial: { sort: 'source' } })
  const rows = useMemo(() => currentRules(data?.items ?? []), [data])
  const columns: GridColumn<DueRule>[] = [
    { key: 'name', header: c.name, value: r => ruleName(c, r), sortable: true, cell: r => <a href={`${base}/${r.id}`} onClick={e => { e.preventDefault(); go(`${base}/${r.id}`) }}>{ruleName(c, r)}</a> },
    { key: 'source', header: c.source, value: r => r.content.source ?? '', cell: r => r.content.source ? word(c, 'src_' + r.content.source) : '—', sortable: true,
      filter: { kind: 'select', options: dueSources.map(value => ({ value, label: word(c, 'src_' + value) })) } },
    { key: 'timing', header: c.timing, value: r => timing(c, r.content) },
    { key: 'recipient', header: c.recipient, value: r => roleName(c, r.content.recipientRole) },
    { key: 'escalation', header: c.escalation, value: r => escalation(c, r.content) },
    { key: 'channels', header: c.channels, value: r => channelNames(c, r.content) },
    { key: 'state', header: c.status, value: r => r.state, sortable: true, cell: r => <>{stateBadge(c, r)}{r.unreadable && <span data-slot="badge" data-tone="danger">{c.unreadableRecord}</span>}</>, filter: { kind: 'select', options: ruleStates.filter(s => s !== 'SUPERSEDED').map(value => ({ value, label: word(c, 'st_' + value) })) } },
  ]
  const commands: GridCommand<DueRule>[] = [
    ...(data?.canDraft ? [{ key: 'new', kind: 'new' as const, run: () => go(`${base}/new`) }] : []),
    { key: 'view', kind: 'view', run: picked => go(`${base}/${picked[0].id}`) },
    { key: 'edit', kind: 'edit', disabledReason: picked => data ? editRefusal(c, data, picked[0]) : c.loading, run: picked => go(`${base}/${picked[0].id}/edit`) },
    { key: 'withdraw', kind: 'retire', label: c.withdraw, selection: 'one', disabledReason: picked => !data?.canApprove ? c.cannotApprove : picked[0] && !picked[0].canWithdraw ? c.endedVersion : null,
      run: picked => go(`${base}/${picked[0].id}`) },
  ]
  return <EntityGrid id="due-notices" label={title} columns={columns} rows={rows} rowKey={r => r.id} rowLabel={r => ruleName(c, r)} query={query} onQueryChange={setQuery} commands={commands} selection="single"
    onOpen={r => go(`${base}/${r.id}`)} loading={loading} exportName="due-notices" error={failed} onRetry={retry} emptyText={c.empty} language={language}/>
}

type YesNo = '' | 'yes' | 'no'
const toYesNo = (v: boolean | null): YesNo => v === null ? '' : v ? 'yes' : 'no', fromYesNo = (v: YesNo) => v === '' ? null : v === 'yes'
type Draft = { name: string; source: string; days: string; overdue: YesNo; recipient: string; escalation: string; after: string; channels: string[]; mandatory: YesNo; active: YesNo }
function RuleForm({ c, rules, row, csrf, onDirty, onCancel, onSaved }: { c: DueNoticeCopy; rules: DueRules; row: DueRule | null; csrf: string; onDirty: (dirty: boolean) => void; onCancel: () => void; onSaved: (row: DueRule) => void }) {
  const [language] = useAppLanguage(), x = row?.content
  const [draft, setDraft] = useState<Draft>({ name: x?.name ?? '', source: x?.source ?? '', days: x?.thresholdDays.join(', ') ?? '', overdue: toYesNo(x?.notifyOverdue ?? null), recipient: x?.recipientRole ?? '', escalation: x?.escalationRole ?? '',
    after: x?.escalateAfterDays ? String(x.escalateAfterDays) : '', channels: x?.channels ?? [], mandatory: toYesNo(x?.mandatory ?? null), active: toYesNo(x?.active ?? null) })
  const [errors, setErrors] = useState<{ days?: string; after?: string; name?: string }>({}), [busy, setBusy] = useState(false), [failure, setFailure] = useState<string | null>(null)
  // The same identifiers for every retry, so that a lost answer never creates a second draft.
  const [ids] = useState(() => row?.state === 'DRAFT' ? { id: row.id, ruleKey: row.ruleKey, expectedVersion: row.version } : { id: crypto.randomUUID(), ruleKey: row?.ruleKey ?? crypto.randomUUID(), expectedVersion: null })
  const command = useCommandKey()
  const set = (patch: Partial<Draft>) => { setDraft(d => ({ ...d, ...patch })); setErrors({}); onDirty(true) }
  // The source of a rule that was once approved is fixed: the reminders it raised name that source.
  const sourceFixed = !!row && rules.items.some(r => r.ruleKey === row.ruleKey && r.approvedAt !== null)
  const submit = async () => {
    const days = readThresholds(draft.days), after = draft.after.trim(), afterWrong = after !== '' && !(/^\d{1,2}$/.test(after) && Number(after) >= 1 && Number(after) <= 90)
    // UAT QA-005: a draft rule may stay incomplete, but it has a name, or the list shows only "unnamed rule" (server: 422 record_identity_missing).
    const unnamed = draft.name.trim() === ''
    setErrors({ ...(days === null ? { days: c.daysInvalid } : {}), ...(afterWrong ? { after: c.afterInvalid } : {}), ...(unnamed ? { name: businessProblemMessage('record_identity_missing', language) } : {}) })
    if (days === null || afterWrong || unnamed) return
    const body = { ...ids, content: { name: draft.name.trim() || null, source: draft.source || null, thresholdDays: days, notifyOverdue: fromYesNo(draft.overdue), recipientRole: draft.recipient || null, escalationRole: draft.escalation || null,
      escalateAfterDays: after === '' ? null : Number(after), channels: draft.channels, mandatory: fromYesNo(draft.mandatory), active: fromYesNo(draft.active) } }
    setBusy(true); setFailure(null)
    try { const saved = await dueNoticeApi.save(body, csrf, command.keyFor(JSON.stringify(body)), new AbortController().signal); command.done(); onSaved(saved) }
    catch (error) { setFailure(dueNoticeFailure(c, asApiError(error))) } finally { setBusy(false) }
  }
  const field = (name: string, label: string, input: ReactNode, hint?: string, error?: string) => <div className="classification-form__field"><label htmlFor={`dn-${name}`}>{label}</label>{input}
    {hint && <p id={`dn-${name}-hint`} className="vessel-registry__hint">{hint}</p>}{error && <p id={`dn-${name}-error`} role="alert">{error}</p>}</div>
  const aria = (name: string, hint: boolean, error?: string) => ({ id: `dn-${name}`, 'aria-invalid': !!error || undefined, 'aria-describedby': [hint ? `dn-${name}-hint` : '', error ? `dn-${name}-error` : ''].filter(Boolean).join(' ') || undefined })
  const choice = (name: 'overdue' | 'mandatory' | 'active', label: string, hint: string) => field(name, label, <select {...aria(name, true)} value={draft[name]} onChange={e => set({ [name]: e.target.value as YesNo })}>
    <option value="">{c.notAnswered}</option><option value="yes">{c.yes}</option><option value="no">{c.no}</option></select>, hint)
  const role = (name: 'recipient' | 'escalation', label: string, none: string, hint: string) => field(name, label, <select {...aria(name, true)} value={draft[name]} onChange={e => set({ [name]: e.target.value })}>
    <option value="">{none}</option>{rules.roles.map(r => <option key={r} value={r}>{roleName(c, r)}</option>)}</select>, hint)
  const suggestion = rules.suggestedThresholds.join(', ')
  return <form className="vessel-registry__section classification-form" noValidate onSubmit={e => { e.preventDefault(); void submit() }}>
    {row && row.state !== 'DRAFT' && <p role="status">{c.newVersionNote}</p>}
    {failure && <p role="alert">{failure}</p>}
    {field('name', c.name, <input {...aria('name', false, errors.name)} value={draft.name} maxLength={200} autoComplete="off" aria-required="true" onChange={e => set({ name: e.target.value })}/>, undefined, errors.name)}
    {field('source', c.source, <select {...aria('source', sourceFixed)} value={draft.source} disabled={sourceFixed} onChange={e => set({ source: e.target.value })}><option value="">{c.notAnswered}</option>
      {dueSources.map(s => <option key={s} value={s}>{word(c, 'src_' + s)}</option>)}</select>, sourceFixed ? c.sourceFixed : undefined)}
    {field('days', c.days, <input {...aria('days', true, errors.days)} value={draft.days} inputMode="numeric" autoComplete="off" onChange={e => set({ days: e.target.value })}/>, c.daysHint, errors.days)}
    <div className="vessel-registry__actions"><Button type="button" size="sm" variant="outline" onClick={() => set({ days: suggestion })}>{fill(c.useSuggestion, { days: suggestion })}</Button></div>
    {choice('overdue', c.tellOverdue, c.tellOverdueHint)}
    {role('recipient', c.recipient, c.notAnswered, c.recipientHint)}
    {role('escalation', c.escalation, c.noEscalation, c.escalationHint)}
    {field('after', c.after, <input {...aria('after', false, errors.after)} value={draft.after} inputMode="numeric" maxLength={2} autoComplete="off" onChange={e => set({ after: e.target.value })}/>, undefined, errors.after)}
    <fieldset className="classification-form__field"><legend>{c.channels}</legend>{noticeChannels.map(k => <label key={k}><input type="checkbox" checked={draft.channels.includes(k)}
      onChange={e => set({ channels: noticeChannels.filter(o => o === k ? e.target.checked : draft.channels.includes(o)) })}/> {word(c, 'ch_' + k)}</label>)}
      {rules.emailState === 'NOT_CONFIGURED' && <p className="vessel-registry__hint">{c.emailNotConfigured}</p>}</fieldset>
    {choice('mandatory', c.mandatory, c.mandatoryHint)}
    {choice('active', c.active, c.activeHint)}
    {/* PO6-D form action standard: Cancel · Save at the bottom right, fixed to the window. The saved version still waits for another person's approval (the note says so). */}
    <FormActionBar language={language} onCancel={onCancel} busy={busy} note={c.saveForApproval}/>
  </form>
}

function RuleRecord({ c, data, row, csrf, go, back, note, onDecided, reload }: { c: DueNoticeCopy; data: DueRules; row: DueRule; csrf: string | null; go: (href: string) => void; back: ReactNode; note: string | null; onDecided: (note: string) => void; reload: () => void }) {
  const [language] = useAppLanguage(), pt = usePatternText(language), x = row.content
  const [reason, setReason] = useState(''), [reasonError, setReasonError] = useState(false), [busy, setBusy] = useState(false), [failure, setFailure] = useState<string | null>(null)
  const command = useCommandKey()
  const decide = async (decision: 'APPROVE' | 'WITHDRAW') => {
    if (reason.trim().length < 10) { setReasonError(true); return }
    if (!csrf) return
    const body = { expectedVersion: row.version, contentHash: row.hash, decision, reason: reason.trim() }
    setBusy(true); setFailure(null)
    // An approval also ends the earlier version, so every version is read again.
    try { await dueNoticeApi.decide(row.id, body, csrf, command.keyFor(JSON.stringify(body)), new AbortController().signal); command.done(); onDecided(decision === 'APPROVE' ? c.approvedNote : c.withdrawnNote) }
    catch (error) { setFailure(dueNoticeFailure(c, asApiError(error))); setBusy(false) }
  }
  const refused = editRefusal(c, data, row), versions = data.items.filter(r => r.ruleKey === row.ruleKey && r.id !== row.id)
  // Why the approval is closed: no right, something is missing, or this person wrote the draft.
  const approveReason = !data.canApprove ? c.cannotApprove : row.missing.length ? fill(c.incomplete, { list: row.missing.map(m => word(c, 'mi_' + m)).join(', ') }) : row.canApprove ? null : c.ownDraft
  const fact = (label: string, value: ReactNode) => <><dt>{label}</dt><dd>{value}</dd></>
  return <>
    <EnterprisePageHeader eyebrow={c.eyebrow} title={ruleName(c, row)} description={<span>{stateBadge(c, row)} · {c.revision} {row.revision}</span>}
      actions={<Button variant="outline" disabled={refused !== null} aria-describedby={refused ? 'dn-edit-refused' : undefined} onClick={() => go(`${base}/${row.id}/edit`)}>{pt('entity.command.edit')}</Button>}/>
    {back}
    {refused && <p id="dn-edit-refused" className="vessel-registry__hint">{refused}</p>}
    <ServerState c={c} data={data}/>
    {row.unreadable && <p role="alert" data-state="unreadable">{c.unreadableRule}</p>}
    {row.provenance === 'SyntheticUnverified' && <p role="note">{c.fictional}</p>}
    {note && <p role="status">{note}</p>}
    {failure && <div role="alert"><p>{failure}</p><Button size="sm" variant="outline" onClick={reload}>{pt('entity.retry')}</Button></div>}
    <section className="vessel-registry__section"><dl className="vessel-registry__facts">
      {fact(c.source, x.source ? word(c, 'src_' + x.source) : c.notAnswered)}
      {fact(c.timing, timing(c, x))}
      {fact(c.tellOverdue, answer(c, x.notifyOverdue))}
      {fact(c.recipient, x.recipientRole ? roleName(c, x.recipientRole) : c.notAnswered)}
      {fact(c.escalation, escalation(c, x))}
      {fact(c.channels, channelNames(c, x))}
      {fact(c.mandatory, answer(c, x.mandatory))}
      {fact(c.active, answer(c, x.active))}
      {fact(c.writtenBy, <>{row.actorId ? <PersonRef id={row.actorId} locale={language}/> : '—'} · {when(row.savedAt)}</>)}
      {row.approvedAt && fact(c.approvedBy, <><PersonRef id={row.approvedBy} locale={language}/> · {when(row.approvedAt)} · <bdi>{row.approvalReason}</bdi></>)}
      {row.endedAt && fact(c.ended, <>{when(row.endedAt)} · <bdi>{row.endReason}</bdi></>)}
    </dl></section>
    {(row.state === 'DRAFT' || row.canWithdraw) && <section className="vessel-registry__section classification-form" aria-label={c.decision}><h2>{c.decision}</h2>
      {row.state === 'DRAFT' && approveReason && <p id="dn-approve-refused" data-state="approve-refused">{approveReason}</p>}
      {data.canApprove && <><div className="classification-form__field"><label htmlFor="dn-reason">{c.reason}</label>
        <textarea id="dn-reason" value={reason} maxLength={1000} aria-invalid={reasonError || undefined} aria-describedby="dn-reason-hint" onChange={e => { setReason(e.target.value); setReasonError(false) }}/>
        <p id="dn-reason-hint" role={reasonError ? 'alert' : undefined} className="vessel-registry__hint">{c.reasonHint}</p></div>
        <div className="vessel-registry__actions">
          {row.state === 'DRAFT' && <Button disabled={busy || !row.canApprove} aria-describedby={approveReason ? 'dn-approve-refused' : undefined} onClick={() => void decide('APPROVE')}>{c.approve}</Button>}
          <Button variant="outline" disabled={busy || !row.canWithdraw} onClick={() => void decide('WITHDRAW')}>{c.withdraw}</Button>
        </div></>}
    </section>}
    {versions.length > 0 && <section className="vessel-registry__section"><h2>{c.history}</h2><ul>{versions.map(r => <li key={r.id}>
      <a href={`${base}/${r.id}`} onClick={e => { e.preventDefault(); go(`${base}/${r.id}`) }}>{c.revision} {r.revision}</a> {stateBadge(c, r)} · {when(r.savedAt)}</li>)}</ul></section>}
  </>
}
