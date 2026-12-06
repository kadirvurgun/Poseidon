import { useState } from 'react'
import { Button } from '../components/ui/button'
import { Facts, HrForm, HrState, useHrData, type Field } from './hr-shared'
import { crewPlanningApi, evidenceTypes, planningCommand, type Definition, type DefinitionContent, type Standard, type Standing } from './crew-planning-api'
import { choices, GapBadge, History, MemberHead, Missing, ReasonText, RecordState, say, showInstant, Steps, type Ctx, type PlanCopy } from './crew-planning-shared'

// 53.02: the tenant competence catalogue (competency-pool) and the standing of a vessel's crew against it (competency-management).
const base = '/app/competency-pool'
const yesNo = (t: PlanCopy, v: boolean | null) => v === null ? t.notRecorded : v ? t.yes : t.no

export function CompetencePool({ ctx, id }: { ctx: Ctx; id: string }) {
  return id && id !== 'new' ? <DefinitionCard key={id} ctx={ctx} id={id}/> : <PoolList ctx={ctx} create={id === 'new'}/>
}

function PoolList({ ctx, create }: { ctx: Ctx; create: boolean }) {
  const { t, reload, refresh, go, disabled } = ctx, [q, setQ] = useState(''), [state, setState] = useState('')
  const { data, error, loading } = useHrData(`pool:${reload}`, signal => crewPlanningApi.pool(signal))
  if (!data) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  if (create) return data.canEdit ? <DefinitionForm ctx={ctx} definition={null}/> : <p role="alert" data-state="forbidden">{t.forbidden}</p>
  const needle = q.trim().toLowerCase()
  const shown = data.items.filter(d => (!state || d.state === state) && (!needle || [d.code, d.content.title, d.content.family].some(x => x?.toLowerCase().includes(needle))))
  return <section aria-label={t.definitions}><h2>{t.definitions}</h2>
    {data.canEdit && <p><Button disabled={disabled} onClick={() => go(`${base}/new`)}>{t.newDefinition}</Button></p>}
    {data.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
    <div className="hr-filters"><label htmlFor="pool-q">{t.poolSearch}</label><input id="pool-q" value={q} maxLength={100} autoComplete="off" onChange={e => setQ(e.target.value)}/>
      <label htmlFor="pool-state">{t.status}</label><select id="pool-state" value={state} onChange={e => setState(e.target.value)}><option value="">{t.all}</option>
        {choices(t, 'st_', ['DRAFT', 'IN_REVIEW', 'PUBLISHED', 'RETIRED']).map(([k, x]) => <option key={k} value={k}>{x}</option>)}</select></div>
    {shown.length === 0 ? <p data-state="empty">{t.empty}</p> : <ul className="hr-list">{shown.map(d => <li key={d.id} data-definition={d.id}>
      <Button variant="link" onClick={() => go(`${base}/${d.id}`)}><bdi dir="ltr">{d.code}</bdi> · <bdi>{d.content.title}</bdi></Button> <RecordState t={t} state={d.state}/>
      <p>{t.f_family}: <bdi>{d.content.family ?? t.notRecorded}</bdi> · {t.f_critical}: {yesNo(t, d.content.critical)} · {t.published}: {d.publishedRevision ?? t.none}</p></li>)}</ul>}
  </section>
}

function DefinitionCard({ ctx, id }: { ctx: Ctx; id: string }) {
  const { t, reload, refresh } = ctx
  const { data, error, loading } = useHrData(`definition:${id}:${reload}`, signal => crewPlanningApi.definition(id, signal))
  if (!data) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  const d = data.definition, c = d.content, reviews = data.canPublish && !data.preparedByYou
  const actions = [...d.state === 'DRAFT' && data.canEdit && d.missingFields.length === 0 ? ['SUBMIT'] : [], ...d.state === 'IN_REVIEW' && reviews ? ['PUBLISH', 'RETURN'] : [],
    ...d.state === 'PUBLISHED' && data.canEdit ? ['REVISE'] : [], ...['DRAFT', 'PUBLISHED'].includes(d.state) && data.canPublish ? ['RETIRE'] : []]
  return <article aria-label={d.code}><h2><bdi dir="ltr">{d.code}</bdi> · <bdi>{c.title}</bdi> <RecordState t={t} state={d.state}/></h2>
    <Facts items={[[t.f_family, c.family ?? t.notRecorded], [t.f_statement, c.statement ?? t.notRecorded], [t.f_knowledge, c.knowledge ?? t.notRecorded], [t.f_evaluationCriteria, c.evaluationCriteria ?? t.notRecorded], [t.f_critical, yesNo(t, c.critical)], [t.f_vesselTypeScope, c.vesselTypeScope ?? t.notRecorded],
      [t.f_evidenceType, c.evidenceType ? say(t, 'e_' + c.evidenceType) : t.notRecorded], [t.f_scale, c.scale ?? t.notRecorded], [t.f_validityMonths, c.validityMonths ?? t.notRecorded],
      [t.f_sourceReference, c.sourceReference ?? t.notRecorded], [t.f_regulatoryReference, c.regulatoryReference ?? t.notRecorded], [t.published, d.publishedRevision ?? t.none]]}/>
    <Missing t={t} fields={d.missingFields} label={t.missingBeforeSubmit}/>
    {d.state === 'IN_REVIEW' && !reviews && <p role="status">{t.independent}</p>}
    <Steps ctx={ctx} id={d.id} path={`competency-pool/${d.id}/state`} version={d.version} actions={actions}/>
    {d.state === 'DRAFT' && data.canEdit && <DefinitionForm key={d.version} ctx={ctx} definition={d}/>}
    <section aria-label={t.usage}><h3>{t.usage}</h3>{data.usage.length === 0 ? <p data-state="empty">{t.usageNone}</p>
      : <ul className="hr-list">{data.usage.map(u => <li key={u.vesselId}><a href={`/app/training-position-matrix/${u.vesselId}`}>{u.vesselName}</a> · {u.requirements}</li>)}</ul>}</section>
    <History ctx={ctx} rows={data.history} extra={i => <><br/><bdi>{data.history[i].content.title}</bdi></>}/>
  </article>
}

function DefinitionForm({ ctx, definition }: { ctx: Ctx; definition: Definition | null }) {
  const { t, disabled, run } = ctx, c = definition?.content
  // One id for the whole form: a retry or a second click can never create a second definition.
  const [id] = useState(() => definition?.id ?? crypto.randomUUID())
  const fields: Field[] = [...definition ? [] : [{ name: 'code', required: true, max: 64, hint: t.codeRule } as Field],
    { name: 'title', required: true, initial: c?.title }, { name: 'family', max: 100, initial: c?.family ?? '' }, { name: 'statement', kind: 'area', max: 4000, initial: c?.statement ?? '', hint: t.statementHint },
    { name: 'knowledge', kind: 'area', max: 4000, initial: c?.knowledge ?? '' }, { name: 'evaluationCriteria', kind: 'area', max: 4000, initial: c?.evaluationCriteria ?? '' },
    { name: 'critical', kind: 'select', options: [['yes', t.yes], ['no', t.no]], initial: c?.critical == null ? '' : c.critical ? 'yes' : 'no' }, { name: 'vesselTypeScope', max: 100, initial: c?.vesselTypeScope ?? '' },
    { name: 'evidenceType', kind: 'select', options: choices(t, 'e_', evidenceTypes), initial: c?.evidenceType ?? '' }, { name: 'scale', max: 100, initial: c?.scale ?? '', hint: t.scaleHint },
    { name: 'validityMonths', kind: 'number', max: 240, initial: c?.validityMonths?.toString() ?? '' }, { name: 'sourceReference', initial: c?.sourceReference ?? '', hint: t.sourceHint }, { name: 'regulatoryReference', initial: c?.regulatoryReference ?? '' }]
  return <HrForm t={t} id="definition" open={!definition} label={definition ? t.edit : t.newDefinition} submit={t.saveDraft} disabled={disabled} fields={fields} onSubmit={v => {
    const content: DefinitionContent = { title: v.title!, family: v.family, statement: v.statement, critical: v.critical === null ? null : v.critical === 'yes', vesselTypeScope: v.vesselTypeScope,
      evidenceType: v.evidenceType as DefinitionContent['evidenceType'], sourceReference: v.sourceReference, regulatoryReference: v.regulatoryReference, validityMonths: v.validityMonths === null ? null : Number(v.validityMonths), scale: v.scale,
      ...v.knowledge ? { knowledge: v.knowledge } : {}, ...v.evaluationCriteria ? { evaluationCriteria: v.evaluationCriteria } : {} }
    void run(planningCommand('competency-pool', { id, expectedVersion: definition?.version ?? null, code: definition?.code ?? v.code!.toUpperCase(), content }), x => `${base}/${x}`)
  }}><p>{t.definitionHint}</p></HrForm>
}

// What is required, what was recorded and who assessed it, for one requirement of one person.
function StandingDetail({ ctx: { t, language }, row: r, standard: s, profile }: { ctx: Ctx; row: Standing; standard: Standard | undefined; profile: string }) {
  const said = (x: string | number | null | undefined) => x == null ? t.notRecorded : <bdi>{x}</bdi>, method = (x: string | null | undefined) => x ? say(t, 'e_' + x) : t.notRecorded
  return <details><summary>{t.records}</summary>
    <Facts items={[[t.f_requiredLevel, said(r.requiredLevel)], [t.f_currentLevel, said(r.currentLevel)], [t.f_renewalRule, said(r.renewalRule)], [t.f_regulatoryReference, said(r.requirementRegulatoryReference ?? s?.regulatoryReference)], [t.f_companyStandardReference, said(r.companyStandardReference)],
      ...s ? [[t.f_statement, said(s.statement)], [t.f_knowledge, said(s.knowledge)], [t.f_evaluationCriteria, said(s.evaluationCriteria)], [t.f_evidenceType, method(s.evidenceType)], [t.f_scale, said(s.scale)], [t.f_vesselTypeScope, said(s.vesselTypeScope)], [t.f_validityMonths, said(s.validityMonths)], [t.f_sourceReference, said(s.sourceReference)]] as [string, React.ReactNode][] : []]}/>
    {r.recordId === null ? <p data-state="unknown">{t.r_missing}</p> : <Facts items={[[t.reference, said(r.recordReference)], [t.f_assessmentMethod, method(r.assessmentMethod)], [t.f_objectiveEvidence, said(r.objectiveEvidence)], [t.f_evidence, said(r.evidenceLabel)],
      [t.f_developmentAction, said(r.developmentAction)], [t.f_notes, said(r.notes)], [t.assessor, r.signedOffAt === null ? t.notSignedOff : <><bdi>{[r.assessorName, r.assessorDuty].filter(Boolean).join(' · ')}</bdi> · {showInstant(language, r.signedOffAt, t)}</>]]}/>}
    <p><a href={profile}>{t.openProfile}</a></p></details>
}

export function CompetenceManagement({ ctx }: { ctx: Ctx }) {
  const { t, vessel, window: w, reload, refresh } = ctx, [open, setOpen] = useState(false)
  const { data, error, loading } = useHrData(`management:${vessel}:${w?.from}:${w?.to}:${reload}`, signal => crewPlanningApi.management(vessel, w, signal))
  if (!data) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  return <section aria-label={t.members}><h2>{t.members}</h2><p>{t.dates}: <bdi>{data.window.from} – {data.window.to}</bdi></p>
    <p><a href={`/app/training-position-matrix/${vessel}`}>{t.openCompetence}</a> · <a href={`/app/crew-certificates/${vessel}`}>{t.titleCertificates}</a> · <a href={base}>{t.definitions}</a> · <a href={`/app/safe-manning/${vessel}`}>{t.titleManning}</a></p>
    {data.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
    <p><label><input type="checkbox" checked={open} onChange={e => setOpen(e.target.checked)}/> {t.onlyOpen}</label></p>
    {data.members.length === 0 ? <p data-state="empty">{t.noMembers}</p> : <ul className="hr-list">{data.members.map(m => {
      const all = data.rows.filter(r => r.assignmentId === m.assignmentId), rows = open ? all.filter(r => !['SATISFIED', 'NOT_APPLICABLE'].includes(r.gapState)) : all
      return <li key={m.assignmentId} data-assignment={m.assignmentId}><MemberHead t={t} m={m}/>
        {all.length === 0 ? <p data-state="unknown">{t.noRequirements}</p> : <ul className="hr-list">{rows.map(r => <li key={r.requirementId} data-requirement={r.requirementId}>
          <strong>{say(t, 'type_' + r.requirementType)}: <bdi>{r.definitionTitle ?? r.reference}</bdi></strong> <GapBadge t={t} state={r.gapState}/> {r.mandatory ? t.mandatory : t.optional}{r.critical && <> · {t.f_critical}</>}
          <p><ReasonText t={t} code={r.reason}/></p>
          <p>{t.completedOn}: {r.completedOn ?? t.notRecorded} · {t.validUntil}: {r.validUntil ?? t.notRecorded} · {t.signOff}: {r.signOffOutcome === null ? t.notSignedOff : r.signOffOutcome === 'CONFIRMED' ? t.r_signed : t.r_signOffNo}
            {r.definitionId ? <> · <a href={`${base}/${r.definitionId}`}><bdi dir="ltr">{r.reference}</bdi> ({r.publishedRevision})</a></> : r.requirementType === 'COMPETENCE' && <> · {t.notInPool}</>}</p>
          <StandingDetail ctx={ctx} row={r} standard={data.standards.find(s => s.id === r.definitionId)} profile={`/app/crew-roster/${vessel}/crew-profile/${r.assignmentId}`}/></li>)}</ul>}</li> })}</ul>}
  </section>
}
