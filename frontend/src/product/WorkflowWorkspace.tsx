import { Fragment, useCallback, useEffect, useState } from 'react'
import { useAppLanguage, type Locale } from '../i18n'
import { Button } from '../components/ui/button'
import { EnterpriseActions, EnterprisePageHeader } from './EnterprisePatterns'
import { EnterpriseChrome } from './EnterpriseChrome'
import { ApiError, session as readSession, type Session } from './api'
import { isGuid } from './identifiers'
import { definitionState, eventName } from './integration-definition-view'
import { State, definitionCommands } from './IntegrationDefinitionWorkspace'
import { personName } from './management-review-view'
import { failureKind, freezeRiskCommand, sendRiskCommand, type RiskAttempt } from './risk-api'
import { RiskBanner, RiskReason, reasonValid, type RiskIssue } from './RiskWorkspaceParts'
import { utc } from './safety-screens-view'
import { name, word } from './technical-screens-view'
import { decodeDefinition, decodeRun, definitionPath, subjectGroups, workflowApi, type Content, type Definition, type ModuleStep, type Options, type Page, type Run, type Sample, type StepView, type Subject } from './workflow-api'
import { SimulationForm, WorkflowCreate, WorkflowEditor } from './WorkflowForms'
import { ProcessLinks, VersionCompare } from './WorkflowVersionCompare'
import { Runs, RunDetail, SettingDetail, SettingEditor, Settings, Tasks, WorkflowFlowDiagram, definitionStage, type Send } from './WorkflowRuns'
import { ConfirmAction, DefinitionGrid, DefinitionPanel, FourEyesNote, matchesSearch, patternText } from '../components/patterns'
import { decodeSetting, decodeWorkflowRun, settingPath, workflowRunApi, type MyTasks, type RunPage, type Setting, type SettingList, type StartOption, type WorkflowRun } from './workflow-run-api'
import { blockerText, conditionText, missingText, nodeById, nodeName, refusalText, resultName, ruleText, stepName, subjectName, waitingState, wayName, workflowCopyOf, type WorkflowCopy } from './workflow-view'
import './risk-workspace.css'
import { SystemValue } from '../components/CodeLabel'
import { navigateTo } from './app-navigation';
import { ReturnedNotice } from '../components/ReturnedNotice'
import { presentationText } from '../i18n/presentation'

// workflow-engine; 13.02 paragraph:111 and 54.03 Rev4. The decisions that the modules take today, the records that wait for them, and written
// definitions with the life draft, review by another person, publication, new version, retirement. The settings, the runs and the tasks are in
// WorkflowRuns. No control here decides a record; the module does that on its own page.
const tabs = ['settings', 'runs', 'tasks'] as const
export type WorkflowRoute = { tab: typeof tabs[number] | null; id: string | null; invalid: boolean }
export function readWorkflowRoute(location: { pathname: string; search: string }): WorkflowRoute {
  // One parameter at most: a definition, a setting, a run, or one of the lists.
  const params = [...new URLSearchParams(location.search)], [key, raw] = params[0] ?? [null, ''], value = raw.toLowerCase(), list = tabs.find(v => v === value), tab = key === 'tab' ? list ?? null : key === 'setting' ? 'settings' : key === 'run' ? 'runs' : null
  const invalid = !/^\/app\/workflow-engine\/?$/.test(location.pathname) || params.length > 1 || key === 'tab' && !list || key !== null && key !== 'tab' && (!['id', 'setting', 'run'].includes(key) || !isGuid(value))
  return invalid ? { tab: null, id: null, invalid } : { tab, id: key === null || key === 'tab' ? null : value, invalid }
}
type Loaded = { user: Session; steps?: StepView; page?: Page; options?: Options; record?: Definition; settings?: SettingList; setting?: Setting; runs?: RunPage; start?: StartOption[]; run?: WorkflowRun; tasks?: MyTasks }
type Form = 'create' | 'edit' | null
type Command = (method: 'POST' | 'PUT', suffix: string, body: unknown) => void

export function WorkflowWorkspace() {
  const [language, setLanguage] = useAppLanguage(), [route, setRoute] = useState(() => readWorkflowRoute(window.location))
  // The record whose draft editor the row menu asked for; the server still decides whether it may be edited (canEdit).
  const [edit, setEdit] = useState<{ id: string; at: number } | null>(null)
  useEffect(() => { const pop = () => setRoute(readWorkflowRoute(window.location)); window.addEventListener('popstate', pop); return () => window.removeEventListener('popstate', pop) }, [])
  const navigate = useCallback((target: string, edit: string | null = null) => {
    if (target !== '/app' && !target.startsWith('/app/') || /[\\\p{Cc}]/u.test(target)) return
    if (/^\/app\/workflow-engine(?:\/|$|\?)/.test(target)) { window.history.pushState(null, '', target); setEdit(edit === null ? null : { id: edit, at: Date.now() }); setRoute(readWorkflowRoute(window.location)) }
    else navigateTo(target)
  }, [])
  return <Surface key={`${route.tab} ${route.id} ${edit?.at ?? ''}`} route={route} editing={edit !== null && edit.id === route.id} language={language} onLanguage={setLanguage} go={navigate}/>
}

function Surface({ route: { tab, id, invalid }, editing, language, onLanguage, go }: { route: WorkflowRoute; editing: boolean; language: Locale; onLanguage: (value: Locale) => void; go: (href: string, edit?: string | null) => void }) {
  const x = workflowCopyOf(language), { r: t, w } = x
  const [loaded, setLoaded] = useState<Loaded | null>(null), [failed, setFailed] = useState<ApiError | null>(null), [attempt, setAttempt] = useState(0), [offset, setOffset] = useState(0)
  const [form, setForm] = useState<Form>(editing ? 'edit' : null), [issue, setIssue] = useState<{ kind: RiskIssue; code: string | null }>({ kind: null, code: null }), [busy, setBusy] = useState(false)
  const [pending, setPending] = useState<{ frozen: RiskAttempt; back: string | null } | null>(null), [offline, setOffline] = useState(() => navigator.onLine === false), [query, setQuery] = useState('')
  useEffect(() => { const on = () => setOffline(false), off = () => setOffline(true); window.addEventListener('online', on); window.addEventListener('offline', off)
    return () => { window.removeEventListener('online', on); window.removeEventListener('offline', off) } }, [])
  useEffect(() => { document.title = `POSEIDON · ${x.title}` }, [x.title])
  useEffect(() => {
    if (invalid) return
    const controller = new AbortController(), signal = controller.signal
    ;(async (): Promise<Loaded> => {
      if (tab === 'tasks') { const [user, tasks] = await Promise.all([readSession(signal), workflowRunApi.tasks(signal)]); return { user, tasks } }
      if (tab === 'settings') { const [user, settings, setting] = await Promise.all([readSession(signal), workflowRunApi.settings(signal), id ? workflowRunApi.setting(id, signal) : undefined]); return { user, settings, setting } }
      if (tab === 'runs') {
        const [user, runs, run] = await Promise.all([readSession(signal), workflowRunApi.runs(offset, signal), id ? workflowRunApi.run(id, signal) : undefined])
        return { user, runs, run, start: runs.canStart && !id ? await workflowRunApi.startOptions(signal) : undefined }
      }
      const [user, steps] = await Promise.all([readSession(signal), workflowApi.steps(signal)])
      // Definitions belong to a company; a reader of single vessels gets the steps only.
      if (!steps.canReadDefinitions) { if (id) throw new ApiError(403, 'permission_denied'); return { user, steps } }
      const [page, record] = await Promise.all([workflowApi.list(offset, signal), id ? workflowApi.read(id, signal) : undefined])
      return { user, steps, page, record, options: page.canWrite ? await workflowApi.options(signal) : undefined }
    })().then(value => { if (!signal.aborted) { setFailed(null); setLoaded(value) } })
      .catch(error => { if (!signal.aborted) setFailed(error instanceof ApiError ? error : new ApiError(0, 'network')) })
    return () => controller.abort()
  }, [tab, id, invalid, offset, attempt])
  const reload = () => { setFailed(null); setIssue({ kind: null, code: null }); setPending(null); setForm(null); setAttempt(n => n + 1) }

  // back: the address of a setting or a run. null: a definition, whose address comes from the answer.
  const execute = async (frozen: RiskAttempt, back: string | null) => {
    if (!loaded?.user.csrfToken) return
    setBusy(true); setPending({ frozen, back }); setIssue({ kind: null, code: null })
    try {
      const answer = await sendRiskCommand<unknown>(frozen, loaded.user.csrfToken, new AbortController().signal)
      const target = back ?? `/app/workflow-engine?id=${decodeDefinition(answer).id}`; if (back) (frozen.path.startsWith(settingPath) ? decodeSetting : decodeWorkflowRun)(answer)
      setPending(null); setForm(null)
      // Receipt confirmed: the canonical resource identity stays in the URL and the record is read again.
      if (target === window.location.pathname + window.location.search) setAttempt(n => n + 1); else go(target)
    } catch (error) {
      const kind = failureKind(error)
      setIssue({ kind, code: error instanceof ApiError ? error.code : null })
      // The same key and body are kept only while the outcome is unknown (offline or transport failure).
      if (kind !== 'offline') setPending(null)
    } finally { setBusy(false) }
  }
  const command: Command = (method, suffix, body) => void execute(freezeRiskCommand(method, definitionPath + suffix, body, id ?? ''), null)
  const send: Send = (method, path, body, back) => void execute(freezeRiskCommand(method, path, body, id ?? ''), back)
  const locked = busy || offline, close = () => setForm(null), why = refusalText(issue.code, x), { page, options, record, steps, settings, setting, runs, run, tasks } = loaded ?? {}, shared = { x, busy: locked, send, go }
  // DESIGN-D4: the shared shell wrapper (layout, rail and U-12 table rules apply only inside .product-shell/.enterprise-shell).
  return <div className="product-shell enterprise-shell">
    <EnterpriseChrome session={loaded?.user ?? null} vessel={null} language={language} onLanguageChange={onLanguage} onNavigate={href => go(href)} title={x.title} mainId="workflow-main"/>
    <main id="workflow-main" tabIndex={-1} className="risk-workspace" data-testid="workflow-engine">
      <EnterprisePageHeader eyebrow={x.eyebrow} title={x.title} description={<span className="risk-gate-notice">{w.notice}</span>}/>
      <p className="risk-banner" role="note">{w.scopeNote}</p>
      <nav aria-label={x.title}><EnterpriseActions align="start">{([[null, w.stepsTitle], ['tasks', w.tasksTab], ['runs', w.runsTab], ['settings', w.settingsTab]] as const).map(([key, text]) => <Button key={text} variant="outline" aria-current={key === tab && !id ? 'page' : undefined}
        onClick={() => go(`/app/workflow-engine${key ? `?tab=${key}` : ''}`)}>{text}</Button>)}</EnterpriseActions></nav>
      {offline && <RiskBanner issue="offline" t={t}/>}
      {pending && issue.kind === 'offline' && <Button variant="outline" disabled={locked} onClick={() => void execute(pending.frozen, pending.back)}>{t.retry}</Button>}
      {why && (form !== null ? !!setting : !(record && !tab) && !setting) ? <div role="alert" className="risk-banner risk-banner-incomplete" data-code={issue.code}><p>{why}</p></div> : <RiskBanner issue={issue.kind === 'offline' ? null : issue.kind} t={t} onReload={reload}/>}
      {invalid ? <p role="alert">{x.t.invalidRoute}</p>
        : failed ? <div role="alert" className="risk-banner risk-banner-error"><p>{failed.status === 403 ? x.t.forbidden : failed.status === 0 ? t.offline : w.readFailed}</p><Button variant="outline" onClick={reload}>{t.retry}</Button></div>
        : !loaded ? <p role="status">{t.loading}</p>
        : tasks ? <Tasks view={tasks} x={x} go={go}/>
        : settings ? <Settings view={settings} current={id} {...shared} panel={form === 'edit' && setting?.canEdit ? <SettingEditor record={setting} {...shared} onCancel={close}/> : setting && <SettingDetail key={`${setting.id}:${setting.version}`} record={setting} {...shared} problem={why} onEdit={() => setForm('edit')}/>}/>
        : runs ? <div className={id ? 'risk-layout' : undefined}><div><Runs page={runs} options={loaded.start} current={id} {...shared} onPage={setOffset}/></div>{run && <RunDetail key={`${run.id}:${run.version}`} record={run} {...shared}/>}</div>
        : <>
            {!id && steps && <StepsView view={steps} x={x} go={go}/>}
            {page && <DefinitionGrid id="workflow-definitions" label={w.definitions} rows={page.items.filter(v => matchesSearch(query, v.code, v.name))} total={page.items.length} rowKey={v => v.id} selected={id}
              onSelect={key => go(`/app/workflow-engine?id=${key}`)} titleHeader={w.definitions} rowTitle={v => v.name ?? v.code} rowMeta={v => v.code} search={query} onSearch={setQuery}
              commands={definitionCommands<(typeof page.items)[number]>({ canWrite: !!options, offline, offlineText: t.offline, language, onNew: () => setForm('create'), onEdit: key => go(`/app/workflow-engine?id=${key}`, key), onRetire: key => go(`/app/workflow-engine?id=${key}`) })}
              empty={!page.items.length ? t.empty : undefined}
              columns={[{ key: 'state', header: patternText('status', undefined, language), cell: v => <State state={v.state} x={x}/> }, { key: 'subject', header: w.recordType, cell: v => subjectName(v.subjectType, x) },
                { key: 'version', header: x.i.versionNo, cell: v => v.versionNo }, { key: 'company', header: x.m.company, cell: v => v.company.code },
                { key: 'use', header: w.use, cell: v => v.publishedVersionNo ? `${w.published}: ${x.i.versionNo} ${v.publishedVersionNo}` : w.notPublished }]}
              toolbar={(offset > 0 || page.hasMore) ? <><Button variant="outline" disabled={offset === 0} onClick={() => setOffset(n => Math.max(0, n - page.limit))}>{x.c.previous}</Button>
                <Button variant="outline" disabled={!page.hasMore} onClick={() => setOffset(n => n + page.limit)}>{x.c.next}</Button></> : undefined}
              // UAT5: a new definition and the draft editor open in the side panel; the list stays in view (PO 030 "Ayar ve tanım").
              panel={form === 'create' && options ? <DefinitionPanel title={w.newDefinition} stage="draft" onClose={close} language={language} testId="workflow-form">
                  {why && <div role="alert" className="risk-banner risk-banner-incomplete" data-code={issue.code}><p>{why}</p></div>}
                  <WorkflowCreate options={options} x={x} busy={locked} onCancel={close} onSave={body => command('POST', '', body)}/></DefinitionPanel>
                : form === 'edit' && record?.canEdit ? <DefinitionPanel title={record.code} code={`${x.i.versionNo} ${record.versionNo}`} stage="draft" onClose={close} language={language} testId="workflow-form">
                  {why && <div role="alert" className="risk-banner risk-banner-incomplete" data-code={issue.code}><p>{why}</p></div>}
                  <WorkflowEditor record={record} options={options} x={x} busy={locked} onCancel={close} onSave={content => command('PUT', `/${record.id}/draft`, { expectedVersion: record.version, content })}/></DefinitionPanel>
                : record && <Detail key={`${record.id}:${record.version}`} record={record} user={loaded.user} x={x} busy={locked} command={command} go={go} problem={why} onEdit={() => setForm('edit')}/>}/>}</>}
    </main>
  </div>
}

function StepsView({ view, x, go }: { view: StepView; x: WorkflowCopy; go: (href: string) => void }) {
  const { w } = x
  return <><section className="risk-panel" aria-label={w.stepsTitle}><h2>{w.stepsTitle}</h2><p className="risk-note">{w.stepsNote}</p><p><small>{utc(view.asOf)}</small></p>
      {!view.subjects.length && <p role="status">{w.noSubjects}</p>}
      {subjectGroups.filter(g => view.subjects.some(s => s.group === g)).map(g => <section key={g} aria-label={x.groups[g]}><h3>{x.groups[g]}</h3>{view.subjects.filter(s => s.group === g).map(s => <SubjectView key={s.code} subject={s} x={x} go={go}/>)}</section>)}</section>
    <section className="risk-panel" aria-label={w.settingsTitle}><h2>{w.settingsTitle}</h2><p className="risk-note">{w.settingsNote}</p><dl className="risk-facts">{view.settings.map(({ key, state, href }) => <Fragment key={key}><dt>{x.settings[key]}</dt>
      <dd data-setting={key} data-state={state}><Button variant="link" onClick={() => go(href ?? '/app/workflow-engine?tab=settings')}>{x.settingStates[state]}</Button></dd></Fragment>)}</dl></section></>
}

const StepList = ({ steps, x, held }: { steps: ModuleStep[]; x: WorkflowCopy; held: boolean }) =>
  <ol>{steps.map(s => <li key={s.code} data-step={s.code}><strong>{stepName(s.code, x)}</strong>{held && s.held && <> · {x.w.held}</>}<ul>{ruleText(s, x).map(line => <li key={line}><small>{line}</small></li>)}</ul></li>)}</ol>

function SubjectView({ subject: { code, href, steps, waiting, processes }, x, go }: { subject: Subject; x: WorkflowCopy; go: (href: string) => void }) {
  const { w } = x, { total, rows } = waiting
  // A list that was not read has no number. It never reads as "nothing waits".
  const summary = total !== null ? `${w.waitingCount}: ${waiting.partial ? `${x.atLeast} ` : ''}${total}` : waiting.state === 'OWNER_SCREEN' ? w.ownerScreen : waiting.state === 'NOT_COLLECTED' ? w.notCollected : x.unavailable
  return <details data-subject={code}><summary>{subjectName(code, x)} · <span data-state={waiting.state}>{summary}</span></summary>
    <StepList steps={steps} x={x} held/>
    <h4>{w.processes}</h4><ProcessLinks processes={processes} x={x}/>
    {rows.length > 0 && <><h4>{w.waitingTitle}</h4><ul className="risk-list">{rows.map(r => <li key={r.id}><Button variant="link" onClick={() => go(r.href)}>{name(r.reference, r.title) || r.id.slice(0, 8)}</Button> · {waitingState(r.state, x)} · {utc(r.at) ?? x.t.notSet}</li>)}</ul>
      {total !== null && total > rows.length && <p className="risk-note">{w.firstRows}</p>}</>}
    {href && <Button variant="outline" size="sm" onClick={() => go(href)}>{w.openScreen}: {subjectName(code, x)}</Button>}</details>
}

function Detail({ record: d, user, x, busy, command, go, onEdit, problem }: { record: Definition; user: Session; x: WorkflowCopy; busy: boolean; command: Command; go: (href: string) => void; onEdit: () => void; problem: string | null }) {
  const { i, r: t, w } = x, [reason, setReason] = useState(''), ready = !busy && reasonValid(reason), { version: expectedVersion, contentHash, content } = d
  const decide = (decision: string) => command('POST', `/${d.id}/decision`, { expectedVersion, contentHash, decision, reason: reason.trim() })
  const step = (suffix: 'revise' | 'retire' | 'publish' | 'unpublish') => command('POST', `/${d.id}/${suffix}`, { expectedVersion, reason: reason.trim() })
  return <DefinitionPanel title={d.code} code={`${i.versionNo} ${d.versionNo}`} stage={definitionStage(d.state)} onClose={() => go('/app/workflow-engine')} testId="workflow-detail">
    {problem && <div role="alert" className="risk-banner risk-banner-incomplete"><p>{problem}</p></div>}
    <p><State state={d.state} x={x}/> {i.versionNo} {d.versionNo}{d.provenance === 'SyntheticUnverified' && <> · <SystemValue value={d.provenance}/></>}</p>
    <dl className="risk-facts"><dt>{w.recordType}</dt><dd>{subjectName(d.subjectType, x)}</dd><dt>{x.m.company}</dt><dd>{name(d.company.code, d.company.name)}</dd><dt>{i.approvedVersion}</dt><dd>{d.approvedVersionNo ?? x.t.notSet}</dd>
      <dt>{w.use}</dt><dd data-state={d.runtimeState}>{d.publishedVersionNo ? `${w.published}: ${i.versionNo} ${d.publishedVersionNo}` : w.notPublished}</dd><dt>{w.openRuns}</dt><dd>{d.openRuns}</dd></dl>
    {d.activationBlockers.length > 0 && <><h3>{w.blockersTitle}</h3><ul>{d.activationBlockers.map(code => <li key={code} data-blocker={code}>{blockerText(code, content.nodes, x)}</li>)}</ul><Button variant="link" onClick={() => go('/app/workflow-engine?tab=settings')}>{w.settingsTab}</Button></>}
    <h3>{i.definition}</h3><ContentView content={content} record={d} x={x}/>
    <h3>{w.processes}</h3><ProcessLinks processes={d.processes} x={x}/>
    {d.otherVersions.length > 0 && <details data-testid="workflow-compare"><summary>{w.compare}</summary><VersionCompare record={d} x={x}/></details>}
    <details><summary>{w.moduleSteps}</summary><p className="risk-note">{w.moduleStepNote}</p><StepList steps={d.moduleSteps} x={x} held={false}/></details>
    {d.missing.length > 0 && <><h3>{t.blockers}</h3><ul>{d.missing.map(code => <li key={code} data-missing={code}>{missingText(code, content.nodes, x)}</li>)}</ul></>}
    <EnterpriseActions>{d.canEdit && <Button variant="outline" disabled={busy} onClick={onEdit}>{t.edit}</Button>}
      {d.canSubmit && <Button disabled={busy} onClick={() => command('POST', `/${d.id}/submit`, { expectedVersion, contentHash })}>{t.submit}</Button>}</EnterpriseActions>
    <ReturnedNotice state={d.state} history={d.history} person={id => personName(id, d.people, x)}/>
    {d.state === 'IN_REVIEW' && <FourEyesNote>{i.independent}</FourEyesNote>}
    {d.canDecide && !d.canApprove && <p role="note" data-state="self-authorization">{presentationText('fourEyes.namedCannotApprove', undefined, x.language)}</p>}
    {(d.canPublish || d.canUnpublish) && <p className="risk-note">{w.publishNote}</p>}
    {(d.canDecide || d.canRevise || d.canRetire || d.canPublish || d.canUnpublish) && <div className="risk-decision"><RiskReason value={reason} onChange={setReason} t={t}/><EnterpriseActions>
      {d.canDecide && <>{d.canApprove && <ConfirmAction label={i.approveText} disabled={!ready} onConfirm={() => decide('APPROVE')}/>}<Button variant="outline" disabled={!ready} onClick={() => decide('RETURN')}>{t.returnAction}</Button>
        <ConfirmAction variant="outline" label={t.reject} disabled={!ready} onConfirm={() => decide('REJECT')}/></>}
      {d.canPublish && <ConfirmAction label={w.publish} disabled={!ready} onConfirm={() => step('publish')}/>}
      {d.canUnpublish && <ConfirmAction variant="outline" label={w.unpublish} disabled={!ready} onConfirm={() => step('unpublish')}/>}
      {d.canRevise && <Button variant="outline" disabled={!ready} onClick={() => step('revise')}>{i.revise}</Button>}
      {d.canRetire && <ConfirmAction variant="outline" label={i.retire} disabled={!ready} onConfirm={() => step('retire')}/>}</EnterpriseActions></div>}
    {d.canSimulate && <Simulation record={d} user={user} x={x} busy={busy}/>}
    <details><summary>{t.revisions}</summary><ul>{d.history.map(e => <li key={e.revision}>{e.revision} · {i.versionNo} {e.versionNo} · {eventName(e.reasonCode, x)} · {definitionState(e.state, x)} · {personName(e.actorId, d.people, x)} · {utc(e.savedAt)}
      {e.reason && <> · {e.reason}</>}</li>)}</ul></details>
    {d.otherVersions.length > 0 && <details><summary>{i.otherVersions}</summary>{d.otherVersions.map(v => <section key={v.versionNo} aria-label={`${i.versionNo} ${v.versionNo}`}><h4>{i.versionNo} {v.versionNo} · {definitionState(v.state, x)} · {utc(v.savedAt)}</h4>
      <ContentView content={v.content} record={d} x={x}/></section>)}</details>}
  </DefinitionPanel>
}

function ContentView({ content: c, record, x }: { content: Content; record: Definition; x: WorkflowCopy }) {
  const { w } = x, none = x.t.notSet
  return <><dl className="risk-facts"><dt>{x.i.name}</dt><dd>{c.name ?? none}</dd><dt>{w.risk}</dt><dd>{c.risk ? x.riskLevels[c.risk] : none}</dd><dt>{x.e.owner}</dt><dd>{c.ownerId ? personName(c.ownerId, record.people, x) : none}</dd><dt>{x.notes}</dt><dd>{c.notes ?? none}</dd></dl>
    <WorkflowFlowDiagram content={c} x={x}/>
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
