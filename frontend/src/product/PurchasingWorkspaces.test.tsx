import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { PurchaseLimitWorkspace } from './PurchaseLimitWorkspace'
import { PurchaseOrderWorkspace } from './PurchaseOrderWorkspace'
import { PurchaseRequisitionWorkspace } from './PurchaseRequisitionWorkspace'
import { PurchaseRfqWorkspace } from './PurchaseRfqWorkspace'
import { StockLedgerWorkspace, StockLocationsWorkspace } from './StockWorkspace'
import { SupplierMasterWorkspace } from './SupplierMasterWorkspace'
import type { Limits, LimitSet, Offer, Order, Orders, Requisition, Requisitions, Rfq, Rfqs, StockBalances, StockLocation, StockLocations, Suppliers, SupplyVessel } from './purchasing-api'

// NP-12: the seven purchasing and stock pages against a mocked API. Synthetic ids and fictional names only.
const id = (n: number) => `00000000-0000-4000-8000-${String(n).padStart(12, '0')}`
const ship = id(1), otherShip = id(2), part = id(3), store = id(4), alpha = id(5), beta = id(6), requisitionId = id(7), rfqId = id(8), orderId = id(9), quoteA = id(10), quoteB = id(11), limitId = id(12), supplierId = id(13), person = id(14)
const at = '2026-12-10T08:00:00Z'
const vessels: SupplyVessel[] = [{ id: ship, code: 'SYN-1', name: 'Fictional One', kind: 'Ship', canWrite: true, status: 'Active' }, { id: otherShip, code: 'SYN-2', name: 'Fictional Two', kind: 'Tug', canWrite: false, status: 'Active' }]
const catalog = [{ id: part, code: 'FLT-1', name: 'Fictional filter', unit: 'pcs', active: true }]
const location: StockLocation = { id: store, vesselId: ship, vesselCode: 'SYN-1', vesselName: 'Fictional One', parentId: null, code: 'ER', name: 'Engine store', status: 'Active', revision: 1, version: 1, canWrite: true, deactivateRefusal: null }
const locations: StockLocations = { schemaVersion: 'stock-locations.v1', items: [location], vessels, canWriteShore: false, showsShore: false, coverage: [] }
const balances: StockBalances = { schemaVersion: 'stock-balances.v1', items: [{ locationId: store, itemId: part, balance: null, sequence: 0, minimum: '2', maximum: null, levelVersion: 3, state: 'NO_MOVEMENT', canWrite: true }], more: false, locations: [location], catalog, vessels, canWriteShore: false, coverage: [] }
const suppliers: Suppliers = { schemaVersion: 'suppliers.v1', items: [{ id: supplierId, content: { code: 'ALPHA', name: 'Fictional Alpha', currency: 'EUR', categories: [], contacts: [], notes: null }, status: 'Active', statusReason: null, statusChangedAt: null, fromList: false, revision: 1, version: 1 }], more: false, list: null, currencies: ['EUR', 'USD'], canWrite: true }
const requisition: Requisition = { id: requisitionId, vesselId: ship, vesselCode: 'SYN-1', vesselName: 'Fictional One', number: 'PR-1', title: 'Filters', notes: null, state: 'DRAFT', origin: 'MANUAL', originId: null,
  lines: [{ lineNo: 1, itemId: part, description: 'Fictional filter', quantity: null, unit: 'pcs', neededBy: null, urgency: 'ROUTINE', costCentre: null, notes: null, ordered: '0', accepted: '0' }], missing: ['lines[0].quantity'], revision: 1, version: 4, createdBy: person, approvedBy: null, approvedAt: null,
  savedAt: at, canEdit: true, steps: [{ action: 'SUBMIT', refusal: 'required_fields_missing' }, { action: 'APPROVE', refusal: 'invalid_state' }], canQuote: false, history: [] }
const requisitions: Requisitions = { schemaVersion: 'purchase-requisitions.v1', items: [requisition], more: false, catalog, urgencies: ['ROUTINE', 'URGENT', 'CRITICAL'], vessels, coverage: [] }
const refs = [{ id: alpha, code: 'ALPHA', name: 'Fictional Alpha', status: 'Active', currency: 'EUR' }, { id: beta, code: 'BETA', name: 'Fictional Beta', status: 'Active', currency: 'USD' }]
const offer = (patch: Partial<Offer>): Offer => ({ quotationId: quoteA, supplierId: alpha, price: '10.50', currency: 'EUR', leadTimeDays: 5, remarks: null, state: 'COMPARABLE', comparedPrice: '10.50', rateId: null, lowest: true, ...patch })
const quotation = (q: string, supplier: string, currency: string) => ({ id: q, supplierId: supplier, sequence: 1, current: true, reference: 'Q-1', currency, validUntil: '2027-01-31', remarks: null, actorId: person, recordedAt: at })
const rfq: Rfq = { id: rfqId, vesselId: ship, vesselCode: 'SYN-1', vesselName: 'Fictional One', number: 'RFQ-1', requisitionId, requisitionNumber: 'PR-1', state: 'SENT', dueOn: null, comparisonCurrency: 'EUR', notes: null, suppliers: refs,
  lines: [{ lineNo: 1, itemId: part, description: 'Fictional filter', quantity: '4', unit: 'pcs', neededBy: null, comparisonCurrency: 'EUR', complete: false, offers: [offer({}), offer({ quotationId: quoteB, supplierId: beta, price: '9.00', currency: 'USD', state: 'NO_RATE', comparedPrice: null, lowest: false })], award: null }],
  quotations: [quotation(quoteA, alpha, 'EUR'), quotation(quoteB, beta, 'USD')], revision: 2, version: 6, createdBy: person, savedAt: at, canEdit: false, canQuote: true, canAward: true, canOrder: false, steps: [], history: [] }
const rfqs: Rfqs = { schemaVersion: 'purchase-rfqs.v1', items: [rfq], more: false, suppliers: refs, rates: [], currencies: ['EUR', 'USD'], vessels, coverage: [] }
const order: Order = { id: orderId, vesselId: ship, vesselCode: 'SYN-1', vesselName: 'Fictional One', number: 'PO-1', orderRevision: 1, state: 'SUBMITTED', rfqId, rfqNumber: 'RFQ-1', requisitionId, requisitionNumber: 'PR-1', supplier: refs[0], currency: 'EUR', total: '42.00', deliveryPlace: null, deliveryOn: null, terms: null,
  lines: [{ lineNo: 1, itemId: part, description: 'Fictional filter', unit: 'pcs', quantity: '4', unitPrice: '10.50', total: '42.00', accepted: '0', damaged: '0', outstanding: '4', acceptedValue: '0', requiresMaterialDeclaration: true, requiresConformityDeclaration: false, quotationId: quoteA, quotationReference: 'Q-1' }],
  receipts: [], revision: 2, version: 8, createdBy: person, approvedBy: null, approvedAt: null, limitSetId: null, savedAt: at, canEdit: false, canReceive: false, steps: [{ action: 'APPROVE', refusal: 'approval_limits_not_configured' }, { action: 'ISSUE', refusal: 'invalid_state' }], history: [] }
const orders: Orders = { schemaVersion: 'purchase-orders.v1', items: [order], more: false, locations: [location], discrepancyReasons: ['PARTIAL_DELIVERY', 'DAMAGED_IN_TRANSIT'], limitsApproved: false, vessels, coverage: [] }
const limitSet: LimitSet = { id: limitId, revision: 1, state: 'DRAFT', content: { title: 'Limits', basis: 'Fictional procedure', limits: [{ role: 'master', vesselId: null, currency: 'EUR', maximumAmount: '1000' }] }, provenance: 'User', actorId: person, savedAt: at, approvedBy: null, approvedAt: null, approvalReason: null,
  endedBy: null, endedAt: null, endReason: null, version: 2, canEdit: true, approveRefusal: 'separation_of_duties', withdrawRefusal: null }
const limits: Limits = { schemaVersion: 'purchase-approval-limits.v1', items: [limitSet], roles: ['master'], currencies: ['EUR'], vessels: [{ id: ship, code: 'SYN-1', name: 'Fictional One', companyId: id(98) }], canDraft: true, canApprove: true }

const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
let calls: { path: string; method: string; body: Record<string, unknown>; key: string | null; csrf: string | null }[] = [], reads: Record<string, unknown> = {}, refuse: Response | null = null
beforeEach(async () => {
  await changeAppLanguage('en', false)
  calls = []; refuse = null
  reads = { 'purchasing/suppliers': suppliers, 'stock/locations': locations, 'stock/balances': balances, 'purchasing/requisitions': requisitions, ['purchasing/requisitions/' + requisitionId]: requisition, 'purchasing/rfqs': rfqs, ['purchasing/rfqs/' + rfqId]: rfq,
    'purchasing/orders': orders, ['purchasing/orders/' + orderId]: order, 'purchasing/approval-limits': limits, 'stock/movements': { schemaVersion: 'stock-movements.v1', items: [], more: false }, 'stock/spare-links': { schemaVersion: 'spare-stock-links.v1', items: [], more: false } }
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, canReadCompanies: true, canCreate: true, canSearch: false, actorId: person, tenantId: id(99), csrfToken: 'synthetic-only' })
    const path = url.replace(/^.*\/api\/v1\//, '')
    if (init?.method && init.method !== 'GET') { const headers = new Headers(init.headers); calls.push({ path, method: init.method, body: JSON.parse(String(init.body)), key: headers.get('Idempotency-Key'), csrf: headers.get('X-CSRF-TOKEN') }); return refuse ?? json({ id: id(50), version: 1 }) }
    const found = reads[path.split('?')[0]]; return found ? json(found) : json({ code: 'resource_not_found' }, 404)
  }))
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })
const open = (path: string) => history.replaceState(null, '', '/app/' + path)
const sent = async () => { await waitFor(() => expect(calls).toHaveLength(1)); return calls[0] }

describe('NP-12 pages open on a grid', () => {
  it.each([
    ['supplier-master', <SupplierMasterWorkspace key="1"/>, 'Fictional Alpha'], ['stock-locations', <StockLocationsWorkspace key="2"/>, 'Engine store'], ['stock-ledger', <StockLedgerWorkspace key="3"/>, /Fictional filter/],
    ['purchase-requisitions', <PurchaseRequisitionWorkspace key="4"/>, 'PR-1'], ['purchase-rfqs', <PurchaseRfqWorkspace key="5"/>, 'RFQ-1'], ['purchase-orders', <PurchaseOrderWorkspace key="6"/>, 'PO-1'], ['purchase-approval-limits', <PurchaseLimitWorkspace key="7"/>, 'Limits'],
  ])('%s', async (path, page, text) => {
    open(path); render(page)
    const grid = await within(await screen.findByRole('main')).findByRole('table')
    expect((await within(grid).findAllByText(text)).length).toBeGreaterThan(0)
    expect(screen.getByRole('button', { name: /^New/ })).toBeTruthy()
  })
})

describe('NP-12 stock', () => {
  it('shows an item without a movement as unknown, never as zero', async () => {
    open(`stock-ledger/${store}?item=${part}`); render(<StockLedgerWorkspace/>)
    const details = await screen.findByRole('region', { name: 'Details' })
    expect(within(details).getByText('Unknown').getAttribute('data-state')).toBe('UNKNOWN')
    expect(within(details).queryByText(/^0/)).toBeNull()
  })
  it('records a stocktake with the sequence that was read, a key and CSRF', async () => {
    open(`stock-ledger/new?location=${store}&item=${part}`); render(<StockLedgerWorkspace/>)
    await userEvent.type(await screen.findByLabelText(/Counted/), '7.5'); await userEvent.click(screen.getByRole('button', { name: 'Save' }))
    const call = await sent()
    expect(call).toMatchObject({ path: `stock/movements?vesselId=${ship}`, method: 'POST', csrf: 'synthetic-only', body: { kind: 'STOCKTAKE', locationId: store, itemId: part, quantity: '7.5', expectedSequence: 0, toLocationId: null, workOrderId: null, reason: null } })
    expect(call.key).toBeTruthy()
  })
  it('says in words why a movement was refused and keeps the form', async () => {
    refuse = json({ code: 'negative_stock', title: 'x', status: 409 }, 409)
    open(`stock-ledger/new?location=${store}&item=${part}`); render(<StockLedgerWorkspace/>)
    await userEvent.selectOptions(await screen.findByLabelText(/^Movement/), 'ISSUE'); await userEvent.type(screen.getByLabelText(/^Quantity/), '3'); await userEvent.click(screen.getByRole('button', { name: 'Save' }))
    const alert = await within(screen.getByRole('main')).findByRole('alert'); expect(alert.textContent).toBe('There is not enough recorded stock for this movement.')
    expect((screen.getByLabelText(/^Quantity/) as HTMLInputElement).value).toBe('3')
  })
})

describe('NP-12 requisition', () => {
  it('saves an incomplete draft with missing facts as null', async () => {
    open(`purchase-requisitions/new?vessel=${ship}`); render(<PurchaseRequisitionWorkspace/>)
    await userEvent.type(await screen.findByLabelText(/^Title/), 'Paint'); await userEvent.type(screen.getByLabelText(/Description/), 'Fictional paint'); await userEvent.click(screen.getByRole('button', { name: 'Save' }))
    expect((await sent()).body).toEqual({ expectedVersion: 0, origin: null, content: { title: 'Paint', notes: null, lines: [{ itemId: null, description: 'Fictional paint', quantity: null, unit: null, neededBy: null, urgency: 'ROUTINE', costCentre: null, notes: null }] } })
  })
  it('keeps a refused step visible with its reason and leaves out a step that is not due', async () => {
    open('purchase-requisitions/' + requisitionId); render(<PurchaseRequisitionWorkspace/>)
    const submit = await screen.findByRole('button', { name: 'Send for approval' }) as HTMLButtonElement
    expect(submit.disabled).toBe(true); expect(document.getElementById(submit.getAttribute('aria-describedby')!)?.textContent?.length).toBeGreaterThan(20)
    expect(screen.queryByRole('button', { name: 'Approve' })).toBeNull()
  })
  it('refuses the form on a vessel the reader cannot write', async () => {
    open(`purchase-requisitions/new?vessel=${otherShip}`); render(<PurchaseRequisitionWorkspace/>)
    expect((await within(await screen.findByRole('main')).findByRole('alert')).textContent?.length).toBeGreaterThan(10); expect(screen.queryByRole('button', { name: 'Save' })).toBeNull()
  })
})

describe('NP-12 comparison', () => {
  it('shows each price in its own currency and does not rank one without a rate', async () => {
    open('purchase-rfqs/' + rfqId); render(<PurchaseRfqWorkspace/>)
    const table = within(await screen.findByRole('region', { name: 'Comparison' })).getByRole('table')
    expect(within(table).getByText('9 USD')).toBeTruthy(); expect(within(table).getByText('10.5 EUR')).toBeTruthy()
    expect(table.querySelectorAll('[data-lowest]')).toHaveLength(1); expect(table.querySelector('[data-state="NO_RATE"]')).toBeTruthy()
    expect(document.querySelector('[data-state="NOT_COMPARABLE"]')).toBeTruthy()
  })
  it('asks for a reason when the choice cannot be shown to be the lowest', async () => {
    open('purchase-rfqs/' + rfqId); render(<PurchaseRfqWorkspace/>)
    const form = await screen.findByRole('form', { name: 'Choose a supplier for each line' })
    await userEvent.selectOptions(within(form).getByLabelText(/Fictional filter/), quoteB)
    const reason = within(form).getByLabelText(/^Reason/) as HTMLInputElement; expect(reason.required).toBe(true)
    await userEvent.type(reason, 'Only one in stock'); await userEvent.click(within(form).getByRole('button'))
    expect(await sent()).toMatchObject({ path: `purchasing/rfqs/${rfqId}/awards?vesselId=${ship}`, body: { expectedVersion: 6, awards: [{ lineNo: 1, quotationId: quoteB, reason: 'Only one in stock' }] } })
  })
})

describe('NP-12 order and limits', () => {
  it('explains that nothing can be approved without approved limits', async () => {
    open('purchase-orders/' + orderId); render(<PurchaseOrderWorkspace/>)
    expect((await screen.findByRole('button', { name: 'Approve' }) as HTMLButtonElement).disabled).toBe(true)
    expect(document.getElementById('step-APPROVE')?.textContent).toContain('No approval limits are in force')
    expect(document.querySelector('[data-state="limits-not-configured"] a')?.getAttribute('href')).toBe('/app/purchase-approval-limits')
  })
  it('records a partial receipt with damage and its reason', async () => {
    reads['purchasing/orders/' + orderId] = { ...order, state: 'ISSUED', canReceive: true }
    open('purchase-orders/' + orderId); render(<PurchaseOrderWorkspace/>)
    const form = await screen.findByRole('form', { name: 'Record a receipt' })
    await userEvent.type(within(form).getByLabelText(/^Received \(/), '3'); await userEvent.type(within(form).getByLabelText(/^Damaged \(/), '1'); await userEvent.selectOptions(within(form).getByLabelText(/^Reason/), 'DAMAGED_IN_TRANSIT'); await userEvent.click(within(form).getByRole('button', { name: 'Save' }))
    expect(await sent()).toMatchObject({ path: `purchasing/orders/${orderId}/receipts?vesselId=${ship}`, body: { expectedVersion: 8, locationId: store, lines: [{ lineNo: 1, received: '3', damaged: '1', reasonCode: 'DAMAGED_IN_TRANSIT', note: null }] } })
  })
  it('does not let the author approve the limits', async () => {
    open('purchase-approval-limits/' + limitId); render(<PurchaseLimitWorkspace/>)
    expect((await screen.findByRole('button', { name: 'Approve' }) as HTMLButtonElement).disabled).toBe(true)
    expect(document.getElementById('step-APPROVE')?.textContent?.length).toBeGreaterThan(20)
  })
})
