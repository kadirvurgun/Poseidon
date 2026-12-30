import { useState, type ReactNode } from 'react'
import { localizedCopy } from '../i18n/messages'
import { hrCommand } from './hr-api'
import { leaveApi, type LeaveType } from './hr-leave-api'
import { contractApi, type ContractType } from './hr-contract-api'
import { checklistCategories, checklistProcesses, placementCopy } from './hr-placement-api'
import { carryOvers, leaveBases, leaveGrants, ruleApi, ruleEmploymentTypes, ruleKinds, ruleReasons, workTimeNumbers, type RuleSet } from './hr-rule-api'
import { coded, CompanySelect, LeaveBadge, type LeaveCtx } from './HrLeaveScreens'
import { minutes, showDay } from './hr-format'
import { Changes, companyName, Facts, HrForm, HrState, options, useHrData, value, word, type Field } from './hr-shared'
import type { Ctx } from './PeopleWorkspace'
import { presentTitle } from '../lib/synthetic-text'
import { Button } from '../components/ui/button'
import { DefinitionGrid, DefinitionPanel, matchesSearch, patternText } from '../components/patterns'
import { AboutNote } from '../components/patterns/AboutNote'

// OPEN-HR: the settings page of people-workspace. A setting is the company's own rule: one person writes it, another one approves it.
export const ruleCopy = localizedCopy('HrRule_tsx_copy')
export const settingsPath = '/app/people-workspace/settings'
type RuleCtx = Omit<LeaveCtx, 't'> & { t: LeaveCtx['t'] & (typeof ruleCopy)['en'] & (typeof placementCopy)['en'] }
type Values = Record<string, string | null>
type Choices = { leaveTypes: LeaveType[]; contractTypes: ContractType[] }
const n = (v: string | null | undefined) => v === null || v === undefined ? null : Number(v)

// ---------- Content of each kind ----------
const steps = [1, 2, 3, 4, 5, 6, 7, 8], shownSteps = (x?: RuleSet) => steps.slice(0, Math.max(4, Math.min(8, (x?.leave?.tiers.length ?? 0) + 1)))
const leaveFields = ({ t }: RuleCtx, { leaveTypes, contractTypes }: Choices, x?: RuleSet): Field[] => [
  { name: 'leaveTypeId', kind: 'select', required: true, initial: x?.leave?.leaveTypeId, options: leaveTypes.filter(v => v.balanceMode === 'CompanyLedger' && v.state !== 'Cancelled').map(v => [v.id, `${v.code} · ${v.name}`] as const), hint: t.leaveTypeHint },
  { name: 'countryCode', max: 2, initial: x?.leave?.countryCode ?? '', hint: t.ruleCountryHint },
  { name: 'contractTypeId', kind: 'select', initial: x?.leave?.contractTypeId ?? '', options: contractTypes.filter(v => v.state !== 'Cancelled').map(v => [v.id, `${v.code} · ${v.name}`] as const), hint: t.scopeHint },
  { name: 'employmentType', kind: 'select', initial: x?.leave?.employmentType ?? '', options: options(t, ruleEmploymentTypes), hint: t.scopeHint },
  { name: 'basis', kind: 'select', required: true, initial: x?.leave?.basis, options: options(t, leaveBases) }, { name: 'grant', kind: 'select', required: true, initial: x?.leave?.grant, options: options(t, leaveGrants) },
  { name: 'prorate', kind: 'select', required: true, initial: x?.leave ? String(x.leave.prorate) : '', options: [['true', t.yes], ['false', t.no]], hint: t.prorateHint },
  { name: 'carryOver', kind: 'select', required: true, initial: x?.leave?.carryOver, options: carryOvers.map(v => [v, word(t, 'carry_' + v)] as const) },
  { name: 'carryOverMinutes', kind: 'number', initial: x?.leave?.carryOverMinutes?.toString(), hint: t.carryOverHint },
  ...shownSteps(x).flatMap((s, i): Field[] => [{ name: `years${s}`, label: `${t.tierYears} (${s})`, kind: 'number', max: 60, required: i === 0, initial: x?.leave?.tiers[i]?.fromYears.toString() ?? (i === 0 ? '0' : ''), hint: i === 0 ? t.tierHint : undefined },
    { name: `minutes${s}`, label: `${t.tierMinutes} (${s})`, kind: 'number', required: i === 0, initial: x?.leave?.tiers[i]?.minutes.toString(), hint: i === 0 ? t.tierMinutesHint : undefined }])]
const leaveBody = (v: Values) => ({ leave: { leaveTypeId: v.leaveTypeId, countryCode: v.countryCode?.toUpperCase() ?? null, contractTypeId: v.contractTypeId, employmentType: v.employmentType, basis: v.basis, grant: v.grant,
  prorate: v.prorate === 'true', carryOver: v.carryOver, carryOverMinutes: n(v.carryOverMinutes),
  // A half filled step is sent as it is, so that the server refuses it instead of dropping it silently.
  tiers: steps.filter(s => (v[`years${s}`] ?? null) !== null || (v[`minutes${s}`] ?? null) !== null).map(s => ({ fromYears: n(v[`years${s}`]), minutes: n(v[`minutes${s}`]) })) } })
const leaveFacts = ({ t, language }: RuleCtx, { leaveTypes, contractTypes }: Choices, { leave: x }: RuleSet): [string, ReactNode][] => x === null ? [] : [
  [t.f_leaveTypeId, named(leaveTypes, x.leaveTypeId)], [t.f_countryCode, x.countryCode ?? t.all], [word(t, 'f_contractTypeId'), x.contractTypeId ? named(contractTypes, x.contractTypeId) : t.all],
  [t.f_employmentType, x.employmentType ? value(t, x.employmentType) : t.all], [t.f_basis, value(t, x.basis)], [t.f_grant, value(t, x.grant)], [t.f_prorate, x.prorate ? t.yes : t.no],
  [t.f_carryOver, word(t, 'carry_' + x.carryOver) + (x.carryOverMinutes === null ? '' : ` (${minutes(language, x.carryOverMinutes)})`)],
  ...x.tiers.map((tier): [string, ReactNode] => [`${t.tierYears}: ${new Intl.NumberFormat(language).format(tier.fromYears)}`, minutes(language, tier.minutes)])]
const named = (rows: { id: string; code: string; name: string }[], id: string) => { const x = rows.find(r => r.id === id); return <bdi>{x ? `${x.code} · ${x.name}` : id.slice(0, 8)}</bdi> }
const workTimeFields = ({ t }: RuleCtx, _: Choices, x?: RuleSet): Field[] => [...workTimeNumbers.map((name): Field => ({ name, kind: 'number', max: name.includes('Weekly') || name === 'minRestMinutes' ? 10080 : 1440,
  initial: x?.workTime?.[name]?.toString(), hint: name === 'maxDailyMinutes' ? t.workTimeHint : undefined })), { name: 'holidays', kind: 'area', max: 6000, initial: x?.workTime?.holidays.join('\n'), hint: t.holidaysHint }]
const workTimeBody = (v: Values) => ({ workTime: { ...Object.fromEntries(workTimeNumbers.map(name => [name, n(v[name])])), holidays: v.holidays?.split(/[\s,;]+/).filter(Boolean) ?? [] } })
const workTimeFacts = ({ t, language }: RuleCtx, _: Choices, { workTime: x }: RuleSet): [string, ReactNode][] => x === null ? [] : [
  ...workTimeNumbers.map((name): [string, ReactNode] => [word(t, 'f_' + name), x[name] === null ? t.notStated : minutes(language, x[name])]),
  [t.f_holidays, x.holidays.length === 0 ? t.notStated : x.holidays.map(d => showDay(language, d, '')).join(' · ')]]
// Eight lines at first; a saved version always offers two more, up to the limit of the server.
const lines = (x?: RuleSet) => Array.from({ length: Math.min(20, Math.max(8, (x?.checklist?.items.length ?? 0) + 2)) }, (_, i) => i + 1)
const checklistFields = ({ t }: RuleCtx, _: Choices, x?: RuleSet): Field[] => [{ name: 'process', kind: 'select', required: true, initial: x?.checklist?.process, options: checklistProcesses.map(p => [p, word(t, 'process_' + p)] as const), hint: t.processHint },
  ...lines(x).flatMap((s, i): Field[] => { const item = x?.checklist?.items[i]; return [{ name: `title${s}`, label: `${t.itemTitle} (${s})`, max: 120, required: i === 0, initial: item?.title, hint: i === 0 ? t.itemTitleHint : undefined },
    { name: `category${s}`, label: `${t.itemCategory} (${s})`, kind: 'select', required: i === 0, initial: item?.category, options: checklistCategories.map(c => [c, word(t, 'cat_' + c)] as const) },
    { name: `required${s}`, label: `${t.itemRequired} (${s})`, kind: 'select', required: i === 0, initial: item && String(item.required), options: [['true', t.yes], ['false', t.no]] }] })]
// A half filled line is sent as it is, so that the server refuses it instead of dropping it silently.
const checklistBody = (v: Values) => ({ checklist: { process: v.process, items: Object.keys(v).filter(k => k.startsWith('title')).map(k => k.slice(5)).filter(s => v[`title${s}`] || v[`category${s}`] || v[`required${s}`])
  .map(s => ({ title: v[`title${s}`], category: v[`category${s}`], required: v[`required${s}`] === null ? null : v[`required${s}`] === 'true' })) } })
const checklistFacts = ({ t }: RuleCtx, _: Choices, { checklist: x }: RuleSet): [string, ReactNode][] => x === null ? [] : [[t.f_process, word(t, 'process_' + x.process)],
  ...x.items.map((item, i): [string, ReactNode] => [`${t.itemTitle} ${i + 1}`, <><bdi>{presentTitle(item.title)}</bdi> · {word(t, 'cat_' + item.category)} · {word(t, 'required_' + item.required)}</>])]
const kinds: Record<RuleSet['kind'], { fields: typeof leaveFields; body: (v: Values) => object; facts: typeof leaveFacts; ready: (x: Choices) => boolean; needs: 'needsLeaveType' }> = {
  LeaveEntitlement: { fields: leaveFields, body: leaveBody, facts: leaveFacts, ready: x => x.leaveTypes.some(v => v.balanceMode === 'CompanyLedger' && v.state !== 'Cancelled'), needs: 'needsLeaveType' },
  WorkTime: { fields: workTimeFields, body: workTimeBody, facts: workTimeFacts, ready: () => true, needs: 'needsLeaveType' },
  TransitionChecklist: { fields: checklistFields, body: checklistBody, facts: checklistFacts, ready: () => true, needs: 'needsLeaveType' },
}

// ---------- Page ----------
// UAT5 (PO 030 "Ayar ve tanım"): the company's leave, working-time and transition rules as a definition grid. Kind chips and a search field
// above the list; a row opens the setting in the side panel, and a new setting is entered there too. Version, approval by another person
// (four eyes) and every allowed action stay the server's answer (allowedActions).
export function RuleScreens({ ctx: shared }: { ctx: Ctx }) {
  const ctx = shared as RuleCtx, { t, ws, reload, refresh, disabled, run, language } = ctx
  const [company, setCompany] = useState(ws.legalEntities.length === 1 ? ws.legalEntities[0].id : ''), [kind, setKind] = useState<RuleSet['kind']>(ruleKinds[0])
  const [filter, setFilter] = useState(''), [query, setQuery] = useState(''), [selected, setSelected] = useState<string | null>(null), [creating, setCreating] = useState(false)
  const { data, error, loading } = useHrData(`rules:${reload}:${company}`, async signal => {
    const [rules, leaveTypes, contractTypes] = await Promise.all([ruleApi.list(company, signal), ws.leave.read ? leaveApi.types(company, signal) : null, ws.contracts.read ? contractApi.types(company, signal) : null])
    return { rules, choices: { leaveTypes: leaveTypes?.items ?? [], contractTypes: contractTypes?.items ?? [] } }
  })
  if (!ws.rules.read) return <p role="alert" data-state="forbidden">{t.forbidden}</p>
  const add = kinds[kind], items = data?.rules.items ?? [], chosen = creating ? null : items.find(x => x.id === selected) ?? null
  const rows = items.filter(x => (!filter || x.kind === filter) && matchesSearch(query, x.code, x.name, value(t, x.kind)))
  const close = () => { setSelected(null); setCreating(false) }
  const panel = data && creating && ws.rules.write ? <DefinitionPanel title={t.addSetting} stage="draft" onClose={close} language={language} testId="rule-new-panel">
      {!company ? <p data-state="company">{t.chooseCompany}</p> : <>
        <div className="hr-filters"><label htmlFor="rule-kind">{t.settingKind}</label>
          <select id="rule-kind" value={kind} onChange={e => setKind(e.target.value as RuleSet['kind'])}>{options(t, ruleKinds).map(([k, label]) => <option key={k} value={k}>{label}</option>)}</select></div>
        {!add.ready(data.choices) ? <p data-state="needs">{t[add.needs]}</p> : <HrForm key={`${company}-${kind}`} t={t} id="rule-new" label={value(t, kind)} submit={t.saveDraft} disabled={disabled}
          fields={[{ name: 'code', required: true, max: 64, hint: t.typeCodeHint }, { name: 'name', required: true, max: 200 }, { name: 'effectiveFrom', kind: 'date', required: true, hint: t.ruleFromHint }, ...add.fields(ctx, data.choices)]}
          onSubmit={v => void run(hrCommand('POST', 'rule-sets', { legalEntityId: company, kind, code: v.code, revisionOfId: null, name: v.name, effectiveFrom: v.effectiveFrom, ...add.body(v) }))}><p>{t.independent}</p></HrForm>}</>}
    </DefinitionPanel>
    : data && chosen && <RuleDetail key={`${chosen.id}:${chosen.version}`} ctx={ctx} choices={data.choices} row={chosen} onClose={close}/>
  return <section aria-label={t.settings}><h2>{t.settings}</h2><AboutNote><p>{t.settingsHint}</p></AboutNote>
    <HrState t={t} loading={loading} error={error} retry={refresh}/>
    {data && <DefinitionGrid id="hr-rule-sets" label={t.settings} language={language} rows={rows} total={items.length} rowKey={x => x.id} selected={chosen?.id ?? null}
      onSelect={key => { setCreating(false); setSelected(key) }} titleHeader={word(t, 'f_name')} rowTitle={x => <bdi>{x.name}</bdi>} rowMeta={x => x.code}
      categories={[{ key: '', label: t.all, count: items.length }, ...ruleKinds.map(k => ({ key: k, label: value(t, k), count: items.filter(x => x.kind === k).length }))]} category={filter} onCategory={setFilter}
      search={query} onSearch={setQuery} empty={items.length === 0 ? <span data-state="empty">{t.noSettings}</span> : undefined}
      filters={<div className="hr-filters"><CompanySelect ctx={ctx} id="rule-company" selected={company} onChange={value => { close(); setCompany(value) }} all={t.all}/></div>}
      toolbar={ws.rules.write && <Button type="button" size="sm" onClick={() => { setSelected(null); setCreating(true) }} disabled={disabled}>{t.addSetting}</Button>}
      columns={[{ key: 'kind', header: t.settingKind, cell: x => value(t, x.kind) }, { key: 'state', header: patternText('status', undefined, language), cell: x => <LeaveBadge t={t} state={x.state}/> },
        { key: 'company', header: word(t, 'f_legalEntityId'), cell: x => companyName(ws, x.legalEntityId) },
        { key: 'version', header: t.ruleVersion, cell: x => new Intl.NumberFormat(language).format(x.revisionNo) },
        { key: 'valid', header: word(t, 'f_effectiveFrom'), cell: x => `${showDay(language, x.effectiveFrom, '')} – ${showDay(language, x.effectiveTo, t.openEnded)}` }]}
      panel={panel}/>}
    {data?.rules.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
  </section>
}

const stageOf = (state: string) => state === 'Draft' ? 'review' as const : state === 'Active' || state === 'Approved' ? 'published' as const : 'unknown' as const
function RuleDetail({ ctx, choices, row: x, onClose }: { ctx: RuleCtx; choices: Choices; row: RuleSet; onClose: () => void }) {
  const { t, ws, disabled, run, language } = ctx, kind = kinds[x.kind], can = (a: RuleSet['allowedActions'][number]) => x.allowedActions.includes(a)
  const fields = (from: string): Field[] => [{ name: 'name', required: true, max: 200, initial: x.name }, { name: 'effectiveFrom', kind: 'date', required: true, initial: from, hint: t.ruleFromHint }, ...kind.fields(ctx, choices, x)]
  const step = (action: 'Approve' | 'Cancel' | 'Retire', route: 'status' | 'decision', label: string, hint?: string) => can(action) && <HrForm t={t} id={`rule-${action}-${x.id}`} label={label} submit={label} disabled={disabled}
    fields={action === 'Approve' ? [] : [{ name: 'reasonCode', kind: 'select', required: true, options: ruleReasons.map(r => [r, word(t, 'r_' + r)] as const) }]}
    onSubmit={v => void run(hrCommand('POST', `rule-sets/${x.id}/${route}`, { expectedVersion: x.version, action, reasonCode: v.reasonCode ?? null }))}>{hint && <p>{hint}</p>}</HrForm>
  return <DefinitionPanel title={<bdi>{x.name}</bdi>} eyebrow={value(t, x.kind)} code={x.code} stage={stageOf(x.state)} onClose={onClose} language={language} testId="rule-detail"
      fourEyes={x.state === 'Draft' && ws.rules.approve}>
    <div data-rule={x.id}>
    <p><LeaveBadge t={t} state={x.state}/> · {companyName(ws, x.legalEntityId)} · {t.ruleVersion} {new Intl.NumberFormat(language).format(x.revisionNo)} · {showDay(language, x.effectiveFrom, '')} – {showDay(language, x.effectiveTo, t.openEnded)}</p>
    <Facts items={kind.facts(ctx, choices, x)}/>
    {x.state === 'Draft' && ws.rules.approve && !can('Approve') && <p data-state="separation">{t.independent}</p>}
    {can('Edit') && <HrForm key={`edit-${x.version}`} t={t} id={`rule-edit-${x.id}`} label={t.edit} submit={t.saveDraft} disabled={disabled} fields={fields(x.effectiveFrom)}
      onSubmit={v => void run(hrCommand('PUT', `rule-sets/${x.id}`, { expectedVersion: x.version, name: v.name, effectiveFrom: v.effectiveFrom, ...kind.body(v) }))}/>}
    {step('Approve', 'decision', t.approve, t.approveRuleHint)}
    {can('Revise') && <HrForm key={`revise-${x.version}`} t={t} id={`rule-revise-${x.id}`} label={t.newVersion} submit={t.saveDraft} disabled={disabled} fields={fields('')}
      onSubmit={v => void run(hrCommand('POST', 'rule-sets', { legalEntityId: null, kind: null, code: null, revisionOfId: x.id, name: v.name, effectiveFrom: v.effectiveFrom, ...kind.body(v) }))}><p>{t.newVersionHint}</p></HrForm>}
    {step('Cancel', 'status', t.cancelRecord)}{step('Retire', 'decision', t.retire, t.retireHint)}
    <details><summary>{t.stateHistory}</summary><Changes t={t} language={language} changes={coded(t, x.stateChanges)}/></details></div>
  </DefinitionPanel>
}
