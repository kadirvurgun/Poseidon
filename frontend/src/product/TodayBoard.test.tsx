import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { TodayWorkspace } from './TodayWorkspace'
import { changeAppLanguage } from '../i18n'

// DESIGN-02 (Main.dc.html): "My work" is one dense table of the returned items in server order, each row opening its own
// link; the detailed cards with their reasons stay below. Synthetic values only.
const vesselId = '10000000-0000-0000-0000-000000000001', planId = '20000000-0000-0000-0000-000000000001', now = '2026-11-02T00:00:00Z'
const vessel = { id: vesselId, companyId: '30000000-0000-0000-0000-000000000001', code: 'SYNTHETIC', name: 'FICTIONAL tug', kind: 'Tug', status: 'Active', version: 1, canEdit: true }
const plan = { key: `maintenance-plan:${planId}`, priority: 'Review', source: 'MaintenancePlan', reason: 'MaintenanceReviewRequired', owner: null, nextAction: 'ReviewMaintenancePlan',
  href: `/app/maintenance-plan/${vesselId}?id=${planId}`, sourceRef: { owner: 'PMS', kind: 'MaintenancePlan', id: planId, revision: 2, savedAt: now } }
const draft = { key: 'regulatory-draft', priority: 'Advisory', source: 'RegulatoryDraft', reason: 'DraftUnverified', owner: null, nextAction: 'ReviewDraft',
  href: `/app/fleet/${vesselId}/profile`, sourceRef: { owner: 'REGULATORY', kind: 'RegulatoryDraft', id: vesselId, revision: 1, savedAt: now } }
const page = (items: unknown[]) => ({ vessel, readAt: now, coverage: ['RegulatoryDraft', 'OperationalTasks', 'SafetyDecisions', 'Permits', 'EvidenceVerification', 'TechnicalMaintenance', 'TugPlanning']
  .map((source, i) => ({ source, status: i === 0 || i === 5 ? 'Available' : 'Unavailable' })), cards: { items, offset: 0, limit: 25, hasMore: false }, viewState: 'Partial' })
const response = (body: unknown) => new Response(JSON.stringify(body), { status: 200, headers: { 'Content-Type': 'application/json' } })
beforeEach(async () => { await changeAppLanguage('en', false) })
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks() })

it('lists the returned items in server order as table rows and opens each item through its own link', async () => {
  vi.stubGlobal('fetch', vi.fn(async () => response(page([plan, draft]))))
  const user = userEvent.setup(), navigate = vi.fn()
  render(<TodayWorkspace id={vesselId} language="en" offline={false} onNavigate={navigate}/>)
  const board = await screen.findByTestId('today-board')
  expect(board).toHaveAccessibleName('My work')
  expect(within(board).getAllByRole('columnheader').map(h => h.textContent)).toEqual(['Record', 'Reason', 'Next step', 'Priority'])
  const rows = within(board).getAllByRole('row').slice(1)
  expect(rows).toHaveLength(2)
  expect(rows[0]).toHaveTextContent('Maintenance plan')
  expect(rows[0]).toHaveTextContent('Review required')
  expect(rows[1]).toHaveTextContent('Regulatory draft')
  // No returned item is ever shown with a success ("ready") tone.
  expect(board.querySelector('[data-tone="success"]')).toBeNull()
  await user.click(within(rows[0]).getByRole('link', { name: /Review maintenance plan/i }))
  expect(navigate).toHaveBeenCalledWith(plan.href)
  await user.click(within(rows[1]).getByRole('link'))
  expect(navigate).toHaveBeenLastCalledWith(draft.href)
  // The detailed cards with their reasons stay below the board.
  expect(screen.getByRole('heading', { name: 'All items and their reasons' })).toBeVisible()
  expect(screen.getAllByRole('button', { name: 'Why?' })).toHaveLength(2)
})

it('shows no work table when the server returned no item', async () => {
  vi.stubGlobal('fetch', vi.fn(async () => response(page([]))))
  render(<TodayWorkspace id={vesselId} language="en" offline={false} onNavigate={vi.fn()}/>)
  expect(await screen.findByText(/No returned items/)).toBeVisible()
  expect(screen.queryByTestId('today-board')).toBeNull()
})
