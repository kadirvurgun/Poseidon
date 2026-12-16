import { ApiError } from './api'
import { decodeHr, type Check, type HrCommand } from './hr-api'

// NP-11: one frozen command of a versioned record. The key stays the same on a retry, so a step is never recorded twice after a lost answer.
export const recordCommand = (method: HrCommand['method'], path: string, body: object): HrCommand => ({ key: crypto.randomUUID(), method, path, body: body as Record<string, unknown> })
/** Sends a command and reads the record in the answer. A refusal names the missing or refused fields (ApiError.errors). */
export const recordSender = <T extends { id: string }>(check: Check<T>) => async (c: HrCommand, csrf: string, signal: AbortSignal): Promise<T> => {
  const response = await fetch(`/api/v1/${c.path}`, { method: c.method, credentials: 'same-origin', signal, headers: { Accept: 'application/json', 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': c.key }, body: JSON.stringify(c.body) })
  const body: unknown = await response.json().catch(() => null)
  if (response.ok) return decodeHr(check, body)
  const refusal = (body ?? {}) as { code?: unknown; missing?: unknown }
  throw new ApiError(response.status, typeof refusal.code === 'string' ? refusal.code : undefined, Object.fromEntries((Array.isArray(refusal.missing) ? refusal.missing : []).filter(m => typeof m === 'string').map(m => [m, []])))
}
