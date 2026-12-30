import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { formatDay } from '../lib/datetime'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { DailyReportGrid } from './DailyFleet'
import { DailyReportWorkspace } from './DailyReportWorkspace'
import { decodeDailyFleetPage } from './daily-operations-api'

// OP-05 UI: the daily report pages open on the records of every vessel in scope. Synthetic identities and FICTIONAL data only; the mocked
// API proves UI behaviour only (the server rule is DirectoryWorkspaceTests.Daily_report_fleet_list_*).
const shipA = '11111111-1111-4111-8111-111111111111', shipB = '22222222-2222-4222-8222-222222222222'
const rowA = '33333333-3333-4333-8333-333333333333', rowB = '44444444-4444-4444-8444-444444444444'
const actorId = '55555555-5555-4555-8555-555555555555', tenantId = '66666666-6666-4666-8666-666666666666'
const T = '2026-11-20T08:00:00+00:00'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const item = (patch: Record<string, unknown> = {}) => ({ id: rowA, vesselId: shipA, vesselCode: 'FICT-A', vesselName: 'FICTIONAL SHIP A', kind: 'Noon', revision: 1,
  day: { state: 'Known', value: '2026-11-20' }, reviewState: 'PENDING', provenance: 'UserDeclaredUnverified', savedAt: T, cancelled: false, canEdit: true, canCancel: true, ...patch })
const fleet = (canWriteB = false) => [{ id: shipA, code: 'FICT-A', name: 'FICTIONAL SHIP A', kind: 'Ship', status: 'Active', canWrite: true },
  { id: shipB, code: 'FICT-B', name: 'FICTIONAL SHIP B', kind: 'Ship', status: 'Active', canWrite: canWriteB }]
const page = (items: unknown[], patch: Record<string, unknown> = {}) => ({ items, truncated: false, canWrite: true, fleet: fleet(), coverage: [], ...patch })
const twoRows = () => page([item(), item({ id: rowB, vesselId: shipB, vesselCode: 'FICT-B', vesselName: 'FICTIONAL SHIP B', revision: 2, day: { state: 'Unknown', value: null }, reviewState: 'RECORDED_UNASSESSED' })])

const fetcher = vi.fn()
let requests: string[] = []
let body: unknown = twoRows()
beforeEach(async () => {
  await changeAppLanguage('en', false)
  requests = []; body = twoRows(); fetcher.mockReset()
  fetcher.mockImplementation(async (url: string) => {
    requests.push(url)
    if (url.endsWith('auth/session')) return json({ authenticated: true, setupRequired: false, canRead: true, canReadCompanies: false, canCreate: false, canSearch: false, csrfToken: 'synthetic-only', actorId, tenantId, tenantName: 'Synthetic workspace' })
    if (url.endsWith('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    if (url.includes('/fleet')) return json(body)
    return json({}, 403)
  })
  vi.stubGlobal('fetch', fetcher)
  vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true)
})
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals(); window.history.replaceState(null, '', '/') })

it('decodes only the exact fleet page and refuses verified, foreign-kind or extra fields', () => {
  expect(decodeDailyFleetPage(page([item()]), 'Noon').items[0].vesselCode).toBe('FICT-A')
  expect(() => decodeDailyFleetPage({ ...page([item()]), extra: 1 }, 'Noon')).toThrow()
  expect(() => decodeDailyFleetPage(page([item({ reviewState: 'VERIFIED' })]), 'Noon')).toThrow()
  expect(() => decodeDailyFleetPage(page([item({ provenance: 'Verified' })]), 'Noon')).toThrow()
  expect(() => decodeDailyFleetPage(page([item({ ready: true })]), 'Noon')).toThrow()
  expect(() => decodeDailyFleetPage(page([item()]), 'Deck')).toThrow()
  expect(() => decodeDailyFleetPage(page([item()]), 'Noon', shipB)).toThrow()
  expect(() => decodeDailyFleetPage(page([item(), item()]), 'Noon')).toThrow()
  expect(() => decodeDailyFleetPage(page([item({ day: { state: 'Unknown', value: 'x' } })]), 'Noon')).toThrow()
  expect(() => decodeDailyFleetPage(page([], { coverage: ['Other'] }), 'Noon')).toThrow()
})

it('lists the records of every vessel with the vessel column, never as verified, and opens a row on its vessel', async () => {
  const open = vi.fn()
  render(<DailyReportGrid kind="Noon" label="Noon reports" language="en" onOpen={open} onNew={vi.fn()} onEdit={() => {}} onCancel={vi.fn()}/>)
  const grid = (await screen.findByText(formatDay('2026-11-20'))).closest('table')!
  expect(within(grid).getByText('FICT-A · FICTIONAL SHIP A')).toBeTruthy()
  expect(within(grid).getByText('FICT-B · FICTIONAL SHIP B')).toBeTruthy()
  expect(within(grid).getByText('Review recorded (not verification)')).toBeTruthy()
  expect(within(grid).getByText('Unknown')).toBeTruthy()
  expect(requests.some(u => u.endsWith('/api/v1/noon-reports/fleet'))).toBe(true)
  await userEvent.dblClick(within(grid).getByText('FICT-B · FICTIONAL SHIP B'))
  expect(open).toHaveBeenCalledWith(expect.objectContaining({ id: rowB, vesselId: shipB }))
})

it('opens New on the only writable vessel and asks when several are writable', async () => {
  const onNew = vi.fn()
  const { unmount } = render(<DailyReportGrid kind="Noon" label="Noon reports" language="en" onOpen={vi.fn()} onNew={onNew} onEdit={() => {}} onCancel={vi.fn()}/>)
  await screen.findByText(formatDay('2026-11-20'))
  await userEvent.click(screen.getByRole('button', { name: /new/i }))
  expect(onNew).toHaveBeenCalledWith(shipA)
  unmount(); onNew.mockReset(); body = page([item()], { fleet: fleet(true) })
  render(<DailyReportGrid kind="Noon" label="Noon reports" language="en" onOpen={vi.fn()} onNew={onNew} onEdit={() => {}} onCancel={vi.fn()}/>)
  await screen.findByText(formatDay('2026-11-20'))
  await userEvent.click(screen.getByRole('button', { name: /new/i }))
  // QA-007: several writable vessels and none chosen: the new form opens with an empty, required vessel field.
  await userEvent.click(screen.getByRole('button', { name: /vessel/i }))
  await userEvent.click(screen.getByRole('option', { name: 'FICT-B · FICTIONAL SHIP B' }))
  expect(onNew).toHaveBeenCalledWith(shipB)
})

it('shows a retry instead of an empty list when the fleet read fails', async () => {
  fetcher.mockImplementation(async (url: string) => url.includes('/fleet') ? json({ code: 'permission_denied' }, 403) : json({}, 404))
  render(<DailyReportGrid kind="Deck" label="Deck log" language="en" onOpen={vi.fn()} onNew={vi.fn()} onEdit={() => {}} onCancel={vi.fn()}/>)
  await waitFor(() => expect(screen.getByRole('button', { name: /retry|try again/i })).toBeTruthy())
})

it('the engine log page without a vessel opens on the grid and a row opens that vessel\'s record', async () => {
  body = page([item({ kind: 'Engine', day: { state: 'Known', value: '2026-11-19' } })])
  window.history.replaceState(null, '', '/app/engine-daily-log')
  render(<DailyReportWorkspace/>)
  const cell = await screen.findByText(formatDay('2026-11-19'))
  expect(requests.some(u => u.endsWith('/api/v1/engine-daily-logs/fleet'))).toBe(true)
  expect(requests.some(u => u.includes('/api/v1/vessels'))).toBe(false)
  await userEvent.dblClick(cell)
  await waitFor(() => expect(window.location.pathname + window.location.search).toBe(`/app/engine-daily-log/${shipA}?id=${rowA}&list=all`))
})
