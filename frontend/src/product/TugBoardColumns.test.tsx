import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { expect, it, vi } from 'vitest'
import { TugBoardView } from './TugBoardView'
import { emptyTugInputs, type TugBoard } from './tug-api'
import { changeAppLanguage } from '../i18n'

vi.mock('./TugOwningEvidence', () => ({ TugOwningEvidence: () => <section aria-label="Current evidence detail">Synthetic UI projection</section> }))
const vessel = '11111111-1111-1111-1111-111111111111', id = '22222222-2222-2222-2222-222222222222'
const row: TugBoard['items'][number] = { request: { id, vesselId: vessel, jobNumber: 'FICTIONAL-JOB-01', revision: 2, version: 1,
  inputs: { ...emptyTugInputs(), assistedVessel: 'FICTIONAL Assisted Vessel', requiredBollardPull: '45.01', requestedStart: '2026-11-02T23:30:00-03:00', priority: 'High' },
  provenance: 'SyntheticUnverified', savedAt: '2026-11-02T12:00:00Z', missing: ['requested_end'], replayed: false, sourceVersion: 'synthetic-source', state: 'Draft' },
  windowState: 'EndNotSupplied', plannedTimeSource: 'RequestedWindowOnly;NoApprovedPlan', assignedTugs: [], assignmentCoverage: 'UnavailableControlledAssignmentAdapter',
  availableBollardPull: null, readiness: 'Unknown', conflict: 'Unknown', declaredComparisons: [], comparisonCoverage: 'VisiblePageEnteredDataOnly;NoBufferOrOperationalAssessment', blockingReasons: ['AssignmentCoverageUnavailable'], nextAction: 'CompleteDraft', detailHref: `/app/tug-job-detail/${id}?vessel=${vessel}` }
const defaults = { board: { items: [row], hasMore: true }, priorities: ['Normal', 'High', 'Critical'], filter: { q: 'FICTIONAL', priority: 'High', offset: 25 }, language: 'en' as const, offline: false, onFilter: vi.fn(), onNavigate: vi.fn(), onRefresh: vi.fn() }

// DESIGN-WAVE3-20261206 (IsPanosu.dc.html): the same page of jobs as columns by job state; no drag and drop and no state
// change on the board — each card opens the job page with its own commands.
it('switches between list and board, groups jobs by state and opens a job only through its own page', async () => {
  await changeAppLanguage('en', false)
  const user = userEvent.setup(), onNavigate = vi.fn()
  const submitted = { ...row, request: { ...row.request, id: '33333333-3333-3333-3333-333333333333', jobNumber: 'FICTIONAL-JOB-02', state: 'Submitted' as const }, readiness: 'Blocked' as const,
    detailHref: `/app/tug-job-detail/33333333-3333-3333-3333-333333333333?vessel=${vessel}` }
  render(<TugBoardView {...defaults} board={{ items: [row, submitted], hasMore: false }} onNavigate={onNavigate} />)
  const toggle = screen.getByRole('group', { name: 'View' })
  expect(within(toggle).getByRole('button', { name: 'List' })).toHaveAttribute('aria-pressed', 'true')
  expect(screen.getByRole('article', { name: 'FICTIONAL-JOB-01' })).toBeVisible()
  await user.click(within(toggle).getByRole('button', { name: 'Board' }))
  expect(screen.queryByRole('article', { name: 'FICTIONAL-JOB-01' })).toBeNull()
  const board = screen.getByRole('group', { name: 'Board' })
  expect(board).toHaveAccessibleDescription(/only through the commands on the job's own page/)
  const columns = within(board).getAllByRole('region')
  expect(columns.map(c => c.querySelector('h3')?.textContent)).toEqual(['Draft1', 'Submitted1', 'Cancelled0', 'Closed0'])
  expect(within(columns[2]).getByText('No jobs in this column')).toBeVisible()
  expect(within(columns[1]).getByText('Blocked')).toBeVisible()
  expect(board.querySelector('[draggable="true"]')).toBeNull()
  expect(within(board).queryByRole('button', { name: /submit|cancel/i })).toBeNull()
  within(columns[0]).getByRole('link', { name: 'FICTIONAL-JOB-01' }).focus()
  await user.keyboard('{ArrowRight}')
  expect(within(columns[1]).getByRole('link', { name: 'FICTIONAL-JOB-02' })).toHaveFocus()
  await user.keyboard('{Enter}')
  expect(onNavigate).toHaveBeenCalledWith(submitted.detailHref)
})
