import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { TodayWorkspace } from './TodayWorkspace'
import { changeAppLanguage } from '../i18n'

// DESIGN-WAVE3-20261206 (Bugun.dc.html): the hero is the first item the server returned and "Up next" holds the rest by
// priority. Synthetic values only.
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

it('leads with the first returned item, keeps the rest in priority tabs and opens items through their own links', async () => {
  vi.stubGlobal('fetch', vi.fn(async () => response(page([plan, draft]))))
  const user = userEvent.setup(), navigate = vi.fn()
  render(<TodayWorkspace id={vesselId} language="en" offline={false} onNavigate={navigate}/>)
  const board = await screen.findByTestId('today-board')
  const hero = within(board).getByRole('region', { name: 'Priority item' })
  expect(within(hero).getByRole('heading', { name: 'Maintenance plan' })).toBeVisible()
  expect(hero).toHaveTextContent('Review required')
  expect(hero.querySelector('[data-tone="success"]')).toBeNull()
  await user.click(within(hero).getByRole('link', { name: /Review maintenance plan/i }))
  expect(navigate).toHaveBeenCalledWith(plan.href)
  const queue = within(board).getByRole('region', { name: 'Up next' })
  // The queue opens on the first tab that holds an item; an empty tab says it is not "no work".
  expect(within(queue).getByRole('tab', { name: /Advisory/ })).toHaveAttribute('aria-selected', 'true')
  await user.click(within(queue).getByRole('link', { name: /Regulatory draft/ }))
  expect(navigate).toHaveBeenLastCalledWith(draft.href)
  await user.click(within(queue).getByRole('tab', { name: /Planning attention/ }))
  expect(within(queue).getByRole('tabpanel')).toHaveTextContent('No records in this tab')
  // The detailed cards with their reasons stay below the board.
  expect(screen.getByRole('heading', { name: 'All items and their reasons' })).toBeVisible()
  expect(screen.getAllByRole('button', { name: 'Why?' })).toHaveLength(2)
})

it('shows no hero and no queue when the server returned no item', async () => {
  vi.stubGlobal('fetch', vi.fn(async () => response(page([]))))
  render(<TodayWorkspace id={vesselId} language="en" offline={false} onNavigate={vi.fn()}/>)
  expect(await screen.findByText(/No returned items/)).toBeVisible()
  expect(screen.queryByTestId('today-board')).toBeNull()
})
