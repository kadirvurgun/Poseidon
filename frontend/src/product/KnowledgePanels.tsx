import { DateTimeText } from '../components/DateTimeText'
import { formatDay } from '../lib/datetime'
import { AssistantPanel } from '../components/manage'
import { useCallback, useEffect, useMemo, useRef, useState, type FormEvent, type ReactNode } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { ApiError, session as readSession } from './api'
import { fill } from './AnalyticsShell'
import type { RuleKind } from './company-rule-api'
import { ruleCopyOf, RuleLine, rulesHref, ruleWord } from './CompanyRuleParts'
import { seedText } from '../lib/seed-text'
import { planningCopy, RecordState, say, showInstant } from './crew-planning-shared'
import { EnterpriseField, RefreshButton } from './EnterprisePatterns'
import { openField, useFormRules } from './form-rules'
import { Facts, HrForm, HrNotice, HrState, reasonField, useHrCommand, useHrData, type Field, type HrCmd } from './hr-shared'
import { effects, knowledgeApi, knowledgeCommand, phases, unitOf, type Card, type CopilotAnswer, type CustomerValue, type Measurement, type Replacement, type Snapshot } from './knowledge-api'
import { patternText } from '../components/patterns'
import { EditableRecord, HrRecordList } from './HrRecordList'
import { ContextLine, type PageContext } from './ContextLine'
import { occurring } from './ListGrid'
import { useOnline } from './UatWorkspace'
import './hr.css'

// OPEN-KNOWLEDGE: the panels of /app/safety-culture-pulse, /app/customer-value and /app/poseidon-copilot. Every number is a recorded or counted value with the
// version of the company method. A value that is not there says so; nothing here is a score, a saving or a decision.
const knowledge = localizedCopy('Knowledge_tsx_copy'), safety = localizedCopy('SafetyEvents_tsx_copy'), towage = localizedCopy('Towage_tsx_copy'), pilot = localizedCopy('PilotProgram_tsx_copy'),
  regulatory = localizedCopy('RegulatoryReview_tsx_copy'), cyber = localizedCopy('CyberRecords_tsx_copy'), ledger = localizedCopy('ShipOperationsLedgerPanel_tsx_copy'), parameter = localizedCopy('Parameter_tsx_copy'), uat = localizedCopy('UatPilotGate_tsx_copy'),
  follow = localizedCopy('FollowUp_tsx_copy'), contract = localizedCopy('HrContract_tsx_copy')
const copyOf = (language: Locale) => {
  const p = planningCopy(language), k = knowledge[language], c = ruleCopyOf(language), s = safety[language], u = uat[language]
  return { ...p, ...k, rules: c, reasonMin: cyber[language].reasonMin, writtenByYou: cyber[language].writtenByYou, difference: ledger[language].difference, value: towage[language].value, measure: c.measure, f_measure: c.measure, f_reference: p.reference, f_note: u.note, f_value: towage[language].value,
    f_mode: u.scope, md_SHIP: pilot[language].area_SHIP, md_TUG: pilot[language].area_TUG, f_phase: p.f_kind, f_followUpDue: k.checkOn, f_result: p.outcome, st_APPROVED: p.v_Approved, st_RECORDED: p.v_Recorded, st_CONFIRMED: regulatory[language].verdict_CONFIRMED, st_REPLACED: contract[language].v_Superseded,
    e_EFFECTIVE: s.e_EFFECTIVE, e_NOT_EFFECTIVE: s.e_NOT_EFFECTIVE, e_INCONCLUSIVE: s.e_INCONCLUSIVE, question: follow[language].question, notAvailable: follow[language].notAvailable, code_rule_changed: c.ruleChanged, code_period_already_published: k.noNext, code_no_value_to_confirm: k.noValue,
    code_invalid_state: p.code_invalid_transition }
}
type Copy = ReturnType<typeof copyOf>
type Panel = { v: Copy; language: Locale; go: (href: string) => void; reload: number; refresh: () => void; cmd: HrCmd; disabled: boolean; page?: PageContext }

// One account reads and writes; another account on the same browser is refused by the command runner.
function Shell({ language, onNavigate, title, testId, children, page }: { /** Set for the list that the page is about: the page has its title and Refresh. */ page?: PageContext; language: Locale; onNavigate: (href: string) => void; title: (v: Copy) => string; testId: string; children: (p: Panel) => ReactNode }) {
  const v = useMemo(() => copyOf(language), [language]), offline = useOnline(), [reload, setReload] = useState(0), refresh = useCallback(() => setReload(x => x + 1), [setReload])
  const head = useHrData(`session:${reload}`, readSession), cmd = useHrCommand(head.data, offline, refresh)
  return <div className="hr-workspace record-plain" data-testid={testId}>
    <HrNotice focus t={v} cmd={cmd} offline={offline} reload={() => { cmd.clear(); refresh() }}/>{head.error && <HrState t={v} loading={false} error={head.error} retry={refresh}/>}
    <section className={page ? undefined : 'technical-panel'} aria-label={title(v)}>{!page && <><h2>{title(v)}</h2><p><RefreshButton size="sm" onClick={refresh} label={v.refresh}/></p></>}
      {children({ v, page, language, go: onNavigate, reload, refresh, cmd, disabled: cmd.busy || offline || head.data === null || cmd.notice === 'uncertain' })}</section></div>
}
const Method = ({ p, kind, rule }: { p: Panel; kind: RuleKind; rule: Parameters<typeof RuleLine>[0]['rule'] }) => <RuleLine rule={rule} kind={kind} language={p.language} go={p.go}/>
// The end of a period is the first day after it; people read the last day.
const span = (language: string, start: string, end: string) => `${formatDay(start, { locale: language })} – ${formatDay(new Date(Date.parse(end + 'T00:00:00Z') - 86400000).toISOString().slice(0, 10), { locale: language })}`
const reason = (v: Copy): Field => ({ ...reasonField(v), kind: 'area', max: 1000, hint: v.reasonMin })

export function SafetyCulturePanel({ language, onNavigate, page = { line: null, full: null } }: { page?: PageContext; language: Locale; onNavigate: (href: string) => void }) {
  return <><Shell language={language} onNavigate={onNavigate} testId="learning-cards" title={v => v.cards} page={page}>{p => <Cards p={p}/>}</Shell>
    <Shell language={language} onNavigate={onNavigate} testId="culture-measures" title={v => v.measures}>{p => <Pulse p={p}/>}</Shell></>
}
function Pulse({ p }: { p: Panel }) {
  const { v, language } = p, data = useHrData(`pulse:${p.reload}`, knowledgeApi.pulse), x = data.data
  if (!x) return <HrState t={v} loading={data.loading} error={data.error} retry={p.refresh}/>
  const label = (name: string) => ruleWord(v.rules, 'ar_' + name), shown = (s: Snapshot, n: number | null, unit = '') => s.state === 'UNAVAILABLE' || n === null ? <span data-state="unavailable">{v.notAvailable}</span> : n.toLocaleString(language) + unit
  return <><p className="technical-note">{v.cultureNote}</p><Method p={p} kind="SAFETY_CULTURE_METHOD" rule={x.method?.rule ?? null}/>
    {x.method && <><p className="technical-note">{v.rules.minimumGroup}: {x.method.minimumReporters}</p><ul>{x.method.rule.items.map(i => <li key={i.key}><strong>{label(i.area ?? '')}</strong>: <bdi>{seedText(i.text)}</bdi></li>)}</ul></>}
    {x.canRefresh && x.method && x.nextStart && x.nextEnd ? <p><Button type="button" disabled={p.disabled} onClick={() => void p.cmd.run(knowledgeCommand('safety-culture-pulse/refresh', { id: crypto.randomUUID(), ruleId: x.method!.rule.id }))}>
      {fill(v.calculate, { period: span(p.language, x.nextStart, x.nextEnd) })}</Button></p> : x.blocker === 'period_already_published' && <p className="technical-note">{v.noNext}</p>}
    {x.snapshots.length === 0 ? <p role="status" data-state="empty">{v.empty}</p> : <div className="technical-table"><table className="pms-table"><caption>{v.hiddenValues}</caption><thead><tr><th scope="col">{v.period}</th>
      {['ORDINARY_OBSERVATION_SUBMISSIONS', 'PUBLISHED_LEARNING_CARDS', 'VERIFIED_LEARNING_FOLLOWUP_RATIO'].map(m => <th key={m} scope="col">{label(m)}</th>)}<th scope="col">{v.method}</th></tr></thead>
      <tbody>{x.snapshots.map(s => <tr key={s.id} data-state={s.state}><th scope="row">{span(p.language, s.periodStart, s.periodEnd)}</th><td>{shown(s, s.submissions)}</td><td>{shown(s, s.published)}</td><td>{shown(s, s.followUpPercent, ' %')}</td>
        <td><bdi>{s.ruleTitle}</bdi> · {s.ruleRevision}</td></tr>)}</tbody></table></div>}</>
}
function CardForm({ p, card, close }: { p: Panel; card?: Card; close: () => void }) {
  const { v } = p, [id] = useState(() => card?.id ?? crypto.randomUUID()), c = card?.content
  return <HrForm page onCancel={close} sections={[{ title: patternText('details'), fields: [] }]} t={v} id={'card-' + id} label={card ? v.edit : v.newCard} submit={v.save} disabled={p.disabled} fields={[{ name: 'title', required: true, max: 200, initial: c?.title }, { name: 'lesson', kind: 'area', required: true, max: 4000, initial: c?.lesson, hint: v.cardHint },
    { name: 'change', kind: 'area', max: 4000, initial: c?.change ?? '' }]} onSubmit={s => void p.cmd.run(knowledgeCommand('learning-cards', { id, expectedVersion: card?.version ?? null, content: { title: s.title, lesson: s.lesson, change: s.change } }))}/>
}
function Cards({ p }: { p: Panel }) {
  const { v } = p, data = useHrData(`cards:${p.reload}`, knowledgeApi.cards), x = data.data
  if (!x) return <HrState t={v} loading={data.loading} error={data.error} retry={p.refresh}/>
  return <><ContextLine language={p.language} details={<>{p.page?.full}<p>{v.cardsNote}</p></>}>{p.page?.line}{x.truncated && <span role="note">{v.truncated}</span>}</ContextLine>
    {/* A submitted or published card is locked; only the steps that the server lists for the card are offered. */}
    <HrRecordList id="learning-cards" label={v.cards} language={p.language} rows={x.items} reload={p.reload} emptyText={v.empty} rowLabel={c => c.content.title}
      columns={[{ key: 'title', header: v.f_title, value: c => c.content.title, sortable: true }, { key: 'state', header: v.status, value: c => c.state, cell: c => <RecordState t={v} state={c.state}/>, sortable: true, filter: occurring(x.items, c => c.state, s => say(v, 'st_' + s)) },
        { key: 'publishedAt', header: v.st_PUBLISHED, value: c => c.publishedAt, cell: c => c.publishedAt ? showInstant(p.language, c.publishedAt, v) : '—', sortable: true }, { key: 'due', header: v.checkOn, value: c => c.followUpDue, cell: c => c.followUpDue ?? '—', sortable: true }]}
      detail={c => <OneCard key={c.revision} p={p} card={c} writer={x.canWrite}/>} create={x.canWrite && { label: v.newCard, form: close => <CardForm key={'new' + p.reload} p={p} close={close}/> }}
      steps={[{ key: 'edit', kind: 'edit', hidden: c => !x.canWrite || !['DRAFT', 'RETURNED'].includes(c.state), form: c => 'card-' + c.id },
        { key: 'withdraw', kind: 'retire', label: say(v, 'a_WITHDRAW'), hidden: c => !c.steps.includes('WITHDRAW'), form: c => 'WITHDRAW-' + c.id }]}/></>
}
function OneCard({ p, card: c, writer }: { p: Panel; card: Card; writer: boolean }) {
  const { v, language } = p, step = (action: string, why: string | null, followUpDue: string | null = null, result: string | null = null) => void p.cmd.run(knowledgeCommand(`learning-cards/${c.id}/steps`, { expectedVersion: c.version, action, reason: why, followUpDue, result }))
  const fields = (action: string): Field[] => action === 'PLAN_FOLLOW_UP' ? [reason(v), { name: 'followUpDue', kind: 'date', required: true }] : action === 'VERIFY_FOLLOW_UP' ? [{ name: 'result', kind: 'select', required: true, options: effects.map(e => [e, say(v, 'e_' + e)] as const) }, reason(v)] : [reason(v)]
  return <EditableRecord form={'card-' + c.id} label={v.edit} editor={writer && ['DRAFT', 'RETURNED'].includes(c.state) && (close => <CardForm p={p} card={c} close={close}/>)}><p className="voyage-text"><bdi>{c.content.lesson}</bdi></p>
    <Facts page items={[...(c.content.change ? [[v.f_change, <bdi key="c" className="voyage-text">{c.content.change}</bdi>, 'full'] as [string, ReactNode, 'full']] : []), ...(c.publishedAt ? [[v.st_PUBLISHED, showInstant(language, c.publishedAt, v)] as [string, ReactNode]] : []),
      ...(c.state === 'SUBMITTED' ? [[v.a_APPROVE_CONTENT, c.contentReviewed ? v.yes : v.no], [v.a_APPROVE_PRIVACY, c.privacyReviewed ? v.yes : v.no]] as [string, ReactNode][] : []),
      ...(c.followUpText ? [[v.checkOn, c.followUpDue], [v.a_PLAN_FOLLOW_UP, <bdi key="f">{c.followUpText}</bdi>], [v.outcome, c.followUpResult ? say(v, 'e_' + c.followUpResult) : v.notRecorded]] as [string, ReactNode][] : [])]}/>
    {c.steps.filter(a => a !== 'SAVE').map(a => a === 'SUBMIT' ? <p key={a}><Button type="button" disabled={p.disabled} onClick={() => step(a, null)}>{v.a_SUBMIT}</Button></p>
      : <HrForm key={a} t={v} id={`${a}-${c.id}`} label={say(v, 'a_' + a)} submit={say(v, 'a_' + a)} disabled={p.disabled} fields={fields(a)} onSubmit={s => step(a, s.reason, s.followUpDue ?? null, s.result ?? null)}/>)}
    {c.history.length > 0 && <details><summary>{v.history}</summary><ol className="hr-list">{c.history.map(h => <li key={h.revision}>{say(v, 'a_' + h.action)} · {showInstant(language, h.savedAt, v)} · {h.actorIsYou ? v.you : v.otherPerson}{h.followUpDue && <> · {v.checkOn} <DateTimeText value={h.followUpDue} language={language}/></>}{h.result && <> · {say(v, 'e_' + h.result)}</>}
      {h.reason && <><br/><bdi>{h.reason}</bdi></>}</li>)}</ol></details>}</EditableRecord>
}

export function CustomerValuePanel({ language, onNavigate }: { language: Locale; onNavigate: (href: string) => void }) {
  return <Shell language={language} onNavigate={onNavigate} testId="customer-value" title={v => v.comparison}>{p => <Value p={p}/>}</Shell>
}
function Value({ p }: { p: Panel }) {
  const { v, language } = p, data = useHrData(`value:${p.reload}`, knowledgeApi.value), x = data.data
  if (!x) return <HrState t={v} loading={data.loading} error={data.error} retry={p.refresh}/>
  const number = (n: number | null, unit: string) => n === null ? <span data-state="missing">{v.notRecorded}</span> : `${n.toLocaleString(language)} ${unit === 'PERCENT' ? '%' : unit === 'SECONDS' ? parameter[language].unit_SECOND : ''}`.trim()
  const side = (n: number | null, sample: number | null, unit: string, old: Replacement | null) => <>{number(n, unit)}{sample !== null && <><br/><small>{fill(v.cases, { n: sample })}</small></>}
    {old && <><br/><small data-replaced={old.id}>{v.st_REPLACED}: {number(old.value, unit)} · {fill(v.cases, { n: old.sample })} · {span(language, old.periodStart, old.periodEnd)} · {showInstant(language, old.replacedAt, v)}<br/><bdi>{old.reason}</bdi></small></>}</>
  return <><p className="technical-note">{v.valueNote}</p><Method p={p} kind="CUSTOMER_VALUE_METHOD" rule={x.method?.rule ?? null}/>
    {x.results.length > 0 && <div className="technical-table"><table className="pms-table"><thead><tr>{[v.measure, v.f_mode, v.ph_BASELINE, v.ph_CURRENT, v.difference, v.status].map(h => <th key={h} scope="col">{h}</th>)}</tr></thead><tbody>{x.results.map(r => <tr key={r.measure + r.mode} data-measure={r.measure} data-state={r.state}>
      <th scope="row">{ruleWord(v.rules, 'ar_' + r.measure)}<br/><small><bdi>{r.definition}</bdi></small></th><td>{say(v, 'md_' + r.mode)}</td><td>{side(r.baseline, r.baselineSample, r.unit, r.baselineReplaced)}</td><td>{side(r.current, r.currentSample, r.unit, r.currentReplaced)}</td>
      <td>{r.delta === null ? '–' : `${r.delta > 0 ? '+' : ''}${r.delta.toLocaleString(language)}`}</td><td>{fill(say(v, 'cmp_' + r.state), { n: x.method?.minimumSample ?? '' })}</td></tr>)}</tbody></table></div>}
    <h3>{v.measurements}</h3>{x.truncated && <p className="technical-note">{v.truncated}</p>}
    {x.measurements.length === 0 ? <p role="status" data-state="empty">{v.empty}</p> : <ul className="hr-list">{x.measurements.map(m => <li key={m.id} data-record={m.id}><OneMeasurement p={p} m={m} show={number(m.value, m.unit)}/>
      {x.canMeasure && x.method && m.state === 'CONFIRMED' && x.method.rule.items.some(i => i.area === m.measure) && <NumbersForm p={p} data={x} method={x.method} measure={m.measure} replaces={m}/>}</li>)}</ul>}
    {x.canMeasure && x.method && <MeasurementForm key={'new' + p.reload} p={p} data={x} method={x.method}/>}</>
}
function OneMeasurement({ p, m, show }: { p: Panel; m: Measurement; show: ReactNode }) {
  const { v, language } = p, raw = m.raw.samples ? m.raw.samples.join(', ') : `${m.raw.part} / ${m.raw.total}`
  return <><strong>{ruleWord(v.rules, 'ar_' + m.measure)}</strong> · {say(v, 'ph_' + m.phase)} · {say(v, 'md_' + m.mode)} · {span(p.language, m.periodStart, m.periodEnd)} <RecordState t={v} state={m.state}/>
    <Facts page items={[[v.value, m.value === null ? v.noValue : show], [v.rawNumbers, <bdi key="r">{raw}</bdi>], [v.f_reference, <bdi key="b">{m.reference}</bdi>], ...(m.note ? [[v.f_note, <bdi key="n">{m.note}</bdi>, 'full'] as [string, ReactNode, 'full']] : []),
      [v.method, `${m.ruleRevision}${m.currentRule ? '' : ` · ${v.rules.st_SUPERSEDED}`}`], [v.savedAt, `${showInstant(language, m.savedAt, v)} · ${m.actorIsYou ? v.you : v.otherPerson}`], ...(m.reviewReason ? [[v.f_reason, <bdi key="w">{m.reviewReason}</bdi>] as [string, ReactNode]] : []),
      ...(m.replaceReason ? [[v.f_replaceReason, <bdi key="o">{m.replaceReason}</bdi>] as [string, ReactNode]] : [])]}/>
    {m.state === 'RECORDED' && m.actorIsYou && <p className="technical-note">{v.writtenByYou}</p>}
    {m.canReview && ['CONFIRMED', 'REJECTED'].filter(r => r === 'REJECTED' || m.value !== null).map(r => <HrForm key={r} t={v} id={`${r}-${m.id}`} label={say(v, 'a_' + r)} submit={say(v, 'a_' + r)} disabled={p.disabled} fields={[reason(v)]}
      onSubmit={s => void p.cmd.run(knowledgeCommand(`customer-value/measurements/${m.id}/review`, { expectedVersion: m.version, result: r, reason: s.reason }))}/>)}</>
}
function MeasurementForm({ p, data, method }: { p: Panel; data: CustomerValue; method: NonNullable<CustomerValue['method']> }) {
  const { v } = p, [measure, setMeasure] = useState('')
  return <details className="hr-form"><summary>{v.newMeasurement}</summary><div className="form-sheet"><div className="form-grid"><EnterpriseField required label={v.measure} htmlFor="value-measure"><select id="value-measure" value={measure} onChange={e => setMeasure(e.target.value)}><option value="">{v.choose}</option>
      {method.rule.items.map(i => i.area!).map(m => <option key={m} value={m}>{ruleWord(v.rules, 'ar_' + m)}</option>)}</select></EnterpriseField></div></div>
    {measure && <NumbersForm key={measure} p={p} data={data} method={method} measure={measure}/>}</details>
}
// With replaces: the same place again. A confirmed value is replaced by new numbers with a reason, and another person has to confirm them.
function NumbersForm({ p, data, method, measure, replaces: old }: { p: Panel; data: CustomerValue; method: NonNullable<CustomerValue['method']>; measure: string; replaces?: Measurement }) {
  const { v } = p, [id] = useState(() => crypto.randomUUID()), [bad, setBad] = useState(false), seconds = unitOf(measure) === 'SECONDS'
  const place: Field[] = old ? [] : [{ name: 'mode', kind: 'select', required: true, options: data.modes.map(m => [m, say(v, 'md_' + m)] as const) }, { name: 'phase', kind: 'select', required: true, options: phases.map(x => [x, say(v, 'ph_' + x)] as const) }]
  return <>{!old && <p className="technical-note"><bdi>{method.rule.items.find(i => i.area === measure)?.text}</bdi></p>}<HrForm t={v} id={old ? 'replace-' + old.id : 'measurement'} label={old ? v.a_REPLACE : ruleWord(v.rules, 'ar_' + measure)} open={!old} submit={v.save} disabled={p.disabled}
      fields={[...place, ...(old?.phase === 'CURRENT' ? [] : [{ name: 'periodStart', kind: 'date', required: true, initial: old?.periodStart, hint: fill(v.periodHint, { n: method.periodMonths }) }] as Field[]),
        ...(seconds ? [{ name: 'samples', kind: 'area', required: true, max: 4000, hint: v.samplesHint }] : [{ name: 'part', kind: 'number', required: true }, { name: 'total', kind: 'number', required: true }]) as Field[],
        { name: 'reference', required: true, hint: v.referenceHint }, { name: 'note', kind: 'area', max: 4000 }, ...(old ? [{ ...reason(v), name: 'replaceReason' }] : [])]}
      onSubmit={s => { const samples = seconds ? (s.samples ?? '').split(/[\s,;]+/).filter(Boolean).map(Number) : null, part = seconds ? null : Number(s.part), total = seconds ? null : Number(s.total)
        const ok = samples ? samples.length > 0 && samples.length <= 500 && samples.every(n => Number.isInteger(n) && n >= 0) : Number.isInteger(part) && Number.isInteger(total) && part! >= 0 && total! >= 0 && (unitOf(measure) !== 'PERCENT' || part! <= total!)
        setBad(!ok); if (ok) void p.cmd.run(knowledgeCommand('customer-value/measurements', { id, ruleId: method.rule.id, measure, mode: old?.mode ?? s.mode, phase: old?.phase ?? s.phase, periodStart: s.periodStart ?? old?.periodStart, raw: { part, total, samples }, reference: s.reference, note: s.note,
          replaces: old?.id ?? null, replaceReason: old ? s.replaceReason : null })) }}/>
    {bad && <p role="alert">{v.code_validation_failed}</p>}</>
}

// 17.01 §32: the question and the answer live only in this page. The answer is text; links and quotations are checked by the server.
export function CopilotPanel({ language, vessel, ask, onNavigate }: { language: Locale; vessel: string | null; ask: boolean; onNavigate: (href: string) => void }) {
  return <Shell language={language} onNavigate={onNavigate} testId="copilot" title={v => v.assistant}>{p => <Copilot p={p} vessel={vessel} ask={ask}/>}</Shell>
}
// U-23: why the answers are closed and who opens them. Allowing a model, a service and the record areas is a decision of people
// (a company rule entered by one person and approved by another one); POSEIDON never takes it itself.
export function CopilotClosed({ p, blocker }: { p: Panel; blocker: string | null }) {
  const { v } = p
  if (blocker === null) return null
  const text = blocker === 'rule_not_approved' ? v.closedRule : blocker === 'copilot_not_configured' ? v.closedService : blocker === 'provider_not_allowed' ? v.closedProvider : v.code_copilot_unavailable
  return <div className="technical-banner risk-banner" role="status" data-state="NOT_CONFIGURED" data-blocker={blocker}><p>{text}</p>
    {/* A missing rule already has the button of its rule line. */}{blocker === 'provider_not_allowed' && <Button type="button" variant="outline" size="sm" onClick={() => p.go(rulesHref)}>{ruleCopyOf(p.language).openRules}</Button>}</div>
}
// UAT5-COPILOT-MODEL: which model answers and why: the choice of the approved company rule, or the server default (the rule chose none, or the server no longer offers its model).
// The service itself never changes because of the model.
function ModelInEffect({ v, model, source, ruleModel }: { v: Copy; model: string; source: string | null; ruleModel: string | null }) {
  return <span data-model={model} data-model-source={source ?? undefined}><bdi dir="ltr">{model}</bdi> · {source === 'RULE_MODEL_UNAVAILABLE' ? <Badge tone="warning">{fill(v.ms_RULE_MODEL_UNAVAILABLE, { model: ruleModel ?? '' })}</Badge> : say(v, 'ms_' + (source ?? ''), '')}</span>
}
function Copilot({ p, vessel, ask }: { p: Panel; vessel: string | null; ask: boolean }) {
  const { v, language } = p, data = useHrData(`copilot:${p.reload}`, knowledgeApi.copilot), x = data.data, [question, setQuestion] = useState(''), [reply, setReply] = useState<CopilotAnswer | null>(null), [failed, setFailed] = useState<string | null>(null), [busy, setBusy] = useState(false)
  const running = useRef<AbortController | null>(null); useEffect(() => () => running.current?.abort(), [])
  const check = useFormRules([!question.trim() && openField('copilot-question', v.question, 'required', language)], language)
  if (!x) return <HrState t={v} loading={data.loading} error={data.error} retry={p.refresh}/>
  const missing = x.missingSetting, setting = missing?.replace(':VALUE', '').replaceAll(':', '__')
  const send = async (e: FormEvent) => {
    e.preventDefault(); if (busy || p.disabled || !x.rule || !check.pass()) return
    const c = new AbortController(); running.current = c; setBusy(true); setReply(null); setFailed(null)
    try { const a = await knowledgeApi.ask(question.trim(), x.rule.id, vessel, c.signal); if (!c.signal.aborted) setReply(a) }
    catch (error) { if (!c.signal.aborted) setFailed(error instanceof ApiError ? error.code || 'failed' : 'failed') }
    finally { if (running.current === c) setBusy(false) }
  }
  return <><p className="technical-note">{v.copilotNote}</p><Method p={p} kind="COPILOT_USE_RULE" rule={x.rule}/>
    <Facts items={[[v.service, x.provider ? ruleWord(v.rules, 'sv_' + x.provider) : v.notRecorded], ...(x.model ? [[v.modelInEffect, <ModelInEffect v={v} model={x.model} source={x.modelSource} ruleModel={x.ruleModel}/>] as [string, ReactNode]] : []),
      ...(x.rule ? [[v.rules.coveredRecords, x.groups.map(g => ruleWord(v.rules, 'ar_' + g)).join(', ')] as [string, ReactNode]] : [])]}/>
    <CopilotClosed p={p} blocker={x.blocker}/>
    {missing && <details data-state="NOT_CONFIGURED" data-setting={missing}><summary>{v.technicalDetail}</summary><p>{fill(missing.endsWith(':VALUE') ? v.emptySecret : v.missingSetting, { name: setting! })}</p></details>}
    {(ask && x.blocker === null || reply) && <AssistantPanel data-testid="assistant-panel">
    {ask && x.blocker === null && <form className="form-sheet" noValidate aria-label={v.ask} onSubmit={e => void send(e)}>{check.summary}{x.provider === 'ANTHROPIC' && <p className="technical-banner">{v.external}</p>}
      <div className="form-grid"><EnterpriseField size="full" label={v.question} htmlFor="copilot-question"><textarea id="copilot-question" {...check.field('copilot-question')} rows={3} maxLength={x.maxQuestion} value={question} onChange={e => setQuestion(e.target.value)}/>{check.error('copilot-question')}</EnterpriseField></div>
      <p><Button type="submit" disabled={busy || p.disabled}>{v.ask}</Button>{busy && <> <span role="status">{v.waiting}</span> <Button type="button" variant="outline" onClick={() => { running.current?.abort(); setBusy(false) }}>{v.stop}</Button></>}</p></form>}
    {failed && <p role="alert" data-code={failed}>{failed === 'request_limit' ? fill(v.code_request_limit, { n: x.questionsPerHour }) : failed === 'permission_denied' ? v.forbidden : say(v, 'code_' + failed, v.code_copilot_unavailable)}</p>}
    {reply && <section aria-live="polite" data-answer={reply.status} data-provider={reply.provider}><p><Badge tone="warning">{reply.provider === 'ANTHROPIC' ? fill(v.aiLabel, { model: reply.model ?? '' }) : v.testLabel}</Badge></p><p className="technical-banner">{v.notADecision}</p>
      {reply.status !== 'ANSWER' && <p role="status">{reply.omitted ? v.omitted : say(v, 'an_' + reply.status)}</p>}
      {reply.claims.map((c, i) => <div key={i} data-claim><p className="voyage-text"><bdi>{c.text}</bdi></p>
        <ul className="hr-list" aria-label={v.quoted}>{c.quotes.map((q, n) => <li key={n}><small>{v.quoted} [{q.source + 1}]: <q className="voyage-text"><bdi>{q.text}</bdi></q></small></li>)}</ul></div>)}
      {reply.sources.length > 0 && <><h3>{v.sources}</h3><ol>{reply.sources.map((s, i) => <li key={i}><Button type="button" variant="link" onClick={() => p.go(s.href)}><bdi>{s.title}</bdi></Button> · {ruleWord(v.rules, 'ar_' + s.group)}{s.recordedAt && ` · ${showInstant(language, s.recordedAt, v)}`}</li>)}</ol></>}
      <p className="technical-note">{fill(v.recordsUsed, { n: reply.recordsUsed })}{reply.recordsLimited && ` ${v.limited}`}</p></section>}</AssistantPanel>}</>
}
