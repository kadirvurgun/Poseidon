import { useCallback, useMemo, useState, type ReactNode } from 'react'
import { Button } from '../components/ui/button'
import type { Locale } from '../i18n'
import { localizedCopy, localizedText } from '../i18n/messages'
import { session as readSession } from './api'
import { fill } from './AnalyticsShell'
import { Confirm, History, Missing, planningCopy, RecordState, say, showInstant, type Ctx } from './crew-planning-shared'
import { backups, criticalities, cyberApi, cyberCommand, effects, exposures, impacts, implementations, itOtClasses, likelihoods, privacyImpacts, restrictions, targets, threats,
  type AssetOption, type CaseList, type Containment, type ControlList, type CyberAsset, type CyberCase, type CyberControl, type Evidence, type Option } from './cyber-records-api'
import { Facts, HrForm, HrNotice, HrState, reasonField, useHrCommand, useHrData, wall, type Field } from './hr-shared'
import { useOnline } from './UatWorkspace'
import './hr.css'
import { presentTitle } from '../lib/synthetic-text'

// SCREENS-CYBER (63.06): the records behind cyber-control, cyber-incident and the company inventory. Every value is a declaration of a
// named account. Nothing here scans, isolates or releases a system, and no state has a "secure" colour.
const cyber = localizedCopy('CyberRecords_tsx_copy'), dashboard = localizedCopy('CommandDashboard_tsx_copy'), safety = localizedCopy('SafetyEvents_tsx_copy'), trust = localizedCopy('DataTrust_tsx_copy'),
  parameter = localizedCopy('Parameter_tsx_copy'), technical = localizedCopy('TechnicalRecords_tsx_copy'), screens = localizedCopy('TechnicalScreens_tsx_copy'), risk = localizedCopy('RiskWorkspace_tsx_copy'),
  regulatory = localizedCopy('RegulatoryReview_tsx_copy'), departure = localizedCopy('DepartureReadiness_tsx_copy'), leave = localizedCopy('HrLeave_tsx_copy'), assurance = localizedCopy('IndustryAssurance_tsx_copy'), voyage = localizedCopy('VoyageRecords_tsx_copy')

const copyOf = (language: Locale) => {
  const c = cyber[language], p = planningCopy(language), s = safety[language]
  return { ...p, ...c, reasonHint: p.reasonHint,
    // One word per meaning: names, levels and states keep the label of the screen that owns them.
    f_name: leave[language].f_name, f_criticality: technical[language].criticality, f_responsibleRole: screens[language].responsible, f_scope: s.scope, f_likelihood: risk[language].likelihood, f_severity: s.colSeverity, f_summary: s.f_summary,
    f_observation: assurance[language].observation, f_companyId: p.f_legalEntityId, f_rationale: p.rationale, f_assetId: localizedText(language, 'pairs.m_0e986037a7ebffd5'),
    st_DECLARED: dashboard[language].row_DECLARED, st_APPROVED: p.v_Approved, st_FAIL: p.check_FAIL, st_UNKNOWN: p.unknown, a_APPROVE: p.approve, a_CORRECT: voyage[language].a_CORRECT, code_duplicate_code: p.code_already_used,
    val_UNKNOWN: p.unknown, val_LOW: s.sev_LOW, val_MEDIUM: s.sev_MEDIUM, val_HIGH: s.sev_HIGH, val_CRITICAL: technical[language].sv_CRITICAL, val_YES: p.yes, val_NO: p.no, val_NONE: p.none, val_OTHER: p.v_Other,
    val_IMPLEMENTED: parameter[language].status_IMPLEMENTED, val_CONFIRMED: regulatory[language].verdict_CONFIRMED, val_HOLD: departure[language].decision_HOLD, val_UNASSESSED: risk[language].notAssessed, val_POSSIBLE: c.val_POTENTIAL }
}
type Copy = ReturnType<typeof copyOf>
type View = Ctx & { v: Copy }
// Words of the same records in the lists of the command screens.
export const cyberWord = (language: Locale, key: string): string | undefined => (copyOf(language) as Record<string, string>)[key]
// The lists of the owning screen are replaced by the panel, so one record is never shown twice on one page.
const ownSections: Record<string, readonly string[]> = { 'cyber-control': ['cyber_controls', 'cyber_assets'], 'cyber-incident': ['cyber_case'], 'cyber-readiness-dashboard': ['cyber_company_assets'] }
// Control and case need one vessel. The company inventory belongs to no vessel and is shown in the fleet view.
export const cyberSections = (screen: string, vessel: string | null): readonly string[] =>
  Object.hasOwn(ownSections, screen) && (screen === 'cyber-readiness-dashboard') === (vessel === null) ? ownSections[screen] : []

const bodies: Record<string, (p: { ctx: View }) => ReactNode> = { cyber_controls: Controls, cyber_assets: Assets, cyber_case: Cases, cyber_company_assets: Assets }
export function CyberRecordsPanel({ sections, vessel, language }: { sections: readonly string[]; vessel: string | null; language: Locale }) {
  const v = useMemo(() => copyOf(language), [language]), offline = useOnline()
  const [reload, setReload] = useState(0), refresh = useCallback(() => setReload(x => x + 1), [setReload])
  // A step belongs to the account the records were read with; another account on the same browser is refused.
  const head = useHrData(`session:${reload}`, readSession), user = head.data
  const cmd = useHrCommand(user, offline, refresh)
  const ctx: View = { t: v, v, language, vessel: vessel ?? '', window: null, reload, refresh, disabled: cmd.busy || offline || user === null || cmd.notice === 'uncertain', run: cmd.run, go: () => undefined }
  return <div className="hr-workspace" data-testid="cyber-records">
    <HrNotice t={v} cmd={cmd} offline={offline} reload={() => { cmd.clear(); refresh() }}/>
    {head.error && <HrState t={v} loading={false} error={head.error} retry={refresh}/>}
    <p className="technical-note">{v.noSecrets}</p>
    {sections.map(key => { const Body = bodies[key], title = (dashboard[language] as Record<string, string>)[`sec_${key}`]
      return <section key={key} className="technical-panel" aria-label={title} data-own={key}><h2>{title}</h2><Body ctx={ctx}/></section> })}
  </div>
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
function List<T extends { id: string; state: string }>({ ctx, items, label, detail }: { ctx: View; items: T[]; label: (x: T) => ReactNode; detail: (x: T) => ReactNode }) {
  const [open, setOpen] = useState<string | null>(null)
  return items.length === 0 ? <p role="status" data-state="empty">{ctx.v.nothing}</p> : <ul className="hr-list">{items.map(x => <li key={x.id} data-record={x.id}>
    <Button type="button" variant="link" aria-expanded={open === x.id} onClick={() => setOpen(open === x.id ? null : x.id)}>{label(x)}</Button> <RecordState t={ctx.v} state={x.state}/>{open === x.id && detail(x)}</li>)}</ul>
}
function Picks({ label, options, value, onChange }: { label: string; options: Option[]; value: string[]; onChange: (ids: string[]) => void }) {
  return <fieldset><legend>{label}</legend>{options.map(o => <p key={o.id}><label><input type="checkbox" checked={value.includes(o.id)} onChange={e => onChange(e.target.checked ? [...value, o.id] : value.filter(x => x !== o.id))}/> <bdi>{o.label}</bdi></label></p>)}</fieldset>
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
const Closed = ({ v, label, codes }: { v: Copy; label: string; codes: string[] }) => <div data-state="blocked"><p>{label}</p><ul>{codes.map(c => <li key={c} data-code={c}>{say(v, 'why_' + c)}</li>)}</ul></div>

// Inventory of one vessel, or of the companies when no vessel is chosen.
type AssetSource = { items: CyberAsset[]; truncated: boolean; canWrite: boolean; equipmentState: string; equipment: Option[]; companies: Option[] }
function Assets({ ctx }: { ctx: View }) {
  const { v, reload, vessel } = ctx
  const list = useHrData<AssetSource>(`${vessel}:${reload}`, async signal => vessel ? { ...await cyberApi.assets(vessel, signal), companies: [] } : { ...await cyberApi.companyAssets(signal), equipmentState: 'AVAILABLE', equipment: [] }), data = list.data
  if (!data) return <HrState t={v} loading={list.loading} error={list.error} retry={ctx.refresh}/>
  const company = (a: CyberAsset) => data.companies.find(c => c.id === a.companyId)?.label
  return <>
    <p className="technical-note">{v.assetNote}</p>{data.truncated && <p className="technical-note">{v.truncated}</p>}
    <List ctx={ctx} items={data.items} label={a => <bdi>{[company(a), a.content.code, a.content.name].filter(Boolean).join(' · ')}</bdi>} detail={a => <AssetDetail key={a.revision} ctx={ctx} item={a} list={data}/>}/>
    {data.canWrite && <AssetForm ctx={ctx} list={data} key={'new' + reload}/>}
  </>
}
function AssetDetail({ ctx, item: a, list }: { ctx: View; item: CyberAsset; list: AssetSource }) {
  const { v } = ctx, c = a.content, detail = useHrData(`${a.id}:${a.revision}:${ctx.reload}`, signal => cyberApi.assetHistory(ctx.vessel || null, a.id, signal))
  const equipment = a.equipmentState === 'WITHHELD' ? v.hidden : a.equipmentLabel ? <bdi>{a.equipmentLabel}</bdi> : c.equipmentId?.slice(0, 8) ?? v.none
  return <div>
    <Facts items={[[v.f_function, note(c.function, v)], [v.f_itOt, word(v, c.itOt)], [v.f_criticality, word(v, c.criticality)], [v.f_zoneName, note(c.zoneName, v)], [v.f_responsibleRole, note(c.responsibleRole, v)],
      ...(a.companyId ? [] : [[v.f_equipmentId, equipment] as [string, ReactNode]]), [v.f_notes, note(c.notes, v)]]}/>
    {list.canWrite && <>{a.state === 'DECLARED' && <AssetForm ctx={ctx} list={list} item={a}/>}
      <Decisions ctx={ctx} id={a.id} rest={`cyber-assets/${a.id}/state`} version={a.version} actions={[a.state === 'DECLARED' ? 'RETIRE' : 'RESTORE']}/></>}
    {!detail.data ? <HrState t={v} loading={detail.loading} error={detail.error} retry={ctx.refresh}/> : <History ctx={ctx} rows={detail.data.history}/>}
  </div>
}
function AssetForm({ ctx, list, item }: { ctx: View; list: AssetSource; item?: CyberAsset }) {
  const { v, vessel } = ctx, c = item?.content, [id] = useState(() => item?.id ?? crypto.randomUUID()), linked = c?.equipmentId
  // Equipment that is no longer in the list stays selected, so that saving never drops a recorded link.
  const equipment = [...list.equipment.map(e => [e.id, e.label] as const), ...(linked && !list.equipment.some(e => e.id === linked) ? [[linked, linked.slice(0, 8)] as const] : [])]
  const fields: Field[] = [...(vessel || item ? [] : [{ name: 'companyId', kind: 'select', required: true, options: list.companies.map(x => [x.id, x.label] as const) } satisfies Field]),
    { name: 'code', required: true, max: 40, initial: c?.code, hint: v.codeHint }, { name: 'name', required: true, max: 160, initial: c?.name }, { name: 'function', kind: 'area', max: 500, initial: c?.function ?? '' },
    pick(v, 'itOt', itOtClasses, c?.itOt, false), pick(v, 'criticality', criticalities, c?.criticality), { name: 'zoneName', max: 120, initial: c?.zoneName ?? '' }, { name: 'responsibleRole', max: 160, initial: c?.responsibleRole ?? '' },
    ...(vessel && list.equipmentState === 'AVAILABLE' ? [{ name: 'equipmentId', kind: 'select', initial: linked ?? '', options: equipment } satisfies Field] : []), { name: 'notes', kind: 'area', max: 2000, initial: c?.notes ?? '' }]
  return <HrForm t={v} id={'asset-' + (item?.id ?? 'new')} label={item ? v.edit : v.newAsset} submit={v.save} fields={fields} disabled={ctx.disabled} onSubmit={({ companyId, ...x }) => send(ctx, 'cyber-assets',
    { id, expectedVersion: item?.version ?? null, ...(vessel ? {} : { companyId: item?.companyId ?? companyId }), content: { equipmentId: null, ...x } })}/>
}

function Controls({ ctx }: { ctx: View }) {
  const { v, vessel, reload } = ctx, list = useHrData(`${vessel}:${reload}`, signal => cyberApi.controls(vessel, signal)), data = list.data
  if (!data) return <HrState t={v} loading={list.loading} error={list.error} retry={ctx.refresh}/>
  return <>
    <p className="technical-note">{v.controlNote}</p><Closed v={v} label={v.notPublished} codes={data.publicationMissing}/>{data.truncated && <p className="technical-note">{v.truncated}</p>}
    <List ctx={ctx} items={data.items} label={x => <bdi>{x.content.code} · {x.content.title}</bdi>} detail={x => <ControlDetail key={x.revision} ctx={ctx} item={x} list={data}/>}/>
    {data.canWrite && <ControlForm ctx={ctx} list={data} key={'new' + reload}/>}
  </>
}
function ControlDetail({ ctx, item: x, list }: { ctx: View; item: CyberControl; list: ControlList }) {
  const { v, vessel, language } = ctx, c = x.content, editable = x.state === 'DRAFT' || x.state === 'RETURNED', rest = `cyber-controls/${x.id}`
  const detail = useHrData(`${x.id}:${x.revision}:${ctx.reload}`, signal => cyberApi.control(vessel, x.id, signal))
  const steps = [...(editable && x.missingFields.length === 0 ? ['SUBMIT'] : []), ...(x.state === 'APPROVED' || x.state === 'REJECTED' ? ['REVISE'] : []), ...(x.state === 'IN_REVIEW' || x.state === 'RETIRED' ? [] : ['RETIRE'])]
  return <div>
    <Facts items={[[v.f_scope, note(c.scope, v)], [v.f_responsibleRole, note(c.responsibleRole, v)], [v.f_procedureRef, note(c.procedureRef, v)], [v.f_backupRequired, word(v, c.backupRequired)], [v.f_assetIds, systemNames(v, list.assets, c.assetIds)],
      [v.f_threatCategory, word(v, c.threatCategory)], [v.f_threatStatement, note(c.threatStatement, v)], [v.f_likelihood, word(v, c.likelihood)], [v.f_exposure, word(v, c.exposure)], [v.f_safetyImpact, word(v, c.safetyImpact)], [v.f_consequence, note(c.consequence, v)],
      [v.f_proposedRestriction, word(v, c.proposedRestriction)], [v.f_implementationState, word(v, c.implementationState)], [v.f_observation, note(c.observation, v)], [v.f_observedAt, showInstant(language, c.observedAt, v)],
      [v.f_evidenceIds, <EvidenceLinks key="e" ctx={ctx} rows={x.evidence} withheld={x.evidenceWithheld}/>], [v.f_notes, note(c.notes, v)]]}/>
    {x.reviewedRevision !== null && x.state !== 'APPROVED' && <p className="technical-note">{fill(v.reviewedKept, { n: x.reviewedRevision })}</p>}
    {editable && <Missing t={v} fields={x.missingFields} label={v.missingBeforeSubmit}/>}
    {list.canWrite && <>{editable && <ControlForm ctx={ctx} list={list} item={x}/>}<Decisions ctx={ctx} id={x.id} rest={rest + '/state'} version={x.version} actions={steps}/></>}
    {x.state === 'IN_REVIEW' && (x.preparedByYou ? <p className="technical-note">{v.writtenByYou}</p> : list.canReview && <Decisions ctx={ctx} id={x.id} rest={rest + '/review'} version={x.version} actions={['APPROVE', 'RETURN', 'REJECT']}/>)}
    {!detail.data ? <HrState t={v} loading={detail.loading} error={detail.error} retry={ctx.refresh}/> : <History ctx={ctx} rows={detail.data.history}/>}
  </div>
}
function ControlForm({ ctx, list, item }: { ctx: View; list: ControlList; item?: CyberControl }) {
  const { v } = ctx, c = item?.content, [id] = useState(() => item?.id ?? crypto.randomUUID()), [links, setLinks] = useState<Linked>({ assetIds: c?.assetIds ?? [], evidenceIds: c?.evidenceIds ?? [] })
  const area = (name: 'scope' | 'threatStatement' | 'consequence' | 'observation' | 'notes', max = 2000): Field => ({ name, kind: 'area', max, initial: c?.[name] ?? '' })
  return <HrForm t={v} id={'control-' + (item?.id ?? 'new')} label={item ? v.edit : v.newControl} submit={v.save} zone="UTC" disabled={ctx.disabled} fields={[{ name: 'code', required: true, max: 40, initial: c?.code, hint: v.codeHint },
    { name: 'title', required: true, max: 160, initial: c?.title }, area('scope', 1000), { name: 'responsibleRole', max: 160, initial: c?.responsibleRole ?? '' }, { name: 'procedureRef', max: 160, initial: c?.procedureRef ?? '' },
    pick(v, 'backupRequired', backups, c?.backupRequired), pick(v, 'threatCategory', threats, c?.threatCategory, false), area('threatStatement'), pick(v, 'likelihood', likelihoods, c?.likelihood), pick(v, 'exposure', exposures, c?.exposure),
    pick(v, 'safetyImpact', impacts, c?.safetyImpact), area('consequence'), { ...pick(v, 'proposedRestriction', restrictions, c?.proposedRestriction ?? 'NONE'), hint: v.restrictionHint }, { ...pick(v, 'implementationState', implementations, c?.implementationState), hint: v.claimHint },
    area('observation'), { name: 'observedAt', kind: 'time', initial: wall(c?.observedAt ?? null, 'UTC'), iso: c?.observedAt }, area('notes')]}
    onSubmit={x => send(ctx, 'cyber-controls', { id, expectedVersion: item?.version ?? null, content: { ...x, ...links } })}><Links ctx={ctx} list={list} value={links} onChange={setLinks}/></HrForm>
}

function Cases({ ctx }: { ctx: View }) {
  const { v, vessel, reload } = ctx, list = useHrData(`${vessel}:${reload}`, signal => cyberApi.cases(vessel, signal)), data = list.data
  if (!data) return <HrState t={v} loading={list.loading} error={list.error} retry={ctx.refresh}/>
  return <>
    <p className="technical-banner" data-testid="cyber-emergency">{v.emergencyNote}</p><p className="technical-note">{v.caseNote}</p><Closed v={v} label={v.closureClosed} codes={data.closureMissing}/>
    {data.truncated && <p className="technical-note">{v.truncated}</p>}
    <List ctx={ctx} items={data.items} label={x => <bdi>{x.caseNo} · {x.content.summary}</bdi>} detail={x => <CaseDetail key={x.revision} ctx={ctx} item={x} list={data}/>}/>
    {data.canWrite && <CaseForm ctx={ctx} list={data} key={'new' + reload}/>}
  </>
}
function CaseDetail({ ctx, item: x, list }: { ctx: View; item: CyberCase; list: CaseList }) {
  const { v, vessel, language } = ctx, c = x.content, e = x.safetyEvent, detail = useHrData(`${x.id}:${x.revision}:${ctx.reload}`, signal => cyberApi.case(vessel, x.id, signal))
  const eventWords = safety[language] as unknown as Record<string, string>
  return <div>
    <Facts items={[[v.f_initialObservation, note(c.initialObservation, v)], [v.f_observedAt, c.observedAt ? showInstant(language, c.observedAt, v) : v.unknown], ...(c.uncertaintyReason ? [[v.f_uncertaintyReason, note(c.uncertaintyReason, v)] as [string, ReactNode]] : []),
      [v.f_threatCategory, word(v, c.threatCategory)], [v.f_assetIds, systemNames(v, list.assets, c.assetIds)],
      [v.f_safetyEventId, e.state === 'WITHHELD' ? v.hidden : e.state === 'NOT_LINKED' ? v.none : <><bdi>{e.eventNo}</bdi> · {eventWords['s_' + e.eventState] ?? e.eventState}</>],
      [v.f_severity, `${v.val_UNASSESSED}. ${v.severityNote}`], [v.f_safetyImpact, word(v, x.safetyImpact)], [v.f_privacyImpact, word(v, x.privacyImpact)],
      [v.f_evidenceIds, <EvidenceLinks key="e" ctx={ctx} rows={x.evidence} withheld={x.evidenceWithheld}/>], [v.f_notes, note(c.notes, v)]]}/>
    {list.canWrite && <CaseForm ctx={ctx} list={list} item={x}/>}
    {list.canDecide && (x.preparedByYou ? <p className="technical-note">{v.writtenByYou}</p> : <HrForm t={v} id={'triage-' + x.id} label={v.a_TRIAGE} submit={v.save} disabled={ctx.disabled}
      fields={[{ ...pick(v, 'safetyImpact', impacts, x.safetyImpact), hint: v.claimHint }, pick(v, 'privacyImpact', privacyImpacts, x.privacyImpact), reason(v)]}
      onSubmit={y => send(ctx, `cyber-incidents/${x.id}/decision`, { expectedVersion: x.version, action: 'TRIAGE', severity: 'UNASSESSED', ...y })}/>)}
    {!detail.data ? <HrState t={v} loading={detail.loading} error={detail.error} retry={ctx.refresh}/> : <>
      <section aria-label={v.containment}><h3>{v.containment}</h3><p className="technical-note">{v.containmentNote}</p>
        {detail.data.containments.length > 0 && <ol className="hr-list">{detail.data.containments.map(p => <Proposal key={p.id} ctx={ctx} item={p} incident={x} list={list}/>)}</ol>}
        {list.canWrite && x.state !== 'REPORTED' && <ProposalForm ctx={ctx} incident={x} list={list}/>}</section>
      <History ctx={ctx} rows={detail.data.history}/></>}
  </div>
}
function Proposal({ ctx, item: p, incident, list }: { ctx: View; item: Containment; incident: CyberCase; list: CaseList }) {
  const { v, language } = ctx
  return <li data-proposal={p.id}>{word(v, p.targetKind)} · {word(v, p.effect)}{p.assetId && <> · {systemNames(v, list.assets, [p.assetId])}</>} <RecordState t={v} state={p.state}/> · {showInstant(language, p.proposedAt, v)} · {p.proposedByYou ? v.you : v.otherPerson}
    <br/><bdi>{p.rationale}</bdi><br/>{v.notSent}{p.decisionReason && <><br/><bdi>{p.decisionReason}</bdi> · {showInstant(language, p.decidedAt, v)}</>}
    {p.state === 'SUBMITTED' && <><p className="technical-note" data-code={p.authorizationMissing}>{v[`code_${p.authorizationMissing}`]}</p>
      {list.canDecide && (p.proposedByYou ? <p className="technical-note">{v.writtenByYou}</p> : <Decisions ctx={ctx} id={p.id} rest={`cyber-incidents/${incident.id}/containment/${p.id}/review`} version={p.version} actions={['RETURN', 'REJECT']}/>)}</>}</li>
}
function ProposalForm({ ctx, incident, list }: { ctx: View; incident: CyberCase; list: CaseList }) {
  const { v } = ctx, [id] = useState(() => crypto.randomUUID())
  return <HrForm t={v} id={'contain-' + incident.id} label={v.a_PROPOSE_CONTAINMENT} submit={v.save} disabled={ctx.disabled} fields={[{ name: 'assetId', kind: 'select', options: systems(list.assets, []).map(a => [a.id, a.label] as const) },
    pick(v, 'targetKind', targets, null), pick(v, 'effect', effects, null), { name: 'rationale', kind: 'area', required: true, max: 2000, hint: v.reasonMin }]}
    onSubmit={x => send(ctx, `cyber-incidents/${incident.id}/containment`, { id, expectedVersion: incident.version, ...x })}/>
}
function CaseForm({ ctx, list, item }: { ctx: View; list: CaseList; item?: CyberCase }) {
  const { v } = ctx, c = item?.content, [id] = useState(() => item?.id ?? crypto.randomUUID()), [links, setLinks] = useState<Linked>({ assetIds: c?.assetIds ?? [], evidenceIds: c?.evidenceIds ?? [] })
  const linkable = list.safetyEventState === 'AVAILABLE' && (!item || item.safetyEvent.state === 'NOT_LINKED')
  return <HrForm t={v} id={'case-' + (item?.id ?? 'new')} label={item ? v.a_CORRECT : v.newCase} submit={v.save} zone="UTC" disabled={ctx.disabled} fields={[{ name: 'summary', required: true, max: 500, initial: c?.summary, hint: v.reasonMin },
    { name: 'initialObservation', kind: 'area', required: true, max: 4000, initial: c?.initialObservation, hint: v.reasonMin }, { name: 'observedAt', kind: 'time', initial: wall(c?.observedAt ?? null, 'UTC'), iso: c?.observedAt },
    { name: 'uncertaintyReason', kind: 'area', max: 1000, initial: c?.uncertaintyReason ?? '', hint: v.timeHint }, pick(v, 'threatCategory', threats, c?.threatCategory, false),
    ...(linkable ? [{ name: 'safetyEventId', kind: 'select', options: list.safetyEvents.map(e => [e.id, e.label] as const), hint: v.eventHint } satisfies Field] : []), { name: 'notes', kind: 'area', max: 2000, initial: c?.notes ?? '' }, ...(item ? [{ ...reason(v), hint: v.correctHint }] : [])]}
    onSubmit={({ safetyEventId, reason: why, ...x }) => send(ctx, 'cyber-incidents', { id, expectedVersion: item?.version ?? null, safetyEventId: safetyEventId ?? null, reason: why ?? null,
      // An exact time is claimed only when the author gives no doubt about it.
      content: { ...x, timePrecision: x.observedAt && !x.uncertaintyReason ? 'EXACT' : 'UNKNOWN', ...links } })}><Links ctx={ctx} list={list} value={links} onChange={setLinks}/></HrForm>
}
