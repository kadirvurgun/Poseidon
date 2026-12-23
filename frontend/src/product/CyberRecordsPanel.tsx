import { useCallback, useMemo, useState, type ReactNode } from 'react'
import { patternText, RecordFormSection } from '../components/patterns'
import { EditableRecord, HrRecordList } from './HrRecordList'
import { ContextLine, DefinedRules, firstSentence, MissingRules, shortNotice, type PageContext } from './ContextLine'
import { occurring } from './ListGrid'
import { formWanted } from './form-target'
import type { Locale } from '../i18n'
import { localizedCopy, localizedText } from '../i18n/messages'
import { session as readSession } from './api'
import { fill } from './AnalyticsShell'
import { hours, Confirm, History, Missing, planningCopy, RecordState, say, showInstant, type Ctx } from './crew-planning-shared'
import { answerBody, openAnswers, RuleAnswerList, RuleAnswers, RuleLine, ruleCopyOf, ruleWord, type AnswerDraft } from './CompanyRuleParts'
import { checkAnswers, closingAreas, itemsOf, restorationAreas, type RuleAnswer, type RuleKind, type RuleRef } from './company-rule-api'
import { backups, causes, coverages, criticalities, cyberApi, cyberCommand, digitalFields, effects, exposures, impacts, implementations, integrities, itOtClasses, likelihoods, observations, privacyImpacts, restrictions, severities, targets, threats,
  type AssetOption, type CaseList, type CaseStep, type Containment, type ControlList, type CyberAsset, type CyberCase, type CyberControl, type CyberStep, type Evidence, type Option, type RequiredList, type RestoreList, type RestoreTest } from './cyber-records-api'
import { Facts, HrForm, HrNotice, HrState, reasonField, useHrCommand, useHrData, wall, type Field } from './hr-shared'
import { useFormRules } from './form-rules'
import { useOnline } from './UatWorkspace'
import './hr.css'
import { presentTitle } from '../lib/synthetic-text'
import { SystemValue } from '../components/CodeLabel'
import { seedText } from '../lib/seed-text'

// SCREENS-CYBER (63.06): the records behind cyber-control, cyber-incident and the company inventory. Every value is a declaration of a
// named account. Nothing here scans, isolates or releases a system, and no state has a "secure" colour. Every decision names the company rule it was made with.
const cyber = localizedCopy('CyberRecords_tsx_copy'), dashboard = localizedCopy('CommandDashboard_tsx_copy'), safety = localizedCopy('SafetyEvents_tsx_copy'), trust = localizedCopy('DataTrust_tsx_copy'),
  parameter = localizedCopy('Parameter_tsx_copy'), technical = localizedCopy('TechnicalRecords_tsx_copy'), screens = localizedCopy('TechnicalScreens_tsx_copy'), risk = localizedCopy('RiskWorkspace_tsx_copy'),
  regulatory = localizedCopy('RegulatoryReview_tsx_copy'), departure = localizedCopy('DepartureReadiness_tsx_copy'), leave = localizedCopy('HrLeave_tsx_copy'), assurance = localizedCopy('IndustryAssurance_tsx_copy'), voyage = localizedCopy('VoyageRecords_tsx_copy')

export const cyberCopy = (language: Locale) => {
  const c = cyber[language], p = planningCopy(language), s = safety[language], r = ruleCopyOf(language)
  return { ...p, ...c, reasonHint: p.reasonHint,
    // A step keeps the name that the company rule gives to its approval.
    a_AUTHORIZE: r.ap_CYBER_CONTAINMENT, a_AUTHORIZE_OT: r.ap_CYBER_OT_AUTHORISATION, a_NO_CONTAINMENT: r.ap_CYBER_NO_CONTAINMENT, a_ACCEPT_RESTORATION: r.ap_CYBER_RESTORATION, a_CLOSE: r.ap_CYBER_CLOSURE,
    st_MONITORING: r.ar_MONITORING, st_CLOSED: s.s_CLOSED, st_RECORDED: p.v_Recorded, st_PASS: p.check_PASS, val_PASS: p.check_PASS, val_FAIL: p.check_FAIL, val_COMPLETE: p.cov_COMPLETE, f_note: p.f_notes, code_rule_changed: r.ruleChanged,
    // One word per meaning: names, levels and states keep the label of the screen that owns them.
    f_name: leave[language].f_name, f_criticality: technical[language].criticality, f_responsibleRole: screens[language].responsible, f_scope: s.scope, f_likelihood: risk[language].likelihood, f_severity: s.colSeverity, f_summary: s.f_summary,
    f_observation: assurance[language].observation, f_companyId: p.f_legalEntityId, f_rationale: p.rationale, f_assetId: localizedText(language, 'pairs.m_0e986037a7ebffd5'),
    st_DECLARED: dashboard[language].row_DECLARED, st_APPROVED: p.v_Approved, st_FAIL: p.check_FAIL, st_UNKNOWN: p.unknown, a_APPROVE: p.approve, a_CORRECT: voyage[language].a_CORRECT, code_duplicate_code: p.code_already_used,
    val_UNKNOWN: p.unknown, val_LOW: s.sev_LOW, val_MEDIUM: s.sev_MEDIUM, val_HIGH: s.sev_HIGH, val_CRITICAL: technical[language].sv_CRITICAL, val_YES: p.yes, val_NO: p.no, val_NONE: p.none, val_OTHER: p.v_Other,
    val_IMPLEMENTED: parameter[language].status_IMPLEMENTED, val_CONFIRMED: regulatory[language].verdict_CONFIRMED, val_HOLD: departure[language].decision_HOLD, val_UNASSESSED: risk[language].notAssessed, val_POSSIBLE: c.val_POTENTIAL }
}
type Copy = ReturnType<typeof cyberCopy>
type View = Ctx & { v: Copy; /** Set for the list that the page is about: its context line carries that of the page. */ page?: PageContext }
// Words of the same records in the lists of the command screens.
export const cyberWord = (language: Locale, key: string): string | undefined => (cyberCopy(language) as Record<string, string>)[key]
// The lists of the owning screen are replaced by the panel, so one record is never shown twice on one page.
const ownSections: Record<string, readonly string[]> = { 'cyber-control': ['cyber_controls', 'cyber_assets'], 'cyber-incident': ['cyber_case'], 'cyber-readiness-dashboard': ['cyber_company_assets'] }
// Control and case need one vessel. The company inventory belongs to no vessel and is shown in the fleet view.
export const cyberSections = (screen: string, vessel: string | null): readonly string[] =>
  Object.hasOwn(ownSections, screen) && (screen === 'cyber-readiness-dashboard') === (vessel === null) ? ownSections[screen] : []

const bodies: Record<string, (p: { ctx: View }) => ReactNode> = { cyber_controls: Controls, cyber_assets: Assets, cyber_case: Cases, cyber_company_assets: Assets }
export function CyberRecordsPanel({ sections, vessel, language, onNavigate, page = { line: null, full: null } }: { page?: PageContext; sections: readonly string[]; vessel: string | null; language: Locale; onNavigate: (href: string) => void }) {
  const v = useMemo(() => cyberCopy(language), [language]), offline = useOnline()
  const [reload, setReload] = useState(0), refresh = useCallback(() => setReload(x => x + 1), [setReload])
  // A step belongs to the account the records were read with; another account on the same browser is refused.
  const head = useHrData(`session:${reload}`, readSession), user = head.data
  const cmd = useHrCommand(user, offline, refresh)
  const ctx: View = { t: v, v, language, vessel: vessel ?? '', window: null, reload, refresh, disabled: cmd.busy || offline || user === null || cmd.notice === 'uncertain', run: cmd.run, go: onNavigate }
  return <div className="hr-workspace record-plain" data-testid="cyber-records">
    <HrNotice focus t={v} cmd={cmd} offline={offline} reload={() => { cmd.clear(); refresh() }}/>
    {head.error && <HrState t={v} loading={false} error={head.error} retry={refresh}/>}
    {/* The page names its first list; only the lists after it have a heading of their own. */}
    {sections.map((key, n) => { const Body = bodies[key], title = (dashboard[language] as Record<string, string>)[`sec_${key}`]
      return <section key={key} aria-label={title} data-own={key}>{n > 0 && <h2>{title}</h2>}<Body ctx={n > 0 ? ctx : { ...ctx, page }}/></section> })}
  </div>
}

// What stands above a list: one line, its full wording one press away, and the company rule that is missing.
function Above({ ctx, short, full, rules = [], truncated }: { ctx: View; short?: ReactNode; full: ReactNode; rules?: readonly (readonly [RuleKind, RuleRef | null])[]; truncated: boolean }) {
  const { v, page, language } = ctx
  return <><ContextLine language={language} details={<>{page?.full}<p>{full}</p><p>{v.noSecrets}</p><DefinedRules rules={rules} language={language} go={ctx.go}/></>}>{page && (page.line ?? <span>{shortNotice('declared', language)}</span>)}{short}{truncated && <span role="note">{v.truncated}</span>}</ContextLine>
    <MissingRules rules={rules} language={language} go={ctx.go}/></>
}
const note = (value: string | null, v: Copy) => value === null ? v.notRecorded : <bdi className="voyage-text">{value}</bdi>
const word = (v: Copy, value: string | null) => value === null ? v.notRecorded : say(v, 'val_' + value, value)
const pick = (v: Copy, name: string, list: readonly string[], initial: string | null | undefined, required = true): Field =>
  ({ name, kind: 'select', required, options: list.map(x => [x, word(v, x)]), initial: initial ?? (required && list[0] === 'UNKNOWN' ? 'UNKNOWN' : '') })
const reason = (v: Copy): Field => ({ ...reasonField(v), kind: 'area', max: 2000, hint: v.reasonMin })
const send = (ctx: View, rest: string, body: Record<string, unknown>) => void ctx.run(cyberCommand(ctx.vessel || null, rest, body))

// Each decision is a separate form with its own reason. SUBMIT is the only step without one.
function Decisions({ ctx, id, rest, version, actions }: { ctx: View; id: string; rest: string; version: number; actions: string[] }) {
  const { v } = ctx, act = (action: string, why: string | null) => send(ctx, rest, { expectedVersion: version, action, reason: why })
  return <>{actions.map(a => a === 'SUBMIT' ? <Confirm key={a} t={v} label={v.a_SUBMIT} disabled={ctx.disabled} strong={false} onConfirm={() => act(a, null)}/>
    : <HrForm key={a} t={v} id={`${a}-${id}`} label={say(v, 'a_' + a)} submit={say(v, 'a_' + a)} disabled={ctx.disabled} fields={[reason(v)]} onSubmit={x => act(a, x.reason)}/>)}</>
}
const sectionTitle = (ctx: View, key: string) => (dashboard[ctx.language] as Record<string, string>)[`sec_${key}`]
const systemName = (list: AssetOption[], id: string) => { const a = list.find(x => x.id === id); return a ? `${a.code} · ${a.name}` : id.slice(0, 8) }
const stateColumn = <T extends { state: string }>({ v }: View, rows: readonly T[]) => ({ key: 'state', header: v.status, value: (x: T) => x.state, cell: (x: T) => <RecordState t={v} state={x.state}/>, sortable: true, filter: occurring(rows, x => x.state, s => say(v, 'st_' + s)) })
function Picks({ label, options, value, onChange }: { label: string; options: Option[]; value: string[]; onChange: (ids: string[]) => void }) {
  return <RecordFormSection columns="rows" fieldset title={label}><div className="form-choices">{options.length === 0 && <p className="technical-note">{patternText('empty')}</p>}{options.map(o => <label key={o.id}><input type="checkbox" checked={value.includes(o.id)} onChange={e => onChange(e.target.checked ? [...value, o.id] : value.filter(x => x !== o.id))}/> <bdi>{o.label}</bdi></label>)}</div></RecordFormSection>
}
// A retired system stays visible where it is already linked, and cannot be linked again.
const systems = (list: AssetOption[], linked: string[]) => list.filter(a => a.state === 'DECLARED' || linked.includes(a.id)).map(a => ({ id: a.id, label: `${a.code} · ${a.name}` }))
const systemNames = (v: Copy, list: AssetOption[], ids: string[]) => ids.length === 0 ? v.notRecorded : <bdi>{ids.map(id => { const a = list.find(x => x.id === id); return a ? `${a.code} · ${a.name}` : id.slice(0, 8) }).join(', ')}</bdi>
function EvidenceLinks({ ctx, rows, withheld }: { ctx: View; rows: Evidence[]; withheld: boolean }) {
  const { v, language } = ctx, words = trust[language] as unknown as Record<string, string>
  return <>{rows.length === 0 ? !withheld && v.notRecorded : <ul>{rows.map(e => <li key={e.id} data-current={e.current}><bdi>{presentTitle(e.title) ?? e.id.slice(0, 8)}</bdi> r{e.revision} · {words['ver_' + e.verification] ?? e.verification}{!e.current && <> · {v.evidenceOld}</>}</li>)}</ul>}
    {withheld && <small>{v.evidenceWithheld}</small>}</>
}
type Linked = { assetIds: string[]; evidenceIds: string[] }
function Links({ ctx, list, value, onChange }: { ctx: View; list: Pick<ControlList, 'assets' | 'evidenceState' | 'evidence'>; value: Linked; onChange: (x: Linked) => void }) {
  return <><Picks label={ctx.v.f_assetIds} options={systems(list.assets, value.assetIds)} value={value.assetIds} onChange={assetIds => onChange({ ...value, assetIds })}/>
    {list.evidenceState === 'WITHHELD' ? <p className="technical-note">{ctx.v.evidenceHidden}</p>
      : <Picks label={ctx.v.f_evidenceIds} options={list.evidence} value={value.evidenceIds} onChange={evidenceIds => onChange({ ...value, evidenceIds })}/>}</>
}
// A step that is not possible now says why instead of offering a form that the server would refuse.
function Refused({ v, step }: { v: Copy; step: CyberStep }) { return <p className="technical-note" data-refused={step.action} data-code={step.refusal}>{say(v, 'a_' + step.action)}: {step.refusal === 'separation_of_duties' ? v.writtenByYou : say(v, 'code_' + step.refusal)}</p> }
type Answered = { ruleId: string | null; answers: RuleAnswer[] | null }
// The questions of one part of the company rule, the fields of the step and the reason of the person.
function StepForm({ ctx, id, action, rule, areas = [], fields = [], onSubmit, children }: { ctx: View; id: string; action: string; rule: RuleRef | null; areas?: readonly string[]; fields?: Field[]; onSubmit: (values: Record<string, string | null>, given: Answered) => void; children?: ReactNode }) {
  const { v, language } = ctx, [draft, setDraft] = useState<AnswerDraft>({}), items = rule ? itemsOf(rule, areas) : [], label = say(v, 'a_' + action), check = useFormRules(openAnswers(`${action}-${id}`, items, draft, language), language)
  return <HrForm t={v} id={`${action}-${id}`} label={label} submit={label} zone="UTC" disabled={ctx.disabled} fields={[...fields, reason(v)]}
    onSubmit={x => { if (check.pass()) onSubmit(x, { ruleId: rule?.id ?? null, answers: areas.length ? answerBody(items, draft) : null }) }}>{check.summary}
    {rule && <RuleLine rule={rule} kind={rule.kind} language={language} go={ctx.go}/>}
    <RuleAnswers check={check} id={`${action}-${id}`} items={items} options={checkAnswers} draft={draft} onChange={setDraft} language={language} disabled={ctx.disabled}/>{children}</HrForm>
}
function Used({ ctx, rule, answers }: { ctx: View; rule: RuleRef | null; answers: RuleAnswer[] | null }) {
  return rule && <><RuleLine rule={rule} kind={rule.kind} language={ctx.language} go={ctx.go}/>{answers && <RuleAnswerList items={rule.items} answers={answers} language={ctx.language}/>}</>
}

// Inventory of one vessel, or of the companies when no vessel is chosen.
type AssetSource = { items: CyberAsset[]; truncated: boolean; canWrite: boolean; equipmentState: string; equipment: Option[]; companies: Option[] }
function Assets({ ctx }: { ctx: View }) {
  const { v, reload, vessel } = ctx
  const list = useHrData<AssetSource>(`${vessel}:${reload}`, async signal => vessel ? { ...await cyberApi.assets(vessel, signal), companies: [] } : { ...await cyberApi.companyAssets(signal), equipmentState: 'AVAILABLE', equipment: [] }), data = list.data
  if (!data) return <HrState t={v} loading={list.loading} error={list.error} retry={ctx.refresh}/>
  const company = (a: CyberAsset) => data.companies.find(c => c.id === a.companyId)?.label
  return <>
    <Above ctx={ctx} short={<span>{firstSentence(v.assetNote)}</span>} full={v.assetNote} truncated={data.truncated}/>
    <HrRecordList id={vessel ? 'cyber-assets' : 'cyber-company-assets'} label={v.f_assetIds} language={ctx.language} scope={ctx.page?.filter} rows={data.items} reload={reload} emptyText={v.nothing} rowLabel={a => `${a.content.code} · ${a.content.name}`}
      columns={[...(vessel ? [] : [{ key: 'company', header: v.f_companyId, value: (a: CyberAsset) => company(a) ?? null, sortable: true }]), { key: 'code', header: v.f_code, value: a => a.content.code, sortable: true }, { key: 'name', header: v.f_name, value: a => a.content.name, sortable: true },
        { key: 'criticality', header: v.f_criticality, value: a => word(v, a.content.criticality), sortable: true }, { key: 'itOt', header: v.f_itOt, value: a => word(v, a.content.itOt) }, stateColumn(ctx, data.items)]}
      detail={a => <AssetDetail key={a.revision} ctx={ctx} item={a} list={data}/>} create={data.canWrite && { label: v.newAsset, form: close => <AssetForm ctx={ctx} list={data} key={'new' + reload} close={close}/> }}
      steps={data.canWrite ? [{ key: 'edit', kind: 'edit', hidden: a => a.state !== 'DECLARED', form: a => 'asset-' + a.id }, { key: 'retire', kind: 'retire', label: say(v, 'a_RETIRE'), hidden: a => a.state !== 'DECLARED', form: a => 'RETIRE-' + a.id },
        { key: 'restore', kind: 'activate', label: say(v, 'a_RESTORE'), hidden: a => a.state === 'DECLARED', form: a => 'RESTORE-' + a.id }] : []}/>
  </>
}
function AssetDetail({ ctx, item: a, list }: { ctx: View; item: CyberAsset; list: AssetSource }) {
  const { v } = ctx, c = a.content, detail = useHrData(`${a.id}:${a.revision}:${ctx.reload}`, signal => cyberApi.assetHistory(ctx.vessel || null, a.id, signal))
  const equipment = a.equipmentState === 'WITHHELD' ? v.hidden : a.equipmentLabel ? <bdi>{a.equipmentLabel}</bdi> : c.equipmentId?.slice(0, 8) ?? v.none
  return <EditableRecord form={'asset-' + a.id} label={v.edit} editor={list.canWrite && a.state === 'DECLARED' && (close => <AssetForm ctx={ctx} list={list} item={a} close={close}/>)}>
    <Facts page items={[[v.f_function, note(c.function, v)], [v.f_itOt, word(v, c.itOt)], [v.f_criticality, word(v, c.criticality)], [v.f_zoneName, note(c.zoneName, v)], [v.f_responsibleRole, note(c.responsibleRole, v)],
      ...(a.companyId ? [] : [[v.f_equipmentId, equipment] as [string, ReactNode]]), [v.f_notes, note(c.notes, v), 'full']]}/>
    {list.canWrite && <>
      <Decisions ctx={ctx} id={a.id} rest={`cyber-assets/${a.id}/state`} version={a.version} actions={[a.state === 'DECLARED' ? 'RETIRE' : 'RESTORE']}/></>}
    {!detail.data ? <HrState t={v} loading={detail.loading} error={detail.error} retry={ctx.refresh}/> : <History ctx={ctx} rows={detail.data.history}/>}
  </EditableRecord>
}
function AssetForm({ ctx, list, item, close }: { ctx: View; list: AssetSource; item?: CyberAsset; close: () => void }) {
  const { v, vessel } = ctx, c = item?.content, [id] = useState(() => item?.id ?? crypto.randomUUID()), linked = c?.equipmentId
  // Equipment that is no longer in the list stays selected, so that saving never drops a recorded link.
  const equipment = [...list.equipment.map(e => [e.id, e.label] as const), ...(linked && !list.equipment.some(e => e.id === linked) ? [[linked, linked.slice(0, 8)] as const] : [])]
  const fields: Field[] = [...(vessel || item ? [] : [{ name: 'companyId', kind: 'select', required: true, options: list.companies.map(x => [x.id, x.label] as const) } satisfies Field]),
    { name: 'code', required: true, max: 40, initial: c?.code, hint: v.codeHint }, { name: 'name', required: true, max: 160, initial: c?.name }, { name: 'function', kind: 'area', max: 500, initial: c?.function ?? '' },
    pick(v, 'itOt', itOtClasses, c?.itOt, false), pick(v, 'criticality', criticalities, c?.criticality), { name: 'zoneName', max: 120, initial: c?.zoneName ?? '' }, { name: 'responsibleRole', max: 160, initial: c?.responsibleRole ?? '' },
    ...(vessel && list.equipmentState === 'AVAILABLE' ? [{ name: 'equipmentId', kind: 'select', initial: linked ?? '', options: equipment } satisfies Field] : []), { name: 'notes', kind: 'area', max: 2000, initial: c?.notes ?? '' }]
  return <HrForm page onCancel={close} sections={[{ title: patternText('details'), fields: ['companyId', 'code', 'name', 'itOt', 'criticality', 'zoneName', 'responsibleRole', 'equipmentId'] }, { fields: ['function', 'notes'] }]} t={v} id={'asset-' + (item?.id ?? 'new')} label={item ? v.edit : v.newAsset} submit={v.save} fields={fields} disabled={ctx.disabled} onSubmit={({ companyId, ...x }) => send(ctx, 'cyber-assets',
    { id, expectedVersion: item?.version ?? null, ...(vessel ? {} : { companyId: item?.companyId ?? companyId }), content: { ...(c ? digitalFields(c) : {}), equipmentId: null, ...x } })}/>
}

function Controls({ ctx }: { ctx: View }) {
  const { v, vessel, reload } = ctx, list = useHrData(`${vessel}:${reload}`, signal => cyberApi.controls(vessel, signal)), data = list.data
  if (!data) return <HrState t={v} loading={list.loading} error={list.error} retry={ctx.refresh}/>
  return <>
    <Above ctx={ctx} full={v.controlNote} rules={[['CYBER_REQUIRED_CONTROLS', data.required?.rule ?? null]]} truncated={data.truncated}/>
    {/* A submitted or approved control is locked; an approved one is changed by a new revision. */}
    <HrRecordList id="cyber-controls" label={sectionTitle(ctx, 'cyber_controls')} scope={ctx.page?.filter} language={ctx.language} rows={data.items} reload={reload} emptyText={v.nothing} rowLabel={x => `${x.content.code} · ${x.content.title}`}
      columns={[{ key: 'code', header: v.f_code, value: x => x.content.code, sortable: true }, { key: 'title', header: v.f_title, value: x => x.content.title, sortable: true }, { key: 'responsible', header: v.f_responsibleRole, value: x => x.content.responsibleRole },
        { key: 'implementation', header: v.f_implementationState, value: x => word(v, x.content.implementationState), sortable: true }, stateColumn(ctx, data.items)]}
      detail={x => <ControlDetail key={x.revision} ctx={ctx} item={x} list={data}/>} create={data.canWrite && { label: v.newControl, wanted: formWanted('control-new'), form: close => <ControlForm ctx={ctx} list={data} key={'new' + reload} close={close}/> }}
      steps={data.canWrite ? [{ key: 'edit', kind: 'edit', hidden: x => x.state !== 'DRAFT' && x.state !== 'RETURNED', form: x => 'control-' + x.id }, { key: 'revise', kind: 'custom', label: say(v, 'a_REVISE'), hidden: x => x.state !== 'APPROVED' && x.state !== 'REJECTED', form: x => 'REVISE-' + x.id },
        { key: 'retire', kind: 'retire', label: say(v, 'a_RETIRE'), hidden: x => x.state === 'IN_REVIEW' || x.state === 'RETIRED', form: x => 'RETIRE-' + x.id }] : []}/>
    <Required ctx={ctx} list={data.required}/><RestoreTests ctx={ctx}/>
  </>
}
// The approved list of the company with its targets.
function Required({ ctx, list }: { ctx: View; list: RequiredList | null }) {
  const c = ruleCopyOf(ctx.language)
  return list && <details><summary>{c.kind_CYBER_REQUIRED_CONTROLS}</summary><Facts items={[[c.recoveryMinutes, list.recoveryMinutes], [c.dataLossMinutes, list.dataLossMinutes], [c.oldest, list.periodMonths]]}/>
      <ul>{list.rule.items.map(i => <li key={i.key}><SystemValue value={i.key}/> <bdi>{seedText(i.text)}</bdi> · {ruleWord(c, 'ar_' + i.area)}</li>)}</ul></details>
}
// CYP-006: a restore test happens outside this product. One person declares its times and result, another person checks them.
function RestoreTests({ ctx }: { ctx: View }) {
  const { v, vessel, reload } = ctx, list = useHrData(`restore:${vessel}:${reload}`, signal => cyberApi.restoreTests(vessel, signal)), data = list.data
  return <section aria-label={v.restoreTests} data-own="cyber_restore_tests"><h3>{v.restoreTests}</h3>
    {!data ? <HrState t={v} loading={list.loading} error={list.error} retry={ctx.refresh}/> : <><Above ctx={{ ...ctx, page: undefined }} short={<span>{firstSentence(v.restoreNote)}</span>} full={v.restoreNote} truncated={data.truncated}/>
      {/* A recorded test is evidence: it is viewed and checked by another person, never edited or removed. */}
      <HrRecordList id="cyber-restore-tests" label={v.restoreTests} language={ctx.language} rows={data.items} reload={reload} emptyText={v.nothing} rowLabel={x => `${systemName(data.assets, x.assetId)} · ${showInstant(ctx.language, x.content.completedAt, v)}`}
        columns={[{ key: 'asset', header: v.f_assetId, value: x => systemName(data.assets, x.assetId), sortable: true }, { key: 'completedAt', header: v.f_completedAt, value: x => x.content.completedAt, cell: x => showInstant(ctx.language, x.content.completedAt, v), sortable: true },
          { key: 'outcome', header: v.targetResult, value: x => word(v, x.outcome), sortable: true }, stateColumn(ctx, data.items)]}
        detail={x => <RestoreDetail key={x.version} ctx={ctx} item={x} list={data}/>} create={data.canWrite && { label: v.newRestore, wanted: formWanted('restore-new'), form: close => <RestoreForm key={'new' + reload} ctx={ctx} list={data} close={close}/> }}/></>}
  </section>
}
function RestoreDetail({ ctx, item: x, list }: { ctx: View; item: RestoreTest; list: RestoreList }) {
  const { v, language } = ctx, c = x.content, when = (iso: string) => showInstant(language, iso, v)
  return <div data-outcome={x.outcome}>
    <Facts page items={[[v.targetResult, word(v, x.outcome)], [v.recoveryTook, hours(x.recoveryMinutes * 60, v)], [v.dataLost, hours(x.dataLossMinutes === null ? null : x.dataLossMinutes * 60, v)], [v.f_summary, note(c.summary, v), 'full'],
      [v.f_backupCapturedAt, when(c.backupCapturedAt)], [v.f_failureAt, when(c.failureAt)], [v.f_startedAt, when(c.startedAt), undefined, true], [v.f_completedAt, when(c.completedAt)],
      [v.f_dataRestoredThrough, c.dataRestoredThrough ? when(c.dataRestoredThrough) : <>{v.unknown} · <bdi>{c.dataUnknownReason}</bdi></>], [v.f_integrity, word(v, c.integrity)], [v.f_coverage, word(v, c.coverage)]]}/>
    <p><small>{x.recordedByYou ? v.you : v.otherPerson} · {when(x.recordedAt)}{x.verifiedAt && <> · {when(x.verifiedAt)} · <bdi>{x.verifyReason}</bdi></>}</small></p>
    {x.state === 'RECORDED' && list.canReview && (x.recordedByYou ? <p className="technical-note">{v.writtenByYou}</p> : <Decisions ctx={ctx} id={x.id} rest={`cyber-restore-tests/${x.id}/review`} version={x.version} actions={['VERIFY', 'RETURN']}/>)}
  </div>
}
function RestoreForm({ ctx, list, close }: { ctx: View; list: RestoreList; close: () => void }) {
  const { v } = ctx, [id] = useState(() => crypto.randomUUID()), at = (name: string, required = true): Field => ({ name, kind: 'time', required, rowStart: name === 'backupCapturedAt' || name === 'startedAt' })
  return <HrForm page onCancel={close} sections={[{ title: patternText('details'), fields: ['assetId', 'summary'] }, { title: v.recoveryTook, fields: ['backupCapturedAt', 'failureAt', 'startedAt', 'completedAt', 'dataRestoredThrough', 'dataUnknownReason'] }, { title: v.targetResult, fields: ['integrity', 'coverage'] }]} t={v} id="restore-new" label={v.newRestore} submit={v.save} zone="UTC" disabled={ctx.disabled} fields={[{ name: 'assetId', kind: 'select', required: true, options: systems(list.assets, []).map(a => [a.id, a.label] as const) },
    { name: 'summary', kind: 'area', required: true, max: 2000, hint: v.reasonMin }, at('backupCapturedAt'), at('failureAt'), at('startedAt'), at('completedAt'), at('dataRestoredThrough', false), { name: 'dataUnknownReason', max: 1000, hint: v.reasonMin },
    pick(v, 'integrity', integrities, null), pick(v, 'coverage', coverages, null)]} onSubmit={({ assetId, ...content }) => send(ctx, 'cyber-restore-tests', { id, assetId, content })}/>
}
function ControlDetail({ ctx, item: x, list }: { ctx: View; item: CyberControl; list: ControlList }) {
  const { v, vessel, language } = ctx, c = x.content, editable = x.state === 'DRAFT' || x.state === 'RETURNED', rest = `cyber-controls/${x.id}`
  const detail = useHrData(`${x.id}:${x.revision}:${ctx.reload}`, signal => cyberApi.control(vessel, x.id, signal))
  const steps = [...(editable && x.missingFields.length === 0 ? ['SUBMIT'] : []), ...(x.state === 'APPROVED' || x.state === 'REJECTED' ? ['REVISE'] : []), ...(x.state === 'IN_REVIEW' || x.state === 'RETIRED' ? [] : ['RETIRE'])]
  return <EditableRecord form={'control-' + x.id} label={v.edit} editor={list.canWrite && editable && (close => <ControlForm ctx={ctx} list={list} item={x} close={close}/>)}>
    <Facts page items={[[v.f_scope, note(c.scope, v), 'full'], [v.f_responsibleRole, note(c.responsibleRole, v)], [v.f_procedureRef, note(c.procedureRef, v)], [v.f_backupRequired, word(v, c.backupRequired)], [v.f_assetIds, systemNames(v, list.assets, c.assetIds)],
      [v.f_threatCategory, word(v, c.threatCategory)], [v.f_threatStatement, note(c.threatStatement, v), 'full'], [v.f_likelihood, word(v, c.likelihood)], [v.f_exposure, word(v, c.exposure)], [v.f_safetyImpact, word(v, c.safetyImpact)], [v.f_consequence, note(c.consequence, v), 'full'],
      [v.f_proposedRestriction, word(v, c.proposedRestriction)], [v.f_implementationState, word(v, c.implementationState)], [v.f_observation, note(c.observation, v), 'full'], [v.f_observedAt, showInstant(language, c.observedAt, v)],
      [v.f_evidenceIds, <EvidenceLinks key="e" ctx={ctx} rows={x.evidence} withheld={x.evidenceWithheld}/>], [v.f_notes, note(c.notes, v)]]}/>
    {x.reviewedRevision !== null && x.state !== 'APPROVED' && <p className="technical-note">{fill(v.reviewedKept, { n: x.reviewedRevision })}</p>}
    {editable && <Missing t={v} fields={x.missingFields} label={v.missingBeforeSubmit}/>}
    {list.canWrite && <><Decisions ctx={ctx} id={x.id} rest={rest + '/state'} version={x.version} actions={steps}/></>}
    {x.state === 'IN_REVIEW' && (x.preparedByYou ? <p className="technical-note">{v.writtenByYou}</p> : list.canReview && <Decisions ctx={ctx} id={x.id} rest={rest + '/review'} version={x.version} actions={['APPROVE', 'RETURN', 'REJECT']}/>)}
    {!detail.data ? <HrState t={v} loading={detail.loading} error={detail.error} retry={ctx.refresh}/> : <History ctx={ctx} rows={detail.data.history}/>}
  </EditableRecord>
}
function ControlForm({ ctx, list, item, close }: { ctx: View; list: ControlList; item?: CyberControl; close: () => void }) {
  const { v } = ctx, c = item?.content, [id] = useState(() => item?.id ?? crypto.randomUUID()), [links, setLinks] = useState<Linked>({ assetIds: c?.assetIds ?? [], evidenceIds: c?.evidenceIds ?? [] })
  const area = (name: 'scope' | 'threatStatement' | 'consequence' | 'observation' | 'notes', max = 2000): Field => ({ name, kind: 'area', max, initial: c?.[name] ?? '' })
  return <HrForm page onCancel={close} sections={[{ title: patternText('details'), fields: ['code', 'title', 'responsibleRole', 'procedureRef', 'backupRequired', 'scope'] }, { title: v.f_threatCategory, fields: ['threatCategory', 'likelihood', 'exposure', 'safetyImpact', 'threatStatement', 'consequence'] }, { title: v.f_implementationState, fields: ['proposedRestriction', 'implementationState', 'observedAt', 'observation', 'notes'] }]} after={<Links ctx={ctx} list={list} value={links} onChange={setLinks}/>} t={v} id={'control-' + (item?.id ?? 'new')} label={item ? v.edit : v.newControl} submit={v.save} zone="UTC" disabled={ctx.disabled} fields={[{ name: 'code', required: true, max: 40, initial: c?.code, hint: v.codeHint },
    { name: 'title', required: true, max: 160, initial: c?.title }, area('scope', 1000), { name: 'responsibleRole', max: 160, initial: c?.responsibleRole ?? '' }, { name: 'procedureRef', max: 160, initial: c?.procedureRef ?? '' },
    pick(v, 'backupRequired', backups, c?.backupRequired), pick(v, 'threatCategory', threats, c?.threatCategory, false), area('threatStatement'), pick(v, 'likelihood', likelihoods, c?.likelihood), pick(v, 'exposure', exposures, c?.exposure),
    pick(v, 'safetyImpact', impacts, c?.safetyImpact), area('consequence'), { ...pick(v, 'proposedRestriction', restrictions, c?.proposedRestriction ?? 'NONE'), hint: v.restrictionHint }, { ...pick(v, 'implementationState', implementations, c?.implementationState), hint: v.claimHint },
    area('observation'), { name: 'observedAt', kind: 'time', initial: wall(c?.observedAt ?? null, 'UTC'), iso: c?.observedAt }, area('notes')]}
    onSubmit={x => send(ctx, 'cyber-controls', { id, expectedVersion: item?.version ?? null, content: { ...x, ...links } })}><p className="form-section__description">{v.noSecrets}</p></HrForm>
}

function Cases({ ctx }: { ctx: View }) {
  const { v, vessel, reload } = ctx, list = useHrData(`${vessel}:${reload}`, signal => cyberApi.cases(vessel, signal)), data = list.data
  if (!data) return <HrState t={v} loading={list.loading} error={list.error} retry={ctx.refresh}/>
  return <>
    <Above ctx={ctx} short={<strong data-testid="cyber-emergency">{firstSentence(v.emergencyNote)}</strong>} full={<>{v.emergencyNote} {v.caseNote}</>} truncated={data.truncated} rules={[['CYBER_SEVERITY_SCALE', data.severityScale], ['CYBER_RESPONSE_METHOD', data.responseMethod], ['CYBER_CLOSURE_RULE', data.closureRule]]}/>
    {/* A case is corrected with a reason and closed by its own steps; it is never removed. */}
    <HrRecordList id="cyber-cases" label={sectionTitle(ctx, 'cyber_case')} scope={ctx.page?.filter} language={ctx.language} rows={data.items} reload={reload} emptyText={v.nothing} rowLabel={x => `${x.caseNo} · ${x.content.summary}`}
      columns={[{ key: 'caseNo', header: v.f_code, value: x => x.caseNo, sortable: true }, { key: 'summary', header: v.f_summary, value: x => x.content.summary }, { key: 'severity', header: v.f_severity, value: x => word(v, x.severity), sortable: true },
        { key: 'observedAt', header: v.f_observedAt, value: x => x.content.observedAt, cell: x => x.content.observedAt ? showInstant(ctx.language, x.content.observedAt, v) : v.unknown, sortable: true }, stateColumn(ctx, data.items)]}
      detail={x => <CaseDetail key={x.revision} ctx={ctx} item={x} list={data}/>} create={data.canWrite && { label: v.newCase, wanted: formWanted('case-new'), form: close => <CaseForm ctx={ctx} list={data} key={'new' + reload} close={close}/> }}
      steps={data.canWrite ? [{ key: 'edit', kind: 'edit', label: v.a_CORRECT, hidden: x => x.state === 'CLOSED', form: x => 'case-' + x.id }] : []}/>
  </>
}
function CaseDetail({ ctx, item: x, list }: { ctx: View; item: CyberCase; list: CaseList }) {
  const { v, vessel, language } = ctx, c = x.content, e = x.safetyEvent, detail = useHrData(`${x.id}:${x.revision}:${ctx.reload}`, signal => cyberApi.case(vessel, x.id, signal))
  const eventWords = safety[language] as unknown as Record<string, string>
  return <EditableRecord form={'case-' + x.id} label={v.a_CORRECT} editor={list.canWrite && x.state !== 'CLOSED' && (close => <CaseForm ctx={ctx} list={list} item={x} close={close}/>)}>
    <Facts page items={[[v.f_initialObservation, note(c.initialObservation, v), 'full'], [v.f_observedAt, c.observedAt ? showInstant(language, c.observedAt, v) : v.unknown], ...(c.uncertaintyReason ? [[v.f_uncertaintyReason, note(c.uncertaintyReason, v)] as [string, ReactNode]] : []),
      [v.f_threatCategory, word(v, c.threatCategory)], [v.f_assetIds, systemNames(v, list.assets, c.assetIds)],
      [v.f_safetyEventId, e.state === 'WITHHELD' ? v.hidden : e.state === 'NOT_LINKED' ? v.none : <><bdi>{e.eventNo}</bdi> · {eventWords['s_' + e.eventState] ?? e.eventState}</>],
      [v.f_severity, <>{word(v, x.severity)}{x.severityRule && <RuleLine rule={x.severityRule} kind="CYBER_SEVERITY_SCALE" language={language} go={ctx.go}/>}</>], [v.f_safetyImpact, word(v, x.safetyImpact)], [v.f_privacyImpact, word(v, x.privacyImpact)],
      [v.f_evidenceIds, <EvidenceLinks key="e" ctx={ctx} rows={x.evidence} withheld={x.evidenceWithheld}/>], [v.f_notes, note(c.notes, v)]]}/>
    {!detail.data ? <HrState t={v} loading={detail.loading} error={detail.error} retry={ctx.refresh}/> : <>
      {detail.data.steps.length > 0 && <section aria-label={v.nextSteps}><h3>{v.nextSteps}</h3>{detail.data.steps.map(s => s.refusal !== null ? <Refused key={s.action} v={v} step={s}/> : <CaseStepForm key={s.action} ctx={ctx} incident={x} list={list} action={s.action}/>)}</section>}
      <section aria-label={v.containment}><h3>{v.containment}</h3><p className="technical-note">{v.containmentNote}</p>
        {detail.data.containments.length > 0 && <ol className="hr-list">{detail.data.containments.map(p => <Proposal key={p.id} ctx={ctx} item={p} incident={x} list={list}/>)}</ol>}
        {list.canWrite && ['TRIAGED', 'CONTAINMENT_COORDINATION'].includes(x.state) && <ProposalForm ctx={ctx} incident={x} list={list}/>}</section>
      <History ctx={ctx} rows={detail.data.history} extra={i => <HistoryDetail ctx={ctx} row={detail.data!.history[i]}/>}/></>}
  </EditableRecord>
}
function HistoryDetail({ ctx, row: r }: { ctx: View; row: CaseStep }) {
  const { v } = ctx
  return <>{r.detail && <p><small>{v.f_severity}: {word(v, r.detail.severity)} · {v.f_safetyImpact}: {word(v, r.detail.safetyImpact)} · {v.f_privacyImpact}: {word(v, r.detail.privacyImpact)}{r.detail.cause && <> · {v.f_cause}: {word(v, r.detail.cause)}</>}</small></p>}
    <Used ctx={ctx} rule={r.rule} answers={r.answers}/></>
}
// One step of the case. The rule version that was read is sent with it, so a changed rule is refused and never applied unseen.
function CaseStepForm({ ctx, incident: x, list, action }: { ctx: View; incident: CyberCase; list: CaseList; action: string }) {
  const { v } = ctx, decide = (body: Record<string, unknown>) => send(ctx, `cyber-incidents/${x.id}/decision`, { expectedVersion: x.version, action, ...body })
  const prepare = (areas: readonly string[], fields: Field[]) => <StepForm ctx={ctx} id={x.id} action={action} rule={list.closureRule} areas={areas} fields={fields} onSubmit={(y, given) => send(ctx, `cyber-incidents/${x.id}/step`, { expectedVersion: x.version, action, privacyImpact: null, ...given, ...y })}/>
  if (action === 'TRIAGE') { const scale = list.severityScale
    return <HrForm t={v} id={'triage-' + x.id} label={v.a_TRIAGE} submit={v.save} disabled={ctx.disabled} fields={[...(scale ? [pick(v, 'severity', severities, scale.id === x.severityRule?.id ? x.severity : 'UNASSESSED')] : []),
      { ...pick(v, 'safetyImpact', impacts, x.safetyImpact), hint: v.claimHint }, pick(v, 'privacyImpact', privacyImpacts, x.privacyImpact), reason(v)]}
      onSubmit={y => { const severity = y.severity ?? 'UNASSESSED'; decide({ ...y, severity, ruleId: severity === 'UNASSESSED' ? null : scale?.id ?? null }) }}>
      <RuleLine rule={scale} kind="CYBER_SEVERITY_SCALE" language={ctx.language} go={ctx.go}/>{scale && <ul>{scale.items.map(i => <li key={i.key}>{word(v, i.area)}: <bdi>{seedText(i.text)}</bdi></li>)}</ul>}</HrForm> }
  if (action === 'RECORD_RESTORATION') return <RestorationForm ctx={ctx} incident={x} list={list}/>
  // Confirmed personal data stay confirmed; only a new assessment changes them.
  if (action === 'REQUEST_CLOSURE') return prepare(closingAreas, [pick(v, 'privacyImpact', x.privacyImpact === 'CONFIRMED' ? ['CONFIRMED'] : ['CONFIRMED', 'NONE_IDENTIFIED'], x.privacyImpact === 'CONFIRMED' || x.privacyImpact === 'NONE_IDENTIFIED' ? x.privacyImpact : null)])
  if (action === 'REOPEN') return <StepForm ctx={ctx} id={x.id} action={action} rule={null} fields={[pick(v, 'cause', causes, null)]} onSubmit={y => decide(y)}/>
  if (action === 'NO_CONTAINMENT') return <StepForm ctx={ctx} id={x.id} action={action} rule={list.responseMethod} areas={['NO_CONTAINMENT']} onSubmit={(y, given) => decide({ ...y, ...given })}/>
  return <StepForm ctx={ctx} id={x.id} action={action} rule={action === 'RETURN' ? null : list.closureRule} onSubmit={(y, given) => decide({ ...y, ruleId: given.ruleId })}/>
}
// CYP-012: the restoration names its evidence itself. The current evidence of the case is selected; evidence the author cannot open stays linked.
function RestorationForm({ ctx, incident: x, list }: { ctx: View; incident: CyberCase; list: CaseList }) {
  const { v } = ctx, [evidenceIds, setEvidence] = useState(() => x.evidence.filter(e => e.current).map(e => e.id))
  return <StepForm ctx={ctx} id={x.id} action="RECORD_RESTORATION" rule={list.closureRule} areas={restorationAreas}
    onSubmit={(y, given) => send(ctx, `cyber-incidents/${x.id}/step`, { expectedVersion: x.version, action: 'RECORD_RESTORATION', privacyImpact: null, evidenceIds, ...given, ...y })}>
    {list.evidenceState === 'WITHHELD' ? <p className="technical-note">{v.evidenceHidden}</p> : <Picks label={v.restorationEvidence} options={list.evidence} value={evidenceIds} onChange={setEvidence}/>}</StepForm>
}
function ProposalStep({ ctx, rest, item: p, method, action }: { ctx: View; rest: string; item: Containment; method: RuleRef | null; action: string }) {
  const { v } = ctx, form = (areas: readonly string[], path: string, body: Record<string, unknown>) => <StepForm ctx={ctx} id={p.id} action={action} rule={areas.length ? method : null} areas={areas}
    onSubmit={(y, given) => send(ctx, rest + path, { expectedVersion: p.version, ...body, ...y, ...(areas.length ? given : {}) })}/>
  if (action === 'CARRY_OUT') return <HrForm t={v} id={`CARRY_OUT-${p.id}`} label={v.a_CARRY_OUT} submit={v.a_CARRY_OUT} zone="UTC" disabled={ctx.disabled} fields={[{ name: 'performedAt', kind: 'time', required: true }, pick(v, 'effectState', observations, 'UNKNOWN'),
    { name: 'note', kind: 'area', required: true, max: 2000, hint: v.reasonMin }]} onSubmit={y => send(ctx, rest + '/effect', { expectedVersion: p.version, ...y })}/>
  return action === 'AUTHORIZE_OT' ? form(['OT_AUTHORISATION'], '/ot-authorization', {}) : form(action === 'AUTHORIZE' ? ['CONTAINMENT'] : [], '/review', { action })
}
function Proposal({ ctx, item: p, incident, list }: { ctx: View; item: Containment; incident: CyberCase; list: CaseList }) {
  const { v, language } = ctx, rest = `cyber-incidents/${incident.id}/containment/${p.id}`, when = (iso: string | null) => showInstant(language, iso, v)
  return <li data-proposal={p.id}>{word(v, p.targetKind)} · {word(v, p.effect)}{p.assetId && <> · {systemNames(v, list.assets, [p.assetId])}</>} <RecordState t={v} state={p.state}/> · {showInstant(language, p.proposedAt, v)} · {p.proposedByYou ? v.you : v.otherPerson}
    <br/><bdi>{p.rationale}</bdi><br/>{v.notSent}{p.decisionReason && <><br/><bdi>{p.decisionReason}</bdi> · {showInstant(language, p.decidedAt, v)}</>}
    {p.needsOt && ['SUBMITTED', 'AUTHORIZED'].includes(p.state) && p.otAuthorizedAt === null && <p className="technical-note">{v.otNeeded}</p>}
    {p.otAuthorizedAt !== null && <><p>{v.otDone} · {when(p.otAuthorizedAt)} · <bdi>{p.otReason}</bdi></p><Used ctx={ctx} rule={p.otRule} answers={p.otAnswers}/></>}
    {p.rule && <Used ctx={ctx} rule={p.rule} answers={p.answers}/>}{p.validUntil && p.state === 'AUTHORIZED' && <p className="technical-note">{p.expired ? v.expiredNote : fill(v.authorizedUntil, { date: when(p.validUntil) })}</p>}
    {p.performedAt && <p>{v.f_performedAt}: {when(p.performedAt)} · {word(v, p.effectState)} · <bdi>{p.effectNote}</bdi></p>}{p.endedAt && <p><bdi>{p.endReason}</bdi> · {when(p.endedAt)}</p>}
    {p.caseCorrected && <p className="technical-note" data-state="case-corrected">{v.code_containment_case_corrected}</p>}
    {p.steps.map(s => s.refusal !== null ? <Refused key={s.action} v={v} step={s}/> : <ProposalStep key={s.action} ctx={ctx} rest={rest} item={p} method={list.responseMethod} action={s.action}/>)}</li>
}
function ProposalForm({ ctx, incident, list }: { ctx: View; incident: CyberCase; list: CaseList }) {
  const { v } = ctx, [id] = useState(() => crypto.randomUUID())
  return <HrForm t={v} id={'contain-' + incident.id} label={v.a_PROPOSE_CONTAINMENT} submit={v.save} disabled={ctx.disabled} fields={[{ name: 'assetId', kind: 'select', options: systems(list.assets, incident.content.assetIds).map(a => [a.id, a.label] as const) },
    pick(v, 'targetKind', targets, null), pick(v, 'effect', effects, null), { name: 'rationale', kind: 'area', required: true, max: 2000, hint: v.reasonMin }]}
    onSubmit={x => send(ctx, `cyber-incidents/${incident.id}/containment`, { id, expectedVersion: incident.version, ...x })}/>
}
function CaseForm({ ctx, list, item, close }: { ctx: View; list: CaseList; item?: CyberCase; close: () => void }) {
  const { v } = ctx, c = item?.content, [id] = useState(() => item?.id ?? crypto.randomUUID()), [links, setLinks] = useState<Linked>({ assetIds: c?.assetIds ?? [], evidenceIds: c?.evidenceIds ?? [] })
  const linkable = list.safetyEventState === 'AVAILABLE' && (!item || item.safetyEvent.state === 'NOT_LINKED')
  return <HrForm page onCancel={close} sections={[{ title: patternText('details'), fields: ['summary', 'threatCategory', 'safetyEventId', 'initialObservation', 'observedAt', 'uncertaintyReason', 'notes', 'reason'] }]} after={<Links ctx={ctx} list={list} value={links} onChange={setLinks}/>} t={v} id={'case-' + (item?.id ?? 'new')} label={item ? v.a_CORRECT : v.newCase} submit={v.save} zone="UTC" disabled={ctx.disabled} fields={[{ name: 'summary', required: true, max: 500, initial: c?.summary, hint: v.reasonMin },
    { name: 'initialObservation', kind: 'area', required: true, max: 4000, initial: c?.initialObservation, hint: v.reasonMin }, { name: 'observedAt', kind: 'time', initial: wall(c?.observedAt ?? null, 'UTC'), iso: c?.observedAt },
    { name: 'uncertaintyReason', kind: 'area', max: 1000, initial: c?.uncertaintyReason ?? '', hint: v.timeHint }, pick(v, 'threatCategory', threats, c?.threatCategory, false),
    ...(linkable ? [{ name: 'safetyEventId', kind: 'select', options: list.safetyEvents.map(e => [e.id, e.label] as const), hint: v.eventHint } satisfies Field] : []), { name: 'notes', kind: 'area', max: 2000, initial: c?.notes ?? '' }, ...(item ? [{ ...reason(v), hint: v.correctHint }] : [])]}
    onSubmit={({ safetyEventId, reason: why, ...x }) => send(ctx, 'cyber-incidents', { id, expectedVersion: item?.version ?? null, safetyEventId: safetyEventId ?? null, reason: why ?? null,
      // An exact time is claimed only when the author gives no doubt about it.
      content: { ...x, timePrecision: x.observedAt && !x.uncertaintyReason ? 'EXACT' : 'UNKNOWN', ...links } })}><p className="form-section__description">{v.noSecrets}</p></HrForm>
}
