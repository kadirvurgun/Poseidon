import { useState } from 'react'
import type { Locale } from '../i18n'
import { Button } from '../components/ui/button'
import { impactAnswers, type Answer, type RuleAnswer, type RuleItem } from './company-rule-api'
import { answerBody, answered, draftOf, RuleAnswerList, RuleAnswers, RuleLine, type AnswerDraft } from './CompanyRuleParts'
import { EnterpriseActions } from './EnterprisePatterns'
import { emptyStep, type Moc, type MocAction, type MocImpact, type MocStepDetail } from './moc-api'
import { splitList, textOrNull } from './risk-api'
import { RiskField, RiskReason, reasonValid } from './RiskWorkspaceParts'
import { utc, type SafetyCopy } from './safety-screens-view'
import { word } from './technical-screens-view'
import { PersonRef } from './person-directory'
import { useSavedSteps } from './FormField'

// 50.01 Rev3 §14-15. The impact is assessed by a person with the approved method of the company; the steps after the approval are records of what was done
// and checked on board. The server offers a step only when the state, the right and the independence of the person are given.
type Send = (suffix: string, body: Record<string, unknown>) => void
// DESIGN-07: `unsaved`: the page holds typed values not yet saved; a step bound to the saved change waits and says so.
type Props = { record: Moc; x: SafetyCopy; language: Locale; busy: boolean; go: (href: string) => void; send: Send; unsaved?: boolean }

export function MocImpactSection({ record, x, language, busy, go, send, unsaved = false }: Props) {
  const saved = useSavedSteps(unsaved, undefined, language)
  const rollback = record.state === 'ROLLBACK_PENDING', current = rollback ? record.rollbackImpact : record.impact, [draft, setDraft] = useState<AnswerDraft>(() => current && current.rule.id === record.method?.id ? draftOf(current.answers) : {}), method = record.method
  const shown = (i: MocImpact, label: string) => <section aria-label={label} data-impact={i.state}><h4>{label}</h4><RuleLine rule={i.rule} kind="MOC_IMPACT_METHOD" language={language} go={go}/>
    {i.state === 'INCOMPLETE' && <p className="risk-banner" role="status">{x.o.impactIncomplete}</p>}<RuleAnswerList items={i.rule.items} answers={i.answers} language={language}/><p className="risk-note">{i.actorId.slice(0, 8)} · {utc(i.recordedAt)}</p></section>
  return <section aria-labelledby="moc-impact"><h3 id="moc-impact">{x.o.impact}</h3><p className="risk-note" data-state={record.impactState}>{x.o.impactNote}</p>
    {!method && <RuleLine rule={null} kind="MOC_IMPACT_METHOD" language={language} go={go}/>}
    {record.impact && shown(record.impact, x.o.impact)}{record.rollbackImpact && shown(record.rollbackImpact, x.o.rollbackImpact)}
    {record.canAssessImpact && method && <details><summary>{rollback ? x.o.rollbackImpact : x.o.assessImpact}</summary>{method.id !== current?.rule.id && <RuleLine rule={method} kind="MOC_IMPACT_METHOD" language={language} go={go}/>}
      <RuleAnswers id="moc-impact" items={method.items} options={impactAnswers} draft={draft} onChange={setDraft} language={language} disabled={busy}/>
      <EnterpriseActions><Button {...saved.step(busy || !answered(method.items, draft), () => send('impact', { expectedVersion: record.version, contentHash: record.hash, ruleId: method.id, answers: answerBody(method.items, draft) }))}>{x.o.assessImpact}</Button>{saved.note}</EnterpriseActions></details>}
  </section>
}

// The criteria of the plan as items C1, C2, ... so that a result names its criterion by position.
const criterionItems = (record: Moc): RuleItem[] => record.content.verificationCriteria.map((text, i) => ({ key: 'C' + (i + 1), text, area: null, required: true, allowNotApplicable: false }))
const criterionAnswers: readonly Answer[] = ['YES', 'NO', 'UNKNOWN']
const local = (instant: string | null) => instant === null ? '' : new Date(instant).toISOString().slice(0, 16)

export function MocStepsSection({ record, x, language, busy, send, unsaved = false }: Props) {
  const saved = useSavedSteps(unsaved, undefined, language)
  const { o } = x, [action, setAction] = useState<MocAction | ''>(''), [d, setDetail] = useState(emptyStep), [criteria, setCriteria] = useState<AnswerDraft>({}), [reason, setReason] = useState(''), c = record.content, items = criterionItems(record)
  const set = (patch: Partial<MocStepDetail>) => setDetail(v => ({ ...v, ...patch })), choose = (next: string) => { setAction(record.stepActions.find(a => a === next) ?? ''); setDetail(emptyStep()); setCriteria({}) }
  if (record.steps.length === 0 && record.stepActions.length === 0) return null
  const applied = record.steps.filter(s => s.action === 'APPLY').at(-1)?.revision ?? 0, done = new Set(record.steps.filter(s => s.action === 'FACT' && s.revision > applied).flatMap(s => s.detail.targets))
  const fact = action === 'FACT' || action === 'ROLLBACK_RECORD', open = c.targetRefs.filter(t => !done.has(t)), targets = action === 'FACT' ? c.targetRefs : action === 'ROLLBACK_RECORD' ? [...new Set([...c.baselineRefs, ...c.targetRefs])] : action === 'SUBMIT_VERIFICATION' ? open : []
  const complete = action === 'APPLY' ? !!d.planRef : fact ? !!d.observedAt && d.targets.length > 0 && d.evidenceRefs.length > 0
    : action === 'SUBMIT_VERIFICATION' ? open.every(t => d.targets.includes(t)) && (open.length === 0 || !!d.deviations) && answered(items, criteria)
    : action === 'CLOSE' ? !!d.communication && c.trainingRequirements.every(t => d.trainingDone.includes(t)) && (c.temporary !== true || !!d.temporaryResolution) : action === 'VERIFY_PASS' ? done.size > 0 : action !== ''
  const boxes = (legend: string, all: readonly string[], key: 'targets' | 'trainingDone') => all.length > 0 && <fieldset className="risk-rating"><legend>{legend}</legend>{all.map(t => <label key={t} className="risk-check"><input type="checkbox" checked={d[key].includes(t)}
    onChange={e => set({ [key]: e.target.checked ? [...d[key], t] : d[key].filter(v => v !== t) })}/>{t}</label>)}</fieldset>
  const long = (label: string, key: 'deviations' | 'communication' | 'temporaryResolution') => <RiskField label={label}><textarea rows={2} maxLength={4000} value={d[key] ?? ''} onChange={e => set({ [key]: textOrNull(e.target.value) })}/></RiskField>
  const submit = () => send('steps', { expectedVersion: record.version, contentHash: record.hash, action, reason: reason.trim(), detail: { ...d, criteria: action === 'SUBMIT_VERIFICATION' ? answerBody(items, criteria) : [] } })
  return <section aria-labelledby="moc-steps"><h3 id="moc-steps">{o.stepsTitle}</h3>
    {record.steps.length > 0 && <ol>{record.steps.map(s => <li key={s.revision} data-step={s.action}><strong>{word(o, 'a_', s.action)}</strong> · <PersonRef id={s.actorId}/> · {utc(s.recordedAt)}<br/><bdi>{s.reason}</bdi><StepFacts detail={s.detail} items={items} x={x} language={language} action={s.action}/></li>)}</ol>}
    {record.stepActions.length > 0 && <div className="risk-decision"><RiskField label={o.nextStep}><select value={action} onChange={e => choose(e.target.value)}><option value="">{x.t.notSet}</option>{record.stepActions.map(a => <option key={a} value={a}>{word(o, 'a_', a)}</option>)}</select></RiskField>
      {action === 'APPLY' && <RiskField label={o.planRef}><input maxLength={200} value={d.planRef ?? ''} onChange={e => set({ planRef: textOrNull(e.target.value) })}/></RiskField>}
      {fact && <RiskField label={`${o.observedAt} (UTC)`}><input type="datetime-local" value={local(d.observedAt)} onChange={e => set({ observedAt: e.target.value ? `${e.target.value.slice(0, 16)}:00Z` : null })}/></RiskField>}
      {boxes(action === 'SUBMIT_VERIFICATION' ? o.targetsOpen : o.targetsDone, targets, 'targets')}
      {(fact || action === 'SUBMIT_VERIFICATION' && open.length > 0) && long(o.deviations, 'deviations')}
      {action === 'SUBMIT_VERIFICATION' && <RuleAnswers id="moc-criteria" items={items} options={criterionAnswers} draft={criteria} onChange={setCriteria} language={language} disabled={busy}/>}
      {action === 'CLOSE' && <>{long(o.communicationDone, 'communication')}{boxes(o.trainingDone, c.trainingRequirements, 'trainingDone')}{c.temporary === true && long(o.temporaryResolution, 'temporaryResolution')}</>}
      {action !== '' && <RiskField label={`${o.evidence}${fact ? ' *' : ''}`} hint={o.perLine}><textarea key={action} rows={2} onChange={e => set({ evidenceRefs: [...new Set(splitList(e.target.value))] })}/></RiskField>}
      {(action === 'VERIFY_PASS' || action === 'SUBMIT_VERIFICATION') && done.size === 0 && <p className="risk-note" role="status">{o.factMissing}</p>}
      <RiskReason value={reason} onChange={setReason} t={x.r}/>
      <EnterpriseActions><Button {...saved.step(busy || !complete || !reasonValid(reason), submit)}>{x.d.record}</Button>{saved.note}</EnterpriseActions></div>}
  </section>
}
function StepFacts({ detail: d, items, x, language, action }: { detail: MocStepDetail; items: RuleItem[]; x: SafetyCopy; language: Locale; action: MocAction }) {
  const { o } = x, rows: [string, string | null][] = [[o.planRef, d.planRef], [o.observedAt, utc(d.observedAt)], [action === 'SUBMIT_VERIFICATION' ? o.targetsOpen : o.targetsDone, d.targets.join(', ') || null], [o.deviations, d.deviations],
    [o.evidence, d.evidenceRefs.join(', ') || null], [o.communicationDone, d.communication], [o.trainingDone, d.trainingDone.join(', ') || null], [o.temporaryResolution, d.temporaryResolution]], shown = rows.filter(([, v]) => v !== null), criteria: RuleAnswer[] = d.criteria
  return <>{shown.length > 0 && <dl className="risk-facts">{shown.map(([label, value]) => <div key={label} style={{ display: 'contents' }}><dt>{label}</dt><dd>{value}</dd></div>)}</dl>}{criteria.length > 0 && <RuleAnswerList items={items} answers={criteria} language={language}/>}</>
}
