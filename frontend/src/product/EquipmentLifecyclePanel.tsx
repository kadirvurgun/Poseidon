import { useState } from 'react'
import { formatDay } from '../lib/datetime'
import { Badge, type BadgeTone } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { ApiError, session } from './api'
import { useCommandKey } from './EntityWorkspace'
import { useSavedSteps } from './FormField'
import { changeEquipmentStatus, equipmentState, type Asset, type EquipmentState } from './technical-api'

// MD-04 (docs/analysis/product-ux-gap-20261211.md §3): the equipment lifecycle on the equipment record. Draft is never shown
// as active or green; an unknown stored state is shown as unknown and offers no command. Activation needs code and name
// (the server answers 422 with the missing fields); deactivation and reactivation need a reason (3..500). Equipment is not
// deleted: a record that is not needed is deactivated and stays readable in lists and history.
const copy = localizedCopy('EquipmentLifecyclePanel_tsx_copy')
type Copy = typeof copy['tr']

export const equipmentStateTone = (state: EquipmentState | 'Unknown'): BadgeTone =>
  state === 'Active' ? 'success' : state === 'Draft' ? 'warning' : state === 'Inactive' ? 'neutral' : 'unknown'
export const equipmentStateLabel = (c: Copy, state: EquipmentState | 'Unknown') =>
  state === 'Active' ? c.stateActive : state === 'Draft' ? c.stateDraft : state === 'Inactive' ? c.stateInactive : c.stateUnknown

export function EquipmentStateBadge({ status, language }: { status: string | null | undefined; language: Locale }) {
  const c = copy[language], state = equipmentState(status)
  return <Badge tone={equipmentStateTone(state)} data-equipment-state={state}>{equipmentStateLabel(c, state)}</Badge>
}

function failure(c: Copy, error: unknown): string {
  if (!(error instanceof ApiError)) return c.failed
  if (error.code === 'required_fields_missing') {
    const fields = Object.keys(error.errors).map(key => key === 'code' ? c.fieldCode : key === 'name' ? c.fieldName : key)
    return c.missingFields.replace('{{fields}}', fields.join(', '))
  }
  if (error.code === 'version_conflict') return c.versionConflict
  if (error.code === 'status_unchanged') return c.statusUnchanged
  if (error.code === 'transition_not_allowed') return c.notAllowed
  if (error.status === 400) return c.reasonRequired
  if (error.status === 401 || error.status === 403) return c.forbidden
  if (error.status === 404) return c.notFound
  return c.failed
}

export function EquipmentLifecyclePanel({ vessel, asset, canWrite, disabled, unsaved = false, language, onChanged }: { /** The page holds unsaved entries: the status changes wait for their save. */ unsaved?: boolean;
  vessel: string; asset: Asset; canWrite: boolean; disabled: boolean; language: Locale; onChanged: (asset: Asset) => void
}) {
  const c = copy[language], state = equipmentState(asset.status)
  const [mode, setMode] = useState<'idle' | 'deactivate' | 'reactivate'>('idle')
  const [reason, setReason] = useState('')
  const [reasonError, setReasonError] = useState(false)
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState<{ tone: 'status' | 'alert'; text: string } | null>(null)
  const command = useCommandKey(), saved = useSavedSteps(unsaved)

  const send = async (targetStatus: 'Active' | 'Inactive') => {
    const text = reason.trim()
    const needsReason = state !== 'Draft'
    if (needsReason && (text.length < 3 || text.length > 500)) { setReasonError(true); return }
    const body = { targetStatus, reason: needsReason ? text : null, expectedVersion: asset.version }
    setBusy(true); setMessage(null)
    const controller = new AbortController(), timeout = setTimeout(() => controller.abort(), 15000)
    try {
      const fresh = await session(controller.signal)
      const updated = await changeEquipmentStatus(vessel, asset.id, body, fresh.csrfToken, command.keyFor(`${asset.id}:${JSON.stringify(body)}`), controller.signal)
      command.done(); setMode('idle'); setReason('')
      setMessage({ tone: 'status', text: c.saved })
      onChanged(updated)
    } catch (error) {
      setMessage({ tone: 'alert', text: failure(c, error) })
    } finally { clearTimeout(timeout); setBusy(false) }
  }

  return <section className="equipment-lifecycle" aria-labelledby={`equipment-lifecycle-${asset.id}`}>
    <h3 id={`equipment-lifecycle-${asset.id}`}>{c.title}</h3>
    <p><EquipmentStateBadge status={asset.status} language={language}/>
      {asset.statusChangedAt && state !== 'Draft' && <span> · {c.since.replace('{{date}}', formatDay(asset.statusChangedAt, { locale: language }))}</span>}</p>
    {state === 'Draft' && <p>{c.draftHint}</p>}
    {state === 'Inactive' && <p>{c.inactiveHint}</p>}
    {asset.statusReason && state !== 'Draft' && <dl><div><dt>{c.reason}</dt><dd>{asset.statusReason}</dd></div></dl>}
    {message && <p role={message.tone}>{message.text}</p>}
    {canWrite && mode === 'idle' && state !== 'Unknown' && <div className="vessel-registry__actions">{saved.note}
      {state === 'Draft' && <Button {...saved.step(disabled || busy, () => void send('Active'))}>{c.activate}</Button>}
      {state === 'Active' && <Button variant="outline" {...saved.step(disabled || busy, () => { setMode('deactivate'); setMessage(null) })}>{c.deactivate}</Button>}
      {state === 'Inactive' && <Button variant="outline" {...saved.step(disabled || busy, () => { setMode('reactivate'); setMessage(null) })}>{c.reactivate}</Button>}
    </div>}
    {canWrite && mode !== 'idle' && <div className="equipment-lifecycle__reason">
      <label htmlFor={`equipment-reason-${asset.id}`}>{c.reason}</label>
      <textarea id={`equipment-reason-${asset.id}`} value={reason} maxLength={500} aria-invalid={reasonError || undefined}
        aria-describedby={reasonError ? `equipment-reason-error-${asset.id}` : undefined}
        onChange={e => { setReason(e.target.value); setReasonError(false) }}/>
      {reasonError && <p id={`equipment-reason-error-${asset.id}`} role="alert">{c.reasonRequired}</p>}
      <div className="vessel-registry__actions">{saved.note}
        <Button variant={mode === 'deactivate' ? 'destructive' : 'default'}
          {...saved.step(disabled || busy, () => void send(mode === 'deactivate' ? 'Inactive' : 'Active'))}>{mode === 'deactivate' ? c.deactivate : c.reactivate}</Button>
        <Button variant="outline" disabled={busy} onClick={() => { setMode('idle'); setReason(''); setReasonError(false) }}>{c.cancel}</Button>
      </div>
    </div>}
  </section>
}
