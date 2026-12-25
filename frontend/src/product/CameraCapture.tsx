import { useEffect, useId, useRef, useState } from 'react'
import { Button } from '../components/ui/button'
import type { Locale } from '../i18n'
import { PhotoRefused, photoName, preparePhoto } from './image-metadata'
import { mobileCopy } from './MobileInbox'
import './mobile-inbox.css'

// NP-07: an evidence photo from the phone camera. The photo input with capture opens the camera on a phone; where the browser cannot do that,
// the live camera (getUserMedia) is offered. Location and camera details are removed unless the person keeps them on purpose. The result is a
// File for the caller's existing upload (staging, malware scan, record link): this component uploads nothing itself.
const megabytes = (bytes: number) => Math.round(bytes / 104857.6) / 10
// keepAllowed false (RAD-007 photo reading): the details are always removed and the "keep" choice is not offered.
export function CameraCapture({ language, allowedTypes, maxBytes, disabled, onPhoto, keepAllowed = true }: {
  language: Locale; allowedTypes: readonly string[]; maxBytes: number; disabled?: boolean; onPhoto: (file: File | null) => void; keepAllowed?: boolean
}) {
  const c = mobileCopy[language], id = useId(), input = useRef<HTMLInputElement>(null), video = useRef<HTMLVideoElement>(null), stream = useRef<MediaStream | null>(null)
  const [keep, setKeep] = useState(false), [photo, setPhoto] = useState<File | null>(null), [kept, setKept] = useState(false), [problem, setProblem] = useState(''), [live, setLive] = useState(false)
  const types = allowedTypes.filter(t => t === 'image/jpeg' || t === 'image/png')
  const canLive = typeof navigator !== 'undefined' && !!navigator.mediaDevices?.getUserMedia && types.includes('image/jpeg')
  const stop = () => { stream.current?.getTracks().forEach(t => t.stop()); stream.current = null; setLive(false) }
  useEffect(() => stop, [])
  const accept = async (blob: Blob, keepDetails: boolean) => {
    setProblem('')
    try { const file = await preparePhoto(blob, keepDetails, types, maxBytes); setPhoto(file); setKept(keepDetails); onPhoto(file) }
    catch (e) { setPhoto(null); onPhoto(null); setProblem(e instanceof PhotoRefused && e.message in c ? c[e.message as 'photo_type'] : c.photo_unreadable) }
  }
  const openLive = async () => {
    setProblem('')
    try {
      stream.current = await navigator.mediaDevices.getUserMedia({ video: { facingMode: 'environment' }, audio: false })
      setLive(true)
      requestAnimationFrame(() => { if (video.current && stream.current) { video.current.srcObject = stream.current; void video.current.play().catch(() => undefined) } })
    } catch { stop(); setProblem(c.cameraDenied) }
  }
  // A frame drawn on a canvas carries no EXIF or location at all.
  const shoot = () => {
    const v = video.current; if (!v || !v.videoWidth) return
    const canvas = document.createElement('canvas'); canvas.width = v.videoWidth; canvas.height = v.videoHeight
    canvas.getContext('2d')?.drawImage(v, 0, 0)
    canvas.toBlob(blob => { stop(); if (blob) void accept(new File([blob], photoName('image/jpeg'), { type: 'image/jpeg' }), false); else setProblem(c.photo_unreadable) }, 'image/jpeg', 0.9)
  }
  if (types.length === 0) return null
  return <div className="camera-capture" data-testid="camera-capture">
    {keepAllowed && <><label className="camera-capture__keep"><input type="checkbox" checked={keep} disabled={disabled} onChange={e => setKeep(e.target.checked)} aria-describedby={`${id}-keep`}/> {c.keepDetails}</label>
    <small id={`${id}-keep`}>{c.keepDetailsHint}</small></>}
    <input ref={input} id={`${id}-file`} className="camera-capture__file" type="file" accept={types.join(',')} capture="environment" tabIndex={-1} aria-hidden="true"
      onChange={e => { const f = e.target.files?.[0]; if (f) void accept(f, keep && keepAllowed); e.target.value = '' }}/>
    <div className="mobile-inbox__actions">
      <Button type="button" className="mobile-inbox__action" disabled={disabled || live} onClick={() => input.current?.click()}>{c.cameraTake}</Button>
      {canLive && !live && <Button type="button" variant="outline" className="mobile-inbox__action" disabled={disabled} onClick={() => void openLive()}>{c.cameraLive}</Button>}
      {photo && <Button type="button" variant="ghost" className="mobile-inbox__action" disabled={disabled} onClick={() => { setPhoto(null); onPhoto(null) }}>{c.removePhoto}</Button>}
    </div>
    {live && <><video ref={video} className="camera-capture__video" playsInline muted aria-label={c.cameraLive}/>
      <div className="mobile-inbox__actions"><Button type="button" className="mobile-inbox__action" onClick={shoot}>{c.cameraShoot}</Button>
        <Button type="button" variant="outline" className="mobile-inbox__action" onClick={stop}>{c.cancel}</Button></div></>}
    {photo && <p role="status" data-kept={kept}>{c.photoReady.replace('{{size}}', String(megabytes(photo.size)))} {kept ? c.photoKept : c.photoStripped}</p>}
    {problem && <p role="alert">{problem}</p>}
  </div>
}
