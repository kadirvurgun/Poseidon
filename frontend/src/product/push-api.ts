import { request } from './api'
import { arr, decodeHr, guid, int, nul, one, rec, text, time } from './hr-api'

// NP-07: the signed-in person's web push devices. Closed decoding: an unknown state is a contract failure, never shown as "receives".
export const pushStates = ['CONFIGURED', 'NOT_CONFIGURED'] as const
export const deviceStates = ['ACTIVE', 'REVOKED'] as const
export const revokeReasons = ['revoked_by_person', 'gone_at_push_service', 'replaced_by_newer_device'] as const
export const pushMuteCodes = ['VESSEL_CERTIFICATE', 'CREW_CERTIFICATE', 'DRILL', 'TRAINING_PLAN_ITEM', 'TEMPORARY_MOC', 'INBOX'] as const
export type PushDevice = { id: string; label: string | null; state: typeof deviceStates[number]; createdAt: string; lastSentAt: string | null; revokedAt: string | null
  revokeReason: typeof revokeReasons[number] | null; version: number }
export type PushStatus = { state: typeof pushStates[number]; publicKey: string | null; devices: PushDevice[]; maxDevices: number; muteCodes: typeof pushMuteCodes[number][] }
const key = (v: unknown): v is string => typeof v === 'string' && /^[A-Za-z0-9_-]{80,100}$/.test(v)
const device0 = rec<PushDevice>({ id: guid, label: nul(text), state: one(deviceStates), createdAt: time, lastSentAt: nul(time), revokedAt: nul(time), revokeReason: nul(one(revokeReasons)), version: int })
const device = (v: unknown): v is PushDevice => device0(v) && (v.state === 'ACTIVE') === (v.revokedAt === null && v.revokeReason === null)
const status = rec<PushStatus>({ state: one(pushStates), publicKey: nul(key), devices: arr(device, 40), maxDevices: int, muteCodes: arr(one(pushMuteCodes)) })
// Without configuration there is no key; with it there always is one.
export const decodePushStatus = (v: unknown) => decodeHr(status, v, x => (x.state === 'CONFIGURED') === (x.publicKey !== null))

export type PushSubscriptionBody = { id: string; endpoint: string; p256dh: string; auth: string; label: string | null }
const post = async (path: string, body: object, csrf: string, idempotency: string, signal: AbortSignal) =>
  request<unknown>(path, signal, { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': idempotency }, body: JSON.stringify(body) })
export const pushApi = {
  status: async (signal: AbortSignal) => decodePushStatus(await request<unknown>('me/push', signal)),
  subscribe: async (body: PushSubscriptionBody, csrf: string, idempotency: string, signal: AbortSignal) => decodePushStatus(await post('me/push/subscriptions', body, csrf, idempotency, signal)),
  revoke: async (id: string, expectedVersion: number, csrf: string, idempotency: string, signal: AbortSignal) =>
    decodePushStatus(await post(`me/push/subscriptions/${encodeURIComponent(id)}/revoke`, { expectedVersion }, csrf, idempotency, signal)),
}
