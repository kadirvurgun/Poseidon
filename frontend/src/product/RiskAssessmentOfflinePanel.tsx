import { useId, useState } from 'react'
import { formatInstant } from '../lib/datetime'
import { localizedCopy } from '../i18n/messages'
import type { Locale } from '../i18n'
import { Badge, type BadgeTone } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { SystemValue } from '../components/CodeLabel'
import { EnterpriseActions } from './EnterprisePatterns'
import { OfflineSyncStrip, offlineSyncCounts } from './OfflineSyncStrip'
import { OfflineRefusedRecords, offlineRefusalStatus } from './OfflineRefusalNotice'
import { offlinePolicyChangedStatus } from './offline-policy-change'
import { OfflineRefusedError } from './offline-refusal'
import { ApiError } from './api'
import { businessProblemMessage } from './request-problem'
import { predecessorUnavailable, projectRiskQueue, riskConflictDiff, riskOfflineOps, RiskAssessmentOfflineApplication, type RiskDiffValue, type RiskOfflineConflict,
  type RiskPending } from './risk-assessment-offline'
import type { RiskAssessmentContent } from './risk-api'

export const riskOfflineCopy = localizedCopy('RiskAssessmentOffline_tsx_copy')
export type RiskOfflineCopy = (typeof riskOfflineCopy)['en']
const opKey = { [riskOfflineOps.create]: 'op_create', [riskOfflineOps.edit]: 'op_edit' } as const

// A queued row is never "saved"; a recorded row is still a DRAFT and never approved (no row ever takes a success tone).
export function riskRowStatus(row: RiskPending): { key: keyof RiskOfflineCopy; tone: BadgeTone } {
  if (row.refusal) return { key: 'status_refused', tone: 'danger' }
  if (row.rejected) return { key: 'status_rejected', tone: 'danger' }
  if (!row.outcome) return { key: 'status_queued', tone: 'warning' }
  if (row.outcome.result === 'MaterialConflict') return { key: 'status_conflict', tone: 'danger' }
  if (row.outcome.result === 'ServerRetained') return { key: 'status_retained', tone: 'neutral' }
  return { key: 'status_committed', tone: 'info' }
}
export function riskOfflineFailure(t: RiskOfflineCopy, error: unknown) {
  const message = error instanceof Error ? error.message : ''
  return message === 'reauthorization_required_data_retained' ? t.reauthorize : message === 'key_lost_data_retained' ? t.keyLost
    : message === 'offline_assessment_number_queued' ? t.numberQueued : error instanceof ApiError && error.status === 403 ? t.unavailable : t.failed
}
export function rejectedText(t: RiskOfflineCopy, code: string, language: Locale) {
  return code === predecessorUnavailable ? t.predecessorUnavailable : businessProblemMessage(code, language)
}

// OFF-06 (RAD-001-AC3). The device queue of risk assessment drafts captured without a connection: preparation (online), the
// encrypted queue with its state, the shared synchronization strip, sending in capture order, records the server rejected
// (explicit keep/discard, or capture again), and the explicit human decision on a conflict with a full field diff.
// Submit, approval, return, amendment and acknowledgement stay online in the workspace.
// QA OFF-06 #4: a rejected record is never only "discard": its captured content can be read here and reopened as a new draft.
export function RiskAssessmentOfflinePanel({ vessel, language, online, app, rows, labels, onApp, onRows, onSynced, onReopen }: {
  vessel: string; language: Locale; online: boolean; app: RiskAssessmentOfflineApplication | null; rows: RiskPending[]
  labels: Record<string, string>; onApp: (app: RiskAssessmentOfflineApplication) => void; onRows: (rows: RiskPending[]) => void; onSynced: () => void
  onReopen?: (row: RiskPending) => void
}) {
  const t = riskOfflineCopy[language], id = useId()
  const [busy, setBusy] = useState(false), [status, setStatus] = useState<string | null>(null), [conflict, setConflict] = useState<RiskOfflineConflict | null>(null)
  const [confirmDiscard, setConfirmDiscard] = useState(false), [confirmOverwrite, setConfirmOverwrite] = useState(false)
  const refresh = async (value: RiskAssessmentOfflineApplication) => onRows(await value.captures())
  const guard = async (action: () => Promise<void>) => {
    setBusy(true); setStatus(null)
    try { await action() }
    catch (error) {
      if (app) await refresh(app).catch(() => undefined)
      if (error instanceof OfflineRefusedError) { setStatus(offlineRefusalStatus(language)); return }
      setStatus(error instanceof ApiError && error.status >= 400 && error.status < 500 && error.code ? rejectedText(t, error.code, language) : riskOfflineFailure(t, error))
    } finally { setBusy(false) }
  }
  const prepare = () => guard(async () => {
    const value = await RiskAssessmentOfflineApplication.prepare(vessel, new AbortController().signal)
    app?.close(); onApp(value); await refresh(value)
    setStatus(t.prepared.replace('{{until}}', formatInstant(new Date(value.context.expiresAt), { locale: language })))
  })
  const sync = () => app && guard(async () => {
    const ledger = await app.sync(new AbortController().signal); await refresh(app)
    setStatus(ledger.policyChanged ? offlinePolicyChangedStatus(language) : ledger.refused > 0 ? offlineRefusalStatus(language) : ledger.rejected > 0 ? t.rejectedRecorded : ledger.conflicts > 0 ? t.conflictRecorded
      : ledger.pending > 0 ? t.stillPending : t.synced); onSynced()
  })
  const review = (commandId: string) => app && guard(async () => { setConfirmOverwrite(false); setConflict(await app.conflict(commandId, new AbortController().signal)) })
  const resolve = (choice: 'keepServer' | 'useCaptured') => app && conflict && guard(async () => {
    const child = await app.captureResolution(conflict, choice)
    const row = (await app.captures()).find(r => r.commandId === child.commandId); if (row) await app.replay(row, new AbortController().signal)
    setConflict(null); await refresh(app); setStatus(t.resolutionRecorded); onSynced()
  })
  const queue = projectRiskQueue(rows), counts = offlineSyncCounts(rows.map(r => ({ commandId: r.commandId, outcome: r.outcome, refusal: r.refusal ?? r.rejected })),
    new Set(rows.filter(r => r.capture.parentCommandId).map(r => r.capture.parentCommandId!)))
  const lease = app?.leaseState(), rejected = rows.filter(r => r.rejected)
  const label = (row: RiskPending) => row.capture.assessmentNo ?? labels[row.capture.assessmentId] ?? row.capture.assessmentId.slice(0, 8)
  const diff = conflict ? riskConflictDiff(conflict) : [], overwrites = diff.filter(d => d.overwritesServer)
  const show = (v: RiskDiffValue) => v === undefined ? t.absent : v === null ? t.notSet : v
  return <section className="risk-panel risk-offline" aria-labelledby={`${id}-heading`} aria-busy={busy} data-testid="risk-offline">
    <h3 id={`${id}-heading`}>{t.heading}</h3>
    <p className="risk-note">{t.scope}</p>
    {!app ? <>
      <p className="risk-note">{t.prepareHint}</p>
      <EnterpriseActions align="start"><Button disabled={busy || !online} onClick={() => void prepare()}>{t.prepare}</Button></EnterpriseActions>
    </> : <>
      <OfflineSyncStrip view={{ online, pending: counts.pending, conflicts: counts.conflicts, refused: counts.refused, lastSyncAt: app.context.serverTime }} language={language}/>
      {lease !== 'active' && <StateMessage kind="warning" title={t.reauthorize}/>}
      <h4>{t.queueTitle}</h4>
      {rows.length === 0 ? <p className="risk-note" data-testid="risk-offline-empty">{t.queueEmpty}</p> :
        <table className="risk-offline-table" data-testid="risk-offline-queue"><thead><tr><th scope="col">{t.colAction}</th><th scope="col">{t.colAssessment}</th><th scope="col">{t.colCaptured}</th><th scope="col">{t.colStatus}</th></tr></thead>
          <tbody>{rows.map(row => { const s = riskRowStatus(row); return <tr key={row.commandId} data-command={row.commandId} data-status={s.key}>
            <td>{row.capture.parentCommandId ? t.resolution : t[opKey[row.capture.operation]]}</td><td>{label(row)}</td>
            <td>{formatInstant(new Date(row.capture.capturedAt), { locale: language })}</td>
            <td><Badge tone={s.tone}>{t[s.key]}</Badge></td></tr> })}</tbody></table>}
      <EnterpriseActions align="start">
        <Button disabled={busy || !online || queue.pending === 0} onClick={() => void sync()}>{t.sync}</Button>
        <Button variant="outline" disabled={busy || !online} onClick={() => void prepare()}>{t.renew}</Button>
      </EnterpriseActions>
      <OfflineRefusedRecords rows={rows} language={language} busy={busy} onDiscard={commandId => guard(async () => {
        const row = rows.find(r => r.commandId === commandId); if (row) { await app.discard(row, true); await refresh(app) } })}/>
      {rejected.length > 0 && <section aria-label={t.rejectedTitle} data-testid="risk-offline-rejected">
        <h4>{t.rejectedTitle}</h4><p className="risk-note">{t.rejectedHelp}</p>
        <ul>{rejected.map(row => <li key={row.commandId} data-rejected={row.rejected}>
          <SystemValue value={label(row)}/> <p role="alert">{rejectedText(t, row.rejected!, language)}</p>
          {row.capture.content && <details data-testid="risk-offline-captured"><summary>{t.viewCaptured}</summary><CapturedContent content={row.capture.content} t={t}/></details>}
          <EnterpriseActions align="start">
            {onReopen && row.capture.content && <Button type="button" variant="outline" disabled={busy} onClick={() => onReopen(row)}>{t.reopen}</Button>}
            {row.rejected === predecessorUnavailable && <Button type="button" variant="outline" disabled={busy || lease !== 'active'}
              onClick={() => void guard(async () => { await app.rebase(row); await refresh(app); setStatus(t.rebased) })}>{t.rebase}</Button>}
            <Button type="button" variant="outline" disabled={busy || !confirmDiscard}
              onClick={() => void guard(async () => { await app.discard(row, true); setConfirmDiscard(false); await refresh(app) })}>{t.discard}</Button>
          </EnterpriseActions>
        </li>)}</ul>
        <label htmlFor={`${id}-discard`}><input id={`${id}-discard`} type="checkbox" checked={confirmDiscard} disabled={busy} onChange={e => setConfirmDiscard(e.target.checked)}/>{t.discardConfirm}</label>
      </section>}
      {queue.conflicts.length > 0 && <ul aria-label={t.conflicts}>{queue.conflicts.map(command => <li key={command}><SystemValue value={command.slice(0, 8)}/>{' '}
        <Button variant="outline" size="sm" disabled={busy || !online} onClick={() => void review(command)}>{t.review}</Button></li>)}</ul>}
      {conflict && <div role="region" aria-label={t.conflictHeading} data-testid="risk-offline-conflict">
        <h4>{t.conflictHeading}</h4><p>{t.conflictHelp}</p>
        <table className="risk-offline-table" data-testid="risk-offline-diff"><thead><tr><th scope="col">{t.field}</th><th scope="col">{t.base}</th><th scope="col">{t.captured}</th><th scope="col">{t.server}</th></tr></thead>
          <tbody>{diff.map(d => <tr key={d.key} data-key={d.key} data-overwrites={d.overwritesServer || undefined}>
            <th scope="row">{[d.hazard && `${t.f_hazard}: ${d.hazard}`, d.control && `${t.f_control}: ${d.control}`, t[('f_' + d.field) as keyof RiskOfflineCopy]].filter(Boolean).join(' · ')}
              {d.overwritesServer && <> <Badge tone="warning">{t.overwrites}</Badge></>}</th>
            <td>{show(d.base)}</td><td>{show(d.captured)}</td><td>{show(d.server)}</td></tr>)}</tbody></table>
        {overwrites.length > 0 && conflict.choices.includes('useCaptured') && <>
          <StateMessage kind="warning" title={t.overwriteWarning.replace('{{count}}', String(overwrites.length))} data-testid="risk-offline-overwrite"/>
          <label htmlFor={`${id}-overwrite`}><input id={`${id}-overwrite`} type="checkbox" checked={confirmOverwrite} disabled={busy} onChange={e => setConfirmOverwrite(e.target.checked)}/>{t.overwriteConfirm}</label>
        </>}
        <EnterpriseActions align="start">{conflict.choices.includes('keepServer') && <Button variant="outline" disabled={busy || !online} onClick={() => void resolve('keepServer')}>{t.keepServer}</Button>}
          {conflict.choices.includes('useCaptured') && <Button disabled={busy || !online || overwrites.length > 0 && !confirmOverwrite} onClick={() => void resolve('useCaptured')}>{t.useCaptured}</Button>}</EnterpriseActions>
        {conflict.choices.length === 0 && <p>{t.noChoice}</p>}
      </div>}
    </>}
    {status && <p role="status" aria-live="polite">{status}</p>}
  </section>
}

// Read-only view of captured offline content (title, hazards, control measures and their stated effectiveness).
function CapturedContent({ content, t }: { content: RiskAssessmentContent; t: RiskOfflineCopy }) {
  return <dl className="risk-facts">
    <dt>{t.f_title}</dt><dd>{content.title ?? t.notSet}</dd>
    {content.hazards.map(h => <div key={h.id}><dt>{t.f_hazard}</dt><dd>{h.description || t.notSet}
      {h.controls.length > 0 && <ul>{h.controls.map(c => <li key={c.id}>{t.f_control}: {c.description || t.notSet} · {t.f_effectiveness}: <SystemValue value={c.effectiveness ?? 'UNKNOWN'}/></li>)}</ul>}</dd></div>)}
  </dl>
}

// The frozen online commands whose outcome is unknown (connection lost, reload, tab closed). Each is the same command with the
// same key: sending it again cannot apply it twice. Never shown as saved. QA OFF-06 #6: every entry names its action, its
// assessment and when it was frozen; a workflow decision (submit, approve, return, amend, acknowledge, dispute) is sent again
// only after the person re-confirms that exact decision; each entry is sent or discarded on its own.
export type RiskOutboxItem = { key: string; text: string; decision: boolean; assessment: string | null; storedAt: string }
export function RiskOutboxNotice({ language, busy, online, entries, onSend, onDiscard }: { language: Locale; busy: boolean; online: boolean; entries: RiskOutboxItem[]
  onSend: (key: string) => void; onDiscard: (key: string) => void }) {
  const t = riskOfflineCopy[language]
  return <StateMessage kind="warning" title={t.outboxTitle} data-testid="risk-outbox">
    <p>{t.outboxHelp}</p><p className="risk-note">{t.outboxExpiry}</p>
    <ul>{entries.map(e => <OutboxEntry key={e.key} entry={e} t={t} language={language} busy={busy} online={online} onSend={onSend} onDiscard={onDiscard}/>)}</ul>
  </StateMessage>
}
function OutboxEntry({ entry, t, language, busy, online, onSend, onDiscard }: { entry: RiskOutboxItem; t: RiskOfflineCopy; language: Locale; busy: boolean; online: boolean
  onSend: (key: string) => void; onDiscard: (key: string) => void }) {
  const id = useId(), [confirm, setConfirm] = useState(false), [decision, setDecision] = useState(false)
  const assessment = entry.assessment ?? t.outboxNoNumber
  return <li data-outbox={entry.key} data-decision={entry.decision || undefined}>
    <p><strong>{entry.text}</strong> · {assessment} · {t.outboxFrozenAt.replace('{{time}}', formatInstant(new Date(entry.storedAt), { locale: language }))}</p>
    {entry.decision && <label htmlFor={`${id}-decision`}><input id={`${id}-decision`} type="checkbox" checked={decision} disabled={busy} onChange={e => setDecision(e.target.checked)}/>
      {t.outboxConfirmDecision.replace('{{action}}', entry.text).replace('{{assessment}}', assessment)}</label>}
    <EnterpriseActions align="start">
      <Button disabled={busy || !online || entry.decision && !decision} onClick={() => onSend(entry.key)}>{`${t.outboxSend}: ${entry.text}`}</Button>
      <Button variant="outline" disabled={busy || !confirm} onClick={() => onDiscard(entry.key)}>{t.outboxDiscard}</Button>
      <label htmlFor={`${id}-confirm`}><input id={`${id}-confirm`} type="checkbox" checked={confirm} disabled={busy} onChange={e => setConfirm(e.target.checked)}/>{t.outboxDiscardConfirm}</label>
    </EnterpriseActions>
  </li>
}
