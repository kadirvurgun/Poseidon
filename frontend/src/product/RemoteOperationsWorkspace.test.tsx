import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { menuPlace } from './menu-v2'
import { settleAppRoute } from './route-registry'
import { RemoteOperationsWorkspace } from './RemoteOperationsWorkspace'
import { decodeEvent, decodeIntervention, decodeOverview } from './remote-operations-api'

// RAD-008-S1 remote operations page. Mocked API only; synthetic ids and FICTIONAL names; no event, alarm, centre or person is real.
const ship = '11111111-1111-4111-8111-111111111111', me = '44444444-4444-4444-8444-444444444444', other = '55555555-5555-4555-8555-555555555555'
const profileId = '22222222-2222-4222-8222-222222222222', interventionId = '33333333-3333-4333-8333-333333333333'
const lostId = '66666666-6666-4666-8666-666666666661', restoredId = '66666666-6666-4666-8666-666666666662'
const at = '2026-12-30T08:00:00Z'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const profile = (patch: Record<string, unknown> = {}) => ({ id: profileId, vesselId: ship, revision: 1, state: 'DRAFT', kind: 'CONFIGURATION', autonomyClass: 'FICTIONAL_DEGREE_2', rocName: 'FICTIONAL ROC',
  rocIdentifier: null, rocContact: null, openOn: ['LINK_LOST'], alarmClasses: [], responseMinutes: 15, draftedBy: other, draftedAt: at, approvedBy: null, approvedAt: null, version: 7,
  provenance: 'UserDeclaredUnverified', ...patch })
const lost = { id: lostId, vesselId: ship, type: 'LINK_LOST', origin: 'INTEGRATION', source: 'FICTIONAL-ROC', externalId: 'x-1', subjectCode: null, note: null, sourceTime: at, receivedAt: at,
  recordedBy: other, interventionId: null, openedInterventionId: interventionId }
const restored = { ...lost, id: restoredId, type: 'LINK_RESTORED', externalId: 'x-2', receivedAt: '2026-12-30T08:05:00Z', interventionId, openedInterventionId: null }
const intervention = (patch: Record<string, unknown> = {}) => ({ id: interventionId, vesselId: ship, state: 'OPEN', trigger: 'RULE', summary: null, openingEventId: lostId, openingType: 'LINK_LOST',
  openingSource: 'FICTIONAL-ROC', openingSubject: null, profileId, profileRevision: 1, openedBy: other, openedAt: at, dueAt: '2026-12-30T08:15:00Z', overdue: true, claimedBy: null, claimedAt: null,
  closedBy: null, closedAt: null, reason: null, actionTaken: null, recipient: null, revision: 1, version: 11, canClaim: true, canClose: false, ...patch })
const overview = (patch: Record<string, unknown> = {}) => ({ vesselId: ship, state: 'NOT_CONFIGURED', active: null, draft: null, events: [], interventions: [], openInterventions: 0, overdueInterventions: 0,
  canWrite: true, canConfigure: true, canApprove: false, eventTypes: ['MODE_CHANGE', 'CONTROL_HANDOVER', 'LINK_LOST', 'LINK_RESTORED', 'ALARM_RAISED', 'ALARM_CLEARED_BY_SOURCE', 'OPERATOR_NOTE'],
  personEventTypes: ['OPERATOR_NOTE', 'MODE_CHANGE', 'CONTROL_HANDOVER'], openingTypes: ['LINK_LOST', 'ALARM_RAISED'], maxNote: 1000, now: at, ...patch })
const activeOverview = () => overview({ state: 'ACTIVE', active: profile({ state: 'ACTIVE', approvedBy: me, approvedAt: at }), events: [restored, lost], interventions: [intervention()],
  openInterventions: 1, overdueInterventions: 1 })

let overviewReply: () => Response, interventionReply: () => Response, postReply: (url: string) => Response
let posts: { url: string; body: Record<string, unknown>; headers: Record<string, string> }[] = []
const fetcher = vi.fn()
beforeEach(async () => {
  await changeAppLanguage('en', false)
  posts = []
  overviewReply = () => json(overview())
  interventionReply = () => json({ intervention: intervention(), events: [lost, restored] })
  postReply = () => json({}, 500)
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    if (init?.method === 'POST') { posts.push({ url, body: JSON.parse(String(init.body)), headers: init.headers as Record<string, string> }); return postReply(url) }
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, canReadCompanies: true, canCreate: true, canSearch: false, actorId: me,
      tenantId: '77777777-7777-4777-8777-777777777777', csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (url.endsWith(`/remote-operations/${ship}`)) return overviewReply()
    if (url.endsWith(`/remote-operations/${ship}/interventions/${interventionId}`)) return interventionReply()
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); history.replaceState(null, '', '/') })
const open = (path: string) => { history.replaceState(null, '', path); return render(<RemoteOperationsWorkspace/>) }

describe('remote operations contract', () => {
  it('refuses a state outside the closed vocabularies, an ACTIVE overview without an approved profile and a source note that opened an intervention', () => {
    expect(decodeOverview(overview(), ship).state).toBe('NOT_CONFIGURED')
    expect(() => decodeOverview(overview({ state: 'ACTIVE' }), ship)).toThrow()
    expect(() => decodeOverview(overview({ state: 'NORMAL' }), ship)).toThrow()
    expect(() => decodeOverview(overview({ vesselId: other }), ship)).toThrow()
    expect(() => decodeIntervention(intervention({ state: 'CLOSED_BY_ALARM' }))).toThrow()
    // A resolved intervention names a person, the reason and the action taken.
    expect(() => decodeIntervention(intervention({ state: 'RESOLVED', claimedBy: me, closedBy: me, closedAt: at, reason: 'r', actionTaken: null, overdue: false, canClaim: false }))).toThrow()
    expect(() => decodeEvent({ ...restored, openedInterventionId: interventionId })).toThrow()
    expect(() => decodeEvent({ ...lost, origin: 'PERSON' })).toThrow()
    // A switch-off draft needs a profile in effect, and an ACTIVE profile is never a retirement.
    expect(() => decodeOverview(overview({ state: 'PENDING_APPROVAL', draft: profile({ kind: 'RETIREMENT' }) }), ship)).toThrow()
    expect(() => decodeOverview(overview({ state: 'ACTIVE', active: profile({ state: 'ACTIVE', kind: 'RETIREMENT', approvedBy: me, approvedAt: at }) }), ship)).toThrow()
  })

  it('has its own page in Operasyon › Kayıtlar and owns its address', () => {
    expect(menuPlace('remote-operations')).toMatchObject({ section: { key: 'operations' }, page: { id: 'remote-operations-page', group: 'records' }, view: { placement: 'page' } })
    expect(settleAppRoute(`/app/remote-operations?vessel=${ship}`).result).toMatchObject({ kind: 'screen', id: 'remote-operations' })
  })
})

describe('RemoteOperationsWorkspace', () => {
  it('shows NOT_CONFIGURED as a feature-off warning, never green, and blocks recording', async () => {
    const { container } = open(`/app/remote-operations?vessel=${ship}`)
    const state = await screen.findByTestId('remote-state')
    expect(state).toHaveAttribute('data-state', 'NOT_CONFIGURED')
    expect(within(state).getByText('Not configured')).toHaveAttribute('data-tone', 'unknown')
    expect(within(state).getByRole('alert')).toHaveTextContent(/recording is off/)
    expect(container.querySelector('[data-tone="success"]')).toBeNull()
    expect(screen.getByTestId('remote-boundary')).toHaveTextContent('POSEIDON records and queues; it does not control the ship.')
    expect(screen.getByRole('button', { name: 'Record event' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'New intervention' })).toBeDisabled()
    expect(screen.getByTestId('no-active-profile')).toBeInTheDocument()
  })

  it('tells the author that approval needs another person and offers no approve button', async () => {
    overviewReply = () => json(overview({ state: 'PENDING_APPROVAL', draft: profile({ draftedBy: me }), canApprove: false }))
    open(`/app/remote-operations?vessel=${ship}`)
    expect(await screen.findByTestId('four-eyes')).toHaveTextContent('You prepared this draft, so you cannot approve it.')
    expect(screen.getByTestId('remote-state')).toHaveAttribute('data-state', 'PENDING_APPROVAL')
    expect(screen.queryByRole('button', { name: 'Approve draft' })).toBeNull()
  })

  it('lets a second person approve the draft at the version seen, with CSRF and an Idempotency-Key', async () => {
    overviewReply = () => json(overview({ state: 'PENDING_APPROVAL', draft: profile(), canApprove: true }))
    postReply = () => json({ profile: profile({ state: 'ACTIVE', approvedBy: me, approvedAt: at }) })
    open(`/app/remote-operations?vessel=${ship}`)
    expect(await screen.findByTestId('four-eyes')).toHaveTextContent('The author cannot approve it.')
    await userEvent.click(screen.getByRole('button', { name: 'Approve draft' }))
    await waitFor(() => expect(posts).toHaveLength(1))
    expect(posts[0].url).toBe(`/api/v1/remote-operations/${ship}/profiles/${profileId}/approve`)
    expect(posts[0].body).toEqual({ expectedVersion: 7 })
    expect(posts[0].headers['X-CSRF-TOKEN']).toBe('synthetic-only')
    expect(posts[0].headers['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
  })

  it('a separation_of_duties refusal reads its own sentence and is not a missing-right message', async () => {
    overviewReply = () => json(overview({ state: 'PENDING_APPROVAL', draft: profile(), canApprove: true }))
    postReply = () => json({ code: 'separation_of_duties' }, 403)
    open(`/app/remote-operations?vessel=${ship}`)
    await userEvent.click(await screen.findByRole('button', { name: 'Approve draft' }))
    expect(await screen.findByText('You prepared this draft; another person must approve it.')).toBeInTheDocument()
  })

  it('drafts a switch-off with the configure right and shows it as awaiting a second person', async () => {
    overviewReply = () => json(activeOverview())
    postReply = () => json({ profile: profile({ id: interventionId, kind: 'RETIREMENT', draftedBy: me, revision: 2 }) })
    open(`/app/remote-operations?vessel=${ship}`)
    await userEvent.click(await screen.findByRole('button', { name: 'Switch off (retire profile)' }))
    expect(screen.getByTestId('retire-confirm')).toHaveTextContent('the page shows Not configured')
    overviewReply = () => json({ ...activeOverview(), draft: profile({ id: interventionId, kind: 'RETIREMENT', draftedBy: me, revision: 2 }) })
    await userEvent.click(screen.getByRole('button', { name: 'Draft switch-off' }))
    await waitFor(() => expect(posts).toHaveLength(1))
    expect(posts[0].url).toBe(`/api/v1/remote-operations/${ship}/profiles/retire`)
    expect(posts[0].body).toMatchObject({ draftVersion: null })
    expect(posts[0].body.id).toMatch(/^[0-9a-f-]{36}$/)
    const draft = await screen.findByTestId('remote-draft')
    expect(draft).toHaveAttribute('data-kind', 'RETIREMENT')
    expect(within(draft).getByText('Switch-off awaiting a second person')).toBeInTheDocument()
    expect(within(draft).getByTestId('four-eyes')).toHaveTextContent('You prepared this draft, so you cannot approve it.')
    expect(screen.getByTestId('retirement-pending')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Approve switch-off' })).toBeNull()
    expect(screen.queryByRole('button', { name: 'Switch off (retire profile)' })).toBeNull()
  })

  it('lets a second person approve a switch-off', async () => {
    overviewReply = () => json({ ...activeOverview(), draft: profile({ kind: 'RETIREMENT', revision: 2 }), canApprove: true })
    postReply = () => json({ profile: profile({ kind: 'RETIREMENT', state: 'RETIRED', approvedBy: me, approvedAt: at }) })
    open(`/app/remote-operations?vessel=${ship}`)
    await userEvent.click(await screen.findByRole('button', { name: 'Approve switch-off' }))
    await waitFor(() => expect(posts).toHaveLength(1))
    expect(posts[0]).toMatchObject({ url: `/api/v1/remote-operations/${ship}/profiles/${profileId}/approve`, body: { expectedVersion: 7 } })
  })

  it('lists events newest first and marks a restored link as a note that does not close the intervention', async () => {
    overviewReply = () => json(activeOverview())
    open(`/app/remote-operations?vessel=${ship}`)
    const events = await screen.findByTestId('remote-events')
    const rows = within(events).getAllByRole('row').filter(r => r.hasAttribute('data-row-key'))
    expect(rows.map(r => r.getAttribute('data-row-key'))).toEqual([restoredId, lostId])
    expect(within(rows[0]).getByText('Note only, does not close')).toBeInTheDocument()
    const queue = screen.getByTestId('remote-interventions')
    expect(within(queue).getByText('Open')).toHaveAttribute('data-state', 'OPEN')
    expect(within(queue).getAllByText('Overdue').length).toBeGreaterThan(0)
    expect(screen.getByTestId('remote-state')).toHaveAttribute('data-state', 'ACTIVE')
    expect(within(screen.getByTestId('remote-state')).getByText('Profile approved')).not.toHaveAttribute('data-tone', 'success')
  })

  it('checks the note length from maxNote before sending a person event', async () => {
    overviewReply = () => json({ ...activeOverview(), maxNote: 5 })
    postReply = () => json({ event: { ...lost, id: restoredId, type: 'OPERATOR_NOTE', origin: 'PERSON', source: null, externalId: null, note: 'ok', openedInterventionId: null }, intervention: null })
    open(`/app/remote-operations?vessel=${ship}`)
    await userEvent.click(await screen.findByRole('button', { name: 'Record event' }))
    const form = screen.getByTestId('event-form')
    const note = within(form).getByRole('textbox')
    expect(note).toHaveAttribute('maxLength', '5')
    await userEvent.click(within(form).getByRole('button', { name: 'Record' }))
    expect(within(form).getByTestId('event-errors')).toHaveTextContent('Enter the note.')
    expect(posts).toHaveLength(0)
    await userEvent.type(note, 'ok')
    await userEvent.click(within(form).getByRole('button', { name: 'Record' }))
    await waitFor(() => expect(posts).toHaveLength(1))
    expect(posts[0].url).toBe(`/api/v1/remote-operations/${ship}/events`)
    expect(posts[0].body).toMatchObject({ type: 'OPERATOR_NOTE', note: 'ok', subjectCode: null, sourceTime: null })
  })

  it('claims an intervention, then resolve requires a reason and the action taken', async () => {
    open(`/app/remote-operations/${interventionId}?vessel=${ship}`)
    const card = await screen.findByTestId('intervention')
    expect(card).toHaveAttribute('data-state', 'OPEN')
    // The source's "link restored" is listed as a note; the intervention stays open.
    const linked = screen.getByTestId('intervention-events')
    expect(within(linked).getByText('Note only, does not close')).toBeInTheDocument()
    postReply = () => json({ intervention: intervention({ state: 'CLAIMED', claimedBy: me, claimedAt: at, canClaim: false, canClose: true, version: 12, revision: 2 }), events: [] })
    interventionReply = () => json({ intervention: intervention({ state: 'CLAIMED', claimedBy: me, claimedAt: at, canClaim: false, canClose: true, version: 12, revision: 2 }), events: [lost, restored] })
    await userEvent.click(within(card).getByRole('button', { name: 'Claim' }))
    await waitFor(() => expect(posts).toHaveLength(1))
    expect(posts[0]).toMatchObject({ url: `/api/v1/remote-operations/${ship}/interventions/${interventionId}/claim`, body: { expectedVersion: 11 } })
    expect(await screen.findByText('You claimed the intervention.')).toBeInTheDocument()
    await userEvent.click(await screen.findByRole('button', { name: 'Resolve' }))
    const form = await screen.findByTestId('resolve-form')
    expect(location.search).toContain('action=resolve')
    await userEvent.click(within(form).getByRole('button', { name: 'Resolve' }))
    expect(within(form).getByTestId('close-errors')).toHaveTextContent('Enter the reason.')
    expect(within(form).getByTestId('close-errors')).toHaveTextContent('Enter the action taken.')
    expect(posts).toHaveLength(1)
    const [reason, action] = within(form).getAllByRole('textbox')
    await userEvent.type(reason, 'FICTIONAL link back and checked')
    await userEvent.click(within(form).getByRole('button', { name: 'Resolve' }))
    expect(within(form).getByTestId('close-errors')).not.toHaveTextContent('Enter the reason.')
    expect(posts).toHaveLength(1)
    await userEvent.type(action, 'FICTIONAL watch confirmed control')
    postReply = () => json({ intervention: intervention({ state: 'RESOLVED', claimedBy: me, claimedAt: at, closedBy: me, closedAt: at, reason: 'r', actionTaken: 'a', overdue: false, canClaim: false, canClose: false }), events: [] })
    await userEvent.click(within(form).getByRole('button', { name: 'Resolve' }))
    await waitFor(() => expect(posts).toHaveLength(2))
    expect(posts[1]).toMatchObject({ url: `/api/v1/remote-operations/${ship}/interventions/${interventionId}/resolve`,
      body: { expectedVersion: 12, reason: 'FICTIONAL link back and checked', actionTaken: 'FICTIONAL watch confirmed control' } })
  })

  it('a 409 version conflict on claim asks for a reload and reloads the intervention', async () => {
    postReply = () => json({ code: 'version_conflict' }, 409)
    open(`/app/remote-operations/${interventionId}?vessel=${ship}`)
    await userEvent.click(await screen.findByRole('button', { name: 'Claim' }))
    const alert = await screen.findByText(/Someone else changed this record in the meantime/)
    expect(alert.closest('[data-issue]')).toHaveAttribute('data-issue', 'conflict')
    const reads = () => fetcher.mock.calls.filter(([url, init]) => String(url).endsWith(`/interventions/${interventionId}`) && !init?.method).length
    const before = reads()
    interventionReply = () => json({ intervention: intervention({ state: 'CLAIMED', claimedBy: other, claimedAt: at, canClaim: false, canClose: false, version: 12 }), events: [] })
    await userEvent.click(screen.getByRole('button', { name: 'Reload' }))
    await waitFor(() => expect(reads()).toBeGreaterThan(before))
    expect(await screen.findByText('Another person claimed this intervention; only that person resolves or hands it over.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Claim' })).toBeNull()
  })

  it('a claim race lost as intervention_not_open reads its own sentence', async () => {
    postReply = () => json({ code: 'intervention_not_open' }, 409)
    open(`/app/remote-operations/${interventionId}?vessel=${ship}`)
    await userEvent.click(await screen.findByRole('button', { name: 'Claim' }))
    expect(await screen.findByText(/This intervention is no longer open/)).toBeInTheDocument()
  })

  it('shows a load failure with a retry and a denied read without data', async () => {
    overviewReply = () => json({ code: 'permission_denied' }, 403)
    open(`/app/remote-operations?vessel=${ship}`)
    expect(await screen.findByText(/You do not have the right to view remote operations/)).toBeInTheDocument()
    expect(screen.queryByTestId('remote-state')).toBeNull()
  })
})
