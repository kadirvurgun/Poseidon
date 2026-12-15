import { ApiError } from './api'

// OFF-01 QA: the server refuses a replayed capture whose claimed time lies outside every issued
// lease window (409 offline_capture_outside_lease) or whose issued/current authority no longer
// allows the write (403 offline_authority_withdrawn). Both are TERMINAL for the device: nothing
// was applied, the sealed record stays on this device with a refusal marker, it is never re-sent
// automatically and the user explicitly keeps or discards it. Never shown as saved or retryable.
export const offlineRefusalCodes = ['offline_capture_outside_lease', 'offline_authority_withdrawn'] as const
export type OfflineRefusalCode = typeof offlineRefusalCodes[number]

export function offlineRefusalOf(error: unknown): OfflineRefusalCode | null {
  if (error instanceof OfflineRefusedError) return error.refusal
  if (!(error instanceof ApiError)) return null
  if (error.status === 409 && error.code === 'offline_capture_outside_lease') return 'offline_capture_outside_lease'
  if (error.status === 403 && error.code === 'offline_authority_withdrawn') return 'offline_authority_withdrawn'
  return null
}

export class OfflineRefusedError extends Error {
  readonly refusal: OfflineRefusalCode
  constructor(refusal: OfflineRefusalCode) { super(refusal); this.name = 'OfflineRefusedError'; this.refusal = refusal }
}

export function isOfflineRefusal(value: unknown): value is OfflineRefusalCode {
  return typeof value === 'string' && (offlineRefusalCodes as readonly string[]).includes(value)
}

// Strict validator for the stored marker; anything else is a corrupt/foreign envelope.
export function decodeOfflineRefusal(value: unknown): OfflineRefusalCode {
  if (!isOfflineRefusal(value)) throw new ApiError(502, 'invalid_offline_refusal')
  return value
}

// Decodes the optional marker of a sealed envelope: outcome and refusal are mutually exclusive.
export function envelopeRefusal(envelope: { outcome?: unknown; refusal?: unknown }): OfflineRefusalCode | undefined {
  if (envelope.refusal === undefined) return undefined
  if (envelope.outcome !== undefined) throw new ApiError(502, 'invalid_offline_refusal')
  return decodeOfflineRefusal(envelope.refusal)
}

// Shared replay guard: a stored refusal is terminal (no network call); a fresh refusal is persisted
// by `persist` (same revision CAS as an outcome write) before the typed error is thrown.
export async function refusalGuard<T>(stored: { refusal?: OfflineRefusalCode }, send: () => Promise<T>,
  persist: (refusal: OfflineRefusalCode) => Promise<unknown>): Promise<T> {
  if (stored.refusal) throw new OfflineRefusedError(stored.refusal)
  try { return await send() }
  catch (error) {
    const refusal = error instanceof ApiError ? offlineRefusalOf(error) : null
    if (!refusal) throw error
    await persist(refusal)
    throw new OfflineRefusedError(refusal)
  }
}
