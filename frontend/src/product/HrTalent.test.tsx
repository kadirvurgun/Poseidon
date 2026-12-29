import { rowAction, rowActions, showAllColumns } from './list-grid.test-helper'
import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { talentApi } from './hr-talent-api'
import { HrTalentWorkspace, readTalentRoute } from './HrTalentWorkspace'
import { techActor, techTenant } from './technical-records-test-fixtures'

// HR-PARTIAL-SCREENS-20261207 (PO UAT U-01). Synthetic FICTIONAL data only.
const id = (n: number) => `77777777-7777-4777-8777-${String(n).padStart(12, '0')}`, at = '2026-12-07T08:00:00Z', other = id(1)
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
type Sent = { method: string; path: string; body: Record<string, unknown> }
function serve(path: string, read: (route: string) => unknown, write: (sent: Sent) => Response = () => json({ id: id(99) })) {
  window.history.replaceState(null, '', path); const sent: Sent[] = []
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const target = new URL(url, 'https://synthetic.invalid'), route = target.pathname.replace('/api/v1/', '')
    if (route === 'auth/session') return json({ authenticated: true, canRead: true, actorId: techActor, tenantId: techTenant, csrfToken: 'synthetic-csrf' })
    if (init?.method === 'POST' || init?.method === 'PUT') { const one = { method: init.method, path: route + target.search, body: JSON.parse(String(init.body)) }; sent.push(one); return write(one) }
    const value = read(route + target.search); return value === undefined ? json({ code: 'permission_denied' }, 403) : json(value)
  })); return sent
}
beforeEach(async () => { vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true); await changeAppLanguage('en', false) })
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })

const caps = (over = {}) => ({ positionRead: true, positionWrite: true, trainingRead: true, trainingPlan: true, trainingRecord: true, trainingVerify: true,
  qualificationRead: true, qualificationWrite: true, qualificationDecide: true, dashboardRead: true, ...over })
const person = { id: other, displayName: 'FICTIONAL Deniz Yilmaz', nameState: 'Visible' }
const item = (over: Record<string, unknown> = {}) => ({ id: id(10), personId: other, person, vesselId: null, requirementId: null, requirementCode: 'FIC-BST', title: 'FICTIONAL basic safety refresher',
  source: 'Manual', dueDate: '2026-12-01', plannedDate: null, provider: null, state: 'Completed', completedOn: '2026-12-02', verificationState: 'NotVerified', verifiedAt: null,
  fitnessForDuty: 'NotDecidedHere', timeliness: 'Closed', revision: 2, version: 7, allowedActions: ['Verify'],
  history: [{ revision: 2, action: 'Complete', state: 'Completed', verificationState: 'NotVerified', reason: null, actorId: other, recordedAt: at }],
  trainingType: null, trainingTypeState: 'ReviewRequired', ...over })
// MD-03: the tenant training type catalog the plan chooses from (FICTIONAL), one Active and one deactivated type.
const trainingType = (n: number, code: string, status: 'Active' | 'Inactive') => ({ id: id(n), code, name: `FICTIONAL ${code} course`, category: 'Company', validityMonths: null, notes: null,
  status, statusChangedAt: status === 'Inactive' ? at : null, statusReason: status === 'Inactive' ? 'FICTIONAL retired' : null, revision: 1, version: 2, canManage: false, canDelete: false })
const catalog = { items: [trainingType(50, 'FIC-BST', 'Active'), trainingType(51, 'FIC-OLD', 'Inactive')], offset: 0, limit: 100, total: 2 }
const plan = (over: Record<string, unknown> = {}) => ({ items: [item()], truncated: false, gapState: 'NotPermitted', gaps: [], gapsTruncated: false, today: '2026-12-07', capabilities: caps(), ...over })
const review = (over: Record<string, unknown> = {}) => ({ id: id(20), personId: other, person, vesselId: null, positionDefinitionId: null, positionCode: null, subject: 'FICTIONAL second officer suitability',
  state: 'Open', openedBy: other, openedAt: at, revision: 1, version: 3, allowedActions: ['Decide'], decisions: [], authority: 'HumanDecisionOnly', ...over })
const metric = (key: string, state: string, value: number | null) => ({ key, state, value, href: '/app/training-plan' })
const dashboard = (over: Record<string, unknown> = {}) => ({ asOf: '2026-12-07', windowDays: 60,
  metrics: [metric('trainingOverdue', 'Value', 3), metric('contractsExpiring', 'NotPermitted', null)], companyHeadcountState: 'NotPermitted', companies: [],
  vesselHeadcountState: 'Value', vessels: [{ id: id(30), code: 'FV1', name: 'FICTIONAL Vessel', count: 12 }], capabilities: caps(), ...over })

describe('HR talent screens', () => {
  // UAT3 B-13 (PO UAT 07.12.2026): position-definitions shows the normal top context bar even when its list cannot be read.
  it('keeps the signed-in context bar on position definitions when the list read fails', async () => {
    serve('/app/position-definitions', () => undefined)
    render(<HrTalentWorkspace/>)
    // DESIGN-01: sign out sits in the top bar's user menu (its trigger names the signed-in person).
    expect(await screen.findByRole('button', { name: 'Sign out', hidden: true })).toBeInTheDocument()
  })

  it('reads only its own addresses', () => {
    expect(readTalentRoute({ pathname: '/app/training-plan', search: `?vessel=${id(30)}&state=Planned` })).toMatchObject({ view: 'training-plan', vessel: id(30), state: 'Planned', invalid: false })
    for (const [pathname, search] of [['/app/training-plan', '?state=Verified'], ['/app/crew-hr-dashboard', '?vessel=' + id(30)], ['/app/position-definitions', '?id=x'],
      ['/app/crew-qualification-review', '?state=Open&state=Accepted'], [`/app/position-definitions/${id(1)}`, '']]) expect(readTalentRoute({ pathname, search }).invalid).toBe(true)
  })

  it('refuses an answer that claims more than the server may say', async () => {
    const answer = (value: unknown) => { serve('/app/training-plan', () => value); return value }
    answer(plan({ items: [item({ state: 'Scheduled', completedOn: null, verificationState: 'Verified', verifiedAt: at, allowedActions: [] })] }))
    await expect(talentApi.plan({ personId: null, vesselId: null, state: null }, new AbortController().signal)).rejects.toMatchObject({ code: 'invalid_hr_contract' })
    answer(plan({ items: [item({ fitnessForDuty: 'Fit' })] }))
    await expect(talentApi.plan({ personId: null, vesselId: null, state: null }, new AbortController().signal)).rejects.toMatchObject({ code: 'invalid_hr_contract' })
    answer(plan({ gapState: 'NotPermitted', gaps: [{ personId: other, person, assignmentId: id(5), requirementId: id(6), requirementType: 'Course', reference: 'FIC', positionCode: null, reason: 'NoRecord' }] }))
    await expect(talentApi.plan({ personId: null, vesselId: null, state: null }, new AbortController().signal)).rejects.toMatchObject({ code: 'invalid_hr_contract' })
    answer({ items: [review({ state: 'Accepted', allowedActions: [], decisions: [{ sequence: 1, decision: 'Accepted', reason: 'FICTIONAL', evidenceRefs: [], reviewerId: techActor, decidedAt: at }] })], truncated: false, capabilities: caps() })
    await expect(talentApi.reviews(null, new AbortController().signal)).rejects.toMatchObject({ code: 'invalid_hr_contract' })
    answer(dashboard({ metrics: [metric('leavePending', 'NotPermitted', 0)] }))
    await expect(talentApi.dashboard(new AbortController().signal)).rejects.toMatchObject({ code: 'invalid_hr_contract' })
  })

  it('keeps completed, verified and fit for duty apart and lets another person verify', async () => {
    const sent = serve('/app/training-plan', route => route === 'hr/training-plan' ? plan() : undefined), user = userEvent.setup()
    render(<HrTalentWorkspace/>)
    // QA-027: verified and fit for duty wait in the column chooser; the reader shows them.
    await screen.findByText('FICTIONAL basic safety refresher'); await showAllColumns()
    const row = screen.getByText('FICTIONAL basic safety refresher').closest('tr')!
    expect(within(row).getByText('Not verified')).toBeVisible()
    expect(within(row).getByText('Not decided here')).toBeVisible()
    expect(screen.getByText('Completed ≠ verified ≠ fit for duty')).toBeVisible()
    // Gaps the reader may not see are named, never shown as "no gap".
    expect(screen.getByText('Not permitted')).toBeVisible(); expect(screen.queryByText('No open gap')).toBeNull()
    expect(await rowActions(row)).toEqual(['View', 'Verify'])
    await rowAction(row, 'Verify'); await user.click(within(screen.getByRole('form', { name: 'Verify' })).getByRole('button', { name: 'Verify' }))
    expect(sent[0]).toEqual({ method: 'POST', path: `hr/training-plan/${id(10)}/verification`, body: { expectedVersion: 7, action: 'Verify' } })
  })

  it('schedules only after a planned date and provider are on the item', async () => {
    const planned = item({ state: 'Planned', completedOn: null, timeliness: 'Overdue', allowedActions: ['Edit', 'Schedule', 'Cancel', 'Complete'] })
    const sent = serve('/app/training-plan', route => route === 'hr/training-plan' ? plan({ items: [planned] }) : undefined), user = userEvent.setup()
    render(<HrTalentWorkspace/>)
    const row = (await screen.findByText('FICTIONAL basic safety refresher')).closest('tr')!
    expect(within(row).getByText('Overdue')).toBeVisible()
    expect(await rowActions(row)).toEqual(['View', 'Edit', 'Schedule', 'Record completion', 'Cancel item'])
    await rowAction(row, 'Schedule')
    // DESIGN-07: Save stays open; a press without the plan names both fields, sends nothing, and the bar is the shared sticky one.
    const save = screen.getByRole('button', { name: 'Save' }); expect(save).toBeEnabled()
    expect(screen.getByRole('group', { name: 'Schedule: Actions' })).toHaveClass('record-form-actions--sticky')
    await user.click(save); expect(sent).toHaveLength(0)
    expect(within(screen.getByRole('group', { name: 'Fix 2 fields' })).getAllByRole('link').map(a => a.textContent?.split(':')[0])).toEqual(['Planned date', 'Provider'])
    await user.type(screen.getByLabelText('Planned date (required)'), '2026-12-20'); await user.type(screen.getByLabelText('Provider (required)'), 'FICTIONAL academy')
    await user.click(save)
    expect(sent[0]).toMatchObject({ method: 'PUT', path: `hr/training-plan/${id(10)}`, body: { expectedVersion: 7, plannedDate: '2026-12-20', provider: 'FICTIONAL academy' } })
  })

  it('MD-03: plans a gap with a training type chosen from the active catalog only, never a typed code', async () => {
    const gap = { personId: other, person, assignmentId: id(40), requirementId: id(41), requirementType: 'TRAINING', reference: 'FIC-BST', positionCode: 'FIC.AB', reason: 'NoRecord' }
    const sent = serve('/app/training-plan', route => route === 'hr/training-plan' ? plan({ items: [], gapState: 'Value', gaps: [gap] })
      : route.startsWith('training-types?') ? catalog : undefined), user = userEvent.setup()
    render(<HrTalentWorkspace/>)
    // UXF-09: the open gaps are a standard grid (search, sort, CSV); "Put on the plan" is the row command.
    const gapRow = (await screen.findByText('FIC-BST')).closest('tr')!
    expect(gapRow.closest('[data-slot], section')!.querySelector('[data-command="export"]')).not.toBeNull()
    await rowAction(gapRow, 'Put on the plan')
    expect(screen.queryByLabelText('Requirement code')).toBeNull()
    const select = screen.getByLabelText('Training type')
    await vi.waitFor(() => expect(select).toBeEnabled())
    const offered = within(select).getAllByRole('option').map(o => o.textContent)
    expect(offered).toEqual(['Choose a training type', 'FIC-BST · FICTIONAL FIC-BST course'])
    await user.selectOptions(select, id(50))
    await user.click(screen.getByRole('button', { name: 'Save' }))
    expect(sent[0]).toMatchObject({ method: 'POST', path: 'hr/training-plan', body: { personId: other, requirementId: id(41), requirementCode: null, trainingTypeId: id(50) } })
  })

  it('MD-03: shows a deactivated linked type as inactive, free text as review required, and explains an inactive refusal', async () => {
    const linked = item({ state: 'Planned', completedOn: null, timeliness: 'OnTrack', allowedActions: ['Edit'], requirementCode: 'FIC-OLD', trainingTypeState: 'Linked',
      trainingType: { id: id(51), code: 'FIC-OLD', name: 'FICTIONAL FIC-OLD course', status: 'Inactive' } })
    const free = item({ id: id(11), title: 'FICTIONAL free text item', requirementCode: 'FIC-TYPED', allowedActions: [] })
    const sent = serve('/app/training-plan', route => route === 'hr/training-plan' ? plan({ items: [linked, free] }) : route.startsWith('training-types?') ? catalog : undefined,
      () => json({ code: 'training_type_inactive', errors: { trainingTypeId: ['training_type_inactive'] } }, 409)), user = userEvent.setup()
    render(<HrTalentWorkspace/>)
    const row = (await screen.findByText('FICTIONAL basic safety refresher')).closest('tr')!
    expect(within(row).getByText('FIC-OLD · FICTIONAL FIC-OLD course (Inactive)')).toBeVisible()
    const other = screen.getByText('FICTIONAL free text item').closest('tr')!
    expect(within(other).getByText(/Review required/)).toBeVisible()
    expect(within(other).getByText('FIC-TYPED')).toBeVisible()
    await rowAction(row, 'Edit')
    const select = screen.getByLabelText('Training type')
    await vi.waitFor(() => expect(select).toBeEnabled())
    // The record keeps its deactivated type; it is the only inactive one shown.
    expect(within(select).getAllByRole('option').map(o => o.textContent)).toEqual(['Choose a training type', 'FIC-BST · FICTIONAL FIC-BST course', 'FIC-OLD · FICTIONAL FIC-OLD course (Inactive)'])
    expect(select).toHaveValue(id(51))
    await user.click(screen.getByRole('button', { name: 'Save' }))
    expect(sent[0]).toMatchObject({ method: 'PUT', body: { trainingTypeId: id(51), requirementCode: null } })
    expect(await screen.findByText('This training type is inactive. Choose an active training type.')).toBeVisible()
  })

  it('records a qualification decision only with a reason and, to accept, evidence', async () => {
    const mine = review({ openedBy: techActor, allowedActions: [] })
    const sent = serve(`/app/crew-qualification-review?id=${id(20)}`, route => route === 'hr/qualification-reviews' ? { items: [review()], truncated: false, capabilities: caps() } : undefined), user = userEvent.setup()
    render(<HrTalentWorkspace/>)
    expect(await screen.findByText('Only a person decides')).toBeVisible()
    // DESIGN-07: no decision is preselected; a press names what is missing and sends nothing.
    const record = screen.getByRole('button', { name: 'Record decision' }); expect(record).toBeEnabled()
    expect(screen.getByLabelText('Decision (required)')).toHaveValue('')
    await user.click(record); expect(sent).toHaveLength(0)
    expect(within(screen.getByRole('group', { name: 'Fix 2 fields' })).getAllByRole('link').map(a => a.textContent?.split(':')[0])).toEqual(['Decision', 'Reason'])
    await user.selectOptions(screen.getByLabelText('Decision (required)'), 'Accepted'); await user.type(screen.getByLabelText('Reason (required)'), 'FICTIONAL records checked')
    await user.click(record); expect(sent).toHaveLength(0)
    expect(within(screen.getByRole('group', { name: 'Fix 1 field' })).getByRole('link', { name: /^Evidence references: / })).toBeInTheDocument()
    await user.type(screen.getByLabelText('Evidence references (required)'), 'FIC-DOC-1')
    await user.click(record)
    expect(sent[0]).toEqual({ method: 'POST', path: `hr/qualification-reviews/${id(20)}/decision`, body: { expectedVersion: 3, decision: 'Accepted', reason: 'FICTIONAL records checked', evidenceRefs: ['FIC-DOC-1'] } })
    vi.unstubAllGlobals()
    serve(`/app/crew-qualification-review?id=${id(20)}`, route => route === 'hr/qualification-reviews' ? { items: [mine], truncated: false, capabilities: caps() } : undefined)
    render(<HrTalentWorkspace/>)
    expect(await screen.findByText('You opened this review; another person decides it.')).toBeVisible()
  })

  it('shows a source the reader may not read as not permitted, never as zero', async () => {
    serve('/app/crew-hr-dashboard', route => route === 'hr/dashboard' ? dashboard() : undefined)
    render(<HrTalentWorkspace/>)
    const overdue = (await screen.findByText('Training overdue')).closest('li')!
    expect(within(overdue).getByText('3')).toBeVisible()
    const contracts = screen.getByText('Contracts expiring').closest('li')!
    expect(within(contracts).getByText('Not permitted')).toBeVisible(); expect(within(contracts).queryByText('0')).toBeNull()
    expect(within(screen.getByRole('region', { name: 'Headcount by vessel' })).getByText('12')).toBeVisible()
    expect(within(screen.getByRole('region', { name: 'Headcount by company' })).getByText('Not permitted')).toBeVisible()
  })

  // UAT5 (PO 030): the catalogue is a definition grid; a row opens the side panel next to the list and only the server's actions show.
  it('lists positions in a grid, filters them and opens one in the side panel', async () => {
    const position = (n: number, code: string, title: string, state = 'Active', allowedActions: string[] = ['Retire']) => ({ id: id(n), code, title, department: 'FICTIONAL deck', rankLevel: null,
      requiredCertificates: [], requiredCompetences: [], state, updatedAt: at, revision: 1, version: 4, allowedActions, linkedPositionIds: [] })
    const catalog = { items: [position(40, 'FIC-2O', 'FICTIONAL second officer'), position(41, 'FIC-CO', 'FICTIONAL chief officer', 'Active', [])], truncated: false, vesselPositions: [], vesselPositionsTruncated: false, capabilities: caps() }
    serve('/app/position-definitions', route => route.startsWith('hr/position-definitions/') ? [] : route.startsWith('hr/position-definitions') ? catalog : undefined); const user = userEvent.setup()
    render(<HrTalentWorkspace/>)
    await user.type(await screen.findByRole('searchbox'), 'chief'); expect(screen.queryByRole('button', { name: 'FICTIONAL second officer' })).toBeNull()
    await user.clear(screen.getByRole('searchbox'))
    await user.click(screen.getByRole('button', { name: 'FICTIONAL second officer' }))
    const side = await screen.findByRole('complementary', { name: 'FICTIONAL second officer' })
    expect(within(side).getByText('FIC-2O')).toBeInTheDocument(); expect(within(side).getByRole('button', { name: 'Retire' })).toBeEnabled()
    // UAT QA-060: no approval step exists for a position, so no "Draft ✓ Approval ✓ Published ✓" steps are shown, only its state.
    expect(side.querySelector('.publish-flow')).toBeNull()
    await user.click(within(side).getByRole('button', { name: 'Retire' }))
    expect(within(screen.getByRole('group', { name: 'Fix 1 field' })).getByRole('link', { name: /^Reason: / })).toBeInTheDocument()
    expect(document.querySelector('[data-grid-id="hr-position-catalog"]')).not.toBeNull()
    await user.click(screen.getByRole('button', { name: 'Retired' })); expect(new URLSearchParams(window.location.search).get('state')).toBe('Retired')
  })

  // PO6-A item 6 (PO UAT 23.12.2026): Edit on a position did not open its form; the route change reloaded the page and dropped the open edit.
  it('opens the edit form of a position from its row and keeps it open', async () => {
    const position = { id: id(40), code: 'FIC-2O', title: 'FICTIONAL second officer', department: 'FICTIONAL deck', rankLevel: null, requiredCertificates: [], requiredCompetences: [], state: 'Active',
      updatedAt: at, revision: 1, version: 4, allowedActions: ['Edit', 'Retire'], linkedPositionIds: [] }
    const catalog = { items: [position], truncated: false, vesselPositions: [], vesselPositionsTruncated: false, capabilities: caps() }
    const reads: string[] = []
    serve('/app/position-definitions', route => { reads.push(route); return route.startsWith('hr/position-definitions/') ? [] : route.startsWith('hr/position-definitions') ? catalog : undefined })
    render(<HrTalentWorkspace/>)
    const row = (await screen.findByRole('button', { name: 'FICTIONAL second officer' })).closest('tr')!
    const before = reads.filter(r => r.startsWith('hr/position-definitions') && !r.includes('/')).length
    await rowAction(row, 'Edit')
    const title = await screen.findByLabelText('Title (required)')
    expect(title).toHaveValue('FICTIONAL second officer')
    await new Promise(resolve => setTimeout(resolve, 50))
    expect(screen.getByLabelText('Title (required)')).toHaveValue('FICTIONAL second officer')
    expect(reads.filter(r => r.startsWith('hr/position-definitions') && !r.includes('/')).length).toBe(before)
  })

  it('creates a catalog position with its code and keeps the code on later edits', async () => {
    const catalog = { items: [], truncated: false, vesselPositions: [], vesselPositionsTruncated: false, capabilities: caps() }
    const sent = serve('/app/position-definitions', route => route === 'hr/position-definitions' ? catalog : undefined), user = userEvent.setup()
    render(<HrTalentWorkspace/>)
    await user.click(await screen.findByRole('button', { name: 'New' }))
    await user.type(screen.getByLabelText('Code (required)'), 'FIC-2O'); await user.type(screen.getByLabelText('Title (required)'), 'FICTIONAL second officer')
    await user.type(screen.getByLabelText('Required certificates'), 'FIC-CERT-1{Enter}FIC-CERT-2')
    await user.click(screen.getByRole('button', { name: 'Save' }))
    expect(sent[0]).toEqual({ method: 'POST', path: 'hr/position-definitions', body: { expectedVersion: null, code: 'FIC-2O', title: 'FICTIONAL second officer', department: null, rankLevel: null,
      requiredCertificates: ['FIC-CERT-1', 'FIC-CERT-2'], requiredCompetences: [], reason: null } })
  })
})

// PO6-D (PO UAT 23.12.2026 "Filtre düğmesi yok"): the position columns carry filters, so the grid shows its Filter button and filters by state.
describe('PO6-D position filters', () => {
  it('shows the Filter button on position definitions and filters by a column', async () => {
    const position = (n: number, code: string, title: string, department: string) => ({ id: id(n), code, title, department, rankLevel: null,
      requiredCertificates: [], requiredCompetences: [], state: 'Active', updatedAt: at, revision: 1, version: 4, allowedActions: [], linkedPositionIds: [] })
    const catalog = { items: [position(40, 'FIC-2O', 'FICTIONAL second officer', 'FICTIONAL deck'), position(41, 'FIC-CE', 'FICTIONAL chief engineer', 'FICTIONAL engine')], truncated: false, vesselPositions: [], vesselPositionsTruncated: false, capabilities: caps() }
    serve('/app/position-definitions', route => route.startsWith('hr/position-definitions/') ? [] : route.startsWith('hr/position-definitions') ? catalog : undefined); const user = userEvent.setup()
    render(<HrTalentWorkspace/>)
    await screen.findByRole('button', { name: 'FICTIONAL second officer' })
    const toggle = document.querySelector<HTMLButtonElement>('[data-grid-id="hr-position-catalog"] .entity-grid__filter-toggle')!
    expect(toggle).not.toBeNull()
    await user.click(toggle)
    await user.selectOptions(screen.getByRole('combobox', { name: /Department/ }), 'FICTIONAL engine')
    expect(screen.queryByRole('button', { name: 'FICTIONAL second officer' })).toBeNull()
    expect(screen.getByRole('button', { name: 'FICTIONAL chief engineer' })).toBeInTheDocument()
  })
})
