import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { CrewAssignmentsWorkspace } from './CrewAssignmentsWorkspace'
import { changeAppLanguage } from '../i18n'

// SCREENS-HR crew-assignments. Fictional people, company and vessel only.
const actorId = '44444444-4444-4444-8444-444444444444', tenantId = '55555555-5555-4555-8555-555555555555', id = '11111111-1111-4111-8111-111111111111'
const ref = '22222222-2222-4222-8222-222222222222', vesselId = '33333333-3333-4333-8333-333333333333'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const all = { legalEntityRead: true, legalEntityWrite: true, personRead: true, personWrite: true, personVerify: true, identityWrite: true, employmentRead: true, employmentWrite: true,
  employmentApprove: true, organizationRead: true, organizationWrite: true, organizationApprove: true, assignmentRead: true, assignmentWrite: true, assignmentApprove: true, actualRecord: true, credentialRead: false }
const row = (patch: object = {}) => ({ id, employmentId: ref, personId: ref, legalEntityId: ref, kind: 'Vessel', vesselId, positionId: null,
  plan: { plannedFrom: '2026-12-01T08:00:00Z', plannedTo: '2026-12-31T08:00:00Z', plannedZoneId: 'Europe/Istanbul', state: 'Approved', plannedAt: '2026-11-20T08:00:00Z', approvedAt: '2026-11-21T08:00:00Z' },
  actual: { status: 'NotStarted', actualFrom: null, actualTo: null, pendingReconciliation: 0, sessions: [], events: [] }, revision: 2, version: 9, canApprove: false, stateChanges: null,
  person: { id: ref, displayName: null, nameState: 'Restricted' }, ...patch })
const fetcher = vi.fn()
let can = all, items: unknown[] = [], writes: { url: string; init: RequestInit }[] = [], detail: object = {}
beforeEach(async () => {
  await changeAppLanguage('en', false)
  Object.defineProperty(navigator, 'onLine', { value: true, configurable: true })
  can = all; items = [row()]; writes = []; detail = {}
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId, tenantId, csrfToken: 'synthetic-only' })
    if (init?.method === 'POST') { writes.push({ url, init }); return json({ id }) }
    if (url.endsWith('hr/workspace')) return json({ capabilities: can, legalEntities: [{ id: ref, code: 'DEMO', name: 'FICTIONAL company', status: 'Active', hrTimeZone: 'Europe/Istanbul' }],
      vessels: [{ id: vesselId, code: 'DEMO-SHIP', name: 'FICTIONAL ship' }], positions: [], truncated: false,
      leave: { read: false, write: false, approve: false, cancelApprove: false, typeWrite: false, balanceWrite: false, balanceApprove: false,
        calendarRead: false, absenceRead: false, absenceCapture: false, absenceVerify: false }, contracts: { read: false, write: false, verify: false, activate: false, typeWrite: false, transferRead: false, transferWrite: false, transferApprove: false },
      shifts: { templateRead: false, templateWrite: false, templateApprove: false, rosterRead: false, rosterWrite: false, rosterApprove: false,
        attendanceRead: false, attendanceCapture: false, attendanceVerify: false, self: false, accountWrite: false, accountApprove: false }, rules: { read: false, write: false, approve: false } })
    if (url.includes('hr/assignments?') || url.endsWith('hr/assignments')) return json({ items, truncated: false })
    if (url.endsWith(`hr/assignments/${id}`)) return json(row(detail))
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
  history.replaceState(null, '', '/app/crew-assignments')
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })

it('opens on every assignment in scope as a grid; the vessel select narrows it and keeps the vessel in the address (OP-03)', async () => {
  const user = userEvent.setup()
  render(<CrewAssignmentsWorkspace/>)
  const grid = await screen.findByRole('table')
  expect(within(grid).getByText('DEMO-SHIP · FICTIONAL ship')).toBeTruthy()
  expect(fetcher.mock.calls.some(([url]) => String(url).endsWith('/api/v1/hr/assignments'))).toBe(true)
  items = []
  await user.selectOptions(screen.getByLabelText('Vessel', { selector: 'select#hr-vessel' }), vesselId)
  // QA-038: the one empty state of every list.
  expect(await screen.findByText('No records yet.')).toBeTruthy()
  expect(window.location.search).toBe(`?vesselId=${vesselId}`)
})

it('never fills the actual times from an approved plan', async () => {
  history.replaceState(null, '', `/app/crew-assignments/${id}`)
  render(<CrewAssignmentsWorkspace/>)
  const actual = await screen.findByRole('region', { name: 'Actual' })
  expect(within(actual).getAllByText('Not recorded')).toHaveLength(2)
  expect(within(actual).getByText('Not started')).toBeTruthy()
  expect(within(screen.getByRole('region', { name: 'Plan' })).getByText('Approved')).toBeTruthy()
  expect(screen.getByText('Name hidden')).toBeTruthy()
})

it('records a check-in in the entered time zone as a supervisor report', async () => {
  const user = userEvent.setup()
  history.replaceState(null, '', `/app/crew-assignments/${id}`)
  render(<CrewAssignmentsWorkspace/>)
  const form = await screen.findByRole('form', { name: 'Record check-in or check-out', hidden: true })
  await user.selectOptions(within(form).getByLabelText(/^Type/), 'CheckIn')
  fireEvent.change(within(form).getByLabelText(/Time of the event/), { target: { value: '2026-12-01T11:05' } })
  await user.click(within(form).getByRole('button', { name: 'Record check-in or check-out', hidden: true }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(writes[0].url).toContain(`hr/assignments/${id}/actual-events`)
  expect(JSON.parse(String(writes[0].init.body))).toMatchObject({ kind: 'CheckIn', occurredAt: '2026-12-01T08:05:00.000Z', originZoneId: 'Europe/Istanbul', origin: 'SupervisorReported' })
})

it('shows no data and no command without assignment permission', async () => {
  can = { ...all, assignmentRead: false }
  render(<CrewAssignmentsWorkspace/>)
  expect(await screen.findByText('You are not authorized to see this section.')).toBeTruthy()
  expect(screen.queryByLabelText('Vessel')).toBeNull()
  expect(fetcher.mock.calls.some(([url]) => String(url).includes('hr/assignments'))).toBe(false)
})

// UAT5 T18: the approve form follows the server's per-record flag; the planner who holds the right sees why, not a button that fails.
it('offers the approval of a plan only when the server says this person may decide', async () => {
  const planned = { plan: { plannedFrom: '2026-12-01T08:00:00Z', plannedTo: '2026-12-31T08:00:00Z', plannedZoneId: 'Europe/Istanbul', state: 'Planned', plannedAt: '2026-11-20T08:00:00Z', approvedAt: null } }
  detail = { ...planned, canApprove: false }
  history.replaceState(null, '', `/app/crew-assignments/${id}`)
  const { unmount } = render(<CrewAssignmentsWorkspace/>)
  expect(await screen.findByText('Someone other than the person who prepared the record must do this.', { selector: '[data-state="separation"]' })).toBeTruthy()
  expect(screen.queryByRole('form', { name: 'Approve', hidden: true })).toBeNull()
  unmount()
  detail = { ...planned, canApprove: true }
  render(<CrewAssignmentsWorkspace/>)
  expect(await screen.findByRole('form', { name: 'Approve', hidden: true })).toBeTruthy()
  expect(document.querySelector('[data-state="separation"]')).toBeNull()
})
