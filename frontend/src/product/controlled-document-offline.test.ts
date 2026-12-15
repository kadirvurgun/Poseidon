import { afterEach, describe, expect, it, vi } from 'vitest'
import { ApiError } from './api'
import { decodeOfflineDocumentSnapshot, downloadVerifiedRevision, offlineCopyWindow, offlineDocumentFreshness, offlineDocumentItemFailure, sha256Hex,
  type OfflineDocumentSnapshot } from './controlled-document-offline'

// OFF-04 / RAD-001-AC7: strict snapshot contract, server-time copy window and currency against the server list.
const vessel = '11111111-1111-4111-8111-111111111111', doc = '22222222-2222-4222-8222-222222222222', file = '33333333-3333-4333-8333-333333333333'
const hash = 'A'.repeat(64)
const item = (patch: Record<string, unknown> = {}) => ({ documentId: doc, code: 'SMS-01', title: 'FICTIONAL mooring procedure', classification: 'INTERNAL', revision: 3,
  effectiveFrom: '2026-12-01T08:00:00+00:00', fileId: file, mime: 'application/pdf', contentSha256: hash, contentLength: 1200, contentState: 'INCLUDED', ...patch })
const raw = (patch: Record<string, unknown> = {}, items: unknown[] = [item()]) => ({ vesselId: vessel, policyVersion: 'controlled-document-offline-v1',
  snapshotAt: '2026-12-13T08:00:00+00:00', notAfter: '2026-12-14T20:00:00+00:00', maxItems: 50, maxContentBytes: 33554432, itemCount: items.length,
  contentBytes: 1200, omittedCount: 0, truncated: false, items, classification: 'ReadOnlyControlledCopy;NotAnAcknowledgementOrApproval', ...patch })

describe('OFF-04 controlled document offline snapshot contract', () => {
  afterEach(() => vi.unstubAllGlobals())
  it('accepts the closed contract and canonicalizes identifiers and hash', () => {
    const value = decodeOfflineDocumentSnapshot(raw({}, [item({ documentId: doc.toUpperCase(), contentSha256: 'a'.repeat(64) })]), vessel)
    expect(value.items[0]).toMatchObject({ documentId: doc, revision: 3, contentSha256: hash, contentState: 'INCLUDED' })
  })
  it.each([
    ['an unknown field', raw({ extra: 1 })],
    ['another vessel', raw({ vesselId: file })],
    ['a future effective revision', raw({}, [item({ effectiveFrom: '2026-12-13T09:00:00+00:00' })])],
    ['a draft content state', raw({}, [item({ contentState: 'DRAFT' })])],
    ['a hidden truncation', raw({ omittedCount: 2 })],
    ['a false truncation', raw({ truncated: true })],
    ['an over-quota item without truncation', raw({ contentBytes: 0 }, [item({ contentState: 'OVER_QUOTA' })])],
    ['a byte total that does not match', raw({ contentBytes: 1199 })],
    ['notAfter not after snapshotAt', raw({ notAfter: '2026-12-13T08:00:00+00:00' })],
    ['a local (non-UTC) server time', raw({ snapshotAt: '2026-12-13T08:00:00' })],
    ['a duplicate document', raw({ contentBytes: 2400 }, [item(), item()])],
    ['an unknown classification', raw({}, [item({ classification: 'SECRET' })])],
  ])('refuses %s', (_, value) => expect(() => decodeOfflineDocumentSnapshot(value, vessel)).toThrow())

  it('presents the copy window from server times only: valid, expired after notAfter, suspect when the clock is behind', () => {
    const s = { snapshotAt: '2026-12-13T08:00:00+00:00', notAfter: '2026-12-14T20:00:00+00:00' }
    expect(offlineCopyWindow(s, Date.parse('2026-12-14T19:59:00Z'))).toBe('valid')
    expect(offlineCopyWindow(s, Date.parse('2026-12-14T20:00:01Z'))).toBe('expired')
    expect(offlineCopyWindow(s, Date.parse('2026-12-13T07:00:00Z'))).toBe('clockSuspect')
    expect(offlineCopyWindow({ snapshotAt: 'x', notAfter: 'y' }, Date.now())).toBe('clockSuspect')
  })

  it('marks a stored revision stale when the server lists a newer one, withdrawn when absent and unknown without an answer', () => {
    const server = (revision: number | null): OfflineDocumentSnapshot => decodeOfflineDocumentSnapshot(revision === null ? raw({ contentBytes: 0 }, []) : raw({}, [item({ revision })]), vessel)
    expect(offlineDocumentFreshness({ documentId: doc, revision: 3 }, server(4))).toBe('stale')
    expect(offlineDocumentFreshness({ documentId: doc, revision: 3 }, server(3))).toBe('current')
    expect(offlineDocumentFreshness({ documentId: doc, revision: 3 }, server(null))).toBe('withdrawn')
    expect(offlineDocumentFreshness({ documentId: doc, revision: 3 }, null)).toBe('unknown')
  })

  it('verifies the access answer and the SHA-256 of the bytes before anything is stored', async () => {
    const bytes = new TextEncoder().encode('FICTIONAL controlled procedure bytes')
    const digest = await sha256Hex(bytes)
    const target = decodeOfflineDocumentSnapshot(raw({ contentBytes: bytes.byteLength }, [item({ contentSha256: digest, contentLength: bytes.byteLength })]), vessel).items[0]
    const access = { recordId: file, documentId: doc, revision: 3, fileId: file, fileRevision: 1, mime: 'application/pdf', contentSha256: digest, classification: 'INTERNAL',
      purpose: 'DOWNLOAD', policyBasis: 'INTERNAL_DEFAULT', attribution: 'SMS-01 r3 · copy', print: 'UNCONTROLLED_COPY_ONLY', capability: 'cap', expiresAt: '2026-12-13T08:05:00Z', issuedAt: '2026-12-13T08:00:00Z' }
    const fetcher = vi.fn(async (url: string, init?: RequestInit) => url.endsWith('/content-access')
      ? new Response(JSON.stringify(access), { status: 200 }) : new Response(init?.headers && (init.headers as Record<string, string>)['X-File-Capability'] === 'cap' ? bytes : 'x'))
    vi.stubGlobal('fetch', fetcher)
    const result = await downloadVerifiedRevision(vessel, target, 'csrf', new AbortController().signal)
    expect(Array.from(result.bytes)).toEqual(Array.from(bytes))
    expect(JSON.parse(String(fetcher.mock.calls[0][1]!.body))).toEqual({ purpose: 'DOWNLOAD' })
    expect(fetcher.mock.calls[1][1]).toMatchObject({ cache: 'no-store' })

    // Tampered bytes and an access answer for another revision are refused.
    vi.stubGlobal('fetch', vi.fn(async (url: string) => url.endsWith('/content-access') ? new Response(JSON.stringify(access)) : new Response(new TextEncoder().encode('FICTIONAL tampered bytes!!!!!!!!!!!!'))))
    await expect(downloadVerifiedRevision(vessel, target, 'csrf', new AbortController().signal)).rejects.toMatchObject({ code: 'offline_copy_hash_mismatch' })
    vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify({ ...access, revision: 2 }))))
    await expect(downloadVerifiedRevision(vessel, target, 'csrf', new AbortController().signal)).rejects.toMatchObject({ code: 'offline_copy_mismatch' })
    await expect(downloadVerifiedRevision(vessel, { ...target, contentState: 'DOWNLOAD_RESTRICTED' }, 'csrf', new AbortController().signal)).rejects.toMatchObject({ status: 403 })
  })
  it('QA finding 6: separates a per-item refusal (NOT_STORED reason) from a transport/session failure (whole sync kept)', () => {
    expect(offlineDocumentItemFailure(new ApiError(403))).toBe('ACCESS_REFUSED')
    expect(offlineDocumentItemFailure(new ApiError(404))).toBe('NOT_FOUND')
    expect(offlineDocumentItemFailure(new ApiError(410))).toBe('NOT_FOUND')
    expect(offlineDocumentItemFailure(new ApiError(409, 'offline_copy_hash_mismatch'))).toBe('INTEGRITY_MISMATCH')
    expect(offlineDocumentItemFailure(new ApiError(422))).toBe('REFUSED')
    expect(offlineDocumentItemFailure(new ApiError(500))).toBe('SERVER_ERROR')
    for (const status of [401, 407, 408, 429, 502, 503, 504]) expect(offlineDocumentItemFailure(new ApiError(status))).toBeNull()
    expect(offlineDocumentItemFailure(new TypeError('Failed to fetch'))).toBeNull()
    expect(offlineDocumentItemFailure(new DOMException('aborted', 'AbortError'))).toBeNull()
  })
})
