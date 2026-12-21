import { useCallback, useState, type ReactNode } from 'react'
import { formatInstant } from '../lib/datetime'
import type { Locale } from '../i18n'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import type { Session } from './api'
import { companyRuleApi, companyRuleCommand, emptyRule, everyHolder, listKinds, maxIntervalDays, periods, ruleKey, ruleKinds, restMethods, ruleShape, type CompanyRule, type CompanyRules, type RuleContent, type RuleItem, type RuleKind, type RuleMandate } from './company-rule-api'
import { ruleCopyOf, ruleWord, type RuleCopy } from './CompanyRuleParts'
import { fill } from './AnalyticsShell'
import { EnterpriseActions, EnterpriseField } from './EnterprisePatterns'
import { HrNotice, HrState, useHrCommand, useHrData } from './hr-shared'
import { nextKey } from './management-review-api'
import { personName, reviewCopyOf } from './management-review-view'
import './hr.css'
import { SystemValue } from '../components/CodeLabel'
import { presentTitle } from '../lib/synthetic-text'
import { DefinitionGrid, DefinitionPanel, matchesSearch } from '../components/patterns'

// 54.01 tenant configuration: the rules the sources leave to the company. config.draft enters a version, config.approve of another person approves it.
// The page shows the approved version first; the server decides who may do what.
type Run = ReturnType<typeof useHrCommand>['run']
type Ctx = { c: RuleCopy; language: Locale; list: CompanyRules; disabled: boolean; run: Run; open?: boolean }
type KindRow = { kind: RuleKind; name: string; approved: CompanyRule | undefined; draft: CompanyRule | undefined; past: CompanyRule[] }
const kindRows = (list: CompanyRules, c: RuleCopy): KindRow[] => ruleKinds.map(kind => {
  const rows = list.items.filter(r => r.kind === kind), approved = rows.find(r => r.state === 'APPROVED'), draft = rows.find(r => r.state === 'DRAFT')
  return { kind, name: ruleWord(c, 'kind_' + kind), approved, draft, past: rows.filter(r => r !== approved && r !== draft) }
})
// UAT5 (PO 030 "Ayar ve tanım"): one grid row per rule kind with the version in use and a waiting draft; the kind opens in the side panel
// (versions, new draft, approval by another person). An unconfigured rule stays "not configured", never a default.
export function CompanyRulesPanel({ language, user, offline }: { language: Locale; user: Session | null; offline: boolean }) {
  const c = ruleCopyOf(language), [reload, setReload] = useState(0), refresh = useCallback(() => setReload(n => n + 1), []), data = useHrData('rules:' + reload, companyRuleApi.list), cmd = useHrCommand(user, offline, refresh)
  const t = { ...c.p, code_rule_incomplete: c.p.code_required_fields_missing, code_person_unavailable: c.m.personUnavailable, code_invalid_state: c.p.code_invalid_transition }
  const [selected, setSelected] = useState<RuleKind | null>(null), [query, setQuery] = useState(''), [filter, setFilter] = useState('all')
  const list = data.data, all = list ? kindRows(list, c) : []
  const match = (r: KindRow) => filter === 'missing' ? !r.approved : filter === 'draft' ? !!r.draft : true
  const rows = all.filter(r => match(r) && matchesSearch(query, r.name, r.kind, r.approved?.content.title, r.draft?.content.title)), chosen = all.find(r => r.kind === selected) ?? null
  const ctx = list ? { c, language, list, run: cmd.run, disabled: cmd.busy || offline || cmd.notice === 'uncertain' } : null
  const badge = (r: CompanyRule | undefined, none: ReactNode) => r ? <>{c.r.revision} {r.revision}{r.content.title && <> · {presentTitle(r.content.title)}</>}</> : none
  return <section className="hr-workspace" aria-label={c.title} data-testid="company-rules">
    <h2>{c.title}</h2><p role="note">{c.note}</p>
    <HrNotice t={t} cmd={cmd} offline={offline} reload={() => { cmd.clear(); refresh() }}/>
    {!list || !ctx ? <HrState t={c.p} loading={data.loading} error={data.error} retry={refresh}/>
      : <DefinitionGrid id="company-rules" label={c.title} language={language} rows={rows} total={all.length} rowKey={r => r.kind} selected={selected} onSelect={key => setSelected(key as RuleKind)}
        titleHeader={c.gridKind} rowTitle={r => r.name} search={query} onSearch={setQuery}
        categories={[{ key: 'all', label: c.gridAll, count: all.length }, { key: 'missing', label: c.gridMissing, count: all.filter(r => !r.approved).length }, { key: 'draft', label: c.gridWaiting, count: all.filter(r => r.draft).length }]}
        category={filter} onCategory={setFilter}
        columns={[{ key: 'use', header: c.gridInUse, cell: r => r.approved ? badge(r.approved, null) : <Badge tone="warning" data-state="not-configured">{c.noneApproved}</Badge> },
          { key: 'draft', header: c.gridDraft, cell: r => badge(r.draft, c.gridNone) }]}
        panel={chosen && <DefinitionPanel key={chosen.kind} title={chosen.name} code={<SystemValue value={chosen.kind}/>} onClose={() => setSelected(null)} language={language} testId="company-rule-detail"
          stage={chosen.draft ? 'review' : chosen.approved ? 'published' : 'unknown'} fourEyes={!!chosen.draft && list.canApprove}>
          <Kind row={chosen} ctx={ctx}/></DefinitionPanel>}/>}
  </section>
}

// MD-03 (docs/analysis/product-ux-gap-20261211.md §3): a company list (ports, suppliers, permit work types, required certificates)
// opens as its own Definitions page. The page shows the entries of the version in use in a grid; adding, correcting and removing
// an entry still makes a draft version that another person approves (the same server rules as the panel above).
// DEF-GRID-20261215: with `versionsInPanel` the page places `versions` (versions, draft, approval) in its own side panel instead of under the grid.
export type CompanyRuleKindView = { c: RuleCopy; list: CompanyRules; approved: CompanyRule | undefined; draft: CompanyRule | undefined; disabled: boolean; run: Run; edit: () => void; versions: ReactNode }
export function CompanyRuleKindPanel({ kind, language, user, offline, title, versionsInPanel = false, children }: { kind: RuleKind; language: Locale; user: Session | null; offline: boolean; title: string; versionsInPanel?: boolean; children: (view: CompanyRuleKindView) => ReactNode }) {
  const c = ruleCopyOf(language), [reload, setReload] = useState(0), refresh = useCallback(() => setReload(n => n + 1), []), data = useHrData('rules:' + kind + ':' + reload, companyRuleApi.list), cmd = useHrCommand(user, offline, refresh)
  const t = { ...c.p, code_rule_incomplete: c.p.code_required_fields_missing, code_person_unavailable: c.m.personUnavailable, code_invalid_state: c.p.code_invalid_transition }
  const [open, setOpen] = useState(0), list = data.data, row = list ? kindRows(list, c).find(r => r.kind === kind) : undefined
  const ctx = list ? { c, language, list, run: cmd.run, disabled: cmd.busy || offline || cmd.notice === 'uncertain', open: open > 0 } : null
  const edit = useCallback(() => { setOpen(n => n + 1); requestAnimationFrame(() => document.getElementById('company-list-versions')?.scrollIntoView({ block: 'start' })) }, [])
  return <section className="hr-workspace" aria-label={title} data-testid="company-list" data-kind={kind}>
    <HrNotice t={t} cmd={cmd} offline={offline} reload={() => { cmd.clear(); refresh() }}/>
    {!list || !ctx || !row ? <HrState t={c.p} loading={data.loading} error={data.error} retry={refresh}/>
      : <>{children({ c, list, approved: row.approved, draft: row.draft, disabled: ctx.disabled, run: cmd.run, edit, versions: versionsInPanel ? <Kind row={row} ctx={ctx}/> : null })}
        {!versionsInPanel && <section id="company-list-versions" aria-label={c.p.stateHistory}><Kind key={open} row={row} ctx={ctx}/></section>}</>}
  </section>
}

function Kind({ row: { kind, approved, draft, past, name }, ctx }: { row: KindRow; ctx: Ctx }) {
  const { c, list } = ctx
  return <section className="parameter-cards" aria-label={name} data-kind={kind}>
    {approved ? <Rule rule={approved} ctx={ctx}/> : <p role="status" data-state="not-configured"><Badge tone="warning">{c.noneApproved}</Badge></p>}
    {draft && <Rule key={draft.id + draft.version} rule={draft} ctx={ctx}/>}
    {!draft && list.canDraft && <details className="hr-form" open={ctx.open}><summary>{c.newDraft}</summary><Editor key={approved?.id ?? 'new'} kind={kind} content={approved?.content ?? emptyRule()} rule={null} ctx={ctx}/></details>}
    {past.length > 0 && <details><summary>{c.p.stateHistory}</summary>{past.map(r => <Rule key={r.id} rule={r} ctx={ctx}/>)}</details>}
  </section>
}

// UAT5 times: the reader's local time with the zone written out (U-04), never a raw UTC string.
const when = (iso: string) => formatInstant(iso)
function Rule({ rule: r, ctx }: { rule: CompanyRule; ctx: Ctx }) {
  const { c, language, list, disabled, run } = ctx, x = reviewCopyOf(language), who = (id: string) => personName(id, list.people, x), [reason, setReason] = useState(''), ready = !disabled && reason.trim().length >= 10, field = 'reason-' + r.id
  const decide = (decision: 'APPROVE' | 'WITHDRAW') => void run(companyRuleCommand(`/${r.id}/decision`, { expectedVersion: r.version, contentHash: r.hash, decision, reason: reason.trim() }))
  return <article data-rule-state={r.state}>
    <h4>{presentTitle(r.content.title) ?? c.p.notRecorded} · {c.r.revision} {r.revision} <Badge tone={r.state === 'APPROVED' ? 'info' : r.state === 'DRAFT' ? 'warning' : 'neutral'}>{ruleWord(c, 'st_' + r.state)}</Badge></h4>
    {r.provenance === 'SyntheticUnverified' && <p role="note" data-state="fictional"><Badge tone="warning">{c.fictional}</Badge></p>}
    <Content kind={r.kind} content={r.content} ctx={ctx}/>
    <p><small>{r.actorId ? who(r.actorId) : <span data-writer="example">{c.exampleWriter}</span>} · {when(r.savedAt)}{r.approvedBy && <> · {ruleWord(c, 'st_APPROVED')}: {who(r.approvedBy)} · {when(r.approvedAt!)} · <bdi>{r.approvalReason}</bdi></>}{r.endedAt && <> · {when(r.endedAt)} · <bdi>{r.endReason}</bdi></>}</small></p>
    {r.missing.length > 0 && <><h5>{c.r.blockers}</h5><ul>{r.missing.map(m => <li key={m} data-missing={m}>{missingName(m, r.kind, c)}</li>)}</ul></>}
    {r.canEdit && <details className="hr-form" open={ctx.open}><summary>{c.r.edit}</summary><Editor kind={r.kind} content={r.content} rule={r} ctx={ctx}/></details>}
    {r.state === 'DRAFT' && list.canApprove && r.missing.length === 0 && !r.canApprove && <p role="note" data-state="own-draft">{c.ownDraft}</p>}
    {(r.canApprove || r.canWithdraw) && <><EnterpriseField label={c.r.reason} htmlFor={field}><textarea id={field} rows={2} maxLength={1000} value={reason} onChange={e => setReason(e.target.value)}/></EnterpriseField>
      <EnterpriseActions>{r.canApprove && <Button type="button" disabled={!ready} onClick={() => decide('APPROVE')}>{c.approve}</Button>}{r.canWithdraw && <Button type="button" variant="outline" disabled={!ready} onClick={() => decide('WITHDRAW')}>{c.p.a_WITHDRAW}</Button>}</EnterpriseActions></>}
  </article>
}

const missingName = (code: string, kind: RuleKind, c: RuleCopy) => ({ title: c.r.fieldTitle, basis: c.basis, validity: labelsOf(kind, c).validity, require_departure: c.requireDeparture, minimum_present: labelsOf(kind, c).minimum, covered: labelsOf(kind, c).covered, answer_service: c.answerServices, period: labelsOf(kind, c).period, ...(kind === 'CREW_REST_RULE' ? { limits: c.restHint } : {}), ...(kind === 'CYBER_SEVERITY_SCALE' ? { measures: c.mi_levels, areas: c.mi_levels } : kind === 'CYBER_REQUIRED_CONTROLS' ? { areas: c.mi_controls } : {}) } as Readonly<Record<string, string>>)[code] ?? ruleWord(c, 'mi_' + code)
const approvalName = (a: string, c: RuleCopy) => a === 'PLAN' ? c.m.plan : a === 'MINUTES' ? c.m.minutes : a === 'COMPLETION' || a === 'CLOSE' || a.startsWith('CARGO_') || a.startsWith('CYBER_') ? ruleWord(c, 'ap_' + a) : (c.m as Readonly<Record<string, string>>)['dk_' + a] ?? a
const inputName = (kind: RuleKind, input: string, language: Locale) => kind === 'CARGO_RULE_SET' ? (ruleCopyOf(language).papers as Readonly<Record<string, string>>)['d_' + input] ?? input
  : kind === 'COPILOT_USE_RULE' ? ruleWord(ruleCopyOf(language), 'sv_' + input) : (reviewCopyOf(language).input as Readonly<Record<string, string>>)[input] ?? input
// The same four fields mean something else in some kinds; the label says what.
const labelsOf = (kind: RuleKind, c: RuleCopy) => ({ covered: kind === 'CARGO_RULE_SET' ? c.coveredCargo : kind === 'SAFETY_CULTURE_METHOD' ? c.coveredReports : kind === 'COPILOT_USE_RULE' ? c.coveredRecords : kind === 'CYBER_REQUIRED_CONTROLS' ? c.restoreLevels : kind === 'CREW_HANDOVER_RULE' ? c.acceptUnknown : kind === 'CYBER_INVENTORY_RULE' ? c.inventoryAllowed : c.acceptable,
  inputs: kind === 'CARGO_RULE_SET' ? c.requiredPapers : kind === 'COPILOT_USE_RULE' ? c.answerServices : c.requiredInputs, minimum: kind === 'SAFETY_CULTURE_METHOD' ? c.minimumGroup : kind === 'CUSTOMER_VALUE_METHOD' ? c.minimumSample : c.minimumPresent,
  validity: kind === 'CARGO_RULE_SET' ? c.cargoValidity : kind === 'CYBER_RESPONSE_METHOD' || kind === 'CREW_HANDOVER_RULE' ? c.approvalValidity : kind === 'CYBER_CLOSURE_RULE' ? c.monitoringMinutes : kind === 'TUG_WEATHER_LIMITS' ? c.weatherAge : c.validity, items: kind === 'GOVERNANCE_REVIEW_POLICY' ? c.m.requiredAgenda : ruleShape[kind].measured ? c.definitions : kind === 'CYBER_SEVERITY_SCALE' ? c.levels : kind === 'CONFIDENTIAL_REPORTING_RULE' ? c.texts : ruleShape[kind].interval ? c.intervals : kind === 'TUG_WEATHER_LIMITS' || kind === 'CREW_REST_RULE' ? c.limits : c.items,
  item: kind === 'GOVERNANCE_REVIEW_POLICY' ? c.r.fieldTitle : ruleShape[kind].measured || kind === 'CYBER_SEVERITY_SCALE' ? c.definition : kind === 'CONFIDENTIAL_REPORTING_RULE' ? c.textLine : ruleShape[kind].interval ? c.intervalReason : kind === 'TUG_WEATHER_LIMITS' || kind === 'CREW_REST_RULE' ? c.limit : c.question, area: ruleShape[kind].measured ? c.measure : kind === 'CYBER_SEVERITY_SCALE' ? c.level : kind === 'REQUIRED_CERTIFICATES' ? c.vessels : kind === 'DRILL_INTERVAL_RULE' ? c.scenario : c.area,
  period: ruleShape[kind].aged ? c.oldest : c.period, days: kind === 'CYBER_INVENTORY_RULE' ? c.maxAgeDays : c.intervalDays })
const independence = [['chairMayApproveMinutes', 'chairMay'], ['participantMayDecide', 'participantMay'], ['verifierMayEvaluate', 'verifierMay']] as const
const mandateName = (m: RuleMandate, ctx: Ctx) => m.personId ? personName(m.personId, ctx.list.people, reviewCopyOf(ctx.language)) : m.role === everyHolder ? ctx.c.holder : m.role ? roleName(m.role, ctx.c) : ctx.c.p.notRecorded
const roleName = (role: string, c: RuleCopy) => (c.roles as Readonly<Record<string, string>>)['bundle_' + role] ?? role

function Content({ kind, content: v, ctx }: { kind: RuleKind; content: RuleContent; ctx: Ctx }) {
  const { c, language } = ctx, shape = ruleShape[kind], l = labelsOf(kind, c), none = c.p.notRecorded, yes = (b: boolean | null) => b === null ? none : b ? c.r.yes : c.r.no
  const facts: [string, ReactNode][] = [[c.basis, v.basis ?? none]]
  if (shape.validity) facts.push([l.validity, v.validityMinutes ?? none])
  if (shape.covered) facts.push([l.covered, v.acceptableAreas.map(a => ruleWord(c, 'ar_' + a)).join(', ') || c.p.none])
  if (kind === 'VOYAGE_CLOSURE_RULE') facts.push([c.requireDeparture, yes(v.requireDeparture)])
  if (shape.minimum) facts.push([l.minimum, v.minimumPresent ?? none])
  if (shape.measured || shape.aged) facts.push([l.period, v.periodMonths ?? none])
  if (shape.objectives) facts.push([c.recoveryMinutes, v.recoveryMinutes ?? none], [c.dataLossMinutes, v.dataLossMinutes ?? none])
  if (shape.inputs) facts.push([l.inputs, v.requiredInputs.map(i => inputName(kind, i, language)).join(', ') || c.p.none])
  if (kind === 'COPILOT_USE_RULE') facts.push([c.model, <ModelValue model={v.model ?? null} ctx={ctx}/>])
  if (kind === 'GOVERNANCE_INDEPENDENCE_POLICY') facts.push(...independence.map(([key, label]): [string, ReactNode] => [c[label], yes(v[key])]))
  return <><dl className="hr-facts">{facts.map(([label, value]) => <div key={label}><dt>{label}</dt><dd>{value}</dd></div>)}</dl>
    {v.items.length > 0 && <><h5>{listKinds.includes(kind) ? c.entries : l.items}</h5><ol>{v.items.map(i => <li key={i.key}><SystemValue value={i.key}/> {shape.control && <>{i.control ?? none} · </>}{restMethods.some(m => m === i.text) && i.area === 'REST_COUNT_METHOD' ? ruleWord(c, 'rm_' + i.text) : i.text ?? none}<small>{i.area && <> · {ruleWord(c, 'ar_' + i.area)}</>}{i.required !== null && <> · {i.required ? c.r.required : c.optional}</>}{i.allowNotApplicable && <> · {c.allowNa}</>}{i.intervalDays != null && <> · {l.days}: {i.intervalDays}</>}</small></li>)}</ol></>}
    {v.mandates.length > 0 && <><h5>{c.mandates}</h5><ul>{v.mandates.map((m, n) => <li key={n}>{mandateName(m, ctx)}: {m.approvals.map(a => approvalName(a, c)).join(', ') || none}</li>)}</ul></>}</>
}

// UAT5-COPILOT-MODEL: the model a rule chose, the server default when it chose none, and a warning when the server no longer offers it.
function ModelValue({ model, ctx: { c, list } }: { model: string | null; ctx: Ctx }) {
  if (model === null) return <span data-model="server-default">{list.copilot.defaultModel ? fill(c.serverDefaultNamed, { model: list.copilot.defaultModel }) : c.serverDefault}</span>
  return <><bdi dir="ltr" data-model={model}>{model}</bdi>{!list.copilot.models.includes(model) && <> <Badge tone="warning" data-state="model-unavailable">{c.modelUnavailable}</Badge></>}</>
}
// Only the models of the configured service, plus "server default". A model that left the catalogue stays visible so that it can be replaced.
function ModelSelect({ id, model, ctx: { c, list }, change }: { id: string; model: string | null; ctx: Ctx; change: (model: string | null) => void }) {
  const { models, defaultModel } = list.copilot, gone = model !== null && !models.includes(model)
  return <EnterpriseField label={c.model} htmlFor={id + '-model'}><select id={id + '-model'} value={model ?? ''} aria-invalid={gone} aria-describedby={id + '-model-hint'} onChange={e => change(e.target.value === '' ? null : e.target.value)}>
      <option value="">{defaultModel ? fill(c.serverDefaultNamed, { model: defaultModel }) : c.serverDefault}</option>{models.map(m => <option key={m} value={m}>{m}</option>)}
      {gone && <option value={model}>{model} · {c.modelUnavailable}</option>}</select>
    <small id={id + '-model-hint'}>{models.length === 0 ? c.noModels : c.modelHint}</small></EnterpriseField>
}

const codesValid = (items: readonly RuleItem[]) => items.every(i => ruleKey.test(i.key)) && new Set(items.map(i => i.key)).size === items.length
// A company list has codes and names, and some lists say what an entry is for. The code stays the same when a name is corrected, so saved records keep their link.
function Entries({ id, kind, items, c, change }: { id: string; kind: RuleKind; items: RuleItem[]; c: RuleCopy; change: (items: RuleItem[]) => void }) {
  const edit = (n: number, patch: Partial<RuleItem>) => change(items.map((i, at) => at === n ? { ...i, ...patch } : i)), { areas, control } = ruleShape[kind], l = labelsOf(kind, c)
  return <><h5>{c.entries}</h5><p><small id={id + '-codes'}>{c.codeHint}</small></p>
    {items.map((i, n) => <fieldset key={n}><legend>{n + 1}</legend>
      <EnterpriseField label={c.entryCode} htmlFor={`${id}-c${n}`}><input id={`${id}-c${n}`} maxLength={40} aria-describedby={id + '-codes'} aria-invalid={!ruleKey.test(i.key) || items.some((o, at) => at !== n && o.key === i.key)} value={i.key} onChange={e => edit(n, { key: e.target.value.toUpperCase() })}/></EnterpriseField>
      {control && <EnterpriseField label={c.controlTitle} htmlFor={`${id}-t${n}`}><input id={`${id}-t${n}`} maxLength={200} value={i.control ?? ''} onChange={e => edit(n, { control: tidy(e.target.value) })}/></EnterpriseField>}
      {areas && <EnterpriseField label={l.area} htmlFor={`${id}-a${n}`}><select id={`${id}-a${n}`} value={i.area ?? ''} onChange={e => edit(n, { area: tidy(e.target.value) })}><option value="">{c.p.choose}</option>{areas.map(a => <option key={a} value={a}>{ruleWord(c, 'ar_' + a)}</option>)}</select></EnterpriseField>}
      <EnterpriseField label={control ? c.evidenceTitle : c.entryName} htmlFor={`${id}-n${n}`}><input id={`${id}-n${n}`} maxLength={200} value={i.text ?? ''} onChange={e => edit(n, { text: tidy(e.target.value) })}/></EnterpriseField>
      <Button type="button" variant="outline" size="sm" onClick={() => change(items.filter((_, at) => at !== n))}>{c.r.remove}: {i.key || n + 1}</Button></fieldset>)}
    {items.length < 500 && <EnterpriseActions><Button type="button" variant="outline" onClick={() => change([...items, { key: '', text: null, area: null, required: null, allowNotApplicable: null }])}>{c.addEntry}</Button></EnterpriseActions>}</>
}

const tidy = (value: string) => value.trim() === '' ? null : value
function Editor({ kind, content, rule, ctx }: { kind: RuleKind; content: RuleContent; rule: CompanyRule | null; ctx: Ctx }) {
  const { c, language, list, disabled, run } = ctx, [v, setContent] = useState(() => structuredClone(content)), [id] = useState(() => rule?.id ?? crypto.randomUUID()), set = (patch: Partial<RuleContent>) => setContent(current => ({ ...current, ...patch }))
  const shape = ruleShape[kind], l = labelsOf(kind, c), review = kind === 'GOVERNANCE_REVIEW_POLICY', areas = shape.areas ?? null, items = !listKinds.includes(kind) && (areas !== null || review || kind === 'VOYAGE_CLOSURE_RULE' || kind === 'CREW_HANDOVER_RULE' || kind === 'TUG_JOB_CLOSURE_RULE' || kind === 'IDEA_EVALUATION_METHOD'), notApplicable = shape.notApplicable === true
  const tri = (name: string, label: string, value: boolean | null, change: (value: boolean | null) => void) => <EnterpriseField label={label} htmlFor={`${id}-${name}`}><select id={`${id}-${name}`} value={value === null ? '' : value ? 'yes' : 'no'}
    onChange={e => change(e.target.value === '' ? null : e.target.value === 'yes')}><option value="">{c.p.choose}</option><option value="yes">{c.r.yes}</option><option value="no">{c.r.no}</option></select></EnterpriseField>
  const number = (name: 'validityMinutes' | 'minimumPresent' | 'recoveryMinutes' | 'dataLossMinutes', label: string, min: number, max: number) => <EnterpriseField label={label} htmlFor={`${id}-${name}`}><input id={`${id}-${name}`} type="number" min={min} max={max} value={v[name] ?? ''}
    onChange={e => set({ [name]: e.target.value === '' ? null : e.target.valueAsNumber })}/></EnterpriseField>
  const boxes = (legend: string, all: readonly string[], chosen: string[], label: (value: string) => string, change: (next: string[]) => void) => <fieldset><legend>{legend}</legend>{all.map(a => <label key={a} className="parameter-check"><input type="checkbox" checked={chosen.includes(a)}
    onChange={e => change(e.target.checked ? [...chosen, a] : chosen.filter(x => x !== a))}/>{label(a)}</label>)}</fieldset>
  const item = (key: string, patch: Partial<RuleItem>) => set({ items: v.items.map(i => i.key === key ? { ...i, ...patch } : i) }), mandate = (n: number, patch: Partial<RuleMandate>) => set({ mandates: v.mandates.map((m, i) => i === n ? { ...m, ...patch } : m) })
  const ranged = (value: number | null, min: number, max: number) => value === null || Number.isInteger(value) && value >= min && value <= max, x = reviewCopyOf(language)
  const holders = v.mandates.map(m => m.personId ?? m.role).filter(Boolean), valid = ranged(v.validityMinutes, 5, shape.validity ?? 0) && ranged(v.minimumPresent, shape.minimum ?? 1, 200) && ranged(v.recoveryMinutes ?? null, 1, 525600) && ranged(v.dataLossMinutes ?? null, 1, 525600) && new Set(holders).size === holders.length && (!listKinds.includes(kind) || codesValid(v.items)) && v.items.every(i => ranged(i.intervalDays ?? null, 1, maxIntervalDays)) && v.items.length <= (shape.maxItems ?? 500) &&
    (v.model == null || list.copilot.models.includes(v.model))
  const save = () => void run(companyRuleCommand('', { id, kind, expectedVersion: rule?.version ?? null, content: { ...v, title: v.title?.trim() || null, basis: v.basis?.trim() || null, items: v.items.map(i => ({ ...i, text: i.text?.trim() || null, ...(i.control === undefined ? {} : { control: i.control?.trim() || null }) })) } }))
  return <form className="parameter-form" aria-label={`${rule ? c.r.edit : c.newDraft}: ${ruleWord(c, 'kind_' + kind)}`} noValidate onSubmit={e => { e.preventDefault(); if (valid && !disabled) save() }}>
    <EnterpriseField label={c.r.fieldTitle} htmlFor={id + '-title'}><input id={id + '-title'} maxLength={200} value={v.title ?? ''} onChange={e => set({ title: tidy(e.target.value) })}/></EnterpriseField>
    <EnterpriseField label={c.basis} htmlFor={id + '-basis'}><textarea id={id + '-basis'} rows={3} maxLength={4000} aria-describedby={id + '-basis-hint'} value={v.basis ?? ''} onChange={e => set({ basis: tidy(e.target.value) })}/><small id={id + '-basis-hint'}>{c.basisHint}</small></EnterpriseField>
    {shape.validity && number('validityMinutes', l.validity, 5, shape.validity)}
    {shape.covered && boxes(l.covered, shape.covered, v.acceptableAreas, a => ruleWord(c, 'ar_' + a), acceptableAreas => set({ acceptableAreas }))}
    {kind === 'ARRIVAL_CHECKLIST' && <p><small>{c.acceptableHint}</small></p>}{kind === 'COPILOT_USE_RULE' && <p role="note"><small>{c.serviceHint}</small></p>}{kind === 'SAFETY_CULTURE_METHOD' && <p role="note"><small>{c.groupHint}</small></p>}
    {kind === 'VOYAGE_CLOSURE_RULE' && tri('departure', c.requireDeparture, v.requireDeparture, requireDeparture => set({ requireDeparture }))}
    {shape.minimum && number('minimumPresent', l.minimum, shape.minimum, 200)}
    {shape.measured || shape.aged ? <EnterpriseField label={l.period} htmlFor={id + '-period'}><select id={id + '-period'} value={v.periodMonths ?? ''} onChange={e => set({ periodMonths: e.target.value === '' ? null : Number(e.target.value) })}><option value="">{c.p.choose}</option>{periods.map(n => <option key={n} value={n}>{n}</option>)}</select></EnterpriseField> : null}
    {shape.objectives && <>{number('recoveryMinutes', c.recoveryMinutes, 1, 525600)}{number('dataLossMinutes', c.dataLossMinutes, 1, 525600)}<p><small>{c.controlsHint}</small></p></>}
    {kind === 'REQUIRED_CERTIFICATES' && <p><small>{c.certificatesHint}</small></p>}{kind === 'CYBER_INVENTORY_RULE' && <p role="note"><small>{c.inventoryHint}</small></p>}{kind === 'TUG_WEATHER_LIMITS' && <p role="note"><small>{c.weatherHint} {c.observationHint}</small></p>}{kind === 'CREW_REST_RULE' && <><p role="note"><small>{c.restHint}</small></p><p role="note" id={id + '-shortest-hint'}><small>{c.restShortestHint}</small></p><p role="note" id={id + '-method-hint'}><small>{c.restMethodHint}</small></p></>}{kind === 'REQUIRED_EVIDENCE' && <p><small>{c.evidenceHint}</small></p>}{kind === 'CREW_HANDOVER_RULE' && <><p><small>{c.unknownHint}</small></p><p role="note"><small>{c.travelHint}</small></p></>}
    {shape.inputs && boxes(l.inputs, shape.inputs, v.requiredInputs, i => inputName(kind, i, language), requiredInputs => set({ requiredInputs }))}
    {kind === 'COPILOT_USE_RULE' && <ModelSelect id={id} model={v.model ?? null} ctx={ctx} change={model => set({ model })}/>}
    {kind === 'GOVERNANCE_INDEPENDENCE_POLICY' && independence.map(([key, label]) => <div key={key}>{tri(key, c[label], v[key], value => set({ [key]: value }))}</div>)}
    {items && <><h5>{l.items}</h5>{v.items.map(i => <fieldset key={i.key}><legend>{i.key}</legend>
      <EnterpriseField label={i.area === 'REST_COUNT_METHOD' || i.area === 'REST_COUNT_REFERENCE' || i.area === 'REST_SHORTEST_PERIOD_HOURS' ? ruleWord(c, 'ar_' + i.area) : l.item} htmlFor={`${id}-${i.key}`}>{i.area === 'REST_COUNT_METHOD'
        ? <select id={`${id}-${i.key}`} value={i.text ?? ''} aria-describedby={id + '-method-hint'} onChange={e => item(i.key, { text: tidy(e.target.value) })}><option value="">{c.p.choose}</option>{restMethods.map(m => <option key={m} value={m}>{ruleWord(c, 'rm_' + m)}</option>)}</select>
        : <input id={`${id}-${i.key}`} maxLength={200} aria-describedby={i.area === 'REST_SHORTEST_PERIOD_HOURS' ? id + '-shortest-hint' : undefined} value={i.text ?? ''} onChange={e => item(i.key, { text: tidy(e.target.value) })}/>}</EnterpriseField>
      {areas && <EnterpriseField label={l.area} htmlFor={`${id}-${i.key}-area`}><select id={`${id}-${i.key}-area`} value={i.area ?? ''} onChange={e => { const area = tidy(e.target.value); item(i.key, { area, ...((area === 'REST_COUNT_METHOD') === (i.area === 'REST_COUNT_METHOD') ? {} : { text: null }) }) }}><option value="">{c.p.choose}</option>{areas.map(a => <option key={a} value={a}>{ruleWord(c, 'ar_' + a)}</option>)}</select></EnterpriseField>}
      {ruleShape[kind].interval && <EnterpriseField label={l.days} htmlFor={`${id}-${i.key}-days`}><input id={`${id}-${i.key}-days`} type="number" min={1} max={maxIntervalDays} step={1} value={i.intervalDays ?? ''} onChange={e => item(i.key, { intervalDays: e.target.value === '' ? null : Number(e.target.value) })}/></EnterpriseField>}
      {shape.required && tri(i.key + '-required', c.r.required, i.required, required => item(i.key, { required }))}{notApplicable && tri(i.key + '-na', c.allowNa, i.allowNotApplicable, allowNotApplicable => item(i.key, { allowNotApplicable }))}
      <Button type="button" variant="outline" size="sm" onClick={() => set({ items: v.items.filter(o => o.key !== i.key) })}>{c.r.remove}: {i.key}</Button></fieldset>)}
      {v.items.length < (shape.maxItems ?? 100) && <EnterpriseActions><Button type="button" variant="outline" onClick={() => set({ items: [...v.items, { key: nextKey('Q', [...content.items, ...v.items].map(i => i.key)), text: null, area: null, required: null, allowNotApplicable: null }] })}>{review ? c.m.addAgenda : shape.measured ? c.addMeasure : kind === 'CYBER_SEVERITY_SCALE' ? c.addLevel : kind === 'CONFIDENTIAL_REPORTING_RULE' ? c.addText : kind === 'DRILL_INTERVAL_RULE' || kind === 'CYBER_INVENTORY_RULE' ? c.addInterval : kind === 'TUG_WEATHER_LIMITS' || kind === 'CREW_REST_RULE' ? c.addLimit : c.addItem}</Button></EnterpriseActions>}</>}
    {listKinds.includes(kind) && <Entries id={id} kind={kind} items={v.items} c={c} change={items => set({ items })}/>}
    {shape.approvals && <><h5>{c.mandates}</h5><p><small>{c.m.personNote}</small></p>{v.mandates.map((m, n) => <fieldset key={n}><legend>{c.mandates} {n + 1}</legend>
      <EnterpriseField label={c.holderLabel} htmlFor={`${id}-m${n}`}><select id={`${id}-m${n}`} value={m.personId ?? m.role ?? ''} onChange={e => { const value = e.target.value; mandate(n, list.people.some(p => p.id === value) ? { personId: value, role: null } : { personId: null, role: value || null }) }}>
        <option value="">{c.p.choose}</option><option value={everyHolder}>{c.holder}</option>{list.roles.map(r => <option key={r} value={r}>{roleName(r, c)}</option>)}
        {list.people.map(p => <option key={p.id} value={p.id}>{personName(p.id, list.people, x)}</option>)}{m.personId && !list.people.some(p => p.id === m.personId) && <option value={m.personId}>{m.personId.slice(0, 8)}</option>}</select></EnterpriseField>
      {boxes(c.mayApprove, shape.approvals!, m.approvals, a => approvalName(a, c), approvals => mandate(n, { approvals }))}
      <Button type="button" variant="outline" size="sm" onClick={() => set({ mandates: v.mandates.filter((_, i) => i !== n) })}>{c.r.remove}: {n + 1}</Button></fieldset>)}
      {v.mandates.length < 200 && <EnterpriseActions><Button type="button" variant="outline" onClick={() => set({ mandates: [...v.mandates, { role: null, personId: null, approvals: [] }] })}>{c.addMandate}</Button></EnterpriseActions>}</>}
    <EnterpriseActions layout="form"><Button type="submit" disabled={disabled || !valid}>{c.r.save}</Button></EnterpriseActions>
  </form>
}
