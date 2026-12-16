import { formatDay } from '../lib/datetime'
import { useState } from 'react'
import { Badge } from '../components/ui/badge'
import { credentialTone, eligibilityTone } from './crew-compliance-api'
import { Button } from '../components/ui/button'
import { fill } from './AnalyticsShell'
import { answerBody, answered, RuleAnswerList, RuleAnswers, RuleLine, ruleCopyOf, ruleWord, type AnswerDraft } from './CompanyRuleParts'
import { checkAnswers } from './company-rule-api'
import { Facts, HrForm, HrState, reasonField, useHrData, type Field } from './hr-shared'
import { crewPath, crewPlanningApi, planningCommand, planningReasons, type Duty, type EmergencyRoles, type OcimfRow, type Plan, type RequirementOption, type Rotation, type RotationDetail, type RotationSource } from './crew-planning-api'
import { checkText, choices, Confirm, GapBadge, History, MemberHead, MemberName, memberText, Missing, ReasonText, RecordState, say, showInstant, Steps, type Ctx, type PlanCopy } from './crew-planning-shared'
import { DateTimeText } from '../components/DateTimeText'
import { MatrixGrid, TimeLane, insightsCopy, type LaneBar, type LaneRow, type MatrixAxis, type MatrixCell } from '../components/insights'
import { SegmentedControl } from '../components/patterns'

type Option = readonly [string, string]
const requirementText = (t: PlanCopy, r: RequirementOption) => `${say(t, 'type_' + r.requirementType)}: ${r.reference}`

// 58.04 paragraph:637-717. The advisory evaluation with every reason; the decision stays with the responsible person.
export function CrewEligibilityView({ ctx }: { ctx: Ctx }) {
  const { t, vessel, window: w, reload, refresh } = ctx
  const { data, error, loading } = useHrData(`eligibility:${vessel}:${w?.from}:${w?.to}:${reload}`, signal => crewPlanningApi.eligibility(vessel, w, signal))
  if (!data) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  const requirement = (id: string | null) => { const r = data.requirements.find(x => x.id === id); return r ? requirementText(t, r) : null }
  return <section aria-label={t.members}><h2>{t.members}</h2><p>{t.dates}: <bdi><DateTimeText value={data.window.from} language={ctx.language}/> – <DateTimeText value={data.window.to} language={ctx.language}/></bdi></p>
    <p><a href={`/app/safe-manning/${vessel}`}>{t.titleManning}</a> · <a href={`/app/competency-management/${vessel}`}>{t.competenceTitle}</a> · <a href={`/app/watchkeeping/${vessel}`}>{t.ledgers}</a></p>
    {data.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
    {data.rows.length === 0 ? <p data-state="empty">{t.noMembers}</p> : <ul className="hr-list">{data.rows.map(r => { const met = r.gaps.filter(g => g.state === 'SATISFIED'); return <li key={r.member.assignmentId} data-assignment={r.member.assignmentId}>
      <MemberHead t={t} m={r.member}><Badge tone={eligibilityTone(r.state)} data-eligibility={r.state}>{say(t, 'state_' + r.state)}</Badge></MemberHead>
      <h4>{t.colReasons}</h4><ul className="hr-list">{r.reasons.map((x, i) => <li key={i} data-reason={x.code}>
        <Badge tone={x.severity === 'INFO' ? 'neutral' : eligibilityTone(x.severity)}>{say(t, 'state_' + x.severity)}</Badge> {say(t, 'dim_' + x.dimension)}: <ReasonText t={t} code={x.code}/>
        {requirement(x.requirementId) && <> · <bdi>{requirement(x.requirementId)}</bdi></>}</li>)}</ul>
      {met.length > 0 && <details><summary>{t.satisfiedItems} ({met.length})</summary><ul className="hr-list">{met.map(g => <li key={g.requirementId}>
        <GapBadge t={t} state={g.state}/> <bdi>{requirement(g.requirementId) ?? say(t, 'type_' + g.type)}</bdi> · <ReasonText t={t} code={g.reason}/></li>)}</ul></details>}
    </li> })}</ul>}
  </section>
}

// 61.02 paragraph:198, 2250-2278. Planned duties of the muster list; never who is present.
export function EmergencyRolesView({ ctx }: { ctx: Ctx }) {
  const { t, vessel, window: w, reload, refresh } = ctx
  const { data, error, loading } = useHrData(`emergency:${vessel}:${w?.from}:${w?.to}:${reload}`, signal => crewPlanningApi.emergencyRoles(vessel, w, signal))
  if (!data) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  const person = (id: string | null) => {
    if (!id) return t.notAssigned
    const m = data.members.find(x => x.assignmentId === id)
    return m ? memberText(t, m) : `${t.presence_OutsidePeriod} (${id.slice(0, 8)})`
  }
  const requirement = (id: string | null) => {
    if (!id) return t.notRecorded
    const r = data.requirements.find(x => x.id === id)
    return r ? requirementText(t, r) : t.hidden
  }
  return <section aria-label={t.duties}><h2>{t.duties}</h2><p>{t.dates}: <bdi><DateTimeText value={data.window.from} language={ctx.language}/> – <DateTimeText value={data.window.to} language={ctx.language}/></bdi> · <a href={`/app/crew-roster/${vessel}`}>{t.openRoster}</a></p>
    {data.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
    {data.duties.length === 0 ? <p data-state="empty">{t.noDuties}</p> : <ul className="hr-list">{data.duties.map(d => <li key={d.id} data-duty={d.id}>
      <h3><bdi>{d.scenario}</bdi> · <bdi dir="ltr">{d.dutyCode}</bdi> {d.result === 'RETIRED' ? <RecordState t={t} state="RETIRED"/>
        : <Badge tone={d.result === 'FAIL' ? 'danger' : 'warning'} data-result={d.result}>{d.result === 'FAIL' ? t.dutyGap : t.dutyUnconfirmed}</Badge>}</h3>
      <Facts items={[[t.f_duty, d.duty ?? t.notRecorded], [t.f_assemblyPoint, d.assemblyPoint ?? t.notRecorded], [t.primary, person(d.primaryAssignmentId)], [t.substitute, person(d.substituteAssignmentId)],
        [t.requirement, requirement(d.requirementId)], [t.f_vacancyReason, d.vacancyReason ?? t.none]]}/>
      {d.checks.length > 0 && <ul className="hr-list" aria-label={t.checks}>{d.checks.map(c => <li key={c.code} data-check={c.code}>{checkText(t, c.code)} ·{' '}
        <Badge tone={c.state === 'FAIL' ? 'danger' : c.state === 'UNKNOWN' ? 'warning' : 'neutral'} data-check-state={c.state}>{say(t, 'check_' + c.state)}</Badge></li>)}</ul>}
      {data.canWrite && <DutyForm key={d.version} ctx={ctx} data={data} duty={d}/>}</li>)}</ul>}
    {data.canWrite && <DutyForm ctx={ctx} data={data} duty={null}/>}
  </section>
}

function DutyForm({ ctx, data, duty: d }: { ctx: Ctx; data: EmergencyRoles; duty: Duty | null }) {
  const { t, vessel, disabled, run } = ctx, [id] = useState(() => d?.id ?? crypto.randomUUID())
  // A person outside the dates stays selectable for this duty, so that saving another field does not remove the person silently.
  const people = (current: string | null | undefined): Option[] => [...data.members.map((m): Option => [m.assignmentId, memberText(t, m)]),
    ...current && !data.members.some(m => m.assignmentId === current) ? [[current, `${t.presence_OutsidePeriod} (${current.slice(0, 8)})`] as Option] : []]
  const needs: Option[] = [...data.requirements.map((r): Option => [r.id, requirementText(t, r)]), ...d?.requirementId && !data.requirements.some(r => r.id === d.requirementId) ? [[d.requirementId, t.hidden] as Option] : []]
  const fixed: Field[] = d ? [] : [{ name: 'scenario', required: true, max: 64, hint: t.scenarioHint }, { name: 'dutyCode', required: true, max: 64 }]
  const status: Field[] = d ? [{ name: 'status', kind: 'select', required: true, options: choices(t, 'st_', ['ACTIVE', 'RETIRED']), initial: d.status }] : []
  return <HrForm t={t} id={`duty-${d?.id ?? 'new'}`} label={d ? t.edit : t.newDuty} submit={t.save} disabled={disabled} fields={[...fixed, { name: 'duty', initial: d?.duty ?? '' }, { name: 'assemblyPoint', initial: d?.assemblyPoint ?? '' },
    { name: 'primaryAssignmentId', kind: 'select', options: people(d?.primaryAssignmentId), initial: d?.primaryAssignmentId ?? '' },
    { name: 'substituteAssignmentId', kind: 'select', options: people(d?.substituteAssignmentId), initial: d?.substituteAssignmentId ?? '', hint: t.substituteHint },
    { name: 'requirementId', kind: 'select', options: needs, initial: d?.requirementId ?? '' }, { name: 'vacancyReason', max: 500, initial: d?.vacancyReason ?? '', hint: t.vacancyHint }, ...status]}
    onSubmit={v => void run(planningCommand(crewPath(vessel, 'emergency-roles'), { id, expectedVersion: d?.version ?? null, scenario: d?.scenario ?? v.scenario, dutyCode: d?.dutyCode ?? v.dutyCode, duty: v.duty,
      assemblyPoint: v.assemblyPoint, primaryAssignmentId: v.primaryAssignmentId, substituteAssignmentId: v.substituteAssignmentId, requirementId: v.requirementId, vacancyReason: v.vacancyReason, status: v.status ?? 'ACTIVE' }))}/>
}

// 52.01 paragraph:1908-1980. A plan is a proposal: it opens no assignment, sign-on or travel, and approval stays closed.
export function RotationView({ ctx }: { ctx: Ctx }) {
  const { t, vessel, reload, refresh, language } = ctx
  const { data, error, loading } = useHrData(`rotation:${vessel}:${reload}`, signal => crewPlanningApi.rotation(vessel, signal))
  if (!data) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  const assignment = (id: string | null) => {
    if (!id) return t.notRecorded
    const a = data.assignments.find(x => x.assignmentId === id)
    return a ? `${memberText(t, a)} · ${a.vesselName} · ${a.from ? formatDay(a.from, { locale: language }) : t.notRecorded} – ${a.to ? formatDay(a.to, { locale: language }) : t.openEnded}` : id.slice(0, 8)
  }
  const position = (id: string | null) => { const p = data.positions.find(x => x.id === id); return p ? [p.code, p.rank].filter(Boolean).join(' · ') : id?.slice(0, 8) ?? t.notRecorded }
  const here = data.assignments.filter(a => a.vesselId.toLowerCase() === vessel)
  return <>
    <RuleLine rule={data.handoverRule} kind="CREW_HANDOVER_RULE" language={language} go={ctx.go}/><p>{t.b_TRAVEL_AND_VISA_SOURCE_UNAVAILABLE}</p>
    {data.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
    <RotationLane t={t} language={language} here={here} plans={data.plans}/>
    <section aria-label={t.currentCrew}><h2>{t.currentCrew}</h2>{here.length === 0 ? <p data-state="empty">{t.noMembers}</p> : <ul className="hr-list">{here.map(a => <li key={a.assignmentId}><MemberName t={t} m={a}/> · {a.positionCode ?? t.notRecorded}
      <p><bdi><DateTimeText value={a.from} language={language} empty={t.notRecorded}/> – <DateTimeText value={a.to} language={language} empty={t.openEnded}/></bdi> · {t.contractEnd}: <DateTimeText value={a.contractEndDate} language={language} empty={t.notRecorded}/></p></li>)}</ul>}</section>
    <section aria-label={t.plans}><h2>{t.plans}</h2>
      {data.plans.length === 0 ? <p data-state="empty">{t.empty}</p> : <ul className="hr-list">{data.plans.map(p => {
        const draft = ['DRAFT', 'RETURNED'].includes(p.state), approved = p.state === 'APPROVED', reviews = p.state === 'SUBMITTED' && data.canReview && !p.preparedByYou
        return <li key={p.id} data-plan={p.id}><h3><MemberName t={t} m={p}/> · {say(t, 'pr_' + p.planningReason)} <RecordState t={t} state={p.state}/></h3>
          <Facts items={[[t.f_positionId, position(p.positionId)], [t.f_plannedReliefOn, <DateTimeText value={p.plannedReliefOn} language={language} empty={t.notRecorded}/>], [t.f_proposedFrom, <DateTimeText value={p.proposedFrom} language={language} empty={t.notRecorded}/>], [t.f_proposedTo, <DateTimeText value={p.proposedTo} language={language} empty={t.notRecorded}/>],
            [t.f_currentAssignmentId, assignment(p.currentAssignmentId)], [t.f_outgoingAssignmentId, assignment(p.outgoingAssignmentId)], [t.f_travelLeadDays, p.travelLeadDays ?? t.notRecorded], [t.f_notes, p.notes ?? t.none],
            [t.savedAt, showInstant(language, p.savedAt, t)]]}/>
          {p.stateReason && <p>{t.f_reason}: <bdi>{p.stateReason}</bdi></p>}
          {draft && <Missing t={t} fields={p.missingFields} label={t.missingBeforeSubmit}/>}
          {p.state === 'SUBMITTED' && !reviews && <p role="status">{t.independent}</p>}
          <Steps ctx={ctx} id={p.id} path={crewPath(vessel, `rotation-plans/${p.id}/state`)} version={p.version}
            actions={[...draft && data.canWrite && p.missingFields.length === 0 ? ['SUBMIT'] : [], ...reviews ? ['RETURN', 'REJECT'] : [], ...approved && data.canWrite ? ['REVISE'] : [], ...(draft || approved || p.state === 'SUBMITTED') && data.canWrite ? ['CANCEL'] : []]}/>
          <PlanDecision key={`d${p.version}`} ctx={ctx} plan={p} position={position}/>
          {draft && data.canWrite && <PlanForm key={p.version} ctx={ctx} data={data} plan={p}/>}</li> })}</ul>}
      {data.canWrite && <PlanForm ctx={ctx} data={data} plan={null}/>}
    </section>
  </>
}

// 52.01 §67-68: the sources are read again for every step. The rule version that was shown is sent with the approval.
function PlanDecision({ ctx, plan: p, position }: { ctx: Ctx; plan: Plan; position: (id: string | null) => string }) {
  const { t } = ctx, [open, setOpen] = useState(false)
  return <><Button type="button" variant="link" aria-expanded={open} onClick={() => setOpen(!open)}>{t.openPlan}</Button>{open && <PlanDecisionBody ctx={ctx} plan={p} position={position}/>}</>
}
const sourceReasons: Record<string, keyof Ctx['t']> = { NO_RECORDS_ON_PROPOSED_VESSEL: 'sr_NO_RECORDS', MANDATORY_REQUIREMENT_NOT_MET: 'sr_NOT_MET', TOO_MANY_RECORDS: 'sr_TOO_MANY', NO_REQUIREMENT_FOR_POSITION: 'noRequirements', REQUIREMENT_NOT_CONFIRMED: 'sr_NOT_CONFIRMED',
  NO_TRAVEL_SOURCE: 'b_TRAVEL_AND_VISA_SOURCE_UNAVAILABLE',
  PERIOD_TOO_LONG: 'sr_PERIOD_TOO_LONG', WORK_REST_NON_COMPLIANT: 'sr_WORK_REST' }
function SourceList({ ctx, sources }: { ctx: Ctx; sources: RotationSource[] }) {
  const { t, language } = ctx, c = ruleCopyOf(language)
  return <ul>{sources.map(s => <li key={s.code} data-source={s.code} data-state={s.state}>{ruleWord(c, 'ar_' + s.code)}: <strong>{s.state === 'UNKNOWN' ? t.unknown : s.state === 'WITHHELD' ? t.hidden : t[`src_${s.state}`]}</strong>
    {s.reasons.length > 0 && <ul>{s.reasons.map(r => <li key={r} data-code={r}>{sourceReasons[r] ? t[sourceReasons[r]] : r}</li>)}</ul>}</li>)}</ul>
}
function PlanDecisionBody({ ctx, plan: p, position }: { ctx: Ctx; plan: Plan; position: (id: string | null) => string }) {
  const { t, vessel, language, refresh } = ctx, detail = useHrData(`rotation-plan:${p.id}:${p.version}:${ctx.reload}`, signal => crewPlanningApi.rotationPlan(vessel, p.id, signal)), d = detail.data
  if (!d) return <HrState t={t} loading={detail.loading} error={detail.error} retry={refresh}/>
  const path = crewPath(vessel, `rotation-plans/${p.id}/`), refused = (s: RotationDetail['steps'][number]) => <p key={s.action} className="technical-note" data-refused={s.action} data-code={s.refusal}>{say(t, 'a_' + s.action)}: {s.refusal === 'rule_changed' ? ruleCopyOf(language).ruleChanged : say(t, 'code_' + s.refusal)}</p>
  return <div data-detail={p.id}>
    {['SUBMITTED', 'APPROVED'].includes(p.state) && <section aria-label={t.sourcesTitle}><h4>{t.sourcesTitle}</h4><SourceList ctx={ctx} sources={d.sources}/></section>}
    {p.state === 'APPROVED' && d.approvalValidUntil && <p>{fill(t.approvedUntil, { date: showInstant(language, d.approvalValidUntil, t) })}</p>}
    {d.steps.map(s => s.refusal !== null ? refused(s) : s.action === 'APPROVE' ? <ApproveForm key="APPROVE" ctx={ctx} detail={d} path={path + 'approval'}/>
      : <div key="APPLY"><p className="technical-note">{t.applyNote}</p><Confirm t={t} label={t.a_APPLY} disabled={ctx.disabled} strong onConfirm={() => void ctx.run(planningCommand(path + 'application', { expectedVersion: p.version }))}/></div>)}
    <History ctx={ctx} rows={d.history} extra={i => { const h = d.history[i]
      return <><p><small>{[say(t, 'pr_' + h.planningReason), position(h.positionId), `${h.proposedFrom ? formatDay(h.proposedFrom, { locale: language }) : t.notRecorded} – ${h.proposedTo ? formatDay(h.proposedTo, { locale: language }) : t.notRecorded}`].join(' · ')}</small></p>
        {h.rule && <RuleLine rule={h.rule} kind="CREW_HANDOVER_RULE" language={language} go={ctx.go}/>}{h.rule && h.answers && <RuleAnswerList items={h.rule.items} answers={h.answers} language={language}/>}{h.sources && <SourceList ctx={ctx} sources={h.sources}/>}</> }}/>
  </div>
}
// Every unknown source is accepted by name, so that nobody approves one without seeing it.
function ApproveForm({ ctx, detail: d, path }: { ctx: Ctx; detail: RotationDetail; path: string }) {
  const { t, language } = ctx, rule = d.handoverRule, [draft, setDraft] = useState<AnswerDraft>({}), [accepted, setAccepted] = useState<string[]>([]), unknown = d.sources.filter(s => s.state === 'UNKNOWN').map(s => s.code)
  if (!rule) return null
  return <HrForm t={t} id={'approve-' + d.plan.id} label={t.a_APPROVE} submit={t.a_APPROVE} disabled={ctx.disabled || !answered(rule.items, draft) || unknown.some(u => !accepted.includes(u))} fields={[{ ...reasonField(t), kind: 'area', max: 1000 }]}
    onSubmit={v => void ctx.run(planningCommand(path, { expectedVersion: d.plan.version, ruleId: rule.id, answers: answerBody(rule.items, draft), acceptedUnknown: unknown, reason: v.reason }))}>
    <RuleLine rule={rule} kind="CREW_HANDOVER_RULE" language={language} go={ctx.go}/>
    <RuleAnswers id={'approve-' + d.plan.id} items={rule.items} options={checkAnswers} draft={draft} onChange={setDraft} language={language} disabled={ctx.disabled}/>
    {unknown.map(u => <p key={u}><label><input type="checkbox" checked={accepted.includes(u)} onChange={e => setAccepted(e.target.checked ? [...accepted, u] : accepted.filter(x => x !== u))}/> {fill(t.acceptSource, { name: ruleWord(ruleCopyOf(language), 'ar_' + u) })}</label></p>)}</HrForm>
}

function PlanForm({ ctx, data, plan: p }: { ctx: Ctx; data: Rotation; plan: Plan | null }) {
  const { t, vessel, disabled, run } = ctx, [id] = useState(() => p?.id ?? crypto.randomUUID())
  const line = (a: Rotation['assignments'][number]): Option => [a.assignmentId, `${memberText(t, a)} · ${a.vesselName}`]
  // A stored link that is no longer listed stays selectable, so that an edit never drops it silently.
  const keep = (list: Option[], current: string | null | undefined): Option[] => current && !list.some(([k]) => k === current) ? [...list, [current, current.slice(0, 8)]] : list
  // One entry per person, labelled with the first visible declaration of that person.
  const people = data.assignments.filter((a, i, all) => all.findIndex(x => x.personId === a.personId) === i).map((a): Option => [a.personId, line(a)[1]])
  const who: Field[] = p ? [] : [{ name: 'personId', kind: 'select', required: true, options: people }]
  return <HrForm t={t} id={`plan-${p?.id ?? 'new'}`} label={p ? t.edit : t.newPlan} submit={t.saveDraft} disabled={disabled} fields={[...who,
    { name: 'planningReason', kind: 'select', required: true, options: choices(t, 'pr_', planningReasons), initial: p?.planningReason ?? '' },
    { name: 'positionId', kind: 'select', options: keep(data.positions.map((x): Option => [x.id, [x.code, x.rank].filter(Boolean).join(' · ')]), p?.positionId), initial: p?.positionId ?? '' },
    { name: 'currentAssignmentId', kind: 'select', options: keep((p ? data.assignments.filter(a => a.personId === p.personId) : data.assignments).map(line), p?.currentAssignmentId), initial: p?.currentAssignmentId ?? '', hint: t.currentHint },
    { name: 'outgoingAssignmentId', kind: 'select', options: keep(data.assignments.filter(a => a.vesselId.toLowerCase() === vessel).map(line), p?.outgoingAssignmentId), initial: p?.outgoingAssignmentId ?? '', hint: t.outgoingHint },
    { name: 'plannedReliefOn', kind: 'date', initial: p?.plannedReliefOn ?? '' }, { name: 'proposedFrom', kind: 'date', initial: p?.proposedFrom ?? '' }, { name: 'proposedTo', kind: 'date', initial: p?.proposedTo ?? '' },
    { name: 'travelLeadDays', kind: 'number', max: 365, initial: p?.travelLeadDays?.toString() ?? '' }, { name: 'notes', kind: 'area', max: 2000, initial: p?.notes ?? '', hint: t.reasonHint }]}
    onSubmit={v => void run(planningCommand(crewPath(vessel, 'rotation-plans'), { id, expectedVersion: p?.version ?? null, personId: p?.personId ?? v.personId, currentAssignmentId: v.currentAssignmentId,
      outgoingAssignmentId: v.outgoingAssignmentId, positionId: v.positionId, planningReason: v.planningReason, plannedReliefOn: v.plannedReliefOn, proposedFrom: v.proposedFrom, proposedTo: v.proposedTo,
      travelLeadDays: v.travelLeadDays === null ? null : Number(v.travelLeadDays), notes: v.notes }))}/>
}

// 53.01 paragraph:1998-2060. Declared facts in assignment order. No threshold, no month conversion and no result.
export function OcimfView({ ctx }: { ctx: Ctx }) {
  const { t, vessel, window: w, reload, refresh } = ctx
  const { data, error, loading } = useHrData(`ocimf:${vessel}:${w?.from}:${reload}`, signal => crewPlanningApi.ocimf(vessel, w?.from ?? '', signal))
  if (!data) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  return <>
    <section aria-label={t.matrixDate}><h2><bdi>{data.vesselName}</bdi> · <bdi><DateTimeText value={data.matrixDate}/></bdi></h2><p data-state="not-configured">{t.ocimfRule}</p>
      <p>{t.fieldsUnavailable}</p><ul>{data.unavailableFields.map(f => <li key={f} data-unavailable={f}>{say(t, 'o_' + f)}</li>)}</ul></section>
    {data.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
    {data.rows.length > 0 && <OcimfMatrix t={t} rows={data.rows}/>}
    <section aria-label={t.members}><h2>{t.members}</h2>{data.rows.length === 0 ? <p data-state="empty">{t.noMembers}</p> : <ul className="hr-list">{data.rows.map(r => {
      return <li key={r.member.assignmentId} data-assignment={r.member.assignmentId}><MemberHead t={t} m={r.member}/>
        {r.experienceState === 'DECLARED_UNVERIFIED' && <p>{t.declaredNotVerified}</p>}
        <h4>{t.titleCertificates}</h4>{r.certificateState === 'WITHHELD' ? <p data-state="withheld">{t.hidden}</p> : r.certificates.length === 0 ? <p data-state="empty">{t.r_missing}</p> : <ul className="hr-list">{r.certificates.map((c, i) => <li key={i}>
          <bdi>{[c.typeReference, c.stcwReference, c.tankerRelevance].filter(Boolean).join(' · ') || t.notRecorded}</bdi> · {t.colExpiry}: <DateTimeText value={c.expiryDate} language={ctx.language} empty={t.notRecorded}/>{' '}
          <Badge tone={credentialTone(c.status)}>{say(t, 'cert_' + c.status)}</Badge></li>)}</ul>}</li> })}</ul>}</section>
  </>
}

// DESIGN-D5-20261206 (Matris.dc.html, "Pozisyon × eğitim (OCIMF)"): person × declared experience in assignment order, with a sticky
// header and first column. A figure is a declared value, not a verified one; an empty value is unknown (dashed), never 0.
function OcimfMatrix({ t, rows }: { t: PlanCopy; rows: readonly OcimfRow[] }) {
  const columns = [{ id: 'vessel', label: t.daysOnVessel, name: t.daysOnVessel }, { id: 'scope', label: t.daysInScope, name: t.daysInScope }, { id: 'sea', label: t.seaMonths, name: t.seaMonths },
    { id: 'tanker', label: t.tankerMonths, name: t.tankerMonths }, { id: 'company', label: t.companyMonths, name: t.companyMonths }]
  const byId = new Map(rows.map(r => [r.member.assignmentId, r]))
  const cell = (row: MatrixAxis, column: MatrixAxis): MatrixCell => {
    const r = byId.get(row.id)!
    const days = (v: number | null): MatrixCell => v === null ? { state: 'unknown', text: t.unknown } : { state: 'value', text: String(v) }
    const months = (v: string | null): MatrixCell => r.experienceState === 'WITHHELD' ? { state: 'withheld', text: t.hidden } : r.experienceState === 'UNAVAILABLE' ? { state: 'unknown', text: t.unreadable }
      : v === null ? { state: 'unknown', text: t.notRecorded } : { state: 'value', text: v }
    return column.id === 'vessel' ? days(r.declaredDaysOnVessel) : column.id === 'scope' ? days(r.declaredDaysInScope)
      : months(column.id === 'sea' ? r.declaredSeaServiceMonths : column.id === 'tanker' ? r.declaredTankerMonths : r.declaredCompanyMonths)
  }
  return <section aria-label={t.matrixDate}><MatrixGrid data-testid="ocimf-matrix" caption={t.members} corner={t.members} columns={columns}
    rows={rows.map(r => ({ id: r.member.assignmentId, label: <MemberName t={t} m={r.member}/>, name: memberText(t, r.member) }))} cell={cell} legend={['unknown', 'withheld']}/></section>
}

// DESIGN-D5-20261206 (Takvim.dc.html): the vessel's assignments and the rotation plans on one time axis. Bars use only recorded
// dates: an assignment without an end is open-ended, a plan without proposed dates is "date unknown". Nothing is computed here.
const shiftDay = (day: string, days: number) => new Date(Date.parse(day + 'T00:00:00Z') + days * 86400000).toISOString().slice(0, 10)
function RotationLane({ t, language, here, plans }: { t: PlanCopy; language: string; here: Rotation['assignments']; plans: Plan[] }) {
  const k = insightsCopy[language as keyof typeof insightsCopy] ?? insightsCopy.en, [span, setSpan] = useState<'30' | '90' | '180'>('90'), [today] = useState(() => new Date().toISOString().slice(0, 10))
  const from = shiftDay(today, -Math.round(Number(span) / 6)), to = shiftDay(today, Number(span))
  const people = new Map<string, LaneRow & { bars: LaneBar[] }>()
  const row = (personId: string, label: string, sub?: string) => { const found = people.get(personId); if (found) return found
    const created = { id: personId, label, sub, bars: [] as LaneBar[] }; people.set(personId, created); return created }
  for (const a of here) row(a.personId, memberText(t, { ...a, positionCode: null, assignmentId: a.personId }), a.positionCode ?? undefined).bars.push({ id: a.assignmentId, start: a.from, end: a.to, label: a.positionCode ?? k.laneOnboard, tone: 'accent' })
  for (const p of plans.filter(p => !['CANCELLED', 'REJECTED'].includes(p.state))) row(p.personId, memberText(t, { displayName: p.displayName, nameState: p.nameState, positionCode: null, assignmentId: p.personId }))
    .bars.push({ id: p.id, start: p.proposedFrom, end: p.proposedTo, label: `${say(t, 'pr_' + p.planningReason)} · ${say(t, 'st_' + p.state)}`, tone: ['DRAFT', 'RETURNED'].includes(p.state) ? 'neutral' : 'info' })
  const format = (day: string) => new Intl.DateTimeFormat(language, { day: '2-digit', month: '2-digit', year: 'numeric', timeZone: 'UTC' }).format(new Date(day + 'T00:00:00Z'))
  return <div className="rotation-lane"><SegmentedControl label={k.rangeLabel} value={span} onChange={setSpan} options={[{ value: '30', label: k.span1m }, { value: '90', label: k.span3m }, { value: '180', label: k.span6m }]}/>
    <TimeLane data-testid="rotation-lane" label={k.laneRotation} rowHeader={k.rowCrew} from={from} to={to} rows={[...people.values()]} formatDay={format}/></div>
}
