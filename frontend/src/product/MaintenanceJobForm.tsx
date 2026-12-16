import { useState } from 'react'
import { Button } from '../components/ui/button'
import { ApiError, session } from './api'
import { detailsCopy, emptyJobDetails, hours, jobApi, minutes, type Job, type JobDecision, type JobSave } from './technical-details'
import { linkRefusal } from './RecordReferences'
import { JobDetailsFields, jobLinkLabel, type JobDraft } from './TechnicalDetailFields'
import type { Copy } from './technical-screens-view'
import { businessProblemMessage, isVersionConflict } from './request-problem'

// One job command at a time. A failed connection keeps the exact command and its key, so a retry cannot save twice.
function useJobCommand(x: Copy, onDone: () => void) {
  const [busy, setBusy] = useState(false), [issue, setIssue] = useState<string | null>(null), [pending, setPending] = useState<((csrf: string, signal: AbortSignal) => Promise<Job>) | null>(null)
  const d = detailsCopy[x.language]
  const run = async (command: (csrf: string, signal: AbortSignal) => Promise<Job>) => {
    if (busy) return
    setBusy(true); setIssue(null); const c = new AbortController(), timer = setTimeout(() => c.abort(), 20000), attempt = pending ?? command
    try { const user = await session(c.signal); setPending(() => attempt); await attempt(user.csrfToken, c.signal); setPending(null); onDone() }
    catch (error) {
      const problem = error instanceof ApiError ? error : new ApiError(0), refused = problem.status >= 400 && problem.status < 500
      if (refused) setPending(null)
      setIssue(linkRefusal(problem, jobLinkLabel(x.language), x.language) ?? (problem.code === 'code_already_used' ? d.codeUsed : problem.code === 'separation_of_duties' ? d.ownContent : problem.status === 403 ? x.t.forbidden : problem.status === 409 ? (isVersionConflict(problem.status, problem.code) ? x.p.conflict : businessProblemMessage(problem.code, x.language))
        : problem.status === 422 ? x.t.incomplete : refused ? x.p.e_generic : x.p.unknownOutcome))
    } finally { clearTimeout(timer); setBusy(false) }
  }
  return { run, busy, issue, pending: pending !== null }
}

export function JobForm({ vessel, x, record, onSaved, onCancel }: { vessel: string; x: Copy; record: Job | null; onSaved: (id: string) => void; onCancel?: () => void }) {
  const d = detailsCopy[x.language], [head, setHead] = useState(() => ({ id: record?.id ?? crypto.randomUUID() as string, code: '', title: '' })), command = useJobCommand(x, () => onSaved(head.id))
  const [draft, setDraft] = useState<JobDraft>(() => ({ details: record?.details ?? emptyJobDetails, hours: hours(record?.details.estimatedMinutes ?? null), tools: record?.details.requiredTools?.join('\n') ?? '' }))
  const [invalid, setInvalid] = useState(false)
  const save = () => {
    const estimatedMinutes = minutes(draft.hours), tools = [...new Set(draft.tools.split('\n').map(t => t.trim()).filter(Boolean))], v = draft.details
    const bad = estimatedMinutes === undefined || tools.length > 50 || tools.some(t => t.length > 120) || v.meterInterval !== null && !/^(?:0|[1-9][0-9]*)(?:\.[0-9]*[1-9])?$/.test(v.meterInterval) || v.meterInterval === '0' ||
      v.calendarInterval !== null && (v.calendarInterval < 1 || v.calendarInterval > 1200)
    setInvalid(bad); if (bad && !command.pending) return
    const body: JobSave = { id: head.id, expectedVersion: record?.revision ?? null, code: record ? null : head.code.trim(), title: record ? null : head.title.trim(), details: { ...v, estimatedMinutes: estimatedMinutes ?? null, requiredTools: tools.length ? tools : null } }, key = crypto.randomUUID()
    void command.run((csrf, signal) => jobApi.save(vessel, body, csrf, key, signal))
  }
  const locked = command.busy || command.pending, title = record ? `${d.editJob} · ${record.code}` : x.s.addJob
  return <form className="pms-form" aria-label={title} onSubmit={e => { e.preventDefault(); save() }}><fieldset disabled={locked}><legend>{title}</legend>
    {!record && <><label className="pms-field"><span>{x.p.code}</span><input required maxLength={64} value={head.code} onChange={e => setHead({ ...head, code: e.target.value })}/></label>
      <label className="pms-field"><span>{x.jobTitle}</span><input required maxLength={200} value={head.title} onChange={e => setHead({ ...head, title: e.target.value })}/></label></>}
    {record?.inForce && <p className="technical-note">{d.editPublished}</p>}
    <JobDetailsFields vessel={vessel} value={draft} language={x.language} disabled={locked} onChange={setDraft}/></fieldset>
    {invalid && <p role="alert">{d.invalidNumbers}</p>}{command.issue && <p role="alert">{command.issue}</p>}
    <Button type="submit" disabled={command.busy || !record && (!head.code.trim() || !head.title.trim())}>{command.pending ? x.t.retry : record ? x.t.save : x.s.addJob}</Button>
    {onCancel && <Button type="button" variant="outline" disabled={command.busy} onClick={onCancel}>{x.t.cancel}</Button>}</form>
}

export function JobDecisionForm({ vessel, x, record, onSaved }: { vessel: string; x: Copy; record: Job; onSaved: () => void }) {
  const d = detailsCopy[x.language], command = useJobCommand(x, onSaved), [reason, setReason] = useState('')
  const decide = (action: JobDecision['action']) => { const body: JobDecision = { expectedVersion: record.revision, action, reason: reason.trim() }, key = crypto.randomUUID(); void command.run((csrf, signal) => jobApi.decide(vessel, record.id, body, csrf, key, signal)) }
  return <form className="pms-form" aria-label={d.decision} onSubmit={e => e.preventDefault()}><p className="technical-note">{d.publishNote}</p>
    <label className="pms-field"><span>{x.t.reason}</span><textarea required rows={2} maxLength={1000} value={reason} disabled={command.busy || command.pending} onChange={e => setReason(e.target.value)}/></label>
    {command.issue && <p role="alert">{command.issue}</p>}
    {command.pending ? <Button type="button" disabled={command.busy} onClick={() => decide('PUBLISH')}>{x.t.retry}</Button> : <>
      {record.state === 'DRAFT' && <Button type="button" disabled={command.busy || !reason.trim() || record.missing.length > 0} onClick={() => decide('PUBLISH')}>{d.publish}</Button>}
      <Button type="button" variant="outline" disabled={command.busy || !reason.trim()} onClick={() => decide('RETIRE')}>{d.retire}</Button></>}</form>
}
