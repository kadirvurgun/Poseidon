import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { CommandDashboardWorkspace } from './CommandDashboardWorkspace'
import { commandScopes, type CommandRow } from './command-dashboard-api'

// DESIGN-WAVE3-20261206: the vessel card (GemiKarti), the production home queue (Bugun) and the vessel choice as a fleet list.
// Synthetic values only.
const ship = '11111111-1111-4111-8111-111111111111', tug = '22222222-2222-4222-8222-222222222222', source = '33333333-3333-4333-8333-333333333333', other = '44444444-4444-4444-8444-444444444444'
const at = '2026-12-04T08:00:00Z'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const vessels = [{ id: ship, code: 'FIC-1', name: 'FICTIONAL ship', kind: 'Ship' }, { id: tug, code: 'FIC-2', name: 'FICTIONAL tug', kind: 'Tug' }]
const row = (patch: Partial<CommandRow> = {}): CommandRow => ({ section: 'safety_actions', kind: 'SafetyAction', sourceId: source, vesselId: ship, reference: 'FIC-EV-1', title: 'FICTIONAL action', state: 'OPEN',
  severity: null, dueDate: '2026-12-01', at, reasons: ['OVERDUE'], href: `/app/safety-events?vessel=${ship}&event=${source}`, facts: [], ...patch })
const section = (patch: Record<string, unknown> = {}) => ({ key: 'safety_actions', group: 'ASSURANCE', kind: 'EXCEPTION', state: 'AVAILABLE', reason: null, readVessels: 1, expectedVessels: 1, total: 1, partial: false, rows: [row()], coverage: null, ...patch })
const dashboard = (screenId: keyof typeof commandScopes, patch: Record<string, unknown> = {}) => ({ contractVersion: 'command-dashboard.v1', screenId, scope: commandScopes[screenId], asOf: at, vesselId: ship, vessels: [vessels[0]],
  context: [], openTasks: { value: null, partial: false }, indicators: [], sections: [section()], queue: [], links: [], canSearch: false, ...patch })
let reply: () => Response
beforeEach(async () => {
  await changeAppLanguage('en', false)
  vi.stubGlobal('fetch', vi.fn(async (input: string) => {
    const path = String(input).split('?')[0]
    if (path.endsWith('auth/session')) return json({ authenticated: true, canRead: true, actorId: ship, tenantId: tug, csrfToken: 'synthetic-only' })
    if (path.endsWith('/workspace')) return json({ destinations: [], canSearch: false, canWriteRegulatory: false })
    return path.includes('/command-dashboards/') ? reply() : json({}, 404)
  }))
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })
const open = (path: string, body: unknown) => { reply = () => json(body); history.replaceState(null, '', path); render(<CommandDashboardWorkspace/>) }

it('shows the vessel overview as a vessel card: an unread source is Unknown, recorded profile values are declared and unverified', async () => {
  open(`/app/vessel-dashboard?vessel=${ship}`, dashboard('vessel-dashboard', {
    context: [{ key: 'imo', state: 'RECORDED', value: '9000001' }, { key: 'flag', state: 'NOT_RECORDED', value: null }],
    sections: [section(), section({ key: 'safety_events_open', state: 'NOT_COLLECTED', reason: 'SOURCE_NOT_COLLECTED', readVessels: 0, total: null, rows: [] }),
      section({ key: 'safety_investigations_review', group: 'OPERATIONS', kind: 'TASK', total: 0, rows: [] })] }))
  const card = await screen.findByTestId('vessel-card')
  expect(within(card).getByRole('heading', { level: 2, name: 'FICTIONAL ship' })).toBeVisible()
  const facts = within(card).getByLabelText('Key figures')
  expect(within(facts).getByText('Open safety events').closest('.entity-card-fact')).toHaveAttribute('data-tone', 'unknown')
  expect(within(facts).getByText('Open safety events').closest('.entity-card-fact')).toHaveTextContent('Unknown')
  expect(within(facts).getByText('Open safety actions').closest('.entity-card-fact')).toHaveTextContent('1')
  const info = within(card).getByRole('complementary', { name: 'Vessel information' })
  expect(within(info).getByText('Declared information · unverified')).toHaveAttribute('data-tone', 'unknown')
  expect(info.querySelector('.command-facts [data-state="NOT_RECORDED"]')).not.toBeNull()
  expect(card.querySelector('[data-tone="success"]')).toBeNull()
  // The tabs filter the groups the server returned; "All" keeps every group.
  expect(card.querySelectorAll('[data-group]')).toHaveLength(2)
  await userEvent.setup().click(within(card).getByRole('tab', { name: /Operations/ }))
  expect(card.querySelectorAll('[data-group]')).toHaveLength(1)
  expect(card.querySelector('[data-group="OPERATIONS"]')).not.toBeNull()
})

it('leads the production home with the first queued row and keeps the rest in tabs by list, with no success colour', async () => {
  const first = row(), second = row({ section: 'safety_investigations_review', kind: 'SafetyInvestigation', sourceId: other, reference: 'FIC-INV-2', title: 'FICTIONAL review', state: 'OPEN', reasons: [], dueDate: null,
    href: `/app/safety-events?vessel=${ship}&event=${other}` })
  open(`/app/production-home?vessel=${ship}`, dashboard('production-home', { sections: [section({ kind: 'TASK' }), section({ key: 'safety_investigations_review', kind: 'TASK', rows: [second] })],
    queue: [first, second], openTasks: { value: 2, partial: false } }))
  const queue = await screen.findByTestId('command-queue')
  const hero = within(queue).getByRole('region', { name: 'Nearest due item' })
  expect(within(hero).getByRole('heading', { name: 'FIC-EV-1 · FICTIONAL action' })).toBeVisible()
  expect(hero).toHaveTextContent('Overdue')
  expect(hero.querySelector('[data-tone="success"]')).toBeNull()
  const next = within(queue).getByRole('region', { name: 'Up next' })
  expect(within(next).getAllByRole('tab').map(t => t.textContent)).toEqual(['All1', 'Investigations that wait for a decision1'])
  expect(within(next).getByRole('button', { name: /FIC-INV-2 · FICTIONAL review/ })).toBeVisible()
  expect(within(hero).getByRole('link', { name: 'Open record' })).toHaveAttribute('href', first.href)
})

it('offers the vessels of a vessel screen as a fleet list without a state the server did not give', async () => {
  open('/app/production-home', dashboard('production-home', { vesselId: null, vessels, sections: [] }))
  // QA-009 (UAT 29.12.2026): without a vessel the page is the fleet summary, one row per vessel the server returned, state unknown.
  const summary = await screen.findByTestId('fleet-summary'), fleet = summary.querySelector('table') as HTMLTableElement
  expect(fleet.querySelectorAll('tr[data-row-key]')).toHaveLength(2)
  expect(fleet.textContent).toContain('FIC-1 · FICTIONAL ship')
  expect(fleet.textContent).toContain('FIC-2 · FICTIONAL tug')
  expect(fleet.querySelector('[data-slot="badge"]')).toBeNull()
  expect(fleet.querySelector('[data-tone="success"]')).toBeNull()
})
