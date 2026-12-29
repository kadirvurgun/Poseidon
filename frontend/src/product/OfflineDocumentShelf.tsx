import { useEffect, useRef, useState } from 'react'
import { formatInstant } from '../lib/datetime'
import { localizedCopy } from '../i18n/messages'
import type { Locale } from '../i18n'
import { Button } from '../components/ui/button'
import { session as readSession } from './api'
import { ControlledDocumentShelf, fetchOfflineDocumentSnapshot, offlineCopyWindow, offlineDocumentFreshness, offlineIdentity, rememberOfflineIdentity,
  type OfflineDocumentNotStoredReason, type OfflineDocumentShelfState, type OfflineDocumentSnapshot, type StoredOfflineDocument } from './controlled-document-offline'
import './offline-enterprise.css'

const copy = localizedCopy('OfflineDocumentShelf_tsx_copy')
const fill = (template: string, values: Record<string, string>) =>
  template.replace(/\{\{(\w+)\}\}/g, (match, key: string) => values[key] ?? match)

// OFF-04 / RAD-001-AC7: the controlled documents in force for this vessel, readable offline from the last
// synchronized encrypted copy with "Revision X · synced: <server time>". Read-only: there is no edit,
// acknowledgement or approval here. An expired copy, a suspect device clock, an unchecked currency or a newer
// revision on the server is never presented as current.
export type ShelfAccess = Pick<typeof ControlledDocumentShelf, 'open'>
type Phase = 'loading' | 'noIdentity' | 'unavailable' | 'ready'
type Viewer = { document: StoredOfflineDocument; url: string | null; failed: boolean }
type Copy = typeof copy[Locale]
const notStoredText = (t: Copy, reason: OfflineDocumentNotStoredReason) => ({ ACCESS_REFUSED: t.notStoredAccess, NOT_FOUND: t.notStoredMissing,
  INTEGRITY_MISMATCH: t.notStoredIntegrity, REFUSED: t.notStoredRefused, SERVER_ERROR: t.notStoredServer, STORAGE_FAILED: t.notStoredStorage })[reason]

export function OfflineDocumentShelf({ vessel, language, offline, shelfAccess = ControlledDocumentShelf, now = Date.now }: {
  vessel: string; language: Locale; offline: boolean; shelfAccess?: ShelfAccess; now?: () => number }) {
  const t = copy[language]
  const [phase, setPhase] = useState<Phase>('loading')
  const [state, setState] = useState<OfflineDocumentShelfState | null>(null)
  const [fetchedServer, setServer] = useState<OfflineDocumentSnapshot | null>(null)
  const [sync, setSync] = useState<{ busy: boolean; done: number; total: number; result: 'ok' | 'partial' | 'failed' | null; missing: number }>({ busy: false, done: 0, total: 0, result: null, missing: 0 })
  const [viewer, setViewer] = useState<Viewer | null>(null)
  const shelf = useRef<ControlledDocumentShelf | null>(null)
  const url = useRef<string | null>(null)
  const release = () => { if (url.current) { URL.revokeObjectURL(url.current); url.current = null } }

  useEffect(() => {
    const controller = new AbortController()
    ;(async () => {
      if (!offline) {
        try {
          const user = await readSession(controller.signal)
          rememberOfflineIdentity(user.authenticated && user.tenantId && user.actorId ? { tenantId: user.tenantId, actorId: user.actorId } : null)
        } catch { /* keep the identity verified earlier in this tab, if any */ }
      }
      const identity = offlineIdentity()
      if (!identity) { setPhase('noIdentity'); return }
      try { shelf.current = await shelfAccess.open(identity, vessel) } catch { setPhase('unavailable'); return }
      if (controller.signal.aborted) return
      setState(await shelf.current.read().catch(() => null))
      setPhase('ready')
    })()
    return () => { controller.abort(); shelf.current?.close(); shelf.current = null; release() }
  }, [vessel]) // eslint-disable-line react-hooks/exhaustive-deps -- the shelf is opened once per vessel; connectivity changes only refresh currency below

  // Back online: ask the server which revisions are in force now (metadata only, no bytes, no access record).
  useEffect(() => {
    if (offline || phase !== 'ready') return
    const controller = new AbortController()
    fetchOfflineDocumentSnapshot(vessel, controller.signal).then(value => { if (!controller.signal.aborted) setServer(value) }, () => { if (!controller.signal.aborted) setServer(null) })
    return () => controller.abort()
  }, [offline, phase, vessel])

  const synchronize = async () => {
    if (!shelf.current || offline) return
    setSync({ busy: true, done: 0, total: 0, result: null, missing: 0 })
    try {
      const next = await shelf.current.synchronize(new AbortController().signal, (done, total) => setSync(s => ({ ...s, done, total })))
      setState(next); setServer(next.snapshot)
      setSync({ busy: false, done: 0, total: 0, result: next.notStored.length ? 'partial' : 'ok', missing: next.notStored.length })
    } catch { setSync({ busy: false, done: 0, total: 0, result: 'failed', missing: 0 }) }
  }
  const open = async (document: StoredOfflineDocument) => {
    release()
    try {
      const bytes = await shelf.current!.content(document)
      url.current = URL.createObjectURL(new Blob([bytes], { type: document.mime }))
      setViewer({ document, url: url.current, failed: false })
    } catch { setViewer({ document, url: null, failed: true }) }
  }
  const when = (value: string) => formatInstant(new Date(value), { locale: language })

  if (phase === 'loading') return <section className="offline-document-shelf" aria-label={t.title}><p role="status">{t.loading}</p></section>
  const snapshot = state?.snapshot ?? null
  // Offline there is no server answer: currency is unknown, never the answer of an earlier connection.
  const server = offline ? null : fetchedServer
  const copyWindow = snapshot ? offlineCopyWindow(snapshot, now()) : null
  const item = (documentId: string) => snapshot?.items.find(x => x.documentId === documentId)
  return <section className="offline-document-shelf" aria-labelledby="offline-document-shelf-title" data-testid="offline-document-shelf" data-window={copyWindow ?? 'none'}>
    <h2 id="offline-document-shelf-title">{t.title}</h2>
    <p className="technical-note">{t.readOnly}</p>
    {phase === 'noIdentity' && <p role="status" data-testid="offline-document-no-identity">{t.noIdentity}</p>}
    {phase === 'unavailable' && <p role="status" data-testid="offline-document-unavailable">{t.unavailable}</p>}
    {phase === 'ready' && <>
      {offline && <p role="status" data-testid="offline-document-offline">{t.offline}</p>}
      {!offline && <div className="offline-document-actions">
        <Button type="button" variant="outline" disabled={sync.busy} onClick={synchronize}>{sync.busy ? fill(t.syncing, { done: String(sync.done), total: String(sync.total) }) : t.sync}</Button>
        {sync.result === 'ok' && <p role="status">{t.synced}</p>}
        {sync.result === 'partial' && <p role="alert" data-testid="offline-document-partial">{fill(t.syncedPartial, { count: String(sync.missing) })}</p>}
        {sync.result === 'failed' && <p role="alert">{t.syncFailed}</p>}
      </div>}
      {!snapshot ? <p role="status" data-testid="offline-document-empty">{t.noCopy}</p> : <>
        {copyWindow === 'expired' && <p role="alert" data-testid="offline-document-expired">{fill(t.expired, { at: when(snapshot.notAfter) })}</p>}
        {copyWindow === 'clockSuspect' && <p role="alert" data-testid="offline-document-clock">{t.clockSuspect}</p>}
        {snapshot.truncated && <p role="alert" data-testid="offline-document-truncated">{fill(t.truncated, { count: String(snapshot.omittedCount + snapshot.items.filter(x => x.contentState !== 'INCLUDED').length) })}</p>}
        {snapshot.items.length === 0 ? <p role="status">{t.none}</p> :
          <ul className="technical-list" aria-label={t.documents}>{snapshot.items.map(x => {
            const stored = x.contentState === 'INCLUDED' ? state!.stored.find(s => s.documentId === x.documentId) : undefined
            // QA finding 6: a revision this device could not store is "not available offline" with its reason; it carries
            // no copy band with the sync time and no open action, so it can never read as a current copy.
            const missing = x.contentState === 'INCLUDED' && !stored ? state!.notStored.find(s => s.documentId === x.documentId) : undefined
            const freshness = offlineDocumentFreshness({ documentId: x.documentId, revision: x.revision }, offline ? null : server)
            const live = server?.items.find(s => s.documentId === x.documentId)
            return <li key={x.documentId} data-testid={'offline-document-' + x.documentId} data-freshness={stored ? freshness : 'notStored'} data-window={copyWindow ?? 'none'}
              data-copy={stored ? 'stored' : 'notStored'}>
              <strong>{x.code}</strong> · {x.title}
              {stored ? <p className="offline-document-band" data-testid="offline-document-band">{fill(t.band, { revision: String(x.revision), at: when(snapshot.snapshotAt) })}</p>
                : <p className="offline-document-band" data-testid="offline-document-band-missing">{fill(t.bandNotStored, { revision: String(x.revision) })}</p>}
              <p className="technical-note">{fill(t.effectiveFrom, { at: when(x.effectiveFrom) })}</p>
              {freshness === 'stale' && live && <p role="alert" data-testid="offline-document-stale">{fill(t.stale, { revision: String(live.revision) })}</p>}
              {freshness === 'withdrawn' && <p role="alert" data-testid="offline-document-withdrawn">{t.withdrawn}</p>}
              {freshness === 'unknown' && !offline && <p role="status">{t.unknownFreshness}</p>}
              {x.contentState === 'DOWNLOAD_RESTRICTED' ? <p role="status">{t.restricted}</p>
                : x.contentState === 'OVER_QUOTA' ? <p role="status">{t.overQuota}</p>
                : stored ? <Button type="button" variant="link" onClick={() => open(stored)}>{t.open}</Button>
                : missing ? <p role="alert" data-testid="offline-document-not-stored" data-reason={missing.reason}>{notStoredText(t, missing.reason)}</p>
                : <p role="status">{t.notStored}</p>}
            </li>
          })}</ul>}
      </>}
      {viewer && <section className="technical-viewer" aria-label={t.viewer} data-testid="offline-document-viewer">
        <p className="offline-document-band" data-window={copyWindow ?? 'none'}>{item(viewer.document.documentId)?.code} · {fill(t.band, { revision: String(viewer.document.revision), at: snapshot ? when(snapshot.snapshotAt) : t.unknownTime })}</p>
        {copyWindow === 'expired' && <p role="alert">{fill(t.expired, { at: when(snapshot!.notAfter) })}</p>}
        {viewer.failed || !viewer.url ? <p role="alert" data-testid="offline-document-invalid">{t.copyInvalid}</p> : <>
          {viewer.document.attribution && <p className="technical-note" aria-label={t.watermark}>{viewer.document.attribution}</p>}
          {viewer.document.mime === 'application/pdf' ? <object data={viewer.url} type="application/pdf" aria-label={'r' + viewer.document.revision} width="100%" height="480"/>
            : viewer.document.mime.startsWith('image/') ? <img src={viewer.url} alt={'r' + viewer.document.revision} style={{ maxWidth: '100%' }}/>
            : <p role="status">{t.unsupported}</p>}
        </>}
        <Button type="button" variant="outline" onClick={() => { release(); setViewer(null) }}>{t.close}</Button>
      </section>}
    </>}
  </section>
}
