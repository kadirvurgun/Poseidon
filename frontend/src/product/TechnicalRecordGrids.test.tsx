import { cleanup, render, screen, within } from '@testing-library/react'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { WorkOrderGrid } from './TechnicalRecordGrids'
import { technicalFleetApi, type WorkOrderRow } from './technical-records-fleet-api'
import { planColumns } from './TechnicalAssetGrids'
import { copyOf, gridColumns } from './technical-screens-view'
import { criticalityName, technicalValue, triggerName } from './technical-words'

const vessel = '30000000-0000-4000-8000-000000000001', known = (value: string) => ({ state: 'Known' as const, value })
const row = (n: number, patch: Partial<WorkOrderRow>): WorkOrderRow => ({ id: `10000000-0000-4000-8000-00000000000${n}`, vesselId: vessel, vesselCode: 'FIC-1', vesselName: 'FICTIONAL ship', version: 1, number: known('FIC-WO-' + n), description: known('High'), type: known('PLANNED'),
  priority: known('P1'), dueDate: known('2026-12-21'), state: 'DRAFT', savedAt: '2026-12-10T08:00:00Z', cancelled: false, canEdit: false, canCancel: false, ...patch } as WorkOrderRow)
beforeEach(() => { localStorage.setItem('poseidon.locale', 'tr') })
afterEach(() => { cleanup(); vi.restoreAllMocks(); localStorage.clear(); window.history.replaceState(null, '', '/') })

it('shows the closed values and the day of a work order in Turkish and a typed text as it was written', async () => {
  vi.spyOn(technicalFleetApi, 'workOrders').mockResolvedValue({ items: [row(1, {}), row(2, { type: known('INSPECTION'), dueDate: { state: 'Missing', value: null } })], truncated: false, canWrite: true, coverage: [],
    fleet: [{ id: vessel, code: 'FIC-1', name: 'FICTIONAL ship', kind: 'Ship', status: 'Active', canWrite: true }] } as Awaited<ReturnType<typeof technicalFleetApi.workOrders>>)
  // QA-027: the type waits in the column chooser by default; the reader has shown it (kept for the tab).
  sessionStorage.setItem('poseidon.grid.columns.work-orders', JSON.stringify({ type: true }))
  render(<WorkOrderGrid vessel={null} label="İş emirleri" language="tr" canNew={false} open={vi.fn()}/>)
  const grid = (await screen.findByText('FIC-WO-1')).closest('table')!
  expect(within(grid).getByText('Planlı')).toBeTruthy(); expect(within(grid).getByText('Muayene')).toBeTruthy(); expect(within(grid).getAllByText('High')).toHaveLength(2)
  expect(within(grid).getByText('21.12.2026')).toHaveAttribute('datetime', '2026-12-21'); expect(grid.textContent).not.toMatch(/PLANNED|INSPECTION|2026-12-21/)
})

it('names the trigger and the criticality of a plan; an older typed value stays as written, and sorting keeps the stored day', () => {
  const plan = { id: 'p', vesselId: vessel, triggerType: 'Meter', nextDueDate: '2026-12-21', nextDueMeter: '500', planType: 'FICTIONAL typed', assetCriticality: 'CRITICAL', dueState: 'Due' } as unknown as Parameters<NonNullable<ReturnType<typeof planColumns>[number][2]>['value']>[0]
  const x = copyOf('tr'), columns = gridColumns(planColumns(x), x), trigger = columns.find(c => c.header === x.trigger)!, due = columns.find(c => c.header === x.s.nextDue)!
  expect(trigger.cell!(plan)).toBe(triggerName('Meter', 'tr')); expect(trigger.cell!(plan)).not.toBe('Meter'); expect(due.value!(plan)).toBe('2026-12-21')
  cleanup(); render(<>{due.cell!(plan)}</>); expect(document.body).toHaveTextContent('21.12.2026 · 500')
  expect([criticalityName('Critical', 'tr'), criticalityName('FICTIONAL class A', 'tr'), technicalValue('commissionDate', '2026-01-05', 'tr'), technicalValue('name', null, 'tr')]).toEqual(['Kritik', 'FICTIONAL class A', '05.01.2026', null])
})
