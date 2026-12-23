import { render, screen, waitFor, within } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { ApiError } from './api'

// UAT5 (PO 020): "Yayın bekleyen" / "Son değişiklikler" from the existing parameter-change and company-rule reads. Synthetic data only.
const reads = vi.hoisted(() => ({ changes: vi.fn(), inventory: vi.fn(), rules: vi.fn() }))
vi.mock('./parameter-api', async original => ({ ...await original<typeof import('./parameter-api')>(), parameterApi: { changes: reads.changes, inventory: reads.inventory } }))
vi.mock('./company-rule-api', async original => ({ ...await original<typeof import('./company-rule-api')>(), companyRuleApi: { list: reads.rules } }))
const { SettingsPublication, recentChanges, waitingRules } = await import('./SettingsPublication')

const me = '00000000-0000-4000-8000-000000000001', other = '00000000-0000-4000-8000-000000000002'
const rev = (id: string, author: string, state: string, decidedAt: string | null = null, sequence = 1) => ({ id, sequence, authorId: author, state,
  decision: decidedAt ? { id: id + 'd', outcome: 'APPROVED', deciderId: other, decidedAt, selectedFrom: null, reason: 'synthetic decision' } : null })
const change = (id: string, key: string, pending: unknown, current: unknown = null) => ({ id, key, scopeKind: 'TENANT', scopeId: id, applicability: {}, revision: 1, version: 1, scopeLabel: null, pending, current, scheduled: [] })
const page = (items: unknown[], hasMore = false) => ({ items, offset: 0, limit: 50, hasMore, asOf: '2026-12-07T10:00:00Z' })
const rule = (id: string, state: string, actorId: string, canApprove: boolean, approvedAt: string | null = null, missing: string[] = []) =>
  ({ id, kind: 'MOC_IMPACT_METHOD', revision: 4, version: 1, state, content: { title: 'Synthetic rule ' + id }, missing, actorId, savedAt: '2026-12-01T10:00:00Z', approvedAt, canApprove })

beforeEach(async () => {
  await changeAppLanguage('en', false); reads.changes.mockReset(); reads.inventory.mockReset(); reads.rules.mockReset()
  reads.changes.mockImplementation(async (q: { state?: string }) => q.state === 'PENDING'
    ? page([change('c1', 'ptw.gas_retest_minutes', rev('r1', me, 'IN_REVIEW')), change('c2', 'safety.near_miss_hours', rev('r2', other, 'IN_REVIEW'))])
    : page([change('c3', 'crew.rest_hours', null, rev('r3', other, 'APPROVED', '2026-12-04T17:05:00Z', 3))]))
  reads.inventory.mockResolvedValue({ canApprove: false })
  reads.rules.mockResolvedValue({ items: [rule('a', 'DRAFT', other, true), rule('b', 'DRAFT', other, false), rule('c', 'APPROVED', other, false, '2026-12-05T11:42:00Z')], people: [], roles: [], canDraft: true, canApprove: true })
})

describe('SettingsPublication', () => {
  it('lists only drafts the caller prepared or may decide, and the latest publications first', async () => {
    render(<SettingsPublication actorId={me} language="en" onNavigate={vi.fn()} canOpenAudit/>)
    const waiting = await screen.findByTestId('settings-waiting')
    await waitFor(() => expect(within(waiting).getAllByRole('listitem').filter(li => li.hasAttribute('data-waiting-kind'))).toHaveLength(2))
    expect(waiting).toHaveTextContent('You prepared · awaiting approval')
    expect(waiting).toHaveTextContent('Synthetic rule a'); expect(waiting).toHaveTextContent('Your decision')
    // Another person's pending parameter without the approval right, and a draft rule nobody here may decide, are not listed.
    expect(waiting).not.toHaveTextContent('Near miss hours'); expect(waiting).not.toHaveTextContent('Synthetic rule b')
    const recent = screen.getByTestId('settings-recent'), rows = within(recent).getAllByRole('listitem')
    expect(rows[0]).toHaveTextContent('Synthetic rule c'); expect(rows[1]).toHaveTextContent('Rest hours')
    expect(within(recent).getByRole('link', { name: /audit trail/ })).toHaveAttribute('href', '/app/audit')
  })

  it('shows a failed source as UNKNOWN and a refused one as not readable, never as an empty list', async () => {
    reads.changes.mockRejectedValue(new ApiError(503, 'unavailable')); reads.rules.mockRejectedValue(new ApiError(403, 'permission_denied'))
    render(<SettingsPublication actorId={me} language="en" onNavigate={vi.fn()} canOpenAudit={false}/>)
    const waiting = await screen.findByTestId('settings-waiting')
    await waitFor(() => expect(waiting.querySelector('[data-source-state="UNKNOWN"]')).not.toBeNull())
    expect(waiting).toHaveTextContent('Parameter could not be read: state UNKNOWN')
    expect(waiting.querySelector('[data-source-state="ACCESS_REQUIRED"]')).toHaveTextContent('You may not read Company rule')
    expect(waiting).not.toHaveTextContent('Nothing is waiting for you')
    expect(screen.getByTestId('settings-recent')).not.toHaveTextContent('No publication is recorded')
  })
})

describe('publication helpers', () => {
  it('marks the caller’s own incomplete draft and keeps the approval right to the server flag', () => {
    const rules = { items: [rule('x', 'DRAFT', me, false, null, ['title'])], people: [], roles: [], canDraft: true, canApprove: false }
    expect(waitingRules(rules as never, me, k => k).map(w => w.status)).toEqual(['draftIncomplete'])
    expect(recentChanges(null, null, k => k)).toEqual([])
  })
})
