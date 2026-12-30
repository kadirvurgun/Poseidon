import { render, screen, waitFor, within } from '@testing-library/react'
import { gridRow, rowAction, rowActions } from './list-grid.test-helper'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { DefectLifecyclePanel } from './DefectLifecyclePanel'
import { PmsCommandCenterWorkspace, readPmsRoute } from './PmsCommandCenterWorkspace'
import { ServiceReportWorkspace, readServiceRoute } from './ServiceReportWorkspace'
import { centerFixture, lifecycleFixture, serviceFixture, techActor, techDefect, techReport, techTenant, techVessel } from './technical-records-test-fixtures'

const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status })
type Handler = (path: string, init?: RequestInit) => Response | undefined
function transport(handler: Handler) {
  const fetch = vi.fn(async (url: string, init?: RequestInit) => {
    const path = new URL(url, 'https://synthetic.invalid').pathname
    if (path === '/api/v1/auth/session') return json({ authenticated: true, canRead: true, actorId: techActor, tenantId: techTenant, csrfToken: 'synthetic-tech-csrf' })
    return handler(path, init) ?? json({ code: 'permission_denied' }, 403)
  })
  vi.stubGlobal('fetch', fetch)
  return fetch
}
beforeEach(async () => { vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true); await changeAppLanguage('en', false) })
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })

describe('DEV-055 defect lifecycle panel', () => {
  it('shows blocking alerts and closure blockers and records an assessment with CSRF and an idempotency key', async () => {
    const fetch = transport((path, init) => path.endsWith('/lifecycle') ? json(lifecycleFixture())
      : path.endsWith('/lifecycle/assess') && init?.method === 'POST' ? json(lifecycleFixture({ revision: 3 })) : undefined)
    render(<DefectLifecyclePanel vessel={techVessel} defect={techDefect} defectRevision={1} csrf="synthetic-tech-csrf" language="en"/>)
    const panel = await screen.findByTestId('defect-lifecycle')
    expect(within(panel).getByRole('alert')).toHaveTextContent('Critical defect without an active safeguard')
    expect(panel).toHaveTextContent('Critical defect has no recorded safeguard')
    expect(panel).not.toHaveTextContent('CRITICAL_SAFEGUARD_NOT_RECORDED')
    expect(within(panel).queryByRole('button', { name: 'Close and return to service' })).toBeNull()
    const user = userEvent.setup()
    await user.click(within(panel).getByRole('button', { name: 'Record assessment' }))
    const form = within(panel).getByRole('form', { name: 'Assessment' })
    const record = within(form).getByRole('button', { name: 'Record' })
    expect(form.querySelector('.field-error')).toBeNull(); await user.click(record)
    expect(within(form).getByRole('combobox', { name: 'Criticality' })).toHaveAttribute('aria-invalid', 'true')
    expect(fetch.mock.calls.some(([, init]) => init?.method === 'POST')).toBe(false)
    await user.selectOptions(within(form).getByRole('combobox', { name: 'Criticality' }), 'Critical')
    await user.type(within(form).getByRole('textbox', { name: /Statement/ }), 'FICTIONAL re-assessed after inspection')
    await user.click(record)
    const call = fetch.mock.calls.find(([url, init]) => String(url).includes('/lifecycle/assess') && init?.method === 'POST')!
    const headers = call[1]!.headers as Record<string, string>
    expect(headers['X-CSRF-TOKEN']).toBe('synthetic-tech-csrf'); expect(headers['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
    expect(JSON.parse(String(call[1]!.body))).toMatchObject({ expectedRevision: 2, criticality: 'Critical' })
  })
  it('holds every step while the defect record above has unsaved edits', async () => {
    transport(path => path.endsWith('/lifecycle') ? json(lifecycleFixture()) : undefined)
    render(<DefectLifecyclePanel vessel={techVessel} defect={techDefect} defectRevision={1} csrf="x" language="en" unsaved/>)
    const step = await screen.findByRole('button', { name: 'Record assessment' }); expect(step).toHaveAttribute('aria-disabled', 'true'); expect(step).toHaveAccessibleDescription('Save the draft first')
    await userEvent.setup().click(step); expect(screen.queryByRole('form', { name: 'Assessment' })).toBeNull()
  })
  it('shows a closed lifecycle as a recorded human decision, not an editable state', async () => {
    const closer = '00000000-0000-4000-8000-0000000055f9'
    transport(path => path.endsWith('/lifecycle') ? json(lifecycleFixture({ stage: 'CLOSED', closedBy: closer, closedAt: '2026-11-20T10:00:00Z', alerts: [], closeBlockers: [],
      records: [...lifecycleFixture().records, { id: '00000000-0000-4000-8000-000000005509', sequence: 9, kind: 'CLOSE', stageAfter: 'CLOSED', defectRevision: 1, criticality: null,
        measureKind: null, temporary: false, expiresAt: null, measureId: null, outcome: 'RETURNED_TO_SERVICE', text: 'FICTIONAL returned', actorId: closer, recordedAt: '2026-11-20T10:00:00Z' }],
      can: { start: false, assess: false, safeguard: false, lift: false, action: false, verify: false, effectiveness: false, close: false } })) : undefined)
    render(<DefectLifecyclePanel vessel={techVessel} defect={techDefect} defectRevision={1} csrf="x" language="en"/>)
    const panel = await screen.findByTestId('defect-lifecycle')
    expect(panel).toHaveTextContent('Closed (recorded human decision)')
    expect(within(panel).queryAllByRole('button')).toHaveLength(0)
  })
  it('T34: names the current stage in the heading and confirms a recorded step with a success toast', async () => {
    transport((path, init) => path.endsWith('/lifecycle') ? json(lifecycleFixture())
      : path.endsWith('/lifecycle/assess') && init?.method === 'POST' ? json(lifecycleFixture({ revision: 3 })) : undefined)
    render(<DefectLifecyclePanel vessel={techVessel} defect={techDefect} defectRevision={1} csrf="x" language="en"/>)
    const panel = await screen.findByTestId('defect-lifecycle')
    expect(within(panel).getByRole('heading', { level: 2 })).toHaveTextContent(/Stage: /)
    const user = userEvent.setup()
    await user.click(within(panel).getByRole('button', { name: 'Record assessment' }))
    const form = within(panel).getByRole('form', { name: 'Assessment' })
    await user.selectOptions(within(form).getByRole('combobox', { name: 'Criticality' }), 'Critical')
    await user.type(within(form).getByRole('textbox', { name: /Statement/ }), 'FICTIONAL re-assessed after inspection')
    await user.click(within(form).getByRole('button', { name: 'Record' }))
    expect(await screen.findByRole('status')).toHaveTextContent('Saved: Assessment')
  })
  it('T34: asks for an explicit confirmation before the irreversible close is sent', async () => {
    const fetch = transport((path, init) => path.endsWith('/lifecycle') ? json(lifecycleFixture({ stage: 'EFFECTIVENESS', alerts: [], closeBlockers: [],
      can: { start: false, assess: false, safeguard: false, lift: false, action: false, verify: false, effectiveness: false, close: true } }))
      : path.endsWith('/lifecycle/close') && init?.method === 'POST' ? json(lifecycleFixture({ stage: 'CLOSED', closedBy: techActor, closedAt: '2026-11-20T10:00:00Z', alerts: [], closeBlockers: [], revision: 3,
        records: [...lifecycleFixture().records, { id: '00000000-0000-4000-8000-000000005509', sequence: 9, kind: 'CLOSE', stageAfter: 'CLOSED', defectRevision: 1, criticality: null,
          measureKind: null, temporary: false, expiresAt: null, measureId: null, outcome: 'RETURNED_TO_SERVICE', text: 'FICTIONAL repaired and tested on load', actorId: techActor, recordedAt: '2026-11-20T10:00:00Z' }],
        can: { start: false, assess: false, safeguard: false, lift: false, action: false, verify: false, effectiveness: false, close: false } })) : undefined)
    render(<DefectLifecyclePanel vessel={techVessel} defect={techDefect} defectRevision={1} csrf="x" language="en"/>)
    const panel = await screen.findByTestId('defect-lifecycle'), user = userEvent.setup()
    await user.click(within(panel).getByRole('button', { name: 'Close and return to service' }))
    const form = within(panel).getByRole('form')
    await user.type(within(form).getByRole('textbox', { name: /Statement/ }), 'FICTIONAL repaired and tested on load')
    await user.click(within(form).getByRole('button', { name: 'Record' }))
    const posted = () => fetch.mock.calls.filter(([url, init]) => String(url).includes('/lifecycle/close') && init?.method === 'POST')
    const dialog = within(panel).getByRole('alertdialog')
    expect(dialog).toHaveTextContent('Closing cannot be undone'); expect(posted()).toHaveLength(0)
    await user.click(within(dialog).getByRole('button', { name: 'Yes, close' }))
    expect(await screen.findByText('Saved: Return to service', { exact: false })).toBeTruthy()
    expect(within(panel).getByRole('heading', { level: 2 })).toHaveTextContent('Closed (recorded human decision)')
    expect(posted()).toHaveLength(1)
  })
  it('T31: lists each measure with its description and keeps the lift button beside it', async () => {
    const measure = '00000000-0000-4000-8000-000000005503'
    transport(path => path.endsWith('/lifecycle') ? json(lifecycleFixture({ stage: 'SAFEGUARD', alerts: [],
      records: [...lifecycleFixture().records, { id: measure, sequence: 3, kind: 'SAFEGUARD', stageAfter: 'SAFEGUARD', defectRevision: 1, criticality: null, measureKind: 'RESTRICTION',
        temporary: false, expiresAt: null, measureId: null, outcome: null, text: 'FICTIONAL limit main engine to 70% load', actorId: techActor, recordedAt: '2026-11-20T09:10:00Z' }],
      measures: [{ id: measure, kind: 'RESTRICTION', temporary: false, expiresAt: null, state: 'ACTIVE', actorId: techActor, recordedAt: '2026-11-20T09:10:00Z' }],
      can: { start: false, assess: false, safeguard: false, lift: true, action: false, verify: false, effectiveness: false, close: false } })) : undefined)
    render(<DefectLifecyclePanel vessel={techVessel} defect={techDefect} defectRevision={1} csrf="x" language="en"/>)
    const panel = await screen.findByTestId('defect-lifecycle')
    const item = within(panel).getByLabelText('Measure description').closest('li')!
    expect(within(item).getByLabelText('Measure description')).toHaveTextContent('FICTIONAL limit main engine to 70% load')
    expect(within(item).getByRole('button')).toHaveClass('technical-measure__action')
  })
})

describe('DEV-056 PMS command center', () => {
  beforeEach(() => history.replaceState(null, '', `/app/pms-command-center/${techVessel}`))
  it('parses only its own route', () => {
    expect(readPmsRoute(`/app/pms-command-center/${techVessel}`)).toEqual({ vessel: techVessel, invalid: false })
    expect(readPmsRoute('/app/pms-command-center/not-a-guid').invalid).toBe(true)
  })
  it('keeps unknown sources unknown, healthy items quiet, stale data visible and the why chain reachable', async () => {
    transport(path => path === '/api/v1/pms/command-center' ? json(centerFixture()) : undefined)
    render(<PmsCommandCenterWorkspace/>)
    const main = await screen.findByTestId('pms-command-center')
    await within(main).findByText('Blocked')
    const workOrders = main.querySelector('[data-section="open_work_orders"]')!
    expect(workOrders).toHaveAttribute('data-state', 'UNKNOWN')
    expect(workOrders).toHaveTextContent('Source unavailable: unknown, not zero')
    expect(workOrders.textContent).not.toMatch(/\(0\)/)
    expect(main.querySelector('[data-section="critical_overdue_jobs"]')).toHaveTextContent('3 healthy items not listed')
    expect(main.querySelector('[data-section="overdue_jobs"]')).toHaveTextContent('Stale data')
    const alerts = main.querySelector('[data-section="condition_alerts"]') as HTMLElement
    expect(within(alerts).getByText('Why')).toBeInTheDocument()
    // PO6-C (PO UAT 23.12.2026): the reason is named in words, never as the raw code.
    expect(alerts).toHaveTextContent('Defect handling not started')
    expect(alerts).not.toHaveTextContent('DEFECT_LIFECYCLE_NOT_STARTED')
  })
  it('shows a forbidden state when the server denies the vessel', async () => {
    transport(() => undefined)
    render(<PmsCommandCenterWorkspace/>)
    expect(await screen.findByText('You do not have the server permission for this action or record.')).toBeInTheDocument()
  })
})

describe('DEV-103 service and engineer report', () => {
  // OP-02: the page opens on the reports of every vessel; New with one writable vessel opens that vessel's empty form.
  it('opens on the reports of all vessels and New leads to the only writable vessel form (OP-02)', async () => {
    history.replaceState(null, '', '/app/service-engineer-report')
    transport((path, init) => {
      if (path === '/api/v1/service-reports' && !init?.method) return json({ items: [{ id: techReport, reportNo: 'FICTIONAL-SR-1', serviceProvider: 'FICTIONAL Marine Services',
        serviceDate: '2026-11-01', state: 'SUBMITTED', revision: 2, assetId: null, workOrderId: null, verifiedRevision: null, savedAt: '2026-11-20T08:00:00Z', provenance: 'UserDeclaredUnverified',
        vesselId: techVessel, vesselCode: 'FICTIONAL-V1', vesselName: 'Synthetic Tug' }], offset: 0, limit: 25, hasMore: false, canWrite: true,
        vessels: [{ id: techVessel, code: 'FICTIONAL-V1', name: 'Synthetic Tug', kind: 'Tug', status: 'Active', canWrite: true }], coverage: [] })
      if (path === '/api/v1/service-reports/capabilities') return json({ vesselId: techVessel, canRead: true, canWrite: true, canVerify: false, canLinkWorkOrder: false,
        canLinkDefect: false, canAttachEvidence: false, measurementResults: [] })
      if (path === `/api/v1/equipment-hierarchy/${techVessel}`) return json({ complete: true, canWrite: false, canReadHistory: false, items: [] })
      return undefined
    })
    render(<ServiceReportWorkspace/>)
    const grid = await screen.findByRole('table')
    // QA-031: the standing explanation is in the closed About note.
    expect(screen.getByText(/A verified report is a person's record\. It closes no defect and no work order\./).closest('details')).not.toHaveAttribute('open')
    expect(within(grid).getByText('FICTIONAL-V1 · Synthetic Tug')).toBeInTheDocument()
    await userEvent.setup().click(screen.getByRole('button', { name: /^(Yeni|New)$/ }))
    expect(await screen.findByRole('button', { name: 'Save draft' })).toBeInTheDocument()
    expect(window.location.pathname + window.location.search).toBe(`/app/service-engineer-report/${techVessel}?new=1&list=all`)
  })
  it('keeps the same grid for one vessel and offers Edit only where the server allows it', async () => {
    const row = (id: string, reportNo: string, canEdit: boolean) => ({ id, reportNo, serviceProvider: null, serviceDate: null, state: canEdit ? 'DRAFT' : 'VERIFIED', revision: 1, assetId: null, workOrderId: null, verifiedRevision: null,
      savedAt: '2026-11-20T08:00:00Z', provenance: 'UserDeclaredUnverified', vesselId: techVessel, vesselCode: 'FICTIONAL-V1', vesselName: 'Synthetic Tug', canEdit })
    history.replaceState(null, '', `/app/service-engineer-report/${techVessel}`)
    const fetch = transport((path, init) => path === '/api/v1/service-reports' && !init?.method ? json({ items: [row(techReport, 'FICTIONAL-SR-1', true), row(techDefect, 'FICTIONAL-SR-2', false)], offset: 0, limit: 25, hasMore: false, canWrite: true,
      vessels: [{ id: techVessel, code: 'FICTIONAL-V1', name: 'Synthetic Tug', kind: 'Tug', status: 'Active', canWrite: true }], coverage: [] }) : undefined)
    render(<ServiceReportWorkspace/>)
    expect(await rowActions(await gridRow('FICTIONAL-SR-2'))).toEqual(['View']); expect(await rowActions(await gridRow('FICTIONAL-SR-1'))).toEqual(['View', 'Edit'])
    expect(fetch.mock.calls.some(([url]) => String(url).includes('vesselId=' + techVessel))).toBe(true)
    await rowAction(await gridRow('FICTIONAL-SR-1'), 'Edit')
    expect(window.location.pathname + window.location.search).toBe(`/app/service-engineer-report/${techVessel}?id=${techReport}&mode=edit`)
  })

  beforeEach(() => history.replaceState(null, '', `/app/service-engineer-report/${techVessel}?id=${techReport}`))
  it('parses the canonical report route', () => {
    expect(readServiceRoute({ pathname: `/app/service-engineer-report/${techVessel}`, search: `?id=${techReport}` })).toEqual({ vessel: techVessel, id: techReport })
    expect(readServiceRoute({ pathname: `/app/service-engineer-report/${techVessel}`, search: '?new=1' })).toEqual({ vessel: techVessel, id: null, create: true })
    expect(readServiceRoute({ pathname: '/app/service-engineer-report', search: '?new=1' })).toEqual({ vessel: null, id: null })
    expect(readServiceRoute({ pathname: `/app/service-engineer-report/${techVessel}`, search: `?id=${techReport}&mode=edit&list=all` })).toEqual({ vessel: techVessel, id: techReport, mode: 'edit', list: { all: true } })
  })
  it('requires a reason before a non-author records verification and keeps the canonical id after the receipt', async () => {
    const fetch = transport((path, init) => {
      if (path === '/api/v1/service-reports/capabilities') return json({ vesselId: techVessel, canRead: true, canWrite: true, canVerify: true, canLinkWorkOrder: false,
        canLinkDefect: true, canAttachEvidence: false, measurementResults: [] })
      if (path === '/api/v1/service-reports' && !init?.method) return json({ items: [{ id: techReport, reportNo: 'FICTIONAL-SR-1', serviceProvider: 'FICTIONAL Marine Services',
        serviceDate: '2026-11-01', state: 'SUBMITTED', revision: 2, assetId: null, workOrderId: null, verifiedRevision: null, savedAt: '2026-11-20T08:00:00Z', provenance: 'UserDeclaredUnverified' }],
        offset: 0, limit: 25, hasMore: false, canWrite: true })
      if (path === `/api/v1/service-reports/${techReport}` && !init?.method) return json(serviceFixture())
      if (path.endsWith('/verify') && init?.method === 'POST') return json(serviceFixture({ state: 'VERIFIED', verificationState: 'VERIFIED', revision: 3, verifiedRevision: 3, canVerify: false }))
      return undefined
    })
    render(<ServiceReportWorkspace/>)
    await screen.findByRole('heading', { name: 'FICTIONAL-SR-1' })
    const verify = screen.getByRole('button', { name: 'Record verification' })
    expect(verify).toBeDisabled()
    const user = userEvent.setup()
    await user.type(screen.getByRole('textbox', { name: /Reason/ }), 'FICTIONAL checked against service sheet')
    await user.click(verify)
    const call = fetch.mock.calls.find(([url, init]) => String(url).includes('/verify') && init?.method === 'POST')!
    expect(JSON.parse(String(call[1]!.body))).toMatchObject({ decision: 'VERIFY', expectedVersion: 7 })
    expect(window.location.search).toBe(`?id=${techReport}`)
  })
  // UAT2 T14: equipment is chosen from the vessel's list, and a refused Save says what is missing.
  it('offers the vessel equipment by name and names what a refused save of a new report needs', async () => {
    const asset = '77777777-7777-4777-8777-777777777777'
    const fetch = transport((path, init) => {
      if (path === '/api/v1/service-reports/capabilities') return json({ vesselId: techVessel, canRead: true, canWrite: true, canVerify: false, canLinkWorkOrder: false,
        canLinkDefect: false, canAttachEvidence: false, measurementResults: [] })
      if (path === '/api/v1/service-reports' && !init?.method) return json({ items: [], offset: 0, limit: 25, hasMore: false, canWrite: true, vessels: [{ id: techVessel, code: 'FICTIONAL-V1', name: 'Synthetic Tug', kind: 'Tug', status: 'Active', canWrite: true }], coverage: [] })
      if (path === `/api/v1/equipment-hierarchy/${techVessel}`) return json({ complete: true, canWrite: false, canReadHistory: false, items: [{ id: asset, vesselId: techVessel, parentId: null,
        code: 'SYN-ME', name: 'FICTIONAL main engine', level: 'Equipment', systemFamily: null, equipmentType: null, criticality: null, maker: null, model: null, serialNumber: null,
        location: null, commissionDate: null, responsibleRoleId: null, notes: null, version: 1, revision: 1, status: 'Active', provenance: 'SyntheticUnverified' }] })
      return undefined
    })
    history.replaceState(null, '', `/app/service-engineer-report/${techVessel}`)
    render(<ServiceReportWorkspace/>)
    const user = userEvent.setup()
    await user.click(await screen.findByRole('button', { name: /^(Yeni|New)$/ }))
    expect(await screen.findByRole('option', { name: 'FICTIONAL main engine · SYN-ME' })).toBeInTheDocument()
    const number = screen.getByRole('textbox', { name: /Report no/ })
    expect(number).not.toHaveAttribute('aria-invalid', 'true')
    await user.click(screen.getByRole('button', { name: 'Save draft' })); expect(number).toHaveAttribute('aria-invalid', 'true')
    expect(fetch.mock.calls.some(([, init]) => init?.method === 'POST')).toBe(false)
    await user.type(screen.getByRole('textbox', { name: /Report no/ }), 'FICTIONAL-SR-2')
    expect(screen.getByRole('button', { name: 'Save draft' })).toBeEnabled()
    expect(fetch.mock.calls.some(([url]) => String(url).includes('equipment-hierarchy'))).toBe(true)
  })
})

// UAT2 T34: the panel reports the server stage so the declaration stops offering edits after closure, and closure
// blockers read as words, not as truncated codes.
describe('UAT2 T34 defect closure', () => {
  it('reports the closed stage to its host and lists blockers by their label only', async () => {
    transport(path => path.endsWith('/lifecycle') ? json(lifecycleFixture({ stage: 'CLOSED', closedBy: techActor, closedAt: '2026-11-20T10:00:00Z', alerts: [], closeBlockers: [],
      records: [...lifecycleFixture().records, { id: '00000000-0000-4000-8000-000000005509', sequence: 9, kind: 'CLOSE', stageAfter: 'CLOSED', defectRevision: 1, criticality: null,
        measureKind: null, temporary: false, expiresAt: null, measureId: null, outcome: 'RETURNED_TO_SERVICE', text: 'FICTIONAL returned', actorId: techActor, recordedAt: '2026-11-20T10:00:00Z' }],
      can: { start: false, assess: false, safeguard: false, lift: false, action: false, verify: false, effectiveness: false, close: false } })) : undefined)
    const onStage = vi.fn()
    render(<DefectLifecyclePanel vessel={techVessel} defect={techDefect} defectRevision={1} csrf="x" language="en" onStage={onStage}/>)
    await screen.findByTestId('defect-lifecycle')
    await waitFor(() => expect(onStage).toHaveBeenLastCalledWith(techDefect, 'CLOSED'))
  })
  it('names an open closure blocker without its raw code', async () => {
    transport(path => path.endsWith('/lifecycle') ? json(lifecycleFixture({ closeBlockers: ['CRITICALITY_NOT_ASSESSED'] })) : undefined)
    render(<DefectLifecyclePanel vessel={techVessel} defect={techDefect} defectRevision={1} csrf="x" language="en"/>)
    const panel = await screen.findByTestId('defect-lifecycle')
    expect(panel).not.toHaveTextContent('CRITICALITY_NOT_ASSESSED')
    expect(within(panel).getByText('Criticality not assessed')).toBeInTheDocument()
  })
})
