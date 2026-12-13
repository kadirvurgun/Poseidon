import { IDBFactory, IDBKeyRange } from 'fake-indexeddb'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { freezeRiskCommand, sendAssessmentCommand } from './risk-api'
import { forgetRiskAttempt, pendingRiskAttempts, storeRiskAttempt } from './risk-command-outbox'

// OFF-06 (RAD-001-AC3): the frozen online risk command survives a lost connection, a reload and a closed tab. Exercised with
// the real WebCrypto implementation and a real IndexedDB implementation (fake-indexeddb), not mocks: after a "reload" (a new
// module instance reading the same IndexedDB) the SAME command is sent with the SAME Idempotency-Key, and nothing is in clear.
const tenant = '44444444-4444-4444-8444-444444444444', actor = '55555555-5555-4555-8555-555555555555', otherActor = '66666666-6666-4666-8666-666666666666'
const vessel = '11111111-1111-4111-8111-111111111111'
const owner = { tenantId: tenant, actorId: actor, vesselId: vessel }
const title = 'FICTIONAL enclosed space entry hazard row'

let factory: IDBFactory
beforeEach(() => { factory = new IDBFactory(); vi.stubGlobal('indexedDB', factory); vi.stubGlobal('IDBKeyRange', IDBKeyRange) })
afterEach(() => { vi.unstubAllGlobals(); vi.resetModules() })

function openDb(name: string): Promise<IDBDatabase> {
  return new Promise((resolve, reject) => { const q = factory.open(name); q.onsuccess = () => resolve(q.result); q.onerror = () => reject(q.error) })
}
async function everything(): Promise<string> {
  const out: unknown[] = []
  for (const { name } of await factory.databases()) {
    const db = await openDb(name!)
    for (const store of Array.from(db.objectStoreNames))
      out.push(await new Promise<unknown[]>(resolve => { const q = db.transaction(store).objectStore(store).getAll(); q.onsuccess = () => resolve(q.result as unknown[]) }))
    db.close()
  }
  // Binary members (IV, ciphertext) are decoded as text too, so a plaintext body hidden in them would be found.
  const binary = (v: unknown) => ArrayBuffer.isView(v) || Object.prototype.toString.call(v) === '[object ArrayBuffer]'
  return JSON.stringify(out, (_k, v) => binary(v) ? new TextDecoder().decode(v as ArrayBuffer) : v)
}
const frozen = () => freezeRiskCommand('POST', `hse/risk-assessments?vesselId=${vessel}`, { assessmentNo: 'FICTIONAL-RA-9', content: { title } }, vessel)

describe('risk command outbox', () => {
  it('keeps the frozen command across a reload and resends it with the same key and body', async () => {
    const attempt = frozen()
    await storeRiskAttempt(owner, attempt)
    // Reload: a fresh module graph over the same device IndexedDB.
    vi.resetModules()
    const reloaded = await import('./risk-command-outbox')
    const [again, ...rest] = await reloaded.pendingRiskAttempts(owner)
    expect(rest).toEqual([])
    expect(again).toEqual(attempt)
    const fetch = vi.fn(async () => new Response(JSON.stringify({}), { status: 200 }))
    vi.stubGlobal('fetch', fetch)
    await sendAssessmentCommand(again, 'csrf', new AbortController().signal)
    const init = (fetch.mock.calls[0] as unknown as [string, RequestInit])[1]
    expect((init.headers as Record<string, string>)['Idempotency-Key']).toBe(attempt.key)
    expect(init.body).toBe(attempt.body)
  })
  it('stores the same key once (the first body wins) and forgets it only when told', async () => {
    const attempt = frozen()
    await storeRiskAttempt(owner, attempt)
    await storeRiskAttempt(owner, { ...attempt, body: JSON.stringify({ changed: true }) })
    expect((await pendingRiskAttempts(owner)).map(a => a.body)).toEqual([attempt.body])
    await forgetRiskAttempt(owner, attempt.key)
    expect(await pendingRiskAttempts(owner)).toEqual([])
  })
  it('stores nothing in clear and binds the record to the person and vessel', async () => {
    const attempt = frozen()
    await storeRiskAttempt(owner, attempt)
    const raw = await everything()
    expect(raw).toContain('ciphertext')
    expect(raw).not.toContain(title)
    expect(raw).not.toContain('FICTIONAL-RA-9')
    // The record id is the random command id (Idempotency-Key); the person, tenant and vessel appear only as an opaque hash.
    expect(raw).not.toContain(actor)
    expect(raw).not.toContain(tenant)
    expect(await pendingRiskAttempts({ ...owner, actorId: otherActor })).toEqual([])
  })
  it('refuses a command of another vessel or an invalid owner', async () => {
    const attempt = frozen()
    await expect(storeRiskAttempt({ ...owner, vesselId: '22222222-2222-4222-8222-222222222222' }, attempt)).rejects.toThrow('outbox_unavailable')
    await expect(storeRiskAttempt({ ...owner, actorId: 'x' }, attempt)).rejects.toThrow('outbox_unavailable')
    expect(await pendingRiskAttempts({ ...owner, tenantId: 'x' })).toEqual([])
  })
})
