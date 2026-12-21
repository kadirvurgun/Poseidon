// NP-07: a photo leaves the phone without its hidden details unless the person keeps them on purpose. EXIF (GPS position, camera, time),
// XMP, IPTC and comments are removed from JPEG, and nothing after the end-of-image marker is kept; text, EXIF and time chunks from PNG. Picture data is copied byte for byte, so nothing is
// re-encoded and the evidence is not altered. The file then takes the normal secure upload path (staging, malware scan, record link).
export type PhotoType = 'image/jpeg' | 'image/png'
export class PhotoRefused extends Error {}

// JPEG markers kept: JFIF (APP0), ICC colour profile (APP2), Adobe colour transform (APP14). Every other APPn and COM goes.
const keptApp = new Set([0xe0, 0xe2, 0xee])
export function stripJpeg(bytes: Uint8Array): Uint8Array<ArrayBuffer> {
  if (bytes.length < 4 || bytes[0] !== 0xff || bytes[1] !== 0xd8) throw new PhotoRefused('photo_unreadable')
  const out: number[][] = [[0xff, 0xd8]]; let at = 2
  while (at < bytes.length) {
    if (bytes[at] !== 0xff) throw new PhotoRefused('photo_unreadable')
    let marker = bytes[at + 1]
    while (marker === 0xff && at + 2 < bytes.length) { at++; marker = bytes[at + 1] }
    if (marker === undefined) throw new PhotoRefused('photo_unreadable')
    // End of image: the photo ends here. Anything after it (MPF second pictures, gain maps, maker extras with their own EXIF/GPS) is dropped.
    if (marker === 0xd9) { out.push([0xff, 0xd9]); break }
    // Start of scan: the header and the compressed picture data are copied as they are, up to the next marker (progressive photos have several).
    if (marker === 0xda) {
      if (at + 3 >= bytes.length) throw new PhotoRefused('photo_unreadable')
      let end = at + 2 + (bytes[at + 2] << 8 | bytes[at + 3])
      while (end + 1 < bytes.length && !(bytes[end] === 0xff && bytes[end + 1] !== 0x00 && !(bytes[end + 1] >= 0xd0 && bytes[end + 1] <= 0xd7))) end++
      if (end + 1 >= bytes.length) throw new PhotoRefused('photo_unreadable')
      out.push(Array.from(bytes.subarray(at, end))); at = end; continue
    }
    if (marker >= 0xd0 && marker <= 0xd7 || marker === 0x01) { out.push([0xff, marker]); at += 2; continue }
    if (at + 3 >= bytes.length) throw new PhotoRefused('photo_unreadable')
    const length = bytes[at + 2] << 8 | bytes[at + 3]
    if (length < 2 || at + 2 + length > bytes.length) throw new PhotoRefused('photo_unreadable')
    const drop = marker === 0xfe || marker >= 0xe0 && marker <= 0xef && !keptApp.has(marker)
    if (!drop) out.push(Array.from(bytes.subarray(at, at + 2 + length)))
    at += 2 + length
  }
  const total = out.reduce((n, part) => n + part.length, 0), result = new Uint8Array(total); let o = 0
  for (const part of out) { result.set(part, o); o += part.length }
  return result
}

const pngSignature = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]
const droppedChunks = new Set(['tEXt', 'zTXt', 'iTXt', 'eXIf', 'tIME'])
export function stripPng(bytes: Uint8Array): Uint8Array<ArrayBuffer> {
  if (bytes.length < 8 || pngSignature.some((b, i) => bytes[i] !== b)) throw new PhotoRefused('photo_unreadable')
  const parts: Uint8Array[] = [bytes.subarray(0, 8)]; let at = 8
  while (at < bytes.length) {
    if (at + 12 > bytes.length) throw new PhotoRefused('photo_unreadable')
    const length = (bytes[at] << 24 >>> 0) + (bytes[at + 1] << 16) + (bytes[at + 2] << 8) + bytes[at + 3]
    const type = String.fromCharCode(...bytes.subarray(at + 4, at + 8)), end = at + 12 + length
    if (end > bytes.length) throw new PhotoRefused('photo_unreadable')
    if (!droppedChunks.has(type)) parts.push(bytes.subarray(at, end))
    at = end
    if (type === 'IEND') break
  }
  const result = new Uint8Array(parts.reduce((n, p) => n + p.length, 0)); let o = 0
  for (const p of parts) { result.set(p, o); o += p.length }
  return result
}

const pad = (n: number) => String(n).padStart(2, '0')
export const photoName = (type: PhotoType, at = new Date()) =>
  `photo-${at.getFullYear()}${pad(at.getMonth() + 1)}${pad(at.getDate())}-${pad(at.getHours())}${pad(at.getMinutes())}${pad(at.getSeconds())}.${type === 'image/png' ? 'png' : 'jpg'}`

// The file that is uploaded: the allowed types and size only; without "keep" the hidden details are gone.
export async function preparePhoto(file: Blob, keepDetails: boolean, allowed: readonly string[], maxBytes: number, at = new Date()): Promise<File> {
  const type = file.type as PhotoType
  if (type !== 'image/jpeg' && type !== 'image/png' || !allowed.includes(type)) throw new PhotoRefused('photo_type')
  const source = new Uint8Array(await file.arrayBuffer())
  const bytes = keepDetails ? source : type === 'image/jpeg' ? stripJpeg(source) : stripPng(source)
  if (bytes.length === 0) throw new PhotoRefused('photo_empty')
  if (bytes.length > maxBytes) throw new PhotoRefused('photo_too_large')
  return new File([bytes as Uint8Array<ArrayBuffer>], photoName(type, at), { type })
}
