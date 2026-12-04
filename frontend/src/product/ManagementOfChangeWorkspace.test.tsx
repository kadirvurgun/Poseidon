import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { ManagementOfChangeWorkspace, readMocRoute } from './ManagementOfChangeWorkspace'
import { decodeMoc, decodeMocPage, emptyMoc, mocReviewTypes } from './moc-api'
import { techActor, techTenant, techVessel } from './technical-records-test-fixtures'

// 13.05 management-of-change; 50.01 Rev3 §14-15. Synthetic FICTIONAL data only.
const id = (n: number) => `55555555-5555-4555-8555-${String(n).padStart(12, '0')}`
const change = id(1), at = '2026-11-20T08:00:00Z', hash = 'A'.repeat(64), vessels = [{ id: techVessel, code: 'FICTIONAL-V1', name: 'Synthetic Tug' }]
const decision = (n: number, reviewType: string, over = {}) => ({ id: id(100 + n), submittedRevision: 3, reviewType, decision: 'APPROVE', reason: 'FICTIONAL recorded reason', actorId: id(200 + n), decidedAt: at, current: true, ...over })
const reviews = mocReviewTypes.map((type, n) => decision(n, type))
const moc = (over = {}) => ({ id: change, vesselId: techVessel, mocNo: 'FICTIONAL-MOC-1', revision: 1, version: 7, state: 'DRAFT', content: emptyMoc(techVessel), hash, vessels, scopeState: 'COMPLETE', risk: null, missing: ['type', 'temporary'],
  pendingReviews: [], impactState: 'UNKNOWN', currentUse: 'NOT_APPROVED', decisions: [], revisions: [{ revision: 1, state: 'DRAFT', reasonCode: 'CREATE', reason: null, savedAt: at }], reviewTypes: [], canEdit: true, canSubmit: false,
  canReview: false, canApprove: false, canCancel: true, canRevise: false, provenance: 'UserDeclaredUnverified', savedAt: at, sourceVersion: '50.01-Rev3:s14-s15', ...over })
const approved = (over = {}) => moc({ state: 'APPROVED', currentUse: 'APPROVED_NOT_APPLIED', missing: [], canEdit: false, canRevise: true, decisions: [...reviews, decision(9, 'APPROVAL')], ...over })
const inReview = (over = {}) => moc({ state: 'IN_REVIEW', missing: [], pendingReviews: ['SAFETY'], canEdit: false, canCancel: false, ...over })
const page = (over = {}) => ({ items: [{ id: change, vesselId: techVessel, mocNo: 'FICTIONAL-MOC-1', title: null, type: null, state: 'DRAFT', temporary: null, expiryAt: null, currentUse: 'NOT_APPROVED', savedAt: at }], offset: 0, limit: 25, hasMore: false,
  canWrite: true, types: ['EQUIPMENT', 'PROCEDURE', 'REGULATION', 'SOFTWARE', 'CREW_ORGANIZATION'], approvedRisks: [], vessels, ...over })

const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status })
function open(record: unknown, write: (body: Record<string, unknown>) => Response = () => json(record)) {
  window.history.replaceState(null, '', `/app/management-of-change/${techVessel}?id=${change}`)
  const fetch = vi.fn(async (url: string, init?: RequestInit) => {
    const route = new URL(url, 'https://synthetic.invalid').pathname.replace('/api/v1/', '')
    if (route === 'auth/session') return json({ authenticated: true, canRead: true, actorId: techActor, tenantId: techTenant, csrfToken: 'synthetic-csrf' })
    if (init?.method === 'POST' || init?.method === 'PUT') return write(JSON.parse(String(init.body)) as Record<string, unknown>)
    return route === 'hse/mocs' ? json(page()) : route === 'hse/mocs/' + change ? json(record) : json({ code: 'permission_denied' }, 403)
  })
  vi.stubGlobal('fetch', fetch)
  render(<ManagementOfChangeWorkspace/>)
  return () => fetch.mock.calls.filter(([, init]) => init?.method === 'POST' || init?.method === 'PUT').map(([url, init]) => ({ url: String(url), init: init!, body: JSON.parse(String(init!.body)) as Record<string, unknown> }))
}
beforeEach(async () => { vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true); await changeAppLanguage('en', false) })
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })

describe('routes and contracts', () => {
  it('accepts a vessel and a change and refuses everything else', () => {
    expect(readMocRoute({ pathname: `/app/management-of-change/${techVessel}`, search: `?id=${change}` })).toEqual({ vessel: techVessel, id: change, invalid: false })
    expect(readMocRoute({ pathname: '/app/management-of-change', search: '' })).toEqual({ vessel: null, id: null, invalid: false })
    expect(readMocRoute({ pathname: '/app/management-of-change', search: `?id=${change}` }).invalid).toBe(true)
    expect(readMocRoute({ pathname: `/app/management-of-change/${techVessel}`, search: '?tenant=x' }).invalid).toBe(true)
    expect(readMocRoute({ pathname: '/app/management-of-change/not-a-guid', search: '' }).invalid).toBe(true)
  })
  it('presets no answer in a new change', () => {
    expect(emptyMoc(techVessel)).toMatchObject({ type: null, temporary: null, riskAssessmentId: null, vesselIds: [techVessel] })
  })
  it('refuses an approval without three reviewers and a separate approval record', () => {
    expect(decodeMoc(approved(), techVessel, change).state).toBe('APPROVED')
    expect(() => decodeMoc(approved({ decisions: reviews }), techVessel)).toThrow()
    expect(() => decodeMoc(approved({ decisions: [...reviews.slice(1), decision(9, 'APPROVAL')] }), techVessel)).toThrow()
    expect(() => decodeMoc(approved({ decisions: [...reviews.map(d => ({ ...d, actorId: id(200) })), decision(9, 'APPROVAL')] }), techVessel)).toThrow()
  })
  it('refuses a claim that a change was applied or its effect was calculated', () => {
    expect(() => decodeMoc(approved({ currentUse: 'APPLIED' }), techVessel)).toThrow()
    expect(() => decodeMoc(approved({ impactState: 'NO_IMPACT' }), techVessel)).toThrow()
    expect(() => decodeMoc(moc({ currentUse: 'APPROVED_NOT_APPLIED' }), techVessel)).toThrow()
    expect(() => decodeMoc(moc({ canApprove: true }), techVessel)).toThrow()
    expect(() => decodeMoc(moc({ canSubmit: true }), techVessel)).toThrow(); expect(decodeMoc(moc({ impactState: 'COMPLETE', canSubmit: true }), techVessel).canSubmit).toBe(true)
    expect(() => decodeMoc(inReview({ canApprove: true }), techVessel)).toThrow()
    expect(() => decodeMoc(moc(), techTenant)).toThrow()
    expect(decodeMocPage(page()).items).toHaveLength(1)
  })
})

describe('workspace', () => {
  it('names the open answers of a draft and offers no submission', async () => {
    open(moc())
    expect(await screen.findByRole('heading', { name: 'Blocking items' })).toBeInTheDocument()
    expect(document.querySelector('[data-missing="temporary"]')).toHaveTextContent('Temporary change')
    expect(screen.queryByRole('button', { name: 'Submit for review' })).toBeNull(); expect(screen.queryByRole('button', { name: 'Final approval' })).toBeNull()
  })
  it('says why a finished draft cannot be submitted and still offers editing and cancelling', async () => {
    open(moc({ missing: ['impact_snapshot'] }))
    expect(await screen.findByText(/Submission and approval are closed because the impact calculation is not available yet/)).toBeInTheDocument()
    expect(document.querySelector('[data-missing="impact_snapshot"]')).toHaveTextContent('Impact calculation is not available yet')
    expect(screen.queryByRole('button', { name: 'Submit for review' })).toBeNull()
    expect(screen.getByRole('button', { name: 'Edit draft' })).toBeEnabled(); expect(screen.getByRole('button', { name: 'Cancel change' })).toBeInTheDocument()
  })
  it('sends a review with its reason, exact version and content hash', async () => {
    const writes = open(inReview({ canReview: true, reviewTypes: ['SAFETY'] })), user = userEvent.setup()
    const approve = await screen.findByRole('button', { name: 'Approve' }); expect(approve).toBeDisabled()
    await user.type(screen.getByLabelText('Reason (at least 10 characters)'), 'FICTIONAL review reason'); await user.click(approve)
    const [sent] = writes()
    expect(sent.url).toContain(`hse/mocs/${change}/reviews?vesselId=${techVessel}`)
    expect(sent.body).toEqual({ expectedVersion: 7, contentHash: hash, reviewType: 'SAFETY', decision: 'APPROVE', reason: 'FICTIONAL review reason' })
    const headers = sent.init.headers as Record<string, string>; expect(headers['X-CSRF-TOKEN']).toBe('synthetic-csrf'); expect(headers['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
  })
  it('explains a refused approval by name when the risk assessment changed', async () => {
    open(inReview({ impactState: 'COMPLETE', pendingReviews: [], canApprove: true, decisions: reviews }), () => json({ code: 'risk_assessment_changed' }, 409)); const user = userEvent.setup()
    await user.type(await screen.findByLabelText('Reason (at least 10 characters)'), 'FICTIONAL approval reason'); await user.click(screen.getByRole('button', { name: 'Final approval' }))
    expect(await screen.findByText(/The linked risk assessment changed after submission/)).toBeInTheDocument()
  })
  it('shows an approved change as not applied and an expired one as needing a review', async () => {
    open(approved({ currentUse: 'REVIEW_REQUIRED' }))
    expect(await screen.findByText(/Approval does not apply the change and is not a work permit/)).toBeInTheDocument()
    expect(document.querySelector('[data-use="REVIEW_REQUIRED"]')).toHaveTextContent('Review required')
  })
  it('creates a draft with unanswered fields left empty', async () => {
    const writes = open(moc()), user = userEvent.setup()
    await user.click(await screen.findByRole('button', { name: 'New change' }))
    const save = screen.getByRole('button', { name: 'Save draft' }); expect(save).toBeDisabled()
    await user.type(screen.getByLabelText('Change number'), 'FICTIONAL-MOC-2'); await user.click(save)
    const [sent] = writes()
    expect(sent.url).toContain(`hse/mocs?vesselId=${techVessel}`); expect(sent.body).toMatchObject({ mocNo: 'FICTIONAL-MOC-2', content: { type: null, temporary: null, vesselIds: [techVessel] } })
  })
})
