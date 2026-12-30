import { ApiError, request } from './api'
import { isGuid } from './identifiers'

// UAT QA-055 (30.12.2026): the documents of one vessel certificate or one invoice (RecordFileEndpoints). Closed shapes: an answer that does not
// fit is refused as a whole. The bytes are declared first (type, size, checksum), then exactly those bytes are sent and scanned by the server.
export const recordFileTypes = ['application/pdf', 'image/png', 'image/jpeg'] as const
export type RecordFileType = typeof recordFileTypes[number]
export type RecordFileOwner = { kind: 'certificate'; vessel: string; id: string } | { kind: 'invoice'; id: string }
export type RecordFile = { id: string; ownerKind: 'CERTIFICATE' | 'INVOICE'; ownerId: string; name: string; mime: RecordFileType; length: number
  state: 'Pending' | 'Receiving' | 'CleanTransport' | 'Abandoned' | 'Withdrawn'; createdAt: string; uploadedByYou: boolean; canWithdraw: boolean; version: number }
// truncated: the record holds more documents (or more of this reader's own unfinished attempts) than the list carries (50 and 10).
export type RecordFileList = { items: RecordFile[]; canWrite: boolean; available: boolean; maxBytes: number; allowedTypes: RecordFileType[]; truncated: boolean }

const fail = (): never => { throw new ApiError(502, 'invalid_record_file_contract') }
const object = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const exact = (v: Record<string, unknown>, keys: string[]) => Object.keys(v).length === keys.length && keys.every(k => Object.hasOwn(v, k))
const count = (v: unknown, min = 0): v is number => typeof v === 'number' && Number.isSafeInteger(v) && v >= min
const states = ['Pending', 'Receiving', 'CleanTransport', 'Abandoned', 'Withdrawn']
const ownerKind = (o: RecordFileOwner) => o.kind === 'invoice' ? 'INVOICE' : 'CERTIFICATE'

export function decodeRecordFile(v: unknown, owner: RecordFileOwner): RecordFile {
  if (!object(v) || !exact(v, ['id', 'ownerKind', 'ownerId', 'name', 'mime', 'length', 'state', 'createdAt', 'uploadedByYou', 'canWithdraw', 'version']) || !isGuid(v.id) ||
    v.ownerKind !== ownerKind(owner) || v.ownerId !== owner.id || typeof v.name !== 'string' || v.name.length < 1 || v.name.length > 120 ||
    !recordFileTypes.includes(v.mime as RecordFileType) || !count(v.length, 1) || !states.includes(v.state as string) || typeof v.createdAt !== 'string' || Number.isNaN(Date.parse(v.createdAt)) ||
    typeof v.uploadedByYou !== 'boolean' || typeof v.canWithdraw !== 'boolean' || !count(v.version)) return fail()
  return v as RecordFile
}
export function decodeRecordFiles(v: unknown, owner: RecordFileOwner): RecordFileList {
  if (!object(v) || !exact(v, ['items', 'canWrite', 'available', 'maxBytes', 'allowedTypes', 'truncated']) || !Array.isArray(v.items) || v.items.length > 60 || typeof v.canWrite !== 'boolean' ||
    typeof v.available !== 'boolean' || !count(v.maxBytes) || !Array.isArray(v.allowedTypes) || v.allowedTypes.length > 12 || !v.allowedTypes.every(t => recordFileTypes.includes(t as RecordFileType)) ||
    typeof v.truncated !== 'boolean') return fail()
  const items = v.items.map(x => decodeRecordFile(x, owner))
  // The server caps the accepted documents at 50 and this reader's own unfinished attempts at 10 (RecordFileEndpoints.List).
  if (items.filter(f => f.state === 'CleanTransport').length > 50 || items.filter(f => f.state !== 'CleanTransport').length > 10 || items.some(f => f.state === 'Withdrawn')) return fail()
  return { items, canWrite: v.canWrite, available: v.available, maxBytes: v.maxBytes as number, allowedTypes: [...new Set(v.allowedTypes as RecordFileType[])], truncated: v.truncated }
}

const base = (o: RecordFileOwner) => {
  if (!isGuid(o.id) || o.kind === 'certificate' && !isGuid(o.vessel)) throw new ApiError(400, 'invalid_context')
  return o.kind === 'invoice' ? `finance/invoices/${o.id}/files` : `vessels/${o.vessel}/certificates/${o.id}/files`
}
const sha256 = async (bytes: ArrayBuffer) => Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256', bytes)), x => x.toString(16).padStart(2, '0')).join('').toUpperCase()
const command = (csrf: string, body: object, key?: string): RequestInit => ({ method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, ...(key ? { 'Idempotency-Key': key } : {}) }, body: JSON.stringify(body) })

/** The type the server accepts for this file, from its declared type or (when the browser gives none) its extension; null when not accepted. */
export function acceptedType(file: Pick<File, 'name' | 'type'>, allowed: readonly RecordFileType[]): RecordFileType | null {
  const ext = file.name.toLowerCase().split('.').pop() ?? ''
  const type = (file.type || (ext === 'pdf' ? 'application/pdf' : ext === 'png' ? 'image/png' : ext === 'jpg' || ext === 'jpeg' ? 'image/jpeg' : '')) as RecordFileType
  return allowed.includes(type) ? type : null
}
/** The server's name rule (letters, digits, space, - and _, one dot, the extension of the type), kept recognisable. */
export function safeFileName(name: string, mime: RecordFileType): string {
  const ext = mime === 'application/pdf' ? '.pdf' : mime === 'image/png' ? '.png' : '.jpg'
  const stem = name.replace(/\.[^.]*$/, '').normalize('NFC').replace(/[^\p{L}\p{N} _-]/gu, '_').replace(/\s+/g, ' ').trim().slice(0, 120 - ext.length) || 'document'
  return (stem.length < 1 ? 'document' : stem) + ext
}

export const recordFilesApi = {
  list: async (owner: RecordFileOwner, signal: AbortSignal) => decodeRecordFiles(await request<unknown>(base(owner), signal), owner),
  upload: async (owner: RecordFileOwner, file: File, mime: RecordFileType, csrf: string, signal: AbortSignal) => {
    const bytes = await file.arrayBuffer()
    const staged = decodeRecordFile(await request<unknown>(base(owner), signal, command(csrf, { name: safeFileName(file.name, mime), mime, length: bytes.byteLength, checksum: await sha256(bytes) }, crypto.randomUUID())), owner)
    const done = decodeRecordFile(await request<unknown>(`${base(owner)}/${staged.id}/bytes`, signal, { method: 'PUT', headers: { 'Content-Type': mime, 'X-CSRF-TOKEN': csrf }, body: bytes }), owner)
    if (done.id !== staged.id || done.state !== 'CleanTransport') fail()
    return done
  },
  withdraw: async (owner: RecordFileOwner, f: RecordFile, csrf: string, signal: AbortSignal) => {
    const row = decodeRecordFile(await request<unknown>(`${base(owner)}/${f.id}/withdraw`, signal, command(csrf, { expectedVersion: f.version })), owner)
    if (row.id !== f.id) fail()
    return row
  },
  open: async (owner: RecordFileOwner, f: RecordFile, csrf: string, signal: AbortSignal) => {
    const access = await request<{ token?: unknown }>(`${base(owner)}/${f.id}/access`, signal, { method: 'POST', headers: { 'X-CSRF-TOKEN': csrf } })
    if (typeof access?.token !== 'string') fail()
    const response = await fetch(`/api/v1/${base(owner)}/${f.id}/bytes`, { credentials: 'same-origin', cache: 'no-store', signal, headers: { 'X-File-Capability': access.token as string } })
    if (!response.ok) throw new ApiError(response.status, 'file_bytes_unavailable')
    const bytes = await response.arrayBuffer()
    if (bytes.byteLength !== f.length) throw new ApiError(502, 'file_bytes_unavailable')
    return new Blob([bytes], { type: f.mime })
  },
}
