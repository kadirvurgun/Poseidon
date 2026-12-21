import { useCallback, useEffect, useId, useState } from 'react'
import { Button } from '../components/ui/button'
import { FormField, RecordFormActions, fieldProps } from '../components/patterns'
import { formatInstant } from '../lib/datetime'
import type { Locale } from '../i18n'
import { useAppLanguage } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { ApiError, request } from './api'
import { EntityWorkspace } from './EntityWorkspace'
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
  const [attempt, setAttempt] = useState(0), [data, setData] = useState<Data | null>(null), [failed, setFailed] = useState(false), [notice, setNotice] = useState('')
  const reload = useCallback(() => setAttempt(n => n + 1), [])
  useEffect(() => {
    const controller = new AbortController(); setFailed(false)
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
  return <div className="mobile-inbox" data-testid="mobile-inbox">
    {notice && <p role="status">{notice}</p>}
    <section aria-labelledby="mobile-inbox-tasks"><h2 id="mobile-inbox-tasks">{c.tasksTitle} ({data.tasks.length})</h2>
      {data.tasks.length === 0 ? <p data-state="empty">{c.tasksEmpty}</p> : <ul className="mobile-inbox__list">{data.tasks.map(t =>
        <TaskCard key={t.id} task={t} language={language} c={c} csrf={csrf} go={go} onDone={text => { setNotice(text); reload() }}/>)}</ul>}
    </section>
    <section aria-labelledby="mobile-inbox-notices"><h2 id="mobile-inbox-notices">{c.noticesTitle} ({data.notices.length})</h2>
      {data.notices.length === 0 ? <p data-state="empty">{c.noticesEmpty}</p> : <ul className="mobile-inbox__list">{data.notices.map(n => <li key={n.id} className="mobile-inbox__card" data-topic={n.topic}>
        <strong>{topicName(language, n.topic)}</strong><span>{kindName(language, n.recordKind)}{n.masked ? ` · ${c.masked}` : ''}</span>
        <small>{formatInstant(n.createdAt, { locale: language })}</small>
        <div className="mobile-inbox__actions">
          {n.href && !n.masked && <Button className="mobile-inbox__action" variant="outline" onClick={() => go(n.href!)}>{c.openRecord}</Button>}
          <Button className="mobile-inbox__action" variant="outline" onClick={() => void read(n)}>{c.markRead}</Button>
        </div></li>)}</ul>}
    </section>
  </div>
}

function TaskCard({ task, language, c, csrf, go, onDone }: { task: MyTask; language: Locale; c: Copy; csrf: string; go: (href: string) => void; onDone: (text: string) => void }) {
  const x = workflowCopyOf(language), id = useId()
  const [open, setOpen] = useState(false), [run, setRun] = useState<WorkflowRun | null>(null), [vote, setVote] = useState(''), [reason, setReason] = useState('')
  const [busy, setBusy] = useState(false), [problem, setProblem] = useState(''), [tried, setTried] = useState(false), [key] = useState(() => crypto.randomUUID())
  const live = run?.tasks.find(v => v.id === task.id && v.state === 'OPEN') ?? null
  const start = async () => {
    setOpen(true); setProblem('')
    try { setRun(await workflowRunApi.run(task.instanceId, new AbortController().signal)) } catch (e) { setProblem(refusal(e, c.failed)) }
  }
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
  return <li className="mobile-inbox__card" data-phase={task.phase}>
    <strong>{subjectName(task.subjectType, x)}{task.readable && task.reference ? ` · ${task.reference}` : ''}</strong>
    <span>{c[`phase_${task.phase}`]} · {c[`role_${task.role}`]}</span>
    <small>{c.due}: {formatInstant(task.dueAt, { locale: language })}</small>
    {!task.readable && <p>{c.notReadable}</p>}
    {!open && <div className="mobile-inbox__actions">
      <Button className="mobile-inbox__action" onClick={() => void start()}>{c.decide}</Button>
      {task.readable && task.href && <Button className="mobile-inbox__action" variant="outline" onClick={() => go(task.href!)}>{c.openRecord}</Button>}
    </div>}
    {open && <div className="mobile-inbox__decision" aria-label={c.decide}>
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
          <textarea id={`${id}-reason`} rows={3} maxLength={4000} value={reason} onChange={e => setReason(e.target.value)} {...fieldProps(`${id}-reason`, reasonError)}/>
        </FormField>
        <RecordFormActions language={language} start={<Button type="button" variant="outline" className="mobile-inbox__action" onClick={() => { setOpen(false); setTried(false) }}>{c.cancel}</Button>}
          submit={<Button type="submit" className="mobile-inbox__action" disabled={busy}>{c.save}</Button>}/>
      </form>}
      {(!live || live.votes.length === 0) && <Button type="button" variant="outline" className="mobile-inbox__action" onClick={() => setOpen(false)}>{c.cancel}</Button>}
    </div>}
  </li>
}
