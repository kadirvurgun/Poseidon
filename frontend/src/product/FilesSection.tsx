import { useEffect, useRef, useState } from 'react'
import { ExternalLink, Paperclip, Trash2, Upload } from 'lucide-react'
import type { Locale } from '../i18n'
import { localizedText } from '../i18n/messages'
import { formatInstant } from '../lib/datetime'
import { Button } from '../components/ui/button'
import { AboutNote } from '../components/patterns'
import { ApiError, session as readSession } from './api'
import { acceptedType, recordFilesApi, type RecordFile, type RecordFileList, type RecordFileOwner, type RecordFileType } from './record-files-api'

// UAT QA-055 (30.12.2026): the common "Files" section of a record (a vessel certificate, an invoice). It lists the record's documents, opens
// them, takes a new one (the configured PDF/PNG/JPEG types and size, checked here and again by the server) and withdraws a wrong one by its
// version. The server decides every step by the record's own rights; a file here is not a verification of the document, and the record's
// typed evidence reference stays where it is.
const say = (language: Locale, key: string, options?: Record<string, unknown>) => localizedText(language, `copies.FilesSection_tsx_copy.${key}`, options)
const typeNames: Record<RecordFileType, string> = { 'application/pdf': 'PDF', 'image/png': 'PNG', 'image/jpeg': 'JPEG' }
const size = (bytes: number) => bytes >= 1048576 ? `${(bytes / 1048576).toFixed(1)} MB` : `${Math.max(1, Math.round(bytes / 1024))} KB`
type Load = { state: 'loading' } | { state: 'error'; status: number } | { state: 'ok'; data: RecordFileList }

/** Words for a refused upload: an unsupported type or size names the accepted types; a protected PDF asks for an open copy. */
export function uploadProblem(error: unknown, language: Locale, allowed: readonly RecordFileType[], maxBytes: number): string {
  const code = error instanceof ApiError ? error.code : ''
  if (code === 'file_type_or_size_invalid' || code === 'invalid_file_metadata') return say(language, 'typeOrSize', { types: allowed.map(t => typeNames[t]).join(', '), size: size(maxBytes) })
  if (code === 'pdf_encrypted') return say(language, 'pdfEncrypted')
  if (code === 'file_limit_reached') return say(language, 'limit')
  if (error instanceof ApiError && (error.status === 403 || error.status === 404)) return say(language, 'denied')
  return say(language, 'uploadFailed')
}

/** An empty tab opened in the user's click, cut from this page (no opener); null when the browser blocks it. */
export function openBlankTab(): Window | null {
  const tab = window.open('about:blank', '_blank')
  if (tab) tab.opener = null
  return tab
}

export function FilesSection({ owner, language }: { owner: RecordFileOwner; language: Locale }) {
  const key = owner.kind === 'invoice' ? `invoice:${owner.id}` : `certificate:${owner.vessel}:${owner.id}`
  const [loaded, setLoaded] = useState<{ key: string; reload: number; value: Load } | null>(null), [reload, setReload] = useState(0)
  const [busy, setBusy] = useState(false), [message, setMessage] = useState<{ tone: 'error' | 'done'; text: string } | null>(null)
  const [confirm, setConfirm] = useState<string | null>(null), input = useRef<HTMLInputElement>(null), ownerRef = useRef(owner)
  useEffect(() => { ownerRef.current = owner })
  useEffect(() => {
    const c = new AbortController()
    recordFilesApi.list(ownerRef.current, c.signal).then(data => { if (!c.signal.aborted) setLoaded({ key, reload, value: { state: 'ok', data } }) },
      error => { if (!c.signal.aborted) setLoaded({ key, reload, value: { state: 'error', status: error instanceof ApiError ? error.status : 0 } }) })
    return () => c.abort()
  }, [key, reload])
  const load: Load = loaded?.key === key && loaded.reload === reload ? loaded.value : { state: 'loading' }
  const csrf = async (signal: AbortSignal) => (await readSession(signal)).csrfToken ?? ''
  const data = load.state === 'ok' ? load.data : null

  const send = async (file: File) => {
    if (!data) return
    const mime = acceptedType(file, data.allowedTypes)
    if (!mime || file.size <= 0 || file.size > data.maxBytes) { setMessage({ tone: 'error', text: uploadProblem(new ApiError(400, 'file_type_or_size_invalid'), language, data.allowedTypes, data.maxBytes) }); return }
    setBusy(true); setMessage(null)
    const c = new AbortController()
    try { await recordFilesApi.upload(owner, file, mime, await csrf(c.signal), c.signal); setMessage({ tone: 'done', text: say(language, 'uploaded') }); setReload(n => n + 1) }
    catch (error) { setMessage({ tone: 'error', text: uploadProblem(error, language, data.allowedTypes, data.maxBytes) }); setReload(n => n + 1) }
    finally { setBusy(false); if (input.current) input.current.value = '' }
  }
  // m7: the tab is opened in the click itself (a window opened after the awaits is blocked as a popup); it is cut from this page (no opener)
  // and shown the document once the bytes are checked. Without a tab (blocked anyway) the document is saved by a download link instead.
  // The address of the bytes is revoked once the tab or the download has had time to read it.
  const open = async (f: RecordFile) => {
    const tab = openBlankTab()
    setBusy(true); setMessage(null); const c = new AbortController()
    try {
      const blob = await recordFilesApi.open(owner, f, await csrf(c.signal), c.signal); const url = URL.createObjectURL(blob)
      if (tab && !tab.closed) tab.location.href = url
      else { const a = document.createElement('a'); a.href = url; a.download = f.name; a.rel = 'noopener'; document.body.append(a); a.click(); a.remove() }
      setTimeout(() => URL.revokeObjectURL(url), 60000)
    }
    catch { tab?.close(); setMessage({ tone: 'error', text: say(language, 'openFailed') }) }
    finally { setBusy(false) }
  }
  const withdraw = async (f: RecordFile) => {
    setBusy(true); setMessage(null); setConfirm(null); const c = new AbortController()
    try { await recordFilesApi.withdraw(owner, f, await csrf(c.signal), c.signal); setMessage({ tone: 'done', text: say(language, 'withdrawn') }) }
    catch (error) { setMessage({ tone: 'error', text: error instanceof ApiError && error.status === 409 ? say(language, 'changed') : say(language, 'withdrawFailed') }) }
    finally { setBusy(false); setReload(n => n + 1) }
  }

  return <section className="record-files entity-card-section" aria-label={say(language, 'title')} data-testid="record-files" data-owner={owner.kind}>
    <h3><Paperclip aria-hidden="true"/> {say(language, 'title')}</h3>
    {load.state === 'loading' && <p role="status">{say(language, 'loading')}</p>}
    {load.state === 'error' && <div role="alert"><p>{load.status === 403 || load.status === 404 ? say(language, 'denied') : say(language, 'readFailed')}</p>
      <Button type="button" variant="outline" size="sm" onClick={() => setReload(n => n + 1)}>{say(language, 'retry')}</Button></div>}
    {data && <>
      {data.items.length === 0 ? <p data-state="empty">{say(language, 'empty')}</p> : <ul className="record-files__list">
        {data.items.map(f => <li key={f.id} data-file={f.id} data-state={f.state}>
          <span className="record-files__name"><bdi>{f.name}</bdi></span> <small>{typeNames[f.mime]} · {size(f.length)} · {formatInstant(f.createdAt, { locale: language })}</small>
          {f.state !== 'CleanTransport' && <small data-state="unfinished"> · {say(language, f.state === 'Abandoned' ? 'abandoned' : 'unfinished')}</small>}
          {f.state === 'CleanTransport' && <Button type="button" variant="link" size="sm" disabled={busy} onClick={() => void open(f)}><ExternalLink aria-hidden="true"/>{say(language, 'open')}</Button>}
          {f.canWithdraw && (confirm === f.id
            ? <span role="group" aria-label={say(language, 'withdrawQuestion')}>{say(language, 'withdrawQuestion')}{' '}
              <Button type="button" variant="destructive" size="sm" disabled={busy} onClick={() => void withdraw(f)}>{say(language, 'withdrawConfirm')}</Button>{' '}
              <Button type="button" variant="outline" size="sm" onClick={() => setConfirm(null)}>{say(language, 'cancel')}</Button></span>
            : <Button type="button" variant="ghost" size="sm" disabled={busy} onClick={() => setConfirm(f.id)}><Trash2 aria-hidden="true"/>{say(language, 'withdraw')}</Button>)}
        </li>)}</ul>}
      {data.truncated && <p className="technical-note" role="note" data-state="truncated">{say(language, 'truncated')}</p>}
      {!data.available ? <p className="technical-note" data-state="unavailable">{say(language, 'unavailable')}</p> : data.canWrite && <p>
        <input ref={input} type="file" className="sr-only" id={`record-files-${key}`} accept={data.allowedTypes.join(',')} disabled={busy}
          onChange={e => { const file = e.target.files?.[0]; if (file) void send(file) }}/>
        <Button type="button" variant="outline" size="sm" disabled={busy} onClick={() => input.current?.click()}><Upload aria-hidden="true"/>{busy ? say(language, 'working') : say(language, 'add')}</Button>{' '}
        <small>{say(language, 'rules', { types: data.allowedTypes.map(t => typeNames[t]).join(', '), size: size(data.maxBytes) })}</small></p>}
      {message && <p role={message.tone === 'error' ? 'alert' : 'status'} data-state={message.tone}>{message.text}</p>}
      {/* UAT-QA-031: that a file is not a verification is a standing explanation of the section. */}
      <AboutNote language={language}>{say(language, 'note')}</AboutNote>
    </>}
  </section>
}
