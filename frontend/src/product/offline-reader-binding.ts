import { isGuid } from './identifiers'

// OFF-03 reader binding: an opaque SHA-256 of tenant + actor in sessionStorage. An offline reload in the same tab
// may open the device copy bound to it. It must never outlive the session it was made for: sign-out removes it and
// every online session answer keeps it only for the same tenant + actor (QA finding 1: shared ship terminal).
// Kept dependency-free so the sign-in gate can reconcile it without loading the offline stack.
const readerKey = 'poseidon.offline.read-owner.v1'
const digest = (v: unknown): v is string => typeof v === 'string' && /^[a-f0-9]{64}$/.test(v)

async function sha256(value: string) {
  return Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256', new TextEncoder().encode(value))), b => b.toString(16).padStart(2, '0')).join('')
}
export function offlineReaderOwner(tenantId: string, actorId: string) {
  return sha256(JSON.stringify(['crew-certificate-read-owner.v1', tenantId.toLowerCase(), actorId.toLowerCase()]))
}
export async function rememberOfflineReader(tenantId: string, actorId: string) {
  if (!isGuid(tenantId) || !isGuid(actorId)) throw new Error('reader_unavailable')
  const owner = await offlineReaderOwner(tenantId, actorId)
  try { sessionStorage.setItem(readerKey, owner) } catch { /* storage refused: the copy stays online-only */ }
  return owner
}
export function currentOfflineReader() {
  try { const value = sessionStorage.getItem(readerKey); return digest(value) ? value : null } catch { return null }
}
export function forgetOfflineReader() {
  try { sessionStorage.removeItem(readerKey) } catch { /* nothing stored */ }
}
// Called with every online session answer. Signed out, unidentified or another tenant/actor → the binding is removed
// (the encrypted copy itself stays on the device, unopenable until its own user is online again).
export async function reconcileOfflineReader(session: { authenticated?: boolean; tenantId?: string | null; actorId?: string | null } | null | undefined) {
  const stored = currentOfflineReader()
  if (!stored) return
  if (!session?.authenticated || !session.tenantId || !session.actorId || !isGuid(session.tenantId) || !isGuid(session.actorId)) { forgetOfflineReader(); return }
  if (await offlineReaderOwner(session.tenantId, session.actorId) !== stored) forgetOfflineReader()
}
