import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { CriticalSparesWorkspace, RequisitionsView, SparesView, readSparesLocation } from './CriticalSparesWorkspace'
import { sparesCopy } from './CriticalSparesWorkspace'
import { criticalSpareApi } from './critical-spares-api'
import { ApiError } from './api'
import { changeAppLanguage } from '../i18n'
import { gridRow, rowAction, rowActions } from './list-grid.test-helper'
import { recordReferenceApi } from './record-reference-api'
import * as technicalApi from './technical-api'
import { executionActor, executionTenant, executionVessel, requisitionFixture, spareFixture, sparePageFixture } from './work-order-execution-test-fixtures'

vi.mock('./api', async original => ({ ...(await original<typeof import('./api')>()),
  session: vi.fn(async () => ({ authenticated: true, canRead: true, tenantId: executionTenant, actorId: executionActor, csrfToken: 'csrf' })) }))

describe('DEV-110 critical spares and requisitions', () => {
  beforeEach(async () => { await changeAppLanguage('en', false); vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true); vi.spyOn(crypto, 'randomUUID').mockReturnValue('00000000-0000-4000-8000-0000000000aa') })
  afterEach(() => vi.restoreAllMocks())
  const t = sparesCopy.en, openEdit = async () => rowAction(await gridRow(spareFixture().definition.partNumber), 'Edit')

  it('parses only closed routes', () => {
    expect(readSparesLocation('/app/critical-spares/' + executionVessel, '?tab=requisitions')).toEqual({ vessel: executionVessel, tab: 'requisitions', invalid: false })
    expect(readSparesLocation('/app/critical-spares', '?tab=orders').invalid).toBe(true)
    expect(readSparesLocation('/app/critical-spares/not-a-guid', '').invalid).toBe(true)
    const part = '44444444-4444-4444-8444-444444444444', at = '/app/critical-spares/' + executionVessel
    expect(readSparesLocation(at, `?id=${part}&mode=edit&list=all&q=seal`)).toEqual({ vessel: executionVessel, tab: 'spares', invalid: false, id: part, mode: 'edit', list: { grid: 'q=seal', all: true } })
    expect(readSparesLocation(at, '?new=1')).toEqual({ vessel: executionVessel, tab: 'spares', invalid: false, create: true })
    // UAT-QA-024: a new part started on Envanter ve stok returns there; only known list pages and only with new=1.
    expect(readSparesLocation(at, '?new=1&from=inventory-stock').invalid).toBe(false)
    for (const bad of ['?new=1&from=admin', '?from=inventory-stock', '?new=1&from=inventory-stock&from=spare-parts-catalog']) expect(readSparesLocation(at, bad).invalid).toBe(true)
    for (const bad of ['?mode=edit', `?id=${part}&new=1`, `?id=${part}&tab=requisitions`, '?id=x', `?id=${part}&mode=delete`]) expect(readSparesLocation(at, bad).invalid).toBe(true)
    expect(readSparesLocation('/app/critical-spares', `?id=${part}`).invalid).toBe(true)
  })

  it('alerts low stock, never shows unknown stock as healthy and proposes a requisition with the exact spare revision', async () => {
    const unknown = spareFixture({ id: '44444444-4444-4444-8444-444444444445', count: null, stock: { ...spareFixture().stock, state: 'STOCK_UNKNOWN', counted: null, countedAt: null, consumedSinceCount: null, projected: null, proposedQuantity: null } })
    vi.spyOn(criticalSpareApi, 'list').mockResolvedValue(sparePageFixture([spareFixture(), unknown]))
    const send = vi.spyOn(criticalSpareApi, 'send').mockResolvedValue({})
    render(<SparesView vessel={executionVessel} online t={t}/>); const user = userEvent.setup()
    expect(await screen.findByText('Low stock: 1')).toBeVisible()
    expect(screen.getByText('Stock unknown', { selector: '[data-state]' })).toBeVisible()
    expect(screen.queryByText('Above minimum (declared)', { selector: '[data-state]' })).not.toBeInTheDocument()
    const low = document.querySelector<HTMLElement>(`tr[data-row-key="${spareFixture().id}"]`)!, uncounted = document.querySelector<HTMLElement>(`tr[data-row-key="${unknown.id}"]`)!
    // A requisition follows a counted shortage only: the part with an unknown stock does not offer it.
    expect(await rowActions(uncounted)).toEqual(['View', 'Edit', 'Deactivate']); await user.keyboard('{Escape}')
    await rowAction(low, 'Propose requisition')
    await waitFor(() => expect(send).toHaveBeenCalledTimes(1))
    expect(JSON.parse(send.mock.calls[0][0].body)).toMatchObject({ spareId: spareFixture().id, spareRevision: 1 })
  })

  it('records the spare with equipment, supplier and role by name and lets the server fill the expected count', async () => {
    const pump = '66666666-6666-4666-8666-666666666661', role = '66666666-6666-4666-8666-666666666662', maker = 'company-supplier:66666666-6666-4666-8666-666666666663@1'
    vi.spyOn(technicalApi, 'snapshot').mockResolvedValue({ items: [{ id: pump, code: 'SYN-P1', name: 'Pump' }], roles: [{ id: role, code: 'chief-engineer' }], canWrite: true } as unknown as technicalApi.Snapshot)
    vi.spyOn(technicalApi, 'owners').mockResolvedValue([role])
    vi.spyOn(recordReferenceApi, 'options').mockResolvedValue({ vesselId: executionVessel, kind: 'Spare', field: 'preferred_supplier', state: 'AVAILABLE', companyList: null, hasMore: false,
      items: [{ token: maker, source: 'company-supplier', id: maker.slice(17, 53), revision: 1, label: 'SYN Supplier', qualification: 'COMPANY_LIST' }] })
    vi.spyOn(criticalSpareApi, 'list').mockResolvedValue(sparePageFixture([spareFixture()]))
    const send = vi.spyOn(criticalSpareApi, 'send').mockResolvedValue({})
    render(<SparesView vessel={executionVessel} online t={t}/>); const user = userEvent.setup()
    await openEdit()
    await screen.findAllByRole('option', { name: 'SYN-P1 · Pump' })
    await user.selectOptions(screen.getByRole('combobox', { name: /^Equipment/ }), pump); await user.selectOptions(screen.getByRole('combobox', { name: /^Fits this equipment/ }), pump)
    await screen.findByRole('option', { name: 'SYN Supplier' }); await user.selectOptions(screen.getByLabelText('Preferred supplier'), maker)
    await user.selectOptions(screen.getByRole('combobox', { name: /^Responsible role/ }), role); await user.type(screen.getByLabelText('Reorder point'), '1')
    expect(screen.getByRole('button', { name: t.save })).toBeDisabled()
    // PO6-D form action standard: Cancel · Save at the bottom right, fixed to the window, a direct child of the form.
    const bar = screen.getByRole('group', { name: t.save })
    expect(bar).toHaveClass('record-form-actions--sticky'); expect(bar.parentElement?.tagName).toBe('FORM')
    expect(within(bar).getAllByRole('button').map(b => b.textContent)).toEqual([t.cancel, t.save])
    await user.clear(screen.getByLabelText('Reorder point')); await user.type(screen.getByLabelText('Reorder point'), '4')
    await user.click(screen.getByRole('checkbox', { name: t.recordCount })); await user.clear(screen.getByLabelText(t.countedQuantity)); await user.type(screen.getByLabelText(t.countedQuantity), '3'); await user.type(screen.getByLabelText('Batch on the part'), 'SYN-LOT')
    await user.click(screen.getByRole('button', { name: t.save }))
    await waitFor(() => expect(send).toHaveBeenCalledTimes(1))
    expect(JSON.parse(send.mock.calls[0][0].body)).toMatchObject({ definition: { assetId: pump, compatibility: [pump], preferredSupplier: maker, responsibleRoleId: role, reorderPoint: '4', hazardState: null }, count: { quantity: '3', batchNo: 'SYN-LOT', expected: null } })
  })

  it('corrects a typing error in a count with the time of that count and keeps a new count apart', async () => {
    const counted = { ...spareFixture(), count: { quantity: '12', countedAt: '2026-11-20T07:00:00Z', batchNo: 'SYN-LOT', expiresOn: '2027-01-01', expected: '10' } }
    vi.spyOn(criticalSpareApi, 'list').mockResolvedValue(sparePageFixture([counted])); const send = vi.spyOn(criticalSpareApi, 'send').mockResolvedValue({})
    render(<SparesView vessel={executionVessel} online t={t}/>); const user = userEvent.setup(); await openEdit()
    const fresh = screen.getByRole('checkbox', { name: t.recordCount }), correct = screen.getByRole('checkbox', { name: t.correctCount })
    await user.click(fresh); expect(screen.getByLabelText('Batch on the part')).toHaveValue(''); await user.click(correct); expect(fresh).not.toBeChecked(); expect(screen.getByText(t.correctCountHint)).toBeInTheDocument()
    // A correction cannot remove the count.
    await user.clear(screen.getByLabelText(t.countedQuantity)); expect(screen.getByRole('button', { name: t.save })).toBeDisabled()
    await user.type(screen.getByLabelText(t.countedQuantity), '10'); await user.click(screen.getByRole('button', { name: t.save })); await waitFor(() => expect(send).toHaveBeenCalledTimes(1))
    expect(JSON.parse(send.mock.calls[0][0].body).count).toEqual({ quantity: '10', countedAt: '2026-11-20T07:00:00Z', batchNo: 'SYN-LOT', expiresOn: '2027-01-01', expected: null })
  })

  it('shows the balance and the use side by side when nobody can tell whether the ledger holds the use', async () => {
    const spare = spareFixture(); vi.spyOn(criticalSpareApi, 'list').mockResolvedValue(sparePageFixture([{ ...spare, count: { ...spare.count!, quantity: '3' }, stock: { ...spare.stock, state: 'CONSUMPTION_UNRESOLVED', counted: '3', consumedSinceCount: '2', projected: null, proposedQuantity: null } }]))
    render(<SparesView vessel={executionVessel} online t={t}/>); const row = (await screen.findByText('Consumption unresolved', { selector: '[data-state]' })).closest('tr')!
    expect(row.textContent).toMatch(new RegExp(`: 3 ${spare.definition.unit}.*: 2 ${spare.definition.unit}`)); expect(screen.queryByRole('button', { name: t.propose })).not.toBeInTheDocument()
  })
  it('proposes no requisition for a retired spare', async () => {
    const spare = spareFixture(); vi.spyOn(criticalSpareApi, 'list').mockResolvedValue(sparePageFixture([{ ...spare, definition: { ...spare.definition, status: 'RETIRED' } }]))
    render(<SparesView vessel={executionVessel} online t={t}/>); const row = await gridRow(spare.definition.partNumber); expect(await rowActions(row)).toEqual(['View', 'Edit'])
    await rowAction(row, 'View'); await screen.findByRole('heading', { name: new RegExp(spare.definition.name) }); expect(screen.queryByRole('button', { name: t.propose })).not.toBeInTheDocument(); expect(screen.queryByRole('button', { name: 'Deactivate' })).toBeNull()
  })

  it('opens a part to read, its form at its own address and takes it out of use only after a confirmation, with its count kept', async () => {
    const spare = { ...spareFixture(), count: { quantity: '12', countedAt: '2026-11-20T07:00:00Z', batchNo: null, expiresOn: null, expected: null } }
    vi.spyOn(criticalSpareApi, 'list').mockResolvedValue(sparePageFixture([spare])); const send = vi.spyOn(criticalSpareApi, 'send').mockResolvedValue({}), went: string[] = []
    const view = render(<SparesView vessel={executionVessel} online t={t} at={{ id: spare.id }} go={href => went.push(href)}/>); const user = userEvent.setup()
    await screen.findByRole('heading', { name: new RegExp(spare.definition.name) }); expect(screen.queryByRole('button', { name: t.save })).toBeNull()
    await user.click(screen.getByRole('button', { name: 'Edit' })); expect(went).toEqual([`/app/critical-spares/${executionVessel}?id=${spare.id}&mode=edit`])
    await user.click(screen.getByRole('button', { name: 'Deactivate' })); expect(went[1]).toBe(`/app/critical-spares/${executionVessel}?id=${spare.id}&mode=remove`); expect(send).not.toHaveBeenCalled()
    view.rerender(<SparesView vessel={executionVessel} online t={t} at={{ id: spare.id, mode: 'remove' }} go={href => went.push(href)}/>)
    await user.click(within(screen.getByRole('group', { name: 'Deactivate' })).getByRole('button', { name: 'Deactivate' })); await waitFor(() => expect(send).toHaveBeenCalledTimes(1))
    expect(send.mock.calls[0][0].method).toBe('PUT'); expect(JSON.parse(send.mock.calls[0][0].body)).toMatchObject({ expectedVersion: spare.version, definition: { ...spare.definition, status: 'RETIRED' }, count: spare.count })
  })
  it('reads the register to its end and says where a register of more parts was cut', async () => {
    const part = (n: number) => spareFixture({ id: `44444444-4444-4444-8444-${String(n).padStart(12, '0')}` })
    const list = vi.spyOn(criticalSpareApi, 'list').mockImplementation(async (_, offset) => ({ ...sparePageFixture(Array.from({ length: 25 }, (_, i) => part(offset + i))), offset, hasMore: true }))
    render(<SparesView vessel={executionVessel} online t={t}/>); expect(await screen.findByText(/200/, { selector: '[data-state="truncated"]' })).toBeVisible(); expect(list).toHaveBeenCalledTimes(8)
  })

  it('offers no retired equipment and says which link was refused instead of access denied', async () => {
    const pump = '66666666-6666-4666-8666-666666666661', old = '66666666-6666-4666-8666-666666666664'
    vi.spyOn(technicalApi, 'snapshot').mockResolvedValue({ items: [{ id: pump, code: 'SYN-P1', name: 'Pump' }, { id: old, code: 'SYN-P0', name: 'Old pump', details: { status: 'RETIRED' } }], roles: [], canWrite: true } as unknown as technicalApi.Snapshot)
    vi.spyOn(technicalApi, 'owners').mockResolvedValue([]); vi.spyOn(recordReferenceApi, 'options').mockRejectedValue(new ApiError(403)); vi.spyOn(criticalSpareApi, 'list').mockResolvedValue(sparePageFixture([spareFixture()]))
    vi.spyOn(criticalSpareApi, 'send').mockRejectedValue(new ApiError(403, 'linked_resource_unavailable', { compatibility: ['linked_resource_unavailable'] }))
    render(<SparesView vessel={executionVessel} online t={t}/>); const user = userEvent.setup(); await openEdit(); await screen.findAllByRole('option', { name: 'SYN-P1 · Pump' })
    expect(screen.queryByRole('option', { name: 'SYN-P0 · Old pump' })).toBeNull()
    await user.click(screen.getByRole('button', { name: t.save }))
    expect(await screen.findByText(/^Fits this equipment: The linked record is not available to you/)).toBeVisible(); expect(screen.queryByText(t.denied)).toBeNull()
  })

  it('UAT4: says the business rule for a business 409 and the reload text only for a version conflict', async () => {
    vi.spyOn(technicalApi, 'snapshot').mockResolvedValue({ items: [], roles: [], canWrite: true } as unknown as technicalApi.Snapshot)
    vi.spyOn(technicalApi, 'owners').mockResolvedValue([]); vi.spyOn(recordReferenceApi, 'options').mockRejectedValue(new ApiError(403)); vi.spyOn(criticalSpareApi, 'list').mockResolvedValue(sparePageFixture([spareFixture()]))
    const send = vi.spyOn(criticalSpareApi, 'send').mockRejectedValueOnce(new ApiError(409, 'duplicate_code')).mockRejectedValueOnce(new ApiError(409, 'version_conflict'))
    render(<SparesView vessel={executionVessel} online t={t}/>); const user = userEvent.setup(); await openEdit()
    await user.click(screen.getByRole('button', { name: t.save }))
    expect(await screen.findByText('This code is already in use. Choose another code.')).toBeVisible(); expect(screen.queryByText(t.conflict)).toBeNull(); expect(screen.queryByText(/duplicate_code/)).toBeNull()
    await user.click(screen.getByRole('button', { name: t.save }))
    expect(await screen.findByText(t.conflict)).toBeVisible(); expect(send).toHaveBeenCalledTimes(2)
  })

  it('lets only a different human decide and requires a reason for rejection', async () => {
    vi.spyOn(criticalSpareApi, 'requisitions').mockResolvedValue({ items: [requisitionFixture(), requisitionFixture({ id: '55555555-5555-4555-8555-555555555556', proposedByCurrentActor: true })], offset: 0, limit: 25, hasMore: false, vessels: [], coverage: [] })
    const send = vi.spyOn(criticalSpareApi, 'send').mockResolvedValue({})
    render(<RequisitionsView vessel={executionVessel} online t={t}/>); const user = userEvent.setup()
    expect(await screen.findByText('You proposed this; another person must decide.')).toBeVisible()
    expect(screen.getAllByText(/Min \/ max:/)).toHaveLength(2); expect(document.querySelectorAll('time')).toHaveLength(2)
    expect(screen.getAllByRole('button', { name: 'Approve for ERP export' })).toHaveLength(1)
    expect(screen.getByRole('button', { name: 'Reject' })).toBeDisabled()
    await user.click(screen.getByRole('button', { name: 'Approve for ERP export' }))
    await waitFor(() => expect(send).toHaveBeenCalledTimes(1))
    expect(JSON.parse(send.mock.calls[0][0].body)).toMatchObject({ decision: 'APPROVE', approvedQuantity: null, reasonCode: null })
  })
})

describe('all vessels (OP-02)', () => {
  beforeEach(async () => { await changeAppLanguage('en', false); vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true) })
  afterEach(() => { vi.restoreAllMocks(); history.replaceState(null, '', '/') })
  it('opens the register on every vessel in scope; a row opens that part on its vessel', async () => {
    history.replaceState(null, '', '/app/critical-spares')
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(JSON.stringify({ items: [], offset: 0, limit: 25, hasMore: false }), { status: 200 }))
    vi.spyOn(criticalSpareApi, 'listAll').mockResolvedValue(sparePageFixture([spareFixture()]))
    render(<CriticalSparesWorkspace/>)
    const row = await screen.findByText('FICTIONAL-V1 · Synthetic Tug')
    await userEvent.setup().dblClick(row)
    await waitFor(() => expect(window.location.pathname + window.location.search).toBe(`/app/critical-spares/${executionVessel}?id=${spareFixture().id}&list=all`))
  })
})
