import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { rowCommands } from './grid-test-helpers'
import { TugJobGrid, TugVesselGrid } from './TugFleet'
import { TowageWorkspace } from './TowageWorkspace'
import { decodeTugFleetPage } from './tug-api'

// OP-05 UI: the tug pages open on the jobs (or tugs) of every tug in scope. Synthetic identities and FICTIONAL data only; the mocked
// API proves UI behaviour only (the server rule is DirectoryWorkspaceTests.Fleet_tug_job_list_*).
const tugA = '11111111-1111-4111-8111-111111111111', tugB = '22222222-2222-4222-8222-222222222222'
const jobA = '33333333-3333-4333-8333-333333333333', jobB = '44444444-4444-4444-8444-444444444444'
const actorId = '55555555-5555-4555-8555-555555555555', tenantId = '66666666-6666-4666-8666-666666666666'
const T = '2026-11-20T08:00:00+00:00'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const job = (patch: Record<string, unknown> = {}) => ({ id: jobA, vesselId: tugA, vesselCode: 'FICT-TUG-A', vesselName: 'FICTIONAL TUG A', jobNumber: 'RMK-2026-0001', state: 'Submitted',
  priority: 'High', jobType: 'Escort', assistedVessel: 'FICTIONAL MV ONE', requestedStart: T, requestedEnd: null, missingCount: 2, savedAt: T, planState: null, briefingState: 'ISSUED', canEdit: false, canCancel: true, ...patch })
const fleet = (canWriteB = false) => [{ id: tugA, code: 'FICT-TUG-A', name: 'FICTIONAL TUG A', kind: 'Tug', status: 'Active', canWrite: true },
  { id: tugB, code: 'FICT-TUG-B', name: 'FICTIONAL TUG B', kind: 'Tug', status: 'Active', canWrite: canWriteB }]
const page = (items: unknown[], patch: Record<string, unknown> = {}) => ({ items, truncated: false, canWrite: true, fleet: fleet(), coverage: [], ...patch })

const fetcher = vi.fn()
let requests: string[] = []
const twoJobs = () => page([job(), job({ id: jobB, vesselId: tugB, vesselCode: 'FICT-TUG-B', vesselName: 'FICTIONAL TUG B', jobNumber: 'TUG-0002', state: 'Draft', canEdit: true, priority: null, assistedVessel: null, requestedStart: null })])
let body: unknown = twoJobs()
beforeEach(async () => {
  await changeAppLanguage('en', false)
  requests = []; body = twoJobs(); fetcher.mockReset()
  fetcher.mockImplementation(async (url: string) => {
    requests.push(url)
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId, tenantId, csrfToken: 'synthetic-only' })
    if (url.includes('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (url.includes('/api/v1/tug-jobs')) return json(body)
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); window.history.replaceState(null, '', '/') })

it('decodes only the exact fleet page and refuses a row of another tug than the filter', () => {
  expect(decodeTugFleetPage(page([job()])).items[0].jobNumber).toBe('RMK-2026-0001')
  expect(() => decodeTugFleetPage({ ...page([job()]), extra: 1 })).toThrow()
  expect(() => decodeTugFleetPage(page([job({ state: 'Ready' })]))).toThrow()
  expect(() => decodeTugFleetPage(page([job({ readiness: 'Ready' })]))).toThrow()
  expect(() => decodeTugFleetPage(page([job()]), tugB)).toThrow()
  expect(() => decodeTugFleetPage(page([job(), job()]))).toThrow()
  expect(() => decodeTugFleetPage(page([], { fleet: [{ ...fleet()[0], kind: 'Ship' }] }))).toThrow()
})

it('lists the jobs of every tug with the tug column, entered facts and no ready state, and opens a row on its tug', async () => {
  const open = vi.fn()
  render(<TugJobGrid id="tug-jobs" language="en" onOpen={open} onNew={vi.fn()}/>)
  const grid = (await screen.findByText('RMK-2026-0001')).closest('table')!
  expect(within(grid).getByText('FICT-TUG-A · FICTIONAL TUG A')).toBeTruthy()
  expect(within(grid).getByText('FICT-TUG-B · FICTIONAL TUG B')).toBeTruthy()
  expect(within(grid).getByText('FICTIONAL MV ONE')).toBeTruthy()
  expect(within(grid).getAllByText('Not entered').length).toBeGreaterThan(0)
  expect(grid.textContent).not.toMatch(/\bReady\b/)
  expect(requests.some(u => u.endsWith('/api/v1/tug-jobs'))).toBe(true)
  await userEvent.dblClick(within(grid).getByText('TUG-0002'))
  expect(open).toHaveBeenCalledWith(expect.objectContaining({ id: jobB, vesselId: tugB }))
})

it('opens New on the only tug the server allows to write, and asks when several are writable', async () => {
  const onNew = vi.fn()
  const { unmount } = render(<TugJobGrid id="tug-jobs" language="en" onOpen={vi.fn()} onNew={onNew}/>)
  await screen.findByText('RMK-2026-0001')
  await userEvent.click(screen.getByRole('button', { name: /new/i }))
  expect(onNew).toHaveBeenCalledWith(tugA)
  unmount(); onNew.mockReset(); body = page([job()], { fleet: fleet(true) })
  render(<TugJobGrid id="tug-jobs" language="en" onOpen={vi.fn()} onNew={onNew}/>)
  await screen.findByText('RMK-2026-0001')
  await userEvent.click(screen.getByRole('button', { name: /new/i }))
  // QA-007: no vessel to take: the new record form opens with an empty, required vessel field.
  await userEvent.click(within(screen.getByRole('form', { name: 'New record' })).getByRole('button', { name: /^Vessel ?\(required\)/ }))
  await userEvent.click(within(screen.getByRole('dialog')).getByRole('option', { name: 'FICT-TUG-B · FICTIONAL TUG B' }))
  expect(onNew).toHaveBeenCalledWith(tugB)
})

it('lists the tugs for a page whose record is the tug and opens one', async () => {
  body = page([])
  const open = vi.fn()
  render(<TugVesselGrid id="tug-daily-log" language="en" onOpen={open}/>)
  // QA-009: the fleet summary of the tugs; the state of the page stays unknown until a tug is opened.
  await userEvent.dblClick(await screen.findByText('FICT-TUG-B · FICTIONAL TUG B'))
  expect(screen.getByRole('heading', { name: 'Fleet summary' })).toBeTruthy()
  expect(open).toHaveBeenCalledWith(tugB)
})

it('shows a retry instead of an empty list when the fleet read fails', async () => {
  fetcher.mockImplementation(async (url: string) => url.includes('/api/v1/tug-jobs') ? json({ code: 'permission_denied' }, 403) : json({}, 404))
  render(<TugJobGrid id="tug-jobs" language="en" onOpen={vi.fn()}/>)
  await waitFor(() => expect(screen.getByRole('button', { name: /retry|try again/i })).toBeTruthy())
})

it('towage planning without a tug opens on the submitted jobs of every tug and a row opens its plan', async () => {
  body = page([job()])
  window.history.replaceState(null, '', '/app/towage-plan')
  render(<TowageWorkspace/>)
  const cell = await screen.findByText('RMK-2026-0001')
  expect(requests.some(u => u.endsWith('/api/v1/tug-jobs?state=Submitted'))).toBe(true)
  await userEvent.dblClick(cell)
  await waitFor(() => expect(window.location.pathname + window.location.search).toBe(`/app/towage-plan?vessel=${tugA}&job=${jobA}&list=all`))
})

it('shows the state of the plan on the towage plan list, as a word and never as missing when it is not readable', async () => {
  body = page([job({ planState: 'IN_REVIEW' }), job({ id: jobB, jobNumber: 'TUG-0003' })])
  render(<TugJobGrid id="towage-plan" language="en" state="Submitted" show="plan" onOpen={vi.fn()}/>)
  expect(await screen.findByText('In review')).toBeTruthy(); expect(screen.getByRole('columnheader', { name: /Plan state/ })).toBeTruthy()
})

it('keeps the same grid for one tug and offers edit and cancel only where the server allows them', async () => {
  body = page([job({ canCancel: false, state: 'Cancelled' }), job({ id: jobB, jobNumber: 'TUG-0002', state: 'Draft', canEdit: true })], { fleet: fleet().slice(0, 1) })
  const run = vi.fn()
  render(<TugJobGrid id="tug-jobs" language="en" vessel={tugA} onOpen={vi.fn()} extraCommands={[{ key: 'edit', kind: 'edit', hidden: r => !r.canEdit, run },
    { key: 'cancel', kind: 'delete', selection: 'one', label: 'Cancel job', hidden: r => !r.canCancel, run }]}/>)
  await screen.findByText('RMK-2026-0001'); expect(requests.some(u => u.endsWith(`/api/v1/tug-jobs?vesselId=${tugA}`))).toBe(true)
  expect(await rowCommands(document, 'RMK-2026-0001')).toEqual(['View']); expect(await rowCommands(document, 'TUG-0002')).toEqual(['View', 'Edit', 'Cancel job'])
})
