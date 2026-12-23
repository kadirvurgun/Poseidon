import { useRef, useState, type FormEvent } from 'react'
import { SystemValue } from '../components/CodeLabel'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { RecordFormActions, usePatternText } from '../components/patterns'
import { EnterpriseField } from './EnterprisePatterns'
import { Facts, HrState, useHrData } from './hr-shared'
import { classifications, crewPath, crewPlanningApi, planningCommand, type Ledger, type LedgerView, type RestRow, type Segment, type WorkRest } from './crew-planning-api'
import { openField, useFormRules } from './form-rules'
import { useLeaveGuard } from './use-leave-guard'
import { RestMonthRecord, RestViolationList } from './CrewRestMonth'
import { choices, History, hours, MemberHead, memberText, RecordState, say, showInstant, Steps, type Ctx, type PlanCopy } from './crew-planning-shared'

// 58.04: work/rest records (watchkeeping) and the rolling-window totals (fatigue-intelligence). Only verified records count and
// missing time is unknown, never rest. There is no fatigue score, no medical result and no order between people.
export function RestBadge({ t, state }: { t: PlanCopy; state: string }) {
  return <Badge tone={state === 'BELOW_STATED_MINIMUM' ? 'danger' : 'warning'} data-rest={state}>{say(t, 'rs_' + state)}</Badge>
}
function RuleNote({ t, data, language }: { t: PlanCopy; data: WorkRest; language: string }) {
  return <section aria-label={t.ruleTitle}><h2>{t.ruleTitle}</h2>
    <ul className="hr-list">{data.statedMinimums.map(r => <li key={r.code}>{say(t, 'rule_' + r.code)}: {t.minimum} {hours(r.minimumRestSeconds, t)}</li>)}</ul>
    <p data-state={data.ruleState === 'APPROVED' ? 'rule-approved' : 'rule-review'}>{data.ruleState === 'APPROVED' ? t.ruleApproved : t.ruleReview}</p>
    <p>{t.dates}: {showInstant(language, data.periodStart, t)} – {showInstant(language, data.periodEnd, t)} · {t.assessedAt}: {showInstant(language, data.assessedAt, t)}</p></section>
}
function Measurements({ t, row, language }: { t: PlanCopy; row: RestRow; language: string }) {
  return <ul className="hr-list">{row.result.measurements.map(m => <li key={m.code} data-measure={m.code}>{say(t, 'rule_' + m.code)} <RestBadge t={t} state={m.state}/>
    <p>{t.lowestRest}: {hours(m.lowestRestSeconds, t)}{m.lowestWindowEndUtc && <> · {t.windowEnd}: {showInstant(language, m.lowestWindowEndUtc, t)}</>}{!m.completeCoverage && <> · {t.missingNotRest}</>}</p></li>)}</ul>
}

export function Watchkeeping({ ctx }: { ctx: Ctx }) {
  const { t, vessel, window: w, reload, refresh, language } = ctx, [selected, setSelected] = useState('')
  const { data, error, loading } = useHrData(`rest:${vessel}:${w?.from}:${w?.to}:${reload}`, signal => crewPlanningApi.workRest(vessel, w, signal))
  if (!data) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  const member = (l: Ledger) => data.rows.find(r => r.member.assignmentId === l.assignmentId)?.member
  return <>
    <RuleNote t={t} data={data} language={language}/>
    {data.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
    <section aria-label={t.members}><h2>{t.members}</h2>
      {data.rows.length === 0 ? <p data-state="empty">{t.noMembers}</p> : <ul className="hr-list">{data.rows.map(r => <li key={r.member.assignmentId} data-assignment={r.member.assignmentId}>
        <MemberHead t={t} m={r.member}><RestBadge t={t} state={r.result.state}/></MemberHead>
        <Facts items={[[t.k_WORK, hours(r.result.workSeconds, t)], [t.k_REST, hours(r.result.restSeconds, t)], [t.notRecordedTime, hours(r.result.unknownSeconds, t)]]}/>
        {r.verdict && <p data-verdict={r.verdict.state}><Badge tone={r.verdict.state === 'NON_COMPLIANT' ? 'danger' : r.verdict.state === 'COMPLIANT' ? 'neutral' : 'warning'}><SystemValue value={r.verdict.reason}/></Badge></p>}
        <Measurements t={t} row={r} language={language}/></li>)}</ul>}
    </section>
    <section aria-label={t.ledgers}><h2>{t.ledgers}</h2><p>{t.attestation}</p>
      {data.ledgers.length === 0 ? <p data-state="empty">{t.empty}</p> : <ul className="hr-list">{data.ledgers.map(l => { const m = member(l); return <li key={l.id} data-ledger={l.id}>
        <Button variant="link" aria-expanded={selected === l.id} onClick={() => setSelected(selected === l.id ? '' : l.id)}>
          {m ? memberText(t, m) : l.assignmentId.slice(0, 8)} · {showInstant(language, l.coverageStart, t)} – {showInstant(language, l.coverageEnd, t)}</Button>{' '}
        <RecordState t={t} state={l.state}/>{selected === l.id && <LedgerCard ctx={ctx} id={l.id} categories={data.workCategories}/>}</li> })}</ul>}
      {data.canWrite && data.rows.length > 0 && <LedgerForm ctx={ctx} view={null} categories={data.workCategories} people={data.rows.map(r => [r.member.assignmentId, memberText(t, r.member)])}/>}
    </section>
    <RestMonthRecord ctx={ctx} people={data.rows.map(r => r.member)}/>
    <RestViolationList ctx={ctx} people={data.rows.map(r => r.member)}/>
  </>
}

function LedgerCard({ ctx, id, categories }: { ctx: Ctx; id: string; categories: string[] }) {
  const { t, vessel, reload, refresh, language } = ctx
  const { data, error, loading } = useHrData(`ledger:${id}:${reload}`, signal => crewPlanningApi.ledger(vessel, id, signal))
  if (!data) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  const l = data.ledger, draft = ['DRAFT', 'RETURNED'].includes(l.state), verifies = data.canVerify && !data.preparedByYou
  const actions = [...draft && data.canWrite ? [...data.segments.length > 0 ? ['SUBMIT'] : [], 'WITHDRAW'] : [], ...l.state === 'SUBMITTED' && verifies ? ['VERIFY', 'RETURN'] : [],
    ...l.state === 'VERIFIED' && data.canWrite ? ['REOPEN'] : []]
  return <article aria-label={t.ledger}>
    {data.segments.length === 0 ? <p data-state="empty">{t.empty}</p> : <ol className="hr-list">{data.segments.map(s => <li key={s.startUtc}>
      {showInstant(language, s.startUtc, t)} – {showInstant(language, s.endUtc, t)} · {say(t, 'k_' + s.classification)}{s.workCategory && <> ({say(t, 'w_' + s.workCategory)})</>}</li>)}</ol>}
    <p data-state="uncovered">{t.notRecordedTime}: {hours(data.uncoveredSeconds, t)}. {t.missingNotRest}</p>
    {l.state === 'SUBMITTED' && !verifies && <p role="status">{t.independent}</p>}
    <Steps ctx={ctx} id={id} path={crewPath(vessel, `work-rest/ledgers/${id}/state`)} version={l.version} actions={actions}/>
    {draft && data.canWrite && <LedgerForm key={l.version} ctx={ctx} view={data} categories={categories} people={[]}/>}
    <History ctx={ctx} rows={data.history} extra={i => data.history[i].sourceReference && <><br/>{t.f_sourceReference}: <bdi>{data.history[i].sourceReference}</bdi></>}/>
  </article>
}

type Row = { start: string; end: string; kind: string; category: string }
// The fields hold UTC wall time. Seconds are shown only when the stored record has them, so an untouched value is sent back exactly.
const toField = (iso: string) => { const s = new Date(iso).toISOString().slice(0, 19); return s.endsWith(':00') ? s.slice(0, 16) : s }
const toIso = (v: string) => { const iso = (v.length === 16 ? v + ':00' : v.slice(0, 19)) + 'Z'; return Number.isNaN(Date.parse(iso)) ? null : iso }

// The values a ledger form opens with: those of the saved record, or empty ones.
const ledgerStart = (view: LedgerView | null) => ({ assignment: view?.ledger.assignmentId ?? '', start: view ? toField(view.ledger.coverageStart) : '', end: view ? toField(view.ledger.coverageEnd) : '',
  source: view?.history.find(h => h.revision === view.ledger.revision)?.sourceReference ?? '',
  rows: view?.segments.map(s => ({ start: toField(s.startUtc), end: toField(s.endUtc), kind: s.classification, category: s.workCategory ?? '' })) ?? [] as Row[] })

function LedgerForm({ ctx, view, categories, people }: { ctx: Ctx; view: LedgerView | null; categories: string[]; people: [string, string][] }) {
  const { t, vessel, disabled, run, language } = ctx, pt = usePatternText(language)
  // One id for the whole form: a retry or a second click can never create a second record.
  const [first] = useState(() => ledgerStart(view)), box = useRef<HTMLDetailsElement>(null)
  const [id] = useState(() => view?.ledger.id ?? crypto.randomUUID()), [assignment, setAssignment] = useState(first.assignment)
  const [start, setStart] = useState(first.start), [end, setEnd] = useState(first.end)
  const [source, setSource] = useState(first.source), [invalid, setInvalid] = useState(false)
  const [rows, setRows] = useState<Row[]>(first.rows)
  const set = (i: number, patch: Partial<Row>) => setRows(x => x.map((r, n) => n === i ? { ...r, ...patch } : r))
  const label = view ? t.edit : t.newLedger, key = `ledger-${view ? id : 'new'}`
  // UXF-10: Save names the open required fields and sends nothing; the period rules below stay as they were.
  const check = useFormRules([!view && !assignment && openField(key + '-who', t.crewMember, 'required', language), !start && openField(key + '-from', t.f_coverageStart, 'required', language),
    !end && openField(key + '-to', t.f_coverageEnd, 'required', language), ...rows.map((r, i) => !r.kind && openField(`${key}-${i}-k`, `${t.period} ${i + 1} · ${t.f_classification}`, 'required', language))], language)
  const dirty = JSON.stringify({ assignment, start, end, source, rows }) !== JSON.stringify(first), guard = useLeaveGuard(dirty)
  // Cancel puts the opening values back and closes the form.
  const cancel = () => { setAssignment(first.assignment); setStart(first.start); setEnd(first.end); setSource(first.source); setRows(first.rows); setInvalid(false); if (box.current) box.current.open = false }
  const send = (e: FormEvent) => {
    e.preventDefault()
    if (disabled || !check.pass()) return
    const from = toIso(start) ?? '', to = toIso(end) ?? '', at = (v: string) => Date.parse(v)
    const segments: Segment[] = rows.map(r => ({ startUtc: toIso(r.start) ?? '', endUtc: toIso(r.end) ?? '', classification: r.kind as Segment['classification'],
      workCategory: r.kind === 'WORK' && r.category ? r.category : null }))
    // The same shape the server checks: a finished period of at most 31 days, with its parts in order, inside it and without overlap.
    // An unreadable time is NaN, and every comparison with NaN is false.
    const ok = !!assignment && at(to) > at(from) && at(to) - at(from) <= 31 * 86400000 && at(to) <= Date.now() && rows.every(r => !!r.kind) &&
      segments.every((s, i) => at(s.startUtc) >= at(i === 0 ? from : segments[i - 1].endUtc) && at(s.endUtc) > at(s.startUtc) && at(s.endUtc) <= at(to))
    setInvalid(!ok)
    if (ok) void run(planningCommand(crewPath(vessel, 'work-rest/ledgers'), { id, expectedVersion: view?.ledger.version ?? null, assignmentId: assignment, coverageStart: from, coverageEnd: to, segments,
      sourceReference: source.trim() || null }))
  }
  return <details ref={box} className="hr-form"><summary>{label}</summary><form aria-label={label} noValidate onSubmit={send}>{guard}{check.summary}
    <p>{t.ledgerHint} {t.utcNote}</p>
    {!view && <EnterpriseField label={`${t.crewMember} *`} htmlFor={key + '-who'}><select id={key + '-who'} {...check.field(key + '-who')} value={assignment} onChange={e => setAssignment(e.target.value)}><option value="">{t.choose}</option>
      {people.map(([k, x]) => <option key={k} value={k}>{x}</option>)}</select>{check.error(key + '-who')}</EnterpriseField>}
    <EnterpriseField label={`${t.f_coverageStart} *`} htmlFor={key + '-from'}><input id={key + '-from'} type="datetime-local" step="any" {...check.field(key + '-from')} value={start} onChange={e => setStart(e.target.value)}/>{check.error(key + '-from')}</EnterpriseField>
    <EnterpriseField label={`${t.f_coverageEnd} *`} htmlFor={key + '-to'}><input id={key + '-to'} type="datetime-local" step="any" {...check.field(key + '-to')} value={end} onChange={e => setEnd(e.target.value)}/>{check.error(key + '-to')}</EnterpriseField>
    {rows.map((r, i) => <fieldset key={i}><legend>{t.period} {i + 1}</legend>
      <EnterpriseField label={t.from} htmlFor={`${key}-${i}-s`}><input id={`${key}-${i}-s`} type="datetime-local" step="any" value={r.start} onChange={e => set(i, { start: e.target.value })}/></EnterpriseField>
      <EnterpriseField label={t.to} htmlFor={`${key}-${i}-e`}><input id={`${key}-${i}-e`} type="datetime-local" step="any" value={r.end} onChange={e => set(i, { end: e.target.value })}/></EnterpriseField>
      <EnterpriseField label={t.f_classification} htmlFor={`${key}-${i}-k`}><select id={`${key}-${i}-k`} {...check.field(`${key}-${i}-k`)} value={r.kind} onChange={e => set(i, { kind: e.target.value })}><option value="">{t.choose}</option>
        {choices(t, 'k_', classifications).map(([k, x]) => <option key={k} value={k}>{x}</option>)}</select>{check.error(`${key}-${i}-k`)}</EnterpriseField>
      {r.kind === 'WORK' && <EnterpriseField label={t.f_workCategory} htmlFor={`${key}-${i}-c`}><select id={`${key}-${i}-c`} value={r.category} onChange={e => set(i, { category: e.target.value })}>
        <option value="">{t.notRecorded}</option>{choices(t, 'w_', categories).map(([k, x]) => <option key={k} value={k}>{x}</option>)}</select></EnterpriseField>}
      <Button type="button" variant="outline" onClick={() => setRows(x => x.filter((_, n) => n !== i))}>{t.removePeriod}</Button></fieldset>)}
    <p><Button type="button" variant="outline" disabled={rows.length >= 96}
      onClick={() => setRows(x => [...x, { start: x.length > 0 ? x[x.length - 1].end : start, end: '', kind: '', category: '' }])}>{t.addPeriod}</Button></p>
    <EnterpriseField label={t.f_sourceReference} htmlFor={key + '-ref'}><input id={key + '-ref'} value={source} maxLength={200} autoComplete="off" onChange={e => setSource(e.target.value)}/><small>{t.sourceHint}</small></EnterpriseField>
    {invalid && <p role="alert" data-state="invalid">{t.ledgerInvalid}</p>}
    <RecordFormActions label={label} language={language} start={<Button type="button" variant="outline" onClick={cancel}>{pt('entity.cancel')}</Button>}
      submit={<Button type="submit" disabled={disabled}>{t.saveDraft}</Button>}/>
  </form></details>
}

// The minimal view for fatigue: result, coverage, the two rest totals and their window. Duty periods stay in watchkeeping.
export function Fatigue({ ctx }: { ctx: Ctx }) {
  const { t, vessel, window: w, reload, refresh, language } = ctx
  const { data, error, loading } = useHrData(`fatigue:${vessel}:${w?.from}:${w?.to}:${reload}`, signal => crewPlanningApi.workRest(vessel, w, signal))
  if (!data) return <HrState t={t} loading={loading} error={error} retry={refresh}/>
  return <>
    <RuleNote t={t} data={data} language={language}/>
    {data.truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
    <section aria-label={t.members}><h2>{t.members}</h2><p><a href={`/app/watchkeeping/${vessel}`}>{t.ledgers}</a></p>
      {data.rows.length === 0 ? <p data-state="empty">{t.noMembers}</p> : <ul className="hr-list">{data.rows.map(r => <li key={r.member.assignmentId} data-assignment={r.member.assignmentId}>
        <MemberHead t={t} m={r.member}><RestBadge t={t} state={r.result.state}/></MemberHead>
        <p>{t.coverage}: {say(t, 'cov_' + r.coverage)} · {t.notRecordedTime}: {hours(r.result.unknownSeconds, t)}</p>
        <Measurements t={t} row={r} language={language}/></li>)}</ul>}
    </section>
    <section aria-label={t.notMeasured}><h2>{t.notMeasured}</h2><p data-state="unknown">{t.notMeasuredText}</p></section>
  </>
}
