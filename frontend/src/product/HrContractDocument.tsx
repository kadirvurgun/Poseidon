import { useRef, useState } from 'react'
import { Button } from '../components/ui/button'
import { ApiError, session } from './api'
import { businessProblemMessage } from './request-problem'
import { contractApi, sendContractFile, openContractFile, type Contract, type ContractFile } from './hr-contract-api'
import { Facts, HrState, showTime, useHrData, word, type HrCopy } from './hr-shared'
import type { Ctx } from './PeopleWorkspace'

// OPEN-HR: the document of one contract version. The server keeps no file name and opening needs its own permission; a clean scan is not a checked document.
type Copy = HrCopy & Record<'documentTitle' | 'documentHint' | 'documentNone' | 'documentUnavailable' | 'documentUpload' | 'documentChoose' | 'documentOpen' | 'documentCurrent' | 'documentNoOpen' | 'documentLimit' |
  'documentBusy' | 'documentDone' | 'documentRefused' | 'documentFailed' | 'documentWrong', string>
const megabytes = (bytes: number) => Math.round(bytes / 104857.6) / 10
export function ContractDocument({ ctx: { t: shared, reload, refresh, disabled, language }, contract: c }: { ctx: Ctx; contract: Contract }) {
  const t = shared as Copy, [busy, setBusy] = useState(false), [notice, setNotice] = useState(''), input = useRef<HTMLInputElement>(null)
  const { data, error, loading } = useHrData(`contract-files:${c.id}:${reload}`, signal => contractApi.files(c.id, signal))
  const work = async (job: (csrf: string, signal: AbortSignal) => Promise<void>) => {
    if (busy || disabled) return
    setBusy(true); setNotice(t.documentBusy)
    const limit = new AbortController(), timer = setTimeout(() => limit.abort(), 120000)
    try {
      const s = await session(limit.signal)
      if (!s.authenticated || !s.csrfToken) throw new ApiError(403, 'identity_boundary_changed')
      await job(s.csrfToken, limit.signal)
    } catch (e) { setNotice(e instanceof ApiError && e.code === 'pdf_encrypted' ? businessProblemMessage(e.code) : e instanceof ApiError && e.code === 'file_upload_not_accepted' ? t.documentRefused : t.documentFailed) }
    finally { clearTimeout(timer); setBusy(false) }
  }
  const upload = (file: File | undefined) => {
    if (!file || !data) return
    if (!data.allowedTypes.some(x => x === file.type) || file.size === 0 || file.size > data.maxBytes) { setNotice(t.documentWrong); return }
    void work(async (csrf, signal) => { await sendContractFile(c.id, file, csrf, signal); setNotice(t.documentDone); refresh() })
  }
  const open = (row: ContractFile) => void work(async (csrf, signal) => {
    const url = URL.createObjectURL(await openContractFile(c.id, row, csrf, signal)), link = document.createElement('a')
    link.href = url; link.download = row.name; link.click(); setTimeout(() => URL.revokeObjectURL(url), 1000); setNotice('')
  })
  return <section aria-label={t.documentTitle}><h3>{t.documentTitle}</h3><p>{t.documentHint}</p>
    {!data ? <HrState t={t} loading={loading} error={error} retry={refresh}/> : <>
      {!data.available && <p data-state="unavailable">{t.documentUnavailable}</p>}
      {data.items.length === 0 ? <p data-state="empty">{t.documentNone}</p> : <ul className="hr-list">{data.items.map(x => <li key={x.id} data-record={x.id} data-status={x.state}>
        <Facts items={[[word(t, 'document_' + x.state), `${showTime(language, x.createdAt, c.zoneId, t)} · ${megabytes(x.length)} MB${x.current ? ` · ${t.documentCurrent}` : ''}`]]}/>
        {x.state === 'CleanTransport' && data.canOpen && <Button type="button" variant="outline" disabled={disabled || busy} onClick={() => open(x)}>{t.documentOpen}</Button>}</li>)}</ul>}
      {data.available && !data.canOpen && data.items.length > 0 && <p data-state="hidden">{t.documentNoOpen}</p>}
      {data.canUpload && <form className="form-sheet" aria-label={t.documentUpload} onSubmit={e => { e.preventDefault(); upload(input.current?.files?.[0]) }}>
        <div className="form-grid"><div className="form-field"><label htmlFor="contract-document">{t.documentChoose}</label> <input ref={input} id="contract-document" type="file" accept={data.allowedTypes.join(',')} disabled={disabled || busy}/></div></div>
        <p>{t.documentLimit.replace('{size}', String(megabytes(data.maxBytes)))}</p><Button type="submit" disabled={disabled || busy}>{t.documentUpload}</Button></form>}</>}
    <p role="status">{notice}</p></section>
}
