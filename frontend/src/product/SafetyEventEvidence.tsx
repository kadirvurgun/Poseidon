import { useRef, useState } from 'react'
import { useAppLanguage } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { Button } from '../components/ui/button'
import { ApiError, session } from './api'
import { businessProblemMessage, problemText } from './request-problem'
import { useHrData } from './hr-shared'
import { evidenceApi, type EvidenceFile, type EvidencePurpose, type SafetyPerson } from './safety-event-files-api'
import type { SafetyEvent } from './safety-events-api'
import { RecordFormActions } from '../components/patterns'
import { roleNames } from './technical-details'
import { formatInstant } from '../lib/datetime'
import { CameraCapture } from './CameraCapture'

export const fieldsCopy = localizedCopy('SafetyFields_tsx_copy')
const fileCopy = localizedCopy('HrContract_tsx_copy'), eventCopy = localizedCopy('SafetyEvents_tsx_copy')
const megabytes = (bytes: number) => Math.round(bytes / 104857.6) / 10

// An account is shown by its roles. Several accounts can have the same roles, so a short mark keeps two of them apart.
export function personText(id: string | null, people: readonly SafetyPerson[] | null | undefined, language: Parameters<typeof roleNames>[1]) {
  if (!id) return null
  const person = people?.find(p => p.id === id), text = roleNames(person?.roles ?? [], language)
  return person && people!.filter(p => p.roles.join() === person.roles.join()).length > 1 ? `${text} (${id.slice(0, 4)})` : text
}

// FIELDS-SAFETY: the evidence of one event, seen by the same people as the event. The server keeps no file name and, for a report, no uploader.
export function SafetyEventEvidence({ vessel, event, people, disabled }: { vessel: string; event: SafetyEvent; people: readonly SafetyPerson[] | null; disabled: boolean }) {
  const [language] = useAppLanguage(), t = fieldsCopy[language], f = fileCopy[language], c = eventCopy[language]
  const [busy, setBusy] = useState(false), [notice, setNotice] = useState(''), [target, setTarget] = useState(''), [caption, setCaption] = useState(''), [reload, setReload] = useState(0), input = useRef<HTMLInputElement>(null), [photo, setPhoto] = useState<File | null>(null), [cameraKey, setCameraKey] = useState(0)
  const { data, error, loading } = useHrData(`safety-files:${event.id}:${event.version}:${reload}`, signal => evidenceApi.list(vessel, event.id, signal))
  const work = async (job: (csrf: string, signal: AbortSignal) => Promise<string>) => {
    if (busy || disabled) return
    setBusy(true); setNotice(f.documentBusy)
    const limit = new AbortController(), timer = setTimeout(() => limit.abort(), 120000)
    try {
      const s = await session(limit.signal)
      if (!s.authenticated || !s.csrfToken) throw new ApiError(403, 'identity_boundary_changed')
      setNotice(await job(s.csrfToken, limit.signal))
    } catch (e) { setNotice(e instanceof ApiError && e.code === 'pdf_encrypted' ? businessProblemMessage(e.code, language) : e instanceof ApiError && e.code === 'file_upload_not_accepted' ? f.documentRefused : e instanceof ApiError && e.code === 'file_limit_reached' ? t.fileLimit : f.documentFailed) }
    finally { clearTimeout(timer); setBusy(false) }
  }
  const action = (id: string | null) => event.actions.find(a => a.id === id)?.title ?? ''
  const purposeText = (p: EvidencePurpose, id: string | null) => p === 'ACTION' ? `${t.purpose_ACTION}: ${action(id)}` : t[`purpose_${p}`]
  const targets = data ? [...data.uploadPurposes.filter(p => p !== 'ACTION').map(p => ({ key: p as string, purpose: p, actionId: null as string | null })),
    ...data.uploadActions.map(id => ({ key: id, purpose: 'ACTION' as EvidencePurpose, actionId: id as string | null }))] : []
  const chosen = targets.find(x => x.key === target) ?? targets[0]
  const upload = () => {
    // NP-07: a camera photo (its hidden details already removed unless kept) goes the same way as a chosen file.
    const file = photo ?? input.current?.files?.[0]
    if (!file || !data || !chosen) return
    if (!data.allowedTypes.some(x => x === file.type) || file.size === 0 || file.size > data.maxBytes) { setNotice(f.documentWrong); return }
    void work(async (csrf, signal) => { await evidenceApi.send(vessel, event.id, chosen.purpose, chosen.actionId, caption.trim() || null, file, csrf, signal); setCaption(''); setPhoto(null); setCameraKey(n => n + 1); if (input.current) input.current.value = ''; setReload(n => n + 1); return f.documentDone })
  }
  const open = (row: EvidenceFile) => void work(async (csrf, signal) => {
    const url = URL.createObjectURL(await evidenceApi.open(vessel, row, csrf, signal)), link = document.createElement('a')
    link.href = url; link.download = row.name; link.click(); setTimeout(() => URL.revokeObjectURL(url), 1000); return ''
  })
  return <section className="safety-card" aria-label={t.evidence} data-testid="safety-evidence"><h3>{t.evidence}</h3><p><small>{t.evidenceHint}</small></p>
    {!data ? loading ? <p role="status">{c.loading}</p> : <p role="alert">{error?.status === 403 ? c.denied : problemText(error, c.unavailable)} <Button type="button" variant="outline" onClick={() => setReload(n => n + 1)}>{c.retry}</Button></p> : <>
      {!data.available && <p data-state="unavailable">{f.documentUnavailable}</p>}
      {data.items.length === 0 ? <p data-state="empty">{t.evidenceNone}</p> : <ul>{data.items.map(x => <li key={x.id} data-status={x.state}>
        <strong>{x.caption ?? x.name}</strong> · {purposeText(x.purpose, x.actionId)} · {megabytes(x.length)} MB · <time dateTime={x.createdAt}>{formatInstant(x.createdAt, { locale: language })}</time>
        {x.uploadedBy && <> · {personText(x.uploadedBy, people, language)}</>} · {x.state === 'Withdrawn' ? t.fileRemoved : f[`document_${x.state}`]}{' '}
        {x.state === 'CleanTransport' && data.available && <Button type="button" variant="outline" disabled={disabled || busy} onClick={() => open(x)}>{f.documentOpen}</Button>}{' '}
        {x.canWithdraw && <Button type="button" variant="ghost" disabled={disabled || busy} onClick={() => void work(async (csrf, signal) => { await evidenceApi.withdraw(vessel, x, csrf, signal); setReload(n => n + 1); return t.fileRemoved })}>{t.fileRemove}</Button>}</li>)}</ul>}
      {targets.length > 0 && <form className="form-sheet" aria-label={f.documentUpload} onSubmit={e => { e.preventDefault(); upload() }}><fieldset className="form-grid" disabled={disabled || busy}>
        <div className="tug-pair"><label htmlFor="se-file-for">{t.fileFor}</label><select id="se-file-for" value={chosen?.key ?? ''} onChange={e => setTarget(e.target.value)}>{targets.map(x => <option key={x.key} value={x.key}>{purposeText(x.purpose, x.actionId)}</option>)}</select></div>
        <div className="tug-pair"><label htmlFor="se-file-caption">{t.fileCaption}</label><input id="se-file-caption" value={caption} maxLength={200} onChange={e => setCaption(e.target.value)}/></div>
        <div className="tug-pair"><label htmlFor="se-file">{f.documentChoose}</label><input ref={input} id="se-file" type="file" accept={data.allowedTypes.join(',')}/><small>{t.fileSize.replace('{size}', String(megabytes(data.maxBytes)))}</small></div>
        <CameraCapture key={cameraKey} language={language} allowedTypes={data.allowedTypes} maxBytes={data.maxBytes} disabled={disabled || busy} onPhoto={setPhoto}/></fieldset>
        <RecordFormActions submit={<Button type="submit" disabled={disabled || busy}>{f.documentUpload}</Button>}/></form>}</>}
    <p role="status">{notice}</p></section>
}
