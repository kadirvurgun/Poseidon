import { Fragment, useEffect, useState, type ReactNode } from 'react'
import { isSystemActor } from './hr-api'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { Badge, type BadgeTone } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { FormErrorSummary } from '../components/a11y/FormErrorSummary'
import { DefinitionPanel, FieldError, fixFieldsText, invalidProps, patternText, useFormAttempt, RecordFormActions, RecordFormSection, type FieldSize, type GridColumn } from '../components/patterns'
import { ListGrid, occurring } from './ListGrid'
import { formHref } from './form-target'
import { EnterpriseActions, EnterpriseField, EnterpriseFormGrid, EnterprisePageHeader } from './EnterprisePatterns'
import { EnterpriseChrome } from './EnterpriseChrome'
import { ApiError, request, session as readSession, type Session } from './api'
import { isGuid } from './identifiers'
import { usePageRoute, useOffline } from './follow-up-view'
import { Facts, showDay, showInstant } from './ideas-risk-view'
import { appealOutcomes, catalogKinds, evidenceTypes, modes, privacyModes, rewardApi, stockModes, type Appeal, type Award, type Criterion, type Definition, type LedgerEntry,
  type Nomination, type Program, type RewardWorkspace as Workspace } from './reward-api'
import './ideas-risk.css'
import './hr-talent.css'
import './reward.css'
import { usePersonLabels } from './person-directory'
import { AboutNote } from '../components/patterns/AboutNote'

// REWARD-INCENTIVE-20261207 (PO UAT reward-and-incentive; 57.01 Rev3 §6 RW-S01..S07). The server decides who sees and who may act
// (allowedActions); this page shows its answer. Points are not money, nothing here moves money, there is no ranking, an AI suggestion
// does not exist, and nothing on this page feeds a hiring, firing, promotion, discipline or health decision.
export const rewardCopy = localizedCopy('Reward_tsx_copy')
export type RewardCopy = (typeof rewardCopy)[Locale]
const word = (t: RewardCopy, prefix: string, code: string | null | undefined) => code == null ? t.notRecorded : (t as Record<string, string>)[prefix + code] ?? t.unknownValue

export const rewardTabs = ['programs', 'catalog', 'reviews', 'ledger', 'awards', 'appeals'] as const
export type RewardTab = typeof rewardTabs[number]
type Route = { tab: RewardTab; id: string | null; invalid: boolean }
export function readRewardRoute(location: { pathname: string; search: string }): Route {
  const params = new URLSearchParams(location.search), tab = params.get('tab') ?? 'programs', id = params.get('id')?.toLowerCase() ?? null
  const invalid = !/^\/app\/reward-and-incentive\/?$/.test(location.pathname) || [...params.keys()].some(k => !['tab', 'id'].includes(k) || params.getAll(k).length > 1) ||
    !(rewardTabs as readonly string[]).includes(tab) || id !== null && !isGuid(id)
  return invalid ? { tab: 'programs', id: null, invalid } : { tab: tab as RewardTab, id, invalid }
}
const inside = /^\/app\/reward-and-incentive(?:\/|$|\?)/
export const rewardHref = (tab: RewardTab, id?: string | null) => `/app/reward-and-incentive?tab=${tab}${id ? `&id=${id}` : ''}`

const tones: Readonly<Record<string, BadgeTone>> = {
  DRAFT: 'neutral', IN_REVIEW: 'info', RETURNED: 'warning', PUBLISHED: 'success', CLOSED: 'neutral', RETIRED: 'neutral', APPROVED: 'success', REJECTED: 'danger', WITHDRAWN: 'neutral',
  OPEN: 'info', DECIDED: 'success', SUPERSEDED: 'neutral', UNASSIGNED: 'unknown', ASSIGNED: 'info', BLOCKED: 'warning', COMPLETED: 'neutral', UNVERIFIED: 'unknown', VERIFIED: 'success',
  NONE: 'neutral', REVIEW_REQUIRED: 'warning', RESOLVED_DISTINCT: 'neutral', CREDIT: 'success', REVERSAL: 'warning', ADJUSTMENT: 'info', REQUESTED: 'info', RESERVED: 'warning',
  DISPATCH_PENDING: 'warning', DELIVERED: 'success', CANCELLED: 'neutral', UPHELD: 'neutral', OVERTURNED: 'warning', REASSESS: 'warning', RECOGNITION_ONLY: 'neutral', POINTS: 'info',
  CONTROLLED_AWARD: 'info', NON_MONETARY: 'neutral', MONETARY: 'warning',
}
function Status({ t, prefix = 'st_', code }: { t: RewardCopy; prefix?: string; code: string }) {
  return <Badge tone={tones[code] ?? 'unknown'} data-state={code}>{word(t, prefix, code)}</Badge>
}
// UNKNOWN is never shown as a number or in green.
function Points({ t, value }: { t: RewardCopy; value: number | null }) {
  return value === null ? <Badge tone="unknown" data-state="UNKNOWN">{t.unknownScore}</Badge> : <span className="rw-number">{format(value)}</span>
}
const format = (value: number) => value.toLocaleString(undefined, { maximumFractionDigits: 2 })
const money = (value: number, currency: string) => `${format(value)} ${currency}`
const orNull = (v: string) => v.trim() === '' ? null : v.trim()
const decimal = (v: string) => { const n = Number(v.replace(',', '.')); return v.trim() === '' || !Number.isFinite(n) ? null : n }

// One command keeps one Idempotency-Key and body until its outcome is known; an unknown outcome is retried as the same command.
type Frozen = { method: 'POST' | 'PUT'; path: string; key: string; body: string }
type Issue = { kind: 'offline' | 'conflict' | 'refused' | null; code: string | null }
function useRewardCommand(csrf: string | null | undefined, onSaved: () => void) {
  const [busy, setBusy] = useState(false), [issue, setIssue] = useState<Issue>({ kind: null, code: null }), [pending, setPending] = useState<Frozen | null>(null)
  const execute = async (frozen: Frozen) => {
    if (!csrf) return
    setBusy(true); setPending(frozen); setIssue({ kind: null, code: null })
    try {
      await request<unknown>(frozen.path, new AbortController().signal, { method: frozen.method, headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': frozen.key }, body: frozen.body })
      setPending(null); onSaved()
    } catch (error) {
      const status = error instanceof ApiError ? error.status : 0, code = error instanceof ApiError ? error.code ?? null : null
      const kind = status === 0 || status >= 500 && status !== 502 ? 'offline' : status === 409 && code === 'version_conflict' ? 'conflict' : 'refused'
      setIssue({ kind, code }); if (kind !== 'offline') setPending(null)
    } finally { setBusy(false) }
  }
  return { busy, issue, pending: issue.kind === 'offline' ? pending : null, retry: () => { if (pending) void execute(pending) }, clear: () => { setPending(null); setIssue({ kind: null, code: null }) },
    send: (method: 'POST' | 'PUT', path: string, body: Record<string, unknown>) => void execute({ method, path, key: crypto.randomUUID(), body: JSON.stringify(body) }) }
}
type Commander = ReturnType<typeof useRewardCommand>
type Send = Commander['send']

const refusals: readonly string[] = ['version_conflict', 'rw_review_conflict', 'rw_score_out_of_range', 'rw_score_unknown', 'rw_score_invalid', 'rw_score_evidence_missing', 'rw_evidence_unverified',
  'rw_duplicate_review', 'rw_budget_exceeded', 'rw_stock_exhausted', 'rw_reversal_limit', 'rw_currency_mismatch', 'rw_mode_not_allowed', 'rw_catalog_not_effective', 'rw_rubric_not_effective',
  'rw_monetary_policy_unverified', 'rw_fulfillment_adapter_not_registered', 'rw_working_revision_exists', 'rw_settings_locked', 'rw_criteria_from_rubric', 'rw_appeal_open',
  'rw_late_reason_required', 'rw_review_exists', 'rw_nomination_not_in_review', 'duplicate_code', 'validation_failed', 'person_unavailable', 'invalid_state', 'permission_denied', 'resource_not_found']
function CommandState({ t, command, offline, onReload }: { t: RewardCopy; command: Commander; offline: boolean; onReload: () => void }) {
  if (offline) return null
  if (command.busy) return <StateMessage kind="loading" title={t.saving}/>
  const { kind, code } = command.issue
  if (kind === null) return null
  if (kind === 'offline') return <StateMessage kind="warning" title={t.sendUnknown} actions={<Button onClick={command.retry}>{t.retry}</Button>}>{t.sendUnknownText}</StateMessage>
  return <StateMessage kind={kind === 'conflict' ? 'warning' : 'error'} title={kind === 'conflict' ? t.conflict : t.refused} supportCode={code ?? undefined}
    actions={kind === 'conflict' ? <Button variant="outline" onClick={onReload}>{t.reload}</Button> : undefined}>
    {code !== null && refusals.includes(code) ? (t as Record<string, string>)['refused_' + code] : t.refusedText}</StateMessage>
}
function ReadState({ t, failed, onRetry }: { t: RewardCopy; failed: ApiError | null; onRetry: () => void }) {
  if (!failed) return <StateMessage kind="loading" title={t.loading}/>
  if (failed.status === 403) return <StateMessage kind="denied" title={t.denied}>{t.deniedText}</StateMessage>
  if (failed.status === 0) return <StateMessage kind="offline" title={t.offline} actions={<Button variant="outline" onClick={onRetry}>{t.retry}</Button>}>{t.offlineText}</StateMessage>
  return <StateMessage kind="error" title={t.readFailed} supportCode={failed.code} actions={<Button variant="outline" onClick={onRetry}>{t.retry}</Button>}>{t.readFailedText}</StateMessage>
}

// DESIGN-06: the fields of one step in the shared columns; a panel beside the grid is narrow and shows one or two of them.
const Fields = ({ children }: { children: ReactNode }) => <div className="form-sheet"><EnterpriseFormGrid columns>{children}</EnterpriseFormGrid></div>
function Input({ id, label, value, onChange, type = 'text', required = false, error, size = type === 'text' ? 'medium' : 'short' }: { size?: FieldSize; error?: string | null; id: string; label: string; value: string; onChange: (v: string) => void; type?: string; required?: boolean }) {
  return <EnterpriseField size={size} required={required} label={label} htmlFor={id}><input id={id} type={type} value={value} required={required} {...invalidProps(error, `${id}-error`)} onChange={e => onChange(e.target.value)}/><FieldError id={`${id}-error`} message={error}/></EnterpriseField>
}
function Choice({ id, label, value, onChange, options }: { id: string; label: string; value: string; onChange: (v: string) => void; options: readonly (readonly [string, string])[] }) {
  return <EnterpriseField label={label} htmlFor={id}><select id={id} value={value} onChange={e => onChange(e.target.value)}>{options.map(([v, l]) => <option key={v} value={v}>{l}</option>)}</select></EnterpriseField>
}
function Reason({ t, id, value, onChange }: { t: RewardCopy; id: string; value: string; onChange: (v: string) => void }) {
  return <Fields><EnterpriseField size="full" label={t.reason} htmlFor={id}><textarea id={id} rows={2} value={value} onChange={e => onChange(e.target.value)} aria-describedby={id + '-hint'}/>
    <small id={id + '-hint'}>{t.reasonHint}</small></EnterpriseField></Fields>
}
const reasonOk = (v: string) => v.trim().length >= 10
type Ctx = { t: RewardCopy; language: Locale; data: Workspace; me: string | null; name: (id: string) => string; busy: boolean; send: Send; go: (href: string) => void; selected: string | null }
const who = (c: Ctx, id: string | null) => id === null ? c.t.notRecorded : isSystemActor(id) ? c.t.systemActor : id === c.me ? c.t.you : c.name(id)
const stateOf = <T extends { state: string }>({ t }: Ctx, rows: readonly T[]): GridColumn<T> => ({ key: 'state', header: t.state, value: x => x.state, cell: x => <Status t={t} code={x.state}/>, sortable: true, filter: occurring(rows, x => x.state, v => word(t, 'st_', v)) })
const peopleOptions = (c: Ctx, exclude: readonly (string | null)[]) => [['', c.t.choose] as const, ...c.data.people.filter(p => !exclude.includes(p.id) && p.id !== c.me)
  .map(p => [p.id, `${c.name(p.id)}${p.roles.length ? ` · ${p.roles.join(', ')}` : ''}`] as const)]
function History({ c, items }: { c: Ctx; items: { revision: number; action: string; state: string; reason: string | null; actorId: string; at: string }[] }) {
  if (items.length === 0) return null
  return <><h3>{c.t.history}</h3><ol className="ir-history">{items.map(h => <li key={h.revision}><strong>{word(c.t, 'act_', h.action)}</strong> · {word(c.t, 'st_', h.state)} · {who(c, h.actorId)} · {showInstant(c.language, h.at)}
    {h.reason && <> · {h.reason}</>}</li>)}</ol></>
}

// ---- Programs (RW-S01) ---------------------------------------------------------------------------------------------------------
function Programs(c: Ctx) {
  const { t, data } = c, chosen = data.programs.find(p => p.id === c.selected) ?? null
  return <section aria-label={t.tab_programs}>
    <p className="ir-note">{t.programsNote} <Button variant="link" onClick={() => c.go('/app/recognition-review')}>{t.openRecognition}</Button></p>
    <ListGrid id="reward-programs" label={t.tab_programs} language={c.language} rows={data.programs} rowKey={p => p.id} rowLabel={p => p.code} activeKey={chosen?.id ?? null} emptyText={<>{t.noPrograms} {t.noProgramsText}</>} onOpen={p => c.go(rewardHref('programs', p.id))} openOnClick
      columns={[{ key: 'code', header: t.code, value: p => p.code, sortable: true }, { key: 'name', header: t.name, value: p => p.name ?? t.notRecorded, sortable: true }, stateOf(c, data.programs),
        { key: 'mode', header: t.mode, value: p => p.mode, text: p => word(t, 'mode_', p.mode), cell: p => <Status t={t} prefix="mode_" code={p.mode}/> }, { key: 'rubric', header: t.rubric, value: p => p.settings?.rubricCode ?? (p.mode === 'RECOGNITION_ONLY' ? t.notNeeded : t.notRecorded) },
        { key: 'budget', header: t.budget, value: p => p.budget ? `${money(p.budget.available, p.budget.currency)} / ${money(p.budget.amount, p.budget.currency)}` : t.noBudget }]}
      commands={[{ key: 'edit', kind: 'edit', hidden: p => !p.allowedActions.includes('editSettings'), run: ([p]) => c.go(formHref(rewardHref('programs', p.id), 'rw-mode')) }]}
      panel={chosen && <ProgramSide key={`${chosen.id}:${chosen.settings?.version ?? 0}`} c={c} program={chosen}/>}/>
  </section>
}
function ProgramSide({ c, program }: { c: Ctx; program: Program }) {
  const { t } = c, s = program.settings
  const [mode, setMode] = useState<string>(s?.mode ?? 'RECOGNITION_ONLY'), [privacy, setPrivacy] = useState<string>(s?.privacyMode ?? 'PRIVATE'), [rubric, setRubric] = useState(s?.rubricRevisionId ?? '')
  const [budgetRef, setBudgetRef] = useState(s?.budgetRef ?? ''), [amount, setAmount] = useState(s?.budgetAmount?.toString() ?? ''), [currency, setCurrency] = useState(s?.currency ?? '')
  const [max, setMax] = useState(String(s?.maxPointsPerDecision ?? 100)), [days, setDays] = useState(String(s?.appealDays ?? 30))
  const award = mode === 'CONTROLLED_AWARD', ro = mode === 'RECOGNITION_ONLY'
  const save = () => c.send('PUT', `reward-programs/${program.id}/settings`, { expectedVersion: s?.version ?? 0, mode, privacyMode: privacy, rubricRevisionId: ro ? null : orNull(rubric),
    budgetRef: award ? orNull(budgetRef) : null, budgetAmount: award ? decimal(amount) : null, currency: award ? orNull(currency)?.toUpperCase() ?? null : null,
    maxPointsPerDecision: decimal(max), appealDays: decimal(days) })
  const published = c.data.rubrics.filter(r => r.state === 'PUBLISHED')
  return <DefinitionPanel title={<>{program.code}{program.name ? ` · ${program.name}` : ''}</>} eyebrow={t.tab_programs} language={c.language} onClose={() => c.go(rewardHref('programs'))}>
    <p><Status t={t} code={program.state}/> <Status t={t} prefix="mode_" code={program.mode}/></p>
    <Facts rows={[[t.period, `${showDay(c.language, program.periodStart) ?? t.notRecorded} – ${showDay(c.language, program.periodEnd) ?? t.notRecorded}`], [t.privacy, word(t, 'privacy_', program.privacyMode)],
      [t.maxPoints, s ? format(s.maxPointsPerDecision) : null], [t.appealDays, s ? String(s.appealDays) : null],
      [t.budget, program.budget ? `${money(program.budget.amount, program.budget.currency)} · ${t.reserved} ${format(program.budget.reserved)} · ${t.committed} ${format(program.budget.committed)}` : null]]}/>
    {program.missing.length > 0 && <StateMessage kind="warning" title={t.missing}>{program.missing.map(m => word(t, 'missing_', m)).join(' · ')}</StateMessage>}
    {program.allowedActions.includes('editSettings') ? <form aria-label={t.editSettings} onSubmit={e => { e.preventDefault(); save() }}>
      <Fields>
        <Choice id="rw-mode" label={t.mode} value={mode} onChange={setMode} options={modes.map(m => [m, word(t, 'mode_', m)] as const)}/>
        <Choice id="rw-privacy" label={t.privacy} value={privacy} onChange={setPrivacy} options={privacyModes.map(m => [m, word(t, 'privacy_', m)] as const)}/>
        {!ro && <Choice id="rw-rubric" label={t.rubric} value={rubric} onChange={setRubric} options={[['', t.choose], ...published.map(r => [r.id, `${r.code} r${r.revisionNo}`] as const)]}/>}
        {award && <><Input id="rw-budget-ref" label={t.budgetRef} value={budgetRef} onChange={setBudgetRef}/><Input id="rw-budget-amount" label={t.budgetAmount} value={amount} onChange={setAmount} type="number"/>
          <Input id="rw-currency" label={t.currency} value={currency} onChange={setCurrency}/></>}
        <Input id="rw-max" label={t.maxPoints} value={max} onChange={setMax} type="number"/><Input id="rw-days" label={t.appealDays} value={days} onChange={setDays} type="number"/>
      </Fields>
      {!ro && <p className="ir-note">{t.rubricReplacesCriteria}</p>}
      <EnterpriseActions><Button type="submit" disabled={c.busy}>{t.save}</Button></EnterpriseActions>
    </form> : <p className="ir-note">{t.settingsLocked}</p>}
  </DefinitionPanel>
}

// ---- Rubrics and catalog (RW-S02 / §17) -----------------------------------------------------------------------------------------
type CriterionRow = { criterionId: string; label: string; description: string; minScore: string; maxScore: string; weight: string; requiredEvidenceType: string }
const blankCriterion: CriterionRow = { criterionId: '', label: '', description: '', minScore: '0', maxScore: '5', weight: '', requiredEvidenceType: 'RECORD' }
const toRow = (x: Criterion | null): CriterionRow => x === null ? blankCriterion : { ...x, minScore: String(x.minScore), maxScore: String(x.maxScore), weight: String(x.weight) }
function Catalog(c: Ctx) {
  const { t, data } = c, [creating, setCreating] = useState<'RUBRIC' | 'CATALOG' | null>(null), [editing, setEditing] = useState<string | null>(null)
  // A submitted, published or retired revision is locked; a published one is changed by a new revision.
  const table = (kind: 'RUBRIC' | 'CATALOG', rows: Definition[], label: string, id: string, newLabel: string) => {
    const chosen = rows.find(d => d.id === c.selected)
    return <ListGrid id={id} label={label} language={c.language} rows={rows} rowKey={d => d.id} rowLabel={d => `${d.code} r${d.revisionNo}`} activeKey={chosen?.id ?? null} emptyText={t.noDefinitions} openOnClick
      onOpen={d => { setCreating(null); setEditing(null); c.go(rewardHref('catalog', d.id)) }} create={data.capabilities.manage && { label: newLabel, blocked: c.busy ? t.saving : null, run: () => setCreating(kind) }}
      columns={[{ key: 'code', header: t.code, value: d => d.code, sortable: true }, { key: 'revision', header: t.revision, value: d => d.revisionNo, cell: d => `r${d.revisionNo}`, sortable: true }, { key: 'name', header: t.name, value: d => d.rubric?.name || d.catalog?.name || t.notRecorded, sortable: true },
        stateOf(c, rows), { key: 'problems', header: t.problems, value: d => d.problems.length, cell: d => d.problems.length === 0 ? t.none : <Badge tone="warning">{d.problems.length}</Badge>, sortable: true }]}
      commands={[{ key: 'edit', kind: 'edit', hidden: d => !d.allowedActions.includes('edit'), run: ([d]) => { setCreating(null); setEditing(d.id); c.go(rewardHref('catalog', d.id)) } },
        ...(['revise', 'retire'] as const).map(a => ({ key: a, kind: a === 'retire' ? 'retire' as const : 'custom' as const, selection: 'one' as const, label: word(t, 'act_', a), hidden: (d: Definition) => !d.allowedActions.includes(a),
          run: ([d]: readonly Definition[]) => { setCreating(null); setEditing(null); c.go(formHref(rewardHref('catalog', d.id), 'rw-def-reason')) } }))]}
      panel={creating === kind ? <DefinitionPanel key="new" title={newLabel} eyebrow={label} language={c.language} onClose={() => setCreating(null)}><DefinitionForm c={c} kind={kind} record={null} onDone={() => setCreating(null)}/></DefinitionPanel>
        : chosen ? <DefinitionSide key={`${chosen.id}:${chosen.version}`} c={c} item={chosen} editing={editing === chosen.id} setEditing={on => setEditing(on ? chosen.id : null)}/> : null}/>
  }
  return <section aria-label={t.tab_catalog}>
    <h2>{t.rubrics}</h2>{table('RUBRIC', data.rubrics, t.rubrics, 'reward-rubrics', t.newRubric)}
    <p className="ir-note">{t.rubricRules}</p>
    <h2>{t.catalogItems}</h2>{table('CATALOG', data.catalog, t.catalogItems, 'reward-catalog', t.newCatalog)}
  </section>
}
function DefinitionForm({ c, kind, record, onDone }: { c: Ctx; kind: 'RUBRIC' | 'CATALOG'; record: Definition | null; onDone: () => void }) {
  const { t } = c, path = kind === 'RUBRIC' ? 'reward-rubrics' : 'reward-catalog-items'
  const [code, setCode] = useState(''), [name, setName] = useState(record?.rubric?.name ?? record?.catalog?.name ?? '')
  const [rows, setRows] = useState<CriterionRow[]>(record?.rubric ? record.rubric.criteria.map(toRow) : [blankCriterion])
  const k = record?.catalog, [itemKind, setItemKind] = useState<string>(k?.kind ?? 'NON_MONETARY'), [unit, setUnit] = useState(k ? String(k.unitValue) : '0'), [currency, setCurrency] = useState(k?.currency ?? '')
  const [stockMode, setStockMode] = useState<string>(k?.stockMode ?? 'UNLIMITED'), [quantity, setQuantity] = useState(k?.stockQuantity?.toString() ?? ''), [policy, setPolicy] = useState(k?.policyRef ?? '')
  const edit = (i: number, field: keyof CriterionRow, value: string) => setRows(r => r.map((x, j) => j === i ? { ...x, [field]: value } : x))
  const content = kind === 'RUBRIC'
    ? { rubric: { name, criteria: rows.map(r => ({ criterionId: r.criterionId.trim().toUpperCase(), label: r.label, description: r.description, minScore: decimal(r.minScore) ?? 0, maxScore: decimal(r.maxScore) ?? 0,
        weight: decimal(r.weight) ?? 0, requiredEvidenceType: r.requiredEvidenceType })) }, catalog: null }
    : { rubric: null, catalog: { name, kind: itemKind, unitValue: decimal(unit) ?? 0, currency: currency.trim().toUpperCase(), stockMode, stockQuantity: stockMode === 'FINITE' ? decimal(quantity) : null, policyRef: orNull(policy) } }
  // Incomplete drafts are saved (POL-DEFAULT-01); the server lists what blocks submission.
  const check = useFormAttempt(!record && code.trim() === '' ? [{ fieldId: 'rw-def-code', label: t.code, message: patternText('field.required') }] : [])
  const submit = () => { if (record) c.send('PUT', `${path}/${record.id}/draft`, { expectedVersion: record.version, ...content }); else c.send('POST', path, { code: code.trim().toUpperCase(), ...content }); onDone() }
  return <form className="form-sheet" aria-label={kind === 'RUBRIC' ? t.newRubric : t.newCatalog} noValidate onSubmit={e => { e.preventDefault(); if (check.pass()) submit() }}>
    <FormErrorSummary title={fixFieldsText(patternText, check.shown.length)} errors={check.shown} attempt={check.attempt}/>
    <EnterpriseFormGrid columns>
      {!record && <Input id="rw-def-code" label={t.code} value={code} onChange={setCode} required error={check.of('rw-def-code')}/>}
      <Input id="rw-def-name" label={t.name} value={name} onChange={setName}/>
      {kind === 'CATALOG' && <>
        <Choice id="rw-def-kind" label={t.itemKind} value={itemKind} onChange={setItemKind} options={catalogKinds.map(x => [x, word(t, 'mode_', x)] as const)}/>
        <Input id="rw-def-unit" label={t.unitValue} value={unit} onChange={setUnit} type="number"/><Input id="rw-def-currency" label={t.currency} value={currency} onChange={setCurrency}/>
        <Choice id="rw-def-stock" label={t.stockMode} value={stockMode} onChange={setStockMode} options={stockModes.map(x => [x, word(t, 'stock_', x)] as const)}/>
        {stockMode === 'FINITE' && <Input id="rw-def-qty" label={t.stockQuantity} value={quantity} onChange={setQuantity} type="number"/>}
        <Input id="rw-def-policy" label={t.policyRef} value={policy} onChange={setPolicy}/></>}
    </EnterpriseFormGrid>
    {kind === 'CATALOG' && itemKind === 'MONETARY' && <StateMessage kind="info" title={t.monetaryClosed}>{t.monetaryClosedText}</StateMessage>}
    {kind === 'RUBRIC' && <RecordFormSection fieldset columns="rows" title={t.criteria}>
      {rows.map((r, i) => <div key={i} className="form-row" role="group" aria-label={`${t.criterionLabel} ${i + 1}`}><div className="form-grid">
        <Input id={`rw-c-${i}-id`} label={t.criterionId} value={r.criterionId} onChange={v => edit(i, 'criterionId', v)}/>
        <Input id={`rw-c-${i}-label`} label={t.criterionLabel} value={r.label} size="full" onChange={v => edit(i, 'label', v)}/>
        <Input id={`rw-c-${i}-desc`} label={t.description} value={r.description} size="full" onChange={v => edit(i, 'description', v)}/>
        <Input id={`rw-c-${i}-min`} label={t.minScore} value={r.minScore} onChange={v => edit(i, 'minScore', v)} type="number"/>
        <Input id={`rw-c-${i}-max`} label={t.maxScore} value={r.maxScore} onChange={v => edit(i, 'maxScore', v)} type="number"/>
        <Input id={`rw-c-${i}-weight`} label={t.weight} value={r.weight} onChange={v => edit(i, 'weight', v)} type="number"/>
        <Choice id={`rw-c-${i}-ev`} label={t.evidenceType} value={r.requiredEvidenceType} onChange={v => edit(i, 'requiredEvidenceType', v)} options={evidenceTypes.map(x => [x, word(t, 'ev_', x)] as const)}/>
      </div></div>)}
      <EnterpriseActions align="start">
        <Button type="button" size="sm" variant="outline" onClick={() => setRows(r => [...r, blankCriterion])} disabled={rows.length >= 20}>{t.addCriterion}</Button>
        <Button type="button" size="sm" variant="outline" onClick={() => setRows(r => r.slice(0, -1))} disabled={rows.length <= 1}>{t.removeCriterion}</Button></EnterpriseActions>
      <p className="ir-note">{t.rubricRules}</p></RecordFormSection>}
    <RecordFormActions start={<Button type="button" variant="outline" onClick={onDone}>{t.cancel}</Button>} submit={<Button type="submit" disabled={c.busy}>{t.saveDraft}</Button>}/>
  </form>
}
function DefinitionSide({ c, item, editing, setEditing }: { c: Ctx; item: Definition; editing: boolean; setEditing: (on: boolean) => void }) {
  const { t } = c, [reason, setReason] = useState(''), path = item.kind === 'RUBRIC' ? 'reward-rubrics' : 'reward-catalog-items'
  const step = (action: string) => c.send('POST', `${path}/${item.id}/commands/${action}`, { expectedVersion: item.version, reason: action === 'submit' ? null : orNull(reason) })
  const acts = item.allowedActions.filter(a => a !== 'edit'), needsReason = (a: string) => a !== 'submit'
  return <DefinitionPanel title={<>{item.code} · r{item.revisionNo}</>} eyebrow={t.tab_catalog} language={c.language} onClose={() => c.go(rewardHref('catalog'))}>
    <p><Status t={t} code={item.state}/></p>
    {item.rubric && <table className="ir-table"><caption>{item.rubric.name || t.notRecorded}</caption><thead><tr><th scope="col">{t.criterionLabel}</th><th scope="col">{t.scoreRange}</th><th scope="col">{t.weight}</th><th scope="col">{t.evidenceType}</th></tr></thead>
      <tbody>{item.rubric.criteria.map((x, i) => x && <tr key={i}><td>{x.label || x.criterionId}</td><td>{x.minScore}–{x.maxScore}</td><td>{x.weight}</td><td>{word(t, 'ev_', x.requiredEvidenceType)}</td></tr>)}</tbody></table>}
    {item.catalog && <Facts rows={[[t.itemKind, word(t, 'mode_', item.catalog.kind)], [t.unitValue, money(item.catalog.unitValue, item.catalog.currency)], [t.stockMode, word(t, 'stock_', item.catalog.stockMode)],
      [t.stock, item.stock ? `${t.available} ${item.stock.available} / ${item.stock.quantity} · ${t.reserved} ${item.stock.reserved} · ${t.committed} ${item.stock.committed}` : null], [t.policyRef, item.catalog.policyRef]]}/>}
    {item.problems.length > 0 && <StateMessage kind="warning" title={t.problems}>{[...new Set(item.problems.map(p => word(t, 'problem_', p.split('.').pop()!.replace(/\[\d+\]$/, ''))))].join(' · ')}</StateMessage>}
    {item.state === 'IN_REVIEW' && !item.allowedActions.includes('approve') && c.data.capabilities.publish && <p className="ir-note">{t.authorCannotApprove}</p>}
    {editing ? <DefinitionForm c={c} kind={item.kind} record={item} onDone={() => setEditing(false)}/> : <>
      {acts.some(needsReason) && <Reason t={t} id="rw-def-reason" value={reason} onChange={setReason}/>}
      <EnterpriseActions align="start">
        {item.allowedActions.includes('edit') && <Button variant="outline" onClick={() => setEditing(true)} disabled={c.busy}>{t.edit}</Button>}
        {acts.map(a => <Button key={a} variant={a === 'approve' ? 'default' : 'outline'} onClick={() => step(a)} disabled={c.busy || needsReason(a) && !reasonOk(reason)}>{word(t, 'act_', a)}</Button>)}
      </EnterpriseActions></>}
    <History c={c} items={item.history}/>
  </DefinitionPanel>
}

// ---- Nominations and reviews (RW-S03 / RW-S04) ---------------------------------------------------------------------------------
function Reviews(c: Ctx) {
  const { t, data } = c, chosen = data.nominations.find(n => n.id === c.selected) ?? null
  return <section aria-label={t.tab_reviews}>
    {/* Nominations are written on the recognition page; a decided review is viewed only. */}
    <ListGrid id="reward-nominations" label={t.tab_reviews} language={c.language} rows={data.nominations} rowKey={n => n.id} rowLabel={n => n.title ?? t.untitled} activeKey={chosen?.id ?? null} emptyText={<>{t.noNominations} {t.noNominationsText}</>} onOpen={n => c.go(rewardHref('reviews', n.id))} openOnClick
      columns={[{ key: 'title', header: t.titleField, value: n => n.title ?? t.untitled, sortable: true }, { key: 'program', header: t.program, value: n => n.programCode, sortable: true }, stateOf(c, data.nominations),
        { key: 'review', header: t.review, value: n => n.review?.state ?? null, text: n => n.review ? word(t, 'st_', n.review.assignmentState === 'BLOCKED' ? 'BLOCKED' : n.review.state) : n.mode === 'RECOGNITION_ONLY' ? t.recognitionOnly : t.noReview, cell: n => n.review ? <Status t={t} code={n.review.assignmentState === 'BLOCKED' ? 'BLOCKED' : n.review.state}/> : n.mode === 'RECOGNITION_ONLY' ? t.recognitionOnly : t.noReview },
        { key: 'evidence', header: t.evidence, value: n => n.review?.evidenceState ?? null, text: n => n.review ? word(t, 'st_', n.review.evidenceState) : t.notRecorded, cell: n => n.review ? <Status t={t} code={n.review.evidenceState}/> : t.notRecorded },
        { key: 'points', header: t.points, value: n => n.review?.computedPoints ?? null, cell: n => n.review ? <Points t={t} value={n.review.computedPoints}/> : t.notRecorded, align: 'end' }]}
      panel={chosen && <ReviewSide key={`${chosen.id}:${chosen.review?.version ?? 0}`} c={c} nomination={chosen}/>}/>
  </section>
}
function ReviewSide({ c, nomination: n }: { c: Ctx; nomination: Nomination }) {
  const { t } = c, r = n.review, path = r ? `reward-reviews/${r.id}/commands/` : ''
  const [reason, setReason] = useState(''), [reviewer, setReviewer] = useState(''), [decision, setDecision] = useState('APPROVE'), [conflict, setConflict] = useState('NONE')
  const [scores, setScores] = useState<Record<string, { value: string; evidenceRef: string }>>({}), [item, setItem] = useState(''), [qty, setQty] = useState('1'), [late, setLate] = useState('')
  const can = (a: string) => r?.allowedActions.includes(a as never) ?? false
  const step = (action: string, extra: Record<string, unknown> = {}) => r && c.send('POST', path + action,
    { expectedVersion: r.version, reviewerAccountId: null, decision: null, criterionScores: null, conflictDeclaration: null, reason: orNull(reason), ...extra })
  const score = (id: string) => scores[id] ?? { value: '', evidenceRef: '' }
  const decide = () => step('decide', { decision, conflictDeclaration: conflict, criterionScores: decision === 'REJECT' && r!.criteria.every(x => score(x.criterionId).value === '') ? null
    : r!.criteria.map(x => ({ criterionId: x.criterionId, value: decimal(score(x.criterionId).value), evidenceRef: orNull(score(x.criterionId).evidenceRef) })) })
  const items = c.data.catalog.filter(d => d.state === 'PUBLISHED')
  return <DefinitionPanel title={n.title ?? t.untitled} eyebrow={t.tab_reviews} language={c.language} onClose={() => c.go(rewardHref('reviews'))}>
    <p><Status t={t} code={n.state}/> <Status t={t} prefix="mode_" code={n.mode}/> <Badge tone="neutral" data-state={n.aiAssist}>{t.aiDisabled}</Badge></p>
    <Facts rows={[[t.program, n.programCode], [t.contribution, word(t, 'contrib_', n.contributionType)], [t.occurredOn, showDay(c.language, n.occurredOn)], [t.evidenceReference, n.evidenceReference],
      [t.nominee, who(c, n.nomineeId)], [t.nominator, who(c, n.nominatorId)]]}/>
    {n.allowedActions.includes('openReview') && <EnterpriseActions align="start"><Button onClick={() => c.send('POST', 'reward-reviews', { nominationId: n.id })} disabled={c.busy}>{t.openReview}</Button></EnterpriseActions>}
    {r && <>
      <h3>{t.review}</h3>
      <p><Status t={t} code={r.state}/> <Status t={t} code={r.assignmentState}/> <Status t={t} code={r.evidenceState}/> {r.duplicateState !== 'NONE' && <Status t={t} code={r.duplicateState}/>}</p>
      {r.assignmentState === 'BLOCKED' && <StateMessage kind="warning" title={t.blocked}>{t.blockedText}</StateMessage>}
      {r.duplicateState === 'REVIEW_REQUIRED' && <StateMessage kind="warning" title={t.duplicate}>{t.duplicateText}</StateMessage>}
      <Facts rows={[[t.reviewer, r.reviewerId ? who(c, r.reviewerId) : null], [t.decision, r.decision ? word(t, 'dec_', r.decision) : null], [t.points, <Points key="p" t={t} value={r.computedPoints}/>],
        [t.maxPoints, format(r.maxPoints)], [t.decidedAt, r.decidedAt ? showInstant(c.language, r.decidedAt) : null], [t.reason, r.reason]]}/>
      {r.scores.length > 0 && <table className="ir-table"><thead><tr><th scope="col">{t.criterionLabel}</th><th scope="col">{t.score}</th><th scope="col">{t.evidenceReference}</th></tr></thead>
        <tbody>{r.scores.map(s => <tr key={s.criterionId}><td>{r.criteria.find(x => x.criterionId === s.criterionId)?.label ?? s.criterionId}</td>
          <td>{s.value === null ? <Badge tone="unknown">{t.unknownScore}</Badge> : s.value}</td><td>{s.evidenceRef ?? t.notRecorded}</td></tr>)}</tbody></table>}
      {(can('assign') || can('block') || can('verifyEvidence') || can('resolveDuplicate') || can('decide') || can('appeal')) && <Reason t={t} id="rw-review-reason" value={reason} onChange={setReason}/>}
      {can('assign') && <Fields><Choice id="rw-reviewer" label={t.reviewer} value={reviewer} onChange={setReviewer} options={peopleOptions(c, [n.nomineeId, n.nominatorId])}/></Fields>}
      <EnterpriseActions align="start">
        {can('assign') && <Button variant="outline" disabled={c.busy || reviewer === ''} onClick={() => step('assign', { reviewerAccountId: reviewer, reason: reasonOk(reason) ? reason.trim() : null })}>{t.act_assign}</Button>}
        {can('block') && <Button variant="outline" disabled={c.busy || !reasonOk(reason)} onClick={() => step('block')}>{t.act_block}</Button>}
        {can('verifyEvidence') && <Button variant="outline" disabled={c.busy || !reasonOk(reason)} onClick={() => step('verifyEvidence')}>{t.act_verifyEvidence}</Button>}
        {can('resolveDuplicate') && <Button variant="outline" disabled={c.busy || !reasonOk(reason)} onClick={() => step('resolveDuplicate')}>{t.act_resolveDuplicate}</Button>}
      </EnterpriseActions>
      {can('decide') && <form aria-label={t.act_decide} onSubmit={e => { e.preventDefault(); decide() }}>
        <Fields>
          <Choice id="rw-decision" label={t.decision} value={decision} onChange={setDecision} options={[['APPROVE', t.dec_APPROVE], ['REJECT', t.dec_REJECT]]}/>
          <Choice id="rw-conflict" label={t.conflictDeclaration} value={conflict} onChange={setConflict} options={[['NONE', t.conflict_NONE], ['DECLARED', t.conflict_DECLARED]]}/>
          {r.criteria.map(x => <Fragment key={x.criterionId}>
            <Input id={`rw-score-${x.criterionId}`} label={`${x.label} (${x.minScore}–${x.maxScore})`} value={score(x.criterionId).value} type="number"
              onChange={v => setScores(s => ({ ...s, [x.criterionId]: { ...score(x.criterionId), value: v } }))}/>
            <Input id={`rw-evidence-${x.criterionId}`} label={`${t.evidenceReference} · ${word(t, 'ev_', x.requiredEvidenceType)}`} value={score(x.criterionId).evidenceRef}
              onChange={v => setScores(s => ({ ...s, [x.criterionId]: { ...score(x.criterionId), evidenceRef: v } }))}/></Fragment>)}
        </Fields>
        <p className="ir-note">{t.decideNote}</p>
        <EnterpriseActions><Button type="submit" disabled={c.busy || !reasonOk(reason) || conflict !== 'NONE'}>{t.act_decide}</Button></EnterpriseActions>
      </form>}
      {can('requestAward') && <form aria-label={t.requestAward} onSubmit={e => { e.preventDefault(); c.send('POST', 'reward-awards', { reviewId: r.id, catalogItemRevisionId: item, quantity: decimal(qty) }) }}>
        <Fields><Choice id="rw-award-item" label={t.catalogItem} value={item} onChange={setItem} options={[['', t.choose], ...items.map(d => [d.id, `${d.code} r${d.revisionNo}`] as const)]}/>
          <Input id="rw-award-qty" label={t.quantity} value={qty} onChange={setQty} type="number"/></Fields>
        <EnterpriseActions><Button type="submit" disabled={c.busy || item === ''}>{t.requestAward}</Button></EnterpriseActions></form>}
      {can('appeal') && <form aria-label={t.fileAppeal} onSubmit={e => { e.preventDefault(); c.send('POST', 'reward-appeals', { reviewId: r.id, reason: reason.trim(), lateReason: orNull(late) }) }}>
        <Fields><Input id="rw-late" label={t.lateReason} value={late} onChange={setLate} size="full"/></Fields>
        <EnterpriseActions><Button type="submit" disabled={c.busy || reason.trim() === ''}>{t.fileAppeal}</Button></EnterpriseActions></form>}
      <History c={c} items={r.history}/>
    </>}
  </DefinitionPanel>
}

// ---- Points ledger (RW-S05) ----------------------------------------------------------------------------------------------------
function Ledger(c: Ctx) {
  const { t, data } = c, chosen = data.ledger.find(e => e.id === c.selected) ?? null
  return <section aria-label={t.tab_ledger}>
    <Facts rows={[[t.ownBalance, data.ownBalance === null ? t.noOwnPoints : format(data.ownBalance)]]}/>
    <p className="ir-note">{t.ledgerNote}</p>
    {/* An entry is never edited or removed: it is only reversed by a new entry. */}
    <ListGrid id="reward-ledger" label={t.tab_ledger} language={c.language} rows={data.ledger} rowKey={e => e.id} rowLabel={e => `${showInstant(c.language, e.recordedAt)} ${who(c, e.recipientId)}`} activeKey={chosen?.id ?? null} emptyText={<>{t.noLedger} {t.noLedgerText}</>} onOpen={e => c.go(rewardHref('ledger', e.id))} openOnClick
      columns={[{ key: 'recordedAt', header: t.recordedAt, value: e => e.recordedAt, cell: e => showInstant(c.language, e.recordedAt), sortable: true }, { key: 'entryType', header: t.entryType, value: e => e.entryType, cell: e => <Status t={t} code={e.entryType}/>, filter: occurring(data.ledger, e => e.entryType, v => word(t, 'st_', v)) },
        { key: 'recipient', header: t.recipient, value: e => who(c, e.recipientId), sortable: true }, { key: 'points', header: t.points, value: e => e.signedPoints, cell: e => <span className="rw-number">{format(e.signedPoints)}</span>, sortable: true, align: 'end' },
        { key: 'reversible', header: t.reversible, value: e => e.reversible, cell: e => e.reversible === null ? t.notApplicable : format(e.reversible), align: 'end' }]}
      commands={[{ key: 'reverse', kind: 'retire', selection: 'one', label: t.act_reverse, hidden: e => !e.allowedActions.includes('reverse'), run: ([e]) => c.go(formHref(rewardHref('ledger', e.id), 'rw-reverse-points')) }]}
      panel={chosen && <LedgerSide key={chosen.id} c={c} entry={chosen}/>}/>
  </section>
}
function LedgerSide({ c, entry }: { c: Ctx; entry: LedgerEntry }) {
  const { t } = c, [points, setPoints] = useState(''), [reason, setReason] = useState(''), value = decimal(points)
  return <DefinitionPanel title={showInstant(c.language, entry.recordedAt)} eyebrow={t.tab_ledger} language={c.language} onClose={() => c.go(rewardHref('ledger'))}>
    <Facts rows={[[t.entryType, word(t, 'st_', entry.entryType)], [t.recipient, who(c, entry.recipientId)], [t.points, format(entry.signedPoints)], [t.reversible, entry.reversible === null ? t.notApplicable : format(entry.reversible)]]}/>
    {entry.allowedActions.includes('reverse') && <><h3>{t.reverseEntry}</h3>
    <p className="ir-note">{t.reverseNote}</p>
    <Fields><Input id="rw-reverse-points" label={`${t.points} (≤ ${format(entry.reversible ?? 0)})`} value={points} onChange={setPoints} type="number"/></Fields>
    <Reason t={t} id="rw-reverse-reason" value={reason} onChange={setReason}/>
    <EnterpriseActions><Button disabled={c.busy || value === null || value <= 0 || !reasonOk(reason)} onClick={() => c.send('POST', `points-ledger/${entry.id}/commands/reverse`, { points: value, reason: reason.trim() })}>{t.act_reverse}</Button></EnterpriseActions>
    </>}
  </DefinitionPanel>
}

// ---- Awards (RW-S06) -----------------------------------------------------------------------------------------------------------
function Awards(c: Ctx) {
  const { t, data } = c, chosen = data.awards.find(a => a.id === c.selected) ?? null
  return <section aria-label={t.tab_awards}>
    <AboutNote><p>{t.awardsNote}</p></AboutNote>
    <ListGrid id="reward-awards" label={t.tab_awards} language={c.language} rows={data.awards} rowKey={a => a.id} rowLabel={a => `${a.catalogCode || t.notRecorded} ${who(c, a.recipientId)}`} activeKey={chosen?.id ?? null} emptyText={<>{t.noAwards} {t.noAwardsText}</>} onOpen={a => c.go(rewardHref('awards', a.id))} openOnClick
      columns={[{ key: 'item', header: t.catalogItem, value: a => a.catalogCode || t.notRecorded, sortable: true }, { key: 'recipient', header: t.recipient, value: a => who(c, a.recipientId), sortable: true }, { key: 'value', header: t.value, value: a => `${a.quantity} × ${money(a.unitValue, a.currency)}` },
        stateOf(c, data.awards), { key: 'delivery', header: t.delivery, value: a => a.deliveryState, text: a => word(t, 'del_', a.deliveryState), cell: a => <Status t={t} prefix="del_" code={a.deliveryState}/> }]}
      commands={[{ key: 'cancel', kind: 'retire', selection: 'one', label: word(t, 'act_', 'cancel'), hidden: a => !a.allowedActions.includes('cancel'), run: ([a]) => c.go(formHref(rewardHref('awards', a.id), 'rw-award-reason')) }]}
      panel={chosen && <AwardSide key={`${chosen.id}:${chosen.version}`} c={c} award={chosen}/>}/>
  </section>
}
function AwardSide({ c, award: a }: { c: Ctx; award: Award }) {
  const { t } = c, [reason, setReason] = useState(''), [proof, setProof] = useState(''), [received, setReceived] = useState('')
  const step = (action: string) => c.send('POST', `reward-awards/${a.id}/commands/${action}`, { expectedVersion: a.version,
    reason: ['approve', 'cancel', 'return'].includes(action) ? reason.trim() : null, proofRef: ['confirm', 'return'].includes(action) ? proof.trim() : null,
    receivedAt: action === 'confirm' && received ? new Date(received).toISOString() : null })
  const ready = (action: string) => (!['approve', 'cancel', 'return'].includes(action) || reasonOk(reason)) && (!['confirm', 'return'].includes(action) || proof.trim() !== '') && (action !== 'confirm' || received !== '')
  return <DefinitionPanel title={<>{a.catalogCode} · {who(c, a.recipientId)}</>} eyebrow={t.tab_awards} language={c.language} onClose={() => c.go(rewardHref('awards'))}>
    <p><Status t={t} code={a.state}/> <Status t={t} prefix="del_" code={a.deliveryState}/></p>
    <Facts rows={[[t.itemKind, word(t, 'mode_', a.kind)], [t.value, `${a.quantity} × ${money(a.unitValue, a.currency)} = ${money(a.totalValue, a.currency)}`], [t.proofRef, a.proofRef],
      [t.receivedAt, a.receivedAt ? showInstant(c.language, a.receivedAt) : null], [t.financialRefund, t.refundNotHere]]}/>
    <StateMessage kind="info" title={t.dispatchDisabled}>{t.dispatchDisabledText}</StateMessage>
    {a.allowedActions.length > 0 && <>
      {a.allowedActions.some(x => ['approve', 'cancel', 'return'].includes(x)) && <Reason t={t} id="rw-award-reason" value={reason} onChange={setReason}/>}
      {a.allowedActions.some(x => ['confirm', 'return'].includes(x)) && <Fields><Input id="rw-award-proof" label={t.proofRef} value={proof} onChange={setProof}/>
        {a.allowedActions.includes('confirm') && <Input id="rw-award-received" label={t.receivedAt} value={received} onChange={setReceived} type="datetime-local"/>}</Fields>}
      <EnterpriseActions align="start">{a.allowedActions.map(x => <Button key={x} variant={x === 'approve' ? 'default' : 'outline'} disabled={c.busy || !ready(x)} onClick={() => step(x)}>{word(t, 'act_', x)}</Button>)}</EnterpriseActions></>}
    <History c={c} items={a.history}/>
  </DefinitionPanel>
}

// ---- Appeals (RW-S07) ----------------------------------------------------------------------------------------------------------
function Appeals(c: Ctx) {
  const { t, data } = c, chosen = data.appeals.find(a => a.id === c.selected) ?? null
  return <section aria-label={t.tab_appeals}>
    <p className="ir-note">{t.appealsNote}</p>
    <ListGrid id="reward-appeals" label={t.tab_appeals} language={c.language} rows={data.appeals} rowKey={a => a.id} rowLabel={a => `${showInstant(c.language, a.filedAt)} ${who(c, a.filedBy)}`} activeKey={chosen?.id ?? null} emptyText={<>{t.noAppeals} {t.noAppealsText}</>} onOpen={a => c.go(rewardHref('appeals', a.id))} openOnClick
      columns={[{ key: 'filedAt', header: t.filedAt, value: a => a.filedAt, cell: a => showInstant(c.language, a.filedAt), sortable: true }, { key: 'filedBy', header: t.filedBy, value: a => who(c, a.filedBy), sortable: true }, stateOf(c, data.appeals), { key: 'late', header: t.late, value: a => a.late ? t.yes : t.no }]}
      commands={[{ key: 'withdraw', kind: 'retire', selection: 'one', label: t.act_withdraw, hidden: a => !a.allowedActions.includes('withdraw'), run: ([a]) => c.go(formHref(rewardHref('appeals', a.id), 'rw-appeal-reason')) }]}
      panel={chosen && <AppealSide key={`${chosen.id}:${chosen.version}`} c={c} appeal={chosen}/>}/>
  </section>
}
function AppealSide({ c, appeal: a }: { c: Ctx; appeal: Appeal }) {
  const { t } = c, [reason, setReason] = useState(''), [reviewer, setReviewer] = useState(''), [outcome, setOutcome] = useState('UPHELD')
  const step = (action: string, extra: Record<string, unknown>) => c.send('POST', `reward-appeals/${a.id}/commands/${action}`, { expectedVersion: a.version, reviewerAccountId: null, outcome: null, reason: null, ...extra })
  const can = (x: string) => a.allowedActions.includes(x as never)
  return <DefinitionPanel title={<>{t.appeal} · {showInstant(c.language, a.filedAt)}</>} eyebrow={t.tab_appeals} language={c.language} onClose={() => c.go(rewardHref('appeals'))}>
    <p><Status t={t} code={a.state}/></p>
    <Facts rows={[[t.reason, a.reason], [t.lateReason, a.late ? a.lateReason : null], [t.reviewer, a.reviewerId ? who(c, a.reviewerId) : null], [t.outcome, a.outcome ? word(t, 'st_', a.outcome) : null],
      [t.decisionReason, a.decisionReason]]}/>
    <p className="ir-note">{t.appealIndependence}</p>
    {can('assign') && <><Fields><Choice id="rw-appeal-reviewer" label={t.reviewer} value={reviewer} onChange={setReviewer} options={peopleOptions(c, [a.filedBy])}/></Fields>
      <EnterpriseActions align="start"><Button disabled={c.busy || reviewer === ''} onClick={() => step('assign', { reviewerAccountId: reviewer })}>{t.act_assign}</Button></EnterpriseActions></>}
    {(can('resolve') || can('withdraw')) && <Reason t={t} id="rw-appeal-reason" value={reason} onChange={setReason}/>}
    {can('resolve') && <Fields><Choice id="rw-appeal-outcome" label={t.outcome} value={outcome} onChange={setOutcome} options={appealOutcomes.map(o => [o, word(t, 'st_', o)] as const)}/></Fields>}
    <EnterpriseActions align="start">
      {can('resolve') && <Button disabled={c.busy || !reasonOk(reason)} onClick={() => step('resolve', { outcome, reason: reason.trim() })}>{t.act_resolve}</Button>}
      {can('withdraw') && <Button variant="outline" disabled={c.busy || !reasonOk(reason)} onClick={() => step('withdraw', { reason: reason.trim() })}>{t.act_withdraw}</Button>}
    </EnterpriseActions>
  </DefinitionPanel>
}

export function RewardWorkspace() {
  const [language, setLanguage] = useAppLanguage(), t = rewardCopy[language], offline = useOffline()
  const [route, go] = usePageRoute(inside, readRewardRoute), title = t.title
  const [user, setUser] = useState<Session | null>(null), [loaded, setLoaded] = useState<{ attempt: number; value: Workspace } | null>(null), [failed, setFailed] = useState<ApiError | null>(null), [attempt, setAttempt] = useState(0)
  // Data of an earlier attempt is kept only as a stale copy while offline; it is never reset inside the effect.
  const data = loaded?.value ?? null, fresh = loaded?.attempt === attempt
  useEffect(() => { document.title = `POSEIDON · ${title}` }, [title])
  // UAT4 (B-13 follow-up): the session is read on its own, so the top context bar (fleet, company, role, sign out) stays when the data read fails.
  useEffect(() => {
    const controller = new AbortController()
    readSession(controller.signal).then(who => { if (!controller.signal.aborted) setUser(who) }).catch(() => { /* The chrome stays signed-out; the page shows its own read failure. */ })
    return () => controller.abort()
  }, [attempt])
  useEffect(() => {
    const controller = new AbortController(), signal = controller.signal
    rewardApi.workspace(signal).then(value => { if (!signal.aborted) { setFailed(null); setLoaded({ attempt, value }) } })
      .catch(error => { if (!signal.aborted) setFailed(error instanceof ApiError ? error : new ApiError(0, 'network')) })
    return () => controller.abort()
  }, [attempt])
  // UAT5 (PO T20): people by name, never by an 8-character id.
  const personName = usePersonLabels(data?.people.map(p => p.id) ?? [], { self: user?.actorId })
  const command = useRewardCommand(user?.csrfToken, () => setAttempt(n => n + 1))
  const reload = () => { command.clear(); setFailed(null); setAttempt(n => n + 1) }
  const busy = command.busy || offline || command.pending !== null || !fresh
  const stale = data !== null && (offline || !fresh && failed !== null)
  const ctx: Ctx | null = data && { t, language, data, me: user?.actorId ?? null, name: personName, busy, send: command.send, go, selected: route.id }
  return <div className="product-shell enterprise-shell">
    <EnterpriseChrome session={user} vessel={null} language={language} onLanguageChange={setLanguage} onNavigate={go} title={title} mainId="reward-main"
      // DESIGN-02 (no in-page tab rows): the views of this screen are sub-pages listed under it in the sidebar.
      localViews={rewardTabs.map(v => ({ key: v, label: word(t, 'tab_', v), href: rewardHref(v), current: v === route.tab }))}/>
    <main id="reward-main" tabIndex={-1} className="ir-page" data-testid={`reward-${route.tab}`}>
      <EnterprisePageHeader eyebrow={t.eyebrow} title={title} description={t.description}/>
      <StateMessage kind="info" title={t.usePolicy}>{t.usePolicyText}</StateMessage>
      {offline && <StateMessage kind="offline" title={t.offline}>{t.offlineText}</StateMessage>}
      {stale && <StateMessage kind="warning" title={t.stale} actions={<Button variant="outline" onClick={reload} disabled={offline}>{t.reload}</Button>}>
        {t.staleText} {showInstant(language, data.asOf)}</StateMessage>}
      <CommandState t={t} command={command} offline={offline} onReload={reload}/>
      {route.invalid ? <StateMessage kind="not-found" title={t.invalidAddress}>{t.invalidAddressText}</StateMessage>
        : !ctx ? <ReadState t={t} failed={failed} onRetry={reload}/>
        : <>
          {ctx.data.truncated && <p className="ir-note">{t.listTruncated}</p>}
          {route.tab === 'programs' ? <Programs {...ctx}/> : route.tab === 'catalog' ? <Catalog {...ctx}/> : route.tab === 'reviews' ? <Reviews {...ctx}/>
            : route.tab === 'ledger' ? <Ledger {...ctx}/> : route.tab === 'awards' ? <Awards {...ctx}/> : <Appeals {...ctx}/>}
          <p className="ir-note">{t.disabledList} {ctx.data.disabled.map(d => word(t, 'off_', d)).join(' · ')}</p>
        </>}
    </main>
  </div>
}
