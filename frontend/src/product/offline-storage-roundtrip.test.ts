import { IDBFactory, IDBKeyRange } from 'fake-indexeddb'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { ControlledDocumentShelf, sha256Hex } from './controlled-document-offline'
import { decodeCrewCertificateOfflineSnapshot, loadCrewCertificateSnapshot, saveCrewCertificateSnapshot } from './crew-certificate-offline'
import { forgetOfflineReader, rememberOfflineReader } from './offline-reader-binding'

// QA finding 3 (OFF-03/OFF-04): the encrypted device copies are exercised end-to-end with the real WebCrypto
// implementation (Node webcrypto) and a real IndexedDB implementation (fake-indexeddb), not mocks: a foreign binding,
// a flipped ciphertext byte or a stored SHA mismatch is refused, the key is non-extractable and nothing in clear is stored.
// QA finding 6 (OFF-04): synchronization has a per-item outcome and a dropped link keeps the previous shelf.
const tenant = '44444444-4444-4444-8444-444444444444', actor = '55555555-5555-4555-8555-555555555555', otherActor = '66666666-6666-4666-8666-666666666666'
const vessel = '11111111-1111-4111-8111-111111111111'
const crewName = 'FICTIONAL Seafarer Zeynep Example'

let factory: IDBFactory
beforeEach(() => { factory = new IDBFactory(); vi.stubGlobal('indexedDB', factory); vi.stubGlobal('IDBKeyRange', IDBKeyRange) })
afterEach(() => { vi.unstubAllGlobals(); forgetOfflineReader() })

type Row = Record<string, unknown>
function openDb(name: string): Promise<IDBDatabase> {
  return new Promise((resolve, reject) => { const q = factory.open(name); q.onsuccess = () => resolve(q.result); q.onerror = () => reject(q.error) })
}
async function allRecords(): Promise<{ database: string; store: string; value: Row }[]> {
  const out: { database: string; store: string; value: Row }[] = []
  for (const { name } of await factory.databases()) {
    const db = await openDb(name!)
    for (const store of Array.from(db.objectStoreNames)) {
      const values = await new Promise<Row[]>(resolve => { const q = db.transaction(store).objectStore(store).getAll(); q.onsuccess = () => resolve(q.result as Row[]) })
      for (const value of values) out.push({ database: name!, store, value })
    }
    db.close()
  }
  return out
}
async function rewrite(database: string, mutate: (row: Row) => Row | null) {
  const db = await openDb(database)
  await new Promise<void>((resolve, reject) => {
    const tx = db.transaction('encryptedRecords', 'readwrite'), store = tx.objectStore('encryptedRecords'), q = store.getAll()
    q.onsuccess = () => { for (const row of q.result as Row[]) { const next = mutate(row); if (next) store.put(next) } }
    tx.oncomplete = () => resolve(); tx.onerror = () => reject(tx.error)
  })
  db.close()
}
// Every string and every byte buffer held in any stored record (keys are CryptoKey objects and hold no readable bytes).
function chunks(value: unknown, out: Uint8Array[] = []): Uint8Array[] {
  if (typeof value === 'string') out.push(new TextEncoder().encode(value))
  else if (value instanceof ArrayBuffer) out.push(new Uint8Array(value))
  else if (ArrayBuffer.isView(value)) out.push(new Uint8Array(value.buffer, value.byteOffset, value.byteLength))
  else if (value && typeof value === 'object' && !(value instanceof CryptoKey)) for (const v of Object.values(value)) chunks(v, out)
  return out
}
const includes = (haystack: Uint8Array, needle: Uint8Array) => {
  outer: for (let i = 0; i + needle.length <= haystack.length; i++) { for (let j = 0; j < needle.length; j++) if (haystack[i + j] !== needle[j]) continue outer; return true }
  return false
}
async function expectNoPlaintext(...needles: Uint8Array[]) {
  const stored = (await allRecords()).flatMap(r => chunks(r.value))
  expect(stored.length).toBeGreaterThan(0)
  for (const needle of needles) expect(stored.some(c => includes(c, needle))).toBe(false)
}
const flipCiphertextByte = (row: Row): Row => {
  const sealed = row.sealed as { ciphertext: ArrayBuffer }
  const ciphertext = sealed.ciphertext.slice(0), view = new Uint8Array(ciphertext)
  view[Math.floor(view.length / 2)] ^= 0x01
  return { ...row, sealed: { ...sealed, ciphertext } }
}

describe('OFF-03 crew certificate copy: real WebCrypto + IndexedDB round trip', () => {
  const snapshot = () => decodeCrewCertificateOfflineSnapshot({
    vesselId: vessel, policyVersion: 'crew-certificate-offline-snapshot.v2', snapshotAt: '2026-12-13T08:00:00Z', notAfter: '2026-12-14T08:00:00Z',
    referenceDate: '2026-12-13', truncated: false, excludedHealthCount: 0, excludedFields: ['MedicalData'], qualifications: ['READ_ONLY_LAST_SYNCHRONIZED_COPY'],
    classification: 'ReadOnlyLookupSnapshot;NotAnEligibilityOrAssignmentDecision', sourceVersion: 'po-rad-20261210:RAD-001-AC4;rad-001-002-gap-20261213:OFF-03',
    items: [{ credentialId: '33333333-3333-4333-8333-333333333333', assignmentId: '22222222-2222-4222-8222-222222222222', holderDisplayName: crewName,
      holderNameState: 'Visible', positionCode: 'DEMO.MASTER', rank: null, certificateTypeReference: 'FICTIONAL-COC', issueDate: '2025-01-01', expiryDate: '2030-01-01',
      endorsementRequired: false, endorsementExpiry: null, verificationState: 'Unverified', assertionState: null, assertionCurrent: false, statusAtSnapshot: 'UNVERIFIED' }],
  }, vessel)

  it('saves and reopens the copy for the bound reader only; nothing readable is stored and the key is non-extractable', async () => {
    const owner = await rememberOfflineReader(tenant, actor)
    await saveCrewCertificateSnapshot(snapshot(), owner)
    const loaded = await loadCrewCertificateSnapshot(vessel)
    expect(loaded).toEqual({ state: 'available', snapshot: snapshot() })

    const records = await allRecords()
    const keys = records.filter(r => r.store === 'keys')
    expect(keys).toHaveLength(1)
    const key = keys[0].value.key as CryptoKey
    expect(key.extractable).toBe(false)
    await expect(crypto.subtle.exportKey('raw', key)).rejects.toThrow()
    await expect(crypto.subtle.exportKey('jwk', key)).rejects.toThrow()
    // No crew name, tenant/actor/vessel identifier or certificate reference in clear anywhere on the device.
    const utf8 = (s: string) => new TextEncoder().encode(s)
    await expectNoPlaintext(utf8(crewName), utf8('Zeynep'), utf8('FICTIONAL-COC'), utf8(tenant), utf8(actor), utf8('UNVERIFIED'))
  })

  it("another actor's binding cannot open the copy (none); without a binding it is locked", async () => {
    await saveCrewCertificateSnapshot(snapshot(), await rememberOfflineReader(tenant, actor))
    await rememberOfflineReader(tenant, otherActor)
    expect(await loadCrewCertificateSnapshot(vessel)).toEqual({ state: 'none' })
    forgetOfflineReader()
    expect(await loadCrewCertificateSnapshot(vessel)).toEqual({ state: 'locked' })
    // The owner's copy is retained (fail-closed, never deleted) and opens again for its own reader.
    await rememberOfflineReader(tenant, actor)
    expect((await loadCrewCertificateSnapshot(vessel)).state).toBe('available')
  })

  it('a byte flipped in the sealed record is refused and never shown', async () => {
    await saveCrewCertificateSnapshot(snapshot(), await rememberOfflineReader(tenant, actor))
    await rewrite('poseidon.offline.read-snapshot.v1', flipCiphertextByte)
    await expect(loadCrewCertificateSnapshot(vessel)).rejects.toMatchObject({ code: 'authentication_failed' })
  })

  it("a record moved under another reader's slot does not decrypt (context-bound)", async () => {
    await saveCrewCertificateSnapshot(snapshot(), await rememberOfflineReader(tenant, actor))
    const other = await rememberOfflineReader(tenant, otherActor)
    await saveCrewCertificateSnapshot({ ...snapshot(), items: [] }, other)
    // Swap the sealed payloads: each slot now holds the other reader's ciphertext.
    const rows = (await allRecords()).filter(r => r.store === 'encryptedRecords').map(r => r.value)
    expect(rows).toHaveLength(2)
    const byKey = new Map(rows.map(r => [r.key as string, { sealed: r.sealed, encryptedBytes: r.encryptedBytes }]))
    const [a, b] = rows.map(r => r.key as string)
    await rewrite('poseidon.offline.read-snapshot.v1', row => ({ ...row, ...byKey.get(row.key === a ? b : a) }))
    await expect(loadCrewCertificateSnapshot(vessel)).rejects.toMatchObject({ code: expect.stringMatching(/context_mismatch|authentication_failed/) })
  })
})

describe('OFF-04 controlled document shelf: real WebCrypto + IndexedDB round trip', () => {
  const docs = {
    a: { id: 'a1111111-1111-4111-8111-111111111111', file: 'af111111-1111-4111-8111-111111111111', code: 'SMS-A' },
    b: { id: 'b2222222-2222-4222-8222-222222222222', file: 'bf222222-2222-4222-8222-222222222222', code: 'SMS-B' },
    c: { id: 'c3333333-3333-4333-8333-333333333333', file: 'cf333333-3333-4333-8333-333333333333', code: 'SMS-C' },
    d: { id: 'd4444444-4444-4444-8444-444444444444', file: 'df444444-4444-4444-8444-444444444444', code: 'SMS-D' },
  }
  type Doc = typeof docs.a
  const body = (doc: Doc, revision: number) => new TextEncoder().encode(`%PDF FICTIONAL controlled procedure ${doc.code} revision ${revision} body text`)
  type Served = { doc: Doc; revision: number; bytes?: Uint8Array<ArrayBuffer>; fail?: 'missing' | 'network' | 'forbidden' }
  const calls: string[] = []

  async function serve(snapshotAt: string, served: Served[]) {
    const items = await Promise.all(served.map(async s => {
      const bytes = s.bytes ?? body(s.doc, s.revision)
      return { documentId: s.doc.id, code: s.doc.code, title: 'FICTIONAL ' + s.doc.code, classification: 'INTERNAL', revision: s.revision,
        effectiveFrom: '2026-12-01T08:00:00+00:00', fileId: s.doc.file, mime: 'application/pdf', contentSha256: await sha256Hex(body(s.doc, s.revision)),
        contentLength: body(s.doc, s.revision).byteLength, contentState: 'INCLUDED', served: bytes }
    }))
    const snapshot = { vesselId: vessel, policyVersion: 'controlled-document-offline-v1', snapshotAt, notAfter: '2026-12-15T20:00:00+00:00', maxItems: 50,
      maxContentBytes: 33554432, itemCount: items.length, contentBytes: items.reduce((n, x) => n + x.contentLength, 0), omittedCount: 0, truncated: false,
      items: items.map(x => Object.fromEntries(Object.entries(x).filter(([k]) => k !== 'served'))), classification: 'ReadOnlyControlledCopy;NotAnAcknowledgementOrApproval' }
    vi.stubGlobal('fetch', vi.fn(async (url: string) => {
      calls.push(url)
      if (url === '/api/v1/auth/session') return new Response(JSON.stringify({ authenticated: true, tenantId: tenant, actorId: actor, csrfToken: 'csrf' }))
      if (url.endsWith('/controlled-documents/offline-snapshot')) return new Response(JSON.stringify(snapshot))
      const access = /controlled-documents\/([0-9a-f-]+)\/revisions\/(\d+)\/content-access$/.exec(url)
      if (access) {
        const s = served.find(x => x.doc.id === access[1])!, item = items.find(x => x.documentId === access[1])!
        if (s.fail === 'network') throw new TypeError('Failed to fetch')
        if (s.fail === 'forbidden') return new Response('{}', { status: 403 })
        return new Response(JSON.stringify({ documentId: item.documentId, revision: item.revision, fileId: item.fileId, contentSha256: item.contentSha256,
          capability: 'cap-' + item.documentId, attribution: `${item.code} r${item.revision} · device copy` }))
      }
      const bytes = /files\/([0-9a-f-]+)\/bytes$/.exec(url)
      if (bytes) {
        const s = served.find(x => x.doc.file === bytes[1])!
        if (s.fail === 'missing') return new Response('', { status: 404 })
        return new Response(items.find(x => x.fileId === bytes[1])!.served)
      }
      return new Response('{}', { status: 500 })
    }))
  }
  const downloaded = () => calls.filter(u => u.endsWith('/content-access')).map(u => Object.values(docs).find(d => u.includes(d.id))!.code)
  const text = (bytes: Uint8Array) => new TextDecoder().decode(bytes)
  const recordIds = async () => (await allRecords()).filter(r => r.store === 'encryptedRecords').map(r => (r.value.commandId as string)).sort()
  const signal = () => new AbortController().signal

  beforeEach(() => { calls.length = 0 })

  it('stores verified copies sealed under a non-extractable key; nothing readable is stored', async () => {
    const shelf = await ControlledDocumentShelf.open({ tenantId: tenant, actorId: actor }, vessel)
    await serve('2026-12-13T08:00:00+00:00', [{ doc: docs.a, revision: 1 }, { doc: docs.b, revision: 1 }])
    const state = await shelf.synchronize(signal())
    expect(state.stored.map(x => x.documentId)).toEqual([docs.a.id, docs.b.id])
    expect(state.notStored).toEqual([])
    expect(text(await shelf.content(state.stored[0]))).toContain('SMS-A revision 1')
    shelf.close()

    // Reopened (same identity): the meta record and bytes round-trip through IndexedDB.
    const again = await ControlledDocumentShelf.open({ tenantId: tenant, actorId: actor }, vessel)
    expect(await again.read()).toEqual(state)
    const key = (await allRecords()).find(r => r.store === 'keys')!.value.key as CryptoKey
    expect(key.extractable).toBe(false)
    await expect(crypto.subtle.exportKey('raw', key)).rejects.toThrow()
    const utf8 = (s: string) => new TextEncoder().encode(s)
    await expectNoPlaintext(utf8('FICTIONAL controlled procedure'), utf8('%PDF'), utf8('SMS-A'), utf8(tenant), utf8(actor))
    again.close()

    // Another actor on the same device gets its own empty shelf, never this copy.
    const foreign = await ControlledDocumentShelf.open({ tenantId: tenant, actorId: otherActor }, vessel)
    expect(await foreign.read()).toBeNull()
    foreign.close()
  })

  it('a byte flipped in a sealed document or in the meta record is refused, never shown', async () => {
    const shelf = await ControlledDocumentShelf.open({ tenantId: tenant, actorId: actor }, vessel)
    await serve('2026-12-13T08:00:00+00:00', [{ doc: docs.a, revision: 1 }])
    const state = await shelf.synchronize(signal())
    await rewrite('poseidon.offline.controlled-documents.v1', row => row.commandId === docs.a.id ? flipCiphertextByte(row) : null)
    await expect(shelf.content(state.stored[0])).rejects.toMatchObject({ code: 'authentication_failed' })
    await rewrite('poseidon.offline.controlled-documents.v1', row => row.commandId !== docs.a.id ? flipCiphertextByte(row) : null)
    await expect(shelf.read()).rejects.toMatchObject({ code: 'authentication_failed' })
    shelf.close()
  })

  it('a stored SHA-256 that does not match the decrypted bytes is refused on open', async () => {
    const shelf = await ControlledDocumentShelf.open({ tenantId: tenant, actorId: actor }, vessel)
    await serve('2026-12-13T08:00:00+00:00', [{ doc: docs.a, revision: 1 }])
    const [stored] = (await shelf.synchronize(signal())).stored
    await expect(shelf.content({ ...stored, contentSha256: 'B'.repeat(64) })).rejects.toMatchObject({ status: 409, code: 'offline_copy_hash_mismatch' })
    // A validly sealed record whose bytes are not the ones the meta record names (e.g. a newer revision written before
    // the meta record) is refused as well.
    await (shelf as unknown as { write(id: string, bytes: Uint8Array<ArrayBuffer>): Promise<unknown> }).write(docs.a.id, body(docs.a, 2))
    await expect(shelf.content(stored)).rejects.toMatchObject({ code: 'offline_copy_hash_mismatch' })
    shelf.close()
  })

  it('finding 6: one revision 404 → the others are stored, the superseded copy is removed, unchanged ones are not re-downloaded', async () => {
    const shelf = await ControlledDocumentShelf.open({ tenantId: tenant, actorId: actor }, vessel)
    await serve('2026-12-13T08:00:00+00:00', [{ doc: docs.a, revision: 1 }, { doc: docs.b, revision: 1 }, { doc: docs.c, revision: 1 }, { doc: docs.d, revision: 1 }])
    await shelf.synchronize(signal())
    expect(await recordIds()).toHaveLength(5)

    calls.length = 0
    // A unchanged; B superseded by r2 whose bytes route answers 404; C superseded by r2 (fine); D withdrawn; a 403 on nothing else.
    await serve('2026-12-13T10:00:00+00:00', [{ doc: docs.a, revision: 1 }, { doc: docs.b, revision: 2, fail: 'missing' }, { doc: docs.c, revision: 2 }])
    const state = await shelf.synchronize(signal())
    expect(downloaded()).toEqual(['SMS-B', 'SMS-C'])
    expect(state.snapshot.snapshotAt).toBe('2026-12-13T10:00:00+00:00')
    expect(state.stored.map(x => [x.documentId, x.revision])).toEqual([[docs.a.id, 1], [docs.c.id, 2]])
    expect(state.notStored).toEqual([{ documentId: docs.b.id, revision: 2, state: 'NOT_STORED', reason: 'NOT_FOUND' }])
    // The superseded B r1 and the withdrawn D copies are gone from the device; A and C (and the meta record) remain.
    const ids = await recordIds()
    expect(ids).toHaveLength(3)
    expect(ids).toEqual(expect.arrayContaining([docs.a.id, docs.c.id]))
    expect(ids).not.toContain(docs.b.id)
    expect(ids).not.toContain(docs.d.id)
    expect(await shelf.read()).toEqual(state)
    expect(text(await shelf.content(state.stored[1]))).toContain('SMS-C revision 2')
    expect(text(await shelf.content(state.stored[0]))).toContain('SMS-A revision 1')

    // A later 403 and an integrity mismatch are recorded with their own reasons.
    calls.length = 0
    await serve('2026-12-13T11:00:00+00:00', [{ doc: docs.a, revision: 1 }, { doc: docs.b, revision: 2, fail: 'forbidden' },
      { doc: docs.c, revision: 3, bytes: body(docs.c, 99) }])
    const next = await shelf.synchronize(signal())
    expect(downloaded()).toEqual(['SMS-B', 'SMS-C'])
    expect(next.stored.map(x => x.documentId)).toEqual([docs.a.id])
    expect(next.notStored.map(x => [x.documentId, x.reason])).toEqual([[docs.b.id, 'ACCESS_REFUSED'], [docs.c.id, 'INTEGRITY_MISMATCH']])
    expect(await recordIds()).not.toContain(docs.c.id)
    shelf.close()
  })

  it('finding 6: a network drop mid-sync throws and leaves the previous shelf intact with its old sync time', async () => {
    const shelf = await ControlledDocumentShelf.open({ tenantId: tenant, actorId: actor }, vessel)
    await serve('2026-12-13T08:00:00+00:00', [{ doc: docs.a, revision: 1 }, { doc: docs.b, revision: 1 }, { doc: docs.c, revision: 1 }])
    const before = await shelf.synchronize(signal())
    const idsBefore = await recordIds()

    // B r2 downloads fine, then the link drops on C r2: nothing may be written.
    await serve('2026-12-13T10:00:00+00:00', [{ doc: docs.a, revision: 1 }, { doc: docs.b, revision: 2 }, { doc: docs.c, revision: 2, fail: 'network' }])
    await expect(shelf.synchronize(signal())).rejects.toBeInstanceOf(TypeError)
    const after = await shelf.read()
    expect(after).toEqual(before)
    expect(after!.snapshot.snapshotAt).toBe('2026-12-13T08:00:00+00:00')
    expect(await recordIds()).toEqual(idsBefore)
    for (const stored of after!.stored) expect(text(await shelf.content(stored))).toContain('revision 1')
    shelf.close()
  })
})
