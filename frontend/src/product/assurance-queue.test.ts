import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { assuranceApi, decodeInspection, discardLegacyQueues, legacyQueueCount, purgeAssuranceQueues, readQueue, writeQueue } from './assurance-api'
import { signOutNavigation, submitSignOut } from './sign-out'

// Security hardening FE-02 / FE-XSS-01 (25.12.2026). Synthetic identifiers only.
const tenant = '11111111-1111-4111-8111-111111111111', otherTenant = '99999999-9999-4999-8999-999999999999'
const userA = '22222222-2222-4222-8222-222222222222', userB = '33333333-3333-4333-8333-333333333333'
const vessel = '44444444-4444-4444-8444-444444444444', otherVessel = '55555555-5555-4555-8555-555555555555'
const inspection = '66666666-6666-4666-8666-666666666666', fileId = '77777777-7777-4777-8777-777777777777'
const A = { tenantId: tenant, actorId: userA }
const capture = (v = vessel) => assuranceApi.evidence(v, inspection, { questionRef: '2.1.1', file: { id: fileId, revision: 1, checksum: 'A'.repeat(64) },
  mediaKind: 'PHOTO', capturedAt: '2026-12-25T08:00:00.000Z', origin: 'OFFLINE' })

beforeEach(() => localStorage.clear())
afterEach(() => { vi.restoreAllMocks(); localStorage.clear(); document.body.innerHTML = '' })

describe('FE-02 offline evidence queue is bound to tenant + actor + vessel', () => {
  it('gives the queue back only to the person who wrote it, for that vessel', () => {
    const command = capture()
    expect(writeQueue(A, vessel, [command])).toBe(true)
    expect(readQueue(A, vessel)).toEqual([command])
    expect(readQueue({ tenantId: tenant.toUpperCase(), actorId: userA.toUpperCase() }, vessel.toUpperCase())).toEqual([command])
    expect(readQueue({ tenantId: tenant, actorId: userB }, vessel)).toEqual([])
    expect(readQueue({ tenantId: otherTenant, actorId: userA }, vessel)).toEqual([])
    expect(readQueue(A, otherVessel)).toEqual([])
  })

  it('never stores or reads a queue without a signed-in tenant and actor (fail closed)', () => {
    expect(writeQueue(null, vessel, [capture()])).toBe(false)
    expect(writeQueue({ tenantId: null, actorId: userA }, vessel, [capture()])).toBe(false)
    expect(writeQueue({ tenantId: tenant, actorId: 'not-a-guid' }, vessel, [capture()])).toBe(false)
    expect(localStorage.length).toBe(0)
    expect(readQueue(null, vessel)).toEqual([])
    expect(readQueue(undefined, vessel)).toEqual([])
  })

  it('ignores a queue copied under another person\'s key (the stamp must match) and the unowned v1 queue of earlier builds', () => {
    writeQueue(A, vessel, [capture()])
    const keyA = Object.keys(localStorage).find(k => k.includes(userA))!
    localStorage.setItem(keyA.replace(userA, userB), localStorage.getItem(keyA)!)
    expect(readQueue({ tenantId: tenant, actorId: userB }, vessel)).toEqual([])
    localStorage.clear()
    localStorage.setItem(`poseidon.assurance.evidence-queue.v1:${vessel}`, JSON.stringify([capture()]))
    expect(readQueue(A, vessel)).toEqual([])
  })

  it('drops a queued command that targets another vessel or another endpoint', () => {
    const foreign = capture(otherVessel), other = { ...capture(), path: `industry-assurance/imports?vesselId=${vessel}` }
    writeQueue(A, vessel, [foreign, other, capture()])
    expect(readQueue(A, vessel).map(c => c.path)).toEqual([`industry-assurance/inspections/${inspection}/evidence?vesselId=${vessel}`])
  })

  it('an empty queue removes its entry', () => {
    writeQueue(A, vessel, [capture()]); writeQueue(A, vessel, [])
    expect(localStorage.length).toBe(0)
  })

  it('sign-out removes every owned evidence queue, keeps unowned v1 captures for an explicit discard and leaves unrelated preferences', async () => {
    writeQueue(A, vessel, [capture()])
    localStorage.setItem(`poseidon.assurance.evidence-queue.v1:${vessel}`, JSON.stringify([{ key: 'legacy-1' }, { key: 'legacy-2' }]))
    localStorage.setItem('poseidon.locale', 'en')
    vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify({ next: '/app' }), { status: 200 })))
    vi.spyOn(signOutNavigation, 'assign').mockImplementation(() => { })
    expect(await submitSignOut('synthetic-csrf')).toBe(true)
    vi.unstubAllGlobals()
    expect(Object.keys(localStorage).sort()).toEqual([`poseidon.assurance.evidence-queue.v1:${vessel}`, 'poseidon.locale'])
    // QA minor 6: the unowned captures are counted for the person, never read as a queue of anyone, and go only by an explicit discard.
    expect(legacyQueueCount()).toBe(2)
    expect(readQueue(A, vessel)).toEqual([])
    expect(discardLegacyQueues()).toBe(true)
    expect(legacyQueueCount()).toBe(0)
    expect(Object.keys(localStorage)).toEqual(['poseidon.locale'])
  })

  it('an unreadable legacy queue still counts, and discarding legacy captures leaves owned queues alone', () => {
    writeQueue(A, vessel, [capture()])
    localStorage.setItem(`poseidon.assurance.evidence-queue.v1:${vessel}`, '{not json')
    expect(legacyQueueCount()).toBe(1)
    discardLegacyQueues()
    expect(readQueue(A, vessel)).toHaveLength(1)
  })

  it('purgeAssuranceQueues alone clears only the owned queue family', () => {
    writeQueue(A, vessel, [capture()]); writeQueue({ tenantId: tenant, actorId: userB }, vessel, [capture()])
    localStorage.setItem('poseidon.capture.layout', 'quick')
    purgeAssuranceQueues()
    expect(Object.keys(localStorage)).toEqual(['poseidon.capture.layout'])
  })
})

describe('FE-XSS-01 evidence links are exact file addresses of the vessel', () => {
  const inspectionBody = (fileHref: unknown) => ({ id: inspection, vesselId: vessel, programme: 'SIRE_2_0', revision: 1, items: [], findings: [], imports: [],
    evidence: [{ id: fileId, questionRef: '2.1.1', fileId, fileRevision: 1, mediaKind: 'PHOTO', capturedAt: '2026-12-25T08:00:00Z', origin: 'OFFLINE',
      verification: 'UNVERIFIED', fileHref }] })

  it('accepts the server file address of this vessel', () => {
    expect(decodeInspection(inspectionBody(`/api/v1/vessels/${vessel}/files/${fileId}`), vessel).evidence[0].fileHref).toBe(`/api/v1/vessels/${vessel}/files/${fileId}`)
  })

  it.each([
    'javascript:alert(document.cookie)', 'data:text/html,<script>alert(1)</script>', 'https://evil.example/x', '//evil.example/x',
    `/api/v1/vessels/${otherVessel}/files/${fileId}`, `/api/v1/vessels/${vessel}/files/${fileId}/../../x`, null, 42,
  ])('refuses %s as a contract failure', href => {
    expect(() => decodeInspection(inspectionBody(href), vessel)).toThrow()
  })
})
