import { isGuid } from './identifiers'

// QA OFF-06 #6: the risk command outbox is offered only to the person it was frozen for. An opaque SHA-256 of tenant + actor
// is kept in localStorage while that person works (it survives a reload and a closed tab, like the outbox itself). Sign-out
// removes it (sign-out.ts), and another person's session never matches it: the waiting commands of a signed-out or other
// person are then never offered and are removed unsent (risk-command-outbox.ts). Dependency-free, like offline-reader-binding.ts,
// so sign-out does not load the offline stack.
const bindingKey = 'poseidon.risk-outbox.owner.v1'

export async function riskOutboxOwnerTag(tenantId: string, actorId: string) {
  if (!isGuid(tenantId) || !isGuid(actorId)) throw new Error('outbox_unavailable')
  const bytes = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(JSON.stringify(['risk-command-outbox-owner.v1', tenantId.toLowerCase(), actorId.toLowerCase()])))
  return Array.from(new Uint8Array(bytes), b => b.toString(16).padStart(2, '0')).join('')
}
export function bindRiskOutbox(tag: string) {
  try { localStorage.setItem(bindingKey, tag) } catch { /* storage refused: nothing is offered after a reload */ }
}
export function boundRiskOutbox() {
  try { const value = localStorage.getItem(bindingKey); return value && /^[a-f0-9]{64}$/.test(value) ? value : null } catch { return null }
}
export function forgetRiskOutboxBinding() {
  try { localStorage.removeItem(bindingKey) } catch { /* nothing stored */ }
}
