import { useCallback, useEffect, useState, type ReactNode } from 'react'
import { localizedCopy } from '../i18n/messages'
import type { Locale } from '../i18n'
import { Button } from '../components/ui/button'
import { EnterpriseActions } from './EnterprisePatterns'
import { ApiError, session } from './api'
import { CameraCapture } from './CameraCapture'
import { filePage } from './file-api'
import { formatInstant, fromLocalInputValue, toLocalInputValue } from '../lib/datetime'
import { hasPresentationText } from '../i18n/presentation'
import { businessProblemMessage } from './request-problem'
import { PersonRef } from './person-directory'
import { useAttempt, useLoad } from './pms-hooks'
import * as photo from './photo-reading-api'
import './pms-panels.css'

// RAD-007-S1 "Sayaç fotoğrafından okuma taslağı": photo → secure vessel file → draft → AI read → a named person confirms (or corrects)
// the value or rejects the draft. The suggestion is never a reading and is never styled as ready/green: it carries the neutral/warning
// badge "AI suggestion — not verified" until a person decides. An unreadable or failed answer shows no value at all.
export const photoCopy = localizedCopy('PhotoReadingPanel_tsx_copy')
// The measurement screen's words (reading-rule refusals, access and reload), read without importing PmsPanels (which shows this panel).
const pmsCopy = localizedCopy('PmsWorkspace_tsx_copy')
type Copy = (typeof photoCopy)[Locale]
type PmsCopy = (typeof pmsCopy)[Locale]
const photoTypes = ['image/jpeg', 'image/png']

const word = (t: Copy, key: string) => typeof t[key as keyof Copy] === 'string' ? t[key as keyof Copy] as string : null
// A refusal reads this screen's sentence, then the measurement screen's (reading rules such as a counter going back), then the shared one.
export function photoRefusal(t: Copy, p: PmsCopy, code: string | null | undefined) {
  if (!code) return t.e_generic
  const pmsWord = typeof p[('e_' + code) as keyof PmsCopy] === 'string' ? p[('e_' + code) as keyof PmsCopy] as string : null
  return word(t, 'e_' + code) ?? pmsWord ?? (hasPresentationText('problem.codes.' + code) ? businessProblemMessage(code) : t.e_generic)
}
const stateTone = (state: string) => state === 'CONFIRMED' ? 'recorded' : state === 'SUGGESTED' || state === 'PENDING' ? 'open' : state === 'REJECTED' || state === 'EXPIRED' ? 'muted' : 'warning'
function StateBadge({ t, state }: { t: Copy; state: string }) {
  return <span className={`pms-badge pms-badge-${stateTone(state)}`} data-state={state}>{word(t, 'st_' + state) ?? state}</span>
}
function Field({ name, children }: { name: string; children: ReactNode }) {
  return <label className="pms-field"><span>{name}</span>{children}</label>
}
function useOnline() {
  const [online, setOnline] = useState(() => typeof navigator === 'undefined' || navigator.onLine !== false)
  useEffect(() => {
    const update = () => setOnline(navigator.onLine !== false)
    window.addEventListener('online', update); window.addEventListener('offline', update)
    return () => { window.removeEventListener('online', update); window.removeEventListener('offline', update) }
  }, [])
  return online
}
const newer = (a: photo.PhotoDraft | null, b: photo.PhotoDraft | undefined) => !a ? b ?? null : !b ? a : b.revision >= a.revision ? b : a

export function PhotoReadingPanel({ vessel, point, pointCode, language, onChanged, onClose }: {
  vessel: string; point: string; pointCode: string; language: Locale; onChanged?: () => void; onClose?: () => void
}) {
  const t = photoCopy[language], p = pmsCopy[language], online = useOnline()
  const loader = useLoad(useCallback((signal: AbortSignal) => photo.readPhotoDrafts(vessel, point, signal), [vessel, point]), `${vessel}/${point}/photo`)
  const page = loader.value
  const wantsFiles = !!page && page.canRequest && page.visionEnabled && page.pointSource === 'MANUAL'
  const files = useLoad(useCallback((signal: AbortSignal) => wantsFiles ? filePage(vessel, 0, signal) : Promise.resolve(null), [vessel, wantsFiles]), `${vessel}/files/${wantsFiles}`)
  const [picked, setPicked] = useState<File | null>(null), [cameraKey, setCameraKey] = useState(0)
  const [flow, setFlow] = useState<'upload' | 'read' | null>(null), [flowCode, setFlowCode] = useState<string | null>(null)
  const [active, setActive] = useState<photo.PhotoDraft | null>(null), [decided, setDecided] = useState<'confirmed' | 'rejected' | null>(null)
  const command = useAttempt(() => { loader.reload(); onChanged?.() })

  // Asks the AI service about a draft that has no answer yet (also a draft left PENDING by a busy service).
  const askDraft = async (draft: photo.PhotoDraft, csrf: string, signal: AbortSignal) => {
    setFlow('read')
    setActive((await photo.readPhotoDraft(vessel, point, draft.id, { expectedVersion: draft.version }, csrf, signal)).draft)
  }
  const run = async (job: (csrf: string, signal: AbortSignal) => Promise<void>) => {
    if (flow || command.busy) return
    if (!navigator.onLine) { setFlowCode('offline'); return }
    setFlowCode(null); setDecided(null); command.clear()
    const limit = new AbortController(), timer = setTimeout(() => limit.abort(), 120000)
    try {
      const s = await session(limit.signal)
      if (!s.authenticated || !s.csrfToken) throw new ApiError(403, 'permission_denied')
      await job(s.csrfToken, limit.signal)
    } catch (e) { setFlowCode(e instanceof ApiError ? e.status === 0 ? 'unknown' : e.code : 'generic') }
    finally { clearTimeout(timer); setFlow(null); loader.reload() }
  }
  const start = () => { const file = picked; if (!file) { setFlowCode('no_photo'); return }
    void run(async (csrf, signal) => {
      setFlow('upload')
      const stored = await photo.uploadPointPhoto(vessel, file, csrf, signal)
      const created = await photo.createPhotoDraft(vessel, point, { id: crypto.randomUUID(), fileId: stored.id }, crypto.randomUUID(), csrf, signal)
      setActive(created.draft); setPicked(null); setCameraKey(n => n + 1)
      await askDraft(created.draft, csrf, signal)
    }) }

  const head = <><h4>{t.title} · {pointCode}</h4><p className="pms-boundary">{t.intro}</p></>
  const close = onClose && <EnterpriseActions align="start" aria-label={t.title}><Button type="button" variant="ghost" size="sm" onClick={onClose}>{t.close}</Button></EnterpriseActions>
  if (!page) return <section className="pms-panel photo-reading" aria-label={t.title} data-testid="photo-reading">{head}
    {loader.issue ? <p role="alert">{loader.issue === 'offline' ? t.offline : loader.issue === 'forbidden' ? p.forbidden : t.loadFailed}
      {loader.issue !== 'offline' && <> <Button type="button" variant="outline" size="sm" onClick={loader.reload}>{p.reload}</Button></>}</p>
      : <p role="status">{t.loading}</p>}{close}</section>
  if (!page.canRequest && !page.canDecide) return <section className="pms-panel photo-reading" aria-label={t.title} data-testid="photo-reading">{head}<p role="note">{p.forbidden}</p>{close}</section>

  const shown = active ? newer(active, page.items.find(d => d.id === active.id)) : null
  const fileReady = files.value && files.value.available && files.value.canWrite
  const askable = page.canRequest && page.visionEnabled && page.pointSource === 'MANUAL'
  const blocked = !online ? t.offline : page.pointSource !== 'MANUAL' ? t.notManual : !page.providerReady ? t.noProvider : !page.visionEnabled ? t.visionOff : !page.canRequest ? t.noRequestRight : null
  const decide = (draft: photo.PhotoDraft, kind: 'confirm' | 'reject', body: string) => {
    setFlowCode(null); setDecided(null)
    void command.run(command.pending() ? null : { path: kind === 'confirm' ? photo.confirmPath(vessel, point, draft.id) : photo.rejectPath(vessel, point, draft.id), key: crypto.randomUUID(), body },
      () => { setDecided(kind === 'confirm' ? 'confirmed' : 'rejected'); setActive(null) })
  }
  const commandText = command.issue === 'offline' ? t.offline : command.issue === 'forbidden' ? p.forbidden : command.issue === 'conflict' ? photoRefusal(t, p, command.code ?? 'version_conflict')
    : command.issue === 'unknown' ? t.e_unknown : command.issue ? photoRefusal(t, p, command.code) : null
  const flowText = !flowCode ? null : flowCode === 'offline' ? t.offline : flowCode === 'no_photo' ? t.noPhoto : flowCode === 'unknown' ? t.e_unknown : photoRefusal(t, p, flowCode)

  return <section className="pms-panel photo-reading" aria-label={t.title} data-testid="photo-reading">{head}
    {blocked && <p role="note" className="photo-reading__note" data-blocked={!online ? 'offline' : page.visionEnabled ? 'rights' : 'vision'}>{blocked}</p>}
    {askable && <div className="photo-reading__capture">
      <p className="pms-boundary">{t.photoHint}</p>
      {files.value === null && !files.issue ? <p role="status">{t.loading}</p> : !fileReady ? <p role="note">{t.filesUnavailable}</p>
        : <CameraCapture key={cameraKey} language={language} allowedTypes={files.value!.allowedTypes.filter(x => photoTypes.includes(x))} maxBytes={files.value!.maxBytes}
          disabled={!!flow || !online} onPhoto={setPicked} keepAllowed={false}/>}
      <EnterpriseActions align="start" aria-label={t.title}>
        <Button type="button" disabled={!online || !!flow || command.busy || !fileReady} aria-describedby={!online ? 'photo-reading-offline' : undefined} onClick={start}>{t.readPhoto}</Button>
      </EnterpriseActions>
      {!online && <small id="photo-reading-offline">{t.offline}</small>}
    </div>}
    {flow && <p role="status">{flow === 'upload' ? t.uploading : t.reading}</p>}
    {flowText && <p role="alert">{flowText}</p>}
    {commandText && <div role="alert" className="pms-banner"><p>{commandText}</p>
      {command.issue === 'unknown' ? <span>{t.retryHint}</span> : <Button type="button" variant="outline" size="sm" onClick={() => { command.clear(); loader.reload() }}>{p.reload}</Button>}</div>}
    {decided && <p role="status">{decided === 'confirmed' ? t.confirmed : t.rejected}</p>}
    {shown && <DraftCard key={`${shown.id}:${shown.version}`} draft={shown} page={page} t={t} language={language} busy={!!flow || command.busy} online={online} unknown={command.issue === 'unknown'}
      onAsk={askable ? () => void run((csrf, signal) => askDraft(shown, csrf, signal)) : undefined}
      onConfirm={(value, measuredAt, reason) => decide(shown, 'confirm', photo.confirmBody({ expectedVersion: shown.version, value, measuredAt, reason }))}
      onReject={reason => decide(shown, 'reject', photo.rejectBody({ expectedVersion: shown.version, reason }))}/>}
    <h5>{t.recent}</h5>
    {!page.items.length ? <p>{t.empty}</p> : <ul className="pms-list photo-reading__list">{page.items.map(d => <li key={d.id} data-state={d.state} aria-current={shown?.id === d.id || undefined}>
      <StateBadge t={t} state={d.state}/>{' '}
      <span>{t.requestedAt}: {formatInstant(d.requestedAt, { locale: language })}</span>
      {d.suggestedValue !== null && d.state !== 'CONFIRMED' && <span> · {t.suggested}: {d.suggestedValue} {d.suggestedUnit ?? page.pointUnit} <span className="pms-badge pms-badge-warning">{t.aiBadge}</span></span>}
      {d.decidedBy && <small> · {t.decidedBy}: <PersonRef id={d.decidedBy}/>{d.decisionReason && <> · {d.decisionReason}</>}</small>}
      {photo.canRejectState(d.state) && shown?.id !== d.id && <> <Button type="button" variant="outline" size="sm" onClick={() => { setActive(d); setDecided(null) }}>{t.review}</Button></>}
    </li>)}</ul>}
    {close}
  </section>
}

function DraftCard({ draft, page, t, language, busy, online, unknown, onAsk, onConfirm, onReject }: {
  draft: photo.PhotoDraft; page: photo.PhotoPage; t: Copy; language: Locale; busy: boolean; online: boolean; unknown: boolean
  onAsk?: () => void; onConfirm: (value: string, measuredAt: string, reason: string | null) => void; onReject: (reason: string) => void
}) {
  const read = draft.state === 'SUGGESTED' && draft.readStatus === 'READ' && draft.suggestedValue !== null
  // The value field starts empty: the stored value is the person's, never the service's; the suggestion enters it only on the person's click.
  const [value, setValue] = useState(''), [measuredAt, setMeasuredAt] = useState(() => toLocalInputValue(draft.requestedAt)), [reason, setReason] = useState('')
  const unitMismatch = !!draft.suggestedUnit && draft.suggestedUnit !== page.pointUnit
  const decidable = page.canDecide && photo.canConfirmState(draft.state), rejectable = page.canDecide && photo.canRejectState(draft.state)
  const at = fromLocalInputValue(measuredAt)
  const missing = draft.state === 'UNREADABLE' ? draft.readStatus === 'NOT_PRESENT' ? t.notPresent : t.unreadable : draft.state === 'FAILED' ? t.failed : null
  return <article className="photo-reading__card" data-state={draft.state} data-testid="photo-draft" aria-label={t.draft}>
    <p><span className="pms-badge pms-badge-warning" data-testid="ai-badge">{t.aiBadge}</span> <StateBadge t={t} state={draft.state}/></p>
    <dl className="pms-facts">
      <div><dt>{t.photoRef}</dt><dd>{t.photoRefText.replace('{{id}}', draft.fileId.slice(0, 8)).replace('{{revision}}', String(draft.fileRevision))}</dd></div>
      <div><dt>{t.requestedAt}</dt><dd>{formatInstant(draft.requestedAt, { locale: language })}</dd></div>
      <div><dt>{t.expiresAt}</dt><dd>{formatInstant(draft.expiresAt, { locale: language })}</dd></div>
      {read && <div><dt>{t.suggested}</dt><dd data-testid="suggested-value">{draft.suggestedValue} {draft.suggestedUnit ?? page.pointUnit}</dd></div>}
      {read && draft.confidence !== null && <div><dt>{t.confidence}</dt><dd>{Math.round(draft.confidence * 100)}%</dd></div>}
    </dl>
    {read && draft.lowConfidence && <p role="note" className="photo-reading__warning" data-low-confidence="true">{t.lowConfidence}</p>}
    {missing && <p role="note" className="photo-reading__warning" data-missing={draft.state}>{missing}{draft.failureCode && word(t, 'e_' + draft.failureCode) && <> {word(t, 'e_' + draft.failureCode)}</>}</p>}
    {draft.state === 'PENDING' && <p role="note">{t.pending}{onAsk && <> <Button type="button" size="sm" disabled={busy || !online} onClick={onAsk}>{t.readAgain}</Button></>}</p>}
    {unitMismatch && <p role="note" className="photo-reading__warning" data-unit-mismatch="true">{t.unitMismatch.replace('{{unit}}', draft.suggestedUnit!).replace('{{pointUnit}}', page.pointUnit)}</p>}
    {rejectable && <form className="pms-form" onSubmit={e => { e.preventDefault(); if (decidable && online && value.trim() && at && !unitMismatch) onConfirm(value.trim(), at, reason.trim() || null) }}>
      <fieldset disabled={busy}><legend>{t.decision}</legend>
        {decidable && <><Field name={`${t.yourValue} (${page.pointUnit})`}><input inputMode="decimal" maxLength={60} value={value} onChange={e => setValue(e.target.value)} aria-describedby={`photo-value-${draft.id}`}/></Field>
          <small id={`photo-value-${draft.id}`}>{read ? t.valueHint : t.valueManual}</small>
          {read && !unitMismatch && <EnterpriseActions align="start" aria-label={t.yourValue}><Button type="button" variant="outline" size="sm" onClick={() => setValue(draft.suggestedValue!)}>{t.useSuggestion}</Button></EnterpriseActions>}
          <Field name={t.measuredAt}><input type="datetime-local" value={measuredAt} onChange={e => setMeasuredAt(e.target.value)}/></Field></>}
        <Field name={t.reason}><textarea rows={2} maxLength={500} value={reason} onChange={e => setReason(e.target.value)}/></Field>
      </fieldset>
      <EnterpriseActions layout="form" aria-label={t.decision}>
        {decidable && <Button type="submit" disabled={busy || !online || !value.trim() || !at || unitMismatch}>{unknown ? t.retry : t.confirm}</Button>}
        <Button type="button" variant="outline" disabled={busy || !online || !reason.trim()} onClick={() => onReject(reason.trim())}>{t.reject}</Button>
      </EnterpriseActions>
      {!online && <small>{t.offline}</small>}
    </form>}
  </article>
}
