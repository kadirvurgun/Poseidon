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
import { OfflineRefusedError } from './offline-refusal'
import { offlinePolicyChangedCode, offlinePolicyChangedStatus } from './offline-policy-change'
import { ApiError } from './api'
import { permitConflictDiff, permitOfflineOps, permitTerminal, predecessorRejected, projectPermitQueue, PermitRejectedError, PermitToWorkOfflineApplication,
  type PermitOfflineConflict, type PermitPending } from './permit-to-work-offline'

export const permitOfflineCopy = localizedCopy('PermitToWorkOffline_tsx_copy')
type Copy = (typeof permitOfflineCopy)['en']
const opKey = { [permitOfflineOps.create]: 'op_create', [permitOfflineOps.edit]: 'op_edit', [permitOfflineOps.gas]: 'op_gas', [permitOfflineOps.isolation]: 'op_isolation' } as const

// A queued row is never "saved"; a recorded draft row is still a DRAFT and a recorded gas reading / isolation point is
// "captured offline, not verified" whatever the permit state (no row is ever shown in a success tone).
export function permitRowStatus(row: PermitPending): { key: keyof Copy; tone: BadgeTone } {
  if (row.refusal) return { key: 'status_refused', tone: 'danger' }
  if (row.rejection) return { key: 'status_rejected', tone: 'danger' }
  if (!row.outcome) return { key: 'status_queued', tone: 'warning' }
  if (row.outcome.result === 'MaterialConflict') return { key: 'status_conflict', tone: 'danger' }
  if (row.outcome.result === 'ServerRetained') return { key: 'status_retained', tone: 'neutral' }
  return { key: row.capture.operation === permitOfflineOps.gas || row.capture.operation === permitOfflineOps.isolation ? 'status_recorded' : 'status_committed', tone: 'info' }
}
export function permitOfflineFailure(t: Copy, error: unknown) {
  const message = error instanceof Error ? error.message : ''
  return message === 'reauthorization_required_data_retained' ? t.reauthorize : message === 'key_lost_data_retained' ? t.keyLost
    : message === 'offline_permit_number_queued' ? t.numberQueued : message === 'gas_reading_time_invalid' ? t.gasTimeInvalid
      : error instanceof ApiError && error.status === 403 ? t.unavailable : t.failed
}
export function permitRejectionText(t: Copy, rejection: string) {
  return rejection === predecessorRejected ? t.rejectedPredecessor : t.rejected.replace('{{code}}', rejection)
}

// OFF-05 (RAD-001-AC2). The device queue of permit-to-work drafts captured without a connection: preparation (online),
// the encrypted queue with its state, the shared synchronization strip, sending in capture order, and the explicit
// human decision on a conflict. Every workflow step stays online in the workspace.
export function PermitToWorkOfflinePanel({ vessel, language, online, app, rows, labels, onApp, onRows, onSynced }: {
  vessel: string; language: Locale; online: boolean; app: PermitToWorkOfflineApplication | null; rows: PermitPending[]
  labels: Record<string, string>; onApp: (app: PermitToWorkOfflineApplication) => void; onRows: (rows: PermitPending[]) => void; onSynced: () => void
}) {
  const t = permitOfflineCopy[language], id = useId()
  const [busy, setBusy] = useState(false), [status, setStatus] = useState<string | null>(null), [conflict, setConflict] = useState<PermitOfflineConflict | null>(null)
  const [acknowledged, setAcknowledged] = useState(false)
  const refresh = async (value: PermitToWorkOfflineApplication) => onRows(await value.captures())
  const guard = async (action: () => Promise<void>) => {
    setBusy(true); setStatus(null)
    try { await action() }
    catch (error) {
      if (error instanceof OfflineRefusedError) { if (app) await refresh(app).catch(() => undefined); setStatus(offlineRefusalStatus(language)); return }
      if (error instanceof PermitRejectedError) { if (app) await refresh(app).catch(() => undefined); setStatus(t.rejectedStatus); return }
      setStatus(permitOfflineFailure(t, error))
    } finally { setBusy(false) }
  }
  const prepare = () => guard(async () => {
    const value = await PermitToWorkOfflineApplication.prepare(vessel, new AbortController().signal)
    app?.close(); onApp(value); await refresh(value)
    setStatus(t.prepared.replace('{{until}}', formatInstant(new Date(value.context.expiresAt), { locale: language })))
  })
  const sync = () => app && guard(async () => {
    const ledger = await app.sync(new AbortController().signal); await refresh(app)
    // A stopped pass names its reason; unsent records stay queued. Refusals/rejections never hide behind "sent".
    setStatus(ledger.failed === offlinePolicyChangedCode ? offlinePolicyChangedStatus(language) : ledger.failed ? t.syncStopped.replace('{{reason}}', ledger.failed) : ledger.refused > 0 ? offlineRefusalStatus(language) : ledger.rejected > 0 ? t.rejectedStatus
      : ledger.conflicts > 0 ? t.conflictRecorded : ledger.pending > 0 ? t.stillPending : t.synced); onSynced()
  })
  const review = (commandId: string) => app && guard(async () => { setAcknowledged(false); setConflict(await app.conflict(commandId, new AbortController().signal)) })
  const resolve = (choice: 'keepServer' | 'useCaptured') => app && conflict && guard(async () => {
    const child = await app.captureResolution(conflict, choice)
    const row = (await app.captures()).find(r => r.commandId === child.commandId); if (row) await app.replay(row, new AbortController().signal)
    setConflict(null); await refresh(app); setStatus(t.resolutionRecorded); onSynced()
  })
  const queue = projectPermitQueue(rows), counts = offlineSyncCounts(rows.map(r => ({ commandId: r.commandId, outcome: r.outcome, refusal: r.refusal ?? r.rejection })),
    new Set(rows.filter(r => r.capture.parentCommandId && !permitTerminal(r)).map(r => r.capture.parentCommandId!)))
  const lease = app?.leaseState()
  const label = (row: PermitPending) => row.capture.permitNo ?? labels[row.capture.permitId] ?? row.capture.permitId.slice(0, 8)
  const diff = conflict ? permitConflictDiff(conflict) : null
  const cell = (values: string[]) => values.length === 0 ? t.notSet : values.length === 1 ? values[0] : <ul>{values.map((v, i) => <li key={i}>{v}</li>)}</ul>
  return <section className="risk-panel ptw-offline" aria-labelledby={`${id}-heading`} aria-busy={busy} data-testid="ptw-offline">
    <h3 id={`${id}-heading`}>{t.heading}</h3>
    <p className="risk-note">{t.scope}</p>
    <p><Badge tone="warning">{t.unverified}</Badge></p>
    {!app ? <>
      <p className="risk-note">{t.prepareHint}</p>
      <EnterpriseActions align="start"><Button disabled={busy || !online} onClick={() => void prepare()}>{t.prepare}</Button></EnterpriseActions>
    </> : <>
      <OfflineSyncStrip view={{ online, pending: counts.pending, conflicts: counts.conflicts, refused: counts.refused, lastSyncAt: app.context.serverTime }} language={language}/>
      {lease !== 'active' && <StateMessage kind="warning" title={t.reauthorize}/>}
      <h4>{t.queueTitle}</h4>
      {rows.length === 0 ? <p className="risk-note" data-testid="ptw-offline-empty">{t.queueEmpty}</p> :
        <table className="ptw-table" data-testid="ptw-offline-queue"><thead><tr><th>{t.colAction}</th><th>{t.colPermit}</th><th>{t.colCaptured}</th><th>{t.colStatus}</th></tr></thead>
          <tbody>{rows.map(row => { const s = permitRowStatus(row); return <tr key={row.commandId} data-command={row.commandId} data-status={s.key}>
            <td>{row.capture.parentCommandId ? t.resolution : t[opKey[row.capture.operation]]}</td><td>{label(row)}</td>
            <td>{formatInstant(new Date(row.capture.capturedAt), { locale: language })}</td>
            <td><Badge tone={s.tone}>{t[s.key]}</Badge>{(row.capture.operation === permitOfflineOps.gas || row.capture.operation === permitOfflineOps.isolation) && !row.capture.parentCommandId &&
              <> <Badge tone="warning">{t.unverified}</Badge></>}</td></tr> })}</tbody></table>}
      <EnterpriseActions align="start">
        <Button disabled={busy || !online || queue.pending === 0} onClick={() => void sync()}>{t.sync}</Button>
        <Button variant="outline" disabled={busy || !online} onClick={() => void prepare()}>{t.renew}</Button>
      </EnterpriseActions>
      <OfflineRefusedRecords rows={rows} language={language} busy={busy} describe={row => permitRejectionText(t, row.rejection)} onDiscard={commandId => guard(async () => {
        const row = rows.find(r => r.commandId === commandId); if (row) { await app.discard(row, true); await refresh(app) } })}/>
      {queue.conflicts.length > 0 && <ul aria-label={t.conflicts}>{queue.conflicts.map(command => <li key={command}><SystemValue value={command.slice(0, 8)}/>{' '}
        <Button variant="outline" size="sm" disabled={busy || !online} onClick={() => void review(command)}>{t.review}</Button></li>)}</ul>}
      {conflict && <div role="region" aria-label={t.conflictHeading} data-testid="ptw-offline-conflict">
        <h4>{t.conflictHeading}</h4><p>{t.conflictHelp}</p>
        {conflict.captured && diff && (diff.rows.length === 0 ? <p data-testid="ptw-offline-conflict-same">{t.noContentDifference}</p> :
          <table className="ptw-table" data-testid="ptw-offline-conflict-diff"><thead><tr><th scope="col">{t.field}</th><th scope="col">{t.captured}</th><th scope="col">{t.server}</th></tr></thead>
            <tbody>{diff.rows.map(r => <tr key={r.key} data-field={r.key}><th scope="row">{t[`f_${r.key}` as keyof Copy]}</th><td>{cell(r.captured)}</td><td>{cell(r.server)}</td></tr>)}</tbody></table>)}
        {conflict.captured && diff && diff.removals.length > 0 && conflict.choices.includes('useCaptured') && <div role="alert" data-testid="ptw-offline-conflict-removals">
          <p>{t.removalsWarning}</p>
          <ul>{diff.removals.map((r, i) => <li key={i}>{t[`f_${r.key}` as keyof Copy]}: {r.text}</li>)}</ul>
          <label><input type="checkbox" checked={acknowledged} disabled={busy} onChange={event => setAcknowledged(event.target.checked)}/>{t.removalsConfirm}</label>
        </div>}
        {conflict.gas && <p>{t.op_gas}: {conflict.gas.location} · {formatInstant(new Date(conflict.gas.measuredAt), { locale: language })} <Badge tone="warning">{t.unverified}</Badge></p>}
        {conflict.isolation && <p>{t.op_isolation}: {conflict.isolation.description} · {conflict.isolation.method} <Badge tone="warning">{t.unverified}</Badge></p>}
        <EnterpriseActions align="start">{conflict.choices.includes('keepServer') && <Button variant="outline" disabled={busy || !online} onClick={() => void resolve('keepServer')}>{t.keepServer}</Button>}
          {conflict.choices.includes('useCaptured') && <Button disabled={busy || !online || !!diff && diff.removals.length > 0 && !acknowledged} onClick={() => void resolve('useCaptured')}>{t.useCaptured}</Button>}</EnterpriseActions>
        {conflict.choices.length === 0 && <p>{t.noChoice}</p>}
      </div>}
    </>}
    {status && <p role="status" aria-live="polite">{status}</p>}
  </section>
}
