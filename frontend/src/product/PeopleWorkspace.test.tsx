import { gridRow, rowAction, rowActions } from './list-grid.test-helper'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { PeopleWorkspace } from './PeopleWorkspace'
import { changeAppLanguage } from '../i18n'
import { standardBar } from '../test/form-action-bar'

// SCREENS-HR people-workspace. Fictional people and companies only.
const actorId = '44444444-4444-4444-8444-444444444444', tenantId = '55555555-5555-4555-8555-555555555555'
const personId = '11111111-1111-4111-8111-111111111111', companyId = '22222222-2222-4222-8222-222222222222', departmentId = '33333333-3333-4333-8333-333333333333'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const all = { legalEntityRead: true, legalEntityWrite: true, personRead: true, personWrite: true, personVerify: true, identityWrite: true, employmentRead: true, employmentWrite: true,
  employmentApprove: true, organizationRead: true, organizationWrite: true, organizationApprove: true, assignmentRead: true, assignmentWrite: true, assignmentApprove: true, actualRecord: true, credentialRead: false }
const none = Object.fromEntries(Object.keys(all).map(k => [k, false])) as typeof all
const item = (patch: object = {}) => ({ id: personId, displayName: 'FICTIONAL Person', nameState: 'Visible', personType: 'Shore', masterState: 'Draft', employments: [], currentPlans: [], ...patch })
const person = (patch: object = {}) => ({ id: personId, personType: 'Shore', masterState: 'Draft', revision: 1, version: 7, canEdit: true, canVerify: true, displayName: 'FICTIONAL Person',
  nameState: 'Visible', crewRecords: [], ...patch })
const department = { id: departmentId, legalEntityId: companyId, code: 'SYN-OPS', name: 'FICTIONAL Operations', parentId: null, state: 'Draft', effectiveFrom: null, effectiveTo: null, approvedAt: null,
  revision: 1, version: 3, canApprove: false, stateChanges: null }
const fetcher = vi.fn()
let can = all, items: unknown[] = [item()], detail = person(), status = 200, reply: () => Response | Promise<Response> = () => json({ id: personId })
let writes: { url: string; init: RequestInit }[] = []
const key = (i: number) => new Headers(writes[i].init.headers).get('Idempotency-Key')
const body = (i: number) => JSON.parse(String(writes[i].init.body)) as Record<string, unknown>
const reads = (part: string) => fetcher.mock.calls.filter(([url]) => String(url).includes(part))
beforeEach(async () => {
  await changeAppLanguage('en', false)
  Object.defineProperty(navigator, 'onLine', { value: true, configurable: true })
  can = all; items = [item()]; detail = person(); status = 200; reply = () => json({ id: personId }); writes = []
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId, tenantId, csrfToken: 'synthetic-only' })
    if (init?.method === 'POST' || init?.method === 'PUT') { writes.push({ url, init }); return reply() }
    if (url.endsWith('hr/workspace')) return status === 200 ? json({ capabilities: can, legalEntities: [{ id: companyId, code: 'DEMO', name: 'FICTIONAL company', status: 'Draft', hrTimeZone: null }],
      vessels: [], positions: [], truncated: false,
      leave: { read: false, write: false, approve: false, cancelApprove: false, typeWrite: false, balanceWrite: false, balanceApprove: false,
        calendarRead: false, absenceRead: false, absenceCapture: false, absenceVerify: false }, contracts: { read: false, write: false, verify: false, activate: false, typeWrite: false, transferRead: false, transferWrite: false, transferApprove: false },
      shifts: { templateRead: false, templateWrite: false, templateApprove: false, rosterRead: false, rosterWrite: false, rosterApprove: false,
        attendanceRead: false, attendanceCapture: false, attendanceVerify: false, self: false, accountWrite: false, accountApprove: false }, rules: { read: false, write: false, approve: false } }) : json({ code: 'permission_denied' }, status)
    if (url.includes('hr/people?')) return json({ items, offset: 0, hasMore: false, windowTruncated: false, searchAvailable: true })
    if (url.endsWith(`hr/people/${personId}`)) return json(detail)
    if (url.includes('hr/departments?')) return json({ items: [department], truncated: false })
    if (/hr\/(?:employments|assignments)\?|field-revisions$/.test(url)) return json({ items: [], truncated: false })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
  history.replaceState(null, '', '/app/people-workspace')
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })

it('shows only a forbidden message without HR permission', async () => {
  status = 403
  render(<PeopleWorkspace/>)
  expect(await screen.findByText('You are not authorized to see this section.')).toBeTruthy()
  expect(reads('hr/people')).toHaveLength(0)
})

it('lists people, marks hidden data and keeps the search text out of the address', async () => {
  items = [item(), item({ id: departmentId, displayName: null, nameState: 'Restricted', employments: null, currentPlans: null })]
  const user = userEvent.setup()
  render(<PeopleWorkspace/>)
  expect(await screen.findByText('FICTIONAL Person')).toBeTruthy()
  expect(screen.getByText('Name hidden')).toBeTruthy()
  expect(screen.getByText('Not visible with your permissions.')).toBeTruthy()
  await user.type(screen.getByRole('searchbox'), 'fictional')
  await waitFor(() => expect(reads('hr/people?q=fictional&offset=0')).toHaveLength(1))
  expect(window.location.href).not.toContain('fictional')
})

it('opens the record from the row menu: Edit with its form open, no delete and no edit without the right', async () => {
  const { unmount } = render(<PeopleWorkspace/>)
  expect(await rowActions(await gridRow('FICTIONAL Person'))).toEqual(['View', 'Edit'])
  expect(screen.getByRole('button', { name: 'Add person' })).toBeEnabled()
  await rowAction(await gridRow('FICTIONAL Person'), 'Edit')
  expect(await screen.findByRole('form', { name: 'Correct person type' })).toBeVisible(); await waitFor(() => expect(window.location.hash).toBe(''))
  expect(screen.getByRole('form', { name: 'Verify person record', hidden: true })).not.toBeVisible()
  unmount(); can = { ...none, personRead: true }; history.replaceState(null, '', '/app/people-workspace'); render(<PeopleWorkspace/>)
  expect(await rowActions(await gridRow('FICTIONAL Person'))).toEqual(['View']); expect(screen.queryByRole('button', { name: 'Add person' })).toBeNull()
})

it('lists companies and opens the deactivation step only for an active one', async () => {
  history.replaceState(null, '', '/app/people-workspace/organization'); render(<PeopleWorkspace/>)
  expect(await rowActions(await gridRow('FICTIONAL company'))).toEqual(['View', 'Edit', 'Activate company'])
})

it('does not request sections the reader may not see', async () => {
  can = { ...none, personRead: true }; detail = person({ canEdit: false, canVerify: false, crewRecords: null })
  history.replaceState(null, '', `/app/people-workspace/${personId}`)
  render(<PeopleWorkspace/>)
  expect(await screen.findByRole('article', { name: 'Person card' })).toBeTruthy()
  expect(screen.getAllByText('Not visible with your permissions.')).toHaveLength(3)
  expect(reads('hr/employments')).toHaveLength(0)
  expect(reads('hr/assignments')).toHaveLength(0)
  expect(screen.queryByText('Verify person record')).toBeNull()
})

it('retries an uncertain verification with the same key and shows a separation-of-duties refusal', async () => {
  const user = userEvent.setup()
  history.replaceState(null, '', `/app/people-workspace/${personId}`)
  render(<PeopleWorkspace/>)
  const form = await screen.findByRole('form', { name: 'Verify person record', hidden: true })
  await user.type(within(form).getByLabelText(/Reason/), 'Checked against the source')
  reply = () => Promise.reject(new TypeError('network'))
  await user.click(within(form).getByRole('button', { name: 'Verify person record', hidden: true }))
  const alert = await screen.findByText(/The outcome is unknown/)
  reply = () => json({ code: 'separation_of_duties' }, 403)
  await user.click(within(alert.parentElement!).getByRole('button', { name: 'Try again' }))
  await waitFor(() => expect(writes).toHaveLength(2))
  expect(key(1)).toBe(key(0))
  expect(body(0)).toEqual({ expectedVersion: 7, targetState: 'Verified', reason: 'Checked against the source' })
  expect(new Headers(writes[0].init.headers).get('X-CSRF-TOKEN')).toBe('synthetic-only')
  await waitFor(() => expect(document.querySelector('[data-code="separation_of_duties"]')).toBeTruthy())
})

it('offers no name field without identity authority and refuses an incomplete person form locally', async () => {
  can = { ...all, identityWrite: false }
  const user = userEvent.setup()
  history.replaceState(null, '', '/app/people-workspace/new')
  render(<PeopleWorkspace/>)
  const form = await screen.findByRole('form', { name: 'Add person' })
  expect(within(form).queryByLabelText(/^Name/)).toBeNull()
  await user.click(within(form).getByRole('button', { name: 'Save draft' }))
  expect(writes).toHaveLength(0)
  await user.selectOptions(within(form).getByLabelText(/Person type/), 'Shore')
  await user.selectOptions(within(form).getByLabelText(/^Source \(required\)/), 'UserDeclared')
  await user.click(within(form).getByRole('button', { name: 'Save draft' }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(body(0)).toEqual({ personType: 'Shore', displayName: null, sourceKind: 'UserDeclared', sourceRef: null })
  await waitFor(() => expect(window.location.pathname).toBe(`/app/people-workspace/${personId}`))
})

it('shows departments without company details when only the organization may be read', async () => {
  can = { ...none, organizationRead: true }
  history.replaceState(null, '', `/app/people-workspace/organization/${companyId}`)
  render(<PeopleWorkspace/>)
  expect(await screen.findByText('FICTIONAL Operations')).toBeTruthy()
  expect(screen.getAllByText('Not visible with your permissions.')).toHaveLength(2) // company details and the people of each department
  expect(reads('hr/placements')).toHaveLength(0)
  expect(reads('hr/legal-entities')).toHaveLength(0)
  expect(screen.queryByText('Approve')).toBeNull()
})

// PO6-D (PO UAT 23.12.2026 "Sıralama yok"): the people columns sort the page in view (names are encrypted on the server).
it('PO6-D: offers sortable people columns and sorts the page in view', async () => {
  items = [item({ displayName: 'FICTIONAL Zeynep' }), item({ id: departmentId, displayName: 'FICTIONAL Ahmet' })]
  const user = userEvent.setup()
  render(<PeopleWorkspace/>)
  await screen.findByText('FICTIONAL Zeynep')
  const sorts = [...document.querySelectorAll<HTMLButtonElement>('.entity-grid__sort')]
  expect(sorts.length).toBeGreaterThanOrEqual(4)
  const reads = fetcher.mock.calls.filter(([url]) => String(url).includes('hr/people?')).length
  await user.click(sorts[0])
  await waitFor(() => expect([...document.querySelectorAll('tr[data-row-key]')].map(r => r.getAttribute('data-row-key'))).toEqual([departmentId, personId]))
  expect(fetcher.mock.calls.filter(([url]) => String(url).includes('hr/people?')).length).toBe(reads)
})

it('PO6-D: ends the inline forms of the person card with Cancel · Save fixed to the bottom; Cancel drops the change and closes the form', async () => {
  const user = userEvent.setup()
  history.replaceState(null, '', `/app/people-workspace/${personId}`)
  render(<PeopleWorkspace/>)
  const select = await waitFor(() => { const e = document.getElementById('hr-type-personType'); if (!e) throw new Error('hr-type'); return e as HTMLSelectElement })
  const form = select.closest('form')!, box = form.closest('details')!
  const shown = standardBar(form); expect(shown.order).toEqual(['Cancel', 'Save']); expect(shown.inForm).toBe(true)
  const employment = document.getElementById('hr-employment-employeeNo')!.closest('form')!
  expect(standardBar(employment).order).toEqual(['Cancel', 'Save'])
  box.open = true
  await user.selectOptions(select, 'Seafarer')
  await user.click(within(shown.bar).getByRole('button', { name: 'Cancel', hidden: true }))
  expect(select.value).toBe('Shore'); expect(box.open).toBe(false); expect(writes).toHaveLength(0)
})
