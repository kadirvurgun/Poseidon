// U-07 (PO UAT 05.12.2026, B-15/K-13): a save whose result is unknown (timeout, 502/503/504, lost connection after send)
// must neither lock the page nor lose the draft nor risk a second record. The frozen command — same body, same
// Idempotency-Key, same client-generated record id — is parked in this tab's sessionStorage, so the user can leave,
// come back and check the result by sending exactly the same command again (the server replays the first outcome).
const prefix = 'poseidon.parked-command.v1:'
const lifetimeMs = 24 * 60 * 60 * 1000

type Envelope<T> = { owner: string; savedAt: number; command: T }

export function parkCommand<T>(scope: string, owner: string, command: T): void {
  try { sessionStorage.setItem(prefix + scope, JSON.stringify({ owner, savedAt: Date.now(), command } satisfies Envelope<T>)) }
  catch { /* storage blocked: the page keeps the command in memory as before */ }
}
/** The parked command of this scope for this signed-in owner; another owner's command is never offered. */
export function readParkedCommand<T>(scope: string, owner: string, valid: (command: unknown) => command is T): T | null {
  try {
    const raw = sessionStorage.getItem(prefix + scope)
    if (!raw) return null
    const value = JSON.parse(raw) as Envelope<unknown>
    if (!value || value.owner !== owner || typeof value.savedAt !== 'number' || Date.now() - value.savedAt > lifetimeMs || !valid(value.command)) {
      if (value?.owner === owner) clearParkedCommand(scope)
      return null
    }
    return value.command
  } catch { clearParkedCommand(scope); return null }
}
export function clearParkedCommand(scope: string): void { try { sessionStorage.removeItem(prefix + scope) } catch { /* nothing parked */ } }
/** True for a status after which the server may or may not have applied the command. */
export const outcomeUnknownStatus = (status: number) => status === 0 || status === 408 || status === 502 || status === 503 || status === 504
