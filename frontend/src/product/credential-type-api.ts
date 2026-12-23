import { request } from './api'
import { arr, bool, decodeHr, guid, int, nul, one, rec, text, time } from './hr-api'

// STCW-02 (53.01 §9; PO-20261219-02 "Belge türü kataloğu"): personnel document types. Only an Active (four-eyes published) type
// can be chosen on a person's document; candidate content stays a draft until a second person publishes it.
export const typeStates = ['Draft', 'Active', 'Retired', 'Cancelled'] as const
export const typeGroups = ['Coc', 'Endorsement', 'Cop', 'Medical', 'Identity', 'CompanyTraining'] as const

export type CredentialType = {
  id: string; code: string; name: string; group: typeof typeGroups[number]; stcwReference: string | null; defaultValidityMonths: number | null
  noExpiryAllowed: boolean; endorsementRequired: boolean; noticeDays: number[] | null; substitutes: string[]; notes: string | null
  state: typeof typeStates[number]; provenance: string; createdBy: string; createdAt: string; approvedBy: string | null; approvedAt: string | null
  statusReason: string | null; revision: number; version: number; canEdit: boolean; canPublish: boolean; canRetire: boolean; canCancel: boolean
}
export const credentialTypeShape = rec<CredentialType>({
  id: guid, code: text, name: text, group: one(typeGroups), stcwReference: nul(text), defaultValidityMonths: nul(int),
  noExpiryAllowed: bool, endorsementRequired: bool, noticeDays: nul(arr(int, 8)), substitutes: arr(text, 10), notes: nul(text),
  state: one(typeStates), provenance: text, createdBy: text, createdAt: time, approvedBy: nul(text), approvedAt: nul(time),
  statusReason: nul(text), revision: int, version: int, canEdit: bool, canPublish: bool, canRetire: bool, canCancel: bool,
})
export type CredentialTypeList = { items: CredentialType[]; canCreate: boolean; canLoadCandidates: boolean; groups: string[]; defaultNoticeDays: number[]; candidateCount: number }
const listShape = rec<CredentialTypeList>({ items: arr(credentialTypeShape, 500), canCreate: bool, canLoadCandidates: bool, groups: arr(text, 10),
  defaultNoticeDays: arr(int, 10), candidateCount: int })

export const credentialTypeApi = {
  list: async (signal: AbortSignal, state?: typeof typeStates[number]) =>
    decodeHr(listShape, await request<unknown>(`hr/credential-types${state ? `?state=${state}` : ''}`, signal), x => !state || x.items.every(i => i.state === state)),
}

// "90, 60, 30" -> [90, 60, 30]; an empty text means the tenant default. Invalid entries are left for the server to refuse.
export const parseDays = (value: string | null) => value?.trim() ? value.split(/[,\s/]+/).filter(Boolean).map(Number) : null
export const parseCodes = (value: string | null) => value?.trim() ? value.split(/[,\s]+/).filter(Boolean).map(x => x.toUpperCase()) : null
// The type options of a person's document: published types first by code, plus the record's current code when it is not (or no longer) published.
export function typeOptions(types: readonly CredentialType[], current?: string | null): (readonly [string, string])[] {
  const active = types.filter(x => x.state === 'Active').sort((a, b) => a.code.localeCompare(b.code))
  const options = active.map(x => [x.code, `${x.code} · ${x.name}`] as const)
  return current && !active.some(x => x.code === current) ? [[current, `${current} (?)`] as const, ...options] : options
}
