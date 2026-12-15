import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { IDBFactory, IDBKeyRange } from 'fake-indexeddb'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { locales } from '../i18n/locales'
import { executionCopy, type ExecutionCopy } from './WorkOrderExecutionPanel'
import { completionLabel, WorkOrderCompletionRequests, WorkOrderOfflinePanel } from './WorkOrderOfflinePanel'
import { ApiError } from './api'
import { canMarkCompleted, completionDisplay, completionPredecessor, completionPredecessorUnavailable, decodeCompletionRequests, decodeWorkOrderCapture, decodeWorkOrderOutcome, projectWorkOrderQueue, replayOrder,
  workOrderCompletionOperation, workOrderOfflineOperation, workOrderPredecessorUnavailable, WorkOrderOfflineApplication, type CompletionDisplay, type WorkOrderCapture, type WorkOrderOfflineContext } from './work-order-offline'

// OFF-07 (RAD-001-AC5) "maintenance record completed locally, sent on reconnect". The device statement is sealed in the
// encrypted device queue (real WebCrypto + fake IndexedDB), survives a reload, is replayed after the evidence it follows and
// is recorded by the server only as a completion REQUEST pending review. No label ever reads verified or plain completed.
const vessel = '11111111-1111-4111-8111-111111111111', workOrder = '22222222-2222-4222-8222-222222222222'
const tenant = '44444444-4444-4444-8444-444444444444', actor = '55555555-5555-4555-8555-555555555555'
const guid = (n: number) => `${String(n).repeat(8)}-0000-4000-8000-${String(n).repeat(12)}`
const evidence = { readings: [{ code: 'FICTIONAL-VIB', value: '4.2', unit: 'mm/s', takenAt: null, note: null }], spares: [], files: [], workDone: 'FICTIONAL done', findings: null }
const contextJson = (patch: Record<string, unknown> = {}) => {
  const now = Date.now()
  return { id: guid(3), tenantId: tenant, actorId: actor, vesselId: vessel, workOrderId: workOrder, deviceId: guid(7), keyId: guid(8), challenge: 'A'.repeat(43) + '=',
    policyVersion: 'fictional-wo-v1', policyDigest: 'B'.repeat(64), authorityDigest: 'C'.repeat(64), sourceVersion: 'synthetic', operation: workOrderOfflineOperation,
    allowedParts: ['readings', 'spares', 'files', 'workDone', 'findings'], baseVersion: 12, baseRevision: 3,
    baseEvidence: { readings: [], spares: [], files: [], workDone: null, findings: null }, state: 'IN_PROGRESS', requiredEvidence: ['READING'], workOrderFields: {}, spareOptions: [],
    serverTime: new Date(now).toISOString(), expiresAt: new Date(now + 600000).toISOString(), retainUntil: new Date(now + 7200000).toISOString(),
    maxRecords: 32, maxEncryptedBytes: 262144, maxDeviceRecords: 64, maxDeviceEncryptedBytes: 4194304, completionRequestAllowed: true, ...patch }
}
const context = () => contextJson() as unknown as WorkOrderOfflineContext
const capture = (id: string, patch: Record<string, unknown> = {}) => ({ commandId: id, workOrderId: workOrder, keyId: guid(8), deviceId: guid(7), policyVersion: 'fictional-wo-v1',
  policyDigest: 'B'.repeat(64), sourceVersion: 'synthetic', operation: workOrderCompletionOperation, baseVersion: 12, capturedAt: '2026-12-13T10:00:00Z', offsetMinutes: 180, evidence: null, ...patch })
const outcome = (id: string, result: string, patch: Record<string, unknown> = {}) => ({ commandId: id, result, workOrderId: workOrder, baseVersion: 12, serverVersion: 12, revision: 3,
  parentCommandId: null, receivedAt: '2026-12-13T10:05:00Z', ...patch })

describe('OFF-07 completion statement contract', () => {
  it('accepts a completion statement only without evidence, and a predecessor only on a first-hand completion', () => {
    const id = guid(1), c = context()
    expect(decodeWorkOrderCapture(capture(id), c, id).operation).toBe(workOrderCompletionOperation)
    expect(decodeWorkOrderCapture(capture(id, { predecessorCommandId: guid(2) }), c, id).predecessorCommandId).toBe(guid(2))
    expect(() => decodeWorkOrderCapture(capture(id, { evidence }), c, id)).toThrow()
    expect(() => decodeWorkOrderCapture(capture(id, { predecessorCommandId: id }), c, id)).toThrow()
    expect(() => decodeWorkOrderCapture(capture(id, { operation: workOrderOfflineOperation, evidence, predecessorCommandId: guid(2) }), c, id)).toThrow()
    expect(() => decodeWorkOrderCapture(capture(id, { operation: 'work-order.completed.v1' }), c, id)).toThrow()
  })
  it('accepts only a completion REQUEST receipt for a completion statement, never committed evidence or the reverse', () => {
    const completion = capture(guid(1)) as WorkOrderCapture, evidenceCapture = capture(guid(2), { operation: workOrderOfflineOperation, evidence }) as WorkOrderCapture
    expect(decodeWorkOrderOutcome(outcome(guid(1), 'CompletionRequested'), workOrder, completion).result).toBe('CompletionRequested')
    expect(decodeWorkOrderOutcome(outcome(guid(1), 'MaterialConflict', { serverVersion: 14 }), workOrder, completion).result).toBe('MaterialConflict')
    expect(() => decodeWorkOrderOutcome(outcome(guid(1), 'Committed'), workOrder, completion)).toThrow()
    expect(() => decodeWorkOrderOutcome(outcome(guid(2), 'CompletionRequested'), workOrder, evidenceCapture)).toThrow()
    expect(() => decodeWorkOrderOutcome(outcome(guid(1), 'Completed'), workOrder, completion)).toThrow()
  })
  it('names the latest unrefused evidence capture as predecessor and replays evidence before completion', () => {
    const rows = [
      { commandId: guid(4), revision: 1, body: JSON.stringify(capture(guid(4), { capturedAt: '2026-12-13T09:00:00Z' })) },
      { commandId: guid(1), revision: 1, body: JSON.stringify(capture(guid(1), { operation: workOrderOfflineOperation, evidence, capturedAt: '2026-12-13T08:00:00Z' })) },
      { commandId: guid(2), revision: 1, body: JSON.stringify(capture(guid(2), { operation: workOrderOfflineOperation, evidence, capturedAt: '2026-12-13T08:30:00Z' })) },
      { commandId: guid(5), revision: 1, body: JSON.stringify(capture(guid(5), { operation: workOrderOfflineOperation, evidence, capturedAt: '2026-12-13T08:45:00Z' })), refusal: 'offline_capture_outside_lease' as const },
    ]
    expect(completionPredecessor(rows)).toBe(guid(2))
    expect(replayOrder(rows).map(r => r.commandId)).toEqual([guid(1), guid(2), guid(5), guid(4)])
    expect(projectWorkOrderQueue(rows).completions).toEqual([{ commandId: guid(4), capturedAt: '2026-12-13T09:00:00Z', display: 'pendingSync' }])
    expect(canMarkCompleted(rows)).toBe(false)
  })
  it('shows a resolved completion conflict through its explicit human child and frees a new statement only when no request is open', () => {
    const parent = { commandId: guid(1), revision: 2, body: JSON.stringify(capture(guid(1))), outcome: outcome(guid(1), 'MaterialConflict', { serverVersion: 14 }) as never }
    expect(projectWorkOrderQueue([parent]).completions[0].display).toBe('conflict')
    expect(canMarkCompleted([parent])).toBe(false)
    const keep = { commandId: guid(2), revision: 2, body: JSON.stringify(capture(guid(2), { baseVersion: 14, parentCommandId: guid(1), expectedServerVersion: 14, choice: 'keepServer', reasonCode: 'CURRENT_SERVER_RETAINED' })),
      outcome: outcome(guid(2), 'ServerRetained', { baseVersion: 14, serverVersion: 14, parentCommandId: guid(1) }) as never }
    expect(projectWorkOrderQueue([parent, keep]).completions).toMatchObject([{ commandId: guid(1), display: 'withdrawn' }])
    expect(canMarkCompleted([parent, keep])).toBe(true)
    const again = { ...keep, body: keep.body.replace('keepServer', 'useCaptured').replace('CURRENT_SERVER_RETAINED', 'INPUT_CORRECTED'), outcome: outcome(guid(2), 'CompletionRequested', { baseVersion: 14, serverVersion: 14, parentCommandId: guid(1) }) as never }
    expect(projectWorkOrderQueue([parent, again]).completions[0].display).toBe('requested')
    expect(canMarkCompleted([parent, again])).toBe(false)
  })
})

describe('OFF-07 labels', () => {
  const displays: CompletionDisplay[] = ['pendingSync', 'requested', 'conflict', 'withdrawn', 'refused', 'stale']
  it('reads "Completed – pending sync" before sync and only "Completion requested – awaiting review" after replay', () => {
    const t = executionCopy.en
    expect(completionLabel('pendingSync', t)).toBe('Completed – pending sync')
    expect(completionLabel('requested', t)).toBe('Completion requested – awaiting review')
    for (const display of displays) expect(completionLabel(display, t)).not.toMatch(/verif/i)
  })
  it('never reuses a verified, closed or human-verified wording in any of the 17 locales', () => {
    const catalogs = import.meta.glob<{ copies: { WorkOrderExecution_tsx_copy: ExecutionCopy } }>('../i18n/messages/*.json', { eager: true, import: 'default' })
    for (const locale of locales) {
      const t = catalogs[`../i18n/messages/${locale}.json`].copies.WorkOrderExecution_tsx_copy
      const forbidden = [t.stateVERIFIED, t.stateCLOSED, t.gateHUMAN_VERIFIED, t.stateEVIDENCE_SUBMITTED]
      for (const display of displays) {
        const label = completionLabel(display, t)
        expect(label, `${locale} ${display}`).toBeTruthy()
        for (const word of forbidden) expect(label, `${locale} ${display}`).not.toBe(word)
      }
      expect(completionLabel('pendingSync', t), locale).not.toBe(completionLabel('requested', t))
    }
  })
  it('maps every display state without a success tone', () => {
    for (const display of displays) expect(completionDisplay({ commandId: guid(1), revision: 1, body: '{}', ...(display === 'refused' ? { refusal: 'offline_authority_withdrawn' as const } : {}),
      ...(display === 'stale' ? { rejected: workOrderPredecessorUnavailable } : {}),
      ...(display === 'pendingSync' || display === 'refused' || display === 'stale' ? {} : { outcome: outcome(guid(1), display === 'requested' ? 'CompletionRequested' : display === 'withdrawn' ? 'ServerRetained' : 'MaterialConflict') as never }) })).toBe(display)
  })
})

// ---- Device queue end to end: real WebCrypto, fake IndexedDB, scripted server ---------------------------------------------
type Answer = { status: number; body: unknown }
let factory: IDBFactory, replay: (c: WorkOrderCapture) => Answer, replayed: WorkOrderCapture[], allowCompletion: boolean, listMore: boolean
// OFF-10-F1: the server inventory of this actor's enrollments for the work order and the count of fresh enrollments issued.
let inventory: { id: string; expiresAt: string; retainUntil: string; revokedAt: string | null; policyVersion: string }[], enrolled: number
const json = (status: number, body: unknown) => new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })
const recorded = (c: WorkOrderCapture): Answer => ({ status: 200, body: outcome(c.commandId, c.operation === workOrderCompletionOperation ? 'CompletionRequested' : 'Committed',
  { baseVersion: c.baseVersion, serverVersion: 13, revision: 4, parentCommandId: c.parentCommandId ?? null, receivedAt: new Date().toISOString() }) })
beforeEach(() => {
  factory = new IDBFactory(); vi.stubGlobal('indexedDB', factory); vi.stubGlobal('IDBKeyRange', IDBKeyRange)
  Object.defineProperty(navigator, 'serviceWorker', { configurable: true, value: { register: async () => ({ active: {} }) } })
  replayed = []; replay = recorded; allowCompletion = true; listMore = false; inventory = []; enrolled = 0
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const path = url.replace('/api/v1/', '')
    if (path === 'auth/session') return json(200, { authenticated: true, actorId: actor, tenantId: tenant, csrfToken: 'csrf' })
    if (path === `work-order-offline/${workOrder}?vesselId=${vessel}` && (init?.method ?? 'GET') === 'GET') return json(200, { items: inventory })
    if (path === `work-order-offline/${workOrder}?vesselId=${vessel}`) enrolled++
    if (path === `work-order-offline/${workOrder}?vesselId=${vessel}` || path === `work-order-offline/${workOrder}/${guid(3)}/renew?vesselId=${vessel}`)
      return json(200, contextJson({ completionRequestAllowed: allowCompletion }))
    if (path === `work-order-offline/${workOrder}/${guid(3)}/key?vesselId=${vessel}`) return json(200, { state: 'KeyEnrolled' })
    if (path === `work-order-offline/${workOrder}/${guid(3)}/replay?vesselId=${vessel}`) {
      const body = JSON.parse(init!.body as string) as WorkOrderCapture
      expect((init!.headers as Record<string, string>)['Idempotency-Key']).toBe(body.commandId)
      replayed.push(body); const answer = replay(body); return json(answer.status, answer.body)
    }
    if (path === 'sync/operations') {
      const asked = JSON.parse(init!.body as string) as { operations: { operationId: string; domain: string; resourceId: string }[] }
      return json(200, { vesselId: vessel, serverTime: new Date().toISOString(), items: asked.operations.map(o => ({ operationId: o.operationId, domain: o.domain, resourceId: o.resourceId,
        state: 'NotReceived', result: null, baseVersion: null, serverVersion: null, revision: null, parentCommandId: null, receivedAt: null })) })
    }
    if (path === `work-order-offline/${workOrder}/completion-requests?vesselId=${vessel}`) return json(200, { workOrderId: workOrder, vesselId: vessel, executionState: 'IN_PROGRESS',
      executionRevision: 4, hasMore: listMore, qualification: 'REQUEST_PENDING_REVIEW_NOT_COMPLETION', items: [{ id: guid(6), commandId: guid(1), state: 'PENDING_REVIEW',
        provenance: 'OfflineCapturedUnverified', requestedByMe: true, executionRevision: 4, evidenceHash: 'D'.repeat(64), evaluation: 'EVIDENCE_PRESENT_PENDING_HUMAN_REVIEW',
        executionChangedSince: false, capturedAt: '2026-12-13T10:00:00Z', receivedAt: '2026-12-13T10:05:00+00:00' }] })
    return json(404, { code: 'resource_unavailable' })
  }))
})
afterEach(() => { vi.unstubAllGlobals(); Reflect.deleteProperty(navigator, 'serviceWorker') })
const tick = () => new Promise(resolve => setTimeout(resolve, 5))

describe('OFF-07 encrypted device queue', () => {
  it('keeps the completion statement across a reload and records it after its evidence only as a request', async () => {
    const first = await WorkOrderOfflineApplication.authorize(vessel, workOrder, null, new AbortController().signal)
    const evidenceId = await first.capture(evidence); await tick()
    const completionId = await first.markCompleted()
    await expect(first.markCompleted()).rejects.toThrow('completion_already_requested')
    first.close()
    // Reload: a new handle (online renewal + same nonextractable keys) reads the same sealed rows.
    const app = await WorkOrderOfflineApplication.authorize(vessel, workOrder, guid(3), new AbortController().signal)
    const rows = await app.captures()
    expect(rows.map(r => r.commandId).sort()).toEqual([evidenceId, completionId].sort())
    const statement = JSON.parse(rows.find(r => r.commandId === completionId)!.body) as WorkOrderCapture
    expect(statement).toMatchObject({ operation: workOrderCompletionOperation, evidence: null, predecessorCommandId: evidenceId })
    expect(projectWorkOrderQueue(rows).completions[0].display).toBe('pendingSync')
    for (const row of replayOrder(rows)) await app.replay(row, new AbortController().signal)
    expect(replayed.map(c => c.commandId)).toEqual([evidenceId, completionId])
    const after = await app.captures()
    expect(projectWorkOrderQueue(after)).toMatchObject({ pending: 0, completions: [{ commandId: completionId, display: 'requested' }] })
    expect(canMarkCompleted(after)).toBe(false)
    app.close()
  })
  it('keeps a refused completion statement on the device, terminal and never resent', async () => {
    const app = await WorkOrderOfflineApplication.authorize(vessel, workOrder, null, new AbortController().signal)
    const id = await app.markCompleted()
    replay = () => ({ status: 409, body: { code: 'offline_capture_outside_lease' } })
    const row = (await app.captures()).find(r => r.commandId === id)!
    await expect(app.replay(row, new AbortController().signal)).rejects.toThrow('offline_capture_outside_lease')
    const rows = await app.captures()
    expect(projectWorkOrderQueue(rows)).toMatchObject({ pending: 0, refused: [id], completions: [{ commandId: id, display: 'refused' }] })
    replayed = []
    await expect(app.replay(rows[0], new AbortController().signal)).rejects.toThrow('offline_capture_outside_lease')
    expect(replayed).toEqual([])
    expect(canMarkCompleted(rows)).toBe(true)
    app.close()
  })
  it('refuses a completion statement when the offline policy does not enable it', async () => {
    allowCompletion = false
    const app = await WorkOrderOfflineApplication.authorize(vessel, workOrder, null, new AbortController().signal)
    await expect(app.markCompleted()).rejects.toThrow('completion_request_not_configured')
    app.close()
  })
})

// Encrypted device queue + full panel renders: inner waits up to 5 s need a test budget above them (as OfflinePolicySettingsWorkspace).
describe('OFF-07 screens', { timeout: 20000 }, () => {
  it('marks completion as pending sync, then shows only a request awaiting review, never a success tone', async () => {
    const user = userEvent.setup()
    render(<WorkOrderOfflinePanel vessel={vessel} workOrder={workOrder} state="IN_PROGRESS" language="en" t={executionCopy.en}/>)
    await user.click(screen.getByRole('button', { name: executionCopy.en.offlinePrepare }))
    await user.click(await screen.findByRole('button', { name: 'Mark completed (pending sync)' }))
    const section = screen.getByRole('region', { name: executionCopy.en.completionHeading })
    const badge = await within(section).findByText('Completed – pending sync')
    expect(badge.getAttribute('data-tone')).toBe('warning')
    expect(screen.getByRole('button', { name: 'Mark completed (pending sync)' })).toBeDisabled()
    await user.click(screen.getByRole('button', { name: executionCopy.en.offlineSync }))
    const requested = await within(section).findByText('Completion requested – awaiting review')
    expect(requested.getAttribute('data-tone')).toBe('info')
    expect(section.textContent).not.toMatch(/verified/i)
    expect(section.querySelector('[data-tone="success"]')).toBeNull()
  })
  it('lists pending-review requests value-free and says a request is not a completion', async () => {
    render(<WorkOrderCompletionRequests vessel={vessel} workOrder={workOrder} t={executionCopy.en}/>)
    const list = await screen.findByRole('region', { name: executionCopy.en.requestsHeading })
    await waitFor(() => expect(within(list).getByText('Completion requested – awaiting review')).toBeTruthy())
    expect(list.textContent).toContain(executionCopy.en.requestsHint)
    expect(list.textContent).toContain(executionCopy.en.completionEvalEVIDENCE_PRESENT_PENDING_HUMAN_REVIEW)
    expect(list.querySelector('[data-tone="success"]')).toBeNull()
  })
  it('rejects a list that claims anything but a pending-review request', () => {
    const base = { workOrderId: workOrder, vesselId: vessel, executionState: 'IN_PROGRESS', executionRevision: 4, hasMore: false, qualification: 'REQUEST_PENDING_REVIEW_NOT_COMPLETION', items: [] }
    expect(decodeCompletionRequests(base, vessel, workOrder).items).toEqual([])
    expect(() => decodeCompletionRequests({ ...base, qualification: 'COMPLETED' }, vessel, workOrder)).toThrow()
    const item = { id: guid(6), commandId: guid(1), state: 'PENDING_REVIEW', provenance: 'OfflineCapturedUnverified', requestedByMe: false, executionRevision: 4, evidenceHash: 'D'.repeat(64),
      evaluation: 'NO_EVIDENCE_RECORDED', executionChangedSince: true, capturedAt: '2026-12-13T10:00:00Z', receivedAt: '2026-12-13T10:05:00Z' }
    expect(decodeCompletionRequests({ ...base, items: [item] }, vessel, workOrder).items).toHaveLength(1)
    for (const patch of [{ state: 'VERIFIED' }, { state: 'COMPLETED' }, { evaluation: 'READY' }, { actorId: actor }])
      expect(() => decodeCompletionRequests({ ...base, items: [{ ...item, ...patch }] }, vessel, workOrder)).toThrow()
    expect(() => decodeCompletionRequests({ ...base, vesselId: guid(9) }, vessel, workOrder)).toThrow()
  })
})

// ---- OFF-07 independent QA fixes ---------------------------------------------------------------------------------------
// OFF-10-F1: after a reload the panel must reopen the device's existing enrollment (renew) and show its sealed queue, never
// strand the evidence and completion statement behind a fresh enrollment that cannot read them.
const live = (id: string, patch: Record<string, unknown> = {}) => ({ id, expiresAt: new Date(Date.now() + 600000).toISOString(),
  retainUntil: new Date(Date.now() + 7200000).toISOString(), revokedAt: null, policyVersion: 'fictional-wo-v1', ...patch })
// Encrypted device queue + full panel renders: inner waits up to 5 s need a test budget above them (as OfflinePolicySettingsWorkspace).
describe('OFF-10-F1 reopening the device queue', { timeout: 20000 }, () => {
  it('renews the existing enrollment so the queued evidence and completion statement are readable again', async () => {
    const first = await WorkOrderOfflineApplication.prepare(vessel, workOrder, new AbortController().signal)
    expect(enrolled).toBe(1)
    const evidenceId = await first.capture(evidence); await tick()
    const completionId = await first.markCompleted()
    first.close()
    inventory = [live(guid(3))]
    const reopened = await WorkOrderOfflineApplication.prepare(vessel, workOrder, new AbortController().signal)
    expect(enrolled).toBe(1)
    expect(reopened.context.id).toBe(guid(3))
    expect((await reopened.captures()).map(r => r.commandId).sort()).toEqual([evidenceId, completionId].sort())
    reopened.close()
  })
  it('skips revoked, expired-retention and key-lost enrollments and enrolls afresh', async () => {
    inventory = [live(guid(9), { revokedAt: new Date().toISOString() }), live(guid(9), { retainUntil: new Date(Date.now() - 1000).toISOString() }), live(guid(3))]
    // guid(3) exists on the server but this device holds no key for it (cleared storage / other device): key lost, data retained.
    const app = await WorkOrderOfflineApplication.prepare(vessel, workOrder, new AbortController().signal)
    expect(enrolled).toBe(1)
    expect(await app.captures()).toEqual([])
    app.close()
  })
  it('refuses a renewal answer for a different enrollment than the one asked for', async () => {
    await expect(WorkOrderOfflineApplication.authorize(vessel, workOrder, guid(4), new AbortController().signal)).rejects.toMatchObject({ status: 404 })
    vi.mocked(fetch).mockImplementationOnce(async () => json(200, { authenticated: true, actorId: actor, tenantId: tenant, csrfToken: 'csrf' }))
      .mockImplementationOnce(async () => json(200, contextJson()))
    await expect(WorkOrderOfflineApplication.authorize(vessel, workOrder, guid(4), new AbortController().signal)).rejects.toMatchObject({ status: 403 })
  })
  it('shows the queued completion statement again after a reload when the panel is prepared', async () => {
    const first = await WorkOrderOfflineApplication.prepare(vessel, workOrder, new AbortController().signal)
    await first.capture(evidence); await tick(); await first.markCompleted(); first.close()
    inventory = [live(guid(3))]
    const user = userEvent.setup()
    render(<WorkOrderOfflinePanel vessel={vessel} workOrder={workOrder} state="IN_PROGRESS" language="en" t={executionCopy.en}/>)
    await user.click(screen.getByRole('button', { name: executionCopy.en.offlinePrepare }))
    const section = await screen.findByRole('region', { name: executionCopy.en.completionHeading })
    expect(await within(section).findByText('Completed – pending sync')).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Mark completed (pending sync)' })).toBeDisabled()
    expect(enrolled).toBe(1)
  })
})

describe('OFF-07 QA #1/#6 predecessor and re-declaration rules', () => {
  const ev = (n: number) => ({ commandId: guid(n), revision: 1, body: JSON.stringify(capture(guid(n), { operation: workOrderOfflineOperation, evidence, capturedAt: '2026-12-13T08:00:00Z' })) })
  const done = (n: number, predecessor?: string) => ({ commandId: guid(n), revision: 1, body: JSON.stringify(capture(guid(n), predecessor ? { predecessorCommandId: predecessor } : {})) })
  it('a completion whose predecessor was refused or discarded is stale (never waiting) and frees a new statement', () => {
    const refused = { ...ev(1), refusal: 'offline_capture_outside_lease' as const }, c = done(4, guid(1))
    expect(completionPredecessorUnavailable(c, [refused, c])).toBe(true)
    expect(completionPredecessorUnavailable(c, [c])).toBe(true)
    expect(projectWorkOrderQueue([refused, c]).completions[0].display).toBe('stale')
    expect(canMarkCompleted([refused, c])).toBe(true)
    // A predecessor that is merely not yet recorded keeps the statement waiting.
    expect(completionPredecessorUnavailable(c, [ev(1), c])).toBe(false)
    expect(projectWorkOrderQueue([ev(1), c]).completions[0].display).toBe('pendingSync')
    expect(canMarkCompleted([ev(1), c])).toBe(false)
    const marked = { ...c, rejected: workOrderPredecessorUnavailable }
    expect(projectWorkOrderQueue([refused, marked])).toMatchObject({ pending: 0, rejected: [guid(4)], completions: [{ commandId: guid(4), display: 'stale' }] })
  })
  it('a recorded request blocks a new statement until the online execution is IN_PROGRESS at a newer revision', () => {
    const requested = { ...done(4), outcome: outcome(guid(4), 'CompletionRequested', { revision: 3 }) as never }
    expect(canMarkCompleted([requested])).toBe(false)
    expect(canMarkCompleted([requested], { state: 'IN_PROGRESS', revision: 3 })).toBe(false)
    expect(canMarkCompleted([requested], { state: 'EVIDENCE_SUBMITTED', revision: 4 })).toBe(false)
    expect(canMarkCompleted([requested], { state: null, revision: 5 })).toBe(false)
    expect(canMarkCompleted([requested], { state: 'IN_PROGRESS', revision: 5 })).toBe(true)
  })
})

describe('OFF-07 QA #1 device queue', () => {
  it('marks a completion chained on refused evidence as predecessor-unavailable without sending it, keeps it across a reload and lets it be discarded', async () => {
    const app = await WorkOrderOfflineApplication.authorize(vessel, workOrder, null, new AbortController().signal)
    const evidenceId = await app.capture(evidence); await tick()
    const completionId = await app.markCompleted()
    replay = c => c.operation === workOrderOfflineOperation ? { status: 409, body: { code: 'offline_capture_outside_lease' } } : recorded(c)
    const errors: unknown[] = []
    for (const row of replayOrder(await app.captures())) await app.replay(row, new AbortController().signal).catch((error: unknown) => { errors.push(error) })
    expect(replayed.map(c => c.commandId)).toEqual([evidenceId])
    expect(errors[1]).toBeInstanceOf(ApiError)
    expect((errors[1] as ApiError).code).toBe(workOrderPredecessorUnavailable)
    app.close()
    const reloaded = await WorkOrderOfflineApplication.authorize(vessel, workOrder, guid(3), new AbortController().signal)
    let rows = await reloaded.captures()
    const stale = rows.find(r => r.commandId === completionId)!
    expect(stale.rejected).toBe(workOrderPredecessorUnavailable)
    expect(projectWorkOrderQueue(rows)).toMatchObject({ pending: 0, refused: [evidenceId], rejected: [completionId], completions: [{ commandId: completionId, display: 'stale' }] })
    // Terminal: never re-sent; the reconnect reconciliation does not ask for it either.
    replayed = []
    await expect(reloaded.replay(stale, new AbortController().signal)).rejects.toThrow(ApiError)
    expect(replayed).toEqual([])
    expect(canMarkCompleted(rows)).toBe(true)
    await expect(reloaded.discard(stale, false)).rejects.toThrow('discard_confirmation_required')
    await reloaded.discard(stale, true)
    rows = await reloaded.captures()
    expect(rows.map(r => r.commandId)).toEqual([evidenceId])
    // A new statement no longer names the refused evidence.
    const again = await reloaded.markCompleted()
    expect(JSON.parse((await reloaded.captures()).find(r => r.commandId === again)!.body)).not.toHaveProperty('predecessorCommandId')
    reloaded.close()
  })
})

// Encrypted device queue + full panel renders: inner waits up to 15 s (slow CI runners) need a test budget above them (as OfflinePolicySettingsWorkspace).
// The panel renders its buttons while an action is still busy (disabled); clicking one then is a no-op, so wait until it is enabled.
const enabledButton = async (name: string) => {
  const button = await screen.findByRole('button', { name }, { timeout: 15000 })
  await waitFor(() => expect(button).toBeEnabled(), { timeout: 15000 })
  return button
}
describe('OFF-07 QA screens', { timeout: 45000 }, () => {
  it('keeps a completion waiting (pending sync) while the server reports its predecessor pending', async () => {
    const user = userEvent.setup()
    replay = c => c.operation === workOrderCompletionOperation ? { status: 409, body: { code: 'offline_predecessor_pending' } } : recorded(c)
    render(<WorkOrderOfflinePanel vessel={vessel} workOrder={workOrder} state="IN_PROGRESS" language="en" t={executionCopy.en}/>)
    await user.click(screen.getByRole('button', { name: executionCopy.en.offlinePrepare }))
    await user.click(await enabledButton(executionCopy.en.completionMark))
    await user.click(await enabledButton(executionCopy.en.offlineSync))
    expect(await screen.findByText(executionCopy.en.completionPredecessorPending, {}, { timeout: 15000 })).toBeTruthy()
    const section = screen.getByRole('region', { name: executionCopy.en.completionHeading })
    expect(within(section).getByText(executionCopy.en.completionPendingSync)).toBeTruthy()
    expect(screen.getByRole('button', { name: executionCopy.en.completionMark })).toBeDisabled()
  })
  it('shows a completion whose predecessor evidence was refused as not sent, frees a new statement and discards it only after confirmation', async () => {
    const user = userEvent.setup()
    const seeded = await WorkOrderOfflineApplication.authorize(vessel, workOrder, null, new AbortController().signal)
    await seeded.capture(evidence); await tick(); const completionId = await seeded.markCompleted(); seeded.close()
    replay = c => c.operation === workOrderOfflineOperation ? { status: 409, body: { code: 'offline_capture_outside_lease' } } : recorded(c)
    render(<WorkOrderOfflinePanel vessel={vessel} workOrder={workOrder} state="IN_PROGRESS" language="en" t={executionCopy.en}/>)
    await user.click(screen.getByRole('button', { name: executionCopy.en.offlinePrepare }))
    await user.click(await enabledButton(executionCopy.en.offlineSync))
    const section = screen.getByRole('region', { name: executionCopy.en.completionHeading })
    const badge = await within(section).findByText(executionCopy.en.completionStale, {}, { timeout: 15000 })
    expect(badge.getAttribute('data-tone')).toBe('danger')
    expect(replayed.every(c => c.operation === workOrderOfflineOperation)).toBe(true)
    expect(screen.getByRole('button', { name: executionCopy.en.completionMark })).toBeEnabled()
    const records = screen.getByTestId('offline-refused-records')
    const item = records.querySelector(`[data-refusal="${workOrderPredecessorUnavailable}"]`) as HTMLElement
    expect(item.textContent).toContain(executionCopy.en.completionPredecessorUnavailable)
    const discard = within(item).getByRole('button', { name: 'Discard from device' })
    expect(discard).toBeDisabled()
    await user.click(within(records).getByRole('checkbox'))
    await user.click(discard)
    await waitFor(() => expect(within(section).queryByText(executionCopy.en.completionStale)).toBeNull())
    expect(screen.getByTestId('offline-refused-records').querySelector(`[data-refusal="${workOrderPredecessorUnavailable}"]`)).toBeNull()
    expect(completionId).toBeTruthy()
  })
  it('shows a loading state and says when only the first 25 requests are listed', async () => {
    listMore = true
    render(<WorkOrderCompletionRequests vessel={vessel} workOrder={workOrder} t={executionCopy.en}/>)
    expect(screen.getByText(executionCopy.en.requestsLoading).getAttribute('data-state')).toBe('loading')
    const list = await screen.findByRole('region', { name: executionCopy.en.requestsHeading })
    expect(within(list).getByText(executionCopy.en.requestsMore)).toBeTruthy()
    expect(screen.queryByText(executionCopy.en.requestsLoading)).toBeNull()
  })
})
