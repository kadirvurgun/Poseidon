import { isGuid as guid } from './identifiers'
import { calendar, timestamp } from './date-validation'
import { ApiError, request, session } from './api'
import { profileFields } from './profile-contract'
import { isVesselStatus } from './directory-contract'
import type { Profile, ProfileCommand, ProfileHistory, ProfileContent } from './profile-contract'

// All untrusted JSON is checked before components see it.
type ObjectValue = Record<string, unknown>
const object = (v: unknown): v is ObjectValue => !!v && typeof v === 'object' && !Array.isArray(v)
const integer = (v: unknown, min: number, max = Number.MAX_SAFE_INTEGER): v is number => typeof v === 'number' && Number.isSafeInteger(v) && v >= min && v <= max
const text = (v: unknown, max = 500): v is string => typeof v === 'string' && v.length > 0 && v.length <= max && v.trim() === v && !Array.from(v).some(c => c.charCodeAt(0) < 32 || (c.charCodeAt(0) >= 127 && c.charCodeAt(0) <= 159))
const provenance = (v: unknown) => typeof v === 'string' && ['Synthetic', 'Missing', 'Unknown', 'DeclaredUnverified'].includes(v)

export function validDecimal(v: unknown): v is string {
  if (typeof v !== 'string' || v.length > 59 || v.trim() !== v || !/^[0-9]+(?:\.[0-9]+)?$/.test(v)) return false
  const [whole, rawFraction = ''] = v.split('.')
  const fraction = rawFraction.replace(/0+$/, '')
  const coefficient = (whole + fraction).replace(/^0+/, '')
  const max = '79228162514264337593543950335'
  return fraction.length <= 28 && (coefficient.length < max.length || (coefficient.length === max.length && coefficient <= max))
}
function validContent(v: unknown): boolean {
  if (!object(v) || Object.keys(v).length !== profileFields.length + 1) return false
  const pin = v.constructionRecord
  if (!(pin === null || object(pin) && Object.keys(pin).length === 3 && guid(pin.id) && integer(pin.revision, 1) && typeof pin.checksum === 'string' && /^[A-F0-9]{64}$(?![\s\S])/.test(pin.checksum))) return false
  return profileFields.every(([key, kind]) => {
    const field = v[key]
    if (!object(field) || Object.keys(field).some(k => k !== 'state' && k !== 'value')) return false
    if (field.state === 'Missing' || field.state === 'Unknown') return field.value === null
    if (field.state !== 'Known') return false
    if (kind === 'number') return validDecimal(field.value)
    if (!text(field.value)) return false
    if (key === 'imo') return /^[0-9]{7}$/.test(field.value)
    if (key === 'buildDate' || key === 'contractForConstructionDate') return calendar(field.value)
    if (key === 'sourceObservedAt') return timestamp(field.value)
    return true
  })
}
function decodeProfile(value: unknown, id: string): Profile {
  if (!object(value) || !guid(value.tenantId) || !object(value.vessel) || !guid(value.vessel.id) || value.vessel.id !== id ||
    !guid(value.vessel.companyId) || !text(value.vessel.code, 64) || !text(value.vessel.name, 200) ||
    (value.vessel.kind !== 'Ship' && value.vessel.kind !== 'Tug') || typeof value.vessel.canEdit !== 'boolean' || !isVesselStatus(value.vessel.status) || !integer(value.vessel.version, 1, 4294967295) ||
    !integer(value.version, 0, 4294967295) || !integer(value.revision, 0) || !provenance(value.provenance) || !validContent(value.content) ||
    (value.revision === 0 ? value.version !== 0 || value.savedAt !== null || value.provenance !== 'Missing' : value.version === 0 || !timestamp(value.savedAt))) throw new ApiError(502, 'invalid_contract')
  return value as Profile
}
function decodeHistory(value: unknown, offset: number): ProfileHistory {
  if (!object(value) || !integer(value.offset, 0, 100000) || value.offset !== offset || value.limit !== 25 ||
    typeof value.hasMore !== 'boolean' || !Array.isArray(value.items) || value.items.length > 25 ||
    (value.hasMore && value.items.length !== 25)) throw new ApiError(502, 'invalid_contract')
  let previous = Infinity
  for (const row of value.items) {
    if (!object(row) || !integer(row.revision, 1) || row.revision >= previous || !timestamp(row.savedAt) ||
      !provenance(row.provenance) || !validContent(row.content)) throw new ApiError(502, 'invalid_contract')
    previous = row.revision
  }
  return value as ProfileHistory
}
async function response(path: string, signal: AbortSignal, init?: RequestInit): Promise<unknown> {
  try { return await request<unknown>(path, signal, init) }
  catch (error) { if (error instanceof SyntaxError) throw new ApiError(502, 'invalid_contract'); throw error }
}
const path = (id: string) => `vessels/${encodeURIComponent(id)}/regulatory-profile`
export const loadProfile = async (id: string, signal: AbortSignal) => decodeProfile(await response(path(id), signal), id)
export const loadProfileHistory = async (id: string, offset: number, signal: AbortSignal) => decodeHistory(await response(`${path(id)}/history?offset=${offset}&limit=25`, signal), offset)
export const saveProfile = async (id: string, command: ProfileCommand, csrf: string, key: string, signal: AbortSignal) =>
  decodeProfile(await response(path(id), signal, { method: 'PUT', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': key }, body: JSON.stringify(command) }), id)


// Owner hints never authorize profile reads or writes. This proof comes from the
// real session endpoint immediately around each protected operation.
export async function loadProfileSession(signal: AbortSignal) {
  const value: unknown = await session(signal)
  if (!object(value)) throw new ApiError(502, 'invalid_contract')
  if (value.authenticated !== true) throw new ApiError(401, 'authentication_required')
  if (value.canRead !== true || value.setupRequired !== false) throw new ApiError(403, 'permission_denied')
  if (!guid(value.actorId) || !guid(value.tenantId) || typeof value.csrfToken !== 'string' || value.csrfToken.length < 16 ||
      value.csrfToken.length > 2048 || Array.from(value.csrfToken).some(c => c.charCodeAt(0) < 32 || c.charCodeAt(0) === 127)) throw new ApiError(502, 'invalid_contract')
  return Object.freeze({ owner: value.tenantId.toLowerCase()+'/'+value.actorId.toLowerCase(), tenant: value.tenantId.toLowerCase(), csrf: value.csrfToken })
}
type ProfileInput = { state: 'Known' | 'Missing' | 'Unknown'; value: string | null }
function profileInput(value: unknown): ProfileInput {
  if (!object(value) || Object.keys(value).length !== 2 || !Object.hasOwn(value, 'state') || !Object.hasOwn(value, 'value') ||
      value.state !== 'Known' && value.state !== 'Missing' && value.state !== 'Unknown' ||
      value.value !== null && typeof value.value !== 'string' || value.state !== 'Known' && value.value !== null)
    throw new ApiError(502, 'invalid_contract')
  return { state: value.state, value: value.value }
}
function normalizedProfileContent(value: ProfileContent): string {
  if (!object(value)) throw new ApiError(502, 'invalid_contract')
  const fields = profileFields.map(([key, kind]) => {
    const field = profileInput(value[key])
    if (field.state !== 'Known') return [key, field.state, null]
    if (field.value == null && kind === 'text') return [key, 'Missing', null]
    if (typeof field.value !== 'string') throw new ApiError(502, 'invalid_contract')
    let normalized = field.value.trim()
    if (kind === 'number') {
      if (!validDecimal(normalized) || normalized !== field.value) throw new ApiError(502, 'invalid_contract')
      const [whole, fraction = ''] = normalized.split('.')
      const tail = fraction.replace(/0+$/, '')
      normalized = (whole.replace(/^0+/, '') || '0')+(tail ? '.'+tail : '')
    } else if (!normalized) return [key, 'Missing', null]
    if (key === 'sourceObservedAt') {
      if (!timestamp(normalized)) throw new ApiError(502, 'invalid_contract')
      const fraction = /\.(\d+)(?=Z|[+-]\d{2}:\d{2}$)/.exec(normalized)?.[1] ?? ''
      const milliseconds = Date.parse(normalized.replace(/\.\d+(?=Z|[+-]\d{2}:\d{2}$)/, ''))
      normalized = (BigInt(milliseconds)*10000n+BigInt(fraction.padEnd(7, '0'))).toString()
    }
    return [key, 'Known', normalized]
  })
  const pin = value.constructionRecord
  if (!(pin === null || object(pin) && Object.keys(pin).length === 3 && guid(pin.id) && integer(pin.revision, 1) &&
      typeof pin.checksum === 'string' && /^[A-F0-9]{64}$(?![\s\S])/.test(pin.checksum))) throw new ApiError(502, 'invalid_contract')
  return JSON.stringify([fields, pin === null ? null : [pin.id.toLowerCase(), pin.revision, pin.checksum]])
}
export const profileContentMatches = (left: ProfileContent, right: ProfileContent) => normalizedProfileContent(left) === normalizedProfileContent(right)
export type ProfileAttempt = Readonly<{ owner: string; vessel: string; route: string; method: 'PUT'; body: string; key: string; expectedVersion: number; nextRevision: number; unknown: boolean }>
export async function saveProfileAttempt(value: ProfileAttempt, csrf: string, signal: AbortSignal) {
  if (value.route !== path(value.vessel) || value.method !== 'PUT' || !guid(value.key)) throw new ApiError(502, 'invalid_contract')
  const command = JSON.parse(value.body) as ProfileCommand
  const result = decodeProfile(await response(value.route, signal, { method: value.method, headers: {
    'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': value.key,
  }, body: value.body }), value.vessel)
  // The server returns its ORIGINAL receipt before checking the latest xmin.
  // Bind that receipt to the captured command, never to a newer live head token.
  if (!object(command.content)) throw new ApiError(502, 'invalid_contract')
  const provenanceFields = [profileInput(command.content.declaration), profileInput(command.content.sourceReference)]
  const expectedProvenance = provenanceFields.some(field => field.state === 'Known' && typeof field.value === 'string' && field.value.trim()) ? 'DeclaredUnverified' :
    provenanceFields.some(field => field.state === 'Unknown') ? 'Unknown' : 'Missing'
  if (command.expectedVersion !== value.expectedVersion || result.tenantId.toLowerCase() !== value.owner.split('/')[0] || result.revision !== value.nextRevision ||
      result.provenance !== expectedProvenance || !profileContentMatches(result.content, command.content)) throw new ApiError(502, 'invalid_contract')
  return result
}
