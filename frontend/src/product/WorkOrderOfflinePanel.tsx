import { type Locale as AppLocale } from '../i18n'
import { useEffect, useRef, useState } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { EnterpriseActions } from './EnterprisePatterns'
import { ApiError } from './api'
import { validEvidence, type Evidence, type ExecutionState } from './work-order-execution-api'
import { canMarkCompleted, isCompletionRow, loadCompletionRequests, projectWorkOrderQueue, replayOrder, workOrderCompletionOperation, workOrderPredecessorUnavailable, WorkOrderOfflineApplication,
  type CompletionDisplay, type CompletionEvaluation, type WorkOrderCompletionRequestList, type WorkOrderConflict, type WorkOrderPending } from './work-order-offline'
import { EvidenceEditor, evidenceProblems, type ExecutionCopy } from './WorkOrderExecutionPanel'
import { FormErrorSummary } from '../components/a11y/FormErrorSummary'
import { fixFieldsText, patternText, useFormAttempt } from '../components/patterns'
import { useSavedSteps } from './FormField'
import { SystemValue } from '../components/CodeLabel'
import { OfflineRefusedError } from './offline-refusal'
import { isOfflinePolicyChanged, offlinePolicyChangedStatus } from './offline-policy-change'
import { OfflineRefusedRecords, offlineRefusalStatus } from './OfflineRefusalNotice'

// OFF-07 (RAD-001-AC5): the label of a completion statement made on this device. Never "completed" or "verified"
// and never the success tone: before sync it is "Completed – pending sync", after replay only a request awaiting review.
export function completionLabel(display: CompletionDisplay, t: ExecutionCopy) {
  return display === 'pendingSync' ? t.completionPendingSync : display === 'requested' ? t.completionRequested : display === 'conflict' ? t.completionConflict
    : display === 'withdrawn' ? t.completionWithdrawn : display === 'stale' ? t.completionStale : t.completionRefused
}
const completionTone = (display: CompletionDisplay) => display === 'conflict' || display === 'refused' || display === 'stale' ? 'danger' : display === 'withdrawn' ? 'neutral' : display === 'requested' ? 'info' : 'warning'
export function completionEvaluationLabel(evaluation: CompletionEvaluation, t: ExecutionCopy) { return t[`completionEval${evaluation}`] }

// DEV-057 / T-S8-006 offline evidence capture. Captures are sealed into the encrypted device queue
// BEFORE any network attempt; reconnect first reconciles receipts (DEV-034) and then replays the exact
// frozen bodies with their original keys. A material conflict is never auto-resolved here: it is listed
// in the conflict center and resolved only by an explicit human keep-server/use-captured choice.
export function WorkOrderOfflinePanel({ vessel, workOrder, state, revision, language, t, onSynced }: { vessel: string; workOrder: string; state: ExecutionState | null
  revision?: number; language: AppLocale; t: ExecutionCopy; onSynced?: () => void }) {
  const [app, setApp] = useState<WorkOrderOfflineApplication | null>(null), [rows, setRows] = useState<WorkOrderPending[]>([])
  const [draft, setDraft] = useState<Evidence | null>(null), [status, setStatus] = useState<string | null>(null), [busy, setBusy] = useState(false)
  const [conflict, setConflict] = useState<WorkOrderConflict | null>(null), [online, setOnline] = useState(() => navigator.onLine)
  const handle = useRef<WorkOrderOfflineApplication | null>(null)
  // The evidence as last kept on this device: "completed" speaks about that record, not about text still being typed.
  const [kept, setKept] = useState(''), check = useFormAttempt(draft ? evidenceProblems(draft, t, 'work-order-device') : []), saved = useSavedSteps(!!draft && JSON.stringify(draft) !== kept)
  useEffect(() => {
    const on = () => setOnline(true), off = () => setOnline(false)
    window.addEventListener('online', on); window.addEventListener('offline', off)
    return () => { window.removeEventListener('online', on); window.removeEventListener('offline', off); handle.current?.close() }
  }, [])
  const refresh = async (value: WorkOrderOfflineApplication) => setRows(await value.captures())
  const guard = async (action: () => Promise<void>) => {
    setBusy(true); setStatus(null)
    try { await action() }
    catch (error) {
      const message = error instanceof Error ? error.message : ''
      if (error instanceof OfflineRefusedError) { if (handle.current) await refresh(handle.current).catch(() => undefined); setStatus(offlineRefusalStatus(language)); return }
      setStatus(message === 'reauthorization_required_data_retained' ? t.offlineReauthorize : message === 'key_lost_data_retained' ? t.offlineKeyLost : t.offlineFailed)
    } finally { setBusy(false) }
  }
  const prepare = () => guard(async () => {
    const c = new AbortController(); const value = await WorkOrderOfflineApplication.prepare(vessel, workOrder, c.signal)
    handle.current?.close(); handle.current = value; setApp(value); setDraft(structuredClone(value.context.baseEvidence)); setKept(JSON.stringify(value.context.baseEvidence)); await refresh(value); setStatus(t.offlinePrepared)
  })
  const capture = () => app && draft && guard(async () => { await app.capture(draft); setKept(JSON.stringify(draft)); await refresh(app); setStatus(t.offlineQueued) })
  const markCompleted = () => app && guard(async () => { await app.markCompleted(); await refresh(app); setStatus(t.completionQueued) })
  const sync = () => app && guard(async () => {
    const c = new AbortController()
    await app.reconcile(c.signal)
    // OFF-01: refused records are terminal (never re-sent); a refusal does not stop the other captures.
    // OFF-07: evidence first, then completion statements; a completion whose named predecessor is not yet recorded stays pending.
    // OFF-07 QA #1: one whose predecessor was refused or discarded on this device is marked terminal (never waits forever).
    let refused = false, waiting = false, stale = false, policy = false
    for (const row of replayOrder((await app.captures()).filter(r => !r.outcome && !r.refusal))) {
      try { await app.replay(row, c.signal) } catch (error) {
        if (error instanceof OfflineRefusedError) { refused = true; continue }
        // OFF-09 QA: the effective offline policy changed; the queue stays on the device and the enrollment must be renewed.
        if (isOfflinePolicyChanged(error)) { policy = true; break }
        if (isCompletionRow(row) && error instanceof ApiError && error.status === 409 && error.code === 'offline_predecessor_pending') { waiting = true; continue }
        if (isCompletionRow(row) && error instanceof ApiError && error.status === 409 && error.code === workOrderPredecessorUnavailable) { stale = true; continue }
        throw error
      }
    }
    await refresh(app); setStatus(policy ? offlinePolicyChangedStatus(language) : refused ? offlineRefusalStatus(language) : stale ? t.completionPredecessorUnavailable : waiting ? t.completionPredecessorPending : t.offlineSynced); onSynced?.()
  })
  const review = (commandId: string) => app && guard(async () => { setConflict(await app.conflict(commandId, new AbortController().signal)) })
  const resolve = (choice: 'keepServer' | 'useCaptured') => app && conflict && guard(async () => {
    const id = conflict.operation === workOrderCompletionOperation ? await app.markCompleted({ conflict, choice }) : await app.capture(null, { conflict, choice })
    const row = (await app.captures()).find(r => r.commandId === id)
    if (row) await app.replay(row, new AbortController().signal)
    setConflict(null); await refresh(app); onSynced?.()
  })
  const queue = projectWorkOrderQueue(rows)
  const markable = canMarkCompleted(rows, revision === undefined ? undefined : { state, revision })
  const completion = conflict?.operation === workOrderCompletionOperation
  return <section className="work-order-offline" aria-label={t.offlineHeading} aria-busy={busy}>
    <h3>{t.offlineHeading}</h3>
    <p className="work-order-hint">{t.offlineIntro}</p>
    {status && <p role="status">{status}</p>}
    {!app ? <EnterpriseActions align="start" aria-label={t.offlineHeading}>
      <Button type="button" variant="outline" disabled={busy || !online || state !== 'IN_PROGRESS'} onClick={() => void prepare()}>{t.offlinePrepare}</Button>
      {state !== 'IN_PROGRESS' && <span className="work-order-hint">{t.offlineRequiresInProgress}</span>}
    </EnterpriseActions> : <>
      <p><Badge tone={queue.pending ? 'warning' : 'neutral'}>{t.offlinePending}: {queue.pending}</Badge>{' '}
        {queue.conflicts.length > 0 && <Badge tone="danger">{t.offlineConflicts}: {queue.conflicts.length}</Badge>}</p>
      {draft && <form className="form-sheet" noValidate onSubmit={e => { e.preventDefault(); if (check.pass() && validEvidence(draft)) void capture() }}>
        <FormErrorSummary title={fixFieldsText(patternText, check.shown.length)} errors={check.shown} attempt={check.attempt}/>
        <EvidenceEditor prefix="work-order-device" errorOf={check.of} value={draft} onChange={setDraft} disabled={busy} vessel={vessel} owner={app.context.actorId}
          spares={app.context.spareOptions.map(s => ({ id: s.id, revision: s.revision, label: `${s.partNumber} · ${s.name} (${s.unit})` }))} language={language} t={t}/>
        <EnterpriseActions aria-label={t.offlineCapture}><Button type="submit" disabled={busy}>{t.offlineCapture}</Button>
          <Button type="button" variant="outline" disabled={busy || !online || queue.pending === 0} onClick={() => void sync()}>{t.offlineSync}</Button></EnterpriseActions>
      </form>}
      <section aria-label={t.completionHeading} className="work-order-offline__completion">
        <h4>{t.completionHeading}</h4>
        {app.context.completionRequestAllowed ? <>
          <p className="work-order-hint">{t.completionHint}</p>
          <EnterpriseActions align="start" aria-label={t.completionHeading}>
            {saved.note}<Button type="button" variant="outline" {...saved.step(busy || !markable)} onClick={() => { if (!saved.held) void markCompleted() }}>{t.completionMark}</Button>
          </EnterpriseActions>
        </> : <p className="work-order-hint">{t.completionNotConfigured}</p>}
        {queue.completions.length > 0 && <ul>{queue.completions.map(c => <li key={c.commandId}>
          <Badge tone={completionTone(c.display)} data-completion={c.display}>{completionLabel(c.display, t)}</Badge> <SystemValue value={c.commandId.slice(0, 8)}/>
        </li>)}</ul>}
      </section>
      {queue.conflicts.length > 0 && <div role="note"><p>{t.offlineConflictNote} <a href={`/app/offline-conflict-center?vessel=${vessel}`}>{t.offlineConflictCenter}</a></p>
        <ul>{queue.conflicts.map(id => <li key={id}><SystemValue value={id.slice(0, 8)}/> <Button type="button" variant="outline" size="sm" disabled={busy || !online} onClick={() => void review(id)}>{t.offlineReview}</Button></li>)}</ul></div>}
      <OfflineRefusedRecords rows={rows.map(r => ({ commandId: r.commandId, ...(r.refusal ? { refusal: r.refusal } : {}), ...(r.rejected ? { rejection: r.rejected } : {}) }))}
        language={language} busy={busy} describe={() => t.completionPredecessorUnavailable} onDiscard={commandId => guard(async () => {
        const row = rows.find(r => r.commandId === commandId); if (row) { await app.discard(row, true); await refresh(app) } })}/>
      {conflict && <section aria-label={t.offlineReview} className="work-order-offline__conflict">
        {completion ? <p>{t.completionConflictNote} {t[`state${conflict.currentState}`]}</p> : <>
          <p>{t.offlineServerValue}: {conflict.server.readings.map(r => `${r.code}=${r.value}`).join(', ') || '—'}</p>
          <p>{t.offlineCapturedValue}: {conflict.captured.readings.map(r => `${r.code}=${r.value}`).join(', ') || '—'}</p>
        </>}
        {conflict.choices.length === 0 ? <p>{t.offlineResolvedOrNotHuman}</p> : <EnterpriseActions align="start" aria-label={t.offlineReview}>
          {conflict.choices.includes('keepServer') && <Button type="button" variant="outline" disabled={busy} onClick={() => void resolve('keepServer')}>{completion ? t.completionKeepServer : t.offlineKeepServer}</Button>}
          {conflict.choices.includes('useCaptured') && <Button type="button" disabled={busy} onClick={() => void resolve('useCaptured')}>{completion ? t.completionRequestAgain : t.offlineUseCaptured}</Button>}
        </EnterpriseActions>}
      </section>}
      <EnterpriseActions align="start" aria-label={t.offlineRevoke}><Button type="button" variant="ghost" disabled={busy || !online} onClick={() => void guard(async () => { await app.revoke(false, new AbortController().signal); setApp(null); handle.current = null; setStatus(t.offlineRevoked) })}>{t.offlineRevoke}</Button></EnterpriseActions>
    </>}
  </section>
}

// OFF-07: completion requests awaiting review, visible to every work order reader of the vessel. Value-free (no requester
// identity, no evidence value). A request is not a completion: the reviewer acts only through Submit evidence / Verify / Close.
export function WorkOrderCompletionRequests({ vessel, workOrder, t, reload = 0 }: { vessel: string; workOrder: string; t: ExecutionCopy; reload?: number }) {
  const [list, setList] = useState<WorkOrderCompletionRequestList | null>(null), [failed, setFailed] = useState(false)
  useEffect(() => {
    const c = new AbortController()
    loadCompletionRequests(vessel, workOrder, c.signal).then(value => { setList(value); setFailed(false) }).catch(() => { if (!c.signal.aborted) setFailed(true) })
    return () => c.abort()
  }, [vessel, workOrder, reload])
  if (failed) return <p className="work-order-hint" role="status">{t.requestsUnavailable}</p>
  // OFF-07 QA #7: explicit loading state; a truncated page says so (first 25 only).
  if (!list) return <p className="work-order-hint" role="status" aria-busy="true" data-state="loading">{t.requestsLoading}</p>
  return <section aria-label={t.requestsHeading} className="work-order-completion-requests">
    <h3>{t.requestsHeading}</h3>
    <p className="work-order-hint">{t.requestsHint}</p>
    {list.hasMore && <p className="work-order-hint" role="note" data-state="has-more">{t.requestsMore}</p>}
    {list.items.length === 0 ? <p>{t.requestsEmpty}</p> : <ul>{list.items.map(item => <li key={item.id}>
      <Badge tone="info">{t.completionRequested}</Badge> {completionEvaluationLabel(item.evaluation, t)}
      {item.requestedByMe && <> · {t.requestsMine}</>}
      {item.executionChangedSince && <> · <Badge tone="warning">{t.requestsChanged}</Badge></>}
      {' '}<time dateTime={item.receivedAt}>{item.receivedAt.slice(0, 16).replace('T', ' ')}</time>
    </li>)}</ul>}
  </section>
}
