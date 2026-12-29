import { useCallback, useEffect, useState, type MouseEvent, type ReactNode } from 'react'
import { localizedCopy } from '../i18n/messages'
import type { Locale } from '../i18n'
import { Button } from '../components/ui/button'
import { EnterpriseActions } from './EnterprisePatterns'
import { ApiError, session } from './api'
import { CameraCapture } from './CameraCapture'
import { filePage } from './file-api'
import { formatInstant } from '../lib/datetime'
import { hasPresentationText } from '../i18n/presentation'
import { businessProblemMessage } from './request-problem'
import { PersonRef } from './person-directory'
import { useAttempt, useLoad } from './pms-hooks'
import { photoCopy } from './PhotoReadingPanel'
import { uploadPointPhoto } from './photo-reading-api'
import { EquipmentStateBadge } from './EquipmentLifecyclePanel'
import * as nameplate from './photo-nameplate-api'
import './pms-panels.css'

// RAD-007-S3 "Fotoğraftan ekipman eşleştirme": nameplate photo → secure vessel file → draft → AI reading of maker, model and serial → the
// server lists equipment the plate may belong to (a suggestion, never preselected) → a named person chooses the equipment, types the values
// they read into it (empty = keep the recorded value) and links the photo, or rejects the draft. The reading is never styled as ready/green:
// it carries the warning badge "AI suggestion — not verified". The person's fields start empty; the read values enter them only on the
// person's own click.
export const photoNameplateCopy = localizedCopy('PhotoNameplatePanel_tsx_copy')
type Copy = (typeof photoNameplateCopy)[Locale]
type ReadCopy = (typeof photoCopy)[Locale]
const photoTypes = ['image/jpeg', 'image/png']
// The vessel's equipment as the host screen already knows it (the equipment hierarchy register), for a choice outside the candidates.
export type NameplateEquipment = { id: string; code: string | null; name: string | null; maker: string | null; model: string | null; serialNumber: string | null; status: string; version: number }
type Field = 'maker' | 'model' | 'serial'
const fields: Field[] = ['maker', 'model', 'serial']
const recordedOf = (a: { maker: string | null; model: string | null; serialNumber: string | null }, f: Field) => f === 'serial' ? a.serialNumber : a[f]
const suggestedOf = (d: nameplate.NameplateDraft, f: Field) => f === 'maker' ? d.suggestedMaker : f === 'model' ? d.suggestedModel : d.suggestedSerial
const appliedName: Record<string, Field> = { MAKER: 'maker', MODEL: 'model', SERIAL: 'serial' }
export const equipmentHref = (vessel: string, id: string) => `/app/equipment-hierarchy/${encodeURIComponent(vessel)}?id=${encodeURIComponent(id)}`

const word = (t: object, key: string) => typeof (t as Record<string, unknown>)[key] === 'string' ? (t as Record<string, string>)[key] : null
// A refusal reads this screen's sentence, then the photo reading screen's (shared vision and file codes), then the shared one.
export function photoNameplateRefusal(t: Copy, r: ReadCopy, code: string | null | undefined) {
  if (!code) return r.e_generic
  return word(t, 'e_' + code) ?? word(r, 'e_' + code) ?? (hasPresentationText('problem.codes.' + code) ? businessProblemMessage(code) : r.e_generic)
}
const stateTone = (state: string) => state === 'CONFIRMED' ? 'recorded' : state === 'SUGGESTED' || state === 'PENDING' ? 'open' : state === 'REJECTED' || state === 'EXPIRED' ? 'muted' : 'warning'
function StateBadge({ t, r, state }: { t: Copy; r: ReadCopy; state: string }) {
  return <span className={`pms-badge pms-badge-${stateTone(state)}`} data-state={state}>{word(t, 'st_' + state) ?? word(r, 'st_' + state) ?? state}</span>
}
const label = (e: { code: string | null; name: string | null }, fallback: string) => [e.code, e.name].filter(Boolean).join(' · ') || fallback
function Labelled({ name, children }: { name: string; children: ReactNode }) {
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
const newer = (a: nameplate.NameplateDraft | null, b: nameplate.NameplateDraft | undefined) => !a ? b ?? null : !b ? a : b.revision >= a.revision ? b : a

export function PhotoNameplatePanel({ vessel, language, equipment, onChanged, onOpenEquipment, onClose }: {
  vessel: string; language: Locale; equipment?: readonly NameplateEquipment[] | null; onChanged?: () => void; onOpenEquipment?: (id: string) => void; onClose?: () => void
}) {
  const t = photoNameplateCopy[language], r = photoCopy[language], online = useOnline()
  const loader = useLoad(useCallback((signal: AbortSignal) => nameplate.readNameplateDrafts(vessel, signal), [vessel]), `${vessel}/nameplate-photo`)
  const page = loader.value
  const wantsFiles = !!page && page.canRequest && page.visionEnabled && page.providerReady
  const files = useLoad(useCallback((signal: AbortSignal) => wantsFiles ? filePage(vessel, 0, signal) : Promise.resolve(null), [vessel, wantsFiles]), `${vessel}/files/${wantsFiles}`)
  const [picked, setPicked] = useState<File | null>(null), [cameraKey, setCameraKey] = useState(0)
  const [flow, setFlow] = useState<'upload' | 'read' | null>(null), [flowCode, setFlowCode] = useState<string | null>(null)
  const [active, setActive] = useState<nameplate.NameplateDraft | null>(null)
  const [decided, setDecided] = useState<{ kind: 'confirmed'; asset: string; applied: string } | { kind: 'rejected' } | null>(null)
  const command = useAttempt(() => { loader.reload(); onChanged?.() })

  const askDraft = async (draft: nameplate.NameplateDraft, csrf: string, signal: AbortSignal) => {
    setFlow('read')
    setActive((await nameplate.askNameplateDraft(vessel, draft.id, { expectedVersion: draft.version }, csrf, signal)).draft)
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
      const created = await nameplate.createNameplateDraft(vessel, { id: crypto.randomUUID(), fileId: stored.id }, crypto.randomUUID(), csrf, signal)
      setActive(created.draft); setPicked(null); setCameraKey(n => n + 1)
      await askDraft(created.draft, csrf, signal)
    }) }

  const head = <><h4>{t.title}</h4><p className="pms-boundary">{t.intro}</p></>
  const close = onClose && <EnterpriseActions align="start" aria-label={t.title}><Button type="button" variant="ghost" size="sm" onClick={onClose}>{r.close}</Button></EnterpriseActions>
  const shell = (children: ReactNode) => <section className="pms-panel photo-reading photo-nameplate" aria-label={t.title} data-testid="photo-nameplate">{head}{children}{close}</section>
  if (!page) return shell(loader.issue ? <p role="alert">{loader.issue === 'offline' ? t.offline : t.loadFailed}
      {loader.issue !== 'offline' && <> <Button type="button" variant="outline" size="sm" onClick={loader.reload}>{t.reload}</Button></>}</p>
    : <p role="status">{r.loading}</p>)
  if (!page.canRequest && !page.canDecide) return shell(<p role="note" data-blocked="rights">{t.noRight}</p>)

  const shown = active ? newer(active, page.items.find(d => d.id === active.id)) : null
  const fileReady = files.value && files.value.available && files.value.canWrite
  const askable = page.canRequest && page.visionEnabled && page.providerReady
  const blocked = !online ? t.offline : !page.providerReady ? t.noProvider : !page.visionEnabled ? t.visionOff : !page.canRequest ? t.noRequestRight : null
  const equipmentName = (id: string) => { const e = equipment?.find(x => x.id === id); return e ? label(e, id.slice(0, 8)) : id.slice(0, 8) }
  const open = (id: string) => (e: MouseEvent) => { if (onOpenEquipment) { e.preventDefault(); onOpenEquipment(id) } }
  const appliedText = (applied: string | null) => !applied ? t.appliedNone : applied.split(',').map(f => appliedName[f] ? t[appliedName[f]] : f).join(', ')
  const decide = (draft: nameplate.NameplateDraft, kind: 'confirm' | 'reject', body: string) => {
    setFlowCode(null); setDecided(null)
    void command.run<unknown>(command.pending() ? null : { path: kind === 'confirm' ? nameplate.confirmNameplatePath(vessel, draft.id) : nameplate.rejectNameplatePath(vessel, draft.id),
      key: crypto.randomUUID(), body }, value => {
      if (kind === 'reject') { setDecided({ kind: 'rejected' }); setActive(null); return }
      // The linked equipment comes from the decoded answer; a retry resends the same body.
      let done: nameplate.NameplateDraft | null
      try { done = nameplate.decodeNameplateOutcome(value, vessel).draft } catch { done = null }
      if (done?.assetId) setDecided({ kind: 'confirmed', asset: done.assetId, applied: done.appliedFields ?? '' }); else setFlowCode('generic')
      setActive(null)
    })
  }
  const commandText = command.issue === 'offline' ? t.offline : command.issue === 'forbidden' ? t.noRight : command.issue === 'conflict' ? photoNameplateRefusal(t, r, command.code ?? 'version_conflict')
    : command.issue === 'unknown' ? r.e_unknown : command.issue ? photoNameplateRefusal(t, r, command.code) : null
  const flowText = !flowCode ? null : flowCode === 'offline' ? t.offline : flowCode === 'no_photo' ? r.noPhoto : flowCode === 'unknown' ? r.e_unknown : photoNameplateRefusal(t, r, flowCode)

  return shell(<>
    {blocked && <p role="note" className="photo-reading__note" data-blocked={!online ? 'offline' : !page.providerReady ? 'provider' : !page.visionEnabled ? 'vision' : 'rights'}>{blocked}</p>}
    {!page.canDecide && <p role="note" className="photo-reading__note" data-blocked="decide">{t.noDecideRight}</p>}
    {askable && <div className="photo-reading__capture">
      <p className="pms-boundary">{t.photoHint}</p>
      {files.value === null && !files.issue ? <p role="status">{r.loading}</p> : !fileReady ? <p role="note">{r.filesUnavailable}</p>
        : <CameraCapture key={cameraKey} language={language} allowedTypes={files.value!.allowedTypes.filter(x => photoTypes.includes(x))} maxBytes={files.value!.maxBytes}
          disabled={!!flow || !online} onPhoto={setPicked} keepAllowed={false}/>}
      <EnterpriseActions align="start" aria-label={t.title}>
        <Button type="button" disabled={!online || !!flow || command.busy || !fileReady} aria-describedby={!online ? 'photo-nameplate-offline' : undefined} onClick={start}>{t.readPlate}</Button>
      </EnterpriseActions>
      {!online && <small id="photo-nameplate-offline">{t.offline}</small>}
    </div>}
    {flow && <p role="status">{flow === 'upload' ? r.uploading : t.readingPlate}</p>}
    {flowText && <p role="alert">{flowText}</p>}
    {commandText && <div role="alert" className="pms-banner"><p>{commandText}</p>
      {command.issue === 'unknown' ? <span>{t.retryHint}</span> : <Button type="button" variant="outline" size="sm" onClick={() => { command.clear(); loader.reload(); onChanged?.() }}>{t.reload}</Button>}</div>}
    {decided && <p role="status">{decided.kind === 'confirmed' ? t.confirmed : t.rejected}
      {decided.kind === 'confirmed' && <> {t.applied}: {appliedText(decided.applied)} · <a href={equipmentHref(vessel, decided.asset)} data-testid="photo-nameplate-link" onClick={open(decided.asset)}>{t.openEquipment}</a></>}</p>}
    {shown && <DraftCard key={`${shown.id}:${shown.version}`} draft={shown} page={page} equipment={equipment ?? null} t={t} r={r} language={language} busy={!!flow || command.busy} online={online}
      unknown={command.issue === 'unknown'} onAsk={askable ? () => void run((csrf, signal) => askDraft(shown, csrf, signal)) : undefined}
      onConfirm={(asset, values, reason) => decide(shown, 'confirm', nameplate.confirmNameplateBody({ expectedVersion: shown.version, assetId: asset.id, assetVersion: asset.version, ...values, reason }))}
      onReject={reason => decide(shown, 'reject', nameplate.rejectNameplateBody({ expectedVersion: shown.version, reason }))}/>}
    <h5>{r.recent}</h5>
    {!page.items.length ? <p>{t.empty}</p> : <ul className="pms-list photo-reading__list">{page.items.map(d => <li key={d.id} data-state={d.state} aria-current={shown?.id === d.id || undefined}>
      <StateBadge t={t} r={r} state={d.state}/>{' '}
      <span>{r.requestedAt}: {formatInstant(d.requestedAt, { locale: language })}</span>
      {d.readStatus === 'READ' && d.state !== 'CONFIRMED' && <span> · {[d.suggestedMaker, d.suggestedModel, d.suggestedSerial].filter(Boolean).join(' / ')} <span className="pms-badge pms-badge-warning">{r.aiBadge}</span></span>}
      {d.decidedBy && <small> · {r.decidedBy}: <PersonRef id={d.decidedBy}/>{d.decisionReason && <> · {d.decisionReason}</>}</small>}
      {d.state === 'CONFIRMED' && d.assetId && <> · <span data-testid="photo-nameplate-linked">{t.linkedTo}: <a href={equipmentHref(vessel, d.assetId)} onClick={open(d.assetId)}>{equipmentName(d.assetId)}</a>
        {' · '}{t.applied}: {appliedText(d.appliedFields)}</span></>}
      {nameplate.canRejectNameplateState(d.state) && shown?.id !== d.id && <> <Button type="button" variant="outline" size="sm" onClick={() => { setActive(d); setDecided(null) }}>{r.review}</Button></>}
    </li>)}</ul>}
  </>)
}

type Chosen = { id: string; version: number; maker: string | null; model: string | null; serialNumber: string | null }

function DraftCard({ draft, page, equipment, t, r, language, busy, online, unknown, onAsk, onConfirm, onReject }: {
  draft: nameplate.NameplateDraft; page: nameplate.NameplatePage; equipment: readonly NameplateEquipment[] | null; t: Copy; r: ReadCopy; language: Locale
  busy: boolean; online: boolean; unknown: boolean; onAsk?: () => void
  onConfirm: (asset: Chosen, values: { maker?: string; model?: string; serial?: string }, reason: string | null) => void; onReject: (reason: string) => void
}) {
  const read = draft.readStatus === 'READ' && (draft.state === 'SUGGESTED' || draft.state === 'EXPIRED')
  // The values are the person's: they start empty and the read values enter them only by the person's own click. No equipment is preselected.
  const [values, setValues] = useState<Record<Field, string>>({ maker: '', model: '', serial: '' })
  const [chosenId, setChosenId] = useState(''), [reason, setReason] = useState('')
  const decidable = page.canDecide && nameplate.canConfirmNameplateState(draft.state), rejectable = page.canDecide && nameplate.canRejectNameplateState(draft.state)
  const candidate = draft.candidates.find(c => c.assetId === chosenId), listed = equipment?.find(e => e.id === chosenId)
  const chosen: Chosen | null = candidate ? { id: candidate.assetId, version: candidate.version, maker: candidate.maker, model: candidate.model, serialNumber: candidate.serialNumber }
    : listed ? { id: listed.id, version: listed.version, maker: listed.maker, model: listed.model, serialNumber: listed.serialNumber } : null
  const typed = Object.fromEntries(fields.map(f => [f, values[f].trim() ? nameplate.nameplateValue(values[f], page.maxValue) : undefined])) as Record<Field, string | null | undefined>
  const invalid = fields.filter(f => typed[f] === null)
  const others = (equipment ?? []).filter(e => !draft.candidates.some(c => c.assetId === e.id))
  const missing = draft.state === 'NOT_FOUND' ? t.notFound : draft.state === 'UNREADABLE' ? t.unreadable : draft.state === 'FAILED' ? t.failed : draft.state === 'EXPIRED' ? t.expired : null
  const failure = draft.failureCode ? word(t, 'e_' + draft.failureCode) ?? word(r, 'e_' + draft.failureCode) : null
  const useSuggestion = () => setValues(v => Object.fromEntries(fields.map(f => [f, suggestedOf(draft, f) ?? v[f]])) as Record<Field, string>)
  const fieldName = (f: Field) => t[f]
  const confirm = () => {
    if (!decidable || !online || !chosen || invalid.length) return
    const sent: { maker?: string; model?: string; serial?: string } = {}
    for (const f of fields) if (typed[f]) sent[f] = typed[f]!
    onConfirm(chosen, sent, reason.trim() || null)
  }
  return <article className="photo-reading__card" data-state={draft.state} data-testid="photo-nameplate-draft" aria-label={t.draft}>
    <p><span className="pms-badge pms-badge-warning" data-testid="ai-badge">{r.aiBadge}</span> <StateBadge t={t} r={r} state={draft.state}/></p>
    <dl className="pms-facts">
      <div><dt>{r.photoRef}</dt><dd>{r.photoRefText.replace('{{id}}', draft.fileId.slice(0, 8)).replace('{{revision}}', String(draft.fileRevision))}</dd></div>
      <div><dt>{r.requestedAt}</dt><dd>{formatInstant(draft.requestedAt, { locale: language })}</dd></div>
      <div><dt>{r.expiresAt}</dt><dd>{formatInstant(draft.expiresAt, { locale: language })}</dd></div>
    </dl>
    {read && <><h6>{t.readValues}</h6><dl className="pms-facts" data-testid="read-values">
      {fields.map(f => <div key={f}><dt>{fieldName(f)}</dt><dd data-testid={`read-${f}`}>{suggestedOf(draft, f) ?? <span className="pms-muted">{t.notRead}</span>}</dd></div>)}
      {draft.confidence !== null && <div><dt>{r.confidence}</dt><dd>{Math.round(draft.confidence * 100)}%</dd></div>}
    </dl></>}
    {read && draft.lowConfidence && <p role="note" className="photo-reading__warning" data-low-confidence="true">{t.lowConfidence}</p>}
    {missing && <p role="note" className="photo-reading__warning" data-missing={draft.state}>{missing}{failure && <> {failure}</>}</p>}
    {draft.state === 'PENDING' && <p role="note">{r.pending}{onAsk && <> <Button type="button" size="sm" disabled={busy || !online} onClick={onAsk}>{r.readAgain}</Button></>}</p>}
    {rejectable && <form className="pms-form" onSubmit={e => { e.preventDefault(); confirm() }}>
      <fieldset disabled={busy}><legend>{r.decision}</legend>
        {decidable && <>
          <fieldset className="photo-nameplate__choice" data-testid="nameplate-candidates"><legend>{t.candidates}</legend>
            {draft.candidates.length ? <><small>{t.candidatesHint}</small><ul className="pms-list">{draft.candidates.map(c => <li key={c.assetId} data-match={c.match}>
              <label><input type="radio" name={`nameplate-asset-${draft.id}`} value={c.assetId} checked={chosenId === c.assetId} onChange={() => setChosenId(c.assetId)}/>{' '}
                {label(c, c.assetId.slice(0, 8))}</label>{' '}
              <span className="pms-badge pms-badge-warning" data-testid="match">{word(t, 'm_' + c.match) ?? c.match}</span>{' '}<EquipmentStateBadge status={c.status} language={language}/>
              <small> · {fields.map(f => `${fieldName(f)}: ${recordedOf(c, f) ?? '—'}`).join(' · ')}</small>
            </li>)}</ul></> : <p role="note">{t.noCandidates}</p>}
            {equipment ? others.length > 0 && <Labelled name={t.otherEquipment}><select value={candidate ? '' : chosenId} onChange={e => setChosenId(e.target.value)}>
                <option value="">{t.chooseEquipment}</option>
                {others.map(e => <option key={e.id} value={e.id}>{label(e, e.id.slice(0, 8))}</option>)}
              </select></Labelled>
              : <p role="note">{t.noEquipmentList}</p>}
          </fieldset>
          <fieldset><legend>{t.yourValues}</legend>
            <small id={`photo-nameplate-values-${draft.id}`}>{t.valuesHint}</small>
            {fields.map(f => <Labelled key={f} name={fieldName(f)}><input type="text" maxLength={page.maxValue} value={values[f]} aria-invalid={typed[f] === null || undefined}
              aria-describedby={`photo-nameplate-values-${draft.id}`} onChange={e => { const v = e.target.value; setValues(x => ({ ...x, [f]: v })) }}/></Labelled>)}
            {read && <EnterpriseActions align="start" aria-label={t.yourValues}><Button type="button" variant="outline" size="sm" onClick={useSuggestion}>{t.useSuggestion}</Button></EnterpriseActions>}
            {invalid.length > 0 && <p role="alert">{invalid.map(fieldName).join(', ')}: {t.valueInvalid.replace('{{max}}', String(page.maxValue))}</p>}
          </fieldset>
          <div data-testid="nameplate-changes"><h6>{t.changes}</h6>{!chosen ? <p>{t.chooseFirst}</p> : (() => {
            const lines = fields.map(f => {
              const from = recordedOf(chosen, f), to = typed[f]
              return { f, kind: !to ? 'keep' : to === from ? 'same' : 'change', text: (!to ? t.keep : to === from ? t.same : t.change)
                .replace('{{field}}', fieldName(f)).replace('{{from}}', from ?? '—').replace('{{to}}', to ?? '') }
            })
            return <>{!lines.some(l => l.kind === 'change') && <p>{t.noChange}</p>}<ul className="pms-list">{lines.map(l => <li key={l.f} data-change={l.kind}>{l.text}</li>)}</ul></>
          })()}</div>
        </>}
        <Labelled name={r.reason}><textarea rows={2} maxLength={500} value={reason} onChange={e => setReason(e.target.value)}/></Labelled>
      </fieldset>
      <EnterpriseActions layout="form" aria-label={r.decision}>
        {decidable && <Button type="submit" disabled={busy || !online || !chosen || invalid.length > 0}>{unknown ? r.retry : t.confirm}</Button>}
        <Button type="button" variant="outline" disabled={busy || !online || !reason.trim()} onClick={() => onReject(reason.trim())}>{r.reject}</Button>
      </EnterpriseActions>
      {!online && <small>{t.offline}</small>}
    </form>}
  </article>
}
