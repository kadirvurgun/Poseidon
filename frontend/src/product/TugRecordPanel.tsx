import { useCallback, useEffect, useState, type ReactNode } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { fill } from './AnalyticsShell'
import { type Session } from './api'
import { checkAnswers } from './company-rule-api'
import { answerBody, answered, ruleCopyOf, RuleAnswerList, RuleAnswers, RuleLine, type AnswerDraft } from './CompanyRuleParts'
import { EnterpriseActions, EnterpriseField } from './EnterprisePatterns'
import { Facts, hrCopy, HrNotice, HrState, showTime, useHrCommand, useHrData } from './hr-shared'
import { closureCommand, closureOutcomes, sendClosure, tugRecordApi, type JobRecord } from './tug-record-api'
import { tugRecordCopy, useTugNames } from './tug-names'
import './hr.css'
import { navigateTo } from './app-navigation';

// One tug job on one page: what was planned, who led it, what was recorded, and its closing by a second person with the rule of the company.
const readiness = localizedCopy('TugReadiness_tsx_copy'), towage = localizedCopy('Towage_tsx_copy'), ops = localizedCopy('FieldOps_tsx_copy'), shifts = localizedCopy('HrShift_tsx_copy'), shell = localizedCopy('ProductApp_tsx_copy'), technical = localizedCopy('TechnicalRecords_tsx_copy')
const word = (t: object, key: string) => (t as Readonly<Record<string, string>>)[key] ?? key.replace(/^[a-z]+_/, '')
export function TugRecordPanel({ vessel, job, version, language, user, offline, onChanged }: { vessel: string; job: string; version: number; language: Locale; user: Session | null; offline: boolean; onChanged: () => void }) {
  const t = tugRecordCopy(language), h = hrCopy[language], r = readiness[language], w = towage[language], o = ops[language], c = ruleCopyOf(language), names = useTugNames()
  const [reload, setReload] = useState(0)
  const refresh = useCallback(() => setReload(n => n + 1), [])
  const data = useHrData(`${vessel}:${job}:${version}:${reload}`, signal => tugRecordApi.record(vessel, job, signal)), cmd = useHrCommand(user, offline, refresh, sendClosure)
  const v = data.data, moved = v !== null && v.version !== version
  // The job itself changed (it was closed): the page reads it again.
  useEffect(() => { if (moved) onChanged() }, [moved, onChanged])
  if (!v) return <section aria-label={t.jobRecord}><h2>{t.jobRecord}</h2><HrState t={h} loading={data.loading} error={data.error} retry={refresh}/></section>
  const at = (iso: string | null) => showTime(language, iso, 'UTC', h), said = (x: string | null): ReactNode => x === null ? h.notRecorded : <bdi>{x}</bdi>
  const codeWords = { ...h, code_tug_closure_open_points: t.openPoints, code_tug_closure_deviation_unanswered: t.deviationUnanswered, code_tug_not_visible: t.cannot_TUG_NOT_VISIBLE, code_tug_closure_execution_changed: t.executionChanged, code_rule_changed: c.ruleChanged, code_rule_not_approved: c.noneApproved, code_invalid_state: h.code_invalid_transition,
    ...Object.fromEntries(['job_not_submitted', 'execution_missing', 'execution_not_finished', 'assigned_tug_without_execution', 'outcome_without_execution', 'execution_evidence_missing'].map(b => ['f_' + b, word(t, 'b_' + b)])),
    ...Object.fromEntries(v.deviations.map(d => ['f_deviation:' + d.executionId, names.tug(d.tugId) + ' · ' + word(t, 'd_' + d.kind)])),
    ...Object.fromEntries((v.rule?.items ?? []).map(i => ['f_rule:' + i.key, i.text ?? i.key])) }
  // QA M7: a refused point is named in words or left out; a raw code never reaches the page.
  const notice = { ...cmd, errors: Object.fromEntries(Object.entries(cmd.errors).filter(([k]) => 'f_' + k in codeWords)) }
  const disabled = cmd.busy || offline || cmd.notice === 'uncertain' || user === null, link = (screen: string, label: string) => <a href={`/app/${screen}?vessel=${vessel}&job=${job}`}>{label}</a>
  return <section className="hr-workspace tug-job-record" aria-label={t.jobRecord} data-testid="tug-job-record"><h2>{t.jobRecord}</h2>
    {v.hiddenTugs && <p role="note" data-state="hidden-tugs">{t.hiddenTugs}</p>}
    <Facts items={[[t.leadTug, v.leadTug ? names.tug(v.leadTug) : h.notRecorded], [r.duty_TugMaster, v.towMaster ? <bdi>{names.person(v.towMaster)}</bdi> : h.notRecorded],
      [w.screenPlan, v.planId ? <>{link('towage-plan', word(w, 'state_' + v.planState))} · {w.revision} {v.planRevision}</> : link('towage-plan', h.notRecorded)],
      [w.screenBriefing, v.briefingId ? link('towage-risk-briefing', word(w, 'state_' + v.briefingState)) : link('towage-risk-briefing', h.notRecorded)],
      [w.primaryChannel, said(v.channel)], [w.standbyChannel, said(v.standbyChannel)], [v.briefingAt ? fill(t.briefingWeather, { time: at(v.briefingAt) }) : w.weather, said(v.weather)], [t.wind, said(v.wind)], [o.seaState, said(v.seaState)],
      [t.riskAssessment, v.riskState === 'LINKED' ? <a href={`/app/risk-assessment/${v.riskVessel}?id=${v.riskId}`}>{v.riskNo}</a> : v.riskState === 'NONE' ? h.notRecorded : technical[language].sst_ACCESS_REQUIRED],
      [h.actualFrom, at(v.actualStart)], [h.actualTo, v.actualEnd ? at(v.actualEnd) : v.executions.some(x => !x.endedAt) ? o.openInterval : v.hiddenTugs && v.executions.length > 0 ? t.hiddenTugs : h.notRecorded], [r.screenAssignment, v.assignments.length === 0 ? h.notRecorded : <ul>{v.assignments.map((a, i) => <li key={a.tugId + i}>{names.tug(a.tugId)} · {word(r, 'role_' + a.role)} · {word(r, 'ack_' + a.masterAck)} · {at(a.plannedStart)} – {at(a.plannedEnd)}</li>)}</ul>],
      [o.kind_EVIDENCE, v.evidence]]}/>
    <h3>{o.screenExecution}</h3>
    {v.executions.length === 0 ? <p>{h.empty}</p> : <ul>{v.executions.map(x => <li key={x.id} data-execution={x.id}><a href={`/app/towage-execution?vessel=${vessel}&id=${x.id}`}>{names.tug(x.tugId)}</a> · {word(o, 'state_' + x.state)} · {word(o, 'state_' + x.verification)} · {at(x.startedAt)} – {x.endedAt ? at(x.endedAt) : o.openInterval} · <bdi>{names.person(x.startedBy)}</bdi> · {o.kind_EVIDENCE}: {x.evidence}</li>)}</ul>}
    <h3>{t.closing}</h3><p role="note">{v.status === 'Closed' ? t.closedFinal : t.closingNote}</p>{v.closedAt && <p data-state="closed">{word(h, 'v_Completed')}: {at(v.closedAt)}</p>}
    {v.status === 'Submitted' && <RuleLine rule={v.rule} kind="TUG_JOB_CLOSURE_RULE" language={language} go={href => navigateTo(href)}/>}
    <HrNotice t={codeWords} cmd={notice} offline={offline} reload={() => { cmd.clear(); refresh() }}/>
    {v.status === 'Submitted' && v.blockers.length > 0 && <><h4>{t.openPoints}</h4><ul>{v.blockers.map(b => <li key={b} data-blocker={b}>{word(t, 'b_' + b)}</li>)}</ul></>}
    {v.status === 'Submitted' && v.deviations.length > 0 && <><h4>{t.deviations}</h4><ul>{v.deviations.map(d => <li key={d.executionId} data-deviation={d.kind}>{names.tug(d.tugId)} · {word(t, 'd_' + d.kind)}{d.reason && <>: <bdi>{d.reason}</bdi></>}</li>)}</ul></>}
    {v.steps.length > 0 && <ol>{v.steps.map(s => <li key={s.sequence} data-closure={s.action}>{word(stepWords(language), s.action)}{s.outcome && <> · <Badge tone={s.outcome === 'ABORTED' ? 'warning' : 'neutral'}>{word(o, 'state_' + s.outcome)}</Badge></>} · <bdi>{names.person(s.actorId)}</bdi> · {at(s.recordedAt)}
      {(s.note ?? s.reason) && <p><bdi>{s.note ?? s.reason}</bdi></p>}{s.rule && s.action === 'REQUEST' && <><small>{fill(c.definedBy, { title: s.rule.title, n: s.rule.revision, date: at(s.rule.approvedAt) })}</small><RuleAnswerList items={s.rule.items} answers={s.answers} language={language}/></>}
      {s.deviations.length > 0 && <ul>{s.deviations.map(d => <li key={d.executionId} data-deviation={d.kind}>{names.tug(d.tugId)} · {word(t, 'd_' + d.kind)}{d.reason && <> (<bdi>{d.reason}</bdi>)</>}: <bdi>{d.answer}</bdi></li>)}</ul>}</li>)}</ol>}
    {v.cannotRequest && <p role="status" data-state="cannot-request">{word(t, 'cannot_' + v.cannotRequest)}</p>}
    {v.canRequest && <Ask key={v.version + (v.rule?.id ?? '')} v={v} language={language} disabled={disabled || v.blockers.length > 0} run={cmd.run}/>}
    {(v.canDecide || v.canWithdraw) && <Answer key={v.steps.length} v={v} language={language} disabled={disabled} run={cmd.run}/>}
    {v.status === 'Submitted' && v.steps.at(-1)?.action === 'REQUEST' && !v.canDecide && <p role="status" data-state="waiting">{v.cannotDecide ? word(t, 'cannot_' + v.cannotDecide) : t.waiting}</p>}
  </section>
}
const stepWords = (language: Locale) => ({ REQUEST: shifts[language].a_RequestClose, CLOSE: shell[language].close, RETURN: towage[language].returnPlan, WITHDRAW: tugRecordCopy(language).withdrawRequest })
type Part = { v: JobRecord; language: Locale; disabled: boolean; run: ReturnType<typeof useHrCommand>['run'] }

function Ask({ v, language, disabled, run }: Part) {
  const t = tugRecordCopy(language), o = ops[language], h = hrCopy[language], [outcome, setOutcome] = useState(''), [note, setNote] = useState(''), [draft, setDraft] = useState<AnswerDraft>({}), items = v.rule!.items, label = stepWords(language).REQUEST
  const names = useTugNames(), [stated, setStated] = useState<Record<string, string>>({}), deviations = v.deviations.map(d => ({ executionId: d.executionId, text: (stated[d.executionId] ?? '').trim() }))
  const ready = !disabled && outcome !== '' && note.trim().length >= 10 && answered(items, draft) && deviations.every(d => d.text.length >= 10)
  return <form aria-label={label} onSubmit={e => { e.preventDefault(); if (ready) void run(closureCommand.request(v, outcome, note.trim(), answerBody(items, draft), deviations)) }}>
    <EnterpriseField label={ops[language].result} htmlFor="tug-close-outcome"><select id="tug-close-outcome" required value={outcome} onChange={e => setOutcome(e.target.value)}><option value="">{h.choose}</option>{closureOutcomes.map(x => <option key={x} value={x}>{word(o, 'state_' + x)}</option>)}</select></EnterpriseField>
    <EnterpriseField label={t.closureText} htmlFor="tug-close-note"><textarea id="tug-close-note" required minLength={10} maxLength={2000} rows={3} value={note} onChange={e => setNote(e.target.value)}/></EnterpriseField>
    {v.deviations.map(d => <EnterpriseField key={d.executionId} label={names.tug(d.tugId) + ' · ' + word(t, 'd_' + d.kind)} htmlFor={'tug-close-d-' + d.executionId}>
      <textarea id={'tug-close-d-' + d.executionId} required minLength={10} maxLength={2000} rows={2} aria-describedby="tug-close-d-hint" value={stated[d.executionId] ?? ''} onChange={e => setStated(x => ({ ...x, [d.executionId]: e.target.value }))}/></EnterpriseField>)}
    {v.deviations.length > 0 && <small id="tug-close-d-hint">{t.deviationHint}</small>}
    <RuleAnswers id="tug-close" items={items} options={checkAnswers} draft={draft} onChange={setDraft} language={language}/>
    <EnterpriseActions layout="form" aria-label={label}><Button type="submit" disabled={!ready}>{label}</Button></EnterpriseActions></form>
}
function Answer({ v, language, disabled, run }: Part) {
  const h = hrCopy[language], s = stepWords(language), [reason, setReason] = useState(''), ready = !disabled && reason.trim().length >= 10
  return <form aria-label={tugRecordCopy(language).closing} onSubmit={e => e.preventDefault()}>
    <EnterpriseField label={h.f_reason} htmlFor="tug-close-reason"><textarea id="tug-close-reason" required minLength={10} maxLength={1000} rows={3} aria-describedby="tug-close-hint" value={reason} onChange={e => setReason(e.target.value)}/><small id="tug-close-hint">{h.reasonHint}</small></EnterpriseField>
    <EnterpriseActions layout="form" aria-label={tugRecordCopy(language).closing}>
      {v.canWithdraw && <Button type="button" variant="outline" disabled={!ready} onClick={() => void run(closureCommand.withdraw(v, reason.trim()))}>{s.WITHDRAW}</Button>}
      {v.canDecide && <><Button type="button" variant="outline" disabled={!ready} onClick={() => void run(closureCommand.decide(v, 'RETURN', reason.trim()))}>{s.RETURN}</Button>
        <Button type="button" disabled={!ready || v.blockers.length > 0} onClick={() => void run(closureCommand.decide(v, 'CLOSE', reason.trim()))}>{s.CLOSE}</Button></>}</EnterpriseActions></form>
}
