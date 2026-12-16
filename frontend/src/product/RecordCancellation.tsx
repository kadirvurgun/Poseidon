import { useCallback, useState, type ReactNode } from 'react'
import { DateTimeText } from '../components/DateTimeText'
import { Badge } from '../components/ui/badge'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { request } from './api'
import { bool, decodeHr, guid, int, nul, one, rec, text, time, type HrCommand } from './hr-api'
import { hrCopy, HrForm, HrNotice, reasonField, useHrCommand, useHrData, type HrCopy } from './hr-shared'
import './record-cancellation.css'

// UX-OPS-REMOVE (PO 15.12.2026): an operational record is never deleted. "Sil" is an audited cancellation with a reason, offered only for a
// draft or open record the server says may be cancelled; the record and its history stay readable and take no further step.
export const cancelModules = ['work-orders', 'defects', 'noon-reports', 'deck-daily-logs', 'engine-daily-logs', 'watch-handovers', 'port-activity-sof', 'fuel-bunker-logs', 'operational-downtime'] as const
export type CancelModule = typeof cancelModules[number]
const refusals = ['record_cancelled', 'work_order_released', 'work_already_recorded', 'defect_lifecycle_started', 'defect_restricts_vessel', 'record_signed', 'record_reviewed', 'record_finalized', 'record_in_review', 'record_has_evidence', 'record_in_use'] as const
type Cancellation = { recordRevision: number; reason: string; actorId: string; byCurrentActor: boolean; cancelledAt: string }
export type CancellationView = { recordId: string; vesselId: string; module: string; version: number; canCancel: boolean; refusal: typeof refusals[number] | null; cancellation: Cancellation | null }
const view = rec<CancellationView>({ recordId: guid, vesselId: guid, module: one(['WorkOrder', 'Defect', 'Noon', 'Deck', 'Engine', 'WatchHandover', 'Port', 'Fuel', 'Downtime']), version: int, canCancel: bool, refusal: nul(one(refusals)),
  cancellation: nul(rec<Cancellation>({ recordRevision: int, reason: text, actorId: guid, byCurrentActor: bool, cancelledAt: time })) })
const path = (vessel: string, module: CancelModule, id: string) => `vessels/${encodeURIComponent(vessel)}/record-cancellations/${module}/${encodeURIComponent(id)}`
export const cancellationApi = {
  // A cancelled record is never offered again, and an offer never comes with a refusal.
  read: async (vessel: string, module: CancelModule, id: string, signal: AbortSignal): Promise<CancellationView> => decodeHr(view, await request<unknown>(path(vessel, module, id), signal),
    v => v.recordId.toLowerCase() === id.toLowerCase() && v.vesselId.toLowerCase() === vessel.toLowerCase() && (v.cancellation !== null) === (v.refusal === 'record_cancelled') && (!v.canCancel || v.refusal === null)),
  send: async (command: HrCommand, csrf: string, signal: AbortSignal): Promise<{ id: string }> => {
    const done = await request<unknown>(command.path, signal, { method: command.method, headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': command.key }, body: JSON.stringify(command.body) })
    return decodeHr(rec<{ id: string; revision: number; version: number; replayed: boolean }>({ id: guid, revision: int, version: int, replayed: bool }), done)
  },
}
export const cancelCopy = localizedCopy('RecordCancellation_tsx_copy')
export const cancelLabel = (language: Locale) => cancelCopy[language].cancel
export const CancelledBadge = ({ language }: { language: Locale }) => <Badge tone="danger" data-status="CANCELLED">{cancelCopy[language].cancelled}</Badge>

/** The cancellation of one record on its own page: its state, the entry for the title row, and the form or the banner to show. */
export function useRecordCancellation({ vessel, module, id, version, language, open, show, onDone }: {
  /** null: no saved record is open, so nothing is read. */
  vessel: string | null; module: CancelModule; id: string | null; version: number | undefined; language: Locale
  /** The cancel form is the address of the page; `show` opens it. */
  open: boolean; show: () => void; onDone: () => void
}): { cancelled: boolean; remove: { label: string; run: () => void } | null; node: ReactNode } {
  const t = { ...hrCopy[language], ...cancelCopy[language] } as HrCopy, c = cancelCopy[language], [round, setRound] = useState(0), reading = vessel !== null && id !== null
  const state = useHrData<CancellationView | null>(`${module}:${vessel}:${id}:${version ?? ''}:${round}`, signal => reading ? cancellationApi.read(vessel, module, id, signal) : Promise.resolve(null))
  const again = () => setRound(n => n + 1), done = useCallback(() => { setRound(n => n + 1); onDone() }, [onDone])
  const command = useHrCommand(null, !navigator.onLine, done, cancellationApi.send)
  const data = state.data?.recordId.toLowerCase() === id?.toLowerCase() ? state.data : null, offer = !!data?.canCancel
  const send = (reason: string | null) => { if (data && reason && vessel && id) void command.run({ key: crypto.randomUUID(), method: 'POST', path: path(vessel, module, id), body: { expectedVersion: data.version, reason } }) }
  const banner = data?.cancellation, unsettled = !!command.retained && command.notice === 'uncertain'
  const node = !reading ? null : <>
    {banner && <section className="record-cancelled" role="note" data-state="cancelled" aria-label={c.cancelled}><p><CancelledBadge language={language}/> {c.cancelledAt}: <DateTimeText value={banner.cancelledAt}/>{banner.byCurrentActor && <> ({c.byYou})</>}</p>
      <p>{c.cancelReason}: <bdi>{banner.reason}</bdi></p></section>}
    {command.notice !== 'done' && <HrNotice t={t} cmd={command} offline={!navigator.onLine} reload={again}/>}
    {open && !banner && (data?.refusal ? <p role="alert" data-code={data.refusal}>{c[`code_${data.refusal}`]}</p>
      : offer && <><p role="note">{c.keeps}</p><HrForm open t={t} id={`cancel-${id}`} label={c.cancel} submit={c.cancel} disabled={command.busy || unsettled || !navigator.onLine}
        fields={[{ ...reasonField(t), label: c.cancelReason, kind: 'area', max: 1000 }]} onSubmit={v => send(v.reason)}/></>)}
  </>
  return { cancelled: !!banner, remove: offer && !open ? { label: c.cancel, run: show } : null, node }
}
