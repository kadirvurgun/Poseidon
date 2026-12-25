import { useCallback, useEffect, useId, useState } from 'react'
import { Button } from '../components/ui/button'
import { Badge } from '../components/ui/badge'
import { DefinitionPanel, FormField, RecordFormActions, fieldProps, type GridColumn } from '../components/patterns'
import { formatInstant } from '../lib/datetime'
import type { Locale } from '../i18n'
import { useAppLanguage } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { ApiError, request } from './api'
import { EntityWorkspace } from './EntityWorkspace'
import { ListGrid, occurring } from './ListGrid'
import { EnterprisePageHeader } from './EnterprisePatterns'
import { kindName, topicName } from './NoticeBell'
import { noticeApi, type InboxNotice } from './notice-api'
import { businessProblemMessage, isVersionConflict, problemText } from './request-problem'
import { workflowRunApi, type MyTask, type WorkflowRun } from './workflow-run-api'
import { subjectName, wayName, workflowCopyOf } from './workflow-view'
import './mobile-inbox.css'

// NP-07 mobile approval inbox: the person's own open workflow tasks and unread notices, with large touch targets. Every decision is the same
// command as on the workflow screen (WorkflowTaskVote with the run's version), so second person, separation of duties and the version check of the
// server apply unchanged. A master's RELEASE or a tug master's GO is no workflow task: it is never offered here, and neverOffered keeps it so.
export const mobileCopy = localizedCopy('MobileApp_tsx_copy')
type Copy = typeof mobileCopy['tr']
export const neverOffered = ['RELEASE', 'GO', 'MASTER_RELEASE', 'TUG_GO', 'TUG_RELEASE', 'VOYAGE_RELEASE'] as const
export const offered = (subjectType: string) => !neverOffered.some(n => subjectType === n || subjectType.startsWith(n + '_') || subjectType.endsWith('_' + n) || subjectType.includes(`_${n}_`))
const refusal = (e: unknown, fallback: string) => e instanceof ApiError && e.code !== 'request_failed' && [403, 409, 422].includes(e.status) && !isVersionConflict(e.status, e.code) ? businessProblemMessage(e.code) : problemText(e, fallback)
type Data = { tasks: MyTask[]; notices: InboxNotice[] }

export function MobileInboxWorkspace() {
  const [language] = useAppLanguage(), c = mobileCopy[language]
  return <EntityWorkspace base="/app/approval-inbox" title={c.inboxTitle} testId="approval-inbox" notFound={c.notFound}>
    {({ route, session, go }) => route.view !== 'list' ? <p role="alert">{c.notFound}</p> : <>
      <EnterprisePageHeader title={c.inboxTitle} description={<span>{c.inboxIntro}</span>}/>
      {session && <MobileInbox language={language} csrf={session.csrfToken ?? ''} go={go}/>}
    </>}
  </EntityWorkspace>
}

export function MobileInbox({ language, csrf, go }: { language: Locale; csrf: string; go: (href: string) => void }) {
  const c = mobileCopy[language]
  const [attempt, setAttempt] = useState(0), [data, setData] = useState<Data | null>(null), [failed, setFailed] = useState(false), [notice, setNotice] = useState(''), [decide, setDecide] = useState<string | null>(null)
  const reload = useCallback(() => { setFailed(false); setAttempt(n => n + 1) }, [])
  // One Idempotency-Key per task for as long as the inbox is open: closing and reopening the decision after an unclear answer resends the same key.
  const [keys] = useState(() => new Map<string, string>())
  const keyOf = (taskId: string) => { let key = keys.get(taskId); if (!key) { key = crypto.randomUUID(); keys.set(taskId, key) } return key }
  useEffect(() => {
    const controller = new AbortController()
    Promise.all([workflowRunApi.tasks(controller.signal), noticeApi.list(controller.signal, true)])
      .then(([tasks, notices]) => { if (!controller.signal.aborted) setData({ tasks: tasks.items.filter(t => offered(t.subjectType)), notices: notices.items }) })
      .catch(() => { if (!controller.signal.aborted) setFailed(true) })
    return () => controller.abort()
  }, [attempt])
  const read = async (n: InboxNotice) => {
    try { await noticeApi.markRead(n.id, csrf, new AbortController().signal); setNotice(c.readDone); reload() }
    catch (e) { setNotice(refusal(e, c.failed)) }
  }
  if (failed) return <div role="alert" className="mobile-inbox"><p>{c.failed}</p><Button className="mobile-inbox__action" variant="outline" onClick={reload}>{c.retry}</Button></div>
  if (!data) return <p role="status">{c.loading}</p>
  const x = workflowCopyOf(language)
  const taskName = (t: MyTask) => `${subjectName(t.subjectType, x)}${t.readable && t.reference ? ` · ${t.reference}` : ''}`
  const noticeName = (n: InboxNotice) => topicName(language, n.topic)
  const deciding = data.tasks.find(t => t.id === decide) ?? null
  // PO 23.12.2026 ("grid olmayan sayfalar"): tasks and notices are the standard grid (search, sort, column filters, paging, row commands).
  // The decision opens from the row in the panel beside the list; the vote, the reason and the checks of the server are unchanged.
  const taskColumns: GridColumn<MyTask>[] = [
    { key: 'task', header: c.colTask, value: taskName, sortable: true, filter: { kind: 'text' }, keep: true,
      cell: t => <><strong>{taskName(t)}</strong>{!t.readable && <span className="mobile-inbox__note">{c.notReadable}</span>}</> },
    { key: 'phase', header: c.colPhase, value: t => t.phase, text: t => c[`phase_${t.phase}`], sortable: true, filter: occurring(data.tasks, t => t.phase, p => c[`phase_${p}` as keyof Copy]),
      cell: t => <Badge tone={t.phase === 'OVERDUE' || t.phase === 'ESCALATED' ? 'danger' : t.phase === 'REMINDER' ? 'warning' : 'neutral'} data-phase={t.phase}>{c[`phase_${t.phase}`]}</Badge> },
    { key: 'role', header: c.colRole, value: t => t.role, text: t => c[`role_${t.role}`], cell: t => c[`role_${t.role}`], sortable: true, filter: occurring(data.tasks, t => t.role, r => c[`role_${r}` as keyof Copy]) },
    { key: 'due', header: c.due, value: t => t.dueAt, text: t => formatInstant(t.dueAt, { locale: language }), cell: t => formatInstant(t.dueAt, { locale: language }), sortable: true },
    { key: 'actions', header: c.colActions, searchable: false, exported: false, cell: t => <div className="mobile-inbox__actions">
        <Button className="mobile-inbox__action" onClick={() => setDecide(t.id)}>{c.decide}</Button>
        {t.readable && t.href && <Button className="mobile-inbox__action" variant="outline" onClick={() => go(t.href!)}>{c.openRecord}</Button>}</div> },
  ]
  const noticeColumns: GridColumn<InboxNotice>[] = [
    { key: 'notice', header: c.colNotice, value: noticeName, sortable: true, filter: occurring(data.notices, n => n.topic, t => topicName(language, t)), keep: true, cell: n => <strong>{noticeName(n)}</strong> },
    { key: 'kind', header: c.colRecordKind, value: n => `${kindName(language, n.recordKind)}${n.masked ? ` · ${c.masked}` : ''}`, sortable: true, filter: { kind: 'text' } },
    { key: 'received', header: c.colReceived, value: n => n.createdAt, text: n => formatInstant(n.createdAt, { locale: language }), cell: n => formatInstant(n.createdAt, { locale: language }), sortable: true },
    { key: 'actions', header: c.colActions, searchable: false, exported: false, cell: n => <div className="mobile-inbox__actions">
        {n.href && !n.masked && <Button className="mobile-inbox__action" variant="outline" onClick={() => go(n.href!)}>{c.openRecord}</Button>}
        <Button className="mobile-inbox__action" variant="outline" onClick={() => void read(n)}>{c.markRead}</Button></div> },
  ]
  return <div className="mobile-inbox" data-testid="mobile-inbox">
    {notice && <p role="status">{notice}</p>}
    <section aria-labelledby="mobile-inbox-tasks"><h2 id="mobile-inbox-tasks">{c.tasksTitle} ({data.tasks.length})</h2>
      <ListGrid id="mobile-inbox-tasks-grid" label={c.tasksTitle} language={language} rows={data.tasks} columns={taskColumns} rowKey={t => t.id} rowLabel={taskName}
        onOpen={t => setDecide(t.id)} activeKey={decide} emptyText={<span data-state="empty">{c.tasksEmpty}</span>}
        commands={[{ key: 'decide', kind: 'custom', label: c.decide, selection: 'one', run: ([t]) => setDecide(t.id) },
          { key: 'open-record', kind: 'custom', label: c.openRecord, selection: 'one', hidden: t => !(t.readable && t.href), run: ([t]) => { if (t.readable && t.href) go(t.href) } }]}
        panel={deciding ? <DefinitionPanel title={c.decisionTitle.replace('{{task}}', taskName(deciding))} onClose={() => setDecide(null)} testId="mobile-inbox-decision" language={language}>
          <TaskDecision key={deciding.id} task={deciding} idempotencyKey={keyOf(deciding.id)} language={language} c={c} csrf={csrf} onClose={() => setDecide(null)} onDone={text => { setDecide(null); setNotice(text); reload() }}/>
        </DefinitionPanel> : null}/>
    </section>
    <section aria-labelledby="mobile-inbox-notices"><h2 id="mobile-inbox-notices">{c.noticesTitle} ({data.notices.length})</h2>
      <ListGrid id="mobile-inbox-notices-grid" label={c.noticesTitle} language={language} rows={data.notices} columns={noticeColumns} rowKey={n => n.id} rowLabel={n => `${noticeName(n)} · ${kindName(language, n.recordKind)}`}
        onOpen={n => { if (n.href && !n.masked) go(n.href) }} emptyText={<span data-state="empty">{c.noticesEmpty}</span>}
        commands={[{ key: 'read', kind: 'custom', label: c.markRead, selection: 'one', run: ([n]) => read(n) },
          { key: 'open-record', kind: 'custom', label: c.openRecord, selection: 'one', hidden: n => !n.href || n.masked, run: ([n]) => { if (n.href && !n.masked) go(n.href) } }]}/>
    </section>
  </div>
}

// The decision of one task, opened from its row. Same command as on the workflow screen: the run's version, a vote the server offers and a reason.
function TaskDecision({ task, idempotencyKey: key, language, c, csrf, onClose, onDone }: { task: MyTask; idempotencyKey: string; language: Locale; c: Copy; csrf: string; onClose: () => void; onDone: (text: string) => void }) {
  const x = workflowCopyOf(language), id = useId()
  const [run, setRun] = useState<WorkflowRun | null>(null), [vote, setVote] = useState(''), [reason, setReason] = useState('')
  const [busy, setBusy] = useState(false), [problem, setProblem] = useState(''), [tried, setTried] = useState(false)
  const live = run?.tasks.find(v => v.id === task.id && v.state === 'OPEN') ?? null
  useEffect(() => {
    const controller = new AbortController()
    workflowRunApi.run(task.instanceId, controller.signal).then(r => { if (!controller.signal.aborted) setRun(r) }).catch(e => { if (!controller.signal.aborted) setProblem(refusal(e, c.failed)) })
    return () => controller.abort()
  }, [task.instanceId, c.failed])
  const reasonError = tried && !reason.trim() ? c.reasonRequired : null, voteError = tried && !vote ? c.voteRequired : null
  const save = async () => {
    setTried(true)
    if (!run || !live || !vote || !reason.trim() || busy) return
    setBusy(true); setProblem('')
    try {
      await request<unknown>(`workflows/instances/${encodeURIComponent(run.id)}/tasks/${encodeURIComponent(live.id)}/vote`, new AbortController().signal, { method: 'POST',
        headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': key },
        body: JSON.stringify({ expectedVersion: run.version, vote, reason: reason.trim(), ...(live.asDeputy ? { asDeputy: true } : {}) }) })
      onDone(c.decided)
    } catch (e) { setProblem(refusal(e, c.failed)) } finally { setBusy(false) }
  }
  return <div className="mobile-inbox__decision" data-phase={task.phase} aria-label={c.decide}>
    <p>{c[`phase_${task.phase}`]} · {c[`role_${task.role}`]} · {c.due}: {formatInstant(task.dueAt, { locale: language })}</p>
    {!task.readable && <p>{c.notReadable}</p>}
    {problem && <p role="alert">{problem}</p>}
    {!run && !problem && <p role="status">{c.loading}</p>}
    {run && !live && <p>{c.moduleOnly}</p>}
    {live && live.votes.length === 0 && <p>{c.moduleOnly}</p>}
    {live && live.votes.length > 0 && <form noValidate onSubmit={e => { e.preventDefault(); void save() }}>
      {live.asDeputy && <p>{c.asDeputy}</p>}
      <fieldset className="mobile-inbox__votes" aria-describedby={voteError ? `${id}-vote-error` : undefined}><legend>{c.vote} ({c.required})</legend>
        {live.votes.map(v => <label key={v} className="mobile-inbox__vote"><input type="radio" name={`${id}-vote`} value={v} checked={vote === v} onChange={() => setVote(v)}/> {wayName(v, x)}</label>)}
        {voteError && <p id={`${id}-vote-error`} role="alert">{voteError}</p>}
      </fieldset>
      <FormField id={`${id}-reason`} label={c.reason} required error={reasonError} language={language}>
        <textarea rows={3} maxLength={4000} value={reason} onChange={e => setReason(e.target.value)} {...fieldProps(`${id}-reason`, reasonError)}/>
      </FormField>
      <RecordFormActions language={language} start={<Button type="button" variant="outline" className="mobile-inbox__action" onClick={onClose}>{c.cancel}</Button>}
        submit={<Button type="submit" className="mobile-inbox__action" disabled={busy}>{c.save}</Button>}/>
    </form>}
    {(!live || live.votes.length === 0) && <Button type="button" variant="outline" className="mobile-inbox__action" onClick={onClose}>{c.cancel}</Button>}
  </div>
}
