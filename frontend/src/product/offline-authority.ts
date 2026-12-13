import { isGuid } from './identifiers'
import { offlineKeys, offlineTime as time, invalidOffline as bad } from './offline-capture-contract'

// OFF-01 / RAD-001-AC6 "son senkron yetki kopyası". The server issues this copy with each
// lease window (enrollment or renewal) and binds the same grants + digest to that window.
// The device uses it ONLY to block actions the user was not entitled to while offline; it
// never grants anything. Replay is re-checked by the server against BOTH the issued copy and
// the current online authority. A missing or malformed copy is never treated as allowed.
export type OfflineAuthoritySnapshot = Readonly<{
  grants: readonly string[]; vesselId: string; issuedAt: string; notAfter: string; policyVersion: string; digest: string
}>

export function decodeOfflineAuthority(value: unknown, expected: { vesselId: string; expiresAt: string; serverTime: string; policyVersion: string }): OfflineAuthoritySnapshot {
  if (!offlineKeys(value, ['grants', 'vesselId', 'issuedAt', 'notAfter', 'policyVersion', 'digest']) ||
    !Array.isArray(value.grants) || value.grants.length > 32 ||
    value.grants.some(g => typeof g !== 'string' || !/^[a-z][a-z0-9.]{0,63}$/.test(g)) || new Set(value.grants).size !== value.grants.length ||
    !isGuid(value.vesselId) || value.vesselId !== expected.vesselId ||
    !time(value.issuedAt) || !time(value.notAfter) || Date.parse(value.notAfter) !== Date.parse(expected.expiresAt) ||
    Date.parse(value.issuedAt) > Date.parse(expected.serverTime) || Date.parse(value.notAfter) <= Date.parse(value.issuedAt) ||
    value.policyVersion !== expected.policyVersion || typeof value.digest !== 'string' || !/^[0-9A-F]{64}$/.test(value.digest)) return bad()
  return value as OfflineAuthoritySnapshot
}

// The offline crew draft write needs exactly these grants in the last synchronized authority
// copy (server: OfflineApplicationEndpoints.RequiredGrants).
export const crewOfflineWriteGrants: readonly string[] = ['crew.read', 'crew.write', 'read', 'vessel.edit', 'write.attribution']

export function offlineAuthorityAllows(authority: OfflineAuthoritySnapshot | null | undefined, required: readonly string[]) {
  return !!authority && required.length > 0 && required.every(grant => authority.grants.includes(grant))
}

export class OfflineAuthorityError extends Error {
  readonly issuedAt: string | null
  constructor(issuedAt: string | null) { super('offline_authority_missing'); this.name = 'OfflineAuthorityError'; this.issuedAt = issuedAt }
}
