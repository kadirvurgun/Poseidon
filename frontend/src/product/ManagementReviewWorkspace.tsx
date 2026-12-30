import { DateTimeText } from '../components/DateTimeText';
import { formatDay } from '../lib/datetime';
import { useCallback, useEffect, useState } from 'react'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedText } from '../i18n/messages'
import { Button } from '../components/ui/button'
import { RuleLine } from './CompanyRuleParts'
import { EnterpriseActions, EnterprisePageHeader } from './EnterprisePatterns'
import { fill } from './AnalyticsShell'
import { patternText, type GridColumn } from '../components/patterns'
import { presentationText } from '../i18n/presentation'
import { EntityBackLink } from './EntityWorkspace'
import { ListGrid, occurring } from './ListGrid'
import { formHref, formWanted, useFormTarget } from './form-target'
import { EnterpriseChrome } from './EnterpriseChrome'
import { ApiError, session as readSession, type Session } from './api'
import { isGuid } from './identifiers'
import { decodeReview, emptyDecision, emptyMinutes, emptyPlan, nextKey, reviewApi, reviewPath, reviewRuleKinds, type Review, type ReviewFact, type ReviewOptions, type ReviewPage, type ReviewRow } from './management-review-api'
import { DecisionEditor, FactForm, MinutesEditor, PlanEditor, ReviewCreate, StepForm, type FactDraft } from './ManagementReviewForms'
import { actionName, agendaName, commitmentState, missingName, outcomeName, personName, reviewCopyOf, stateName, textState, type ReviewCopy } from './management-review-view'
import { failureKind, freezeRiskCommand, sendRiskCommand, type RiskAttempt } from './risk-api'
import { RiskBanner, RiskReason, reasonValid, type RiskIssue } from './RiskWorkspaceParts'
import { utc } from './safety-screens-view'
import { name, word } from './technical-screens-view'
import './risk-workspace.css'
import { SystemValue } from '../components/CodeLabel'
import { problemText } from './request-problem'
import { navigateTo } from './app-navigation';
import { AboutNote } from '../components/patterns/AboutNote'

// 13.05 management-review and management-governance; 63.04 §4-14. Two views of one company record: the first shows plan, meeting and minutes,
// the second decisions and commitments. The server decides every state and every allowed step.
// The steps follow three rules of the company; without them the screen names the missing rule and where it is entered.
export type ReviewScreen = 'management-review' | 'management-governance'
export type ReviewRoute = { screen: ReviewScreen; id: string | null; invalid: boolean }
export function readReviewRoute(location: { pathname: string; search: string }): ReviewRoute {
  const match = /^\/app\/(management-review|management-governance)(\/.*)?$/.exec(location.pathname), params = new URLSearchParams(location.search), id = params.get('id')?.toLowerCase() ?? null
  const invalid = !match || !!match[2] && match[2] !== '/' || [...params.keys()].some(k => k !== 'id') || params.getAll('id').length > 1 || id !== null && !isGuid(id)
  return { screen: (match?.[1] ?? 'management-review') as ReviewScreen, id: invalid ? null : id, invalid }
}
const screenTitle = (screen: ReviewScreen, language: Locale) => localizedText(language, screen === 'management-review' ? 'pairs.m_5c0a1d3e7b9f2606' : 'pairs.m_1305000000000151')
type Loaded = { user: Session; page?: ReviewPage; record?: Review; options?: ReviewOptions }
// The one form that is open. A fact draft carries the fact that it corrects.
type Form = { kind: 'create' } | { kind: 'plan' } | { kind: 'minutes' } | { kind: 'decision'; key: string } | { kind: 'fact'; draft: FactDraft }
type Issue = { kind: RiskIssue; code: string | null; missing: string[] }
const noIssue: Issue = { kind: null, code: null, missing: [] }

export function ManagementReviewWorkspace() {
  const [language, setLanguage] = useAppLanguage()
  const [route, setRoute] = useState(() => readReviewRoute(window.location))
  useEffect(() => { const pop = () => setRoute(readReviewRoute(window.location)); window.addEventListener('popstate', pop); return () => window.removeEventListener('popstate', pop) }, [])
  const navigate = useCallback((target: string) => {
    if (target !== '/app' && !target.startsWith('/app/') || /[\\\p{Cc}]/u.test(target)) return
    if (/^\/app\/management-(review|governance)(?:\/|$|\?)/.test(target)) { window.history.pushState(null, '', target); setRoute(readReviewRoute(window.location)) }
    else navigateTo(target)
  }, [])
  return <Surface key={`${route.screen}:${route.id ?? ''}`} route={route} language={language} onLanguage={setLanguage} go={navigate}/>
}

function Surface({ route, language, onLanguage, go }: { route: ReviewRoute; language: Locale; onLanguage: (value: Locale) => void; go: (href: string) => void }) {
  const { screen, id, invalid } = route, x = reviewCopyOf(language), { r: t, m } = x, title = screenTitle(screen, language), href = (record?: string) => `/app/${screen}${record ? '?id=' + record : ''}`
  const [loaded, setLoaded] = useState<Loaded | null>(null), [failed, setFailed] = useState<ApiError | null>(null), [attempt, setAttempt] = useState(0), [offset, setOffset] = useState(0)
  const [form, setForm] = useState<Form | null>(null), [issue, setIssue] = useState<Issue>(noIssue), [busy, setBusy] = useState(false)
  const [pending, setPending] = useState<RiskAttempt | null>(null), [offline, setOffline] = useState(() => navigator.onLine === false)
  useEffect(() => { const on = () => setOffline(false), off = () => setOffline(true); window.addEventListener('online', on); window.addEventListener('offline', off)
    return () => { window.removeEventListener('online', on); window.removeEventListener('offline', off) } }, [])
  useEffect(() => { document.title = `POSEIDON · ${title}` }, [title])
  useEffect(() => {
    if (invalid) return
    const controller = new AbortController(), signal = controller.signal
    ;(async (): Promise<Loaded> => {
      const user = await readSession(signal)
      const [page, record] = await Promise.all([reviewApi.list(offset, signal), id ? reviewApi.read(id, signal) : undefined])
      return { user, page, record, options: page.canWrite ? await reviewApi.options(signal) : undefined }
    })().then(value => { if (!signal.aborted) { setFailed(null); setLoaded(value) } })
      .catch(error => { if (!signal.aborted) setFailed(error instanceof ApiError ? error : new ApiError(0, 'network')) })
    return () => controller.abort()
  }, [id, invalid, offset, attempt])
  const reload = () => { setFailed(null); setIssue(noIssue); setPending(null); setForm(null); setAttempt(n => n + 1) }

  const execute = async (frozen: RiskAttempt) => {
    if (!loaded?.user.csrfToken) return
    setBusy(true); setPending(frozen); setIssue(noIssue)
    try {
      const saved = decodeReview(await sendRiskCommand<unknown>(frozen, loaded.user.csrfToken, new AbortController().signal))
      setPending(null); setForm(null)
      // Receipt confirmed: keep the canonical resource identity in the URL before any re-read.
      setLoaded(current => current ? { ...current, record: saved } : current); if (saved.id === id) setAttempt(n => n + 1); else go(href(saved.id))
    } catch (error) {
      const kind = failureKind(error), missing = error instanceof ApiError && error.code === 'management_review_incomplete' ? [missingName('finished_session', x)] : []
      setIssue({ kind, code: error instanceof ApiError ? error.code : null, missing })
      // The same key and body are kept only while the outcome is unknown (offline or transport failure).
      if (kind !== 'offline') setPending(null)
    } finally { setBusy(false) }
  }
  const command = (method: 'POST' | 'PUT', suffix: string, body: unknown) => void execute(freezeRiskCommand(method, reviewPath + suffix, body, id ?? ''))
  const record = loaded?.record?.id === id ? loaded?.record : undefined, page = loaded?.page, options = loaded?.options, locked = busy || offline
  const draft = (body: Record<string, unknown>) => { if (record) command('PUT', `/${record.id}/draft`, { expectedVersion: record.version, plan: null, minutes: null, decisionKey: null, decision: null, ...body }) }
  // A refusal says by name what is wrong when a person can resolve it.
  const reasons: Readonly<Record<string, string>> = { duplicate_code: m.duplicateNo, person_unavailable: m.personUnavailable, linked_resource_unavailable: t.linkUnavailable, scope_incomplete: m.agendaLocked, fact_clock_invalid: m.clockInvalid, record_limit_reached: m.limitReached }
  const why = issue.code && Object.hasOwn(reasons, issue.code) ? [reasons[issue.code]] : issue.missing.length ? issue.missing : undefined
  const close = () => setForm(null), whole = offset === 0 && !page?.hasMore
  // Edit in the row menu opens the plan, or the minutes once the plan is fixed; the server's answer decides whether either may change.
  const editable = record?.canSavePlan ? 'plan' : record?.canSaveMinutes ? 'minutes' : null
  useEffect(() => {
    if (!record || !formWanted('review-edit')) return
    window.history.replaceState(window.history.state, '', window.location.pathname + window.location.search)
    if (editable) queueMicrotask(() => setForm({ kind: editable }))
  }, [record, editable])
  useFormTarget(!!record)

  // DESIGN-D4: the shared shell wrapper (layout, rail and U-12 table rules apply only inside .product-shell/.enterprise-shell).
  return <div className="product-shell enterprise-shell">
    <EnterpriseChrome session={loaded?.user ?? null} vessel={null} language={language} onLanguageChange={onLanguage} onNavigate={go} title={title} mainId="review-main"/>
    <main id="review-main" tabIndex={-1} className="risk-workspace" data-testid={screen}>
      <EnterprisePageHeader eyebrow={t.eyebrow} title={title} description={<span className="risk-gate-notice">{screen === 'management-review' ? m.noticeReview : m.noticeGovernance}</span>} actions={id && options && !form && !offline ?
        <Button onClick={() => setForm({ kind: 'create' })}>{m.newReview}</Button> : undefined}/>
      {record?.approvalState === 'POLICY_UNAVAILABLE' && <p className="risk-banner" role="note" data-state="POLICY_UNAVAILABLE">{m.approvalClosed}</p>}
      {offline && <RiskBanner issue="offline" t={t}/>}
      {pending && issue.kind === 'offline' && <Button variant="outline" disabled={locked} onClick={() => void execute(pending)}>{t.retry}</Button>}
      <RiskBanner issue={issue.kind === 'offline' ? null : issue.kind} t={t} onReload={reload} missing={why}/>
      {invalid ? <p role="alert">{x.t.invalidRoute}</p>
        : failed ? <div role="alert" className="risk-banner risk-banner-error"><p>{failed.status === 403 ? x.t.forbidden : failed.status === 0 ? t.offline : problemText(failed, t.error)}</p><Button variant="outline" onClick={reload}>{t.retry}</Button></div>
        : !loaded ? <p role="status">{t.loading}</p>
        : form?.kind === 'create' && options ? <ReviewCreate options={options} x={x} busy={locked} onCancel={close} onSave={body => command('POST', '', body)}/>
        : form && form.kind !== 'create' && record ? <section className="risk-panel risk-editor" aria-label={name(record.reviewNo, record.title)}><h2>{name(record.reviewNo, record.title)}</h2>
            {form.kind === 'fact' ? <FactForm draft={form.draft} record={record} options={options} x={x} busy={locked} onCancel={close} onSave={body => command('POST', `/${record.id}/facts`, { expectedVersion: record.version, ...body })}/>
              : form.kind === 'plan' ? <PlanEditor content={record.plan?.content ?? emptyPlan()} record={record} options={options} x={x} busy={locked} onCancel={close} onSave={plan => draft({ plan })}/>
              : form.kind === 'minutes' ? <MinutesEditor content={record.minutes?.content ?? emptyMinutes()} x={x} busy={locked} onCancel={close} onSave={minutes => draft({ minutes })}/>
              : <DecisionEditor decisionKey={form.key} content={record.decisions.find(d => d.key === form.key)?.content ?? emptyDecision()} record={record} options={options} x={x} busy={locked} onCancel={close}
                  onSave={decision => draft({ decisionKey: form.key, decision })}/>}</section>
        : !id ? <ListGrid id={screen} label={title} language={language} rows={page?.items ?? []} loading={!page} rowKey={i => i.id} rowLabel={i => name(i.reviewNo, i.title)} emptyText={t.empty} searchable={whole}
            onOpen={i => go(href(i.id))} openOnClick create={options && { label: m.newReview, blocked: offline ? t.offline : null, run: () => setForm({ kind: 'create' }) }}
            columns={([{ key: 'reviewNo', header: m.reviewNo, value: i => i.reviewNo }, { key: 'title', header: t.fieldTitle, value: i => i.title }, { key: 'company', header: m.company, value: i => i.company.name },
              { key: 'kind', header: x.e.actionKind, value: i => i.kind, cell: i => word(m, 'k_', i.kind) }, { key: 'period', header: x.s.period, value: i => i.periodFrom, cell: i => <><DateTimeText value={i.periodFrom} language={language}/> – <DateTimeText value={i.periodTo} language={language}/></> },
              { key: 'state', header: patternText('status', undefined, language), value: i => i.state, cell: i => <State state={i.state} x={x}/>, filter: occurring(page?.items ?? [], i => i.state, s => stateName(s as Review['state'], x)) },
              ...(screen === 'management-review' ? [{ key: 'meetings', header: m.meetings, value: i => i.meetings, align: 'end' }] satisfies GridColumn<ReviewRow>[]
                : [{ key: 'decisions', header: m.decisions, value: i => i.decisions, align: 'end' }, { key: 'commitments', header: m.commitments, value: i => i.commitments, align: 'end' },
                  { key: 'due', header: m.earliestDue, value: i => i.earliestDue, cell: i => <DateTimeText value={i.earliestDue} language={language} empty={x.t.notSet}/> }] satisfies GridColumn<ReviewRow>[])] as GridColumn<ReviewRow>[]).map(column => ({ ...column, sortable: whole, filter: whole ? column.filter : undefined }))}
            commands={screen === 'management-review' && page?.canWrite ? [{ key: 'edit', kind: 'edit', hidden: i => !['DRAFT', 'PLANNED', 'IN_PROGRESS'].includes(i.state), run: ([i]) => go(formHref(href(i.id), 'review-edit')) },
              { key: 'cancel', kind: 'retire', selection: 'one', label: m.cancelReview, hidden: i => !['DRAFT', 'PLANNED'].includes(i.state) || i.meetings > 0, run: ([i]) => go(formHref(href(i.id), 'review-cancel')) }] : []}
            footer={whole ? undefined : <EnterpriseActions><Button variant="outline" disabled={offset === 0} onClick={() => setOffset(n => Math.max(0, n - (page?.limit ?? 0)))}>{x.c.previous}</Button>
              <Button variant="outline" disabled={!page?.hasMore} onClick={() => setOffset(n => n + (page?.limit ?? 0))}>{x.c.next}</Button></EnterpriseActions>}/>
        : <div>
            <EntityBackLink href={href()} label={presentationText('address.backToList', undefined, language)} go={go}/>
            {record && <Detail key={`${record.id}:${record.version}`} screen={screen} record={record} language={language} x={x} busy={locked} go={go} open={setForm} onStep={body => command('POST', `/${record.id}/steps`, { expectedVersion: record.version, itemKey: null, commitmentKey: null, contentHash: null, ...body })} onCancel={reason => command('POST', `/${record.id}/cancel`, { expectedVersion: record.version, reason })}/>}
          </div>}
    </main>
  </div>
}

const State = ({ state, x }: { state: Review['state']; x: ReviewCopy }) => <span className={`risk-badge risk-badge-${state === 'CANCELLED' ? 'muted' : ['APPROVED', 'FOLLOW_UP', 'CLOSED'].includes(state) ? 'recorded' : 'open'}`} data-state={state}>{stateName(state, x)}</span>
const Text = ({ status, x }: { status: string; x: ReviewCopy }) => <span className={`risk-badge risk-badge-${status === 'APPROVED' ? 'recorded' : 'open'}`} data-status={status}>{textState(status, x)}</span>
const Missing = ({ codes, x }: { codes: string[]; x: ReviewCopy }) => codes.length === 0 ? null : <><h4>{x.r.blockers}</h4><ul>{codes.map(code => <li key={code} data-missing={code}>{missingName(code, x)}</li>)}</ul></>

type DetailProps = { record: Review; x: ReviewCopy; busy: boolean; go: (href: string) => void; open: (form: Form) => void; onStep: (body: Record<string, unknown>) => void }
function Detail({ screen, language, onCancel, ...props }: DetailProps & { screen: ReviewScreen; language: Locale; onCancel: (reason: string) => void }) {
  const { record, x, busy, go } = props, { m, r: t } = x, [reason, setReason] = useState(''), other: ReviewScreen = screen === 'management-review' ? 'management-governance' : 'management-review'
  const events: Readonly<Record<string, string>> = { CREATE: m.newReview, PLAN_SAVE: m.plan, MINUTES_SAVE: m.minutes, DECISION_SAVE: m.decisions, FACT: m.meetings, FACT_CORRECTION: m.corrected, CANCEL: m.cancelReview, STEP: x.o.stepsTitle }
  return <section className="risk-panel risk-detail" aria-labelledby="review-detail-title">
    <h2 id="review-detail-title">{name(record.reviewNo, record.title)}</h2>
    <p><State state={record.state} x={x}/> {t.revision} {record.revision}{record.provenance === 'SyntheticUnverified' && <> · <SystemValue value={record.provenance}/></>}</p>
    <dl className="risk-facts"><dt>{m.company}</dt><dd>{name(record.company.code, record.company.name)}</dd><dt>{x.e.actionKind}</dt><dd>{word(m, 'k_', record.kind)}</dd>
      <dt>{x.s.periodFrom}</dt><dd><DateTimeText value={record.periodFrom} language={language}/></dd><dt>{x.s.periodTo}</dt><dd><DateTimeText value={record.periodTo} language={language}/></dd><dt>{m.cycle}</dt><dd>{record.cycleNo}</dd></dl>
    {reviewRuleKinds.map(kind => <RuleLine key={kind} kind={kind} rule={record.rules.find(r => r.kind === kind) ?? null} language={language} go={go}/>)}
    <EnterpriseActions><Button variant="outline" onClick={() => go(`/app/${other}?id=${record.id}`)}>{screenTitle(other, language)}</Button></EnterpriseActions>
    {screen === 'management-review' ? <><Plan {...props}/><Meetings {...props}/><Minutes {...props}/></> : <Decisions {...props}/>}
    {record.actions.length > 0 && <p className="risk-note">{m.closeHint}</p>}
    <StepForm label={name(record.reviewNo, record.title)} actions={record.actions} x={x} busy={busy} onSend={body => props.onStep({ target: 'REVIEW', ...body })}/>
    {screen === 'management-review' && record.canCancel && <div className="risk-decision" id="review-cancel"><RiskReason value={reason} onChange={setReason} t={t}/>
      <EnterpriseActions><Button variant="outline" disabled={busy || !reasonValid(reason)} onClick={() => onCancel(reason.trim())}>{m.cancelReview}</Button></EnterpriseActions></div>}
    {record.steps.length > 0 && <section aria-labelledby="review-steps"><h3 id="review-steps">{x.o.stepsTitle}</h3><ol>{record.steps.map(s => <li key={s.revision} data-step={s.action}>{m.cycle} {s.cycleNo} · {s.target === 'PLAN' ? m.plan : s.target === 'MINUTES' ? m.minutes : s.target === 'REVIEW' ? name(record.reviewNo, null) : name(s.itemKey, s.commitmentKey || null)}
      {' '}· {actionName(s.action, x)}{s.outcome && <>: <strong>{outcomeName(s.outcome, x)}</strong></>} · {personName(s.actorId, record.people, x)} · {utc(s.recordedAt)}<br/><bdi>{s.reason}</bdi>{s.evidence && <><br/>{x.o.evidence}: <bdi>{s.evidence}</bdi></>}</li>)}</ol></section>}
    <details><summary>{t.revisions}</summary><ul>{record.history.map(e => <li key={e.revision}>{e.revision} · {events[e.reasonCode] ?? e.reasonCode} · {stateName(e.state, x)} · {personName(e.actorId, record.people, x)} · {utc(e.savedAt)}{e.reason && <> · {e.reason}</>}</li>)}</ul></details>
  </section>
}

function Plan({ record, x, busy, go, open, onStep }: DetailProps) {
  const { m, r: t } = x, plan = record.plan, who = (id: string | null) => id === null ? x.t.notSet : personName(id, record.people, x)
  return <section aria-labelledby="review-plan"><h3 id="review-plan">{m.plan}</h3>
    {!plan ? <p role="status">{t.empty}</p> : <>
      <dl className="risk-facts"><dt>{m.meetingFrom}</dt><dd>{utc(plan.content.meetingFrom) ?? x.t.notSet}</dd><dt>{m.meetingTo}</dt><dd>{utc(plan.content.meetingTo) ?? x.t.notSet}</dd><dt>{m.chair}</dt><dd>{who(plan.content.chairId)}</dd>
        <dt>{m.participants}</dt><dd>{plan.content.participantIds.length ? <ul>{plan.content.participantIds.map(p => <li key={p}>{who(p)}</li>)}</ul> : x.t.notSet}</dd></dl>
      <h4>{m.agenda}</h4>
      {!plan.content.agenda.length ? <p role="status">{t.empty}</p> : <ol>{plan.content.agenda.map(a => <li key={a.key}><strong>{name(a.key, a.title)}</strong>
        <dl className="risk-facts"><dt>{x.e.owner}</dt><dd>{who(a.ownerId)}</dd><dt>{m.expectedOutput}</dt><dd>{a.expectedOutput ?? x.t.notSet}</dd>
          {a.inputs.length > 0 && <><dt>{m.inputs}</dt><dd><ul>{record.inputs.filter(i => a.inputs.some(l => l.kind === i.kind && l.id === i.id)).map(i => <li key={i.kind + i.id}>{x.input[i.kind]} · <Button variant="link" onClick={() => go(i.href)}>{name(i.label, i.title)}</Button></li>)}</ul></dd></>}</dl></li>)}</ol>}
      {!plan.inputsComplete && <p className="risk-banner" role="status" data-state="INPUTS_HIDDEN">{m.inputsHidden}</p>}
      <p className="risk-note"><Text status={plan.status} x={x}/> {t.revision} {plan.revision} · {who(plan.actorId)} · {utc(plan.savedAt)}</p>
      <Missing codes={plan.missing} x={x}/>
      <StepForm label={m.plan} actions={plan.actions} x={x} busy={busy} onSend={body => onStep({ target: 'PLAN', contentHash: plan.hash, ...body })}/></>}
    <AboutNote><p>{m.noSafety}</p></AboutNote>
    {record.canSavePlan && <EnterpriseActions><Button variant="outline" disabled={busy} onClick={() => open({ kind: 'plan' })}>{t.edit}: {m.plan}</Button></EnterpriseActions>}
  </section>
}

function Meetings({ record, x, busy, open }: DetailProps) {
  const { m, r: t } = x, start = (kind: ReviewFact['kind'], sessionId: string, corrects: ReviewFact | null = null) => open({ kind: 'fact', draft: { kind, sessionId, corrects } }), last = record.facts.filter(f => f.kind === 'SESSION_START').at(-1)?.sessionId
  return <section aria-labelledby="review-meetings"><h3 id="review-meetings">{m.meetings}</h3>
    {!record.facts.length ? <p role="status">{t.empty}</p> : <ul>{record.facts.map(f => <li key={f.id} data-fact={f.kind} data-current={f.current}>
      <strong>{word(m, 'fk_', f.kind)}</strong>{f.disposition && <> · {word(m, 'fd_', f.disposition)}</>}{(f.personId || f.personName) && <> · {f.personName ?? personName(f.personId!, record.people, x)}</>} · {utc(f.occurredAt) ?? m.timeUnknown}
      {f.agendaKey && <> · {agendaName(f.agendaKey, record)}</>}{f.text && <><br/>{f.text}</>}{f.correctionReason && <><br/>{m.correct}: {f.correctionReason}</>}{!f.current && <> · <em>{m.corrected}</em></>}
      <br/><small>{personName(f.actorId, record.people, x)} · {utc(f.recordedAt)}</small>
      {f.current && (f.kind === 'ATTENDANCE' ? record.canRecordAttendance : record.canRecordFact) && <> <Button variant="outline" size="sm" disabled={busy} onClick={() => start(f.kind, f.sessionId, f)}>{m.correct}</Button></>}</li>)}</ul>}
    {record.attendanceState === 'ACCESS_REQUIRED' && <p className="risk-banner" role="status" data-state="ACCESS_REQUIRED">{m.attendanceHidden}</p>}
    <EnterpriseActions>{record.canStartSession && <Button variant="outline" disabled={busy} onClick={() => start('SESSION_START', crypto.randomUUID())}>{m.startMeeting}</Button>}
      {record.canRecordAttendance && last && <Button variant="outline" disabled={busy} onClick={() => start('ATTENDANCE', last)}>{m.addAttendance}</Button>}
      {record.canRecordFact && last && <Button variant="outline" disabled={busy} onClick={() => start('GENERAL', last)}>{m.addNote}</Button>}
      {record.canRecordFact && record.openSessionId && <Button variant="outline" disabled={busy} onClick={() => start('SESSION_FINISH', record.openSessionId!)}>{m.finishMeeting}</Button>}</EnterpriseActions>
  </section>
}

function Minutes({ record, x, busy, open, onStep }: DetailProps) {
  const { m, r: t } = x, minutes = record.minutes
  return <section aria-labelledby="review-minutes"><h3 id="review-minutes">{m.minutes}</h3>
    {!minutes ? <p role="status">{t.empty}</p> : <>
      <dl className="risk-facts"><dt>{m.conclusion}</dt><dd>{minutes.content.conclusion ? word(m, 'cl_', minutes.content.conclusion) : x.t.notSet}</dd><dt>{m.summary}</dt><dd>{minutes.content.summary ?? x.t.notSet}</dd>
        <dt>{m.limitations}</dt><dd>{minutes.content.limitations ?? x.t.notSet}</dd><dt>{m.noDecisionReason}</dt><dd>{minutes.content.noDecisionReason ?? x.t.notSet}</dd></dl>
      <p className="risk-note"><Text status={minutes.status} x={x}/> {t.revision} {minutes.revision} · {personName(minutes.actorId, record.people, x)} · {utc(minutes.savedAt)}</p>
      <Missing codes={minutes.missing} x={x}/>
      <StepForm label={m.minutes} actions={minutes.actions} x={x} busy={busy} onSend={body => onStep({ target: 'MINUTES', contentHash: minutes.hash, ...body })}/></>}
    {record.canSaveMinutes ? <EnterpriseActions><Button variant="outline" disabled={busy} onClick={() => open({ kind: 'minutes' })}>{t.edit}: {m.minutes}</Button></EnterpriseActions>
      : !minutes && ['DRAFT', 'PLANNED', 'IN_PROGRESS'].includes(record.state) && <p className="risk-note">{missingName('finished_session', x)}</p>}
  </section>
}

function Decisions({ record, x, busy, open, onStep }: DetailProps) {
  const { m, r: t } = x, who = (id: string | null) => id === null ? x.t.notSet : personName(id, record.people, x)
  return <section aria-labelledby="review-decisions"><h3 id="review-decisions">{m.decisions}</h3>
    {!record.decisions.length ? <p role="status">{t.empty}</p> : record.decisions.map(d => <article key={d.key} className="risk-rating" aria-label={d.key}>
      <h4>{d.key} · {d.content.kind ? word(m, 'dk_', d.content.kind) : x.t.notSet} {d.status === 'APPROVED' ? <Text status={d.status} x={x}/> : <><span className="risk-badge risk-badge-open" data-state="PROPOSAL">{m.proposal}</span> <Text status={d.status} x={x}/></>}</h4>
      <dl className="risk-facts"><dt>{m.agendaItem}</dt><dd>{d.content.agendaKey ? agendaName(d.content.agendaKey, record) : x.t.notSet}</dd><dt>{m.statement}</dt><dd>{d.content.statement ?? x.t.notSet}</dd></dl>
      {d.content.commitments.length > 0 && <><h5>{m.commitments}</h5><ul>{d.content.commitments.map(s => <li key={s.key}><strong>{s.key}</strong> · {s.category ? word(m, 'cat_', s.category) : x.t.notSet}
        <dl className="risk-facts"><dt>{m.deliverable}</dt><dd>{s.deliverable ?? x.t.notSet}</dd><dt>{x.e.owner}</dt><dd>{who(s.ownerId)}</dd><dt>{x.e.due}</dt><dd><DateTimeText value={s.dueDate} language={x.language} empty={x.t.notSet}/></dd><dt>{m.criterion}</dt><dd>{s.criterion ?? x.t.notSet}</dd>
          <dt>{m.evaluator}</dt><dd>{who(s.evaluatorId)}</dd><dt>{m.effectFrom}</dt><dd><DateTimeText value={s.effectiveFrom} language={x.language} empty={x.t.notSet}/></dd><dt>{m.effectTo}</dt><dd><DateTimeText value={s.effectiveTo} language={x.language} empty={x.t.notSet}/></dd></dl></li>)}</ul></>}
      <p className="risk-note">{t.revision} {d.revision} · {who(d.actorId)} · {utc(d.savedAt)}</p>
      <Missing codes={d.missing} x={x}/>
      <StepForm label={d.key} actions={d.actions} x={x} busy={busy} onSend={body => onStep({ target: 'DECISION', itemKey: d.key, contentHash: d.hash, ...body })}/>
      {record.canSaveDecision && <EnterpriseActions><Button variant="outline" disabled={busy} onClick={() => open({ kind: 'decision', key: d.key })}>{t.edit}: {d.key}</Button></EnterpriseActions>}</article>)}
    {record.canSaveDecision && <EnterpriseActions><Button disabled={busy} onClick={() => open({ kind: 'decision', key: nextKey('D', record.decisions.map(d => d.key)) })}>{m.newDecision}</Button></EnterpriseActions>}
    {record.commitments.length > 0 && <section aria-labelledby="review-follow-up"><h3 id="review-follow-up">{m.st_FOLLOW_UP}</h3>{record.commitments.map(c => <article key={c.decisionKey + c.spec.key} className="risk-rating" aria-label={`${c.decisionKey} · ${c.spec.key}`} data-commitment={c.state}>
      <h4>{c.decisionKey} · {c.spec.key} <span className={`risk-badge risk-badge-${['VERIFIED_EFFECTIVE', 'CLOSED'].includes(c.state) ? 'recorded' : 'open'}`}>{commitmentState(c.state, x)}</span></h4>
      <dl className="risk-facts"><dt>{m.deliverable}</dt><dd>{c.spec.deliverable ?? x.t.notSet}</dd><dt>{x.e.owner}</dt><dd>{who(c.spec.ownerId)}</dd><dt>{x.e.due}</dt><dd><DateTimeText value={c.spec.dueDate} language={x.language} empty={x.t.notSet}/></dd><dt>{m.evaluator}</dt><dd>{who(c.spec.evaluatorId)}</dd></dl>
      {c.state === 'EFFECTIVENESS_PENDING' && c.spec.effectiveTo && <p className="risk-note">{fill(m.evaluateAfter, { date: formatDay(c.spec.effectiveTo, { locale: x.language }) })}</p>}
      <StepForm label={`${c.decisionKey} · ${c.spec.key}`} actions={c.actions} x={x} busy={busy} onSend={body => onStep({ target: 'COMMITMENT', itemKey: c.decisionKey, commitmentKey: c.spec.key, ...body })}/></article>)}</section>}
  </section>
}
