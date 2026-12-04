import { useCallback, useState, type ReactNode } from 'react'
import type { Locale } from '../i18n'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import type { Session } from './api'
import { arrivalAreas, companyRuleApi, companyRuleCommand, emptyRule, everyHolder, listKinds, mocAreas, ruleApprovals, ruleInputs, ruleKey, ruleKinds, type CompanyRule, type CompanyRules, type RuleContent, type RuleItem, type RuleKind, type RuleMandate } from './company-rule-api'
import { ruleCopyOf, ruleWord, type RuleCopy } from './CompanyRuleParts'
import { EnterpriseActions, EnterpriseField } from './EnterprisePatterns'
import { HrNotice, HrState, useHrCommand, useHrData } from './hr-shared'
import { nextKey } from './management-review-api'
import { personName, reviewCopyOf } from './management-review-view'
import './hr.css'

// 54.01 tenant configuration: the rules the sources leave to the company. config.draft enters a version, config.approve of another person approves it.
// The page shows the approved version first; the server decides who may do what.
type Run = ReturnType<typeof useHrCommand>['run']
type Ctx = { c: RuleCopy; language: Locale; list: CompanyRules; disabled: boolean; run: Run }
export function CompanyRulesPanel({ language, user, offline }: { language: Locale; user: Session | null; offline: boolean }) {
  const c = ruleCopyOf(language), [reload, setReload] = useState(0), refresh = useCallback(() => setReload(n => n + 1), []), data = useHrData('rules:' + reload, companyRuleApi.list), cmd = useHrCommand(user, offline, refresh)
  const t = { ...c.p, code_rule_incomplete: c.p.code_required_fields_missing, code_person_unavailable: c.m.personUnavailable, code_invalid_state: c.p.code_invalid_transition }
  const list = data.data
  return <section className="hr-workspace" aria-label={c.title} data-testid="company-rules">
    <h2>{c.title}</h2><p role="note">{c.note}</p>
    <HrNotice t={t} cmd={cmd} offline={offline} reload={() => { cmd.clear(); refresh() }}/>
    {!list ? <HrState t={c.p} loading={data.loading} error={data.error} retry={refresh}/> : ruleKinds.map(kind => <Kind key={kind} kind={kind} ctx={{ c, language, list, run: cmd.run, disabled: cmd.busy || offline || cmd.notice === 'uncertain' }}/>)}
  </section>
}

function Kind({ kind, ctx }: { kind: RuleKind; ctx: Ctx }) {
  const { c, list } = ctx, rows = list.items.filter(r => r.kind === kind), approved = rows.find(r => r.state === 'APPROVED'), draft = rows.find(r => r.state === 'DRAFT'), past = rows.filter(r => r !== approved && r !== draft), name = ruleWord(c, 'kind_' + kind)
  return <section className="parameter-cards" aria-label={name} data-kind={kind}><h3>{name}</h3>
    {approved ? <Rule rule={approved} ctx={ctx}/> : <p role="status" data-state="not-configured"><Badge tone="warning">{c.noneApproved}</Badge></p>}
    {draft && <Rule key={draft.id + draft.version} rule={draft} ctx={ctx}/>}
    {!draft && list.canDraft && <details className="hr-form"><summary>{c.newDraft}</summary><Editor key={approved?.id ?? 'new'} kind={kind} content={approved?.content ?? emptyRule()} rule={null} ctx={ctx}/></details>}
    {past.length > 0 && <details><summary>{c.p.stateHistory}</summary>{past.map(r => <Rule key={r.id} rule={r} ctx={ctx}/>)}</details>}
  </section>
}

const when = (iso: string) => iso.slice(0, 16).replace('T', ' ') + 'Z'
function Rule({ rule: r, ctx }: { rule: CompanyRule; ctx: Ctx }) {
  const { c, language, list, disabled, run } = ctx, x = reviewCopyOf(language), who = (id: string) => personName(id, list.people, x), [reason, setReason] = useState(''), ready = !disabled && reason.trim().length >= 10, field = 'reason-' + r.id
  const decide = (decision: 'APPROVE' | 'WITHDRAW') => void run(companyRuleCommand(`/${r.id}/decision`, { expectedVersion: r.version, contentHash: r.hash, decision, reason: reason.trim() }))
  return <article data-rule-state={r.state}>
    <h4>{r.content.title ?? c.p.notRecorded} · {c.r.revision} {r.revision} <Badge tone={r.state === 'APPROVED' ? 'info' : r.state === 'DRAFT' ? 'warning' : 'neutral'}>{ruleWord(c, 'st_' + r.state)}</Badge></h4>
    {r.provenance === 'SyntheticUnverified' && <p role="note" data-state="fictional"><Badge tone="warning">{c.fictional}</Badge></p>}
    <Content kind={r.kind} content={r.content} ctx={ctx}/>
    <p><small>{who(r.actorId)} · {when(r.savedAt)}{r.approvedBy && <> · {ruleWord(c, 'st_APPROVED')}: {who(r.approvedBy)} · {when(r.approvedAt!)} · <bdi>{r.approvalReason}</bdi></>}{r.endedAt && <> · {when(r.endedAt)} · <bdi>{r.endReason}</bdi></>}</small></p>
    {r.missing.length > 0 && <><h5>{c.r.blockers}</h5><ul>{r.missing.map(m => <li key={m} data-missing={m}>{missingName(m, c)}</li>)}</ul></>}
    {r.canEdit && <details className="hr-form"><summary>{c.r.edit}</summary><Editor kind={r.kind} content={r.content} rule={r} ctx={ctx}/></details>}
    {r.state === 'DRAFT' && list.canApprove && r.missing.length === 0 && !r.canApprove && <p role="note" data-state="own-draft">{c.ownDraft}</p>}
    {(r.canApprove || r.canWithdraw) && <><EnterpriseField label={c.r.reason} htmlFor={field}><textarea id={field} rows={2} maxLength={1000} value={reason} onChange={e => setReason(e.target.value)}/></EnterpriseField>
      <EnterpriseActions>{r.canApprove && <Button type="button" disabled={!ready} onClick={() => decide('APPROVE')}>{c.approve}</Button>}{r.canWithdraw && <Button type="button" variant="outline" disabled={!ready} onClick={() => decide('WITHDRAW')}>{c.p.a_WITHDRAW}</Button>}</EnterpriseActions></>}
  </article>
}

const missingName = (code: string, c: RuleCopy) => ({ title: c.r.fieldTitle, basis: c.basis, validity: c.validity, require_departure: c.requireDeparture, minimum_present: c.minimumPresent } as Readonly<Record<string, string>>)[code] ?? ruleWord(c, 'mi_' + code)
const approvalName = (a: string, c: RuleCopy) => a === 'PLAN' ? c.m.plan : a === 'MINUTES' ? c.m.minutes : a === 'COMPLETION' || a === 'CLOSE' ? ruleWord(c, 'ap_' + a) : (c.m as Readonly<Record<string, string>>)['dk_' + a] ?? a
const inputName = (kind: string, language: Locale) => (reviewCopyOf(language).input as Readonly<Record<string, string>>)[kind] ?? kind
const independence = [['chairMayApproveMinutes', 'chairMay'], ['participantMayDecide', 'participantMay'], ['verifierMayEvaluate', 'verifierMay']] as const
const mandateName = (m: RuleMandate, ctx: Ctx) => m.personId ? personName(m.personId, ctx.list.people, reviewCopyOf(ctx.language)) : m.role === everyHolder ? ctx.c.holder : m.role ? roleName(m.role, ctx.c) : ctx.c.p.notRecorded
const roleName = (role: string, c: RuleCopy) => (c.roles as Readonly<Record<string, string>>)['bundle_' + role] ?? role

function Content({ kind, content: v, ctx }: { kind: RuleKind; content: RuleContent; ctx: Ctx }) {
  const { c, language } = ctx, none = c.p.notRecorded, yes = (b: boolean | null) => b === null ? none : b ? c.r.yes : c.r.no
  const facts: [string, ReactNode][] = [[c.basis, v.basis ?? none]]
  if (kind === 'ARRIVAL_CHECKLIST') facts.push([c.validity, v.validityMinutes ?? none], [c.acceptable, v.acceptableAreas.map(a => ruleWord(c, 'ar_' + a)).join(', ') || c.p.none])
  if (kind === 'VOYAGE_CLOSURE_RULE') facts.push([c.requireDeparture, yes(v.requireDeparture)])
  if (kind === 'GOVERNANCE_REVIEW_POLICY') facts.push([c.minimumPresent, v.minimumPresent ?? none], [c.requiredInputs, v.requiredInputs.map(i => inputName(i, language)).join(', ') || c.p.none])
  if (kind === 'GOVERNANCE_INDEPENDENCE_POLICY') facts.push(...independence.map(([key, label]): [string, ReactNode] => [c[label], yes(v[key])]))
  return <><dl className="hr-facts">{facts.map(([label, value]) => <div key={label}><dt>{label}</dt><dd>{value}</dd></div>)}</dl>
    {v.items.length > 0 && <><h5>{listKinds.includes(kind) ? c.entries : kind === 'GOVERNANCE_REVIEW_POLICY' ? c.m.requiredAgenda : c.items}</h5><ol>{v.items.map(i => <li key={i.key}><code>{i.key}</code> {i.text ?? none}<small>{i.area && <> · {ruleWord(c, 'ar_' + i.area)}</>}{i.required !== null && <> · {i.required ? c.r.required : c.optional}</>}{i.allowNotApplicable && <> · {c.allowNa}</>}</small></li>)}</ol></>}
    {v.mandates.length > 0 && <><h5>{c.mandates}</h5><ul>{v.mandates.map((m, n) => <li key={n}>{mandateName(m, ctx)}: {m.approvals.map(a => approvalName(a, c)).join(', ') || none}</li>)}</ul></>}</>
}

const codesValid = (items: readonly RuleItem[]) => items.every(i => ruleKey.test(i.key)) && new Set(items.map(i => i.key)).size === items.length
// A company list has only codes and names. The code stays the same when a name is corrected, so saved records keep their link.
function Entries({ id, items, c, change }: { id: string; items: RuleItem[]; c: RuleCopy; change: (items: RuleItem[]) => void }) {
  const edit = (n: number, patch: Partial<RuleItem>) => change(items.map((i, at) => at === n ? { ...i, ...patch } : i))
  return <><h5>{c.entries}</h5><p><small id={id + '-codes'}>{c.codeHint}</small></p>
    {items.map((i, n) => <fieldset key={n}><legend>{n + 1}</legend>
      <EnterpriseField label={c.entryCode} htmlFor={`${id}-c${n}`}><input id={`${id}-c${n}`} maxLength={40} aria-describedby={id + '-codes'} aria-invalid={!ruleKey.test(i.key) || items.some((o, at) => at !== n && o.key === i.key)} value={i.key} onChange={e => edit(n, { key: e.target.value.toUpperCase() })}/></EnterpriseField>
      <EnterpriseField label={c.entryName} htmlFor={`${id}-n${n}`}><input id={`${id}-n${n}`} maxLength={200} value={i.text ?? ''} onChange={e => edit(n, { text: tidy(e.target.value) })}/></EnterpriseField>
      <Button type="button" variant="outline" size="sm" onClick={() => change(items.filter((_, at) => at !== n))}>{c.r.remove}: {i.key || n + 1}</Button></fieldset>)}
    {items.length < 500 && <EnterpriseActions><Button type="button" variant="outline" onClick={() => change([...items, { key: '', text: null, area: null, required: null, allowNotApplicable: null }])}>{c.addEntry}</Button></EnterpriseActions>}</>
}

const tidy = (value: string) => value.trim() === '' ? null : value
function Editor({ kind, content, rule, ctx }: { kind: RuleKind; content: RuleContent; rule: CompanyRule | null; ctx: Ctx }) {
  const { c, language, list, disabled, run } = ctx, [v, setContent] = useState(() => structuredClone(content)), [id] = useState(() => rule?.id ?? crypto.randomUUID()), set = (patch: Partial<RuleContent>) => setContent(current => ({ ...current, ...patch }))
  const review = kind === 'GOVERNANCE_REVIEW_POLICY', areas = kind === 'MOC_IMPACT_METHOD' ? mocAreas : kind === 'ARRIVAL_CHECKLIST' ? arrivalAreas : null, items = areas !== null || review || kind === 'VOYAGE_CLOSURE_RULE', notApplicable = kind === 'ARRIVAL_CHECKLIST' || kind === 'VOYAGE_CLOSURE_RULE'
  const tri = (name: string, label: string, value: boolean | null, change: (value: boolean | null) => void) => <EnterpriseField label={label} htmlFor={`${id}-${name}`}><select id={`${id}-${name}`} value={value === null ? '' : value ? 'yes' : 'no'}
    onChange={e => change(e.target.value === '' ? null : e.target.value === 'yes')}><option value="">{c.p.choose}</option><option value="yes">{c.r.yes}</option><option value="no">{c.r.no}</option></select></EnterpriseField>
  const number = (name: 'validityMinutes' | 'minimumPresent', label: string, min: number, max: number) => <EnterpriseField label={label} htmlFor={`${id}-${name}`}><input id={`${id}-${name}`} type="number" min={min} max={max} value={v[name] ?? ''}
    onChange={e => set({ [name]: e.target.value === '' ? null : e.target.valueAsNumber })}/></EnterpriseField>
  const boxes = (legend: string, all: readonly string[], chosen: string[], label: (value: string) => string, change: (next: string[]) => void) => <fieldset><legend>{legend}</legend>{all.map(a => <label key={a} className="parameter-check"><input type="checkbox" checked={chosen.includes(a)}
    onChange={e => change(e.target.checked ? [...chosen, a] : chosen.filter(x => x !== a))}/>{label(a)}</label>)}</fieldset>
  const item = (key: string, patch: Partial<RuleItem>) => set({ items: v.items.map(i => i.key === key ? { ...i, ...patch } : i) }), mandate = (n: number, patch: Partial<RuleMandate>) => set({ mandates: v.mandates.map((m, i) => i === n ? { ...m, ...patch } : m) })
  const ranged = (value: number | null, min: number, max: number) => value === null || Number.isInteger(value) && value >= min && value <= max, x = reviewCopyOf(language)
  const holders = v.mandates.map(m => m.personId ?? m.role).filter(Boolean), valid = ranged(v.validityMinutes, 5, 10080) && ranged(v.minimumPresent, 1, 200) && new Set(holders).size === holders.length && (!listKinds.includes(kind) || codesValid(v.items))
  const save = () => void run(companyRuleCommand('', { id, kind, expectedVersion: rule?.version ?? null, content: { ...v, title: v.title?.trim() || null, basis: v.basis?.trim() || null, items: v.items.map(i => ({ ...i, text: i.text?.trim() || null })) } }))
  return <form className="parameter-form" aria-label={`${rule ? c.r.edit : c.newDraft}: ${ruleWord(c, 'kind_' + kind)}`} noValidate onSubmit={e => { e.preventDefault(); if (valid && !disabled) save() }}>
    <EnterpriseField label={c.r.fieldTitle} htmlFor={id + '-title'}><input id={id + '-title'} maxLength={200} value={v.title ?? ''} onChange={e => set({ title: tidy(e.target.value) })}/></EnterpriseField>
    <EnterpriseField label={c.basis} htmlFor={id + '-basis'}><textarea id={id + '-basis'} rows={3} maxLength={4000} aria-describedby={id + '-basis-hint'} value={v.basis ?? ''} onChange={e => set({ basis: tidy(e.target.value) })}/><small id={id + '-basis-hint'}>{c.basisHint}</small></EnterpriseField>
    {kind === 'ARRIVAL_CHECKLIST' && <>{number('validityMinutes', c.validity, 5, 10080)}{boxes(c.acceptable, arrivalAreas, v.acceptableAreas, a => ruleWord(c, 'ar_' + a), acceptableAreas => set({ acceptableAreas }))}<p><small>{c.acceptableHint}</small></p></>}
    {kind === 'VOYAGE_CLOSURE_RULE' && tri('departure', c.requireDeparture, v.requireDeparture, requireDeparture => set({ requireDeparture }))}
    {review && <>{number('minimumPresent', c.minimumPresent, 1, 200)}{boxes(c.requiredInputs, ruleInputs, v.requiredInputs, i => inputName(i, language), requiredInputs => set({ requiredInputs }))}</>}
    {kind === 'GOVERNANCE_INDEPENDENCE_POLICY' && independence.map(([key, label]) => <div key={key}>{tri(key, c[label], v[key], value => set({ [key]: value }))}</div>)}
    {items && <><h5>{review ? c.m.requiredAgenda : c.items}</h5>{v.items.map(i => <fieldset key={i.key}><legend>{i.key}</legend>
      <EnterpriseField label={review ? c.r.fieldTitle : c.question} htmlFor={`${id}-${i.key}`}><input id={`${id}-${i.key}`} maxLength={200} value={i.text ?? ''} onChange={e => item(i.key, { text: tidy(e.target.value) })}/></EnterpriseField>
      {areas && <EnterpriseField label={c.area} htmlFor={`${id}-${i.key}-area`}><select id={`${id}-${i.key}-area`} value={i.area ?? ''} onChange={e => item(i.key, { area: tidy(e.target.value) })}><option value="">{c.p.choose}</option>{areas.map(a => <option key={a} value={a}>{ruleWord(c, 'ar_' + a)}</option>)}</select></EnterpriseField>}
      {!review && tri(i.key + '-required', c.r.required, i.required, required => item(i.key, { required }))}{notApplicable && tri(i.key + '-na', c.allowNa, i.allowNotApplicable, allowNotApplicable => item(i.key, { allowNotApplicable }))}
      <Button type="button" variant="outline" size="sm" onClick={() => set({ items: v.items.filter(o => o.key !== i.key) })}>{c.r.remove}: {i.key}</Button></fieldset>)}
      {v.items.length < 100 && <EnterpriseActions><Button type="button" variant="outline" onClick={() => set({ items: [...v.items, { key: nextKey('Q', [...content.items, ...v.items].map(i => i.key)), text: null, area: null, required: null, allowNotApplicable: null }] })}>{review ? c.m.addAgenda : c.addItem}</Button></EnterpriseActions>}</>}
    {listKinds.includes(kind) && <Entries id={id} items={v.items} c={c} change={items => set({ items })}/>}
    {kind === 'GOVERNANCE_MANDATE_POLICY' && <><h5>{c.mandates}</h5><p><small>{c.m.personNote}</small></p>{v.mandates.map((m, n) => <fieldset key={n}><legend>{c.mandates} {n + 1}</legend>
      <EnterpriseField label={c.holderLabel} htmlFor={`${id}-m${n}`}><select id={`${id}-m${n}`} value={m.personId ?? m.role ?? ''} onChange={e => { const value = e.target.value; mandate(n, list.people.some(p => p.id === value) ? { personId: value, role: null } : { personId: null, role: value || null }) }}>
        <option value="">{c.p.choose}</option><option value={everyHolder}>{c.holder}</option>{list.roles.map(r => <option key={r} value={r}>{roleName(r, c)}</option>)}
        {list.people.map(p => <option key={p.id} value={p.id}>{personName(p.id, list.people, x)}</option>)}{m.personId && !list.people.some(p => p.id === m.personId) && <option value={m.personId}>{m.personId.slice(0, 8)}</option>}</select></EnterpriseField>
      {boxes(c.mayApprove, ruleApprovals, m.approvals, a => approvalName(a, c), approvals => mandate(n, { approvals }))}
      <Button type="button" variant="outline" size="sm" onClick={() => set({ mandates: v.mandates.filter((_, i) => i !== n) })}>{c.r.remove}: {n + 1}</Button></fieldset>)}
      {v.mandates.length < 200 && <EnterpriseActions><Button type="button" variant="outline" onClick={() => set({ mandates: [...v.mandates, { role: null, personId: null, approvals: [] }] })}>{c.addMandate}</Button></EnterpriseActions>}</>}
    <EnterpriseActions layout="form"><Button type="submit" disabled={disabled || !valid}>{c.r.save}</Button></EnterpriseActions>
  </form>
}
