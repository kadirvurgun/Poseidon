import { useCallback, useEffect, useState } from 'react'
import { BackButton } from '../components/BackLink'
import { localizedCopy, localizedText } from '../i18n/messages'
import { useAppLanguage, type Locale as AppLocale } from '../i18n'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { EnterpriseChrome } from './EnterpriseChrome'
import { EnterpriseActions, EnterpriseField, EnterprisePageHeader, RefreshButton } from './EnterprisePatterns'
import { DecisionForm, RequiredMark, openField, useDecisionForm } from './decision-form'
import { leaveThen } from './leave-guard'
import { ApiError, session as readSession, type Session } from './api'
import { isGuid } from './identifiers'
import type { Command } from './tug-readiness-api'
import { CommandNotice, GateBadge, pilotCopy, pilotWord, useOnline, usePilotCommand, type PilotCopy } from './UatWorkspace'
import { areas, feedbackCategories, feedbackRoles, issueCategories, issueSeverities, measurementPhases, pilotProgramApi, sentiments, weeks,
  type CloseOutcome, type Issue, type Link, type ProgramDecision, type ProgramList, type ProgramView, type WeekView } from './pilot-program-api'
import { DateTimeText } from '../components/DateTimeText'
import { SystemValue } from '../components/CodeLabel'
import { TechnicalDetails } from '../components/TechnicalDetails'
import { problemText } from './request-problem'
import { presentTitle } from '../lib/synthetic-text'
import { navigateTo } from './app-navigation';

// Pilot program kit (DEV-076/077/078/079 weeks, DEV-095 dual-mode proof, DEV-096/121 value readout). The page records
// human pilot evidence only: an item turns "linked and verified" solely from a server-verified link to a real record,
// UNKNOWN values stay UNKNOWN (never 0, never green), and only the appointed Product Owner closes weeks or decides.
export const programCopy = localizedCopy('PilotProgram_tsx_copy')
type ProgramCopy = (typeof programCopy)[AppLocale]
const word = (t: ProgramCopy, key: string) => (t as Record<string, string>)[key] ?? key
type Run = (c: Command) => Promise<void>
type Ctx = { t: ProgramCopy; n: PilotCopy; disabled: boolean; run: Run }

export function readProgramRoute(href: string): { id: string | null; invalid: boolean } {
  const url = new URL(href, 'http://local'), m = /^\/app\/pilot-program(?:\/([^/]+))?\/?$/.exec(url.pathname)
  if (!m || url.search) return { id: null, invalid: true }
  return m[1] === undefined ? { id: null, invalid: false } : { id: m[1], invalid: !isGuid(m[1]) }
}

export function PilotProgramWorkspace() {
  const [lang, setLanguage] = useAppLanguage(), t = programCopy[lang], n = pilotCopy[lang]
  const title = localizedText(lang, 'pairs.m_5b1e7c9d3a2f4e62')
  const [route, setRoute] = useState(() => readProgramRoute(window.location.href))
  const [user, setUser] = useState<Session | null>(null), [reload, setReload] = useState(0)
  const [loading, setLoading] = useState(true), [error, setError] = useState<ApiError | null>(null)
  const [list, setList] = useState<ProgramList | null>(null), [view, setView] = useState<ProgramView | null>(null)
  const offline = useOnline()
  const refresh = useCallback(() => setReload(x => x + 1), [])
  const cmd = usePilotCommand(user, offline, refresh)
  useEffect(() => {
    const pop = () => { setRoute(readProgramRoute(window.location.href)); refresh() }
    addEventListener('popstate', pop); return () => removeEventListener('popstate', pop)
  }, [refresh])
  const move = useCallback((href: string) => {
    if (cmd.retained || cmd.busy) return
    if (!/^\/app\/pilot-program(?:\/|$)/.test(href)) { navigateTo(href); return }
    // DESIGN-07: a move inside the page asks before unsaved entries of a form are left.
    leaveThen(() => { history.pushState(null, '', href); setRoute(readProgramRoute(window.location.href)); cmd.clear(); refresh() })
  }, [cmd, refresh])
  useEffect(() => {
    const c = new AbortController()
    ;(async () => {
      await Promise.resolve()
      if (c.signal.aborted) return
      setLoading(true); setError(null); setList(null); setView(null)
      if (route.invalid) throw new ApiError(400, 'invalid_route')
      setUser(await readSession(c.signal))
      if (route.id) setView(await pilotProgramApi.read(route.id, c.signal))
      else setList(await pilotProgramApi.list(c.signal))
    })().then(() => { if (!c.signal.aborted) setLoading(false) })
      .catch(e => { if (c.signal.aborted) return; setError(e instanceof ApiError ? e : new ApiError(0, 'network')); setLoading(false) })
    return () => c.abort()
  }, [route, reload])
  const disabled = cmd.busy || offline || !!cmd.retained && cmd.notice !== 'uncertain'
  const ctx: Ctx = { t, n, disabled, run: cmd.run }
  return <div className="product-shell enterprise-shell pilot-program-workspace">
    <EnterpriseChrome session={user} language={lang} onLanguageChange={setLanguage} onNavigate={move} title={title} mainId="pilot-program-main"/>
    <main id="pilot-program-main" tabIndex={-1} aria-busy={loading || cmd.busy} data-testid="pilot-program">
      {route.id && <BackButton disabled={cmd.busy} onClick={() => move('/app/pilot-program')}/>}
      <EnterprisePageHeader eyebrow={t.eyebrow} title={title} description={<span>{t.boundary}</span>}
        actions={<EnterpriseActions>
          <RefreshButton disabled={offline || cmd.busy} onClick={() => leaveThen(refresh)} label={n.refresh}/></EnterpriseActions>}/>
      {offline && <p role="alert" data-state="offline">{n.offline}</p>}
      <CommandNotice t={n} {...cmd} offline={offline} reload={refresh}/>
      {loading && <p role="status">{n.loading}</p>}
      {!loading && error && <div role="alert" data-state={error.status === 403 ? 'forbidden' : 'error'}>
        <p>{error.code === 'invalid_route' ? n.invalidRoute : error.status === 403 ? n.forbidden : error.status === 404 ? n.notFound : error.status === 0 ? n.offline : problemText(error, n.error)}</p>
        {error.code !== 'invalid_route' && <Button type="button" variant="outline" onClick={refresh}>{n.retry}</Button>}</div>}
      {!loading && !error && list && <Programs ctx={ctx} list={list} open={id => move(`/app/pilot-program/${id}`)}/>}
      {!loading && !error && view && <Program ctx={ctx} view={view}/>}
    </main>
  </div>
}

function Programs({ ctx, list, open }: { ctx: Ctx; list: ProgramList; open: (id: string) => void }) {
  const { t, n } = ctx
  return <>
    <section aria-label={t.programs}>
      <h2>{t.programs}</h2>
      {list.programs.length === 0 ? <p data-state="empty">{t.noPrograms}</p> :
        <ul>{list.programs.map(p => <li key={p.id} data-program={p.id}>
          <Button type="button" variant="link" onClick={() => open(p.id)}>{presentTitle(p.name)}</Button> · <DateTimeText value={p.startDate}/> · <SystemValue value={p.timeZone}/>
          {p.provenance === 'SyntheticUnverified' && <> · <Badge tone="warning">{n.synthetic}</Badge></>}</li>)}</ul>}
    </section>
    {list.canCreate && <CreateForm ctx={ctx} list={list}/>}
  </>
}

// DESIGN-07: every form of this page stands on the shared form layout; a press with open points names them and sends nothing.
function CreateForm({ ctx, list }: { ctx: Ctx; list: ProgramList }) {
  const { t, n, disabled, run } = ctx
  const [name, setName] = useState(''), [ship, setShip] = useState(''), [tug, setTug] = useState(''), [start, setStart] = useState(''), [zone, setZone] = useState('UTC')
  const form = useDecisionForm({ name, ship, tug, start, zone }, [name.trim().length < 3 && openField('pp-name', t.name, name.trim() ? 3 : 'required'), !ship && openField('pp-ship', t.shipVessel),
    !/^\d{4}-\d{2}-\d{2}$/.test(start) && openField('pp-start', t.startDate), !zone.trim() && openField('pp-zone', t.timeZone)])
  return <DecisionForm label={t.create} title={t.create} form={form} onSubmit={() => { if (!disabled) void run(pilotProgramApi.create(name.trim(), ship, tug || null, start, zone.trim())) }}
    submit={<Button type="submit" disabled={disabled}>{n.record}</Button>}>
    <EnterpriseField required label={t.name} htmlFor="pp-name"><input {...form.input('pp-name')} minLength={3} maxLength={120} value={name} onChange={e => setName(e.target.value)}/>{form.error('pp-name')}</EnterpriseField>
    <EnterpriseField required label={t.shipVessel} htmlFor="pp-ship"><select {...form.input('pp-ship')} value={ship} onChange={e => setShip(e.target.value)}><option value="">—</option>
      {list.vessels.filter(v => v.kind === 'SHIP').map(v => <option key={v.id} value={v.id}>{v.code} · {v.name}</option>)}</select>{form.error('pp-ship')}</EnterpriseField>
    <EnterpriseField label={t.tugVessel} htmlFor="pp-tug"><select id="pp-tug" value={tug} onChange={e => setTug(e.target.value)}><option value="">—</option>
      {list.vessels.filter(v => v.kind === 'TUG').map(v => <option key={v.id} value={v.id}>{v.code} · {v.name}</option>)}</select></EnterpriseField>
    <EnterpriseField size="short" rowStart required label={t.startDate} htmlFor="pp-start"><input {...form.input('pp-start')} type="date" value={start} onChange={e => setStart(e.target.value)}/>{form.error('pp-start')}</EnterpriseField>
    <EnterpriseField required label={t.timeZone} htmlFor="pp-zone"><input {...form.input('pp-zone')} maxLength={64} value={zone} onChange={e => setZone(e.target.value)}/>{form.error('pp-zone')}</EnterpriseField>
  </DecisionForm>
}

function Program({ ctx, view }: { ctx: Ctx; view: ProgramView }) {
  const { t, n } = ctx
  const synthetic = view.program.provenance === 'SyntheticUnverified'
  return <>
    <section aria-label={view.program.name}>
      <h2>{presentTitle(view.program.name)}</h2>
      <p>{t.startDate}: <DateTimeText value={view.program.startDate}/> · <SystemValue value={view.program.timeZone}/> · <DateTimeText value={view.assessedAt}/></p>
      {synthetic && <p role="note" data-state="synthetic"><Badge tone="warning">{n.synthetic}</Badge> {t.syntheticProgram}</p>}
      {!view.canDecide && !synthetic && <p data-state="not-appointed">{t.notAppointedProgram}</p>}
    </section>
    {view.weeks.map(w => <Week key={w.definition.week + w.outcome.hash} ctx={ctx} view={view} week={w}/>)}
    <Issues ctx={ctx} view={view}/>
    <FeedbackSection ctx={ctx} view={view}/>
    <ReadoutSection ctx={ctx} view={view}/>
    <DecisionSection ctx={ctx} view={view}/>
  </>
}

function Week({ ctx, view, week }: { ctx: Ctx; view: ProgramView; week: WeekView }) {
  const { t, n } = ctx, o = week.outcome
  return <section aria-label={t.week + ' ' + week.definition.week} data-week={week.definition.week} data-phase={o.phase}>
    <h2>{t.week} {week.definition.number} · <DateTimeText value={week.startDate}/> → <DateTimeText value={week.endDateExclusive}/></h2>
    <p><Badge tone="neutral">{word(t, 'phase_' + o.phase)}</Badge> <Badge tone={o.recommendation === 'READY_FOR_HUMAN_CLOSE' ? 'info' : 'warning'} data-recommendation={o.recommendation}>
      {word(t, 'rec_' + o.recommendation)}</Badge></p>
    <TechnicalDetails>{week.definition.requirements.join(', ')} · <code>{week.definition.locator}</code>
      <ul>{week.definition.items.map(item => <li key={item.code}>{item.code}: <code>{item.locator}</code></li>)}</ul></TechnicalDetails>
    {o.overdueP0 > 0 && <p role="alert" data-state="p0-overdue">{word(t, 'timing_OVERDUE')}: {o.overdueP0}</p>}
    <table><thead><tr><th scope="col">{t.item}</th><th scope="col">{t.criterion}</th><th scope="col">{t.area}</th><th scope="col">{n.state}</th><th scope="col">{t.links}</th></tr></thead>
      <tbody>{week.definition.items.map(item => {
        const state = o.items.find(i => i.code === item.code)!
        const links = week.links.filter(l => l.itemCode === item.code)
        return <tr key={item.code} data-item={item.code} data-item-state={state.state}>
          <td><SystemValue value={item.code}/></td><td><q>{item.criterion}</q>
            {item.requiresCompletion && <p data-requires="completion">{t.completionRequired}</p>}
            {item.requiresAuditTrace && <p data-requires="audit-trace">{t.auditTraceMeaning}</p>}</td><td>{word(t, 'area_' + item.area)}</td>
          <td><Badge tone={state.state === 'SATISFIED' ? 'info' : state.state === 'LINK_INVALID' ? 'danger' : 'warning'}>{word(t, 'item_' + state.state)}</Badge>
            {state.reasons.length > 0 && <ul>{state.reasons.map(r => <li key={r}><SystemValue value={r}/></li>)}</ul>}</td>
          <td>{links.length === 0 ? <span data-state="empty">{t.noLinks}</span> :
            <ul>{links.map(l => <LinkRow key={l.id} ctx={ctx} programId={view.program.id} link={l} canWithdraw={view.canRecord}/>)}</ul>}</td></tr>
      })}</tbody></table>
    {view.canRecord && <LinkForm ctx={ctx} programId={view.program.id} week={week}/>}
    {week.closes.length > 0 && <><h3>{t.closes}</h3><ul>{week.closes.map(c => <li key={c.id} data-close={c.outcome} data-validity={c.validity}>
      #{c.sequence} · {word(t, 'outcome_' + c.outcome)} · <Badge tone={c.validity === 'STALE' ? 'warning' : 'neutral'}>{pilotWord(n, 'validity_' + c.validity)}</Badge> · {c.rationale}</li>)}</ul></>}
    {view.canDecide && week.closeDutyConflicts.length > 0 && <p role="status" data-state="duty-conflict">{t.closeDutyConflict}{' '}
      {week.closeDutyConflicts.map(c => word(t, 'duty_' + c)).join(', ')}</p>}
    {view.canDecide && o.phase !== 'NOT_STARTED' && week.closeDutyConflicts.length === 0 && <CloseForm key={o.hash + week.closeSequence} ctx={ctx} view={view} week={week}/>}
  </section>
}

function LinkRow({ ctx, programId, link, canWithdraw }: { ctx: Ctx; programId: string; link: Link; canWithdraw: boolean }) {
  const { t } = ctx
  return <li data-link={link.id} data-validity={link.validity}>
    <SystemValue value={link.recordType}/> <SystemValue value={link.recordId}/> · <Badge tone={link.validity === 'VALID' ? 'info' : 'danger'}>{word(t, 'link_' + link.validity)}</Badge>
    {link.refusal && <> · <SystemValue value={link.refusal}/></>}{link.auditTracedAtLink && <> · {t.auditTraced}</>}
    {canWithdraw && <WithdrawForm ctx={ctx} programId={programId} link={link}/>}
  </li>
}

function WithdrawForm({ ctx, programId, link }: { ctx: Ctx; programId: string; link: Link }) {
  const { t, disabled, run } = ctx
  const [reason, setReason] = useState(''), id = 'pp-withdraw-' + link.id
  const form = useDecisionForm({ reason }, [reason.trim().length < 10 && openField(id, t.withdrawReason, reason.trim() ? 10 : 'required')])
  return <DecisionForm label={t.withdraw + ' ' + link.id} form={form} onSubmit={() => { if (!disabled) void run(pilotProgramApi.withdraw(programId, link, reason.trim())) }}
    submit={<Button type="submit" variant="outline" disabled={disabled}>{t.withdraw}</Button>}>
    <EnterpriseField required label={t.withdrawReason} htmlFor={id}><input {...form.input(id)} minLength={10} maxLength={500} value={reason} onChange={e => setReason(e.target.value)}/>{form.error(id)}</EnterpriseField>
  </DecisionForm>
}

function LinkForm({ ctx, programId, week }: { ctx: Ctx; programId: string; week: WeekView }) {
  const { t, n, disabled, run } = ctx
  const [item, setItem] = useState(''), [type, setType] = useState(''), [record, setRecord] = useState(''), [note, setNote] = useState('')
  const types = week.definition.items.find(i => i.code === item)?.recordTypes ?? [], id = 'pp-link-' + week.definition.week
  const form = useDecisionForm({ item, type, record, note }, [!item && openField(id + '-item', t.item), !types.includes(type) && openField(id + '-type', t.recordType),
    !isGuid(record.trim()) && openField(id + '-record', t.recordId, record.trim() ? 'invalid' : 'required')])
  return <DecisionForm label={t.linkRecord + ' ' + week.definition.week} title={t.linkRecord} form={form}
    onSubmit={() => { if (!disabled) void run(pilotProgramApi.link(programId, item, type, record.trim(), note.trim() || null)) }}
    submit={<Button type="submit" disabled={disabled}>{t.linkRecord}</Button>}>
    <EnterpriseField size="short" required label={t.item} htmlFor={id + '-item'}><select {...form.input(id + '-item')} value={item} onChange={e => { setItem(e.target.value); setType('') }}><option value="">—</option>
      {week.definition.items.map(i => <option key={i.code} value={i.code}>{i.code}</option>)}</select>{form.error(id + '-item')}</EnterpriseField>
    <EnterpriseField required label={t.recordType} htmlFor={id + '-type'}><select {...form.input(id + '-type')} value={type} onChange={e => setType(e.target.value)}><option value="">—</option>{types.map(x => <option key={x} value={x}>{x}</option>)}</select>{form.error(id + '-type')}</EnterpriseField>
    <EnterpriseField required label={t.recordId} htmlFor={id + '-record'}><input {...form.input(id + '-record')} value={record} onChange={e => setRecord(e.target.value)}/>{form.error(id + '-record')}</EnterpriseField>
    <EnterpriseField label={n.note} htmlFor={id + '-note'}><input id={id + '-note'} maxLength={500} value={note} onChange={e => setNote(e.target.value)}/></EnterpriseField>
  </DecisionForm>
}

const closeOutcomes = ['NOT_ACCEPTED', 'ACCEPTED'] as const
// The week close is a human decision of the appointed Product Owner: no outcome is preselected; ACCEPTED stays closed unless allowed.
function CloseForm({ ctx, view, week }: { ctx: Ctx; view: ProgramView; week: WeekView }) {
  const { t, n, disabled, run } = ctx
  const [outcome, setOutcome] = useState<CloseOutcome | ''>(''), [rationale, setRationale] = useState('')
  const [authority, setAuthority] = useState(view.authorities.length === 1 ? view.authorities[0].id : '')
  const id = 'pp-close-' + week.definition.week, first = closeOutcomes.find(o => week.allowedOutcomes.includes(o)) ?? 'NOT_ACCEPTED'
  const form = useDecisionForm({ outcome, rationale, authority }, [!(outcome && week.allowedOutcomes.includes(outcome)) && openField(`${id}-${first}`, t.closeWeek),
    !authority && openField(id + '-authority', n.authority), rationale.trim().length < 10 && openField(id + '-rationale', n.rationale, rationale.trim() ? 10 : 'required')])
  return <DecisionForm label={t.closeWeek + ' ' + week.definition.week} title={t.closeWeek} form={form}
    onSubmit={() => { if (outcome && !disabled) void run(pilotProgramApi.close(view.program.id, week, outcome, rationale.trim(), authority)) }}
    submit={<Button type="submit" disabled={disabled}>{n.record}</Button>}>
    <fieldset className="form-choices"><legend>{t.closeWeek}<RequiredMark/></legend>
      {closeOutcomes.map(o => <label key={o}><input type="radio" id={`${id}-${o}`} name={id} value={o} checked={outcome === o} aria-invalid={o === first && !!form.of(`${id}-${first}`) || undefined}
        disabled={!week.allowedOutcomes.includes(o)} onChange={() => setOutcome(o)}/>{word(t, 'outcome_' + o)}</label>)}{form.error(`${id}-${first}`)}</fieldset>
    {!week.allowedOutcomes.includes('ACCEPTED') && <p>{t.closeHint}</p>}
    <EnterpriseField required label={n.authority} htmlFor={id + '-authority'}><select {...form.input(id + '-authority')} value={authority} onChange={e => setAuthority(e.target.value)}><option value="">—</option>
      {view.authorities.map(a => <option key={a.id} value={a.id}>{n.productOwner}</option>)}</select>{form.error(id + '-authority')}</EnterpriseField>
    <EnterpriseField size="full" required label={n.rationale} htmlFor={id + '-rationale'}><textarea {...form.input(id + '-rationale')} minLength={10} maxLength={2000} value={rationale} onChange={e => setRationale(e.target.value)}/>{form.error(id + '-rationale')}</EnterpriseField>
  </DecisionForm>
}

function Issues({ ctx, view }: { ctx: Ctx; view: ProgramView }) {
  const { t } = ctx
  return <section aria-label={t.issues}>
    <h2>{t.issues}</h2>
    {view.issues.length === 0 ? <p data-state="empty">{t.noIssues}</p> :
      <ul>{view.issues.map(i => <IssueRow key={i.id + i.version} ctx={ctx} programId={view.program.id} issue={i} canTriage={view.canTriage}/>)}</ul>}
    {view.canRecord && <IssueForm ctx={ctx} view={view}/>}
  </section>
}

function IssueForm({ ctx, view }: { ctx: Ctx; view: ProgramView }) {
  const { t, n, disabled, run } = ctx
  const [w, setW] = useState('W1'), [area, setArea] = useState('SHIP'), [category, setCategory] = useState(''), [severity, setSeverity] = useState(''), [title, setTitle] = useState('')
  const form = useDecisionForm({ w, area, category, severity, title }, [!category && openField('pp-issue-category', t.category), !severity && openField('pp-issue-severity', n.severity),
    title.trim().length < 5 && openField('pp-issue-title', t.issueTitle, title.trim() ? 5 : 'required')])
  return <DecisionForm label={t.reportIssue} title={t.reportIssue} form={form} after={<p><small>{t.piiWarning}</small></p>}
    onSubmit={() => { if (!disabled) void run(pilotProgramApi.issue(view.program.id, w, area, category, severity, title.trim())) }}
    submit={<Button type="submit" disabled={disabled}>{t.reportIssue}</Button>}>
    <EnterpriseField size="short" required label={t.week} htmlFor="pp-issue-week"><select id="pp-issue-week" value={w} onChange={e => setW(e.target.value)}>{weeks.map(x => <option key={x} value={x}>{x}</option>)}</select></EnterpriseField>
    <EnterpriseField size="short" required label={t.area} htmlFor="pp-issue-area"><select id="pp-issue-area" value={area} onChange={e => setArea(e.target.value)}>{areas.map(x => <option key={x} value={x}>{word(t, 'area_' + x)}</option>)}</select></EnterpriseField>
    <EnterpriseField required label={t.category} htmlFor="pp-issue-category"><select {...form.input('pp-issue-category')} value={category} onChange={e => setCategory(e.target.value)}><option value="">—</option>{issueCategories.map(x => <option key={x} value={x}>{x}</option>)}</select>{form.error('pp-issue-category')}</EnterpriseField>
    <EnterpriseField size="short" required label={n.severity} htmlFor="pp-issue-severity"><select {...form.input('pp-issue-severity')} value={severity} onChange={e => setSeverity(e.target.value)}><option value="">—</option>{issueSeverities.map(x => <option key={x} value={x}>{x}</option>)}</select>{form.error('pp-issue-severity')}</EnterpriseField>
    <EnterpriseField size="full" required label={t.issueTitle} htmlFor="pp-issue-title"><input {...form.input('pp-issue-title')} minLength={5} maxLength={200} value={title} onChange={e => setTitle(e.target.value)}/>{form.error('pp-issue-title')}</EnterpriseField>
  </DecisionForm>
}

function IssueRow({ ctx, programId, issue, canTriage }: { ctx: Ctx; programId: string; issue: Issue; canTriage: boolean }) {
  const { t } = ctx
  const late = issue.timing === 'OVERDUE' || issue.timing === 'TRIAGED_LATE'
  return <li data-issue={issue.id} data-timing={issue.timing} data-issue-state={issue.state}>
    <Badge tone={issue.severity === 'P0' ? 'danger' : 'neutral'}>{issue.severity}</Badge> {issue.week} · <SystemValue value={issue.category}/> · {presentTitle(issue.title)} ·{' '}
    <Badge tone="neutral">{word(t, 'issue_' + issue.state)}</Badge> · <Badge tone={late ? 'danger' : 'neutral'}>{word(t, 'timing_' + issue.timing)}</Badge>
    {' '}· <DateTimeText value={issue.reportedAt}/>{issue.triagedAt && <> → <DateTimeText value={issue.triagedAt}/></>}
    {canTriage && issue.state !== 'RESOLVED' && <TriageForm ctx={ctx} programId={programId} issue={issue}/>}
  </li>
}

function TriageForm({ ctx, programId, issue }: { ctx: Ctx; programId: string; issue: Issue }) {
  const { t, n, disabled, run } = ctx
  const [note, setNote] = useState(''), open = issue.state === 'OPEN', id = 'pp-triage-' + issue.id, noteLabel = open ? t.triageNote : n.resolution
  const form = useDecisionForm({ note }, [note.trim().length < 3 && openField(id, noteLabel, note.trim() ? 3 : 'required')])
  return <DecisionForm label={(open ? t.triage : n.resolve) + ' ' + issue.id} form={form}
    onSubmit={() => { if (!disabled) void run(open ? pilotProgramApi.triage(programId, issue, note.trim()) : pilotProgramApi.resolve(programId, issue, note.trim(), null)) }}
    submit={<Button type="submit" variant="outline" disabled={disabled}>{open ? t.triage : n.resolve}</Button>}>
    <EnterpriseField required label={noteLabel} htmlFor={id}><input {...form.input(id)} minLength={3} maxLength={500} value={note} onChange={e => setNote(e.target.value)}/>{form.error(id)}</EnterpriseField>
  </DecisionForm>
}

function FeedbackSection({ ctx, view }: { ctx: Ctx; view: ProgramView }) {
  const { t } = ctx
  return <section aria-label={t.feedback}>
    <h2>{t.feedback}</h2>
    <p role="note">{t.piiWarning}</p>
    {view.feedbackRetention === 'UNCONFIGURED' && <p role="alert" data-state="retention-unconfigured">{t.retentionUnconfigured}</p>}
    {view.feedback.length === 0 ? <p data-state="empty">{t.noFeedback}</p> :
      <ul>{view.feedback.map(f => <li key={f.id} data-feedback={f.id}>{f.week} · {word(t, 'area_' + f.area)} · <SystemValue value={f.category}/> · <SystemValue value={f.role}/> ·
        {' '}<SystemValue value={f.participantPseudonym}/> · {f.summary} · {t.expires} <DateTimeText value={f.expiresAt}/></li>)}</ul>}
    {view.canRecord && view.feedbackRetention === 'CONFIGURED' && <FeedbackForm ctx={ctx} view={view}/>}
  </section>
}

function FeedbackForm({ ctx, view }: { ctx: Ctx; view: ProgramView }) {
  const { t, n, disabled, run } = ctx
  const [w, setW] = useState('W1'), [area, setArea] = useState('SHIP'), [category, setCategory] = useState(''), [sentiment, setSentiment] = useState(''), [role, setRole] = useState('')
  const [summary, setSummary] = useState(''), [pseudonym, setPseudonym] = useState('')
  const form = useDecisionForm({ w, area, category, sentiment, role, summary, pseudonym }, [!category && openField('pp-feedback-category', t.category),
    !sentiment && openField('pp-feedback-sentiment', t.sentiment), !role && openField('pp-feedback-role', n.role),
    !/^[A-Z0-9-]{3,32}$/.test(pseudonym) && openField('pp-feedback-pseudonym', n.pseudonym, pseudonym ? 'invalid' : 'required'),
    summary.trim().length < 3 && openField('pp-feedback-summary', t.summary, summary.trim() ? 3 : 'required')])
  return <DecisionForm label={t.recordFeedback} title={t.recordFeedback} form={form}
    onSubmit={() => { if (!disabled) void run(pilotProgramApi.feedback(view.program.id, w, area, category, sentiment, role, summary.trim(), pseudonym)) }}
    submit={<Button type="submit" disabled={disabled}>{t.recordFeedback}</Button>}>
    <EnterpriseField size="short" required label={t.week} htmlFor="pp-feedback-week"><select id="pp-feedback-week" value={w} onChange={e => setW(e.target.value)}>{weeks.map(x => <option key={x} value={x}>{x}</option>)}</select></EnterpriseField>
    <EnterpriseField size="short" required label={t.area} htmlFor="pp-feedback-area"><select id="pp-feedback-area" value={area} onChange={e => setArea(e.target.value)}>{areas.map(x => <option key={x} value={x}>{word(t, 'area_' + x)}</option>)}</select></EnterpriseField>
    <EnterpriseField required label={t.category} htmlFor="pp-feedback-category"><select {...form.input('pp-feedback-category')} value={category} onChange={e => setCategory(e.target.value)}><option value="">—</option>{feedbackCategories.map(x => <option key={x} value={x}>{x}</option>)}</select>{form.error('pp-feedback-category')}</EnterpriseField>
    <EnterpriseField size="short" required label={t.sentiment} htmlFor="pp-feedback-sentiment"><select {...form.input('pp-feedback-sentiment')} value={sentiment} onChange={e => setSentiment(e.target.value)}><option value="">—</option>{sentiments.map(x => <option key={x} value={x}>{x}</option>)}</select>{form.error('pp-feedback-sentiment')}</EnterpriseField>
    <EnterpriseField required label={n.role} htmlFor="pp-feedback-role"><select {...form.input('pp-feedback-role')} value={role} onChange={e => setRole(e.target.value)}><option value="">—</option>{feedbackRoles.map(x => <option key={x} value={x}>{x}</option>)}</select>{form.error('pp-feedback-role')}</EnterpriseField>
    <EnterpriseField size="short" required label={n.pseudonym} htmlFor="pp-feedback-pseudonym"><input {...form.input('pp-feedback-pseudonym')} maxLength={32} value={pseudonym} onChange={e => setPseudonym(e.target.value.toUpperCase())}/>{form.error('pp-feedback-pseudonym')}</EnterpriseField>
    <EnterpriseField size="full" required label={t.summary} htmlFor="pp-feedback-summary"><textarea {...form.input('pp-feedback-summary')} minLength={3} maxLength={500} value={summary} onChange={e => setSummary(e.target.value)}/>{form.error('pp-feedback-summary')}</EnterpriseField>
  </DecisionForm>
}

const shown = (v: number | null, unknown: string) => v === null ? unknown : String(v)

function ReadoutSection({ ctx, view }: { ctx: Ctx; view: ProgramView }) {
  const { t, n } = ctx, r = view.readout
  return <section aria-label={t.readout}>
    <h2>{t.readout}</h2>
    <table><thead><tr><th scope="col">{t.metric}</th><th scope="col">{t.mode}</th><th scope="col">{t.baseline}</th><th scope="col">{t.current}</th><th scope="col">{t.delta}</th>
      <th scope="col">{t.percentChange}</th><th scope="col">{n.state}</th><th scope="col">{t.telemetry}</th></tr></thead>
      <tbody>{r.metrics.map(m => <tr key={m.metricId} data-metric={m.metricId} data-quality={m.quality}>
        <td><SystemValue value={m.metricId}/> <small>{m.unit}</small></td><td>{pilotWord(n, 'scope_' + m.mode)}</td>
        <td>{shown(m.baseline, n.unknown)}</td><td>{shown(m.current, n.unknown)}</td><td>{shown(m.delta, n.unknown)}</td><td>{shown(m.percentChange, n.unknown)}</td>
        <td><Badge tone={m.quality === 'COMPLETE' ? 'neutral' : 'warning'}>{word(t, 'quality_' + m.quality)}</Badge> {m.quality === 'COMPLETE' && word(t, 'comparison_' + m.comparison)}
          {m.reasons.length > 0 && <ul>{m.reasons.map(x => <li key={x}><SystemValue value={x}/></li>)}</ul>}</td>
        <td>{m.telemetry === null ? '—' : m.telemetry.state === 'NOT_AUTHORIZED' ? t.telemetryHidden : <><SystemValue value={m.telemetry.state}/>{m.telemetry.value !== null && <> {m.telemetry.value} {m.telemetry.unitCode}</>}</>}</td>
      </tr>)}</tbody></table>
    <h3>{t.uatSignoff}</h3>
    <p data-uat="SHIP">{pilotWord(n, 'scope_SHIP')}: <GateBadge state={r.uatShip.state} t={n}/></p>
    <p data-uat="TUG">{pilotWord(n, 'scope_TUG')}: <GateBadge state={r.uatTug.state} t={n}/></p>
    <h3>{t.defects}</h3>
    <ul>{r.defects.map(d => <li key={d.mode} data-defects={d.mode} data-quality={d.state}>{pilotWord(n, 'scope_' + d.mode)}: {d.state === 'UNKNOWN' ? n.unknown :
      `${t.critical} ${d.critical} · ${t.high} ${d.high} · ${t.medium} ${d.medium} · ${t.low} ${d.low} · ${t.unassessed} ${d.unassessed}`}</li>)}</ul>
    {view.canRecord && <MeasurementForm ctx={ctx} view={view}/>}
  </section>
}

const day = /^\d{4}-\d{2}-\d{2}$/
// A measured value is entered by a person with its sample, period, evidence and method; an empty value stays empty (never 0).
function MeasurementForm({ ctx, view }: { ctx: Ctx; view: ProgramView }) {
  const { t, n, disabled, run } = ctx
  const [metric, setMetric] = useState(''), [phase, setPhase] = useState(''), [value, setValue] = useState(''), [sample, setSample] = useState('')
  const [from, setFrom] = useState(''), [to, setTo] = useState(''), [evidence, setEvidence] = useState(''), [method, setMethod] = useState('')
  const sequence = view.measurements.find(m => m.metricId === metric && m.phase === phase)?.sequence ?? 0
  const form = useDecisionForm({ metric, phase, value, sample, from, to, evidence, method }, [!metric && openField('pp-measure-metric', t.metric), !phase && openField('pp-measure-phase', t.phase),
    !(value.trim() !== '' && Number.isFinite(Number(value))) && openField('pp-measure-value', t.value, value.trim() ? 'invalid' : 'required'),
    !(Number.isSafeInteger(Number(sample)) && Number(sample) >= 1) && openField('pp-measure-sample', t.sampleSize, sample.trim() ? 'invalid' : 'required'),
    !day.test(from) && openField('pp-measure-from', t.periodFrom), !day.test(to) && openField('pp-measure-to', t.periodTo),
    !evidence.trim() && openField('pp-measure-evidence', n.evidenceReference),
    method.trim().length < 10 && openField('pp-measure-method', t.method, method.trim() ? 10 : 'required')])
  return <DecisionForm label={t.recordMeasurement} title={t.recordMeasurement} form={form}
    onSubmit={() => { if (!disabled) void run(pilotProgramApi.measure(view.program.id, metric, phase, Number(value), Number(sample), from, to, evidence.trim(), method.trim(), sequence)) }}
    submit={<Button type="submit" disabled={disabled}>{t.recordMeasurement}</Button>}>
    <EnterpriseField required label={t.metric} htmlFor="pp-measure-metric"><select {...form.input('pp-measure-metric')} value={metric} onChange={e => setMetric(e.target.value)}><option value="">—</option>
      {view.metricCatalog.map(m => <option key={m.id} value={m.id}>{m.id} ({m.unit})</option>)}</select>{form.error('pp-measure-metric')}</EnterpriseField>
    <EnterpriseField size="short" required label={t.phase} htmlFor="pp-measure-phase"><select {...form.input('pp-measure-phase')} value={phase} onChange={e => setPhase(e.target.value)}><option value="">—</option>
      {measurementPhases.map(x => <option key={x} value={x}>{word(t, 'measurement_' + x)}</option>)}</select>{form.error('pp-measure-phase')}</EnterpriseField>
    <EnterpriseField size="short" rowStart required label={t.value} htmlFor="pp-measure-value"><input {...form.input('pp-measure-value')} inputMode="decimal" value={value} onChange={e => setValue(e.target.value)}/>{form.error('pp-measure-value')}</EnterpriseField>
    <EnterpriseField size="short" required label={t.sampleSize} htmlFor="pp-measure-sample"><input {...form.input('pp-measure-sample')} inputMode="numeric" value={sample} onChange={e => setSample(e.target.value)}/>{form.error('pp-measure-sample')}</EnterpriseField>
    <EnterpriseField size="short" rowStart required label={t.periodFrom} htmlFor="pp-measure-from"><input {...form.input('pp-measure-from')} type="date" value={from} onChange={e => setFrom(e.target.value)}/>{form.error('pp-measure-from')}</EnterpriseField>
    <EnterpriseField size="short" required label={t.periodTo} htmlFor="pp-measure-to"><input {...form.input('pp-measure-to')} type="date" value={to} onChange={e => setTo(e.target.value)}/>{form.error('pp-measure-to')}</EnterpriseField>
    <EnterpriseField rowStart required label={n.evidenceReference} htmlFor="pp-measure-evidence"><input {...form.input('pp-measure-evidence')} maxLength={200} value={evidence} onChange={e => setEvidence(e.target.value)}/>{form.error('pp-measure-evidence')}</EnterpriseField>
    <EnterpriseField size="full" required label={t.method} htmlFor="pp-measure-method"><textarea {...form.input('pp-measure-method')} minLength={10} maxLength={500} value={method} onChange={e => setMethod(e.target.value)}/>{form.error('pp-measure-method')}</EnterpriseField>
  </DecisionForm>
}

function DecisionSection({ ctx, view }: { ctx: Ctx; view: ProgramView }) {
  const { t, n } = ctx
  return <section aria-label={t.programDecision}>
    <h2>{t.programDecision}</h2>
    <p><Badge tone={view.review.recommendation === 'FIX_RECOMMENDED' ? 'warning' : 'info'} data-recommendation={view.review.recommendation}>
      {word(t, 'recP_' + view.review.recommendation)}</Badge> <small>{n.advisory}</small></p>
    {view.review.reasons.length > 0 && <ul>{view.review.reasons.map(x => <li key={x}><SystemValue value={x}/></li>)}</ul>}
    {view.decisions.length === 0 ? <p data-state="empty">{n.noDecisions}</p> :
      <ul>{view.decisions.map(d => <li key={d.id} data-decision={d.decision} data-validity={d.validity}>#{d.sequence} · {word(t, 'decision_' + d.decision)} ·
        {' '}<Badge tone={d.validity === 'STALE' ? 'warning' : 'neutral'}>{pilotWord(n, 'validity_' + d.validity)}</Badge> · {d.rationale}</li>)}</ul>}
    {view.canDecide && view.decisionDutyConflicts.length > 0 && <p role="status" data-state="duty-conflict">{t.decisionDutyConflict}{' '}
      {view.decisionDutyConflicts.map(c => word(t, 'duty_' + c)).join(', ')}</p>}
    {view.canDecide && view.decisionDutyConflicts.length === 0 && <ProgramDecisionForm key={view.review.hash + view.decisionSequence} ctx={ctx} view={view}/>}
  </section>
}

const programDecisions = ['CONTINUE', 'FIX', 'STOP', 'EXPAND'] as const
// The program decision of the appointed Product Owner: nothing is preselected; EXPAND stays closed unless the review allows it.
function ProgramDecisionForm({ ctx, view }: { ctx: Ctx; view: ProgramView }) {
  const { t, n, disabled, run } = ctx
  const [decision, setDecision] = useState<ProgramDecision | ''>(''), [rationale, setRationale] = useState('')
  const [authority, setAuthority] = useState(view.authorities.length === 1 ? view.authorities[0].id : '')
  const first = programDecisions.find(d => view.allowedDecisions.includes(d)) ?? 'CONTINUE'
  const form = useDecisionForm({ decision, rationale, authority }, [!(decision && view.allowedDecisions.includes(decision)) && openField('pp-decision-' + first, t.decide),
    !authority && openField('pp-authority', n.authority), rationale.trim().length < 10 && openField('pp-rationale', n.rationale, rationale.trim() ? 10 : 'required')])
  return <DecisionForm label={t.decide} form={form} onSubmit={() => { if (decision && !disabled) void run(pilotProgramApi.decide(view, decision, rationale.trim(), authority)) }}
    submit={<Button type="submit" disabled={disabled}>{n.record}</Button>}>
    <fieldset className="form-choices"><legend>{t.decide}<RequiredMark/></legend>
      {programDecisions.map(d => <label key={d}><input type="radio" id={'pp-decision-' + d} name="pp-decision" value={d} checked={decision === d} aria-invalid={d === first && !!form.of('pp-decision-' + first) || undefined}
        disabled={!view.allowedDecisions.includes(d)} onChange={() => setDecision(d)}/>{word(t, 'decision_' + d)}</label>)}{form.error('pp-decision-' + first)}</fieldset>
    {!view.allowedDecisions.includes('EXPAND') && <p>{t.expandBlocked}</p>}
    <EnterpriseField required label={n.authority} htmlFor="pp-authority"><select {...form.input('pp-authority')} value={authority} onChange={e => setAuthority(e.target.value)}><option value="">—</option>
      {view.authorities.map(a => <option key={a.id} value={a.id}>{n.productOwner}</option>)}</select>{form.error('pp-authority')}</EnterpriseField>
    <EnterpriseField size="full" required label={n.rationale} htmlFor="pp-rationale"><textarea {...form.input('pp-rationale')} minLength={10} maxLength={2000} value={rationale} onChange={e => setRationale(e.target.value)}/>{form.error('pp-rationale')}</EnterpriseField>
  </DecisionForm>
}
