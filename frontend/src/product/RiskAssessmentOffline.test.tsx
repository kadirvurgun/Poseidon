import { act, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { IDBFactory, IDBKeyRange } from 'fake-indexeddb'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { RiskAssessmentWorkspace } from './RiskAssessmentWorkspace'
import { RiskAssessmentOfflinePanel, riskOfflineCopy, riskRowStatus } from './RiskAssessmentOfflinePanel'
import { assessmentPath, emptyAssessment, freezeRiskCommand, type RiskAssessmentContent } from './risk-api'
import { riskOfflineOperations, riskOfflineOps, type RiskAssessmentOfflineApplication, type RiskOfflineCapture, type RiskOfflineConflict, type RiskPending } from './risk-assessment-offline'
import { pendingRiskAttempts, storeRiskAttempt } from './risk-command-outbox'
import { riskActor, riskAssessmentFixture, riskId, riskTenant, riskVessel } from './risk-test-fixtures'

// OFF-06 (RAD-001-AC3) screens: the risk workspace while offline (approval, review and acceptance stay online and say why),
// the frozen command recovered after a reload (same key), and the device queue panel (no queued or recorded row ever looks
// saved or approved; "use my copy" over server changes needs an explicit confirmation).
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status })
const guid = (n: number) => `${String(n).repeat(8)}-0000-4000-8000-${String(n).repeat(12)}`
function transport(extra?: (path: string, init?: RequestInit) => Response | null) {
  const fetch = vi.fn(async (url: string, init?: RequestInit) => {
    const path = new URL(url, 'https://synthetic.invalid').pathname
    const special = extra?.(path, init); if (special) return special
    if (path === '/api/v1/auth/session') return json({ authenticated: true, canRead: true, actorId: riskActor, tenantId: riskTenant, csrfToken: 'synthetic-risk-csrf' })
    if (path === '/api/v1/hse/risk-assessments/capabilities') return json({ vesselId: riskVessel, canRead: true, canWrite: true, canApprove: true, canAcknowledge: false,
      methodConfigured: false, publishedMethods: [], linkKinds: [], workTypes: [], sourceVersion: 'synthetic', offlineDraft: 'UNAVAILABLE_POLICY' })
    if (path === '/api/v1/hse/risk-methods') return json({ items: [], canWrite: false, canPublish: false })
    if (path === '/api/v1/hse/risk-assessments' && !init?.method) return json({ items: [{ id: riskId, assessmentNo: 'FICTIONAL-RA-1', title: 'FICTIONAL mast work', state: 'IN_REVIEW',
      revision: 2, stopWorkRequired: null, approvedRevision: null, savedAt: '2026-11-20T00:00:00Z', provenance: 'UserDeclaredUnverified', vesselId: riskVessel, vesselCode: 'FICTIONAL-T1', vesselName: 'Synthetic Tug' }], offset: 0, limit: 25, hasMore: false, canWrite: true,
      vessels: [{ id: riskVessel, code: 'FICTIONAL-T1', name: 'Synthetic Tug', kind: 'Tug', status: 'Active', canWrite: true }], coverage: [] })
    if (path === '/api/v1/hse/risk-assessments/' + riskId && !init?.method) return json(riskAssessmentFixture())
    return json({ code: 'permission_denied' }, 403)
  })
  vi.stubGlobal('fetch', fetch)
  return fetch
}
let factory: IDBFactory
beforeEach(() => {
  history.replaceState(null, '', `/app/risk-assessment/${riskVessel}?id=${riskId}`)
  factory = new IDBFactory(); vi.stubGlobal('indexedDB', factory); vi.stubGlobal('IDBKeyRange', IDBKeyRange)
})
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })
async function open() {
  render(<RiskAssessmentWorkspace />); const user = userEvent.setup()
  await user.selectOptions(screen.getByRole('combobox', { name: /^(Dil seçin|Choose language)$/ }), 'en')
  await screen.findByRole('heading', { name: /FICTIONAL-RA-1/ })
  return user
}

describe('OFF-06 risk workspace offline', () => {
  it('keeps review, approval and return online-only while offline and says why', async () => {
    transport(); vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true)
    await open()
    window.dispatchEvent(new Event('offline'))
    expect(await screen.findByTestId('risk-steps-offline')).toHaveTextContent('Submit, review, approval, return, amendment and acknowledgement need a connection and a person')
    for (const name of ['Approve (human review record)', 'Return']) expect(screen.getByRole('button', { name })).toBeDisabled()
  })
  it('offers the frozen command again after a reload and sends it with the same Idempotency-Key', async () => {
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true)
    const owner = { tenantId: riskTenant, actorId: riskActor, vesselId: riskVessel }
    const frozen = freezeRiskCommand('PUT', assessmentPath(riskVessel, '/' + riskId), { expectedVersion: 7, content: emptyAssessment(), links: [] }, riskVessel)
    await storeRiskAttempt(owner, frozen, { label: 'FICTIONAL-RA-1' })
    const sent: RequestInit[] = []
    transport((path, init) => path === '/api/v1/hse/risk-assessments/' + riskId && init?.method === 'PUT' ? (sent.push(init), json(riskAssessmentFixture({ state: 'DRAFT', canEdit: true, canReview: false }))) : null)
    const user = await open()
    const notice = await screen.findByTestId('risk-outbox')
    expect(notice).toHaveTextContent('An unsent action is waiting')
    expect(notice).not.toHaveTextContent(/saved/i)
    expect(notice).toHaveTextContent('Edit draft · FICTIONAL-RA-1 · frozen')
    await user.click(within(notice).getByRole('button', { name: 'Send the same action again: Edit draft' }))
    await waitFor(() => expect(sent).toHaveLength(1))
    expect((sent[0].headers as Record<string, string>)['Idempotency-Key']).toBe(frozen.key)
    expect(sent[0].body).toBe(frozen.body)
    await waitFor(async () => expect(await pendingRiskAttempts(owner)).toEqual([]))
    expect(screen.queryByTestId('risk-outbox')).toBeNull()
  })
  // QA OFF-06 #6 / #7: every waiting entry is named; a review decision needs its own re-confirmation; an unknown outcome keeps it.
  it('names each waiting action, asks to re-confirm a decision and keeps an entry whose outcome stays unknown', async () => {
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true)
    const owner = { tenantId: riskTenant, actorId: riskActor, vesselId: riskVessel }
    const edit = freezeRiskCommand('PUT', assessmentPath(riskVessel, '/' + riskId), { expectedVersion: 7, content: emptyAssessment(), links: [] }, riskVessel)
    const approve = freezeRiskCommand('POST', assessmentPath(riskVessel, `/${riskId}/review`), { expectedVersion: 7, contentHash: 'A'.repeat(64), decision: 'APPROVE', reason: 'FICTIONAL reason' }, riskVessel)
    await storeRiskAttempt(owner, edit, { label: 'FICTIONAL-RA-1', storedAt: new Date(Date.now() - 60000).toISOString() })
    await storeRiskAttempt(owner, approve, { label: 'FICTIONAL-RA-1' })
    let answer = json({ code: 'command_outcome_withheld' }, 503)
    transport((path, init) => path.startsWith('/api/v1/hse/risk-assessments/' + riskId) && init?.method ? answer : null)
    const user = await open()
    const notice = await screen.findByTestId('risk-outbox')
    const [first, second] = within(notice).getAllByRole('listitem')
    expect(first).toHaveTextContent('Edit draft · FICTIONAL-RA-1 · frozen')
    expect(second).toHaveTextContent('Approve (human review record) · FICTIONAL-RA-1 · frozen')
    expect(notice).toHaveTextContent('kept on this device for 24 hours')
    const sendApprove = within(second).getByRole('button', { name: 'Send the same action again: Approve (human review record)' })
    expect(sendApprove).toBeDisabled()
    await user.click(within(second).getByLabelText('I confirm I still want to send this decision now: Approve (human review record) for FICTIONAL-RA-1.'))
    expect(sendApprove).toBeEnabled()
    // 503 command_outcome_withheld: the outcome is unknown, the entry stays (same key).
    await user.click(within(first).getByRole('button', { name: 'Send the same action again: Edit draft' }))
    await waitFor(async () => expect((await pendingRiskAttempts(owner)).map(e => e.attempt.key)).toEqual([edit.key, approve.key]))
    expect(await screen.findByTestId('risk-outbox')).toBeInTheDocument()
    // A definitive refusal forgets it.
    answer = json({ code: 'version_conflict' }, 409)
    await user.click(within(await screen.findByTestId('risk-outbox')).getByRole('button', { name: 'Send the same action again: Edit draft' }))
    await waitFor(async () => expect((await pendingRiskAttempts(owner)).map(e => e.attempt.key)).toEqual([approve.key]))
  })
  // QA OFF-06 #1: a second offline edit opens from the queued first edit (labelled) and chains on it with its digest.
  it('opens the editor from the queued offline change, never the server copy, and chains the next save on it', async () => {
    let online = true; vi.spyOn(navigator, 'onLine', 'get').mockImplementation(() => online)
    Object.defineProperty(navigator, 'serviceWorker', { configurable: true, value: { register: async () => ({ active: {} }) } })
    const enrollment = guid(3), now = Date.now(), bodies: string[] = []
    const context = { id: enrollment, tenantId: riskTenant, actorId: riskActor, vesselId: riskVessel, deviceId: guid(7), keyId: guid(8), challenge: 'A'.repeat(43) + '=', policyVersion: 'fictional-v1',
      policyDigest: 'B'.repeat(64), authorityDigest: 'C'.repeat(64), sourceVersion: 'synthetic', operations: [...riskOfflineOperations], allowedParts: ['assessment', 'hazards', 'controls', 'participants', 'links'],
      serverTime: new Date(now).toISOString(), expiresAt: new Date(now + 600000).toISOString(), retainUntil: new Date(now + 7200000).toISOString(), maxRecords: 32, maxEncryptedBytes: 262144,
      maxDeviceRecords: 64, maxDeviceEncryptedBytes: 4194304 }
    transport((path, init) => {
      if (path === '/api/v1/hse/risk-assessments/capabilities') return json({ vesselId: riskVessel, canRead: true, canWrite: true, canApprove: false, canAcknowledge: false,
        methodConfigured: false, publishedMethods: [], linkKinds: [], workTypes: [], sourceVersion: 'synthetic', offlineDraft: 'CONFIGURED_UNVERIFIED' })
      if (path === '/api/v1/hse/risk-assessments/' + riskId && !init?.method) return json(riskAssessmentFixture({ state: 'DRAFT', canEdit: true, canReview: false }))
      if (path === '/api/v1/risk-assessment-offline') return init?.method === 'POST' ? json(context) : json({ items: [] })
      if (path === `/api/v1/risk-assessment-offline/${enrollment}/key`) return json({ state: 'KeyEnrolled' })
      if (path === `/api/v1/risk-assessment-offline/${enrollment}/replay`) {
        const c = JSON.parse(init!.body as string) as RiskOfflineCapture; bodies.push(init!.body as string)
        return json({ commandId: c.commandId, operation: c.operation, result: 'Committed', assessmentId: c.assessmentId, baseVersion: c.baseVersion, serverVersion: c.baseVersion + bodies.length,
          revision: 2 + bodies.length, state: 'DRAFT', parentCommandId: null, receivedAt: new Date().toISOString() })
      }
      return null
    })
    const user = await open()
    await user.click(await screen.findByRole('button', { name: 'Prepare this device for offline drafts' }))
    await screen.findByText('Device queue')
    act(() => { online = false; window.dispatchEvent(new Event('offline')) })
    await user.click(screen.getByRole('button', { name: 'Edit draft' }))
    expect(screen.queryByTestId('risk-editor-queued')).toBeNull()
    const title = screen.getByLabelText('Title'); await user.clear(title); await user.type(title, 'FICTIONAL first offline title')
    await user.click(screen.getByRole('button', { name: 'Save draft' }))
    expect(await screen.findByTestId('risk-offline-notice')).toHaveTextContent('Saved encrypted on this device. Not sent yet.')
    // The second edit opens from the queued first edit, labelled as queued content (the server copy still has the old title).
    await user.click(screen.getByRole('button', { name: 'Edit draft' }))
    expect(await screen.findByTestId('risk-editor-queued')).toHaveTextContent('Opened from your offline change queued on')
    expect(screen.getByLabelText('Title')).toHaveValue('FICTIONAL first offline title')
    await user.type(screen.getByLabelText('Work scope'), 'FICTIONAL scope')
    await user.click(screen.getByRole('button', { name: 'Save draft' }))
    await waitFor(() => expect(screen.queryByTestId('risk-editor-queued')).toBeNull())
    act(() => { online = true; window.dispatchEvent(new Event('online')) })
    await user.click(await screen.findByRole('button', { name: 'Send queued drafts' }))
    await waitFor(() => expect(bodies).toHaveLength(2))
    const [first, second] = bodies.map(b => JSON.parse(b) as RiskOfflineCapture)
    const digest = Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256', new TextEncoder().encode(bodies[0]))), b => b.toString(16).padStart(2, '0')).join('').toUpperCase()
    expect(second).toMatchObject({ predecessorCommandId: first.commandId, predecessorDigest: digest, baseVersion: 7 })
    expect(second.content).toMatchObject({ title: 'FICTIONAL first offline title', workScope: 'FICTIONAL scope' })
    Reflect.deleteProperty(navigator, 'serviceWorker')
  })
})

const capture = (id: number, patch: Partial<RiskOfflineCapture> = {}): RiskOfflineCapture => ({ commandId: guid(id), assessmentId: riskId, keyId: guid(8), deviceId: guid(7),
  policyVersion: 'fictional-v1', policyDigest: 'B'.repeat(64), sourceVersion: 'synthetic', operation: riskOfflineOps.edit, baseVersion: 3, baseRevision: 2,
  capturedAt: '2026-12-13T08:01:00Z', offsetMinutes: 180, content: emptyAssessment(), links: [], ...patch })
const outcome = (c: RiskOfflineCapture, result: 'Committed' | 'MaterialConflict') => ({ commandId: c.commandId, operation: riskOfflineOps.edit, result, assessmentId: riskId,
  baseVersion: 3, serverVersion: 4, revision: 3, state: 'DRAFT', parentCommandId: null, receivedAt: '2026-12-13T08:05:00Z' })

describe('OFF-06 risk offline panel', () => {
  it('never shows a queued, recorded or rejected capture as saved or approved', () => {
    const c = capture(1), t = riskOfflineCopy.en
    const rows: RiskPending[] = [{ commandId: guid(1), revision: 1, body: '{}', capture: c }, { commandId: guid(1), revision: 1, body: '{}', capture: c, outcome: outcome(c, 'Committed') },
      { commandId: guid(1), revision: 1, body: '{}', capture: c, rejected: 'assessment_state_locked' }]
    const statuses = rows.map(riskRowStatus)
    expect(statuses.map(s => s.key)).toEqual(['status_queued', 'status_committed', 'status_rejected'])
    expect(statuses.every(s => s.tone !== 'success')).toBe(true)
    expect(t.status_committed).toMatch(/still a draft, not approved/)
    expect(t.status_queued).toMatch(/not sent/)
  })
  it('shows every changed field of a conflict and needs a confirmation before applying a copy that removes server changes', async () => {
    const base = { ...emptyAssessment(), title: 'FICTIONAL base' } as RiskAssessmentContent
    const conflict: RiskOfflineConflict = { commandId: guid(1), enrollmentId: guid(3), assessmentId: riskId, operation: riskOfflineOps.edit, currentVersion: 4, currentRevision: 3, state: 'DRAFT',
      base, captured: { ...base, title: 'FICTIONAL offline title' }, server: { ...base, workScope: 'FICTIONAL server scope' }, baseLinks: [], capturedLinks: [], serverLinks: [],
      choices: ['keepServer', 'useCaptured'], resolved: null }
    const c = capture(1), rows: RiskPending[] = [{ commandId: guid(1), revision: 2, body: '{}', capture: c, outcome: outcome(c, 'MaterialConflict') }]
    const app = { context: { serverTime: '2026-12-13T08:00:00Z', vesselId: riskVessel }, leaseState: () => 'active', captures: async () => rows,
      conflict: vi.fn(async () => conflict), captureResolution: vi.fn(async () => capture(2, { parentCommandId: guid(1) })), replay: vi.fn() } as unknown as RiskAssessmentOfflineApplication
    const user = userEvent.setup()
    render(<RiskAssessmentOfflinePanel vessel={riskVessel} language="en" online app={app} rows={rows} labels={{ [riskId]: 'FICTIONAL-RA-1' }} onApp={() => undefined} onRows={() => undefined} onSynced={() => undefined}/>)
    expect(screen.getByTestId('risk-offline-queue')).toHaveTextContent('Conflict: the server copy changed')
    await user.click(screen.getByRole('button', { name: 'Review conflict' }))
    const diff = await screen.findByTestId('risk-offline-diff')
    expect(within(diff).getByText('FICTIONAL offline title')).toBeInTheDocument()
    expect(within(diff).getByText('FICTIONAL server scope')).toBeInTheDocument()
    expect(diff.querySelector('[data-key="workScope"]')).toHaveAttribute('data-overwrites', 'true')
    expect(screen.getByTestId('risk-offline-overwrite')).toHaveTextContent('1 change(s)')
    const useMine = screen.getByRole('button', { name: 'Apply my offline copy' })
    expect(useMine).toBeDisabled()
    await user.click(screen.getByLabelText('I have reviewed the server changes that my copy removes or undoes.'))
    expect(useMine).toBeEnabled()
    expect(screen.getByRole('button', { name: 'Keep server copy' })).toBeEnabled()
  })
  // QA OFF-06 #4: rejected offline work can be read and reopened as a new draft, not only discarded.
  it('shows the captured content of a rejected draft and reopens it as a new draft', async () => {
    const content = { ...emptyAssessment(), title: 'FICTIONAL rejected title', hazards: [{ id: guid(6), step: null, description: 'FICTIONAL rejected hazard', consequences: [],
      initial: { likelihood: null, severity: null, reason: null }, controls: [{ id: guid(5), description: 'FICTIONAL rejected control', kind: 'EXISTING', owner: null, required: true, barrierRefs: [],
        barrierType: null, effectiveness: 'UNKNOWN', evidenceRefs: [] }], barrierRefs: [], residual: { likelihood: null, severity: null, reason: null } }] } as RiskAssessmentContent
    const c = capture(1, { operation: riskOfflineOps.create, baseVersion: 0, baseRevision: 0, assessmentNo: 'FICTIONAL-RA-DUP', content })
    const rows: RiskPending[] = [{ commandId: guid(1), revision: 2, body: '{}', capture: c, rejected: 'duplicate_code' }]
    const app = { context: { serverTime: '2026-12-13T08:00:00Z', vesselId: riskVessel }, leaseState: () => 'active', captures: async () => rows } as unknown as RiskAssessmentOfflineApplication
    const onReopen = vi.fn(), user = userEvent.setup()
    render(<RiskAssessmentOfflinePanel vessel={riskVessel} language="en" online app={app} rows={rows} labels={{}} onApp={() => undefined} onRows={() => undefined} onSynced={() => undefined} onReopen={onReopen}/>)
    const rejected = screen.getByTestId('risk-offline-rejected')
    await user.click(within(rejected).getByText('Show the captured content'))
    const shown = within(rejected).getByTestId('risk-offline-captured')
    expect(shown).toHaveTextContent('FICTIONAL rejected title'); expect(shown).toHaveTextContent('FICTIONAL rejected hazard'); expect(shown).toHaveTextContent('FICTIONAL rejected control')
    await user.click(within(rejected).getByRole('button', { name: 'Reopen as a new draft' }))
    expect(onReopen).toHaveBeenCalledWith(rows[0])
  })
})
