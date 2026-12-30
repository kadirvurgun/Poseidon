import { useCallback, useEffect, useRef, useState } from 'react'
import { localizedText } from '../i18n/messages'
import { Button } from '../components/ui/button'
import { MeasurementPointsPanel } from './PmsPanels'
import { snapshot, type Asset } from './technical-api'
import { Facts, Missing, name, Panel, Read, word, type Copy, type Go } from './technical-screens-view'
import { SystemValue } from '../components/CodeLabel'
import { AboutNote } from '../components/patterns/AboutNote'

// 13.05 qr-asset-scan, 63.03 paragraph:111-135. The product has no signed label store, so a label is read as the equipment code that the
// register already holds. A match finds a record; it is no proof of the item, the person or the place. Nothing scanned is stored or sent.
type Detector = { detect: (source: HTMLVideoElement) => Promise<{ rawValue: string }[]> }
type DetectorType = { new (options: { formats: string[] }): Detector; getSupportedFormats?: () => Promise<string[]> }
const formats = ['qr_code', 'code_128', 'code_39', 'data_matrix']
const detectorType = () => (globalThis as unknown as { BarcodeDetector?: DetectorType }).BarcodeDetector

// The whole text must be the code. A link, a part of a code or a longer text finds nothing.
export const findByCode = (items: readonly Asset[], text: string) => { const code = text.trim(); return code ? items.find(a => a.code === code) ?? null : null }

function Camera({ x, onRead }: { x: Copy; onRead: (text: string) => void }) {
  const [state, setState] = useState<'off' | 'on' | 'failed'>('off'), video = useRef<HTMLVideoElement>(null), read = useRef(onRead)
  useEffect(() => { read.current = onRead }, [onRead])
  useEffect(() => {
    if (state !== 'on') return
    let stopped = false, stream: MediaStream | null = null, timer = 0
    const stop = () => { stopped = true; clearTimeout(timer); stream?.getTracks().forEach(track => track.stop()); stream = null }
    const hidden = () => { if (document.hidden) setState('off') }
    document.addEventListener('visibilitychange', hidden)
    ;(async () => {
      const Type = detectorType()!, supported = await Type.getSupportedFormats?.() ?? formats
      const detector = new Type({ formats: formats.filter(f => supported.includes(f)) })
      const opened = await navigator.mediaDevices.getUserMedia({ video: { facingMode: 'environment' }, audio: false })
      stream = opened
      if (stopped || !video.current) { opened.getTracks().forEach(track => track.stop()); return }
      video.current.srcObject = opened; await video.current.play()
      const look = async () => {
        if (stopped || !video.current) return
        const found = (await detector.detect(video.current))[0]?.rawValue
        if (stopped) return
        if (found) { stop(); setState('off'); read.current(found) } else timer = window.setTimeout(() => void look().catch(fail), 250)
      }
      await look()
    })().catch(fail)
    function fail() { if (!stopped) { stop(); setState('failed') } }
    return () => { stop(); document.removeEventListener('visibilitychange', hidden) }
  }, [state])
  if (!detectorType() || !navigator.mediaDevices?.getUserMedia) return <p role="note" data-state="camera-unavailable">{x.s.scanNoCamera}</p>
  return <>
    {state === 'failed' && <p role="alert">{x.s.scanCameraFailed}</p>}
    {state === 'on' ? <><video ref={video} muted playsInline aria-label={x.s.scanCamera} style={{ maxWidth: '100%', maxHeight: '50vh' }}/><p role="status">{x.s.scanLooking}</p>
      <Button type="button" variant="outline" onClick={() => setState('off')}>{x.s.scanStop}</Button></>
      : <Button type="button" variant="outline" onClick={() => setState('on')}>{x.s.scanCamera}</Button>}
  </>
}

export function AssetScanScreen({ vessel, x, go }: { vessel: string; x: Copy; go: Go }) {
  const load = useCallback((signal: AbortSignal) => snapshot(vessel, signal), [vessel])
  const [text, setText] = useState(''), [asked, setAsked] = useState<string | null>(null)
  return <Read load={load} x={x}>{equipment => {
    const asset = asked === null ? null : findByCode(equipment.items, asked)
    return <>
      <Panel title={localizedText(x.language, 'pairs.m_13a0000000000004')}>
        <form className="form-sheet" onSubmit={e => { e.preventDefault(); setAsked(text) }}>
          <div className="form-grid"><label className="risk-field"><span>{x.s.scanCode}</span><input value={text} maxLength={200} autoComplete="off" autoCapitalize="off" spellCheck={false} onChange={e => setText(e.target.value)}/></label>
          <div className="form-row__tail"><Button type="submit" disabled={!text.trim()}>{x.s.scanFind}</Button></div></div></form>
        <Camera x={x} onRead={value => { const code = value.trim().slice(0, 200); setText(code); setAsked(code) }}/>
      </Panel>
      {asked !== null && !asset && <p role="alert" data-state="not-found">{x.s.scanNotFound} <bdi><SystemValue value={asked.trim()}/></bdi></p>}
      {asset && <div data-equipment={asset.id}><Panel title={name(asset.code, asset.name)}><p role="status">{x.s.scanFound}</p>
        <Facts x={x} rows={[[x.system, asset.systemFamily], [x.p.kind, asset.equipmentType], [x.p.criticality, word(x.p, 'crit_', asset.criticality ?? 'UNKNOWN')], [x.location, asset.location], [x.serial, asset.serialNumber],
          [x.status, asset.status], [x.s.provenance, <SystemValue key="p" value={asset.provenance}/>]]}/>
        <p><Button variant="link" onClick={() => go(`/app/equipment-component-profile/${vessel}?id=${asset.id}`)}>{x.s.scanOpenCard}</Button>{' '}
          <Button variant="link" onClick={() => go(`/app/work-order-center/${vessel}`)}>{x.workOrder}</Button>{' '}<Button variant="link" onClick={() => go(`/app/defects/${vessel}`)}>{x.findings}</Button></p>
        <AboutNote><p>{x.s.scanOpenWork}</p></AboutNote></Panel>
        <MeasurementPointsPanel key={asset.id} vessel={vessel} asset={asset.id} language={x.language}/></div>}
      <Missing fields={['SIGNED_LABEL', 'SCAN_RECORD', 'PHYSICAL_IDENTITY', 'OFFLINE_SCAN']} x={x}/>
    </>
  }}</Read>
}
