import { useEffect, useState, useSyncExternalStore } from 'react'
import { Button } from '../components/ui/button'
import { FormField, RecordFormActions, fieldProps } from '../components/patterns'
import type { Locale } from '../i18n'
import { formatInstant } from '../lib/datetime'
import { ApiError, session as readSession } from './api'
import { mobileCopy } from './MobileInbox'
import { pushApi, type PushStatus } from './push-api'
import { businessProblemMessage, problemText } from './request-problem'
import { dismissInstall, install, installState, onInstallChange, pushSupported, rememberDevice, subscribeBrowser, thisDevice, unsubscribeBrowser } from './pwa'
import './mobile-inbox.css'

// NP-07 My account > Devices and app: install the app, and the devices that receive web push. Without VAPID keys on the server the state is
// NOT_CONFIGURED and nothing can be switched on; a device is never shown as receiving before the server accepted it.
const refusal = (e: unknown, fallback: string) => e instanceof ApiError && e.code !== 'request_failed' && [409, 422].includes(e.status) ? businessProblemMessage(e.code) : problemText(e, fallback)
async function csrf(signal: AbortSignal) {
  const s = await readSession(signal)
  if (!s.authenticated || !s.csrfToken) throw new ApiError(403, 'identity_boundary_changed')
  return s.csrfToken
}

export function DevicesAndApp({ language }: { language: Locale }) {
  return <div className="mobile-inbox" data-testid="devices-and-app"><InstallApp language={language}/><PushDevices language={language}/></div>
}

export function InstallApp({ language }: { language: Locale }) {
  const c = mobileCopy[language]
  const state = useSyncExternalStore(onInstallChange, () => installState(), () => 'unavailable' as const)
  const [, setTick] = useState(0)
  return <section aria-labelledby="install-app-title"><h3 id="install-app-title">{c.installTitle}</h3><p>{c.installIntro}</p>
    {state === 'installed' && <p role="status" data-state="installed">{c.installDone}</p>}
    {state === 'unavailable' && <p data-state="unavailable">{c.installUnavailable}</p>}
    {state === 'dismissed' && <p data-state="dismissed">{c.installDismissed}</p>}
    {(state === 'available' || state === 'dismissed') && <div className="mobile-inbox__actions">
      <Button type="button" className="mobile-inbox__action" onClick={() => void install().then(() => setTick(n => n + 1))}>{c.installButton}</Button>
      {state === 'available' && <Button type="button" variant="outline" className="mobile-inbox__action" onClick={() => dismissInstall()}>{c.installLater}</Button>}
    </div>}
  </section>
}

export function PushDevices({ language }: { language: Locale }) {
  const c = mobileCopy[language]
  const [status, setStatus] = useState<PushStatus | null>(null), [failed, setFailed] = useState(false), [attempt, setAttempt] = useState(0)
  const [label, setLabel] = useState(''), [busy, setBusy] = useState(false), [notice, setNotice] = useState(''), [problem, setProblem] = useState('')
  const [key, setKey] = useState(() => crypto.randomUUID()), [id, setId] = useState(() => crypto.randomUUID()), mine = thisDevice()
  useEffect(() => {
    const controller = new AbortController(); setFailed(false)
    pushApi.status(controller.signal).then(setStatus).catch(() => { if (!controller.signal.aborted) setFailed(true) })
    return () => controller.abort()
  }, [attempt])
  if (failed) return <div role="alert"><p>{c.failed}</p><Button variant="outline" className="mobile-inbox__action" onClick={() => setAttempt(n => n + 1)}>{c.retry}</Button></div>
  if (!status) return <p role="status">{c.loading}</p>
  const labelError = label.trim() !== label || label.length > 80 ? c.labelInvalid : null
  const enable = async () => {
    if (!status.publicKey || busy || labelError) return
    setBusy(true); setProblem(''); setNotice('')
    const signal = AbortSignal.timeout(60000)
    try {
      const browser = await subscribeBrowser(status.publicKey, signal)
      const next = await pushApi.subscribe({ id, ...browser, label: label || null }, await csrf(signal), key, signal)
      rememberDevice(id); setStatus(next); setNotice(c.pushEnabled); setLabel(''); setId(crypto.randomUUID()); setKey(crypto.randomUUID())
    } catch (e) {
      const code = e instanceof Error ? e.message : ''
      setProblem(code === 'push_permission_denied' ? c.pushPermissionDenied : code === 'push_unsupported' || code === 'offline_restart_unavailable' ? c.pushUnsupported : refusal(e, c.failed))
    } finally { setBusy(false) }
  }
  const remove = async (deviceId: string, version: number) => {
    setBusy(true); setProblem(''); setNotice('')
    const signal = AbortSignal.timeout(30000)
    try {
      setStatus(await pushApi.revoke(deviceId, version, await csrf(signal), crypto.randomUUID(), signal))
      if (deviceId === mine) { rememberDevice(null); await unsubscribeBrowser().catch(() => undefined) }
      setNotice(c.deviceRemoved)
    } catch (e) { setProblem(refusal(e, c.failed)) } finally { setBusy(false) }
  }
  const active = status.devices.filter(d => d.state === 'ACTIVE'), ended = status.devices.filter(d => d.state === 'REVOKED')
  return <section aria-labelledby="push-devices-title" data-state={status.state}><h3 id="push-devices-title">{c.pushTitle}</h3><p>{c.pushIntro}</p>
    {notice && <p role="status">{notice}</p>}
    {problem && <p role="alert">{problem}</p>}
    {status.state === 'NOT_CONFIGURED' ? <p role="status" data-state="push-not-configured">{c.pushNotConfigured}</p>
      : !pushSupported() ? <p data-state="push-unsupported">{c.pushUnsupported}</p>
      : <form noValidate onSubmit={e => { e.preventDefault(); void enable() }}>
        <FormField id="push-device-label" label={c.deviceLabel} hint={c.deviceLabelHint} error={labelError} language={language}>
          <input id="push-device-label" value={label} maxLength={80} onChange={e => setLabel(e.target.value)} {...fieldProps('push-device-label', labelError, true)}/>
        </FormField>
        <RecordFormActions language={language} submit={<Button type="submit" className="mobile-inbox__action" disabled={busy}>{c.pushEnable}</Button>}/>
      </form>}
    <h4>{c.devicesTitle}</h4>
    {active.length === 0 ? <p data-state="empty">{c.devicesEmpty}</p> : <ul className="mobile-inbox__list">{active.map(d => <li key={d.id} className="mobile-inbox__card" data-device={d.state}>
      <strong>{d.label ?? c.unnamed}{d.id === mine ? ` · ${c.thisDevice}` : ''}</strong>
      <small>{c.registered}: {formatInstant(d.createdAt, { locale: language })}{d.lastSentAt && <> · {c.lastSent}: {formatInstant(d.lastSentAt, { locale: language })}</>}</small>
      <div className="mobile-inbox__actions"><Button type="button" variant="outline" className="mobile-inbox__action" disabled={busy} onClick={() => void remove(d.id, d.version)}>{c.deviceRemove}</Button></div>
    </li>)}</ul>}
    {ended.length > 0 && <details><summary>{c.devicesEnded} ({ended.length})</summary><ul>{ended.map(d => <li key={d.id} data-device={d.state}>
      {d.label ?? c.unnamed} · {c[`reason_${d.revokeReason!}`]} · {formatInstant(d.revokedAt!, { locale: language })}</li>)}</ul></details>}
  </section>
}
