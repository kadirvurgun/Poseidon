import { useCallback, useEffect, useState, type ReactNode } from 'react'
import { localizedCopy } from '../i18n/messages'
import type { Locale } from '../i18n'
import { Button } from '../components/ui/button'
import { EnterpriseActions } from './EnterprisePatterns'
import { ApiError, session } from './api'
import { CameraCapture } from './CameraCapture'
import { filePage } from './file-api'
import { formatInstant, fromLocalInputValue } from '../lib/datetime'
import { hasPresentationText } from '../i18n/presentation'
import { businessProblemMessage } from './request-problem'
import { PersonRef } from './person-directory'
import { useAttempt, useLoad } from './pms-hooks'
import { defectLocationPath } from './defect-location'
import { photoCopy } from './PhotoReadingPanel'
import { uploadPointPhoto } from './photo-reading-api'
import * as defectPhoto from './photo-defect-api'
import './pms-panels.css'

// RAD-007-S2 "Fotoğraftan arıza taslağı": photo → secure vessel file → draft → AI description → a named person writes the defect text
// and declares one defect (criticality and assessment stay Missing for the defect screen), or rejects the draft. The description is never
// a defect and never styled as ready/green: it carries the warning badge "AI suggestion — not verified". The person's text is never
// prefilled; the suggestion is copied into it only on the person's own click. "Nothing visible" is not an inspection result.
export const photoDefectCopy = localizedCopy('PhotoDefectPanel_tsx_copy')
type Copy = (typeof photoDefectCopy)[Locale]
type ReadCopy = (typeof photoCopy)[Locale]
const photoTypes = ['image/jpeg', 'image/png']

const word = (t: object, key: string) => typeof (t as Record<string, unknown>)[key] === 'string' ? (t as Record<string, string>)[key] : null
// A refusal reads this screen's sentence, then the photo reading screen's (shared vision and file codes), then the shared one.
export function photoDefectRefusal(t: Copy, r: ReadCopy, code: string | null | undefined) {
  if (!code) return r.e_generic
  return word(t, 'e_' + code) ?? word(r, 'e_' + code) ?? (hasPresentationText('problem.codes.' + code) ? businessProblemMessage(code) : r.e_generic)
}
const stateTone = (state: string) => state === 'CONFIRMED' ? 'recorded' : state === 'SUGGESTED' || state === 'PENDING' ? 'open' : state === 'REJECTED' || state === 'EXPIRED' ? 'muted' : 'warning'
function StateBadge({ t, r, state }: { t: Copy; r: ReadCopy; state: string }) {
  return <span className={`pms-badge pms-badge-${stateTone(state)}`} data-state={state}>{word(t, 'st_' + state) ?? word(r, 'st_' + state) ?? state}</span>
}
const kindLabel = (t: Copy, kind: string) => word(t, 'k_' + kind) ?? kind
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
const newer = (a: defectPhoto.DefectPhotoDraft | null, b: defectPhoto.DefectPhotoDraft | undefined) => !a ? b ?? null : !b ? a : b.revision >= a.revision ? b : a

export function PhotoDefectPanel({ vessel, language, onChanged, onOpenDefect, onClose }: {
  vessel: string; language: Locale; onChanged?: () => void; onOpenDefect?: (href: string) => void; onClose?: () => void
}) {
  const t = photoDefectCopy[language], r = photoCopy[language], online = useOnline()
  const loader = useLoad(useCallback((signal: AbortSignal) => defectPhoto.readDefectPhotoDrafts(vessel, signal), [vessel]), `${vessel}/defect-photo`)
  const page = loader.value
  const wantsFiles = !!page && page.canRequest && page.visionEnabled && page.providerReady
  const files = useLoad(useCallback((signal: AbortSignal) => wantsFiles ? filePage(vessel, 0, signal) : Promise.resolve(null), [vessel, wantsFiles]), `${vessel}/files/${wantsFiles}`)
  const [picked, setPicked] = useState<File | null>(null), [cameraKey, setCameraKey] = useState(0)
  const [flow, setFlow] = useState<'upload' | 'read' | null>(null), [flowCode, setFlowCode] = useState<string | null>(null)
  const [active, setActive] = useState<defectPhoto.DefectPhotoDraft | null>(null)
  const [decided, setDecided] = useState<{ kind: 'confirmed'; defect: string } | { kind: 'rejected' } | null>(null)
  const command = useAttempt(() => { loader.reload(); onChanged?.() })

  // Asks the AI service about a draft that has no answer yet (also a draft left PENDING by a busy or unavailable service).
  const askDraft = async (draft: defectPhoto.DefectPhotoDraft, csrf: string, signal: AbortSignal) => {
    setFlow('read')
    setActive((await defectPhoto.askDefectPhotoDraft(vessel, draft.id, { expectedVersion: draft.version }, csrf, signal)).draft)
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
      const stored = await uploadPointPhoto(vessel, file, csrf, signal)
      const created = await defectPhoto.createDefectPhotoDraft(vessel, { id: crypto.randomUUID(), fileId: stored.id }, crypto.randomUUID(), csrf, signal)
      setActive(created.draft); setPicked(null); setCameraKey(n => n + 1)
      await askDraft(created.draft, csrf, signal)
    }) }

  const head = <><h4>{t.title}</h4><p className="pms-boundary">{t.intro}</p></>
  const close = onClose && <EnterpriseActions align="start" aria-label={t.title}><Button type="button" variant="ghost" size="sm" onClick={onClose}>{r.close}</Button></EnterpriseActions>
  const shell = (children: ReactNode) => <section className="pms-panel photo-reading photo-defect" aria-label={t.title} data-testid="photo-defect">{head}{children}{close}</section>
  if (!page) return shell(loader.issue ? <p role="alert">{loader.issue === 'offline' ? t.offline : t.loadFailed}
      {loader.issue !== 'offline' && <> <Button type="button" variant="outline" size="sm" onClick={loader.reload}>{t.reload}</Button></>}</p>
    : <p role="status">{r.loading}</p>)
  if (!page.canRequest && !page.canDecide) return shell(<p role="note" data-blocked="rights">{t.noRight}</p>)

  const shown = active ? newer(active, page.items.find(d => d.id === active.id)) : null
  const fileReady = files.value && files.value.available && files.value.canWrite
  const askable = page.canRequest && page.visionEnabled && page.providerReady
  const blocked = !online ? t.offline : !page.providerReady ? t.noProvider : !page.visionEnabled ? t.visionOff : !page.canRequest ? t.noRequestRight : null
  const decide = (draft: defectPhoto.DefectPhotoDraft, kind: 'confirm' | 'reject', body: string) => {
    setFlowCode(null); setDecided(null)
    void command.run<unknown>(command.pending() ? null : { path: kind === 'confirm' ? defectPhoto.confirmDefectPhotoPath(vessel, draft.id) : defectPhoto.rejectDefectPhotoPath(vessel, draft.id),
      key: crypto.randomUUID(), body }, value => {
      if (kind === 'reject') { setDecided({ kind: 'rejected' }); setActive(null); return }
      // The defect id comes from the decoded answer; a retry resends the same body (and the same client defect id).
      let defect: string | null
      try { defect = defectPhoto.decodeDefectPhotoOutcome(value, vessel).draft.defectId } catch { defect = null }
      if (defect) setDecided({ kind: 'confirmed', defect }); else setFlowCode('generic')
      setActive(null)
    })
  }
  const commandText = command.issue === 'offline' ? t.offline : command.issue === 'forbidden' ? t.noRight : command.issue === 'conflict' ? photoDefectRefusal(t, r, command.code ?? 'version_conflict')
    : command.issue === 'unknown' ? r.e_unknown : command.issue ? photoDefectRefusal(t, r, command.code) : null
  const flowText = !flowCode ? null : flowCode === 'offline' ? t.offline : flowCode === 'no_photo' ? r.noPhoto : flowCode === 'unknown' ? r.e_unknown : photoDefectRefusal(t, r, flowCode)
  const defectHref = decided?.kind === 'confirmed' ? defectLocationPath({ vessel, id: decided.defect, offset: 0 }) : null

  return shell(<>
    {blocked && <p role="note" className="photo-reading__note" data-blocked={!online ? 'offline' : !page.providerReady ? 'provider' : !page.visionEnabled ? 'vision' : 'rights'}>{blocked}</p>}
    {!page.canDecide && <p role="note" className="photo-reading__note" data-blocked="decide">{t.noDecideRight}</p>}
    {askable && <div className="photo-reading__capture">
      <p className="pms-boundary">{t.photoHint}</p>
      {files.value === null && !files.issue ? <p role="status">{r.loading}</p> : !fileReady ? <p role="note">{r.filesUnavailable}</p>
        : <CameraCapture key={cameraKey} language={language} allowedTypes={files.value!.allowedTypes.filter(x => photoTypes.includes(x))} maxBytes={files.value!.maxBytes}
          disabled={!!flow || !online} onPhoto={setPicked} keepAllowed={false}/>}
      <EnterpriseActions align="start" aria-label={t.title}>
        <Button type="button" disabled={!online || !!flow || command.busy || !fileReady} aria-describedby={!online ? 'photo-defect-offline' : undefined} onClick={start}>{t.describe}</Button>
      </EnterpriseActions>
      {!online && <small id="photo-defect-offline">{t.offline}</small>}
    </div>}
    {flow && <p role="status">{flow === 'upload' ? r.uploading : t.describing}</p>}
    {flowText && <p role="alert">{flowText}</p>}
    {commandText && <div role="alert" className="pms-banner"><p>{commandText}</p>
      {command.issue === 'unknown' ? <span>{t.retryHint}</span> : <Button type="button" variant="outline" size="sm" onClick={() => { command.clear(); loader.reload() }}>{t.reload}</Button>}</div>}
    {decided && <p role="status">{decided.kind === 'confirmed' ? t.confirmed : t.rejected}
      {defectHref && <> <a href={defectHref} data-testid="photo-defect-link" onClick={e => { if (onOpenDefect) { e.preventDefault(); onOpenDefect(defectHref) } }}>{t.openDefect}</a></>}</p>}
    {shown && <DraftCard key={`${shown.id}:${shown.version}`} draft={shown} page={page} t={t} r={r} language={language} busy={!!flow || command.busy} online={online} unknown={command.issue === 'unknown'}
      onAsk={askable ? () => void run((csrf, signal) => askDraft(shown, csrf, signal)) : undefined}
      onConfirm={(notes, observedAt, reason) => decide(shown, 'confirm', defectPhoto.confirmDefectPhotoBody({ expectedVersion: shown.version, defectId: crypto.randomUUID(), notes, observedAt, reason }))}
      onReject={reason => decide(shown, 'reject', defectPhoto.rejectDefectPhotoBody({ expectedVersion: shown.version, reason }))}/>}
    <h5>{r.recent}</h5>
    {!page.items.length ? <p>{t.empty}</p> : <ul className="pms-list photo-reading__list">{page.items.map(d => <li key={d.id} data-state={d.state} aria-current={shown?.id === d.id || undefined}>
      <StateBadge t={t} r={r} state={d.state}/>{' '}
      <span>{r.requestedAt}: {formatInstant(d.requestedAt, { locale: language })}</span>
      {d.suggestedKind !== null && d.state !== 'CONFIRMED' && <span> · {kindLabel(t, d.suggestedKind)} <span className="pms-badge pms-badge-warning">{r.aiBadge}</span></span>}
      {d.decidedBy && <small> · {r.decidedBy}: <PersonRef id={d.decidedBy}/>{d.decisionReason && <> · {d.decisionReason}</>}</small>}
      {d.state === 'CONFIRMED' && d.defectId && <> · <a href={defectLocationPath({ vessel, id: d.defectId, offset: 0 })}
        onClick={e => { if (onOpenDefect) { e.preventDefault(); onOpenDefect(defectLocationPath({ vessel, id: d.defectId!, offset: 0 })) } }}>{t.openDefect}</a></>}
      {defectPhoto.canRejectDefectState(d.state) && shown?.id !== d.id && <> <Button type="button" variant="outline" size="sm" onClick={() => { setActive(d); setDecided(null) }}>{r.review}</Button></>}
    </li>)}</ul>}
  </>)
}

function DraftCard({ draft, page, t, r, language, busy, online, unknown, onAsk, onConfirm, onReject }: {
  draft: defectPhoto.DefectPhotoDraft; page: defectPhoto.DefectPhotoPage; t: Copy; r: ReadCopy; language: Locale; busy: boolean; online: boolean; unknown: boolean
  onAsk?: () => void; onConfirm: (notes: string, observedAt: string | undefined, reason: string | null) => void; onReject: (reason: string) => void
}) {
  const observed = draft.state === 'SUGGESTED' && draft.observationStatus === 'OBSERVED'
  // The text is the person's: it starts empty and the suggestion enters it only by the person's own click.
  const [notes, setNotes] = useState(''), [observedAt, setObservedAt] = useState(''), [reason, setReason] = useState('')
  const decidable = page.canDecide && defectPhoto.canConfirmDefectState(draft.state), rejectable = page.canDecide && defectPhoto.canRejectDefectState(draft.state)
  // QA RAD-007-S2 #1: the observation time is the person's statement; empty stays Missing in the declaration (never the upload time).
  const at = observedAt ? fromLocalInputValue(observedAt) : undefined, atInvalid = observedAt !== '' && !at
  const missing = draft.state === 'NOTHING_FOUND' ? t.nothingFound : draft.state === 'UNREADABLE' ? t.unreadable : draft.state === 'FAILED' ? t.failed : draft.state === 'EXPIRED' ? t.expired : null
  const addSuggestion = () => { const s = draft.suggestedText; if (!s) return; setNotes(n => (n.trim() ? n.trimEnd() + '\n' + s : s).slice(0, page.maxNotes)) }
  return <article className="photo-reading__card" data-state={draft.state} data-testid="photo-defect-draft" aria-label={t.draft}>
    <p><span className="pms-badge pms-badge-warning" data-testid="ai-badge">{r.aiBadge}</span> <StateBadge t={t} r={r} state={draft.state}/></p>
    <dl className="pms-facts">
      <div><dt>{r.photoRef}</dt><dd>{r.photoRefText.replace('{{id}}', draft.fileId.slice(0, 8)).replace('{{revision}}', String(draft.fileRevision))}</dd></div>
      <div><dt>{r.requestedAt}</dt><dd>{formatInstant(draft.requestedAt, { locale: language })}</dd></div>
      <div><dt>{r.expiresAt}</dt><dd>{formatInstant(draft.expiresAt, { locale: language })}</dd></div>
      {observed && draft.suggestedKind && <div><dt>{t.suggestedKind}</dt><dd data-testid="suggested-kind">{kindLabel(t, draft.suggestedKind)}</dd></div>}
      {observed && draft.suggestedText && <div><dt>{t.suggestedText}</dt><dd data-testid="suggested-text">{draft.suggestedText}</dd></div>}
      {observed && draft.confidence !== null && <div><dt>{r.confidence}</dt><dd>{Math.round(draft.confidence * 100)}%</dd></div>}
    </dl>
    {observed && draft.lowConfidence && <p role="note" className="photo-reading__warning" data-low-confidence="true">{t.lowConfidence}</p>}
    {missing && <p role="note" className="photo-reading__warning" data-missing={draft.state}>{missing}{draft.failureCode && (word(t, 'e_' + draft.failureCode) ?? word(r, 'e_' + draft.failureCode)) && <> {word(t, 'e_' + draft.failureCode) ?? word(r, 'e_' + draft.failureCode)}</>}</p>}
    {draft.state === 'PENDING' && <p role="note">{r.pending}{onAsk && <> <Button type="button" size="sm" disabled={busy || !online} onClick={onAsk}>{r.readAgain}</Button></>}</p>}
    {rejectable && <form className="pms-form" onSubmit={e => { e.preventDefault(); if (decidable && online && notes.trim() && !atInvalid) onConfirm(notes.trim(), at || undefined, reason.trim() || null) }}>
      <fieldset disabled={busy}><legend>{r.decision}</legend>
        {decidable && <><Field name={t.notes}><textarea rows={4} maxLength={page.maxNotes} value={notes} onChange={e => setNotes(e.target.value)} aria-describedby={`photo-defect-notes-${draft.id}`}/></Field>
          <small id={`photo-defect-notes-${draft.id}`}>{t.notesHint}</small>
          {observed && draft.suggestedText && <EnterpriseActions align="start" aria-label={t.notes}><Button type="button" variant="outline" size="sm" onClick={addSuggestion}>{t.useSuggestion}</Button></EnterpriseActions>}
          <Field name={t.observedAt}><input type="datetime-local" value={observedAt} onChange={e => setObservedAt(e.target.value)}/></Field></>}
        <Field name={r.reason}><textarea rows={2} maxLength={500} value={reason} onChange={e => setReason(e.target.value)}/></Field>
      </fieldset>
      <EnterpriseActions layout="form" aria-label={r.decision}>
        {decidable && <Button type="submit" disabled={busy || !online || !notes.trim() || atInvalid}>{unknown ? r.retry : t.confirm}</Button>}
        <Button type="button" variant="outline" disabled={busy || !online || !reason.trim()} onClick={() => onReject(reason.trim())}>{r.reject}</Button>
      </EnterpriseActions>
      {!online && <small>{t.offline}</small>}
    </form>}
  </article>
}
