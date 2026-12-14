import { useCallback, useRef } from 'react'
import { VesselFiles } from './VesselFiles'
import { VesselDocuments } from './VesselDocuments'
import { presentationLabel } from '../i18n/labels'

/**
 * DESIGN-02 (Detail.dc.html, no tabs on a record page): the vessel's files and its document drafts are two stacked section
 * cards. Each editor keeps its own draft; the page sees one combined unsaved/transfer state, so a draft in either one keeps
 * the navigation guard armed.
 */
export function VesselAttachments(props: Parameters<typeof VesselFiles>[0]) {
  const { onDirty, onSaving } = props
  const dirty = useRef({ files: false, documents: false }), busy = useRef({ files: false, documents: false })
  const report = useCallback((store: typeof dirty, key: 'files' | 'documents', value: boolean, emit: (value: boolean) => void) => {
    store.current = { ...store.current, [key]: value }
    emit(store.current.files || store.current.documents)
  }, [])
  const files = { ...props, onDirty: (v: boolean) => report(dirty, 'files', v, onDirty), onSaving: (v: boolean) => report(busy, 'files', v, onSaving) }
  const documents = { ...props, onDirty: (v: boolean) => report(dirty, 'documents', v, onDirty), onSaving: (v: boolean) => report(busy, 'documents', v, onSaving) }
  return <div className="erp-section-stack" aria-label={presentationLabel(props.language, 'attachmentContext')} role="group">
    <div className="erp-section-card"><VesselFiles {...files} /></div>
    <div className="erp-section-card"><VesselDocuments {...documents} /></div>
  </div>
}
