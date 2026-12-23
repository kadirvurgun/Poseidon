import { expect, it, vi, beforeEach, afterEach } from 'vitest'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { changeAppLanguage } from '../i18n'
import { readRecordRoute, readListState, recordHref, recordListHref, writeListState } from './operation-record-route'
import { operationRecordsApi } from './operation-records-api'
import { RecordHead } from './OperationRecordView'
import { ScreenGrid } from './OperationRecordGrids'
import { readDailyLocation, dailyLocationPath } from './daily-location'
import { readDowntimeLocation, downtimeLocationPath } from './downtime-location'
import { readShipOpsLocation, shipOpsLocationPath } from './ship-operation-location'

// UX-OPS-GRID: addresses, contracts and the record grids of the operation pages. Synthetic values only.
const ship = '11111111-1111-4111-8111-111111111111', other = '22222222-2222-4222-8222-222222222222', record = '33333333-3333-4333-8333-333333333333', second = '44444444-4444-4444-8444-444444444444', at = '2026-12-04T08:00:00Z'
const named = { id: record, vesselId: ship, vesselCode: 'FIC-1', vesselName: 'FICTIONAL ship' }
const page = (items: unknown[], patch: Record<string, unknown> = {}) => ({ items, truncated: false, canWrite: true, coverage: [], fleet: [{ id: ship, code: 'FIC-1', name: 'FICTIONAL ship', kind: 'Ship', canWrite: true, status: 'Active' }], ...patch })
const log = (patch: Record<string, unknown> = {}) => ({ ...named, kind: 'CREW_LIST', state: 'DRAFT', version: 1, category: null, occurredAt: at, missingCount: 1, canEdit: true, canWithdraw: true, canRetract: false, savedAt: at, ...patch })
let replies: Record<string, unknown>
beforeEach(async () => {
  await changeAppLanguage('en', false); replies = {}
  vi.stubGlobal('fetch', vi.fn(async (input: string) => { const path = String(input).replace(/^.*\/api\/v1\//, ''); return new Response(JSON.stringify(replies[path] ?? { code: 'resource_not_found' }), { status: path in replies ? 200 : 404, headers: { 'Content-Type': 'application/json' } }) }))
})
afterEach(() => { vi.unstubAllGlobals(); history.replaceState(null, '', '/') })
const read = (screenId: string, query: string) => readRecordRoute(screenId, new URLSearchParams(query))

it('reads only closed record addresses', () => {
  expect(read('voyage-live', '')).toEqual({ record: null, mode: 'view', kind: null, all: false })
  expect(read('voyage-live', `vessel=${ship}&record=${record}&mode=edit&q=abc&f.state=DRAFT&list=all`)).toEqual({ record, mode: 'edit', kind: null, all: true })
  expect(read('environmental-ops', 'kind=GARBAGE')?.kind).toBe('GARBAGE')
  for (const bad of [`record=${record}`, `vessel=${ship}&record=x`, `vessel=${ship}&record=new&mode=edit`, `vessel=${ship}&record=${record}&mode=delete`, `vessel=${ship}&mode=edit`, 'kind=GARBAGE', 'list=all', 'other=1', 'q=a&q=b'])
    expect(read('voyage-live', bad), bad).toBeNull()
  expect(read('operations-workspace', 'q=a')).not.toBeNull(); expect(read('operations-workspace', `vessel=${ship}&record=${record}`)).toBeNull(); expect(read('fleet', 'q=a')).toBeNull()
})

it('leads from a record back to the list it was opened from, with its query', () => {
  const opened = recordHref('/app/voyage-live', '?q=abc&sort=code', ship, record), one = recordHref('/app/voyage-live', `?vessel=${ship}&page=2`, ship, record, 'remove')
  expect(opened).toBe(`/app/voyage-live?q=abc&sort=code&vessel=${ship}&record=${record}&list=all`); expect(recordListHref('/app/voyage-live', opened.split('?')[1])).toBe('/app/voyage-live?q=abc&sort=code')
  expect(one).toContain('mode=remove'); expect(one).not.toContain('list='); expect(recordListHref('/app/voyage-live', one.split('?')[1])).toBe(`/app/voyage-live?page=2&vessel=${ship}`)
  const params = new URLSearchParams(), state = readListState(new URLSearchParams('q=a&id=x&list=all')); writeListState(params, state); expect(params.toString()).toBe('q=a&list=all')
})

it.each([
  ['daily log', `/app/deck-daily-log/${ship}`, (p: string) => readDailyLocation(p), (r: never) => dailyLocationPath(r)],
  ['fuel record', `/app/fuel-bunker-log/${ship}`, (p: string) => readShipOpsLocation(p), (r: never) => shipOpsLocationPath(r)],
  ['downtime', `/app/operational-downtime/${ship}`, (p: string) => readDowntimeLocation(p), (r: never) => downtimeLocationPath(r)]])('opens a %s to read, its form only with edit=1', (_, base, parse, path) => {
  const route = parse(`${base}?id=${record}&edit=1&q=abc&list=all`)
  expect(route).toMatchObject({ vessel: ship, id: record, edit: true, all: true, grid: 'q=abc' }); expect(parse(path(route as never))).toEqual(route); expect(parse(`${base}?id=${record}`).edit).toBeUndefined()
  for (const bad of ['?edit=1', `?id=${record}&edit=2`, '?list=all', `?id=${record}&other=1`]) expect(parse(base + bad).invalid, bad).toBe(true)
})

it('refuses rows of another vessel, unknown fields and contradicting states', async () => {
  const signal = new AbortController().signal
  replies[`ship-records/CREW_LIST/fleet?vesselId=${ship}`] = page([log()]); expect((await operationRecordsApi.shipRecords('CREW_LIST', ship, signal)).items).toHaveLength(1)
  for (const bad of [page([log({ vesselId: other })]), page([log({ verified: true })]), page([log({ savedAt: 'now' })]), { ...page([log()]), extra: 1 }]) { replies[`ship-records/CREW_LIST/fleet?vesselId=${ship}`] = bad; await expect(operationRecordsApi.shipRecords('CREW_LIST', ship, signal)).rejects.toThrow() }
  const decision = { ...named, sequence: 1, decision: 'HOLD', assessedState: 'REVIEW_REQUIRED', windowFrom: '2026-12-04', windowTo: '2026-12-05', reason: 'FICTIONAL reason', duty: 'Master', latest: true, recordedAt: at }
  replies['departure-decisions'] = page([decision]); expect((await operationRecordsApi.departures(null, signal)).items[0].decision).toBe('HOLD')
  // A release is only possible on a ready assessment; a row that says otherwise is not shown.
  replies['departure-decisions'] = page([{ ...decision, decision: 'RELEASE' }]); await expect(operationRecordsApi.departures(null, signal)).rejects.toThrow()
  const arrival = { ...named, code: 'FIC-V1', state: 'PLANNED', phase: 'UNDERWAY', toPort: null, plannedArrivalAt: null, assessmentState: null, assessmentCurrent: false, assessedAt: null, decision: null, decisionCurrent: false, decidedAt: null, canAssess: true }
  replies['arrival-assessments'] = page([arrival]); expect((await operationRecordsApi.arrivals(null, signal)).items).toHaveLength(1)
  replies['arrival-assessments'] = page([{ ...arrival, assessmentCurrent: true }]); await expect(operationRecordsApi.arrivals(null, signal)).rejects.toThrow()
})

it('offers edit and withdrawal of a book line only where the server allows them, and opens the record on its ship', async () => {
  const go = vi.fn(); replies['ship-records/GARBAGE/fleet'] = page([log({ kind: 'GARBAGE', category: 'INCINERATION' }), log({ id: second, kind: 'GARBAGE', category: 'ACCIDENTAL_DISCHARGE', state: 'VERIFIED', canEdit: false, canWithdraw: false })])
  history.replaceState(null, '', '/app/environmental-ops?kind=GARBAGE')
  render(<ScreenGrid screen="environmental-ops" kind="GARBAGE" path="/app/environmental-ops" vessel={null} language="en" go={go}/>)
  await screen.findAllByText('FIC-1 · FICTIONAL ship'); const rows = [...document.querySelectorAll('tbody tr')] as HTMLElement[], of = (text: string) => rows.find(r => r.textContent?.includes(text))!
  const verified = rows.find(r => r.querySelector('[data-status=VERIFIED]'))!, draft = rows.find(r => r.querySelector('[data-status=DRAFT]'))!
  expect(rows).toHaveLength(2); expect(of('FIC-1')).toBeTruthy()
  fireEvent.click(within(verified).getByRole('button', { name: /^Actions for/ })); expect([...verified.querySelectorAll('[role=menuitem], .pattern-menu__item')].map(x => x.textContent)).toEqual(['View'])
  fireEvent.click(within(draft).getByRole('button', { name: /^Actions for/ })); expect([...draft.querySelectorAll('.pattern-menu__item')].map(x => x.textContent)).toEqual(['View', 'Edit', 'Withdraw the draft'])
  fireEvent.click([...draft.querySelectorAll('.pattern-menu__item')][1]); expect(go).toHaveBeenCalledWith(`/app/environmental-ops?vessel=${ship}&record=${record}&mode=edit&kind=GARBAGE&list=all`)
  expect(document.querySelectorAll('[data-kind]')).not.toHaveLength(0); await waitFor(() => expect(document.querySelector('[data-record-grid]')).not.toBeNull())
})

it('gives the title row only the actions it was given', () => {
  const go = vi.fn(), edit = vi.fn(), { rerender } = render(<RecordHead language="en" nav={{ back: '/app/list?q=a', go }} title="FIC-V1" edit={edit}/>)
  fireEvent.click(screen.getByRole('button', { name: 'Edit' })); expect(edit).toHaveBeenCalled(); fireEvent.click(screen.getByRole('link', { name: /Back to list/ })); expect(go).toHaveBeenCalledWith('/app/list?q=a')
  rerender(<RecordHead language="en" nav={{ back: '/app/list', go }} title="FIC-V1" edit={null}/>); expect(screen.queryByRole('button')).toBeNull()
})
