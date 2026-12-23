import { gridRow, gridRows, rowAction, rowActions } from './list-grid.test-helper'
import { render, screen, within, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { rewardApi } from './reward-api'
import { RewardWorkspace, readRewardRoute } from './RewardWorkspace'
import { techActor, techTenant } from './technical-records-test-fixtures'

// REWARD-INCENTIVE-20261207 (57.01 Rev3). Synthetic FICTIONAL data only.
const id = (n: number) => `88888888-8888-4888-8888-${String(n).padStart(12, '0')}`, at = '2026-12-07T08:00:00Z', other = id(1), nominator = id(2)
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
type Sent = { method: string; path: string; body: Record<string, unknown>; key: string | null }
function serve(path: string, read: () => unknown, write: (sent: Sent) => Response = () => json({ id: id(99), kind: 'REVIEW', state: 'OPEN', version: 1 })) {
  window.history.replaceState(null, '', path); const sent: Sent[] = []
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const target = new URL(url, 'https://synthetic.invalid'), route = target.pathname.replace('/api/v1/', '')
    if (route === 'auth/session') return json({ authenticated: true, canRead: true, actorId: techActor, tenantId: techTenant, csrfToken: 'synthetic-csrf' })
    if (init?.method === 'POST' || init?.method === 'PUT') {
      const one = { method: init.method, path: route, body: JSON.parse(String(init.body)), key: new Headers(init.headers).get('Idempotency-Key') }; sent.push(one); return write(one)
    }
    const value = read(); return value === undefined ? json({ code: 'permission_denied' }, 403) : json(value)
  })); return sent
}
beforeEach(async () => { vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true); await changeAppLanguage('en', false) })
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })

const caps = (over = {}) => ({ nominate: true, manage: true, publish: true, reviewAssign: true, reviewDecide: true, evidenceVerify: true, awardReserve: true, awardApprove: true,
  fulfillmentRecord: true, appealAssign: true, appealDecide: true, ...over })
const criteria = [{ criterionId: 'SAFETY_CONTRIBUTION', label: 'FICTIONAL safety contribution', description: 'FICTIONAL', minScore: 0, maxScore: 5, weight: 0.6, requiredEvidenceType: 'RECORD' },
  { criterionId: 'TEAM_LEARNING', label: 'FICTIONAL team learning', description: 'FICTIONAL', minScore: 0, maxScore: 5, weight: 0.4, requiredEvidenceType: 'DOCUMENT' }]
const review = (over: Record<string, unknown> = {}) => ({ id: id(20), state: 'OPEN', assignmentState: 'ASSIGNED', reviewerId: techActor, evidenceState: 'VERIFIED', duplicateState: 'NONE', decision: null,
  scores: [], computedPoints: null, maxPoints: 50, criteria, reason: null, decidedBy: null, decidedAt: null, version: 7, allowedActions: ['decide'], history: [], ...over })
const nomination = (over: Record<string, unknown> = {}) => ({ id: id(10), programId: id(30), programCode: 'FIC-PROGRAM', mode: 'POINTS', title: 'FICTIONAL gangway net fix', contributionType: 'IMPROVEMENT',
  impactCategory: 'IMPROVE', occurredOn: '2026-11-03', evidenceReference: 'FIC-REC-42', nomineeId: other, nominatorId: nominator, state: 'IN_REVIEW', aiAssist: 'DISABLED_RELEASE_PENDING',
  review: review(), allowedActions: [], ...over })
const workspace = (over: Record<string, unknown> = {}) => ({ schemaVersion: 'reward-incentive.v1', asOf: at, capabilities: caps(), programs: [], rubrics: [], catalog: [], nominations: [nomination()],
  ledger: [], ownBalance: null, awards: [], appeals: [], people: [{ id: other, roles: [] }, { id: id(3), roles: ['FIC'] }], disabled: ['AI_ASSIST', 'EXTERNAL_DISPATCH'],
  usePolicy: 'NOT_FOR_EMPLOYMENT_DECISIONS', truncated: false, ...over })

describe('Reward and incentive', () => {
  it('reads only its own address', () => {
    expect(readRewardRoute({ pathname: '/app/reward-and-incentive', search: `?tab=ledger&id=${id(4)}` })).toMatchObject({ tab: 'ledger', id: id(4), invalid: false })
    expect(readRewardRoute({ pathname: '/app/reward-and-incentive', search: '' })).toMatchObject({ tab: 'programs', invalid: false })
    for (const search of ['?tab=ranking', '?id=x', '?tab=ledger&tab=awards', '?vessel=' + id(4)]) expect(readRewardRoute({ pathname: '/app/reward-and-incentive', search }).invalid).toBe(true)
    expect(readRewardRoute({ pathname: `/app/reward-and-incentive/${id(4)}`, search: '' }).invalid).toBe(true)
  })

  it('refuses an answer that claims a ranking, an AI suggestion or an approval without verified evidence', async () => {
    const answer = (value: unknown) => serve('/app/reward-and-incentive', () => value)
    answer({ ...workspace(), ranking: [] })
    await expect(rewardApi.workspace(new AbortController().signal)).rejects.toMatchObject({ code: 'invalid_hr_contract' })
    answer(workspace({ nominations: [nomination({ aiAssist: 'SUGGESTED' })] }))
    await expect(rewardApi.workspace(new AbortController().signal)).rejects.toMatchObject({ code: 'invalid_hr_contract' })
    answer(workspace({ nominations: [nomination({ review: review({ state: 'DECIDED', decision: 'APPROVE', evidenceState: 'UNVERIFIED', computedPoints: 40, allowedActions: [] }) })] }))
    await expect(rewardApi.workspace(new AbortController().signal)).rejects.toMatchObject({ code: 'invalid_hr_contract' })
    answer(workspace({ ledger: [{ id: id(40), programId: id(30), reviewId: id(20), recipientId: other, entryType: 'REVERSAL', signedPoints: -5, originalEntryId: null, reversible: null, recordedAt: at, allowedActions: [] }] }))
    await expect(rewardApi.workspace(new AbortController().signal)).rejects.toMatchObject({ code: 'invalid_hr_contract' })
  })

  it('shows an unknown score as unknown, never as zero or green, and states the use policy', async () => {
    serve('/app/reward-and-incentive?tab=reviews', () => workspace())
    render(<RewardWorkspace/>)
    const row = await gridRow('FICTIONAL gangway net fix')
    const unknown = within(row).getByText('Unknown')
    expect(unknown.closest('[data-state]')?.getAttribute('data-state')).toBe('UNKNOWN')
    expect(within(row).queryByText('0')).toBeNull()
    expect(screen.getByText('Not for employment decisions')).toBeTruthy()
    expect(screen.getByText(/AI suggestions · external fulfillment/)).toBeTruthy()
  })

  it('sends a decision with every score, its evidence and one frozen key; a declared conflict cannot be sent', async () => {
    const user = userEvent.setup()
    const sent = serve(`/app/reward-and-incentive?tab=reviews&id=${id(10)}`, () => workspace())
    render(<RewardWorkspace/>)
    const form = await screen.findByRole('form', { name: 'Record decision' })
    await user.type(within(form).getByLabelText('FICTIONAL safety contribution (0–5)'), '4')
    await user.type(within(form).getByLabelText('Evidence reference · Record'), 'FIC-REC-1')
    await user.type(within(form).getByLabelText('FICTIONAL team learning (0–5)'), '3')
    await user.type(within(form).getByLabelText('Evidence reference · Document'), 'FIC-DOC-1')
    await user.type(screen.getByLabelText('Reason'), 'FICTIONAL reviewer reason')
    await user.selectOptions(within(form).getByLabelText('Conflict of interest'), 'DECLARED')
    expect(within(form).getByRole('button', { name: 'Record decision' })).toHaveProperty('disabled', true)
    await user.selectOptions(within(form).getByLabelText('Conflict of interest'), 'NONE')
    await user.click(within(form).getByRole('button', { name: 'Record decision' }))
    expect(sent).toHaveLength(1)
    expect(sent[0]).toMatchObject({ method: 'POST', path: `reward-reviews/${id(20)}/commands/decide` })
    expect(sent[0].body).toEqual({ expectedVersion: 7, reviewerAccountId: null, decision: 'APPROVE', conflictDeclaration: 'NONE', reason: 'FICTIONAL reviewer reason',
      criterionScores: [{ criterionId: 'SAFETY_CONTRIBUTION', value: 4, evidenceRef: 'FIC-REC-1' }, { criterionId: 'TEAM_LEARNING', value: 3, evidenceRef: 'FIC-DOC-1' }] })
    expect(sent[0].key).toMatch(/^[0-9a-f-]{36}$/)
  })

  it('retries an unknown outcome with the same key and shows a refusal with its reason', async () => {
    const user = userEvent.setup(); let calls = 0
    const sent = serve(`/app/reward-and-incentive?tab=reviews&id=${id(10)}`, () => workspace({ nominations: [nomination({ review: review({ allowedActions: ['block'], reviewerId: null, assignmentState: 'UNASSIGNED' }) })] }),
      () => ++calls === 1 ? json({ code: 'unavailable' }, 503) : json({ code: 'rw_review_conflict' }, 403))
    render(<RewardWorkspace/>)
    await user.type(await screen.findByLabelText('Reason'), 'FICTIONAL no reviewer free')
    await user.click(screen.getByRole('button', { name: 'Mark blocked' }))
    await user.click(await screen.findByRole('button', { name: 'Try again' }))
    expect(sent).toHaveLength(2); expect(sent[1].key).toBe(sent[0].key); expect(sent[1].body).toEqual(sent[0].body)
    expect(await screen.findByText(/You are not independent for this step/)).toBeTruthy()
  })

  it('shows a blocked review as waiting, and an offline page with commands disabled', async () => {
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(false)
    serve(`/app/reward-and-incentive?tab=reviews&id=${id(10)}`, () => workspace({ nominations: [nomination({ review: review({ assignmentState: 'BLOCKED', reviewerId: null, allowedActions: ['assign'] }) })] }))
    render(<RewardWorkspace/>)
    expect(await screen.findByText('No independent reviewer')).toBeTruthy()
    expect(screen.getByText('You are offline')).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Assign' })).toHaveProperty('disabled', true)
  })

  it('offers only the actions the server allows and shows a returned award keeps its committed budget', async () => {
    serve(`/app/reward-and-incentive?tab=awards&id=${id(50)}`, () => workspace({ awards: [{ id: id(50), reviewId: id(20), programId: id(30), recipientId: other, catalogRevisionId: id(60), catalogCode: 'FIC-PLAQUE',
      kind: 'NON_MONETARY', quantity: 1, unitValue: 10, totalValue: 10, currency: 'EUR', state: 'APPROVED', deliveryState: 'NOT_REQUESTED', proofRef: null, receivedAt: null,
      financialRefund: 'NOT_HANDLED_HERE', version: 3, allowedActions: ['confirm'], history: [] }] }))
    render(<RewardWorkspace/>)
    expect(await screen.findByRole('button', { name: 'Confirm handover' })).toHaveProperty('disabled', true)
    expect(screen.queryByRole('button', { name: 'Approve' })).toBeNull()
    expect(screen.getByText('External dispatch is not available')).toBeTruthy()
    expect(screen.getByText(/a return keeps the committed budget/)).toBeTruthy()
  })

  it('a ledger entry can only be reversed and only where the server allows it', async () => {
    const entry = (n: number, over = {}) => ({ id: id(n), programId: id(30), reviewId: id(20), recipientId: other, entryType: 'CREDIT', signedPoints: n, originalEntryId: null, reversible: n, recordedAt: at, allowedActions: ['reverse'], ...over })
    serve('/app/reward-and-incentive?tab=ledger', () => workspace({ ledger: [entry(41), entry(42, { allowedActions: [] })] })); render(<RewardWorkspace/>)
    await waitFor(() => expect(gridRows()).toHaveLength(2))
    expect(await rowActions(gridRows()[0])).toEqual(['View', 'Reverse']); await rowAction(gridRows()[0], 'Reverse')
    expect(await screen.findByLabelText(/^Points \(/)).toHaveFocus(); expect(window.location.hash).toBe('')
    expect(await rowActions(gridRows()[1])).toEqual(['View']); await rowAction(gridRows()[1], 'View')
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Reverse' })).toBeNull())
  })

  // UAT4 (B-13 follow-up): the session is read apart from the workspace, so a failed read keeps the top context bar.
  it('keeps the signed-in context bar when the workspace read fails', async () => {
    serve('/app/reward-and-incentive', () => undefined); render(<RewardWorkspace/>)
    // DESIGN-01: sign out sits in the top bar's user menu (its trigger names the signed-in person).
    expect(await screen.findByRole('button', { name: 'Sign out', hidden: true })).toBeInTheDocument()
  })

  it('shows an empty list, a denial and a read failure as different states', async () => {
    serve('/app/reward-and-incentive?tab=appeals', () => workspace())
    const { unmount } = render(<RewardWorkspace/>)
    expect(await screen.findByText(/^No appeals/)).toBeTruthy(); unmount()
    serve('/app/reward-and-incentive', () => undefined)
    const second = render(<RewardWorkspace/>)
    expect(await screen.findByText('No access')).toBeTruthy(); second.unmount()
    serve('/app/reward-and-incentive', () => ({ schemaVersion: 'reward-incentive.v0' }))
    render(<RewardWorkspace/>)
    expect(await screen.findByText('The page could not be read')).toBeTruthy()
  })
})
