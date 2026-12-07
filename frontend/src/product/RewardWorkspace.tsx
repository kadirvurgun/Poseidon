import { useEffect, useState } from 'react'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { Badge, type BadgeTone } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { DataTable, patternText } from '../components/patterns'
import { EnterpriseActions, EnterpriseField, EnterpriseFormGrid, EnterprisePageHeader, EnterpriseToolbar } from './EnterprisePatterns'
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

function Input({ id, label, value, onChange, type = 'text', required = false }: { id: string; label: string; value: string; onChange: (v: string) => void; type?: string; required?: boolean }) {
  return <EnterpriseField label={label} htmlFor={id}><input id={id} type={type} value={value} required={required} onChange={e => onChange(e.target.value)}/></EnterpriseField>
}
function Choice({ id, label, value, onChange, options }: { id: string; label: string; value: string; onChange: (v: string) => void; options: readonly (readonly [string, string])[] }) {
  return <EnterpriseField label={label} htmlFor={id}><select id={id} value={value} onChange={e => onChange(e.target.value)}>{options.map(([v, l]) => <option key={v} value={v}>{l}</option>)}</select></EnterpriseField>
}
function Reason({ t, id, value, onChange }: { t: RewardCopy; id: string; value: string; onChange: (v: string) => void }) {
  return <EnterpriseField label={t.reason} htmlFor={id}><textarea id={id} rows={2} value={value} onChange={e => onChange(e.target.value)} aria-describedby={id + '-hint'}/>
    <small id={id + '-hint'}>{t.reasonHint}</small></EnterpriseField>
}
const reasonOk = (v: string) => v.trim().length >= 10
type Ctx = { t: RewardCopy; language: string; data: Workspace; me: string | null; name: (id: string) => string; busy: boolean; send: Send; go: (href: string) => void; selected: string | null }
const who = (c: Ctx, id: string | null) => id === null ? c.t.notRecorded : id === c.me ? c.t.you : c.name(id)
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
  return <div className="ir-layout">
    <section className="ir-panel" aria-label={t.tab_programs}>
      <p className="ir-note">{t.programsNote} <Button variant="link" onClick={() => c.go('/app/recognition-review')}>{t.openRecognition}</Button></p>
      {data.programs.length === 0 ? <StateMessage kind="empty" title={t.noPrograms}>{t.noProgramsText}</StateMessage>
        : <DataTable id="reward-programs" label={t.tab_programs} footer={patternText('rowCount', { count: data.programs.length })}><table className="ir-table"><thead><tr>
            <th scope="col">{t.code}</th><th scope="col">{t.name}</th><th scope="col">{t.state}</th><th scope="col">{t.mode}</th><th scope="col">{t.rubric}</th><th scope="col">{t.budget}</th></tr></thead>
          <tbody>{data.programs.map(p => <tr key={p.id} aria-selected={p.id === c.selected}>
            <td><Button variant="link" onClick={() => c.go(rewardHref('programs', p.id))}>{p.code}</Button></td><td>{p.name ?? t.notRecorded}</td><td><Status t={t} code={p.state}/></td>
            <td><Status t={t} prefix="mode_" code={p.mode}/></td><td>{p.settings?.rubricCode ?? (p.mode === 'RECOGNITION_ONLY' ? t.notNeeded : t.notRecorded)}</td>
            <td>{p.budget ? `${money(p.budget.available, p.budget.currency)} / ${money(p.budget.amount, p.budget.currency)}` : t.noBudget}</td></tr>)}</tbody></table></DataTable>}
    </section>
    {chosen && <ProgramSide key={`${chosen.id}:${chosen.settings?.version ?? 0}`} c={c} program={chosen}/>}
  </div>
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
  return <aside className="ir-panel ir-side" aria-labelledby="reward-program-title">
    <h2 id="reward-program-title">{program.code}{program.name ? ` · ${program.name}` : ''}</h2>
    <p><Status t={t} code={program.state}/> <Status t={t} prefix="mode_" code={program.mode}/></p>
    <Facts rows={[[t.period, `${showDay(c.language, program.periodStart) ?? t.notRecorded} – ${showDay(c.language, program.periodEnd) ?? t.notRecorded}`], [t.privacy, word(t, 'privacy_', program.privacyMode)],
      [t.maxPoints, s ? format(s.maxPointsPerDecision) : null], [t.appealDays, s ? String(s.appealDays) : null],
      [t.budget, program.budget ? `${money(program.budget.amount, program.budget.currency)} · ${t.reserved} ${format(program.budget.reserved)} · ${t.committed} ${format(program.budget.committed)}` : null]]}/>
    {program.missing.length > 0 && <StateMessage kind="warning" title={t.missing}>{program.missing.map(m => word(t, 'missing_', m)).join(' · ')}</StateMessage>}
    {program.allowedActions.includes('editSettings') ? <form aria-label={t.editSettings} onSubmit={e => { e.preventDefault(); save() }}>
      <EnterpriseFormGrid>
        <Choice id="rw-mode" label={t.mode} value={mode} onChange={setMode} options={modes.map(m => [m, word(t, 'mode_', m)] as const)}/>
        <Choice id="rw-privacy" label={t.privacy} value={privacy} onChange={setPrivacy} options={privacyModes.map(m => [m, word(t, 'privacy_', m)] as const)}/>
        {!ro && <Choice id="rw-rubric" label={t.rubric} value={rubric} onChange={setRubric} options={[['', t.choose], ...published.map(r => [r.id, `${r.code} r${r.revisionNo}`] as const)]}/>}
        {award && <><Input id="rw-budget-ref" label={t.budgetRef} value={budgetRef} onChange={setBudgetRef}/><Input id="rw-budget-amount" label={t.budgetAmount} value={amount} onChange={setAmount} type="number"/>
          <Input id="rw-currency" label={t.currency} value={currency} onChange={setCurrency}/></>}
        <Input id="rw-max" label={t.maxPoints} value={max} onChange={setMax} type="number"/><Input id="rw-days" label={t.appealDays} value={days} onChange={setDays} type="number"/>
      </EnterpriseFormGrid>
      {!ro && <p className="ir-note">{t.rubricReplacesCriteria}</p>}
      <EnterpriseActions><Button type="submit" disabled={c.busy}>{t.save}</Button></EnterpriseActions>
    </form> : <p className="ir-note">{t.settingsLocked}</p>}
  </aside>
}

// ---- Rubrics and catalog (RW-S02 / §17) -----------------------------------------------------------------------------------------
type CriterionRow = { criterionId: string; label: string; description: string; minScore: string; maxScore: string; weight: string; requiredEvidenceType: string }
const blankCriterion: CriterionRow = { criterionId: '', label: '', description: '', minScore: '0', maxScore: '5', weight: '', requiredEvidenceType: 'RECORD' }
const toRow = (x: Criterion | null): CriterionRow => x === null ? blankCriterion : { ...x, minScore: String(x.minScore), maxScore: String(x.maxScore), weight: String(x.weight) }
function Catalog(c: Ctx) {
  const { t, data } = c, all = [...data.rubrics, ...data.catalog], chosen = all.find(d => d.id === c.selected) ?? null, [creating, setCreating] = useState<'RUBRIC' | 'CATALOG' | null>(null)
  const table = (rows: Definition[], label: string, id: string) => rows.length === 0 ? <StateMessage kind="empty" title={label}>{t.noDefinitions}</StateMessage>
    : <DataTable id={id} label={label} footer={patternText('rowCount', { count: rows.length })}><table className="ir-table"><thead><tr>
        <th scope="col">{t.code}</th><th scope="col">{t.revision}</th><th scope="col">{t.name}</th><th scope="col">{t.state}</th><th scope="col">{t.problems}</th></tr></thead>
      <tbody>{rows.map(d => <tr key={d.id} aria-selected={d.id === c.selected}>
        <td><Button variant="link" onClick={() => c.go(rewardHref('catalog', d.id))}>{d.code}</Button></td><td>r{d.revisionNo}</td><td>{d.rubric?.name || d.catalog?.name || t.notRecorded}</td>
        <td><Status t={t} code={d.state}/></td><td>{d.problems.length === 0 ? t.none : <Badge tone="warning">{d.problems.length}</Badge>}</td></tr>)}</tbody></table></DataTable>
  return <div className="ir-layout">
    <section className="ir-panel" aria-label={t.tab_catalog}>
      {data.capabilities.manage && <EnterpriseToolbar aria-label={t.actions}>
        <Button size="sm" onClick={() => setCreating('RUBRIC')} disabled={c.busy}>{t.newRubric}</Button><Button size="sm" variant="outline" onClick={() => setCreating('CATALOG')} disabled={c.busy}>{t.newCatalog}</Button></EnterpriseToolbar>}
      {creating && <DefinitionForm c={c} kind={creating} record={null} onDone={() => setCreating(null)}/>}
      <h2>{t.rubrics}</h2>{table(data.rubrics, t.rubrics, 'reward-rubrics')}
      <h2>{t.catalogItems}</h2>{table(data.catalog, t.catalogItems, 'reward-catalog')}
      <p className="ir-note">{t.rubricRules}</p>
    </section>
    {chosen && <DefinitionSide key={`${chosen.id}:${chosen.version}`} c={c} item={chosen}/>}
  </div>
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
  const submit = () => { if (record) c.send('PUT', `${path}/${record.id}/draft`, { expectedVersion: record.version, ...content }); else c.send('POST', path, { code: code.trim().toUpperCase(), ...content }); onDone() }
  return <form className="ir-panel" aria-label={kind === 'RUBRIC' ? t.newRubric : t.newCatalog} onSubmit={e => { e.preventDefault(); submit() }}>
    <EnterpriseFormGrid>
      {!record && <Input id="rw-def-code" label={t.code} value={code} onChange={setCode} required/>}
      <Input id="rw-def-name" label={t.name} value={name} onChange={setName}/>
      {kind === 'CATALOG' && <>
        <Choice id="rw-def-kind" label={t.itemKind} value={itemKind} onChange={setItemKind} options={catalogKinds.map(x => [x, word(t, 'mode_', x)] as const)}/>
        <Input id="rw-def-unit" label={t.unitValue} value={unit} onChange={setUnit} type="number"/><Input id="rw-def-currency" label={t.currency} value={currency} onChange={setCurrency}/>
        <Choice id="rw-def-stock" label={t.stockMode} value={stockMode} onChange={setStockMode} options={stockModes.map(x => [x, word(t, 'stock_', x)] as const)}/>
        {stockMode === 'FINITE' && <Input id="rw-def-qty" label={t.stockQuantity} value={quantity} onChange={setQuantity} type="number"/>}
        <Input id="rw-def-policy" label={t.policyRef} value={policy} onChange={setPolicy}/></>}
    </EnterpriseFormGrid>
    {kind === 'CATALOG' && itemKind === 'MONETARY' && <StateMessage kind="info" title={t.monetaryClosed}>{t.monetaryClosedText}</StateMessage>}
    {kind === 'RUBRIC' && <fieldset className="rw-criteria"><legend>{t.criteria}</legend>
      {rows.map((r, i) => <EnterpriseFormGrid key={i}>
        <Input id={`rw-c-${i}-id`} label={t.criterionId} value={r.criterionId} onChange={v => edit(i, 'criterionId', v)}/>
        <Input id={`rw-c-${i}-label`} label={t.criterionLabel} value={r.label} onChange={v => edit(i, 'label', v)}/>
        <Input id={`rw-c-${i}-desc`} label={t.description} value={r.description} onChange={v => edit(i, 'description', v)}/>
        <Input id={`rw-c-${i}-min`} label={t.minScore} value={r.minScore} onChange={v => edit(i, 'minScore', v)} type="number"/>
        <Input id={`rw-c-${i}-max`} label={t.maxScore} value={r.maxScore} onChange={v => edit(i, 'maxScore', v)} type="number"/>
        <Input id={`rw-c-${i}-weight`} label={t.weight} value={r.weight} onChange={v => edit(i, 'weight', v)} type="number"/>
        <Choice id={`rw-c-${i}-ev`} label={t.evidenceType} value={r.requiredEvidenceType} onChange={v => edit(i, 'requiredEvidenceType', v)} options={evidenceTypes.map(x => [x, word(t, 'ev_', x)] as const)}/>
      </EnterpriseFormGrid>)}
      <EnterpriseActions align="start">
        <Button type="button" size="sm" variant="outline" onClick={() => setRows(r => [...r, blankCriterion])} disabled={rows.length >= 20}>{t.addCriterion}</Button>
        <Button type="button" size="sm" variant="outline" onClick={() => setRows(r => r.slice(0, -1))} disabled={rows.length <= 1}>{t.removeCriterion}</Button></EnterpriseActions>
      <p className="ir-note">{t.rubricRules}</p></fieldset>}
    <EnterpriseActions><Button type="button" variant="outline" onClick={onDone}>{t.cancel}</Button><Button type="submit" disabled={c.busy || (!record && code.trim() === '')}>{t.saveDraft}</Button></EnterpriseActions>
  </form>
}
function DefinitionSide({ c, item }: { c: Ctx; item: Definition }) {
  const { t } = c, [reason, setReason] = useState(''), [editing, setEditing] = useState(false), path = item.kind === 'RUBRIC' ? 'reward-rubrics' : 'reward-catalog-items'
  const step = (action: string) => c.send('POST', `${path}/${item.id}/commands/${action}`, { expectedVersion: item.version, reason: action === 'submit' ? null : orNull(reason) })
  const acts = item.allowedActions.filter(a => a !== 'edit'), needsReason = (a: string) => a !== 'submit'
  return <aside className="ir-panel ir-side" aria-labelledby="reward-def-title">
    <h2 id="reward-def-title">{item.code} · r{item.revisionNo}</h2>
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
  </aside>
}

// ---- Nominations and reviews (RW-S03 / RW-S04) ---------------------------------------------------------------------------------
function Reviews(c: Ctx) {
  const { t, data } = c, chosen = data.nominations.find(n => n.id === c.selected) ?? null
  return <div className="ir-layout">
    <section className="ir-panel" aria-label={t.tab_reviews}>
      {data.nominations.length === 0 ? <StateMessage kind="empty" title={t.noNominations}>{t.noNominationsText}</StateMessage>
        : <DataTable id="reward-nominations" label={t.tab_reviews} footer={patternText('rowCount', { count: data.nominations.length })}><table className="ir-table"><thead><tr>
            <th scope="col">{t.titleField}</th><th scope="col">{t.program}</th><th scope="col">{t.state}</th><th scope="col">{t.review}</th><th scope="col">{t.evidence}</th><th scope="col">{t.points}</th></tr></thead>
          <tbody>{data.nominations.map(n => <tr key={n.id} aria-selected={n.id === c.selected}>
            <td><Button variant="link" onClick={() => c.go(rewardHref('reviews', n.id))}>{n.title ?? t.untitled}</Button></td><td>{n.programCode}</td><td><Status t={t} code={n.state}/></td>
            <td>{n.review ? <Status t={t} code={n.review.assignmentState === 'BLOCKED' ? 'BLOCKED' : n.review.state}/> : n.mode === 'RECOGNITION_ONLY' ? t.recognitionOnly : t.noReview}</td>
            <td>{n.review ? <Status t={t} code={n.review.evidenceState}/> : t.notRecorded}</td><td>{n.review ? <Points t={t} value={n.review.computedPoints}/> : t.notRecorded}</td></tr>)}</tbody></table></DataTable>}
    </section>
    {chosen && <ReviewSide key={`${chosen.id}:${chosen.review?.version ?? 0}`} c={c} nomination={chosen}/>}
  </div>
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
  return <aside className="ir-panel ir-side" aria-labelledby="reward-nomination-title">
    <h2 id="reward-nomination-title">{n.title ?? t.untitled}</h2>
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
      {can('assign') && <EnterpriseFormGrid><Choice id="rw-reviewer" label={t.reviewer} value={reviewer} onChange={setReviewer} options={peopleOptions(c, [n.nomineeId, n.nominatorId])}/></EnterpriseFormGrid>}
      <EnterpriseActions align="start">
        {can('assign') && <Button variant="outline" disabled={c.busy || reviewer === ''} onClick={() => step('assign', { reviewerAccountId: reviewer, reason: reasonOk(reason) ? reason.trim() : null })}>{t.act_assign}</Button>}
        {can('block') && <Button variant="outline" disabled={c.busy || !reasonOk(reason)} onClick={() => step('block')}>{t.act_block}</Button>}
        {can('verifyEvidence') && <Button variant="outline" disabled={c.busy || !reasonOk(reason)} onClick={() => step('verifyEvidence')}>{t.act_verifyEvidence}</Button>}
        {can('resolveDuplicate') && <Button variant="outline" disabled={c.busy || !reasonOk(reason)} onClick={() => step('resolveDuplicate')}>{t.act_resolveDuplicate}</Button>}
      </EnterpriseActions>
      {can('decide') && <form aria-label={t.act_decide} onSubmit={e => { e.preventDefault(); decide() }}>
        <EnterpriseFormGrid>
          <Choice id="rw-decision" label={t.decision} value={decision} onChange={setDecision} options={[['APPROVE', t.dec_APPROVE], ['REJECT', t.dec_REJECT]]}/>
          <Choice id="rw-conflict" label={t.conflictDeclaration} value={conflict} onChange={setConflict} options={[['NONE', t.conflict_NONE], ['DECLARED', t.conflict_DECLARED]]}/>
          {r.criteria.map(x => <div key={x.criterionId} className="rw-score">
            <Input id={`rw-score-${x.criterionId}`} label={`${x.label} (${x.minScore}–${x.maxScore})`} value={score(x.criterionId).value} type="number"
              onChange={v => setScores(s => ({ ...s, [x.criterionId]: { ...score(x.criterionId), value: v } }))}/>
            <Input id={`rw-evidence-${x.criterionId}`} label={`${t.evidenceReference} · ${word(t, 'ev_', x.requiredEvidenceType)}`} value={score(x.criterionId).evidenceRef}
              onChange={v => setScores(s => ({ ...s, [x.criterionId]: { ...score(x.criterionId), evidenceRef: v } }))}/></div>)}
        </EnterpriseFormGrid>
        <p className="ir-note">{t.decideNote}</p>
        <EnterpriseActions><Button type="submit" disabled={c.busy || !reasonOk(reason) || conflict !== 'NONE'}>{t.act_decide}</Button></EnterpriseActions>
      </form>}
      {can('requestAward') && <form aria-label={t.requestAward} onSubmit={e => { e.preventDefault(); c.send('POST', 'reward-awards', { reviewId: r.id, catalogItemRevisionId: item, quantity: decimal(qty) }) }}>
        <EnterpriseFormGrid><Choice id="rw-award-item" label={t.catalogItem} value={item} onChange={setItem} options={[['', t.choose], ...items.map(d => [d.id, `${d.code} r${d.revisionNo}`] as const)]}/>
          <Input id="rw-award-qty" label={t.quantity} value={qty} onChange={setQty} type="number"/></EnterpriseFormGrid>
        <EnterpriseActions><Button type="submit" disabled={c.busy || item === ''}>{t.requestAward}</Button></EnterpriseActions></form>}
      {can('appeal') && <form aria-label={t.fileAppeal} onSubmit={e => { e.preventDefault(); c.send('POST', 'reward-appeals', { reviewId: r.id, reason: reason.trim(), lateReason: orNull(late) }) }}>
        <Input id="rw-late" label={t.lateReason} value={late} onChange={setLate}/>
        <EnterpriseActions><Button type="submit" disabled={c.busy || reason.trim() === ''}>{t.fileAppeal}</Button></EnterpriseActions></form>}
      <History c={c} items={r.history}/>
    </>}
  </aside>
}

// ---- Points ledger (RW-S05) ----------------------------------------------------------------------------------------------------
function Ledger(c: Ctx) {
  const { t, data } = c, chosen = data.ledger.find(e => e.id === c.selected) ?? null
  return <div className="ir-layout">
    <section className="ir-panel" aria-label={t.tab_ledger}>
      <Facts rows={[[t.ownBalance, data.ownBalance === null ? t.noOwnPoints : format(data.ownBalance)]]}/>
      <p className="ir-note">{t.ledgerNote}</p>
      {data.ledger.length === 0 ? <StateMessage kind="empty" title={t.noLedger}>{t.noLedgerText}</StateMessage>
        : <DataTable id="reward-ledger" label={t.tab_ledger} footer={patternText('rowCount', { count: data.ledger.length })}><table className="ir-table"><thead><tr>
            <th scope="col">{t.recordedAt}</th><th scope="col">{t.entryType}</th><th scope="col">{t.recipient}</th><th scope="col">{t.points}</th><th scope="col">{t.reversible}</th></tr></thead>
          <tbody>{data.ledger.map(e => <tr key={e.id} aria-selected={e.id === c.selected}>
            <td><Button variant="link" onClick={() => c.go(rewardHref('ledger', e.id))}>{showInstant(c.language, e.recordedAt)}</Button></td><td><Status t={t} code={e.entryType}/></td>
            <td>{who(c, e.recipientId)}</td><td className="rw-number">{format(e.signedPoints)}</td><td>{e.reversible === null ? t.notApplicable : format(e.reversible)}</td></tr>)}</tbody></table></DataTable>}
    </section>
    {chosen && chosen.allowedActions.includes('reverse') && <LedgerSide key={chosen.id} c={c} entry={chosen}/>}
  </div>
}
function LedgerSide({ c, entry }: { c: Ctx; entry: LedgerEntry }) {
  const { t } = c, [points, setPoints] = useState(''), [reason, setReason] = useState(''), value = decimal(points)
  return <aside className="ir-panel ir-side" aria-labelledby="reward-ledger-title">
    <h2 id="reward-ledger-title">{t.reverseEntry}</h2>
    <p className="ir-note">{t.reverseNote}</p>
    <EnterpriseFormGrid><Input id="rw-reverse-points" label={`${t.points} (≤ ${format(entry.reversible ?? 0)})`} value={points} onChange={setPoints} type="number"/></EnterpriseFormGrid>
    <Reason t={t} id="rw-reverse-reason" value={reason} onChange={setReason}/>
    <EnterpriseActions><Button disabled={c.busy || value === null || value <= 0 || !reasonOk(reason)} onClick={() => c.send('POST', `points-ledger/${entry.id}/commands/reverse`, { points: value, reason: reason.trim() })}>{t.act_reverse}</Button></EnterpriseActions>
  </aside>
}

// ---- Awards (RW-S06) -----------------------------------------------------------------------------------------------------------
function Awards(c: Ctx) {
  const { t, data } = c, chosen = data.awards.find(a => a.id === c.selected) ?? null
  return <div className="ir-layout">
    <section className="ir-panel" aria-label={t.tab_awards}>
      <p className="ir-note">{t.awardsNote}</p>
      {data.awards.length === 0 ? <StateMessage kind="empty" title={t.noAwards}>{t.noAwardsText}</StateMessage>
        : <DataTable id="reward-awards" label={t.tab_awards} footer={patternText('rowCount', { count: data.awards.length })}><table className="ir-table"><thead><tr>
            <th scope="col">{t.catalogItem}</th><th scope="col">{t.recipient}</th><th scope="col">{t.value}</th><th scope="col">{t.state}</th><th scope="col">{t.delivery}</th></tr></thead>
          <tbody>{data.awards.map(a => <tr key={a.id} aria-selected={a.id === c.selected}>
            <td><Button variant="link" onClick={() => c.go(rewardHref('awards', a.id))}>{a.catalogCode || t.notRecorded}</Button></td><td>{who(c, a.recipientId)}</td>
            <td>{a.quantity} × {money(a.unitValue, a.currency)}</td><td><Status t={t} code={a.state}/></td><td><Status t={t} prefix="del_" code={a.deliveryState}/></td></tr>)}</tbody></table></DataTable>}
    </section>
    {chosen && <AwardSide key={`${chosen.id}:${chosen.version}`} c={c} award={chosen}/>}
  </div>
}
function AwardSide({ c, award: a }: { c: Ctx; award: Award }) {
  const { t } = c, [reason, setReason] = useState(''), [proof, setProof] = useState(''), [received, setReceived] = useState('')
  const step = (action: string) => c.send('POST', `reward-awards/${a.id}/commands/${action}`, { expectedVersion: a.version,
    reason: ['approve', 'cancel', 'return'].includes(action) ? reason.trim() : null, proofRef: ['confirm', 'return'].includes(action) ? proof.trim() : null,
    receivedAt: action === 'confirm' && received ? new Date(received).toISOString() : null })
  const ready = (action: string) => (!['approve', 'cancel', 'return'].includes(action) || reasonOk(reason)) && (!['confirm', 'return'].includes(action) || proof.trim() !== '') && (action !== 'confirm' || received !== '')
  return <aside className="ir-panel ir-side" aria-labelledby="reward-award-title">
    <h2 id="reward-award-title">{a.catalogCode} · {who(c, a.recipientId)}</h2>
    <p><Status t={t} code={a.state}/> <Status t={t} prefix="del_" code={a.deliveryState}/></p>
    <Facts rows={[[t.itemKind, word(t, 'mode_', a.kind)], [t.value, `${a.quantity} × ${money(a.unitValue, a.currency)} = ${money(a.totalValue, a.currency)}`], [t.proofRef, a.proofRef],
      [t.receivedAt, a.receivedAt ? showInstant(c.language, a.receivedAt) : null], [t.financialRefund, t.refundNotHere]]}/>
    <StateMessage kind="info" title={t.dispatchDisabled}>{t.dispatchDisabledText}</StateMessage>
    {a.allowedActions.length > 0 && <>
      {a.allowedActions.some(x => ['approve', 'cancel', 'return'].includes(x)) && <Reason t={t} id="rw-award-reason" value={reason} onChange={setReason}/>}
      {a.allowedActions.some(x => ['confirm', 'return'].includes(x)) && <EnterpriseFormGrid><Input id="rw-award-proof" label={t.proofRef} value={proof} onChange={setProof}/>
        {a.allowedActions.includes('confirm') && <Input id="rw-award-received" label={t.receivedAt} value={received} onChange={setReceived} type="datetime-local"/>}</EnterpriseFormGrid>}
      <EnterpriseActions align="start">{a.allowedActions.map(x => <Button key={x} variant={x === 'approve' ? 'default' : 'outline'} disabled={c.busy || !ready(x)} onClick={() => step(x)}>{word(t, 'act_', x)}</Button>)}</EnterpriseActions></>}
    <History c={c} items={a.history}/>
  </aside>
}

// ---- Appeals (RW-S07) ----------------------------------------------------------------------------------------------------------
function Appeals(c: Ctx) {
  const { t, data } = c, chosen = data.appeals.find(a => a.id === c.selected) ?? null
  return <div className="ir-layout">
    <section className="ir-panel" aria-label={t.tab_appeals}>
      <p className="ir-note">{t.appealsNote}</p>
      {data.appeals.length === 0 ? <StateMessage kind="empty" title={t.noAppeals}>{t.noAppealsText}</StateMessage>
        : <DataTable id="reward-appeals" label={t.tab_appeals} footer={patternText('rowCount', { count: data.appeals.length })}><table className="ir-table"><thead><tr>
            <th scope="col">{t.filedAt}</th><th scope="col">{t.filedBy}</th><th scope="col">{t.state}</th><th scope="col">{t.late}</th></tr></thead>
          <tbody>{data.appeals.map(a => <tr key={a.id} aria-selected={a.id === c.selected}>
            <td><Button variant="link" onClick={() => c.go(rewardHref('appeals', a.id))}>{showInstant(c.language, a.filedAt)}</Button></td><td>{who(c, a.filedBy)}</td>
            <td><Status t={t} code={a.state}/></td><td>{a.late ? t.yes : t.no}</td></tr>)}</tbody></table></DataTable>}
    </section>
    {chosen && <AppealSide key={`${chosen.id}:${chosen.version}`} c={c} appeal={chosen}/>}
  </div>
}
function AppealSide({ c, appeal: a }: { c: Ctx; appeal: Appeal }) {
  const { t } = c, [reason, setReason] = useState(''), [reviewer, setReviewer] = useState(''), [outcome, setOutcome] = useState('UPHELD')
  const step = (action: string, extra: Record<string, unknown>) => c.send('POST', `reward-appeals/${a.id}/commands/${action}`, { expectedVersion: a.version, reviewerAccountId: null, outcome: null, reason: null, ...extra })
  const can = (x: string) => a.allowedActions.includes(x as never)
  return <aside className="ir-panel ir-side" aria-labelledby="reward-appeal-title">
    <h2 id="reward-appeal-title">{t.appeal} · {showInstant(c.language, a.filedAt)}</h2>
    <p><Status t={t} code={a.state}/></p>
    <Facts rows={[[t.reason, a.reason], [t.lateReason, a.late ? a.lateReason : null], [t.reviewer, a.reviewerId ? who(c, a.reviewerId) : null], [t.outcome, a.outcome ? word(t, 'st_', a.outcome) : null],
      [t.decisionReason, a.decisionReason]]}/>
    <p className="ir-note">{t.appealIndependence}</p>
    {can('assign') && <><EnterpriseFormGrid><Choice id="rw-appeal-reviewer" label={t.reviewer} value={reviewer} onChange={setReviewer} options={peopleOptions(c, [a.filedBy])}/></EnterpriseFormGrid>
      <EnterpriseActions align="start"><Button disabled={c.busy || reviewer === ''} onClick={() => step('assign', { reviewerAccountId: reviewer })}>{t.act_assign}</Button></EnterpriseActions></>}
    {(can('resolve') || can('withdraw')) && <Reason t={t} id="rw-appeal-reason" value={reason} onChange={setReason}/>}
    {can('resolve') && <EnterpriseFormGrid><Choice id="rw-appeal-outcome" label={t.outcome} value={outcome} onChange={setOutcome} options={appealOutcomes.map(o => [o, word(t, 'st_', o)] as const)}/></EnterpriseFormGrid>}
    <EnterpriseActions align="start">
      {can('resolve') && <Button disabled={c.busy || !reasonOk(reason)} onClick={() => step('resolve', { outcome, reason: reason.trim() })}>{t.act_resolve}</Button>}
      {can('withdraw') && <Button variant="outline" disabled={c.busy || !reasonOk(reason)} onClick={() => step('withdraw', { reason: reason.trim() })}>{t.act_withdraw}</Button>}
    </EnterpriseActions>
  </aside>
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
    <EnterpriseChrome session={user} vessel={null} language={language} onLanguageChange={setLanguage} onNavigate={go} title={title} mainId="reward-main"/>
    <main id="reward-main" tabIndex={-1} className="ir-page" data-testid={`reward-${route.tab}`}>
      <EnterprisePageHeader eyebrow={t.eyebrow} title={title} description={t.description}/>
      <StateMessage kind="info" title={t.usePolicy}>{t.usePolicyText}</StateMessage>
      <nav className="ir-tabs" aria-label={t.tabs}>{rewardTabs.map(v => <Button key={v} variant={v === route.tab ? 'default' : 'outline'} size="sm" aria-current={v === route.tab ? 'page' : undefined}
        onClick={() => go(rewardHref(v))}>{word(t, 'tab_', v)}</Button>)}</nav>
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
