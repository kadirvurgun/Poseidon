import { Fragment, useCallback, useEffect, useState } from 'react'
import { useAppLanguage, type Locale } from '../i18n'
import { Button } from '../components/ui/button'
import { EnterpriseActions, EnterprisePageHeader } from './EnterprisePatterns'
import { EnterpriseChrome } from './EnterpriseChrome'
import { ApiError, session as readSession, type Session } from './api'
import { isGuid } from './identifiers'
import { definitionState, eventName } from './integration-definition-view'
import { State } from './IntegrationDefinitionWorkspace'
import { personName } from './management-review-view'
import { failureKind, freezeRiskCommand, sendRiskCommand, type RiskAttempt } from './risk-api'
import { RiskBanner, RiskReason, reasonValid, type RiskIssue } from './RiskWorkspaceParts'
import { utc } from './safety-screens-view'
import { name, word } from './technical-screens-view'
import { decodeDefinition, decodeRun, definitionPath, subjectGroups, workflowApi, type Content, type Definition, type ModuleStep, type Options, type Page, type Run, type Sample, type StepView, type Subject } from './workflow-api'
import { SimulationForm, WorkflowCreate, WorkflowEditor } from './WorkflowForms'
import { conditionText, missingText, nodeById, nodeName, refusalText, resultName, ruleText, stepName, subjectName, waitingState, wayName, workflowCopyOf, type WorkflowCopy } from './workflow-view'
import './risk-workspace.css'

// workflow-engine; 13.02 paragraph:111 and 54.03 Rev4. The decisions that the modules take today, the records that wait for them, and written
// definitions with the life draft, review by another person, new version, retirement. No control here starts, assigns or decides a record.
export type WorkflowRoute = { id: string | null; invalid: boolean }
export function readWorkflowRoute(location: { pathname: string; search: string }): WorkflowRoute {
  const params = new URLSearchParams(location.search), id = params.get('id')?.toLowerCase() ?? null
  const invalid = !/^\/app\/workflow-engine\/?$/.test(location.pathname) || [...params.keys()].some(k => k !== 'id') || params.getAll('id').length > 1 || id !== null && !isGuid(id)
  return { id: invalid ? null : id, invalid }
}
type Loaded = { user: Session; steps: StepView; page?: Page; options?: Options; record?: Definition }
type Form = 'create' | 'edit' | null
type Command = (method: 'POST' | 'PUT', suffix: string, body: unknown) => void

export function WorkflowWorkspace() {
  const [language, setLanguage] = useAppLanguage(), [route, setRoute] = useState(() => readWorkflowRoute(window.location))
  useEffect(() => { const pop = () => setRoute(readWorkflowRoute(window.location)); window.addEventListener('popstate', pop); return () => window.removeEventListener('popstate', pop) }, [])
  const navigate = useCallback((target: string) => {
    if (target !== '/app' && !target.startsWith('/app/') || /[\\\p{Cc}]/u.test(target)) return
    if (/^\/app\/workflow-engine(?:\/|$|\?)/.test(target)) { window.history.pushState(null, '', target); setRoute(readWorkflowRoute(window.location)) }
    else window.location.assign(target)
  }, [])
  return <Surface key={route.id ?? ''} route={route} language={language} onLanguage={setLanguage} go={navigate}/>
}

function Surface({ route: { id, invalid }, language, onLanguage, go }: { route: WorkflowRoute; language: Locale; onLanguage: (value: Locale) => void; go: (href: string) => void }) {
  const x = workflowCopyOf(language), { r: t, w } = x
  const [loaded, setLoaded] = useState<Loaded | null>(null), [failed, setFailed] = useState<ApiError | null>(null), [attempt, setAttempt] = useState(0), [offset, setOffset] = useState(0)
  const [form, setForm] = useState<Form>(null), [issue, setIssue] = useState<{ kind: RiskIssue; code: string | null }>({ kind: null, code: null }), [busy, setBusy] = useState(false)
  const [pending, setPending] = useState<RiskAttempt | null>(null), [offline, setOffline] = useState(() => navigator.onLine === false)
  useEffect(() => { const on = () => setOffline(false), off = () => setOffline(true); window.addEventListener('online', on); window.addEventListener('offline', off)
    return () => { window.removeEventListener('online', on); window.removeEventListener('offline', off) } }, [])
  useEffect(() => { document.title = `POSEIDON · ${x.title}` }, [x.title])
  useEffect(() => {
    if (invalid) return
    const controller = new AbortController(), signal = controller.signal
    ;(async (): Promise<Loaded> => {
      const [user, steps] = await Promise.all([readSession(signal), workflowApi.steps(signal)])
      // Definitions belong to a company; a reader of single vessels gets the steps only.
      if (!steps.canReadDefinitions) { if (id) throw new ApiError(403, 'permission_denied'); return { user, steps } }
      const [page, record] = await Promise.all([workflowApi.list(offset, signal), id ? workflowApi.read(id, signal) : undefined])
      return { user, steps, page, record, options: page.canWrite ? await workflowApi.options(signal) : undefined }
    })().then(value => { if (!signal.aborted) { setFailed(null); setLoaded(value) } })
      .catch(error => { if (!signal.aborted) setFailed(error instanceof ApiError ? error : new ApiError(0, 'network')) })
    return () => controller.abort()
  }, [id, invalid, offset, attempt])
  const reload = () => { setFailed(null); setIssue({ kind: null, code: null }); setPending(null); setForm(null); setAttempt(n => n + 1) }

  const execute = async (frozen: RiskAttempt) => {
    if (!loaded?.user.csrfToken) return
    setBusy(true); setPending(frozen); setIssue({ kind: null, code: null })
    try {
      const saved = decodeDefinition(await sendRiskCommand<unknown>(frozen, loaded.user.csrfToken, new AbortController().signal)).id
      setPending(null); setForm(null)
      // Receipt confirmed: the canonical resource identity stays in the URL and the record is read again.
      if (saved === id) setAttempt(n => n + 1); else go(`/app/workflow-engine?id=${saved}`)
    } catch (error) {
      const kind = failureKind(error)
      setIssue({ kind, code: error instanceof ApiError ? error.code : null })
      // The same key and body are kept only while the outcome is unknown (offline or transport failure).
      if (kind !== 'offline') setPending(null)
    } finally { setBusy(false) }
  }
  const command: Command = (method, suffix, body) => void execute(freezeRiskCommand(method, definitionPath + suffix, body, id ?? ''))
  const locked = busy || offline, close = () => setForm(null), why = refusalText(issue.code, x), { page, options, record } = loaded ?? {}
  return <>
    <EnterpriseChrome session={loaded?.user ?? null} vessel={null} language={language} onLanguageChange={onLanguage} onNavigate={go} title={x.title} mainId="workflow-main"/>
    <main id="workflow-main" tabIndex={-1} className="risk-workspace" data-testid="workflow-engine">
      <EnterprisePageHeader eyebrow={x.eyebrow} title={x.title} description={<span className="risk-gate-notice">{w.notice}</span>} actions={options && !form && !offline ? <Button onClick={() => setForm('create')}>{w.newDefinition}</Button> : undefined}/>
      <p className="risk-banner" role="note" data-state="NOT_RUNNING">{w.nothingRuns}</p>
      {offline && <RiskBanner issue="offline" t={t}/>}
      {pending && issue.kind === 'offline' && <Button variant="outline" disabled={locked} onClick={() => void execute(pending)}>{t.retry}</Button>}
      {why ? <div role="alert" className="risk-banner risk-banner-incomplete" data-code={issue.code}><p>{why}</p></div> : <RiskBanner issue={issue.kind === 'offline' ? null : issue.kind} t={t} onReload={reload}/>}
      {invalid ? <p role="alert">{x.t.invalidRoute}</p>
        : failed ? <div role="alert" className="risk-banner risk-banner-error"><p>{failed.status === 403 ? x.t.forbidden : failed.status === 0 ? t.offline : w.readFailed}</p><Button variant="outline" onClick={reload}>{t.retry}</Button></div>
        : !loaded ? <p role="status">{t.loading}</p>
        : form === 'create' && options ? <WorkflowCreate options={options} x={x} busy={locked} onCancel={close} onSave={body => command('POST', '', body)}/>
        : form === 'edit' && record ? <section className="risk-panel risk-editor" aria-label={record.code}><h2>{record.code} · {x.i.versionNo} {record.versionNo}</h2>
            <WorkflowEditor record={record} options={options} x={x} busy={locked} onCancel={close} onSave={content => command('PUT', `/${record.id}/draft`, { expectedVersion: record.version, content })}/></section>
        : <>
            {id && <EnterpriseActions><Button variant="outline" onClick={() => go('/app/workflow-engine')}>{w.stepsTitle}</Button></EnterpriseActions>}
            {!id && <StepsView view={loaded.steps} x={x} go={go}/>}
            {page && <div className={id ? 'risk-layout' : undefined}>
              <section className="risk-panel" aria-label={w.definitions}><h2>{w.definitions}</h2>{!page.items.length ? <p role="status">{t.empty}</p> : <ul className="risk-list">{page.items.map(v => <li key={v.id} aria-current={v.id === id ? 'true' : undefined}>
                <Button variant="link" onClick={() => go(`/app/workflow-engine?id=${v.id}`)}>{name(v.code, v.name)}</Button> <State state={v.state} x={x}/><br/><small>{subjectName(v.subjectType, x)} · {x.i.versionNo} {v.versionNo} · {v.company.code} · {w.notRunning}</small></li>)}</ul>}
                {(offset > 0 || page.hasMore) && <EnterpriseActions><Button variant="outline" disabled={offset === 0} onClick={() => setOffset(n => Math.max(0, n - page.limit))}>{x.c.previous}</Button>
                  <Button variant="outline" disabled={!page.hasMore} onClick={() => setOffset(n => n + page.limit)}>{x.c.next}</Button></EnterpriseActions>}</section>
              {record && <Detail key={`${record.id}:${record.version}`} record={record} user={loaded.user} x={x} busy={locked} command={command} onEdit={() => setForm('edit')}/>}</div>}</>}
    </main>
  </>
}

function StepsView({ view, x, go }: { view: StepView; x: WorkflowCopy; go: (href: string) => void }) {
  const { w } = x
  return <><section className="risk-panel" aria-label={w.stepsTitle}><h2>{w.stepsTitle}</h2><p className="risk-note">{w.stepsNote}</p><p><small>{utc(view.asOf)}</small></p>
      {!view.subjects.length && <p role="status">{w.noSubjects}</p>}
      {subjectGroups.filter(g => view.subjects.some(s => s.group === g)).map(g => <section key={g} aria-label={x.groups[g]}><h3>{x.groups[g]}</h3>{view.subjects.filter(s => s.group === g).map(s => <SubjectView key={s.code} subject={s} x={x} go={go}/>)}</section>)}</section>
    <section className="risk-panel" aria-label={w.settingsTitle}><h2>{w.settingsTitle}</h2><p className="risk-note">{w.settingsNote}</p><dl className="risk-facts">{view.settings.map(({ key, state, href }) => <Fragment key={key}><dt>{x.settings[key]}</dt>
      <dd data-setting={key} data-state={state}>{href ? <Button variant="link" onClick={() => go(href)}>{x.settingStates[state]}</Button> : x.settingStates[state]}</dd></Fragment>)}</dl></section></>
}

const StepList = ({ steps, x, held }: { steps: ModuleStep[]; x: WorkflowCopy; held: boolean }) =>
  <ol>{steps.map(s => <li key={s.code} data-step={s.code}><strong>{stepName(s.code, x)}</strong>{held && s.held && <> · {x.w.held}</>}<ul>{ruleText(s, x).map(line => <li key={line}><small>{line}</small></li>)}</ul></li>)}</ol>

function SubjectView({ subject: { code, href, steps, waiting }, x, go }: { subject: Subject; x: WorkflowCopy; go: (href: string) => void }) {
  const { w } = x, { total, rows } = waiting
  // A list that was not read has no number. It never reads as "nothing waits".
  const summary = total !== null ? `${w.waitingCount}: ${waiting.partial ? `${x.atLeast} ` : ''}${total}` : waiting.state === 'OWNER_SCREEN' ? w.ownerScreen : waiting.state === 'NOT_COLLECTED' ? w.notCollected : x.unavailable
  return <details data-subject={code}><summary>{subjectName(code, x)} · <span data-state={waiting.state}>{summary}</span></summary>
    <StepList steps={steps} x={x} held/>
    {rows.length > 0 && <><h4>{w.waitingTitle}</h4><ul className="risk-list">{rows.map(r => <li key={r.id}><Button variant="link" onClick={() => go(r.href)}>{name(r.reference, r.title) || r.id.slice(0, 8)}</Button> · {waitingState(r.state, x)} · {utc(r.at) ?? x.t.notSet}</li>)}</ul>
      {total !== null && total > rows.length && <p className="risk-note">{w.firstRows}</p>}</>}
    {href && <Button variant="outline" size="sm" onClick={() => go(href)}>{w.openScreen}: {subjectName(code, x)}</Button>}</details>
}

function Detail({ record: d, user, x, busy, command, onEdit }: { record: Definition; user: Session; x: WorkflowCopy; busy: boolean; command: Command; onEdit: () => void }) {
  const { i, r: t, w } = x, [reason, setReason] = useState(''), ready = !busy && reasonValid(reason), { version: expectedVersion, contentHash, content } = d
  const decide = (decision: string) => command('POST', `/${d.id}/decision`, { expectedVersion, contentHash, decision, reason: reason.trim() })
  const step = (suffix: 'revise' | 'retire') => command('POST', `/${d.id}/${suffix}`, { expectedVersion, reason: reason.trim() })
  return <section className="risk-panel risk-detail" aria-labelledby="workflow-title">
    <h2 id="workflow-title">{d.code}</h2>
    <p><State state={d.state} x={x}/> {i.versionNo} {d.versionNo}{d.provenance === 'SyntheticUnverified' && <> · <code>{d.provenance}</code></>}</p>
    <dl className="risk-facts"><dt>{w.recordType}</dt><dd>{subjectName(d.subjectType, x)}</dd><dt>{x.m.company}</dt><dd>{name(d.company.code, d.company.name)}</dd><dt>{i.approvedVersion}</dt><dd>{d.approvedVersionNo ?? x.t.notSet}</dd>
      <dt>{w.use}</dt><dd data-state={d.runtimeState}>{w.notRunning}</dd></dl>
    <h3>{w.blockersTitle}</h3><ul>{d.activationBlockers.map(code => <li key={code} data-blocker={code}>{word(w, 'ab_', code)}</li>)}</ul>
    <h3>{i.definition}</h3><ContentView content={content} record={d} x={x}/>
    <details><summary>{w.moduleSteps}</summary><p className="risk-note">{w.moduleStepNote}</p><StepList steps={d.moduleSteps} x={x} held={false}/></details>
    {d.missing.length > 0 && <><h3>{t.blockers}</h3><ul>{d.missing.map(code => <li key={code} data-missing={code}>{missingText(code, content.nodes, x)}</li>)}</ul></>}
    <EnterpriseActions>{d.canEdit && <Button variant="outline" disabled={busy} onClick={onEdit}>{t.edit}</Button>}
      {d.canSubmit && <Button disabled={busy} onClick={() => command('POST', `/${d.id}/submit`, { expectedVersion, contentHash })}>{t.submit}</Button>}</EnterpriseActions>
    {d.state === 'IN_REVIEW' && <p className="risk-note">{i.independent}</p>}
    {(d.canDecide || d.canRevise || d.canRetire) && <div className="risk-decision"><RiskReason value={reason} onChange={setReason} t={t}/><EnterpriseActions>
      {d.canDecide && <><Button disabled={!ready} onClick={() => decide('APPROVE')}>{i.approveText}</Button><Button variant="outline" disabled={!ready} onClick={() => decide('RETURN')}>{t.returnAction}</Button>
        <Button variant="outline" disabled={!ready} onClick={() => decide('REJECT')}>{t.reject}</Button></>}
      {d.canRevise && <Button variant="outline" disabled={!ready} onClick={() => step('revise')}>{i.revise}</Button>}
      {d.canRetire && <Button variant="outline" disabled={!ready} onClick={() => step('retire')}>{i.retire}</Button>}</EnterpriseActions></div>}
    {d.canSimulate && <Simulation record={d} user={user} x={x} busy={busy}/>}
    <details><summary>{t.revisions}</summary><ul>{d.history.map(e => <li key={e.revision}>{e.revision} · {i.versionNo} {e.versionNo} · {eventName(e.reasonCode, x)} · {definitionState(e.state, x)} · {personName(e.actorId, d.people, x)} · {utc(e.savedAt)}
      {e.reason && <> · {e.reason}</>}</li>)}</ul></details>
    {d.otherVersions.length > 0 && <details><summary>{i.otherVersions}</summary>{d.otherVersions.map(v => <section key={v.versionNo} aria-label={`${i.versionNo} ${v.versionNo}`}><h4>{i.versionNo} {v.versionNo} · {definitionState(v.state, x)} · {utc(v.savedAt)}</h4>
      <ContentView content={v.content} record={d} x={x}/></section>)}</details>}
  </section>
}

function ContentView({ content: c, record, x }: { content: Content; record: Definition; x: WorkflowCopy }) {
  const { w } = x, none = x.t.notSet
  return <><dl className="risk-facts"><dt>{x.i.name}</dt><dd>{c.name ?? none}</dd><dt>{w.risk}</dt><dd>{c.risk ? x.riskLevels[c.risk] : none}</dd><dt>{x.e.owner}</dt><dd>{c.ownerId ? personName(c.ownerId, record.people, x) : none}</dd><dt>{x.notes}</dt><dd>{c.notes ?? none}</dd></dl>
    <h4>{w.steps}</h4>{!c.nodes.length ? <p>{x.r.empty}</p> : <ol>{c.nodes.map(n => <li key={n.id} data-node={n.id}><strong>{nodeName(n, x)}</strong> · {n.kind !== 'APPROVAL' ? word(w, 'k_', n.kind) : n.step !== null ? `${w.moduleStep}: ${stepName(n.step, x)}` : w.k_APPROVAL}
      {n.kind === 'END' && <> · {n.result ? x.ends[n.result] : none}</>}
      {n.kind === 'APPROVAL' && n.step === null && <><br/><small>{w.people}: {n.people ?? none} · {w.voteMode}: {n.voteMode ? word(w, 'v_', n.voteMode) : none}{n.quorum !== null && ` (${n.quorum})`} · {w.named}: {n.named.map(p => personName(p, record.people, x)).join('; ') || none}</small></>}
      <ul>{c.edges.filter(e => e.from === n.id).map(e => <li key={`${e.outcome} ${e.to}`}><small>{wayName(e.outcome, x)}{e.outcome === 'IF' && <> ({x.priority}: {e.priority ?? none}; {e.condition ? conditionText(e.condition, x) : none})</>} → {nodeById(e.to, c.nodes, x)}</small></li>)}</ul></li>)}</ol>}</>
}

function Simulation({ record: d, user, x, busy }: { record: Definition; user: Session; x: WorkflowCopy; busy: boolean }) {
  const { w } = x, [result, setResult] = useState<Run | null>(null), [issue, setIssue] = useState<RiskIssue>(null), [running, setRunning] = useState(false)
  // The check stores nothing on the server and its answer is not kept after the page changes.
  const run = async (sample: Sample) => {
    if (!user.csrfToken) return
    setRunning(true); setResult(null); setIssue(null)
    try { setResult(decodeRun(await sendRiskCommand<unknown>(freezeRiskCommand('POST', `${definitionPath}/${d.id}/simulate`, { expectedRevision: d.revision, sample }, d.id), user.csrfToken, new AbortController().signal))) }
    catch (error) { setIssue(failureKind(error)) } finally { setRunning(false) }
  }
  return <section aria-labelledby="workflow-sample"><h3 id="workflow-sample">{w.simulation}</h3><p className="risk-note">{w.simulationNote}</p><SimulationForm record={d} x={x} busy={busy || running} onRun={sample => void run(sample)}/>
    <RiskBanner issue={issue} t={x.r}/>
    {result && <div role="status" data-outcome={result.outcome}><p><strong>{w.sampleResult}: {resultName(result.code ?? result.outcome, x)}</strong></p>
      <ol>{result.trace.map((s, at) => <li key={at}>{nodeById(s.nodeId, d.content.nodes, x)}: {resultName(s.result, x)}</li>)}</ol></div>}</section>
}
